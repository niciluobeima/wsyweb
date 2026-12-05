using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dapper;
using Wsy.Api.Data;

namespace Wsy.Api.Services;

/// <summary>
/// 微信小程序服务端接口封装：code2session 换 openid、换手机号、发订阅消息。
///
/// 配置来源有两处，优先级：SYS_Config（后台「参数配置」界面）→ appsettings.json。
/// 这样现场改参数不用改文件、不用重启；配置文件留作首次部署的兜底。
/// 结果缓存 60 秒，改完最多一分钟生效。
/// </summary>
public class WeChatService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WeChatService> _logger;
    private readonly DbConnectionFactory _db;

    private WeChatSettings _settings;
    private DateTime _settingsAt = DateTime.MinValue;

    public WeChatService(IConfiguration config, IHttpClientFactory httpClientFactory,
        ILogger<WeChatService> logger, DbConnectionFactory db)
    {
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _db = db;
    }

    /// <summary>微信相关配置：界面优先，配置文件兜底。</summary>
    public class WeChatSettings
    {
        public string AppId { get; set; } = "";
        public string AppSecret { get; set; } = "";
        public string TemplateId { get; set; } = "";

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(AppSecret);
    }

    /// <summary>取配置（60 秒缓存，避免每条消息都查库）。</summary>
    public async Task<WeChatSettings> GetSettingsAsync()
    {
        if (_settings != null && (DateTime.Now - _settingsAt).TotalSeconds < 60) return _settings;

        var s = new WeChatSettings
        {
            AppId = _config["MiniProgram:AppId"] ?? "",
            AppSecret = _config["MiniProgram:AppSecret"] ?? "",
            TemplateId = _config["MiniProgram:SubscribeTemplateId"] ?? ""
        };

        try
        {
            using var conn = _db.Create();

            var rows = await conn.QueryAsync(
                @"SELECT ConfigKey, ConfigValue FROM SYS_Config
                  WHERE ConfigKey IN ('Mini.AppId', 'Mini.AppSecret', 'Mini.SubscribeTemplateId')");

            foreach (var r in rows)
            {
                string key = (string)r.ConfigKey;
                string value = (string)r.ConfigValue;

                if (string.IsNullOrWhiteSpace(value)) continue;

                if (key == "Mini.AppId") s.AppId = value.Trim();
                else if (key == "Mini.AppSecret") s.AppSecret = value.Trim();
                else if (key == "Mini.SubscribeTemplateId") s.TemplateId = value.Trim();
            }
        }
        catch (Exception ex)
        {
            // 库读不到就只用配置文件，不影响启动
            _logger.LogWarning(ex, "读取 SYS_Config 里的微信配置失败，改用 appsettings");
        }

        _settings = s;
        _settingsAt = DateTime.Now;
        return s;
    }

    public async Task<bool> IsConfiguredAsync()
    {
        var s = await GetSettingsAsync();
        return s.IsConfigured;
    }

    /// <summary>取订阅消息模板 Id（小程序端 wx.requestSubscribeMessage 要用）。</summary>
    public async Task<string> GetTemplateIdAsync()
    {
        var s = await GetSettingsAsync();
        return s.TemplateId ?? "";
    }

    /// <summary>
    /// 用 wx.login 拿到的 code 换 openid。
    /// 返回 (openid, 错误信息)。
    /// </summary>
    public async Task<(string OpenId, string Error)> Code2SessionAsync(string code)
    {
        var settings = await GetSettingsAsync();
        if (!settings.IsConfigured) return (null, "尚未配置小程序 AppId/AppSecret");

        string appId = settings.AppId;
        string secret = settings.AppSecret;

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
        var settings = await GetSettingsAsync();
        if (!settings.IsConfigured) return (false, "尚未配置小程序 AppId/AppSecret");

        string templateId = settings.TemplateId;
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

        var settings = await GetSettingsAsync();
        string appId = settings.AppId;
        string secret = settings.AppSecret;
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

    /// <summary>
    /// 用小程序 getPhoneNumber 回调里的 code 换手机号。
    /// 注意这是「手机号快速验证组件」的新接口（基础库 2.21.2+），
    /// 老写法是拿 encryptedData + iv 自己解密，这里统一走 code 换取，简单可靠。
    /// 返回 (手机号, 错误信息)。
    /// </summary>
    public async Task<(string Phone, string Error)> GetPhoneNumberAsync(string phoneCode)
    {
        var settings = await GetSettingsAsync();
        if (!settings.IsConfigured) return (null, "尚未配置小程序 AppId/AppSecret");
        if (string.IsNullOrWhiteSpace(phoneCode)) return (null, "缺少手机号授权 code");

        string accessToken = await GetAccessTokenAsync();
        if (string.IsNullOrEmpty(accessToken)) return (null, "获取 access_token 失败，请稍后重试");

        string url = "https://api.weixin.qq.com/wxa/business/getuserphonenumber"
                   + $"?access_token={accessToken}";

        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            var response = await client.PostAsJsonAsync(url, new { code = phoneCode });
            string json = await response.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(json);
            int errCode = doc.RootElement.TryGetProperty("errcode", out var codeNode) ? codeNode.GetInt32() : -1;

            if (errCode != 0)
            {
                string errMsg = doc.RootElement.TryGetProperty("errmsg", out var msgNode) ? msgNode.GetString() : "";
                _logger.LogWarning("换取手机号失败：{Json}", json);
                return (null, $"微信返回错误 {errCode}：{errMsg}");
            }

            if (doc.RootElement.TryGetProperty("phone_info", out var info)
                && info.TryGetProperty("purePhoneNumber", out var phone))
            {
                return (phone.GetString(), null);
            }

            return (null, "微信未返回手机号");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "换取手机号异常");
            return (null, "换取手机号异常：" + ex.Message);
        }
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
