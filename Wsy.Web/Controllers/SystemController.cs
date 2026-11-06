using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.System;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 系统设置：用户、角色权限、菜单、企业信息、参数、日志。
    /// 所有授权类操作完成后都会清用户上下文缓存，权限立刻生效不用重新登录。
    /// </summary>
    public class SystemController : BaseController
    {
        #region 概览

        public ActionResult Index()
        {
            ViewBag.Stat = MonitorService.GetOverviewStat();
            ViewBag.UserCount = SysService.GetUsers(null).Count;
            ViewBag.RoleCount = SysService.GetRoles().Count;
            ViewBag.LastLogins = SysService.GetLoginLogs(null, 10);
            return View();
        }

        #endregion

        #region 用户

        public ActionResult Users(string keyword)
        {
            ViewBag.Keyword = keyword;
            ViewBag.Data = SysService.GetUsers(keyword);
            ViewBag.Roles = SysService.GetRoles();
            ViewBag.AlertLevels = SysService.GetAlertLevels(false);
            return View();
        }

        [HttpGet]
        public ActionResult UserList(string keyword)
        {
            var users = SysService.GetUsers(keyword);
            return Ok(users.Select(x => new
            {
                id = x.Id,
                userName = x.UserName,
                realName = x.RealName,
                phone = x.Phone,
                email = x.Email,
                status = x.Status,
                roleNames = x.RoleNames,
                lastLoginTime = x.LastLoginTime,
                lastLoginIp = x.LastLoginIp,
                remark = x.Remark
            }).ToList());
        }

        [HttpGet]
        public ActionResult UserGet(int id)
        {
            var user = SysService.GetUser(id);
            if (user == null) return Fail("用户不存在");

            var roleIds = SysService.GetUserRoleIds(id);

            return Ok(new
            {
                user = new
                {
                    id = user.Id,
                    userName = user.UserName,
                    realName = user.RealName,
                    phone = user.Phone,
                    email = user.Email,
                    status = user.Status,
                    remark = user.Remark,
                    alertLevelId = user.AlertLevelId
                },
                roleIds = roleIds
            });
        }

        [HttpPost]
        [PermissionFilter("user:edit")]
        public ActionResult UserSave(SYS_User user, string password, string roleIds)
        {
            if (user == null) return Fail("参数不正确");

            bool isNew = user.Id == 0;
            if (!HasPermission(isNew ? "user:add" : "user:edit"))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "用户的权限");
            }

            int[] ids = ParseIds(roleIds);

            string message;
            bool success = SysService.SaveUser(user, password, ids, out message);

            if (success)
            {
                // 角色变了，缓存要失效
                if (!isNew) UserContextCache.Remove(user.Id);
                WriteLog("用户管理", isNew ? "新增用户" : "编辑用户", user.UserName);
            }

            return Result(success, message, new { id = user.Id });
        }

        [HttpPost]
        [PermissionFilter("user:delete")]
        public ActionResult UserDelete(int id)
        {
            if (id == CurrentUserId) return Fail("不能删除当前登录的账号");

            string message;
            bool success = SysService.DeleteUser(id, out message);

            if (success)
            {
                UserContextCache.Remove(id);
                WriteLog("用户管理", "删除用户", "用户 Id=" + id);
            }

            return Result(success, message);
        }

        [HttpPost]
        [PermissionFilter("user:reset")]
        public ActionResult UserReset(int id, string newPassword)
        {
            string message;
            bool success = SysService.ResetPassword(id, newPassword, out message);

            if (success)
            {
                UserContextCache.Remove(id);
                WriteLog("用户管理", "重置密码", "用户 Id=" + id);
            }

            return Result(success, message);
        }

        #endregion

        #region 角色与授权

        public ActionResult Roles()
        {
            var menus = SysService.GetMenus();

            // 菜单树交给前端渲染，这里先序列化成 JSON，避免在 Razor 里写 lambda
            ViewBag.MenuJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                menus.Select(m => new
                {
                    id = m.Id,
                    parentId = m.ParentId,
                    name = m.MenuName,
                    type = m.MenuType,
                    code = m.PermissionCode
                }));

            ViewBag.Data = SysService.GetRoles();
            // 注意：这里不能写 ViewBag.Menus = menus，
            // 那个键是 _Layout 用来渲染左侧导航的（类型 List<MenuNode>），
            // 被这里的 List<SYS_Menu> 覆盖后布局页 as 转换失败，左侧菜单会整块消失。
            // 授权树走的是上面的 ViewBag.MenuJson，视图里不需要 menus 变量。
            return View();
        }

        [HttpGet]
        public ActionResult RoleList()
        {
            return Ok(SysService.GetRoles());
        }

        [HttpGet]
        public ActionResult RoleGet(int id)
        {
            var role = SysService.GetRole(id);
            if (role == null) return Fail("角色不存在");

            return Ok(new
            {
                role = role,
                menuIds = SysService.GetRoleMenuIds(id)
            });
        }

        [HttpPost]
        [PermissionFilter("role:save")]
        public ActionResult RoleSave(SYS_Role role)
        {
            if (role == null) return Fail("参数不正确");

            string message;
            bool success = SysService.SaveRole(role, out message);

            if (success)
            {
                UserContextCache.RemoveAll();
                WriteLog("角色权限", role.Id == 0 ? "新增角色" : "编辑角色", role.RoleName);
            }

            return Result(success, message, new { id = role.Id });
        }

        [HttpPost]
        [PermissionFilter("role:save")]
        public ActionResult RoleDelete(int id)
        {
            string message;
            bool success = SysService.DeleteRole(id, out message);

            if (success)
            {
                UserContextCache.RemoveAll();
                WriteLog("角色权限", "删除角色", "角色 Id=" + id);
            }

            return Result(success, message);
        }

        [HttpGet]
        public ActionResult RoleMenuIds(int id)
        {
            return Ok(SysService.GetRoleMenuIds(id));
        }

        /// <summary>保存角色授权。勾了父菜单会自动补上子菜单，避免出现「有菜单没按钮」。</summary>
        [HttpPost]
        [PermissionFilter("role:grant")]
        public ActionResult RoleGrant(int roleId, string menuIds)
        {
            int[] ids = ParseIds(menuIds);

            string message;
            bool success = SysService.SaveRoleMenus(roleId, ids, out message);

            if (success)
            {
                UserContextCache.RemoveAll();
                WriteLog("角色权限", "分配权限", "角色 Id=" + roleId + "，共 " + ids.Length + " 项");
            }

            return Result(success, message);
        }

        #endregion

        #region 菜单

        public ActionResult Menus()
        {
            var menus = SysService.GetMenus();

            ViewBag.MenuJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                menus.Select(m => new
                {
                    id = m.Id,
                    parentId = m.ParentId,
                    name = m.MenuName,
                    url = m.Url,
                    icon = m.Icon,
                    sort = m.Sort,
                    type = m.MenuType,
                    code = m.PermissionCode,
                    status = m.Status,
                    remark = m.Remark
                }));

            ViewBag.Data = menus;
            ViewBag.Icons = Wsy.Common.Constants.AppConstants.MenuIconPresets;
            return View();
        }

        [HttpGet]
        public ActionResult MenuList()
        {
            return Ok(SysService.GetMenus());
        }

        [HttpGet]
        public ActionResult MenuGet(int id)
        {
            var menu = SysService.GetMenus().FirstOrDefault(x => x.Id == id);
            if (menu == null) return Fail("节点不存在");
            return Ok(menu);
        }

        [HttpPost]
        [PermissionFilter("menu:save")]
        public ActionResult MenuSave(SYS_Menu menu)
        {
            if (menu == null) return Fail("参数不正确");

            string message;
            bool success = SysService.SaveMenu(menu, out message);

            if (success)
            {
                UserContextCache.RemoveAll();
                WriteLog("菜单管理", menu.Id == 0 ? "新增节点" : "编辑节点", menu.MenuName);
            }

            return Result(success, message, new { id = menu.Id });
        }

        [HttpPost]
        [PermissionFilter("menu:delete")]
        public ActionResult MenuDelete(int id)
        {
            string message;
            bool success = SysService.DeleteMenu(id, out message);

            if (success)
            {
                UserContextCache.RemoveAll();
                WriteLog("菜单管理", "删除节点", "节点 Id=" + id);
            }

            return Result(success, message);
        }

        #endregion

        #region 企业信息

        public ActionResult Company()
        {
            ViewBag.Data = SysService.GetCompany();
            return View();
        }

        [HttpPost]
        [PermissionFilter("company:save")]
        public ActionResult CompanySave(SYS_Company company)
        {
            if (company == null) return Fail("参数不正确");

            string message;
            bool success = SysService.SaveCompany(company, out message);

            if (success) WriteLog("企业信息", "保存", company.CompanyName);

            return Result(success, message, new { id = company.Id });
        }

        #endregion

        #region 参数配置

        public ActionResult Config()
        {
            // 只展示这几项，避免页面被无用参数撑满
            string[] keys =
            {
                "Collect.OnlineThresholdSeconds", "Collect.StatusCheckSeconds",
                "Collect.SaveIntervalSeconds",
                "Collect.DataKeepDays", "Collect.HistoryKeepDays",
                "Collect.KeepRawDays", "Collect.KeepMinuteDays",
                "Alarm.SuppressMinutes", "Alarm.PushEnabled", "Alarm.SmsEnabled",
                "Mini.AppId", "Mini.AppSecret", "Mini.SubscribeTemplateId",
                "Push.WeComWebhook"
            };

            var list = new List<SYS_Config>();

            foreach (var key in keys)
            {
                list.Add(new SYS_Config
                {
                    ConfigKey = key,
                    ConfigValue = SysService.GetConfig(key, ""),
                    Remark = ConfigRemark(key)
                });
            }

            ViewBag.Data = list;
            ViewBag.Health = SysService.GetConfigHealth();
            return View();
        }

        [HttpPost]
        [PermissionFilter("config:save")]
        public ActionResult ConfigSave(string key, string value)
        {
            string message;
            bool success = SysService.SetConfig(key, value, out message);

            if (success) WriteLog("参数配置", "修改", key + " = " + value);

            return Result(success, message);
        }

        /// <summary>
        /// 参数的中文名称 + 说明。后台只显示中文，不暴露 ConfigKey。
        /// 新增参数必须在这里补一条，否则页面上会没有说明。
        /// </summary>
        private static string ConfigRemark(string key)
        {
            switch (key)
            {
                case "Collect.OnlineThresholdSeconds": return "离线判定阈值（秒） — 超过该时长未收到数据即判设备离线。必须大于所有设备的「上传频率」，否则设备刚报完就被判离线";
                case "Collect.StatusCheckSeconds": return "在线巡检间隔（秒） — 越小掉线发现越快，范围 5~600";
                case "Collect.SaveIntervalSeconds": return "历史入库间隔（秒） — 0 表示每条都存；设 N 表示同一设备同一指标 N 秒内只存一条。要小于设备的「上传频率」才有意义，大于等于上传频率等于每条都存；报警点不受此限制";
                case "Collect.DataKeepDays": return "实时行保留（天） — 设备停用或长期断线、超过该天数没有新数据时，实时表里它那一行会被删掉；在线设备不受影响。必须填大于 0 的数，填 0 按默认 7 天处理";
                case "Collect.HistoryKeepDays": return "历史总保留（天） — 超过该天数的历史会被彻底删除。默认 730（2 年）；配合下面两项降采样，2 年数据约占 5.7 GB，Express 版（10GB 上限）装得下";
                case "Collect.KeepRawDays": return "原始粒度保留（天） — 最近 N 天保留全部分辨率数据（按入库间隔）。超过 N 天后自动降到「每分钟 1 条」，用于压容量。默认 30，必须小于下两项";
                case "Collect.KeepMinuteDays": return "分钟粒度保留（天） — 原始粒度到期后，数据在这个天数内保持「每分钟 1 条」；超过后再降到「每 5 分钟 1 条」。默认 180，必须小于历史总保留天数";
                case "Alarm.SuppressMinutes": return "报警抑制时长（分钟） — 同设备同指标在该时间内不重复报警";
                case "Alarm.PushEnabled": return "报警推送总开关 — 关闭后所有渠道（小程序、短信）都不再推送，只在系统里留记录";
                case "Alarm.SmsEnabled": return "短信推送开关 — 总开关开着时生效。关闭后报警只走小程序，不再发短信；层级里勾了「发短信」也不再发";
                case "Mini.AppId": return "小程序 AppId — 微信公众平台 → 开发管理 → 开发设置";
                case "Mini.AppSecret": return "小程序 AppSecret — 生成后只显示一次，注意保存";
                case "Mini.SubscribeTemplateId": return "订阅消息模板 ID — 微信公众平台 → 订阅消息 → 我的模板";
                case "Push.WeComWebhook": return "企业微信机器人 Webhook — 可选备用推送通道";
                default: return key;
            }
        }

        #endregion

        #region 日志

        public ActionResult LoginLogs(string keyword)
        {
            ViewBag.Keyword = keyword;
            ViewBag.Data = SysService.GetLoginLogs(keyword, 300);
            return View();
        }

        [HttpGet]
        public ActionResult LoginLogList(string keyword)
        {
            return Ok(SysService.GetLoginLogs(keyword, 300));
        }

        public ActionResult OperLogs(string keyword)
        {
            ViewBag.Keyword = keyword;
            ViewBag.Data = SysService.GetOperLogs(keyword, 300);
            return View();
        }

        [HttpGet]
        public ActionResult OperLogList(string keyword)
        {
            return Ok(SysService.GetOperLogs(keyword, 300));
        }

        #endregion

        #region 工具

        private static int[] ParseIds(string ids)
        {
            if (string.IsNullOrWhiteSpace(ids)) return new int[0];

            return ids.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                      .Select(s => { int v; return int.TryParse(s.Trim(), out v) ? v : 0; })
                      .Where(v => v > 0)
                      .Distinct()
                      .ToArray();
        }

        #endregion
    }
}
