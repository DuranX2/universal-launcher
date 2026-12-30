using System.IO;
using System.Security.Cryptography;

namespace UniversalLauncher;

// One folder on a disk with one or more games in it: what can be moved as a whole.
public class Install : Observable
{
    public string Folder { get; init; } = "";
    public List<Game> Games { get; } = [];
    public string[]? Parts { get; init; }
    public Settings.Move? Move { get; init; }

    public string Name => string.Join(" and ", Games.Select(g => g.Title));
    public bool Found => Directory.Exists(Folder);
    public bool Owns(string path) => Roots(Folder, Parts).Any(r => Settings.Within(path, r)) || Old != null && Roots(Old, Parts).Any(r => Settings.Within(path, r));
    public string? Old => Move?.Old;
    public bool HasOld => Old != null;
    public string OldText => Old == null ? "" : $"The copy that is no longer used is still in {Old}";
    public bool CanMove => Found && !HasOld && !IsAdded;
    public bool IsAdded => Games.Any(g => g.IsAdded);   // installed by its own setup, which wrote down where it is
    public bool Movable => !IsAdded;

    string sizeText = "Counting...";
    public string SizeText { get => sizeText; private set { sizeText = value; Changed(); } }
    public string Where => !Found ? "Not found. Is its drive connected?" : Drive.Name(Folder) + Drive.Kind(Folder) + " · ";

    public static string Gb(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, bytes >> 20)} MB";

    public async Task Count()
    {
        if (!Found) { SizeText = ""; return; }
        try
        {
            var (size, shared) = await Task.Run(() =>
            {
                long all = 0;
                var linked = new Dictionary<ulong, (int left, long size)>();   // disc images that are one file on the disk under two names
                foreach (var f in Files(Folder, Parts))
                {
                    if (f.Length > 100 << 20 && Native.Links(f.FullName) is (> 1, _) link)
                    {
                        bool again = linked.TryGetValue(link.id, out var seen);
                        linked[link.id] = again ? (seen.left - 1, seen.size) : (link.count - 1, f.Length);
                        if (again) continue;
                    }
                    all += Size(f);
                }
                return (all, linked.Values.Where(l => l.left > 0).Sum(l => l.size));
            });
            SizeText = Gb(size) + (shared > 0 ? $", of which {Gb(shared)} is a disc image shared with another folder" : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SizeText = "Size unknown: " + e.Message; }
    }

    public static bool Sparse(FileInfo f) => (f.Attributes & FileAttributes.SparseFile) != 0;

    public static long Size(FileInfo f) => Sparse(f) ? Native.OnDisk(f.FullName) : f.Length;

    public static IEnumerable<string> Roots(string folder, string[]? parts) => parts == null ? [folder] : parts.Select(p => Path.Combine(folder, p));
    public static IEnumerable<FileInfo> Files(string folder, string[]? parts) => Roots(folder, parts).SelectMany(Files);

    // Links to other folders are not followed: a move would copy, and a delete could empty, something outside.
    static IEnumerable<FileInfo> Files(string folder)
    {
        foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            if ((e.Attributes & FileAttributes.ReparsePoint) != 0 && e.LinkTarget != null) throw new IOException($"{e.FullName} is a link to another place");
            if (e is FileInfo f) yield return f;
            else foreach (var inner in Files(e.FullName)) yield return inner;
        }
    }
}

public static class Drive
{
    public static string Name(string path) => Path.GetPathRoot(path)!.TrimEnd('\\');
    public static string Kind(string path) => Native.IsHardDisk(Name(path)) switch { true => " (hard disk)", false => " (SSD)", null => "" };   // some USB drives do not say

    public static List<string> All() =>
        [.. DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady)
            .Select(d => $"{d.Name.TrimEnd('\\')}{Kind(d.Name)} {Install.Gb(d.AvailableFreeSpace)} free")];
}

// Copies a folder and reads the copy back from the disk to compare it. The original is only read, never changed.
public sealed class Copier(string from, string to, string[]? parts)
{
    const int Block = 4 << 20;
    public string Working => to + " (being copied)";

    // why it cannot be done, or null
    public string? Problem(long size, long largest)
    {
        if (Directory.Exists(to) || File.Exists(to)) return $"{to} already exists.";
        if (Settings.Within(to, from)) return "That is inside the game's own folder.";
        var drive = new DriveInfo(Path.GetPathRoot(to)!);
        if (drive.DriveFormat == "FAT32" && largest >= 4L << 30) return $"{drive.Name} is formatted as FAT32, which cannot hold files of 4 GB.";
        if (drive.AvailableFreeSpace < size + (1L << 30)) return $"{drive.Name} has {Install.Gb(drive.AvailableFreeSpace)} free, and {Install.Gb(size)} plus 1 GB to spare is needed.";
        return null;
    }

