using System.Collections.Generic;

namespace Wsy.Common.DtoModel
{
    /// <summary>
    /// 批量改阈值的输入：勾选多台设备 + 一套阈值。
    /// 只更新这些设备「已启用该指标」的那些行，没启用的跳过并在结果里报出来。
    /// </summary>
    public class BatchThresholdInput
    {
        /// <summary>勾选的设备 Id</summary>
        public int[] DeviceIds { get; set; }

        /// <summary>要改的监测指标 Id</summary>
        public int MonTypeId { get; set; }

        /// <summary>为 null 表示这一项不改</summary>
        public decimal? MinValue { get; set; }

        public decimal? MaxValue { get; set; }

        /// <summary>补偿值</summary>
        public decimal? Offset { get; set; }

        /// <summary>null 表示不改报警开关</summary>
        public bool? AlarmEnabled { get; set; }
    }

    /// <summary>批量改阈值的结果。</summary>
    public class BatchThresholdResult
    {
        public BatchThresholdResult()
        {
            Skipped = new List<string>();
        }

        public bool Success { get; set; }

        public string Message { get; set; }

        /// <summary>实际更新的行数（设备数）</summary>
        public int Updated { get; set; }

        /// <summary>跳过的设备：编号 + 原因（未启用该指标）</summary>
        public List<string> Skipped { get; set; }
    }

    /// <summary>
    /// 「设备+指标」平铺行，导出和导入共用一套字段。
    /// 导入时：为 null 的字段表示「这一项不改」；设备不存在时 DeviceName / DeviceTypeName 必填。
    /// </summary>
    public class DeviceConfigRow
    {
        /// <summary>Excel 里的行号（从 2 开始，1 是表头），报错时用</summary>
        public int RowNo { get; set; }

        public string DeviceNo { get; set; }

        public string DeviceName { get; set; }

        public string DeviceTypeName { get; set; }

        public string AreaName { get; set; }

        public string InstallAddress { get; set; }

        /// <summary>指标编码，如 temp / humi / pressure（mon_type.TypeCode）</summary>
        public string TypeCode { get; set; }

        /// <summary>指标名称，与 TypeCode 二选一，优先按编码匹配</summary>
        public string TypeName { get; set; }

        public decimal? MinValue { get; set; }

        public decimal? MaxValue { get; set; }

        /// <summary>补偿值</summary>
        public decimal? Offset { get; set; }

        /// <summary>报警开关：true 开 / false 关 / null 不改</summary>
        public bool? AlarmEnabled { get; set; }

        /// <summary>软件设定的上报周期（秒）</summary>
        public int? UploadIntervalSeconds { get; set; }

        /// <summary>设备状态：1 启用 / 0 停用</summary>
        public int? Status { get; set; }
    }

    /// <summary>Excel 导入的结果。</summary>
    public class ImportDeviceResult
    {
        public ImportDeviceResult()
        {
            Errors = new List<string>();
        }

        public bool Success { get; set; }

        public string Message { get; set; }

        /// <summary>新建的设备数</summary>
        public int DeviceCreated { get; set; }

        /// <summary>更新的设备数</summary>
        public int DeviceUpdated { get; set; }

        /// <summary>写入的「设备+指标」配置行数</summary>
        public int ConfigRows { get; set; }

        /// <summary>逐行错误，格式「第 N 行：原因」；有任何一条都不会写库</summary>
        public List<string> Errors { get; set; }
    }
}
