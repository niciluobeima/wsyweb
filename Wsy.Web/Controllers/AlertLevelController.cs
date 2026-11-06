using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.System;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 报警推送层级管理。层级数量不固定：现场要三层就建三行，要五层就建五行，
    /// SortOrder 决定谁先收到报警，EscalateMinutes 决定本级多久没确认就往上推。
    /// </summary>
    public class AlertLevelController : BaseController
    {
        public ActionResult Index()
        {
            return View(SysService.GetAlertLevels(false));
        }

        /// <summary>每层挂了多少人，列表里要显示，删层级前也能看出影响。</summary>
        public ActionResult List()
        {
            var levels = SysService.GetAlertLevels(false);
            var counts = new Dictionary<int, int>();

            foreach (var lv in levels)
            {
                counts[lv.Id] = 0;
            }

            var users = SysService.GetUsers(null);
            if (users != null)
            {
                foreach (var u in users)
                {
                    if (u.AlertLevelId.HasValue && counts.ContainsKey(u.AlertLevelId.Value))
                    {
                        counts[u.AlertLevelId.Value]++;
                    }
                }
            }

            return Ok(new
            {
                items = levels.Select(x => new
                {
                    x.Id,
                    x.LevelName,
                    x.SortOrder,
                    x.EscalateMinutes,
                    x.NotifySms,
                    x.Enabled,
                    x.Remark,
                    userCount = counts.ContainsKey(x.Id) ? counts[x.Id] : 0
                }).ToList()
            });
        }

        public ActionResult Get(int id)
        {
            var levels = SysService.GetAlertLevels(false);
            var level = levels.FirstOrDefault(x => x.Id == id);
            if (level == null) return Fail("层级不存在");

            return Ok(level);
        }

        [HttpPost]
        [PermissionFilter("alertlevel:edit")]
        public ActionResult Save(SYS_AlertLevel level)
        {
            string message;
            bool success = SysService.SaveAlertLevel(level, out message);

            if (success)
            {
                WriteLog("报警层级", level.Id == 0 ? "新增层级" : "编辑层级", level.LevelName);
            }

            return Result(success, message, new { id = level == null ? 0 : level.Id });
        }

        [HttpPost]
        [PermissionFilter("alertlevel:delete")]
        public ActionResult Delete(int id)
        {
            string message;
            bool success = SysService.DeleteAlertLevel(id, out message);

            if (success) WriteLog("报警层级", "删除层级", "Id=" + id);

            return Result(success, message, null);
        }
    }
}
