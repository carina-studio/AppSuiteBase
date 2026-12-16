using CarinaStudio.Controls;
using CarinaStudio.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Dialog to edit PATH environment variable.
/// </summary>
public class PathEnvVarEditorDialog : CommonDialog<bool>
{
    // Fields.
    PathEnvVarEditorDialogImpl? shownDialog;


    /// <summary>
    /// Initialize new <see cref="PathEnvVarEditorDialog"/> instance.
    /// </summary>
    public PathEnvVarEditorDialog()
    { }


    /// <summary>
    /// Check whether dialog is supported on current platform or not.
    /// </summary>
    public static bool IsSupported => Platform.IsMacOS || Platform.IsWindows;


    /// <summary>
    /// Called to show dialog and get result.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <returns>Task to get result.</returns>
    protected override async Task<bool> ShowDialogCore(Avalonia.Controls.Window? owner)
    {
        if (IsSupported)
        {
            // create dialog
            var dialog = new PathEnvVarEditorDialogImpl
            {
                WindowStartupLocation = owner != null
                    ? Avalonia.Controls.WindowStartupLocation.CenterOwner
                    : Avalonia.Controls.WindowStartupLocation.CenterScreen,
            };
            this.SetUpTopmost(owner, dialog);

            // show dialog, which is kept to be closed by TryCloseDialog()
            this.shownDialog = dialog;
            try
            {
                var result = await (owner != null ? dialog.ShowDialog<bool?>(owner) : dialog.ShowDialog<bool?>());
                return result.GetValueOrDefault();
            }
            finally
            {
                this.shownDialog = null;
            }
        }
        return false;
    }


    /// <inheritdoc/>
    /// <remarks>
    /// The dialog is closed without saving, so that <see cref="CommonDialog{TResult}.ShowDialog"/> gives false. It cannot be closed while saving.
    /// </remarks>
    public override bool TryCloseDialog()
    {
        this.VerifyAccess();
        return TryCloseDialog(this.shownDialog);
    }
}