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

        /// <summary>
        /// 密码散列（SHA256，见 SecurityHelper）。
        /// 可以为空 —— 一线人员只在微信小程序里用手机号登录，不需要后台账号密码。
        /// </summary>
        [StringLength(64)]
        public string PasswordHash { get; set; }

        /// <summary>真实姓名</summary>
        [StringLength(50)]
        public string RealName { get; set; }

        /// <summary>手机号。小程序手机号快捷验证按这个字段匹配人，必须唯一</summary>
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
        /// <summary>
        /// 创建时间。后台建号时写入，小程序首次登录自动建号时也写入。
        /// 老用户为 NULL（历史数据没有这个值，编个假的反而误导），页面显示「—」。
        /// </summary>
        public DateTime? CreateTime { get; set; }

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
        /// 是否允许登录 Web 后台。1 允许 / 0 仅小程序。
        /// 一线人员设 0：只能在微信小程序里用手机号登录，登录不了管理后台。
        /// </summary>
        public bool AllowWebLogin { get; set; }

        /// <summary>
        /// 小程序绑定码。管理员在后台生成一个 6 位数字，工人小程序里输入即可绑定微信。
        /// 用一次就清空；手机号授权走不通（没开通快捷验证、老年机等）时的兜底方案。
        /// </summary>
        [StringLength(12)]
        public string BindCode { get; set; }

        /// <summary>绑定码过期时间，默认生成后 24 小时</summary>
        public DateTime? BindCodeExpire { get; set; }

        /// <summary>
        /// 角色名摘要（只在页面展示用，不入库）。
        /// 用 NotMapped 而不是静态字典，避免并发请求互相覆盖。
        /// </summary>
        [NotMapped]
        public string RoleNames { get; set; }

        /// <summary>
        /// 报警层级名称（只在页面展示用，不入库）。
        /// 空表示没挂层级 —— 这个人收不到任何报警推送。
        /// </summary>
        [NotMapped]
        public string AlertLevelName { get; set; }

        /// <summary>是否已绑定微信小程序（OpenId 非空），页面显示绑定状态用</summary>
        [NotMapped]
        public bool MiniBound
        {
            get { return !string.IsNullOrEmpty(OpenId); }
        }
    }
}
