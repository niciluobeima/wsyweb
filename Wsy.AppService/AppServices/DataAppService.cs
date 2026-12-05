using System;
using System.Collections.Generic;
using System.Linq;
using Wsy.AppService.IAppServices;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Infrastructure.DBUtility;
using Wsy.Infrastructure.Repositories.Monitor;

namespace Wsy.AppService.AppServices
{
    /// <summary>历史数据查询与导出。</summary>
    public class DataAppService : IDataAppService
    {
        private readonly WsyContext _db;
        private readonly MonRepository _mon;

        public DataAppService(WsyContext db)
        {
            _db = db;
            _mon = new MonRepository(db);
        }

        public PagedResult<DataHistoryView> GetHistory(DataQuery query)
        {
            if (query == null || query.DeviceId <= 0)
            {
                return new PagedResult<DataHistoryView>();
            }

            // 不传时间默认看最近 24 小时，避免误查全表
            if (!query.BeginTime.HasValue) query.BeginTime = DateTime.Now.AddDays(-1);
            if (!query.EndTime.HasValue) query.EndTime = DateTime.Now;

            return _mon.GetHistory(query);
        }

        public List<DataEditLogView> GetDataEditLogs(DateTime begin, int take)
        {
            return _mon.GetDataEditLogs(begin, take);
        }

        public int CountHistory(DataQuery query)
        {
            if (query == null || query.DeviceId <= 0) return 0;

            return _mon.CountHistory(query);
        }

        public List<DataAggregateView> GetAggregatedHistory(DataQuery query)
        {
            if (query == null || query.DeviceId <= 0) return new List<DataAggregateView>();

            if (!query.BeginTime.HasValue) query.BeginTime = DateTime.Now.AddDays(-1);
            if (!query.EndTime.HasValue) query.EndTime = DateTime.Now;

            // 没指定粒度就默认按小时
            if (!query.IsAggregated) query.GroupBy = "hour";

            return _mon.GetAggregatedHistory(query);
        }

        public List<DataHistoryView> GetHistoryForExport(DataQuery query, int maxRows)
        {
            if (query == null || query.DeviceId <= 0)
            {
                return new List<DataHistoryView>();
            }

            // 与分页查询同一套默认值，导出结果和页面看到的范围一致
            if (!query.BeginTime.HasValue) query.BeginTime = DateTime.Now.AddDays(-1);
            if (!query.EndTime.HasValue) query.EndTime = DateTime.Now;

            return _mon.GetHistoryForExport(query, maxRows);
        }

        public List<ComplianceRateView> GetComplianceRates(ComplianceQuery query)
        {
            if (query == null || query.DeviceId <= 0) return new List<ComplianceRateView>();

            // 不传时间默认最近 30 天，和页面默认值保持一致
            if (!query.BeginTime.HasValue) query.BeginTime = DateTime.Today.AddDays(-29);
            if (!query.EndTime.HasValue) query.EndTime = DateTime.Today;

            return _mon.GetComplianceRates(query);
        }

    }

    /// <summary>报警查询与处理。</summary>
    public class AlarmAppService : IAlarmAppService
    {
        private readonly WsyContext _db;
        private readonly MonRepository _mon;

        public AlarmAppService(WsyContext db)
        {
            _db = db;
            _mon = new MonRepository(db);
        }

        public PagedResult<AlarmListView> GetAlarms(AlarmQuery query)
        {
            return _mon.GetAlarms(query ?? new AlarmQuery());
        }

        public List<AlarmListView> GetAlarmsForExport(AlarmQuery query, int maxRows)
        {
            return _mon.GetAlarmsForExport(query ?? new AlarmQuery(), maxRows);
        }

        public MON_Alarm GetAlarm(int id)
        {
            return _db.MON_Alarm.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public bool HandleAlarm(int alarmId, int status, int handleUserId, string handleUserName, string remark, out string message)
        {
            message = "";

            if (status != 1 && status != 2)
            {
                message = "处理状态不合法";
                return false;
            }

            var alarm = _db.MON_Alarm.Find(alarmId);
            if (alarm == null)
            {
                message = "报警记录不存在";
                return false;
            }

            if (alarm.Status != 0)
            {
                message = alarm.Status == 3
                    ? "该报警已自动恢复（数值已回到正常范围），无需处理"
                    : "该报警已处理过了";
                return false;
            }

            alarm.Status = status;
            alarm.HandleUserId = handleUserId;
            alarm.HandleUserName = handleUserName;
            alarm.HandleTime = DateTime.Now;
            alarm.HandleRemark = remark;
            _db.SaveChanges();

            message = status == 1 ? "已标记为处理完成" : "已忽略该报警";
            return true;
        }

        public int BatchHandle(int[] alarmIds, int status, int handleUserId, string handleUserName, string remark, out string message)
        {
            message = "";

            if (alarmIds == null || alarmIds.Length == 0)
            {
                message = "请先勾选要处理的报警";
                return 0;
            }

            if (status != 1 && status != 2)
            {
                message = "处理状态不合法";
                return 0;
            }

            var list = _db.MON_Alarm.Where(x => alarmIds.Contains(x.Id) && x.Status == 0).ToList();
            if (list.Count == 0)
            {
                message = "勾选的报警都已处理过";
                return 0;
            }

            var now = DateTime.Now;
            foreach (var alarm in list)
            {
                alarm.Status = status;
                alarm.HandleUserId = handleUserId;
                alarm.HandleUserName = handleUserName;
                alarm.HandleTime = now;
                alarm.HandleRemark = remark;
            }
            _db.SaveChanges();

            message = "已处理 " + list.Count + " 条";
            return list.Count;
        }

        public int GetUnhandledCount()
        {
            return _mon.GetUnhandledAlarmCount();
        }
    }
}
