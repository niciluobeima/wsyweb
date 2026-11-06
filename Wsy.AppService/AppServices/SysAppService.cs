using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using Wsy.AppService.IAppServices;
using Wsy.Common.Constants;
using Wsy.Common.Helper;
using Wsy.Domain.Entitys.System;
using Wsy.Infrastructure.DBUtility;
using Wsy.Infrastructure.Repositories.System;

namespace Wsy.AppService.AppServices
{
    /// <summary>
    /// 用户 / 角色 / 菜单 / 配置 / 日志 的业务实现。
    /// 这里的每条 Save 都做了「重名检查 + 引用检查」，宁可报错也不留脏数据。
    /// </summary>
    public class SysAppService : ISysAppService
    {
        private readonly WsyContext _db;
        private readonly SysRepository _sys;

        public SysAppService(WsyContext db)
        {
            _db = db;
            _sys = new SysRepository(db);
        }

        #region 用户

        public List<SYS_User> GetUsers(string keyword)
        {
            var q = _db.SYS_User.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim();
                q = q.Where(x => x.UserName.Contains(kw)
                              || x.RealName.Contains(kw)
                              || x.Phone.Contains(kw));
            }

            var list = q.OrderBy(x => x.Id).ToList();

            // 补角色名，页面直接显示
            var userIds = list.Select(x => x.Id).ToList();
            var maps = (from ur in _db.SYS_User_Role.AsNoTracking()
                        join r in _db.SYS_Role.AsNoTracking() on ur.RoleId equals r.Id
                        where userIds.Contains(ur.UserId)
                        select new { ur.UserId, r.RoleName })
                       .ToList()
                       .GroupBy(x => x.UserId)
                       .ToDictionary(g => g.Key, g => string.Join("、", g.Select(x => x.RoleName)));

            foreach (var user in list)
            {
                user.PasswordHash = null; // 绝不把散列传到页面
                user.RoleNames = maps.ContainsKey(user.Id) ? maps[user.Id] : "";
            }

            return list;
        }

        public SYS_User GetUser(int id)
        {
            var user = _db.SYS_User.AsNoTracking().FirstOrDefault(x => x.Id == id);
            if (user != null) user.PasswordHash = null;
            return user;
        }

        public List<int> GetUserRoleIds(int userId)
        {
            return _sys.GetRoleIdsByUserId(userId);
        }

        public bool SaveUser(SYS_User user, string password, int[] roleIds, out string message)
        {
            message = "";

            if (user == null || string.IsNullOrWhiteSpace(user.UserName))
            {
                message = "账号不能为空";
                return false;
            }

            user.UserName = user.UserName.Trim();

            if (_sys.UserNameExists(user.UserName, user.Id))
            {
                message = "账号「" + user.UserName + "」已存在";
                return false;
            }

            bool isNew = user.Id == 0;

            if (isNew && string.IsNullOrWhiteSpace(password))
            {
                message = "新增用户必须设置密码";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(password) && password.Length < 6)
            {
                message = "密码不能少于 6 位";
                return false;
            }

            if (isNew)
            {
                user.PasswordHash = SecurityHelper.HashPassword(password);
                user.CreateTime = DateTime.Now;
                _db.SYS_User.Add(user);
                _db.SaveChanges();
            }
            else
            {
                var entity = _db.SYS_User.Find(user.Id);
                if (entity == null)
                {
                    message = "用户不存在";
                    return false;
                }

                entity.UserName = user.UserName;
                entity.RealName = user.RealName;
                entity.Phone = user.Phone;
                entity.Email = user.Email;
                entity.Status = user.Status;
                entity.Remark = user.Remark;
                entity.AlertLevelId = user.AlertLevelId;
                entity.UpdateTime = DateTime.Now;

                if (!string.IsNullOrWhiteSpace(password))
                {
                    entity.PasswordHash = SecurityHelper.HashPassword(password);
                }
                _db.SaveChanges();
            }

            _sys.SaveUserRoles(user.Id, roleIds ?? new int[0]);
            message = "保存成功";
            return true;
        }

