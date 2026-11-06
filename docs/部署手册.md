# 部署手册

面向现场实施：从一台干净的 Windows 服务器，把三个服务和数据库装起来。

---

## 一、环境清单

先确认服务器上有这些（缺哪个装哪个）：

| 项目 | 要求 | 怎么查 |
|---|---|---|
| 操作系统 | Windows Server 2012 R2 及以上 / Win10 及以上 | `winver` |
| .NET Framework | **4.8** | 注册表 `HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full` 的 Version ≥ 4.8 |
| .NET 运行时 | **8.0**（跑 Api 和 Job） | `dotnet --list-runtimes` 能看到 `Microsoft.AspNetCore.App 8.0.x` |
| IIS | 启用「Web 服务器(IIS)」角色，含 **ASP.NET 4.8**、**ISAPI 扩展**、**静态内容** | 打开 `http://localhost` 能看到 IIS 欢迎页 |
| SQL Server | 2012 及以上 | SSMS 能连上 |
| 浏览器 | Chrome / Edge 新版 | — |

> .NET 8 运行时下载：https://dotnet.microsoft.com/download/dotnet/8.0
> 装 `ASP.NET Core Runtime 8.0.x`（Hosting Bundle 更好，顺带支持 IIS 托管）

---

## 二、数据库部署

1. 用 SSMS 连上数据库实例（默认实例就是 `.` 或 `localhost`）
2. 依次执行：

```
DBScript\1.Table\001_CreateTables.sql
DBScript\5.Data\002_SeedData.sql
```

3. 确认结果：

```sql
USE WsyDb;
SELECT COUNT(*) FROM sys.tables;              -- 应为 22
SELECT COUNT(*) FROM SYS_Menu;                -- 应为 45（含按钮权限）
SELECT COUNT(*) FROM SYS_Menu WHERE MenuType=1;  -- 应为 13（菜单节点）
SELECT COUNT(*) FROM MON_Type;                -- 应为 12
SELECT COUNT(*) FROM SYS_AlertLevel;          -- 应为 3（工作人员/管理层/领导层）
```

两个脚本都是幂等的（`IF NOT EXISTS` 包裹），重复执行不会报错也不会重复插数据。

### 版本选择与容量

| 版本 | 单库上限 | 适用 |
|---|---|---|
| **Express** | **10 GB** | 预算为零时用，必须配分层降采样（见下） |
| Standard | 524 PB | 要 2 年以上的原始粒度数据 |
| Developer | 524 PB | **禁止生产**（许可证限制，只能开发测试） |

Express 下按 26 台设备 × 2 指标算：

| 保留策略 | 稳态占用 |
|---|---|
| 原始 30 天 + 分钟级 150 天 + 5 分钟级 550 天（**默认**） | **约 5.4 GB** ✅ |
| 全部原始粒度存 2 年 | 约 76 GB ❌ 超限 |

默认配置已经是分层降采样的安全值，**不需要额外调整**。相关参数在「系统设置 → 参数配置」：

- `Collect.HistoryKeepDays`（默认 730，总保留天数）
- `Collect.KeepRawDays`（默认 30，原始粒度天数）
- `Collect.KeepMinuteDays`（默认 180，分钟粒度天数）

三项必须递增，否则降采样会被跳过并打警告。改完可以在同一页顶部的「配置体检」看到预计占用。

### 数据库账号

默认用 **Windows 认证**（`Integrated Security=True`），IIS 和 Windows 服务用的都是本机账号，最省事。

如果 SQL Server 在另一台机器，需要改成 SQL 账号，改这两个文件：

- `Wsy.Web\Web.config` → `connectionStrings` 里的 `WsyDb`
- `Wsy.Api\appsettings.json` → `ConnectionStrings:WsyDb`
- `Wsy.Job\appsettings.json` → 同上

```xml
<add name="WsyDb"
     connectionString="Data Source=192.168.1.10;Initial Catalog=WsyDb;User ID=sa;Password=你的密码;MultipleActiveResultSets=True;TrustServerCertificate=True"
     providerName="System.Data.SqlClient" />
```

---

## 三、部署后台站点（Wsy.Web）

> **本节只在客户服务器上做。** 本机开发不适用——VS 里 F5 用的是自带的 IIS Express，
> 不需要装 IIS，也不会往系统 IIS 里注册任何站点。

