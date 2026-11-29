using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GakumasProcesses;

internal static class ProcessExecutable
{
    public const int ProcessNotFound = 87;
    private const uint QueryLimitedInformation = 0x1000;
    private const int InsufficientBuffer = 122;

    public static string ReadPath(int processId)
    {
        using var process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        var path = new StringBuilder(512);
        var length = path.Capacity;
        if (QueryFullProcessImageName(process, 0, path, ref length))
            return path.ToString();

        var error = Marshal.GetLastWin32Error();
        if (error != InsufficientBuffer)
            throw new Win32Exception(error);

        path.EnsureCapacity(short.MaxValue);
        length = path.Capacity;
        if (!QueryFullProcessImageName(process, 0, path, ref length))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        return path.ToString();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int length);
}
