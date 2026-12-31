# SuperEx (栖页 · Qiye) 1.4.4 — Aurora Edition

Ultra-clean, Windows 11 native tabbed folder explorer — **Super Explorer (SuperEx)**. Built with native Windows 11 rounded corners, floating bento panels, **Aurora Pearl (Light)** & **Obsidian Aurora (Dark)** themes (including true native borderless dark-mode Explorer view), real-time folder auto-refresh, system tray standby, Chrome-style adaptive shrinking tabs, and rock-solid **`Ctrl+E` / `Win+E`** global summon hotkeys.

**Source-available, free for non-commercial use. Commercial use requires prior written authorization from the author.** See [LICENSE](LICENSE).

---

## Highlights (English)

- **Rock-Solid `Ctrl+E` / `Win+E` Global Summon**:
  - Default dual hotkey **`Ctrl+E / Win+E`**: `Ctrl+E` uses kernel-level `RegisterHotKey` (never times out, even over elevated windows), while `Win+E` runs on a **dedicated high-priority hook thread** with automatic re-hooking after sleep/resume or lock/unlock so it never silently drops after days of uptime.
  - Configurable anytime in `…` → `Global Hotkey` (`Ctrl+E / Win+E`, `Win+E`, `Ctrl+E`, `Alt+E`, `Ctrl+Alt+E`, `Off`).
- **System Tray Standby & Silent Startup**: Closing the window minimizes SuperEx to the system tray (0% CPU) so `Ctrl+E` / `Win+E` opens a new tab in <0.1s anytime. Toggle **Minimize to tray on close** and **Launch silently at startup (`--tray`)** directly from `…` or the tray context menu.
- **Smart Real-Time Auto-Refresh (No More F5)**: Automatically detects external file/folder creations, deletions, renames, and edits via per-tab `FileSystemWatcher` + debounced `SHChangeNotify` + activation fingerprint fallback (for network/sync drives), while politely deferring during inline rename or mouse drag and syncing the sidebar folder tree automatically.
- **Ultra-Clean 2-Row Top Bar & Chrome-Style Adaptive Tabs**: Low-frequency settings tuck neatly into `…`; 10–16+ tabs shrink progressively so every tab stays visible side-by-side without scrolling (with optional **Compact tabs** mode).
- **Multi-language Ready (English Default)**: Instant zero-restart switching between **English (`SuperEx`)**, **简体中文 (`栖页`)**, **繁體中文 (`棲頁`)**, and **日本語 (`SuperEx`)** via `…` → `Language / 语言`.

| Action | How |
| --- | --- |
| Summon & New Tab (Global) | `Ctrl+E` or `Win+E` from any app (customizable in `…` → `Global Hotkey`) |
| Tray & Silent Startup | Click `×` to minimize to tray; toggle in `…` or right-click tray icon (`--tray` supported) |
| New Tab (In-app) | Click `+` on the tab bar or press `Ctrl+T` |
| Settings (Theme / Language / Bars) | Click `…` on the top right (persisted in `%LOCALAPPDATA%\QiyeFolders`) |
| Toggle Folder Tree | Click the folder-tree icon or press `Ctrl+B`; drag the hidden splitter to resize |
| Search, Paste & Bookmark | `Ctrl+K` to search favorites or paste a folder path; `Ctrl+D` to bookmark current folder |
| Tabs | Auto-shrink on 5–20+ tabs, `Ctrl+Tab`, `Ctrl+1`–`9`, drag to reorder, middle/double-click or `Ctrl+W` to close, `Ctrl+Shift+T` to reopen |
| Navigation & Shortcuts | Click breadcrumbs, `Ctrl+L` edit path, `Alt+←/→` or mouse side buttons, `Alt+↑` up, `Backspace` back/up, `F5` manual refresh, `Ctrl+Shift+C` copy path, `Ctrl+Shift+E` Explorer |
| Mini Bar | `Ctrl+Shift+B` or `…` → `Mini bar mode` for compact always-on-top favorites dock |

### Local Data & Seamless Upgrade

All user preferences (`favorites.json`, `.bak`, `sidebar.txt`, `window.txt`, `session.txt`, `last-view.txt`, `lang.txt`, `theme.txt`, `hotkey.txt`, `favbar.txt`, `tabmode.txt`, `tray.txt`) are stored in `%LOCALAPPDATA%\QiyeFolders`. Upgrading from 1.2.x / 1.3.x / 1.4.x preserves all favorites and sessions automatically.

### Build from Source

```powershell
.\Build.ps1          # builds build\Qiye.exe
.\Build.ps1 -Test    # builds and runs full Smoke integration tests
```

---

## 中文说明（栖页 · SuperEx 1.4.4 极光版）

Windows 11 x64 原生多标签文件夹浏览器，单文件免安装、零广告、原生无边框 Windows 文件视图（支持原生深色模式适配）：

- **`Ctrl+E` / `Win+E` 永不掉线全局秒开**：
  - 默认双热键 **`Ctrl+E / Win+E`**：`Ctrl+E` 走 Windows 内核级 `RegisterHotKey`（哪怕在管理员窗口里也 100% 稳定触发）；`Win+E` 移入**独立高优先级钩子线程**，并监听电脑休眠唤醒与锁屏解锁自动重挂，连跑多天也绝不超时失效（可在 `…` →「全局唤起热键」随时切换或关闭）。
- **系统托盘常驻 + 开机静默自启**：点右上角 `×` 缩入托盘低功耗待命，随时按 `Ctrl+E` / `Win+E` 0.1 秒秒开；可在 `…` 菜单或托盘右键一键开关「关闭窗口时驻留系统托盘」与「开机静默自启（托盘待命）」。
- **文件夹变更自动刷新（告别手动 F5）**：外部脚本、Office/WPS、下载器修改或新增文件后约 0.4 秒自动更新视图并联动刷新左侧目录树；内置防抖限流与重命名/拖拽避让护栏（不闪屏、不打断重命名），后台标签与网络盘切回窗口时自动指纹对比补刷，切走目录立即释放句柄绝不锁文件夹。
- **极致精简顶栏 + 浏览器级自适应多标签**：低频配置全收纳进右上角 `…`，10～16+ 个标签同屏自动缩小全览免滚动；支持 4 语种免重启切换。
- **零迁移无缝升级**：继续使用 `Qiye.exe` 与 `%LOCALAPPDATA%\QiyeFolders`，老版本收藏与会话直接继承。非商业使用免费，商业使用须事先取得作者书面授权（详见 [LICENSE](LICENSE)）。
