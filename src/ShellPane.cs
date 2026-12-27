using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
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
        public int OnViewCreated(IntPtr view) { return 0; }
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
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr id, uint flags, IntPtr attrs);

        internal string Current;
        internal bool Ready;
        internal Action Changed;
        internal Action<string> Fault;
        private IntPtr parent;
        private IExplorerBrowser browser;
        private NavigationSink sink;
        private uint cookie;
        private bool subscribed;
        private bool initialized;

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
            if (parent == IntPtr.Zero || browser != null) return;
            try
            {
                var type = Type.GetTypeFromCLSID(new Guid("71F96385-DDD6-48D3-A0C1-AE06E8B055FB"));
                browser = (IExplorerBrowser)Activator.CreateInstance(type);
                RectNative rect;
                GetClientRect(parent, out rect);
                var settings = new FolderSettings { Mode=4, Flags=0x200001 };
                browser.Initialize(parent, ref rect, ref settings);
                initialized = true;
                browser.SetOptions(0x40); // EBO_NOBORDER
                browser.SetPropertyBag("QiyeFolders");
                sink = new NavigationSink();
                sink.Completed = delegate(string path) {
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if (parent == IntPtr.Zero) return;
                        Current = path;
                        Ready = true;
                        if (Changed != null) Changed();
                    }));
                };
                sink.Failed = delegate { Report("该文件夹当前无法访问。"); };
                browser.Advise(sink, out cookie);
                subscribed = true;
                Navigate(Current);
            }
            catch (Exception ex) { Report(ex.Message); }
        }

        private void Report(string message)
        {
            Dispatcher.BeginInvoke(new Action(delegate {
                if (parent != IntPtr.Zero && Fault != null) Fault(message);
            }));
        }

        internal void Navigate(string path)
        {
            if (browser == null) { Current = path; return; }
            IntPtr id;
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out id, 0, IntPtr.Zero));
            try { browser.BrowseToIDList(id, 0); }
            finally { Marshal.FreeCoTaskMem(id); }
        }

        internal void Travel(bool back)
        {
            if (browser == null) return;
            try { browser.BrowseToIDList(IntPtr.Zero, back ? 0x4000U : 0x8000U); }
            catch (COMException) { /* End of native navigation history. */ }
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

        internal bool HasNativeFocus
        {
            get { return parent != IntPtr.Zero && IsChild(parent, GetFocus()); }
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
            if (msg == 5 && initialized)
            {
                RectNative rect;
                if (GetClientRect(hwnd, out rect) && rect.Right > 0 && rect.Bottom > 0)
                {
                    try { browser.SetRect(IntPtr.Zero, rect); }
                    catch (COMException) { }
                }
            }
            return base.WndProc(hwnd, msg, wp, lp, ref handled);
        }

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            parent = IntPtr.Zero;
            Ready = false;
            if (browser != null)
            {
                if (sink != null) { sink.Completed = null; sink.Failed = null; }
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
            DestroyWindow(hwnd.Handle);
        }
    }
}
