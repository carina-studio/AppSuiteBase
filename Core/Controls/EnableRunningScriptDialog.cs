using CarinaStudio.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Dialog to let user enable script running.
/// </summary>
public class EnableRunningScriptDialog : CommonDialog<bool>
{
    // Fields.
    MessageDialog? shownDialog;


    /// <inheritdoc/>
    protected override async Task<bool> ShowDialogCore(Avalonia.Controls.Window? owner)
    {
        // check state
        var app = Application.CurrentOrNull;
        if (app == null)
            return false;
        if (app.Settings.GetValueOrDefault(SettingKeys.EnableRunningScript))
            return true;

        // confirm, the dialog is kept to be closed by TryCloseDialog()
        this.shownDialog = new MessageDialog
        {
            Buttons = MessageDialogButtons.OKCancel,
            CustomOKText = app.GetObservableString("Common.Enable"),
            DefaultResult = MessageDialogResult.Cancel,
            Icon = MessageDialogIcon.Warning,
            Message = app.GetObservableString("EnableRunningScriptDialog.Message"),
        };
        MessageDialogResult result;
        try
        {
            result = await this.shownDialog.ShowDialog(owner);
        }
        finally
        {
            this.shownDialog = null;
        }

        // enable running script
        if (result == MessageDialogResult.OK)
        {
            app.Settings.SetValue(SettingKeys.EnableRunningScript, true);
            return true;
        }
        return false;
    }


    /// <inheritdoc/>
    /// <remarks>
    /// The dialog is closed without enabling running script, so that <see cref="CommonDialog{TResult}.ShowDialog"/> gives false.
    /// </remarks>
    public override bool TryCloseDialog()
    {
        this.VerifyAccess();
        return this.shownDialog?.TryCloseDialog(MessageDialogResult.Cancel) ?? false;
    }
}