using System;
using System.Collections.Generic;
using System.Linq;
using Wsy.AppService.IAppServices;
using Wsy.Common.Constants;
using Wsy.Common.DtoModel;
using Wsy.Common.Helper;
using Wsy.Domain.Entitys.System;
using Wsy.Infrastructure.DBUtility;
using Wsy.Infrastructure.Repositories.System;

namespace Wsy.AppService.AppServices
{
    /// <summary>
    /// 登录认证。密码校验、状态校验、登录日志都在这里；
    /// Cookie 的写入交给 Web 层，服务层不碰 HttpContext，方便被接口复用。
    /// </summary>
    public class AuthAppService : IAuthAppService
    {
        private readonly WsyContext _db;
        private readonly SysRepository _sys;

        public AuthAppService(WsyContext db)
        {
            _db = db;
            _sys = new SysRepository(db);
        }

        public LoginResult Login(LoginRequest request, string ip, string userAgent)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.UserName))
                return LoginResult.Fail("请输入账号");

            string userName = request.UserName.Trim();

            var user = _sys.GetUserByName(userName);

            if (user == null)
            {
                _sys.WriteLoginLog(null, userName, ip, userAgent, false, "账号不存在");
                return LoginResult.Fail("账号或密码不正确");
            }

            if (user.Status != AppConstants.StatusEnabled)
            {
                _sys.WriteLoginLog(user.Id, userName, ip, userAgent, false, "账号已停用");
                return LoginResult.Fail("该账号已被停用，请联系管理员");
            }

            if (!SecurityHelper.VerifyPassword(request.Password, user.PasswordHash))
            {
                _sys.WriteLoginLog(user.Id, userName, ip, userAgent, false, "密码错误");
                return LoginResult.Fail("账号或密码不正确");
            }

            // 后台登录权限：由管理员在「用户管理」里逐人勾选（AllowWebLogin），
            // 不做按层级的自动推断 —— 谁能看后台是管理决定，不是职位推断。
            //
            // 放在密码校验之后：密码错的时候不该暴露"这个账号有没有后台权限"。
            if (!user.AllowWebLogin)
            {
                _sys.WriteLoginLog(user.Id, userName, ip, userAgent, false, "仅限小程序使用");
                return LoginResult.Fail("该账号仅限小程序使用，不能登录后台。如需开通请联系管理员。");
            }

            var roleIdsForCheck = _sys.GetRoleIdsByUserId(user.Id);

            // 更新最后登录信息
            var tracked = _db.SYS_User.Find(user.Id);
            if (tracked != null)
            {
                tracked.LastLoginTime = DateTime.Now;
                tracked.LastLoginIp = ip;
                _db.SaveChanges();
            }

            _sys.WriteLoginLog(user.Id, userName, ip, userAgent, true, "登录成功");

            var roleIds = roleIdsForCheck;
            var roleNames = roleIds.Count == 0
                ? ""
                : string.Join("、", _db.SYS_Role.AsNoTracking()
                                        .Where(x => roleIds.Contains(x.Id))
                                        .Select(x => x.RoleName)
                                        .ToList());

            return new LoginResult
            {
                Success = true,
                Message = "登录成功",
                UserId = user.Id,
                UserName = user.UserName,
                RealName = user.RealName,
                RoleNames = roleNames,
                IsAdmin = _sys.IsAdmin(user.Id)
            };
        }

        public LoginUserContext GetUserContext(int userId)
        {
            var user = _sys.GetUser(userId);
            if (user == null) return null;

            var isAdmin = _sys.IsAdmin(userId);
            var codes = _sys.GetUserPermissionCodes(userId);

            var ctx = new LoginUserContext
            {
                UserId = user.Id,
                UserName = user.UserName,
                RealName = user.RealName,
                IsAdmin = isAdmin
            };

            foreach (var code in codes) ctx.Permissions.Add(code);
            return ctx;
        }

        public bool ChangePassword(int userId, string oldPassword, string newPassword, out string message)
        {
            message = "";

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                message = "新密码不能少于 6 位";
                return false;
            }

            var user = _db.SYS_User.Find(userId);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            if (!SecurityHelper.VerifyPassword(oldPassword, user.PasswordHash))
            {
                message = "原密码不正确";
                return false;
            }

            user.PasswordHash = SecurityHelper.HashPassword(newPassword);
            user.UpdateTime = DateTime.Now;
            _db.SaveChanges();

            message = "密码已修改，请用新密码登录";
            return true;
        }
    }
}
