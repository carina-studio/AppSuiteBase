using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CarinaStudio.AppSuite.Native;
using CarinaStudio.Configuration;
using CarinaStudio.Logging;
using CarinaStudio.Threading;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite;

partial class AppSuiteApplication
{
    // Constants.
    const string WindowsRunOnceKeyPath = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";


    // Fields.
    readonly Dictionary<object, nint> baseWndProcPointers = new();
    bool isMessageWindowWndProcAttached;
    IntPtr windowsCloakingEventHook;
    Win32.ITaskbarList3? windowsTaskbarList;
    Win32.IVirtualDesktopManager? windowsVirtualDesktopManager;
    // ReSharper disable once CollectionNeverQueried.Local
    readonly Dictionary<object, Win32.WNDPROC> wndProcStubDelegates = new();


    // Apply current theme mode on given window.
    void ApplyThemeModeOnWindows(Window window)
    {
        if (!Platform.IsWindows11OrAbove)
            return;
        if (window.IsExtendedIntoWindowDecorations || window.WindowDecorations == WindowDecorations.None)
            return;
        var hWnd = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (hWnd != IntPtr.Zero)
        {
            // setup window corner
            var cornerPreference = (int)Win32.DWMWCP.ROUND;
            var result = Win32.DwmSetWindowAttribute(hWnd, Win32.DWMWA.WINDOW_CORNER_PREFERENCE, cornerPreference, sizeof(int));
            if (result != IntPtr.Zero)
            {
                this.Logger.LogWarning("Failed to set corner preference of window '{title}', result: {result}", window.Title, result);
                Marshal.SetLastSystemError(0);
            }
            

            // enable/disable dark mode
            var darkMode = this.EffectiveThemeMode == ThemeMode.Dark ? 1 : 0; // size of BOOL is same as DWORD
            result = Win32.DwmSetWindowAttribute(hWnd, Win32.DWMWA.USE_IMMERSIVE_DARK_MODE, darkMode, sizeof(int));
            if (result != IntPtr.Zero)
            {
                this.Logger.LogWarning("Failed to set dark mode of window '{title}', result: {result}", window.Title, result);
                Marshal.SetLastSystemError(0);
            }
            
            // setup title bar color
            var titleBarColor = this.FindResourceOrDefault<Color>("Color/Window.TitleBar");
            var win32Color = (titleBarColor.B << 16) | (titleBarColor.G << 8) | titleBarColor.R;
            result = Win32.DwmSetWindowAttribute(hWnd, Win32.DWMWA.CAPTION_COLOR, win32Color, sizeof(int));
            if (result != IntPtr.Zero)
            {
                this.Logger.LogWarning("Failed to set caption color of window '{title}', result: {result}", window.Title, result);
                Marshal.SetLastSystemError(0);
            }
        }
    }


