# ModernRemote Windows 首版规格

## 目标与范围

首版面向 Windows 11 x64，正式应用使用 .NET 11 和 AwAUI 原生桌面界面。已有用户可以继续使用熟悉的连接分组、快速连接、多会话标签和常用协议。界面优先改善连接查找、属性编辑和会话切换。Windows 其他版本和架构按实测结果扩展支持范围，跨平台留待后续产品决策。

本文记录最初的 Windows 发布范围。现有预览使用「RDP」和「终端」两类连接，SSH 作为终端启动命令。PuTTYNG 替换和旧 SSH 配置迁移见 [通用原生终端规格](native-ssh-terminal.md)。

当前工作区从全局「＋」在根目录建项，从目录菜单在对应目录建项。属性显示目录路径，拖动保存项可更换目录。新建和临时连接使用 RDP／终端单选。RDP 高级设置分为显示与声音、连接与网关、本地资源、画质与性能，分类和保存栏固定，选项可直接选择。打开没有可用密码的已保存 RDP 时，登录弹窗显示目标和当前配置的用户名，包含已配置的域。可仅使用本次输入、记住密码或交给 Windows 登录。记住的密码存于 Windows 凭据管理器。主窗口在退出时独立保存普通态几何和最大化状态，启动时按可用显示器工作区限制位置和尺寸。

