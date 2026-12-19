# Codex Columns for Windows

Keep up to three Codex chats side by side. Follow a running task in one pane, ask a question in another and keep a third conversation open for reference. Drag the dividers to adjust the widths. Columns remembers where you left off.

[〔↓ Download the latest Windows release〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest) · [〔→ 简体中文〕](#简体中文)

![Illustration of a three-pane layout with fictional balcony garden chats](preview.png)

*The illustration uses fictional chats. The status strip below shows the controls added in v4.4.*

## Check three tasks at a glance

![Fictional tasks showing Running, Needs input and Approval](task-status.png)

Click a status to focus its pane. For a hidden pane, Columns expands the layout first. On narrow windows the strip moves below the toolbar.

| Status | What it means |
| --- | --- |
| **Running** | Codex shows a stop control. You can work in another pane. |
| **Needs input** or **Approval** | Open the pane to review the question or request. Columns never answers or approves on your behalf. |
| **Ready** or **Ready ↑** | The composer appears available. The arrow briefly highlights a return from Running. Check the chat for the outcome. |
| **Last …** or **Unknown** | A hidden pane shows its last observed state. If controls cannot be identified, check the pane directly. |

Columns infers status from the desktop controls. Their labels can vary by app version and language. The input and approval states were tested with simulated controls.

## Start in one click

1. Use Windows 11 x64 with the Microsoft Store Codex desktop app, Windows PowerShell 5.1 and the .NET Framework x64 compiler. No administrator privileges or separate .NET SDK are required.
2. Download **codex-columns-v4.4.0.zip** from the release assets and extract the entire folder. Open **CodexColumns.exe**. The first launch builds the window manager locally. To upgrade, close the previous Columns frame first. You can keep Codex open.
3. Sign in if prompted and open the Codex chat view. The launcher starts Codex if needed, reuses open windows and brings an existing Columns frame forward. Keep Columns open while the remaining panes load.
4. Expand the groups you use in the native Codex sidebar. Pick a title above a pane or choose **＋ New chat**. Choose **Refresh from sidebar** at the bottom of the menu after renaming or removing a chat.

Click **? Help** or press **F1** with the Columns toolbar focused for a quick guide in English, Simplified Chinese or Traditional Chinese. Close the Columns frame to detach the windows. Quit Codex separately.

## Resume a session or save a workspace

- **Single / Split / Triple** changes the number of visible panes. Already attached windows stay open when hidden.
- **Automatic resume** remembers the visible pane count, divider positions and last confirmed titles, including a blank new chat. Each ready pane can resume while another window is still loading. Automatic restore, **Load** and restore retries check for text and recognizable attachment controls. Save important drafts before switching manually.
- **Save** stores a separate named workspace. Type a name first. Select it and click **Load** to restore its layout and verify each saved title. Blank slots in a named workspace are skipped. **Delete** removes that saved entry only.
- **After an account switch or Store update**, keep the frame open and finish signing in. Columns checks for a matching app window and opens missing panes one at a time. Columns does not switch accounts. If you close a single pane, use **Open new window** to bring it back.

### If a chat does not reopen

Columns uses Windows UI Automation to match titles and check the chat toolbar. It does not identify chats by unique ID. **Already open · title only** means the displayed title matches but the sidebar did not confirm a unique match. Check the conversation before typing, especially after switching accounts.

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

The sidebar menu uses the latest observed list and currently open titles. It clears cached suggestions on a detected sign-out or full disconnection and ignores the old `names.txt` file. Refresh the list if an entry looks stale.

The runtime and its data are in `%LOCALAPPDATA%\CodexColumnsPublic`. Session and workspace files still share one Windows profile across Codex accounts. Base64-encoded titles are readable. Columns does not save chat messages, draft content or credentials.

Close Columns before clearing files. You can remove a leftover `names.txt` from older releases. Remove `last-session.txt` to forget automatic resume, or `workspaces.txt` to discard all named workspaces. To uninstall, close the frame and remove the extracted folder and runtime folder. This is an independent utility. Desktop app changes can affect window and sidebar detection.

---

## 简体中文

在 Windows 11 上并排使用最多三个 Codex 会话。拖动分隔线调整宽度，从顶部状态栏查看各项任务的进度。上方预览使用虚构的会话和任务。

[〔↓ 下载 Windows 最新发行版〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

### 任务状态栏

点击状态可定位到对应栏位。若该栏已隐藏，程序会展开布局。窗口较窄时，状态栏自动移到工具栏下方。

| 状态 | 如何使用 |
| --- | --- |
| **运行中** | Codex 显示停止按钮，此时可以继续使用其他栏。 |
| **待输入**或**待授权** | 打开该栏查看问题或授权请求。Columns 不会替你回答或批准。 |
| **就绪**或**已就绪 ↑** | 输入区看起来已可用。从运行中恢复就绪时会短暂显示箭头，请在会话中核对结果。 |
| **上次…**或**未知** | 隐藏栏显示上次观察到的状态。控件无法明确识别时，请打开该栏查看。 |

状态根据桌面应用提供的界面控件推断，可能受版本和语言影响。待输入和待授权状态已通过模拟控件测试。

### 一键启动

1. 需要 Windows 11 x64、微软商店版 Codex、Windows PowerShell 5.1 和 .NET Framework 64 位 C# 编译器。无需管理员权限或另装 .NET SDK。
2. 在发行版附件中下载 **codex-columns-v4.4.0.zip**，完整解压并双击 **CodexColumns.exe**。首次启动会在本机编译分栏程序。 升级前先关闭旧版 Columns 外框，可保留 Codex 窗口。
3. 按提示登录并进入 Codex 聊天界面。启动器会按需打开 Codex、复用已有窗口或将现有分栏置于前台。请等待其余栏位加载。
4. 在 Codex 侧栏展开常用分组。点击每栏顶部的菜单选择标题或「＋ 新聊天」。会话改名或删除后，可点击菜单底部的「从侧栏刷新」。

点击工具栏的 **? 帮助** 或在工具栏获得焦点时按 **F1**，即可查看英文、简体中文和繁体中文指南。关闭 Columns 外框后，各 Codex 窗口独立显示。如需退出 Codex，请单独关闭它。

### 自动恢复与命名工作区

- **单栏、双栏、三栏** 控制显示的栏数。已接入的窗口隐藏后仍保持打开。
- **自动恢复** 记录上次可见的栏数、宽度比例、已确认的会话标题和空白新聊天。每栏就绪后即可独立恢复，无需等待其他窗口。自动恢复、还原工作区和恢复重试会检查输入框与可识别的附件标记。手动切换前请先保存重要草稿。
- **保存** 前先输入工作区名称。以后选中名称，点击**还原**，即可恢复布局并逐栏核对标题。没有保存标题的空白栏会跳过。**删除**只移除该命名记录。
- **切换账号或商店更新后**，请保持外框打开并完成登录。Columns 会查找匹配的应用窗口，逐个补齐缺少的栏位。工具不会代你切换账号。若手动关闭了单独一栏，可点击「打开新窗口」补开。

### 会话未能恢复时

程序通过 Windows UI 自动化核对标题和会话工具栏，无法按唯一会话 ID 识别聊天。「已打开，仅标题匹配」表示当前标题一致，但未能从侧栏确认唯一匹配。切换账号后，请在输入前核对实际会话。

- **未找到**时，核对当前账号并展开相关侧栏分组，点击该栏的**重试**。会话改名后请重新选择并更新对应的命名工作区。
- **同名**时，请从原生侧栏选择。隐藏或未加载的同名项可能无法检测，输入前请核对会话。
- **窗口断开**时，请等待聊天界面加载，必要时点击**打开新窗口**。如果 Codex 刚更新，请关闭外框后再打开 Columns。

### 可选 Matrix 主题及源码运行

深色外框可独立使用。如需字符雨，请单独安装[〔↗ Codex Matrix〕](https://github.com/ZhongTianyang0915/codex-matrix)。Codex 完全退出后，在 PowerShell 中运行 `.\CodexColumns.exe --matrix`。常规入口默认打开官方应用。Codex 已运行时会直接复用，保留现有主题。

下载 GitHub 自动生成的源码包时，可使用 **Start.cmd**，也可用 **Build.cmd** 编译无终端启动器。上方的 PowerShell 离线检查命令可测试编译、布局、会话、语言及启动判断，不会打开聊天。

### 本机数据

下拉菜单根据最近读取的侧栏列表和当前会话标题生成。检测到退出登录或窗口全部断开时会清除菜单缓存，并忽略旧版 `names.txt`。若条目过期，请使用「从侧栏刷新」。

运行文件保存在 `%LOCALAPPDATA%\CodexColumnsPublic`。同一 Windows 用户下的不同 Codex 账号仍共用最近会话和命名工作区。Base64 编码的标题可被读取。Columns 不保存消息正文、草稿内容或登录凭据。

清理前请关闭 Columns。旧版遗留的 `names.txt` 可自行移除。删除 `last-session.txt` 可清除自动恢复记录，删除 `workspaces.txt` 会清除全部命名工作区。卸载时关闭外框，再删除解压目录和运行目录。本工具为独立项目，桌面应用更新可能影响窗口或侧栏识别。
