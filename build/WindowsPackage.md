# ModernRemote Windows x64 验证包

将整个 ZIP 解压到同一个目录，在 Windows 11 x64 上运行 `ModernRemote.exe`。程序包含运行所需的 .NET NativeAOT 代码。RDP 使用 Windows 自带的远程桌面控件。SSH 使用同目录下的 `PuTTYNG.exe` 和随包提供的 Visual C++ 运行库。如果已在设置中指定 PuTTYNG 路径，应用会优先使用该设置。

连接保存在当前用户的 `%LOCALAPPDATA%\ModernRemote`。应用通过 Windows 凭据管理器保存密码，后续查看和复制由 Windows Hello 验证。导入 mRemoteNG 配置时，请使用原文件的副本或者在 mRemoteNG 中正常导出的 CSV。

点击连接或目录右侧的「…」，或右键单击该行，可以编辑、创建副本和删除。双击连接或按 `Enter` 可打开会话。

`build-info.json` 记录构建来源与依赖版本。`ThirdParty` 包含 .NET、C#/WinRT、AwAUI、Unicode 和 PuTTY 的许可及通知。 [Visual C++ 再分发条款](https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution) · [Windows SDK 许可](https://learn.microsoft.com/legal/windows-sdk/license) · [C#/WinRT](https://github.com/microsoft/CsWinRT/tree/8649ee3eeb2445ca2a36d80d878ef60b96a6c65d) · [AwAUI](https://github.com/AwAUI/AwAUI/tree/v0.3.16) · [PuTTYNG](https://github.com/mRemoteNG/PuTTYNG/releases/tag/v0.85.0.1x64) · [PuTTY 0.85](https://www.chiark.greenend.org.uk/~sgtatham/putty/releases/0.85.html)