### 3.1 发布

在 VS 里：

1. 右键 `Wsy.Web` → **发布**
2. 目标选「文件夹」，路径例如 `D:\Deploy\WsyWeb`
3. 配置选 Release → 发布

或者命令行（在开发机上）：

```bash
msbuild Wsy.Web\Wsy.Web.csproj /p:Configuration=Release /p:DeployOnBuild=true /p:PublishProfile=FolderProfile
```

### 3.2 建 IIS 站点

1. IIS 管理器 → 网站 → 右键「添加网站」
2. 网站名称：`WsyWeb`
3. 物理路径：`D:\Deploy\WsyWeb`
4. 端口：`8086`（现场也可以改成 80，改之前先确认端口没被别的系统占）
   - 查占用：`netstat -ano | findstr :8086`
   - 或直接在 IIS 管理器里看「网站」列表，已有站点的端口别撞
5. 应用程序池：新建 `WsyWebPool`
   - **.NET CLR 版本：v4.0**
   - **托管管道模式：集成**
6. 选中站点 → 「身份验证」→ 启用「匿名身份验证」
7. 给物理路径加权限：`IIS_IUSRS` 读 + 执行；如果要写日志，再给 `logs` 目录「修改」权限

### 3.3 验证

浏览器打开 `http://服务器IP:8086/`：

- 能看到登录页 → 站点通了
- 用 `admin / admin123` 登录 → 数据库通了
- 登录后左上角菜单正常显示 → 权限通了

登录不上先看 `D:\Deploy\WsyWeb\logs\` 下的日志文件。

---

## 四、部署接口服务（Wsy.Api）

### 4.1 发布

```bash
dotnet publish Wsy.Api\Wsy.Api.csproj -c Release -o D:\Deploy\WsyApi
```

### 4.2 方式一：装成 Windows 服务（推荐）

```cmd
sc.exe create WsyCollectorApi binPath= "D:\Deploy\WsyApi\Wsy.Api.exe" start= auto displayname= "环境监测采集接口"
sc.exe description WsyCollectorApi "传感器数据接入与小程序接口，端口 8899"
sc.exe start WsyCollectorApi
```

检查：`sc.exe query WsyCollectorApi` 应显示 `RUNNING`。

> 代码里已经调了 `UseWindowsService()`，服务模式下会自动把工作目录指到 exe 所在目录，
> 否则读不到 `appsettings.json` 会起不来。

### 4.3 方式二：IIS 托管（不想多一个服务时）

1. IIS 里新建站点，端口 `8899`，物理路径 `D:\Deploy\WsyApi`
2. 应用程序池选「无托管代码」
3. 确认装了 ASP.NET Core Hosting Bundle 8.0

### 4.4 验证

```cmd
curl http://localhost:8899/
```

返回 JSON 里有 `"status":"running"` 就算成功。
再打开 `http://localhost:8899/swagger` 能看到接口文档。

---

## 五、部署定时任务（Wsy.Job）

```bash
dotnet publish Wsy.Job\Wsy.Job.csproj -c Release -o D:\Deploy\WsyJob
```

```cmd
sc.exe create WsyMonitorJob binPath= "D:\Deploy\WsyJob\Wsy.Job.exe" start= auto displayname= "环境监测定时任务"
sc.exe description WsyMonitorJob "设备在线判定、过期数据清理、报警推送"
sc.exe start WsyMonitorJob
```

日志在 **Windows 事件查看器 → Windows 日志 → 应用程序**，来源 `WsyMonitorJob`。

### 三个任务的节奏

| 任务 | 频率 | 干什么 |
|---|---|---|
| 设备在线判定 | 60 秒 | 超时没上报的设备置为离线 |
| 报警推送 | 30 秒 | 扫未推送报警，发微信订阅消息 |
| 数据清理 | 6 小时 | 删过期历史数据（分批，不锁表） |

---

## 六、防火墙

只需要对外开放两个端口：

```cmd
netsh advfirewall firewall add rule name="WsyWeb" dir=in action=allow protocol=TCP localport=8086
netsh advfirewall firewall add rule name="WsyApi" dir=in action=allow protocol=TCP localport=8899
```

数据库 1433 **不要**对外开放，只允许内网访问。

> 传感器只在内网的话，8899 也不必对外。

---

## 七、上线检查清单

