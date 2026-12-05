using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;

namespace Wsy.Job.Hosting
{
    /// <summary>
    /// 定时任务的基类，替代 net8 的 BackgroundService。
    ///
    /// 语义刻意与 BackgroundService 保持一致：
    ///   「跑一轮 → 等一段 → 再跑一轮」，不是「固定周期触发」。
    /// 区别很重要：定时器（Timer）方案在单轮执行超过周期时会重入，
    /// 而这个循环会等这轮结束再开始计时，不会叠加执行。
    ///
    /// 等待时长由 RunOnceAsync 的返回值决定，不写成固定属性 —— 因为
    /// 「在线巡检」「达标率统计」的间隔是从 SYS_Config 里读的，会变。
    ///
    /// 每个任务跑在自己的 Task 上，异常在内部吞掉并记日志，不会拖垮其它任务。
    /// </summary>
    public abstract class LoopWorker
    {
        private CancellationTokenSource _cts;
        private Task _loop;

        private readonly DbConnectionFactory _heartbeatDb;

        // 子类自己吞掉异常时要主动标记，否则心跳会显示"成功"（达标率统计就是这种情况）
        private bool _runFailed;
        private string _runError;

        protected LoopWorker(DbConnectionFactory db)
        {
            _heartbeatDb = db;
        }

        /// <summary>
        /// 写心跳。心跳失败绝不能影响业务 —— 数据库挂了本来就没法写，不能因此让任务崩掉。
        /// 表的用途见 DBScript/5.Data/021_JobHeartbeat_mysql.sql。
        /// </summary>
        private void WriteHeartbeat(bool success, TimeSpan interval, string message)
        {
            if (_heartbeatDb == null) return;

            try
            {
                using var conn = _heartbeatDb.Create();

                conn.Execute(
                    @"INSERT INTO SYS_JobHeartbeat (TaskName, LastRunTime, IntervalSeconds, LastSuccess, Message)
                      VALUES (@Name, NOW(), @Interval, @Success, @Message)
                      ON DUPLICATE KEY UPDATE
                          LastRunTime     = VALUES(LastRunTime),
                          IntervalSeconds = VALUES(IntervalSeconds),
                          LastSuccess     = VALUES(LastSuccess),
                          Message         = VALUES(Message)",
                    new
                    {
                        Name = Name,
                        Interval = Math.Max(1, (int)interval.TotalSeconds),
                        Success = success ? 1 : 0,
                        Message = Truncate(message, 300)
                    });
            }
            catch (Exception ex)
            {
                LogHelper.Warn(Name, "写心跳失败（不影响任务）：" + ex.Message);
            }
        }

        private static string Truncate(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return null;
            return text.Length <= max ? text : text.Substring(0, max);
        }

        /// <summary>任务名，用于日志</summary>
        protected abstract string Name { get; }

        /// <summary>
        /// 停止信号。分批删除这类长任务要在循环里检查它，否则服务停止要等很久。
        /// </summary>
        protected CancellationToken Token
        {
            get { return _cts == null ? CancellationToken.None : _cts.Token; }
        }

        /// <summary>启动后先等多久再跑第一轮（让数据库、其它服务先就绪）</summary>
        protected abstract TimeSpan InitialDelay { get; }

        /// <summary>
        /// 执行一轮，返回「下一轮之前等多久」。
        /// 异常会被基类捕获并记日志，下一轮照常。
        /// </summary>
        protected abstract Task<TimeSpan> RunOnceAsync();

        /// <summary>
        /// 子类在内部 try/catch 里吞掉异常时，用它告诉基类「这轮其实失败了」。
        /// 不调的话心跳会显示成功，后台看到的绿灯就是假的。
        /// （达标率统计失败要按正常间隔重试，不能靠抛异常触发基类的 1 分钟退避，所以需要这个出口。）
        /// </summary>
        protected void MarkRunFailure(string message)
        {
            _runFailed = true;
            _runError = message;
        }

        public void Start()
        {
            if (_cts != null) return;

            _cts = new CancellationTokenSource();
            _loop = Task.Run(() => LoopAsync(_cts.Token));

            LogHelper.Info(Name, "任务已启动（首次延迟 " + InitialDelay.TotalSeconds.ToString("F0") + " 秒）");
        }

        private async Task LoopAsync(CancellationToken token)
        {
            try
            {
                if (InitialDelay > TimeSpan.Zero)
                {
                    try
                    {
                        await Task.Delay(InitialDelay, token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException)
                    {
                        return;   // 启动延迟里就被要求停止，finally 会补日志
                    }
                }

                while (!token.IsCancellationRequested)
                {
                    TimeSpan wait;
                    bool ok = true;
                    string error = null;

                    _runFailed = false;
                    _runError = null;

                    try
                    {
                        wait = await RunOnceAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        // 停止过程中被取消不算错误：分批删除这类长任务会以 TaskCanceledException 结束
                        if (token.IsCancellationRequested) break;

                        LogHelper.Error(Name, "执行异常（下轮继续）", ex);
                        ok = false;
                        error = ex.Message;

                        // 出错时退避一分钟再试，避免数据库挂了却在死循环里刷日志
                        wait = TimeSpan.FromMinutes(1);
                    }

                    if (wait < TimeSpan.FromSeconds(1)) wait = TimeSpan.FromSeconds(1);

                    // 每轮结束都留一次心跳，后台首页据此判断这个任务是不是还活着
                    WriteHeartbeat(ok && !_runFailed, wait, error ?? _runError);

                    try
                    {
                        await Task.Delay(wait, token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                }
            }
            finally
            {
                // 不论是跑完一轮被停、还是启动延迟里被停，都留这条，便于排查「服务停干净了没」
                LogHelper.Info(Name, "任务已停止");
            }
        }

        /// <summary>
        /// 停止并等待当前轮结束。超时就不再等（服务停止不能无限挂着）。
        /// </summary>
        public void Stop(int timeoutMs = 15000)
        {
            try
            {
                _cts?.Cancel();
                _loop?.Wait(timeoutMs);
            }
            catch (AggregateException)
            {
                // 停止过程中抛出的异常一律忽略，服务必须能停下来
            }
            catch (Exception ex)
            {
                LogHelper.Error(Name, "停止任务时异常", ex);
            }
        }
    }
}
