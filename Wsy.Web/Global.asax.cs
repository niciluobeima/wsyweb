using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using Wsy.Infrastructure.DBUtility;
using Wsy.Web.Helper;

namespace Wsy.Web
{
    /// <summary>
    /// 应用入口。只做三件事：注册路由、挂上控制器工厂、请求结束时释放 EF 上下文。
    /// </summary>
    public class MvcApplication : HttpApplication
    {
        protected void Application_Start()
        {
            AreaRegistration.RegisterAllAreas();
            RouteConfig.RegisterRoutes(RouteTable.Routes);

            ControllerBuilder.Current.SetControllerFactory(new SimpleControllerFactory());
        }

        protected void Application_EndRequest()
        {
            // 请求结束释放 EF 上下文，避免连接泄漏
            DbContextFactory.Release();
        }
    }
}
