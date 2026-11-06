using System;
using System.Web;
using System.Web.Mvc;
using Wsy.AppService.IAppServices;
using Wsy.Common.DtoModel;
using Wsy.Common.Helper;
using Wsy.Common.Result;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 所有后台控制器的基类。
    ///
    /// 职责：
    ///   1. 挂上登录校验（子类自动继承，不用每个都写）
    ///   2. 提供 CurrentUser / HasPermission，页面和接口都靠它判断权限
    ///   3. 每个请求统一往 ViewBag 里塞菜单树、当前用户、未处理报警数
    ///   4. 统一的 JSON 返回方法，前端只看 code 是不是 0
    ///
    /// 服务用属性注入而不是构造注入，子类就不用写构造函数转发了。
    /// </summary>
    [CheckLoginFilter]
    public class BaseController : Controller
    {
        public IAuthAppService AuthService { get; set; }

        public ISysAppService SysService { get; set; }

        public IMonitorAppService MonitorService { get; set; }

        public IAlarmAppService AlarmService { get; set; }

        public IDataAppService DataService { get; set; }

        #region 当前用户

        private LoginUserContext _currentUser;
        private bool _currentUserLoaded;

        /// <summary>当前登录用户 Id，未登录返回 0。</summary>
        public int CurrentUserId
        {
            get { return LoginTicketHelper.Validate(); }
        }

        /// <summary>当前登录用户上下文（含权限集合），带缓存。</summary>
        public LoginUserContext CurrentUser
        {
            get
            {
                if (_currentUserLoaded) return _currentUser;
                _currentUserLoaded = true;

                int userId = CurrentUserId;
                if (userId <= 0) return null;

                var ctx = UserContextCache.Get(userId);
                if (ctx == null && AuthService != null)
                {
                    ctx = AuthService.GetUserContext(userId);
                    if (ctx != null) UserContextCache.Set(ctx);
                }

                _currentUser = ctx;
                return ctx;
            }
        }

        /// <summary>当前用户真实姓名，日志里用。</summary>
        public string CurrentRealName
        {
            get
            {
                var user = CurrentUser;
                if (user == null) return "";
                return string.IsNullOrEmpty(user.RealName) ? user.UserName : user.RealName;
            }
        }

        /// <summary>是否有某个权限码。无权限码时视为放行（只做展示的页面）。</summary>
        public bool HasPermission(string code)
        {
            var user = CurrentUser;
            if (user == null) return false;
            return user.HasPermission(code);
        }

        /// <summary>页面里判断按钮是否显示，Razor 直接调。</summary>
        public bool Can(string code)
        {
            return HasPermission(code);
        }

        #endregion

        #region 请求处理

        protected override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            base.OnActionExecuting(filterContext);

            var user = CurrentUser;
            if (user == null) return;

            ViewBag.CurrentUser = user;
            ViewBag.CurrentUserName = CurrentRealName;
            ViewBag.Menus = MenuNode.Build(SysService.GetVisibleMenus(user.UserId), Request.Path);
            ViewBag.UnhandledAlarmCount = AlarmService.GetUnhandledCount();
            ViewBag.Company = SysService.GetCompany();
        }

        /// <summary>是不是 Ajax/fetch 请求。权限过滤器和登录过滤器共用。</summary>
        public bool IsAjax()
        {
            if (Request == null) return false;

            string header = Request.Headers["X-Requested-With"];
            if (string.Equals(header, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)) return true;

            string accept = Request.AcceptTypes == null ? "" : string.Join(",", Request.AcceptTypes);
            return accept.Contains("application/json");
        }

        /// <summary>取客户端 IP（考虑反向代理）。</summary>
        public string ClientIp
        {
            get
            {
                try
                {
                    string forwarded = Request.Headers["X-Forwarded-For"];
                    if (!string.IsNullOrEmpty(forwarded))
                    {
                        return forwarded.Split(',')[0].Trim();
                    }
                    return Request.UserHostAddress ?? "";
                }
                catch
                {
                    return "";
                }
            }
        }

        #endregion

        #region 统一返回

        /// <summary>操作成功。</summary>
        protected JsonNetResult Ok(object data = null, string message = "操作成功")
        {
            return new JsonNetResult(ApiResult.Ok(data, message));
        }

        /// <summary>操作失败。</summary>
        protected JsonNetResult Fail(string message)
        {
            return new JsonNetResult(ApiResult.Fail(message));
        }

        /// <summary>按成功标志返回，配合 out message 的 service 方法用。</summary>
        protected JsonNetResult Result(bool success, string message = null, object data = null)
        {
            return success
                ? new JsonNetResult(ApiResult.Ok(data, message ?? "操作成功"))
                : new JsonNetResult(ApiResult.Fail(message ?? "操作失败"));
        }

        #endregion

        #region 日志

        /// <summary>写一条操作日志。失败不影响业务。</summary>
        protected void WriteLog(string module, string action, string content)
        {
            try
            {
                SysService.WriteOperLog(CurrentUserId, CurrentRealName, module, action, content, ClientIp);
            }
            catch (Exception ex)
            {
                LogHelper.Error("OperLog", "写操作日志失败：" + ex.Message);
            }
        }

        #endregion
    }
}
