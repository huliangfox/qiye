# SuperEx (栖页 · Qiye) 1.3.0

Lightweight tabbed folder explorer for Windows 11 x64 — **Super Explorer (SuperEx)**. Pin favorite folders, switch between native Explorer tabs, browse drives with a sidebar tree, or collapse into an always-on-top mini bar.

**Multi-language ready**: defaults to **English (`SuperEx`)**, with instant one-click switching between **English**, **简体中文 (栖页)**, **繁體中文 (棲頁)**, and **日本語 (SuperEx)** via the globe button (`🌐`) in the title bar or the `…` menu — no restart required.

**Source-available, free for non-commercial use. Commercial use requires prior written authorization from the author.** See [LICENSE](LICENSE).

---

## Quick Start (English)

Extract the Windows x64 package and double-click `Qiye.exe` (requires Windows 11 x64 with built-in .NET Framework 4.8+). Standalone single executable (~140 KB), using the native Windows folder view.

| Action | How |
| --- | --- |
| Switch language | Click the globe button (`🌐`) on the title bar or `…` → `Language / 语言` (saved in `lang.txt`) |
| Toggle folder tree | Click `Folders` or press `Ctrl+B`; drag the divider to resize (remembered automatically) |
| Browse tree | Click chevron to expand/collapse, click name to open, `Ctrl+Click` or middle-click for new tab |
| Locate & refresh | Use Locate / Refresh icons at the top of the sidebar |
| Manage folders | Right-click any tree node to bookmark, copy path, open in File Explorer, or open terminal here |
| Search & bookmark | `Ctrl+K` to search favorites, `Ctrl+D` to bookmark or edit the active folder |
| Manage favorites | Click to open, middle-click for new tab, drag cards to reorder, right-click to edit/remove |
| Switch tabs | `Ctrl+Tab` / `Ctrl+Shift+Tab`, `Ctrl+1`–`8` direct jump, `Ctrl+9` last tab |
| Manage tabs | Drag to reorder; right-click to duplicate, bookmark, open terminal, close left/right/others |
| Close & restore | Double-click or middle-click tab, `Ctrl+W` close, `Ctrl+Shift+T` undo close; optional auto-restore on startup |
| Navigation & shortcuts | `Ctrl+L` edit path, `Alt+←` / `Alt+→` / mouse side buttons, `Alt+↑` up, `F5` refresh, `Ctrl+Shift+C` copy path, `Ctrl+Shift+E` open in Explorer |
| Backspace | Goes back in tab history, then up to parent folder; works normally when editing text |
| Mini bar | `Ctrl+Shift+B` to toggle compact always-on-top strip (opens favorites in File Explorer) |
| Window | Double-click title bar blank space to maximize/restore; remembers window size & position |

### Local Data & Migration

User data (`favorites.json`, automatic `.bak`, `sidebar.txt`, `window.txt`, `session.txt`, `last-view.txt`, `lang.txt`) is stored in `%LOCALAPPDATA%\QiyeFolders`. Use `…` to export/merge favorites JSON or open the data folder. Upgrading from Qiye 1.2.x preserves all existing favorites and settings seamlessly.

### Build from Source

```powershell
.\Build.ps1          # builds build\Qiye.exe
.\Build.ps1 -Test    # builds and runs full Smoke integration tests
```

---

## 中文说明（栖页 · SuperEx 1.3.0）

Windows 11 x64 轻量多标签文件夹浏览器。把常用文件夹放在收藏栏，在原生文件视图标签页之间快速切换，用左侧目录树浏览各磁盘，并支持精简置顶条模式。

- **多语言热切换**：默认英文界面（**SuperEx**），点击标题栏右上角地球图标（`🌐`）或 `…` →「Language / 语言」即可免重启切换 **English / 简体中文 / 繁體中文 / 日本語**，选择自动记住。
- **平滑兼容升级**：继续使用 `Qiye.exe` 与 `%LOCALAPPDATA%\QiyeFolders` 数据目录，老版本收藏、侧栏宽度、窗口位置与标签页会话零迁移直接沿用。更新版本时先关闭正在运行的旧版，再启动新版即可。
- **核心快捷操作**：
  - `Ctrl+B` 开关目录树 ｜ `Ctrl+Shift+B` 切换精简置顶栏 ｜ `Ctrl+K` 搜索收藏 ｜ `Ctrl+D` 收藏当前目录
  - `Ctrl+W` 关标签 ｜ `Ctrl+Shift+T` 恢复刚关闭的标签 ｜ `Ctrl+Tab` / `Ctrl+1~9` 切标签
  - `Ctrl+L` 编辑路径 ｜ `Alt+←/→` 或鼠标侧键前进后退 ｜ `Alt+↑` 上一级 ｜ `Backspace` 回退/上级 ｜ `F5` 刷新
  - `Ctrl+Shift+C` 复制当前路径 ｜ `Ctrl+Shift+E` 在系统资源管理器中打开 ｜ 右键任意目录/收藏/标签支持「在此处打开终端」
- **开源构建与商业授权**：源码公开，非商业使用免费。商业产品集成、经营性内部使用、销售或有偿交付等场景请先联系原作者取得书面授权（详见 [LICENSE](LICENSE)）。
