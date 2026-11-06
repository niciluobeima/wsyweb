using System;
using System.IO;
using System.Text;

namespace Wsy.Common.Helper
{
    /// <summary>
    /// 极简文件日志。按天切分，写到站点根目录的 logs 文件夹。
    /// 生产环境数据量不大时够用，要换 Serilog 只需替换本类实现。
    /// </summary>
    public static class LogHelper
    {
        private static readonly object WriteLock = new object();

        /// <summary>日志根目录，默认 &lt;站点根&gt;\logs</summary>
        public static string LogRoot
        {
            get
            {
                string root = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(root, "logs");
            }
        }

        public static void Info(string module, string message)
        {
            Write("INFO", module, message, null);
        }

        public static void Warn(string module, string message)
        {
            Write("WARN", module, message, null);
        }

        public static void Error(string module, string message, Exception ex = null)
        {
            Write("ERROR", module, message, ex);
        }

        private static void Write(string level, string module, string message, Exception ex)
        {
            try
            {
                string dir = LogRoot;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                  .Append(" [").Append(level).Append("] [").Append(module).Append("] ")
                  .Append(message);

                if (ex != null)
                {
                    sb.AppendLine();
                    sb.Append("    ").Append(ex.GetType().FullName).Append(": ").Append(ex.Message);
                    if (!string.IsNullOrEmpty(ex.StackTrace)) sb.AppendLine().Append(ex.StackTrace);
                }

                lock (WriteLock)
                {
                    File.AppendAllText(file, sb.ToString() + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // 日志失败绝不能再抛异常
            }
        }
    }
}
