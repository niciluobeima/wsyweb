using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Common.DtoModel;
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

            // 数据规模：各表行数 + 库体积（一次查询）
            ViewBag.Overview = SysService.GetSystemOverview();

            // 服务状态：和首页共用同一套心跳判定
            ViewBag.Heartbeats = TaskHeartbeatStatus.BuildAll(MonitorService.GetHeartbeats());

            // 运行环境。注意这是 IIS 工作进程的信息：
            // 应用池空闲回收会重启进程，所以"运行时长"指的是本次进程活了多久，
            // 不是站点上线的时长 —— 现场别拿它当"系统跑了多少天"。
            ViewBag.OsVersion = Environment.OSVersion.VersionString;
            ViewBag.RuntimeVersion = System.Runtime.InteropServices.RuntimeEnvironment.GetSystemVersion();

            try
            {
                var start = System.Diagnostics.Process.GetCurrentProcess().StartTime;
                var span = DateTime.Now - start;
                ViewBag.ProcessStart = start.ToString("yyyy-MM-dd HH:mm");
                ViewBag.Uptime = span.TotalDays >= 1
                    ? ((int)span.TotalDays) + " 天 " + span.Hours + " 小时"
                    : (span.Hours > 0 ? span.Hours + " 小时 " + span.Minutes + " 分钟" : span.Minutes + " 分钟");
            }
            catch
            {
                ViewBag.ProcessStart = "";
                ViewBag.Uptime = "";
            }

            return View();
        }

        #endregion

        #region 用户

        public ActionResult Users(string keyword, int page = 1)
        {
            const int pageSize = 20;

            if (page < 1) page = 1;

            int total;
            var list = SysService.GetUsersPaged(keyword, page, pageSize, out total);

            // 页码越界（比如删掉最后一个用户后还停在末页）时回到最后一页，
            // 否则用户看到的是空表格，会以为数据没了
            int pageCount = total == 0 ? 1 : (total + pageSize - 1) / pageSize;
            if (page > pageCount)
            {
                page = pageCount;
                list = SysService.GetUsersPaged(keyword, page, pageSize, out total);
            }

            ViewBag.Keyword = keyword;
            ViewBag.Data = list;
            ViewBag.Total = total;
            ViewBag.PageIndex = page;
            ViewBag.PageSize = pageSize;
            ViewBag.PageCount = pageCount;

            // 小程序订阅情况：列表里直接显示"还剩几次推送"和"解绑"入口，
            // 这样人员管理不用再跳到另一个页面（原来有个独立的小程序管理页，职责重叠）
            var subs = MonitorService.GetSubscribers(null) ?? new List<Wsy.Common.DtoModel.SubscriberView>();
            var remainMap = new Dictionary<int, int>();
            var subIdMap = new Dictionary<int, int>();
            foreach (var sb in subs)
            {
                remainMap[sb.UserId] = sb.RemainCount;
                subIdMap[sb.UserId] = sb.Id;
            }
            ViewBag.RemainMap = remainMap;
            ViewBag.SubIdMap = subIdMap;

            ViewBag.Roles = SysService.GetRoles();
            ViewBag.AlertLevels = SysService.GetAlertLevels(false);
            // 负责设备多选要用，一次给全（设备不多，不分页）
            ViewBag.Devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 500 }).Items;
            return View();
        }

        [HttpGet]
        public ActionResult UserGet(int id)
        {
            var user = SysService.GetUser(id);
            if (user == null) return Fail("用户不存在");

            var roleIds = SysService.GetUserRoleIds(id);
            var deviceIds = SysService.GetUserDeviceIds(id);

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
                    alertLevelId = user.AlertLevelId,
                    allowWebLogin = user.AllowWebLogin
                },
                roleIds = roleIds,
                deviceIds = deviceIds
            });
        }

        [HttpPost]
        [PermissionFilter("user:edit")]
        public ActionResult UserSave(SYS_User user, string password, string roleIds, string deviceIds)
        {
            if (user == null) return Fail("参数不正确");

            bool isNew = user.Id == 0;
            if (!HasPermission(isNew ? "user:add" : "user:edit"))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "用户的权限");
            }

            int[] ids = ParseIds(roleIds);

            // deviceIds 传 null 表示不改设备分配；传空字符串表示清空
            int[] devIds = deviceIds == null ? null : ParseIds(deviceIds);

            string message;
            bool success = SysService.SaveUser(user, password, ids, devIds, out message);

            if (success)
            {
                // 角色变了，缓存要失效
                if (!isNew) UserContextCache.Remove(user.Id);
                WriteLog("用户管理", isNew ? "新增用户" : "编辑用户", user.UserName);
            }

            return Result(success, message, new { id = user.Id });
        }

        [HttpPost]
        [PermissionFilter("user:edit")]
        public ActionResult UserBindCode(int id)
        {
            string code, message;
            DateTime expireAt;

            bool success = SysService.GenerateBindCode(id, out code, out expireAt, out message);

            if (success)
            {
                WriteLog("用户管理", "生成小程序绑定码", "用户Id=" + id);
            }

            return Result(success, message, new { code, expireAt = expireAt.ToString("yyyy-MM-dd HH:mm") });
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
                "Collect.HistoryMaxRowsPerMetric",
                "Alarm.SuppressMinutes", "Alarm.PushEnabled",
                "Alarm.RecoverNormalCount",
                // Alarm.SmsEnabled 先不展示：短信通道还没接入，摆出来只会让人以为配上就能发短信。
                // 接入服务商后把这一项加回来即可，配置值和代码位都保留着。
                //
                // Mini.* 三项也移走了：已统一到「小程序管理」页（System 设置 → 小程序管理），
                // 两边都能改的话，运维改完不知道哪个生效，配置值仍在 SYS_Config 里没动。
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
                case "Collect.OnlineThresholdSeconds": return "离线判定阈值（秒） — 超过该时长未收到数据即判离线。建议设为设备实际「上报周期」的 2~3 倍（上报 6 秒就填 15~20 秒）：太小会因网络抖动误判掉线，太大掉线发现慢";
                case "Collect.StatusCheckSeconds": return "在线巡检间隔（秒） — 多久扫一次设备状态，越小掉线发现越快，范围 5~600";
                case "Collect.SaveIntervalSeconds": return "历史入库间隔（秒） — 0（推荐）表示每条上报都写历史；填 N 表示同一设备同一指标 N 秒内只保留第一条，其余丢弃。作用是设备上报很密（如 1 秒一次）时防止历史表膨胀。判定只看「距上次入库过了多久」，与设备上报周期无关；报警数据不受此限制，一定会入库";
                case "Collect.DataKeepDays": return "实时行保留（天） — 设备停用或长期断线、超过该天数没有新数据时，实时表里它那一行会被删掉；在线设备不受影响。必须填大于 0 的数，填 0 按默认 7 天处理";
                case "Collect.HistoryKeepDays": return "历史数据保留（天） — 超过该天数的历史会被彻底删除，默认 730（2 年）。磁盘占用取决于上报周期：26 台设备 6 秒上报约 60 GB，30 秒上报约 12 GB。磁盘够就留长一点";
                case "Collect.HistoryMaxRowsPerMetric": return "历史行数上限（行/设备指标） — 每台设备的每个指标最多保留多少行历史，超出后从最旧的开始删，默认 1000000（100 万行）。换算天数 = 行数 ÷（86400 ÷ 上报周期秒）：1 秒上报约 11.6 天、6 秒约 69 天、30 秒约 347 天、60 秒约 694 天。填 0 表示关闭这一道，只按上面的「历史数据保留（天）」删";
                case "Alarm.SuppressMinutes": return "报警抑制时长（分钟） — 同设备同指标在该时间内不重复报警";
                case "Alarm.RecoverNormalCount": return "自动恢复次数 — 数值回到正常范围后，连续这么多次读数才把报警置为「已恢复」并停止向上级升级推送，默认 3。填 0 表示关闭自动恢复，退回纯人工确认。设备上报越慢，这个次数对应的时长越长（上报 60 秒填 3 就约 3 分钟），想更快恢复就调小";
                case "Alarm.PushEnabled": return "报警推送总开关 — 关闭后所有渠道都不再推送（小程序订阅消息，将来接入短信后也包含短信），只在系统里留记录";
                case "Alarm.SmsEnabled": return "短信推送开关（暂未启用） — 短信通道还没接入，这一项填任何值都不会生效。等接入短信服务商后再开放";
                case "Mini.AppId": return "小程序 AppId — 微信公众平台 → 开发管理 → 开发设置";
                case "Mini.AppSecret": return "小程序 AppSecret — 生成后只显示一次，注意保存";
                case "Mini.SubscribeTemplateId": return "订阅消息模板 ID — 微信公众平台 → 订阅消息 → 我的模板，字段需为 thing1 / thing2 / time3";
                default: return key;
            }
        }

        /// <summary>
        /// 微信配置连通性检测：四步走，把微信原始错误码直接返回给界面。
        /// 现场填完 AppId/Secret/模板后点一下就知道通不通，不用等真报警。
        /// </summary>
        [HttpPost]
        [PermissionFilter("config:save")]
        public ActionResult TestWeChat()
        {
            string appId = SysService.GetConfig("Mini.AppId", "");
            string appSecret = SysService.GetConfig("Mini.AppSecret", "");
            string templateId = SysService.GetConfig("Mini.SubscribeTemplateId", "");

            string openId = SysService.GetTestOpenId(CurrentUserId);

            var steps = WeChatProbe.Run(appId, appSecret, templateId, openId);

            WriteLog("参数配置", "微信连通性检测", "共 " + steps.Count + " 步");

            return Ok(new { steps, hasOpenId = !string.IsNullOrEmpty(openId) });
        }

        #endregion

        #region 日志

        public ActionResult LoginLogs(string keyword)
        {
            ViewBag.Keyword = keyword;
            ViewBag.Data = SysService.GetLoginLogs(keyword, 300);
            return View();
        }

        public ActionResult OperLogs(string keyword)
        {
            ViewBag.Keyword = keyword;
            ViewBag.Data = SysService.GetOperLogs(keyword, 300);
            return View();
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