        public bool DeleteUser(int id, out string message)
        {
            message = "";

            var user = _db.SYS_User.Find(id);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            if (user.UserName == "admin")
            {
                message = "内置管理员账号不能删除";
                return false;
            }

            var hasAlarm = _db.MON_Alarm.Any(x => x.HandleUserId == id);
            if (hasAlarm)
            {
                message = "该用户有关联的报警处理记录，建议改为「停用」而不是删除";
                return false;
            }

            _db.SYS_User_Role.RemoveRange(_db.SYS_User_Role.Where(x => x.UserId == id).ToList());
            _db.SYS_User.Remove(user);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        public bool ResetPassword(int userId, string newPassword, out string message)
        {
            message = "";

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                message = "密码不能少于 6 位";
                return false;
            }

            var user = _db.SYS_User.Find(userId);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            user.PasswordHash = SecurityHelper.HashPassword(newPassword);
            user.UpdateTime = DateTime.Now;
            _db.SaveChanges();

            message = "密码已重置";
            return true;
        }

        #endregion

        #region 角色

        public List<SYS_Role> GetRoles()
        {
            return _db.SYS_Role.AsNoTracking().OrderBy(x => x.Sort).ThenBy(x => x.Id).ToList();
        }

        public SYS_Role GetRole(int id)
        {
            return _db.SYS_Role.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public bool SaveRole(SYS_Role role, out string message)
        {
            message = "";

            if (role == null || string.IsNullOrWhiteSpace(role.RoleName))
            {
                message = "角色名称不能为空";
                return false;
            }

            bool duplicate = _db.SYS_Role.Any(x => x.RoleName == role.RoleName && x.Id != role.Id);
            if (duplicate)
            {
                message = "角色名称已存在";
                return false;
            }

            if (role.Id == 0)
            {
                role.CreateTime = DateTime.Now;
                _db.SYS_Role.Add(role);
            }
            else
            {
                var entity = _db.SYS_Role.Find(role.Id);
                if (entity == null)
                {
                    message = "角色不存在";
                    return false;
                }

                // 内置管理员角色不允许改编码
                if (entity.RoleCode != SysRepository.AdminRoleCode)
                {
                    entity.RoleCode = role.RoleCode;
                }
                entity.RoleName = role.RoleName;
                entity.Sort = role.Sort;
                entity.Status = role.Status;
                entity.Remark = role.Remark;
                entity.UpdateTime = DateTime.Now;
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        public bool DeleteRole(int id, out string message)
        {
            message = "";

            var role = _db.SYS_Role.Find(id);
            if (role == null)
            {
                message = "角色不存在";
                return false;
            }

            if (role.RoleCode == SysRepository.AdminRoleCode)
            {
                message = "内置管理员角色不能删除";
                return false;
            }

            bool inUse = _db.SYS_User_Role.Any(x => x.RoleId == id);
            if (inUse)
            {
                message = "还有用户属于该角色，请先调整用户角色";
                return false;
            }

            _db.SYS_Role_Menu.RemoveRange(_db.SYS_Role_Menu.Where(x => x.RoleId == id).ToList());
            _db.SYS_Role.Remove(role);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        public List<int> GetRoleMenuIds(int roleId)
        {
            return _sys.GetMenuIdsByRoleId(roleId);
        }

        public bool SaveRoleMenus(int roleId, int[] menuIds, out string message)
        {
            message = "";

            var role = _db.SYS_Role.Find(roleId);
            if (role == null)
            {
                message = "角色不存在";
                return false;
            }

            _sys.SaveRoleMenus(roleId, menuIds ?? new int[0]);
            message = "权限已保存";
            return true;
        }

        #endregion

        #region 菜单

        public List<SYS_Menu> GetMenus()
        {
            return _sys.GetAllMenus();
        }

        public bool SaveMenu(SYS_Menu menu, out string message)
        {
            message = "";

            if (menu == null || string.IsNullOrWhiteSpace(menu.MenuName))
            {
                message = "名称不能为空";
                return false;
            }

            if (menu.Id == 0)
            {
                _db.SYS_Menu.Add(menu);
            }
            else
            {
                var entity = _db.SYS_Menu.Find(menu.Id);
                if (entity == null)
                {
                    message = "节点不存在";
                    return false;
                }

                entity.ParentId = menu.ParentId;
                entity.MenuName = menu.MenuName;
                entity.Url = menu.Url;
                entity.Icon = menu.Icon;
                entity.Sort = menu.Sort;
                entity.MenuType = menu.MenuType;
                entity.PermissionCode = menu.PermissionCode;
                entity.Status = menu.Status;
                entity.Remark = menu.Remark;
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        public bool DeleteMenu(int id, out string message)
        {
            message = "";

            bool hasChild = _db.SYS_Menu.Any(x => x.ParentId == id);
            if (hasChild)
            {
                message = "请先删除子节点";
                return false;
            }

            var menu = _db.SYS_Menu.Find(id);
            if (menu == null)
            {
                message = "节点不存在";
                return false;
            }

            _db.SYS_Role_Menu.RemoveRange(_db.SYS_Role_Menu.Where(x => x.MenuId == id).ToList());
            _db.SYS_Menu.Remove(menu);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        #endregion

        #region 配置与日志

        public string GetConfig(string key, string defaultValue = "")
        {
            return _sys.GetConfig(key, defaultValue);
        }

        public bool SetConfig(string key, string value, out string message)
        {
            message = "";

            if (string.IsNullOrWhiteSpace(key))
            {
                message = "配置键不能为空";
                return false;
            }

            _sys.SetConfig(key, value);
            message = "已保存";
            return true;
        }

        public List<SYS_LoginLog> GetLoginLogs(string keyword, int top)
        {
            var q = _db.SYS_LoginLog.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim();
                q = q.Where(x => x.UserName.Contains(kw) || x.Ip.Contains(kw));
            }

            return q.OrderByDescending(x => x.LoginTime).Take(top <= 0 ? 200 : top).ToList();
        }

        public List<SYS_OperLog> GetOperLogs(string keyword, int top)
        {
            var q = _db.SYS_OperLog.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim();
                q = q.Where(x => x.UserName.Contains(kw) || x.Module.Contains(kw) || x.Content.Contains(kw));
            }

            return q.OrderByDescending(x => x.CreateTime).Take(top <= 0 ? 200 : top).ToList();
        }

        public void WriteOperLog(int? userId, string userName, string module, string action, string content, string ip)
        {
            _sys.WriteOperLog(userId, userName, module, action, content, ip);
        }

        public List<SYS_Menu> GetVisibleMenus(int userId)
        {
            return _sys.GetVisibleMenus(userId);
        }

        public SYS_Company GetCompany()
        {
            var company = _db.SYS_Company.AsNoTracking().OrderBy(x => x.Id).FirstOrDefault();
            return company ?? new SYS_Company { CompanyName = "环境监测系统", ShortName = "环境监测" };
        }

        public bool SaveCompany(SYS_Company company, out string message)
        {
            message = "";

            if (company == null || string.IsNullOrWhiteSpace(company.CompanyName))
            {
                message = "企业名称不能为空";
                return false;
            }

            if (company.Id == 0)
            {
                company.CreateTime = DateTime.Now;
                _db.SYS_Company.Add(company);
            }
            else
            {
                var entity = _db.SYS_Company.Find(company.Id);
                if (entity == null)
                {
                    message = "记录不存在";
                    return false;
                }

                entity.CompanyName = company.CompanyName;
                entity.ShortName = company.ShortName;
                entity.Logo = company.Logo;
                entity.Contact = company.Contact;
                entity.Phone = company.Phone;
                entity.Address = company.Address;
                entity.Remark = company.Remark;
                entity.UpdateTime = DateTime.Now;
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        #endregion

        #region 报警推送层级

        public List<SYS_AlertLevel> GetAlertLevels(bool onlyEnabled)
        {
            var q = _db.SYS_AlertLevel.AsNoTracking().AsQueryable();
            if (onlyEnabled) q = q.Where(x => x.Enabled);
            return q.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToList();
        }

        public bool SaveAlertLevel(SYS_AlertLevel level, out string message)
        {
            message = "";

            if (level == null || string.IsNullOrWhiteSpace(level.LevelName))
            {
                message = "层级名称不能为空";
                return false;
            }

            level.LevelName = level.LevelName.Trim();

            if (level.EscalateMinutes < 0)
            {
                message = "超时分钟数不能为负数（0 表示最后一层不再升级）";
                return false;
            }

            bool dup = _db.SYS_AlertLevel.Any(x => x.LevelName == level.LevelName && x.Id != level.Id);
            if (dup)
            {
                message = "层级名称「" + level.LevelName + "」已存在";
                return false;
            }

            if (level.Id == 0)
            {
                level.CreateTime = DateTime.Now;
                _db.SYS_AlertLevel.Add(level);
            }
            else
            {
                var entity = _db.SYS_AlertLevel.Find(level.Id);
                if (entity == null)
                {
                    message = "层级不存在";
                    return false;
                }

                entity.LevelName = level.LevelName;
                entity.SortOrder = level.SortOrder;
                entity.EscalateMinutes = level.EscalateMinutes;
                entity.NotifySms = level.NotifySms;
                entity.Enabled = level.Enabled;
                entity.Remark = level.Remark;
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        public bool DeleteAlertLevel(int id, out string message)
        {
            message = "";

            var entity = _db.SYS_AlertLevel.Find(id);
            if (entity == null)
            {
                message = "层级不存在";
                return false;
            }

            // 还有用户挂在这个层级上就不让删，避免报警推不出去
            int used = _db.SYS_User.Count(x => x.AlertLevelId == id);
            if (used > 0)
            {
                message = "还有 " + used + " 个用户属于该层级，请先把他们改到别的层级";
                return false;
            }

            _db.SYS_AlertLevel.Remove(entity);
            _db.SaveChanges();
            message = "已删除";
            return true;
        }

        #endregion

        #region 配置体检

        /// <summary>实测每行占用（含索引），历史表 7919 行占 968KB ≈ 125 字节</summary>
        private const int BytesPerHistoryRow = 125;

        public ConfigHealthView GetConfigHealth()
        {
            var health = new ConfigHealthView();

            // 启用设备的上传频率（没设的按 1 秒算，和固件默认一致）
            var uploads = _db.MON_Device
                .Where(x => x.Status == 1)
                .Select(x => x.UploadIntervalSeconds)
                .ToList();

            health.DeviceCount = uploads.Count;
            health.NoUploadConfigured = uploads.All(x => !x.HasValue || x.Value <= 0);

            // 取最大上传频率，没设的按 1 秒算（和固件默认一致）
            int maxUpload = 1;
            foreach (var u in uploads)
            {
                if (u.HasValue && u.Value > maxUpload) maxUpload = u.Value;
            }
            health.MaxUploadSeconds = maxUpload;

            health.OnlineThreshold = GetConfigInt("Collect.OnlineThresholdSeconds", 15);
            health.SaveInterval = GetConfigInt("Collect.SaveIntervalSeconds", 5);
            health.KeepRawDays = GetConfigInt("Collect.KeepRawDays", 30);
            health.KeepMinuteDays = GetConfigInt("Collect.KeepMinuteDays", 180);
            health.HistoryKeepDays = GetConfigInt("Collect.HistoryKeepDays", 730);

            // 每台设备的指标数取实际平均，取不到就用 2
            int typeCount = 2;
            if (health.DeviceCount > 0)
            {
                int totalTypes = _db.MON_Device_Type.Count();
                if (totalTypes > 0) typeCount = Math.Max(1, totalTypes / health.DeviceCount);
            }

            // 实际入库密度：入库间隔和上传频率哪个大就按哪个（上传比入库慢时，每条都会被存）
            int effRaw = health.SaveInterval > 0
                ? Math.Max(health.SaveInterval, health.MaxUploadSeconds)
                : health.MaxUploadSeconds;
            if (effRaw <= 0) effRaw = 1;

            double perCycle = health.DeviceCount * typeCount;
            double rawPerDay = 86400.0 / effRaw * perCycle;
            double minutePerDay = 1440.0 * perCycle;
            double fiveMinPerDay = 288.0 * perCycle;

            int rawDays = health.KeepRawDays;
            int minuteDays = Math.Max(0, health.KeepMinuteDays - health.KeepRawDays);
            int fiveMinDays = Math.Max(0, health.HistoryKeepDays - health.KeepMinuteDays);

            double totalRows = rawPerDay * rawDays + minutePerDay * minuteDays + fiveMinPerDay * fiveMinDays;

            health.RowsPerDay = (long)rawPerDay;
            health.EstimatedGb = (decimal)Math.Round(totalRows * BytesPerHistoryRow / 1024.0 / 1024.0 / 1024.0, 2);

            // ---------- 冲突检查 ----------

            // 1. 离线阈值必须大于上传频率
            if (health.OnlineThreshold <= health.MaxUploadSeconds)
            {
                health.Errors.Add(new ConfigCheckItem
                {
                    Title = "离线判定阈值小于等于上传频率",
                    Detail = "设备最大上传频率 " + health.MaxUploadSeconds + " 秒，离线阈值只有 " + health.OnlineThreshold
                           + " 秒。设备刚报完就会被判离线，界面上会一直显示离线。把离线阈值调到至少 "
                           + (health.MaxUploadSeconds * 3) + " 秒。"
                });
            }

            // 2. 入库间隔小于等于上传频率 → 每条都会存，抽稀等于没设
            //    正确的搭配是「入库间隔 > 上传频率」（设备 1 秒报、系统 5 秒存）
            if (health.SaveInterval > 0 && health.SaveInterval <= health.MaxUploadSeconds)
            {
                health.Warnings.Add(new ConfigCheckItem
                {
                    Title = "历史入库间隔不会生效",
                    Detail = "入库间隔 " + health.SaveInterval + " 秒不小于上传频率 " + health.MaxUploadSeconds
                           + " 秒，每条数据都会被存下来，这个抽稀配置等于没设。要么把入库间隔改小，要么填 0（明确表示每条都存）。"
                });
            }

            // 3. 降采样阈值必须递增
            if (!(health.KeepRawDays > 0
                  && health.KeepMinuteDays > health.KeepRawDays
                  && health.HistoryKeepDays > health.KeepMinuteDays))
            {
                health.Errors.Add(new ConfigCheckItem
                {
                    Title = "分层保留天数配置不合理",
                    Detail = "要求「原始粒度天数(" + health.KeepRawDays + ") < 分钟粒度天数(" + health.KeepMinuteDays
                           + ") < 历史总保留(" + health.HistoryKeepDays + ")」。不满足时降采样会被跳过，数据会一直按原始粒度增长。"
                });
            }

            // 4. 容量提醒（Express 版单库上限 10GB）
            if (health.EstimatedGb >= 9m)
            {
                health.Errors.Add(new ConfigCheckItem
                {
                    Title = "预计占用接近或超过 10GB",
                    Detail = "按当前配置，历史表约 " + health.EstimatedGb + " GB。SQL Server Express 单库上限 10GB，"
                           + "会被写满。要么缩短保留天数、要么加大入库间隔，或者升级到 Standard 版。"
                });
            }
            else if (health.EstimatedGb >= 7m)
            {
                health.Warnings.Add(new ConfigCheckItem
                {
                    Title = "预计占用偏高",
                    Detail = "历史表约 " + health.EstimatedGb + " GB，已用掉 Express 10GB 上限的 "
                           + (int)(health.EstimatedGb / 10m * 100) + "%。留点余量更稳。"
                });
            }

            // 5. 上传频率没配
            if (health.NoUploadConfigured && health.DeviceCount > 0)
            {
                health.Warnings.Add(new ConfigCheckItem
                {
                    Title = "还没有设备设置上传频率",
                    Detail = "当前按设备默认（1 秒一报）估算。要省流量或降数据量，可到「设备管理」给设备设上传频率。"
                });
            }

            return health;
        }

        private int GetConfigInt(string key, int fallback)
        {
            try
            {
                string raw = GetConfig(key, "");
                if (int.TryParse(raw, out int v) && v >= 0) return v;
            }
            catch
            {
                // 读不到就用兜底值
            }
            return fallback;
        }

        #endregion
    }
}
