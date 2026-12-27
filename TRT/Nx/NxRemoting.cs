using NXOpen;
using NXOpen.UF;

namespace TRT;

/// <summary>
/// 通过 HTTP Remoting 连接 NX 进程内的 TrtNxServer。
///
/// 架构：
///     TRT.exe (.NET Framework 4.8)  ──HTTP:4567──▶  NX 进程
///                                                    └ TrtNxServer.dll
///                                                       ├ Session
///                                                       ├ UFSession
///                                                       └ UI
///
/// 连上之后所有调用都真的在 NX 进程里执行，
/// 与在 NX 内部写代码完全等价（官方文档：调用透明）。
/// </summary>
internal static class NxRemoting
{
    /// <summary>
    /// 默认端口 4567；可用环境变量 TRT_NX_PORT 覆盖（与 TrtNxServer 一致，
    /// 便于同时开多个 NX 会话 / 隔离测试，不影响默认端口）。
    /// </summary>
    public static int DefaultPort { get; } = ReadDefaultPort();

    private static int ReadDefaultPort()
    {
        string? s = Environment.GetEnvironmentVariable("TRT_NX_PORT");
        return int.TryParse(s, out int p) && p > 0 && p < 65536 ? p : 4567;
    }

    public static Session? Session { get; private set; }
    public static UFSession? Uf { get; private set; }
    public static UI? Ui { get; private set; }
    public static int Port { get; private set; } = DefaultPort;

    public static bool Connected => Session != null;

    /// <summary>建立连接。失败抛异常，由调用方显示。</summary>
    public static void Connect(int port, Action<string> log)
    {
        Port = port;
        string url = "http://localhost:" + port;

        log($"连接 NX 服务: {url}");

        Session = (Session)Activator.GetObject(typeof(Session), url + "/NXOpenSession")!;
        log("  Session  已获取");

        Uf = (UFSession)Activator.GetObject(typeof(UFSession), url + "/UFSession");
        log("  UFSession 已获取");

        Ui = (UI)Activator.GetObject(typeof(UI), url + "/UI");
        log("  UI       已获取");
    }

    public static void Disconnect()
    {
        Session = null;
        Uf = null;
        Ui = null;
    }

    /// <summary>探测端口上是否已有服务在监听</summary>
    public static bool Probe(int port)
    {
        try
        {
            var c = new System.Net.Sockets.TcpClient();
            var ar = c.BeginConnect("127.0.0.1", port, null, null);
            bool ok = ar.AsyncWaitHandle.WaitOne(500);
            if (ok && c.Connected)
            {
                c.EndConnect(ar);
                c.Close();
                return true;
            }
            c.Close();
            return false;
        }
        catch
        {
            return false;
        }
    }
}
