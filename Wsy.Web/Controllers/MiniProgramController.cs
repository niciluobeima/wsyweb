using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 小程序配置：只管 AppId / AppSecret / 模板 Id 这些参数。
    ///
    /// 人员的查看与维护全部在「系统设置 → 用户管理」—— 那里一个列表看得到
    /// 账号、角色、报警层级、微信绑定状态、订阅额度，不用来回跳页面。
    ///
    /// 之前这些东西分在三个地方，改一个参数要来回跳：
    ///   · AppId / AppSecret / 模板 Id → 系统设置 → 参数配置（混在 20 多个参数里）
    ///   · 哪些人绑定了小程序（OpenId） → 用户管理列表里看不出来
    ///   · 谁订阅了报警通知 → 监控中心 → 订阅用户（单独一页）
    ///
    /// 这个页面只做"聚合 + 配置"，不重复实现已有逻辑：
    ///   · 连通性检测直接复用 WeChatProbe（原来在参数配置页的那个按钮）
    ///   · 订阅明细仍然在「订阅用户」页，这里只给统计数字和跳转
    /// </summary>
    public class MiniProgramController : BaseController
    {
        // 配置键集中在这里，避免各处写字符串写错
        private const string KeyAppId = "Mini.AppId";
        private const string KeyAppSecret = "Mini.AppSecret";
        private const string KeyTemplateId = "Mini.SubscribeTemplateId";
        private const string KeyAlarmPage = "Mini.AlarmPage";

        public ActionResult Index()
        {
            return View();
        }

        /// <summary>
        /// 读当前配置。AppSecret 只返回"有没有配"和脱敏值，
        /// 明文绝不出网关 —— 后台页面被截图、被旁人看到都不该泄露。
        /// </summary>
        [HttpGet]
        public ActionResult Config()
        {
            string appId = SysService.GetConfig(KeyAppId, "");
            string appSecret = SysService.GetConfig(KeyAppSecret, "");
            string templateId = SysService.GetConfig(KeyTemplateId, "");
            string alarmPage = SysService.GetConfig(KeyAlarmPage, "pages/alarm/detail");

            var users = SysService.GetUsers(null) ?? new List<Wsy.Domain.Entitys.System.SYS_User>();
            int boundCount = users.Count(u => !string.IsNullOrEmpty(u.OpenId));

            var subscribers = MonitorService.GetSubscribers(null);
            int subCount = subscribers.Count;
            int usableCount = subscribers.Count(s => s.RemainCount > 0);

            return Ok(new
            {
                appId,
                // 只回显"是否已配置"+ 末尾 4 位，够确认填没填错，又拿不到完整密钥
                appSecretMasked = MaskSecret(appSecret),
                hasAppSecret = !string.IsNullOrEmpty(appSecret),
                templateId,
                alarmPage,

                stats = new
                {
                    boundUsers = boundCount,     // 绑定了 OpenId 的用户数
                    totalUsers = users.Count,
                    subscribers = subCount,      // 订阅了通知的人数
                    usableSubscribers = usableCount
                }
            });
        }

        /// <summary>
        /// 保存配置。
        /// appSecret 传空 或 传脱敏值（含 •）时不修改 —— 页面拿不到明文，
        /// 用户不改这一项时自然也不会带上明文回来。
        /// </summary>
        [HttpPost]
        [PermissionFilter("miniprogram:edit")]
        public ActionResult Save(string appId, string appSecret, string templateId, string alarmPage)
        {
            var changed = new List<string>();
            string message;

            // 逐项比对：先取旧值，变了才写，避免"保存了但没改"也留一条操作日志
            string oldAppId = SysService.GetConfig(KeyAppId, "");
            string nextAppId = (appId ?? "").Trim();
            if (!string.Equals(oldAppId, nextAppId, StringComparison.Ordinal))
            {
                if (!SysService.SetConfig(KeyAppId, nextAppId, out message)) return Fail(message);
                changed.Add("AppId");
            }

            string oldTemplateId = SysService.GetConfig(KeyTemplateId, "");
            string nextTemplateId = (templateId ?? "").Trim();
            if (!string.Equals(oldTemplateId, nextTemplateId, StringComparison.Ordinal))
            {
                if (!SysService.SetConfig(KeyTemplateId, nextTemplateId, out message)) return Fail(message);
                changed.Add("订阅模板 Id");
            }

            string oldAlarmPage = SysService.GetConfig(KeyAlarmPage, "");
            string nextAlarmPage = (alarmPage ?? "").Trim();
            if (!string.Equals(oldAlarmPage, nextAlarmPage, StringComparison.Ordinal))
            {
                if (!SysService.SetConfig(KeyAlarmPage, nextAlarmPage, out message)) return Fail(message);
                changed.Add("报警页面路径");
            }

            // 密钥：空 或 脱敏值（含 •）都跳过。
            // 页面拿不到明文，用户不改这一项时自然也不会把明文传回来。
            if (!string.IsNullOrWhiteSpace(appSecret) && appSecret.IndexOf('•') < 0)
            {
                if (!SysService.SetConfig(KeyAppSecret, appSecret.Trim(), out message)) return Fail(message);
                changed.Add("AppSecret");
            }

            if (changed.Count == 0)
            {
                return Result(true, "没有变化");
            }

            WriteLog("小程序管理", "修改配置", string.Join("、", changed));

            return Result(true, "已保存：" + string.Join("、", changed));
        }

        /// <summary>
        /// 连通性检测。直接复用参数配置页那套 WeChatProbe，逐步返回结果
        /// （AppId/Secret 是否有效、能否换到 access_token、模板 Id 是否可用）。
        /// </summary>
        [HttpGet]
        public ActionResult TestWeChat()
        {
            string appId = SysService.GetConfig(KeyAppId, "");
            string appSecret = SysService.GetConfig(KeyAppSecret, "");
            string templateId = SysService.GetConfig(KeyTemplateId, "");

            string openId = SysService.GetTestOpenId(CurrentUserId);

            var steps = WeChatProbe.Run(appId, appSecret, templateId, openId);

            WriteLog("小程序管理", "连通性检测", "共 " + steps.Count + " 步");

            return Ok(new { steps, hasOpenId = !string.IsNullOrEmpty(openId) });
        }

        /// <summary>
        /// 解除小程序绑定：清 OpenId + 删订阅，后台账号保留。
        /// 适用于换微信号重绑，或者这人不用手机端了但后台还要用。
        /// </summary>
        [HttpPost]
        [PermissionFilter("miniprogram:edit")]
        public ActionResult Unbind(int id)
        {
            string message;
            bool success = SysService.UnbindMiniOpenId(id, out message);

            if (success) WriteLog("小程序用户", "解除绑定", "用户 Id=" + id);

            return Result(success, message);
        }

        // ---------- 内部工具 ----------

        /// <summary>脱敏：保留前 4 位和后 4 位，中间用 • 填充。太短就整体打码。</summary>
        private static string MaskSecret(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Length <= 10) return new string('•', value.Length);

            return value.Substring(0, 4) + new string('•', 6) + value.Substring(value.Length - 4);
        }
    }
}