    // Attach to internal message window to catch unhandled exception.
    void AttachToMessageWindow()
    {
        if (this.isMessageWindowWndProcAttached)
            return;
        var win32PlatformType = typeof(Win32PlatformOptions).Assembly.GetType("Avalonia.Win32.Win32Platform") ?? throw new PlatformNotSupportedException("Class Avalonia.Win32.Win32Platform not found.");
        var instanceField = win32PlatformType.GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new PlatformNotSupportedException("Field Avalonia.Win32.Win32Platform.s_instance not found.");
        var messageHwndField = win32PlatformType.GetField("_hwnd", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new PlatformNotSupportedException("Field Avalonia.Win32.Win32Platform._hwnd not found.");
        var hWnd = (IntPtr)messageHwndField.GetValue(instanceField.GetValue(null))!;
        if (hWnd != IntPtr.Zero)
        {
            AttachWndProc(hWnd);
            this.isMessageWindowWndProcAttached = true;
        }
        else
            Logger.LogError("No message window to attach WndProc");
    }
    
    
    // Attach window procedure to given window.
    void AttachWndProc(object window)
    {
        // check state
        if (this.baseWndProcPointers.ContainsKey(window))
            return;
        
        // check handle
        var topLevel = window as TopLevel;
        var hWnd = default(IntPtr);
        if (topLevel is not null)
            hWnd = topLevel.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        else if (window is IntPtr intPtr)
            hWnd = intPtr;
        if (hWnd == IntPtr.Zero)
        {
            if (topLevel is not null)
                this.Logger.LogError("No handle for TopLevel {id:x8} to attach WndProc", topLevel.GetHashCode());
            else
                this.Logger.LogError("No handle for {window} to attach WndProc", window);
            return;
        }

        // get current window procedure
        var baseWndProc = Win32.GetWindowLongPtr(hWnd, Win32.GWL.WNDPROC);
        if (baseWndProc == IntPtr.Zero)
        {
            if (topLevel is not null)
                this.Logger.LogError("Base WndProc not found for TopLevel {id:x8} to attach WndProc", topLevel.GetHashCode());
            else
                this.Logger.LogError("Base WndProc not found for window {hWnd} to attach WndProc", hWnd);
            return;
        }
        this.baseWndProcPointers.Add(window, baseWndProc);

        // prepare stub to attach window procedure
        IntPtr WndProcStub(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                return Win32.CallWindowProc(baseWndProc, hWnd, Msg, wParam, lParam);
            }
            catch (Exception ex)
            {
                if (topLevel is not null)
                {
                    this.Logger.LogWarning(ex, "Unhandled exception occurred in application lifetime caught by WndProc of TopLevel {id:x8}", topLevel.GetHashCode());
                    LogToConsole($"Unhandled exception occurred in application lifetime caught by WndProc of TopLevel {topLevel.GetHashCode():x8}: {ex.GetType().Name}, {ex.Message}");
                }
                else
                {
                    this.Logger.LogWarning(ex, "Unhandled exception occurred in application lifetime caught by WndProc of window {hWnd}", hWnd);
                    LogToConsole($"Unhandled exception occurred in application lifetime caught by WndProc of window {hWnd}: {ex.GetType().Name}, {ex.Message}");
                }
                LogToConsole(ex.StackTrace);
                if (!this.HandleExceptionOccurredInApplicationLifetime(ex))
                    throw;
                this.Logger.LogWarning("Exception was handled");
                return Win32.DefWindowProc(hWnd, Msg, wParam, lParam);
            }
        }
        var wndProcStub = new Win32.WNDPROC(WndProcStub);
        this.wndProcStubDelegates.Add(window, wndProcStub); // keep delegate from GC

        // attach window procedure
        if (topLevel is not null)
        {
            this.Logger.LogTrace("Attach WndProc to TopLevel {id:x8}", topLevel.GetHashCode());
            Win32.SetWindowLongPtr(hWnd, Win32.GWL.WNDPROC, wndProcStub);
            topLevel.Closed += this.OnTopLevelClosedToDetachWndProc;
        }
        else
        {
            this.Logger.LogTrace("Attach WndProc to window {hWnd}", hWnd);
            Win32.SetWindowLongPtr(hWnd, Win32.GWL.WNDPROC, wndProcStub);
        }
    }


    // Detach window procedure from given TopLevel.
    void DetachWndProc(TopLevel topLevel)
    {
        // get handle
        var hWnd = topLevel.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        
        // get base window procedure
        if (!this.baseWndProcPointers.Remove(topLevel, out var baseWndProc))
        {
            this.Logger.LogError("Base WndProc not found for TopLevel {id:x8} to detach WndProc", topLevel.GetHashCode());
            return;
        }
        
        // detach window procedure
        this.Logger.LogTrace("Detach WndProc from TopLevel {id:x8}", topLevel.GetHashCode());
        if (hWnd != IntPtr.Zero)
            Win32.SetWindowLongPtr(hWnd, Win32.GWL.WNDPROC, baseWndProc);
        Dispatcher.UIThread.Post(() => this.wndProcStubDelegates.Remove(topLevel), DispatcherPriority.Background);
        topLevel.Closed -= this.OnTopLevelClosedToDetachWndProc;
    }
    
    
#pragma warning disable CA1416
    // Get text scale factor on macOS.
    Task<double> GetSystemTextScaleFactorOnWindowsAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<double>(cancellationToken);
        if (Platform.IsNotWindows)
            throw new Exception();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            var value = key?.GetValue("TextScaleFactor");
            if (value is IConvertible convertible)
            {
                var textScaleFactor = convertible.ToDouble(null) / 100;
                if (textScaleFactor > 0)
                    return Task.FromResult(textScaleFactor);
                this.Logger.LogError("Unexpected system text scale factor: {scaleFactor}", textScaleFactor);
            }
            else
                this.Logger.LogError("Unknown type of system text scale factor: {type}", value?.GetType().Name);
            return Task.FromResult(1.0);
        }
        catch (Exception ex)
        {
            if (ex is TaskCanceledException)
                throw;
            this.Logger.LogError(ex, "Unable to system text scale factor on Windows");
            return Task.FromResult(1.0);
        }
    }
