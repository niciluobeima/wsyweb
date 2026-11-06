using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.System;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 左侧菜单节点。把扁平的 SYS_Menu 组装成两级树，
    /// _Layout 直接两层循环渲染，不用在前端写递归。
    /// </summary>
    public class MenuNode
    {
        public SYS_Menu Menu { get; set; }

        public List<MenuNode> Children { get; set; }

        /// <summary>当前页是否落在本节点或其子节点上（用于高亮）</summary>
        public bool IsActive { get; set; }

        public MenuNode()
        {
            Children = new List<MenuNode>();
        }

        /// <summary>把扁平菜单组装成两级树。</summary>
        public static List<MenuNode> Build(List<SYS_Menu> menus, string currentPath)
        {
            if (menus == null || menus.Count == 0) return new List<MenuNode>();

            var roots = menus.Where(x => x.ParentId == 0)
                             .OrderBy(x => x.Sort)
                             .Select(x => new MenuNode { Menu = x })
                             .ToList();

            var rootMap = roots.ToDictionary(x => x.Menu.Id);

            foreach (var child in menus.Where(x => x.ParentId != 0).OrderBy(x => x.Sort))
            {
                MenuNode parent;
                if (rootMap.TryGetValue(child.ParentId, out parent))
                {
                    parent.Children.Add(new MenuNode { Menu = child });
                }
            }

            // 标记当前激活项
            string path = (currentPath ?? "").TrimEnd('/').ToLowerInvariant();

            foreach (var node in roots)
            {
                foreach (var child in node.Children)
                {
                    if (UrlMatch(child.Menu.Url, path)) child.IsActive = true;
                }

                if (UrlMatch(node.Menu.Url, path) || node.Children.Any(x => x.IsActive))
                {
                    node.IsActive = true;
                }
            }

            return roots;
        }

        private static bool UrlMatch(string menuUrl, string path)
        {
            if (string.IsNullOrEmpty(menuUrl) || string.IsNullOrEmpty(path)) return false;

            string url = menuUrl.TrimEnd('/').ToLowerInvariant();

            // 首页要精确匹配，否则所有页面都会点亮「首页」
            if (url == "/home/index") return path == "/home" || path == "/home/index";

            return path.StartsWith(url, StringComparison.Ordinal);
        }
    }
}
