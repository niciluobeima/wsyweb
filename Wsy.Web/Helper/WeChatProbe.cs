using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 微信配置连通性检测。
    ///
    /// 现场填完 AppId / AppSecret / 模板 ID 后，往往要等到真报警了才知道通不通。
    /// 这里按顺序做四步检测，把微信返回的原始错误码直接摆出来：
    ///   1. 配置完整性（AppId / Secret / 模板 是否填了）
    ///   2. access_token 能不能拿到（直接验证 AppId + Secret 是否匹配）
    ///   3. 订阅消息模板是否配置
    ///   4. 真发一条测试消息（需要有一个绑了微信的账号）
    ///
    /// 注意：.NET Framework 默认可能不带 TLS 1.2，微信接口强制要求，
    /// 所以每次请求前都显式打开 TLS 1.2，否则会报「发送请求时出错」。
    /// </summary>
    public static class WeChatProbe
    {
        private const string TokenUrl = "https://api.weixin.qq.com/cgi-bin/token";
        private const string SendUrl = "https://api.weixin.qq.com/cgi-bin/message/subscribe/send";

        static WeChatProbe()
        {
            // 微信所有接口都要求 TLS 1.2 及以上
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public class Step
        {
            public string Name { get; set; }
            public bool Ok { get; set; }
            public string Detail { get; set; }
        }

        public static List<Step> Run(string appId, string appSecret, string templateId, string testOpenId)
        {
            var steps = new List<Step>();

            appId = (appId ?? "").Trim();
            appSecret = (appSecret ?? "").Trim();
            templateId = (templateId ?? "").Trim();

            // 1) 配置完整性
            bool appIdOk = !string.IsNullOrEmpty(appId);
            bool secretOk = !string.IsNullOrEmpty(appSecret);

            steps.Add(new Step
            {
                Name = "① 配置完整性",
                Ok = appIdOk && secretOk,
                Detail = !appIdOk && !secretOk
                    ? "AppId 和 AppSecret 都还没填"
                    : (!appIdOk ? "AppId 还没填"
                    : (!secretOk ? "AppSecret 还没填"
                    : "AppId " + Mask(appId) + "，AppSecret " + Mask(appSecret)))
            });

            if (!appIdOk || !secretOk)
            {
                steps.Add(new Step { Name = "② access_token", Ok = false, Detail = "配置不完整，跳过" });
                steps.Add(new Step { Name = "③ 订阅消息模板", Ok = false, Detail = "配置不完整，跳过" });
                steps.Add(new Step { Name = "④ 实发测试消息", Ok = false, Detail = "配置不完整，跳过" });
                return steps;
            }

            // 2) access_token
            string token = null;
            try
            {
                using (var client = NewClient())
                {
                    string url = TokenUrl + "?grant_type=client_credential&appid=" + appId + "&secret=" + appSecret;
                    string json = client.GetStringAsync(url).GetAwaiter().GetResult();
                    var obj = JObject.Parse(json);

                    token = (string)obj["access_token"];

                    if (!string.IsNullOrEmpty(token))
                    {
                        steps.Add(new Step
                        {
                            Name = "② access_token",
                            Ok = true,
                            Detail = "获取成功，有效期约 " + (obj["expires_in"] == null ? "?" : obj["expires_in"].ToString()) + " 秒"
                        });
                    }
                    else
                    {
                        int code = obj["errcode"] == null ? -1 : (int)obj["errcode"];
                        string msg = (string)obj["errmsg"] ?? "";
                        steps.Add(new Step
                        {
                            Name = "② access_token",
                            Ok = false,
                            Detail = "失败：" + code + " " + msg + "  " + ExplainTokenError(code)
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                steps.Add(new Step
                {
                    Name = "② access_token",
                    Ok = false,
                    Detail = "请求异常：" + DeepMessage(ex)
                           + "（先确认服务器能访问 api.weixin.qq.com，再确认 TLS 1.2 没被系统禁用）"
                });
            }

            // 3) 模板
            steps.Add(new Step
            {
                Name = "③ 订阅消息模板",
                Ok = !string.IsNullOrEmpty(templateId),
                Detail = string.IsNullOrEmpty(templateId)
                    ? "还没填模板 ID。模板必须包含 thing1、thing2、time3 三个字段"
                    : "模板 ID " + Mask(templateId) + "（字段需为 thing1 / thing2 / time3）"
            });

            // 4) 实发
            if (string.IsNullOrEmpty(token))
            {
                steps.Add(new Step { Name = "④ 实发测试消息", Ok = false, Detail = "没有 access_token，跳过" });
            }
            else if (string.IsNullOrEmpty(templateId))
            {
                steps.Add(new Step { Name = "④ 实发测试消息", Ok = false, Detail = "没有模板 ID，跳过" });
            }
            else if (string.IsNullOrEmpty(testOpenId))
            {
                steps.Add(new Step
                {
                    Name = "④ 实发测试消息",
                    Ok = false,
                    Detail = "系统里还没有账号绑定微信，无法测试。先让一个人在小程序里登录一次"
                });
            }
            else
            {
                steps.Add(SendTest(token, templateId, testOpenId));
            }

            return steps;
        }

        private static Step SendTest(string token, string templateId, string openId)
        {
            try
            {
                var payload = new JObject
                {
                    ["touser"] = openId,
                    ["template_id"] = templateId,
                    ["page"] = "pages/alarm/index",
                    ["data"] = new JObject
                    {
                        ["thing1"] = new JObject { ["value"] = "连通性测试" },
                        ["thing2"] = new JObject { ["value"] = "配置正常，可忽略此条" },
                        ["time3"] = new JObject { ["value"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm") }
                    }
                };

                using (var client = NewClient())
                {
                    var content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");
                    string json = client.PostAsync(SendUrl + "?access_token=" + token, content)
                                        .GetAwaiter().GetResult()
                                        .Content.ReadAsStringAsync().GetAwaiter().GetResult();

                    var obj = JObject.Parse(json);
                    int code = obj["errcode"] == null ? -1 : (int)obj["errcode"];

                    if (code == 0)
                    {
                        return new Step
                        {
                            Name = "④ 实发测试消息",
                            Ok = true,
                            Detail = "已发送到 " + Mask(openId) + "，到微信「服务通知」里看有没有收到"
                        };
                    }

                    return new Step
                    {
                        Name = "④ 实发测试消息",
                        Ok = false,
                        Detail = "失败：" + code + " " + ((string)obj["errmsg"] ?? "") + "  " + ExplainSendError(code)
                    };
                }
            }
            catch (Exception ex)
            {
                return new Step { Name = "④ 实发测试消息", Ok = false, Detail = "请求异常：" + ex.Message };
            }
        }

        private static HttpClient NewClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            // 显式不走系统代理：服务器上常有人装代理软件（Clash 之类），
            // 代理一关，.NET Framework 的 HttpClient 会一直连本地代理端口失败，
            // 表现成「访问不了微信」，排查起来很费时间。
            var handler = new HttpClientHandler { UseProxy = false };

            var client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(12);
            return client;
        }

        /// <summary>取最内层异常的消息，WebException 外层信息没用</summary>
        private static string DeepMessage(Exception ex)
        {
            var e = ex;
            while (e.InnerException != null) e = e.InnerException;
            return e.Message;
        }

        /// <summary>脱敏：只留前 6 位和后 4 位</summary>
        private static string Mask(string value)
        {
            if (string.IsNullOrEmpty(value)) return "(空)";
            if (value.Length <= 10) return value.Substring(0, Math.Min(3, value.Length)) + "****";
            return value.Substring(0, 6) + "****" + value.Substring(value.Length - 4);
        }

        private static string ExplainTokenError(int code)
        {
            switch (code)
            {
                case 40001: return "→ Secret 不对，重新生成后再填";
                case 40013: return "→ AppId 不对。注意要「小程序」的，不是公众号的";
                case 40125: return "→ Secret 无效，重新生成";
                case 40164: return "→ 服务器 IP 不在白名单。公众平台 → 开发设置 → IP 白名单里加上服务器出口 IP";
                case 45009: return "→ 当天调用次数超限（2000 次/天），明天再试";
                default: return "";
            }
        }

        private static string ExplainSendError(int code)
        {
            switch (code)
            {
                case 40003: return "→ openid 无效";
                case 40037: return "→ 模板 ID 无效或已删除";
                case 43101: return "→ 用户没授权订阅消息，或授权次数已用完（这是正常现象，不代表配置错）";
                case 47003: return "→ 模板字段名对不上。模板必须含 thing1 / thing2 / time3";
                case 41030: return "→ page 路径不存在，检查 pages/alarm/index 是否在 app.json 里";
                default: return "";
            }
        }
    }
}
