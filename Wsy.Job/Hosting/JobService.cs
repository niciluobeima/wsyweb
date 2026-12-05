using System;
using System.Collections.Generic;
using System.ServiceProcess;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Services;
using Wsy.Job.Workers;

namespace Wsy.Job.Hosting
{
    /// <summary>
    /// 把所有定时任务拉起来的宿主。控制台调试和服务模式共用，
    /// 避免"调试时能跑、装成服务就起不来"这种两套代码的问题。
    /// </summary>
    public class JobHost
    {
        private readonly List<LoopWorker> _workers = new List<LoopWorker>();
        private readonly DbConnectionFactory _db;

        public JobHost()
        {
            var db = new DbConnectionFactory();
            _db = db;

            var weChat = new WeChatService(db);

            // 顺序无关紧要，各自独立跑；这里按"先建状态再推报警"的直觉排列，便于看日志
            _workers.Add(new DeviceStatusWorker(db));
            _workers.Add(new DataCleanupWorker(db));
            _workers.Add(new ComplianceRateWorker(db));
            _workers.Add(new AlarmPushWorker(db, weChat));
        }

        public void Start()
        {
            LogHelper.Info("监控任务", "WsyMonitorJob 启动，共 " + _workers.Count + " 个任务");

            // 先自检数据表：缺表时把问题暴露在启动这一刻，而不是等某个任务跑到才炸
            StartupCheck.Run(_db);

            foreach (var worker in _workers)
            {
                worker.Start();
            }
        }

        public void Stop()
        {
            LogHelper.Info("监控任务", "WsyMonitorJob 正在停止…");

            foreach (var worker in _workers)
            {
                worker.Stop();
            }

            LogHelper.Info("监控任务", "WsyMonitorJob 已停止");
        }
    }

    /// <summary>
    /// Windows 服务宿主。服务名必须是 WsyMonitorJob，与部署脚本里 sc create 的名字一致。
    /// </summary>
    public class MonitorJobService : ServiceBase
    {
        private JobHost _host;

        public MonitorJobService()
        {
            ServiceName = "WsyMonitorJob";
            CanStop = true;
            CanShutdown = true;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                _host = new JobHost();
                _host.Start();
            }
            catch (Exception ex)
            {
                // 服务启动失败时，SCM 只会报"服务没有及时响应"，
                // 真实原因必须自己记下来，否则现场完全没法查
                LogHelper.Error("监控任务", "服务启动失败", ex);
                throw;
            }
        }

        protected override void OnStop()
        {
            try
            {
                _host?.Stop();
            }
            catch (Exception ex)
            {
                LogHelper.Error("监控任务", "服务停止时异常", ex);
            }
        }

        protected override void OnShutdown()
        {
            OnStop();
            base.OnShutdown();
        }
    }
}
