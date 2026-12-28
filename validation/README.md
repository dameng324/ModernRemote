# AwAUI 原生会话与 Headless 验证

## 正式应用验证

目标项目为 `src/ModernRemote.Windows/ModernRemote.Windows.csproj`，使用 .NET 11 和 AwAUI `0.3.16`。在 Windows 11 x64 上完成 Debug 构建与 NativeAOT 发布。

### 连接颜色标签与双击关闭会话

- Headless MCP 验证连接树的 RDP、SSH 自动标签、本地 CMD、手动添加两种颜色、修改及移除标签、按标签搜索、JSON 保存结果和已打开会话标签的同步显示。覆盖宽窗口和紧凑窗口及两种主题。截图为 `artifacts/workspace-connection-tags-wide.png` 和 `artifacts/workspace-connection-tags-compact.png`。
- Windows NativeAOT 桌面使用回环 xrdp 和 OpenSSH 验证双击未选中的 RDP 标签可以关闭该会话，SSH 会话保持在线。编辑已有标签的 RDP 连接并保存后，JSON 保留原标签及颜色。日志为 `artifacts/connection-tags-windows.log`。

### 工作区整理与编辑弹窗

- Windows NativeAOT 桌面用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyTreeOrganization -VerifyRdpKeyboard -VerifyRdpMenuRendering` 验证了连接与文件夹的同级排序、多选移动、移动子树、拒绝循环层级和按住标题拖动弹窗。使用回环 xrdp 与 OpenSSH 复验远端输入、会话菜单覆盖、重连及连接失败提示。日志为 `artifacts/workspace-organization-windows.log`。
- Headless MCP 检查图标选择器在浅色紧凑窗口（`820 × 590`）和深色宽窗口（`1180 × 940`）的布局。图标菜单内有 20 个预设、「随协议」与「自定义图片」。选择后者才显示路径输入框。按 `Esc` 关闭图标菜单并保留编辑弹窗。截图为 `artifacts/workspace-icon-presets-compact.png`、`artifacts/workspace-icon-presets-wide.png` 和 `artifacts/workspace-icon-custom-field.png`。
- Headless MCP 验证了 `F2` 改名、启动菜单项的勾选状态、导入终端的首次启动确认，以及查看密码成功后在本次运行中继续复制和明文导出。Windows Hello 使用模拟验证结果。

### RDP 会话菜单渲染

- 使用 preview.6 在 Windows 144 DPI 的 xrdp 回环会话中复现，菜单落入远端画面的部分由原生宿主命中并呈现为 `#F0F0F0`。日志为 `artifacts/rdp-menu-baseline.log`。
- 修复后用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyRdpMenuRendering -VerifyRdpKeyboard` 复验。从宽窗口深色三点按钮及紧凑窗口浅色右键打开菜单，屏幕采样和 Win32 命中检查均确认重叠处由工作区绘制。菜单开合期间远端视口尺寸、登录次数保持稳定。按 `Esc` 恢复原生区域。日志为 `artifacts/rdp-menu-windows.log`。Headless MCP 连接工作区及终端菜单回归通过。

### RDP 焦点交还与终端字号

- 用等同于已安装 preview.5 的 NativeAOT 包连接本地 xrdp。将焦点移入远程桌面后点击左侧搜索框，UI Automation 显示搜索框已获焦点，Win32 焦点仍在 ActiveX 输入子窗口。复现日志为 `artifacts/rdp-local-focus-baseline.log`。
- 修复后通过 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyRdpKeyboard -VerifyTerminalZoom` 复验。连接期间点击搜索框，Win32 焦点交还给主窗口，测试字符显示在搜索框，xrdp 键盘记录中没有该按键。再次将焦点移入 RDP 后，普通键及 Ctrl+Alt+Del 正常抵达远端。
- 在原生 PowerShell 标签上用 Windows 鼠标与 Ctrl 输入放大、缩小字体。通过 `[Console]::WindowWidth` 观察 ConPTY 从 107 列变为 100 列，缩小后恢复 107 列。切到 SSH 再切回 PowerShell 保留当前字号。

### 终端查找与复制

- Headless MCP 验证 `Ctrl+F`、终端右键菜单的键盘入口、中文和不区分大小写的查找、循环跳转、高亮、无匹配提示及 `Esc` 关闭。截图为 `artifacts/workspace-terminal-find-compact.png`、`artifacts/workspace-terminal-find-first-compact.png` 和 `artifacts/workspace-terminal-find-wide.png`。
- `dotnet run --project validation/TerminalClipboardProbe -c Release` 使用 AwAUI Headless 和内存剪贴板。对已产生滚动历史的终端拖选两行，验证 `Ctrl+C`、`Ctrl+Shift+C` 和菜单得到同一份 Unicode 文本，且行尾没有网格补齐的空格。它还在无窗口的真实 ConPTY CMD 验证粘贴结果与按回车前的状态。发布工作流会运行此检查。日志为 `artifacts/terminal-clipboard-probe.log`。
- 在原生 Windows 桌面用独立目录和回环 OpenSSH，验证 `Ctrl+V`、`Ctrl+Shift+V`、`Shift+Insert` 与右键粘贴传递完全一致的多行 Unicode 文本。原生脚本 `Test-WindowsPackage.ps1 -VerifyTerminalClipboard` 会打开应用窗口，完整联调包含 RDP 系统提示。日常剪贴板回归使用无窗口检查。

### 启动时自动打开连接

