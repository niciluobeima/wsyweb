using System;
using System.Web;

namespace Wsy.Common.Helper
{
    /// <summary>
    /// Cookie 读写封装。所有值统一 URL 编码，避免中文和特殊字符出问题。
    /// </summary>
    public static class CookieHelper
    {
        /// <summary>读 Cookie，不存在时返回默认值。</summary>
        public static string GetCookie(string key, string defaultValue = "")
        {
            var ctx = HttpContext.Current;
            if (ctx == null || ctx.Request == null) return defaultValue;

            HttpCookie cookie = ctx.Request.Cookies[key];
            if (cookie == null || string.IsNullOrEmpty(cookie.Value)) return defaultValue;

            return HttpUtility.UrlDecode(cookie.Value);
        }

        /// <summary>读 Cookie 并转 int。</summary>
        public static int GetCookieInt(string key, int defaultValue = 0)
        {
            int value;
            return int.TryParse(GetCookie(key), out value) ? value : defaultValue;
        }

        /// <summary>写 Cookie。days 为 0 表示会话级 Cookie。</summary>
        public static void SetCookie(string key, string value, int days = 0)
        {
            var ctx = HttpContext.Current;
            if (ctx == null) return;

            var cookie = new HttpCookie(key, HttpUtility.UrlEncode(value ?? string.Empty))
            {
                HttpOnly = true,
                Path = "/"
            };

            if (days > 0) cookie.Expires = DateTime.Now.AddDays(days);

            ctx.Response.Cookies.Remove(key);
            ctx.Response.Cookies.Add(cookie);
        }

        /// <summary>删除 Cookie。</summary>
        public static void RemoveCookie(string key)
        {
            var ctx = HttpContext.Current;
            if (ctx == null) return;

            var cookie = new HttpCookie(key, string.Empty)
            {
                Expires = DateTime.Now.AddDays(-1),
                Path = "/"
            };
            ctx.Response.Cookies.Remove(key);
            ctx.Response.Cookies.Add(cookie);
        }
    }
}
