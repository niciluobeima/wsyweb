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

        public bool EditHistoryValue(long id, int deviceId, int monTypeId, DateTime collectTime, decimal newValue,
            string reason, int operatorId, string operatorName, string operatorIp,
            out string message, out long editLogId)
        {
            message = "";
            editLogId = 0;

            if (deviceId <= 0 || monTypeId <= 0)
            {
                message = "设备或指标参数不正确";
                return false;
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                message = "必须填写修改原因，便于事后追溯";
                return false;
            }

            if (reason.Trim().Length > 200)
            {
                message = "修改原因不能超过 200 字";
                return false;
            }

            // 优先按主键定位：CollectTime 带毫秒（如 16:48:24.957），界面只能显示到秒，
            // 同秒还可能有多条别的记录，只靠时间匹配会找不到或改错行。
            MON_DataHistory target = null;

            if (id > 0)
            {
                target = _db.MON_DataHistory.FirstOrDefault(x => x.Id == id);
            }

            if (target == null)
            {
                // 兜底：按「设备 + 指标 + 这一秒内」找最早一条
                var from = collectTime;
                var to = collectTime.AddSeconds(1);
                target = _db.MON_DataHistory
                    .Where(x => x.DeviceId == deviceId && x.MonTypeId == monTypeId
                             && x.CollectTime >= from && x.CollectTime < to)
                    .OrderBy(x => x.CollectTime)
                    .FirstOrDefault();
            }

            if (target == null)
            {
                message = "没找到这条历史记录，可能已被清理，请刷新页面重试";
                return false;
            }

            // 用库里真实的值，不信任前端传来的
            deviceId = target.DeviceId;
            monTypeId = target.MonTypeId;
            collectTime = target.CollectTime;

            decimal oldValue = target.Value;

            if (oldValue == newValue)
            {
                message = "新值和原值一样，没有需要修改的";
                return false;
            }

            // 先写审计再改数据：万一改数据失败，日志留着也能看出有人在尝试
            var log = new MON_DataEditLog
            {
                TableName = "MON_DataHistory",
                DeviceId = deviceId,
                MonTypeId = monTypeId,
                CollectTime = collectTime,
                OldValue = oldValue,
                NewValue = newValue,
                EditReason = reason.Trim(),
                OperatorId = operatorId,
                OperatorName = operatorName,
                OperatorIp = operatorIp,
                EditTime = DateTime.Now
            };
            _db.MON_DataEditLog.Add(log);

            target.Value = newValue;

            _db.SaveChanges();

            editLogId = log.Id;
            message = "已修改：原值 " + oldValue + " → 新值 " + newValue;
            return true;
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
                message = "该报警已处理过了";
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
