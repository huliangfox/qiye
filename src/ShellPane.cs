using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Qiye
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct RectNative { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct FolderSettings { public uint Mode, Flags; }

    // Methods must remain in the native COM vtable order.
    [ComImport, Guid("DFD3B6B5-C10C-4BE9-85F6-A66969F402F6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IExplorerBrowser
    {
        void Initialize(IntPtr parent, ref RectNative rect, ref FolderSettings settings);
        void Destroy();
        void SetRect(IntPtr deferred, RectNative rect);
        void SetPropertyBag([MarshalAs(UnmanagedType.LPWStr)] string name);
        void SetEmptyText([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFolderSettings(ref FolderSettings settings);
        void Advise(IExplorerBrowserEvents sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void BrowseToIDList(IntPtr id, uint flags);
        void BrowseToObject([MarshalAs(UnmanagedType.IUnknown)] object folder, uint flags);
        void FillFromObject(IntPtr obj, int flags);
        void RemoveAll();
        void GetCurrentView(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellView view);
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellView
    {
        void GetWindow(out IntPtr hwnd);
        void ContextSensitiveHelp(int enter);
        [PreserveSig] int TranslateAccelerator(ref MSG msg);
        void EnableModeless(int enable);
        void UIActivate(uint state);
        void Refresh();
    }

    [ComVisible(true), Guid("361BBDC7-E6EE-4E13-BE58-58E2240C810F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IExplorerBrowserEvents
    {
        [PreserveSig] int OnNavigationPending(IntPtr pidl);
        [PreserveSig] int OnViewCreated(IntPtr shellView);
        [PreserveSig] int OnNavigationComplete(IntPtr pidl);
        [PreserveSig] int OnNavigationFailed(IntPtr pidl);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class NavigationSink : IExplorerBrowserEvents
    {
        [DllImport("shell32.dll")]
        private static extern int SHGetNameFromIDList(IntPtr pidl, uint mode, out IntPtr result);
        internal Action ViewCreated;
        internal Action<string> Completed;
        internal Action Failed;

        private static string PathOf(IntPtr pidl)
        {
            IntPtr text;
            if (pidl == IntPtr.Zero || SHGetNameFromIDList(pidl, 0x80058000, out text) < 0)
                return null;
            try { return Marshal.PtrToStringUni(text); }
            finally { Marshal.FreeCoTaskMem(text); }
        }
        public int OnNavigationPending(IntPtr pidl)
        {
            return String.IsNullOrEmpty(PathOf(pidl)) ? unchecked((int)0x80070005) : 0;
        }
        public int OnViewCreated(IntPtr view)
        {
            if (ViewCreated != null) ViewCreated();
            return 0;
        }
        public int OnNavigationComplete(IntPtr pidl)
        {
            var value = PathOf(pidl);
            if (value != null && Completed != null) Completed(value);
            return 0;
        }
        public int OnNavigationFailed(IntPtr pidl)
        {
            if (Failed != null) Failed();
            return 0;
        }
    }

    internal sealed class ShellPane : HwndHost
    {
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y,
            int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out RectNative rect);
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr val);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr id, uint flags, IntPtr attrs);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern void SHChangeNotify(uint wEventId, uint uFlags, string dwItem1, IntPtr dwItem2);
        [DllImport("uxtheme.dll", EntryPoint="#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint="#133")] static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
        [DllImport("uxtheme.dll", EntryPoint="#136")] static extern void FlushMenuThemes();
        [DllImport("uxtheme.dll", CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subId);

        internal static bool ProcessDark { get; private set; }

        internal static void SetProcessTheme(bool dark)
        {
            ProcessDark = dark;
            try
            {
                SetPreferredAppMode(dark ? 2 : 3); // 2 = ForceDark, 3 = ForceLight
                FlushMenuThemes();
            }
            catch { }
        }

        private static void StyleNativeWindow(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                bool frameChanged = false;
                long st = GetWindowLongPtr(hwnd, -16).ToInt64();
                long cleanSt = st & ~(0x00800000L | 0x00400000L); // Strip WS_BORDER | WS_DLGFRAME
                if (cleanSt != st) { SetWindowLongPtr(hwnd, -16, new IntPtr(cleanSt)); frameChanged = true; }

                long ex = GetWindowLongPtr(hwnd, -20).ToInt64();
                long cleanEx = ex & ~(0x00000200L | 0x00020000L | 0x00000100L); // Strip WS_EX_CLIENTEDGE | WS_EX_STATICEDGE | WS_EX_WINDOWEDGE
                if (cleanEx != ex) { SetWindowLongPtr(hwnd, -20, new IntPtr(cleanEx)); frameChanged = true; }

                AllowDarkModeForWindow(hwnd, dark);
                if (dark)
                {
                    var sb = new StringBuilder(64);
                    GetClassName(hwnd, sb, sb.Capacity);
                    string cls = sb.ToString();
                    if (cls == "DirectUIHWND" || cls == "SysListView32" || cls == "SysHeader32" || cls == "ItemsView")
                        SetWindowTheme(hwnd, "DarkMode_ItemsView", null);
                    else if (cls == "ScrollBar")
                        SetWindowTheme(hwnd, "DarkMode_Explorer", null);
                }

                if (frameChanged)
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0027); // NOMOVE|NOSIZE|NOZORDER|FRAMECHANGED
            }
            catch { }
        }

        private void StyleSubtree()
        {
            if (parent == IntPtr.Zero) return;
            bool dark = ProcessDark;
            StyleNativeWindow(parent, dark);
            EnumChildWindows(parent, delegate(IntPtr child, IntPtr lp) {
                StyleNativeWindow(child, dark);
                return true;
            }, IntPtr.Zero);
        }

        internal string Current;
        internal bool Ready;
        internal bool IsBlank { get { return String.IsNullOrEmpty(Current); } }
        internal Action Changed;
        internal Action<string> Fault;
        internal Action<string> SubfoldersChanged;
        internal int AutoRefreshCount { get { return autoRefreshCount; } }
        private IntPtr parent;
        private IExplorerBrowser browser;
        private NavigationSink sink;
        private uint cookie;
        private bool subscribed;
        private bool initialized;
        private bool renderedDark;
        private enum Navigation { Visit, Back, Forward, ParentFallback }
        private Navigation pending;
        private int backDepth;
        private int forwardDepth;

        // Smart auto-refresh state (FileSystemWatcher + debounce/throttle + activation fingerprint fallback)
        private FileSystemWatcher watcher;
        private string watchedPath;
        private bool watchActive;
        private DispatcherTimer refreshDebounce;
        private DateTime lastAutoRefreshUtc = DateTime.MinValue;
        private bool pendingDirChange;
        private bool pendingContentChange;
        private bool pendingRefresh;
        private string lastFingerprint;
        private int fingerprintVersion;
        private int autoRefreshCount;

        internal bool CanGoBack { get { return backDepth > 0; } }
        internal bool CanGoForward { get { return forwardDepth > 0; } }

        internal ShellPane(string path) { Current = path; }

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            parent = CreateWindowEx(0, "static", "", 0x56000000, 0, 0, 50, 50, hwndParent.Handle,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (parent == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Start));
            return new HandleRef(this, parent);
        }

        private void Start()
        {
            if (parent == IntPtr.Zero || browser != null || IsBlank) return;
            try
            {
                renderedDark = ProcessDark;
                SetProcessTheme(renderedDark);
                StyleNativeWindow(parent, renderedDark);
                var type = Type.GetTypeFromCLSID(new Guid("71F96385-DDD6-48D3-A0C1-AE06E8B055FB"));
                browser = (IExplorerBrowser)Activator.CreateInstance(type);
                // EBO_NOBORDER (0x40) MUST be set BEFORE Initialize() to avoid native black border frame.
                browser.SetOptions(0x40);
                RectNative rect;
                GetClientRect(parent, out rect);
                var settings = new FolderSettings { Mode=4, Flags=0x200001 };
                browser.Initialize(parent, ref rect, ref settings);
                initialized = true;
                browser.SetPropertyBag("QiyeFolders");
                StyleSubtree();
                sink = new NavigationSink();
                sink.ViewCreated = delegate {
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if (parent != IntPtr.Zero) StyleSubtree();
                    }));
                };
                sink.Completed = delegate(string path) {
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if (parent == IntPtr.Zero) return;
                        StyleSubtree();
                        // Explorer reports success even at the start of the travel log.
                        // Count completed visits only, and avoid bouncing back into a child
                        // after Backspace moved up from a freshly opened folder.
                        if (Ready && !Library.Same(Current,path))
                        {
                            if (pending==Navigation.Back) { backDepth=Math.Max(0,backDepth-1); forwardDepth++; }
                            else if (pending==Navigation.Forward) { backDepth++; forwardDepth=Math.Max(0,forwardDepth-1); }
                            else if (pending==Navigation.Visit) { backDepth++; forwardDepth=0; }
                            else if (pending==Navigation.ParentFallback) { forwardDepth=0; }
                        }
                        pending=Navigation.Visit;
                        Current = path;
                        Ready = true;
                        pendingRefresh = false;
                        pendingDirChange = false;
                        pendingContentChange = false;
                        CaptureFingerprintAsync(path, false);
                        if (watchActive) EnsureWatcher();
                        else StopWatcher();
                        if (Changed != null) Changed();
                    }));
                };
                sink.Failed = delegate {
                    Dispatcher.BeginInvoke(new Action(delegate {
                        pending=Navigation.Visit;
                        if (parent != IntPtr.Zero && Fault != null) Fault(I18n.T("err.folderInaccessible"));
                    }));
                };
                browser.Advise(sink, out cookie);
                subscribed = true;
                Navigate(Current);
            }
            catch (Exception ex) { Report(ex.Message); }
        }

        internal void ApplyNativeTheme(bool dark)
        {
            if (parent == IntPtr.Zero || browser == null || IsBlank) return;
            if (renderedDark == dark) { StyleSubtree(); return; }
            // DirectUIHWND latches its light/dark palette at creation time; recreate cleanly in-place.
            ReleaseBrowser();
            Ready = false;
            backDepth = 0;
            forwardDepth = 0;
            pending = Navigation.Visit;
            if (Visibility == Visibility.Visible) Start();
        }

        private void ReleaseBrowser()
        {
            if (browser == null) return;
            if (sink != null) { sink.ViewCreated = null; sink.Completed = null; sink.Failed = null; }
            if (subscribed) { try { browser.Unadvise(cookie); } catch (COMException) { } }
            subscribed = false;
            if (initialized)
            {
                initialized = false;
                try { browser.Destroy(); } catch (COMException) { }
            }
            Marshal.ReleaseComObject(browser);
            browser = null;
        }

        private void Report(string message)
        {
            Dispatcher.BeginInvoke(new Action(delegate {
                if (parent != IntPtr.Zero && Fault != null) Fault(message);
            }));
        }

        internal void Navigate(string path)
        {
            Navigate(path, Navigation.Visit);
        }

        private void Navigate(string path, Navigation mode)
        {
            StopWatcher();
            if (browser == null)
            {
                Current = path;
                if (parent != IntPtr.Zero && !IsBlank) Start();
                return;
            }
            pending = mode;
            IntPtr id;
            try
            {
                Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out id, 0, IntPtr.Zero));
                try { browser.BrowseToIDList(id, 0); }
                finally { Marshal.FreeCoTaskMem(id); }
            }
            catch
            {
                pending = Navigation.Visit;
                throw;
            }
        }

        internal void SetWatchActive(bool active)
        {
            watchActive = active;
            if (!active)
            {
                StopWatcher();
                return;
            }
            if (!Ready || IsBlank || parent == IntPtr.Zero) return;
            EnsureWatcher();
            CheckForExternalChangesAsync();
        }

        internal void CheckForExternalChangesAsync()
        {
            if (!Ready || IsBlank || parent == IntPtr.Zero) return;
            CaptureFingerprintAsync(Current, true);
        }

        private void EnsureWatcher()
        {
            if (!watchActive || !Ready || IsBlank || parent == IntPtr.Zero)
            {
                StopWatcher();
                return;
            }
            if (watcher != null && Library.Same(watchedPath, Current)) return;
            StopWatcher();
            try
            {
                if (!Directory.Exists(Current)) return;
                var fsw = new FileSystemWatcher(Current) {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                   NotifyFilters.LastWrite | NotifyFilters.Size,
                    InternalBufferSize = 16384
                };
                fsw.Created += OnFsEvent;
                fsw.Deleted += OnFsEvent;
                fsw.Renamed += OnFsRenamed;
                fsw.Changed += OnFsChanged;
                fsw.Error += OnFsError;
                fsw.EnableRaisingEvents = true;
                watcher = fsw;
                watchedPath = Current;
            }
            catch
            {
                StopWatcher();
            }
        }

        private void StopWatcher()
        {
            var fsw = watcher;
            watcher = null;
            watchedPath = null;
            if (refreshDebounce != null) refreshDebounce.Stop();
            if (fsw != null)
            {
                try
                {
                    fsw.EnableRaisingEvents = false;
                    fsw.Created -= OnFsEvent;
                    fsw.Deleted -= OnFsEvent;
                    fsw.Renamed -= OnFsRenamed;
                    fsw.Changed -= OnFsChanged;
                    fsw.Error -= OnFsError;
                    fsw.Dispose();
                }
                catch { }
            }
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e)
        {
            QueueAutoRefresh(true, true);
        }

        private void OnFsRenamed(object sender, RenamedEventArgs e)
        {
            QueueAutoRefresh(true, true);
        }

        private void OnFsChanged(object sender, FileSystemEventArgs e)
        {
            QueueAutoRefresh(false, true);
        }

        private void OnFsError(object sender, ErrorEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(StopWatcher));
        }

        private void QueueAutoRefresh(bool possibleDirChange, bool contentChange)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                if (parent == IntPtr.Zero || !Ready || IsBlank || !watchActive) return;
                if (possibleDirChange) pendingDirChange = true;
                if (contentChange) pendingContentChange = true;
                pendingRefresh = true;
                ScheduleDebounce(360);
            }));
        }

        private void ScheduleDebounce(int delayMs)
        {
            if (refreshDebounce == null)
            {
                refreshDebounce = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
                refreshDebounce.Tick += OnDebounceTick;
            }
            refreshDebounce.Stop();
            refreshDebounce.Interval = TimeSpan.FromMilliseconds(delayMs);
            refreshDebounce.Start();
        }

        private bool IsUserInteracting()
        {
            // Never interrupt active inline rename (focus on Edit control inside ShellPane) or mouse drag/context menu.
            if (HasNativeFocus && !HasFileListFocus) return true;
            var cls = new StringBuilder(64);
            IntPtr focus = GetFocus();
            if (focus != IntPtr.Zero)
            {
                GetClassName(focus, cls, cls.Capacity);
                string c = cls.ToString();
                if (c.IndexOf("Edit", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            if ((GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0) return true;
            return false;
        }

        private void OnDebounceTick(object sender, EventArgs e)
        {
            if (refreshDebounce != null) refreshDebounce.Stop();
            if (!pendingRefresh || parent == IntPtr.Zero || !Ready || IsBlank) return;
            if (Visibility != Visibility.Visible) return;

            if (IsUserInteracting())
            {
                ScheduleDebounce(550);
                return;
            }

            double elapsedMs = (DateTime.UtcNow - lastAutoRefreshUtc).TotalMilliseconds;
            if (elapsedMs < 1100)
            {
                ScheduleDebounce(Math.Max(200, (int)(1150 - elapsedMs)));
                return;
            }

            ExecuteSmartRefresh(pendingDirChange, pendingContentChange);
        }

        private void ExecuteSmartRefresh(bool notifyTree, bool forceViewRefresh)
        {
            pendingRefresh = false;
            pendingDirChange = false;
            pendingContentChange = false;
            lastAutoRefreshUtc = DateTime.UtcNow;
            string path = Current;
            if (String.IsNullOrEmpty(path) || !Directory.Exists(path)) return;

            try
            {
                // Push native Shell change notification first for minimal-flicker incremental sync.
                SHChangeNotify(0x00001000, 0x2005, path, IntPtr.Zero);
            }
            catch { }

            if (forceViewRefresh)
            {
                try { RefreshView(); }
                catch (COMException) { }
            }

            autoRefreshCount++;
            CaptureFingerprintAsync(path, false);

            if (notifyTree && SubfoldersChanged != null)
                SubfoldersChanged(path);
        }

        private static string ComputeDirectoryFingerprint(string path, out int dirCount)
        {
            dirCount = 0;
            try
            {
                var info = new DirectoryInfo(path);
                if (!info.Exists) return null;
                int count = 0;
                long hash = info.LastWriteTimeUtc.Ticks;
                long totalSize = 0;
                foreach (var entry in info.EnumerateFileSystemInfos())
                {
                    count++;
                    bool isDir = false;
                    try
                    {
                        isDir = (entry.Attributes & FileAttributes.Directory) != 0;
                        if (isDir) dirCount++;
                        else
                        {
                            var fi = entry as FileInfo;
                            if (fi != null) totalSize += fi.Length;
                        }
                        hash = (hash * 397L) ^ entry.Name.ToLowerInvariant().GetHashCode() ^ entry.LastWriteTimeUtc.Ticks;
                    }
                    catch { }
                    if (count >= 2500) break;
                }
                return count + "|" + dirCount + "|" + totalSize + "|" + hash;
            }
            catch { return null; }
        }

        private void CaptureFingerprintAsync(string path, bool refreshIfChanged)
        {
            int ver = ++fingerprintVersion;
            string prev = lastFingerprint;
            Task.Run(delegate {
                int dirs;
                string fp = ComputeDirectoryFingerprint(path, out dirs);
                if (fp == null) return;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (ver != fingerprintVersion || parent == IntPtr.Zero || !Library.Same(Current, path)) return;
                    bool changed = refreshIfChanged && prev != null && fp != prev;
                    bool dirChanged = false;
                    if (changed)
                    {
                        try
                        {
                            var p1 = prev.Split('|');
                            var p2 = fp.Split('|');
                            dirChanged = p1.Length > 1 && p2.Length > 1 && p1[1] != p2[1];
                        }
                        catch { }
                    }
                    lastFingerprint = fp;
                    if (changed && Ready && Visibility == Visibility.Visible)
                    {
                        if (IsUserInteracting())
                        {
                            pendingRefresh = true;
                            if (dirChanged) pendingDirChange = true;
                            pendingContentChange = true;
                            ScheduleDebounce(550);
                        }
                        else
                        {
                            ExecuteSmartRefresh(dirChanged, true);
                        }
                    }
                }));
            });
        }

        internal void Travel(bool back)
        {
            if (browser == null) return;
            if (back && backDepth <= 0) return;
            if (!back && forwardDepth <= 0) return;
            pending = back ? Navigation.Back : Navigation.Forward;
            try { browser.BrowseToIDList(IntPtr.Zero, back ? 0x4000U : 0x8000U); }
            catch (COMException) { pending = Navigation.Visit; }
        }

        internal void Backspace()
        {
            if (!Ready || pending!=Navigation.Visit) return;
            if (backDepth>0) { Travel(true); return; }
            var up=Directory.GetParent(Current);
            if (up==null) return;
            Navigate(up.FullName, Navigation.ParentFallback);
        }

        internal void RefreshView()
        {
            if (!Ready) return;
            var view = GetView();
            try { view.Refresh(); }
            finally { Marshal.ReleaseComObject(view); }
        }

        private IShellView GetView()
        {
            Guid iid = typeof(IShellView).GUID;
            IShellView view;
            browser.GetCurrentView(ref iid, out view);
            return view;
        }

        internal bool OwnsHandle(IntPtr hwnd)
        {
            return parent != IntPtr.Zero && (hwnd == parent || IsChild(parent, hwnd));
        }

        internal bool HasNativeFocus
        {
            get { return parent != IntPtr.Zero && IsChild(parent, GetFocus()); }
        }

        internal bool HasFileListFocus
        {
            get
            {
                var name=new StringBuilder(80);
                GetClassName(GetFocus(),name,name.Capacity);
                string control=name.ToString();
                return control=="DirectUIHWND" || control=="SysListView32" || control=="SHELLDLL_DefView";
            }
        }

        internal bool Translate(ref MSG msg)
        {
            if (browser == null || !Ready) return false;
            try
            {
                var view = GetView();
                try { return view.TranslateAccelerator(ref msg) == 0; }
                finally { Marshal.ReleaseComObject(view); }
            }
            catch (COMException) { return false; }
        }

        protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 5)
            {
                RectNative rect;
                if (GetClientRect(hwnd, out rect) && rect.Right > 0 && rect.Bottom > 0)
                {
                    if (browser == null && !IsBlank) Start();
                    else if (initialized)
                    {
                        try { browser.SetRect(IntPtr.Zero, rect); }
                        catch (COMException) { }
                    }
                }
            }
            return base.WndProc(hwnd, msg, wp, lp, ref handled);
        }

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            StopWatcher();
            parent = IntPtr.Zero;
            Ready = false;
            ReleaseBrowser();
            DestroyWindow(hwnd.Handle);
        }
    }
}
