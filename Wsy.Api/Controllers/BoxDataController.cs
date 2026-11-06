using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Wsy.Api.Models;
using Wsy.Api.Services;

namespace Wsy.Api.Controllers;

/// <summary>
/// 传感器数据接入接口。两个入口，语义分开：
///   1. POST /api/BoxData        单个数据点：{"BN":"1","DT":"1","V":26.5}
///   2. POST /api/BoxData/batch  多个数据点：[{"BN":"1","DT":"1","V":26.5}, ...]
///
/// BN = 设备编号，DT = 监测类型（数字 Id 或 temp/humi 这类编码），V = 数值，T = 采集时间（可选）。
///
/// 状态码约定（只有成功才回 200）：
///   200  处理成功（可能含部分忽略，看 body 里的 accepted / ignored）
///   400  客户端问题：报文格式错、编号未登记、指标未启用等，重发也无用
///   503  服务端故障：数据库不可用等，设备应稍后重试
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class BoxDataController : ControllerBase
{
    private readonly CollectService _collect;
    private readonly ILogger<BoxDataController> _logger;

    public BoxDataController(CollectService collect, ILogger<BoxDataController> logger)
    {
        _collect = collect;
        _logger = logger;
    }

    /// <summary>
    /// 上报单个数据点。请求体是一个 JSON 对象：
    ///   {"BN":"1","DT":"1","V":26.5}
    /// 传数组会被拒绝，多组数据请用 POST /api/BoxData/batch。
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement body)
    {
        if (body.ValueKind == JsonValueKind.Array)
        {
            return BadRequest(new
            {
                success = false,
                message = "该接口只接收单个数据点。多组数据请用 POST /api/BoxData/batch",
                retry = false
            });
        }

        if (body.ValueKind != JsonValueKind.Object)
        {
            return BadRequest(new
            {
                success = false,
                message = "请求体必须是 JSON 对象：{\"BN\":\"1\",\"DT\":\"1\",\"V\":26.5}",
                retry = false
            });
        }

        BoxDataItem item;
        try
        {
            item = ParseItem(body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "报文解析失败");
            return BadRequest(new { success = false, message = "报文格式不正确：" + ex.Message, retry = false });
        }

        if (string.IsNullOrWhiteSpace(item.BN))
        {
            return BadRequest(new { success = false, message = "缺少 BN（设备编号）", retry = false });
        }

        _logger.LogInformation("单条上报：BN={BN} DT={DT} V={V}", item.BN, item.DT, item.V);

        return await ProcessAsync(new List<BoxDataItem> { item });
    }

    /// <summary>
    /// 批量上报。请求体是 JSON 数组：
    ///   [{"BN":"1","DT":"1","V":26.5},{"BN":"1","DT":"2","V":58}]
    /// </summary>
    [HttpPost("batch")]
    public async Task<IActionResult> Batch([FromBody] JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Array)
        {
            return BadRequest(new
            {
                success = false,
                message = "批量接口需要 JSON 数组：[{\"BN\":\"1\",\"DT\":\"1\",\"V\":26.5}, ...]",
                retry = false
            });
        }

        List<BoxDataItem> items;
        try
        {
            items = body.EnumerateArray()
                        .Select(ParseItem)
                        .Where(x => !string.IsNullOrWhiteSpace(x.BN))
                        .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "批量报文解析失败");
            return BadRequest(new { success = false, message = "报文格式不正确：" + ex.Message, retry = false });
        }

        if (items.Count == 0)
        {
            return BadRequest(new { success = false, message = "数组里没有有效数据点（BN 不能为空）", retry = false });
        }

        _logger.LogInformation("批量上报：{Count} 个数据点", items.Count);

        return await ProcessAsync(items);
    }

    /// <summary>
    /// 两个上报入口共用的入库逻辑。HTTP 状态码约定：
    ///   200 处理成功（可能含部分忽略，看 body 里的 accepted / ignored）
    ///   400 客户端问题（格式错、编号未登记等），重发也没用
    ///   503 服务端自身故障（数据库不可用等），设备应稍后重试
    /// </summary>
    private async Task<IActionResult> ProcessAsync(List<BoxDataItem> items)
    {
        var result = await _collect.ProcessAsync(items);

        var body = new
        {
            success = result.Success,
            message = result.Message,
            accepted = result.Accepted,
            ignored = result.Ignored,
            alarms = result.Alarms,
            details = result.Details,
            retry = result.ServerError
        };

        if (result.ServerError) return StatusCode(StatusCodes.Status503ServiceUnavailable, body);
        if (!result.Success) return BadRequest(body);

        return Ok(body);
    }

    /// <summary>GET 用于现场调试：浏览器直接打开能确认服务活着。</summary>
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new
        {
            service = "BoxData",
            message = "接口正常，请用 POST 提交 JSON 数据",
            single = new { url = "POST /api/BoxData", sample = new { BN = "1", DT = "1", V = 26.5, T = "2026-11-04 15:30:00" } },
            batch = new { url = "POST /api/BoxData/batch", sample = new[] { new { BN = "1", DT = "1", V = 26.5, T = "2026-11-04 15:30:00" }, new { BN = "1", DT = "2", V = 58.0, T = "" } } }
        });
    }

    #region 报文解析

    /// <summary>按键取值，容忍大小写与常见别名（deviceNo / type），数值型也接受。</summary>
    private static BoxDataItem ParseItem(JsonElement node)
    {
        var item = new BoxDataItem();

        if (node.ValueKind != JsonValueKind.Object) return item;

        item.BN = GetString(node, "BN") ?? GetString(node, "bn") ?? GetString(node, "deviceNo");
        item.DT = GetString(node, "DT") ?? GetString(node, "dt") ?? GetString(node, "type");

        JsonElement valueNode;
        if (node.TryGetProperty("V", out valueNode) || node.TryGetProperty("v", out valueNode))
        {
            item.V = ReadDecimal(valueNode);
        }

        JsonElement timeNode;
        if (node.TryGetProperty("T", out timeNode) || node.TryGetProperty("t", out timeNode))
        {
            item.T = ReadDateTime(timeNode);
        }

        return item;
    }

    private static string GetString(JsonElement node, string name)
    {
        JsonElement value;
        if (!node.TryGetProperty(name, out value)) return null;

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    private static decimal ReadDecimal(JsonElement node)
    {
        decimal value;

        if (node.ValueKind == JsonValueKind.Number && node.TryGetDecimal(out value)) return value;

        if (node.ValueKind == JsonValueKind.String
            && decimal.TryParse(node.GetString(), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            return value;
        }

        return 0m;
    }

    private static DateTime? ReadDateTime(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.String)
        {
            string raw = node.GetString();
            if (DateTime.TryParse(raw, out DateTime parsed)) return parsed;
        }

        return null;
    }

    #endregion
}
