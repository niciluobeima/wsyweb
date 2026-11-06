using System.Net.Http.Json;
using System.Text.Json;

namespace Wsy.Job.Services;

/// <summary>
/// 企业微信群机器人。
///
/// 和微信订阅消息的区别：只需要一个 Webhook 地址，不需要用户授权、不消耗订阅次数，
/// 适合把报警推到值班群。限制：每个机器人每分钟最多 20 条，超了会被限流。
/// </summary>
public class WeComService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WeComService> _logger;

    public WeComService(IHttpClientFactory httpClientFactory, ILogger<WeComService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// 发一条文本消息到群。返回 (是否成功, 说明)。
    /// 企业微信成功时返回 {"errcode":0,"errmsg":"ok"}，失败时 errcode 非 0。
    /// </summary>
    public async Task<(bool Success, string Message)> SendTextAsync(string webhook, string content)
    {
        if (string.IsNullOrWhiteSpace(webhook)) return (false, "未配置 Webhook");

        if (!Uri.TryCreate(webhook, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return (false, "Webhook 地址无效（必须是 https:// 开头的完整地址）");
        }

        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            var body = new
            {
                msgtype = "text",
                text = new { content }
            };

            using var resp = await client.PostAsJsonAsync(webhook, body);
            string text = await resp.Content.ReadAsStringAsync();

            int errcode = -1;
            string errmsg = text;

            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("errcode", out var e)) errcode = e.GetInt32();
                if (doc.RootElement.TryGetProperty("errmsg", out var m)) errmsg = m.GetString() ?? "";
            }
            catch
            {
                // 返回不是 JSON（比如网关报错页），按原文记录
            }

            if (errcode == 0) return (true, "ok");

            _logger.LogWarning("企业微信推送失败：errcode={Code} errmsg={Msg}", errcode, errmsg);
            return (false, $"errcode={errcode} {errmsg}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "企业微信推送异常");
            return (false, ex.Message);
        }
    }
}
