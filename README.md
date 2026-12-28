# SuperEx (栖页 · Qiye) 1.4.3 — Aurora Edition

Ultra-clean, Windows 11 native tabbed folder explorer — **Super Explorer (SuperEx)**. Built with native Windows 11 rounded corners, floating bento panels, **Aurora Pearl (Light)** & **Obsidian Aurora (Dark)** themes (including true native borderless dark-mode Explorer view), interactive breadcrumb address pill, multi-language live switching, Chrome-style adaptive shrinking tabs, and a global **`Win+E`** summon hotkey.

**Source-available, free for non-commercial use. Commercial use requires prior written authorization from the author.** See [LICENSE](LICENSE).

---

## Highlights (English)

- **Global Summon + New Tab (`Win+E`)**: Press `Win+E` from anywhere on Windows to bring SuperEx straight to the foreground and open a fresh New Tab with the command bar focused (configurable in `…` → `Global Hotkey`: `Win+E` / `Ctrl+E / Win+E` / `Ctrl+E` / `Alt+E` / `Ctrl+Alt+E` / `Off`).
- **Ultra-Clean 2-Row Top Bar**: Low-frequency settings (`Appearance`, `Language`, `Global Hotkey`, `Show Favorites Bar`, `Compact Tabs`, `Mini Bar`, `Pin`) tuck neatly into the `…` menu, and the Favorites bar is hidden by default while browsing (re-enable anytime from `…`), reclaiming maximum horizontal and vertical screen space for tabs and files.
- **Chrome-Style Adaptive Shrinking Tabs**: Tabs automatically scale down smoothly as you open more — 10–16+ tabs stay visible side-by-side without scrolling. Inactive tabs hide `×` until hover (and switch to crisp color-dot + title labels at ultra-high density), while the active tab always stays wide and readable. You can also toggle **Compact tabs (fit more)** in `…` to keep tabs compact at all times.
- **Multi-language Ready (English Default)**: Instant zero-restart switching between **English (`SuperEx`)**, **简体中文 (`栖页`)**, **繁體中文 (`棲頁`)**, and **日本語 (`SuperEx`)** via `…` → `Language / 语言`.
- **Interactive Breadcrumbs & Command Bar**: Click any path segment in the address capsule to jump directly up the hierarchy (`Ctrl+L` or click blank space to edit); paste any folder path into the Home command bar and press Enter to open immediately.

| Action | How |
| --- | --- |
| Summon & New Tab (Global) | `Win+E` from any app (customizable in `…` → `Global Hotkey`) |
| New Tab (In-app) | Click `+` on the tab bar or press `Ctrl+T` |
| Settings (Theme / Language / Bars) | Click `…` on the top right (persisted in `theme.txt`, `lang.txt`, `favbar.txt`, `tabmode.txt`) |
| Toggle Folder Tree | Click the folder-tree icon or press `Ctrl+B`; drag the hidden splitter to resize |
| Browse & Manage Tree | Click to open, `Ctrl+Click` or middle-click for new tab, right-click to bookmark / copy / terminal |
| Search, Paste & Bookmark | `Ctrl+K` to search favorites or paste a folder path; `Ctrl+D` to bookmark current folder |
| Manage Favorites | Click to open, middle-click for new tab, drag cards to reorder, hover for quick Terminal / More |
| Tabs | Auto-shrink on 5–20+ tabs, `Ctrl+Tab`, `Ctrl+1`–`9`, drag to reorder, middle/double-click or `Ctrl+W` to close, `Ctrl+Shift+T` to reopen |
| Navigation & Shortcuts | Click breadcrumbs, `Ctrl+L` edit path, `Alt+←/→` or mouse side buttons, `Alt+↑` up, `Backspace` back/up, `F5` refresh, `Ctrl+Shift+C` copy path, `Ctrl+Shift+E` Explorer |
| Mini Bar | `Ctrl+Shift+B` or `…` → `Mini bar mode` for compact always-on-top favorites dock |

### Local Data & Seamless Upgrade

All user preferences (`favorites.json`, `.bak`, `sidebar.txt`, `window.txt`, `session.txt`, `last-view.txt`, `lang.txt`, `theme.txt`, `hotkey.txt`, `favbar.txt`, `tabmode.txt`) are stored in `%LOCALAPPDATA%\QiyeFolders`. Upgrading from 1.2.x / 1.3.x / 1.4.x preserves all favorites and sessions automatically.

### Build from Source

```powershell
.\Build.ps1          # builds build\Qiye.exe
.\Build.ps1 -Test    # builds and runs full Smoke integration tests
```

---

## 中文说明（栖页 · SuperEx 1.4.3 极光版）

Windows 11 x64 原生多标签文件夹浏览器，单文件免安装、零广告、原生无边框 Windows 文件视图（支持原生深色模式适配）：

- **`Win+E` 全局一键唤起并新开标签页**：在任意界面按下 **`Win+E`** 直接把 SuperEx 切到前台并新建标签页、聚焦命令搜索栏（替代系统默认资源管理器；可在 `…` →「全局唤起热键」随时切为 `Ctrl+E / Win+E`、`Ctrl+E`、`Alt+E`、`Ctrl+Alt+E` 或关闭）。
- **极致精简顶栏**：外观主题、语言、热键、精简置顶栏、窗口置顶、顶部收藏栏与紧凑标签模式全部收进右上角 `…` 菜单；浏览文件夹时默认采用极简双行顶栏（顶部收藏栏可按需一键开启），把横向和纵向空间完整还给标签页与文件区。
- **浏览器级自适应缩放标签页**：参照 Chrome/Edge 标签习惯，标签增多时自动平滑缩小，10～16+ 个标签同屏一眼看完免滚动（非当前标签自动隐藏 `×` 悬停显现，超密模式下切换为“彩色色标 + 精简标题”依然清晰可辨，当前标签始终保持宽大可读）；也可在 `…` 菜单开启「紧凑标签模式（同屏看更多）」。
- **4 语种免重启切换**：默认英文 `SuperEx`，在右上角 `…` →「语言 / Language」一键切换 **English / 简体中文 / 繁體中文 / 日本語**。
- **零迁移无缝升级**：继续使用 `Qiye.exe` 与 `%LOCALAPPDATA%\QiyeFolders`，老版本收藏与会话直接继承。非商业使用免费，商业使用须事先取得作者书面授权（详见 [LICENSE](LICENSE)）。
