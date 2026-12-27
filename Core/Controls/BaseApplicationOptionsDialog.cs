using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CarinaStudio.AppSuite.ViewModels;
using CarinaStudio.Controls;
using CarinaStudio.Threading;
using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Base implementation of dialog for application options.
/// </summary>
public abstract class BaseApplicationOptionsDialog : InputDialog<IAppSuiteApplication>
{
    // Static fields.
    static int OpenedDialogCount;


    // Fields.
    readonly TaskCompletionSource<ApplicationOptionsDialogResult> closingTaskSource = new();


    /// <summary>
    /// Initialize new <see cref="BaseApplicationOptionsDialog"/> instance.
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ApplicationOptions))]
    protected BaseApplicationOptionsDialog()
    {
        this.Classes.Add("Dialog");
        this.BindToResource(HeightProperty, "Double/ApplicationOptionsDialog.Height");
        this.BindToResource(MinHeightProperty, "Double/ApplicationOptionsDialog.MinHeight");
        this.BindToResource(MinWidthProperty, "Double/ApplicationOptionsDialog.MinWidth");
        this.SizeToContent = SizeToContent.Manual;
        this.BindToResource(TitleProperty, "String/ApplicationOptions");
        this.BindToResource(WidthProperty, "Double/ApplicationOptionsDialog.Width");
    }


    /// <summary>
    /// Check whether at least one <see cref="BaseApplicationOptionsDialog"/> instance is opened or not.
    /// </summary>
    public static bool HasOpenedDialogs => OpenedDialogCount > 0;


    /// <inheritdoc/>
    protected override Task<object?> GenerateResultAsync(CancellationToken cancellationToken)
    {
        if (this.DataContext is not ApplicationOptions options)
        {
            this.closingTaskSource.SetResult(ApplicationOptionsDialogResult.None);
            return Task.FromResult((object?)ApplicationOptionsDialogResult.None);
        }
        if (options.IsCustomScreenScaleFactorAdjusted
            || (options.IsDisableAngleSupported && options.IsDisableAngleChanged))
        {
            this.closingTaskSource.SetResult(ApplicationOptionsDialogResult.RestartApplicationNeeded);
            return Task.FromResult((object?)ApplicationOptionsDialogResult.RestartApplicationNeeded);
        }
        if (options.IsRestartingRootWindowsNeeded)
        {
            this.closingTaskSource.SetResult(ApplicationOptionsDialogResult.RestartMainWindowsNeeded);
            return Task.FromResult((object?)ApplicationOptionsDialogResult.RestartMainWindowsNeeded);
        }
        this.closingTaskSource.SetResult(ApplicationOptionsDialogResult.None);
        return Task.FromResult((object?)ApplicationOptionsDialogResult.None);
    }


    /// <summary>
    /// Get or set name of the section to scroll to and highlight when the dialog is opened.
    /// </summary>
    /// <remarks>The dialog shows its content from the top if the value is Null or empty.</remarks>
    public string? InitialFocusedSectionName { get; set; }


    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        (this.DataContext as ApplicationOptions)?.Dispose();
        --OpenedDialogCount;
        this.closingTaskSource.TrySetResult(ApplicationOptionsDialogResult.None);
        base.OnClosed(e);
    }


    /// <summary>
    /// Called to create view-model of dialog.
    /// </summary>
    /// <returns>View-model of dialog.</returns>
    protected abstract ApplicationOptions OnCreateViewModel();


    /// <summary>
    /// Called to find the control which represents the given section.
    /// </summary>
    /// <param name="sectionName">Name of section.</param>
    /// <returns>Control which represents the section, or Null if the section cannot be found.</returns>
    /// <remarks>The control should be placed inside a <see cref="ScrollViewer"/>.</remarks>
    protected abstract Control? OnFindSectionControl(string sectionName);


    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        base.OnInitialized();
        this.DataContext = this.OnCreateViewModel();
    }


    /// <inheritdoc/>
    protected override void OnOpened(EventArgs e)
    {
        // call base
        base.OnOpened(e);

        // setup window
        this.CanResize = true;
        this.SizeToContent = SizeToContent.Manual;

        // update dialog count
        ++OpenedDialogCount;

        // scroll to initial section
        this.ScrollToSection(this.InitialFocusedSectionName, false);
    }


    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HasNavigationBarProperty)
        {
            if (this.IsOpened)
                return;
            if ((bool)change.NewValue!)
                this.BindToResource(WidthProperty, "Double/ApplicationOptionsDialog.Width.WithNavigationBar");
            else
                this.BindToResource(WidthProperty, "Double/ApplicationOptionsDialog.Width");
        }
    }


    /// <summary>
    /// Scroll to given section and highlight it.
    /// </summary>
    /// <param name="sectionName">Name of section to scroll to.</param>
    /// <param name="smoothScrollTo">True to scroll to the section smoothly.</param>
    /// <remarks>The method does nothing if the name is Null or empty, or the section cannot be found.</remarks>
    public void ScrollToSection(string? sectionName, bool smoothScrollTo)
    {
        // check state
        this.VerifyAccess();
        if (string.IsNullOrEmpty(sectionName))
            return;

        // find control of section
        var control = this.OnFindSectionControl(sectionName);
        if (control is null)
        {
            this.Logger.LogWarning("Cannot find section '{name}' to scroll to", sectionName);
            return;
        }

        // scroll to section, then highlight it once it is in view
        this.SynchronizationContext.Post(() =>
        {
            var scrollViewer = control.FindAncestorOfType<ScrollViewer>();
            if (scrollViewer is null)
                return;
            if (smoothScrollTo && scrollViewer.SmoothScrollIntoView(control, onCompleted: () => this.AnimateItem(control)))
                return;
            scrollViewer.ScrollIntoView(control, true);
            this.AnimateItem(control);
        });
    }


    /// <summary>
    /// Wait for closing dialog.
    /// </summary>
    /// <returns>Task of waiting.</returns>
    public Task<ApplicationOptionsDialogResult> WaitForClosingDialogAsync() =>
        this.closingTaskSource.Task;
}


/// <summary>
/// Result of <see cref="BaseApplicationOptionsDialog"/>.
/// </summary>
public enum ApplicationOptionsDialogResult
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Need to restart main windows to take effect.
    /// </summary>
    RestartMainWindowsNeeded,
    /// <summary>
    /// Need to restart application to take effect.
    /// </summary>
    RestartApplicationNeeded,
}
