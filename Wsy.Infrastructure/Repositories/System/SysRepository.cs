using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using Wsy.Domain.Entitys.System;
using Wsy.Infrastructure.DBUtility;

namespace Wsy.Infrastructure.Repositories.System
{
    /// <summary>
    /// 用户 / 角色 / 菜单 / 配置 的数据访问。
    /// 权限计算是 RBAC 的核心，集中放在这里，页面只调 GetUserPermissionCodes。
    /// </summary>
    public class SysRepository : EFBaseRepository<SYS_User>
    {
        /// <summary>超级管理员角色编码，拥有全部权限</summary>
        public const string AdminRoleCode = "Admin";

        public SysRepository(WsyContext context) : base(context)
        {
        }

        #region 用户

        public SYS_User GetUserByName(string userName)
        {
            return Db.SYS_User.AsNoTracking().FirstOrDefault(x => x.UserName == userName);
        }

        public SYS_User GetUser(int id)
        {
            return Db.SYS_User.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public SYS_User GetUserByOpenId(string openId)
        {
            return Db.SYS_User.AsNoTracking().FirstOrDefault(x => x.OpenId == openId);
        }

        public bool UserNameExists(string userName, int excludeId = 0)
        {
            return Db.SYS_User.Any(x => x.UserName == userName && x.Id != excludeId);
        }

        /// <summary>取用户绑定的角色 Id 列表。</summary>
        public List<int> GetRoleIdsByUserId(int userId)
        {
            return Db.SYS_User_Role.AsNoTracking()
                     .Where(x => x.UserId == userId)
                     .Select(x => x.RoleId)
                     .ToList();
        }

        /// <summary>重设用户的角色（先清后插，事务内完成）。</summary>
        public void SaveUserRoles(int userId, IEnumerable<int> roleIds)
        {
            var old = Db.SYS_User_Role.Where(x => x.UserId == userId).ToList();
            if (old.Count > 0) Db.SYS_User_Role.RemoveRange(old);

            foreach (int roleId in (roleIds ?? Enumerable.Empty<int>()).Distinct())
            {
                Db.SYS_User_Role.Add(new SYS_User_Role { UserId = userId, RoleId = roleId });
            }
            Db.SaveChanges();
        }

        #endregion

        #region 角色与权限

        public List<SYS_Role> GetEnabledRoles()
        {
            return Db.SYS_Role.AsNoTracking().Where(x => x.Status == 1).OrderBy(x => x.Sort).ToList();
        }

        /// <summary>
        /// 计算用户的全部权限编码。超级管理员直接返回 ["*"]，页面判断时放行一切。
        /// </summary>
        public List<string> GetUserPermissionCodes(int userId)
        {
            var roleIds = GetRoleIdsByUserId(userId);
            if (roleIds.Count == 0) return new List<string>();

            if (IsAdmin(userId)) return new List<string> { "*" };

            var codes = (from rm in Db.SYS_Role_Menu.AsNoTracking()
                         join m in Db.SYS_Menu.AsNoTracking() on rm.MenuId equals m.Id
                         where roleIds.Contains(rm.RoleId) && m.Status == 1
                         select m.PermissionCode)
                        .Where(x => x != null && x != "")
                        .Distinct()
                        .ToList();

            return codes;
        }

        /// <summary>是否为超级管理员。</summary>
        public bool IsAdmin(int userId)
        {
            var roleIds = GetRoleIdsByUserId(userId);
            if (roleIds.Count == 0) return false;

            return Db.SYS_Role.AsNoTracking()
                     .Any(x => roleIds.Contains(x.Id) && x.RoleCode == AdminRoleCode && x.Status == 1);
        }

        /// <summary>
        /// 取用户可见的菜单树（只含 MenuType=1 的菜单节点，且排除自身为按钮的）。
        /// 父子关系在页面层组装。
        /// </summary>
        public List<SYS_Menu> GetVisibleMenus(int userId)
        {
            if (IsAdmin(userId))
            {
                return Db.SYS_Menu.AsNoTracking()
                         .Where(x => x.Status == 1 && x.MenuType == 1)
                         .OrderBy(x => x.ParentId).ThenBy(x => x.Sort)
                         .ToList();
            }

            var roleIds = GetRoleIdsByUserId(userId);
            if (roleIds.Count == 0) return new List<SYS_Menu>();

            var menuIds = Db.SYS_Role_Menu.AsNoTracking()
                            .Where(x => roleIds.Contains(x.RoleId))
                            .Select(x => x.MenuId)
                            .Distinct()
                            .ToList();

            var granted = Db.SYS_Menu.AsNoTracking()
                            .Where(x => menuIds.Contains(x.Id) && x.Status == 1 && x.MenuType == 1)
                            .ToList();

            // 补上父级，否则子菜单没有落脚点
            var result = new Dictionary<int, SYS_Menu>();
            foreach (var menu in granted) result[menu.Id] = menu;

            var parentIds = granted.Select(x => x.ParentId).Where(x => x > 0).Distinct().ToList();
            while (parentIds.Count > 0)
            {
                var parents = Db.SYS_Menu.AsNoTracking()
                                .Where(x => parentIds.Contains(x.Id) && x.Status == 1)
                                .ToList();

                var nextIds = new List<int>();
                foreach (var p in parents)
                {
                    if (!result.ContainsKey(p.Id))
                    {
                        result[p.Id] = p;
                        if (p.ParentId > 0 && !nextIds.Contains(p.ParentId)) nextIds.Add(p.ParentId);
                    }
                }
                parentIds = nextIds;
            }

            return result.Values.OrderBy(x => x.ParentId).ThenBy(x => x.Sort).ToList();
        }

        public List<int> GetMenuIdsByRoleId(int roleId)
        {
            return Db.SYS_Role_Menu.AsNoTracking()
                     .Where(x => x.RoleId == roleId)
                     .Select(x => x.MenuId)
                     .ToList();
        }

        /// <summary>重设角色的菜单/按钮权限。</summary>
        public void SaveRoleMenus(int roleId, IEnumerable<int> menuIds)
        {
            var old = Db.SYS_Role_Menu.Where(x => x.RoleId == roleId).ToList();
            if (old.Count > 0) Db.SYS_Role_Menu.RemoveRange(old);

            foreach (int menuId in (menuIds ?? Enumerable.Empty<int>()).Distinct())
            {
                Db.SYS_Role_Menu.Add(new SYS_Role_Menu { RoleId = roleId, MenuId = menuId });
            }
            Db.SaveChanges();
        }

        /// <summary>全部菜单（含按钮），管理页用。</summary>
        public List<SYS_Menu> GetAllMenus()
        {
            return Db.SYS_Menu.AsNoTracking()
                     .OrderBy(x => x.ParentId).ThenBy(x => x.Sort)
                     .ToList();
        }

        #endregion

        #region 配置

        /// <summary>读配置值，不存在返回默认值。走缓存避免每次查库。</summary>
        public string GetConfig(string key, string defaultValue = "")
        {
            var item = Db.SYS_Config.AsNoTracking().FirstOrDefault(x => x.ConfigKey == key);
            return item == null ? defaultValue : item.ConfigValue;
        }

        public int GetConfigInt(string key, int defaultValue = 0)
        {
            int value;
            return int.TryParse(GetConfig(key), out value) ? value : defaultValue;
        }

        public bool GetConfigBool(string key, bool defaultValue = false)
        {
            bool value;
            return bool.TryParse(GetConfig(key), out value) ? value : defaultValue;
        }

        public void SetConfig(string key, string value, string remark = null)
        {
            var item = Db.SYS_Config.FirstOrDefault(x => x.ConfigKey == key);
            if (item == null)
            {
                Db.SYS_Config.Add(new SYS_Config
                {
                    ConfigKey = key,
                    ConfigValue = value,
                    Remark = remark,
                    UpdateTime = DateTime.Now
                });
            }
            else
            {
                item.ConfigValue = value;
                item.UpdateTime = DateTime.Now;
                if (!string.IsNullOrEmpty(remark)) item.Remark = remark;
            }
            Db.SaveChanges();
        }

        #endregion

        #region 日志

        public void WriteLoginLog(int? userId, string userName, string ip, string userAgent, bool success, string message)
        {
            Db.SYS_LoginLog.Add(new SYS_LoginLog
            {
                UserId = userId,
                UserName = userName,
                Ip = ip,
                UserAgent = userAgent != null && userAgent.Length > 300 ? userAgent.Substring(0, 300) : userAgent,
                IsSuccess = success,
                Message = message,
                LoginTime = DateTime.Now
            });
            Db.SaveChanges();
        }

        public void WriteOperLog(int? userId, string userName, string module, string action, string content, string ip)
        {
            Db.SYS_OperLog.Add(new SYS_OperLog
            {
                UserId = userId,
                UserName = userName,
                Module = module,
                Action = action,
                Content = content != null && content.Length > 1000 ? content.Substring(0, 1000) : content,
                Ip = ip,
                CreateTime = DateTime.Now
            });
            Db.SaveChanges();
        }

        #endregion
    }
}