- Headless MCP 通过连接属性启用和关闭「启动时自动打开」，核对 JSON、连接树的琥珀色标记及悬停提示。截图为 `artifacts/workspace-open-on-startup-compact.png` 和 `artifacts/workspace-open-on-startup-wide.png`。
- Windows NativeAOT 桌面用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyStartupConnections` 复验。重启后自动启动 CMD、PowerShell 和已保存密码的回环 xrdp，未保存密码的 RDP 提示可取消，队列继续。关闭自动打开的标签后可正常退出，手动打开已有连接复用标签，未启用的 SSH 未登录。本次日志为 `artifacts/connection-tags-windows.log`。

### 连接图标预设

- Headless MCP 核对 20 个预设按 5 列、4 行排列。浅色窗口为 `820 × 590`，深色窗口为 `1180 × 940`。保存「数据库」后核对 JSON、连接树和再次编辑时的选中状态，并复验本地及 HTTP 自定义图片。截图为 `artifacts/workspace-icon-presets-compact.png` 和 `artifacts/workspace-icon-presets-wide.png`。

### Windows Terminal 配置导入与工作区细节

- Headless MCP 在宽、窄窗口检查左下角导入窗口的三种来源。Windows Terminal 夹具带 UTF-8 BOM、注释和末尾逗号，验证了命令、起始目录、目录归组、跳过原因和首次打开前的命令确认。复验现有 XML、CSV 和 JSON 导入。截图为 `artifacts/workspace-import-sources-wide.png`、`artifacts/workspace-import-sources-compact.png` 和 `artifacts/workspace-terminal-import-result-compact.png`。
- 通过主题按钮切换时，保持同一终端视图与标签，截图核对终端背景和输出颜色。连接树三点按钮的中心与行中心偏差小于 1 个布局单位。截图为 `artifacts/workspace-tabs-dark-wide.png`、`artifacts/workspace-terminal-theme-light-wide.png` 和 `artifacts/workspace-tree-menu-centered.png`。
- NativeAOT 回环 xrdp 与 OpenSSH 复验。Windows UI Automation 在 RDP 密码提示中识别到测试用户名，取消、记住密码、登录和重连通过。日志为 `artifacts/profile-import-windows-retry.log`。

### RDP 登录与工作区细节

- Headless MCP 全量通过。复验全局新建落在根目录、目录菜单在本级新建、属性目录只读、协议单选、搜索框与加号等高、标签菜单高亮位于标签内。覆盖紧凑和宽窗口下的 RDP 四个分类，以及固定分辨率输入无效后保留字段供修改。截图见 `artifacts/workspace-rdp-display-compact.png`、`artifacts/workspace-rdp-performance-compact.png` 和 `artifacts/workspace-session-menu-compact.png`。
- Windows x64 回环 xrdp 与 OpenSSH 套件验证无密码 RDP 打开时可取消，输入并记住后以 Windows 凭据引用保存，连接文件没有测试密码，登录与后续重连通过。SSH 保持在线，复验了拖动连接、RDP 标签菜单与远端组合键。关闭时保存最大化并重新打开，另用模拟屏幕变化的超大离屏坐标验证正常态工作区钳制。日志为 `artifacts/workspace-refinement-windows.log`。

### 通用终端可行性

- 终端使用 XTerm.NET `3.0.6` 解析 VT，AwAUI `DrawingSurface` 绘制可见字符网格，Windows ConPTY 启动并托管进程。发布产物包含引擎的 MIT 许可及第三方通知。NativeAOT ZIP 与 Inno Setup 均构建通过。 [XTerm.NET 3.0.6](https://www.nuget.org/packages/XTerm.NET/3.0.6)
- 在交互式 Windows 11 x64 上，用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyRdpKeyboard -VerifySshFailure -VerifyTerminalCrashCleanup` 通过回环验收。CMD 和 Windows PowerShell 收到输入、写入工作目录并退出。系统 OpenSSH 用临时密钥通过认证，远端回读 Unicode 字节，未监听端口和不匹配的已知主机密钥均产生失败退出。RDP 与 SSH 独立运行，RDP 重连并验证键盘后 SSH 保持连接。强制关闭测试应用后，两条 OpenSSH 进程随 Job Object 退出。日志为 `artifacts/native-terminal-windows.log`。
- 全量 Headless MCP 通过，覆盖「RDP／终端」类型选择、临时和保存命令、PuTTY 会话迁移提示、紧凑及宽窗口和终端回看。截图为 `artifacts/workspace-terminal-compact.png` 和 `artifacts/workspace-terminal-wide.png`。Headless 使用假终端输出，原生套件的 Unicode 用例发送系统字符消息。真实中文输入法候选、系统剪贴板、不同 DPI 实体屏幕和覆盖现有安装的验收留给交互桌面试用。
- Windows x64 独立 ConPTY 探针启动 CMD、Windows PowerShell 和 PowerShell 7。为每个子进程指定包含空格和中文的测试工作目录，通过 PTY 输入读取工作目录与退出命令。输出管道返回正确的 UTF-8 路径，CMD 和两种 PowerShell 分别返回预期退出码 `7`、`9`、`9`。重定向探针自身标准输出时，使用 `STARTF_USESTDHANDLES` 配合三个空标准句柄，使子进程使用伪控制台的输入输出。探针及日志位于 `artifacts/conpty-local-shell-probe.py` 和 `artifacts/conpty-local-shell-probe.log`。AwAUI 视图、完整会话生命周期和 SSH 联调按 [通用原生终端规格](../specs/native-ssh-terminal.md) 验收。 [Windows Terminal 标准句柄处理](https://github.com/microsoft/terminal/discussions/15814)

### 任务栏图标、会话菜单和目录拖动

- Windows x64 验证脚本通过 `WM_GETICON` 检查窗口图标。可执行文件和 Inno Setup 使用同一份内含多种尺寸的 ICO。
- 回环 xrdp 和 OpenSSH 同时在线时，在紧凑窗口将保存的 SSH 条目拖入折叠目录。检查 JSON 中的父目录、目标目录展开状态和原 SSH 进程。标签菜单打开时，检查 RDP 原生窗口仍可见且视口尺寸相同。按 `Esc` 或使用菜单操作后核对原生裁剪区域恢复，并确认远端在首次连接和重连后都收到 `Ctrl+Alt+Del` 和普通键。日志为 `artifacts/modernremote-session-tabs-native.log`。
- Headless MCP 复跑紧凑和宽窗口，检查临时连接仅列出 RDP、SSH，旧协议条目仍可打开属性并改选支持的协议。
- 本机 `OpenSSH_for_Windows_9.5p2` 通过 `ssh -G` 核对用户、主机、端口、密钥路径和 `BatchMode` 参数。当前应用仍由 PuTTYNG 承载 SSH。后续可用 Windows `ssh.exe` 与 ConPTY 建立输入输出通道，由 AwAUI 终端呈现和处理 VT、滚动、选择、窗口尺寸与输入法。 [Windows ConPTY](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session) · [OpenSSH 客户端配置](https://man.openbsd.org/ssh_config)

### 会话标签样式

- Headless MCP 在 `1180 × 760` 深色窗口和 `820 × 590`、`700 × 520` 浅色窗口验证标签图标、名称和选中状态。紧凑窗口核对手动滚动和键盘切换、三点菜单、底部会话状态和地址。截图为 `artifacts/workspace-tabs-dark-wide.png`、`artifacts/workspace-tabs-light-compact.png` 和 `artifacts/workspace-tabs-overflow-compact.png`。

### 其他界面及会话验证

- `.awaui` 工作区接入 AwAUI 构建期 Tailwind 后，Headless MCP 检查了标题栏三键的悬停、无障碍树、连接搜索、临时连接、SSH 标签、属性保存和取消、CSV 导入、左下角主题切换、目录移动及继承。截图覆盖 `1180 × 760` 的深色工作区、`820 × 590` 的浅色工作区与编辑器。
- 在 NativeAOT 产物中通过 Windows 窗口命中测试确认标题栏拖动区与最大化按钮区，实测最小化、最大化、还原和关闭。实现使用 AwAUI 的 `ExtendClientArea` 和 `data-window-region`。 [AwAUI 官方标题栏示例](https://github.com/AwAUI/AwAUI/blob/v0.3.16/samples/TitleBarDemo/README.md)
- 自绘标题栏改用 Tailwind 尺寸类后，复跑了同一组 Windows 命中测试和按钮操作。在 `1180 × 760` 深色与 `820 × 590` 浅色工作区复验了按钮悬停。截图为 `artifacts/workspace-caption-hover.png` 与 `artifacts/workspace-light-compact.png`。
- Windows x64 验收脚本在连接前检查自绘标题栏。在 `144 DPI` 的 Windows 11 桌面，普通 .NET 11 和 NativeAOT 两个发布产物的拖动区、三个窗口按钮和四条缩放边均返回相应的原生命中码。向标题栏发送 `WM_NCLBUTTONDBLCLK` 后，窗口最大化，再发一次后还原。UI Automation 另行核对最大化、还原、最小化和关闭按钮。 [Windows 命中测试](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nchittest) · [Windows 非客户区双击](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nclbuttondblclk)
- 在解锁的 Windows 11 x64 桌面，用源码 `48cc5fd` 的 NativeAOT 验收包向独立窗口发送系统鼠标输入。标题栏拖动使窗口移动 `90 × 55` 物理像素，拖动右边缘使宽度增加 `96` 像素。双击标题栏最大化、点击按钮还原和最小化均通过。还原最小化窗口后，其他窗口遮住了关闭按钮位置，检查中止。后来用户现场通过了鼠标点击关闭和带连接的不同 DPI 双屏移动。 [Windows 鼠标输入 API](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)
- 会话栏、状态栏和弹窗改用 Tailwind 布局工具类，按钮、输入框和表单行改用 `@apply` 后，复跑了整套 Headless 回归。截图核对了宽窗口深色工作区和紧凑窗口浅色会话页、滚动属性页。Windows 11 x64 的 NativeAOT 产物通过窗口命中测试与 UI Automation 检查了标题栏拖动命中、最大化／还原、最小化和关闭。
- 在 `700 × 520` 浅色工作区打开三个会话后，Headless MCP 验证了用鼠标滚轮横移标签，以及滚动后仍可点击会话栏右侧的「临时连接」。截图为 `artifacts/workspace-rdp-keyboard-compact.png`。
- 在 `700 × 520` 和 `820 × 590` 核对打开、切换或关闭当前会话时，新选中的标签完整进入会话栏可见范围。缩窄窗口时当前标签也保持可见，手动滚动仍可浏览其他标签。验证了长名称和可点击的关闭按钮。截图为 `artifacts/workspace-active-tab-compact.png`。 [AwAUI 滚动 API](https://github.com/AwAUI/AwAUI/blob/v0.3.16/src/AwAUI.UI/Scrolling/ScrollController.cs)
- 使用回环 xrdp 和 OpenSSH 在同一主窗口完成双协议登录，来回切换三轮没有重新连接。测试账户的密码通过正式应用的编辑器保存，连接文件中只保留凭据引用。SSH 的测试密码通过当前用户专用命名管道交给 PuTTYNG，服务端确认交互式 shell。
- 声明式界面的 NativeAOT 产物在 Windows 11 x64 上复验了标题栏命中、最小化、最大化、还原、关闭，以及 xrdp 与 OpenSSH 同时连接和三轮标签切换。服务端分别记录一次 RDP 登录和一次 SSH 交互式 shell。
- 会话生命周期在 Windows 11 x64 的 NativeAOT 产物上通过回环实测。RDP 连接到未监听的回环端口时，页面显示失败、断开代码 `516` 和控件提供的说明。停止临时 xrdp 的会话进程后，原标签显示已关闭与断开代码 `2`，重连后服务端记录第二次登录。同窗口的 OpenSSH 交互式 shell 在往返切换和 RDP 重连期间始终保持一条连接，关闭应用后对应的 PuTTYNG 进程退出。SSH 会话期间还验证了全屏进出和临时连接弹窗。 [Microsoft RDP 断开事件](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscaxevents-ondisconnected)
- Headless 增加了连接改名后重连、临时连接错误和工作区快捷键检查。重连沿用原有标签并使用新名称，其他标签保持打开。缺少主机时提示错误并留在输入弹窗，`Esc` 可关闭弹窗。前台焦点和物理键盘输入需在解锁的 Windows 桌面复验。
- Headless 检查了双击连接只打开一个标签，以及焦点在连接行时按 `Enter` 打开。搜索用不区分大小写的继承主机地址定位连接，同时覆盖显式留空的覆盖值和继承协议的 SSH 图标。截图为 `artifacts/workspace-inherited-host-compact.png`。 [mRemoteNG 连接树操作](https://mremoteng.readthedocs.io/en/latest/user_interface/connections.html)
- 在 `700 × 520`、`820 × 590` 和 `1180 × 940` 检查连接属性布局。滚动高级选项时，标题和「保存」「取消」保持在弹窗内。输入无效分辨率时，提示出现在底部操作区，修正后可以直接保存。截图为 `artifacts/workspace-editor-validation-compact.png`。原生验收脚本还会在真实嵌入的 SSH 会话上打开紧凑属性页，核对保存按钮位置和关闭弹窗后的终端恢复。

复跑界面检查时，从仓库根目录执行 `dotnet tool restore` 和 `python validation/workspace-headless.py`。Windows 原生验证使用专用 `MODERNREMOTE_DATA_DIR`，准备两条指向回环测试端点的连接，并从应用内保存一次性密码。SSH 可在高级选项填入从测试端点读取的主机密钥指纹。分别打开会话，使用服务器日志核对每条连接的实际认证，并检查切换标签时的登录次数。

### 用户现场验收（2026-12-25）

- 真实 Windows RDP 直连和 SSH 同时打开通过。RDP 显示「已连接 · 已登录」，切换标签时两条会话在线，远端注销后重连可重新登录。
- RDP 工具栏发送 `Ctrl+Alt+Del`、双向文本剪贴板、指定盘符的临时文件读写通过。SSH 中文输入法候选、上屏和终端显示通过。
- 不同缩放比例的双屏移动通过，窗口清晰、远端桌面随窗口调整、会话保持在线。鼠标点击右上角关闭正常。
- 用户的工作流不使用 RD Gateway，未执行网关登录验收。打印机、串口和智能卡没有单独报告结果。
- 旧包可弹出 Windows Hello PIN，但批准后无法查看或复制。已在同一台解锁的 Windows 桌面复现并验证修复，结果见 [Windows 凭据 API 验证](#windows-凭据-api-验证)。

### 紧凑工作区、独立连接和明文备份

- `ConnectionStoreProbe` 对比迁移前后的有效主机、账号、RDP 选项和凭据引用，验证原配置备份、移动目录后的独立配置，以及明文备份的 ID 重映射、共用凭据读取及凭据缺失时保留原文件。
- Headless MCP 在 `1180 × 760` 深色工作区核对加号菜单，在 `700 × 520` 浅色工作区核对会话菜单和状态，同一批回归检查 SVG 预设、本地 SVG、回环 HTTP SVG、密码备份取消和重新导入。截图包括 `artifacts/workspace-add-menu-wide.png`、`artifacts/workspace-session-menu-compact.png` 和 `artifacts/workspace-icon-http-compact.png`。
- 在 NativeAOT 验收包上用回环 xrdp 和 OpenSSH 驱动会话菜单。重新打开已登录的 RDP 和 SSH 时，激活原标签且远端没有新增登录。RDP 初连和重连后，xrdp 均收到标签菜单发送的 `Ctrl+Alt+Del`，使用「将焦点移入会话」后普通按键进入远端。通过会话菜单关闭后，核对了独立关闭及进程清理。日志为 `artifacts/modernremote-independent-followup-native.log`。
- 在解锁 Windows 11 x64 桌面用 `Test-WindowsHello.ps1 -ExportOnly` 操作合成密码。用户取消第一次 Windows Hello，未生成文件。第二次用 PIN 批准后，JSON 只写到选定的独立路径，脚本读回的合成密码与原值一致，活动配置文件字节相同。脚本清理了备份文件和合成凭据。

## Inno Setup 安装与在线更新

- 使用 `Test-WindowsInstaller.ps1` 在独立目录验证了当前用户安装、等待旧进程退出、从 `0.0.1` 升级至 `0.0.2`、自动重启、保留连接文件及卸载。
- `dotnet run --project validation/ReleaseUpdaterProbe -c Release` 检查公开发布元数据、正式版与预发布版本比较、GitHub CDN 重定向、文件大小与 SHA-256，覆盖损坏、截断及非预期下载地址。 [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)
- Headless MCP 检查了设置里的自动检查开关、可用更新入口及下载后的安装入口，截图为 `artifacts/workspace-updates-compact.png` 和 `artifacts/workspace-updates-wide.png`。

## Windows x64 验证包

在 Windows 11 x64 上用 .NET SDK `11.0.101` 运行 `pwsh -NoProfile -File build/Build-WindowsPackage.ps1`。生成的 `artifacts/ModernRemote-win-x64-validation.zip` 包含 .NET NativeAOT 主程序、上游签名的 PuTTYNG `v0.85.0.1x64`、构建信息和第三方许可。通过发布资产的 SHA-256 固定终端版本。PuTTYNG 导入 `vcruntime140.dll`，包内从 Visual Studio 的可再分发目录随附该 x64 DLL。另用错误的二进制复验，打包器拒绝输入且已生成的 ZIP 摘要保持一致。 [PuTTYNG 上游发布](https://github.com/mRemoteNG/PuTTYNG/releases/tag/v0.85.0.1x64) · [.NET NativeAOT 发布](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/index) · [Visual C++ 应用本地部署](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files)

把 ZIP 解压到独立目录，使用空的测试配置，保持 PuTTYNG 路径设置及 `MODERNREMOTE_PUTTYNG` 为空。实测应用从解压目录加载 PuTTYNG，两种协议分别登录回环 xrdp 和 OpenSSH。来回切换标签、进出全屏、打开和关闭会话对话框后，RDP 断开重连期间 SSH 会话保持在线。关闭应用后嵌入的 PuTTYNG 进程退出。开发用 PDB 未进入 ZIP。

### 复跑验收包的端到端检查

在 Windows 桌面使用 PowerShell 7 和本机 Docker Desktop 的 Linux 容器模式。首次运行会构建 Debian 测试镜像。若验收包使用默认输出路径，可省略 `-Package`。

```powershell
pwsh -NoProfile -File validation/Test-WindowsPackage.ps1 -Package artifacts/ModernRemote-win-x64-validation.zip
```

回环 xrdp 每轮生成独立 TLS 证书，脚本打印其指纹。Windows 显示证书提示时，核对本轮证书后可确认这次连接。追加 `-ConfirmLoopbackCertificate` 可由脚本从 Windows 证书详情中读取指纹，与本次容器证书比对，匹配后只确认当次连接。该模式面向脚本自行启动并绑定在 `127.0.0.1` 的 xrdp。追加 `-RejectUntrustedRdp` 则可独立验证严格拒绝、默认警告及取消，随后用两条 SSH 会话检查窄窗口标签、关闭和终端恢复，再复验退出清理。

脚本将验收包解压到独立目录，启动仅绑定到 `127.0.0.1` 的 xrdp 和 OpenSSH。它核对自绘标题栏、窗口按钮和缩放边的原生行为，并通过主窗口的鼠标消息双击 SSH 连接行，核对单个 PuTTYNG 进程和服务端交互式登录。脚本还检查已保存的 PuTTY 终端设置、进程加载的 RDP ActiveX、PuTTYNG 路径和包内 Visual C++ 运行库。运行中检查 WebView、Chromium 和共享 .NET 运行时模块。通过 UI Automation 验证全屏、弹窗遮挡、三轮标签切换、RDP 连接失败、断开重连与原生进程退出。

每轮创建独立配置、临时 Windows 凭据和 PuTTY 会话，结束后清理合成凭据、会话和容器。解压文件及失败时的诊断日志保存在 `artifacts/package-test-*`。这项自动检查使用 xrdp，Windows RDP 服务端、RD Gateway、Windows Hello PIN、前台输入和跨显示器 DPI 继续按首版规格单独验收。

在 Windows 11 x64 上，用源码 `cb60697` 的 NativeAOT 包同时执行 `-ConfirmLoopbackCertificate -VerifyRdpIdle -VerifyLegacyTerminals`。脚本逐次核对了首次连接、重连和空闲测试各自显示的证书指纹。服务端记录三次 xrdp 登录以及一次持续的 OpenSSH 登录。验证了全屏、反复切换、关闭端口错误、服务端断开与重连、空闲断开、遗留终端和进程清理。验收包为 `9,392,231` 字节，本轮工作区约 `332 ms` 就绪，RDP 与 SSH 并行时主进程工作集约 `125 MiB`。

源码 `b4102a2` 的 NativeAOT 包在同一轮启用了 `-ConfirmLoopbackCertificate -VerifyRdpDisplay -VerifyRdpKeyboard -VerifyRdpDrives -VerifyRdpIdle -VerifyLegacyTerminals`。窗口、原生输入、盘符读写、同 DPI 双屏切换、断线重连、后台空闲断开和三种遗留终端均通过。初次登录、重连和空闲验证各建立一次 RDP 连接，原 OpenSSH 会话保持在线至退出。验收包为 `9,416,280` 字节，本轮工作区约 `340 ms` 就绪，完成双协议及遗留终端操作后的主进程工作集约 `130 MiB`。

源码 `5a9d209` 的 NativeAOT 验收包在同一轮以 `-ConfirmLoopbackCertificate -VerifyRdpIdle -VerifyRdpKeyboard -VerifyRdpDrives -VerifyRdpDisplay -VerifySshFailure -VerifyTerminalCrashCleanup -VerifyLegacyTerminals` 运行并通过。盘符读写及远端键盘在初连和重连后均通过。双屏移动使用两台 `144 DPI` 的物理显示器。另核对了 SSH 改密码后在原标签重连、后台 RDP 空闲断开、遗留终端及强退主进程后的 PuTTYNG 清理。ZIP 为 `9,389,549` 字节，SHA-256 为 `400EC4A0459FEC31AF50DA9C82763F7C3B57AFDC5B618964915B53222B915349`。日志在 `artifacts/modernremote-5a9d209-full-loopback.log`。

使用源码版本 `98e05c5` 的 8.86 MiB 验收包完成整套检查。单次采样中，工作区用时 395 ms，空工作区和双会话应用工作集分别为 70.0 MiB 和 107.1 MiB。另用替换过 PuTTYNG 的副本复验，脚本在启动应用前报告摘要不匹配。

### 正式应用发布体积和运行采样

同一台 Windows 11 x64 主机使用回环 xrdp 和 OpenSSH。启动耗时从启动进程到 UI Automation 读取工作区控件。工作集在空工作区就绪、RDP 登录、SSH 打开并显示后三个时点各采样一次。文件体积排除 PDB，应用工作集不计 PuTTYNG。

| 发布类型 | 应用文件 | 工作区就绪 | 应用工作集（空 / RDP / RDP 与 SSH） | PuTTYNG 工作集 |
| --- | ---: | ---: | ---: | ---: |
| Windows x64 NativeAOT | 18.35 MiB | 468 ms | 69.9 / 97.8 / 106.3 MiB | 18.3 MiB |
| Windows x64 依赖本机 .NET 11 | 32.86 MiB | 1020 ms | 103.7 / 143.0 / 154.5 MiB | 18.3 MiB |

NativeAOT 可执行文件的 `dumpbin /dependents` 匹配 Windows 系统 DLL，发布目录包含可执行文件及调试符号。普通 .NET 发布目录也未包含 WebView、Chromium 或 CEF 文件。双协议复验使用 Windows RDP ActiveX 和外置 PuTTYNG。

加入密码验证界面后，NativeAOT 可执行文件约 18.42 MiB。回环双协议复跑时，应用工作集为 106.4 MiB，外置 PuTTYNG 为 18.2 MiB。

源码 `f04da52` 的普通 .NET 11 发布包含 27 个非 PDB 文件，共 `33.04 MiB`，未包含 WebView、Chromium 或 CEF 文件。用该产物复验了窗口启动和自绘标题栏操作。

## 连接文件回归

运行 `dotnet run --project validation/ConnectionStoreProbe` 验证文件读写、目录移动、继承与显式留空、XML 与 CSV 字段、ID 冲突重分配和损坏文件恢复。备用文件保存连接配置及凭据引用，恢复时已清理的旧凭据需要重新输入。

在两个窗口共用独立的 `MODERNREMOTE_DATA_DIR`、分别启动后，用第一个窗口创建连接并保存合成密码，再从第二个窗口切换主题。旧构建复现了连接和凭据引用被覆盖。修复后第二个窗口提示配置已更新，重新打开后切换主题可成功，原连接及凭据引用仍在。`ConnectionStoreProbe` 还核对冲突时主文件和备份逐字节保持一致，以及目录折叠会返回其他实例最新保存的条目。

用独立配置复现了旧窗口导出到自身 `connections.json` 时覆盖较新连接的问题。修复后，Windows 桌面和 Headless 均通过活动连接文件及备份的导出保护，改选独立 JSON 后成功导出。`ConnectionStoreProbe` 核对两个文件逐字节保持一致，并覆盖 Windows 路径大小写和 `\\?\` 前缀。导出提示截图为 `artifacts/workspace-export-protected-wide.png` 和 `artifacts/workspace-export-protected-compact.png`。

复制回归检查了子节点先于父目录的连接文件、整个子树的新 ID、同级副本重名时编号及显式留空和凭据引用。两个存储实例依次复制同一目录后，JSON 回读保留了两份副本。Headless MCP 用 `Ctrl+D` 复制目录，用行菜单里的「创建副本」复制连接，核对 `700 × 520` 与 `1180 × 940` 的界面和导出内容。Windows 验收脚本还会打开 SSH 副本，检查其独立连接 ID 和已有凭据引用，并从回环 OpenSSH 核对认证。 [mRemoteNG 目录复制实现](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Container/ContainerInfo.cs)

侧栏在 Headless MCP 中用三点按钮及 `Shift+F10` 打开同一个行菜单。在 `1180 × 760` 深色和 `820 × 590` 浅色检查菜单位置、文字颜色及键盘退出，截图为 `artifacts/workspace-sidebar-menu-wide.png` 和 `artifacts/workspace-sidebar-menu-compact.png`。验证了取消删除、确认删除、保留正在运行的会话及拒绝删除非空目录。NativeAOT 验收包在打开原生 SSH 后收到右键窗口消息，用弹出菜单中的「编辑」打开并保存 RDP 属性，终端保持连接。日志为 `artifacts/modernremote-sidebar-native.log`。

将上游测试文件下载为 `artifacts/mremoteng-reference/confCons_v2_6.xml` 后追加文件参数，可以复跑实际样例。已验证 18 项连接与目录、SSH2 映射、用户名继承和 JSON 保存回读。 [mRemoteNG v1.76.20](https://github.com/mRemoteNG/mRemoteNG/releases/tag/v1.76.20) · [上游 XML v2.6 样例](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteNGTests/Resources/confCons_v2_6.xml)

- 回归覆盖了 mRemoteNG v1.76.20 带继承字段的 CSV 末尾分隔符、目录后置和未导出的根节点。Headless 在宽、窄窗口验证了导入结果，覆盖两条子连接从同一目录继承待补密码、其他协议保留、PuTTY 本机会话引用、损坏的 JSON 与 CSV 失败行号。 [mRemoteNG CSV 导出格式](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Config/Serializers/ConnectionSerializers/Csv/CsvConnectionsSerializerMremotengFormat.cs)
- 使用本机 mRemoteNG `1.76.20.24615` 的原始 CSV 序列化器生成两份合成导出，并用 Windows 11 x64 NativeAOT 应用导入独立配置目录。保留继承的版本保住了目录、SSH2、端口和账号继承，只为目录的合成密码写入一条 Windows 凭据。省略密码和继承列的导出保留了目录及导出栏位的有效值，重复的连接和目录 ID 均重分配。配置文件及备份没有保存合成密码。导入超长密码时保留连接并标记需重输，读取损坏 JSON 时原有条目数保持一致。
- 目录折叠回归覆盖 XML 的 `Expanded`、JSON 保存与重导入、ID 重分配及备份恢复。另用两个存储实例验证，折叠目录时保留另一实例刚保存的连接移动，且不改写上一份备份。Headless MCP 在 `1100 × 860` 检查导入后的折叠状态，在 `820 × 590` 检查展开效果，并通过无障碍树验证搜索暂时显示匹配分支、清空后恢复折叠。截图为 `artifacts/workspace-folders-collapsed-wide.png` 和 `artifacts/workspace-folders-expanded-compact.png`。 [mRemoteNG XML 样例](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteNGTests/Resources/confCons_v2_6.xml)
- 备注和自定义字段回归覆盖 XML 的 `Descr`、CSV 的 `Description` 及两种格式的 `UserField`，验证多行内容、目录继承、显式留空和 JSON 保存回读。Headless MCP 在 `1180 × 940` 检查继承来源，在 `820 × 590` 编辑多行备注、留空及恢复继承，并按搜索结果和导出 JSON 核对。截图为 `artifacts/workspace-metadata-wide.png` 和 `artifacts/workspace-metadata-compact.png`。 [mRemoteNG CSV 导出格式](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Config/Serializers/ConnectionSerializers/Csv/CsvConnectionsSerializerMremotengFormat.cs)
- 用 mRemoteNG `1.76.20.24615` 的原始 CSV 序列化器为合成连接导出备注与自定义字段，在 NativeAOT 验收包中导入并核对了两种导出方式。带继承的 CSV 保留目录引用，省略继承列的 CSV 直接保存子连接的有效值。另用原始序列化器导出含换行和分号的备注，观察到分号被删除、换行未加引号。NativeAOT 应用报告列数错误，现有连接文件未被该次导入修改。
- Windows x64 验收脚本在嵌入式 OpenSSH 会话打开时，于另一个连接的属性页读到合成多行备注，通过 Windows UI Automation 修改并保存，随后从连接 JSON 回读内容。保存后原 SSH 终端恢复显示。

复跑原始 CSV 导出时，在 mRemoteNG 的合成连接树中为目录设置测试账号和密码，让一个 SSH 子连接继承两者。分别导出带继承和密码的 CSV，以及省略继承和密码的 CSV。用独立的 `MODERNREMOTE_DATA_DIR` 将两份文件导入 ModernRemote，检查结果对话框、目录关系和凭据引用。测试结束后可在属性页清除合成凭据。

## PuTTY 会话迁移

- 连接文件回归验证了 XML 和 CSV 中的会话名称、目录继承、显式默认值和 JSON 回读。Headless MCP 在 `820 × 590` 和 `1100 × 860` 的浅色窗口检查 SSH 高级选项的名称和可编辑性。导出 JSON 核对了导入的名称及保存后的新名称。
- Windows x64 NativeAOT 使用 PuTTYNG `v0.85.0.1x64` 连接回环 OpenSSH。单独创建的合成会话名称包含空格、问号、百分号和星号。该会话保存了另一个地址、端口、用户名和 Telnet 协议，实际仍以 ModernRemote 的 SSH 目标和测试账号登录。服务端记录的 `TERM` 与保存的 PuTTY 会话一致。添加相冲突的手动主机密钥，以及随后删除本机会话的两次试验，应用均给出对应错误，且未启动新的 PuTTYNG 子进程。
- 复跑时在 PuTTY 为当前用户新建合成会话，设置不同的回环地址、端口和账号，并设置可识别的终端类型。在 ModernRemote 的 SSH 高级选项填入该会话名称，连接本机临时 OpenSSH 端点，运行 `printf '%s\n' "$TERM"` 核对终端类型。保存额外的手动主机密钥后重连，核对应用提示。删除测试会话后再次重连，核对缺失会话提示和服务端登录次数。

## Telnet、Rlogin 和 RAW 终端

- 连接文件回归检查了 mRemoteNG CSV 中的协议、PuTTY 会话继承、自定义端口与默认端口。Headless MCP 检查了 `1180 × 940` 的临时连接协议列表、Telnet 与 Rlogin 的默认端口，以及 `820 × 590` 属性页保存并打开 RAW 会话。截图为 `artifacts/workspace-protocol-picker-wide.png` 和 `artifacts/workspace-raw-editor-compact.png`。 [PuTTY 命令行](https://the.earth.li/~sgtatham/putty/0.85/htmldoc/Chapter3.html)
- 验收脚本使用 `-VerifyLegacyTerminals` 为三个协议各启动一个仅监听 `127.0.0.1` 的端点。脚本核对 Telnet 回显协商、Rlogin 握手、RAW 直接发送文本和关闭标签的进程清理，并检查原 OpenSSH 会话保持在线。可追加 `-RejectUntrustedRdp` 单独覆盖 RDP 的证书失败路径。
- Windows 11 x64 上，源码 `cb60697` 的 NativeAOT 验收包通过三种协议的回环检查。PuTTYNG 进程复用应用目录下的二进制，从同一本机会话读取终端设置。RAW 的默认本地行编辑会在收到回车键后发送整行，测试通过原生回车键消息完成提交。 [PuTTY 本地行编辑](https://the.earth.li/~sgtatham/putty/0.85/htmldoc/Chapter4.html#config-localedit)

## SSH Unicode 输入

- 在 Windows 11 x64 上，用 NativeAOT 验收包连接回环 Debian OpenSSH，PuTTYNG 测试会话使用 UTF-8。脚本先等待远端的 `read -r` 接收器就绪，再向当前可见的 PuTTYNG 子窗口逐个发送 `WM_CHAR`，最后从远端按字节核对文本及 PTY。接收器读取终端输入行，避免测试结果依赖 shell 的命令行编辑。测试字符串包含汉字、韩文、带重音的拉丁字母、组合重音和一个辅助平面汉字。 [Microsoft WM_CHAR](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-char)
- `Test-WindowsPackage.ps1 -RejectUntrustedRdp` 在第一条 SSH、切到第二条 SSH、关闭第二条后返回原终端三个时点验证。三轮分别由 `/dev/pts/0`、`/dev/pts/1`、`/dev/pts/0` 收到预期 UTF-8 字节，OpenSSH 共记录两次登录。桌面解锁后还需验证输入法组合与候选、窗口间焦点、粘贴及终端字体实际显示。

## SSH 失败与终端状态

- Windows 11 x64 的 NativeAOT 验收包使用 `-ConfirmLoopbackCertificate -VerifySshFailure`。脚本分别连接未监听的回环端口、向受控 OpenSSH 提交一次合成错误密码，以及用启用了「总是关闭窗口」的 PuTTY 会话连接未监听端口。前两次显示「终端报告未活动」并保留原生终端，服务端确认拒绝了合成密码。第三次显示「连接失败」及退出码 `1`。关闭失败标签后，原 SSH 的 PTY 再次收到预期的 Unicode 字节，服务端仍只记录一次成功打开 shell。 [PuTTYNG 内联错误处理](https://github.com/mRemoteNG/PuTTYNG/blob/e1185e021c2a8328feea207d590a5b2140f02af3/patches/0003-window-inline-error-output.patch) · [PuTTY 退出时关闭窗口](https://the.earth.li/~sgtatham/putty/0.85/htmldoc/Chapter4.html#config-closeonexit)
- 同组选项还会在一条 RDP 和一条 SSH 均已连接时，再次打开失败的 SSH 标签。在连接属性勾选「记住新密码」并保存合成密码，核对连接文件只保存新凭据引用、凭据管理器里旧条目已删除。点击原标签的「重连」后，该标签登录成功且标签数保持原样。新旧 SSH 分别用独立的 PTY 收到预期的 Unicode 字节。原 RDP 返回已连接桌面，服务端登录次数未增加。 [Windows 凭据查询](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credreadw)
- Headless MCP 核对了状态文字和无障碍名称，截图为 `artifacts/workspace-terminal-inactive-compact.png` 与 `artifacts/workspace-terminal-inactive-wide.png`。

## 主进程异常退出

- Windows 11 x64 上用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifySshFailure -VerifyLegacyTerminals -VerifyTerminalCrashCleanup` 验收。正常退出仍会清理原生会话，随后脚本启动独立的 ModernRemote 进程，打开两条回环 OpenSSH 会话，并强制结束测试主进程。旧包 `c43e479` 的两个 PuTTYNG 进程均超过等待时间，新包 `48cc5fd` 的两个进程均随主进程退出。脚本按进程 ID 和包内可执行文件路径限制清理范围。 [Windows Job Object](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
- 普通 .NET 11 发布产物也通过强制退出复验。一条 RAW 回环终端保持活动，另一条因 SSH 端口拒绝连接而保留在未活动状态。强制结束主进程后，两条终端进程均退出。另用 Windows 参数解析器核对了 Unicode、空参数、空格、引号及反斜杠的传递。

## RDP 键盘

- Headless MCP 核对了 `Ctrl+Alt+Del` 按钮的无障碍名称、点击反馈和切换到 SSH 时的状态，并在 `700 × 520` 浅色窗口检查工具栏。连接文件回归覆盖了 `RedirectKeys` 的 XML 和 CSV 继承、显式关闭及 JSON 回读。普通 .NET 和 NativeAOT 的 RDP 控件探针均读到默认 `KeyboardHookMode=2`，开启重定向后读到 `1`。 [Windows KeyboardHookMode](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientsecuredsettings-keyboardhookmode)
- Windows 11 x64 的 NativeAOT 应用登录回环 xrdp `0.9.21.1` 后，通过 UI Automation 点击工具栏按钮。xorgxrdp `0.9.19` 的 `xinput test-xi2 --root` 记录到 Ctrl、Alt、扩展 Delete 按下及逆序释放。此驱动使用键码 `37`、`64` 和 `107`，并在 Delete 按下前插入一次释放。复跑时在下文的临时 Debian 端点安装 `xinput`，将测试用户的 `.xsession` 设为 `exec stdbuf -oL xinput test-xi2 --root > "$HOME/rdp-key-events.log" 2>&1`。登录后点击按钮，在该文件核对按键。 [ActiveX SendKeys](https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/TermServ/imsrdpclientnonscriptable-sendkeys.md) · [xorgxrdp 键码映射](https://github.com/neutrinolabs/xorgxrdp/blob/v0.9.19/xrdpkeyb/rdpKeyboard.c#L412-L415)
- Windows x64 验收包可用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyRdpKeyboard` 复跑。在保留一条 OpenSSH 会话时，分别于首次 RDP 登录和断线重连后点击工具栏。脚本核对两个完整的按下和释放序列，再用「焦点」将焦点移入 ActiveX 输入子窗口，验证合成的 `A` 键按下和释放抵达 Xorg。切回 SSH 时核对 RDP 入口已隐藏以及原终端继续在线。事件记录保存在本轮验收目录的 `rdp-key-events.log`。 [Windows GUI 线程焦点读取](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguithreadinfo)
- 用户现场通过了向 Windows RDP 服务端发送工具栏 `Ctrl+Alt+Del`。重定向开启时物理键盘的 Windows 组合键仍待单独验证。

## RDP 声音播放

- 连接文件回归覆盖 XML 与 CSV 的播放位置、音质、目录继承和显式覆盖，检查旧版 CSV 缺少音质的提示和 JSON 保存回读。上游 XML v2.6 样例中的 `DoNotPlay` 和 `Dynamic` 也通过实际导入验证。 [mRemoteNG v1.76.20 RDP 设置](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/RDP/RdpProtocol.cs)
- Headless MCP 使用导入的测试连接，在 `1180 × 940` 检查无障碍树中的目录继承和有效值，在 `820 × 590` 滚动到播放选项并保存覆盖。导出 JSON 核对保存后的设置。截图为 `artifacts/workspace-rdp-audio-wide.png` 和 `artifacts/workspace-rdp-audio-compact.png`。
- `RdpOptionsProbe` 在 Windows 11 x64 的普通 .NET 和 NativeAOT 进程中分别设置并回读 ActiveX 的三种播放位置和三档音质。实际声音输出及服务端策略仍需在 Windows RDP 会话中验收。

## RDP 画质与性能

- 连接文件回归通过上游 v2.6 XML 样例及合成 XML、CSV，核对了常用色深、持久位图缓存、桌面壁纸、视觉主题、字体平滑及桌面合成。覆盖逐项继承、显式覆盖、无法识别的值和 JSON 保存回读。 [mRemoteNG v1.76.20 RDP 设置](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/RDP/RdpProtocol.cs)
- Headless MCP 在 `1180 × 940` 核对继承来源，在 `820 × 590` 修改色深、缓存和字体平滑并保存，导出 JSON 后核对覆盖值。截图为 `artifacts/workspace-rdp-performance-wide.png` 和 `artifacts/workspace-rdp-performance-compact.png`。
- Windows 11 x64 上，普通 .NET 和 NativeAOT 的 `RdpOptionsProbe` 均设置及回读五档色深、缓存开关和四个视觉效果位，并核对无配置的连接保留控件默认设置，以及修改选项时保留其他性能位。实际显示效果还要在 Windows RDP 服务端验收。 [Windows ActiveX 性能位](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings-performanceflags)

## RDP 空闲断开

- 连接文件回归验证了 XML、带值的 CSV、目录继承、显式关闭、无效值和 JSON 保存回读。mRemoteNG v1.76.20 的 CSV 只在包含继承信息时写出这两项的继承标记，缺少配置值时导入结果提示从原 XML 补齐。 [mRemoteNG CSV 导出源码](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Config/Serializers/ConnectionSerializers/Csv/CsvConnectionsSerializerMremotengFormat.cs)
- Windows 11 x64 的普通 .NET 和 NativeAOT 选项探针均从 ActiveX 回读了 `0`、`1` 和 `240` 分钟，并通过 COM 事件分派验证空闲通知与登录事件分别送达。 [ActiveX 事件定义](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscaxevents-interface)
- Headless MCP 在 `1180 × 940` 核对目录继承及有效值，在 `820 × 590` 核对输入校验和显式关闭后导出。截图为 `artifacts/workspace-rdp-idle-wide.png` 和 `artifacts/workspace-rdp-idle-compact.png`。
- 在可交互的 Windows 桌面运行 `Test-WindowsPackage.ps1 -VerifyRdpIdle`。核对提示中的一次性回环证书并完成连接。脚本打开空闲时间为一分钟的 RDP，在前台保留一条 SSH，等待底部通知，检查 xrdp 连接退出并读取标签中的空闲原因。真实空闲超时以该联调和 Windows RDP 服务端的复验结果为准。
- 追加 `-ConfirmLoopbackCertificate` 的 NativeAOT 回环试验中，后台 RDP 的一分钟计时到期后出现底部提醒，xrdp 的连接进程退出。切回该标签时显示空闲断开及原因，原 OpenSSH 终端仍在线。

## 会话缩放与全屏

- Windows 11 x64 的普通 .NET 和 NativeAOT 发布产物均通过回环同时连接 xrdp Xorg 和 OpenSSH。调整窗口及进出全屏时，核对了原生子窗口的可见性，并从端点读取尺寸。RDP 远端分辨率依次为 `640 × 480`、`792 × 585`、`3818 × 1916`、`792 × 585`。SSH 在宽、窄窗口的 PTY 行列数从 `40 × 109` 更新为 `19 × 44`，全屏和恢复时分别读到 `86 × 315` 和 `26 × 63`。两端服务各记录一次登录。
- 在另一轮 NativeAOT 测试中将 xrdp 的 `drdynvc` 设为 `false`，远端固定在初次登录的 `1344 × 896`，视口随窗口调整，RDP 原生子窗口在全屏和还原后均可见，两条会话仍各登录一次。由于 Windows 桌面当时锁屏，本轮核对了子窗口可见性和尺寸。用户另在 Windows RDP 现场验收了不同缩放比例的双屏移动。
- 复跑时按下文启动回环端点，在 xrdp 容器安装 `x11-xserver-utils` 并用测试用户在对应的 Xorg 显示器运行 `xrandr --current`。在 SSH 终端运行 `stty size` 核对行列数。在 ModernRemote 先缩放窗口，再进出全屏，核对远端尺寸和服务端登录次数。Headless 回归另行检查全屏进出时会话显示区域的元素引用保持一致。
- 导入回归覆盖 XML 和 CSV 的显示模式、管理会话、自动调整和继承标记，以及 JSON 保存回读。普通 .NET 与 NativeAOT 的 `RdpOptionsProbe` 均回读了 ActiveX 的 `ConnectToAdministerServer`、固定分辨率和随窗口初始尺寸。实际登录 Windows 管理会话仍待 Windows RDP 服务端验证。 [mRemoteNG RDP 选项](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/RDP/RdpProtocol.cs) · [ActiveX 管理会话选项](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings6-connecttoadministerserver)
- Windows x64 NativeAOT 连接支持显示更新的回环 xrdp 时，固定分辨率 `1440 × 900` 在窗口缩放和全屏进出时保持不变。智能缩放和关闭自动调整分别保持初始 `1344 × 896`。连接时全屏自动进入全屏，退出后恢复尺寸变化。每轮同时打开一条 OpenSSH 会话，两端均只记录一次登录。复跑时在连接属性设置相应模式，按上一条步骤从远端读取尺寸。
- 普通 .NET 与 NativeAOT 的 `RdpOptionsProbe` 均回读了 ActiveX 的初始桌面缩放和设备缩放设置，覆盖 `96`、`120`、`144`、`192` DPI 及边界输入。同一 `1200 × 800` 视口从 `96` DPI 切换到 `144` DPI 的探针覆盖了显示更新调用的实参，桌面和设备缩放从 `100 / 100` 更新为 `150 / 140`。 [ActiveX 显示更新](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/legacy/mt703457(v=vs.85))
- NativeAOT 验收包使用 `-ConfirmLoopbackCertificate -VerifyRdpDisplay` 在两台 `144 DPI` 的物理显示器复验。xrdp 的 Xorg 桌面在缩放窗口及移屏后依次为 `1344 × 896`、`732 × 575`、`1020 × 735`，RDP 和 OpenSSH 各维持一次登录。额外用开启显示布局日志的 xrdp 核对，端点在两次更新均收到 `150 / 140` 的桌面和设备缩放。移屏后本地视口宽 `1022`，协议日志收到宽 `1020`，复跑脚本兼容此宽度对齐。 [RDP 显示控制协议布局](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpedisp/ea2de591-9203-42cd-9908-be7a55237d1c)
- Headless MCP 在 `1180 × 940` 和 `820 × 590` 的浅色窗口检查 RDP 高级选项。验证无障碍名称、非法宽高提示、保存后重新编辑、连接时全屏和退出全屏。截图为 `artifacts/workspace-rdp-display-wide.png` 与 `artifacts/workspace-rdp-display-compact.png`。

## RDP 负载均衡令牌

- 连接文件回归覆盖 mRemoteNG XML、CSV 的负载均衡令牌、继承及显式清空，检查 JSON 回读、无效多行内容提示和 UTF-8 字节长度。Headless MCP 在 `1180 × 940` 与 `820 × 590` 两种窗口下验证了令牌字段的可访问名称、编辑及导出回读。
- Windows x64 NativeAOT 连接独立的回环监听器，监听器只读取 X.224 首包。实测默认 Cookie、偶数字节令牌、包含中文的奇数字节令牌和 203 字节边界。自定义字段按预期逐字节发送，结尾包含 CRLF。实际 Windows 连接代理的服务器集合选择仍需在部署环境验证。 [ActiveX 负载均衡属性](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings-loadbalanceinfo) · [X.224 路由字段](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpbcgr/18a27ef9-6f9a-4501-b000-94b1fe3c2c10)

```powershell
pwsh -NoProfile -File validation/Test-RdpRoutingToken.ps1 -Executable artifacts/ModernRemote-rdp-routing-aot/ModernRemote.exe
```

## RDP 服务器身份验证

- Windows 11 上的 ActiveX 控件初始值为 `AuthenticationLevel=0` 且 CredSSP 关闭。普通 .NET 和 NativeAOT 选项探针读取了应用实际生效的两个策略，默认警告为 `2`，要求验证成功为 `1`，两者都启用 CredSSP。存储回归覆盖 XML、CSV、继承、旧版跳过验证提示以及 JSON 保存回读。Headless MCP 复验了宽窄窗口中的配置及导出回读。 [ActiveX 服务器身份验证](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings4-authenticationlevel)
- 在 Windows 11 x64 上，NativeAOT 连接使用临时自签名证书的回环 xrdp。严格模式显示不可继续的证书拒绝对话框，关闭提示后显示断开代码 `263`。默认模式显示证书警告，取消后结束连接。两轮 xrdp 均未登录。服务端日志显示客户端提供 `HYBRID` 和 `HYBRID_EX`，所测端点选择 TLS。验证过程中保持系统信任存储原样，并完成 OpenSSH 实际登录和退出清理。
- 使用 `Test-WindowsPackage.ps1 -RejectUntrustedRdp` 可复跑上述检查。源码 `5a9d209` 的 NativeAOT 包复跑时，严格模式拒绝证书并返回 `263`，默认模式取消后结束，两次均在登录前停止。同一轮通过两条 SSH 会话、窄窗口切换和进程清理。日志为 `artifacts/modernremote-5a9d209-untrusted-rdp.log`。用 `-ConfirmLoopbackCertificate` 复跑本机 xrdp 与 OpenSSH 的正向用例。用户现场的 Windows 登录结果未记录 NLA 协商细节。
- 用故意不匹配的预期指纹运行同一确认流程时，脚本在指纹对比处停止，xrdp 记录零次登录。正向试验逐次确认了三个回环连接，并在点击确认前检查「不再询问」处于未勾选状态。
- 在普通 .NET 和 NativeAOT 的 `RdpOptionsProbe` 中，经由源生成 COM 包装器的 `IDispatch::Invoke` 分别发送 DISPID `2` 和 `3`。只有无入参的 DISPID `3` 到达登录完成处理。Headless 验证模拟 RDP 登录后显示「已连接 · 已登录」，切回 SSH 后不显示 RDP 登录状态。在 `700 × 520` 的会话工具栏中，登录状态显示在可截断的主机地址之前。截图为 `artifacts/workspace-rdp-keyboard-compact.png`。用户随后在真实 Windows RDP 直连和重连中确认了登录状态。 [Microsoft ActiveX 事件分派 ID](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscaxevents-interface)

### Windows RDP 与网关的登录验收

1. 在解锁的 Windows 11 客户端从验证包启动应用，使用独立的 `MODERNREMOTE_DATA_DIR`。为受控 Windows RDP 服务端创建两条连接，一条直连，另一条指定「始终使用」RD Gateway。测试服务器和网关使用客户端信任的证书，主机名与证书匹配。若测独立网关凭据，在属性中分别录入 Windows 登录与网关测试账户。
2. 先打开一条测试 SSH 会话，再打开直连 RDP。记录「已连接 · 已登录」出现的时间，并在 Windows RDP 服务端核对同一账户的远程交互登录。通过事件查看器的安全日志核对事件 `4624`，登录类型为 `10`。在远端注销后核对客户端断开状态，再用「重连」检查新一次登录。两次切回 SSH 时检查原终端及服务端会话仍在。 [Windows 远程交互登录审计](https://learn.microsoft.com/en-us/windows/security/threat-protection/auditing/event-4624)
3. 关闭直连 RDP 标签，再打开网关连接。记录客户端登录状态，并在网关端 `Microsoft-Windows-TerminalServices-Gateway/Operational` 日志核对本次通往目标主机的连接记录。在 Windows RDP 服务端核对对应的远程交互登录。验证直连失败时使用网关的方式时，选用同一客户端无法直达、网关可达的测试主机，核对相同记录。 [Microsoft RD Gateway 运维日志说明](https://learn.microsoft.com/en-us/answers/questions/1661404/rd-gateway-problem)
4. 保存客户端、网关、服务端和 SSH 的时间范围、脱敏的账号与目标、事件摘要和客户端截图。关闭应用后，确认对应的网关隧道、RDP 连接和 PuTTYNG 进程退出。

## RD Gateway 与设备重定向

- 连接文件回归覆盖三种网关模式、网关地址及各自的继承行为、旧版 ModernRemote 非空或显式空网关、XML 与 CSV 的设备重定向，以及 JSON 保存回读。Headless MCP 验证了网关缺地址提示、高级选项修改和保存后重新打开。
- `dotnet run --project validation/RdpOptionsProbe` 实例化 Windows 内置的 ActiveX 并使用正式应用的配置代码。普通 .NET 和 NativeAOT 均回读了三种网关模式及显式网关配置、60 秒控件连接超时，并核对了剪贴板、驱动器、打印机、串口和并口、智能卡重定向的开启及关闭值。该探针仅检查控件设置。
- 指定盘符回归覆盖 JSON 读写、目录继承、显式关闭及非法格式。Headless MCP 在 `1180 × 940` 验证盘符输入与保存，在 `820 × 590` 查看继承来源并覆盖为关闭。截图为 `artifacts/workspace-rdp-drive-selection-wide.png` 和 `artifacts/workspace-rdp-drive-selection-compact.png`。
- 普通 .NET 与 NativeAOT 的 `RdpOptionsProbe` 枚举到五个驱动器，只对指定的临时盘符读回启用状态，并核对动态驱动器关闭。ActiveX 的 `RedirectDrives` 读值在启用任意一个盘符后为真，生效范围由逐盘符状态确认。 [ActiveX 驱动器集合](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpdrivecollection) · [盘符重定向状态](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpdrive-redirectionstate)
- 可用 `Test-WindowsPackage.ps1 -ConfirmLoopbackCertificate -VerifyRdpDrives` 复跑文件传输。脚本将本轮验收目录的合成文件映射到临时盘符，让回环 xrdp 通过 FUSE 访问，并核对其只看到这一个盘符。远端读取文件并写回到同一临时目录，结束后解除映射。该用例需要 Docker Desktop 的 Linux 容器可用 `/dev/fuse`。 [xrdp 驱动器挂载配置](https://github.com/neutrinolabs/xrdp/blob/devel/sesman/sesman.ini.in)
- Windows 11 x64 上，源码 `c6ba62b` 的 NativeAOT 验收包首次连接和断线重连后均只向回环 xrdp 发布临时盘符 `Z:`，两轮合成文件的读取和写回都通过。测试期间原 OpenSSH 会话保持在线。用户随后在真实 Windows RDP 完成了指定盘符的文件读写。打印机、串口和智能卡按发布规格单独验收。
- 同一探针还核对了复用主机凭据时的合并提示、显式主机账户、独立网关账户和智能卡认证的设置。NativeAOT UI Automation 通过独立配置保存主机与网关合成密码，确认使用两个不同的 Windows 凭据条目。移除网关密码后主机条目仍在。导入含两个合成密码的 CSV 后，配置文件也只写入各自的凭据引用。
- 连接文件回归覆盖网关账号、域与认证来源的 XML 和 CSV 迁移、独立凭据继承、受保护网关密码标记，以及 JSON 导入后的重新绑定。Headless MCP 复验了独立网关账户编辑、密码遮蔽、模拟 Windows Hello 验证后查看和移除密码。截图覆盖宽、窄窗口。
- NativeAOT 回环联调中，「不使用网关」成功连接 xrdp，切换到 OpenSSH 时保持 RDP 在线。网关试验中，旧构建在 Windows 凭据对话框打开时销毁了会话和主窗口，诊断栈确认主线程仍阻塞在系统凭据调用。网关的路由选择需在完成系统验证后复验。
- 修复后，NativeAOT 回环试验在「始终使用」和「直连失败时使用」两种模式下都观察到 Windows 凭据对话框禁用主窗口。发送关闭请求后，主窗口保持存在并提示关闭已排队。应用等待凭据对话框结束，再关闭会话。锁屏环境下等待 150 秒，系统仍在等待输入，并拒绝了自动化关闭对话框的请求。需要在解锁的桌面验证取消对话框后的进程退出。
- 配置独立的合成网关凭据后，NativeAOT 在「始终使用」和「直连失败时使用」模式下均向 `127.0.0.2:443` 发送 TLS ClientHello。测试监听器只接收握手，所测场景中 Windows 对回环 xrdp 端点选择了网关。真实网关 TLS、认证结果及端到端转发仍需用受信任的 RD Gateway 复验。
- 当前用户无法枚举 Hyper-V 虚拟机。隔离 Windows Sandbox 的启动测试返回超时 `0x800705b4`，未启动可供连接的 Windows 来宾。后续现场验收使用用户自己的 Windows RDP 端点，未接入 RD Gateway。

[Microsoft ActiveX 网关模式](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclienttransportsettings-gatewayusagemethod) · [显式网关配置](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclienttransportsettings-gatewayprofileusagemethod)

可以用独立配置和回环地址复验关闭排队。在可操作的 Windows 桌面追加 `-WaitForDismissal` 并取消测试凭据对话框，可核对排队的关闭是否让进程正常退出。

```powershell
pwsh -NoProfile -File validation/Test-RdpGatewayShutdown.ps1 -Executable artifacts/ModernRemote-aot/ModernRemote.exe
```

## 2026-12-24 实测

环境为 Windows 11 Pro x64、.NET 10、AwAUI `0.3.16` 和 PuTTYNG `v0.85.0.1x64`。RDP 和 SSH 服务运行于一次性 Debian 容器，宿主端口只绑定到 `127.0.0.1`。PuTTYNG 从上游 Release 获取，SHA-256 与 GitHub 发布资产摘要一致。

| 范围 | 结果 |
| --- | --- |
| RDP ActiveX | 在 AwAUI 托管的 WinForms 子窗口内初始化。ActiveX 报告连接成功，xrdp 服务端确认认证成功并启动 Xorg 桌面。 |
| PuTTYNG | 使用 `-hwndparent` 将终端嵌入第二个会话容器。SSH 服务端确认已进入真实交互式 shell。 |
| 标签与尺寸 | 来回切换三轮，验证原生窗口显示和隐藏、RDP 连接保持、PuTTYNG 进程及 HWND 保留。调整 AwAUI 窗口大小后，原型显式调整 PuTTYNG 的客户区并核对实际宽度。 |
| Headless MCP | `awaui-debug` `0.3.16` 在 Debug 中返回组件树和无障碍树。按 `.ssh-tab` 点击后页面显示 SSH 占位会话，调整到 `760 × 520` 并成功抓取 PNG。主题命令执行成功，原型的占位页面使用固定颜色。 |
| 构建和体积 | Debug 编译通过，零警告。依赖已安装 .NET Desktop Runtime 的 Release 原型文件约 `6.38 MiB`，没有 WebView 或 Chromium 文件。该数字包含仍随框架包发布的 Headless 和 Diagnostics 程序集，未计入系统运行时和外置 PuTTYNG。 |

这是早期 WinForms 宿主原型的记录。正式应用的会话宿主、键盘、全屏和弹窗验证见上文，各节标明了端点及仍需在 Windows 桌面复验的项目。

## Windows 凭据 API 验证

- `dotnet run --project validation/WindowsCredentialProbe` 直接执行应用使用的 Windows 凭据管理器适配器。实测合成 Unicode 密码回读、保留前后空格、超长写入拒绝、删除和删除后重新输入。当前会话的 `UserConsentVerifier.CheckAvailabilityAsync()` 返回 `Available`。
- 在 Windows x64 NativeAOT 应用中用独立连接文件通过 UI Automation 勾选「记住新密码」、输入一次性合成密码并保存。核对系统凭据条目存在，改名后引用保持，使用「不使用保存的密码」后系统条目删除，重新输入会创建新条目。主连接文件及备份均未保存密码，测试结束清理了合成凭据。
- Headless 用内存凭据和模拟的验证结果，覆盖取消、不可用、成功查看、成功复制、超时遮蔽及关闭后重开属性页。普通无障碍树中不显示正在输入的密码。
- 旧版 `5a9d209` 在锁屏路径报告不可用，在解锁桌面输入 PIN 后也报告不可用。加入诊断后复现 `0x80131515`，独立 NativeAOT 探针定位到 C#/WinRT 的泛型结果投影。应用改用具体的 WinRT ABI 和源生成 COM 完成回调读取结果。 [C#/WinRT 投影实现](https://github.com/microsoft/CsWinRT/blob/master/src/WinRT.Runtime/TypeExtensions.cs) · [Windows Hello 桌面 ABI](https://learn.microsoft.com/en-us/windows/win32/api/userconsentverifierinterop/nf-userconsentverifierinterop-iuserconsentverifierinterop-requestverificationforwindowasync)
- 在解锁的 Windows 11 x64 桌面用修复后的 NativeAOT 应用运行 `Test-WindowsHello.ps1 -IncludeClipboard`。用户在系统弹窗分别取消及使用 PIN 批准查看和复制。查看显示了正确的合成密码，并在约 15 秒后遮蔽。取消复制时剪贴板序号未改变，批准时读回的文本匹配并且存在历史／云同步排除标记。本轮核对标记，未逐台检查云同步设备。

用下面的命令复验真实 Windows Hello。将验收包解压到 `artifacts/hello-package`，然后在解锁的桌面运行。脚本使用应用创建测试连接及合成密码，依次提示操作者在系统窗口取消查看、以 PIN 批准查看，并核对自动遮蔽。它只输出结果，结束后删除合成凭据。

```powershell
pwsh -NoProfile -File validation/Test-WindowsHello.ps1 -Executable artifacts/hello-package/ModernRemote.exe
```

追加 `-IncludeClipboard` 可在系统验证后核对复制的原文和历史／云同步排除标记。批准复制会替换当前剪贴板，核对后脚本会清除仍由测试应用持有的合成内容。需要确认 Windows 的历史记录时，在启用了该功能的测试环境检查剪贴板历史。锁屏环境可追加 `-WhileLocked` 单独复验查看和复制遇到不可用时的表现。

## NativeAOT 与自包含发布验证

以下为 .NET SDK `11.0.101` 在 Windows 11 x64 上构建 `net10.0-windows` 原型的记录。使用 .NET 11 的正式应用结果见[正式应用验证](#正式应用验证)和[Windows x64 验证包](#windows-x64-验证包)。

| 构建 | 实测结果 |
| --- | --- |
| 现有双协议原型启用 `PublishAot` | 发布在 SDK 阶段报 `NETSDK1175`，涉及 WinForms 和裁剪。NativeAOT 不提供现有 RDP `AxHost` 所依赖的 .NET 内置 COM 互操作。 |
| 临时 AwAUI + PuTTYNG 原生子窗口原型启用 `PublishAot` | Windows x64 NativeAOT 可执行文件启动成功，PuTTYNG 外部进程窗口嵌入 AwAUI。临时 OpenSSH 服务端确认打开了交互式 shell。此原型仅包含 SSH 路径。 |
| AwAUI + ATL ActiveX + 源生成 COM 启用 `PublishAot` | 原型在同一 NativeAOT 进程内托管 Windows RDP ActiveX。显式 `IDispatch` ABI 配置连接并调用 `Connect`，`IMsTscNonScriptable` 设置测试密码。服务端确认一次登录并启动 Xorg 桌面。容器缩放和隐藏恢复期间连接保持。 |
| 现有双协议原型自包含、关闭裁剪 | 发布和运行通过。RDP ActiveX 连接临时 xrdp，PuTTYNG 打开真实 SSH shell，标签来回切换三轮后两侧宿主保持。 |

可在仓库根目录用下面两条命令复现双协议原型的发布结果。运行自包含输出内的 `NativeHostProbe.exe` 时，沿用下文的测试环境变量。

```powershell
dotnet publish validation/NativeHostProbe/NativeHostProbe.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/aot-existing-probe
dotnet publish validation/NativeHostProbe/NativeHostProbe.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -o artifacts/self-contained-existing-probe
```

[.NET NativeAOT 限制](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/?tabs=windows#limitations-of-native-aot-deployment) · [.NET COM 互操作与源生成](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/comwrappers-source-generation)

### 复跑源生成 COM 与 RDP

原型位于 [`NativeAotRdpProbe`](NativeAotRdpProbe)。它调用本机 `atl.dll` 的 `AtlAxCreateControlEx` 将 ActiveX 放入 AwAUI `NativeViewHost` 内的子窗口，并使用显式 x64 COM ABI 调用。源生成器负责生成调用代码，测试原型自行定义 `IDispatch` 调用和相关 `VARIANT` 布局。

在 Windows 11 x64 上安装 .NET SDK 和用于 NativeAOT 的 Visual Studio C++ 生成工具。用下方复跑说明准备临时 xrdp 服务，账号名为 `probe`。在进程环境中设置 `MR_COM_RDP_PORT` 和 `MR_COM_RDP_PASSWORD`，分别指向 `127.0.0.1` 的映射端口和一次性密码。

```powershell
dotnet publish validation/NativeAotRdpProbe/RdpAotProbe.csproj -c Release -o artifacts/aot-rdp
.\artifacts\aot-rdp\RdpAotProbe.exe
```

[ATL 原生 ActiveX 宿主](https://learn.microsoft.com/en-us/cpp/atl/reference/composite-control-global-functions?view=msvc-170#atlaxcreatecontrolex) · [RDP ActiveX 的 `IMsTscAx` 接口](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscax-interface)

## 复跑 Headless

在仓库根目录执行以下命令，用 MCP 客户端通过 stdio 启动。可按顺序调用 `wait_frames`、`get_tree`、`get_accessibility_tree`、`click`（目标 `.ssh-tab`）和 `screenshot`。

```powershell
dotnet tool restore
dotnet tool run awaui debug mcp --project validation/NativeHostProbe/NativeHostProbe.csproj --headless --no-watch
```

## 复跑 Windows 原生宿主

使用交互式 Windows 桌面及 [PuTTYNG x64 官方发布](https://github.com/mRemoteNG/PuTTYNG/releases/tag/v0.85.0.1x64)。先配置以下环境变量，再运行验证程序。PuTTYNG 的 HWND 要等进程启动并显示后才能验证，SSH 登录则由测试服务端独立确认。

| 环境变量 | 用途 |
| --- | --- |
| `MODERNREMOTE_PROBE_MODE` | 设置为 `native` 启用原生验证。默认进入界面预览。 |
| `MODERNREMOTE_PROBE_PUTTY` | `PuTTYNG.exe` 的本地绝对路径。 |
| `MODERNREMOTE_PROBE_RDP_PORT` | 回环端点 `127.0.0.1` 的 xrdp 端口。设置后连接用户名为 `probe` 的 RDP 测试账户。省略时只检查 ActiveX 的宿主。 |
| `MODERNREMOTE_PROBE_SSH_PORT` | 回环端点 `127.0.0.1` 的 SSH 端口。设置后连接用户名为 `probe` 的 SSH 测试账户。省略时打开用于检查窗口托管的临时 PuTTYNG 会话。 |
| `MODERNREMOTE_PROBE_HOSTKEY` | 配置 SSH 端口时提供测试服务端的主机密钥指纹。 |
| `MODERNREMOTE_PROBE_PASSWORD` | 配置 RDP 端口时提供一次性测试账户的密码。 |
| `MODERNREMOTE_PROBE_PASSWORD_FILE` | 配置 SSH 端口时提供仅含一次性测试密码的文件绝对路径。 |
| `MODERNREMOTE_PROBE_HOLD` | 可选。配置 RDP 端口后，切换检查通过时保持窗口的秒数，便于核对服务端。 |

```powershell
dotnet run --project validation/NativeHostProbe/NativeHostProbe.csproj
```

复现双协议实测时，可在临时 Debian 容器安装 `xrdp`、`xorgxrdp`、`xauth`、`xterm` 和 `openssh-server`，创建专用 `probe` 测试用户并将其 `.xsession` 设置为 `exec xterm`。RDP 和 SSH 端口以回环地址映射到宿主。运行前从容器内读取 SSH 主机公钥指纹。运行时检查 xrdp 的 Xorg 启动记录和 SSH 的 shell 登录记录。结束后销毁容器与测试凭据。