左下角「导入」可选 mRemoteNG（XML 或 CSV）、Windows Terminal（`settings.json`）和 ModernRemote（JSON 备份）三种来源。Windows Terminal 导入行为见 [通用原生终端规格](native-ssh-terminal.md#windows-terminal-配置导入)。

连接属性中的图标选择器以一行显示当前选项。展开后可选「随协议」、20 个内置 SVG 预设或「自定义图片」。选择「自定义图片」后显示路径输入框，支持本地完整路径及 HTTP(S) 地址。图标随连接保存并在连接树显示。

连接树和活动会话条显示颜色标签。RDP 显示蓝色协议标记，直接启动 `ssh` 或 `ssh.exe` 的终端显示青色 SSH 标记。手动标签在连接属性中维护，名称最长 24 字符，可从红、橙、绿、蓝、紫、灰中选色。界面显示首个手动标签及其余数量，完整标签名可通过悬停和无障碍描述读取。手动标签可搜索，随连接保存、复制和导出到 ModernRemote JSON。协议标记由连接配置生成。

每条保存的 RDP 或终端连接可在属性勾选「启动时自动打开」，默认关闭。启用后连接树显示琥珀色「自启」标签，悬停提示「启动时自动打开」。应用按连接文件中的顺序打开已启用的连接，同一连接复用已有标签。RDP 仍按常规流程读取凭据及请求验证。启动队列在密码、认证、首次启动确认或失败提示期间等待，关闭提示后继续处理下一项。ModernRemote JSON 备份保留此设置。

连接和文件夹支持通过行边缘插入并调整同级顺序，拖到文件夹中间可移入该目录。拖动文件夹时保留子树，禁止循环层级。可使用 `Ctrl+单击` 多选或 `Shift+单击` 连续选择，选中项批量移动时按原树顺序插入。选择一行后按 `F2` 原地改名，`Enter` 保存，`Esc` 取消。属性直接显示备注和图标，标题可用于拖动弹窗。

同步打开失败和会话连接失败使用工作区弹窗提示，失败的会话保留重连入口。

从 RDP 切回本地搜索、属性及其他工作区控件时，主窗口收回 ActiveX 子窗口的系统键盘焦点。点击远程桌面后，按键交给 RDP。单击会话标签头切换会话，双击通过正常的关闭流程关闭该会话。

会话菜单与 RDP 画面重叠时，外层原生宿主窗口为菜单让出重叠区域。菜单关闭后恢复完整视口，RDP 会话和远端尺寸保持稳定。

| 功能 | 首版目标 |
| --- | --- |
| 连接工作区 | 可搜索、折叠和调整宽度的连接树。搜索框右侧的加号菜单提供新建连接、新建目录和临时连接，主题和设置放在左下角。展开图标使用 SVG，连接可使用图标预设、本地图片完整路径或 HTTP(S) 地址。连接文件导入时保留图标地址，在属性内确认后加载自定义图片。工作区获得焦点时，支持 `Ctrl+T` 打开临时连接，`Ctrl+PageUp` 和 `Ctrl+PageDown` 切换会话，`Esc` 关闭弹窗或退出全屏。原生会话有焦点时由协议客户端处理按键。 |
| 会话标签 | 支持并行会话。保存项已打开时切回其现有标签，连接 ID 相同的打开操作不发起新连接。标签以图标区分 RDP 和终端，当前标签以底色和字重突出。标签的「…」或右键菜单提供关闭、重连及 RDP 的 Ctrl+Alt+Del。按配置进入全屏的 RDP 会话可以从菜单退出全屏。当前会话状态指示和地址显示在窗口底部。会话菜单仅在覆盖区域裁剪原生视图，远端桌面保持显示和原有尺寸。切换标签保持其他会话在线，打开、切换或缩窄窗口时自动显示当前标签，超出范围的标签可横向滚动。重连读取保存项的当前配置。RDP 断开后保留系统原因，支持显示更新的服务端在视口尺寸稳定后更新远端分辨率。 |
| 属性编辑 | 常用字段直接可见，高级选项按协议分组。连接直接保存自己的设置，目录用于分组。连接和目录属性弹窗滚动字段区，标题、验证反馈和操作按钮保持可见。RDP 高级选项支持显示模式、自动调整分辨率、管理会话、服务器身份验证、负载均衡令牌、网关地址、网关模式、网关认证，以及 Windows 组合键、剪贴板、驱动器、打印机、串口和并口及智能卡重定向。 |
| 连接文件 | 以 mRemoteNG v1.76.20 和上游 XML v2.6 示例为兼容基准，验证读取、编辑、保存和回读。保留文件夹层级、连接 ID 和已支持的协议设置。升级旧配置或导入 mRemoteNG 时，将原来生效的继承值复制到各条连接。本地保存保留上一份文件备份。通过正常解锁和导出获得的密码迁移到 Windows 凭据管理器。导入有缺项时，结果列出待补密码的连接数量、其他协议和已识别的未迁移设置。无法解析的文件在导入窗口内显示错误，保留已有连接。 |
| 保存和查看密码 | 勾选「记住新密码」并保存属性时，把输入的密码保存到 Windows 凭据管理器。已有凭据可用于连接。点击查看或复制密码时，由 Windows Hello 验证当前用户。 |
| 协议与工具 | 运行 RDP 和 SSH。导入时保留其他协议条目并显示未支持提示。外部工具、插件及特殊配置通过所选上游版本列清单。 |
| 视觉与操作 | 使用 AwAUI `ExtendClientArea` 和 `data-window-region` 绘制标题栏，由框架处理拖动、双击和窗口按钮的命中区域。最小化、最大化／还原和关闭按钮均有悬停反馈，关闭按钮悬停时显示红色。使用紧凑的桌面布局、深浅主题和可辨识的焦点状态，保证键盘可访问的连接树、标签和对话框。任务栏、可执行文件和安装程序采用应用图标。 |

## 架构

1. **AwAUI 工作区**使用 `.awaui` 声明连接树、属性表单、标签、标题栏和弹窗，优先使用 Tailwind 工具类编写布局。AwAUI `0.3.16` 在 .NET 构建时编译 Tailwind。工作区样式表用 `@apply` 定义共享控件样式，并维护主题变量、自绘窗口按钮和控件状态。C# 分部类处理状态及操作，运行时使用 AwAUI Windows 后端。
2. **连接与会话逻辑**管理独立连接配置、会话 ID 和状态。视图通过连接、显示、隐藏、重连和关闭等操作驱动会话。会话能力随协议和适配器提供，例如全屏或发送远程组合键。会话生命周期独立于标签显示状态。
3. **Windows 会话托管**将原生会话挂到各自的子窗口，由 AwAUI `NativeViewHost` 布局。RDP 在 AwAUI 主进程的 STA 界面线程上，通过原生 ATL 的 `AtlAxCreateControlEx` 托管 Windows 内置的 `mstscax.dll`。Windows 适配器使用 .NET `GeneratedComInterface` 和 `ComWrappers` 调用控件，对 RDP 的双接口显式定义 `IDispatch` ABI 及所用的 `VARIANT` 布局，并管理 COM 引用、事件订阅和控件销毁。SSH 由 PuTTYNG 子进程连接，`-hwndparent` 指向应用持有的子窗口容器。适配器负责焦点、客户端大小、显示隐藏和退出清理。应用弹窗需要覆盖会话区时，优先验证独立的原生弹窗或临时隐藏会话视图。
4. **上游复用**先记录基准版本和要保留的配置行为，再接入上游已有的协议和持久化逻辑。避免让原来的 WinForms 停靠容器成为 AwAUI 工作区的依赖。引入或分发上游源码及 PuTTYNG 时，核对许可证与随包通知。
5. **界面验证**将 UI 的测试状态和真实连接配置分开。同一工作区可在 Debug 下用假会话运行 Headless MCP。若将来需要 Linux Agent 验证，提供不引用 Windows 会话适配器的独立预览入口。

## mRemoteNG 迁移范围

| 上游功能 | 当前处理 |
| --- | --- |
| 连接树、快速连接、多会话 | 工作区支持拖动目录或连接到目标目录或根目录，禁止循环目录结构。属性页显示所属目录。连接和目录各有一个行菜单，可从「…」、右键、菜单键或 `Shift+F10` 打开。菜单提供编辑、创建副本和删除，目录另有新建连接与目录，连接另有打开，仍可双击连接或按 `Enter`。删除需要确认，目录须为空，已打开的会话保留。通过「创建副本」或 `Ctrl+D` 可复制连接或整个目录，副本获得新的连接 ID，保留独立属性与凭据引用。目录展开状态随配置保存，从 mRemoteNG XML 的 `Expanded` 导入，并随 ModernRemote JSON 导出。搜索按名称或当前生效的主机地址临时显示匹配项，清空后恢复目录原来的展开状态。只折叠或展开目录时，保留上一份连接编辑备份。 |
| 备注与自定义字段 | 导入 XML 的 `Descr`、CSV 的 `Description` 及两种格式的 `UserField`。连接和目录属性可编辑多行备注。旧自定义字段仍随 JSON 备份保留，可用于搜索。 |
| RDP、SSH2 | SSH2 映射为 SSH。RDP 与 SSH 已完成回环联调，正式发布以 Windows 桌面验收为准。 |
| RDP 显示与管理会话 | 从 XML 和 CSV 导入随窗口、固定分辨率、智能缩放、连接时全屏、自动调整分辨率及管理会话，并保存原来生效的值。导入无法识别的分辨率时报告并按继承值或默认值处理。旧版 XML 的 `ConnectToConsole` 与 `InheritUseConsoleSession` 映射为 ActiveX 的管理会话选项。 |
| RDP 画质与性能 | 从 XML 和 CSV 导入颜色深度、持久位图缓存、桌面壁纸、视觉主题、字体平滑和桌面合成。各项独立设置，未配置的选项沿用 ActiveX 已有设置。导入无法识别的设置时在结果中提示。 |
| RDP 空闲断开 | 从 XML 和含值的 CSV 导入 `RDPMinutesToIdleTimeout`、`RDPAlertIdleTimeout`。时间和提醒分别保存。`0` 分钟关闭空闲断开，支持 `1–240` 分钟，提醒默认关闭。mRemoteNG v1.76.20 CSV 未导出这两项的值，导入结果提示从 XML 导入或在属性中补齐。 |
| RDP 声音播放 | 从 XML 和 CSV 导入本机播放、远程计算机播放或不播放。从 XML 和包含音质字段的 CSV 导入动态、中等或高音质。播放位置和音质分别保存。mRemoteNG v1.76.20 的 CSV 不导出音质值，导入时提示从原 XML 导入或在属性中补齐。 |
| RDP 服务器身份验证 | 从 XML、CSV 导入「必须验证成功」和「验证失败时询问」，并保存原来生效的值。旧版跳过验证的设置改为按安全默认值处理，验证失败时询问，迁移结果说明变化。显式设置无法识别时要求验证成功，迁移结果提示核对。 |
| RDP 负载均衡 | 从 XML 和 CSV 导入原来生效的 `LoadBalanceInfo`。属性页输入连接代理提供的令牌值，例如 `tsv://` 开头的集合标识。支持单行、最多 203 个 UTF-8 字节。连接时通过 ActiveX 发送，并补上协议要求的 CRLF。显式留空使用控件的默认路由字段。 |
| 已保存的 PuTTY 会话 | 从 XML 和 CSV 读取 `PuttySession`，保留原来使用的会话名称和显式的默认设置。导入与 JSON 导出仅记录会话名称，Windows 会话适配器读取当前用户下的本机 PuTTY 配置。适用于 SSH。 |
| RD Gateway、RDP 重定向 | 从 XML 和 CSV 导入「不使用」「始终使用」「直连失败时使用」三种网关模式，以及 Windows 组合键、驱动器、打印机、串口和并口、智能卡的重定向设置，保存原来生效的设置。网关认证可由 Windows 提示、使用远程主机凭据、使用独立网关凭据或使用智能卡。从 mRemoteNG 导入对应的认证来源、独立用户名和域，并保存原来生效的值。 |
| RDP 指定重定向盘符 | 连接属性可指定本机盘符，应用在连接前逐项启用 ActiveX 驱动器，并关闭动态驱动器重定向。关闭、全部和指定盘符都可在每条连接中单独配置。mRemoteNG 的 `RedirectDiskDrives` 仍分别映射为全部或关闭。指定盘符在 ModernRemote JSON 中保存，盘符不可用时在连接标签报告。 [ActiveX 驱动器集合](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientnonscriptable3-drivecollection) · [ActiveX 盘符重定向状态](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpdrive-redirectionstate) |
| Telnet、Rlogin、RAW | 与其他未支持的协议一样，导入和升级时保留原协议及配置字段。连接属性和临时连接的可选协议为 RDP、SSH。 |
| SSH1、VNC、HTTP、HTTPS、ICA、IntApp | 导入保留协议名称和受支持的连接字段，并显示提示。运行这些连接继续使用 mRemoteNG。 |
| XML、CSV、导出和密码 | 导入支持 mRemoteNG XML、CSV，兼容 v1.76.20 中保留继承时行尾多出的分号和子节点先于目录的顺序。导出使用 ModernRemote JSON。XML 中受保护的密码标记为需重新输入，可迁移的密码由 mRemoteNG 正常解锁并导出。 |
| 外部工具、插件、停靠和浮动窗口及其他协议专属字段 | 继续使用 mRemoteNG。验收时以用户样例核对具体工作流。 |

上游基准与样例见 [mRemoteNG v1.76.20](https://github.com/mRemoteNG/mRemoteNG/releases/tag/v1.76.20)、[协议列表](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/ProtocolType.cs)和[验证记录](../validation/README.md#连接文件回归)。

mRemoteNG v1.76.20 的 CSV 导出会删除字段中的分号，备注中的换行也未用引号包围。保留这些备注时使用原 XML。导入字段数不一致的 CSV 时显示出错行，并保留已有连接。 [上游 CSV 导出源码](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Config/Serializers/ConnectionSerializers/Csv/CsvConnectionsSerializerMremotengFormat.cs)

多个窗口共用连接文件时，保存连接、导入和保存工作区设置前会在写入锁内核对最新配置。旧窗口遇到冲突时提示重新打开工作区，当前文件和上一份备份保留。目录折叠和复制在最新版本上操作，并将操作后的连接列表返回当前窗口。

导出使用独立的 JSON 文件。选择当前工作区的连接文件或其备份时，导出窗口提示改选路径。默认导出只记录凭据引用。显式选中「包含明文密码」并通过一次 Windows Hello 后，单独的 JSON 备份包含已保存的主机及 RD Gateway 密码。验证取消、凭据读取失败或写入失败时保留原目的文件。重新导入备份会在当前用户的凭据管理器创建凭据。

RDP 自定义负载均衡令牌作为 UTF-8 字节通过 ActiveX 的 `LoadBalanceInfo` 发送。连接文件保存令牌内容，保留空格和 Unicode。字节上限为 X.224 报头和可选协商数据预留空间。导入无效令牌时在导入结果中报告。 [ActiveX 负载均衡属性](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings-loadbalanceinfo) · [X.224 路由字段](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpbcgr/18a27ef9-6f9a-4501-b000-94b1fe3c2c10)

新连接及没有保存服务器身份验证策略的现有 ModernRemote 连接，在 Windows 验证失败时会显示系统提示。选择「必须验证成功」时，Windows 拒绝未经验证的服务器。RDP 启用 CredSSP，按服务端和 Windows 策略协商网络级别身份验证，导入曾关闭 CredSSP 的连接时显示提示。 [ActiveX 服务器身份验证](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings4-authenticationlevel) · [ActiveX CredSSP](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings6-enablecredsspsupport)

RDP 会话建立后显示「已连接」。ActiveX 发出 `OnLoginComplete` 后，状态更新为「已连接 · 已登录」。使用「重连」时创建新的控件，重新等待登录事件。 [ActiveX 登录完成事件](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscaxevents-onlogincomplete)

PuTTYNG 先读取保存的会话，再应用 ModernRemote 的协议、主机和端口。SSH 可使用连接条目填写的用户名。终端、密钥文件、代理等其余选项沿用本机 PuTTY 会话。SSH 主机身份按连接条目的目标核对。连接指纹和 PuTTY 会话的手动信任清单同时存在时，提示用户选择一处配置，避免 PuTTYNG 将两份清单合并。会话不存在或名称超出当前 Windows 代码页时，连接会显示具体原因。 [mRemoteNG 的 PuTTY 参数](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/PuttyBase.cs) · [PuTTY 协议和命令行](https://the.earth.li/~sgtatham/putty/0.85/htmldoc/Chapter3.html)

PuTTYNG 在会话结束后保留原生终端时，根据其未活动窗口标题显示「终端报告未活动」。用户可在原标签查看错误并重连，应用继续观察终端状态。PuTTYNG 进程以非零退出码退出时，标签显示「连接失败」和退出码。 [PuTTYNG 终端内错误输出](https://github.com/mRemoteNG/PuTTYNG/blob/e1185e021c2a8328feea207d590a5b2140f02af3/patches/0003-window-inline-error-output.patch)

每条嵌入式终端会话在创建 PuTTYNG 时将子进程加入独立的 Windows Job Object。正常关闭标签时先请求终端关闭，再释放该会话的 Job Object。主进程被强制结束时，Windows 随最后一个 Job Object 句柄关闭终止对应的 PuTTYNG 进程。 [Windows Job Object](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects) · [创建子进程时加入 Job Object](https://devblogs.microsoft.com/oldnewthing/20230209-00/?p=107812)

升级旧版 ModernRemote 配置时，只有非空网关地址的条目仍会始终使用网关，显式留空的连接仍按原先实际生效的网关配置迁移。显式选择使用网关但缺少地址时，连接界面会提示补全。 [Windows ActiveX 网关模式](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclienttransportsettings-gatewayusagemethod)

独立网关密码和远程主机密码使用各自的 Windows 凭据引用，查看和复制均须经 Windows Hello 验证。mRemoteNG XML 中受保护的网关密码标为需重新输入，正常导出的 CSV 可将独立网关密码存入凭据管理器。选择「直连失败时使用网关」时，由 Windows 判定路由，并在需要时提示补填网关凭据。 [ActiveX 网关认证来源](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclienttransportsettings-gatewaycredssource) · [ActiveX 网关账户属性](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclienttransportsettings2)

RDP 系统验证对话框由 ModernRemote 主窗口拥有。当对话框打开时，应用的连接超时计时暂停。此时请求关闭应用，主窗口会保留，等用户完成或取消验证后再关闭会话和退出。 [ActiveX 验证对话框的窗口归属](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientnonscriptable2-uiparentwindowhandle)

进出全屏时保留 RDP 和 SSH 的原生宿主。「连接时全屏」在打开或重连时进入应用全屏。随窗口和连接时全屏在启用自动调整时，通过 `UpdateSessionDisplaySettings` 更新远端桌面。尺寸取自可见会话的客户区，宽度向下取偶数并限制在 `640–4096` 像素，高度限制在 `480–4096` 像素。拖动调整时等待尺寸稳定，隐藏标签和最小化窗口暂停发送请求。固定分辨率以配置的尺寸连接。智能缩放和禁用自动调整时保持初始远端分辨率，由 ActiveX 适配本地视口。 [ActiveX 显示设置](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/legacy/mt703457%28v%3Dvs.85%29) · [ActiveX 初始桌面尺寸](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscax-desktopwidth) · [ActiveX 管理会话设置](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings6-connecttoadministerserver)

RDP 连接时从主窗口所在显示器读取 Windows DPI，将桌面缩放系数写入 ActiveX 初始设置。桌面系数限制在 `100%–500%`，设备系数取协议支持的最近档位 `100%`、`140%` 或 `180%`。随窗口和连接时全屏在自动调整启用时，每次更新同时传递像素尺寸和缩放比例。移动到不同 DPI 的显示器后，单独的缩放变化也会触发更新。远端实际能否应用缩放取决于服务端能力。 [Windows 窗口 DPI](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdpiforwindow) · [ActiveX 初始扩展属性](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpextendedsettings-property) · [RDP 显示布局参数](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpedisp/ea2de591-9203-42cd-9908-be7a55237d1c)

RDP 高级选项在连接前将播放位置和音质分别写入 ActiveX 的 `AudioRedirectionMode` 和 `AudioQualityMode`。未配置这两个选项的 ModernRemote 连接仍采用本机播放和动态音质。音质设置用于重定向到本机的播放流。 [mRemoteNG v1.76.20 RDP 选项](https://github.com/mRemoteNG/mRemoteNG/blob/068f5942e73a0b4e3c461d861216788ac5a4958a/mRemoteV1/Connection/Protocol/RDP/RdpProtocol.cs) · [ActiveX 播放位置](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientsecuredsettings-autoredirectionmode) · [ActiveX 播放音质](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings7-audioqualitymode)

RDP 在连接前向 ActiveX 设置选定的颜色深度和持久位图缓存，并只更新有配置的 `PerformanceFlags` 位。远端实际采用的画面效果取决于协议协商和服务端策略。桌面合成需要服务端支持并采用 32 位色深。 [ActiveX 颜色深度](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclient-colordepth) · [ActiveX 位图缓存](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings-bitmappersistence) · [RDP 性能选项协议定义](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-rdpbcgr/05ada9e4-a468-494b-8694-eb806a0ecc89)

ActiveX 在空闲达到设置值后通知 ModernRemote。应用断开该 RDP 会话，保留标签、断开原因和重连入口。开启提醒时，工作区底部显示对应连接名，切换其他会话时也能看到。 [ActiveX 空闲时间](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientadvancedsettings-minutestoidletimeout) · [空闲事件](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscaxevents-onidletimeoutnotification)

## 发布方式

Windows x64 的发布目标是 NativeAOT。通过原生会话和双协议联调验收前，使用普通 .NET 构建生产适配器和验证功能。需要免装运行时时，可先用关闭裁剪的自包含 .NET 发布。旧 WinForms `AxHost` 原型可作为会话行为比对基线。

验收用 ZIP 由 `build/Build-WindowsPackage.ps1` 在 Windows 上生成，包含 NativeAOT 主程序、固定版本并校验摘要的 PuTTYNG、其所需的 x64 Visual C++ 运行库、构建信息及第三方许可。解压后从同一目录启动。最终发布仍需通过下文的 Windows 桌面验收。

Headless MCP 用于 Debug 开发，正式构建关闭诊断会话。记录空壳、单会话和多会话的启动时间与空闲内存，并检查应用包体积与依赖。已有的 NativeAOT 原型分别验证了 ATL RDP 登录 xrdp、窗口缩放与隐藏恢复，以及 PuTTYNG 登录 SSH。实测范围见[验证记录](../validation/README.md#nativeaot-与自包含发布验证)。

GitHub 的版本标签工作流用 Inno Setup 为 Windows x64 构建当前用户安装包，并上传安装包及 SHA‑256 清单。安装与卸载管理程序目录与开始菜单快捷方式，连接配置及 Windows 凭据仍按各自的存储规则处理。安装版启动后默认检查公开 GitHub Releases 的最新正式版本，设置中提供关闭自动检查和手动检查。下载验证来自发布记录的字节数和 SHA‑256。用户确认安装后，安装程序等待旧进程退出，升级已有安装并重新启动应用。Portable ZIP 提供手动检查入口。

## Windows 凭据

- 使用 Windows 凭据管理器的通用凭据 `CRED_TYPE_GENERIC`，按当前用户和本机保存。条目名使用 ModernRemote 前缀及稳定的凭据 ID，连接文件和普通导出仅保存凭据引用。连接改名或移动时保留引用。系统策略禁止保存或条目被删除时，提示重新输入密码。
- 属性页默认遮蔽密码。查看、复制和明文导出需要用户显式触发。Windows Hello 返回 `Verified` 后从成功时间开始计时 30 分钟，有效期内当前应用进程可以复用验证，复用不延长有效期。离开当前弹窗或修改凭据来源会使待处理请求失效。取消、失败或不可用时保持遮蔽，操作区显示结果。窗口在验证结束时处于最小化状态须重新操作，已经显示的密码在切换连接、关闭详情、最小化窗口或查看满 15 秒时重新遮蔽。
- 复制成功后，当前 Windows 剪贴板可供粘贴。复制时登记 Windows 的剪贴板历史与云同步排除格式。
- Windows Hello 门禁作用于 ModernRemote 的查看和复制入口。协议适配器仍可在连接时使用已保存密码。Windows 通用凭据的读取权限跟随用户登录令牌，因此同一用户身份下有相应访问权限的进程可能读取该条目。
- 迁移时保留 mRemoteNG 原文件。按选定基准版本正常解锁并读取可迁移的密码，成功保存到 Windows 凭据管理器后再提交对应引用。原主密码未知、来源不可读取或系统策略拒绝存储时，保留连接资料并明确标记凭据状态。

[Windows 通用凭据](https://learn.microsoft.com/en-us/windows/win32/api/wincred/ns-wincred-credentialw) · [读取凭据的用户范围](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credreadw) · [桌面应用发起 Windows Hello 验证](https://learn.microsoft.com/en-us/uwp/api/windows.security.credentials.ui.userconsentverifier) · [剪贴板历史与云同步格式](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats)

## 实施顺序

1. 从 ATL 与源生成 COM 原型提炼正式 RDP 适配器，接入 `IMsTscAxEvents`，验证错误、取消、重连和关闭。用现有原型核对显示、缩放和会话行为。当前结果见[验证记录](../validation/README.md)。
2. 建立应用壳、调试预览入口和会话边界，接入连接树、快速连接和标签。在同一主程序联调 ATL RDP 与 PuTTYNG，覆盖普通 .NET 和 NativeAOT 两种构建。
3. 确定 mRemoteNG 兼容基准，验证导入、保存与回读。补齐首版日常流程并演练从原应用迁移。
4. 使用验证包完成下面的 Windows 桌面验收，再制作正式发布包。

## 发布验收

- 从 Windows x64 NativeAOT 发布产物启动，在同一窗口同时连接一条 Windows RDP 和一条 SSH。反复切换标签，两条会话继续在线。关闭一条或关闭应用后，相应连接、原生窗口、COM 资源和 PuTTYNG 进程正常退出。
- 在 Windows RDP 服务端验证连接成功、失败、断开、重连和对应的 COM 事件，覆盖现有工作流使用的 RD Gateway 与设备重定向。
- 在会话与应用之间往返焦点，验证键盘、粘贴、远端组合键、应用快捷键，以及 SSH 输入法和 Unicode 显示。覆盖窗口缩放、不同 DPI 的双屏移动、全屏进出和覆盖会话区的对话框。
- 用脱敏的 mRemoteNG 数据验证文件夹、继承值转为独立设置、不同协议字段、凭据要求、备份和保存回读。对上游版本清单中的每项功能记录保留方式及其验证结果。
- 使用合成密码验证凭据可通过系统读取和删除，连接文件仅保存引用。实测 Windows Hello 的成功、取消和不可用路径，确认查看与复制均受门禁保护，切换连接或超时会遮蔽，删除条目后可重新输入。
- Headless MCP 覆盖连接树搜索、行菜单的三点入口和键盘入口、编辑、删除确认、标签切换、错误状态、浅色和深色、紧凑和宽窗口。Windows 桌面复验行右键与原生会话同时打开的行为。保存代表性截图和运行证据。
- 在交互式 Windows 桌面验证自绘标题栏的拖动、双击最大化、窗口按钮和边缘缩放，以及最大化和还原时标题栏布局。
- 对发布产物检查依赖清单和应用文件体积。确认应用无需 WebView、Chromium 或常驻中间服务即可启动和建立 RDP、SSH 会话。
