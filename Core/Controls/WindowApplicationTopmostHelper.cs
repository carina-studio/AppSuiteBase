using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using CarinaStudio.AppSuite.Native;
using CarinaStudio.Threading;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Helper class to keep window above other windows of application while application is active.
/// </summary>
class WindowApplicationTopmostHelper
{
    // Constants.
    const int FixZOrderOnLinuxRetryInterval = 50;
    const int MaxFixZOrderOnLinuxRetryCount = 20;


    // Static Fields.
    static ILogger? StaticLogger;
    static IntPtr X11ActiveWindowAtom;
    static IntPtr X11ClientListStackingAtom;
    static IntPtr X11Display;
    static bool X11DisplayOpeningFailed;
    static IntPtr X11RestackWindowAtom;
    static IntPtr X11StateAboveAtom;
    static IntPtr X11StateAtom;


    // Fields.
    readonly IAppSuiteApplication app;
    ScheduledAction? fixZOrderOnLinuxAction;
    int fixZOrderOnLinuxRetryCount;
    bool isAttachedToApp;
    IDisposable? topmostValueToken;
    readonly CarinaStudio.Controls.Window window;


    // Constructor.
    public WindowApplicationTopmostHelper(CarinaStudio.Controls.Window window, IAppSuiteApplication app)
    {
        // keep references
        this.app = app;
        this.window = window;

        // attach to window
        window.GetObservable(Window.IsApplicationTopmostProperty).Subscribe(_ => this.Update());
        window.GetObservable(CarinaStudio.Controls.Window.IsOpenedProperty).Subscribe(_ => this.Update());
    }


    // Find the next visible window below given window in z-order.
    static IntPtr FindNextVisibleWindowOnWindows(IntPtr hwnd)
    {
        var nextHwnd = Win32.GetWindow(hwnd, Win32.GW.HWNDNEXT);
        while (nextHwnd != IntPtr.Zero && !Win32.IsWindowVisible(nextHwnd))
            nextHwnd = Win32.GetWindow(nextHwnd, Win32.GW.HWNDNEXT);
        return nextHwnd;
    }


