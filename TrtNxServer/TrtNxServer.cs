/*=============================================================================
    TrtNxServer —— NX Open 远程服务端

    作用：在 NX 进程内启动一个 HTTP Remoting 服务，把
          Session / UFSession / UI 三个对象导出到端口上。
          外部程序（TRT.exe）连上来之后，就可以像在 NX 内部一样
          调用全部 NXOpen API —— 包括交互选择和 CAM 刀路生成。

    自动加载：
        放在 $UGII_USER_DIR\startup\ 下，NX 启动时调用 Startup()

    控制文件（与本 DLL 同目录）：
        TrtNxServer.off   存在 → 本次不启动（临时禁用）
        TrtNxServer.stop  存在 → 服务自行关闭并清理（客户端可写这个文件）

    注意：
        本 DLL 必须编译为 .NET Framework（NX 用 run_dotnet_nxopen.exe 加载）
        不能用 .NET Core —— System.Runtime.Remoting 在 Core 里已移除
============================================================================*/

// ★ 关键稳定性设置：远程对象必须能过期，否则每个被客户端碰过的 NX 对象
//   都会永久留在服务端对象表里，部件卸载后变成悬空引用 → NX 崩溃（signal 11）。
//   在 Run() 里 Marshal 之前设置（见 LifetimeServices 那几行）。

using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Runtime.Remoting;
using System.Runtime.Remoting.Channels;
using System.Runtime.Remoting.Channels.Http;
using System.Runtime.Remoting.Lifetime;
using System.Runtime.Serialization.Formatters;

using NXOpen;
using NXOpen.UF;

public class TrtNxServer
{
    // ---- 端口：默认 4567，可用环境变量 TRT_NX_PORT 覆盖 ----
    public static int Port = 4567;

    public static Session TheSession = null;
    public static UFSession TheUfSession = null;
    public static UI TheUI = null;

    private static HttpChannel _channel;
    private static string _logPath;
    private static string _dir;
    private static readonly object _logLock = new object();

    public static bool IsUnloaded = false;
    public static bool ServiceEnded = false;

    private static string Dir
    {
        get
        {
            if (_dir == null)
                _dir = Path.GetDirectoryName(typeof(TrtNxServer).Assembly.Location);
            return _dir;
        }
    }

    private static string ControlFile(string name)
    {
        return Path.Combine(Dir, name);
    }

