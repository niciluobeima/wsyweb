using System;
using System.Collections.Generic;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;

namespace Wsy.AppService.IAppServices
{
    /// <summary>历史数据查询与导出。</summary>
    public interface IDataAppService
    {
        PagedResult<DataHistoryView> GetHistory(DataQuery query);

        /// <summary>导出用：不分页取历史明细，maxRows 封顶。</summary>
        List<DataHistoryView> GetHistoryForExport(DataQuery query, int maxRows);

        /// <summary>
        /// 修改一条历史数据并写审计日志。只有母账户（持有 data:edit 权限）能调用。
        /// id 是历史记录主键，优先按它定位（时间带毫秒、同秒可能多条，只靠时间会改错行）。
        /// 返回 false 时 message 里是原因；成功后 editLogId 是新插入的审计记录 Id。
        /// </summary>
        bool EditHistoryValue(long id, int deviceId, int monTypeId, DateTime collectTime, decimal newValue,
            string reason, int operatorId, string operatorName, string operatorIp,
            out string message, out long editLogId);
    }

    /// <summary>报警查询与处理。</summary>
    public interface IAlarmAppService
    {
        PagedResult<AlarmListView> GetAlarms(AlarmQuery query);

        /// <summary>导出用：不分页取报警记录，maxRows 封顶。</summary>
        List<AlarmListView> GetAlarmsForExport(AlarmQuery query, int maxRows);

        MON_Alarm GetAlarm(int id);

        /// <summary>处理单条报警。status=1 已处理，status=2 忽略。</summary>
        bool HandleAlarm(int alarmId, int status, int handleUserId, string handleUserName, string remark, out string message);

        /// <summary>批量处理。</summary>
        int BatchHandle(int[] alarmIds, int status, int handleUserId, string handleUserName, string remark, out string message);

        /// <summary>未处理报警条数（顶部红点用）。</summary>
        int GetUnhandledCount();
    }
}
