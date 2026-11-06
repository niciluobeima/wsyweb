using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.System
{
    /// <summary>
    /// 系统用户。既用于后台登录，也用于小程序登录（OpenId 绑定）。
    /// </summary>
    [Table("SYS_User")]
    public class SYS_User : AuditedEntityBase
    {
        /// <summary>登录账号，唯一</summary>
        [Required]
        [StringLength(50)]
        public string UserName { get; set; }

        /// <summary>密码散列（SHA256，见 SecurityHelper）</summary>
        [Required]
        [StringLength(64)]
        public string PasswordHash { get; set; }

        /// <summary>真实姓名</summary>
        [StringLength(50)]
        public string RealName { get; set; }

        /// <summary>手机号，小程序首次绑定用</summary>
        [StringLength(20)]
        public string Phone { get; set; }

        /// <summary>邮箱</summary>
        [StringLength(100)]
        public string Email { get; set; }

        /// <summary>微信小程序 OpenId</summary>
        [StringLength(64)]
        public string OpenId { get; set; }

        /// <summary>1 启用 / 0 禁用</summary>
        public int Status { get; set; }

        /// <summary>最后登录时间</summary>
        public DateTime? LastLoginTime { get; set; }

        /// <summary>最后登录 IP</summary>
        [StringLength(50)]
        public string LastLoginIp { get; set; }

        /// <summary>备注</summary>
        [StringLength(500)]
        public string Remark { get; set; }

        /// <summary>
        /// 报警推送层级，对应 SYS_AlertLevel.Id。
        /// null 表示不接收报警推送。
        /// </summary>
        public int? AlertLevelId { get; set; }

        /// <summary>
        /// 角色名摘要（只在页面展示用，不入库）。
        /// 用 NotMapped 而不是静态字典，避免并发请求互相覆盖。
        /// </summary>
        [NotMapped]
        public string RoleNames { get; set; }
    }
}
