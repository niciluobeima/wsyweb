using System;
using System.Collections.Generic;

namespace Wsy.Common.DtoModel
{
    /// <summary>某个指标在某台设备上的实时读数（含阈值与超限标记）。</summary>
    public class RealtimeItemView
    {
        public int MonTypeId { get; set; }

        public string TypeName { get; set; }

        public string Unit { get; set; }

        public int DecimalDigits { get; set; }

        public string Icon { get; set; }

        public decimal? Value { get; set; }

        public DateTime? CollectTime { get; set; }

        public decimal? MinValue { get; set; }

        public decimal? MaxValue { get; set; }

        /// <summary>true 表示当前值已越界，页面标红</summary>
        public bool IsAlarm { get; set; }

        /// <summary>true 表示这个读数是人工改过的（已锁定），传感器上报不会覆盖</summary>
        public bool IsManual { get; set; }

        /// <summary>格式化后的显示值，如 "26.4"</summary>
        public string DisplayValue
        {
            get
            {
                if (!Value.HasValue) return "--";
                int digits = DecimalDigits < 0 ? 0 : (DecimalDigits > 4 ? 4 : DecimalDigits);
                return Value.Value.ToString("F" + digits);
            }
        }
    }

    /// <summary>设备实时卡片：一台设备 + 它的全部指标读数。</summary>
    public class DeviceRealtimeView
    {
        public int DeviceId { get; set; }

        public string DeviceNo { get; set; }

        public string DeviceName { get; set; }

        public string AreaName { get; set; }

        public string DeviceTypeName { get; set; }

        public string InstallAddress { get; set; }

        public int OnlineStatus { get; set; }

        public DateTime? LastDataTime { get; set; }

        public int AlarmCount { get; set; }

        /// <summary>软件设定的上报周期（秒）</summary>
        public int? UploadIntervalSeconds { get; set; }

        /// <summary>实测上报周期（秒），采集服务自动测算，人工值按它决定保持多久</summary>
        public int? MeasuredIntervalSeconds { get; set; }

        public List<RealtimeItemView> Items { get; set; }

        public DeviceRealtimeView()
        {
            Items = new List<RealtimeItemView>();
        }
    }

    /// <summary>设备列表行。</summary>
    public class DeviceListView
    {
        public int Id { get; set; }

        public string DeviceNo { get; set; }

        public string DeviceName { get; set; }

        public string DeviceTypeName { get; set; }

        public string AreaName { get; set; }

        public string InstallAddress { get; set; }

        public int Status { get; set; }

        public int OnlineStatus { get; set; }

        public DateTime? LastDataTime { get; set; }

        public DateTime? InstallDate { get; set; }

        /// <summary>已启用的指标名，逗号拼起来的摘要</summary>
        public string TypeNames { get; set; }

        public string Remark { get; set; }
    }

    /// <summary>报警列表行。</summary>
    public class AlarmListView
    {
        public int Id { get; set; }

        public int DeviceId { get; set; }

        public string DeviceName { get; set; }

        public string DeviceNo { get; set; }

        public string AreaName { get; set; }

        public string TypeName { get; set; }

        public string Unit { get; set; }

        public decimal AlarmValue { get; set; }

        public decimal? MinValue { get; set; }

        public decimal? MaxValue { get; set; }

        public int AlarmLevel { get; set; }

        public string AlarmContent { get; set; }

        public DateTime AlarmTime { get; set; }

        public int Status { get; set; }

        public string HandleUserName { get; set; }

        public DateTime? HandleTime { get; set; }

        public string HandleRemark { get; set; }

        /// <summary>系统自动恢复的时间（Status=3 时才有值）</summary>
        public DateTime? RecoverTime { get; set; }

        /// <summary>判定恢复时的实测值</summary>
        public decimal? RecoverValue { get; set; }

        public int PushStatus { get; set; }

        /// <summary>已推送到的层级名称，空表示还没推过</summary>
        public string NotifyLevelName { get; set; }

        /// <summary>本级推送时间</summary>
        public DateTime? NotifyTime { get; set; }
    }

    /// <summary>历史数据行。</summary>
    public class DataHistoryView
    {        public long Id { get; set; }

        public int DeviceId { get; set; }

        public string DeviceName { get; set; }

        public string TypeName { get; set; }

        public string Unit { get; set; }

