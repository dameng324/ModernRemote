# ModernRemote

ModernRemote 是面向 Windows 的轻量远程连接管理器方案。它以 mRemoteNG 的连接管理和多协议工作流为基础，计划用 AwAUI 原生控件重新设计连接树、快速连接、标签页和属性编辑。RDP 使用 Windows 自带的 ActiveX，SSH 使用 PuTTYNG。应用界面使用 AwAUI 的原生渲染器。

当前仓库包含首版规格和独立验证程序。验证程序能在同一 AwAUI 窗口内托管 RDP 与 SSH 会话，也能用 Headless MCP 验证标签操作。正式应用、现有连接文件迁移及安装包仍待实现。

## 从这里开始

- [Windows 首版规格](specs/windows-v0.1.md)说明功能范围、架构和发布验收。
- [验证记录和复现步骤](validation/README.md)说明已实测的行为和所需环境。
- [AGENTS.md](AGENTS.md)说明 Agent 开发和验收界面的工作流。

在 Windows 上使用 .NET 10 SDK 编译验证程序：

```powershell
dotnet build validation/NativeHostProbe/NativeHostProbe.csproj
```

用仓库锁定的 AwAUI CLI 启动 Headless MCP。命令使用 stdio，需由 MCP 客户端启动或通过脚本发送 JSON-RPC：

```powershell
dotnet tool restore
dotnet tool run awaui debug mcp --project validation/NativeHostProbe/NativeHostProbe.csproj --headless --no-watch
```

[mRemoteNG](https://github.com/mRemoteNG/mRemoteNG) 提供已有的连接管理实现，[AwAUI](https://github.com/AwAUI/AwAUI) 提供界面框架，[PuTTYNG](https://github.com/mRemoteNG/PuTTYNG) 提供可嵌入的终端。
