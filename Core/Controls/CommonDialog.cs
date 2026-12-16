using Avalonia;
using CarinaStudio.Threading;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Base class of AppSuite common dialog.
/// </summary>
public abstract class CommonDialog<TResult> : IThreadDependent
{
    // Fields.
    readonly Thread thread = Thread.CurrentThread;
    object? title;


    /// <summary>
    /// Bind given value to property of dialog.
    /// </summary>
    /// <param name="dialog">Dialog.</param>
    /// <param name="property">Property.</param>
    /// <param name="value">Value.</param>
    /// <returns><see cref="IDisposable"/> represents bound value.</returns>
    protected IDisposable BindValueToDialog(CarinaStudio.Controls.Window dialog, StyledProperty<string?> property, object? value)
    {
        if (value == null)
            return EmptyDisposable.Default;
        if (value is string stringValue)
        {
            dialog.SetValue(property, stringValue);
            return EmptyDisposable.Default;
        }
        if (value is IObservable<string?> stringObservable)
            return dialog.Bind(property, stringObservable);
        if (value is IObservable<object?> observable)
        {
            return observable.Subscribe(it =>
            {
                dialog.SetValue(property, it?.ToString());
            });
        }
        dialog.SetValue(property, value.ToString());
        return EmptyDisposable.Default;
    }


    /// <summary>
    /// Check whether current thread is the thread which object depends on or not.
    /// </summary>
    /// <returns>True if current thread is the thread which object depends on.</returns>
    public bool CheckAccess() => Thread.CurrentThread == this.thread;


    /// <summary>
    /// Check whether dialog is showing or not.
    /// </summary>
    public bool IsShowing { get; private set; }
    
    
    /// <summary>
    /// Set up topmost of dialog according to the state of its owner window.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="dialog">Dialog to be set up.</param>
    protected void SetUpTopmost(Avalonia.Controls.Window? owner, Avalonia.Controls.Window dialog)
    {
        var isAppTopmost = owner switch
        {
            null => true,
            Window asOwnerWindow => asOwnerWindow.IsApplicationTopmost,
            Dialog asOwnerDialog => asOwnerDialog.IsApplicationTopmost,
            InputDialog asOwnerDialog => asOwnerDialog.IsApplicationTopmost,
            _ => false,
        };
        if (isAppTopmost)
        {
            if (dialog is Window asDialogWindow)
                asDialogWindow.IsApplicationTopmost = true;
            else if (dialog is Dialog asDialog)
                asDialog.IsApplicationTopmost = true;
            else if (dialog is InputDialog asInputDialog)
                asInputDialog.IsApplicationTopmost = true;
            else
                dialog.Topmost = owner?.Topmost ?? true;
        }
        else
            dialog.Topmost = owner!.Topmost;
    }


    /// <summary>
	/// Show dialog.
	/// </summary>
	/// <param name="owner">Owner window.</param>
	/// <returns>Task to get result of dialog.</returns>
	public async Task<TResult> ShowDialog(Avalonia.Controls.Window? owner)
    {
        // check state
        this.VerifyAccess();
        this.VerifyShowing();

        // update state
        this.IsShowing = true;

        // show dialog
        try
        {
            return await this.ShowDialogCore(owner);
        }
        finally
        {
            this.IsShowing = false;
        }
    }


    /// <summary>
    /// Called to show dialog and get result.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <returns>Task to get result.</returns>
    protected abstract Task<TResult> ShowDialogCore(Avalonia.Controls.Window? owner);


    /// <summary>
    /// Get <see cref="SynchronizationContext"/>.
    /// </summary>
    public SynchronizationContext SynchronizationContext { get; } = SynchronizationContext.Current ?? throw new InvalidOperationException("No SynchronizationContext on current thread.");


    /// <summary>
	/// Get or set title of dialog.
	/// </summary>
	public object? Title
    {
        get => this.title;
        set
        {
            this.VerifyAccess();
            this.VerifyShowing();
            this.title = value;
        }
    }


    /// <summary>
    /// Try closing the dialog being shown without decision of user.
    /// </summary>
    /// <returns>True if the dialog is being closed, false if the dialog is not being shown or it cannot be closed without decision of user.</returns>
    /// <remarks>
    /// The task returned by <see cref="ShowDialog"/> completes with the result which the implementation chooses to represent dismissing the dialog. The default implementation returns false.
    /// </remarks>
    public virtual bool TryCloseDialog() => false;


    /// <summary>
    /// Try closing the window of dialog being shown, for implementing <see cref="TryCloseDialog()"/> of dialog whose window gives the result representing dismissing when it is closed.
    /// </summary>
    /// <param name="dialog">Window of dialog, or null if dialog is not being shown.</param>
    /// <returns>True if the window has been closed, false if it is not being shown or it refused to be closed.</returns>
    protected static bool TryCloseDialog(CarinaStudio.Controls.Window? dialog)
    {
        // check state
        if (dialog is null || !dialog.IsOpened)
            return false;

        // close
        dialog.Close();
        return dialog.IsClosed;
    }


    /// <summary>
    /// Throw <see cref="InvalidOperationException"/> if dialog is showing.
    /// </summary>
    protected void VerifyShowing()
    {
        if (this.IsShowing)
            throw new InvalidOperationException("Cannot perform operation when dialog is showing.");
    }
}
