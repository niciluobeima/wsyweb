using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 监测类型字典 —— 整套「监测类型可选」机制的根。
    /// 温度、湿度、PM2.5、噪音、CO2、各类气体都是这里的一行，
    /// 单位、小数位、默认上下限都在字典里定义一次，全局复用。
    /// </summary>
    [Table("MON_Type")]
    public class MON_Type : EntityBase
    {
        /// <summary>类型编码，唯一且不可改，如 temp / humi / pm25 / noise / co2 / h2s</summary>
        [Required]
        [StringLength(30)]
        public string TypeCode { get; set; }

        /// <summary>显示名称，如「温度」</summary>
        [Required]
        [StringLength(50)]
        public string TypeName { get; set; }

        /// <summary>单位，如 ℃ / %RH / μg/m³ / dB / ppm</summary>
        [StringLength(20)]
        public string Unit { get; set; }

        /// <summary>1 数值型 / 2 开关量</summary>
        public int DataType { get; set; }

        /// <summary>展示小数位数，0~4</summary>
        public int DecimalDigits { get; set; }

        /// <summary>默认下限（设备未单独设置阈值时用它）</summary>
        public decimal? DefaultMin { get; set; }

        /// <summary>默认上限</summary>
        public decimal? DefaultMax { get; set; }

        /// <summary>图标（Bootstrap Icons 类名）</summary>
        [StringLength(50)]
        public string Icon { get; set; }

        /// <summary>展示排序</summary>
        public int Sort { get; set; }

        /// <summary>1 启用 / 0 停用。停用后新建设备时选不到，但历史数据仍可查</summary>
        public int Status { get; set; }

        [StringLength(300)]
        public string Remark { get; set; }
    }

    /// <summary>
    /// 区域/车间。设备按区域分组，便于列表筛选和小程序分类展示。
    /// </summary>
    [Table("MON_Area")]
    public class MON_Area : AuditedEntityBase
    {
        [Required]
        [StringLength(50)]
        public string AreaName { get; set; }

        /// <summary>区域编码，如 A / B / 一车间</summary>
        [StringLength(30)]
        public string AreaCode { get; set; }

        public int Sort { get; set; }

        /// <summary>1 启用 / 0 停用</summary>
        public int Status { get; set; }

        [StringLength(300)]
        public string Remark { get; set; }
    }
}
