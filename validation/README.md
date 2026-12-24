# AwAUI 原生会话与 Headless 验证

## 2026-12-24 实测

环境为 Windows 11 Pro x64、.NET 10、AwAUI `0.3.16` 和 PuTTYNG `v0.85.0.1x64`。RDP 和 SSH 服务运行于一次性 Debian 容器，宿主端口只绑定到 `127.0.0.1`。PuTTYNG 从上游 Release 获取，SHA-256 与 GitHub 发布资产摘要一致。

| 范围 | 结果 |
| --- | --- |
| RDP ActiveX | 在 AwAUI 托管的 WinForms 子窗口内初始化。ActiveX 报告连接成功，xrdp 服务端确认认证成功并启动 Xorg 桌面。 |
| PuTTYNG | 使用 `-hwndparent` 将终端嵌入第二个会话容器。SSH 服务端确认已进入真实交互式 shell。 |
| 标签与尺寸 | 来回切换三轮，验证原生窗口显示和隐藏、RDP 连接保持、PuTTYNG 进程及 HWND 保留。调整 AwAUI 窗口大小后，原型显式调整 PuTTYNG 的客户区并核对实际宽度。 |
| Headless MCP | `awaui-debug` `0.3.16` 在 Debug 中返回组件树和无障碍树。按 `.ssh-tab` 点击后页面显示 SSH 占位会话，调整到 `760 × 520` 并成功抓取 PNG。主题命令执行成功，原型的占位页面使用固定颜色。 |
| 构建和体积 | Debug 编译通过，零警告。依赖已安装 .NET Desktop Runtime 的 Release 原型文件约 `6.38 MiB`，没有 WebView 或 Chromium 文件。该数字包含仍随框架包发布的 Headless 和 Diagnostics 程序集，未计入系统运行时和外置 PuTTYNG。 |

待验证项目包括 Windows RDP 服务端、RD Gateway、键盘与输入法、剪贴板、多屏 DPI、全屏、弹窗叠层和长时间会话。Headless 验证覆盖原型界面，真实会话能力以 Windows 桌面测试为准。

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
