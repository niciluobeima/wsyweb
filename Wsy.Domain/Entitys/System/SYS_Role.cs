using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.System
{
    /// <summary>
    /// 角色。权限的最小授予单位：用户挂角色，角色挂菜单/按钮。
    /// </summary>
    [Table("SYS_Role")]
    public class SYS_Role : AuditedEntityBase
    {
        /// <summary>角色名称，如「车间主任」</summary>
        [Required]
        [StringLength(50)]
        public string RoleName { get; set; }

        /// <summary>角色编码，程序里判断用，如 Admin / Operator</summary>
        [StringLength(50)]
        public string RoleCode { get; set; }

        /// <summary>显示排序</summary>
        public int Sort { get; set; }

        /// <summary>1 启用 / 0 禁用</summary>
        public int Status { get; set; }

        /// <summary>备注</summary>
        [StringLength(500)]
        public string Remark { get; set; }
    }

    /// <summary>
    /// 用户-角色关联。
    /// </summary>
    [Table("SYS_User_Role")]
    public class SYS_User_Role : EntityBase
    {
        public int UserId { get; set; }

        public int RoleId { get; set; }
    }

    /// <summary>
    /// 用户负责的设备。小程序里 L1 工作人员只看分配给自己的设备；
    /// L2/L3 不受限制（看全部）。没分配 = 看不到任何设备。
    /// </summary>
    [Table("SYS_User_Device")]
    public class SYS_User_Device : EntityBase
    {
        public int UserId { get; set; }

        public int DeviceId { get; set; }

        public DateTime CreateTime { get; set; }
    }

    /// <summary>
    /// 用户登录日志。成功失败的都记，便于排查「为什么登不上」。
    /// </summary>
    [Table("SYS_LoginLog")]
    public class SYS_LoginLog : EntityBase
    {
        public int? UserId { get; set; }

        [StringLength(50)]
        public string UserName { get; set; }

        public DateTime LoginTime { get; set; }

        [StringLength(50)]
        public string Ip { get; set; }

        [StringLength(300)]
        public string UserAgent { get; set; }

        /// <summary>true 成功 / false 失败</summary>
        public bool IsSuccess { get; set; }

        [StringLength(200)]
        public string Message { get; set; }
    }

    /// <summary>
    /// 操作日志。记录增删改这类有痕迹价值的行为。
    /// </summary>
    [Table("SYS_OperLog")]
    public class SYS_OperLog : EntityBase
    {
        public int? UserId { get; set; }

        [StringLength(50)]
        public string UserName { get; set; }

        /// <summary>模块名，如「设备管理」</summary>
        [StringLength(50)]
        public string Module { get; set; }

        /// <summary>动作，如「新增」「删除」</summary>
        [StringLength(50)]
        public string Action { get; set; }

        [StringLength(1000)]
        public string Content { get; set; }

        [StringLength(50)]
        public string Ip { get; set; }

        public DateTime CreateTime { get; set; }
    }
}
