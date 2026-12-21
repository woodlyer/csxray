# CsXray - 基于 C# (.NET Framework 4.8 / WPF) 实现的通用代理客户端

CsXray 是 **WinXray** 的 C# / WPF 完整重构版本，基于 Windows 原生内置的 **.NET Framework 4.8 + WPF (MVVM)** 开发。  
**零第三方 DLL 依赖，主程序体积仅 ~300 KB，Windows 10 / 11 开箱即用，无需额外安装任何运行库。**

👉 **[前往 Releases 页面下载 v0.1](../../releases)**

---

## 📝 v0.1 更新内容

- **1:1 还原 WinXray 经典界面**：无边框白橙渐变标题栏、左侧活力橙导航栏（首页 / 配置 / 工具 / 退出）、8 列全网格服务器列表、中间快捷控制栏、底部纯黑等宽日志控制台；
- **迁移至 .NET Framework 4.8（零依赖绿色单文件）**：移除所有外部 DLL 依赖，采用系统内置组件实现 JSON 解析、系统代理与托盘常驻，Win10/11 双击即跑；
- **全新应用图标**：内置多分辨率透明底翠绿纸飞机图标（`Assets/app.ico`）；
- **完整 4 标签配置中心**：
  1. **代理端口 / 高级配置**：默认端口 **1080 (SOCKS) / 1082 (HTTP) / 1083 (PAC)**，支持测速并发数与异常巡检间隔滑块、本机/局域网 PAC 地址复制、允许局域网连接（`0.0.0.0`）、GitHub Git 代理提速开关、开机自启；
  2. **订阅管理**：支持多订阅源增删改、单独启用/禁用、全部启用与一键更新订阅；
  3. **服务器配置 (JSON)**：支持直接编辑节点 JSON 数组或批量粘贴多行分享链接；
  4. **Core 配置 (JSON)**：支持自定义编辑 Xray 内核模板、一键重置默认防泄漏配置及调用 `xray.exe run -test` 即时校验；
- **防 DNS 泄漏核心配置**：默认采用 `"domainStrategy": "AsIs"` + 国内外智能 DoH DNS 分流 + `UseIPv4` 策略，无 BOM UTF-8 规范写入 `config.json`；
- **标准 WinINet 系统代理与原生 PAC 服务**：通过 `INTERNET_OPTION_PER_CONNECTION_OPTION` 完整联动 Win10/11 系统代理与「使用设置脚本」开关，内置原生 `TcpListener` 本地 PAC 服务（无需管理员权限）；
- **系统托盘与异常自动重连**：点击右上角 `×` 最小化至托盘保持后台代理，左下角「退出」或托盘右键彻底退出并自动恢复直连；内置启动 250ms 存活检测与定时 Watchdog 自动重连；
- **实用工具箱**：代理连通性测试（Google 204）、全节点并发测速、一键清空系统 DNS 缓存、在线 DNS 泄漏检测（[who.1ms.dog](https://who.1ms.dog/zh-cn/)）、UUID 生成与桌面快捷方式创建。

---

## ✨ 支持的协议与特性

- **协议支持**：`VMess`、`VLESS`（含 `REALITY`）、`Trojan`、`Shadowsocks`、`Hysteria 2`、`TUIC`、`SOCKS5`、`HTTP`；
- **传输层**：`TCP`、`WebSocket`、`gRPC`、`HTTPUpgrade`、`QUIC`；
- **分享链接**：支持 `vmess://`、`vless://`、`trojan://`、`ss://`、`hysteria2://`、`hy2://`、`tuic://` 及 JSON 数组批量导入导出；
- **进程防残留**：基于 Windows `JobObject`（`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`）托管 `xray.exe`，退出或异常崩溃绝不残留子进程。

---

## 📁 目录结构

```text
CsXray/
├── CsXray.sln                  # Visual Studio 2022 解决方案文件
├── CsXray.csproj               # .NET Framework 4.8 WPF 项目文件
├── Assets/app.ico              # 应用图标
├── Models/                     # NodeConfig / AppSettings / SubscriptionItem
├── Services/                   # 核心服务层（零外部 DLL 依赖）
│   ├── ConfigGenerator.cs      # Xray JSON 生成器（支持自定义模板与 AsIs 防泄漏）
│   ├── CoreProcessManager.cs   # Xray 进程管理（JobObject + 250ms 存活检测）
│   ├── SystemProxyService.cs   # WinINet 系统代理控制 + 原生 TcpListener PAC 服务
│   ├── SystemToolsService.cs   # DNS 缓存清理 / 开机自启 / Git 代理 / 连通性检测
│   ├── LinkParser.cs           # 分享链接、订阅与 JSON 解析导出
│   ├── PingService.cs          # 可控并发异步 TCP 测速
│   ├── StorageService.cs       # 本地配置持久化 (config/settings.json)
│   └── JsonHelper.cs           # 零依赖 JSON 序列化与美化格式化
├── ViewModels/MainViewModel.cs # MVVM 状态与业务逻辑
├── Views/                      # MainWindow & NodeEditWindow
├── pac.txt                     # 本地 PAC 分流规则模板
└── xray-core/                  # 需自行放置官方 Xray-core (xray.exe / geoip.dat / geosite.dat)
```

> **注意**：仓库不包含二进制核心文件（已加入 `.gitignore`）。首次运行前请从 [XTLS/Xray-core Releases](https://github.com/XTLS/Xray-core/releases) 下载 Windows 版本，解压 `xray.exe`、`geoip.dat`、`geosite.dat` 放入程序同级的 `xray-core/` 目录即可。

---

## 🚀 编译与开发

- **Visual Studio 2022**：直接双击打开 `CsXray.sln` 即可编辑与调试；
- **命令行编译**：
  ```powershell
  dotnet build CsXray.csproj -c Release
  ```
  编译产物位于 `bin\Release\net48\CsXray.exe`（约 300 KB，零第三方 DLL）。
