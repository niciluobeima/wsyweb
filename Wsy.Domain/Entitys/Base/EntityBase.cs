using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wsy.Domain.Entitys.Base
{
    /// <summary>
    /// 所有实体的公共基类。Id 由 SQL Server 自增（IDENTITY）生成。
    /// </summary>
    public abstract class EntityBase
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
    }

    /// <summary>
    /// 带创建/更新时间与操作人的实体基类。
    /// </summary>
    public abstract class AuditedEntityBase : EntityBase
    {
        /// <summary>创建时间</summary>
        public DateTime CreateTime { get; set; }

        /// <summary>最后更新时间</summary>
        public DateTime? UpdateTime { get; set; }

        /// <summary>创建人 Id</summary>
        public int? CreateUserId { get; set; }

        /// <summary>最后更新人 Id</summary>
        public int? UpdateUserId { get; set; }
    }
}