    public void Run(IProgress<(string step, double part)> progress, CancellationToken stop)
    {
        var files = Install.Files(from, parts).ToList();
        long total = Math.Max(1, files.Sum(f => f.Length)), done = 0;
        if (Directory.Exists(Working)) Remove(Working, null);   // left by a copy that was cut off
        try
        {
            Directory.CreateDirectory(Working);
            foreach (string root in Install.Roots(from, parts))
                foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Append(root)) Directory.CreateDirectory(Working + dir[from.Length..]);
            var names = new Dictionary<ulong, (string copy, byte[] sum)>();   // one file under two names stays one file, where the drive can do that
            var sums = new List<byte[]>();
            byte[] buffer = new byte[Block];
            foreach (var f in files)
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                string copy = Working + f.FullName[from.Length..];
                var link = Native.Links(f.FullName);
                if (link.count > 1 && names.TryGetValue(link.id, out var first) && Native.CreateHardLinkW(copy, first.copy, 0))
                {
                    done += f.Length;
                    sums.Add(first.sum);
                    continue;
                }
                using (var r = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan))
                using (var w = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 0))
                {
                    bool sparse = Install.Sparse(f);
                    if (sparse) Native.MakeSparse(w.SafeFileHandle);
                    if (f.Length > 0) w.SetLength(f.Length);
                    for (int n; (n = r.Read(buffer)) > 0;)
                    {
                        stop.ThrowIfCancellationRequested();
                        hash.AppendData(buffer, 0, n);
                        if (sparse && !buffer.AsSpan(0, n).ContainsAnyExcept((byte)0)) w.Seek(n, SeekOrigin.Current);
                        else w.Write(buffer, 0, n);
                        progress.Report(("Copying", (done += n) / 2.0 / total));
                    }
                    w.Flush(true);
                }
                File.SetCreationTimeUtc(copy, f.CreationTimeUtc);
                File.SetLastWriteTimeUtc(copy, f.LastWriteTimeUtc);
                File.SetAttributes(copy, f.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.Archive));
                sums.Add(hash.GetHashAndReset());
                if (link.count > 1) names.TryAdd(link.id, (copy, sums[^1]));
            }
            for (int i = 0; i < files.Count; i++)
            {
                string copy = Working + files[i].FullName[from.Length..];
                if (new FileInfo(copy).Length != files[i].Length || !Sum(copy, n => progress.Report(("Checking the copy", (done += n) / 2.0 / total)), stop).AsSpan().SequenceEqual(sums[i]))
                    throw new IOException($"The copy of {files[i].FullName} is not the same as the original.");
            }
            foreach (var f in files)
            {
                var now = new FileInfo(f.FullName);
                if (!now.Exists || now.Length != f.Length || now.LastWriteTimeUtc != f.LastWriteTimeUtc) throw new IOException($"{f.FullName} changed during the copy.");
            }
            Directory.Move(Working, to);
        }
        catch
        {
            try { if (Directory.Exists(Working)) Remove(Working, null); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    // read from the disk itself, not from what Windows still has in memory
    static unsafe byte[] Sum(string file, Action<int> read, CancellationToken stop)
    {
        const FileOptions unbuffered = (FileOptions)0x20000000;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var h = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.Read, unbuffered);
        void* memory = System.Runtime.InteropServices.NativeMemory.AlignedAlloc(Block, 65536);
        try
        {
            var buffer = new Span<byte>(memory, Block);
            long at = 0;
            for (int n; (n = RandomAccess.Read(h, buffer, at)) > 0; at += n)
            {
                stop.ThrowIfCancellationRequested();
                hash.AppendData(buffer[..n]);
                read(n);
                if (n % 4096 != 0) break;   // the end: the next read would not start on a whole block
            }
            return hash.GetHashAndReset();
        }
        finally { System.Runtime.InteropServices.NativeMemory.AlignedFree(memory); }
    }

    // files that were written in a folder after a moment: saves made in a copy that is about to go
    public static List<string> ChangedSince(string folder, string[]? parts, DateTime when) =>
        [.. Install.Files(folder, parts).Where(f => f.LastWriteTimeUtc > when.ToUniversalTime()).Select(f => f.FullName)];

    public static void Remove(string folder, string[]? parts)
    {
        foreach (var f in Install.Files(folder, parts).ToList())   // stops here if there is a link to another place
            if (f.IsReadOnly) f.IsReadOnly = false;
        foreach (string root in Install.Roots(folder, parts)) Directory.Delete(root, true);
        if (parts != null && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }
}
