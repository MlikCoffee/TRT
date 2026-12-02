using System.IO;
using System.Text;

namespace TRT;

/// <summary>
/// 日志落盘服务。
///
///   - 目录：exe 同级的 TrtLog 文件夹（自动创建）
///   - 文件：TRT_yyyyMMdd.log，按天分文件，追加写入
///   - 界面日志和文件日志走同一个入口，内容一致
/// </summary>
internal static class LogService
{
    private static readonly object Gate = new();
    private static bool _ready;

    /// <summary>日志目录</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "TrtLog");

    /// <summary>当前日志文件（初始化成功后有值）</summary>
    public static string? CurrentFile { get; private set; }

    /// <summary>启动时调用一次，创建目录并写入会话头</summary>
    public static void Ensure()
    {
        if (_ready) return;
        lock (Gate)
        {
            if (_ready) return;
            try
            {
                Directory.CreateDirectory(Folder);
                CurrentFile = Path.Combine(Folder, $"TRT_{DateTime.Now:yyyyMMdd}.log");
                _ready = true;

                File.AppendAllText(CurrentFile,
                    $"{Environment.NewLine}==================== 会话开始 {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===================={Environment.NewLine}",
                    new UTF8Encoding(false));
            }
            catch
            {
                _ready = false;
                CurrentFile = null;
            }
        }
    }

    /// <summary>追加一行日志；失败静默（不因为写日志而影响主流程）</summary>
    public static void Write(string msg)
    {
        if (!_ready) Ensure();
        if (!_ready || CurrentFile == null) return;

        lock (Gate)
        {
            try
            {
                File.AppendAllText(CurrentFile,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {msg}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
            catch
            {
                // 磁盘满 / 无权限等，忽略
            }
        }
    }

    /// <summary>打开日志目录（供界面按钮调用）</summary>
    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Folder,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
