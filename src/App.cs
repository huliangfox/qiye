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
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("SuperEx · Super Explorer")]
[assembly: AssemblyVersion("1.4.4.0")]
[assembly: AssemblyProduct("SuperEx")]
[assembly: ComVisible(false)]

namespace Qiye
{
    static class Entry
    {
        private const string WakeEventName = @"Local\QiyeFavorites_Wake_2051DE9C";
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
                    try
                    {
                        EventWaitHandle existingWake;
                        if (EventWaitHandle.TryOpenExisting(WakeEventName, out existingWake))
                        {
                            using (existingWake) existingWake.Set();
                            return;
                        }
                    }
                    catch { }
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
                RegisteredWaitHandle wakeReg = null;
                EventWaitHandle wakeEvent = null;
                try
                {
                    bool startTray = args.Any(a => String.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
                    var app = new Application {
                        ShutdownMode = startTray ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose
                    };
                    var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiyeFolders");
                    var ui = new Desk(new Library(profile));
                    wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
                    wakeReg = ThreadPool.RegisterWaitForSingleObject(wakeEvent, delegate {
                        ui.Window.Dispatcher.BeginInvoke(new Action(ui.BringToFront));
                    }, null, -1, false);
                    int selected;
                    if (args.Length > 2 && args[0]=="--resume" && Int32.TryParse(args[1],out selected))
                    {
                        ui.HasResumeArgs = true;
                        ui.Window.Loaded += delegate { ui.Resume(args.Skip(2),selected); };
                    }
                    if (startTray)
                    {
                        ui.Window.Closed += delegate { app.Shutdown(); };
                        ui.StartSilentInTray();
                        app.Run();
                    }
                    else
                    {
                        app.Run(ui.Window);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(I18n.F("app.startError", ex.GetBaseException().Message), I18n.T("app.shortName"));
                }
                finally
                {
                    if (wakeReg != null) wakeReg.Unregister(null);
                    if (wakeEvent != null) wakeEvent.Dispose();
                    if (result >= 0) OleUninitialize();
                }
            }
        }
    }

    internal sealed partial class Desk
    {
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);

        private const int HotkeyId = 0x5159;
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SuperEx";

        internal readonly Window Window;
        internal readonly Library Library;
        internal readonly List<ShellPane> Pages = new List<ShellPane>();
        internal ShellPane Active;
        internal bool Compact;
        internal bool HasResumeArgs;
        internal bool EnableGlobalHotkey = true;
        internal bool EnableTray = true;
        internal bool DarkTheme { get { return darkTheme; } }
        internal string HotkeyMode { get { return hotkeyMode; } }
        internal bool CloseToTray { get { return closeToTray; } }

        private bool fullPin, miniPin = true;
        private bool maximizedFromStrip, startMaximized;
        private bool restoreSession = true, sessionPendingRestore, isClosed;
        private bool darkTheme, showFavBar, compactTabs;
        private bool closeToTray = true, exiting, startedSilent, initialViewApplied;
        private string hotkeyMode = "ctrl+e+win+e";
        private bool hotkeyRegistered;
        private WinEHookHost winEHook;
        private System.Windows.Forms.NotifyIcon trayIcon;
        private System.Drawing.Icon trayGraphic;
        private HwndSource hwndSource;
        private readonly string modeFile, windowFile, sessionFile, themeFile, hotkeyFile, favBarFile, tabModeFile, trayFile;
        private Rect normalBounds;
        private WindowState normalState;
        private readonly TextBox search, address;
        private readonly StackPanel tabs;
        private readonly WrapPanel cards, strip;
        private readonly Grid host;
        private readonly DispatcherTimer resetStatus = new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
        private static readonly FontFamily UiFont = new FontFamily("Segoe UI, Microsoft YaHei UI, Yu Gothic UI");
        private static readonly Geometry FolderBackGeom = FrozenGeometry("M2,6.2 C2,4.55 3.34,3.2 5,3.2 L9.3,3.2 C10.05,3.2 10.76,3.55 11.22,4.15 L12.3,5.55 L19,5.55 C20.66,5.55 22,6.89 22,8.55 L22,10.5 L2,10.5 Z");
        private static readonly Geometry FolderFrontGeom = FrozenGeometry("M2,8.4 C2,7.18 2.98,6.2 4.2,6.2 L19.8,6.2 C21.02,6.2 22,7.18 22,8.4 L22,17.8 C22,19.46 20.66,20.8 19,20.8 L5,20.8 C3.34,20.8 2,19.46 2,17.8 Z");

        private Brush Ink { get { return (Brush)Window.Resources["Ink"]; } }
        private Brush InkSoft { get { return (Brush)Window.Resources["InkSoft"]; } }
        private Brush Muted { get { return (Brush)Window.Resources["Muted"]; } }
        private Brush Teal { get { return (Brush)Window.Resources["Accent"]; } }
        private Brush Pale { get { return (Brush)Window.Resources["AccentSoft"]; } }
        private Brush PanelBg { get { return (Brush)Window.Resources["PanelBg"]; } }
        private Brush SubtleBg { get { return (Brush)Window.Resources["SubtleBg"]; } }
        private Brush CardBorder { get { return (Brush)Window.Resources["CardBorder"]; } }

