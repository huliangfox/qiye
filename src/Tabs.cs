using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Qiye
{
    internal sealed partial class Desk
    {
        static void CheckFolder(string path)
        {
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(I18n.T("err.folderNotFound"));
        }
        static void OpenExternal(string path)
        {
            CheckFolder(path);
            Process.Start(new ProcessStartInfo {FileName=path,UseShellExecute=true,Verb="open"});
        }
        static void OpenTerminal(string path)
        {
            CheckFolder(path);
            try
            {
                string argPath = path.EndsWith("\\") ? path + "\\" : path;
                Process.Start(new ProcessStartInfo {FileName="wt.exe",Arguments="-d \""+argPath+"\"",WorkingDirectory=path,UseShellExecute=true});
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Process.Start(new ProcessStartInfo {FileName="powershell.exe",WorkingDirectory=path,UseShellExecute=true});
            }
        }
        private string Caption(ShellPane page)
        {
            if (page.IsBlank) return I18n.T("top.newTab");
            var item=Library.Find(page.Current);
            return item==null ? Library.ShortName(page.Current) : item.name;
        }

        private sealed class ClosedTab
        {
            internal string Path;
            internal int Index;
            internal bool Selected;
        }
        private readonly List<List<ClosedTab>> closed = new List<List<ClosedTab>>();

        internal void Resume(IEnumerable<string> paths, int selected)
        {
            if (Compact) ToggleCompact();
            var session = paths.Select((path,i)=>new ClosedTab { Path=path, Index=i, Selected=i==selected });
            Restore(session.ToList(), selected<0);
        }

        internal void FillBlankTab(ShellPane blank, string path)
        {
            CheckFolder(path);
            blank.Navigate(path);
            Select(blank);
        }

        internal void Open(string path)
        {
            CheckFolder(path);
            if (Active != null && Active.IsBlank)
            {
                FillBlankTab(Active, path);
                return;
            }
            var found=Pages.FirstOrDefault(p=>!p.IsBlank && Library.Same(p.Current,path));
            Select(found ?? Insert(path, Pages.Count));
        }
        private ShellPane Insert(string path, int index)
        {
            var page=new ShellPane(path);
            page.Changed=delegate {
                if (!Pages.Contains(page)) return;
                RenderTabs();
                if (page==Active) UpdateAddress();
            };
            page.SubfoldersChanged=delegate(string dir) {
                if (Pages.Contains(page)) RefreshTreeNode(dir);
            };
            page.Fault=delegate(string reason) {
                if (!Pages.Contains(page)) return;
                if (!page.Ready)
                {
                    CloseRange(Pages.IndexOf(page),1,null,false);
                    if (!page.IsBlank && MessageBox.Show(Window,I18n.F("dlg.shellUnavailable",reason),
                        I18n.T("app.shortName"),MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
                        Guard(delegate { OpenExternal(page.Current); });
                }
                else { UpdateAddress(); MessageBox.Show(Window,reason,I18n.T("app.shortName")); }
            };
            Pages.Insert(index,page);
            host.Children.Add(page);
            return page;
        }
        internal void ClosePage(ShellPane page)
        {
            CloseRange(Pages.IndexOf(page),1,null);
        }
        // Snapshot the entire command so one undo restores a batch in its original order.
        private void CloseRange(int first, int count, ShellPane keep, bool remember=true)
        {
            if (first<0 || count<=0 || first+count>Pages.Count) return;
            var removed=Pages.GetRange(first,count).Where(p=>p!=keep).ToList();
            if (removed.Count==0) return;
            if (remember)
            {
                var recordable=removed.Where(p=>!p.IsBlank).Select(p=>new ClosedTab {
                    Path=p.Current, Index=Pages.IndexOf(p), Selected=p==Active
                }).ToList();
                if (recordable.Count>0)
                {
                    closed.Add(recordable);
                    if (closed.Count>20) closed.RemoveAt(0);
                }
            }
            bool activeRemoved=removed.Contains(Active);
            foreach (var page in removed)
            {
                Pages.Remove(page);
                page.Changed=null;
                page.SubfoldersChanged=null;
                page.Fault=null;
                host.Children.Remove(page);
                page.Dispose();
            }
            ShellPane next=Active;
            if (activeRemoved)
                next=keep ?? Pages.ElementAtOrDefault(Math.Min(first,Pages.Count-1));
            Select(next);
        }
        private void Restore(List<ClosedTab> records, bool home)
        {
            ShellPane target=null, first=null;
            var missing=new List<string>();
            foreach (var record in records)
            {
                if (!Directory.Exists(record.Path)) { missing.Add(record.Path); continue; }
                var page=Insert(record.Path,Math.Min(record.Index,Pages.Count));
                if (record.Selected) target=page;
                if (first==null) first=page;
            }
            if (first!=null) Select(home ? null : target ?? first);
            if (missing.Count>0)
                MessageBox.Show(Window,I18n.F("dlg.restoreMissing",String.Join("\n",missing)),I18n.T("dlg.restoreTitle"));
        }
        private void Reopen()
        {
            if (closed.Count==0) return;
            if (Compact) ToggleCompact();
            var records=closed[closed.Count-1];
            closed.RemoveAt(closed.Count-1);
            Restore(records,false);
        }
        private void AddReopenItem(ContextMenu menu)
        {
            int n=closed.Count==0 ? 0 : closed[closed.Count-1].Count;
            string label=n>1 ? I18n.F("menu.reopenMany",n) : I18n.T("menu.reopenOne");
            var entry=MenuItem(menu,label,delegate { Guard(Reopen); });
            entry.InputGestureText="Ctrl+Shift+T";
            entry.IsEnabled=n>0;
        }
        internal void Select(ShellPane page)
        {
            Active=page;
            Layout();
            RenderTabs();
        }

        private void BuildBreadcrumbs(string path)
        {
            var bar = Get<StackPanel>("BreadcrumbBar");
            bar.Children.Clear();
            if (String.IsNullOrEmpty(path)) return;
            var segs = new List<Tuple<string, string>>();
            string root = Path.GetPathRoot(path);
            if (!String.IsNullOrEmpty(root))
            {
                string rootLabel = root.TrimEnd('\\');
                segs.Add(Tuple.Create(String.IsNullOrEmpty(rootLabel) ? root : rootLabel, root));
                string tail = path.Substring(root.Length);
                string acc = root;
                foreach (string part in tail.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    acc = Path.Combine(acc, part);
                    segs.Add(Tuple.Create(part, acc));
                }
            }
            else
            {
                segs.Add(Tuple.Create(path, path));
            }

            int startIdx = 0;
            bool truncated = segs.Count > 5;
            if (truncated) startIdx = segs.Count - 4;

            if (truncated)
            {
                AddCrumbButton(bar, segs[0].Item1, segs[0].Item2, false);
                AddCrumbChevron(bar);
                string skippedParent = segs[startIdx - 1].Item2;
                var dots = Make("Crumb", "…", delegate { Active.Navigate(skippedParent); }, skippedParent);
                dots.Foreground = Muted;
                bar.Children.Add(dots);
                AddCrumbChevron(bar);
            }
            for (int i = startIdx; i < segs.Count; i++)
            {
                if (i > startIdx) AddCrumbChevron(bar);
                AddCrumbButton(bar, segs[i].Item1, segs[i].Item2, i == segs.Count - 1);
            }
        }

        private void AddCrumbButton(StackPanel bar, string text, string targetPath, bool isLast)
        {
            var label = Label(text, 12.5, isLast ? Ink : InkSoft);
            label.FontWeight = isLast ? FontWeights.SemiBold : FontWeights.Normal;
            label.MaxWidth = 180;
            var btn = Make("Crumb", label, delegate {
                if (Active != null && !Active.IsBlank && !Library.Same(Active.Current, targetPath))
                    Active.Navigate(targetPath);
            }, targetPath);
            bar.Children.Add(btn);
        }

        private void AddCrumbChevron(StackPanel bar)
        {
            bar.Children.Add(new TextBlock {
                FontFamily = IconFont, Text = "\uE76C", FontSize = 8.5,
                Foreground = Muted, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1, 1, 1, 0)
            });
        }

        private void UpdateAddress()
        {
            FollowFolder();
            if (Active==null) { Window.Title=I18n.T("app.title"); return; }
            if (Active.IsBlank) { Window.Title=I18n.T("top.newTab")+"  ·  "+I18n.T("app.shortName"); return; }
            Window.Title=Caption(Active)+"  ·  "+I18n.T("app.shortName");
            address.Text=Active.Current;
            BuildBreadcrumbs(Active.Current);
            var star=Get<Button>("Star");
            bool saved=Library.Find(Active.Current)!=null;
            star.Foreground=saved ? ColorOf("#F59E0B") : InkSoft;
            star.Content=saved ? "\uE735" : "\uE734";
            star.ToolTip=saved ? I18n.T("nav.starEditTip") : I18n.T("nav.starAddTip");
            Get<Button>("Back").IsEnabled=Active.CanGoBack;
            Get<Button>("Forward").IsEnabled=Active.CanGoForward;
            Get<Button>("Up").IsEnabled=Directory.GetParent(Active.Current)!=null;
        }
        private void Parent()
        {
            if (Active == null || Active.IsBlank) return;
            var parent=Directory.GetParent(Active.Current);
            if (parent!=null) Active.Navigate(parent.FullName);
        }
        private ContextMenu TabMenu(ShellPane page)
        {
            var menu=Menu();
            int index=Pages.IndexOf(page);
            if (!page.IsBlank)
            {
                var favorite=Library.Find(page.Current);
                var add=MenuItem(menu, favorite==null ? I18n.T("menu.addFavorite") : I18n.T("menu.editFavorite"),
                    delegate { Guard(delegate { Edit(Library.Find(page.Current),page.Current); }); });
                if (page==Active) add.InputGestureText="Ctrl+D";
                var copy=MenuItem(menu,I18n.T("menu.copyFolderPath"),delegate { Guard(delegate { CopyPath(page.Current); }); });
                if (page==Active) copy.InputGestureText="Ctrl+Shift+C";
                MenuItem(menu,I18n.T("menu.openExternal"),delegate { Guard(delegate { OpenExternal(page.Current); }); });
                MenuItem(menu,I18n.T("menu.openTerminal"),delegate { Guard(delegate { OpenTerminal(page.Current); }); });
                MenuItem(menu,I18n.T("menu.duplicateTab"),delegate {
                    Guard(delegate {
                        CheckFolder(page.Current);
                        Select(Insert(page.Current, Pages.IndexOf(page)+1));
                    });
                });
                menu.Items.Add(new Separator());
            }
            var close=MenuItem(menu,I18n.T("menu.closeTab"),delegate { Guard(delegate { ClosePage(page); }); });
            if (page==Active) close.InputGestureText="Ctrl+W";
            MenuItem(menu,I18n.T("menu.closeLeft"),delegate {
                Guard(delegate { CloseRange(0,Pages.IndexOf(page),page); });
            }).IsEnabled=index>0;
            MenuItem(menu,I18n.T("menu.closeRight"),delegate {
                Guard(delegate {
                    int start=Pages.IndexOf(page)+1;
                    if (start>0) CloseRange(start,Pages.Count-start,page);
                });
            }).IsEnabled=index<Pages.Count-1;
            MenuItem(menu,I18n.T("menu.closeOthers"),delegate {
                if (Pages.Contains(page)) Guard(delegate { CloseRange(0,Pages.Count,page); });
            }).IsEnabled=Pages.Count>1;
            menu.Items.Add(new Separator());
            AddReopenItem(menu);
            return menu;
        }

        private ShellPane lastPressed,dragTab;
        private Point tabStart;
        private void BindTab(Border tab, Button select, Button close, ShellPane page)
        {
            WindowChrome.SetIsHitTestVisibleInChrome(tab,true);
            tab.ContextMenu=Menu();
            tab.ContextMenuOpening+=delegate { tab.ContextMenu=TabMenu(page); };
            tab.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e) {
                if (e.ChangedButton==MouseButton.Middle)
                {
                    lastPressed=null;
                    e.Handled=true;
                    ClosePage(page);
                    return;
                }
                if (e.ChangedButton!=MouseButton.Left || close.IsMouseOver) return;
                if (e.ClickCount==2 && lastPressed==page)
                {
                    lastPressed=null;
                    e.Handled=true;
                    ClosePage(page);
                    return;
                }
                lastPressed=page;
                tabStart=e.GetPosition(Window);
            };
            select.PreviewMouseMove+=delegate(object sender,MouseEventArgs e) {
                if (!select.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || lastPressed!=page) return;
                if (Math.Abs(e.GetPosition(Window).X-tabStart.X)<SystemParameters.MinimumHorizontalDragDistance) return;
                lastPressed=null;
                select.ReleaseMouseCapture();
                dragTab=page;
                try { DragDrop.DoDragDrop(select,new DataObject("QiyeTab",true),DragDropEffects.Move); }
                finally { dragTab=null; }
            };
            tab.DragOver+=delegate(object sender,DragEventArgs e) {
                if (dragTab==null) return;
                if (dragTab!=page) tab.Background=Pale;
                e.Effects=DragDropEffects.Move;
                e.Handled=true;
            };
            tab.DragLeave+=delegate { tab.Background=page==Active ? PanelBg : Brushes.Transparent; };
            tab.Drop+=delegate(object sender,DragEventArgs e) {
                if (dragTab==null) return;
                e.Handled=true;
                int destination=Pages.IndexOf(page);
                if (dragTab==page || destination<0 || !Pages.Remove(dragTab)) return;
                Pages.Insert(destination,dragTab);
                Select(dragTab);
            };
        }
        private double ComputeTabWidth(out double activeTabWidth, out bool compactInactive, out bool dotModeInactive, out bool iconOnlyInactive)
        {
            double hostW = Get<DockPanel>("TabStripHost").ActualWidth;
            if (hostW <= 0) hostW = Math.Max(420, Window.Width - 280);
            double avail = Math.Max(140, hostW - 64); // reserve room for + button and TabList chevron
            int n = Math.Max(1, Pages.Count);
            double gap = 3;
            double maxW = compactTabs ? 92 : 186;
            double perTab = Math.Floor((avail - n * gap) / n);

            if (perTab >= maxW)
            {
                activeTabWidth = compactTabs ? Math.Min(132, Math.Max(maxW, avail - (n - 1) * (maxW + gap) - gap)) : maxW;
                if (activeTabWidth > 132 && compactTabs) activeTabWidth = 132;
                if (!compactTabs) activeTabWidth = maxW;
                compactInactive = compactTabs;
                dotModeInactive = false;
                iconOnlyInactive = false;
                return maxW;
            }
            if (perTab >= 96 && !compactTabs)
            {
                activeTabWidth = perTab;
                compactInactive = false;
                dotModeInactive = false;
                iconOnlyInactive = false;
                return perTab;
            }
            // Chrome-style progressive shrinking: keep active tab wide & readable while shrinking inactive tabs!
            bool hasActive = Active != null && Pages.Contains(Active);
            if (hasActive && n > 1)
            {
                double desiredActive = Math.Min(148, Math.Max(perTab + 34, 122));
                double rest = Math.Floor((avail - desiredActive - n * gap) / (n - 1));
                if (rest < 40)
                {
                    desiredActive = Math.Min(122, Math.Max(perTab + 24, 108));
                    rest = Math.Floor((avail - desiredActive - n * gap) / (n - 1));
                }
                if (rest >= 34)
                {
                    activeTabWidth = desiredActive;
                    compactInactive = rest < 96;
                    dotModeInactive = rest < 62 && rest >= 40;
                    iconOnlyInactive = rest < 40;
                    return rest;
                }
            }
            double floorW = Math.Max(34, perTab);
            activeTabWidth = Math.Max(floorW, Math.Min(116, avail));
            compactInactive = floorW < 96;
            dotModeInactive = floorW < 62 && floorW >= 40;
            iconOnlyInactive = floorW < 40;
            return floorW;
        }

        private void RenderTabs()
        {
            tabs.Children.Clear();
            if (Pages.Count == 0) return;
            double activeW;
            bool compactInactive, dotModeInactive, iconOnlyInactive;
            double inactiveW = ComputeTabWidth(out activeW, out compactInactive, out dotModeInactive, out iconOnlyInactive);

            for (int idx = 0; idx < Pages.Count; idx++)
            {
                var p = Pages[idx];
                bool active = p == Active;
                bool nextActive = idx + 1 < Pages.Count && Pages[idx + 1] == Active;
                double w = active ? activeW : inactiveW;
                bool iconOnly = !active && iconOnlyInactive;
                bool dotMode = !active && dotModeInactive;
                bool hoverClose = !active && compactInactive;
                string caption = Caption(p);
                string tip = p.IsBlank ? I18n.T("top.newTab") : (caption + "\n" + p.Current);

                var tab = new Border {
                    Width = w,
                    Background = active ? PanelBg : Brushes.Transparent,
                    BorderBrush = active ? CardBorder : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(3,0,0,0),
                    CornerRadius = new CornerRadius(9),
                    Height = 32,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = tip
                };
                if (active)
                {
                    tab.Effect = new DropShadowEffect {
                        Color = (Color)ColorConverter.ConvertFromString("#1E3A5F"),
                        BlurRadius = 9, ShadowDepth = 1, Direction = 270, Opacity = darkTheme ? 0.25 : 0.08
                    };
                }
                var grid = new Grid();
                var dock = new DockPanel { LastChildFill = true };

                var close = Make("Glyph", "\uE711", delegate { ClosePage(p); }, I18n.T("menu.closeTabTip"));
                close.FontSize = 9;
                close.Width = 20;
                close.Height = 20;
                close.Margin = new Thickness(0,0,4,0);
                close.Opacity = active ? 0.78 : 0.55;
                if (hoverClose) close.Visibility = Visibility.Collapsed;
                DockPanel.SetDock(close, Dock.Right);
                dock.Children.Add(close);

                var contentRow = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
                FrameworkElement glyphEl;
                if (p.IsBlank)
                {
                    glyphEl = new TextBlock {
                        FontFamily = IconFont, Text = "\uE734", FontSize = dotMode ? 10 : 11.5,
                        Foreground = active ? Teal : Muted, VerticalAlignment = VerticalAlignment.Center
                    };
                }
                else
                {
                    var t = CardTones[ToneIndex(p.Current)];
                    int off = darkTheme ? 3 : 0;
                    if (dotMode)
                    {
                        glyphEl = new Border {
                            Width = 6.5, Height = 6.5, CornerRadius = new CornerRadius(3.5),
                            Background = ColorOf(t[off + 1]), VerticalAlignment = VerticalAlignment.Center
                        };
                    }
                    else
                    {
                        glyphEl = (FrameworkElement)FolderVector(13, ColorOf(t[off + 1]), ColorOf(t[off + 2]));
                    }
                }
                glyphEl.Margin = iconOnly ? new Thickness(0) : (dotMode ? new Thickness(0,0,4,0) : (hoverClose ? new Thickness(0,0,4,0) : new Thickness(0,0,6,0)));
                if (!iconOnly) DockPanel.SetDock(glyphEl, Dock.Left);
                contentRow.Children.Add(glyphEl);

                if (!iconOnly)
                {
                    var name = Label(caption, dotMode ? 11.5 : 12, active ? Ink : InkSoft);
                    name.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                    contentRow.Children.Add(name);
                }

                var select = Make("TabHit", contentRow, delegate { if (p != Active) Select(p); }, tip);
                select.Height = 30;
                select.HorizontalContentAlignment = iconOnly ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
                select.Padding = iconOnly ? new Thickness(2,0,2,0) : (dotMode ? new Thickness(5,0,3,0) : (hoverClose ? new Thickness(6,0,3,0) : new Thickness(8,0,4,0)));
                dock.Children.Add(select);

                if (!active)
                {
                    tab.MouseEnter += delegate {
                        tab.Background = (Brush)Window.Resources["HoverBg"];
                        if (hoverClose && !iconOnly && !dotMode) close.Visibility = Visibility.Visible;
                    };
                    tab.MouseLeave += delegate {
                        tab.Background = Brushes.Transparent;
                        if (hoverClose && !iconOnly && !dotMode) close.Visibility = Visibility.Collapsed;
                    };
                }

                grid.Children.Add(dock);
                if (active)
                {
                    grid.Children.Add(new Border {
                        Height = 2.5, CornerRadius = new CornerRadius(1.5),
                        Margin = new Thickness(10,0,10,0),
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Background = (Brush)Window.Resources["BrandGrad"],
                        IsHitTestVisible = false
                    });
                }
                else if (idx + 1 < Pages.Count && !nextActive)
                {
                    grid.Children.Add(new Border {
                        Width = 1, Height = 14, HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,-2,0),
                        Background = (Brush)Window.Resources["Hairline"],
                        IsHitTestVisible = false
                    });
                }
                tab.Child = grid;
                BindTab(tab, select, close, p);
                tabs.Children.Add(tab);
                if (active) tab.Loaded += delegate { tab.BringIntoView(); };
            }
        }
        private void TabList()
        {
            var menu=Menu();
            foreach (var page in Pages)
            {
                var item=MenuItem(menu,Caption(page),delegate { Select(page); });
                item.IsChecked=page==Active;
                item.ToolTip=page.IsBlank ? I18n.T("top.newTab") : page.Current;
            }
            Popup(Get<Button>("TabList"),menu);
        }
        private bool Shortcut(Key key,ModifierKeys mods)
        {
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.T) { Reopen(); return true; }
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.B) { ToggleCompact(); return true; }
            if (mods==ModifierKeys.Control && key==Key.T) { OpenNewTab(); return true; }
            if (mods==ModifierKeys.Control && key==Key.K)
            {
                if (Compact) ToggleCompact();
                if (Active != null && !Active.IsBlank) Select(null);
                search.Focus();
                search.SelectAll();
                return true;
            }
            if (Compact) return false;
            if (mods==ModifierKeys.Control && key==Key.B) { ToggleSidebar(); return true; }
            if (mods==ModifierKeys.Control && key>=Key.D1 && key<=Key.D9 && Pages.Count>0)
            {
                int index=key==Key.D9 ? Pages.Count-1 : (int)key-(int)Key.D1;
                if (index<Pages.Count) Select(Pages[index]);
                return true;
            }
            if ((mods==ModifierKeys.Control || mods==(ModifierKeys.Control|ModifierKeys.Shift)) && key==Key.Tab && Pages.Count>0)
            {
                int now=Active==null ? 0 : Pages.IndexOf(Active)+1;
                int count=Pages.Count+1;
                int next=(now+count+(mods==ModifierKeys.Control ? 1 : -1))%count;
                Select(next==0 ? null : Pages[next-1]);
                return true;
            }
            if (mods==ModifierKeys.Control && key==Key.D) { CurrentFavorite(); return true; }
            if (Active==null) return false;
            if (mods==ModifierKeys.Control && key==Key.W) { ClosePage(Active); return true; }
            if (Active.IsBlank) return false;
            if (mods==ModifierKeys.None && key==Key.Back) { Active.Backspace(); return true; }
            if (mods==ModifierKeys.Control && key==Key.L) { BeginEditAddress(); return true; }
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.C) { CopyPath(Active.Current); return true; }
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.E) { OpenExternal(Active.Current); return true; }
            if (mods==ModifierKeys.Alt && key==Key.Up) { Parent(); return true; }
            if (mods==ModifierKeys.Alt && key==Key.Left) { Active.Travel(true); return true; }
            if (mods==ModifierKeys.Alt && key==Key.Right) { Active.Travel(false); return true; }
            if (mods==ModifierKeys.None && key==Key.F5) { Active.RefreshView(); return true; }
            return false;
        }
        private void NativeKeys(ref MSG message,ref bool handled)
        {
            if (handled || Active==null || Active.IsBlank || Compact || !Window.IsEnabled) return;
            if ((message.message==0x020B || message.message==0x020C) && Active.OwnsHandle(message.hwnd))
            {
                int button=(int)((message.wParam.ToInt64()>>16)&0xFFFF);
                if (button==1 || button==2)
                {
                    if (message.message==0x020B)
                        Guard(delegate { Active.Travel(button==1); });
                    handled=true;
                }
                return;
            }
            if (!Active.HasNativeFocus) return;
            if (message.message!=0x100 && message.message!=0x104) return;
            Key key=KeyInterop.KeyFromVirtualKey(message.wParam.ToInt32());
            // Explorer hosts the rename editor in a child window. Let it receive editing keys.
            if (key==Key.Back && !Active.HasFileListFocus) return;
            try
            {
                if (Shortcut(key,Keyboard.Modifiers)) { handled=true; return; }
                if (Active!=null && !Active.IsBlank) handled=Active.Translate(ref message);
            }
            catch (Exception ex) { MessageBox.Show(Window,ex.Message,I18n.T("app.shortName")); }
        }
    }
}
