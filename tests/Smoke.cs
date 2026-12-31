using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Qiye
{
    internal static class Smoke
    {
        [DllImport("ole32.dll")] private static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32.dll")] private static extern void OleUninitialize();
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr p, EnumProc cb, IntPtr l);
        private delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderViewSmoke
        {
            int GetCurrentViewMode(out uint mode);
            int SetCurrentViewMode(uint mode);
            int GetFolder(ref Guid riid, out IntPtr ppv);
            int Item(int index, out IntPtr ppidl);
            int ItemCount(uint flags, out int count);
        }
        private static int ClickFirstFileAndCountSelected(ShellPane pane)
        {
            IntPtr dui = IntPtr.Zero;
            EnumChildWindows(pane.Handle, delegate(IntPtr h, IntPtr l) {
                var sb = new System.Text.StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == "DirectUIHWND" && IsWindowVisible(h)) { dui = h; return false; }
                return true;
            }, IntPtr.Zero);
            if (dui == IntPtr.Zero) return -1;
            var bf = typeof(ShellPane).GetField("browser", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var eb = (IExplorerBrowser)bf.GetValue(pane);
            Guid iid = typeof(IShellView).GUID;
            IShellView sv;
            eb.GetCurrentView(ref iid, out sv);
            try
            {
                var fv = (IFolderViewSmoke)sv;
                for (int y = 40; y <= 140; y += 16)
                {
                    IntPtr lp = new IntPtr((y << 16) | 120);
                    SendMessage(dui, 0x0200, IntPtr.Zero, lp);
                    SendMessage(dui, 0x0201, new IntPtr(1), lp);
                    SendMessage(dui, 0x0202, IntPtr.Zero, lp);
                    int sel = 0;
                    fv.ItemCount(1, out sel);
                    if (sel > 0) return sel;
                }
                return 0;
            }
            finally { Marshal.ReleaseComObject(sv); }
        }
        private static Desk desk;
        private static string sample;
        private static int result=1;

        private static void Expect(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Failed: " + name);
            Console.WriteLine("OK  " + name);
        }

        private static async Task Until(Func<bool> ready, string name)
        {
            for (int i=0; i<150 && !ready(); i++) await Task.Delay(70);
            Expect(ready(),name);
        }

        private static string PathOf(TreeViewItem item)
        {
            if (item==null) return null;
            return ((FrameworkElement)item.Header).ToolTip as string;
        }

        private static TreeViewItem Selected()
        {
            return desk.Get<TreeView>("Folders").SelectedItem as TreeViewItem;
        }

        private static void Click(string name)
        {
            desk.Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void ClickFolder(TreeViewItem item,MouseButton button)
        {
            var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,button);
            e.RoutedEvent=Mouse.MouseDownEvent;
            ((FrameworkElement)item.Header).RaiseEvent(e);
        }

        private static bool PressBackspace(UIElement target)
        {
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(desk.Window),
                                     Environment.TickCount,Key.Back) { RoutedEvent=Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(key);
            return key.Handled;
        }

        private static async Task Run()
        {
            var lib=desk.Library;
            Expect(lib.Items.Count==0,"empty initial profile");
            Expect(I18n.Current=="en" && desk.Window.Title=="SuperEx · Super Explorer" &&
                   desk.Get<TextBlock>("HomeTitle").Text=="My Favorites" &&
                   desk.Get<Button>("TreeSwitch").ToolTip.ToString().IndexOf("folder tree",StringComparison.OrdinalIgnoreCase)>=0,"default English SuperEx UI");
            desk.SetLanguage("zh-CN");
            Expect(I18n.Current=="zh-CN" && desk.Window.Title=="栖页 · 文件夹收藏" &&
                   desk.Get<TextBlock>("HomeTitle").Text=="我的收藏" &&
                   File.ReadAllText(Path.Combine(lib.Profile,"lang.txt")).Trim()=="zh-CN","live switch to zh-CN");
            desk.SetLanguage("zh-TW");
            Expect(I18n.Current=="zh-TW" && desk.Window.Title=="棲頁 · 資料夾收藏","live switch to zh-TW");
            desk.SetLanguage("ja");
            Expect(I18n.Current=="ja" && desk.Window.Title=="SuperEx · フォルダエクスプローラー" &&
                   desk.Get<TextBlock>("HomeTitle").Text=="お気に入り","live switch to ja");
            desk.SetLanguage("en");
            Expect(I18n.Current=="en" && desk.Window.Title=="SuperEx · Super Explorer","live switch back to en");
            Expect(!desk.DarkTheme && desk.HotkeyMode=="ctrl+e+win+e","default light theme and ctrl+e+win+e dual hotkey");
            using (var hookTest = new WinEHookHost(delegate { }))
            {
                Expect(hookTest.Start() && hookTest.IsInstalled,"dedicated Win+E hook thread starts cleanly");
                hookTest.RequestRehook();
                await Task.Delay(80);
                Expect(hookTest.IsInstalled,"dedicated Win+E hook thread rehooks cleanly");
            }
            Expect(desk.CloseToTray,"minimize to tray enabled by default");
            desk.SetCloseToTray(false);
            Expect(!desk.CloseToTray && File.ReadAllText(Path.Combine(lib.Profile,"tray.txt")).Trim()=="off","tray setting persists");
            desk.SetCloseToTray(true);
            desk.SetTheme(true);
            Expect(desk.DarkTheme && File.ReadAllText(Path.Combine(lib.Profile,"theme.txt")).Trim()=="dark","switch to dark theme");
            desk.SetTheme(false);
            Expect(!desk.DarkTheme && File.ReadAllText(Path.Combine(lib.Profile,"theme.txt")).Trim()=="light","switch back to light theme");
            desk.SetGlobalHotkey("alt+e");
            Expect(desk.HotkeyMode=="alt+e" && File.ReadAllText(Path.Combine(lib.Profile,"hotkey.txt")).Trim()=="alt+e","set global hotkey mode");
            desk.SetGlobalHotkey("ctrl+e+win+e");
            var a=Directory.CreateDirectory(Path.Combine(sample,"Examples","Alpha")).FullName;
            var b=Directory.CreateDirectory(Path.Combine(a,"Beta")).FullName;
            var c=Directory.CreateDirectory(Path.Combine(b,"Gamma")).FullName;
            var sortRoot=Directory.CreateDirectory(Path.Combine(sample,"SortCheck")).FullName;
            Directory.CreateDirectory(Path.Combine(sortRoot,"Item 10"));
            Directory.CreateDirectory(Path.Combine(sortRoot,"Item 2"));
            Directory.CreateDirectory(Path.Combine(sortRoot,"Item 1"));
            var hiddenDir=Directory.CreateDirectory(Path.Combine(sortRoot,"HiddenSecret")).FullName;
            File.SetAttributes(hiddenDir, File.GetAttributes(hiddenDir) | FileAttributes.Hidden);
            var items=new[] {a,b,c}.Select(p=>new Favorite {name=Library.ShortName(p),path=p}).ToList();
            lib.Commit(items);
            desk.Move(items[0],2);
            Expect(new Library(lib.Profile).Items[2].path==a,"favorites persist in order");
            Expect(desk.Get<TreeView>("Folders").Items.Count>=2,"sidebar roots");
            var computer=(TreeViewItem)desk.Get<TreeView>("Folders").Items[1];
            await Until(()=>computer.Items.OfType<TreeViewItem>().Any(x=>{
                var row=x.Header as DockPanel;
                var tb=row!=null && row.Children.Count>1 ? row.Children[1] as TextBlock : null;
                return tb!=null && tb.Text.IndexOf(':')>=0 && !tb.Text.EndsWith("\\");
            }),"async drive volume labels on startup");
            Expect(desk.Get<Image>("Logo").ActualWidth==20 &&
                   desk.Get<Button>("HomeTab").TranslatePoint(new Point(),desk.Window).X<=40,"compact brand");
            var width=desk.Get<ColumnDefinition>("SideWidth");
            width.Width=new GridLength(255);
            desk.Window.UpdateLayout();
            desk.Get<GridSplitter>("SideSplit").RaiseEvent(new DragCompletedEventArgs(31,0,false)
                { RoutedEvent=Thumb.DragCompletedEvent });
            Expect(File.ReadAllLines(Path.Combine(lib.Profile,"sidebar.txt"))[1]=="255","remember width");
            desk.Open(a);
            await Until(()=>desk.Active.Ready && PathOf(Selected())==a,"native tab and selected path");
            Expect(!desk.Get<Button>("Back").IsEnabled && !desk.Get<Button>("Forward").IsEnabled,"initial nav buttons disabled");
            var first=Selected();
            first.IsExpanded=true;
            await Until(()=>first.Items.OfType<TreeViewItem>().Any(x=>PathOf(x)==b),"expand folder");
            var child=first.Items.OfType<TreeViewItem>().Single(x=>PathOf(x)==b);
            ClickFolder(child,MouseButton.Left);
            await Until(()=>desk.Pages.Count==1 && desk.Active.Current==b && PathOf(Selected())==b,"navigate in place");
            Expect(desk.Get<Button>("Back").IsEnabled && !desk.Get<Button>("Forward").IsEnabled,"back enabled after visit");
            Click("Back");
            await Until(()=>desk.Active.Current==a && PathOf(Selected())==a,"history sync");
            Expect(!desk.Get<Button>("Back").IsEnabled && desk.Get<Button>("Forward").IsEnabled,"forward enabled after back");
            desk.Active.Navigate(c);
            await Until(()=>desk.Active.Current==c && PathOf(Selected())==c,"jump across levels");
            Expect(desk.Get<Button>("Back").IsEnabled && !desk.Get<Button>("Forward").IsEnabled,"forward cleared on new visit");
            PressBackspace(desk.Get<TextBox>("Address"));
            await Task.Delay(150);
            Expect(desk.Active.Current==c,"no navigation while editing the address");
            Expect(PressBackspace(desk.Get<TreeView>("Folders")),"Backspace from sidebar");
            await Until(()=>desk.Active.Current==a && PathOf(Selected())==a,"return to previous directory");
            Click("Forward");
            await Until(()=>desk.Active.Current==c,"forward after Backspace");
            desk.Active.Backspace();
            await Until(()=>desk.Active.Current==a,"back from forward");
            ClickFolder(child,MouseButton.Middle);
            await Until(()=>desk.Pages.Count==2 && desk.Active.Ready && desk.Active.Current==b,"open child in second tab");
            desk.Open(c);
            await Until(()=>desk.Active.Ready && PathOf(Selected())==c,"expand ancestors on tab open");
            desk.Active.Backspace();
            await Until(()=>desk.Active.Current==b && PathOf(Selected())==b,"new tab goes to parent");
            desk.Active.Backspace();
            await Until(()=>desk.Active.Current==a && PathOf(Selected())==a,"up twice without bouncing");
            desk.Active.Navigate(c);
            await Until(()=>desk.Active.Current==c && PathOf(Selected())==c,"normal navigation after moving up");
            desk.Select(desk.Pages[0]);
            desk.Select(desk.Pages[1]);
            await Until(()=>PathOf(Selected())==b,"switch tabs");
            Click("TreeSwitch");
            desk.Window.UpdateLayout();
            Expect(desk.Get<ColumnDefinition>("SideWidth").ActualWidth==0 &&
                   desk.Get<Border>("Sidebar").Visibility==Visibility.Collapsed,"hide and reclaim space");
            desk.Select(desk.Pages[2]);
            Click("TreeSwitch");
            await Until(()=>PathOf(Selected())==c,"restore and follow active tab");
            Expect(width.Width.Value==255,"width survives hiding");
            var current=Selected();
            current.IsExpanded=true;
            await Until(()=>current.Items.Count==0,"empty leaf");
            var newChild=Directory.CreateDirectory(Path.Combine(c,"New child")).FullName;
            Click("TreeReload");
            await Until(()=>PathOf(Selected())==c && Selected()!=current,"refresh active path");
            var reloaded=Selected();
            reloaded.IsExpanded=true;
            await Until(()=>reloaded.Items.OfType<TreeViewItem>().Any(x=>PathOf(x)==newChild),"refresh new subfolder");
            desk.Open(sortRoot);
            await Until(()=>desk.Active.Ready && PathOf(Selected())==sortRoot,"open sort check folder");
            var sortNode=Selected();
            sortNode.IsExpanded=true;
            await Until(()=>sortNode.Items.OfType<TreeViewItem>().Count()==3,"filter hidden and load 3 children");
            var names=sortNode.Items.OfType<TreeViewItem>().Select(x=>Path.GetFileName(PathOf(x))).ToArray();
            Expect(names[0]=="Item 1" && names[1]=="Item 2" && names[2]=="Item 10","natural sort order and hide hidden folder");
            desk.ToggleCompact();
            Expect(!desk.Get<Grid>("Workspace").IsVisible,"compact strip");
            desk.ToggleCompact();
            await Until(()=>PathOf(Selected())==sortRoot,"return to browser");
            foreach (var page in desk.Pages.ToArray()) desk.ClosePage(page);
            Expect(desk.Active==null && desk.Get<Grid>("Home").IsVisible,"close to favorites");
            var firstCard=(Button)((Grid)desk.Get<WrapPanel>("Cards").Children[0]).Children[0];
            var mid=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Middle)
                { RoutedEvent=UIElement.PreviewMouseDownEvent };
            firstCard.RaiseEvent(mid);
            await Until(()=>desk.Pages.Count==1 && desk.Active!=null && desk.Active.Ready,"middle click favorite opens tab");
            Expect(desk.Get<StackPanel>("BreadcrumbBar").Children.Count>0,"breadcrumb segments rendered");
            Expect(ClickFirstFileAndCountSelected(desk.Active)>=1,"click selects file in light Explorer view");
            desk.SetTheme(true);
            await Until(()=>desk.Active!=null && desk.Active.Ready,"native Explorer recreates cleanly in dark mode");
            Expect(ClickFirstFileAndCountSelected(desk.Active)>=1,"click selects file in dark Explorer view");
            desk.SetTheme(false);
            await Until(()=>desk.Active!=null && desk.Active.Ready,"native Explorer recreates cleanly back in light mode");
            Expect(ClickFirstFileAndCountSelected(desk.Active)>=1,"click selects file after returning to light mode");
            desk.OpenNewTab();
            Expect(desk.Pages.Count==2 && desk.Active.IsBlank && desk.Get<Grid>("Home").IsVisible,"new tab opens blank command home");
            desk.Open(b);
            await Until(()=>desk.Pages.Count==2 && !desk.Active.IsBlank && desk.Active.Current==b && desk.Active.Ready,"open folder fills blank new tab in place");
            Expect(desk.Get<Border>("Bar").Visibility==Visibility.Collapsed,"favorites bar hidden by default to maximize space");
            desk.ToggleFavBar();
            Expect(desk.Get<Border>("Bar").Visibility==Visibility.Visible && File.ReadAllText(Path.Combine(lib.Profile,"favbar.txt")).Trim()=="visible","show favorites bar persists");
            desk.ToggleFavBar();
            Expect(desk.Get<Border>("Bar").Visibility==Visibility.Collapsed && File.ReadAllText(Path.Combine(lib.Profile,"favbar.txt")).Trim()=="hidden","hide favorites bar persists");
            desk.ToggleCompactTabs();
            Expect(File.ReadAllText(Path.Combine(lib.Profile,"tabmode.txt")).Trim()=="compact","compact tabs mode persists");
            var compactWidths=desk.Get<StackPanel>("Tabs").Children.OfType<Border>().Select(tb=>tb.Width).ToList();
            Expect(compactWidths.Count==2 && compactWidths[0]<=96,"compact tabs mode shrinks inactive tabs");
            desk.ToggleCompactTabs();
            var manyTabs=new System.Collections.Generic.List<ShellPane>();
            for (int ti=0; ti<14; ti++)
            {
                var td=Directory.CreateDirectory(Path.Combine(sample,"ManyTab-"+ti)).FullName;
                desk.Open(td);
                manyTabs.Add(desk.Active);
            }
            desk.Window.UpdateLayout();
            var tabBorders=desk.Get<StackPanel>("Tabs").Children.OfType<Border>().ToList();
            Expect(tabBorders.Count==16 && tabBorders.All(tb=>tb.Width<=152 && tb.Width>=34),"adaptive shrinking 16 tabs fit cleanly");
            Expect(tabBorders[tabBorders.Count-1].Width>=108 && tabBorders[tabBorders.Count-1].Width>tabBorders[0].Width,"active tab preserves full readable width");
            foreach (var mt in manyTabs) desk.ClosePage(mt);
            desk.Select(desk.Pages[1]);
            await Until(()=>desk.Active!=null && desk.Active.Current==b && desk.Active.Ready,"restore to tab b after many-tab check");
            // Verify real-time auto-refresh without F5 (file creation + expanded sidebar tree subfolder sync)
            await Until(()=>Selected()!=null && Library.Same(PathOf(Selected()), b),"sidebar follows tab b before auto-refresh test");
            var bNode = Selected();
            bNode.IsExpanded = true;
            await Task.Delay(300);
            int beforeAutoCount = desk.Active.AutoRefreshCount;
            File.WriteAllText(Path.Combine(b, "AutoRefreshProbe.txt"), "hello-v144");
            Directory.CreateDirectory(Path.Combine(b, "AutoCreatedChild"));
            await Until(()=>desk.Active.AutoRefreshCount > beforeAutoCount,"auto-refresh triggers on external file creation without F5");
            await Until(()=>{
                var selNode = Selected();
                return selNode != null && selNode.Items.OfType<TreeViewItem>().Any(x => String.Equals(Path.GetFileName(PathOf(x)), "AutoCreatedChild", StringComparison.OrdinalIgnoreCase));
            },"sidebar tree syncs externally created subfolder automatically");
            var crumbBtns=desk.Get<StackPanel>("BreadcrumbBar").Children.OfType<Button>().ToList();
            Expect(crumbBtns.Count>=2,"breadcrumb has ancestor button");
            crumbBtns[crumbBtns.Count-2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>desk.Active.Current==a,"breadcrumb click navigates to ancestor");
            foreach (var page in desk.Pages.ToArray()) desk.ClosePage(page);
            var tempTab=Directory.CreateDirectory(Path.Combine(sample,"TempTab")).FullName;
            desk.Open(tempTab);
            desk.Open(b);
            desk.Open(c);
            desk.OpenNewTab();
            desk.Select(desk.Pages[1]);
            await Until(()=>desk.Pages.Count==4 && desk.Active.Current==b && desk.Active.Ready,"prepare session tabs with blank tab");
            Click("TreeSwitch");
            Expect(File.ReadAllLines(Path.Combine(lib.Profile,"sidebar.txt"))[0]=="hidden","remember visibility");
        }

        private static async Task VerifyPersistence(string profile, string b, string c)
        {
            var sessionPath=Path.Combine(profile,"session.txt");
            Expect(File.Exists(sessionPath),"session file saved on close");
            var saved=File.ReadAllLines(sessionPath);
            Expect(saved.Length==5 && saved[0]=="auto" && saved[1]=="1","session format and selected index");
            var tempDir = Path.Combine(sample,"TempTab");
            for (int r=0; r<8 && Directory.Exists(tempDir); r++)
            {
                bool failed = false;
                try { Directory.Delete(tempDir, true); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                if (failed) await Task.Delay(80);
            }
            var area=SystemParameters.WorkArea;
            var inv=System.Globalization.CultureInfo.InvariantCulture;
            File.WriteAllLines(Path.Combine(profile,"window.txt"), new[] {
                (area.Left+40).ToString(inv), (area.Top+40).ToString(inv), "920", "540", "0"
            });
            File.WriteAllText(Path.Combine(profile,"last-view.txt"), "pinned-strip");

            var compactDesk=new Desk(new Library(profile)) { EnableGlobalHotkey=false, EnableTray=false };
            compactDesk.Window.ShowActivated=false;
            compactDesk.Window.ShowInTaskbar=false;
            compactDesk.Window.Opacity=0;
            var tcsCompact=new TaskCompletionSource<bool>();
            compactDesk.Window.ContentRendered+=delegate { tcsCompact.TrySetResult(true); };
            compactDesk.Window.Show();
            await tcsCompact.Task;
            await Task.Delay(80);
            Expect(compactDesk.Compact,"started in compact strip");
            compactDesk.Window.Close();
            Expect(File.ReadAllLines(sessionPath).Length==5,"compact restart preserves saved session");

            File.WriteAllText(Path.Combine(profile,"last-view.txt"), "home");
            File.WriteAllText(Path.Combine(profile,"lang.txt"), "zh-CN");
            File.WriteAllText(Path.Combine(profile,"theme.txt"), "dark");
            File.WriteAllText(Path.Combine(profile,"hotkey.txt"), "alt+e");
            File.WriteAllText(Path.Combine(profile,"tray.txt"), "off");
            var restoredDesk=new Desk(new Library(profile)) { EnableGlobalHotkey=false, EnableTray=false };
            restoredDesk.Window.ShowActivated=false;
            restoredDesk.Window.ShowInTaskbar=false;
            restoredDesk.Window.Opacity=0;
            Expect(I18n.Current=="zh-CN" && restoredDesk.Get<TextBlock>("HomeTitle").Text=="我的收藏","restore persisted language");
            Expect(restoredDesk.DarkTheme && restoredDesk.HotkeyMode=="alt+e" && !restoredDesk.CloseToTray,"restore persisted theme, hotkey, and tray");
            Expect(Math.Abs(restoredDesk.Window.Width-920)<1 && Math.Abs(restoredDesk.Window.Height-540)<1,"restore saved window bounds");
            var tcsRestore=new TaskCompletionSource<bool>();
            restoredDesk.Window.ContentRendered+=delegate { tcsRestore.TrySetResult(true); };
            restoredDesk.Window.Show();
            await tcsRestore.Task;
            await Until(()=>restoredDesk.Pages.Count==2 && restoredDesk.Active!=null &&
                            restoredDesk.Active.Current==b && restoredDesk.Active.Ready,
                        "async session restore skips missing and preserves selected tab");
            Expect(restoredDesk.Pages[1].Current==c,"second restored tab matches");
            restoredDesk.Window.Close();
        }

        [STAThread]
        private static int Main()
        {
            OleInitialize(IntPtr.Zero);
            try
            {
                sample=Path.Combine(Path.GetTempPath(),"Qiye-test-"+Guid.NewGuid().ToString("N"));
                var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                desk=new Desk(new Library(Path.Combine(sample,"Profile"))) { EnableGlobalHotkey=false, EnableTray=false };
                desk.Window.ShowActivated=false;
                desk.Window.ShowInTaskbar=false;
                desk.Window.WindowStartupLocation=WindowStartupLocation.Manual;
                desk.Window.Left=-5000;
                desk.Window.Top=40;
                desk.Window.ContentRendered+=Start;
                app.Run(desk.Window);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally
            {
                OleUninitialize();
                if (sample!=null && Directory.Exists(sample))
                {
                    var temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                    var folder=new DirectoryInfo(sample);
                    if (folder.Parent.FullName.TrimEnd('\\')==temp && folder.Name.StartsWith("Qiye-test-"))
                        folder.Delete(true);
                }
            }
            return result;
        }

        private static async void Start(object sender,EventArgs e)
        {
            desk.Window.ContentRendered-=Start;
            try
            {
                await Run();
                var profile=desk.Library.Profile;
                var b=Path.Combine(sample,"Examples","Alpha","Beta");
                var c=Path.Combine(b,"Gamma");
                desk.Window.Close();
                await VerifyPersistence(profile,b,c);
                result=0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); if (desk!=null && desk.Window.IsVisible) desk.Window.Close(); }
            finally { Application.Current.Shutdown(); }
        }
    }
}
