using System;
using System.Web;
using System.Web.Mvc;
using Wsy.Web.Helper;

namespace Wsy.Web.Filter
{
    /// <summary>
    /// 登录校验过滤器。挂在 BaseController 上，所有后台页面自动生效。
    /// 未登录时：普通请求跳登录页，Ajax 请求返回 401 JSON（前端据此跳转）。
    ///
    /// 放行标记直接用 MVC 自带的 [AllowAnonymous]，不另外造一个同名特性，
    /// 否则会和框架的那个撞名，编译器报「不明确的引用」。
    /// </summary>
    public class CheckLoginFilter : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            // 标了 AllowAnonymous 的直接放行
            bool allowAnonymous =
                filterContext.ActionDescriptor.IsDefined(typeof(AllowAnonymousAttribute), true) ||
                filterContext.ActionDescriptor.ControllerDescriptor.IsDefined(typeof(AllowAnonymousAttribute), true);

            if (allowAnonymous)
            {
                base.OnActionExecuting(filterContext);
                return;
            }

            int userId = LoginTicketHelper.Validate();

            if (userId <= 0)
            {
                if (IsAjaxRequest(filterContext.HttpContext.Request))
                {
                    filterContext.Result = new JsonNetResult(new { code = 401, message = "登录已过期，请重新登录" });
                }
                else
                {
                    string returnUrl = filterContext.HttpContext.Request.RawUrl;
                    filterContext.Result = new RedirectResult("/Account/Login?returnUrl=" + HttpUtility.UrlEncode(returnUrl));
                }
                return;
            }

            base.OnActionExecuting(filterContext);
        }

        private static bool IsAjaxRequest(HttpRequestBase request)
        {
            if (request == null) return false;

            string header = request.Headers["X-Requested-With"];
            if (string.Equals(header, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)) return true;

            // fetch 默认不带这个头，用 Accept 兜一层
            string accept = request.AcceptTypes == null ? "" : string.Join(",", request.AcceptTypes);
            return accept.Contains("application/json");
        }
    }
}
