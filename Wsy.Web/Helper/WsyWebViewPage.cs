using System;
using System.Web.Mvc;
using Wsy.Common.DtoModel;
using Wsy.Web.Controllers;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 所有 Razor 视图的基类。
    ///
    /// 为什么需要它：
    ///   默认基类 System.Web.Mvc.WebViewPage 和 BaseController 是两条互不相关的继承链，
    ///   视图里根本看不到 Controller 上的 Can()、CurrentUser 等成员，
    ///   直接写 Can("device:add") 会报 CS0103「当前上下文中不存在名称 Can」。
    ///
    /// 做法：
    ///   通过 ViewContext.Controller 拿回当前请求的 BaseController，
    ///   把这些成员以只读代理的形式暴露给视图。视图代码不用改一行。
    ///
    /// 注意：泛型版本必须同时提供，Razor 会按 pageBaseType 加 `1 找强类型视图基类。
    /// </summary>
    public abstract class WsyWebViewPage : WebViewPage
    {
        private BaseController Controller
        {
            get
            {
                if (ViewContext == null) return null;
                return ViewContext.Controller as BaseController;
            }
        }

        /// <summary>当前登录用户（含权限集合），未登录为 null。</summary>
        public LoginUserContext CurrentUser
        {
            get
            {
                var c = Controller;
                return c == null ? null : c.CurrentUser;
            }
        }

        /// <summary>当前用户真实姓名。</summary>
        public string CurrentRealName
        {
            get
            {
                var c = Controller;
                return c == null ? "" : c.CurrentRealName;
            }
        }

        /// <summary>是否有某个按钮/操作权限。视图里用它控制按钮显隐。</summary>
        public bool Can(string code)
        {
            var c = Controller;
            return c != null && c.Can(code);
        }

        /// <summary>同 Can，语义更明确的别名。</summary>
        public bool HasPermission(string code)
        {
            var c = Controller;
            return c != null && c.HasPermission(code);
        }
    }

    /// <summary>强类型视图基类（@model 场景用）。</summary>
    public abstract class WsyWebViewPage<TModel> : WebViewPage<TModel>
    {
        private BaseController Controller
        {
            get
            {
                if (ViewContext == null) return null;
                return ViewContext.Controller as BaseController;
            }
        }

        public LoginUserContext CurrentUser
        {
            get
            {
                var c = Controller;
                return c == null ? null : c.CurrentUser;
            }
        }

        public string CurrentRealName
        {
            get
            {
                var c = Controller;
                return c == null ? "" : c.CurrentRealName;
            }
        }

        public bool Can(string code)
        {
            var c = Controller;
            return c != null && c.Can(code);
        }

        public bool HasPermission(string code)
        {
            var c = Controller;
            return c != null && c.HasPermission(code);
        }
    }
}
