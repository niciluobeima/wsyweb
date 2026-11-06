using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.System
{
    /// <summary>
    /// 菜单/权限节点。MenuType=1 是左侧可见菜单，MenuType=2 是按钮级操作权限。
    /// 两者存在同一棵树里，页面用 PermissionCode 判断按钮显不显示。
    /// </summary>
    [Table("SYS_Menu")]
    public class SYS_Menu : EntityBase
    {
        /// <summary>父节点 Id，0 表示顶级</summary>
        public int ParentId { get; set; }

        /// <summary>菜单名称</summary>
        [Required]
        [StringLength(50)]
        public string MenuName { get; set; }

        /// <summary>链接地址，按钮节点可为空</summary>
        [StringLength(200)]
        public string Url { get; set; }

        /// <summary>Bootstrap Icons 类名，如 bi-cpu</summary>
        [StringLength(50)]
        public string Icon { get; set; }

        /// <summary>同级排序，小的在前</summary>
        public int Sort { get; set; }

        /// <summary>1 菜单 / 2 按钮</summary>
        public int MenuType { get; set; }

        /// <summary>权限编码，如 device:add。代码里用 HasPermission("device:add") 判断</summary>
        [StringLength(100)]
        public string PermissionCode { get; set; }

        /// <summary>1 启用 / 0 停用</summary>
        public int Status { get; set; }

        [StringLength(200)]
        public string Remark { get; set; }
    }

    /// <summary>
    /// 角色-菜单/权限关联。
    /// </summary>
    [Table("SYS_Role_Menu")]
    public class SYS_Role_Menu : EntityBase
    {
        public int RoleId { get; set; }

        public int MenuId { get; set; }
    }

    /// <summary>
    /// 系统参数表。推送开关、小程序 AppId、阈值默认值这类可调项都放这里，
    /// 改配置不用改代码、不用重启。
    /// </summary>
    [Table("SYS_Config")]
    public class SYS_Config : EntityBase
    {
        [Required]
        [StringLength(100)]
        public string ConfigKey { get; set; }

        [StringLength(2000)]
        public string ConfigValue { get; set; }

        [StringLength(200)]
        public string Remark { get; set; }

        public DateTime UpdateTime { get; set; }
    }
}
