# Codex Columns for Windows

Keep up to three Codex chats side by side. Follow a running task in one pane, ask a question in another and keep a third conversation open for reference. Drag the dividers to adjust the widths. Columns remembers where you left off.

[〔↓ Download the latest Windows release〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest) · [〔→ 简体中文〕](#简体中文)

![Illustration of a three-pane layout with fictional balcony garden chats](preview.png)

*The illustration uses fictional conversations. Version 4.3 adds dark controls and a Help button.*

## Start in one click

1. Use Windows 11 x64 with the Microsoft Store Codex desktop app, Windows PowerShell 5.1 and the .NET Framework x64 compiler. No administrator privileges or separate .NET SDK are required.
2. Download **codex-columns-v4.3.0.zip** from the release assets and extract the entire folder. Open **CodexColumns.exe**. The first launch builds the window manager locally.
3. Sign in if prompted and open the Codex chat view. The launcher starts Codex if needed, reuses open windows and brings an existing Columns frame forward. Keep Columns open while the remaining panes load.
4. Open the Codex sidebar and expand the groups you use to populate the menus. Pick a title above a pane or choose **＋ New chat**. The menu follows manual sidebar changes.

Click **? Help** or press **F1** with the Columns toolbar focused for a quick guide in English, Simplified Chinese or Traditional Chinese. Close the Columns frame to detach the windows. Quit Codex separately.

## Resume a session or save a workspace

- **Single / Split / Triple** changes the number of visible panes. Already attached windows stay open when hidden.
- **Automatic resume** remembers the visible pane count, divider positions and most recently confirmed titles, including a blank new chat. When the current pane would need to change, the automatic path checks whether the composer appears empty. If it detects text or cannot verify the composer, it leaves the pane in place. Check drafts before switching manually.
- **Save** stores a separate named workspace. Type a name first. Select it and click **Load** to restore its layout and verify each saved title. Blank slots in a named workspace are skipped. **Delete** removes that saved entry only.
- **After an account switch**, leave the frame open and finish signing in. If all panes disconnect, Columns looks for a chat window from the same installed app, then opens missing panes one at a time. Columns does not switch accounts. If you intentionally close a single pane, use **Open new window** to bring it back.

### If a chat does not reopen

Columns uses Windows UI Automation and window ownership. It matches accessible titles and looks for the chat toolbar. It does not use unique conversation IDs. A status of **2/3 titles confirmed** means one pane needs attention.

- **Not found** — check the account, expand the relevant sidebar group and click **Retry** on the affected pane. For renamed chats, select the new title and update any named workspace.
- **Duplicate title** — choose the chat manually in the native sidebar. Hidden or unloaded duplicates may be undetectable. Check the conversation before typing.
- **Disconnected** — wait for the chat view to load. Use **Open new window** if needed. If the desktop app has updated, close the frame and reopen Columns.

## Optional Matrix theme and source builds

The dark frame works on its own. For animated rain, install [〔↗ Codex Matrix〕](https://github.com/ZhongTianyang0915/codex-matrix) separately. With Codex closed, run `.\CodexColumns.exe --matrix` in PowerShell. A normal launch opens the official app. An already running Codex instance is reused without restarting it or changing its theme.

If you downloaded the automatic source archive, use **Start.cmd** or run **Build.cmd** to build the windowless launcher. Run this offline check from the extracted folder to verify the build, layouts, session handling, languages and launcher decisions without opening chats.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start.ps1 -Check
```

## Local data

The runtime and its data are in `%LOCALAPPDATA%\CodexColumnsPublic`. Chat titles can be read from the local files. Base64 encoding does not encrypt them. The cache and session are shared across Codex accounts using the same Windows profile. Columns does not store message bodies, drafts or credentials.

Close Columns before clearing files. Remove `names.txt` to reset the title cache, `last-session.txt` to forget automatic resume, or `workspaces.txt` to discard all named workspaces. To uninstall, close the frame and remove the extracted folder and runtime folder. This is an independent utility. Desktop app changes can affect window and sidebar detection.

---

## 简体中文

在 Windows 11 上并排使用最多三个 Codex 会话。你可以在一栏查看任务进展，在另一栏继续提问，拖动分隔线调整宽度。上图使用虚构会话演示布局。4.3 版增加了深色控件和帮助按钮。

[〔↓ 下载 Windows 最新发行版〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

### 一键启动

1. 需要 Windows 11 x64、微软商店版 Codex、Windows PowerShell 5.1 和 .NET Framework 64 位 C# 编译器。无需管理员权限或另装 .NET SDK。
2. 在发行版附件中下载 **codex-columns-v4.3.0.zip**，完整解压并双击 **CodexColumns.exe**。首次启动会在本机编译分栏程序。
3. 按提示登录并进入 Codex 聊天界面。启动器会按需打开 Codex、复用已有窗口或将现有分栏置于前台。请等待其余栏位加载。
4. 打开 Codex 侧栏，展开常用分组，让顶部菜单读取会话。选择会话标题或「＋ 新聊天」。从原生侧栏切换时，顶部标题也会更新。

点击工具栏的 **? 帮助** 或在工具栏获得焦点时按 **F1**，即可查看英文、简体中文和繁体中文指南。关闭 Columns 外框后，各 Codex 窗口独立显示。如需退出 Codex，请单独关闭它。

### 自动恢复与命名工作区

- **单栏、双栏、三栏** 控制显示的栏数。已接入的窗口隐藏后仍保持打开。
- **自动恢复** 记录上次可见的栏数、宽度比例、已确认的会话标题和空白新聊天。若需要自动切换会话，会先检查输入框。检测到草稿或无法确认输入框为空时，会保留当前栏。手动切换前请先检查草稿。
- **保存** 前先输入工作区名称。以后选中名称，点击**还原**，即可恢复布局并逐栏核对标题。没有保存标题的空白栏会跳过。**删除**只移除该命名记录。
- **切换账号后**，请保持外框打开并完成登录。所有栏断开后，Columns 会查找同一安装路径下的新聊天窗口，逐个补齐缺少的栏位。工具不会代你切换账号。若手动关闭了其中一栏，请点击**打开新窗口**。

### 会话未能恢复时

程序借助 Windows UI 自动化和窗口所有权管理分栏，按可识别的标题和会话工具栏进行核对，无法凭标题确认唯一会话 ID。显示 **2/3 标题已确认** 时，仍有一栏需要检查。

- **未找到**时，核对当前账号并展开相关侧栏分组，点击该栏的**重试**。会话改名后请重新选择并更新对应的命名工作区。
- **同名**时，请从原生侧栏选择。隐藏或未加载的同名项可能无法检测，输入前请核对会话。
- **窗口断开**时，请等待聊天界面加载，必要时点击**打开新窗口**。如果 Codex 刚更新，请关闭外框后再打开 Columns。

### 可选 Matrix 主题及源码运行

深色外框可独立使用。如需字符雨，请单独安装[〔↗ Codex Matrix〕](https://github.com/ZhongTianyang0915/codex-matrix)。Codex 完全退出后，在 PowerShell 中运行 `.\CodexColumns.exe --matrix`。常规入口默认打开官方应用。Codex 已运行时会直接复用，保留现有主题。

下载 GitHub 自动生成的源码包时，可使用 **Start.cmd**，也可用 **Build.cmd** 编译无终端启动器。上方的 PowerShell 离线检查命令可测试编译、布局、会话、语言及启动判断，不会打开聊天。

### 本机数据

运行文件保存在 `%LOCALAPPDATA%\CodexColumnsPublic`。会话标题可以从本机文件读取，Base64 编码不提供加密。同一 Windows 用户下的不同 Codex 账号共用缓存和最近会话记录。Columns 不保存消息正文、草稿或登录凭据。

清理前请关闭 Columns。删除 `names.txt` 可清空标题缓存，删除 `last-session.txt` 可清除自动恢复记录，删除 `workspaces.txt` 会清除全部命名工作区。卸载时关闭外框，再删除解压目录和运行目录。本工具为独立项目，桌面应用更新可能影响窗口或侧栏识别。
