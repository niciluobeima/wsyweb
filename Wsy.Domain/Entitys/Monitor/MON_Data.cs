using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 实时数据表。每台设备每项指标只保留最新一条（唯一索引 DeviceId+MonTypeId），
    /// 页面和小程序读实时值只查这张表，所以永远很快。
    /// 定时任务定期把这里的数据搬到 History 并清理过期行。
    /// </summary>
    [Table("MON_Data")]
    public class MON_Data : EntityBase
    {
        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>最新采集值</summary>
        public decimal Value { get; set; }

        /// <summary>数据采集时间（以报文上报时间为准，不是入库时间）</summary>
        public DateTime CollectTime { get; set; }

        /// <summary>入库时间</summary>
        public DateTime UpdateTime { get; set; }

        /// <summary>
        /// 人工值标记。1 = 这一行是人工改过的，在设备一个上传周期内不被上报覆盖，
        /// 周期一到（下一次上报）自动清回 0 跟随实测。默认 0。
        /// </summary>
        public bool IsManual { get; set; }

        /// <summary>人工修改时间。采集服务用它算「是否已超过一个上传周期」</summary>
        public DateTime? ManualTime { get; set; }

        /// <summary>人工修改人（账号名）</summary>
        public string ManualBy { get; set; }
    }

    /// <summary>
    /// 历史数据表。数据量最大的表，Id 用 bigint，按设备+指标+时间建复合索引。
    /// </summary>
    [Table("MON_DataHistory")]
    public class MON_DataHistory
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        public decimal Value { get; set; }

        public DateTime CollectTime { get; set; }

        /// <summary>入库时间，用于清理任务按入库时间删旧数据</summary>
        public DateTime CreateTime { get; set; }
    }
}
