using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using System;
using System.ComponentModel;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Helper class to keep window above other windows of application while application is active.
/// </summary>
class WindowApplicationTopmostHelper
{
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
        this.topmostValueToken = this.topmostValueToken.DisposeAndReturnNull();

        // set state below the value set explicitly
        if (this.isAttachedToApp)
            this.topmostValueToken = this.window.SetValue(WindowBase.TopmostProperty, this.app.IsActive, BindingPriority.Style);
    }
}