// 验证客户端 v3：逐行写文件，控制台输出丢失也能拿到诊断
using System;
using System.IO;
using System.Text;

public class TrtNxClientTest
{
    static string _log = @"E:\APP\TRTrajectory\TRT1\TrtNxServer\client_result.txt";

    static void Say(string s)
    {
        try
        {
            File.AppendAllText(_log, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
        try { Console.WriteLine(s); Console.Out.Flush(); } catch { }
    }

    public static void Main(string[] args)
    {
        try { File.WriteAllText(_log, "", Encoding.UTF8); } catch { }

        Say("=== 客户端启动 ===");

        AppDomain.CurrentDomain.UnhandledException += delegate (object o, UnhandledExceptionEventArgs e)
        {
            string t = "(null)";
            try { if (e.ExceptionObject != null) t = e.ExceptionObject.GetType().FullName; } catch { }
            Say("!!! 未处理异常: " + t);
        };

        int port = 4567;
        if (args.Length > 0) { int p; if (int.TryParse(args[0], out p)) port = p; }
        string url = "http://localhost:" + port + "/NXOpenSession";
        Say("目标: " + url);

        try
        {
            Say("步骤1: 解析 NXOpen.Session 类型");
            Type tSession = Type.GetType("NXOpen.Session, NXOpen", true);
            Say("步骤1 OK: " + (tSession == null ? "(null)" : tSession.AssemblyQualifiedName));

            Say("步骤2: Activator.GetObject");
            object obj = Activator.GetObject(tSession, url);
            Say("步骤2 OK: 代理类型 = " + (obj == null ? "(null)" : obj.GetType().FullName));

            Say("步骤3: 反射调用 Parts 属性");
            object parts = tSession.GetProperty("Parts").GetValue(obj, null);
            Say("步骤3 OK: Parts = " + (parts == null ? "(null)" : parts.GetType().FullName));

            Say("步骤4: 读 Work 部件");
            object work = parts.GetType().GetProperty("Work").GetValue(parts, null);
            string workName = "(null)";
            if (work != null)
            {
                object n = work.GetType().GetProperty("Name").GetValue(work, null);
                workName = n == null ? "(空)" : n.ToString();
            }
            Say("步骤4 OK: Work 部件 = " + workName);

            Say("");
            Say(">>> Remoting 全链路验证成功！");
        }
        catch (Exception ex)
        {
            Say("!!! 异常类型: " + ex.GetType().FullName);
            try { Say("    消息: " + ex.Message); } catch { }
            Exception ie = null;
            try { ie = ex.InnerException; } catch { }
            int d = 0;
            while (ie != null && d++ < 4)
            {
                Say("    内层[" + d + "] " + ie.GetType().FullName);
                try { Say("           " + ie.Message); } catch { }
                try { ie = ie.InnerException; } catch { ie = null; }
            }
        }

        Say("=== 结束 ===");
    }
}
