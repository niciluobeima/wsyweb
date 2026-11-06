using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.System
{
    /// <summary>
    /// 报警推送层级。按 SortOrder 从小到大逐级升级：
    /// 本级超时未确认就推给下一级，最后一层 EscalateMinutes 填 0 表示不再升级。
    /// 层级数量不固定，现场要加几层就加几行。
    /// </summary>
    [Table("SYS_AlertLevel")]
    public class SYS_AlertLevel : EntityBase
    {
        /// <summary>层级名称，如「工作人员」「管理层」「领导层」</summary>
        [Required]
        [StringLength(50)]
        public string LevelName { get; set; }

        /// <summary>顺序号，越小越先收到报警</summary>
        public int SortOrder { get; set; }

        /// <summary>
        /// 本级超时分钟数：超过这个时间还没确认，就升级到下一级。
        /// 0 表示本级是最后一层，不再升级。
        /// </summary>
        public int EscalateMinutes { get; set; }

        /// <summary>本级的报警是否同时发短信</summary>
        public bool NotifySms { get; set; }

        /// <summary>是否启用。停用后该层级的人不再收到报警</summary>
        public bool Enabled { get; set; }

        [StringLength(200)]
        public string Remark { get; set; }

        public DateTime CreateTime { get; set; }
    }
}
