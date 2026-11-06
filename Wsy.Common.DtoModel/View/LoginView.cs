using System;
using System.Collections.Generic;

namespace Wsy.Common.DtoModel
{
    /// <summary>登录请求。</summary>
    public class LoginRequest
    {
        public string UserName { get; set; }

        public string Password { get; set; }

        /// <summary>图形验证码</summary>
        public string Captcha { get; set; }
    }

    /// <summary>登录结果。</summary>
    public class LoginResult
    {
        public bool Success { get; set; }

        public string Message { get; set; }

        public int UserId { get; set; }

        public string UserName { get; set; }

        public string RealName { get; set; }

        /// <summary>角色名，逗号分隔，显示在右上角</summary>
        public string RoleNames { get; set; }

        public bool IsAdmin { get; set; }

        public static LoginResult Fail(string message)
        {
            return new LoginResult { Success = false, Message = message };
        }
    }

    /// <summary>
    /// 当前登录用户上下文。控制器里通过 CurrentUser 拿到它，
    /// 不用每次去读 Cookie 再查库。
    /// </summary>
    public class LoginUserContext
    {
        public int UserId { get; set; }

        public string UserName { get; set; }

        public string RealName { get; set; }

        public bool IsAdmin { get; set; }

        /// <summary>权限编码集合。含 "*" 表示全部放行。</summary>
        public HashSet<string> Permissions { get; set; }

        public LoginUserContext()
        {
            Permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>判断是否有某个按钮/操作权限。</summary>
        public bool HasPermission(string code)
        {
            if (string.IsNullOrEmpty(code)) return true;
            if (IsAdmin) return true;
            if (Permissions.Contains("*")) return true;
            return Permissions.Contains(code);
        }
    }

    /// <summary>小程序登录请求。</summary>
    public class MiniLoginRequest
    {
        /// <summary>wx.login 拿到的 code</summary>
        public string Code { get; set; }

        /// <summary>后台账号</summary>
        public string UserName { get; set; }

        /// <summary>后台密码，仅首次绑定时需要</summary>
        public string Password { get; set; }
    }

    /// <summary>小程序登录结果。</summary>
    public class MiniLoginResult
    {
        public bool Success { get; set; }

        public string Message { get; set; }

        public string Token { get; set; }

        public int UserId { get; set; }

        public string RealName { get; set; }

        public bool NeedBind { get; set; }
    }
}
