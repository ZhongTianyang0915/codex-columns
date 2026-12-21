# Codex Columns for Windows

[〔→ English〕](#english) · [〔→ 简体中文〕](#简体中文) · [〔→ 繁體中文（臺灣）〕](#繁體中文)

## English

Keep up to three Codex chats side by side. Follow a running task in one pane, ask a question in another and keep a third conversation open for reference. Drag the dividers to adjust the widths. Columns remembers where you left off.

[〔↓ Download the latest Windows release〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

![Illustration of a three-pane layout with fictional balcony garden chats](preview.png)

*The illustration uses fictional conversations. The two examples below show the updated controls with simulated data.*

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
2. Download **codex-columns-v4.5.1.zip** from the release assets and extract the entire folder. Open **CodexColumns.exe**. The first launch builds the window manager locally. To upgrade, close the previous Columns frame first. You can keep Codex open.
3. Sign in if prompted and open the Codex chat view. The launcher starts Codex if needed, reuses open windows and brings an existing Columns frame forward. Keep Columns open while the remaining panes load.
4. Expand the groups you use in the native Codex sidebar. Pick a title above a pane or choose **＋ New chat**. Choose **Refresh from sidebar** at the bottom of the menu after renaming or removing a chat.

Use the language selector at the top of Columns to choose **English**, **简体中文** or **繁體中文** (Taiwan). Click **? Help** or press **F1** with the Columns toolbar focused for a quick guide in the selected language. Close the Columns frame to detach the windows. Quit Codex separately.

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

在 Windows 11 上并排使用最多三个 Codex 会话。可以在一栏跟踪正在运行的任务，在另一栏提问，第三栏保留会话供参考。拖动分隔线调整宽度，Columns 会记住上次的布局和会话。

[〔↓ 下载 Windows 最新发行版〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

上方分栏示意图使用虚构会话，额度与任务状态预览使用模拟数据。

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
2. 在发行版附件中下载 **codex-columns-v4.5.1.zip**，完整解压并双击 **CodexColumns.exe**。首次启动会在本机编译分栏程序。升级前先关闭旧版 Columns 外框，可保留 Codex 窗口。
3. 按提示登录并进入 Codex 聊天界面。启动器会按需打开 Codex、复用已有窗口或将现有分栏置于前台。请等待其余栏位加载。
4. 在 Codex 侧栏展开常用分组。点击每栏顶部的菜单选择标题或「＋ 新聊天」。会话改名或删除后，可点击菜单底部的「从侧栏刷新」。

在 Columns 顶部的语言菜单中选择 **English**、**简体中文**或**繁體中文**（台湾）。点击工具栏的 **? 帮助**，或在工具栏获得焦点时按 **F1**，即可查看当前语言的快速指南。关闭 Columns 外框后，各 Codex 窗口独立显示。如需退出 Codex，请单独关闭它。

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

下载 GitHub 自动生成的源码包时，可使用 **Start.cmd**，也可用 **Build.cmd** 编译无终端启动器。在解压目录运行以下命令可离线检查编译、布局、会话、语言及启动判断，不会打开聊天。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start.ps1 -Check
```

### 本机数据

下拉菜单根据最近读取的侧栏列表和当前会话标题生成。检测到退出登录或窗口全部断开时会清除菜单缓存，并忽略旧版 `names.txt`。若条目过期，请使用「从侧栏刷新」。

运行文件保存在 `%LOCALAPPDATA%\CodexColumnsPublic`。同一 Windows 用户下的不同 Codex 账号仍共用最近会话和命名工作区。Base64 编码的标题可被读取。Columns 不保存消息正文、草稿内容或登录凭据。

清理前请关闭 Columns。旧版遗留的 `names.txt` 可自行移除。删除 `last-session.txt` 可清除自动恢复记录，删除 `workspaces.txt` 会清除全部命名工作区。卸载时关闭外框，再删除解压目录和运行目录。本工具为独立项目，桌面应用更新可能影响窗口或侧栏识别。

---

## 繁體中文

在 Windows 11 上並排使用最多三個 Codex 對話。一欄追蹤執行中的工作，另一欄提問，第三欄保留對話供參考。拖曳分隔線可調整寬度，Columns 會記住上次的版面配置與對話。

[〔↓ 下載 Windows 最新版〕](https://github.com/ZhongTianyang0915/codex-columns/releases/latest)

上方分欄示意圖使用虛構對話，額度與工作狀態預覽使用模擬資料。

### 帳號剩餘額度

標題列右側顯示 Codex 回傳的各個週期的**剩餘百分比**，三欄共用同一份讀數。將滑鼠游標移到額度上可查看已用比例、以本機時間顯示的重設時間及倒數。視窗較窄時會縮短標籤。只回傳每週額度的帳號會顯示一項。橫線表示暫時沒有資料。

| 剩餘額度 | 顏色 |
| --- | --- |
| ≥ 50% | 綠色 |
| ≥ 20% 且 < 50% | 黃色 |
| ≥ 5% 且 < 20% | 橘色 |
| < 5% | 紅色 |

工具列取得鍵盤焦點時，按 **Ctrl+Shift+Q** 可隱藏額度並停止查詢，再按一次即可恢復。停用時會在本機執行資料夾留下 `quota.off` 標記。

Columns 預設每 60 秒短暫啟動 Microsoft Store 版 Codex 隨附的輔助程式，以標準輸入與輸出呼叫 `account/rateLimits/read`。讀取失敗時會提前重試一次。此功能需要相容的 Microsoft Store 安裝版本、已登入的帳號及網路連線。查詢不會用掉重設額度，回應也不會寫入磁碟。[〔↗ Codex App Server〕](https://learn.chatgpt.com/docs/app-server)

偵測到登出、桌面應用程式處理程序更換或登入檔案變更時，Columns 會清除舊讀數並捨棄延遲回應。使用檔案登入時，會透過資料夾變更通知監看 Codex 主資料夾的 `auth.json`，且不會開啟該檔案。部分登入變更要到下次重新整理才會反映。讀數以輔助程式目前可存取的帳號為準。

### 查看三欄工作狀態

三個編號按鈕集中在左側。將滑鼠游標移到按鈕上可查看對話標題，按一下可將焦點移至該欄。若該欄已隱藏，Columns 會先展開版面。空間不足時，其餘控制項會移到下一列。

| 狀態 | 說明 |
| --- | --- |
| **執行中** | Codex 顯示停止按鈕，仍可使用其他欄。 |
| **待輸入**或**待核准** | 開啟該欄查看問題或授權要求。回答與核准由你決定。 |
| **就緒**或**已就緒 ↑** | 輸入區看起來已可使用。從執行中恢復就緒時，箭頭會短暫顯示。請在對話中確認結果。 |
| **上次…**或**未知** | 隱藏的欄位會顯示上次觀察到的狀態。無法辨識控制項時，請開啟該欄查看。 |

Columns 根據桌面應用程式的介面控制項推斷狀態，其標籤會因版本或語言而異。待輸入及待核准狀態已用模擬控制項驗證。

### 啟動方式

1. 需要 Windows 11 x64、Microsoft Store 版 Codex、Windows PowerShell 5.1 及 .NET Framework x64 C# 編譯器。無須系統管理員權限或另外安裝 .NET SDK。
2. 從版本附件下載 **codex-columns-v4.5.1.zip**，完整解壓縮後開啟 **CodexColumns.exe**。首次啟動時會在本機編譯分欄程式。升級前先關閉舊版 Columns 外框，可保留 Codex 視窗。
3. 依提示登入並開啟 Codex 對話畫面。啟動器會視需要開啟 Codex、沿用現有視窗，或將現有的 Columns 外框帶到前景。請保持 Columns 開啟，等待其餘欄位載入。
4. 在 Codex 側邊欄展開常用的群組。從各欄頂部的選單選取標題，或選擇「＋ 新對話」。對話重新命名或刪除後，可選擇選單底部的「從側邊欄重新整理」。

在 Columns 頂部的語言選單選擇 **English**、**简体中文**或**繁體中文**（臺灣）。按一下工具列上的 **? 說明**，或在工具列取得鍵盤焦點時按 **F1**，即可查看所選語言的快速指南。關閉 Columns 外框後，各 Codex 視窗會恢復獨立顯示。若要結束 Codex，請另外關閉應用程式。

### 繼續上次的對話或儲存工作區

- **單欄、雙欄、三欄**決定要顯示幾欄。已接入的視窗即使隱藏也會保持開啟。
- **自動恢復**會記住上次可見的欄數、分隔線位置與最後確認的對話標題，也會記住空白的新對話。各欄就緒後即可恢復，其他視窗可繼續載入。自動恢復、載入工作區及重試恢復時會檢查輸入文字及可辨識的附件控制項。手動切換前請先儲存重要草稿。
- **儲存**可另外建立具名工作區，請先輸入名稱。之後可選取名稱並按**還原**，恢復版面並核對各欄儲存的標題。具名工作區中的空白欄會跳過。**刪除**只會移除該筆記錄。
- **切換帳號或 Microsoft Store 更新後**，保持外框開啟並完成登入。Columns 會尋找符合的視窗，逐一補開缺少的欄位。帳號由你自行切換。若關閉了某一欄的視窗，可按「開啟新視窗」補開。

### 對話未能恢復時

Columns 使用 Windows UI 自動化比對標題及檢查對話工具列，無法以唯一 ID 辨識對話。「已開啟，僅標題相符」表示目前顯示的標題相符，但未能從側邊欄確認唯一符合的對話。輸入前先核對實際對話，切換帳號後尤其需要確認。

- 顯示**找不到**時，確認目前帳號，在側邊欄展開相關群組，再按該欄的**重試**。若對話已重新命名，請重新選取並更新具名工作區。
- 顯示**同名**時，請在 Codex 側邊欄手動選取。隱藏或尚未載入的同名對話可能無法查出，輸入前請先核對。
- 顯示**視窗已中斷**時，請等待對話畫面載入，必要時按**開啟新視窗**。如果桌面應用程式剛更新，請關閉外框後重新開啟 Columns。

### 選用 Matrix 主題與從原始碼執行

深色外框可獨立使用。若要顯示字元雨，請另外安裝 [〔↗ Codex Matrix〕](https://github.com/ZhongTianyang0915/codex-matrix)。完全結束 Codex 後，在 PowerShell 執行 `.\CodexColumns.exe --matrix`。一般啟動會開啟官方應用程式。若 Codex 已在執行，Columns 會沿用原本的視窗和主題。

若下載 GitHub 自動產生的原始碼壓縮檔，可使用 **Start.cmd**，或執行 **Build.cmd** 編譯不會顯示終端機的啟動器。在解壓縮後的資料夾執行下列命令，可離線檢查編譯、版面配置、對話處理、語言與啟動邏輯，不會開啟對話。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start.ps1 -Check
```

### 本機資料

下拉式選單會使用最近一份讀到的側邊欄清單和目前開啟的對話標題。偵測到登出或全部視窗中斷連線時會清除快取，並略過舊版 `names.txt`。若看到過期項目，可從側邊欄重新整理。

執行檔與資料位於 `%LOCALAPPDATA%\CodexColumnsPublic`。同一 Windows 帳戶下使用不同 Codex 帳號，仍會共用最近的對話標題與具名工作區。採 Base64 編碼的標題仍可讀取。Columns 不會儲存訊息正文、草稿內容或登入憑證。

清理前請先關閉 Columns。可移除舊版遺留的 `names.txt`，刪除 `last-session.txt` 會清除自動恢復記錄，刪除 `workspaces.txt` 會移除所有具名工作區。若要解除安裝，請關閉外框並移除解壓縮後的資料夾以及執行資料夾。這是獨立開發的工具，桌面應用程式更新可能影響視窗或側邊欄的辨識。
