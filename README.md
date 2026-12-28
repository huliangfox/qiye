# SuperEx (栖页 · Qiye) 1.4.2 — Aurora Edition

Ultra-clean, Windows 11 native tabbed folder explorer — **Super Explorer (SuperEx)**. Built with native Windows 11 rounded corners, floating bento panels, **Aurora Pearl (Light)** & **Obsidian Aurora (Dark)** themes (including true native borderless dark-mode Explorer view), interactive breadcrumb address pill, multi-language live switching, and a global **`Win+E`** summon hotkey.

**Source-available, free for non-commercial use. Commercial use requires prior written authorization from the author.** See [LICENSE](LICENSE).

---

## Highlights (English)

- **Global Summon + New Tab (`Win+E`)**: Press `Win+E` from anywhere on Windows to bring SuperEx straight to the foreground and open a fresh New Tab with the command bar focused (configurable in `…` → `Global Hotkey`: `Win+E` / `Ctrl+E / Win+E` / `Ctrl+E` / `Alt+E` / `Ctrl+Alt+E` / `Off`).
- **Aurora Visual Design**: Native Windows 11 rounded DWM window, floating bento sidebar & workspace cards, luminous Aurora gradient accents, 6-tone vector folder badges with drive pills, thin Fluent scrollbars, rounded floating context menus, and 1-click **Light / Dark** theme toggle (`🌙 / ☀️`).
- **Multi-language Ready (English Default)**: Instant zero-restart switching between **English (`SuperEx`)**, **简体中文 (`栖页`)**, **繁體中文 (`棲頁`)**, and **日本語 (`SuperEx`)** via the globe icon (`🌐`) or `…` menu.
- **Interactive Breadcrumbs & Command Bar**: Click any path segment in the address capsule to jump directly up the hierarchy (`Ctrl+L` or click blank space to edit); paste any folder path into the Home command bar and press Enter to open immediately.

| Action | How |
| --- | --- |
| Summon & New Tab (Global) | `Win+E` from any app (customizable in `…` → `Global Hotkey`) |
| New Tab (In-app) | Click `+` on the tab bar or press `Ctrl+T` |
| Switch Theme / Language | Click `🌙`/`☀️` or `🌐` on the title bar (persisted in `theme.txt` / `lang.txt`) |
| Toggle Folder Tree | Click `Folders` or press `Ctrl+B`; drag the hidden splitter to resize |
| Browse & Manage Tree | Click to open, `Ctrl+Click` or middle-click for new tab, right-click to bookmark / copy / terminal |
| Search, Paste & Bookmark | `Ctrl+K` to search favorites or paste a folder path; `Ctrl+D` to bookmark current folder |
| Manage Favorites | Click to open, middle-click for new tab, drag cards to reorder, hover for quick Terminal / More |
| Tabs | `Ctrl+Tab`, `Ctrl+1`–`9`, drag to reorder, middle/double-click or `Ctrl+W` to close, `Ctrl+Shift+T` to reopen |
| Navigation & Shortcuts | Click breadcrumbs, `Ctrl+L` edit path, `Alt+←/→` or mouse side buttons, `Alt+↑` up, `Backspace` back/up, `F5` refresh, `Ctrl+Shift+C` copy path, `Ctrl+Shift+E` Explorer |
| Mini Bar | `Ctrl+Shift+B` to toggle compact always-on-top favorites dock |

### Local Data & Seamless Upgrade

All user preferences (`favorites.json`, `.bak`, `sidebar.txt`, `window.txt`, `session.txt`, `last-view.txt`, `lang.txt`, `theme.txt`, `hotkey.txt`) are stored in `%LOCALAPPDATA%\QiyeFolders`. Upgrading from 1.2.x / 1.3.0 preserves all favorites and sessions automatically.

### Build from Source

```powershell
.\Build.ps1          # builds build\Qiye.exe
.\Build.ps1 -Test    # builds and runs full Smoke integration tests
```

---

## 中文说明（栖页 · SuperEx 1.4.2 极光版）

Windows 11 x64 原生多标签文件夹浏览器，单文件免安装、零广告、原生无边框 Windows 文件视图（支持原生深色模式适配）：

- **`Win+E` 全局一键唤起并新开标签页**：在任意界面按下 **`Win+E`** 直接把 SuperEx 切到前台并新建标签页、聚焦命令搜索栏（替代系统默认资源管理器；可在 `…` →「全局唤起热键」随时切为 `Ctrl+E / Win+E`、`Ctrl+E`、`Alt+E`、`Ctrl+Alt+E` 或关闭）。
- **极光双主题现代视觉**：Windows 11 原生圆角窗口与悬浮 Bento 卡片、极光珍珠浅色 + 曜石夜空深色一键切换（标题栏 `🌙/☀️`）、多彩矢量文件夹图标 + 盘符标签、可点击面包屑地址栏、极细 Fluent 滚动条与圆角浮层右键菜单。
- **4 语种免重启切换**：默认英文 `SuperEx`，点标题栏地球图标（`🌐`）一键切换 **English / 简体中文 / 繁體中文 / 日本語**。
- **零迁移无缝升级**：继续使用 `Qiye.exe` 与 `%LOCALAPPDATA%\QiyeFolders`，老版本收藏与会话直接继承。非商业使用免费，商业使用须事先取得作者书面授权（详见 [LICENSE](LICENSE)）。