#pragma warning restore CA1416


#pragma warning disable CA1416
    // Get current system theme mode on Windows.
    ThemeMode GetWindowsThemeMode()
    {
        if (!Platform.IsWindows10OrAbove)
            return this.FallbackThemeMode;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var themeValue = key?.GetValue("AppsUseLightTheme");
            if (themeValue is IConvertible convertible)
                return convertible.ToInt32(null) == 0 ? ThemeMode.Dark : ThemeMode.Light;
            this.Logger.LogError("Failed to get system theme mode on Windows");
            return this.FallbackThemeMode;
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to get system theme mode on Windows");
            return this.FallbackThemeMode;
        }
    }
#pragma warning restore CA1416


#pragma warning disable CA1416
    // Check whether the process is running as Administrator or not.
    // Get ID of virtual desktop which contains the window.
    internal Guid? GetWindowsVirtualDesktopId(Window window)
    {
        // check state
        if (!this.SetupWindowsVirtualDesktopManager())
            return null;
        var hWnd = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (hWnd == IntPtr.Zero)
            return null;
        
        // get ID of virtual desktop
        try
        {
            var desktopId = this.windowsVirtualDesktopManager.GetWindowDesktopId(hWnd);
            return desktopId != Guid.Empty ? desktopId : null;
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Unable to get ID of virtual desktop of window");
            return null;
        }
    }


    static bool IsRunningAsAdministratorOnWindows()
    {
        if (Platform.IsNotWindows)
            return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
#pragma warning restore CA1416


    // Called when activation state of main window changed.
    void OnMainWindowActivationChangedOnWindows(bool isActive)
    {
        if (isActive)
            _ = this.UpdateSystemThemeModeAsync(true); // in case of system event was not received
    }


    // Called after closing TopLevel which is needed to be detached from WndProc.
    void OnTopLevelClosedToDetachWndProc(object? sender, EventArgs e)
    {
        if (Platform.IsWindows && sender is TopLevel topLevel)
            this.DetachWndProc(topLevel);
    }


    // Called when window was cloaked or uncloaked by system, which happens when the window is moved to another virtual desktop or virtual desktop is switched.
    [UnmanagedCallersOnly(CallConvs = [ typeof(CallConvStdcall) ])]
    static void OnWindowsCloakingEvent(IntPtr hWinEventHook, uint eventType, IntPtr hWnd, int idObject, int idChild, uint idEventThread, uint dwmsEventTime)
    {
        // check parameters
        if (idObject != (int)Win32.OBJID.WINDOW || hWnd == IntPtr.Zero)
            return;
        if (IAppSuiteApplication.CurrentOrNull is not AppSuiteApplication app)
            return;
        
        // notify main window, exception must not be thrown back to system
        try
        {
            foreach (var mainWindow in app.mainWindows)
            {
                if ((mainWindow.TryGetPlatformHandle()?.Handle).GetValueOrDefault() != hWnd)
                    continue;
                mainWindow.OnDesktopMayHaveChanged();
                break;
            }
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Error occurred while handling cloaking event of window");
        }
    }


#pragma warning disable CA1416
    // Called when user preference changed on Windows
    void OnWindowsUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        switch (e.Category)
        {
            case UserPreferenceCategory.General:
                this.SynchronizationContext.Post(() => _ = this.UpdateSystemThemeModeAsync(true));
                break;
            case UserPreferenceCategory.Locale:
                this.SynchronizationContext.Post(() => _ = this.UpdateCultureInfoAsync(true));
                break;
        }
    }
