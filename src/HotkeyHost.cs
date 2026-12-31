using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Qiye
{
    /// <summary>
    /// Runs the WH_KEYBOARD_LL hook on its own dedicated message-loop thread so slow UI/Explorer
    /// operations can never trigger Windows' 300ms LowLevelHooksTimeout silent unhook.
    /// Also auto-rehooks on power resume and session unlock.
    /// </summary>
    internal sealed class WinEHookHost : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const uint WM_QUIT = 0x0012;
        private const uint WM_REHOOK = 0x0400 + 0x59;
        private const int LLKHF_INJECTED = 0x10;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_E = 0x45;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public int vkCode;
            public int scanCode;
            public int flags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMsg
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern int GetMessage(out NativeMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out NativeMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);
        [DllImport("user32.dll")]
        private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private readonly Action onTriggered;
        private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
        private Thread thread;
        private uint threadId;
        private IntPtr hookHandle;
        private LowLevelKeyboardProc hookProc;
        private volatile bool installed;
        private volatile bool disposed;

        private bool lWinDown, rWinDown, winEHeld, swallowEUp;

        internal bool IsInstalled { get { return installed; } }

        internal WinEHookHost(Action onTriggered)
        {
            this.onTriggered = onTriggered;
        }

        internal bool Start()
        {
            if (disposed) return false;
            if (thread != null && thread.IsAlive)
            {
                RequestRehook();
                return installed;
            }
            ready.Reset();
            thread = new Thread(RunLoop) {
                IsBackground = true,
                Name = "SuperEx.WinEHook",
                Priority = ThreadPriority.AboveNormal
            };
            thread.Start();
            ready.Wait(1500);
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                SystemEvents.SessionSwitch += OnSessionSwitch;
            }
            catch { }
            return installed;
        }

        internal void RequestRehook()
        {
            uint tid = threadId;
            if (!disposed && tid != 0)
                PostThreadMessage(tid, WM_REHOOK, IntPtr.Zero, IntPtr.Zero);
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) ScheduleRehook();
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock ||
                e.Reason == SessionSwitchReason.ConsoleConnect ||
                e.Reason == SessionSwitchReason.RemoteConnect)
                ScheduleRehook();
        }

        private void ScheduleRehook()
        {
            if (disposed) return;
            ThreadPool.QueueUserWorkItem(delegate {
                Thread.Sleep(500);
                RequestRehook();
            });
        }

        private void RunLoop()
        {
            threadId = GetCurrentThreadId();
            NativeMsg msg;
            PeekMessage(out msg, IntPtr.Zero, 0, 0, 0); // Force thread message queue creation before signaling ready
            hookProc = HookCallback;
            InstallHook();
            ready.Set();

            while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WM_REHOOK && !disposed)
                    InstallHook();
            }

            UninstallHook();
            threadId = 0;
        }

        private void InstallHook()
        {
            UninstallHook();
            lWinDown = rWinDown = winEHeld = swallowEUp = false;
            IntPtr hMod = GetModuleHandle(null);
            hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, hookProc, hMod, 0);
            installed = hookHandle != IntPtr.Zero;
        }

        private void UninstallHook()
        {
            if (hookHandle != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hookHandle);
                hookHandle = IntPtr.Zero;
            }
            installed = false;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && lParam != IntPtr.Zero)
            {
                var info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if ((info.flags & LLKHF_INJECTED) == 0)
                {
                    int m = wParam.ToInt32();
                    bool down = m == WM_KEYDOWN || m == WM_SYSKEYDOWN;
                    bool up = m == WM_KEYUP || m == WM_SYSKEYUP;
                    int vk = info.vkCode;

                    if (vk == VK_LWIN) { lWinDown = down; if (up) winEHeld = false; }
                    else if (vk == VK_RWIN) { rWinDown = down; if (up) winEHeld = false; }
                    else if (vk == VK_E)
                    {
                        if (up && swallowEUp)
                        {
                            swallowEUp = false;
                            winEHeld = false;
                            return (IntPtr)1;
                        }
                        if (down)
                        {
                            bool asyncLWin = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0;
                            bool asyncRWin = (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;
                            // Reconcile tracked state with physical key state to prevent sticky Win after UAC/lock.
                            if (lWinDown && !asyncLWin) lWinDown = false;
                            if (rWinDown && !asyncRWin) rWinDown = false;
                            bool winDown = lWinDown || rWinDown || asyncLWin || asyncRWin;
                            bool otherMod = (GetAsyncKeyState(0x11) & 0x8000) != 0 ||
                                            (GetAsyncKeyState(0x12) & 0x8000) != 0 ||
                                            (GetAsyncKeyState(0x10) & 0x8000) != 0;
                            if (winDown && !otherMod)
                            {
                                if (!winEHeld)
                                {
                                    winEHeld = true;
                                    swallowEUp = true;
                                    // Dispatch asynchronously so this hook callback finishes in <0.05ms without re-entrancy.
                                    ThreadPool.QueueUserWorkItem(delegate {
                                        try
                                        {
                                            // Unassigned virtual key 0xE8 suppresses Start Menu when Win is released.
                                            keybd_event(0xE8, 0, 0, UIntPtr.Zero);
                                            keybd_event(0xE8, 0, 2, UIntPtr.Zero);
                                        }
                                        catch { }
                                        var cb = onTriggered;
                                        if (cb != null && !disposed) cb();
                                    });
                                }
                                return (IntPtr)1;
                            }
                        }
                    }
                }
            }
            return CallNextHookEx(hookHandle, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                SystemEvents.SessionSwitch -= OnSessionSwitch;
            }
            catch { }
            uint tid = threadId;
            if (tid != 0) PostThreadMessage(tid, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            if (thread != null && thread.IsAlive && Thread.CurrentThread != thread)
                thread.Join(800);
            ready.Dispose();
        }
    }
}
