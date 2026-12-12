using CarinaStudio.MacOS.AppKit;
using CarinaStudio.MacOS.ObjectiveC;
using System;

namespace CarinaStudio.AppSuite.Native;

/// <summary>
/// Monitor of notifications on macOS which indicate that the space (desktop) containing a window may have been changed.
/// </summary>
/// <remarks>
/// System doesn't notify application when its window is moved to another space. The monitor observes switching of
/// active space and changes of occlusion state of window instead, which happen when the window is moved into or out of
/// the active space, so that the space of window can be checked again.
/// </remarks>
class MacOSSpaceChangeMonitor : IDisposable
{
    // Constants.
    const string ObserverClassName = "CarinaStudioSpaceChangeMonitor";


    // Static fields.
    static NSString? ActiveSpaceDidChangeNotification;
    static Selector? ActiveSpaceDidChangeSelector;
    static Selector? NotificationCenterSelector;
    static Class? ObserverClass;
    static Selector? SharedWorkspaceSelector;
    static NSString? WindowDidChangeOcclusionStateNotification;
    static Selector? WindowDidChangeOcclusionStateSelector;


    // Fields.
    readonly Action callback;
    bool isDisposed;
    readonly NSObject observer;
    readonly NSNotificationCenter workspaceNotificationCenter;


    // Constructor.
    /// <summary>
    /// Initialize new <see cref="MacOSSpaceChangeMonitor"/> instance.
    /// </summary>
    /// <param name="window">Window to monitor.</param>
    /// <param name="callback">Action to be called when the space containing the window may have been changed.</param>
    public MacOSSpaceChangeMonitor(NSWindow window, Action callback)
    {
        // create observer
        this.callback = callback;
        var cls = GetObserverClass();
        var observerHandle = NSObject.Initialize(cls.Allocate());
        this.observer = NSObject.FromHandle(observerHandle, true).AsNonNull();
        cls.TrySetClrObject(observerHandle, this);

        // observe switching of active space
        ActiveSpaceDidChangeNotification ??= new NSString("NSWorkspaceActiveSpaceDidChangeNotification");
        ActiveSpaceDidChangeSelector ??= Selector.FromName("activeSpaceDidChange:");
        NotificationCenterSelector ??= Selector.FromName("notificationCenter");
        SharedWorkspaceSelector ??= Selector.FromName("sharedWorkspace");
        var workspaceHandle = NSObject.SendMessage<IntPtr>(Class.GetClass("NSWorkspace").AsNonNull().Handle, SharedWorkspaceSelector);
        var workspaceNotificationCenterHandle = NSObject.SendMessage<IntPtr>(workspaceHandle, NotificationCenterSelector);
        this.workspaceNotificationCenter = NSObject.FromHandle<NSNotificationCenter>(workspaceNotificationCenterHandle).AsNonNull();
        this.workspaceNotificationCenter.AddObserver(this.observer, ActiveSpaceDidChangeSelector, ActiveSpaceDidChangeNotification, null);

        // observe occlusion state of window
        WindowDidChangeOcclusionStateNotification ??= new NSString("NSWindowDidChangeOcclusionStateNotification");
        WindowDidChangeOcclusionStateSelector ??= Selector.FromName("windowDidChangeOcclusionState:");
        NSNotificationCenter.Default.AddObserver(this.observer, WindowDidChangeOcclusionStateSelector, WindowDidChangeOcclusionStateNotification, window);
    }


    /// <inheritdoc/>
    public void Dispose()
    {
        // skip if disposed
        if (this.isDisposed)
            return;
        this.isDisposed = true;

        // unregister from notifications
        NSNotificationCenter.Default.RemoveObserver(this.observer);
        this.workspaceNotificationCenter.RemoveObserver(this.observer);

        // release objects
        GetObserverClass().TrySetClrObject(this.observer.Handle, null);
        ((IDisposable)this.observer).Dispose();
        ((IDisposable)this.workspaceNotificationCenter).Dispose();
    }


    // Get or define class of observer.
    static Class GetObserverClass()
    {
        ObserverClass ??= Class.DefineClass(Class.GetClass("NSObject").AsNonNull(), ObserverClassName, cls =>
        {
            // handle switching of active space
            cls.DefineMethod<IntPtr>("activeSpaceDidChange:", (self, _, _) =>
            {
                if (cls.TryGetClrObject<MacOSSpaceChangeMonitor>(self, out var monitor))
                    monitor.OnNotificationReceived();
            });

            // handle changes of occlusion state of window
            cls.DefineMethod<IntPtr>("windowDidChangeOcclusionState:", (self, _, _) =>
            {
                if (cls.TryGetClrObject<MacOSSpaceChangeMonitor>(self, out var monitor))
                    monitor.OnNotificationReceived();
            });
        });
        return ObserverClass;
    }


    // Called when notification which indicates that the space may have been changed received.
    void OnNotificationReceived()
    {
        if (!this.isDisposed)
            this.callback();
    }
}