#pragma warning restore CA1416


    // Remove the RunOnce registry entry used to relaunch the application after a system reboot.
    // Best-effort cleanup: this method must not throw — it may be called during startup, shutdown,
    // or other paths where surfacing an exception would mask a more important error.
#pragma warning disable CA1416
    void RemoveRunOnceEntryForRestartOnWindows()
    {
        if (Platform.IsNotWindows)
            return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowsRunOnceKeyPath, writable: true);
            if (key?.GetValue(this.WindowsRunOnceEntryName) is not null)
            {
                key.DeleteValue(this.WindowsRunOnceEntryName, throwOnMissingValue: false);
                this.Logger.LogDebug("RunOnce entry deleted");
            }
        }
        catch
        {
            // Swallow all — registry I/O failure must never propagate from this method.
        }
    }
#pragma warning restore CA1416


    // Setup AppBuilder for Windows.
    static void SetupWindowsAppBuilder(AppBuilder builder, ISettings initSettings)
    {
        if (initSettings.GetValueOrDefault(InitSettingKeys.DisableAngle))
        {
            builder.With(new Win32PlatformOptions
            {
                RenderingMode = [ Win32RenderingMode.Wgl, Win32RenderingMode.Software ]
            });
        }
    }


    // Setup related objects for taskbar.
    [MemberNotNullWhen(true, nameof(windowsTaskbarList))]
    bool SetupWindowsTaskbarList()
    {
        // check state
        if (this.windowsTaskbarList is not null)
            return true;
        try
        {
            // create COM object
            Win32.CoInitialize();
            var result = Win32.CoCreateInstance(in Win32.CLSID_TaskBarList, IntPtr.Zero, Win32.CLSCTX.INPROC_SERVER, in Win32.IID_TaskBarList3, out var taskbarListPtr);
            if (taskbarListPtr == IntPtr.Zero)
            {
                this.Logger.LogError("Unable to create ITaskBarList3 object, result: {result}", result);
                return false;
            }

            // create runtime callable wrapper
            try
            {
                // the wrapper takes its own reference to the COM object
                this.windowsTaskbarList = Win32.ComWrappers.GetOrCreateObjectForComInstance(taskbarListPtr, CreateObjectFlags.None) as Win32.ITaskbarList3;
            }
            finally
            {
                Marshal.Release(taskbarListPtr);
            }
            if (this.windowsTaskbarList is null)
            {
                this.Logger.LogError("Unable to get implementation of ITaskBarList3");
                return false;
            }

            // initialize
            this.windowsTaskbarList.HrInit();
            return true;
        }
        catch (Exception ex)
        {
            // failed to setup
            this.Logger.LogError(ex, "Unable to setup ITaskBarList3");
            this.windowsTaskbarList = null;
            return false;
        }
    }


    // Setup object to access virtual desktops.
    [MemberNotNullWhen(true, nameof(windowsVirtualDesktopManager))]
    bool SetupWindowsVirtualDesktopManager()
    {
        // check state
        if (this.windowsVirtualDesktopManager is not null)
            return true;
        if (!Platform.IsWindows10OrAbove)
            return false;
        try
        {
            // create COM object
            Win32.CoInitialize();
            var result = Win32.CoCreateInstance(in Win32.CLSID_VirtualDesktopManager, IntPtr.Zero, Win32.CLSCTX.INPROC_SERVER, in Win32.IID_VirtualDesktopManager, out var managerPtr);
            if (managerPtr == IntPtr.Zero)
            {
                this.Logger.LogError("Unable to create IVirtualDesktopManager object, result: {result}", result);
                return false;
            }

            // create runtime callable wrapper
            try
            {
                // the wrapper takes its own reference to the COM object
                this.windowsVirtualDesktopManager = Win32.ComWrappers.GetOrCreateObjectForComInstance(managerPtr, CreateObjectFlags.None) as Win32.IVirtualDesktopManager;
            }
            finally
            {
                Marshal.Release(managerPtr);
            }
            if (this.windowsVirtualDesktopManager is null)
            {
                this.Logger.LogError("Unable to get implementation of IVirtualDesktopManager");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            // failed to setup
            this.Logger.LogError(ex, "Unable to setup IVirtualDesktopManager");
            this.windowsVirtualDesktopManager = null;
            return false;
        }
    }


    // Hook or unhook cloaking events of windows according to number of main windows.
    void UpdateWindowsCloakingEventHook()
    {
        // unhook if there is no main window
        if (this.mainWindows.IsEmpty() || !Platform.IsWindows10OrAbove)
        {
            if (this.windowsCloakingEventHook != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(this.windowsCloakingEventHook);
                this.windowsCloakingEventHook = IntPtr.Zero;
            }
            return;
        }
        
        // hook cloaking events of windows in all processes because cloaking is performed by system
        if (this.windowsCloakingEventHook != IntPtr.Zero)
            return;
        unsafe
        {
            delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int, int, uint, uint, void> callback = &OnWindowsCloakingEvent;
            this.windowsCloakingEventHook = Win32.SetWinEventHook(Win32.EVENT.OBJECT_CLOAKED, Win32.EVENT.OBJECT_UNCLOAKED, IntPtr.Zero, (IntPtr)callback, 0, 0, Win32.WINEVENT.OUTOFCONTEXT);
        }
        if (this.windowsCloakingEventHook == IntPtr.Zero)
            this.Logger.LogError("Unable to hook cloaking events of windows, error: {error}", Marshal.GetLastPInvokeError());
    }


    // Update progress of task bar item.
    internal void UpdateWindowsTaskBarProgress(Controls.Window window)
    {
        if (!this.SetupWindowsTaskbarList())
            return;
        var hWnd = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (hWnd == IntPtr.Zero)
            return;
        this.windowsTaskbarList.SetProgressValue(hWnd, (ulong)(window.TaskbarIconProgress * 1000 + 0.5), 1000UL);
    }


    // Update progress state of task bar item.
    internal void UpdateWindowsTaskBarProgressState(Controls.Window window)
    {
        if (!this.SetupWindowsTaskbarList())
            return;
        var hWnd = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (hWnd == IntPtr.Zero)
            return;
        this.windowsTaskbarList.SetProgressState(hWnd, window.TaskbarIconProgressState switch
        {
            Controls.TaskbarIconProgressState.Error => Win32.TBPF.ERROR,
            Controls.TaskbarIconProgressState.Indeterminate => Win32.TBPF.INDETERMINATE,
            Controls.TaskbarIconProgressState.Normal => Win32.TBPF.NORMAL,
            Controls.TaskbarIconProgressState.Paused => Win32.TBPF.PAUSED,
            _ => Win32.TBPF.NOPROGRESS,
        });
    }
    
    
    // Value name of the RunOnce entry used by this application instance. Namespaced by application
    // name so multiple AppSuite-based applications do not collide on the same key.
    string WindowsRunOnceEntryName => $"CarinaStudio.{this.Assembly.GetName().Name ?? this.Name}.RestoreAfterReboot";


    // Write a RunOnce registry entry so Windows relaunches the application with the
    // -restore-main-windows argument on next login. Called only from the ShutdownRequested
    // handler — i.e. when the OS is shutting the system down — so that user-initiated
    // graceful exits never create the entry.
#pragma warning disable CA1416
    void WriteRunOnceEntryForRestartOnWindows()
    {
        if (Platform.IsNotWindows)
            return;
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
        {
            this.Logger.LogWarning("Cannot determine exe path for RunOnce restart-after-reboot entry");
            return;
        }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(WindowsRunOnceKeyPath);
            if (this.RestoreMainWindowsAfterSystemReboot)
                key.SetValue(this.WindowsRunOnceEntryName, $"\"{exePath}\" {RestartedBySystemArgument} {RestoreMainWindowsArgument}");
            else
                key.SetValue(this.WindowsRunOnceEntryName, $"\"{exePath}\" {RestartedBySystemArgument}");
            this.Logger.LogDebug("RunOnce entry written for restart-after-reboot");
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Failed to write RunOnce entry for restart-after-reboot");
        }
    }
#pragma warning restore CA1416
}