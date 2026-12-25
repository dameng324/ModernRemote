# ModernRemote Windows x64 验证包

将整个 ZIP 解压到同一个目录，在 Windows 11 x64 上运行 `ModernRemote.exe`。程序包含运行所需的 .NET NativeAOT 代码。RDP 使用 Windows 自带的远程桌面控件。SSH 使用同目录下的 `PuTTYNG.exe` 和随包提供的 Visual C++ 运行库。如果已在设置中指定 PuTTYNG 路径，应用会优先使用该设置。

连接保存在当前用户的 `%LOCALAPPDATA%\ModernRemote`。应用通过 Windows 凭据管理器保存密码，后续查看和复制由 Windows Hello 验证。导入 mRemoteNG 配置时，请使用原文件的副本或者在 mRemoteNG 中正常导出的 CSV。

从搜索框右侧的「＋」菜单新建 RDP、SSH 连接、目录或临时连接。拖动已保存的连接或目录可以更换父目录。连接行的「…」可编辑、复制和删除，标签的「…」可重连、全屏和关闭。双击已打开的保存项会切回原标签。

旧版连接的继承值会在升级时保存到各条连接。导出时可选择「包含明文密码」，通过一次 Windows Hello 后将密码写入独立 JSON 备份。

Inno Setup 安装版可在「设置 → 软件更新」检查公开 GitHub Releases。默认在启动时自动检查，下载后校验安装包大小和 SHA‑256，安装前会提示关闭当前会话。

`build-info.json` 记录构建来源与依赖版本。`ThirdParty` 包含 .NET、C#/WinRT、AwAUI、Lucide、Unicode 和 PuTTY 的许可及通知。 [Visual C++ 再分发条款](https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution) · [Windows SDK 许可](https://learn.microsoft.com/legal/windows-sdk/license) · [C#/WinRT](https://github.com/microsoft/CsWinRT/tree/8649ee3eeb2445ca2a36d80d878ef60b96a6c65d) · [AwAUI](https://github.com/AwAUI/AwAUI/tree/v0.3.16) · [PuTTYNG](https://github.com/mRemoteNG/PuTTYNG/releases/tag/v0.85.0.1x64) · [PuTTY 0.85](https://www.chiark.greenend.org.uk/~sgtatham/putty/releases/0.85.html)