        /// <summary>该指标的小数位，前端按它格式化，避免显示成 25.300</summary>
        public int DecimalDigits { get; set; }

        public decimal Value { get; set; }

        public DateTime CollectTime { get; set; }
    }

    /// <summary>首页/小程序概览统计。</summary>
    public class OverviewStatView
    {
        public int DeviceTotal { get; set; }

        public int DeviceOnline { get; set; }

        public int AlarmToday { get; set; }

        public int AlarmUnhandled { get; set; }

        public int TypeTotal { get; set; }

        public int AreaTotal { get; set; }

        /// <summary>在线率百分比，0~100，保留一位小数</summary>
        public decimal OnlineRate
        {
            get
            {
                if (DeviceTotal <= 0) return 0;
                return Math.Round(DeviceOnline * 100m / DeviceTotal, 1);
            }
        }
    }


    /// <summary>历史数据聚合行：按小时或按天求均值、极值、条数。</summary>
    public class DataAggregateView
    {
        /// <summary>时间桶，如 2026-11-07 09:00 或 2026-11-07</summary>
        public string Bucket { get; set; }

        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>指标名（查询时联表带出，前端不用再查字典）</summary>
        public string TypeName { get; set; }

        public string Unit { get; set; }

        public int DecimalDigits { get; set; }

        public decimal AvgValue { get; set; }

        public decimal MinValue { get; set; }

        public decimal MaxValue { get; set; }

        /// <summary>该桶内原始数据条数，用来看采样是否完整（条数异常少说明设备掉过线）</summary>
        public int Cnt { get; set; }
    }


    /// <summary>
    /// 达标率行：某设备某指标在一个周期（日/月/年）内的采样数与达标数。
    /// 阈值来自 MON_Device_Type 双限，没配则用 MON_Type 默认上下限；
    /// 两侧都没配的指标不参与统计，不会出现在结果里。
    /// </summary>
    public class ComplianceRateView
    {
        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>1 日 / 2 月 / 3 年</summary>
        public int PeriodType { get; set; }

        /// <summary>周期标识：日 2026-11-13 / 月 2026-11 / 年 2026</summary>
        public string PeriodKey { get; set; }

        /// <summary>指标名</summary>
        public string TypeName { get; set; }

        public string Unit { get; set; }

        public int DecimalDigits { get; set; }

        /// <summary>参与统计的采样条数</summary>
        public int TotalCount { get; set; }

        /// <summary>达标条数</summary>
        public int OkCount { get; set; }

        /// <summary>未达标条数</summary>
        public int NgCount
        {
            get { return TotalCount > OkCount ? TotalCount - OkCount : 0; }
        }

        /// <summary>达标率百分比，0~100，保留两位小数</summary>
        public decimal Rate
        {
            get
            {
                if (TotalCount <= 0) return 0;
                return Math.Round(OkCount * 100m / TotalCount, 2);
            }
        }
    }


    /// <summary>推送日志行（联表带出报警内容、设备名、接收人）。</summary>
    public class PushLogView
    {
        public int Id { get; set; }

        public int AlarmId { get; set; }

        public int? UserId { get; set; }

        public string UserName { get; set; }

        public string OpenId { get; set; }

        /// <summary>1 小程序订阅消息 / 2 企业微信 / 0 站内</summary>
        public int Channel { get; set; }

        /// <summary>0 待推送 / 1 成功 / 2 失败 / 3 跳过</summary>
        public int Status { get; set; }

        public string Message { get; set; }

        public DateTime CreateTime { get; set; }

        /// <summary>报警内容摘要，便于对照是哪条报警</summary>
        public string AlarmContent { get; set; }

        public string DeviceName { get; set; }
    }

    /// <summary>数据修改记录行（联表带出设备名、指标名）。</summary>
    public class DataEditLogView
    {
        public int Id { get; set; }

        public string TableName { get; set; }

        public int DeviceId { get; set; }

        public string DeviceName { get; set; }

        public string TypeName { get; set; }

        public DateTime CollectTime { get; set; }

        public decimal? OldValue { get; set; }

        public decimal? NewValue { get; set; }

        public string EditReason { get; set; }

        public string OperatorName { get; set; }

        public string OperatorIp { get; set; }

        public DateTime EditTime { get; set; }
    }

