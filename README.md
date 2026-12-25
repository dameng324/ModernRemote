# ModernRemote

ModernRemote 是面向 Windows 11 x64 的远程连接管理器。正式应用使用 .NET 11 和 AwAUI，提供自绘标题栏、连接树、快速连接、会话标签和属性编辑。RDP 在主进程内通过 ATL 与源生成 COM 托管 Windows 自带的 ActiveX。SSH 使用嵌入式 PuTTYNG。

界面用 `.awaui` 声明原生控件，布局用 Tailwind CSS 工具类。按钮、输入框和表单行通过 `@apply` 复用样式，深浅主题和悬停状态在工作区样式表维护。Tailwind 由 AwAUI 随 .NET 项目一起编译，界面在桌面原生渲染。 [.awaui 工作区](src/ModernRemote.Windows/Workspace/WorkspacePage.awaui) · [样式表](src/ModernRemote.Windows/Workspace/workspace.css)

当前应用可从源码运行。Windows x64 NativeAOT 构建已经过 xrdp、OpenSSH、Windows RDP 直连和 Windows Hello PIN 测试。RD Gateway 和部分设备重定向仍按首版规格验收。

## 从这里开始

- [Windows 首版规格](specs/windows-v0.1.md)说明功能范围、架构和发布验收。
- [通用原生终端规格](specs/native-ssh-terminal.md)说明如何使用同一类终端保存 PowerShell、CMD 和 `ssh` 启动命令，以及如何迁移旧 SSH 项。
- [验证记录和复现步骤](validation/README.md)说明已实测的行为和所需环境。
- [AGENTS.md](AGENTS.md)说明 Agent 开发和验收界面的工作流。

在 Windows 上使用 .NET 11 SDK 从源码启动应用。

```powershell
dotnet run --project src/ModernRemote.Windows/ModernRemote.Windows.csproj
```

使用 SSH 时，在设置里选择 PuTTYNG 的路径，也可以把 `PuTTYNG.exe` 放在应用同目录。连接配置保存在 `%LOCALAPPDATA%\ModernRemote`。在属性中勾选「记住新密码」可将密码存进当前用户的 Windows 凭据管理器。之后点击查看或复制，需经 Windows Hello 验证。

终端连接的高级选项可以引用当前 Windows 用户已保存的 PuTTY 会话。导入 mRemoteNG XML 或 CSV 时会保留各连接原来使用的会话名称。换电脑后，先在 PuTTY 中保存同名会话。连接使用 ModernRemote 中的主机、端口和用户名。旧 Telnet、Rlogin 和 RAW 条目可以保留及导出，属于未支持的协议。

RDP 高级选项可以指定网关认证来源。选择独立网关凭据时，网关账户和密码可与远程主机分别设置。保存的网关密码也通过 Windows Hello 验证后查看或复制。

RDP 高级选项也可配置固定分辨率、智能缩放、启动全屏、自动调整分辨率和管理会话。这些设置可从 mRemoteNG XML 或 CSV 导入。

RDP 连接时会把窗口所在显示器的 Windows 缩放比例传给远端。启用自动调整时，随窗口或全屏会话也会在缩放比例变化后发送显示更新。远端的实际显示效果取决于服务端支持。

RDP 的「画质与性能」可以设置颜色深度、持久位图缓存、桌面壁纸、视觉主题、字体平滑和桌面合成。导入 mRemoteNG XML 或 CSV 时会保留原来生效的设置。

RDP 高级选项可以设置空闲断开时间，填 `0` 可关闭，也可启用工作区底部的断开提醒。空闲设置可以从 mRemoteNG XML 导入。

RDP 高级选项中的「指定盘符」可选择要重定向的本机驱动器，例如 `D:` 和 `E:`。连接和目录可以分别配置关闭、全部开启或指定盘符。指定的驱动器未接入时，应用会提示缺少的盘符。

RDP 声音可以在本机播放、在远程计算机播放或关闭。本地播放音质可设为动态、中等或高。mRemoteNG v1.76.20 CSV 可迁移播放位置，音质可从 XML 导入或在连接属性中设置。

RDP 默认在 Windows 无法验证服务器身份时询问。可在高级选项要求验证成功后才连接。导入 mRemoteNG 时会保留这两种策略，并报告原来配置了跳过验证的条目。

使用 RDP 连接代理时，可在高级选项填写代理提供的负载均衡令牌。导入 mRemoteNG XML 或 CSV 时会保留原来生效的令牌。

