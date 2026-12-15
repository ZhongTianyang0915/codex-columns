# Codex Columns for Windows

Keep up to three Codex conversations in view. Pick a chat in each pane, drag the dividers, or switch to a single pane to focus. The layout remembers your last pane count.

**[Download the latest ZIP](https://github.com/OzakiKoyo/codex-columns/releases/latest)** · [简体中文](#简体中文)

## Quick start

1. On Windows 11 x64, open the Microsoft Store desktop app in Codex mode. Use the English interface and expand the sidebar groups you want to use.
2. Extract the entire ZIP. Double-click **Start.cmd**. No administrator privileges or separate .NET SDK are required. Windows PowerShell and the .NET Framework C# compiler must be available.
3. Allow about 20–40 seconds for three windows to open. Choose a conversation from each top menu or use the native sidebar. Identical titles can select the first match. Check the conversation before typing.
4. Use **Single**, **Split**, or **Triple**. Hidden panes stay open. Close the Columns frame to detach the windows. Quit the desktop app separately.

## How it works and limits

This independent utility uses Windows UI Automation and Win32 owned windows. Each pane keeps its own keyboard focus. The windows follow a shared frame and may behave differently from native tabs when moving across displays. Three windows are created even in single-pane mode. The launcher reuses the last set when possible. The original app window stays separate.

The V3 layout was developed against the Windows Store app 26.1212.2500.0. Other builds or languages may change menu labels. If switching fails, use the native sidebar. To refresh the list, detach and close the three auxiliary windows, then launch again. The optional **[Matrix theme](https://github.com/OzakiKoyo/codex-matrix)** is separate.

The launcher compiles locally in %LOCALAPPDATA%\CodexColumnsPublic. Chat titles, window IDs, layout and error logs stay there. The utility does not read credentials, submit prompts or upload these files. To remove it, close Columns and delete that folder and the extracted ZIP contents. For an offline build and layout check, run **powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1 -Check** from the extracted folder. This does not open chats.

## 简体中文
<img width="1898" height="1025" alt="preview" src="https://github.com/user-attachments/assets/c6e74f38-7d9c-4a95-a4cb-78957fb10764" />


在同一个工作区中并排查看最多三个 Codex 对话。每栏可独立切换对话，拖动分隔线即可调整宽度。程序会记住上次显示的栏数。

**[下载最新 ZIP](https://github.com/OzakiKoyo/codex-columns/releases/latest)**

### 快速开始

1. 在 Windows 11 x64 上打开微软商店版桌面应用，进入 Codex 模式。请使用英文界面，并展开侧边栏中需要的分组。
2. 完整解压后双击 **Start.cmd**。无需管理员权限或单独安装 .NET SDK。需要系统自带的 Windows PowerShell 和 .NET Framework C# 编译器。
3. 等待约 20～40 秒。通过各栏顶部的下拉菜单或原生侧边栏选择对话。重名时可能选中第一个匹配项，输入前请核对。
4. 用 **Single、Split、Triple** 切换单栏、双栏和三栏。隐藏的栏仍在运行。关闭工作区后，各窗口会恢复独立显示。桌面应用需另行退出。

### 工作原理与限制

这是独立开发的工具，使用 Windows UI 自动化和 Win32 窗口所有权机制，让各栏保留独立键盘焦点。多个窗口跟随同一个框架移动，跨屏拖动等行为可能与原生标签页有所不同。即使单栏模式也会创建三个窗口，重启时会尽量复用。原来的主窗口仍独立保留。

V3 布局基于微软商店版 26.1212.2500.0 开发。其他版本或语言可能改变菜单名称。若切换失败，请使用原生侧边栏。需要刷新列表时，退出工作区并关闭三个辅助窗口，然后重新启动。**[Matrix 主题](https://github.com/OzakiKoyo/codex-matrix)** 单独提供。

程序在本机 %LOCALAPPDATA%\CodexColumnsPublic 中编译。对话标题、窗口编号、布局和错误日志仅保存在本地。工具不会读取登录凭据、发送指令或上传这些文件。卸载时关闭工作区，删除该目录及解压文件即可。在解压目录运行 **powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1 -Check** 可离线检查编译和布局，不会打开对话。
