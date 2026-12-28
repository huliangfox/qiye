using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("SuperEx · Super Explorer")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyProduct("SuperEx")]
[assembly: ComVisible(false)]

namespace Qiye
{
    static class Entry
    {
        [DllImport("ole32.dll")] static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32.dll")] static extern void OleUninitialize();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (var single = new Mutex(true, @"Local\QiyeFavorites_2051DE9C", out first))
            {
                if (!first)
                {
                    var me = Process.GetCurrentProcess();
                    foreach (var p in Process.GetProcessesByName(me.ProcessName))
                    {
                        if (p.Id == me.Id || p.SessionId != me.SessionId || p.MainWindowHandle == IntPtr.Zero) continue;
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                        break;
                    }
                    return;
                }
                int result = OleInitialize(IntPtr.Zero);
                try
                {
                    var app = new Application();
                    var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiyeFolders");
                    var ui = new Desk(new Library(profile));
                    int selected;
                    if (args.Length > 2 && args[0]=="--resume" && Int32.TryParse(args[1],out selected))
                    {
                        ui.HasResumeArgs = true;
                        ui.Window.Loaded += delegate { ui.Resume(args.Skip(2),selected); };
                    }
                    app.Run(ui.Window);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(I18n.F("app.startError", ex.GetBaseException().Message), I18n.T("app.shortName"));
                }
                finally { if (result >= 0) OleUninitialize(); }
            }
        }
    }

    internal sealed partial class Desk
    {
        internal readonly Window Window;
        internal readonly Library Library;
        internal readonly List<ShellPane> Pages = new List<ShellPane>();
        internal ShellPane Active;
        internal bool Compact;
        internal bool HasResumeArgs;
        private bool fullPin, miniPin = true;
        private bool maximizedFromStrip, startMaximized;
        private bool restoreSession = true, sessionPendingRestore, isClosed;
        private readonly string modeFile, windowFile, sessionFile;
        private Rect normalBounds;
        private WindowState normalState;
        private readonly BitmapImage folder = LoadImage("folder.png");
        private readonly TextBox search, address;
        private readonly StackPanel tabs;
        private readonly WrapPanel cards, strip;
        private readonly Grid host;
        private readonly DispatcherTimer resetStatus = new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
        private static readonly Brush Ink = ColorOf("#20353B"), Muted = ColorOf("#667C84");
        private static readonly Brush Teal = ColorOf("#08776E"), Pale = ColorOf("#D6EEE9");
        private static readonly FontFamily UiFont = new FontFamily("Segoe UI, Microsoft YaHei UI, Yu Gothic UI");

        static Brush ColorOf(string value)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }
        static BitmapImage LoadImage(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = stream;
                img.EndInit();
                img.Freeze();
                return img;
            }
        }
        internal T Get<T>(string name) where T:class { return (T)Window.FindName(name); }
        void Show(string name, bool visible)
        {
            Get<UIElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        void Click(string name, Action action)
        {
            Get<Button>(name).Click += delegate { Guard(action); };
        }
        void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(Window, ex.GetBaseException().Message, I18n.T("app.shortName"), MessageBoxButton.OK, MessageBoxImage.Information); }
        }
        void Status(string text)
        {
            resetStatus.Stop();
            Get<TextBlock>("Status").Text = text;
            resetStatus.Start();
        }
        void CopyPath(string path)
        {
            for (int i = 0; i < 3; i++)
            {
                try { Clipboard.SetDataObject(path, true); Status(I18n.T("status.copiedPath")); return; }
                catch (COMException) { Thread.Sleep(40); }
            }
            Clipboard.SetText(path);
            Status(I18n.T("status.copiedPath"));
        }
        Button Make(string style, object content, Action action, string tip)
        {
            var button = new Button { Style=(Style)Window.Resources[style],Content=content,ToolTip=tip };
            button.Click += delegate { Guard(action); };
            return button;
        }
        static TextBlock Label(string text, double size, Brush color)
        {
            return new TextBlock { Text=text, FontSize=size, Foreground=color, VerticalAlignment=VerticalAlignment.Center,
                                   TextTrimming=TextTrimming.CharacterEllipsis };
        }
        static MenuItem MenuItem(ContextMenu menu, string label, Action action)
        {
            var item = new MenuItem { Header=label, Padding=new Thickness(7,6,18,6) };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
            return item;
        }
        static ContextMenu Menu()
        {
            return new ContextMenu { FontFamily=UiFont, FontSize=13, Foreground=Ink };
        }
        static void Popup(Button anchor, ContextMenu menu)
        {
            menu.PlacementTarget = anchor;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        internal Desk(Library library)
        {
            Library = library;
            modeFile = Path.Combine(library.Profile,"last-view.txt");
            windowFile = Path.Combine(library.Profile,"window.txt");
            sessionFile = Path.Combine(library.Profile,"session.txt");
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window = (Window)XamlReader.Load(stream);
            search = Get<TextBox>("Search");
            address = Get<TextBox>("Address");
            cards = Get<WrapPanel>("Cards");
            strip = Get<WrapPanel>("Strip");
            tabs = Get<StackPanel>("Tabs");
            host = Get<Grid>("HostArea");
            Window.Icon = LoadImage("brand.png");
            Get<Image>("Logo").Source = Window.Icon;
            WindowChrome.SetWindowChrome(Window, new WindowChrome {
                CaptionHeight=43, GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false,
                ResizeBorderThickness=new Thickness(5), CornerRadius=new CornerRadius(0) });
            // Leave the gaps and the unused part of the tab strip as a native title bar.
            foreach (var name in new[] {"HomeTab","TabList","TreeSwitch","Compact","Pin","LangSwitch","More","Min","Max","Exit"})
                WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>(name),true);
            var area = SystemParameters.WorkArea;
            Window.Width = Math.Min(Window.Width, area.Width - 30);
            Window.Height = Math.Min(Window.Height, area.Height - 22);
            LoadWindowBounds();
            LoadSessionSetting();
            Window.StateChanged += delegate {
                bool max = Window.WindowState == WindowState.Maximized;
                Get<Grid>("Surface").Margin = max ? new Thickness(7) : new Thickness(0);
                Get<Button>("Max").Content = max ? "\uE923" : "\uE922";
                Get<Button>("Max").ToolTip = max ? I18n.T("top.restoreTip") : I18n.T("top.maxTip");
                if (max && Compact)
                {
                    maximizedFromStrip=true;
                    SetCompactView(false);
                }
                else if (maximizedFromStrip && Window.WindowState==WindowState.Normal)
                {
                    maximizedFromStrip=false;
                    SetCompactView(true);
                }
            };
            Click("Exit", Window.Close);
            Click("Min", delegate { Window.WindowState = WindowState.Minimized; });
            Click("Max", ToggleMax);
            Click("Pin", delegate {
                if (Compact) miniPin = !miniPin;
                else fullPin = !fullPin;
                SetPin();
            });
            Click("Compact", ToggleCompact);
            Click("LangSwitch", LanguageMenu);
            Click("More", Options);
            Click("HomeTab", delegate { Select(null); });
            Click("TabList", TabList);
            Click("Back", delegate { if (Active != null) Active.Travel(true); });
            Click("Forward", delegate { if (Active != null) Active.Travel(false); });
            Click("Up", delegate { if (Active != null) Parent(); });
            Click("Refresh", delegate { if (Active != null) Active.RefreshView(); });
            Click("Star", CurrentFavorite);
            Click("External", delegate { if (Active != null) OpenExternal(Active.Current); });
            Click("Clear", delegate { search.Clear(); search.Focus(); });
            Click("Add", delegate { Edit(null,null); });
            Click("Export", Export);
            Get<TextBlock>("Status").Text = I18n.T("tips.home");
            resetStatus.Tick += delegate { Get<TextBlock>("Status").Text = I18n.T("tips.home"); resetStatus.Stop(); };
            search.TextChanged += delegate {
                Show("Clear", search.Text.Length > 0);
                Show("Shortcut", search.Text.Length == 0);
                Show("Hint", search.Text.Length == 0);
                RenderCards();
                Get<ScrollViewer>("CardScroll").ScrollToTop();
            };
            search.GotKeyboardFocus += delegate { Get<Border>("SearchBorder").BorderBrush = Teal; };
            search.LostKeyboardFocus += delegate { Get<Border>("SearchBorder").BorderBrush = ColorOf("#D6E0E3"); };
            search.KeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Escape) search.Clear();
                if (e.Key == Key.Enter && cards.Children.Count != 0)
                {
                    var f = (Favorite)((FrameworkElement)cards.Children[0]).Tag;
                    Guard(delegate { Open(f.path); });
                    e.Handled = true;
                }
            };
            address.KeyDown += delegate(object s, KeyEventArgs e) {
                if (Active == null) return;
                if (e.Key == Key.Escape) address.Text = Active.Current;
                if (e.Key == Key.Enter)
                {
                    Guard(delegate {
                        string path = Library.Normalize(address.Text);
                        CheckFolder(path);
                        Active.Navigate(path);
                    });
                    e.Handled=true;
                }
            };
            cards.SizeChanged += delegate { SizeCards(); };
            strip.SizeChanged += delegate { SizeCompact(); };
            Get<ScrollViewer>("TabScroll").PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) {
                var scroll = (ScrollViewer)s;
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
                e.Handled=true;
            };
            Window.Drop += Drop;
            Window.DragOver += DragOver;
            Window.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e) {
                if (Active == null || Compact) return;
                if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; Guard(delegate { Active.Travel(true); }); }
                else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; Guard(delegate { Active.Travel(false); }); }
            };
            Window.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (!Window.IsEnabled) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key==Key.Back && (e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase ||
                                      (Active!=null && Active.HasNativeFocus))) return;
                Guard(delegate { e.Handled = Shortcut(key,Keyboard.Modifiers); });
            };
            ComponentDispatcher.ThreadFilterMessage += NativeKeys;
            Window.Loaded += delegate {
                bool enterCompact = false;
                if (File.Exists(modeFile))
                {
                    try
                    {
                        var mode = File.ReadAllText(modeFile);
                        if (mode=="strip" || mode=="pinned-strip")
                        {
                            miniPin=mode=="pinned-strip";
                            enterCompact = true;
                        }
                    }
                    catch (IOException) { Status(I18n.T("status.loadViewFailed")); }
                    catch (UnauthorizedAccessException) { Status(I18n.T("status.loadViewFailed")); }
                }
                if (enterCompact)
                {
                    ToggleCompact();
                    if (startMaximized) normalState = WindowState.Maximized;
                    if (!HasResumeArgs && restoreSession) sessionPendingRestore = true;
                }
                else
                {
                    if (startMaximized) Window.WindowState = WindowState.Maximized;
                    if (!HasResumeArgs && restoreSession) RestoreSession();
                }
            };
            Window.Closed += delegate {
                isClosed = true;
                SaveSidebar();
                SaveWindowBounds();
                SaveSession();
                ComponentDispatcher.ThreadFilterMessage -= NativeKeys;
                resetStatus.Stop();
                foreach (var p in Pages.ToArray()) p.Dispose();
                try
                {
                    var mode = Compact || maximizedFromStrip ? (miniPin ? "pinned-strip" : "strip") : "home";
                    File.WriteAllText(modeFile,mode);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            };
            ApplyStaticText();
            SetupSidebar();
            RenderFavorites();
            Select(null);
            if (Library.Notice != null) Status(Library.Notice);
        }

        internal void SetLanguage(string code)
        {
            I18n.Save(code, Library.Profile);
            ApplyStaticText();
            SetPin();
            DisplaySidebar();
            if (computer != null) ReloadFolders();
            RenderFavorites();
            UpdateAddress();
            Status(I18n.T("status.langSwitched"));
        }

        private void ApplyStaticText()
        {
            System.Windows.Automation.AutomationProperties.SetName(Get<Image>("Logo"), I18n.T("app.shortName"));
            Get<TextBlock>("TreeSwitchLabel").Text = I18n.T("top.tree");
            Get<Button>("Compact").ToolTip = I18n.T("top.compactTip");
            Get<TextBlock>("CompactLabel").Text = Compact ? I18n.T("top.expand") : I18n.T("top.compact");
            Get<Button>("LangSwitch").ToolTip = I18n.T("top.langTip");
            Get<Button>("More").ToolTip = I18n.T("top.moreTip");
            Get<Button>("Min").ToolTip = I18n.T("top.minTip");
            Get<Button>("Max").ToolTip = Window.WindowState == WindowState.Maximized ? I18n.T("top.restoreTip") : I18n.T("top.maxTip");
            Get<Button>("Exit").ToolTip = I18n.T("top.closeTip");
            Get<Button>("HomeTab").ToolTip = I18n.T("top.homeTip");
            Get<TextBlock>("HomeTabLabel").Text = I18n.T("top.home");
            Get<Button>("TabList").ToolTip = I18n.T("top.tabListTip");
            Get<TextBlock>("CompactHint").Text = I18n.T("top.compactHint");
            Get<Button>("Back").ToolTip = I18n.T("nav.backTip");
            Get<Button>("Forward").ToolTip = I18n.T("nav.forwardTip");
            Get<Button>("Up").ToolTip = I18n.T("nav.upTip");
            Get<Button>("Refresh").ToolTip = I18n.T("nav.refreshTip");
            Get<Button>("External").ToolTip = I18n.T("nav.explorerTip");
            Get<TextBlock>("ExternalLabel").Text = I18n.T("nav.explorer");
            address.ToolTip = I18n.T("nav.addressTip");
            Get<Button>("TreeReload").ToolTip = I18n.T("side.reloadTip");
            Get<Button>("Locate").ToolTip = I18n.T("side.locateTip");
            Get<TextBlock>("SidebarTitle").Text = I18n.T("side.title");
            Get<GridSplitter>("SideSplit").ToolTip = I18n.T("side.splitTip");
            Get<Button>("Add").ToolTip = I18n.T("home.addTip");
            Get<TextBlock>("AddLabel").Text = I18n.T("home.add");
            Get<Button>("Clear").ToolTip = I18n.T("home.clearTip");
            Get<TextBlock>("Hint").Text = I18n.T("home.searchHint");
            Get<TextBlock>("HomeTitle").Text = I18n.T("home.title");
            Get<TextBlock>("ExportLabel").Text = I18n.T("home.export");
            if (!resetStatus.IsEnabled) Get<TextBlock>("Status").Text = I18n.T("tips.home");
        }

        private void LanguageMenu()
        {
            var menu = Menu();
            foreach (var opt in I18n.Supported)
            {
                string code = opt.Code;
                var item = MenuItem(menu, opt.NativeName, delegate { Guard(delegate { SetLanguage(code); }); });
                item.IsChecked = String.Equals(I18n.Current, code, StringComparison.OrdinalIgnoreCase);
            }
            Popup(Get<Button>("LangSwitch"), menu);
        }

        private void ToggleMax()
        {
            Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        private void SetPin()
        {
            Window.Topmost = Compact ? miniPin : fullPin;
            var pin = Get<Button>("Pin");
            pin.ToolTip = Window.Topmost ? I18n.T("top.unpinTip") : I18n.T("top.pinTip");
            pin.Content = Window.Topmost ? "\uE77A" : "\uE718";
            pin.Background = Window.Topmost ? ColorOf("#BFE3DC") : Brushes.Transparent;
            pin.Foreground = Window.Topmost ? Teal : Ink;
        }
        private void SetCompactView(bool compact)
        {
            Compact=compact;
            Show("FullTitle", !Compact);
            Show("TreeSwitch", !Compact);
            Show("Workspace", !Compact);
            Show("CompactHint", Compact);
            Show("Max", !Compact);
            Get<Border>("TitleBand").Height = Compact ? 37 : 48;
            WindowChrome.GetWindowChrome(Window).CaptionHeight=Compact ? 32 : 43;
            Get<TextBlock>("CompactLabel").Text = Compact ? I18n.T("top.expand") : I18n.T("top.compact");
            SetPin();
            Layout();
            if (Compact) Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(SizeCompact));
        }
        internal void ToggleCompact()
        {
            if (maximizedFromStrip)
            {
                Window.WindowState=WindowState.Normal;
                return;
            }
            bool entering = !Compact;
            if (entering)
            {
                normalState = Window.WindowState;
                normalBounds = Window.RestoreBounds;
                if (normalState == WindowState.Normal)
                    normalBounds = new Rect(Window.Left, Window.Top, Window.ActualWidth, Window.ActualHeight);
                Window.WindowState = WindowState.Normal;
                Window.MinHeight=70;
                var area = SystemParameters.WorkArea;
                Window.Width = Math.Min(1500, area.Width-30);
                Window.Left = area.Left + (area.Width-Window.Width)/2;
                Window.Top = area.Top+7;
            }
            else
            {
                Window.MinHeight=380;
                Window.Width = normalBounds.Width;
                Window.Height = normalBounds.Height;
                Window.Left = normalBounds.Left;
                Window.Top = normalBounds.Top;
                Window.WindowState = normalState;
            }
            SetCompactView(entering);
            if (!entering && sessionPendingRestore)
            {
                sessionPendingRestore = false;
                if (Pages.Count == 0 && restoreSession) RestoreSession();
            }
        }
        private void SizeCompact()
        {
            if (Compact && strip.ActualHeight > 0)
                Window.Height = Get<Border>("TitleBand").ActualHeight + 10 + Math.Min(142,strip.ActualHeight);
        }
        void Layout()
        {
            bool browsing = Active != null && !Compact;
            Show("Home", Active == null && !Compact);
            Show("Navigation", browsing);
            Show("Bar", browsing || Compact);
            Show("HostArea", browsing);
            Show("TabList", Pages.Count > 0);
            var home = Get<Button>("HomeTab");
            home.Background = Active == null ? Brushes.White : Brushes.Transparent;
            home.Foreground = Active == null ? Teal : Ink;
            foreach (var p in Pages) p.Visibility = p==Active && browsing ? Visibility.Visible : Visibility.Collapsed;
            UpdateAddress();
        }
        private void Options()
        {
            var menu = Menu();
            if (closed.Count>0)
            {
                AddReopenItem(menu);
                menu.Items.Add(new Separator());
            }
            MenuItem(menu, I18n.T("menu.addFolder"), delegate { Guard(delegate { Edit(null,null); }); });
            MenuItem(menu, I18n.T("menu.openFavExternal"), delegate {
                var sub = Menu();
                foreach (var f in Library.Items)
                    MenuItem(sub,f.name,delegate { Guard(delegate { OpenExternal(f.path); }); });
                if (sub.Items.Count > 0) Popup(Get<Button>("More"), sub);
            });
            var resumeItem = MenuItem(menu, I18n.T("menu.restoreSession"), delegate {
                restoreSession = !restoreSession;
                if (!restoreSession) sessionPendingRestore = false;
                SaveSession();
                Status(restoreSession ? I18n.T("status.sessionOn") : I18n.T("status.sessionOff"));
            });
            resumeItem.IsChecked = restoreSession;
            var langRoot = new MenuItem { Header = I18n.T("menu.language"), Padding = new Thickness(7,6,18,6) };
            foreach (var opt in I18n.Supported)
            {
                string code = opt.Code;
                var sub = new MenuItem {
                    Header = opt.NativeName,
                    Padding = new Thickness(7,6,18,6),
                    IsChecked = String.Equals(I18n.Current, code, StringComparison.OrdinalIgnoreCase)
                };
                sub.Click += delegate { Guard(delegate { SetLanguage(code); }); };
                langRoot.Items.Add(sub);
            }
            menu.Items.Add(langRoot);
            menu.Items.Add(new Separator());
            MenuItem(menu, I18n.T("menu.exportJson"), delegate { Guard(Export); });
            MenuItem(menu, I18n.T("menu.importJson"), delegate { Guard(Import); });
            if (File.Exists(Library.Seed))
                MenuItem(menu, I18n.T("menu.recoverClover"),delegate { Guard(delegate { Merge(Library.Seed); }); });
            MenuItem(menu, I18n.T("menu.openDataDir"), delegate { Guard(delegate { OpenExternal(Library.Profile); }); });
            var backups=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"栖页收藏夹");
            if (Directory.Exists(backups))
                MenuItem(menu,I18n.T("menu.openBackupDir"), delegate { Guard(delegate { OpenExternal(backups); }); });
            Popup(Get<Button>("More"), menu);
        }
        private void Export()
        {
            var dlg = new SaveFileDialog { Title=I18n.T("dlg.exportTitle"), Filter=I18n.T("dlg.jsonFilter"),
                FileName=I18n.T("dlg.exportPrefix")+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json" };
            if (dlg.ShowDialog(Window)==true)
            {
                Library.Export(dlg.FileName);
                Status(I18n.F("status.exported", Library.Items.Count));
            }
        }
        private void Import()
        {
            var dlg = new OpenFileDialog { Title=I18n.T("dlg.importTitle"),Filter=I18n.T("dlg.jsonFilter") };
            if (dlg.ShowDialog(Window)==true) Merge(dlg.FileName);
        }
        private void Merge(string file)
        {
            var next = Library.Items.ToList();
            foreach (var item in Library.Read(file))
                if (!next.Any(f=>Library.Same(f.path,item.path))) next.Add(item);
            int count = next.Count - Library.Items.Count;
            if (count==0) { MessageBox.Show(Window,I18n.T("dlg.allBookmarked"),I18n.T("app.shortName")); return; }
            if (MessageBox.Show(Window,I18n.F("dlg.mergePrompt",count),I18n.T("dlg.mergeTitle"),
                MessageBoxButton.OKCancel,MessageBoxImage.Question) == MessageBoxResult.OK)
                Apply(next,I18n.F("status.merged",count));
        }
        private void LoadWindowBounds()
        {
            if (!File.Exists(windowFile)) return;
            try
            {
                var lines = File.ReadAllLines(windowFile);
                double left, top, width, height;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (lines.Length < 5 ||
                    !Double.TryParse(lines[0], System.Globalization.NumberStyles.Float, inv, out left) ||
                    !Double.TryParse(lines[1], System.Globalization.NumberStyles.Float, inv, out top) ||
                    !Double.TryParse(lines[2], System.Globalization.NumberStyles.Float, inv, out width) ||
                    !Double.TryParse(lines[3], System.Globalization.NumberStyles.Float, inv, out height)) return;
                if (width < Window.MinWidth || height < Window.MinHeight) return;
                var virtualRect = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (!virtualRect.IntersectsWith(new Rect(left, top, width, height))) return;
                Window.WindowStartupLocation = WindowStartupLocation.Manual;
                Window.Left = left;
                Window.Top = top;
                Window.Width = width;
                Window.Height = height;
                startMaximized = lines[4] == "1";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        private void SaveWindowBounds()
        {
            try
            {
                Rect bounds;
                bool max;
                if (Compact || maximizedFromStrip)
                {
                    bounds = normalBounds;
                    max = normalState == WindowState.Maximized;
                }
                else
                {
                    max = Window.WindowState == WindowState.Maximized;
                    bounds = Window.WindowState != WindowState.Normal ? Window.RestoreBounds
                        : new Rect(Window.Left, Window.Top, Window.ActualWidth, Window.ActualHeight);
                }
                if (bounds.Width < Window.MinWidth || bounds.Height < Window.MinHeight) return;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                File.WriteAllLines(windowFile, new[] {
                    bounds.Left.ToString(inv), bounds.Top.ToString(inv),
                    bounds.Width.ToString(inv), bounds.Height.ToString(inv), max ? "1" : "0"
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        private void LoadSessionSetting()
        {
            if (!File.Exists(sessionFile)) return;
            try
            {
                var lines = File.ReadAllLines(sessionFile);
                if (lines.Length > 0) restoreSession = lines[0] != "off";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        private async void RestoreSession()
        {
            if (!File.Exists(sessionFile)) return;
            try
            {
                var lines = File.ReadAllLines(sessionFile);
                int selected;
                if (lines.Length < 3 || lines[0] == "off" || !Int32.TryParse(lines[1], out selected)) return;
                var raw = lines.Skip(2).ToList();
                var resolved = await Task.Run(delegate {
                    var existing = new List<string>();
                    int adjusted = -1;
                    for (int i = 0; i < raw.Count; i++)
                    {
                        var p = raw[i];
                        if (String.IsNullOrWhiteSpace(p) || !Directory.Exists(p)) continue;
                        if (i == selected) adjusted = existing.Count;
                        existing.Add(p);
                    }
                    if (selected >= 0 && adjusted < 0 && existing.Count > 0)
                        adjusted = Math.Min(selected, existing.Count - 1);
                    return Tuple.Create(existing, adjusted);
                });
                if (isClosed || Compact || Pages.Count > 0 || resolved.Item1.Count == 0) return;
                Resume(resolved.Item1, resolved.Item2);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        private void SaveSession()
        {
            if (sessionPendingRestore && restoreSession) return;
            try
            {
                var lines = new List<string>();
                lines.Add(restoreSession ? "auto" : "off");
                lines.Add(Active == null ? "-1" : Pages.IndexOf(Active).ToString());
                if (restoreSession)
                {
                    foreach (var p in Pages) lines.Add(p.Current);
                }
                File.WriteAllLines(sessionFile, lines);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
