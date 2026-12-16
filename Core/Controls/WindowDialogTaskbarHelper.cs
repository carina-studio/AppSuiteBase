using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using System;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Helper class to hide dialog with owner from taskbar and prevent minimizing it, leaving dialog without owner as a window with its own taskbar button.
/// </summary>
class WindowDialogTaskbarHelper
{
    // Fields.
    IDisposable? canMinimizeValueToken;
    IDisposable? showInTaskbarValueToken;
    readonly Avalonia.Controls.Window window;


    // Constructor.
    public WindowDialogTaskbarHelper(Avalonia.Controls.Window window)
    {
        // keep reference
        this.window = window;

        // attach to window, both happen before showing the platform window, and the owner is cleared before hiding it so it is not followed
        window.AddHandler(Avalonia.Controls.Window.WindowOpenedEvent, this.OnWindowOpened, RoutingStrategies.Direct);
        window.GetObservable(WindowBase.OwnerProperty).Subscribe(owner =>
        {
            if (owner is not null)
                this.Update();
        });
    }


    // Called when window is being shown.
    void OnWindowOpened(object? sender, RoutedEventArgs e) =>
        this.Update();


    // Update state of taskbar and minimizing according to the owner.
    void Update()
    {
        // clear current state
        this.canMinimizeValueToken = this.canMinimizeValueToken.DisposeAndReturnNull();
        this.showInTaskbarValueToken = this.showInTaskbarValueToken.DisposeAndReturnNull();

        // set state of dialog with owner below the value set explicitly
        if (this.window.Owner is null || !this.window.Classes.Contains("Dialog"))
            return;
        this.canMinimizeValueToken = this.window.SetValue(Avalonia.Controls.Window.CanMinimizeProperty, false, BindingPriority.StyleTrigger);
        this.showInTaskbarValueToken = this.window.SetValue(Avalonia.Controls.Window.ShowInTaskbarProperty, false, BindingPriority.StyleTrigger);
    }
}