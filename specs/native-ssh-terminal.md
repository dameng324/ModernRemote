# ModernRemote 原生 SSH 终端规格

状态为待实现。目标平台是 Windows 11 x64，沿用 .NET 11 和 AwAUI。当前发布版的行为见 [Windows 首版规格](windows-v0.1.md)。

## 目标与范围

用 AwAUI 在会话区原生绘制终端，使用 Windows ConPTY 运行系统 OpenSSH 客户端 `ssh.exe`。替换后，普通 SSH 使用密钥或 `ssh-agent`，用户可保存一条 `ssh workbox` 命令，双击连接即打开终端。目标体验覆盖 Windows Terminal 的常用 SSH 操作，包括颜色、光标、滚动回看、选择、复制粘贴、中文输入和全屏文本程序。运行时依赖为 AwAUI 与 Windows 自带组件，省去 WebView、PuTTYNG 和外部终端窗口。

连接树、保存及临时连接、同一保存项切回原标签、重连、关闭和全屏继续使用工作区的现有入口。RDP 继续通过现有 ActiveX 适配器工作。专门的本地终端标签、分屏、SFTP 界面和终端会话录制留待后续规格。

## 保存与打开 SSH 连接

- SSH 属性显示「连接名称」和「SSH 命令」，备注、图标及所在目录沿用现有编辑器。临时连接复用同一命令字段和校验。端口、用户名和密钥选项放入命令或本机 OpenSSH 配置。保存时校验语法，不发起连接。打开和重连时执行当前已保存的命令，已有会话保持原参数直到重连。
- 支持 `ssh workbox`、`ssh ops@server.example`、`ssh -p 2222 -i "~/.ssh/work key" ops@server.example`。带空格的密钥路径使用双引号，可填写绝对路径或 OpenSSH 支持的 `~` 路径。连接目标支持 DNS 主机名、IPv4、IPv6 和本机 SSH 配置别名。
- 版本一的可编辑语法是 `ssh [选项] 目标`，允许 `-p <1–65535>`、`-l <用户名>`、`-i <密钥文件>`、`-o BatchMode=yes` 和 `-o StrictHostKeyChecking=yes`。各选项最多出现一次，用户名可从 `-l` 或 `user@host` 提供，冲突时提示。按主机、别名和账户名各自的语法校验参数，拒绝控制字符、额外命令和不支持的选项。跳板和其它高级设置通过本机维护的 `~/.ssh/config` 别名，例如在 `Host workbox` 下配置 `ProxyJump`。
- 应用从 Windows 系统目录定位 `OpenSSH\ssh.exe`，直接启动固定程序和校验后的参数，使用 Windows 参数引用规则和 `--` 隔开目标。保存、导入或预览时仅做字段校验。用户显式打开或重连时，OpenSSH 才读取本机配置和密钥。导入命令只允许使用上述参数，跳板等设置由用户在本机配置文件中维护。 [OpenSSH 命令手册](https://man.openbsd.org/ssh) · [OpenSSH 客户端配置](https://man.openbsd.org/ssh_config)
- `SshCommand` 作为可选字段写入 ModernRemote JSON。新原生 SSH 连接以该字段为启动来源。连接树可用名称、备注和命令目标搜索。标签工具提示保留完整连接名称及 SSH 目标，底部状态显示命令中的目标或别名。缺少系统 OpenSSH 时，SSH 标签报告所缺的 Windows「OpenSSH 客户端」组件，并提供安装指引。 [Windows 的 OpenSSH 可选功能](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_install_firstuse)

## 认证与主机身份

- 免交互认证使用 OpenSSH 密钥或已加载密钥的 `ssh-agent`。服务器只允许密码或键盘交互时，用户在终端内处理 OpenSSH 的原始提示。终端回看只保留客户端实际回显的内容，应用不额外记录键盘输入。 [Windows OpenSSH 密钥认证](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_keymanagement)
- 普通连接沿用本机 OpenSSH 的主机密钥策略。默认策略下首次连接需要确认，已知主机的密钥变更会拒绝连接。显式选用 `-o StrictHostKeyChecking=yes` 时只接受已有受信公钥。需要完全无提示时使用 `ssh -o BatchMode=yes workbox`，事先建立受信主机密钥并准备好可用的密钥或 agent。未受信或认证失败时在终端保留 OpenSSH 原始提示。 [OpenSSH 主机密钥校验与 BatchMode](https://man.openbsd.org/ssh_config)
- OpenSSH 使用当前用户的 `known_hosts` 及本机信任配置。应用通过客户端的信任策略执行首次确认和严格校验。旧指纹的迁移要求见下节。

## 旧连接迁移

| 旧数据 | 迁移行为 |
| --- | --- |
| 普通 SSH 的主机、端口、用户名 | 用结构化字段生成 SSH 命令，保留连接 ID、目录、名称、备注和图标。原来实际生效的端口也写入命令。无效目标可在编辑器修正，迁移结果给出原因。 |
| `PuttySession` 会话名或旧 PuTTY 默认配置 | 保留显式的会话引用。命名会话、显式使用默认会话或可检测到依赖 PuTTY 默认的代理及主机信任设置时，标为「需要迁移 PuTTY 设置」，首次连接前核对新命令、路由和认证。可在本机 SSH 配置添加同用途的 `Host` 别名。摘要提醒可能依赖隐式默认配置的用户核对密钥和代理。 |
| 旧 `SshHostKey` 指纹 | 保留指纹，默认将条目标为「待迁移主机信任」。用户通过可信来源取得公钥、核对旧指纹并在 OpenSSH 中登记后，确认切换到 OpenSSH 信任配置，以严格模式启动。修改目标时重新确认。显式确认前该条目不可连接。 |
| 已保存的 SSH 密码 | 保留原凭据引用及受 Windows Hello 保护的查看、复制和显式明文导出；新后端不自动读取和发送旧密码。迁移结果提示密钥登录或在交互终端内输入密码。 |
| mRemoteNG XML、CSV 与旧 ModernRemote JSON | 保持现有导入入口和备份机制。报告需要迁移会话、主机信任和认证的条目。已有 `SshCommand` 的条目不重复生成。导入非法命令时保留条目并提示修改。 |

沿用现有写入锁、并发版本检查和上一次文件备份。升级重复运行时，用户已确认的原生命令及迁移状态保持有效。旧字段继续保存在兼容数据中，正式替换后，SSH 设置界面取消 PuTTYNG 路径入口。

## 终端行为

| 功能 | 版本一验收行为 |
| --- | --- |
| 终端显示 | 等宽字符网格。支持 UTF-8、中文全角和组合字符、光标移动及保存恢复、清屏、滚动区域、16 色、256 色和真彩色、应用光标键模式、主屏幕和备用屏幕。`less`、`vim`、`top` 能进入、刷新及退出，退出后恢复原画面。用实测兼容性确定对外声明的终端类型。 |
| 键盘与输入法 | 支持方向键、Home、End、Page Up、Page Down、功能键、常用 Ctrl 组合键。IME 候选跟随活动光标，组合阶段留在本机，只发送提交文本。终端获得焦点时 `Ctrl+C` 发送中断，`Ctrl+Shift+C` 复制选择，`Ctrl+Shift+V` 粘贴。应用既有标签切换入口始终可用，焦点可从会话菜单移入终端。 |
| 选择、粘贴和鼠标 | 普通终端支持滚轮回看和鼠标拖选。支持应用请求的 SGR 鼠标模式，并用 Shift 保留本地选择。明确的用户粘贴操作才读取剪贴板，按服务器启用的 bracketed paste 模式发送。远端输出无法通过 OSC 52 读写剪贴板，OSC 8 链接首版呈现为文本。 |
| 滚动与资源 | 每标签存独立网格和历史，默认回看最多 10,000 行且不超过 8 MiB 文本及属性数据，达到任一上限即淘汰最旧内容。滚动回看时保持锚点，回到底部后跟随新输出。后台标签继续消费输出，只更新可见终端的绘制。 |
| 尺寸、主题和焦点 | 按字体和 DPI 从视口计算列行数，仅在列行改变时请求 ConPTY 调整。切换主题、窗口缩放、双屏 DPI 和全屏时维持当前连接。SSH 标签菜单与终端由 AwAUI 一起绘制，打开菜单时继续显示终端。 |

## 架构与生命周期

1. **Windows 进程和 PTY 托管**通过源生成 P/Invoke 创建 ConPTY、输入输出管道和进程，将子进程及其派生进程纳入会话专用的 Job Object。输入、输出和等待退出在 UI 线程之外处理。两条管道独立工作，输出使用有界缓冲，连续输出按帧合并更新。启动失败释放已分配的句柄。正常关闭、重连、退出应用和应用被强制结束都要清理旧进程，关闭 PTY 时保持输出排空直至退出或超时清理。 [创建 ConPTY 会话](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session) · [调整 ConPTY 尺寸](https://learn.microsoft.com/en-us/windows/console/resizepseudoconsole) · [Windows Job Object](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
2. **终端状态**负责增量 UTF-8 解码、VT 序列、网格、终端模式、滚动历史和输入编码。UTF-8 与控制序列可跨管道读取边界。未知或超长控制序列可安全丢弃，不能吞掉之后的普通文本。终端状态与 PTY、控件和连接文件分离，便于确定性回放与日后替换平台适配器。优先复用通过验证的轻量组件，选型记录许可证、体积与 NativeAOT 验证结果。 [Windows VT 序列参考](https://learn.microsoft.com/en-us/windows/console/console-virtual-terminal-sequences)
3. **AwAUI 终端视图**负责字形、颜色、选择、滚动、焦点和 IME，使用 `.awaui` 和 Tailwind 放置视图并提供主题，C# 控件渲染可见网格。工作区使用会话标识、状态和能力，终端视图从会话读取显示状态；仅 RDP 继续使用 `NativeViewHost`。
4. **会话状态**区分「正在打开」「终端已打开」「已关闭」「启动失败」。`ssh.exe` 启动成功后显示终端可用，认证过程由终端实际输出提供。进程结束后显示退出状态并保留终端画面，非零时显示退出码。按「重连」在同一标签创建新终端，旧进程的迟到输出不能更新新会话。 [OpenSSH 退出状态](https://man.openbsd.org/ssh#EXIT_STATUS)

## 实施与发布验收

1. 先做 ConPTY 与系统 OpenSSH 验证，使用回环测试账户完成密钥认证、首次主机确认、窗口尺寸更新和进程清理。在普通 .NET 和当前 Windows x64 NativeAOT 发布链路上验证。记录 OpenSSH 版本及可选组件缺失时的提示。
2. 接入终端状态与 AwAUI 视图。用固定数据流回放跨块的 UTF-8、VT 与大输出，核对字符宽度、样式、滚动、备用屏幕、退出码和边界保护。使用仓库的 AwAUI Headless MCP 验证紧凑和宽窗口下的属性、临时连接、浅深主题、菜单和选区。真实 ConPTY、IME、剪贴板和多屏 DPI 走 Windows 桌面验收。
3. 通过下列验收后，从应用、Inno Setup、Portable ZIP、构建脚本和许可清单移除 PuTTYNG 专用内容。升级安装后清理旧版安装程序拥有的 PuTTYNG 文件，保留用户配置、备份和外部安装的 PuTTY。记录同一机器上替换前后的安装包字节数、空闲及双会话工作集。

| 验收项 | 通过条件 |
| --- | --- |
| 真实 SSH | 在 Windows 系统 OpenSSH 分别使用别名、显式用户名端口和含空格的密钥路径连接回环 `sshd`。密钥和代理可免交互。首次主机确认、已知密钥变更拒绝、`BatchMode` 失败、密码型主机的交互、缺少客户端均有可读结果。 |
| 终端日常操作 | 在真实 SSH 执行 `vim`、`less`、`top`，验证备用屏幕、颜色、选区、复制粘贴、中文 IME 和 Unicode 字宽。连续输出十万行后仍可切换标签，历史保持在上限内。移动到另一 DPI 的屏幕，验证远端行列数跟随变化。 |
| 会话独立性 | 同时打开两条 SSH 与一条 RDP，切换标签不重复登录。重连仅替换对应 SSH 进程。关闭一个标签、正常退出以及强制结束分别核对 SSH 及其会话子进程，RDP 和其他会话按各自的生命周期工作。 |
| 迁移与数据 | 用脱敏旧 JSON 和 mRemoteNG 文件覆盖普通连接、命名 PuTTY 会话、旧指纹、保存密码和非法命令。核对 ID、目录、备份、重新导入和 Windows Hello 门禁。两次迁移结果一致，未确认的信任配置无法启动连接。 |
| 发布产物 | 分别验证 Inno Setup 新装、从现有版本升级及 Portable ZIP 解压，均能建立原生 SSH 和 RDP 会话。检查进程树与文件清单，确认 `ssh.exe` 来自 Windows 系统目录，产物不分发 PuTTYNG、WebView 或额外的终端进程宿主。 |

当前可行性证据为本机 Windows OpenSSH `9.5p2` 的 `ssh -G` 参数展开。显式用户名、IPv6 地址、端口与 `BatchMode` 均被解析。ConPTY 联调及以上验收待实现后记录到 [验证记录](../validation/README.md)。