    // ------------------------------------------------------------------
    // 日志：服务端不能随便调 NX 的 UI 接口，只写文件
    // ------------------------------------------------------------------
    private static void Log(string s)
    {
        try
        {
            if (_logPath == null) _logPath = Path.Combine(Dir, "TrtNxServer.log");

            lock (_logLock)
            {
                using (StreamWriter w = new StreamWriter(_logPath, true))
                {
                    w.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + s);
                }
            }
        }
        catch { }
    }

    // ------------------------------------------------------------------
    // NX 启动时自动执行的入口点（官方规定名称：Startup，返回 int）
    // ------------------------------------------------------------------
    public static int Startup()
    {
        try
        {
            // 临时禁用开关
            if (File.Exists(ControlFile("TrtNxServer.off")))
            {
                Log("发现 TrtNxServer.off，本次不启动服务");
                return 0;
            }

            Log("NX 启动自动加载：调用 Startup()");
            Main(new string[0]);
            return 0;
        }
        catch (Exception e)
        {
            Log("!!! Startup 失败: " + e);
            return 1;
        }
    }

    // ------------------------------------------------------------------
    // NX 调用入口（Ctrl+U 选 DLL 时 NX 调 Main）
    // ------------------------------------------------------------------
    public static void Main(string[] args)
    {
        try
        {
            string p = Environment.GetEnvironmentVariable("TRT_NX_PORT");
            int v;
            if (!string.IsNullOrEmpty(p) && int.TryParse(p, out v) && v > 0 && v < 65536)
                Port = v;
        }
        catch { }

        Log("==================== 服务启动 ====================");
        Log("端口: " + Port);

        // Session / UI 必须在主线程获取
        TheSession = Session.GetSession();
        TheUfSession = UFSession.GetUFSession();
        TheUI = UI.GetUI();

        Log("Session / UFSession / UI 已取得");

        Thread t = new Thread(new ThreadStart(Run));
        t.IsBackground = true;
        t.Start();
    }

    // ------------------------------------------------------------------
    // Remoting 服务线程
    // ------------------------------------------------------------------
    public static void Run()
    {
        try
        {
            // 兜底再设一次（程序集特性已设，这里防止被别处覆盖）
            LifetimeServices.LeaseTime = TimeSpan.FromMinutes(10);
            LifetimeServices.RenewOnCallTime = TimeSpan.FromMinutes(2);

            SoapServerFormatterSinkProvider provider = new SoapServerFormatterSinkProvider();
            provider.TypeFilterLevel = TypeFilterLevel.Full;

            IDictionary props = new Hashtable();
            props["port"] = Port;
            props["name"] = "trt";

            _channel = new HttpChannel(props, null, provider);
            ChannelServices.RegisterChannel(_channel, false);
            Log("HTTP 通道已注册");

            RemotingServices.Marshal(TheSession, "NXOpenSession");
            RemotingServices.Marshal(TheUfSession, "UFSession");
            RemotingServices.Marshal(TheUI, "UI");

            // ★ 三个根对象必须长期存活。
            //   全局租约是 10 分钟（为了让临时对象自动过期），
            //   如果不单独延长根对象，10 分钟没人调用服务就会注销，
            //   客户端报「找不到请求的服务」。
            KeepAlive(TheSession);
            KeepAlive(TheUfSession);
            KeepAlive(TheUI);

            Log("已导出 NXOpenSession / UFSession / UI");
            Log("服务就绪：http://localhost:" + Port + "/NXOpenSession");
        }
        catch (Exception e)
        {
            Log("!!! 启动失败: " + e);
        }

        // 每秒检查一次：卸载标志 或 stop 控制文件
        while (!IsUnloaded)
        {
            try
            {
                if (File.Exists(ControlFile("TrtNxServer.stop")))
                {
                    Log("发现 TrtNxServer.stop，准备关闭服务");
                    try { File.Delete(ControlFile("TrtNxServer.stop")); } catch { }
                    break;
                }
            }
            catch { }

            Thread.Sleep(1000);
        }

        Cleanup();
        Log("服务结束");
        ServiceEnded = true;
    }

    /// <summary>
    /// 给导出的根对象设置超长租约，避免被全局短租约回收。
    /// </summary>
    private static void KeepAlive(object obj)
    {
        try
        {
            MarshalByRefObject mbro = obj as MarshalByRefObject;
            if (mbro == null) return;

            ILease lease = (ILease)RemotingServices.GetLifetimeService(mbro);
            if (lease == null) return;

            try { lease.InitialLeaseTime = TimeSpan.FromDays(3650); } catch { }
            try { lease.RenewOnCallTime = TimeSpan.FromDays(3650); } catch { }
            try { lease.Renew(TimeSpan.FromDays(3650)); } catch { }
        }
        catch (Exception e)
        {
            Log("设置长期租约失败: " + e.Message);
        }
    }

    /// <summary>断开导出对象 + 注销通道。顺序很重要：先断对象，再关通道。</summary>
    private static void Cleanup()
    {
        try
        {
            if (TheSession != null) { try { RemotingServices.Disconnect(TheSession); } catch { } }
            if (TheUfSession != null) { try { RemotingServices.Disconnect(TheUfSession); } catch { } }
            if (TheUI != null) { try { RemotingServices.Disconnect(TheUI); } catch { } }
            Log("已断开导出对象");
        }
        catch (Exception e)
        {
            Log("断开时出错: " + e.Message);
        }

        try
        {
            if (_channel != null)
            {
                ChannelServices.UnregisterChannel(_channel);
                _channel = null;
                Log("通道已注销");
            }
        }
        catch (Exception e)
        {
            Log("注销通道出错: " + e.Message);
        }
    }

    // ------------------------------------------------------------------
    // 卸载
    // ------------------------------------------------------------------
    public static int GetUnloadOption(string dummy)
    {
        return (int)Session.LibraryUnloadOption.Explicitly;
    }

    public static void UnloadLibrary(string arg)
    {
        Log("收到卸载请求");
        IsUnloaded = true;

        int guard = 0;
        while (!ServiceEnded && guard++ < 5000) Thread.Sleep(1);
    }
}
