using System;
using System.ServiceProcess;
using System.Threading;
using Wsy.Common.Helper;
using Wsy.Job.Hosting;

namespace Wsy.Job
{
    /// <summary>
    /// 入口。两种模式：
    ///   1. 由 SCM（服务控制管理器）启动 → 走 ServiceBase
    ///   2. 在命令行直接运行 → 控制台模式，按 Enter 或 Ctrl+C 停止
    ///
    /// 用 Environment.UserInteractive 区分：在服务里运行时它是 false。
    /// 加 --console 可强制走控制台模式（调试时方便）。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            bool console = Environment.UserInteractive || Array.IndexOf(args, "--console") >= 0;

            LogHelper.Info("监控任务", "进程启动，模式=" + (console ? "交互" : "服务")
                + "，目录=" + AppDomain.CurrentDomain.BaseDirectory);

            if (!console)
            {
                ServiceBase.Run(new MonitorJobService());
                return 0;
            }

            return RunConsole(args);
        }

        private static int RunConsole(string[] args)
        {
            var host = new JobHost();

            try
            {
                host.Start();
            }
            catch (Exception ex)
            {
                // 启动失败最常见的原因是 appsettings.json 缺失或连接串写错，
                // 控制台下直接打出来，服务模式则靠日志文件
                LogHelper.Error("监控任务", "启动失败", ex);
                Console.Error.WriteLine("启动失败：" + ex.Message);
                Console.Error.WriteLine("按任意键退出…");
                Console.ReadKey(true);
                return 1;
            }

            Console.WriteLine("WsyMonitorJob 已启动（4 个任务）。按 Enter 或 Ctrl+C 停止…");

            // --run-seconds N：跑满 N 秒自动停，用于验证启停流程或临时试跑
            int runSeconds = 0;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--run-seconds" && int.TryParse(args[i + 1], out int secs)) runSeconds = secs;
            }

            // Enter 和 Ctrl+C 都能停：一个靠后台线程读一行，一个靠取消事件
            using (var exit = new ManualResetEventSlim(false))
            {
                Console.CancelKeyPress += (s, e) =>
                {
                    e.Cancel = true;   // 阻止进程被直接杀掉，先让任务优雅停止
                    exit.Set();
                };

                var reader = new Thread(() =>
                {
                    try { Console.ReadLine(); } catch { /* 控制台被关闭 */ }
                    exit.Set();
                });
                reader.IsBackground = true;   // 不阻止进程退出
                reader.Start();

                if (runSeconds > 0) exit.Wait(TimeSpan.FromSeconds(runSeconds));
                else exit.Wait();
            }

            host.Stop();
            return 0;
        }
    }
}
