using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Wsy.Job.Hosting
{
    /// <summary>
    /// appsettings.json 的读取器，替代 net8 里的 IConfiguration。
    ///
    /// net48 没有内置的 json 配置系统，这里用 Newtonsoft 读一次缓存在静态字段里：
    /// 配置改了要重启服务（跟原来一致，原先的 IConfiguration 也不是热加载的）。
    ///
    /// 路径写法与原来保持一致：`Collect:OnlineThresholdSeconds`、`MiniProgram:AppId`。
    /// </summary>
    public static class AppSettings
    {
        private static readonly object LoadLock = new object();
        private static JObject _root;

        /// <summary>配置文件路径：与 exe 同目录</summary>
        public static string FilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json"); }
        }

        private static JObject Root
        {
            get
            {
                if (_root != null) return _root;

                lock (LoadLock)
                {
                    if (_root != null) return _root;

                    string path = FilePath;
                    if (!File.Exists(path))
                    {
                        throw new FileNotFoundException(
                            "找不到配置文件 appsettings.json（应与 Wsy.Job.exe 在同一目录）：" + path, path);
                    }

                    _root = JObject.Parse(File.ReadAllText(path));
                    return _root;
                }
            }
        }

        /// <summary>
        /// 取连接串：ConnectionStrings:WsyDb
        /// </summary>
        public static string GetConnectionString(string name)
        {
            JToken token = Root.SelectToken("ConnectionStrings." + name);
            return token == null || token.Type == JTokenType.Null ? null : token.ToString();
        }

        /// <summary>
        /// 取配置值，支持 `A:B:C` 冒号路径。缺失或类型不符时返回 defaultValue。
        /// </summary>
        public static T GetValue<T>(string path, T defaultValue)
        {
            if (string.IsNullOrWhiteSpace(path)) return defaultValue;

            try
            {
                JToken token = Root.SelectToken(path.Replace(':', '.'));
                if (token == null || token.Type == JTokenType.Null) return defaultValue;

                return token.Value<T>();
            }
            catch
            {
                // 类型转换失败（比如配了空字符串却要 int）按默认值处理，不能让任务起不来
                return defaultValue;
            }
        }

        /// <summary>取字符串配置，缺失返回空串（不是 null），方便直接比较。</summary>
        public static string GetString(string path)
        {
            return GetValue(path, "") ?? "";
        }

        /// <summary>重新加载，仅测试用。</summary>
        public static void Reload()
        {
            lock (LoadLock)
            {
                _root = null;
            }
        }
    }
}
