using CarinaStudio.Controls;
using CarinaStudio.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// External dependencies dialog.
/// </summary>
public class ExternalDependenciesDialog : CommonDialog<object?>
{
    // Fields.
    ExternalDependency? focusedExternalDependency;
    ExternalDependenciesDialogImpl? shownDialog;


    /// <summary>
    /// Get or set the external dependency to be focused when showing dialog.
    /// </summary>
    public ExternalDependency? FocusedExternalDependency
    {
        get => this.focusedExternalDependency;
        set
        {
            this.VerifyAccess();
            this.VerifyShowing();
            this.focusedExternalDependency = value;
        }
    }


    /// <summary>
    /// Show dialog.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <returns>Task to showing dialog.</returns>
    public new Task ShowDialog(Avalonia.Controls.Window? owner) => base.ShowDialog(owner);


    /// <inheritdoc/>
    protected override async Task<object?> ShowDialogCore(Avalonia.Controls.Window? owner)
    {
        // create dialog
        var dialog = new ExternalDependenciesDialogImpl
        {
            FocusedExternalDependency = this.focusedExternalDependency,
            WindowStartupLocation = owner != null
                ? Avalonia.Controls.WindowStartupLocation.CenterOwner
                : Avalonia.Controls.WindowStartupLocation.CenterScreen,
        };
        this.SetUpTopmost(owner, dialog);

        // show dialog, which is kept to be closed by TryCloseDialog()
        this.shownDialog = dialog;
        try
        {
            return await (owner is not null
                ? dialog.ShowDialog<object?>(owner)
                : dialog.ShowDialog<object?>());
        }
        finally
        {
            this.shownDialog = null;
        }
    }


    /// <inheritdoc/>
    /// <remarks>
    /// The dialog cannot be closed while a required external dependency is unavailable.
    /// </remarks>
    public override bool TryCloseDialog()
    {
        this.VerifyAccess();
        return TryCloseDialog(this.shownDialog);
    }
}