    // Move window back to where it should be, because window manager (Mutter, for example) raises window when removing _NET_WM_STATE_ABOVE from it, including above the window of the application which became active.
    void FixZOrderOnLinux()
    {
        // check state
        if (!this.window.IsOpened || this.window.Topmost || this.app.IsActive)
            return;

        // get X window, the window is not managed by X11 if the handle is not an XID
        var platformHandle = this.window.TryGetPlatformHandle();
        if (platformHandle is null || platformHandle.HandleDescriptor != "XID" || platformHandle.Handle == IntPtr.Zero)
            return;
        var xWindow = platformHandle.Handle;

        // open connection to X server
        if (!TryOpenX11Display())
        {
            StaticLogger ??= this.app.LoggerFactory.CreateLogger(nameof(WindowApplicationTopmostHelper));
            if (!X11DisplayOpeningFailed)
            {
                X11DisplayOpeningFailed = true;
                StaticLogger.LogWarning("Unable to open X display to fix z-order of window");
            }
            return;
        }
        var root = X11.XDefaultRootWindow(X11Display);

        // wait for window manager to remove _NET_WM_STATE_ABOVE and raise the window, otherwise the window will be raised again after moving it
        var states = X11.GetWindowProperty32(X11Display, xWindow, X11StateAtom, X11.XA_ATOM);
        if (states is not null && Array.IndexOf(states, X11StateAboveAtom) >= 0)
        {
            if (this.fixZOrderOnLinuxRetryCount < MaxFixZOrderOnLinuxRetryCount)
            {
                ++this.fixZOrderOnLinuxRetryCount;
                this.fixZOrderOnLinuxAction?.Schedule(FixZOrderOnLinuxRetryInterval);
            }
            else
            {
                StaticLogger ??= this.app.LoggerFactory.CreateLogger(nameof(WindowApplicationTopmostHelper));
                StaticLogger.LogWarning("Window manager didn't remove _NET_WM_STATE_ABOVE from window in time, skip fixing z-order of window");
            }
            return;
        }

        // get stacking order of windows from bottom to top
        var stackingWindows = X11.GetWindowProperty32(X11Display, root, X11ClientListStackingAtom, X11.XA_WINDOW);
        if (stackingWindows is null)
            return;
        var index = Array.IndexOf(stackingWindows, xWindow);
        if (index < 0)
            return;

        // collect other visible and non-minimized windows of the application
        var appXWindows = new HashSet<IntPtr>();
        foreach (var appWindow in this.app.Windows)
        {
            if (ReferenceEquals(appWindow, this.window) || !appWindow.IsVisible || appWindow.WindowState == WindowState.Minimized)
                continue;
            var appPlatformHandle = appWindow.TryGetPlatformHandle();
            if (appPlatformHandle is not null && appPlatformHandle.HandleDescriptor == "XID" && appPlatformHandle.Handle != IntPtr.Zero)
                appXWindows.Add(appPlatformHandle.Handle);
        }

        // find the highest window of the application below the window, which the window should stay right above
        var anchorIndex = index - 1;
        while (anchorIndex >= 0 && !appXWindows.Contains(stackingWindows[anchorIndex]))
            --anchorIndex;

        // move window by _NET_RESTACK_WINDOW with source indication of pager, which is accepted by window manager even if the application is not active
        bool isRequestSent;
        if (anchorIndex >= 0)
        {
            // window manager moves window just above sibling only if it is below sibling, so lower it first, also because windows not managed by X11 (Wayland windows, for example) between the window and the sibling are not in the stacking order
            isRequestSent = X11.SendClientMessageToRoot(X11Display, xWindow, X11RestackWindowAtom, 2, IntPtr.Zero, X11.Below, IntPtr.Zero, IntPtr.Zero)
                            && X11.SendClientMessageToRoot(X11Display, xWindow, X11RestackWindowAtom, 2, stackingWindows[anchorIndex], X11.Above, IntPtr.Zero, IntPtr.Zero);
        }
        else
        {
            // without other window of the application, place right below the active window, or at the bottom when the active window is not managed by X11 (Wayland window, for example) and cannot be a sibling
            var activeXWindows = X11.GetWindowProperty32(X11Display, root, X11ActiveWindowAtom, X11.XA_WINDOW);
            var activeXWindow = activeXWindows is not null && activeXWindows.Length > 0 ? activeXWindows[0] : IntPtr.Zero;
            if (activeXWindow == xWindow)
                return;
            var activeIndex = activeXWindow != IntPtr.Zero ? Array.IndexOf(stackingWindows, activeXWindow) : -1;
            if (activeIndex > index)
                return;
            isRequestSent = X11.SendClientMessageToRoot(X11Display, xWindow, X11RestackWindowAtom, 2, activeIndex >= 0 ? activeXWindow : IntPtr.Zero, X11.Below, IntPtr.Zero, IntPtr.Zero);
        }

        // flush requests together so that window manager handles them at once
        X11.XFlush(X11Display);
        if (!isRequestSent)
        {
            StaticLogger ??= this.app.LoggerFactory.CreateLogger(nameof(WindowApplicationTopmostHelper));
            StaticLogger.LogWarning("Unable to request window manager to fix z-order of window");
        }
    }


