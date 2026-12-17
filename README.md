# Codex Columns for Windows

Watch one Codex task run while you reply to another. On Windows 11, Columns brings up to three interactive chats into one adjustable layout. Pick a conversation in each pane, drag the dividers, or switch to one pane without closing the others. The launcher remembers your last pane count.

**[Download the latest ZIP](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)** · [简体中文](#简体中文)

<img width="1898" height="1025" alt="Three Codex conversations side by side in resizable panes" src="https://github.com/user-attachments/assets/c6e74f38-7d9c-4a95-a4cb-78957fb10764" />

## Workspaces in 4.1

Choose English, 简体中文 or 繁體中文 in the top bar. Resize the panes, type a name and click **Save**. Choose a name and click **Load** or **Delete**. The local `workspaces.txt` holds the pane count, proportions and visible chat titles as reversible text. Anyone who can read the file can recover those titles. New chats have no saved title. Loading skips blank slots and unavailable panes. Expand the matching sidebar groups first and verify titles, especially after switching accounts. Language matching depends on the desktop app’s accessibility labels.

- Pane menus follow the active conversation when you switch through the native sidebar. Longer menus use the available screen height.
- Switching looks for offscreen chats by scrolling the sidebar. If multiple matching titles are visible, choose the chat manually.
- Columns tries to reattach recreated windows. If a pane stays empty, click **Open new window** while another pane is visible. After switching accounts, verify the selected conversations before typing.

## Quick start

1. On Windows 11 x64, open the Microsoft Store desktop app in Codex mode. Expand the sidebar groups you want to use.
2. Extract the entire ZIP. Double-click **Start.cmd**. No administrator privileges or separate .NET SDK are required. Windows PowerShell and the .NET Framework C# compiler must be available.
3. Allow about 20–40 seconds for three windows to open. Choose a conversation from each top menu or use the native sidebar. Use the sidebar for duplicate titles. Check the conversation before typing.
4. Use **Single**, **Split**, or **Triple**. Hidden panes stay open. Close the Columns frame to detach the windows. Quit the desktop app separately.

## How it works and limits

This independent utility uses Windows UI Automation and Win32 owned windows. Each pane keeps its own keyboard focus. The windows follow a shared frame and may behave differently from native tabs when moving across displays. Three windows are created even in single-pane mode. The launcher reuses the last set when possible. The launcher reuses existing windows before opening more.

If menus stop tracking chats, expand the relevant sidebar groups. To clear cached titles, close Columns and remove `names.txt` from its local folder. If all panes are empty, restart Columns with the desktop app open. The optional **[Matrix theme](https://github.com/ZhongTianyang0915/codex-matrix)** is separate.

The launcher compiles locally in %LOCALAPPDATA%\CodexColumnsPublic. Chat titles, window IDs, layout and error logs stay there. The utility does not read credentials, submit prompts or upload these files. To remove it, close Columns and delete that folder and the extracted ZIP contents. For an offline build and layout check, run **powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1 -Check** from the extracted folder. This does not open chats.

## 简体中文
一个任务还在跑，另一个对话已经需要回复？在 Windows 11 上把最多三个 Codex 对话并排放进同一个窗口，每栏都能独立选择对话、输入和回复。拖动分隔线调整宽度，切回单栏时其他对话仍保持打开。下次启动会记住上次的栏数。

**[下载最新 ZIP](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)**

### 4.1 工作区

在顶栏选择 English、简体中文或繁體中文，调整栏宽，输入工作区名称后点击**保存**。选中名称后可**还原**或**删除**。`workspaces.txt` 以可逆编码在本地保存栏数、比例和可见的会话标题。能读取此文件的人可以还原标题。新对话、空白栏和不可用窗口不会自动切换。请先展开相关分组，切换账号后注意核对标题。识别效果取决于桌面应用提供的辅助功能标签。

- 在原生侧边栏切换对话时，各栏菜单会跟随更新。较长的下拉菜单会利用可用屏幕高度。
- 切换对话时会滚动侧边栏查找屏幕外的项目。检测到多个同名匹配项时，请手动选择。
- 窗口重建后，工具会尝试重新连接。如果某栏仍为空，请在另一栏可见时点击 **Open new window**。切换账号后，请先核对对话再输入。

### 快速开始

1. 在 Windows 11 x64 上打开微软商店版桌面应用，进入 Codex 模式。请展开侧边栏中需要的分组。
2. 完整解压后双击 **Start.cmd**。无需管理员权限或单独安装 .NET SDK。需要系统自带的 Windows PowerShell 和 .NET Framework C# 编译器。
3. 等待约 20～40 秒。通过各栏顶部的下拉菜单或原生侧边栏选择对话。重名时请使用侧边栏，输入前请核对。
4. 用 **Single、Split、Triple** 切换单栏、双栏和三栏。隐藏的栏仍在运行。关闭工作区后，各窗口会恢复独立显示。桌面应用需另行退出。

### 工作原理与限制

这是独立开发的工具，使用 Windows UI 自动化和 Win32 窗口所有权机制，让各栏保留独立键盘焦点。多个窗口跟随同一个框架移动，跨屏拖动等行为可能与原生标签页有所不同。即使单栏模式也会创建三个窗口，重启时会尽量复用。优先复用现有窗口，缺少时才新建。

菜单未更新时，请展开相关侧边栏分组。如需清除缓存的标题，请关闭 Columns 并删除本地运行目录中的 `names.txt`。如果所有栏都为空，请保持桌面应用打开并重启 Columns。**[Matrix 主题](https://github.com/ZhongTianyang0915/codex-matrix)** 单独提供。

程序在本机 %LOCALAPPDATA%\CodexColumnsPublic 中编译。对话标题、窗口编号、布局和错误日志仅保存在本地。工具不会读取登录凭据、发送指令或上传这些文件。卸载时关闭工作区，删除该目录及解压文件即可。在解压目录运行 **powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1 -Check** 可离线检查编译和布局，不会打开对话。
