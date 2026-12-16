using CarinaStudio.Threading;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Dialog to let user select the directory to import application data.
/// </summary>
public class ApplicationDataImportDirectorySelectionDialog : CommonDialog<string?>
{
    // Fields.
    bool isClosingRequested;
    bool showConfirmation = true;
    Func<bool>? shownDialogCloser;


    /// <summary>
    /// Get or set whether confirmation should be shown or not before selecting the directory.
    /// </summary>
    public bool ShowConfirmation
    {
        get => this.showConfirmation;
        set
        {
            this.VerifyAccess();
            this.VerifyShowing();
            this.showConfirmation = value;
        }
    }
    
    
    /// <inheritdoc/>
    protected override async Task<string?> ShowDialogCore(Avalonia.Controls.Window? owner)
    {
        // check state
        if (owner is null || IAppSuiteApplication.CurrentOrNull is not AppSuiteApplication app)
            return null;
        this.isClosingRequested = false;
        
        // confirm
        if (this.showConfirmation)
        {
            var confirmationResult = await this.ShowMessageDialogAsync(new MessageDialog
            {
                Buttons = MessageDialogButtons.OKCancel,
                DefaultResult = MessageDialogResult.Cancel,
                Icon = MessageDialogIcon.Warning,
                Message = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Confirmation"),
                Title = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
            }, owner);
            if (confirmationResult != MessageDialogResult.OK || this.isClosingRequested || !owner.IsVisible)
                return null;
        }
        
        // select directory
        string? directory;
        while (true)
        {
            var dirList = await owner.StorageProvider.OpenFolderPickerAsync(new()
            {
                AllowMultiple = false,
                Title = app.GetString("ApplicationDataImportDirectorySelectionDialog.Title")
            });
            if (dirList.Count != 1)
                return null;
            var directoryUri = dirList[0].Path;
            if (!owner.IsVisible)
                return null;
            if (directoryUri.Scheme == "file")
            {
                directory = directoryUri.LocalPath;
                break;
            }
            await this.ShowMessageDialogAsync(new MessageDialog
            {
                Icon = MessageDialogIcon.Warning,
                Message = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.LocalDirectoriesOnly"),
                Title = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
            }, owner);
            if (this.isClosingRequested || !owner.IsVisible)
                return null;
        }
        
        // validate directory
        var validationStartTimestamp = Stopwatch.GetTimestamp();
        var processingDialog = new ProcessingDialog
        {
            Message = app.GetObservableString("Common.Validating")
        };
        _ = processingDialog.ShowDialog(owner);
        var isValidDirectory = await app.ValidateApplicationDataImportAsync(directory, CancellationToken.None);
        var validationDelay = 1000 - (long)Stopwatch.GetElapsedTime(validationStartTimestamp).TotalMilliseconds;
        if (validationDelay > 0)
            await Task.Delay((int)validationDelay);
        processingDialog.Complete();
        if (!owner.IsVisible)
            return null;
        if (!isValidDirectory)
        {
            var confirmationResult = await this.ShowMessageDialogAsync(new MessageDialog
            {
                Buttons = MessageDialogButtons.YesNo,
                DefaultResult = MessageDialogResult.No,
                Icon = MessageDialogIcon.Warning,
                Message = new FormattedString().Also(it =>
                {
                    it.Arg1 = directory;
                    it.Bind(FormattedString.FormatProperty, app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.DirectoryValidationFailed"));
                }),
                Title = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
            }, owner);
            if (confirmationResult != MessageDialogResult.Yes || this.isClosingRequested)
                return null;
        }
        return directory;
    }


    // Show message dialog which is kept to be closed by TryCloseDialog().
    async Task<MessageDialogResult> ShowMessageDialogAsync(MessageDialog dialog, Avalonia.Controls.Window owner)
    {
        this.shownDialogCloser = dialog.TryCloseDialog;
        try
        {
            return await dialog.ShowDialog(owner);
        }
        finally
        {
            this.shownDialogCloser = null;
        }
    }


    /// <inheritdoc/>
    /// <remarks>
    /// The dialog is closed without directory, so that <see cref="CommonDialog{TResult}.ShowDialog"/> gives null. It cannot be closed while selecting or validating the directory, or while asking whether to use a directory which failed validation.
    /// </remarks>
    public override bool TryCloseDialog()
    {
        // check state
        this.VerifyAccess();
        if (this.shownDialogCloser is null)
            return false;

        // close the message dialog being shown, the request is recorded first because selecting may go on right after closing it
        this.isClosingRequested = true;
        if (this.shownDialogCloser())
            return true;
        this.isClosingRequested = false;
        return false;
    }
}