using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.System
{
    /// <summary>
    /// 企业/项目基本信息。单租户部署，本表只保留一条记录，
    /// 用于登录页标题、Logo、页脚版权等展示。
    /// </summary>
    [Table("SYS_Company")]
    public class SYS_Company : AuditedEntityBase
    {
        /// <summary>企业全称</summary>
        [Required]
        [StringLength(100)]
        public string CompanyName { get; set; }

        /// <summary>系统简称，显示在浏览器标题栏</summary>
        [StringLength(50)]
        public string ShortName { get; set; }

        /// <summary>Logo 相对路径</summary>
        [StringLength(200)]
        public string Logo { get; set; }

        /// <summary>联系人</summary>
        [StringLength(50)]
        public string Contact { get; set; }

        /// <summary>联系电话</summary>
        [StringLength(30)]
        public string Phone { get; set; }

        /// <summary>地址</summary>
        [StringLength(200)]
        public string Address { get; set; }

        /// <summary>备注</summary>
        [StringLength(500)]
        public string Remark { get; set; }
    }
}
