using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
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

[assembly: AssemblyTitle("栖页 · 文件夹收藏")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyProduct("栖页")]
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
                        ui.Window.Loaded += delegate { ui.Resume(args.Skip(2),selected); };
                    app.Run(ui.Window);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("启动时遇到问题，请检查收藏文件和程序目录。\n\n" + ex.GetBaseException().Message, "栖页");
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
        private bool fullPin, miniPin = true;
        private bool maximizedFromStrip;
        private readonly string modeFile;
        private Rect normalBounds;
        private WindowState normalState;
        private readonly BitmapImage folder = LoadImage("folder.png");
        private readonly TextBox search, address;
        private readonly StackPanel tabs;
        private readonly WrapPanel cards, strip;
        private readonly Grid host;
        private readonly DispatcherTimer resetStatus = new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
        private const string Tips = "单击打开标签页，右键管理收藏，拖动卡片调整顺序";
        private static readonly Brush Ink = ColorOf("#20353B"), Muted = ColorOf("#667C84");
        private static readonly Brush Teal = ColorOf("#08776E"), Pale = ColorOf("#D6EEE9");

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
            catch (Exception ex) { MessageBox.Show(Window, ex.GetBaseException().Message, "栖页", MessageBoxButton.OK, MessageBoxImage.Information); }
        }
        void Status(string text)
        {
            resetStatus.Stop();
            Get<TextBlock>("Status").Text = text;
            resetStatus.Start();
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
            return new ContextMenu { FontFamily=new FontFamily("Microsoft YaHei UI"), FontSize=13, Foreground=Ink };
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
            foreach (var name in new[] {"HomeTab","TabList","TreeSwitch","Compact","Pin","More","Min","Max","Exit"})
                WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>(name),true);
            var area = SystemParameters.WorkArea;
            Window.Width = Math.Min(Window.Width, area.Width - 30);
            Window.Height = Math.Min(Window.Height, area.Height - 22);
            Window.StateChanged += delegate {
                bool max = Window.WindowState == WindowState.Maximized;
                Get<Grid>("Surface").Margin = max ? new Thickness(7) : new Thickness(0);
                Get<Button>("Max").Content = max ? "\uE923" : "\uE922";
                Get<Button>("Max").ToolTip = max ? "还原" : "最大化";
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
            Click("More", Options);
            Click("HomeTab", delegate { Select(null); });
            Click("TabList", TabList);
            Click("Back", delegate { Active.Travel(true); });
            Click("Forward", delegate { Active.Travel(false); });
            Click("Up", Parent);
            Click("Refresh", delegate { Active.RefreshView(); });
            Click("Star", CurrentFavorite);
            Click("External", delegate { OpenExternal(Active.Current); });
            Click("Clear", delegate { search.Clear(); search.Focus(); });
            Click("Add", delegate { Edit(null,null); });
            Click("Export", Export);
            Get<TextBlock>("Status").Text = Tips;
            resetStatus.Tick += delegate { Get<TextBlock>("Status").Text = Tips; resetStatus.Stop(); };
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
            Window.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (!Window.IsEnabled) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                Guard(delegate { e.Handled = Shortcut(key,Keyboard.Modifiers); });
            };
            ComponentDispatcher.ThreadFilterMessage += NativeKeys;
            Window.Loaded += delegate {
                if (!File.Exists(modeFile)) return;
                try
                {
                    var mode = File.ReadAllText(modeFile);
                    if (mode=="strip" || mode=="pinned-strip")
                    {
                        miniPin=mode=="pinned-strip";
                        ToggleCompact();
                    }
                }
                catch (IOException) { Status("未能读取上次视图，已打开收藏夹。"); }
                catch (UnauthorizedAccessException) { Status("未能读取上次视图，已打开收藏夹。"); }
            };
            Window.Closed += delegate {
                SaveSidebar();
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
            SetupSidebar();
            RenderFavorites();
            Select(null);
            if (Library.Notice != null) Status(Library.Notice);
        }

        private void ToggleMax()
        {
            Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        private void SetPin()
        {
            Window.Topmost = Compact ? miniPin : fullPin;
            var pin = Get<Button>("Pin");
            pin.ToolTip = Window.Topmost ? "取消置顶" : "窗口置顶";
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
            Get<TextBlock>("CompactLabel").Text = Compact ? "展开" : "精简栏";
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
            MenuItem(menu, "添加文件夹…", delegate { Guard(delegate { Edit(null,null); }); });
            MenuItem(menu, "在资源管理器中打开收藏", delegate {
                var sub = Menu();
                foreach (var f in Library.Items)
                    MenuItem(sub,f.name,delegate { Guard(delegate { OpenExternal(f.path); }); });
                if (sub.Items.Count > 0) Popup(Get<Button>("More"), sub);
            });
            menu.Items.Add(new Separator());
            MenuItem(menu, "导出收藏到 JSON…", delegate { Guard(Export); });
            MenuItem(menu, "从 JSON 合并收藏…", delegate { Guard(Import); });
            if (File.Exists(Library.Seed))
                MenuItem(menu, "找回缺失的 Clover 收藏…",delegate { Guard(delegate { Merge(Library.Seed); }); });
            MenuItem(menu, "打开数据目录", delegate { Guard(delegate { OpenExternal(Library.Profile); }); });
            var backups=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"栖页收藏夹");
            if (Directory.Exists(backups))
                MenuItem(menu,"打开原始备份", delegate { Guard(delegate { OpenExternal(backups); }); });
            Popup(Get<Button>("More"), menu);
        }
        private void Export()
        {
            var dlg = new SaveFileDialog { Title="导出收藏", Filter="栖页收藏 (*.json)|*.json",
                FileName="栖页收藏-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json" };
            if (dlg.ShowDialog(Window)==true)
            {
                Library.Export(dlg.FileName);
                Status("已导出 " + Library.Items.Count + " 个收藏。");
            }
        }
        private void Import()
        {
            var dlg = new OpenFileDialog { Title="合并收藏",Filter="栖页收藏 (*.json)|*.json" };
            if (dlg.ShowDialog(Window)==true) Merge(dlg.FileName);
        }
        private void Merge(string file)
        {
            var next = Library.Items.ToList();
            foreach (var item in Library.Read(file))
                if (!next.Any(f=>Library.Same(f.path,item.path))) next.Add(item);
            int count = next.Count - Library.Items.Count;
            if (count==0) { MessageBox.Show(Window,"这些文件夹都已收藏。","栖页"); return; }
            if (MessageBox.Show(Window,"将新增 "+count+" 个收藏，已有名称和顺序会保留。","合并收藏",
                MessageBoxButton.OKCancel,MessageBoxImage.Question) == MessageBoxResult.OK)
                Apply(next,"已合并 "+count+" 个收藏");
        }
    }
}
