@echo off
rem Builds "Universal Launcher.exe" into the folder app. Needs the .NET SDK, 10 or newer. Close the launcher first.
cd /d "%~dp0"
dotnet publish src -c Release -v q -o src\bin\publish || exit /b 1
if not exist app mkdir app
copy /y "src\bin\publish\Universal Launcher.exe" app >nul
