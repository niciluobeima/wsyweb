using System;
using System.Web;
using System.Web.Mvc;
using Wsy.Common.Constants;
using Wsy.Common.DtoModel;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 登录 / 退出 / 改密码 / 验证码。
    /// 继承 BaseController 是为了复用 JSON 返回和日志方法，
    /// 具体动作上标 [AllowAnonymous] 绕过登录校验。
    /// </summary>
    public class AccountController : BaseController
    {
        #region 登录

        [AllowAnonymous]
        [HttpGet]
        public ActionResult Login(string returnUrl)
        {
            // 已经登录过就直接进后台
            if (LoginTicketHelper.Validate() > 0)
            {
                return RedirectToAction("Index", "Home");
            }

            ViewBag.ReturnUrl = returnUrl ?? "";
            ViewBag.Company = SysService == null ? null : SafeGetCompany();
            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        public ActionResult Login(LoginRequest request, string captcha, string returnUrl)
        {
            // 验证码校验
            string sessionCode = Session[AppConstants.SessionCaptcha] as string;
            Session[AppConstants.SessionCaptcha] = null; // 一次性，用过就废

            if (string.IsNullOrEmpty(sessionCode))
            {
                return Fail("验证码已失效，请点击图片刷新");
            }

            if (!string.Equals(sessionCode, (captcha ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Fail("验证码不正确");
            }

            if (request == null)
            {
                return Fail("请求参数不正确");
            }

            var result = AuthService.Login(request, ClientIp, Request.UserAgent);

            if (!result.Success)
            {
                return Fail(result.Message);
            }

            LoginTicketHelper.Issue(result.UserId, result.UserName, result.RealName);
            UserContextCache.Remove(result.UserId);

            string target = string.IsNullOrEmpty(returnUrl) ? "/Home/Index" : returnUrl;

            // 防开放重定向：只允许站内相对路径
            if (!target.StartsWith("/") || target.StartsWith("//")) target = "/Home/Index";

            return Ok(new { redirect = target }, "登录成功");
        }

        #endregion

        #region 验证码

        [AllowAnonymous]
        [HttpGet]
        public ActionResult Captcha()
        {
            string code = CaptchaHelper.CreateCode();
            Session[AppConstants.SessionCaptcha] = code;

            byte[] bytes = CaptchaHelper.CreateImage(code);
            return File(bytes, "image/png");
        }

        #endregion

        #region 退出

        [AllowAnonymous]
        [HttpGet]
        public ActionResult Logout()
        {
            int userId = CurrentUserId;
            if (userId > 0) UserContextCache.Remove(userId);

            LoginTicketHelper.Clear();
            Session.Clear();

            return RedirectToAction("Login");
        }

        #endregion

        #region 修改密码

        [HttpGet]
        public ActionResult ChangePassword()
        {
            return View();
        }

        [HttpPost]
        public ActionResult ChangePassword(string oldPassword, string newPassword, string confirmPassword)
        {
            if (newPassword != confirmPassword)
            {
                return Fail("两次输入的新密码不一致");
            }

            string message;
            bool success = AuthService.ChangePassword(CurrentUserId, oldPassword, newPassword, out message);

            if (success)
            {
                WriteLog("账号", "修改密码", "用户修改了自己的登录密码");
                // 密码变了，让旧票据失效，强制重新登录
                LoginTicketHelper.Clear();
                UserContextCache.Remove(CurrentUserId);
            }

            return Result(success, message);
        }

        #endregion

        private Wsy.Domain.Entitys.System.SYS_Company SafeGetCompany()
        {
            try
            {
                return SysService.GetCompany();
            }
            catch
            {
                return null;
            }
        }
    }
}
