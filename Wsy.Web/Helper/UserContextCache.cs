using System;
using System.Web;
using System.Web.Caching;
using Wsy.Common.DtoModel;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 登录用户上下文缓存。
    ///
    /// 每个请求都要判断「你有没有这个按钮权限」，如果每次都查库（4~5 条 SQL），
    /// 一个页面几十个按钮就把数据库压垮了。这里用 30 分钟滑动缓存兜住，
    /// 管理员改权限时主动清掉即可。
    /// </summary>
    public static class UserContextCache
    {
        private const string KeyPrefix = "wsy_ctx_";

        public static LoginUserContext Get(int userId)
        {
            if (userId <= 0) return null;
            return HttpRuntime.Cache[KeyPrefix + userId] as LoginUserContext;
        }

        public static void Set(LoginUserContext context)
        {
            if (context == null || context.UserId <= 0) return;

            HttpRuntime.Cache.Insert(
                KeyPrefix + context.UserId,
                context,
                null,
                Cache.NoAbsoluteExpiration,
                TimeSpan.FromMinutes(30),
                CacheItemPriority.Normal,
                null);
        }

        /// <summary>权限变更后调用，让下次请求重新加载。</summary>
        public static void Remove(int userId)
        {
            if (userId <= 0) return;
            HttpRuntime.Cache.Remove(KeyPrefix + userId);
        }

        /// <summary>角色授权变化时，清掉该角色下所有用户的缓存。</summary>
        public static void RemoveAll()
        {
            var cache = HttpRuntime.Cache;
            var enumerator = cache.GetEnumerator();
            var keys = new System.Collections.Generic.List<string>();

            while (enumerator.MoveNext())
            {
                string key = enumerator.Key as string;
                if (key != null && key.StartsWith(KeyPrefix, StringComparison.Ordinal))
                {
                    keys.Add(key);
                }
            }

            foreach (var key in keys) cache.Remove(key);
        }
    }
}
