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
    private readonly DeviceCommandService _command;
    private readonly ILogger<BoxDataController> _logger;

    public BoxDataController(CollectService collect, DeviceCommandService command, ILogger<BoxDataController> logger)
    {
        _collect = collect;
        _command = command;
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

        var body = new Dictionary<string, object?>
        {
            ["success"] = result.Success,
            ["message"] = result.Message,
            ["accepted"] = result.Accepted,
            ["ignored"] = result.Ignored,
            ["alarms"] = result.Alarms,
            ["recovered"] = result.Recovered,
            ["details"] = result.Details,
            ["retry"] = result.ServerError
        };

        // 顺手把待执行指令捎带回去：设备本来就要读这次响应，不用再发一个请求。
        // 只在成功（HTTP 200）且能定位到唯一设备时捎带 —— 400/503 设备会重发，
        // 重发时再带一遍指令会导致同一条指令被执行多次。
        if (result.Success)
        {
            string? deviceNo = items.Where(x => !string.IsNullOrWhiteSpace(x.BN))
                                    .Select(x => x.BN)
                                    .Distinct()
                                    .Count() == 1
                ? items.First(x => !string.IsNullOrWhiteSpace(x.BN)).BN
                : null;

            if (!string.IsNullOrWhiteSpace(deviceNo))
            {
                var cmd = await _command.TakeAsync(deviceNo!);
                if (cmd != null)
                {
                    AppendCommand(body, cmd);
                }
            }
        }

        if (result.ServerError) return StatusCode(StatusCodes.Status503ServiceUnavailable, body);
        if (!result.Success) return BadRequest(body);

        return Ok(body);
    }

    /// <summary>
    /// 把指令塞进响应体。字段名故意用单字母：
    /// 固件是 8051，解析越省事越好，只要在响应里找 "i": 和 "v":" 就够，不用 JSON 库。
    ///   i = 指令 Id（回执时要带回来）
    ///   t = 类型，s = 固定显示值，c = 恢复实测
    ///   v = 值，如 "25.5|60.0"
    ///   x = 有效秒数，设备从收到那一刻开始计时
    /// </summary>
    private static void AppendCommand(Dictionary<string, object?> body, DeviceCommandService.CommandRow cmd)
    {
        body["i"] = cmd.Id;
        body["t"] = cmd.CommandType == "clear" ? "c" : "s";
        body["v"] = cmd.Payload ?? "";
        body["x"] = cmd.TtlSeconds;
    }

    /// <summary>
    /// 单独取指令。给两种固件用：
    ///   · 读不到上报响应体的（很多 DTU 的 HTTP 模式只上报不回读）
    ///   · 上报周期很长、希望指令尽快生效的（可以单独高频轮询这一个接口）
    /// </summary>
    [HttpGet("cmd")]
    public async Task<IActionResult> GetCommand([FromQuery] string? bn)
    {
        if (string.IsNullOrWhiteSpace(bn))
        {
            return BadRequest(new { success = false, message = "缺少 bn（设备编号）" });
        }

        var cmd = await _command.TakeAsync(bn!);
        if (cmd == null)
        {
            return Ok(new { success = true, message = "没有待执行指令" });
        }

        var body = new Dictionary<string, object?> { ["success"] = true };
        AppendCommand(body, cmd);
        return Ok(body);
    }

    /// <summary>
    /// 设备执行完回执。不强制要求，但强烈建议接上：
    /// 不接的话后台只能看到「已下发」，永远不知道设备到底执没执行。
    /// </summary>
    [HttpPost("ack")]
    public async Task<IActionResult> Ack([FromBody] JsonElement body)
    {
        try
        {
            string? bn = GetString(body, "bn") ?? GetString(body, "BN");
            long id = GetLong(body, "i") ?? GetLong(body, "id") ?? 0;
            bool ok = GetLong(body, "ok") is long v ? v == 1 : true;
            string? msg = GetString(body, "msg");

            if (string.IsNullOrWhiteSpace(bn) || id <= 0)
            {
                return BadRequest(new { success = false, message = "缺少 bn 或 i（指令 Id）" });
            }

            bool done = await _command.AckAsync(bn!, id, ok, msg);
            return Ok(new
            {
                success = done,
                message = done ? "回执已记录" : "没找到这条指令，可能已被新指令覆盖或已过期"
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "回执报文解析失败");
            return BadRequest(new { success = false, message = "报文格式不正确：" + ex.Message });
        }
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

    /// <summary>取整数字段，数字和字符串两种写法都认（固件里数字常被引号包起来）。</summary>
    private static long? GetLong(JsonElement node, string name)
    {
        JsonElement value;
        if (!node.TryGetProperty(name, out value)) return null;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n)) return n;

        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out long m)) return m;

        return null;
    }

    private static decimal ReadDecimal(JsonElement node)    {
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
