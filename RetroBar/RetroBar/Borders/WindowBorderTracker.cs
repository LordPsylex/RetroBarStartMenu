using ManagedShell.Common.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using static RetroBar.Borders.BorderNative;

namespace RetroBar.Borders
{
    /// <summary>
    /// Keeps track of the windows of all programs, and gives them a border. Lives on a thread of its own.
    /// Windows tells us about changes afterwards. Nothing of ours is loaded into other programs.
    /// </summary>
    internal sealed class WindowBorderTracker : IDisposable
    {
        // New and restored windows fly in, and a border would be there too soon
        private const int AppearMilliseconds = 230;
        // So that the program can draw its contents in the new size
        private const int SettleMilliseconds = 50;
        private const int MaxMissedMoves = 4;
        private const int SearchEveryChecks = 4;
        private const int MaxFailures = 10;

        private readonly Dictionary<IntPtr, WindowBorder> _borders = new Dictionary<IntPtr, WindowBorder>();
        private readonly Dictionary<IntPtr, long> _appearing = new Dictionary<IntPtr, long>();
        private readonly HashSet<IntPtr> _ignored = new HashSet<IntPtr>();
        // Windows animates the real title bar when a window is maximized, minimized or restored, so that is off for these
        private readonly HashSet<IntPtr> _withoutAnimation = new HashSet<IntPtr>();
        // With what their border looked like, or null if they had none
        private readonly Dictionary<IntPtr, BorderLook> _minimized = new Dictionary<IntPtr, BorderLook>();
        private readonly Dictionary<IntPtr, BorderAnimation> _animations = new Dictionary<IntPtr, BorderAnimation>();
        private readonly List<IntPtr> _hooks = [];
        // Windows calls this, so it has to stay in memory
        private readonly WinEventProc _eventProc;
        private readonly DispatcherTimer _appearTimer;
        private readonly DispatcherTimer _checkTimer;
        private readonly uint _ownProcess = (uint)Environment.ProcessId;
        private readonly uint _testMessage = RegisterWindowMessage("RetroBar.WindowBorders.Test");
        private BorderPainter _painter;
        private readonly IntPtr _desktop = GetDesktopWindow();
        private IntPtr _foreground;
        // Could not be put in place, so only the timer tries that again
        private IntPtr _misplaced;
        private int _checkCount;
        private int _failureCount;

        /// <summary>
        /// Called when things keep going wrong.
        /// </summary>
        public event Action<Exception> Failed;

        public WindowBorderTracker(BorderTheme theme)
        {
            _painter = new BorderPainter(theme);
            _eventProc = HandleEvent;
            _foreground = GetForegroundWindow();

            _appearTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(40) };
            _appearTimer.Tick += (_, _) => Try(AddAppeared);
            _checkTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            _checkTimer.Tick += (_, _) => Try(Check);
        }

