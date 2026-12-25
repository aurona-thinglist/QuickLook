using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace QuickLook
{
    /// <summary>
    /// Owns the hold-space / tap-space state machine.
    /// Uses a low-level keyboard hook AND a 20ms key-state poller as a fallback:
    /// on some machines (security software, virtual input stacks) the hook is installed
    /// successfully but never fires, while GetAsyncKeyState still sees the physical key.
    /// </summary>
    internal sealed class KeyboardController
    {
        const int TapThresholdMs = 260;
        const int HookGraceMs = 250;      // ignore the poller right after the hook handled a key
        const int ReopenGuardMs = 80;     // tiny debounce so fast space taps keep working

        enum State
        {
            Idle,
            Holding,
            Latched
        }

        State state = State.Idle;
        int pressTick;
        bool released;
        bool latchOnOpen;
        IntPtr foreground;
        PreviewWindow preview;
        Native.LowLevelKeyboardProc proc;
        IntPtr hook = IntPtr.Zero;
        Dispatcher dispatcher;
        DispatcherTimer pollTimer;
        bool pollSpaceDown;
        int pollTicks;
        int lastHookSpaceTick = -100000;
        int lastCloseTick = -100000;
        int lastSelectionCheck = -100000;

        public void Start()
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            proc = HookProc;
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
            {
                Log.Write("SetWindowsHookEx failed, win32=" + Marshal.GetLastWin32Error());
            }
            else
            {
                Log.Write("Keyboard hook installed.");
            }

            // Normal priority so the selection check still ticks while WPF is busy rendering a page.
            pollTimer = new DispatcherTimer(DispatcherPriority.Normal);
            pollTimer.Interval = TimeSpan.FromMilliseconds(20);
            pollTimer.Tick += OnPoll;
            pollTimer.Start();
            Log.Write("Key poller started (20ms).");

            // One-shot heartbeat so the log proves the poller actually runs.
            DispatcherTimer hb = new DispatcherTimer(DispatcherPriority.Background);
            hb.Interval = TimeSpan.FromSeconds(3);
            hb.Tick += delegate
            {
                hb.Stop();
                Log.Write("poll heartbeat: " + pollTicks + " ticks in 3s");
            };
            hb.Start();
        }

        public void Stop()
        {
            if (pollTimer != null) pollTimer.Stop();
            if (hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            if (preview != null)
            {
                PreviewWindow p = preview;
                preview = null;
                p.RequestClose();
            }
        }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;

                    if (down || up)
                    {
                        Native.KBDLLHOOKSTRUCT info = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                        if (info.vkCode == Native.VK_SPACE)
                        {
                            lastHookSpaceTick = Environment.TickCount;
                            bool swallow = down ? OnSpaceDownFromHook() : OnSpaceUpFromHook();
                            if (swallow) return (IntPtr)1;
                        }
                        else if (down && preview != null && preview.IsImageMode)
                        {
                            // In image mode the preview may not hold keyboard focus, so route the
                            // arrow keys through the global hook to keep the explorer grid moving.
                            int dx = 0, dy = 0;
                            if (info.vkCode == 0x25) dx = -1;
                            else if (info.vkCode == 0x27) dx = 1;
                            else if (info.vkCode == 0x26) dy = -1;
                            else if (info.vkCode == 0x28) dy = 1;
                            else
                            {
                                return Native.CallNextHookEx(hook, nCode, wParam, lParam);
                            }
                            preview.NavigateArrow(dx, dy);
                            return (IntPtr)1;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("HookProc exception: " + ex);
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void OnPoll(object sender, EventArgs e)
        {
            try
            {
                pollTicks++;
                if (state == State.Latched && preview != null && Environment.TickCount - lastSelectionCheck > 350)
                {
                    lastSelectionCheck = Environment.TickCount;
                    if (Native.GetForegroundWindow() == preview.ExplorerWindow)
                    {
                        TryRetargetFromSelection();
                    }
                }
                bool down = Native.IsKeyDown(Native.VK_SPACE);
                if (down && !pollSpaceDown)
                {
                    pollSpaceDown = true;
                    IntPtr fgNow = Native.GetForegroundWindow();
                    Log.Write("poll: space down detected, state=" + state
                        + " fg='" + Native.GetClassNameOf(fgNow)
                        + "' focus='" + Native.GetClassNameOf(Native.GetFocusWindow(fgNow)) + "'");
                    if (state == State.Latched)
                    {
                        if (Environment.TickCount - lastHookSpaceTick > HookGraceMs)
                        {
                            if (!TryRetargetFromSelection())
                            {
                                Log.Write("poll: space down while latched, closing");
                                ClosePreview();
                            }
                        }
                        return;
                    }
                    if (state == State.Idle && !HasModifier())
                    {
                        if (Environment.TickCount - lastHookSpaceTick < HookGraceMs) return;
                        if (Environment.TickCount - lastCloseTick < ReopenGuardMs) return;

                        IntPtr fg = Native.GetForegroundWindow();
                        ShellWindowKind kind = ShellContext.GetShellWindowKind(fg);
                        if (kind != ShellWindowKind.None)
                        {
                            Log.Write("poll: space down on " + kind);
                            BeginHold(fg, kind);
                        }
                        else
                        {
                            string top = Native.GetClassNameOf(fg);
                            if (top == "CabinetWClass" || top == "Progman" || top == "WorkerW")
                            {
                                IntPtr focus = Native.GetFocusWindow(fg);
                                Log.Write("poll: space down on shell top=" + top + " but focus='" + Native.GetClassNameOf(focus) + "' is not a file list; ignoring");
                            }
                        }
                    }
                }
                else if (!down && pollSpaceDown)
                {
                    pollSpaceDown = false;
                    if (state == State.Holding)
                    {
                        if (Environment.TickCount - lastHookSpaceTick > HookGraceMs)
                        {
                            Log.Write("poll: space up");
                            HandleSpaceUp();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("poll exception: " + ex);
            }
        }

        bool OnSpaceDownFromHook()
        {
            IntPtr dbgFg = Native.GetForegroundWindow();
            Log.Write("hook: space down state=" + state + " fg='" + Native.GetClassNameOf(dbgFg)
                + "' focus='" + Native.GetClassNameOf(Native.GetFocusWindow(dbgFg)) + "'");

            // A latched window is closed by the same key press that opened it;
            // do it here so it also works when the preview window never got focus.
            if (state == State.Latched)
            {
                if (TryRetargetFromSelection()) return true;
                Log.Write("hook: space down while latched, closing");
                ClosePreview();
                return true;
            }

            if (state == State.Idle && !HasModifier())
            {
                if (Environment.TickCount - lastCloseTick < ReopenGuardMs) return true;

                IntPtr fg = Native.GetForegroundWindow();
                ShellWindowKind kind = ShellContext.GetShellWindowKind(fg);
                if (kind != ShellWindowKind.None)
                {
                    Log.Write("hook: space down on " + kind);
                    BeginHold(fg, kind);
                    return true;
                }

                string top = Native.GetClassNameOf(fg);
                if (top == "CabinetWClass" || top == "Progman" || top == "WorkerW")
                {
                    IntPtr focus = Native.GetFocusWindow(fg);
                    Log.Write("hook: space down on shell top=" + top + " but focus='" + Native.GetClassNameOf(focus) + "' is not a file list; ignoring");
                }
            }

            // Swallow auto-repeat while the key is physically held.
            if (state == State.Holding) return true;

            return false;
        }

        bool TryRetargetFromSelection()
        {
            try
            {
                if (preview == null) return false;
                IntPtr hwnd = preview.ExplorerWindow;
                if (hwnd == IntPtr.Zero) return false;
                ShellWindowKind kind = ShellContext.GetShellWindowKind(hwnd);
                if (kind == ShellWindowKind.None) return false;
                List<VideoItem> vids = ShellContext.GetSelectedVideos(hwnd, kind);
                if (vids == null || vids.Count == 0) return false;
                List<string> shown = preview.PreviewedPaths;
                if (shown.Count == vids.Count)
                {
                    bool same = true;
                    for (int i = 0; i < vids.Count; i++)
                    {
                        if (!string.Equals(shown[i], vids[i].Path, StringComparison.OrdinalIgnoreCase)) { same = false; break; }
                    }
                    if (same) return false;
                }
                Log.Write("selection changed while latched (" + shown.Count + " -> " + vids.Count + "), switching preview");
                preview.Retarget(vids);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("TryRetargetFromSelection failed: " + ex.Message);
                return false;
            }
        }

        bool OnSpaceUpFromHook()
        {
            if (state != State.Holding) return false;
            HandleSpaceUp();
            return true;
        }

        void BeginHold(IntPtr fg, ShellWindowKind kind)
        {
            state = State.Holding;
            pressTick = Environment.TickCount;
            released = false;
            latchOnOpen = false;
            foreground = fg;
            Log.Write("holding on " + kind + ", reading selection...");
            dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(OpenFromSelection));
        }

        void HandleSpaceUp()
        {
            released = true;
            int held = Environment.TickCount - pressTick;
            bool tap = held < TapThresholdMs;

            if (preview == null)
            {
                // Selection is still being read; decide once the window is up.
                latchOnOpen = tap;
                return;
            }

            if (tap) Latch();
            else ClosePreview();
        }

        void OpenFromSelection()
        {
            try
            {
                if (state != State.Holding) return;
                if (foreground == IntPtr.Zero || !Native.IsWindow(foreground))
                {
                    Reset();
                    return;
                }

                ShellWindowKind kind = ShellContext.GetShellWindowKind(foreground);
                if (kind == ShellWindowKind.None)
                {
                    Reset();
                    return;
                }

                List<VideoItem> videos = ShellContext.GetSelectedVideos(foreground, kind);
                Log.Write("selection read: " + videos.Count + " video(s)");
                if (videos.Count == 0)
                {
                    Reset();
                    return;
                }

                if (released && !latchOnOpen)
                {
                    // Held long, released before the window appeared: nothing to show.
                    Reset();
                    return;
                }

                preview = new PreviewWindow(videos, 0);
                preview.Closed += OnPreviewClosed;
                preview.Show();
                try { preview.Activate(); } catch { }
                try
                {
                    IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(preview).Handle;
                    Native.SetForegroundWindow(hwnd);
                }
                catch { }
                Log.Write("preview opened: " + videos[0].Path);

                if (released)
                {
                    Latch();
                }
            }
            catch (Exception ex)
            {
                Log.Write("OpenFromSelection failed: " + ex);
                Reset();
            }
        }

        void Latch()
        {
            state = State.Latched;
            if (preview != null)
            {
                try { preview.Activate(); } catch { }
                try
                {
                    IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(preview).Handle;
                    Native.SetForegroundWindow(hwnd);
                }
                catch { }
            }
        }

        void OnPreviewClosed(object sender, EventArgs e)
        {
            preview = null;
            lastCloseTick = Environment.TickCount;
            Reset();
        }

        void ClosePreview()
        {
            if (preview != null)
            {
                lastCloseTick = Environment.TickCount;
                preview.RequestClose();
                return;
            }
            lastCloseTick = Environment.TickCount;
            Reset();
        }

        void Reset()
        {
            state = State.Idle;
            released = false;
            latchOnOpen = false;
            if (foreground != IntPtr.Zero && Native.IsWindow(foreground))
            {
                try { Native.SetForegroundWindow(foreground); } catch { }
            }
            foreground = IntPtr.Zero;
        }

        static bool HasModifier()
        {
            return Native.IsKeyDown(Native.VK_SHIFT)
                || Native.IsKeyDown(Native.VK_CONTROL)
                || Native.IsKeyDown(Native.VK_MENU)
                || Native.IsKeyDown(Native.VK_LWIN)
                || Native.IsKeyDown(Native.VK_RWIN);
        }
    }
}
