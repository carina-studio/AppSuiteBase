using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using CarinaStudio.AppSuite.Native;
using Microsoft.Extensions.Logging;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Helper class to keep window above other windows of application while application is active.
/// </summary>
class WindowApplicationTopmostHelper
{
    // Static Fields.
    static ILogger? StaticLogger;


    // Fields.
    readonly IAppSuiteApplication app;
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
        window.GetObservable(Dialog.IsApplicationTopmostProperty).Subscribe(_ => this.Update());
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


    // Attach to or detach from application, then update topmost state.
    void Update()
    {
        // attach to or detach from application
        var isAttachingToApp = this.window.IsOpened && this.window.GetValue(Dialog.IsApplicationTopmostProperty);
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
        if (Platform.IsWindows && wasTopmost && !this.window.Topmost && this.window.IsOpened && !this.app.IsActive)
            this.FixZOrderOnWindows();

        // restore window minimized while the application was inactive (by showing desktop, for example) without activating it, because restoring other window doesn't restore it
        if (Platform.IsWindows && !wasTopmost && this.window.Topmost && this.window.IsOpened && this.app.IsActive && this.window.WindowState == WindowState.Minimized)
        {
            var hwnd = (this.window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
            if (hwnd != IntPtr.Zero)
                Win32.ShowWindow(hwnd, Win32.SW.SHOWNOACTIVATE);
        }
    }
}