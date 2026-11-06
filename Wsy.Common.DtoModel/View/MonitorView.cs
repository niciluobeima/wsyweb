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

        public int PushStatus { get; set; }
    }

    /// <summary>历史数据行。</summary>
    public class DataHistoryView
    {
        public long Id { get; set; }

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
}
