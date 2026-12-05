namespace Wsy.Api.Models;

/// <summary>
/// 传感器上报的单个数据点。兼容原系统报文：
///   { "BN": "1", "DT": "3", "V": 28.7 }
/// BN = 箱号（对应 MON_Device.DeviceNo），DT = 数据类型，V = 数值。
/// 同时允许 DT 直接填类型编码（如 "temp"），方便新设备不用记数字。
/// </summary>
public class BoxDataItem
{
    /// <summary>箱号 / 设备编号</summary>
    public string BN { get; set; }

    /// <summary>数据类型：数字编码或类型编码字符串</summary>
    public string DT { get; set; }

    /// <summary>采集值</summary>
    public decimal V { get; set; }

    /// <summary>可选：采集时间（设备自带时钟时传），不传用服务器时间</summary>
    public DateTime? T { get; set; }
}

/// <summary>上报处理结果。</summary>
public class CollectResult
{
    public bool Success { get; set; }

    /// <summary>
    /// true 表示失败原因是服务端自身（数据库连不上、事务失败等），
    /// 接口会返回 503，让设备稍后重试；false 表示客户端问题（格式错、编号未登记等），返回 400。
    /// </summary>
    public bool ServerError { get; set; }

    public string Message { get; set; }

    /// <summary>成功入库的数据点数量</summary>
    public int Accepted { get; set; }

    /// <summary>被忽略的数据点（设备未配置该指标等）</summary>
    public int Ignored { get; set; }

    /// <summary>本次触发的报警条数</summary>
    public int Alarms { get; set; }

    /// <summary>本次自动恢复（数值回到正常范围）的报警条数</summary>
    public int Recovered { get; set; }

    public List<string> Details { get; set; } = new();
}
