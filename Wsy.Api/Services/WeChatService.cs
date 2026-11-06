using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wsy.Api.Services;

/// <summary>
/// 微信小程序服务端接口封装：code2session 换 openid、发订阅消息。
///
/// 注意：这两个能力都需要在微信公众平台配置 AppId/AppSecret，
/// 没配的时候所有方法会返回失败但不会抛异常，页面照常能用（只是收不到推送）。
/// </summary>
public class WeChatService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WeChatService> _logger;

    public WeChatService(IConfiguration config, IHttpClientFactory httpClientFactory, ILogger<WeChatService> logger)
    {
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_config["MiniProgram:AppId"]) &&
        !string.IsNullOrWhiteSpace(_config["MiniProgram:AppSecret"]);

    /// <summary>
    /// 用 wx.login 拿到的 code 换 openid。
    /// 返回 (openid, 错误信息)。
    /// </summary>
    public async Task<(string OpenId, string Error)> Code2SessionAsync(string code)
    {
        if (!IsConfigured) return (null, "尚未配置小程序 AppId/AppSecret");

        string appId = _config["MiniProgram:AppId"];
        string secret = _config["MiniProgram:AppSecret"];

        string url = "https://api.weixin.qq.com/sns/jscode2session"
                   + $"?appid={appId}&secret={secret}&js_code={code}&grant_type=authorization_code";

        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            string json = await client.GetStringAsync(url);
            var result = JsonSerializer.Deserialize<Code2SessionResult>(json);

            if (result == null) return (null, "微信接口返回为空");

            if (!string.IsNullOrEmpty(result.OpenId)) return (result.OpenId, null);

            return (null, $"微信返回错误 {result.ErrCode}：{result.ErrMsg}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "调用 code2session 失败");
            return (null, "调用微信接口失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 发送订阅消息。返回 (成功, 说明)。
    /// 用户没授权（次数用完）时会返回 43101，属于正常情况，记日志即可。
    /// </summary>
    public async Task<(bool Success, string Message)> SendAlarmSubscribeAsync(
        string openId, string title, string content, string time, string page)
    {
        if (!IsConfigured) return (false, "尚未配置小程序 AppId/AppSecret");

        string templateId = _config["MiniProgram:SubscribeTemplateId"];
        if (string.IsNullOrWhiteSpace(templateId)) return (false, "尚未配置订阅消息模板 Id");

        string accessToken = await GetAccessTokenAsync();
        if (string.IsNullOrEmpty(accessToken)) return (false, "获取 access_token 失败");

        string url = $"https://api.weixin.qq.com/cgi-bin/message/subscribe/send?access_token={accessToken}";

        // 注意：字段名 thing1 / time2 必须和你在公众平台选的模板字段一一对应，
        // 换模板时要同步改这里，否则微信会返回 47003 参数错误。
        var payload = new
        {
            touser = openId,
            template_id = templateId,
            page = string.IsNullOrEmpty(page) ? "pages/index/index" : page,
            data = new Dictionary<string, object>
            {
                ["thing1"] = new { value = Trim(title, 20) },
                ["thing2"] = new { value = Trim(content, 20) },
                ["time3"] = new { value = time }
            }
        };

        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            var response = await client.PostAsJsonAsync(url, payload);
            string json = await response.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(json);
            int errCode = doc.RootElement.TryGetProperty("errcode", out var codeNode) ? codeNode.GetInt32() : -1;

            if (errCode == 0) return (true, "推送成功");

            _logger.LogWarning("订阅消息发送失败：{Json}", json);
            return (false, $"微信返回 {errCode}：{doc.RootElement.GetProperty("errmsg").GetString()}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "发送订阅消息异常");
            return (false, "发送异常：" + ex.Message);
        }
    }

    private string _cachedToken;
    private DateTime _tokenExpireAt = DateTime.MinValue;

    /// <summary>取 access_token，带进程内缓存（有效期 7200 秒，提前 5 分钟过期）。</summary>
    private async Task<string> GetAccessTokenAsync()
    {
        if (!string.IsNullOrEmpty(_cachedToken) && DateTime.Now < _tokenExpireAt) return _cachedToken;

        string appId = _config["MiniProgram:AppId"];
        string secret = _config["MiniProgram:AppSecret"];
        string url = "https://api.weixin.qq.com/cgi-bin/token"
                   + $"?grant_type=client_credential&appid={appId}&secret={secret}";

        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            string json = await client.GetStringAsync(url);
            var result = JsonSerializer.Deserialize<AccessTokenResult>(json);

            if (result == null || string.IsNullOrEmpty(result.AccessToken))
            {
                _logger.LogWarning("获取 access_token 失败：{Json}", json);
                return null;
            }

            _cachedToken = result.AccessToken;
            _tokenExpireAt = DateTime.Now.AddSeconds(Math.Max(result.ExpiresIn - 300, 60));
            return _cachedToken;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取 access_token 异常");
            return null;
        }
    }

    private static string Trim(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
    }

    #region 内部模型

    private class Code2SessionResult
    {
        [JsonPropertyName("openid")]
        public string OpenId { get; set; }

        [JsonPropertyName("session_key")]
        public string SessionKey { get; set; }

        [JsonPropertyName("errcode")]
        public int ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string ErrMsg { get; set; }
    }

    private class AccessTokenResult
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }

    #endregion
}
