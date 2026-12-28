# ModernRemote 通用原生终端规格

已接入 Windows 预览构建。目标平台是 Windows 11 x64，沿用 .NET 11 和 AwAUI。早期 PuTTYNG 版本的行为见 [Windows 首版规格](windows-v0.1.md)，当前验证结果见 [原生终端验证](../validation/README.md#通用终端可行性)。

## 目标与范围

新版工作区的连接类型为「RDP」和「终端」。终端的启动命令可以是 `pwsh`、`cmd` 或 `ssh workbox`，共用同一个属性表单、会话类型、启动器和视图。用 AwAUI 原生绘制终端，通过 Windows ConPTY 托管命令行程序。首版覆盖颜色、光标、滚动回看、选择、复制粘贴、中文输入和全屏文本程序。应用依赖 AwAUI 和 Windows 组件，省去 WebView、PuTTYNG 和外部终端窗口。 [Windows ConPTY](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session)

保存的终端沿用连接树、目录和图标。打开已运行的保存项时切回原标签。临时终端每次打开可创建独立标签。终端支持标签切换、重新启动、关闭及全屏。RDP 继续通过现有 ActiveX 适配器工作。分屏、SFTP 界面和终端会话录制留待后续规格。

## 保存与打开终端

- 保存时从「＋ → 新建连接」选择「终端」，填写名称、启动命令和可选的起始目录。临时使用时从「＋ → 临时连接」选择「终端」，复用相同的启动字段。命令预设包括 Windows PowerShell 和 CMD，检测到可直接启动的 PowerShell 7 时提供对应预设，也可直接填写自定义命令。 [PowerShell 7 与 Windows PowerShell](https://learn.microsoft.com/en-us/powershell/scripting/install/installing-powershell-on-windows) · [Windows 命令提示符](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/cmd)
- 应用按 Windows 引用规则从命令解析可执行文件和参数，直接启动该程序。需要管道等 shell 语法时，由命令显式选择相应的 shell。绝对路径按原路径启动，常见预设解析到相应的系统或已安装程序。其它程序名从当前用户环境的 `PATH` 查找，搜索不使用起始目录。起始目录默认为当前 Windows 用户的主目录，并作为本地进程工作目录传入。终端继承应用的 Windows 用户及权限。
- 保存项在 ModernRemote JSON 中使用 `Protocol: "TERMINAL"`、`TerminalCommand` 和可选的 `TerminalWorkingDirectory`。连接树可搜索名称、备注和启动命令。标签显示连接名称或临时命令的程序名。程序无法找到、命令格式无效或目录不可用时给出具体错误。三点菜单的「重新启动」复用终端原入口，保存项读取最新配置，临时项使用原命令和目录。
- 保存、导入和预览只校验字段。文件导入的自定义启动命令先进入待确认状态，在编辑器展示完整命令和起始目录，用户保存后可运行。临时终端及运行中的进程不写入导出文件。

## 用 SSH 命令启动终端

- 在同一个「启动命令」字段填写 `ssh workbox`、`ssh ops@server.example` 或 `ssh -p 2222 -i "~/.ssh/work key" ops@server.example`。也可打开 PowerShell 或 CMD 后手动输入 `ssh workbox`。用户名、端口、密钥和跳板由命令或本机 `~/.ssh/config` 提供，参数由 OpenSSH 解释。 [OpenSSH 命令手册](https://man.openbsd.org/ssh) · [OpenSSH 客户端配置](https://man.openbsd.org/ssh_config)
- `ssh` 简写优先使用 Windows 系统目录下的 `OpenSSH\ssh.exe`，找不到时按普通命令解析。系统未安装 OpenSSH 客户端且无法找到 `ssh` 时，终端提示安装该组件或填写可执行文件路径。 [Windows 的 OpenSSH 可选功能](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_install_firstuse)

### 认证与主机身份

- 免交互认证使用 OpenSSH 密钥或已加载密钥的 `ssh-agent`。服务器只允许密码或键盘交互时，用户在终端内处理 OpenSSH 的原始提示。终端回看只保留客户端实际回显的内容，应用不额外记录键盘输入。 [Windows OpenSSH 密钥认证](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_keymanagement)
- 普通连接沿用本机 OpenSSH 的主机密钥策略。默认策略下首次连接需要确认，已知主机的密钥变更会拒绝连接。显式选用 `-o StrictHostKeyChecking=yes` 时只接受已有受信公钥。需要完全无提示时使用 `ssh -o BatchMode=yes workbox`，事先建立受信主机密钥并准备好可用的密钥或 agent。未受信或认证失败时在终端保留 OpenSSH 原始提示。 [OpenSSH 主机密钥校验与 BatchMode](https://man.openbsd.org/ssh_config)
- OpenSSH 使用当前用户的 `known_hosts` 及本机信任配置。应用通过客户端的信任策略执行首次确认和严格校验。旧指纹的迁移要求见下节。

## 旧连接迁移

| 旧数据 | 迁移行为 |
| --- | --- |
| 普通 SSH 的主机、端口、用户名 | 迁移为「终端」保存项，将结构化字段生成的 `ssh` 命令写入 `TerminalCommand`，保留连接 ID、目录、名称、备注和图标。命令包含旧连接实际生效的端口。无效目标可在编辑器修正，迁移结果给出原因。 |
| `PuttySession` 会话名或旧 PuTTY 默认配置 | 保留显式的会话引用。命名会话、显式使用默认会话或可检测到依赖 PuTTY 默认的代理及主机信任设置时，标为「需要迁移 PuTTY 设置」，首次连接前核对新命令、路由和认证。可在本机 SSH 配置添加同用途的 `Host` 别名。摘要提醒可能依赖隐式默认配置的用户核对密钥和代理。 |
| 旧 `SshHostKey` 指纹 | 保留指纹，将条目标为「待迁移主机信任」。用户通过可信来源取得公钥、核对旧指纹并在 OpenSSH 中登记后，确认切换到 OpenSSH 信任配置，迁移命令带 `-o StrictHostKeyChecking=yes`。修改启动命令时重新核对信任。显式确认前该条目不可连接。 |
| 已保存的 SSH 密码 | 保留原凭据引用及受 Windows Hello 保护的查看、复制和显式明文导出；新后端不自动读取和发送旧密码。迁移结果提示密钥登录或在交互终端内输入密码。 |
| mRemoteNG XML、CSV 与旧 ModernRemote JSON | 保持现有导入入口和备份机制。报告需要迁移会话、主机信任和认证的条目。普通旧 SSH 由已校验的主机、端口和用户名自动迁移为终端项。已有 `TerminalCommand` 的条目保留原命令。导入非法命令时保留条目并提示修改。 |

沿用现有写入锁、并发版本检查和上一次文件备份。升级重复运行时，用户已确认的原生命令及迁移状态保持有效。旧字段继续保存在兼容数据中，正式替换后移除设置中的 PuTTYNG 路径入口。

## Windows Terminal 配置导入

从工作区左下角「导入」选择 Windows Terminal。找到本机常见安装位置中的配置文件时自动填入路径，也可浏览并选择其他 `settings.json`。支持 `profiles.list`、旧版 `profiles` 数组、JSON 注释和末尾逗号。保留终端配置的名称、启动命令和起始目录，读取 `profiles.defaults` 并展开 Windows 环境变量。

成功导入的连接放在单独的「Windows Terminal」目录中。导入的终端首次打开时弹出确认窗口，点击「启动」保存本次确认并打开会话，后续直接启动。隐藏配置、要求提升权限的配置、无法确定启动命令的动态配置及不兼容的启动参数在结果中报告。配色、快捷键和外观由 ModernRemote 管理。文件无法解析或没有可导入配置时保留原连接树。 [Windows Terminal 配置字段](https://learn.microsoft.com/en-us/windows/terminal/customize-settings/profile-general) · [动态配置](https://learn.microsoft.com/en-us/windows/terminal/dynamic-profiles)

## 终端行为

| 功能 | 版本一验收行为 |
| --- | --- |
| 终端显示 | 等宽字符网格。支持 UTF-8、中文全角和组合字符、光标移动及保存恢复、清屏、滚动区域、16 色、256 色和真彩色、应用光标键模式、主屏幕和备用屏幕。`less`、`vim`、`top` 能进入、刷新及退出，退出后恢复原画面。用实测兼容性确定对外声明的终端类型。 |
| 键盘与输入法 | 支持方向键、Home、End、Page Up、Page Down、功能键、常用 Ctrl 组合键。IME 候选跟随活动光标，组合阶段留在本机，只发送提交文本。终端获得焦点时，有选区可用 `Ctrl+C` 或 `Ctrl+Shift+C` 复制，成功后清除选区。没有选区时 `Ctrl+C` 发送中断。使用 `Ctrl+V`、`Ctrl+Shift+V` 或 `Shift+Insert` 粘贴。点击终端画面可将焦点移入终端。 |
| 查找 | `Ctrl+F`、`Ctrl+Shift+F` 或终端右键菜单打开查找。在当前标签已保留的终端输出中查找不区分大小写的文本并高亮结果。按钮和 `Enter`／`Shift+Enter` 在结果之间循环跳转。 |
| 选择、粘贴和鼠标 | 普通终端支持滚轮回看、鼠标拖选和右键菜单中的复制与粘贴。支持应用请求的 SGR 鼠标模式，并用 Shift 保留本地选择及打开本地菜单。明确的用户粘贴操作才读取剪贴板，按终端程序启用的 bracketed paste 模式发送。进程输出无法通过 OSC 52 读写剪贴板，OSC 8 链接首版呈现为文本。 |
| 滚动与资源 | 每标签存独立网格和历史，按列宽使用 8 MiB 的文本、单元属性预算估算行容量，最多 10,000 行，达到容量后淘汰最旧内容。滚动回看时保持锚点，回到底部后跟随新输出。后台标签继续消费输出，只更新可见终端的绘制。 |
| 尺寸、主题和焦点 | 按字体和 DPI 从视口计算列行数，仅在列行改变时请求 ConPTY 调整。终端视口内 `Ctrl+鼠标滚轮` 调整当前会话字号，向上放大、向下缩小，切换标签后保留字号。切换主题、窗口缩放、双屏 DPI 和全屏时维持当前会话。终端和标签菜单由 AwAUI 一起绘制，打开菜单时继续显示终端。 |

终端跟随工作区主题。切换时更新已打开的终端，保留子进程和终端缓冲区。深色使用 Dark+ 的前景、ANSI 16 色、光标和选区，背景为 `#1E1E1E`。浅色使用 One Half Light 的对应颜色，背景为 `#FAFAFA`。选区使用与背景明暗相反的文字以保留可读性。

## 架构与生命周期

1. **Windows 进程和 PTY 托管**接收同一终端启动配置解析出的可执行文件路径、参数、工作目录及初始列行数。通过源生成 P/Invoke 创建 ConPTY、输入输出管道和进程，将子进程及其派生进程纳入会话专用的 Job Object。创建进程时显式配置标准句柄，使标准输入输出连接到 ConPTY，包括从重定向了标准输出的环境启动应用时。输入、输出和等待退出在 UI 线程之外处理。两条管道独立工作，输出使用有界缓冲，连续输出按帧合并更新。启动失败释放已分配的句柄。正常关闭、重新启动、退出应用和应用被强制结束都要清理旧进程，关闭 PTY 时保持输出排空直至退出或超时清理。 [创建 ConPTY 会话](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session) · [Windows Terminal 的进程启动](https://github.com/microsoft/terminal/blob/main/src/cascadia/TerminalConnection/ConptyConnection.cpp) · [Windows Job Object](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
2. **终端状态**负责增量 UTF-8 解码、VT 序列、网格、终端模式、滚动历史和输入编码。UTF-8 与控制序列可跨管道读取边界。未知或超长控制序列可安全丢弃，不能吞掉之后的普通文本。终端状态与 PTY、控件和连接文件分离，便于确定性回放与日后替换平台适配器。优先复用通过验证的轻量组件，选型记录许可证、体积与 NativeAOT 验证结果。 [Windows VT 序列参考](https://learn.microsoft.com/en-us/windows/console/console-virtual-terminal-sequences)
3. **AwAUI 终端视图**负责字形、颜色、选择、滚动、焦点和 IME，使用 `.awaui` 和 Tailwind 放置视图并提供主题，C# 控件渲染可见网格。工作区使用会话标识、状态和能力，终端视图从会话读取显示状态；仅 RDP 继续使用 `NativeViewHost`。
4. **会话状态**区分「正在打开」「终端已打开」「已关闭」「启动失败」。运行中的程序负责在终端内呈现自己的连接和认证信息。进程结束后显示退出状态并保留终端画面，非零时显示退出码。选择「重新启动」在原标签创建新进程，旧进程的迟到输出不能更新新会话。 [OpenSSH 退出状态](https://man.openbsd.org/ssh#EXIT_STATUS)

## 实施与发布验收

1. 先用本地 PowerShell 和 CMD 打通 ConPTY 与 AwAUI 终端视图，验证交互、工作目录、列行数和进程清理。用固定数据流回放跨块的 UTF-8、VT 与大输出，核对字符宽度、样式、滚动、备用屏幕、退出码和边界保护。
2. 以 `ssh` 为终端启动命令，在回环端点验证密钥认证和首次主机确认。普通 .NET 和当前 Windows x64 NativeAOT 发布链路都要验证。使用 AwAUI Headless MCP 检查紧凑和宽窗口、终端属性和临时连接、深浅主题、菜单及选区。真实 ConPTY、IME、剪贴板和多屏 DPI 走 Windows 桌面验收。
3. 通过下列验收后，从应用、Inno Setup、Portable ZIP、构建脚本和许可清单移除 PuTTYNG 专用内容。升级安装后清理旧版安装程序拥有的 PuTTYNG 文件，保留用户配置、备份和外部安装的 PuTTY。记录同一机器上替换前后的安装包字节数、空闲及双会话工作集。

| 验收项 | 通过条件 |
| --- | --- |
| 统一入口 | 保存和临时连接的类型列表均为「RDP」「终端」。终端可从同一个编辑面板填写 `pwsh`、`cmd` 或 `ssh workbox`，并用相同的标签操作启动、重新启动和关闭。 |
| 本地 shell | Windows PowerShell 和 CMD 可直接启动。有 PowerShell 7 时可选，无 PowerShell 7 时仍可使用前两项。验证含空格或中文的起始目录、Tab 补全、命令历史、中文输入、Ctrl+C、调整列行数、`exit` 及重新启动。两个同款 shell 的当前目录及输入互相独立。 |
| 保存和临时 SSH 命令 | 对保存项和临时项都选择「终端」并填写 `ssh` 命令。使用别名、显式用户名端口和含空格的密钥路径连接回环 `sshd`。双击已打开的保存项切回原标签。验证密钥和代理免交互、首次主机确认、已知密钥变更拒绝、`BatchMode` 失败、密码型主机交互和缺少客户端提示。 |
| 终端日常操作 | 在真实 SSH 执行 `vim`、`less`、`top`，验证备用屏幕、颜色、选区、复制粘贴、中文 IME 和 Unicode 字宽。连续输出十万行后仍可切换标签，历史保持在上限内。移动到另一 DPI 的屏幕，验证远端行列数跟随变化。 |
| 会话独立性 | 同时打开本地 shell、运行 `ssh` 的终端和 RDP。切换标签时各会话继续运行。终端「重新启动」或 RDP「重连」只影响对应标签。关闭标签及退出应用时核对进程清理，强制结束应用后也要完成清理。 |
| 迁移与数据 | 用脱敏旧 JSON 和 mRemoteNG 文件覆盖普通连接、命名 PuTTY 会话、旧指纹、保存密码和非法命令。核对 ID、目录、备份、重新导入和 Windows Hello 门禁。两次迁移结果一致。导入的自定义命令和需要迁移的主机信任进入对应的待处理状态。 |
| 发布产物 | 分别验证 Inno Setup 新装、从现有版本升级及 Portable ZIP 解压，均能打开本地终端及原生 SSH、RDP 会话。系统缺少可选的 OpenSSH Client 时仍可打开本地终端。检查进程树与文件清单，确认 `ssh.exe` 来自 Windows 系统目录，产物不分发 PuTTYNG、WebView 或额外的终端进程宿主。 |

独立 ConPTY 探针在本机通过 CMD、Windows PowerShell 和 PowerShell 7 的命令输入、UTF-8 输出、含空格和中文的起始目录及退出码检查。Windows OpenSSH `9.5p2` 已用 `ssh -G` 验证用户名、IPv6、端口及 `BatchMode` 的解析。ModernRemote 内的联调与发布验收见 [验证记录](../validation/README.md#通用终端可行性)。
