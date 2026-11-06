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

        SYS_User GetUser(int id);

        /// <summary>取用户绑定的角色 Id 列表。</summary>
        List<int> GetUserRoleIds(int userId);

        /// <summary>新增或修改用户。isNew=true 时 password 必填。</summary>
        bool SaveUser(SYS_User user, string password, int[] roleIds, out string message);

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

        #region 配置体检

        /// <summary>
        /// 检查采集相关参数之间是否自相矛盾（上传频率、离线阈值、入库间隔、保留天数），
        /// 并估算历史表占用。参数配置页顶部用它做体检提示。
        /// </summary>
        ConfigHealthView GetConfigHealth();

        #endregion
    }

    /// <summary>参数配置的体检结果。</summary>
    public class ConfigHealthView
    {
        /// <summary>启用状态的设备数</summary>
        public int DeviceCount { get; set; }

        /// <summary>所有设备里最大的上传频率（秒）；没设的按 1 秒算</summary>
        public int MaxUploadSeconds { get; set; }

        /// <summary>是否所有设备都没设上传频率</summary>
        public bool NoUploadConfigured { get; set; }

        public int OnlineThreshold { get; set; }
        public int SaveInterval { get; set; }
        public int KeepRawDays { get; set; }
        public int KeepMinuteDays { get; set; }
        public int HistoryKeepDays { get; set; }

        /// <summary>按当前配置估算的历史表占用（GB）</summary>
        public decimal EstimatedGb { get; set; }

        /// <summary>按当前配置估算的每天新增条数</summary>
        public long RowsPerDay { get; set; }

        /// <summary>问题项：有冲突，需要改</summary>
        public List<ConfigCheckItem> Errors { get; set; }

        /// <summary>提醒项：不冲突但值得注意</summary>
        public List<ConfigCheckItem> Warnings { get; set; }

        public ConfigHealthView()
        {
            Errors = new List<ConfigCheckItem>();
            Warnings = new List<ConfigCheckItem>();
        }
    }

    /// <summary>一条体检结论。</summary>
    public class ConfigCheckItem
    {
        /// <summary>结论标题</summary>
        public string Title { get; set; }

        /// <summary>具体说明：哪里不对、怎么改</summary>
        public string Detail { get; set; }
    }
}
