# 内网穿透（frp）落地包

> 场景：客户要求业务数据留在厂内，但小程序要发正式版（必须能从公网访问 https 域名）。
> 做法：云服务器只跑 frps 做"门"，厂内跑 frpc 主动连出去，云上只有密文，没有数据和代码。

```
工人手机 4G ──https:443──> 云服务器 frps ──隧道 7001──> 厂内 frpc ──> 本机 IIS 8443
                                                                        │
                                                                   证书在这里
```

本目录文件：

| 文件 | 放哪 | 说明 |
|---|---|---|
| `frps.toml` | 云服务器 `C:\frp\` | 服务端配置（含已生成的 token 与面板密码） |
| `frpc.toml` | 厂内服务器 `C:\frp\` | 客户端配置，**要改 serverAddr** |
| `install-frps.cmd` | 云服务器 `C:\frp\` | 注册 frps 为 Windows 服务 |
| `install-frps-linux.sh` | 云服务器（Ubuntu/Debian） | 一条命令装好 frps + systemd 开机自启 |
| `install-frpc.cmd` | 厂内服务器 `C:\frp\` | 注册 frpc 为 Windows 服务 |

`install-frps.cmd`、`install-frpc.cmd` 依赖同目录下的 `nssm.exe`（https://nssm.cc/download ，取 `win64\nssm.exe`）；
`install-frps-linux.sh` 不需要任何额外依赖。

> **配置自检（推荐先跑）**：frp 自带校验命令，改完配置先执行
> ```
> frps verify -c frps.toml        （云上）
> frpc verify -c frpc.toml        （厂内）
> ```
> 输出 `frps: the configuration file ... syntax is ok` 即为正确。比直接启动再看日志快得多。

---

## 一、云服务器（约 15 分钟）

1. **安全组放行两个端口**

   | 端口 | 来源 | 用途 |
   |---|---|---|
   | 443 | 0.0.0.0/0 | 手机、微信访问 |
   | 7001 | **只填厂区出口 IP** | frpc 连进来，能收窄就收窄 |

2. 下载 frp：https://github.com/fatedier/frp/releases
   - Windows：`frp_*_windows_amd64.zip`，解压后把 `frps.exe` 放到 `C:\frp\`
   - Linux：`frp_*_linux_amd64.tar.gz`，解压得到 `frps`（无扩展名）

3. 把本目录的配置和安装脚本一起放过去

   - Windows：`frps.toml`、`install-frps.cmd`、`nssm.exe` → `C:\frp\`
   - Linux：`frps.toml`、`install-frps-linux.sh` 与 `frps` 同一目录

4. 安装

   - Windows：管理员运行 `install-frps.cmd`
   - Linux：`sudo bash install-frps-linux.sh`（脚本会先跑 `frps verify` 校验配置，再装 systemd 服务）

5. 验证：浏览器打开 `http://127.0.0.1:7500`，用 `frps.toml` 里的账号密码登录，
   面板里能看到 `https-web` 代理（此时应显示 offline，等厂内那边起来）

---

## 二、厂内服务器（约 30 分钟，含证书）

1. **先让 IIS 在 8443 上提供 https**

   - IIS 建站点，物理路径 `D:\wsy\web`，应用池 v4.0 集成、闲置超时 0、定时回收 0
   - 绑定：`https` / 端口 **8443** / 主机名 = 你的域名 / 选证书
   - 证书怎么来：域名备案通过后，在云厂商申请免费 DV 证书（DNS 验证），
     导出 `.pfx` 导入 IIS（个人 → 导入 → 输入密码）

2. 下载 frp（同上），把 `frpc.exe` 放到 `C:\frp\`

3. 把本目录的 `frpc.toml`、`install-frpc.cmd`、`nssm.exe` 放进 `C:\frp\`

4. **改 `frpc.toml` 第一行的 `serverAddr`** 为云服务器公网 IP

5. 管理员运行 `install-frpc.cmd`（脚本会检查是否还留着占位 IP，忘了改会直接报错）

6. 验证隧道：

   ```
   厂内：netstat -ano | findstr 7001      → 应有 ESTABLISHED
   厂内：type C:\frp\frpc.log             → 有 "start proxy success"
   云上：http://127.0.0.1:7500            → https-web 状态 online
   手机 4G：https://你的域名               → 能打开登录页，证书无警告
   ```

---

## 三、域名与备案（并行做，7~20 个工作日）

1. 域名 A 记录 → 云服务器公网 IP
2. **先解析再提交备案**（审核会校验域名是否指向这台服务器）
3. 备案通过前，80/443 会被运营商拦截，此时只能 `https://公网IP:8443` 之类临时验证

---

## 四、小程序侧（备案通过后）

1. 微信公众平台 → 开发管理 → 服务器域名 → request 合法域名填 `https://你的域名`
   （**不能带端口**，每月最多改 5 次）
2. 后台「参数配置」填 `Mini.AppId`、`Mini.AppSecret`、`Mini.SubscribeTemplateId`，
   并把 `Alarm.PushEnabled` 改成 true
3. `Wsy.Miniprogram/app.js` 的 `DEFAULT_API_BASE` 改成 `https://你的域名`
4. 上传代码 → 体验版自测 → 提审

---

## 五、故障对照

| 现象 | 原因 | 排查 |
|---|---|---|
| 云上面板显示 offline | frpc 没连上 | 厂内 `frpc.log`；检查 serverAddr、7001 是否放行 |
| 面板 online 但 https 打不开 | 本地 8443 没起来 | 厂内 `curl -k https://127.0.0.1:8443` |
| 浏览器证书报错 | 证书域名不匹配 / 8086 站点被访问 | 证书 CN 必须等于访问域名；确认访问的是 443 |
| 能打开但接口 502 | IIS 反代规则或 ARR 没配 | 见 `../docs/公网部署清单.md` 7.2 |
| 小程序提示域名不合法 | 后台没配 request 域名，或带了端口 | 重新配置，等 10 分钟生效 |
| 厂内正常、4G 打不开 | 云安全组没放 443 | 云控制台检查 |

## 六、安全清单

- [ ] `auth.token` 已改成随机串（本包已生成，**不要提交到公开仓库**）
- [ ] 云安全组 7001 只对厂区出口 IP 开放
- [ ] 云上只开 443 + 7001，不开 8086 / 8899 / 3389 以外的端口
- [ ] 数据库 3306 不对任何公网开放
- [ ] frps 面板 7500 只监听 `127.0.0.1`
- [ ] 证书到期前续期（免费 DV 通常 90 天~1 年）
