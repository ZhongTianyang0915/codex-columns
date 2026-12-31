# Codex Columns for Windows

[〔→ English〕](#english) · [〔→ 简体中文〕](#简体中文)

## English

Keep up to three Codex chats side by side in each window. Follow a running task in one pane, ask a question in another and keep a third conversation open for reference. Drag the dividers to adjust the widths. Columns remembers where you left off.

[〔↓ Download the latest Windows release〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

![Illustration of a three-pane layout with fictional balcony garden chats](preview.png)

*The illustration uses fictional conversations. The two examples below show the updated controls with simulated data.*

## Keep your place when you close a preview

Open a PDF, a file or a link in one pane while two other chats keep running. **Scroll protection** tries to keep the latest reply in view when you return. If you were reading an earlier reply, it tracks the visible paragraph or turn instead. Each window keeps its own position. Scroll with the wheel, touch the conversation or use a navigation key to take over immediately.

On narrow panes, the composer and conversation can return at different times. The guard waits for their matching IDs and tries to recover the same paragraph when a long reply is rebuilt. Scroll manually to cancel recovery. If a desktop update relaunches Codex without protection, save your drafts, quit Codex completely and use **Protect.cmd** or **Matrix** again.

1. Install [〔↗ Node.js 24 or later〕](https://nodejs.org/) on Windows and extract the latest Columns ZIP. Save work and quit Codex, including its tray icon.
2. Double-click **Protect.cmd** or run `.\CodexColumns.exe --protect`. This works without Matrix and keeps your current colors. For rain and protection together, install [〔↗ Codex Matrix v1.5.1 or later〕](https://github.com/ZhongTianyang0915/codex-matrix/releases/latest) and use `--matrix` instead.
3. To stop protection, quit Codex completely and reopen with **CodexColumns.exe** without arguments. The regular launcher keeps its original behavior.

**Use protected mode only on a trusted PC.** It starts the Store app with a random loopback debugging port. Other local programs could access that session until Codex exits. The guard checks the listener owner and keeps positions in memory. It does not save message text. It relies on desktop UI markers and may miss a position when the conversation is replaced or older messages are unloaded. This is an unofficial workaround for [〔↗ preview jumps〕](https://github.com/openai/codex/issues/70302).

## Remaining account quota

![Example of a 5-hour window with 16 percent remaining and a weekly window with 72 percent remaining](quota-preview.png)

The right side of the title bar shows the percentage **remaining** for each reported Codex limit. All panes share this reading. Hover for usage, local reset times and countdowns. Narrow windows show a shorter label. When no limit is available, a dash replaces the percentage. A weekly-only account shows one window.

| Remaining | 50% or more | 20% to below 50% | 5% to below 20% | Below 5% |
| --- | --- | --- | --- | --- |
| Color | Green | Yellow | Orange | Red |

With the toolbar focused, press **Ctrl+Shift+Q** to hide the display and stop quota checks. Press again to turn them back on. The preference is stored locally as `quota.off` when disabled.

Columns starts the Store app’s bundled Codex helper briefly every 60 seconds. It uses the [〔↗ Codex App Server〕](https://learn.chatgpt.com/docs/app-server) via standard input and output to read `account/rateLimits/read`. A failed read gets one early retry. The feature needs a supported Store installation, a signed-in account and network access. It does not spend reset credits or save quota responses to disk.

On a detected sign-out, desktop process change or sign-in file change, Columns clears the previous reading and rejects late responses. File-backed logins use directory change notifications for `auth.json` in the Codex home, without opening that file. Some sign-in changes may only appear on the next refresh. The reading reflects the account available to the bundled helper.

## Check three tasks at a glance

![Compact task controls showing Running, Needs input and Approval](task-status.png)

The three numbered buttons stay together on the left. Hover for a chat title or click to focus that pane. For a hidden pane, Columns expands the layout first. The other controls move to the next row when space is tight.

| Status | What it means |
| --- | --- |
| **Running** | Codex shows a stop control. You can work in another pane. |
| **Needs input** or **Approval** | Open the pane to review the question or request. Columns never answers or approves on your behalf. |
| **Ready** or **Ready ↑** | The composer appears available. The arrow briefly highlights a return from Running. Check the chat for the outcome. |
| **Last …** or **Unknown** | A hidden pane shows its last observed state. If controls cannot be identified, check the pane directly. |

Columns infers status from the desktop controls. Their labels can vary by app version and language. The input and approval states were tested with simulated controls.

## Start in one click

1. Use Windows 11 x64 with the Microsoft Store Codex desktop app, Windows PowerShell 5.1 and the .NET Framework x64 compiler. No administrator privileges or separate .NET SDK are required.
2. Download **codex-columns-v5.0.1.zip** from the release assets and extract the entire folder. Open **CodexColumns.exe**. The first launch builds the window manager locally. To upgrade, close the previous Columns frame first. You can keep Codex open.
3. Sign in if prompted and open the Codex chat view. The launcher starts Codex if needed, reuses open windows and brings an existing Columns frame forward. Keep Columns open while the remaining panes load.
4. Expand the groups you use in the native Codex sidebar. Pick a title above a pane or choose **＋ New chat**. Choose **Refresh from sidebar** at the bottom of the menu after renaming or removing a chat.

Use the language selector at the top of Columns to choose **English**, **简体中文** or **繁體中文** (Traditional Chinese for Taiwan). Click **? Help** or press **F1** with the Columns toolbar focused for a quick guide in the selected language. Close the Columns frame to detach the windows. Quit Codex separately.

## Open a second set of panes

Click **+ Window**, then choose **Triple** in each window for six conversations. Columns opens one window at startup. Additional windows use an unused monitor when available, or the current monitor. Drag a window to another display or press **Alt+Tab** to switch. Each window has its own number, pane count, divider positions and recent conversations. Its files include `last-session-2.txt`, `layout-2.txt` and `monitor-2.txt` for window 2. Reopening a window reuses the first free number and its saved setup, including the last monitor if still connected. Up to eight Columns windows can be open.

Closing one frame releases its Codex windows without closing chats. Other frames stay open. Named workspaces remain shared. Each additional pane uses a separate Codex desktop window, so memory use increases. Let the panes finish connecting before switching accounts.

## Chat menus and taskbar buttons

The menu follows the order of the expanded groups in your Codex sidebar. The left column shows the category and the right column shows each chat title. The closed selector shows only the title. Categories do not add selectable rows or change keyboard navigation. Open chats outside the visible groups appear under **Open panes**. If Codex provides no category labels, the list stays flat. Duplicate titles still require the native sidebar.

After startup, sign-in or a window reconnect, Columns waits for the chat view and reads titles from expanded sidebar groups. All panes share the result. If needed, one pane briefly opens its sidebar and closes it again. Loading retries are limited. If a title is still missing, expand its group and choose **Refresh from sidebar**. A refresh does not select a chat.

Each Columns window groups its own panes under its taskbar button. If Codex gives a pane its own button again, Columns removes the duplicate while it owns that pane. Standalone windows and the notification area icon are unaffected.

## Where notification clicks open

Columns checks for an existing conversation before navigating. When a pane is loading, it waits briefly for its identity. A repeated notification during a pending navigation will not open another copy. If the destination cannot be verified, the intercepted navigation is dropped. Open the conversation from the sidebar if needed.

Start Codex through **Protect.cmd** or **Matrix** for notification routing. An open conversation stays in its original window and pane, even if that pane is collapsed. Otherwise, Columns checks the window that received the notification for a visible empty pane, then checks other windows. When no pane is empty, it checks the rightmost visible pane in the receiving window. Drafts and attachments are protected. If there is no safe destination, open the conversation from the sidebar.

This integration uses the existing verified loopback session and a local Node.js helper. It handles only the desktop app's local thread notification navigation. The renderer checks draft presence locally. The helper uses thread IDs in memory and does not save notification bodies or message content. Sidebar and menu selection stay manual. A regular unprotected launch, unsupported links or an unrecognized window keep the desktop app's normal behavior. Tests use simulated notification events.

## When the display changes

Columns waits 450 ms after the last display or scaling notification before adjusting pane positions. It checks for native frames that return on attached windows and asks Windows to suppress extra borders, shadows and rounded corners where supported. Closing the frame releases these per-window changes. No display settings are changed. These precautions cannot clear an outline already stuck on the desktop. Their effect on recurring outlines during real display switches is still being evaluated.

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

If you downloaded the automatic source archive, use **Start.cmd** or run **Build.cmd** to build the windowless launcher. Run this offline check from the extracted folder to verify the build, layouts, session handling, languages, grouped chat lists, automatic refresh, taskbar behavior and launcher decisions without opening chats.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start.ps1 -Check
```

## Local data

The sidebar menu uses the latest observed list and currently open titles. It clears cached suggestions on a detected sign-out or full disconnection and ignores the old `names.txt` file. The chat list still responds to sign-in file change notifications when quota checks are off. A notification can also occur when the same account refreshes its sign-in.

The runtime and its data are in `%LOCALAPPDATA%\CodexColumnsPublic`. Session and workspace files still share one Windows profile across Codex accounts. Base64-encoded titles are readable. Columns does not save chat messages, draft content or credentials.

Close Columns before clearing files. You can remove a leftover `names.txt` from older releases. Remove `last-session.txt` and numbered `last-session-*.txt` files to forget automatic resume, or `workspaces.txt` to discard all named workspaces. To uninstall, close the frame and remove the extracted folder and runtime folder. This is an independent utility. Desktop app changes can affect window and sidebar detection.

---

## 简体中文

每个窗口最多并排显示三个 Codex 会话。可以在一栏跟踪正在运行的任务，在另一栏提问，第三栏保留会话供参考。拖动分隔线调整宽度，Columns 会记住上次的布局和会话。

[〔↓ 下载 Windows 最新发行版〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

上方分栏示意图使用虚构会话，额度与任务状态预览使用模拟数据。

### 关闭预览后，继续读到刚才的位置

在一栏查看 PDF、文件或网页时，另外两栏可以继续工作。**滚动位置保护**会尝试在关闭预览后保留最新回复。如果你正在翻阅旧消息，它会尽量回到刚才的段落或对话轮次。每个窗口独立记录位置。滚动鼠标滚轮、触摸对话或按翻页键即可接管。

在窄栏中，输入框和对话内容可能分批载入。保护程序会等待会话和消息标识匹配，并在长回复重新排版时尝试找回原段落。手动滚动可立即取消恢复。 如果桌面端更新后重新启动时未加载保护，请保存草稿，完全退出 Codex，再通过 **Protect.cmd** 或 **Matrix** 启动。

1. 在 Windows 安装 [〔↗ Node.js 24 或更高版本〕](https://nodejs.org/)，完整解压新版 Columns。保存工作，从系统托盘完全退出 Codex。
2. 双击 **Protect.cmd** 或运行 `.\CodexColumns.exe --protect`。无需安装 Matrix，保留当前配色。若想同时使用字符雨和滚动保护，请安装 [〔↗ Codex Matrix v1.5.1 或更高版本〕](https://github.com/ZhongTianyang0915/codex-matrix/releases/latest)，改用 `--matrix` 启动。
3. 如需停用，请完全退出 Codex，再直接双击 **CodexColumns.exe**。常规启动方式保持不变。

**请仅在可信的个人电脑上使用保护模式。** 此模式通过随机本机回环调试端口启动商店版应用。完全退出 Codex 前，本机其他程序可能通过该端口访问当前会话。工具会核对端口所属进程，阅读位置仅保留在内存中，不保存消息正文。此功能依赖桌面版界面标记，会话被替换或旧消息尚未加载时可能无法准确恢复。这是针对[〔↗ 预览跳转问题〕](https://github.com/openai/codex/issues/70302)的非官方解决方案。

### 账号剩余额度

标题栏右侧显示 Codex 返回的各周期**剩余百分比**，三栏共用一份读数。悬停可查看已用比例、本地重置时间和倒计时。窗口较窄时会精简文字。如果只返回周额度，就只显示一项。横线表示暂时没有数据。

| 剩余额度 | 颜色 |
| --- | --- |
| ≥ 50% | 绿色 |
| ≥ 20% 且 < 50% | 黄色 |
| ≥ 5% 且 < 20% | 橙色 |
| < 5% | 红色 |

焦点在工具栏时按 **Ctrl+Shift+Q** 可隐藏额度并停止查询，再按一次恢复。关闭时会在本机运行目录保留 `quota.off` 标记。

默认每 60 秒短暂启动一次商店版 Codex 自带的辅助程序，通过[〔↗ Codex App Server〕](https://learn.chatgpt.com/docs/app-server) 的标准输入输出调用 `account/rateLimits/read`。读取失败后会提前重试一次。功能需要兼容的商店版、已登录账号和网络连接。程序不会消耗重置次数，也不会将额度响应写入磁盘。

检测到退出登录、桌面进程更换或登录文件变化时，会清空旧读数，忽略迟到的响应。文件登录模式下只监听 Codex 主目录中 `auth.json` 的文件变更通知，不打开该文件。部分登录变更可能在下次刷新时才体现，读数以辅助程序当前能识别的账号为准。

### 任务状态栏

三个编号按钮集中在左侧。悬停查看会话标题，点击定位到相应栏位。若该栏已隐藏，程序会先展开布局。窗口宽度不足时，其余控件自动换行。

| 状态 | 如何使用 |
| --- | --- |
| **运行中** | Codex 显示停止按钮，此时可以继续使用其他栏。 |
| **待输入**或**待授权** | 打开该栏查看问题或授权请求。Columns 不会替你回答或批准。 |
| **就绪**或**已就绪 ↑** | 输入区看起来已可用。从运行中恢复就绪时会短暂显示箭头，请在会话中核对结果。 |
| **上次…**或**未知** | 隐藏栏显示上次观察到的状态。控件无法明确识别时，请打开该栏查看。 |

状态根据桌面应用提供的界面控件推断，可能受版本和语言影响。待输入和待授权状态已通过模拟控件测试。

### 一键启动

1. 需要 Windows 11 x64、微软商店版 Codex、Windows PowerShell 5.1 和 .NET Framework 64 位 C# 编译器。无需管理员权限或另装 .NET SDK。
2. 在发行版附件中下载 **codex-columns-v5.0.1.zip**，完整解压并双击 **CodexColumns.exe**。首次启动会在本机编译分栏程序。升级前先关闭旧版 Columns 外框，可保留 Codex 窗口。
3. 按提示登录并进入 Codex 聊天界面。启动器会按需打开 Codex、复用已有窗口或将现有分栏置于前台。请等待其余栏位加载。
4. 在 Codex 侧栏展开常用分组。点击每栏顶部的菜单选择标题或「＋ 新聊天」。会话改名或删除后，可点击菜单底部的「从侧栏刷新」。

在 Columns 顶部的语言菜单中选择 **English**、**简体中文**或**繁體中文**（台湾）。点击工具栏的 **? 帮助**，或在工具栏获得焦点时按 **F1**，即可查看当前语言的快速指南。关闭 Columns 外框后，各 Codex 窗口独立显示。如需退出 Codex，请单独关闭它。

### 同时打开两组三栏

点击 **＋ 新窗口**，在两个窗口中分别选择 **三栏**，即可同时查看六个会话。启动时只打开一个窗口。新增窗口优先使用空闲显示器，也可以拖到其他屏幕或按 **Alt+Tab** 切换。每个窗口独立记住分栏数量、分隔线位置、会话和显示器。第二个窗口的配置文件为 `last-session-2.txt`、`layout-2.txt` 和 `monitor-2.txt`。再次打开时按最小的空闲编号恢复对应配置，显示器未连接则改用可用屏幕。最多可同时打开八个 Columns 窗口。

关闭一个外框只会分离其中的 Codex 窗口，保留对话和其他外框。命名工作区仍由各窗口共享。每个分栏需要一个独立的 Codex 窗口，会增加内存用量。请等分栏连接完成后再切换账号。

### 会话菜单和任务栏按钮

菜单沿用 Codex 侧栏中已展开分组的顺序。左侧显示分类，右侧显示会话标题。收起后只显示当前会话名。分类不占用额外的选项，键盘选择方式保持不变。没有归入可见分组的当前会话显示在「已打开」下。无法读取分类时保留普通列表。同名会话仍请从原生侧栏选择。

启动、重新登录或窗口重新接入后，Columns 会等待聊天界面就绪，自动读取侧栏中已展开分组的会话标题，所有栏共用这份列表。必要时会短暂打开一栏的侧栏，读取后再收起。自动重试次数有限。如果仍有缺项，请展开对应分组，点击「从侧栏刷新」。刷新列表不会切换会话。

每个 Columns 窗口中的分栏共用该窗口的任务栏按钮。如果某一栏重新出现独立的 Codex 按钮，Columns 会在该栏仍由它管理时移除重复按钮。独立窗口和系统托盘图标不受影响。

### 点击通知时在哪一栏打开

跳转前先检查会话是否已打开。分栏载入时会短暂等待会话标识。同一会话还在打开时，重复通知不会再开一份。若无法确认目标，工具会取消已拦截的跳转，必要时可从侧栏手动打开。

通过 **Protect.cmd** 或 **Matrix** 启动 Codex。点击本机会话通知时，已打开的会话留在原窗口原栏，收起的栏会自动展开。未打开时，先找收到通知的窗口中的可见空栏，再找其他窗口的可见空栏。没有空栏时，只考虑收到通知的窗口中最右侧的可见栏。保留未发送的草稿和附件。没有安全位置时可从侧栏手动打开。

此功能使用已验证的本机回环连接及本地 Node.js 辅助进程。只处理桌面应用标记的本机会话通知跳转。窗口内判断是否有草稿，辅助进程只在内存中使用会话标识，不保存通知正文或消息内容。侧栏和菜单的手动切换保持原样。普通未启用保护的启动方式、不支持的链接或无法确认归属的窗口沿用官方行为。测试使用模拟通知事件。

### 切换显示器或缩放比例时

Columns 会在最后一次显示或缩放通知后等待 450 毫秒，再调整分栏位置。如果已接入的窗口重新出现原生外框，Columns 会重新处理，并在系统支持时抑制额外的边框、阴影和圆角。关闭外框时会撤销这些窗口级改动。系统显示设置保持不变。这些措施无法清除已经留在桌面上的轮廓，能否避免实际切屏时再次出现仍待验证。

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

下载 GitHub 自动生成的源码包时，可使用 **Start.cmd**，也可用 **Build.cmd** 编译无终端启动器。在解压目录运行以下命令可离线检查编译、布局、会话、语言、分类菜单、自动刷新、任务栏及启动判断，不会打开聊天。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start.ps1 -Check
```

### 本机数据

下拉菜单根据最近读取的侧栏列表和当前会话标题生成。检测到退出登录或窗口全部断开时会清除菜单缓存，并忽略旧版 `names.txt`。关闭额度查询后，会话列表仍会响应登录文件的变更通知。同一账号刷新登录状态时也可能触发重新读取。

运行文件保存在 `%LOCALAPPDATA%\CodexColumnsPublic`。同一 Windows 用户下的不同 Codex 账号仍共用最近会话和命名工作区。Base64 编码的标题可被读取。Columns 不保存消息正文、草稿内容或登录凭据。

清理前请关闭 Columns。旧版遗留的 `names.txt` 可自行移除。删除 `last-session.txt` 及带编号的 `last-session-*.txt` 可清除自动恢复记录，删除 `workspaces.txt` 会清除全部命名工作区。卸载时关闭外框，再删除解压目录和运行目录。本工具为独立项目，桌面应用更新可能影响窗口或侧栏识别。
