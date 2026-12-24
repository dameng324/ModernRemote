---
name: awaui-headless-mcp
description: 开发、调试或验收 ModernRemote 的 AwAUI 界面时使用。通过仓库固定版本的 AwAUI CLI 和 Headless MCP 检查组件树、输入、布局和截图。
---

# AwAUI Headless MCP 界面验证

本技能改编自 RoboRelay 的 `.agents/skills/awaui-headless-mcp/SKILL.md`，保留其无窗口启动、检查、修改和复验流程。ModernRemote 正式界面的 Debug 入口是 `src/ModernRemote.Windows/ModernRemote.Windows.csproj`。

## 启动

```powershell
dotnet tool restore
dotnet tool run awaui debug mcp --project src/ModernRemote.Windows/ModernRemote.Windows.csproj --headless --no-watch
```

将命令作为 MCP 客户端的 stdio 子进程。启动后依次发送 `initialize` 和 `notifications/initialized`，用 `tools/list` 查看当前版本提供的工具。没有 MCP 客户端时，可用脚本通过 stdin/stdout 交换逐行 JSON-RPC，并单独记录 stderr。

单次检查使用 `--no-watch`。需要观察热重载时移除该参数，用 `verify_hot_reload` 检查上次 `get_tree` 的 revision 后是否出现预期改动。手动附加时，先启动 `dotnet tool run awaui dev --agent --allow-input --headless <项目路径>`，再连接已有会话。

## 验证步骤

1. 调用 `wait_frames` 等两帧，读取 `get_tree` 和 `get_accessibility_tree`，保存并查看截图。正式项目的无窗口模式使用预设的假连接。
2. 根据元素引用或选择器操作。工作区可先点击 `.connection-search` 并输入筛选条件，再点击匹配行的 `.tree-open`，确认 `.session-tab` 和 `.session-placeholder` 显示相应的假会话。可按任务验证搜索、编辑、标签、错误和对话框等实际交互。
3. 调整到紧凑和宽窗口，检查布局、截断和焦点可见性。主题跟随系统时用 `set_theme`，应用有主题按钮时从按钮切换。截图用于检查最终效果。
4. 用 `get_console_logs` 查看运行错误。检查结束后关闭 MCP 的 stdin，让 CLI 正常退出并关闭它启动的预览进程。

需要单步检查已有进程时，可以用 CLI：

```powershell
dotnet tool run awaui debug sessions --probe --json
dotnet tool run awaui debug snapshot --project src/ModernRemote.Windows/ModernRemote.Windows.csproj --screenshot --json
dotnet tool run awaui debug inspect '.session-placeholder' --project src/ModernRemote.Windows/ModernRemote.Windows.csproj --json
```

## 环境边界

- 使用 Debug 及假连接数据，保留 Agent 诊断开关。当前验证项目依赖 Windows Desktop Runtime，已在 Windows 上验证无窗口运行。Linux 需要单独的跨平台 UI 预览入口。
- Headless 会话区使用占位内容。Windows 子窗口、ActiveX、PuTTYNG、远程输入和剪贴板须在交互式 Windows 下验证并记录。
- 标注截图所用的窗口大小、主题和数据状态。生成的截图和日志放在 `artifacts/`。