    // Move window back to where it should be, because clearing HWND_TOPMOST places it above all non-topmost windows, including the windows which became above the application while it was topmost.
    void FixZOrderOnWindows()
    {
        // get window
        var hwnd = (this.window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (hwnd == IntPtr.Zero)
            return;

        // find the highest window of the application below the window, which the window should stay right above
        var processId = (uint)Environment.ProcessId;
        var anchorHwnd = FindNextVisibleWindowOnWindows(hwnd);
        while (anchorHwnd != IntPtr.Zero)
        {
            if (!Win32.IsIconic(anchorHwnd))
            {
                Win32.GetWindowThreadProcessId(anchorHwnd, out var anchorProcessId);
                if (anchorProcessId == processId)
                    break;
            }
            anchorHwnd = FindNextVisibleWindowOnWindows(anchorHwnd);
        }

        // choose the window to be placed after
        IntPtr insertAfterHwnd;
        if (anchorHwnd != IntPtr.Zero)
        {
            // place right above the highest window of the application
            insertAfterHwnd = Win32.GetWindow(anchorHwnd, Win32.GW.HWNDPREV);
            if (insertAfterHwnd == hwnd || insertAfterHwnd == IntPtr.Zero)
                return;
            if ((Win32.GetWindowLong(insertAfterHwnd, Win32.GWL.EXSTYLE) & (int)Win32.WS_EX.TOPMOST) != 0)
                return;
        }
        else
        {
            // without other window of the application, place behind the foreground window only if it is the one which was right behind the window
            var foregroundHwnd = Win32.GetForegroundWindow();
            if (foregroundHwnd == IntPtr.Zero)
                return;
            insertAfterHwnd = Win32.GetAncestor(foregroundHwnd, Win32.GA.ROOTOWNER);
            if (insertAfterHwnd == IntPtr.Zero)
                insertAfterHwnd = foregroundHwnd;
            var nextHwnd = FindNextVisibleWindowOnWindows(hwnd);
            if (nextHwnd == IntPtr.Zero || Win32.GetAncestor(nextHwnd, Win32.GA.ROOTOWNER) != insertAfterHwnd)
                return;
        }

        // move window
        if (!Win32.SetWindowPos(hwnd, insertAfterHwnd, 0, 0, 0, 0, Win32.SWP.NOACTIVATE | Win32.SWP.NOMOVE | Win32.SWP.NOSIZE))
        {
            StaticLogger ??= this.app.LoggerFactory.CreateLogger(nameof(WindowApplicationTopmostHelper));
            StaticLogger.LogWarning("Unable to fix z-order of window, error: {error}", Marshal.GetLastPInvokeError());
        }
    }


    // Called when property of application changed.
    void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IAppSuiteApplication.IsActive))
            this.UpdateTopmost();
    }


    // Set up topmost state of dialog according to its owner, unless it is set explicitly.
    public void SetUpDialogTopmost()
    {
        // check state
        var window = this.window;
        if (window.IsSet(Window.IsApplicationTopmostProperty) || window.IsSet(WindowBase.TopmostProperty))
            return;

        // check whether the owner is kept above other windows of application or not
        var owner = window.Owner;
        var isAppTopmost = owner switch
        {
            null => true,
            Window or Dialog or InputDialog => owner.GetValue(Window.IsApplicationTopmostProperty),
            _ => false,
        };

        // follow the owner
        if (isAppTopmost)
            window.SetValue(Window.IsApplicationTopmostProperty, true);
        else
            window.Topmost = owner!.Topmost;
    }


    // Open connection to X server and get atoms if needed.
    static bool TryOpenX11Display()
    {
        // check state
        if (X11Display != IntPtr.Zero)
            return true;
        if (X11DisplayOpeningFailed)
            return false;

        // open connection
        var display = X11.XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
            return false;

        // get atoms
        X11ActiveWindowAtom = X11.XInternAtom(display, "_NET_ACTIVE_WINDOW", false);
        X11ClientListStackingAtom = X11.XInternAtom(display, "_NET_CLIENT_LIST_STACKING", false);
        X11RestackWindowAtom = X11.XInternAtom(display, "_NET_RESTACK_WINDOW", false);
        X11StateAboveAtom = X11.XInternAtom(display, "_NET_WM_STATE_ABOVE", false);
        X11StateAtom = X11.XInternAtom(display, "_NET_WM_STATE", false);
        X11Display = display;
        return true;
    }


    // Attach to or detach from application, then update topmost state.
    void Update()
    {
        // attach to or detach from application
        var isAttachingToApp = this.window.IsOpened && this.window.GetValue(Window.IsApplicationTopmostProperty);
        if (this.isAttachedToApp != isAttachingToApp)
        {
            if (isAttachingToApp)
                this.app.PropertyChanged += this.OnAppPropertyChanged;
            else
                this.app.PropertyChanged -= this.OnAppPropertyChanged;
            this.isAttachedToApp = isAttachingToApp;
        }

        // update topmost state
        this.UpdateTopmost();
    }


    // Update topmost state according to whether the application is active or not.
    void UpdateTopmost()
    {
        // clear current state
        var wasTopmost = this.window.Topmost;
        this.topmostValueToken = this.topmostValueToken.DisposeAndReturnNull();

        // set state below the value set explicitly
        if (this.isAttachedToApp)
            this.topmostValueToken = this.window.SetValue(WindowBase.TopmostProperty, this.app.IsActive, BindingPriority.Style);

        // fix z-order after leaving topmost while other application is active
        if (wasTopmost && !this.window.Topmost && this.window.IsOpened && !this.app.IsActive)
        {
            if (Platform.IsWindows)
                this.FixZOrderOnWindows();
            else if (Platform.IsLinux)
            {
                this.fixZOrderOnLinuxAction ??= new ScheduledAction(this.FixZOrderOnLinux);
                this.fixZOrderOnLinuxRetryCount = 0;
                this.fixZOrderOnLinuxAction.Reschedule();
            }
        }

        // restore window minimized while the application was inactive (by showing desktop, for example) without activating it, because restoring other window doesn't restore it
        if (Platform.IsWindows && !wasTopmost && this.window.Topmost && this.window.IsOpened && this.app.IsActive && this.window.WindowState == WindowState.Minimized)
        {
            var hwnd = (this.window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
            if (hwnd != IntPtr.Zero)
                Win32.ShowWindow(hwnd, Win32.SW.SHOWNOACTIVATE);
        }
    }
}