using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 报警记录。由采集接口（实时判断）或定时任务（补偿扫描）写入。
    /// 同设备同指标在抑制窗口内不重复产生报警，避免刷屏。
    /// </summary>
    [Table("MON_Alarm")]
    public class MON_Alarm : EntityBase
    {
        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>触发报警时的实测值</summary>
        public decimal AlarmValue { get; set; }

        /// <summary>当时的阈值下限（留档，便于事后解释）</summary>
        public decimal? MinValue { get; set; }

        /// <summary>当时的阈值上限</summary>
        public decimal? MaxValue { get; set; }

        /// <summary>1 提示 / 2 警告 / 3 严重</summary>
        public int AlarmLevel { get; set; }

        /// <summary>报警描述，如「温度 32.5℃ 超过上限 30℃」</summary>
        [StringLength(300)]
        public string AlarmContent { get; set; }

        /// <summary>报警发生时间</summary>
        public DateTime AlarmTime { get; set; }

        /// <summary>
        /// 0 未处理 / 1 已处理（人工确认）/ 2 已忽略 / 3 已恢复（系统自动）
        ///
        /// 3 与 1 分开是有意的：统计上要能区分「人去确认过」和「系统看数值回来了自动关的」。
        /// 推送扫描只看 0，所以置 3 之后自然就停止向上级升级。
        /// </summary>
        public int Status { get; set; }

        public int? HandleUserId { get; set; }

        [StringLength(50)]
        public string HandleUserName { get; set; }

        public DateTime? HandleTime { get; set; }

        [StringLength(300)]
        public string HandleRemark { get; set; }

        /// <summary>恢复正常的时间（系统自动恢复时写入，人工处理时为空）</summary>
        public DateTime? RecoverTime { get; set; }

        /// <summary>判定恢复时的实测值</summary>
        public decimal? RecoverValue { get; set; }

        /// <summary>
        /// 连续正常读数的次数。用于防抖：数值贴着阈值抖动时，
        /// 要连续 N 次都在范围内才真正恢复，中间只要再超限就归零重数。
        /// </summary>
        public int NormalCount { get; set; }

        /// <summary>推送状态：0 待推送 / 1 成功 / 2 失败 / 3 当前层级无人可推</summary>
        public int PushStatus { get; set; }

        /// <summary>已经推送到哪个层级（SYS_AlertLevel.Id），null 表示还没推过</summary>
        public int? NotifyLevelId { get; set; }

        /// <summary>本级推送时间，升级间隔从这里开始算</summary>
        public DateTime? NotifyTime { get; set; }
    }

    /// <summary>
    /// 推送日志。每条报警推给谁、成功没有、失败原因都留痕，
    /// 用户反映「没收到报警」时先查这张表。
    /// </summary>
    [Table("MON_PushLog")]
    public class MON_PushLog : EntityBase
    {
        public int AlarmId { get; set; }

        public int? UserId { get; set; }

        [StringLength(64)]
        public string OpenId { get; set; }

        /// <summary>1 小程序订阅消息 / 2 企业微信机器人 / 0 站内</summary>
        public int Channel { get; set; }

        /// <summary>0 待推送 / 1 成功 / 2 失败 / 3 跳过</summary>
        public int Status { get; set; }

        [StringLength(500)]
        public string Message { get; set; }

        public DateTime CreateTime { get; set; }
    }

    /// <summary>
    /// 小程序订阅消息授权余量。
    /// 微信「一次性订阅」是授权一次只能推一条，所以要记剩余次数，
    /// 用户每点一次「允许」就 +1，推送成功 -1。
    /// </summary>
    [Table("MON_Subscriber")]
    public class MON_Subscriber : EntityBase
    {
        public int UserId { get; set; }

        [Required]
        [StringLength(64)]
        public string OpenId { get; set; }

        /// <summary>订阅消息模板 Id</summary>
        [StringLength(100)]
        public string TemplateId { get; set; }

        /// <summary>剩余可推送次数</summary>
        public int RemainCount { get; set; }

        public DateTime UpdateTime { get; set; }
    }
}
