using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace MapBuilder;

internal static class NativePrefabFile
{
    private const uint ReplaceExisting = 0x1;
    private const uint WriteThrough = 0x8;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool MoveFileExW(string source, string destination, uint flags);

    // The stock player omits the managed File.Move and File.Replace overloads used by StationFile.
    internal static void Commit(string source, string destination, bool replace)
    {
        if (!MoveFileExW(source, destination, WriteThrough | (replace ? ReplaceExisting : 0)))
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            throw new IOException($"Could not save '{destination}': {error.Message}", error);
        }
    }
}