    /// <summary>设备在线状态变更记录（只增不改）。</summary>
    /// <summary>在线记录查询结果：汇总 + 每日分布 + 明细事件。</summary>
    public class OnlineRecordView
    {
        public int DeviceId { get; set; }

        public string DeviceName { get; set; }

        public DateTime BeginTime { get; set; }

        public DateTime EndTime { get; set; }

        /// <summary>
        /// 实际统计起点。区间起点前没有任何状态记录、且区间内第一条是「上线」时，
        /// 会挪到第一条记录的时间——那之前的空白不是离线，是压根没记录，
        /// 算进去会让刚接入的设备显示成「离线 7 天、在线率 0%」。
        /// </summary>
        public DateTime StatBeginTime { get; set; }

        /// <summary>在线率百分比，0~100，保留一位小数</summary>
        public decimal OnlineRate { get; set; }

        /// <summary>区间内掉线次数</summary>
        public int OfflineCount { get; set; }

        /// <summary>区间内累计离线时长（秒）</summary>
        public int OfflineSeconds { get; set; }

        /// <summary>累计离线时长的可读文本，如「2 小时 14 分」</summary>
        public string OfflineText { get; set; }

        /// <summary>
        /// 记录与实际状态不一致：最后一条变更记录和设备当前状态对不上。
        /// 典型原因是巡检任务没在跑（掉线那次没被记下来），页面要提示用户去查。
        /// </summary>
        public bool StatusMismatch { get; set; }

        /// <summary>最后一条变更记录的时间与状态描述，用于提示文案</summary>
        public string LastChangeText { get; set; }

        /// <summary>
        /// 整个区间一条变更记录都没有（系统刚启用、或记录被清理过）。
        /// 这时不能拿「当前状态」去推算 100% 或 0%，页面直接说明无法统计。
        /// </summary>
        public bool NoRecords { get; set; }

        public List<OnlineDailyView> Daily { get; set; }

        public List<OnlineEventView> Events { get; set; }
    }

    /// <summary>
    /// 在线记录总览：一台设备一行。
    /// 原来页面只能选一台设备看，26 台设备要逐个点才知道谁在掉线，
    /// 这张表把所有设备排在一起，按在线率从差到好排序，一眼看出问题设备。
    /// </summary>
    public class DeviceOnlineSummaryView
    {
        public int DeviceId { get; set; }

        public string DeviceName { get; set; }

        public string DeviceNo { get; set; }

        public string AreaName { get; set; }

        /// <summary>设备当前状态：1 在线、0 离线</summary>
        public int OnlineStatus { get; set; }

        /// <summary>区间在线率 0~100，保留一位小数</summary>
        public decimal OnlineRate { get; set; }

        /// <summary>区间内掉线次数</summary>
        public int OfflineCount { get; set; }

        /// <summary>区间内累计离线秒数</summary>
        public int OfflineSeconds { get; set; }

        /// <summary>累计离线时长的可读文本</summary>
        public string OfflineText { get; set; }

        /// <summary>区间内最近一次掉线的时间，没掉过线则为空</summary>
        public DateTime? LastOfflineTime { get; set; }

        /// <summary>实际统计起点，含义同 OnlineRecordView.StatBeginTime</summary>
        public DateTime StatBeginTime { get; set; }

        /// <summary>
        /// 区间内一条状态记录都没有（新设备或记录被清理）。
        /// 这种情况不能算成 100% 或 0%，页面显示「无记录」。
        /// </summary>
        public bool NoRecords { get; set; }
    }

    /// <summary>在线记录：按天汇总，用于画每日在线率条。</summary>
    public class OnlineDailyView    {
        /// <summary>日期，MM-dd</summary>
        public string Date { get; set; }

        public decimal OnlineRate { get; set; }

        /// <summary>当天掉线次数</summary>
        public int OfflineCount { get; set; }

        /// <summary>当天累计离线秒数</summary>
        public int OfflineSeconds { get; set; }
    }

    /// <summary>在线记录：一条状态变更事件。</summary>
    public class OnlineEventView
    {
        public DateTime Time { get; set; }

        /// <summary>1 上线 / 0 离线</summary>
        public int Status { get; set; }

        /// <summary>该状态持续了多少秒（最后一条到查询结束时间为准）</summary>
        public int DurationSeconds { get; set; }

        public string DurationText { get; set; }
    }
}