- [ ] 数据库 20 张表、41 条菜单、2 个监测类型（温度、湿度）都在
- [ ] 后台能用 admin 登录
- [ ] 后台改了 admin 密码（**必须做**）
- [ ] 新建了实际的操作员账号，分配了「值班员」角色
- [ ] 企业信息改成了客户名称
- [ ] 监测类型按现场实际情况维护（多余的停用）
- [ ] 设备型号按实际设备建好，勾对了可测指标
- [ ] 设备录入完毕，阈值设置符合现场要求
- [ ] 传感器指向 `http://服务器IP:8899/api/BoxData` 能上报成功
- [ ] 后台「实时数据」能看到数据跳动
- [ ] 手动制造一次超限，能看到报警产生
- [ ] `WsyJob` 服务在跑，掉线设备会变灰
- [ ] 历史数据 / 报警记录能导出 Excel 且中文不乱码
- [ ] 小程序能登录、能看数据、能看报警（见小程序接入说明）

---

## 八、日常运维

### 看服务状态

```cmd
sc.exe query WsyCollectorApi
sc.exe query WsyMonitorJob
```

### 重启

```cmd
sc.exe stop WsyCollectorApi && sc.exe start WsyCollectorApi
```

### 数据量控制

在后台「系统设置 → 参数配置」里调：

| 参数 | 默认 | 建议 |
|---|---|---|
| Collect.SaveIntervalSeconds | 0 | **传感器 1 秒一报时必须调**：设 5~10，历史表数据量降 80%~90%；0 表示每条都存 |
| Collect.HistoryKeepDays | 365 | 磁盘紧张调到 180 |
| Collect.DataKeepDays | 7 | 不用动 |
| Collect.OnlineThresholdSeconds | 120 | 传感器 1 分钟上报一次就保持 120；1 秒一报可降到 10~15 |
| Collect.StatusCheckSeconds | 15 | 掉线发现速度，越小越灵敏（5~600） |

> **30 台设备 × 1 秒一报的量级参考**：每天约 518 万行历史，30 天约 23 GB。
> 若客户机是 SQL Server Express（单库上限 10 GB），必须调 `Collect.SaveIntervalSeconds` 或缩短保留天数，否则约 12 天就会写满。

### 备份

只备份一个库就够：

```sql
BACKUP DATABASE WsyDb TO DISK = 'D:\Backup\WsyDb_20261103.bak' WITH INIT, COMPRESSION;
```

建议每天跑一次，保留 30 天。可以加到 SQL Server 代理作业里。

---

## 九、升级流程

1. 停服务：`sc.exe stop WsyCollectorApi`、`sc.exe stop WsyMonitorJob`
2. 备份数据库
3. 覆盖 `D:\Deploy\WsyWeb`、`WsyApi`、`WsyJob`（`appsettings.json` 和 `Web.config` 别覆盖，里面有现场配置）
4. 如果 `DBScript` 里有新的增量脚本，按序号执行
5. 启服务：`sc.exe start WsyCollectorApi`、`sc.exe start WsyMonitorJob`
6. 按第七节清单抽查几项

---

## 十、常见故障

| 现象 | 原因 | 处理 |
|---|---|---|
| 后台 500，日志报「未能加载 EntityFramework」 | `bin` 目录缺 DLL | 重新发布，别手工拷单个文件 |
| 后台能开但登录报错 | 数据库连不上 | 检查 Web.config 连接串；用 SSMS 同账号试连 |
| 登录提示「验证码已失效」 | Session 丢失 | 检查应用程序池是否被回收得太频繁；确认 IIS 的 Session 状态是 InProc |
| Api 服务启动即退出 | appsettings.json 找不到 / 连接串错 | 事件查看器看错误；确认 exe 同目录有 appsettings.json |
| 传感器上报返回「箱号未登记」 | 设备编号对不上 | 后台设备管理的「设备编号」必须和报文 BN 完全一致 |
| 上报成功但页面没数据 | 设备未启用对应指标 | 编辑设备，检查「监测指标」有没有勾上 |
| 报警一直在报同一件事 | 抑制时间设太短 | 参数配置里调大 `Alarm.SuppressMinutes` |
| 小程序请求全部失败 | 域名校验 / 服务不可达 | 开发者工具勾「不校验合法域名」；手机访问需 https |
