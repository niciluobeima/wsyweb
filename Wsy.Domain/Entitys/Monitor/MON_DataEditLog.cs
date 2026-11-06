using System;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 数据修改审计日志。母账户改了实时值或历史值，都会在这里留一条：
    /// 改的哪张表、哪台设备、哪个指标、哪个时间点、原值多少、新值多少、谁改的、为什么改。
    /// 这张表只增不改，任何入口都不提供删除。
    /// </summary>
    [Table("MON_DataEditLog")]
    public class MON_DataEditLog : EntityBase
    {
        /// <summary>被修改的表名：MON_Data（实时）或 MON_DataHistory（历史）</summary>
        public string TableName { get; set; }

        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>被改数据点的采集时间</summary>
        public DateTime CollectTime { get; set; }

        /// <summary>修改前的值，第一次改时才有意义</summary>
        public decimal? OldValue { get; set; }

        /// <summary>修改后的值</summary>
        public decimal? NewValue { get; set; }

        /// <summary>修改原因，必填，用于事后追溯</summary>
        public string EditReason { get; set; }

        public int? OperatorId { get; set; }

        public string OperatorName { get; set; }

        public string OperatorIp { get; set; }

        public DateTime EditTime { get; set; }
    }
}
