# NetProxy · 网络代理助手

一个运行在 **.NET Framework 4.8** 上的 Windows 桌面小工具（WinForms），用来一眼看清当前电脑正在使用的网络代理，并提供常用的代理切换操作。项目位于桌面 `NetProxy` 文件夹，编译产物统一输出到 `output\NetProxy.exe`，双击即可运行。

![NetProxy 界面截图](screenshot.png)

## 界面一览

主窗口分为左右两列，共六张卡片：

| 卡片 | 作用 |
| --- | --- |
| 当前代理状态 | 每 3 秒自动读取并汇总：WinINET 系统代理、绕过列表、PAC 脚本、自动检测设置、WinHTTP 代理、环境变量代理；支持一键复制状态摘要 |
| 系统代理（WinINET） | 填写协议（HTTP/HTTPS 或 SOCKS5）、地址、端口、绕过列表后「应用并启用」；支持端口监听探测、关闭系统代理、设置/清除 PAC |
| WinHTTP 代理 | 默认收起为一行摘要，点击展开后查看本机 WinHTTP 代理；可把上方填写的代理同步到 WinHTTP，或重置为直连（需要管理员权限，会自动弹 UAC） |
| 连通性测试 | 并行测试「直连 / 系统代理 / 当前输入代理」三条路径，显示耗时与出口 IP（含归属地），SOCKS5 使用内置握手实现 |
| 环境变量代理 | 查看并写入/清除当前用户环境变量 `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY` |
| 操作日志 | 记录每次操作、外部配置变化和测试结果；卡片高度会自动拉伸，底边与左侧分栏对齐 |

布局说明：窗口高度默认自动贴合内容，底部只保留少量边距，避免大片留白；展开/收起 WinHTTP 时会同步调整。手动拖动改过窗口高度后不再自动贴合。

## 三类代理的区别

Windows 上“代理”并不是一处设置，本工具分别读取和修改这三处：

1. **WinINET（系统代理）**：`HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings`
   浏览器（Edge / Chrome）、Electron 应用以及 .NET `WebRequest` 默认使用的代理。写入后会调用 `InternetSetOption` 立即通知系统生效。
2. **WinHTTP**：Windows 服务、系统更新等使用的机器级代理，通过 `netsh winhttp show/set/reset proxy` 读写。写入和重置需要管理员权限：程序会以隐藏参数重新启动自身并请求 UAC，子进程执行 `netsh` 后把结果写入临时文件回传。
3. **环境变量**：当前用户 `HKCU\Environment` 下的 `HTTP_PROXY` 等变量，供终端、curl、开发工具使用。修改后广播 `WM_SETTINGCHANGE`，**只对之后新启动的进程生效**，已经打开的终端需要重开。

## 快速上手

- **启用代理**：在「系统代理（WinINET）」里填写地址和端口，点击「应用并启用」。
- **换代理**：修改地址/端口后重新点击「应用并启用」。
- **关闭代理**：点击「关闭系统代理」，代理地址会保留，下次直接点「应用并启用」即可恢复。
- **确认是否生效**：在「连通性测试」点击「开始测试」。默认测试地址 `https://myip.ipip.net` 会返回出口 IP 和归属地；如果「系统代理」的结果与「直连」不同，说明代理已经生效。
- **PAC 自动配置**：在「PAC 脚本」中填写 `http://` 或 `https://` 地址后点「设置」，点「清除」移除。

## 构建

环境要求：.NET SDK（任意支持 `net48` 目标框架的版本，工程通过 NuGet 自动引用 `Microsoft.NETFramework.ReferenceAssemblies`，无需单独安装 .NET Framework 4.8 开发包）。

```powershell
cd C:\Users\Max\Desktop\NetProxy
dotnet build .\src\NetProxy.csproj -c Release
# 产物：output\NetProxy.exe（仅单个可执行文件）
```

## 目录结构

```
NetProxy/
├─ output/                       # 编译产物输出目录（已加入 .gitignore）
│  └─ NetProxy.exe
├─ screenshot.png                # 界面截图
├─ README.md
└─ src/
   ├─ NetProxy.csproj            # net48 / WinForms
   ├─ app.manifest               # asInvoker + 系统 DPI 感知
   ├─ Program.cs                 # 入口：普通模式、WinHTTP 提权子进程、截图自检
   ├─ MainForm.cs                # 界面布局与控件创建
   ├─ MainForm.Actions.cs        # 交互逻辑：刷新、应用、测试、日志
   ├─ Assets/app.ico
   ├─ Core/                      # 与界面无关的核心逻辑
   │  ├─ ProxyConfig.cs          # 代理地址模型与 ProxyServer 字符串解析
   │  ├─ InternetSettingsStore.cs# WinINET 读写与变更通知
   │  ├─ WinHttpProxyService.cs  # WinHTTP 查询 / netsh 写入 / UAC 提权
   │  ├─ EnvironmentProxyService.cs # 用户环境变量代理读写
   │  └─ ProxyDiagnostics.cs     # 端口探测、直连/系统代理/自定义代理测试、SOCKS5 客户端
   └─ UI/
      ├─ Theme.cs                # 配色、字体与按钮工厂
      └─ CardPanel.cs            # 圆角卡片容器
```

## 说明与边界

- 仅修改**当前用户**的 WinINET 与环境变量配置；WinHTTP 是机器级配置，需要管理员确认。
- 「关闭系统代理」不会清除已经填写的代理地址，也不会改动 PAC 与 WinHTTP。
- 端口探测只检查常见端口是否在监听，不代表该端口一定是代理服务。
- 测试超时固定为 8 秒；测试请求使用系统证书校验，不做证书豁免。
- SOCKS5 代理写入 WinINET 时使用 `socks=host:port`；同样通过 `socks=` 前缀同步到 WinHTTP 时，能否被接受取决于系统的 `netsh`，失败时界面会原样显示 netsh 的错误信息。
- 开发用隐藏参数：`NetProxy.exe --screenshot out.png [test|expand]` 会渲染界面到 PNG 用于布局自检（`expand` 会先展开 WinHTTP 卡片）；`--elevated-winhttp-set` / `--elevated-winhttp-reset` 仅供 UAC 提权子进程使用。