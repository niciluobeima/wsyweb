using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Dapper;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Hosting;

namespace Wsy.Job.Services;

/// <summary>
/// 微信小程序服务端接口封装：发订阅消息。
///
/// 配置来源：SYS_Config（后台「参数配置」界面）优先，appsettings 兜底。
/// 现场改参数不用改文件、不用重启，缓存 60 秒。
///
/// net48 版与 net8 版的差异：
///   · IHttpClientFactory → 进程内静态 HttpClient（net48 没有 factory，单例即可，
///     反正整个进程只发微信一个外部请求）
///   · System.Text.Json → Newtonsoft（避免 net48 上一串传递依赖和 bindingRedirect）
///   · ILogger → LogHelper（与 Web 端共用文件日志）
/// </summary>
public class WeChatService
{
    private static readonly HttpClient Http = new HttpClient
    {
        // 微信接口正常几百毫秒返回，10 秒足够；超时要有上限，否则推送任务会被拖住
        Timeout = TimeSpan.FromSeconds(10)
    };

    private const string LogModule = "微信推送";

    private readonly DbConnectionFactory _db;

    private WeChatSettings _settings;
    private DateTime _settingsAt = DateTime.MinValue;

    public WeChatService(DbConnectionFactory db)
    {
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
            AppId = AppSettings.GetString("MiniProgram:AppId"),
            AppSecret = AppSettings.GetString("MiniProgram:AppSecret"),
            TemplateId = AppSettings.GetString("MiniProgram:SubscribeTemplateId")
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
            LogHelper.Warn(LogModule, "读取 SYS_Config 里的微信配置失败，改用 appsettings：" + ex.Message);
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
            string json = await Http.GetStringAsync(url);
            var result = JsonConvert.DeserializeObject<Code2SessionResult>(json);

            if (result == null) return (null, "微信接口返回为空");

            if (!string.IsNullOrEmpty(result.OpenId)) return (result.OpenId, null);

            return (null, $"微信返回错误 {result.ErrCode}：{result.ErrMsg}");
        }
        catch (Exception ex)
        {
            LogHelper.Error(LogModule, "调用 code2session 失败", ex);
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

        // 注意：字段名 thing1 / thing2 / time3 必须和公众平台选的模板字段一一对应，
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
            string body = JsonConvert.SerializeObject(payload);
            using var content2 = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(url, content2);

            string json = await response.Content.ReadAsStringAsync();

            var obj = JObject.Parse(json);
            int errCode = obj["errcode"] == null ? -1 : obj["errcode"].Value<int>();

            if (errCode == 0) return (true, "推送成功");

            LogHelper.Warn(LogModule, "订阅消息发送失败：" + json);
            return (false, $"微信返回 {errCode}：" + (obj["errmsg"]?.ToString() ?? ""));
        }
        catch (Exception ex)
        {
            LogHelper.Error(LogModule, "发送订阅消息异常", ex);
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
            string json = await Http.GetStringAsync(url);
            var result = JsonConvert.DeserializeObject<AccessTokenResult>(json);

            if (result == null || string.IsNullOrEmpty(result.AccessToken))
            {
                LogHelper.Warn(LogModule, "获取 access_token 失败：" + json);
                return null;
            }

            _cachedToken = result.AccessToken;
            _tokenExpireAt = DateTime.Now.AddSeconds(Math.Max(result.ExpiresIn - 300, 60));
            return _cachedToken;
        }
        catch (Exception ex)
        {
            LogHelper.Error(LogModule, "获取 access_token 异常", ex);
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
        [JsonProperty("openid")]
        public string OpenId { get; set; }

        [JsonProperty("session_key")]
        public string SessionKey { get; set; }

        [JsonProperty("errcode")]
        public int ErrCode { get; set; }

        [JsonProperty("errmsg")]
        public string ErrMsg { get; set; }
    }

    private class AccessTokenResult
    {
        [JsonProperty("access_token")]
        public string AccessToken { get; set; }

        [JsonProperty("expires_in")]
        public int ExpiresIn { get; set; }
    }

    #endregion
}