搜索框右侧的「＋」菜单提供新建连接、新建目录和临时连接。`Ctrl+T` 也可打开临时连接，`Ctrl+PageUp` 和 `Ctrl+PageDown` 切换会话，`Esc` 关闭弹窗或退出全屏。右键标签或点标签的「…」可重连、将焦点移入会话、全屏和关闭。已连接的 RDP 标签还可从菜单发送 `Ctrl+Alt+Del`。当前会话的状态和地址在窗口底部。

导入支持 mRemoteNG XML、mRemoteNG CSV 和 ModernRemote JSON。XML 中受保护的密码标记为需要重新输入。包含密码的 CSV 或 ModernRemote 备份会将密码存入当前用户的 Windows 凭据管理器。普通 JSON 导出仅记录凭据引用。勾选「包含明文密码」并通过一次 Windows Hello，可以导出包含连接及网关密码的 JSON，供备份和恢复。任何能读取该文件的人都能看到密码。

应用会记住目录的展开状态，也会导入 mRemoteNG XML 中保存的目录状态。搜索会显示折叠目录里的匹配项，清空搜索后恢复原状态。

目录用于分组，每条连接独立保存设置。旧版配置和 mRemoteNG 文件在迁移时会把原来生效的继承值复制到各连接，首次保存会保留原文件备份。连接和目录的多行备注及自定义字段可单独搜索。含分号或换行的旧版 mRemoteNG 备注请从原 XML 迁移。

在连接树中双击连接、按 `Enter` 或选择「打开」即可打开会话。已打开的保存项会切回原标签。属性中的「图标」支持桌面、终端、服务器和网络预设，也可填本地完整路径或 HTTP(S) 地址。导入的自定义图片路径可在属性里确认加载。

点击连接或目录右侧的「…」，或右键单击该行，即可编辑、创建副本或删除。键盘可用 `Shift+F10` 打开菜单，`Ctrl+D` 创建副本。双击连接、按 `Enter` 或用菜单中的「打开」可开始会话。删除前会确认，目录须为空。复制目录会带上子目录和连接，副本沿用已有的 Windows 凭据引用。

拖动连接或目录到另一目录即可移动。拖动时侧栏底部提供「移到根目录」。移动保留配置、凭据和已打开的会话。

需要补填密码、继续用 mRemoteNG 打开其他协议，或有已识别的设置无法迁移时，应用会显示导入结果。导入失败会在文件选择页显示原因。

安装 Visual Studio C++ 生成工具及 14.51 或更新版本的 x64 Visual C++ 可再分发组件后，在 PowerShell 7 中可生成 `artifacts/ModernRemote-win-x64-validation.zip`。解压后运行 `ModernRemote.exe`。包内含校验过的 PuTTYNG、其所需的 `vcruntime140.dll`、构建信息及第三方许可。

```powershell
pwsh -NoProfile -File build/Build-WindowsPackage.ps1
```

可用 `-PuTTYPath` 传入本地的同版本 PuTTYNG 文件，省去下载。脚本仍会核对发布摘要。仅生成 NativeAOT 程序和调试符号时，可直接发布项目。

```powershell
dotnet publish src/ModernRemote.Windows/ModernRemote.Windows.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/ModernRemote-aot
```

安装版通过 Inno Setup 安装到当前用户的 `%LOCALAPPDATA%\Programs\ModernRemote`。安装版默认在启动后检查公开的 GitHub Releases，也可以在「设置 → 软件更新」手动检查或关闭自动检查。下载后校验大小和 SHA‑256。点击「安装并重启」后关闭当前会话，更新使用同一安装路径及连接配置。应用检查的是正式版，更新时无需登录 GitHub。

```powershell
pwsh -NoProfile -File build/Build-WindowsInstaller.ps1 -Version 0.1.0
```

向 GitHub 推送 `v0.1.0` 这类版本标签后，[Windows 发布工作流](.github/workflows/publish-windows.yml)会构建并发布 Inno Setup 安装包与 `SHA256SUMS.txt`。带后缀的标签（如 `v0.1.0-beta.1`）发布为预发布版本。也可在 Actions 手动运行工作流，获取仅用于验证的安装包。

```powershell
git tag -a v0.1.0 -m "ModernRemote v0.1.0"
git push origin v0.1.0
```

用仓库锁定的 AwAUI CLI 启动 Headless MCP。命令使用 stdio，需由 MCP 客户端启动或通过脚本发送 JSON-RPC：

```powershell
dotnet tool restore
dotnet tool run awaui debug mcp --project src/ModernRemote.Windows/ModernRemote.Windows.csproj --headless --no-watch
```

[mRemoteNG](https://github.com/mRemoteNG/mRemoteNG) 提供已有的连接管理实现，[AwAUI](https://github.com/AwAUI/AwAUI) 提供界面框架，[PuTTYNG](https://github.com/mRemoteNG/PuTTYNG) 提供可嵌入的终端。
