using System.Runtime.Remoting.Messaging;

namespace Wsy.Infrastructure.DBUtility
{
    /// <summary>
    /// 上下文工厂：保证一次请求/一个线程内拿到的是同一个 WsyContext。
    ///
    /// 为什么要这样做？EF 的 DbContext 不是线程安全的，而且反复 new 会让
    /// 跟踪缓存失效、连接池抖动。用 CallContext 挂在调用链上，请求结束自然回收。
    /// </summary>
    public static class DbContextFactory
    {
        private const string ContextKey = "Wsy_EF_Context";

        public static WsyContext Create()
        {
            var ctx = CallContext.GetData(ContextKey) as WsyContext;
            if (ctx == null)
            {
                ctx = new WsyContext();
                CallContext.SetData(ContextKey, ctx);
            }
            return ctx;
        }

        /// <summary>请求结束时释放上下文，防止连接泄漏。</summary>
        public static void Release()
        {
            var ctx = CallContext.GetData(ContextKey) as WsyContext;
            if (ctx != null)
            {
                ctx.Dispose();
                CallContext.FreeNamedDataSlot(ContextKey);
            }
        }
    }
}
