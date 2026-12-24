# ModernRemote 项目约定

- 开工前阅读 [Windows 首版规格](specs/windows-v0.1.md)和[验证记录](validation/README.md)。涉及范围、架构或验收口径的变化时，同步修改规格。
- 使用 AwAUI 原生控件和渲染。用 `.awaui` 编写布局和组件，优先使用 AwAUI 构建期 Tailwind 工具类。工作区样式表用 `@apply` 复用按钮、输入框和表单行的样式，并维护主题变量和控件状态。C# 承担状态、事件及 Windows 会话适配。WinForms、ActiveX 和 Win32 窗口句柄限于 Windows 会话托管代码。页面和 ViewModel 以连接配置、会话标识、状态与能力为边界。
- 开发、调试或评审 AwAUI 界面时，使用 [AwAUI Headless MCP 技能](.agents/skills/awaui-headless-mcp/SKILL.md)。优先使用 `get_tree` 或无障碍树定位元素，操作后读取页面状态并截图。涉及布局时覆盖紧凑和宽窗口，涉及主题时通过实际应用入口切换。
- Headless 使用假连接和会话占位内容。涉及原生窗口、键盘焦点、剪贴板或跨显示器 DPI 的改动，在交互式 Windows 桌面使用可控端点复验。记录端点类型、验证步骤和观测结果。
- 迁移使用连接文件副本和脱敏测试数据。以显式结果报告导入失败、字段不兼容和凭据需要重新输入的情况。
- Debug 保留 AwAUI 的 Agent 诊断能力。Release 优先使用普通 .NET 发布并检查依赖和体积。原生会话通过验收后再决定是否引入裁剪或 NativeAOT。
- 提交可复现的源码和文档。生成的截图、日志和发布目录放在 `artifacts/`。
