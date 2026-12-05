using System;
using System.Collections.Generic;
using Wsy.Common.DtoModel;
using Wsy.Domain.Entitys.System;

namespace Wsy.AppService.IAppServices
{
    /// <summary>登录与账号自身相关操作。</summary>
    public interface IAuthAppService
    {
        /// <summary>账号密码登录。</summary>
        LoginResult Login(LoginRequest request, string ip, string userAgent);

        /// <summary>取当前登录用户的上下文（含权限集合）。</summary>
        LoginUserContext GetUserContext(int userId);

        /// <summary>修改自己的密码。</summary>
        bool ChangePassword(int userId, string oldPassword, string newPassword, out string message);
    }

    /// <summary>用户/角色/菜单/配置/日志管理。</summary>
    public interface ISysAppService
    {
        #region 用户

        List<SYS_User> GetUsers(string keyword);

        /// <summary>
        /// 分页取用户。用户多了必须分页 —— 一次全查全渲染，几十个账号就要滚很久。
        /// total 返回符合条件的总数，供分页控件算页数。
        /// </summary>
        List<SYS_User> GetUsersPaged(string keyword, int pageIndex, int pageSize, out int total);

        SYS_User GetUser(int id);

        /// <summary>取用户绑定的角色 Id 列表。</summary>
        List<int> GetUserRoleIds(int userId);

        /// <summary>新增或修改用户。isNew=true 且允许登录后台时 password 必填。</summary>
        bool SaveUser(SYS_User user, string password, int[] roleIds, out string message);

        /// <summary>同上，deviceIds 为 null 表示不改设备分配，空数组表示清空。</summary>
        bool SaveUser(SYS_User user, string password, int[] roleIds, int[] deviceIds, out string message);

        /// <summary>取某人负责的设备 Id（小程序 L1 只看这些设备）。</summary>
        List<int> GetUserDeviceIds(int userId);

        /// <summary>生成小程序绑定码（6 位数字，24 小时有效，用一次作废）。</summary>
        bool GenerateBindCode(int userId, out string code, out DateTime expireAt, out string message);

        /// <summary>取一个已绑定微信的 openid，用于微信配置连通性测试。</summary>
        string GetTestOpenId(int preferUserId);

        bool DeleteUser(int id, out string message);

        bool ResetPassword(int userId, string newPassword, out string message);

        #endregion

        #region 角色

        List<SYS_Role> GetRoles();

        SYS_Role GetRole(int id);

        bool SaveRole(SYS_Role role, out string message);

        bool DeleteRole(int id, out string message);

        List<int> GetRoleMenuIds(int roleId);

        bool SaveRoleMenus(int roleId, int[] menuIds, out string message);

        #endregion

        #region 菜单

        List<SYS_Menu> GetMenus();

        bool SaveMenu(SYS_Menu menu, out string message);

        bool DeleteMenu(int id, out string message);

        #endregion

        #region 配置与日志

        string GetConfig(string key, string defaultValue = "");

        bool SetConfig(string key, string value, out string message);

        List<SYS_LoginLog> GetLoginLogs(string keyword, int top);

        /// <summary>系统概览：各表行数 + 库体积 + MySQL 版本（一次查询）。</summary>
        SystemOverviewView GetSystemOverview();

        /// <summary>启用 / 停用账号。停用后小程序和后台都登不上，但数据保留。</summary>
        bool SetUserStatus(int userId, bool enabled, out string message);

        /// <summary>解除小程序绑定：清 OpenId 并删掉该用户的订阅记录，后台账号保留。</summary>
        bool UnbindMiniOpenId(int userId, out string message);

        List<SYS_OperLog> GetOperLogs(string keyword, int top);

        /// <summary>写一条操作日志（控制器基类调用）。</summary>
        void WriteOperLog(int? userId, string userName, string module, string action, string content, string ip);

        /// <summary>取用户可见的菜单（只含菜单节点，不含按钮）。</summary>
        List<SYS_Menu> GetVisibleMenus(int userId);

        SYS_Company GetCompany();

        bool SaveCompany(SYS_Company company, out string message);

        #endregion

        #region 报警推送层级

        /// <summary>取全部报警层级，按 SortOrder 升序。</summary>
        List<SYS_AlertLevel> GetAlertLevels(bool onlyEnabled);

        bool SaveAlertLevel(SYS_AlertLevel level, out string message);

        bool DeleteAlertLevel(int id, out string message);

        #endregion
    }
}
