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

        internal void Open(string path)
        {
            CheckFolder(path);
            var found=Pages.FirstOrDefault(p=>Library.Same(p.Current,path));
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
            page.Fault=delegate(string reason) {
                if (!Pages.Contains(page)) return;
                if (!page.Ready)
                {
                    CloseRange(Pages.IndexOf(page),1,null,false);
                    if (MessageBox.Show(Window,I18n.F("dlg.shellUnavailable",reason),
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
                closed.Add(removed.Select(p=>new ClosedTab {
                    Path=p.Current, Index=Pages.IndexOf(p), Selected=p==Active
                }).ToList());
                if (closed.Count>20) closed.RemoveAt(0);
            }
            bool activeRemoved=removed.Contains(Active);
            foreach (var page in removed)
            {
                Pages.Remove(page);
                page.Changed=null;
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
        private void UpdateAddress()
        {
            FollowFolder();
            if (Active==null) { Window.Title=I18n.T("app.title"); return; }
            Window.Title=Caption(Active)+"  ·  "+I18n.T("app.shortName");
            address.Text=Active.Current;
            var star=Get<Button>("Star");
            bool saved=Library.Find(Active.Current)!=null;
            star.Foreground=saved ? ColorOf("#DA901B") : Ink;
            star.Content=saved ? "\uE735" : "\uE734";
            star.ToolTip=saved ? I18n.T("nav.starEditTip") : I18n.T("nav.starAddTip");
            Get<Button>("Back").IsEnabled=Active.CanGoBack;
            Get<Button>("Forward").IsEnabled=Active.CanGoForward;
            Get<Button>("Up").IsEnabled=Directory.GetParent(Active.Current)!=null;
        }
        private void Parent()
        {
            var parent=Directory.GetParent(Active.Current);
            if (parent!=null) Active.Navigate(parent.FullName);
        }
        private ContextMenu TabMenu(ShellPane page)
        {
            var menu=Menu();
            int index=Pages.IndexOf(page);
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
            tab.DragLeave+=delegate { tab.Background=page==Active ? Brushes.White : Brushes.Transparent; };
            tab.Drop+=delegate(object sender,DragEventArgs e) {
                if (dragTab==null) return;
                e.Handled=true;
                int destination=Pages.IndexOf(page);
                if (dragTab==page || destination<0 || !Pages.Remove(dragTab)) return;
                Pages.Insert(destination,dragTab);
                Select(dragTab);
            };
        }
        private void RenderTabs()
        {
            tabs.Children.Clear();
            foreach (var p in Pages)
            {
                var tab=new Border {Background=p==Active ? Brushes.White : Brushes.Transparent,
                    Margin=new Thickness(4,0,0,0), CornerRadius=new CornerRadius(7), Height=33,VerticalAlignment=VerticalAlignment.Center};
                var row=new StackPanel {Orientation=Orientation.Horizontal};
                var name=Label(Caption(p),13,p==Active ? Teal : Ink);
                name.MaxWidth=134;
                name.FontWeight=FontWeights.SemiBold;
                var select=Make("Quiet",name,delegate { if (p!=Active) Select(p); }, p.Current);
                select.Height=33;
                select.Padding=new Thickness(10,2,7,2);
                row.Children.Add(select);
                var close=Make("Glyph","\uE711",delegate { ClosePage(p); },I18n.T("menu.closeTabTip"));
                close.FontSize=10;
                close.Width=23;
                close.Height=23;
                close.Margin=new Thickness(0,0,4,0);
                row.Children.Add(close);
                tab.Child=row;
                BindTab(tab,select,close,p);
                tabs.Children.Add(tab);
                if (Active==p) tab.Loaded+=delegate { tab.BringIntoView(); };
            }
        }
        private void TabList()
        {
            var menu=Menu();
            foreach (var page in Pages)
            {
                var item=MenuItem(menu,Caption(page),delegate { Select(page); });
                item.IsChecked=page==Active;
                item.ToolTip=page.Current;
            }
            Popup(Get<Button>("TabList"),menu);
        }
        private bool Shortcut(Key key,ModifierKeys mods)
        {
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.T) { Reopen(); return true; }
            if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && key==Key.B) { ToggleCompact(); return true; }
            if (mods==ModifierKeys.Control && (key==Key.K || key==Key.T))
            {
                if (Compact) ToggleCompact();
                Select(null);
                if (key==Key.T) search.Clear();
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
            if (mods==ModifierKeys.None && key==Key.Back) { Active.Backspace(); return true; }
            if (mods==ModifierKeys.Control && key==Key.W) { ClosePage(Active); return true; }
            if (mods==ModifierKeys.Control && key==Key.L) { address.Focus(); address.SelectAll(); return true; }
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
            if (handled || Active==null || Compact || !Window.IsEnabled) return;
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
                if (Active!=null) handled=Active.Translate(ref message);
            }
            catch (Exception ex) { MessageBox.Show(Window,ex.Message,I18n.T("app.shortName")); }
        }
    }
}