        static Geometry FrozenGeometry(string data)
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }
        static Brush ColorOf(string value)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }
        static LinearGradientBrush GradOf(Point start, Point end, params Tuple<string, double>[] stops)
        {
            var g = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            foreach (var s in stops) g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(s.Item1), s.Item2));
            g.Freeze();
            return g;
        }
        static UIElement FolderVector(double size, Brush front, Brush back)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = FolderBackGeom, Fill = back });
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = FolderFrontGeom, Fill = front });
            return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };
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
            var item = new MenuItem { Header=label };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
            return item;
        }
        ContextMenu Menu()
        {
            var menu = new ContextMenu { FontFamily=UiFont, FontSize=13 };
            menu.Resources = Window.Resources;
            return menu;
        }
        static void Popup(Button anchor, ContextMenu menu)
        {
            menu.PlacementTarget = anchor;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
        static void ApplyDwm(Window win, bool dark)
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
                int darkVal = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));
                int borderColor = dark ? 0x0046342D : 0x00F0E3D8; // COLORREF 0x00BBGGRR
                DwmSetWindowAttribute(hwnd, 34, ref borderColor, sizeof(int));
            }
            catch { }
        }

        internal Desk(Library library)
        {
            Library = library;
            modeFile = Path.Combine(library.Profile,"last-view.txt");
            windowFile = Path.Combine(library.Profile,"window.txt");
            sessionFile = Path.Combine(library.Profile,"session.txt");
            themeFile = Path.Combine(library.Profile,"theme.txt");
            hotkeyFile = Path.Combine(library.Profile,"hotkey.txt");
            favBarFile = Path.Combine(library.Profile,"favbar.txt");
            tabModeFile = Path.Combine(library.Profile,"tabmode.txt");
            trayFile = Path.Combine(library.Profile,"tray.txt");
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
                CaptionHeight=38, GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false,
                ResizeBorderThickness=new Thickness(6), CornerRadius=new CornerRadius(0) });
            foreach (var name in new[] {"HomeTab","TabList","NewTab","TreeSwitch","Compact","Pin","More","Min","Max","Exit"})
                WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>(name),true);
            var area = SystemParameters.WorkArea;
            Window.Width = Math.Min(Window.Width, area.Width - 30);
            Window.Height = Math.Min(Window.Height, area.Height - 22);
            LoadWindowBounds();
            LoadSessionSetting();
            LoadThemeSetting();
            LoadHotkeySetting();
            LoadFavBarSetting();
            LoadTabModeSetting();
            LoadTraySetting();
            Window.SourceInitialized += delegate {
                ApplyDwm(Window, darkTheme);
                var hwnd = new WindowInteropHelper(Window).Handle;
                hwndSource = HwndSource.FromHwnd(hwnd);
                if (hwndSource != null) hwndSource.AddHook(WndProcHook);
                RegisterCurrentHotkey(false);
                EnsureTrayIcon();
                try { SystemEvents.SessionEnding += OnSessionEnding; } catch { }
            };
            Window.Activated += delegate {
                if (Active != null && !Active.IsBlank && !Compact && Window.IsVisible)
                    Active.SetWatchActive(true);
            };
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
                UpdateWatchers();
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
            Click("More", Options);
            Click("HomeTab", delegate { Select(null); });
            Click("NewTab", OpenNewTab);
            Click("TabList", TabList);
            Click("Back", delegate { if (Active != null && !Active.IsBlank) Active.Travel(true); });
            Click("Forward", delegate { if (Active != null && !Active.IsBlank) Active.Travel(false); });
            Click("Up", delegate { if (Active != null && !Active.IsBlank) Parent(); });
            Click("Refresh", delegate { if (Active != null && !Active.IsBlank) Active.RefreshView(); });
            Click("Star", CurrentFavorite);
            Click("TermBtn", delegate { if (Active != null && !Active.IsBlank) OpenTerminal(Active.Current); });
            Click("External", delegate { if (Active != null && !Active.IsBlank) OpenExternal(Active.Current); });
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
            search.GotKeyboardFocus += delegate { Get<Border>("SearchBorder").BorderBrush = (Brush)Window.Resources["AccentBorder"]; };
            search.LostKeyboardFocus += delegate { Get<Border>("SearchBorder").BorderBrush = (Brush)Window.Resources["SearchBorder"]; };
            search.KeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Escape) search.Clear();
                if (e.Key == Key.Enter)
                {
                    string raw = search.Text.Trim();
                    if (!String.IsNullOrEmpty(raw))
                    {
                        try
                        {
                            string candidate = Library.Normalize(raw);
                            if (Directory.Exists(candidate))
                            {
                                Guard(delegate { Open(candidate); search.Clear(); });
                                e.Handled = true;
                                return;
                            }
                        }
                        catch { }
                    }
                    if (cards.Children.Count != 0)
                    {
                        var f = (Favorite)((FrameworkElement)cards.Children[0]).Tag;
                        Guard(delegate { Open(f.path); search.Clear(); });
                        e.Handled = true;
                    }
                }
            };
            Get<Border>("BreadcrumbSpacer").MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                BeginEditAddress();
                e.Handled = true;
            };
            address.GotKeyboardFocus += delegate { Get<Border>("AddressCapsule").BorderBrush = (Brush)Window.Resources["AccentBorder"]; };
            address.LostKeyboardFocus += delegate { EndEditAddress(); };
            address.KeyDown += delegate(object s, KeyEventArgs e) {
                if (Active == null || Active.IsBlank) return;
                if (e.Key == Key.Escape)
                {
                    address.Text = Active.Current;
                    EndEditAddress();
                    e.Handled = true;
                }
                if (e.Key == Key.Enter)
                {
                    Guard(delegate {
                        string path = Library.Normalize(address.Text);
                        CheckFolder(path);
                        EndEditAddress();
                        Active.Navigate(path);
                    });
                    e.Handled=true;
                }
            };
            cards.SizeChanged += delegate { SizeCards(); };
            strip.SizeChanged += delegate { SizeCompact(); };
            Get<DockPanel>("TabStripHost").SizeChanged += delegate { RenderTabs(); };
            Get<ScrollViewer>("TabScroll").PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) {
                var scroll = (ScrollViewer)s;
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
                e.Handled=true;
            };
            Window.Drop += Drop;
            Window.DragOver += DragOver;
            Window.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e) {
                if (Active == null || Active.IsBlank || Compact) return;
                if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; Guard(delegate { Active.Travel(true); }); }
                else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; Guard(delegate { Active.Travel(false); }); }
            };
            Window.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (!Window.IsEnabled) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key==Key.Back && (e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase ||
                                      (Active!=null && !Active.IsBlank && Active.HasNativeFocus))) return;
                Guard(delegate { e.Handled = Shortcut(key,Keyboard.Modifiers); });
            };
            ComponentDispatcher.ThreadFilterMessage += NativeKeys;
            Window.Loaded += delegate {
                if (!startedSilent) ApplyInitialView();
            };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!exiting && EnableTray && closeToTray)
                {
                    e.Cancel = true;
                    PersistStateSnapshot();
                    Window.Hide();
                    EnsureTrayIcon();
                    UpdateWatchers();
                }
            };
            Window.Closed += delegate {
                isClosed = true;
                try { SystemEvents.SessionEnding -= OnSessionEnding; } catch { }
                DisposeTray();
                UnregisterCurrentHotkey();
                if (hwndSource != null) { hwndSource.RemoveHook(WndProcHook); hwndSource = null; }
                PersistStateSnapshot();
                ComponentDispatcher.ThreadFilterMessage -= NativeKeys;
                resetStatus.Stop();
                foreach (var p in Pages.ToArray()) p.Dispose();
            };
            ApplyThemeResources(darkTheme);
            ShellPane.SetProcessTheme(darkTheme);
            ApplyStaticText();
            SetupSidebar();
            RenderFavorites();
            Select(null);
            if (Library.Notice != null) Status(Library.Notice);
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312 && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                Window.Dispatcher.BeginInvoke(new Action(ActivateAndOpenNewTab));
            }
            return IntPtr.Zero;
        }

        private void ApplyInitialView()
        {
            if (initialViewApplied) return;
            initialViewApplied = true;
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
        }

        private void PersistStateSnapshot()
        {
            SaveSidebar();
            SaveWindowBounds();
            SaveSession();
            try
            {
                var mode = Compact || maximizedFromStrip ? (miniPin ? "pinned-strip" : "strip") : "home";
                File.WriteAllText(modeFile, mode);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            exiting = true;
            PersistStateSnapshot();
        }

        internal void StartSilentInTray()
        {
            startedSilent = true;
            Window.ShowInTaskbar = false;
            var helper = new WindowInteropHelper(Window);
            IntPtr hwnd = helper.EnsureHandle();
            ApplyDwm(Window, darkTheme);
            if (hwndSource == null && hwnd != IntPtr.Zero)
            {
                hwndSource = HwndSource.FromHwnd(hwnd);
                if (hwndSource != null) hwndSource.AddHook(WndProcHook);
            }
            RegisterCurrentHotkey(false);
            EnsureTrayIcon();
            try { SystemEvents.SessionEnding += OnSessionEnding; } catch { }
        }

        internal void ExitApp()
        {
            exiting = true;
            if (Window.IsVisible) Window.Close();
            else
            {
                try { Window.Close(); } catch { }
                if (!isClosed)
                {
                    isClosed = true;
                    try { SystemEvents.SessionEnding -= OnSessionEnding; } catch { }
                    DisposeTray();
                    UnregisterCurrentHotkey();
                    if (hwndSource != null) { hwndSource.RemoveHook(WndProcHook); hwndSource = null; }
                    PersistStateSnapshot();
                    ComponentDispatcher.ThreadFilterMessage -= NativeKeys;
                    resetStatus.Stop();
                    foreach (var p in Pages.ToArray()) p.Dispose();
                    if (Application.Current != null) Application.Current.Shutdown();
                }
            }
        }

        private void LoadTraySetting()
        {
            if (!File.Exists(trayFile)) return;
            try { closeToTray = !String.Equals(File.ReadAllText(trayFile).Trim(), "off", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void SetCloseToTray(bool enabled)
        {
            closeToTray = enabled;
            try { File.WriteAllText(trayFile, closeToTray ? "on" : "off"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            EnsureTrayIcon();
            Status(closeToTray ? I18n.T("status.trayOn") : I18n.T("status.trayOff"));
        }

        internal bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    var val = key == null ? null : key.GetValue(RunValueName) as string;
                    return !String.IsNullOrWhiteSpace(val);
                }
            }
            catch { return false; }
        }

        internal void SetAutoStart(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(RunValueName, "\"" + exePath + "\" --tray");
                        if (!closeToTray) SetCloseToTray(true);
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
                Status(enabled ? I18n.T("status.autoStartOn") : I18n.T("status.autoStartOff"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window, ex.Message, I18n.T("app.shortName"));
            }
        }

        private void EnsureTrayIcon()
        {
            if (!EnableTray || isClosed) { DisposeTray(); return; }
            if (!closeToTray && !startedSilent) { DisposeTray(); return; }
            if (trayIcon == null)
            {
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Qiye.ico"))
                    {
                        if (s != null) trayGraphic = new System.Drawing.Icon(s);
                    }
                    if (trayGraphic == null)
                        trayGraphic = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
                }
                catch { }
                trayIcon = new System.Windows.Forms.NotifyIcon {
                    Icon = trayGraphic ?? System.Drawing.SystemIcons.Application,
                    Visible = true
                };
                var cms = new System.Windows.Forms.ContextMenuStrip();
                cms.Opening += delegate { PopulateTrayMenu(cms); };
                trayIcon.ContextMenuStrip = cms;
                trayIcon.MouseClick += delegate(object s, System.Windows.Forms.MouseEventArgs e) {
                    if (e.Button == System.Windows.Forms.MouseButtons.Left)
                        Window.Dispatcher.BeginInvoke(new Action(BringToFront));
                };
                trayIcon.DoubleClick += delegate {
                    Window.Dispatcher.BeginInvoke(new Action(BringToFront));
                };
            }
            UpdateTrayText();
            trayIcon.Visible = true;
        }

        private void UpdateTrayText()
        {
            if (trayIcon == null) return;
            string hk = hotkeyMode == "off" ? I18n.T("app.shortName") : HotkeyLabel(hotkeyMode);
            string tip = hotkeyMode == "off" ? I18n.T("app.title") : I18n.F("tray.tip", hk);
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            trayIcon.Text = tip;
        }

        private void PopulateTrayMenu(System.Windows.Forms.ContextMenuStrip cms)
        {
            cms.Items.Clear();
            var showItem = new System.Windows.Forms.ToolStripMenuItem(I18n.T("tray.show"));
            showItem.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(BringToFront)); };
            cms.Items.Add(showItem);

            string newTabTitle = hotkeyMode == "off" ? I18n.T("tray.newTab") : (I18n.T("tray.newTab") + "  (" + HotkeyLabel(hotkeyMode) + ")");
            var newTabItem = new System.Windows.Forms.ToolStripMenuItem(newTabTitle);
            newTabItem.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(ActivateAndOpenNewTab)); };
            cms.Items.Add(newTabItem);

            cms.Items.Add(new System.Windows.Forms.ToolStripSeparator());

            var trayToggle = new System.Windows.Forms.ToolStripMenuItem(I18n.T("menu.closeToTray")) { Checked = closeToTray };
            trayToggle.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(delegate { SetCloseToTray(!closeToTray); })); };
            cms.Items.Add(trayToggle);

            bool autoOn = IsAutoStartEnabled();
            var autoToggle = new System.Windows.Forms.ToolStripMenuItem(I18n.T("menu.autoStart")) { Checked = autoOn };
            autoToggle.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(delegate { SetAutoStart(!autoOn); })); };
            cms.Items.Add(autoToggle);

            cms.Items.Add(new System.Windows.Forms.ToolStripSeparator());

            var exitItem = new System.Windows.Forms.ToolStripMenuItem(I18n.T("menu.exitApp"));
            exitItem.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(ExitApp)); };
            cms.Items.Add(exitItem);
        }

        private void DisposeTray()
        {
            if (trayIcon != null)
            {
                try { trayIcon.Visible = false; trayIcon.Dispose(); } catch { }
                trayIcon = null;
            }
            if (trayGraphic != null)
            {
                try { trayGraphic.Dispose(); } catch { }
                trayGraphic = null;
            }
        }

        internal void BringToFront()
        {
            if (!Window.IsVisible)
            {
                Window.ShowInTaskbar = true;
                Window.Show();
                if (startedSilent)
                {
                    startedSilent = false;
                    ApplyInitialView();
                }
            }
            var hwnd = new WindowInteropHelper(Window).Handle;
            if (hwnd == IntPtr.Zero) return;
            if (IsIconic(hwnd) || Window.WindowState == WindowState.Minimized)
                ShowWindow(hwnd, 9);
            IntPtr fg = GetForegroundWindow();
            uint fgPid;
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
            uint myThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (fgThread != 0 && fgThread != myThread)
                    attached = AttachThreadInput(myThread, fgThread, true);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
                Window.Activate();
            }
            finally
            {
                if (attached) AttachThreadInput(myThread, fgThread, false);
            }
            UpdateWatchers();
        }

        internal void ActivateAndOpenNewTab()
        {
            BringToFront();
            OpenNewTab();
        }

        internal void OpenNewTab()
        {
            if (Compact) ToggleCompact();
            if (Active == null || !Active.IsBlank)
                Select(Insert(null, Pages.Count));
            search.Clear();
            search.Focus();
            search.SelectAll();
        }

        private void BeginEditAddress()
        {
            if (Active == null || Active.IsBlank) return;
            Show("BreadcrumbHost", false);
            address.Visibility = Visibility.Visible;
            address.Text = Active.Current;
            address.Focus();
            address.SelectAll();
        }

        private void EndEditAddress()
        {
            Get<Border>("AddressCapsule").BorderBrush = Brushes.Transparent;
            address.Visibility = Visibility.Collapsed;
            Show("BreadcrumbHost", true);
        }

        internal void SetTheme(bool dark)
        {
            darkTheme = dark;
            try { File.WriteAllText(themeFile, dark ? "dark" : "light"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            ShellPane.SetProcessTheme(dark);
            ApplyThemeResources(dark);
            ApplyDwm(Window, dark);
            ApplyStaticText();
            SetPin();
            DisplaySidebar();
            if (computer != null) ReloadFolders();
            RenderFavorites();
            foreach (var p in Pages) p.ApplyNativeTheme(dark);
            UpdateAddress();
            Status(dark ? I18n.T("status.themeDark") : I18n.T("status.themeLight"));
        }

        private void LoadThemeSetting()
        {
            if (!File.Exists(themeFile)) return;
            try { darkTheme = String.Equals(File.ReadAllText(themeFile).Trim(), "dark", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void LoadFavBarSetting()
        {
            if (!File.Exists(favBarFile)) return;
            try { showFavBar = String.Equals(File.ReadAllText(favBarFile).Trim(), "visible", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void ToggleFavBar()
        {
            showFavBar = !showFavBar;
            try { File.WriteAllText(favBarFile, showFavBar ? "visible" : "hidden"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Layout();
        }

        private void LoadTabModeSetting()
        {
            if (!File.Exists(tabModeFile)) return;
            try { compactTabs = String.Equals(File.ReadAllText(tabModeFile).Trim(), "compact", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void ToggleCompactTabs()
        {
            compactTabs = !compactTabs;
            try { File.WriteAllText(tabModeFile, compactTabs ? "compact" : "auto"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            RenderTabs();
        }

        private void ApplyThemeResources(bool dark)
        {
            var r = Window.Resources;
            if (!dark)
            {
                r["ShellBg"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#EDF2FA",0.0), Tuple.Create("#F2F5FC",0.55), Tuple.Create("#EEF5FA",1.0));
                r["PanelBg"] = ColorOf("#FFFFFF");
                r["HostBg"] = ColorOf("#FFFFFF");
                r["PanelBorder"] = ColorOf("#E2E9F5");
                r["SubtleBg"] = ColorOf("#F0F4FA");
                r["HoverBg"] = ColorOf("#E4ECF9");
                r["PressedBg"] = ColorOf("#D4E2F7");
                r["CardBg"] = ColorOf("#FFFFFF");
                r["CardBorder"] = ColorOf("#E6EDF7");
                r["CardHoverBg"] = ColorOf("#F9FBFF");
                r["CardHoverBorder"] = ColorOf("#88B0F8");
                r["Ink"] = ColorOf("#0F172A");
                r["InkSoft"] = ColorOf("#334155");
                r["Muted"] = ColorOf("#64748B");
                r["Accent"] = ColorOf("#2563EB");
                r["AccentSoft"] = ColorOf("#E3EEFF");
                r["AccentSoftHover"] = ColorOf("#D4E5FF");
                r["AccentBorder"] = ColorOf("#3B82F6");
                r["SearchBg"] = ColorOf("#FFFFFF");
                r["SearchBorder"] = ColorOf("#DCE5F4");
                r["ChipBg"] = ColorOf("#EDF2FA");
                r["Hairline"] = ColorOf("#E8EEF7");
                r["ScrollThumb"] = ColorOf("#3A64748B");
                r["ScrollThumbHover"] = ColorOf("#7E64748B");
                r["MenuBg"] = ColorOf("#FCFDFF");
                r["MenuBorder"] = ColorOf("#DBE4F3");
                r["SplitterHover"] = ColorOf("#BDD3F8");
                r["BrandGrad"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#2563EB",0.0), Tuple.Create("#4F46E5",0.52), Tuple.Create("#06B6D4",1.0));
                r["BrandGradHover"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#1D4ED8",0.0), Tuple.Create("#4338CA",0.52), Tuple.Create("#0891B2",1.0));
                r["HeroGlow"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#1C3B82F6",0.0), Tuple.Create("#176366F1",0.45), Tuple.Create("#1406B6D4",0.82), Tuple.Create("#00FFFFFF",1.0));
            }
            else
            {
                r["ShellBg"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#121318",0.0), Tuple.Create("#151822",0.55), Tuple.Create("#12171D",1.0));
                r["PanelBg"] = ColorOf("#191B23");
                r["HostBg"] = ColorOf("#191919");
                r["PanelBorder"] = ColorOf("#2B3040");
                r["SubtleBg"] = ColorOf("#232836");
                r["HoverBg"] = ColorOf("#2D3448");
                r["PressedBg"] = ColorOf("#384159");
                r["CardBg"] = ColorOf("#212533");
                r["CardBorder"] = ColorOf("#2E3447");
                r["CardHoverBg"] = ColorOf("#282E40");
                r["CardHoverBorder"] = ColorOf("#60A5FA");
                r["Ink"] = ColorOf("#F1F5F9");
                r["InkSoft"] = ColorOf("#CBD5E1");
                r["Muted"] = ColorOf("#94A3B8");
                r["Accent"] = ColorOf("#8AB4F8");
                r["AccentSoft"] = ColorOf("#223456");
                r["AccentSoftHover"] = ColorOf("#2B426C");
                r["AccentBorder"] = ColorOf("#60A5FA");
                r["SearchBg"] = ColorOf("#222634");
                r["SearchBorder"] = ColorOf("#333B52");
                r["ChipBg"] = ColorOf("#282E40");
                r["Hairline"] = ColorOf("#2B3042");
                r["ScrollThumb"] = ColorOf("#4A94A3B8");
                r["ScrollThumbHover"] = ColorOf("#8C94A3B8");
                r["MenuBg"] = ColorOf("#1E222E");
                r["MenuBorder"] = ColorOf("#343C52");
                r["SplitterHover"] = ColorOf("#3F5584");
                r["BrandGrad"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#3B82F6",0.0), Tuple.Create("#6366F1",0.52), Tuple.Create("#22D3EE",1.0));
                r["BrandGradHover"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#2563EB",0.0), Tuple.Create("#4F46E5",0.52), Tuple.Create("#06B6D4",1.0));
                r["HeroGlow"] = GradOf(new Point(0,0), new Point(1,1), Tuple.Create("#283B82F6",0.0), Tuple.Create("#246366F1",0.45), Tuple.Create("#1E06B6D4",0.82), Tuple.Create("#001B1E28",1.0));
            }
        }

        private static string NormalizeHotkey(string mode)
        {
            if (String.IsNullOrWhiteSpace(mode)) return "ctrl+e+win+e";
            string m = mode.Trim().ToLowerInvariant();
            if (m == "win+e" || m == "ctrl+e+win+e" || m == "ctrl+e" || m == "alt+e" || m == "ctrl+alt+e" || m == "off") return m;
            return "ctrl+e+win+e";
        }

        private static string HotkeyLabel(string mode)
        {
            if (mode == "ctrl+e+win+e") return "Ctrl+E / Win+E";
            if (mode == "ctrl+e") return "Ctrl+E";
            if (mode == "win+e") return "Win+E";
            if (mode == "alt+e") return "Alt+E";
            if (mode == "ctrl+alt+e") return "Ctrl+Alt+E";
            return "";
        }

        private void LoadHotkeySetting()
        {
            if (!File.Exists(hotkeyFile)) return;
            try { hotkeyMode = NormalizeHotkey(File.ReadAllText(hotkeyFile)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void SetGlobalHotkey(string mode)
        {
            hotkeyMode = NormalizeHotkey(mode);
            try { File.WriteAllText(hotkeyFile, hotkeyMode); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            UpdateHotkeyBadge();
            UpdateTrayText();
            RegisterCurrentHotkey(true);
        }

        private void UnregisterCurrentHotkey()
        {
            if (hotkeyRegistered)
            {
                var hwnd = new WindowInteropHelper(Window).Handle;
                if (hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, HotkeyId);
                hotkeyRegistered = false;
            }
            if (winEHook != null)
            {
                winEHook.Dispose();
                winEHook = null;
            }
        }

        private void RegisterCurrentHotkey(bool announce)
        {
            UnregisterCurrentHotkey();
            if (hotkeyMode == "off")
            {
                if (announce) Status(I18n.T("status.hotkeyOff"));
                return;
            }
            if (!EnableGlobalHotkey)
            {
                if (announce) Status(I18n.F("status.hotkeySet", HotkeyLabel(hotkeyMode)));
                return;
            }
            bool wantWinE = hotkeyMode == "win+e" || hotkeyMode == "ctrl+e+win+e";
            bool wantReg = hotkeyMode != "win+e";
            bool okReg = !wantReg;
            if (wantReg)
            {
                var hwnd = new WindowInteropHelper(Window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    uint mods = 0x4000; // MOD_NOREPEAT
                    if (hotkeyMode == "ctrl+e" || hotkeyMode == "ctrl+e+win+e") mods |= 0x0002;
                    else if (hotkeyMode == "alt+e") mods |= 0x0001;
                    else if (hotkeyMode == "ctrl+alt+e") mods |= 0x0002 | 0x0001;
                    okReg = RegisterHotKey(hwnd, HotkeyId, mods, 0x45);
                    hotkeyRegistered = okReg;
                }
            }
            bool okHook = !wantWinE;
            if (wantWinE)
            {
                winEHook = new WinEHookHost(delegate {
                    Window.Dispatcher.BeginInvoke(new Action(ActivateAndOpenNewTab));
                });
                okHook = winEHook.Start();
            }
            if (announce)
            {
                if (okReg && okHook) Status(I18n.F("status.hotkeySet", HotkeyLabel(hotkeyMode)));
                else Status(I18n.F("status.hotkeyBusy", HotkeyLabel(hotkeyMode)));
            }
        }

        private void UpdateHotkeyBadge()
        {
            bool on = hotkeyMode != "off";
            Show("HotkeyBadge", on);
            if (on) Get<TextBlock>("HotkeyHint").Text = I18n.F("home.hotkeyHint", HotkeyLabel(hotkeyMode));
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
            Get<Button>("Compact").ToolTip = I18n.T("top.compactTip");
            Get<TextBlock>("CompactLabel").Text = Compact ? I18n.T("top.expand") : I18n.T("top.compact");
            Get<Button>("More").ToolTip = I18n.T("top.moreTip");
            Get<Button>("Min").ToolTip = I18n.T("top.minTip");
            Get<Button>("Max").ToolTip = Window.WindowState == WindowState.Maximized ? I18n.T("top.restoreTip") : I18n.T("top.maxTip");
            Get<Button>("Exit").ToolTip = I18n.T("top.closeTip");
            Get<Button>("HomeTab").ToolTip = I18n.T("top.homeTip");
            Get<Button>("NewTab").ToolTip = I18n.T("top.newTabTip");
            Get<Button>("TabList").ToolTip = I18n.T("top.tabListTip");
            Get<TextBlock>("CompactHint").Text = I18n.T("top.compactHint");
            Get<Button>("Back").ToolTip = I18n.T("nav.backTip");
            Get<Button>("Forward").ToolTip = I18n.T("nav.forwardTip");
            Get<Button>("Up").ToolTip = I18n.T("nav.upTip");
            Get<Button>("Refresh").ToolTip = I18n.T("nav.refreshTip");
            Get<Button>("TermBtn").ToolTip = I18n.T("menu.openTerminal");
            Get<Button>("External").ToolTip = I18n.T("nav.explorerTip");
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
            UpdateHotkeyBadge();
            UpdateTrayText();
            if (!resetStatus.IsEnabled) Get<TextBlock>("Status").Text = I18n.T("tips.home");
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
            pin.Background = Window.Topmost ? Pale : Brushes.Transparent;
            pin.Foreground = Window.Topmost ? Teal : InkSoft;
        }
        private void SetCompactView(bool compact)
        {
            Compact=compact;
            Show("FullTitle", !Compact);
            Show("TreeSwitch", !Compact);
            Show("Compact", Compact);
            Show("Pin", Compact);
            Show("Workspace", !Compact);
            Show("CompactHint", Compact);
            Show("Max", !Compact);
            Get<Border>("TitleBand").Height = Compact ? 38 : 42;
            WindowChrome.GetWindowChrome(Window).CaptionHeight=Compact ? 34 : 38;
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
                Window.MinHeight=76;
                var area = SystemParameters.WorkArea;
                Window.Width = Math.Min(1500, area.Width-30);
                Window.Left = area.Left + (area.Width-Window.Width)/2;
                Window.Top = area.Top+8;
            }
            else
            {
                Window.MinHeight=420;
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
                Window.Height = Get<Border>("TitleBand").ActualHeight + 22 + Math.Min(132,strip.ActualHeight);
        }
        private void UpdateWatchers()
        {
            bool visible = !isClosed && !Compact && Window.IsVisible && Window.WindowState != WindowState.Minimized;
            foreach (var p in Pages)
                p.SetWatchActive(visible && p == Active && !p.IsBlank);
        }

        void Layout()
        {
            bool browsing = Active != null && !Active.IsBlank && !Compact;
            bool showHome = (Active == null || Active.IsBlank) && !Compact;
            Show("Home", showHome);
            Show("Navigation", browsing);
            Show("Bar", (browsing && showFavBar) || Compact);
            Show("HostArea", browsing);
            Show("TabList", Pages.Count > 0);
            var home = Get<Button>("HomeTab");
            bool onHome = Active == null;
            home.Background = onHome ? PanelBg : Brushes.Transparent;
            home.BorderBrush = onHome ? CardBorder : Brushes.Transparent;
            home.Foreground = onHome ? Ink : InkSoft;
            Show("HomeTabGlow", onHome);
            foreach (var p in Pages) p.Visibility = p==Active && browsing ? Visibility.Visible : Visibility.Collapsed;
            UpdateWatchers();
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
            menu.Items.Add(new Separator());
            var sideItem = MenuItem(menu, I18n.T("menu.showSidebar"), delegate { Guard(ToggleSidebar); });
            sideItem.InputGestureText = "Ctrl+B";
            sideItem.IsChecked = showSidebar;
            var favBarItem = MenuItem(menu, I18n.T("menu.showFavBar"), delegate { Guard(ToggleFavBar); });
            favBarItem.IsChecked = showFavBar;
            var compactTabsItem = MenuItem(menu, I18n.T("menu.compactTabs"), delegate { Guard(ToggleCompactTabs); });
            compactTabsItem.IsChecked = compactTabs;
            var miniItem = MenuItem(menu, I18n.T("menu.compactMode"), delegate { Guard(ToggleCompact); });
            miniItem.InputGestureText = "Ctrl+Shift+B";
            miniItem.IsChecked = Compact;
            var pinItem = MenuItem(menu, I18n.T("menu.pinWindow"), delegate {
                if (Compact) miniPin = !miniPin;
                else fullPin = !fullPin;
                SetPin();
            });
            pinItem.IsChecked = Window.Topmost;
            var resumeItem = MenuItem(menu, I18n.T("menu.restoreSession"), delegate {
                restoreSession = !restoreSession;
                if (!restoreSession) sessionPendingRestore = false;
                SaveSession();
                Status(restoreSession ? I18n.T("status.sessionOn") : I18n.T("status.sessionOff"));
            });
            resumeItem.IsChecked = restoreSession;
            var trayItem = MenuItem(menu, I18n.T("menu.closeToTray"), delegate { Guard(delegate { SetCloseToTray(!closeToTray); }); });
            trayItem.IsChecked = closeToTray;
            bool autoStartOn = IsAutoStartEnabled();
            var autoItem = MenuItem(menu, I18n.T("menu.autoStart"), delegate { Guard(delegate { SetAutoStart(!autoStartOn); }); });
            autoItem.IsChecked = autoStartOn;

            var themeRoot = new MenuItem { Header = I18n.T("menu.theme") };
            var lightItem = new MenuItem { Header = I18n.T("menu.themeLight"), IsChecked = !darkTheme };
            lightItem.Click += delegate { Guard(delegate { SetTheme(false); }); };
            var darkItem = new MenuItem { Header = I18n.T("menu.themeDark"), IsChecked = darkTheme };
            darkItem.Click += delegate { Guard(delegate { SetTheme(true); }); };
            themeRoot.Items.Add(lightItem);
            themeRoot.Items.Add(darkItem);
            menu.Items.Add(themeRoot);

            var hkRoot = new MenuItem { Header = I18n.T("menu.hotkey") };
            foreach (var pair in new[] {
                Tuple.Create("ctrl+e+win+e", "Ctrl+E / Win+E"),
                Tuple.Create("win+e", "Win+E"),
                Tuple.Create("ctrl+e", "Ctrl+E"),
                Tuple.Create("alt+e", "Alt+E"),
                Tuple.Create("ctrl+alt+e", "Ctrl+Alt+E"),
                Tuple.Create("off", I18n.T("menu.hotkeyOff"))
            })
            {
                string mode = pair.Item1;
                var item = new MenuItem { Header = pair.Item2, IsChecked = hotkeyMode == mode };
                item.Click += delegate { Guard(delegate { SetGlobalHotkey(mode); }); };
                hkRoot.Items.Add(item);
            }
            menu.Items.Add(hkRoot);

            var langRoot = new MenuItem { Header = I18n.T("menu.language") };
            foreach (var opt in I18n.Supported)
            {
                string code = opt.Code;
                var sub = new MenuItem {
                    Header = opt.NativeName,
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
            if (EnableTray && closeToTray)
            {
                menu.Items.Add(new Separator());
                MenuItem(menu, I18n.T("menu.exitApp"), ExitApp);
            }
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
                var realPages = Pages.Where(p => !p.IsBlank).ToList();
                int activeIdx = Active != null && !Active.IsBlank ? realPages.IndexOf(Active) : -1;
                var lines = new List<string>();
                lines.Add(restoreSession ? "auto" : "off");
                lines.Add(activeIdx.ToString());
                if (restoreSession)
                {
                    foreach (var p in realPages) lines.Add(p.Current);
                }
                File.WriteAllLines(sessionFile, lines);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