        public void Start()
        {
            AddHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
            AddHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND);
            // The mouse going down on a title bar, and up again
            AddHook(EVENT_SYSTEM_CAPTURESTART, EVENT_SYSTEM_MOVESIZEEND);
            AddHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_REORDER);
            AddHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_NAMECHANGE);
            AddHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED);
            Search();
            _checkTimer.Start();
        }

        public void SetTheme(BorderTheme theme)
        {
            _painter = new BorderPainter(theme);

            foreach (WindowBorder border in _borders.Values)
            {
                border.SetPainter(_painter);
            }
        }

        public void Dispose()
        {
            _appearTimer.Stop();
            _checkTimer.Stop();
            _hooks.ForEach(hook => UnhookWinEvent(hook));
            _hooks.Clear();

            foreach (BorderAnimation animation in _animations.Values.ToList())
            {
                animation.Dispose();
            }

            _animations.Clear();

            foreach (WindowBorder border in _borders.Values)
            {
                border.Dispose();
            }

            _borders.Clear();

            foreach (IntPtr window in _withoutAnimation)
            {
                SetAnimation(window, true);
            }

            _withoutAnimation.Clear();
        }

        private void AddHook(uint first, uint last)
        {
            IntPtr hook = SetWinEventHook(first, last, IntPtr.Zero, _eventProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

            if (hook != IntPtr.Zero)
            {
                _hooks.Add(hook);
            }
        }

        private void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                // One strange window is no reason to stop
                _failureCount++;
                ShellLogger.Warning($"WindowBorderTracker: {e.Message}");

                if (_failureCount == MaxFailures)
                {
                    Failed?.Invoke(e);
                }
            }
        }

        private void HandleEvent(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint threadId, uint time)
        {
            // There are a lot of these, so leave quickly
            if (eventType == EVENT_OBJECT_REORDER)
            {
                // Clicking a window puts it above everything, its border included
                if (window == _desktop)
                {
                    Try(() => KeepInPlace(GetForegroundWindow()));
                }

                return;
            }

            if (eventType is >= EVENT_SYSTEM_CAPTURESTART and <= EVENT_SYSTEM_MOVESIZEEND)
            {
                Try(() => KeepInPlace(window));
                return;
            }

            if (objectId != OBJID_WINDOW || childId != 0 || window == IntPtr.Zero)
            {
                return;
            }

            if (eventType is EVENT_OBJECT_LOCATIONCHANGE or EVENT_OBJECT_NAMECHANGE && !_borders.ContainsKey(window) && !_withoutAnimation.Contains(window))
            {
                return;
            }

            Try(() => HandleWindowEvent(eventType, window));
        }

        private void HandleWindowEvent(uint eventType, IntPtr window)
        {
            _borders.TryGetValue(window, out WindowBorder border);

            switch (eventType)
            {
                case EVENT_OBJECT_LOCATIONCHANGE:
                    if (border != null)
                    {
                        border.MissedMoves = 0;
                        Update(border);
                    }
                    else
                    {
                        // It was just restored
                        Add(window);
                    }
                    break;
                case EVENT_OBJECT_NAMECHANGE:
                    border?.UpdateText();
                    break;
                case EVENT_SYSTEM_FOREGROUND:
                    SetForeground(window);
                    break;
                case EVENT_OBJECT_DESTROY:
                    _ignored.Remove(window);
                    _withoutAnimation.Remove(window);
                    _minimized.Remove(window);
                    Remove(window);
                    break;
                case EVENT_OBJECT_HIDE:
                case EVENT_OBJECT_CLOAKED:
                    Remove(window);
                    break;
                case EVENT_SYSTEM_MINIMIZESTART:
                    _minimized[window] = border?.Look;

                    if (border != null && CanAnimate(window))
                    {
                        FlyToButton(StartAnimation(window, border.Look));
                    }

                    Remove(window);
                    break;
                case EVENT_OBJECT_SHOW:
                case EVENT_OBJECT_UNCLOAKED:
                case EVENT_SYSTEM_MINIMIZEEND:
                    _minimized.Remove(window);

                    if (_withoutAnimation.Contains(window))
                    {
                        Add(window);
                    }

                    // In case it isn't ready yet
                    if (!_borders.ContainsKey(window))
                    {
                        AddSoon(window);
                    }
                    break;
            }
        }

        private void SetForeground(IntPtr window)
        {
            if (_borders.TryGetValue(_foreground, out WindowBorder previous) && _foreground != window)
            {
                previous.SetActive(false);
            }

            _foreground = window;

            if (_borders.TryGetValue(window, out WindowBorder border))
            {
                // It came to the front, and left its border behind
                border.Restack();
                border.SetActive(true);
            }
            else
            {
                AddSoon(window);
            }
        }

        private void KeepInPlace(IntPtr window)
        {
            if (window == _misplaced || !_borders.TryGetValue(window, out WindowBorder border) || border.IsInPlace())
            {
                return;
            }

            border.Restack();

            if (!border.IsInPlace())
            {
                // Moving it causes another event, so this would go on forever
                _misplaced = window;
            }
        }

        private void Update(WindowBorder border)
        {
            if (BorderLayout.Create(border.Window) is BorderLayout layout)
            {
                border.Update(layout);
                ContinueAnimation(border.Window, layout);
            }
            else
            {
                // Such as a video that went full screen
                Remove(border.Window);
            }
        }

        private void AddSoon(IntPtr window)
        {
            if (!CanHaveBorder(window) || _appearing.ContainsKey(window))
            {
                return;
            }

            _appearing[window] = Environment.TickCount64 + AppearMilliseconds;
            _appearTimer.Start();
        }

        private void AddAppeared()
        {
            long now = Environment.TickCount64;

            foreach (IntPtr window in _appearing.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToList())
            {
                _appearing.Remove(window);
                Add(window);
            }

            if (_appearing.Count == 0)
            {
                _appearTimer.Stop();
            }
        }

        private void Add(IntPtr window)
        {
            if (!_borders.ContainsKey(window) && !_minimized.ContainsKey(window) && CanHaveBorder(window) && BorderLayout.Create(window) is BorderLayout layout)
            {
                // Doesn't mean anything to a program, but fails for those that run as administrator
                if (!PostMessage(window, _testMessage, IntPtr.Zero, IntPtr.Zero))
                {
                    _ignored.Add(window);
                    return;
                }

                WindowBorder border = new WindowBorder(window, _painter, layout, window == GetForegroundWindow());
                border.Refused += Ignore;
                border.Clicked += Click;
                _borders[window] = border;
                _appearing.Remove(window);

                if (!_withoutAnimation.Contains(window) && SetAnimation(window, false))
                {
                    _withoutAnimation.Add(window);
                }

                if (_animations.TryGetValue(window, out BorderAnimation animation) && animation.IsWaiting && animation.AwaitedMaximized == null)
                {
                    animation.EndAfter(SettleMilliseconds);
                }
            }
        }

        /// <summary>
        /// Restores a minimized window, from its button in the taskbar.
        /// </summary>
        /// <param name="restore">Restores the window itself.</param>
        public void Restore(IntPtr window, Action restore)
        {
            if (!IsIconic(window) || !CanAnimate(window) || !_minimized.TryGetValue(window, out BorderLook look) || look == null)
            {
                restore();
                return;
            }

            BorderAnimation animation = AddAnimation(window, look with { IsActive = true });
            animation.Show(look.Layout.Minimize(window, WindowBorderService.FindButton(window)), 0);
            animation.Fly(look.Layout, 1, () =>
            {
                restore();
                animation.Wait(null);
            });
        }

        /// <param name="send">Makes the window do it.</param>
        private void Click(WindowBorder border, BorderButton button, Action send)
        {
            if (button is BorderButton.Close or BorderButton.Help || !CanAnimate(border.Window))
            {
                send();
                return;
            }

            BorderLook look = border.Look;
            BorderAnimation animation = StartAnimation(border.Window, look);

            switch (button)
            {
                case BorderButton.Maximize:
                    // The window can't be hidden, so it stays small until this has covered the display
                    animation.Fly(look.Layout.Maximize(border.Window), 1, () =>
                    {
                        send();
                        animation.Wait(true);
                    });
                    break;
                case BorderButton.Restore:
                    send();
                    animation.Wait(false);
                    break;
                default:
                    send();
                    FlyToButton(animation);
                    break;
            }
        }

        private void ContinueAnimation(IntPtr window, BorderLayout layout)
        {
            if (!_animations.TryGetValue(window, out BorderAnimation animation) || animation.AwaitedMaximized != layout.IsMaximized)
            {
                return;
            }

            animation.SetSource(layout);

            if (layout.IsMaximized)
            {
                animation.Show(layout, 1);
                animation.EndAfter(SettleMilliseconds);
            }
            else if (animation.IsFlying)
            {
                animation.Redirect(layout);
            }
            else if (animation.IsWaiting)
            {
                // The window is small again, below this
                animation.Fly(layout, 1, animation.End);
            }
        }

        private bool CanAnimate(IntPtr window)
        {
            return !_animations.ContainsKey(window) && _withoutAnimation.Contains(window) && SystemParameters.MinimizeAnimation;
        }

        /// <summary>
        /// Puts a copy of the window exactly on top of it, so that the window can change below.
        /// </summary>
        private BorderAnimation StartAnimation(IntPtr window, BorderLook look)
        {
            BorderAnimation animation = AddAnimation(window, look);
            animation.Show(look.Layout, 1);
            DwmFlush();
            return animation;
        }

        private BorderAnimation AddAnimation(IntPtr window, BorderLook look)
        {
            BorderAnimation animation = new BorderAnimation(window, _painter, look);
            animation.Ended += ended =>
            {
                _animations.Remove(ended.Window);
                ended.Dispose();
            };
            _animations[window] = animation;
            return animation;
        }

        private static void FlyToButton(BorderAnimation animation)
        {
            IntPtr window = animation.Window;
            animation.Fly(animation.Layout.Minimize(window, WindowBorderService.FindButton(window)), 0, animation.End);
        }

        private static bool SetAnimation(IntPtr window, bool isOn)
        {
            int isDisabled = isOn ? 0 : 1;
            return DwmSetWindowAttribute(window, DWMWA_TRANSITIONS_FORCEDISABLED, ref isDisabled, sizeof(int)) == 0;
        }

        private void Ignore(WindowBorder border)
        {
            // Not right away, since the border is still busy
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() =>
            {
                _ignored.Add(border.Window);
                Remove(border.Window);
            }));
        }

        private void Remove(IntPtr window)
        {
            _appearing.Remove(window);

            if (_borders.Remove(window, out WindowBorder border))
            {
                border.Dispose();
            }
        }

        private bool CanHaveBorder(IntPtr window)
        {
            if (_ignored.Contains(window) || GetAncestor(window, GA_ROOT) != window)
            {
                return false;
            }

            GetWindowThreadProcessId(window, out uint process);
            return process != _ownProcess;
        }

        private void Search()
        {
            List<IntPtr> windows = [];
            EnumWindows((window, _) =>
            {
                windows.Add(window);
                return true;
            }, IntPtr.Zero);
            windows.Where(window => IsWindowVisible(window) && !_appearing.ContainsKey(window)).ToList().ForEach(Add);
        }

        /// <summary>
        /// Makes up for anything that Windows didn't tell us about.
        /// </summary>
        private void Check()
        {
            _misplaced = IntPtr.Zero;
            // Windows may not have told us that these were restored
            foreach (IntPtr window in _minimized.Keys.Where(window => !IsIconic(window)).ToList())
            {
                _minimized.Remove(window);
            }

            IntPtr foreground = GetForegroundWindow();

            if (foreground != IntPtr.Zero && foreground != _foreground)
            {
                SetForeground(foreground);
            }

            foreach (WindowBorder border in _borders.Values.ToList())
            {
                if (!IsWindow(border.Window) || BorderLayout.Create(border.Window) is not BorderLayout layout)
                {
                    Remove(border.Window);
                    continue;
                }

                if (border.Update(layout))
                {
                    border.MissedMoves++;

                    if (border.MissedMoves >= MaxMissedMoves)
                    {
                        // Programs that run as administrator don't tell us when they move, so the border would stay behind
                        _ignored.Add(border.Window);
                        Remove(border.Window);
                        continue;
                    }
                }

                if (!border.IsInPlace())
                {
                    border.Restack();
                }
            }

            _checkCount = (_checkCount + 1) % SearchEveryChecks;

            if (_checkCount == 0)
            {
                Search();
            }
        }
    }
}
