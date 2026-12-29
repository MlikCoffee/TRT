using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TRT;

/// <summary>
/// TRT 与 NX 之间的前台窗口切换（选线/选模型/选面/选点等交互时用）：
///   · 发起选择前：把 NX 主窗口拉到前台（最小化则先恢复）；
///   · 选择结束（成功/取消/异常）：把 TRT 的工序窗口（或主窗口）拉回前台。
///
/// NX 主窗口优先用 TrtNxServer 监听端口（NxRemoting.Port）查所属进程 PID，
/// 再取 MainWindowHandle；查不到时回退到任意有主窗口的 ugraf 进程。
/// </summary>
internal static class NxWindowFocus
{
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const int AF_INET = 2;
    private const int TCP_TABLE_OWNER_PID_LISTENER = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint state;
        public uint localAddr;
        public uint localPort;
        public uint remoteAddr;
        public uint remotePort;
        public uint owningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, bool sort,
        int ipVersion, int tblClass, uint reserved);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    /// <summary>按端口找到 NX 主窗口；端口查不到时回退到任意 ugraf 主窗口。</summary>
    public static IntPtr FindNxMainWindow(int port)
    {
        try
        {
            int pid = FindListeningPid(port);
            if (pid > 0)
            {
                Process p = Process.GetProcessById(pid);
                IntPtr h = p.MainWindowHandle;
                if (h == IntPtr.Zero) { p.Refresh(); h = p.MainWindowHandle; }
                if (h != IntPtr.Zero) return h;
            }
        }
        catch { }

        try
        {
            foreach (Process p in Process.GetProcessesByName("ugraf"))
            {
                if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    /// <summary>把窗口拉到前台；最小化时先恢复。用 AttachThreadInput 处理跨进程前台锁。</summary>
    public static bool BringToFront(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return false;
        try
        {
            if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
            else ShowWindow(hWnd, SW_SHOW);

            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            uint curThread = GetCurrentThreadId();
            bool attached = false;
            if (fgThread != 0 && fgThread != curThread)
                attached = AttachThreadInput(fgThread, curThread, true);
            try
            {
                BringWindowToTop(hWnd);
                ShowWindow(hWnd, SW_SHOW);
                return SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached) AttachThreadInput(fgThread, curThread, false);
            }
        }
        catch { return false; }
    }

    /// <summary>用 GetExtendedTcpTable 查监听指定端口的进程 PID（IPv4）。</summary>
    private static int FindListeningPid(int port)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
        if (size <= 0) return 0;

        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            uint ret = GetExtendedTcpTable(buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
            if (ret != 0) return 0;

            int count = Marshal.ReadInt32(buf);
            IntPtr rowPtr = IntPtr.Add(buf, 4);
            int rowSize = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));
            for (int i = 0; i < count; i++)
            {
                var row = (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCPROW_OWNER_PID));
                // dwLocalPort 是网络字节序（低 16 位）
                int lp = (int)(((row.localPort & 0x00FF) << 8) | ((row.localPort & 0xFF00) >> 8));
                if (lp == port && row.owningPid != 0) return (int)row.owningPid;
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return 0;
    }
}
