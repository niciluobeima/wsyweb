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

        /// <summary>数据修改记录（谁改了什么值、为什么改）。</summary>
        List<DataEditLogView> GetDataEditLogs(DateTime begin, int take);

        /// <summary>按当前筛选条件统计历史行数（导出前提示用）。</summary>
        int CountHistory(DataQuery query);

        /// <summary>按小时/天聚合统计（日报月报用），GroupBy 为 hour 或 day。</summary>
        List<DataAggregateView> GetAggregatedHistory(DataQuery query);

        /// <summary>达标率（日/月/年），数据由作业预统计，页面只查不算。</summary>
        List<ComplianceRateView> GetComplianceRates(ComplianceQuery query);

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
