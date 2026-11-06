using System;
using System.Configuration;
using System.Web;
using Wsy.Common.Constants;
using Wsy.Common.Helper;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 登录票据的签发与校验。
    ///
    /// 为什么不直接把 userId 放 Cookie？因为那样谁都能改成 1 冒充管理员。
    /// 票据 = userId|过期时间戳|MD5签名，改任何一段签名都对不上，直接判无效。
    /// </summary>
    public static class LoginTicketHelper
    {
        private static string Secret
        {
            get
            {
                string secret = ConfigurationManager.AppSettings["TicketSecret"];
                return string.IsNullOrEmpty(secret) ? "wsy-default-secret" : secret;
            }
        }

        private static int ExpireMinutes
        {
            get
            {
                int minutes;
                string raw = ConfigurationManager.AppSettings["TicketExpireMinutes"];
                if (!int.TryParse(raw, out minutes) || minutes <= 0) minutes = 480;
                return minutes;
            }
        }

        /// <summary>登录成功后写入票据。</summary>
        public static void Issue(int userId, string userName, string realName)
        {
            // 只发会话级 Cookie（关浏览器即失效），票据有效期取配置的 TicketExpireMinutes。
            // 「七天内免登录」已取消：之前 Cookie 存 7 天但票据只有 8 小时，本身就矛盾。
            long expireTicks = DateTime.Now.AddMinutes(ExpireMinutes).Ticks;
            string sign = SecurityHelper.SignTicket(userId, expireTicks, Secret);

            string ticket = userId + "|" + expireTicks + "|" + sign;

            CookieHelper.SetCookie(AppConstants.CookieTicket, ticket);
            CookieHelper.SetCookie(AppConstants.CookieUserId, userId.ToString());
            CookieHelper.SetCookie(AppConstants.CookieUserName, userName ?? "");
            CookieHelper.SetCookie(AppConstants.CookieRealName, realName ?? "");
        }

        /// <summary>校验票据，通过返回 userId，否则返回 0。</summary>
        public static int Validate()
        {
            string ticket = CookieHelper.GetCookie(AppConstants.CookieTicket);
            if (string.IsNullOrEmpty(ticket)) return 0;

            string[] parts = ticket.Split('|');
            if (parts.Length != 3) return 0;

            int userId;
            long expireTicks;
            if (!int.TryParse(parts[0], out userId)) return 0;
            if (!long.TryParse(parts[1], out expireTicks)) return 0;

            // 过期判断
            try
            {
                if (new DateTime(expireTicks) < DateTime.Now) return 0;
            }
            catch
            {
                return 0;
            }

            string expect = SecurityHelper.SignTicket(userId, expireTicks, Secret);
            if (!string.Equals(expect, parts[2], StringComparison.OrdinalIgnoreCase)) return 0;

            return userId;
        }

        /// <summary>退出登录，清掉所有登录相关 Cookie。</summary>
        public static void Clear()
        {
            CookieHelper.RemoveCookie(AppConstants.CookieTicket);
            CookieHelper.RemoveCookie(AppConstants.CookieUserId);
            CookieHelper.RemoveCookie(AppConstants.CookieUserName);
            CookieHelper.RemoveCookie(AppConstants.CookieRealName);
        }
    }
}
