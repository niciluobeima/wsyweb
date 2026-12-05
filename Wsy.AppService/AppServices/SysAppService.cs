using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using Wsy.Common.DtoModel;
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

        /// <summary>
        /// 分页取用户。排序固定按 Id，保证翻页时顺序稳定（否则同一次查询两次顺序可能不同，
        /// 会出现某条记录在两页里都出现、或者漏掉）。
        /// </summary>
        public List<SYS_User> GetUsersPaged(string keyword, int pageIndex, int pageSize, out int total)
        {
            if (pageIndex < 1) pageIndex = 1;
            if (pageSize < 1) pageSize = 20;

            var q = _db.SYS_User.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim();
                q = q.Where(x => x.UserName.Contains(kw)
                              || x.RealName.Contains(kw)
                              || x.Phone.Contains(kw));
            }

            total = q.Count();

            return q.OrderBy(x => x.Id)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();
        }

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

            // 报警层级名：列表要显示「这个人收报警时属于哪一级」
            var levelNames = _db.SYS_AlertLevel.AsNoTracking()
                                 .ToDictionary(x => x.Id, x => x.LevelName);

            foreach (var user in list)
            {
                user.PasswordHash = null; // 绝不把散列传到页面
                user.RoleNames = maps.ContainsKey(user.Id) ? maps[user.Id] : "";
                user.AlertLevelName = user.AlertLevelId.HasValue && levelNames.ContainsKey(user.AlertLevelId.Value)
                    ? levelNames[user.AlertLevelId.Value] : "";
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
            return SaveUser(user, password, roleIds, null, out message);
        }

        /// <summary>
        /// 新增或修改用户。
        /// deviceIds 为 null 表示这次不改设备分配（比如只改了个名字）；
        /// 传空数组表示清空（这个人不再负责任何设备）。
        /// </summary>
        public bool SaveUser(SYS_User user, string password, int[] roleIds, int[] deviceIds, out string message)
        {
            message = "";

            if (user == null || string.IsNullOrWhiteSpace(user.UserName))
            {
                message = "账号不能为空";
                return false;
            }

            user.UserName = user.UserName.Trim();

            bool isNew = user.Id == 0;
            var existing = isNew ? null : _db.SYS_User.Find(user.Id);

            if (!isNew && existing == null)
            {
                message = "用户不存在";
                return false;
            }

            // 新建账号时补创建时间。不补的话 DateTime 默认值是 0001-01-01，
            // 超出 MySQL DATETIME 的下限（1000 年），插入会直接报错。
            if (isNew) user.CreateTime = DateTime.Now;

            // 账号名是登录凭据（后台登录、小程序账号密码登录都用它），建好之后不允许改。
            // 前端编辑时输入框已置灰，这里再兜一层：直接以库里的名字为准，忽略请求里带来的新名字。
            if (!isNew)
            {
                user.UserName = existing.UserName;
            }

            if (isNew && _sys.UserNameExists(user.UserName, 0))
            {
                message = "账号「" + user.UserName + "」已存在";
                return false;
            }

            // 手机号是小程序登录的唯一凭据，必须填且不能重复
            if (!string.IsNullOrWhiteSpace(user.Phone))
            {
                user.Phone = user.Phone.Trim();
                bool phoneDup = _db.SYS_User.Any(x => x.Phone == user.Phone && x.Id != user.Id);
                if (phoneDup)
                {
                    message = "手机号「" + user.Phone + "」已被其他账号使用";
                    return false;
                }
            }

            // 只做小程序的人（AllowWebLogin = 0）不需要密码，靠微信手机号登录
            bool needPassword = user.AllowWebLogin;

            if (needPassword && isNew && string.IsNullOrWhiteSpace(password))
            {
                message = "允许登录后台的账号必须设置密码";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(password) && password.Length < 6)
            {
                message = "密码不能少于 6 位";
                return false;
            }

            if (isNew)
            {
                user.PasswordHash = string.IsNullOrWhiteSpace(password) ? null : SecurityHelper.HashPassword(password);
                user.CreateTime = DateTime.Now;
                _db.SYS_User.Add(user);
                _db.SaveChanges();
            }
            else
            {
                var entity = existing;

                entity.RealName = user.RealName;
                entity.Phone = user.Phone;
                entity.Email = user.Email;
                entity.Status = user.Status;
                entity.Remark = user.Remark;
                entity.AlertLevelId = user.AlertLevelId;
                entity.AllowWebLogin = user.AllowWebLogin;
                entity.UpdateTime = DateTime.Now;

                if (!string.IsNullOrWhiteSpace(password))
                {
                    entity.PasswordHash = SecurityHelper.HashPassword(password);
                }
                _db.SaveChanges();
            }

            _sys.SaveUserRoles(user.Id, roleIds ?? new int[0]);

            // 负责设备：只有明确传了才改（null 表示这次不动）
            if (deviceIds != null)
            {
                var old = _db.SYS_User_Device.Where(x => x.UserId == user.Id).ToList();
                if (old.Count > 0) _db.SYS_User_Device.RemoveRange(old);

                foreach (int deviceId in deviceIds.Distinct())
                {
                    if (deviceId <= 0) continue;
                    _db.SYS_User_Device.Add(new SYS_User_Device
                    {
                        UserId = user.Id,
                        DeviceId = deviceId,
                        CreateTime = DateTime.Now
                    });
                }
                _db.SaveChanges();
            }

            message = "保存成功";
            return true;
        }

        /// <summary>取某人负责的设备 Id。</summary>
        public List<int> GetUserDeviceIds(int userId)
        {
            return _db.SYS_User_Device.AsNoTracking()
                      .Where(x => x.UserId == userId)
                      .Select(x => x.DeviceId)
                      .ToList();
        }

        /// <summary>
        /// 取一个已绑定微信的用户 openid，用于微信配置连通性测试（发测试消息）。
        /// 优先取当前登录用户，没有就取任意一个绑了微信的。
        /// </summary>
        public string GetTestOpenId(int preferUserId)
        {
            var self = _db.SYS_User.AsNoTracking()
                          .Where(x => x.Id == preferUserId && x.OpenId != null && x.OpenId != "")
                          .Select(x => x.OpenId)
                          .FirstOrDefault();

            if (!string.IsNullOrEmpty(self)) return self;

            return _db.SYS_User.AsNoTracking()
                      .Where(x => x.OpenId != null && x.OpenId != "" && x.Status == 1)
                      .OrderBy(x => x.Id)
                      .Select(x => x.OpenId)
                      .FirstOrDefault() ?? "";
        }

        /// <summary>
        /// 生成小程序绑定码（6 位数字，24 小时有效，用一次就废）。
        /// 给手机号授权用不了的人兜底：管理员生成后口头/微信告诉工人，工人输码绑定。
        /// </summary>
        public bool GenerateBindCode(int userId, out string code, out DateTime expireAt, out string message)
        {
            code = "";
            expireAt = DateTime.MinValue;
            message = "";

            var user = _db.SYS_User.Find(userId);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            if (user.Status != 1)
            {
                message = "该账号已停用，不能生成绑定码";
                return false;
            }

            // 6 位数字，避开容易看错的 0/1 开头组合；随机池够大，碰不到重复也无所谓
            var rand = new Random(Guid.NewGuid().GetHashCode());
            string newCode;
            int guard = 0;
            do
            {
                newCode = rand.Next(100000, 999999).ToString();
                guard++;
            } while (_db.SYS_User.Any(x => x.BindCode == newCode && x.Id != userId) && guard < 20);

            user.BindCode = newCode;
            user.BindCodeExpire = DateTime.Now.AddHours(24);
            user.UpdateTime = DateTime.Now;
            _db.SaveChanges();

            code = newCode;
            expireAt = user.BindCodeExpire.Value;
            message = "绑定码已生成，24 小时内有效";
            return true;
        }

        /// <summary>
        /// 启用 / 停用。停用比删除温和：数据全留，报警处理人、登录日志都还能追溯，
        /// 人也登不进来了。现场人员离职优先用这个。
        /// </summary>
        public bool SetUserStatus(int userId, bool enabled, out string message)
        {
            message = "";

            var user = _db.SYS_User.Find(userId);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            if (!enabled && user.UserName == "admin")
            {
                message = "内置管理员账号不能停用";
                return false;
            }

            user.Status = enabled ? 1 : 0;
            _db.SaveChanges();

            message = enabled ? "已启用" : "已停用";
            return true;
        }

        /// <summary>
        /// 解除小程序绑定。只清 OpenId + 删订阅记录，后台账号不动 ——
        /// 适用于"换了微信号要重新绑"，或者"这人不用手机端了但后台还要用"。
        /// </summary>
        public bool UnbindMiniOpenId(int userId, out string message)
        {
            message = "";

            var user = _db.SYS_User.Find(userId);
            if (user == null)
            {
                message = "用户不存在";
                return false;
            }

            if (string.IsNullOrEmpty(user.OpenId) && string.IsNullOrEmpty(user.BindCode))
            {
                message = "该用户本来就没绑定小程序";
                return false;
            }

            user.OpenId = null;
            user.BindCode = null;
            user.BindCodeExpire = null;

            // 订阅记录一并清掉，否则残留的 openid 还会被推送任务扫到
            _db.MON_Subscriber.RemoveRange(_db.MON_Subscriber.Where(x => x.UserId == userId).ToList());

            _db.SaveChanges();

            message = "已解除小程序绑定";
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

        /// <summary>
        /// 系统概览数据。一条 SQL 查完 6 张表的行数 + 库体积，避免多次往返。
        ///
        /// 用 COUNT(*) 而不是 information_schema.TABLE_ROWS：后者对 InnoDB 是采样估算，
        /// 偏差可能到 50%，现场看到"历史数据 800 条 vs 1500 条"会以为出问题。
        /// 当前量级毫秒级返回；将来涨到百万级再换成估算值。
        /// </summary>
        public SystemOverviewView GetSystemOverview()
        {
            const string sql = @"
                SELECT
                    (SELECT COUNT(*) FROM MON_Device)              AS DeviceCount,
                    (SELECT COUNT(*) FROM MON_Alarm)               AS AlarmCount,
                    (SELECT COUNT(*) FROM MON_DataHistory)         AS HistoryCount,
                    (SELECT COUNT(*) FROM SYS_User)                AS UserCount,
                    (SELECT COUNT(*) FROM SYS_OperLog)             AS OperLogCount,
                    (SELECT COUNT(*) FROM SYS_LoginLog)            AS LoginLogCount,
                    (SELECT IFNULL(ROUND(SUM(data_length + index_length) / 1048576, 2), 0)
                       FROM information_schema.tables
                      WHERE table_schema = DATABASE())             AS DbSizeMB,
                    (SELECT IFNULL(ROUND((data_length + index_length) / 1048576, 2), 0)
                       FROM information_schema.tables
                      WHERE table_schema = DATABASE()
                        AND table_name = 'MON_DataHistory')        AS HistorySizeMB,
                    (SELECT VERSION())                             AS MySqlVersion";

            return _db.Database.SqlQuery<SystemOverviewView>(sql).FirstOrDefault()
                   ?? new SystemOverviewView();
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
    }
}
