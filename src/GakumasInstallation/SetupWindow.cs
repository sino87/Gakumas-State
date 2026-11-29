using System.Runtime.InteropServices;

namespace GakumasInstallation;

internal static class SetupWindow
{
    public static void Configure()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var processes = new uint[1];
        if (GetConsoleProcessList(processes, 1) != 1 || processes[0] != Environment.ProcessId)
            return;
        var window = GetConsoleWindow();
        if (window == 0 || !IsWindowVisible(window))
            return;

        var output = GetStdHandle(-11);
        var font = new ConsoleFont { Size = (uint)Marshal.SizeOf<ConsoleFont>() };
        if (GetCurrentConsoleFontEx(output, false, ref font))
        {
            font.FaceName = "Consolas";
            font.Width = 0;
            font.Family = 54;
            SetCurrentConsoleFontEx(output, false, ref font);
        }

        var previousDpiContext = SetThreadDpiAwarenessContext(new nint(-4));
        try
        {
            var monitor = MonitorFromWindow(window, 2);
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (!GetWindowRect(window, out var bounds) || !GetMonitorInfo(monitor, ref info))
                return;
            var x = info.Work.Left + Math.Max(0, (info.Work.Right - info.Work.Left - bounds.Right + bounds.Left) / 2);
            var y = info.Work.Top + Math.Max(0, (info.Work.Bottom - info.Work.Top - bounds.Bottom + bounds.Top) / 2);
            SetWindowPos(window, 0, x, y, 0, 0, NoSize | NoZOrder | NoActivate);
        }
        finally
        {
            if (previousDpiContext != 0)
                SetThreadDpiAwarenessContext(previousDpiContext);
        }
    }

    private const uint NoSize = 0x0001;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ConsoleFont
    {
        public uint Size, Index;
        public short Width, Height;
        public uint Family, Weight;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FaceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetConsoleProcessList([Out] uint[] processes, uint count);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetConsoleWindow();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetStdHandle(int type);

    [DllImport("kernel32.dll", EntryPoint = "GetCurrentConsoleFontEx", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCurrentConsoleFontEx(nint output, [MarshalAs(UnmanagedType.Bool)] bool maximumWindow, ref ConsoleFont font);

    [DllImport("kernel32.dll", EntryPoint = "SetCurrentConsoleFontEx", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCurrentConsoleFontEx(nint output, [MarshalAs(UnmanagedType.Bool)] bool maximumWindow, ref ConsoleFont font);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Rect bounds);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
