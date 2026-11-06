using System;
using System.Web.Mvc;
using Wsy.Common.Result;
using Wsy.Web.Helper;

namespace Wsy.Web.Filter
{
    /// <summary>
    /// 按钮级权限校验。用法：[PermissionFilter("device:add")]
    /// 权限码来自 SYS_Menu.PermissionCode，角色授权时勾选。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public class PermissionFilter : ActionFilterAttribute
    {
        private readonly string _permissionCode;

        public PermissionFilter(string permissionCode)
        {
            _permissionCode = permissionCode;
        }

        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            var controller = filterContext.Controller as Controllers.BaseController;

            if (controller == null)
            {
                base.OnActionExecuting(filterContext);
                return;
            }

            if (!controller.HasPermission(_permissionCode))
            {
                if (controller.IsAjax())
                {
                    filterContext.Result = new JsonNetResult(ApiResult.Fail("没有该操作权限，请联系管理员"));
                }
                else
                {
                    filterContext.Result = new ViewResult
                    {
                        ViewName = "~/Views/Shared/NoPermission.cshtml"
                    };
                }
                return;
            }

            base.OnActionExecuting(filterContext);
        }
    }
}
