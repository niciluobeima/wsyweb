using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 设备型号/产品类型，如「温湿度一体机」「四合一气体探测器」。
    /// 建型号时勾选这个型号能测哪些监测类型，建设备时选型号就会自动带出候选指标。
    /// </summary>
    [Table("MON_DeviceType")]
    public class MON_DeviceType : AuditedEntityBase
    {
        [Required]
        [StringLength(50)]
        public string TypeName { get; set; }

        /// <summary>型号，如 WSY-TH200</summary>
        [StringLength(50)]
        public string Model { get; set; }

        /// <summary>品牌/厂商</summary>
        [StringLength(50)]
        public string Brand { get; set; }

        /// <summary>1 启用 / 0 停用</summary>
        public int Status { get; set; }

        [StringLength(300)]
        public string Remark { get; set; }

        /// <summary>可测类型名摘要（页面展示用，不入库）</summary>
        [NotMapped]
        public string TypeNames { get; set; }
    }

    /// <summary>
    /// 型号可支持的监测类型（多对多）。这是「监测类型可选择」的范围来源。
    /// </summary>
    [Table("MON_DeviceType_Type")]
    public class MON_DeviceType_Type : EntityBase
    {
        public int DeviceTypeId { get; set; }

        public int MonTypeId { get; set; }

        public int Sort { get; set; }
    }

    /// <summary>
    /// 设备（对应现场一个采集箱/一台探测器）。
    /// DeviceNo 就是传感器上报报文里的 BN 箱号。
    /// </summary>
    [Table("MON_Device")]
    public class MON_Device : AuditedEntityBase
    {
        /// <summary>设备编号 = 上报报文中的 BN，唯一</summary>
        [Required]
        [StringLength(30)]
        public string DeviceNo { get; set; }

        /// <summary>设备名称，如「一车间东侧温湿度」</summary>
        [Required]
        [StringLength(50)]
        public string DeviceName { get; set; }

        /// <summary>所属型号</summary>
        public int DeviceTypeId { get; set; }

        /// <summary>所属区域</summary>
        public int? AreaId { get; set; }

        /// <summary>安装位置描述</summary>
        [StringLength(200)]
        public string InstallAddress { get; set; }

        /// <summary>经度（小程序地图用）</summary>
        public decimal? Longitude { get; set; }

        /// <summary>纬度</summary>
        public decimal? Latitude { get; set; }

        /// <summary>安装日期</summary>
        public DateTime? InstallDate { get; set; }

        /// <summary>
        /// 设定的上报周期（秒）—— 软件（上位机）给这台设备设的，null 表示用设备出厂设置。
        /// 注意：这一列只是「设定值」，要真正改变设备行为需要下发通道（Modbus 写保持寄存器），
        /// 下发通道做好之前它只是一条配置记录。
        /// </summary>
        public int? UploadIntervalSeconds { get; set; }

        /// <summary>
        /// 实测上报周期（秒）—— 采集服务按设备实际到达间隔自动测算，只读。
        /// 用来核对「设定值到底生效没有」：设定 30 秒但实测 6 秒，说明设备还在按老周期报。
        /// </summary>
        public int? MeasuredIntervalSeconds { get; set; }

        /// <summary>1 启用 / 0 停用</summary>
        public int Status { get; set; }

        /// <summary>1 在线 / 0 离线，由定时任务按 LastDataTime 刷新</summary>
        public int OnlineStatus { get; set; }

        /// <summary>最后一次收到数据的时间</summary>
        public DateTime? LastDataTime { get; set; }

        [StringLength(300)]
        public string Remark { get; set; }
    }

    /// <summary>
    /// 设备实际启用的监测类型 + 该设备的专属阈值。
    /// 这是「监测类型可选择」的第二层：同型号设备，可以只启用其中几项。
    /// 阈值留空表示沿用 MON_Type 的默认上下限。
    /// </summary>
    [Table("MON_Device_Type")]
    public class MON_Device_Type : EntityBase
    {
        public int DeviceId { get; set; }

        public int MonTypeId { get; set; }

        /// <summary>本设备下限，null 表示用字典默认值</summary>
        public decimal? MinValue { get; set; }

        /// <summary>本设备上限，null 表示用字典默认值</summary>
        public decimal? MaxValue { get; set; }

        /// <summary>true 参与报警判断；false 只采集不报警</summary>
        public bool AlarmEnabled { get; set; }

        /// <summary>
        /// 补偿值：实际值 = 采集值 + 本值。用于传感器校准，
        /// 比如表显示偏高 0.5 就填 -0.5。null 或 0 表示不补偿。
        /// </summary>
        [Column("OffsetValue")]
        public decimal? Offset { get; set; }

        /// <summary>展示排序</summary>
        public int Sort { get; set; }
    }
}
