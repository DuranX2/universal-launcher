using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UniversalLauncher;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint Type, Pad; public int Dx, Dy; public uint Data, Flags, Time; public nint Extra; }

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(nint window, int show);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint window);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder name, ref int size);
    [DllImport("ntdll.dll")] static extern int NtCreateProcessStateChange(out nint handle, uint access, nint attributes, nint process, ulong reserved);
    [DllImport("ntdll.dll")] static extern int NtChangeProcessState(nint handle, nint process, int action, nint info, nint length, ulong reserved);

    public static int ProcessOf(nint window) { GetWindowThreadProcessId(window, out int id); return id; }

    public static RECT MonitorOf(nint window)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(MonitorFromWindow(window, 1), ref info);
        return info.Monitor;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint create, uint flags, nint template);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle device, uint code, int[]? input, int inSize, byte[]? output, int outSize, out int got, nint overlapped);
    [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle file, int[] info);

    // true: it has to move a head to read elsewhere. null: the drive does not say.
    public static bool? IsHardDisk(string drive)
    {
        using var h = CreateFileW(@"\\.\" + drive, 0, 3, 0, 3, 0, 0);
        byte[] answer = new byte[12];
        return !h.IsInvalid && DeviceIoControl(h, 0x2D1400 /* query property */, [7 /* seek penalty */, 0, 0], 12, answer, 12, out int got, 0) && got >= 9 ? answer[8] != 0 : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool CreateHardLinkW(string name, string existing, nint security);

    // Files with large empty parts that take no room on the disk, such as disk images.
    public static void MakeSparse(SafeFileHandle file) => DeviceIoControl(file, 0x900C4, null, 0, null, 0, out _, 0);   // drives without them just take the room

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSizeW(string name, out uint high);
    public static long OnDisk(string file) => GetCompressedFileSizeW(file, out uint high) is var low && low == uint.MaxValue && Marshal.GetLastWin32Error() != 0 ? 0 : (long)high << 32 | low;

    // how many names a file has on its drive, and a number that is the same for all of them
    public static (int count, ulong id) Links(string file)
    {
        using var h = CreateFileW(file, 0, 7, 0, 3, 0, 0);
        int[] info = new int[13];
        return !h.IsInvalid && GetFileInformationByHandle(h, info) ? (info[10], (ulong)(uint)info[11] << 32 | (uint)info[12]) : (1, 0);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string file, int index, int w, int h, out nint icon, out int id, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);

    public static System.Windows.Media.ImageSource? IconOf(string file)
    {
        if (PrivateExtractIconsW(file, 0, 128, 128, out nint icon, out _, 1, 0) is 0 or uint.MaxValue || icon == 0) return null;
        try
        {
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon, System.Windows.Int32Rect.Empty, null);
            image.Freeze();
            return image;
        }
        finally { DestroyIcon(icon); }
    }

    // Windows lets only the program that had the last input come to the front. A mouse move of nothing is such an input.
    public static bool ComeToFront(nint window)
    {
        SendInput(1, [new INPUT()], Marshal.SizeOf<INPUT>());
        return SetForegroundWindow(window);
    }

    public static string? PathOf(int process)
    {
        nint h = OpenProcess(0x1000 /* query limited */, false, process);
        if (h == 0) return null;
        var name = new StringBuilder(1024);
        int size = name.Capacity;
        bool ok = QueryFullProcessImageNameW(h, 0, name, ref size);
        CloseHandle(h);
        return ok ? name.ToString() : null;
    }

    public static List<(int id, string path)> Running()
    {
        var list = new List<(int, string)>();
        foreach (Process p in Process.GetProcesses())
        {
            if (PathOf(p.Id) is string path) list.Add((p.Id, path));
            p.Dispose();
        }
        return list;
    }

    // Holds a program still for as long as this object lives. Windows lets it go on by itself if the launcher dies.
    public sealed class Hold : IDisposable
    {
        readonly nint process, state;

        public Hold(int id)
        {
            process = OpenProcess(0x0800 | 0x0200 /* suspend, set information */, false, id);
            if (process == 0) throw new Win32Exception();
            int status;
            try { status = NtCreateProcessStateChange(out state, 0x02000000 /* all that is allowed */, 0, process, 0); }
            catch (EntryPointNotFoundException) { Dispose(); throw new Win32Exception("Windows 10 cannot pause a program this way"); }
            if (status >= 0) status = NtChangeProcessState(state, process, 0, 0, 0, 0);
            if (status < 0) { Dispose(); throw new Win32Exception($"could not pause the game (0x{status:X8})"); }
        }

        public void Dispose()
        {
            if (state != 0) CloseHandle(state);   // this resumes it
            if (process != 0) CloseHandle(process);
        }
    }
}
