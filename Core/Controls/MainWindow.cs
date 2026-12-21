using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using CarinaStudio.Animation;
using CarinaStudio.AppSuite.Input;
using CarinaStudio.AppSuite.Native;
using CarinaStudio.AppSuite.Net;
using CarinaStudio.AppSuite.Product;
using CarinaStudio.AppSuite.UsageData;
using CarinaStudio.AppSuite.ViewModels;
using CarinaStudio.Configuration;
using CarinaStudio.Controls;
using CarinaStudio.Logging;
using CarinaStudio.MacOS.AppKit;
using CarinaStudio.MacOS.ObjectiveC;
using CarinaStudio.Threading;
using CarinaStudio.Windows.Input;
using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Base class of main window pf application.
/// </summary>
public abstract class MainWindow : Window
{
    /// <summary>
    /// Property of <see cref="AreInitialDialogsClosed"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, bool> AreInitialDialogsClosedProperty = AvaloniaProperty.RegisterDirect<MainWindow, bool>(nameof(AreInitialDialogsClosed), w => w.areInitialDialogsClosed);
    /// <summary>
    /// Property of <see cref="ContentPadding"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, Thickness> ContentPaddingProperty = AvaloniaProperty.RegisterDirect<MainWindow, Thickness>(nameof(ContentPadding), w => w.contentPadding);
    /// <summary>
    /// Property of <see cref="HasMultipleMainWindows"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, bool> HasMultipleMainWindowsProperty = AvaloniaProperty.RegisterDirect<MainWindow, bool>(nameof(HasMultipleMainWindows), w => w.hasMultipleMainWindows);
    /// <summary>
    /// Property of <see cref="HasMultipleMainWindowsInSameDesktop"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, bool> HasMultipleMainWindowsInSameDesktopProperty = AvaloniaProperty.RegisterDirect<MainWindow, bool>(nameof(HasMultipleMainWindowsInSameDesktop), w => w.hasMultipleMainWindowsInSameDesktop);
    /// <summary>
    /// Property of <see cref="IsApplicationUpdateFoundNotificationShown"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, bool> IsApplicationUpdateFoundNotificationShownProperty = AvaloniaProperty.RegisterDirect<MainWindow, bool>(nameof(IsApplicationUpdateFoundNotificationShown), w => w.isAppUpdateFoundNotificationShown);
    /// <summary>
    /// Property of <see cref="Screen"/>.
    /// </summary>
    public static readonly DirectProperty<MainWindow, Screen?> ScreenProperty = AvaloniaProperty.RegisterDirect<MainWindow, Screen?>(nameof(Screen), w => w.screen);
    
    
    // Values of screen which are compared to know whether the screen has been changed or not.
    readonly record struct ScreenState(PixelRect Bounds, PixelRect WorkingArea, double Scaling, ScreenOrientation Orientation, bool IsPrimary);
    
    
    // Constants.
    const int CheckDesktopDelay = 500;
    const int CheckScreenDelay = 500;
    const int InitialDialogsDelay = 1000;
    const int RestartingMainWindowsDelay = 500;
    const int RestoringWindowStateOnLinuxDuration = 500;
    const int SaveWindowSizeDelay = 300;
    const int UpdateContentPaddingDelay = 300;
    
    
    // Static fields.
    static Task<bool>? AgreementDialogsTask;
    static Task? AppChangeListTask;
    static DocumentViewerWindow? AppChangeListWindow;
    static Task? AppDataImportResultTask;
    static Task<bool>? AppDataImportTask;
    static readonly SettingKey<int> ConfirmedUsageDataCollectionVersionKey = new("MainWindow.ConfirmedUsageDataCollectionVersion", -1);
    static readonly SettingKey<int> ExtDepDialogShownVersionKey = new("MainWindow.ExternalDependenciesDialogShownVersion", -1);
    static Task? ExternalDependenciesDialogTask;
    static bool IsAppChangeListClosedWithMainWindow;
    static bool IsNetworkConnForActivatingProVersionNotified;
    static bool IsNotifyingAppUpdateFound;
    static bool IsReactivatingProVersion;
    static bool IsReactivatingProVersionNeeded;
    static readonly SettingKey<string> LatestAppChangeListShownVersionKey = new("ApplicationChangeListDialog.LatestShownVersion", "");
    static Func<bool>? SharedInitialDialogCloser;
    static Task? UsageDataCollectionConfirmationTask;
    static readonly SettingKey<int> WindowHeightSettingKey = new("MainWindow.Height", 600);
    static readonly SettingKey<WindowState> WindowStateSettingKey = new("MainWindow.State", WindowState.Maximized);
    static readonly SettingKey<int> WindowWidthSettingKey = new("MainWindow.Width", 800);
    
    
    // Fields.
    Notification? appUpdateNotification;
    bool areInitialDialogsClosed;
    readonly ScheduledAction checkDesktopAction;
    bool checkDesktopImmediatelyInNextOSCallback;
    readonly ScheduledAction checkScreenAction;
    Thickness contentPadding;
    ThicknessRenderingAnimator? contentPaddingAnimator;
    ContentPresenter? contentPresenter;
    object? desktopId;
    FullScreenWindowControls? fullScreenWindowControls;
    bool hasMultipleMainWindows;
    bool hasMultipleMainWindowsInSameDesktop;
    bool isAppUpdateFoundNotificationShown;
    bool isClosingScheduled;
    bool isFirstContentPaddingUpdate = true;
    bool isRestoringWindowStateCancelled;
    bool isShowingInitialDialogs;
    MacOSSpaceChangeMonitor? macOSSpaceChangeMonitor;
    readonly ScheduledAction notifyNetworkConnForActivatingProVersionAction;
    NSWindow? nsWindow;
    long openedTimestamp;
    readonly ScheduledAction reactivateProVersionAction;
    Notification? reactivateProVersionNotification;
    readonly ScheduledAction restartingRootWindowsAction;
    double restoredHeight;
    double restoredWidth;
    WindowState restoredWindowState;
    readonly ScheduledAction saveWindowSizeAction;
    Screen? screen;
    ScreenState? screenState;
    readonly ScheduledAction showInitDialogsAction;
    readonly ScheduledAction updateContentPaddingAction;
    
    
    // Constructor.
    /// <summary>
    /// Initialize new <see cref="MainWindow{TViewModel}"/> instance.
    /// </summary>
    internal MainWindow()
    {
        // create commands
        this.LayoutMainWindowsCommand = new Command<MultiWindowLayout>(this.LayoutMainWindows, this.GetObservable(HasMultipleMainWindowsInSameDesktopProperty));

        // create scheduled actions
        this.checkDesktopAction = new(this.CheckDesktop);
        this.checkScreenAction = new(() =>
        {
            // check state
            if (this.IsClosed)
                return;
            
            // get current screen and its state
            var newScreen = this.Screens.ScreenFromWindow(this);
            ScreenState? newScreenState = newScreen is not null
                ? new(newScreen.Bounds, newScreen.WorkingArea, newScreen.Scaling, newScreen.CurrentOrientation, newScreen.IsPrimary)
                : null;
            if (Equals(newScreen, this.screen) && newScreenState == this.screenState)
                return;
            
            // update screen
            var oldScreen = this.screen;
            this.screen = newScreen;
            this.screenState = newScreenState;
            this.RaisePropertyChanged(ScreenProperty, oldScreen, newScreen);
        });
        this.notifyNetworkConnForActivatingProVersionAction = new(this.NotifyNetworkConnectionForActivatingProVersion);
        this.reactivateProVersionAction = new(this.ReactivateProVersionAsync);
        this.restartingRootWindowsAction = new ScheduledAction(() =>
        {
            if (!this.IsOpened || this.HasDialogs || !this.Application.IsRestartingRootWindowsNeeded)
                return;
            this.Logger.LogWarning("Restart main windows");
            this.Application.RestartRootWindowsAsync();
        });
        this.saveWindowSizeAction = new ScheduledAction(() =>
        {
            if (this.WindowState == WindowState.Normal)
            {
                this.PersistentState.SetValue(WindowWidthSettingKey, (int)(this.Width + 0.5));
                this.PersistentState.SetValue(WindowHeightSettingKey, (int)(this.Height + 0.5));
            }
        });
        this.showInitDialogsAction = new ScheduledAction(this.ShowInitialDialogsAsync);
        this.updateContentPaddingAction = new ScheduledAction(this.UpdateClientPadding);
        
        // monitor position of window
        this.PositionChanged += this.OnPositionChanged;

        // restore window state
        this.PersistentState.Let(it =>
        {
            this.restoredHeight = Math.Max(0, it.GetValueOrDefault(WindowHeightSettingKey));
            this.restoredWidth = Math.Max(0, it.GetValueOrDefault(WindowWidthSettingKey));
            this.restoredWindowState = it.GetValueOrDefault(WindowStateSettingKey);
            this.Height = this.restoredHeight;
            this.Width = this.restoredWidth;
            if (this.restoredWindowState == WindowState.FullScreen)
                this.UpdateExtendClientAreaChromeHints(true); // [Workaround] Prevent making title bar be transparent
        });

        // extend client area if needed
        this.UpdateExtendingClientArea();

        // setup debug overlays
        this.UpdateDebugOverlays();

        // bind platform-appropriate quit-application shortcut (Cmd+Q on macOS, Ctrl+Q elsewhere)
        this.KeyBindings.Add(new KeyBinding
        {
            Gesture = KeyGestures.QuitApplication,
            Command = new Command(() => this.Application.Shutdown()),
        });
    }
    
    
    /// <summary>
    /// Check whether all dialogs which need to be shown after showing main window are closed or not.
    /// </summary>
    public bool AreInitialDialogsClosed => this.areInitialDialogsClosed;


    // Cancel restoring the saved window state and size which have not been applied yet.
    internal void CancelRestoringWindowState()
    {
        this.isRestoringWindowStateCancelled = true;
        this.restoredWidth = double.NaN;
        this.restoredHeight = double.NaN;
    }


    /// <summary>
    /// Cancel pending window size saving.
    /// </summary>
    public void CancelSavingSize() =>
        this.saveWindowSizeAction.Cancel();
    

    // Check the desktop which contains the window.
    internal void CheckDesktop()
    {
        // check state
        this.checkDesktopAction.Cancel();
        if (!this.IsOpened || this.IsClosed || !IsDesktopCheckingSupported)
            return;
        
        // get desktop, keep the known one if failed
        var desktopId = this.GetDesktopId();
        if (desktopId is null)
            return;
        
        // stop checking immediately in OS callbacks once the desktop can be read after switching between full-screen mode
        this.checkDesktopImmediatelyInNextOSCallback = false;
        if (desktopId.Equals(this.desktopId))
            return;
        
        // update desktop
        var isFirstDesktop = this.desktopId is null;
        this.desktopId = desktopId;
        foreach (var mainWindow in this.Application.MainWindows)
            mainWindow.UpdateHasMultipleMainWindowsInSameDesktop();
        if (!isFirstDesktop)
            this.OnDesktopChanged();
    }


    // Check whether Pro-version reactivation is needed or not.
    void CheckIsReactivatingProVersionNeeded()
    {
        if (this.Application is not AppSuiteApplication asApp)
            return;
        var productId = asApp.ProVersionProductId;
        if (string.IsNullOrEmpty(productId))
            return;
        if (!asApp.ProductManager.TryGetProductState(productId, out var state))
        {
            if (this.Configuration.GetValueOrDefault(SimulationConfigurationKeys.FailToActivateProVersion))
                state = ProductState.Deactivated;
            else
                return;
        }
        switch (state)
		{
            case ProductState.Activated:
                if (this.Configuration.GetValueOrDefault(SimulationConfigurationKeys.FailToActivateProVersion))
                    goto case ProductState.Deactivated;
                if (asApp.ProductManager.IsProductActivated(productId, true)
                    && this.notifyNetworkConnForActivatingProVersionAction.Cancel())
                {
                    this.Logger.LogTrace("Cancel notifying user about network connection for activating Pro-version");
                }

                // dismiss the notification which is no longer valid
                var notification = this.reactivateProVersionNotification;
                if (notification is not null)
                {
                    this.Logger.LogDebug("Pro-version has been activated, dismiss notification of reactivating Pro-version");
                    this.reactivateProVersionNotification = null;
                    notification.Dismiss();
                }
                goto default;
			case ProductState.Deactivated:
				if (asApp.ProductManager.TryGetProductActivationFailure(productId, out var failure)
					&& failure != ProductActivationFailure.None
					&& failure != ProductActivationFailure.NoNetworkConnection
					&& !IsReactivatingProVersion)
				{
					this.Logger.LogWarning("Need to reactivate Pro-version because of {failure}", failure);
					IsReactivatingProVersionNeeded = true;
					this.reactivateProVersionAction.Schedule();
				}
                if (this.Configuration.GetValueOrDefault(SimulationConfigurationKeys.FailToActivateProVersion) 
                    && !IsReactivatingProVersion)
                {
                    this.Logger.LogWarning("Need to reactivate Pro-version because of simulation");
                    IsReactivatingProVersionNeeded = true;
                    this.reactivateProVersionAction.Schedule();
                }
                if (this.notifyNetworkConnForActivatingProVersionAction.Cancel())
                    this.Logger.LogTrace("Cancel notifying user about network connection for activating Pro-version");
				break;
			default:
				IsReactivatingProVersionNeeded = false;
				this.reactivateProVersionAction.Cancel();
				break;
		}
    }


    // Check whether network connection is available for activating Pro-version or not.
    void CheckNetworkConnectionForActivatingProVersion()
    {
        if (this.Application is not AppSuiteApplication asApp)
            return;
        var productId = asApp.ProVersionProductId;
		if (productId is not null)
		{
			if (NetworkManager.Default.IsNetworkConnected)
            {
				if (this.notifyNetworkConnForActivatingProVersionAction.Cancel())
                    this.Logger.LogTrace("Network connected, cancel notifying user about activating Pro-version");
            }
			else if (asApp.ProductManager.TryGetProductState(productId, out var state)
                && state == ProductState.Activated
                && !asApp.ProductManager.IsProductActivated(productId, true)
				&& !IsNetworkConnForActivatingProVersionNotified)
			{
                this.Logger.LogTrace("Unable to activate Pro-version because network is disconnected, notify user later");
				this.notifyNetworkConnForActivatingProVersionAction.Reschedule(this.Configuration.GetValueOrDefault(ConfigurationKeys.TimeoutToNotifyNetworkConnectionForProductActivation));
			}
		}
    }


    /// <summary>
    /// Get application configuration.
    /// </summary>
    protected ISettings Configuration => this.Application.Configuration;


    // Confirm usage data collection without owner window.
    async Task ConfirmUsageDataCollectionAsync(int udcVersion)
    {
        // confirm
        this.Logger.LogDebug("Confirm usage data collection");
        var app = this.Application;
        var dialog = new MessageDialog
        {
            Buttons = MessageDialogButtons.YesNo,
            CustomIcon = app.FindResourceOrDefault<IImage?>("Image/Icon.Insights.Colored.Gradient"),
            CustomNoText = app.GetObservableString("Common.Deny"),
            CustomYesText = app.GetObservableString("Common.Allow"),
            DefaultResult = MessageDialogResult.Yes,
            Icon = MessageDialogIcon.Custom,
            Message = app.GetObservableString("MainWindow.UsageDataCollection.Message"),
            SecondaryMessage = app.GetObservableString("MainWindow.UsageDataCollection.SecondaryMessage"),
            Title = app.GetObservableString("MainWindow.UsageDataCollection.Title")
        };
        var confirmationResult = await ShowSharedInitialDialogAsync(dialog, dialog.TryCloseDialog);

        // save result
        this.PersistentState.SetValue(ConfirmedUsageDataCollectionVersionKey, udcVersion);
        this.Settings.SetValue(SettingKeys.IsUsageDataCollectionAllowed, confirmationResult == MessageDialogResult.Yes);
    }


    /// <summary>
    /// Get padding applied on content of Window automatically.
    /// </summary>
    public Thickness ContentPadding => this.contentPadding;


    /// <summary>
    /// Raised when the window has been moved to another desktop (virtual desktop on Windows, space on macOS).
    /// </summary>
    /// <remarks>The event won't be raised on platforms which don't support getting the desktop of window.</remarks>
    public event EventHandler? DesktopChanged;


    // Get NSWindow of the window on macOS, the wrapper is created on demand.
    internal NSWindow? GetOrCreateNSWindow()
    {
        // check state
        if (this.nsWindow is not null)
            return this.nsWindow;
        if (Platform.IsNotMacOS || this.IsClosed)
            return null;
        
        // create wrapper of NSWindow
        var handle = (this.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
        if (handle == IntPtr.Zero)
            return null;
        this.nsWindow = NSObject.FromHandle<NSWindow>(handle);
        return this.nsWindow;
    }


    /// <summary>
    /// Check whether multiple main windows were opened or not.
    /// </summary>
    public bool HasMultipleMainWindows => this.hasMultipleMainWindows;


    /// <summary>
    /// Check whether multiple main windows were opened in the desktop which contains this window or not.
    /// </summary>
    /// <remarks>It is same as <see cref="HasMultipleMainWindows"/> on platforms which don't support getting the desktop of window.</remarks>
    public bool HasMultipleMainWindowsInSameDesktop => this.hasMultipleMainWindowsInSameDesktop;


    // Confirm importing application data without owner window and import it if user wants, then get whether the application is restarting to import it or not.
    async Task<bool> ImportApplicationDataAsync()
    {
        // confirm
        this.Logger.LogWarning("Show application data import dialog");
        var app = this.Application;
        var confirmationDialog = new MessageDialog
        {
            Buttons = MessageDialogButtons.YesNo,
            Icon = MessageDialogIcon.Question,
            Message = app.GetObservableString("MainWindow.ImportApplicationData.ConfirmationForFirstLaunch"),
            Title = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
        };
        var confirmationResult = await ShowSharedInitialDialogAsync(confirmationDialog, () => confirmationDialog.TryCloseDialog(MessageDialogResult.No)); // closing with the last main window means not importing
        if (confirmationResult != MessageDialogResult.Yes || app.IsShutdownStarted)
            return false;

        // select directory, which needs a window to show the folder picker, this window may have been closed while confirming
        var owner = this.IsOpened && !this.isClosingScheduled ? this : app.LatestActiveMainWindow;
        if (owner is null)
            return false;
        var directory = await new ApplicationDataImportDirectorySelectionDialog { ShowConfirmation = false }.ShowDialog(owner);
        if (string.IsNullOrEmpty(directory))
            return false;

        // restart to import application data
        await Task.Delay(300); // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
        return app.Restart(new()
        {
            DirectoryToImportAppData = directory
        });
    }


    /// <summary>
    /// Check whether notification or dialog for application update found has been shown or not.
    /// </summary>
    public bool IsApplicationUpdateFoundNotificationShown => this.isAppUpdateFoundNotificationShown;


    // Check whether getting the desktop which contains a window is supported or not.
    static bool IsDesktopCheckingSupported => Platform.IsWindows10OrAbove || Native.MacOS.IsWindowSpaceIdSupported;


    /// <summary>
    /// Check whether extending client area to title bar is allowed or not.
    /// </summary>
    public virtual bool IsExtendingClientAreaAllowed => true;


    // Check whether one of the initial dialogs shared by main windows except application change list is being shown or not.
    static bool IsSharedInitialDialogShown =>
        AgreementDialogsTask is { IsCompleted: false }
        || AppDataImportResultTask is { IsCompleted: false }
        || AppDataImportTask is { IsCompleted: false }
        || ExternalDependenciesDialogTask is { IsCompleted: false }
        || UsageDataCollectionConfirmationTask is { IsCompleted: false };


    // Get ID of the desktop which contains the window which was found by the latest successful check, or null if it is unknown.
    internal object? KnownDesktopId => this.desktopId;


    // Layout main windows.
    void LayoutMainWindows(MultiWindowLayout layout)
    {
        // check state
        this.VerifyAccess();
        if (this.IsClosed || !this.HasMultipleMainWindowsInSameDesktop)
            return;

        // layout
        this.Application.LayoutMainWindows(this.Screens.ScreenFromWindow(this) ?? this.Screens.Primary.AsNonNull(), layout, this);
    }


    /// <summary>
    /// Command to layout main windows.
    /// </summary>
    /// <remarks>Type of parameter is <see cref="MultiWindowLayout"/>.</remarks>
    public ICommand LayoutMainWindowsCommand { get; }


    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (!this.IsOpened && this.Application.IsDebugMode)
        {
            var startTimestamp = Stopwatch.GetTimestamp();
            var size = base.MeasureOverride(availableSize);
            this.Logger.LogTrace("[Performance] Took {duration} ms to perform layout measurement before opening", (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
            return size;
        }
        return base.MeasureOverride(availableSize);
    }


    // Notify user that application update has been found.
    async Task NotifyApplicationUpdateFoundAsync(bool isInitialCheck)
    {
        // check state
        if (!this.Settings.GetValueOrDefault(SettingKeys.NotifyApplicationUpdate))
            return;
        if (!this.IsOpened)
            return;
        
        // report as shown if another window is already notifying
        if (IsNotifyingAppUpdateFound)
        {
            this.SetAndRaise(IsApplicationUpdateFoundNotificationShownProperty, ref this.isAppUpdateFoundNotificationShown, true);
            return;
        }
        
        // check state
        var updateInfo = this.Application.UpdateInfo;
        if (updateInfo is null || updateInfo.Version <= ApplicationUpdateDialog.LatestShownVersion)
            return;
        
        // show notification
        // ReSharper disable once SuspiciousTypeConversion.Global
        if (this is INotificationPresenter notificationPresenter)
        {
            if (this.appUpdateNotification?.IsVisible == true)
                return;
            this.appUpdateNotification = new Notification().Also(notification =>
            {
                notification.Actions =
                [
                    new NotificationAction().Also(it =>
                    {
                        it.Command = new Command(() =>
                        {
                            notification.Dismiss();
                            _ = this.Application.CheckForApplicationUpdateAsync(this, true);
                        });
                        it.Bind(NotificationAction.NameProperty, this.Application.GetObservableString("Common.KnowMoreAbout.WithDialog"));
                    })
                ];
                notification.Dismissed += (_, _) =>
                {
                    if (this.appUpdateNotification == notification)
                        this.appUpdateNotification = null;
                };
                notification.BindToResource(Notification.IconProperty, this, "Image/Icon.Update.Colored.Gradient");
                notification.Bind(Notification.MessageProperty, new FormattedString().Also(it =>
                {
                    it.Arg1 = this.Application.Name;
                    it.Bind(FormattedString.FormatProperty, this.Application.GetObservableString("MainWindow.ApplicationUpdateFound"));
                }));
                notification.Timeout = null;
            });
            notificationPresenter.AddNotification(this.appUpdateNotification);
            ApplicationUpdateDialog.IgnoreCurrentUpdateInfo();
            this.SetAndRaise(IsApplicationUpdateFoundNotificationShownProperty, ref this.isAppUpdateFoundNotificationShown, true);
            return;
        }
        
        // show dialog
        if (isInitialCheck || this.areInitialDialogsClosed)
        {
            IsNotifyingAppUpdateFound = true;
            var task = this.Application.CheckForApplicationUpdateAsync(this, false);
            this.SetAndRaise(IsApplicationUpdateFoundNotificationShownProperty, ref this.isAppUpdateFoundNotificationShown, true);
            await task;
            IsNotifyingAppUpdateFound = false;
        }
    }
    
    
    // Notify user that network connection is needed for activating Pro version.
    void NotifyNetworkConnectionForActivatingProVersion()
    {
        if (this.Application is not AppSuiteApplication asApp)
            return;
        var productId = asApp.ProVersionProductId;
        // ReSharper disable once SuspiciousTypeConversion.Global
        var notificationPresenter = this as INotificationPresenter;
        if (productId is null
            || !this.IsActive
            || (notificationPresenter is null && this.HasDialogs)
            || IsNetworkConnForActivatingProVersionNotified
            || NetworkManager.Default.IsNetworkConnected
            || !asApp.ProductManager.TryGetProductState(productId, out var state))
        {
            return;
        }
        if (state != ProductState.Activated)
        {
            this.Logger.LogTrace("No need to notify user about activating Pro-version because state of Pro-version is {state}", state);
            return;
        }
        IsNetworkConnForActivatingProVersionNotified = true;
        if (asApp.ProductManager.IsProductActivated(productId, true))
        {
            this.Logger.LogTrace("No need to notify user about activating Pro-version because Pro-version is already activated online");
            return;
        }
        // ReSharper disable once SuspiciousTypeConversion.Global
        if (notificationPresenter is not null)
        {
            notificationPresenter.AddNotification(new Notification().Also(it =>
            {
                it.BindToResource(Notification.IconProperty, this, "Image/Icon.Warning.Colored.Gradient");
                it.Bind(Notification.MessageProperty, new FormattedString().Also(it =>
                {
                    it.Bind(FormattedString.Arg1Property, asApp.GetObservableString($"Product.{productId}"));
                    it.Bind(FormattedString.FormatProperty, asApp.GetObservableString("MainWindow.NetworkConnectionNeededForProductActivation"));
                }));
                it.Timeout = null;
            }));
        }
        else
        {
            _ = new MessageDialog
            {
                Icon = MessageDialogIcon.Information,
                Message = new FormattedString().Also(it =>
                {
                    it.Bind(FormattedString.Arg1Property, asApp.GetObservableString($"Product.{productId}"));
                    it.Bind(FormattedString.FormatProperty, asApp.GetObservableString("MainWindow.NetworkConnectionNeededForProductActivation"));
                }),
            }.ShowDialog(null);
        }
    }


    // Called when property of application changed.
    void OnApplicationPropertyChanged(object? sender, PropertyChangedEventArgs e) => this.OnApplicationPropertyChanged(e);


    /// <summary>
    /// Called when property of application changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnApplicationPropertyChanged(PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IAppSuiteApplication.IsPrivacyPolicyAgreed):
            case nameof(IAppSuiteApplication.IsUserAgreementAgreed):
                (this.Content as Control)?.Let(content => content.IsEnabled = this.Application.IsPrivacyPolicyAgreed && this.Application.IsUserAgreementAgreed);
                break;
            case nameof(IAppSuiteApplication.IsRestartingRootWindowsNeeded):
                if (this.Application.IsRestartingRootWindowsNeeded)
                {
                    if (!BaseApplicationOptionsDialog.HasOpenedDialogs)
                        this.restartingRootWindowsAction.Reschedule(RestartingMainWindowsDelay);
                }
                else
                    this.restartingRootWindowsAction.Cancel();
                break;
            case nameof(IAppSuiteApplication.UpdateInfo):
                this.SynchronizationContext.Post(() => 
                    _ = this.NotifyApplicationUpdateFoundAsync(false));
                break;
        }
    }


    /// <inheritdoc/>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        this.contentPresenter = e.NameScope.Find<ContentPresenter>("PART_ContentPresenter")?.Also(it =>
        {
            it.GetObservable(PaddingProperty).Subscribe(padding =>
                this.SetAndRaise(ContentPaddingProperty, ref this.contentPadding, padding));
        });
    }
    
    
    /// <summary>
    /// Called when window closed.
    /// </summary>
    /// <param name="e"></param>
    protected override void OnClosed(EventArgs e)
    {
        // detach from objects and release resources
        this.isClosingScheduled = false;
        this.DataContext = null;
        this.Application.Configuration.SettingChanged -= this.OnConfigurationChanged;
        ((INotifyCollectionChanged)this.Application.MainWindows).CollectionChanged -= this.OnMainWindowsChanged;
        this.Application.PropertyChanged -= this.OnApplicationPropertyChanged;
        this.Application.ProductManager.ProductStateChanged -= this.OnProductStateChanged;
        NetworkManager.Default.PropertyChanged -= this.OnNetworkManagerPropertyChanged;
        this.Screens.Changed -= this.OnScreensChanged;
        this.RemoveHandler(DragDrop.DragEnterEvent, this.OnDragEnter);
        this.checkDesktopAction.Cancel();
        this.macOSSpaceChangeMonitor = this.macOSSpaceChangeMonitor.DisposeAndReturnNull();
        this.checkScreenAction.Cancel();
        this.notifyNetworkConnForActivatingProVersionAction.Cancel();
        this.restartingRootWindowsAction.Cancel();
        this.reactivateProVersionAction.Cancel();
        this.showInitDialogsAction.Cancel();
        this.fullScreenWindowControls = this.fullScreenWindowControls.DisposeAndReturnNull();
        this.nsWindow = this.nsWindow.DisposeAndReturnNull();
        base.OnClosed(e);

        // close application change list shared by main windows with the last main window, so that the application can shut down, it is shown again later because it was not closed by user
        if (AppChangeListWindow is { } changeListWindow && !this.Application.MainWindows.Any(it => it != this && it.IsOpened))
        {
            IsAppChangeListClosedWithMainWindow = true;
            changeListWindow.Close();
        }
    }


    /// <inheritdoc/>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // close shared initial dialog with the last main window closed by user (the close button drawn by Avalonia closes programmatically, so only restarting is excluded), or keep the window if the dialog cannot be closed without decision of user, otherwise the application is left with the dialog only
        if (!e.Cancel
            && e.CloseReason == WindowCloseReason.WindowClosing
            && !this.Application.IsShutdownStarted
            && !(this.Application is AppSuiteApplication asApp && asApp.IsRestartingMainWindow(this))
            && IsSharedInitialDialogShown
            && !this.Application.MainWindows.Any(it => it != this && it.IsOpened && !it.isClosingScheduled))
        {
            if (SharedInitialDialogCloser?.Invoke() == true)
                this.Logger.LogWarning("Close shared initial dialog with the last main window");
            else
            {
                this.Logger.LogWarning("Prevent closing the last main window because shared initial dialog cannot be closed without decision of user");
                e.Cancel = true;
            }
        }

        // call base
        base.OnClosing(e);
    }


    // Called when one of configuration has been changed.
    void OnConfigurationChanged(object? sender, SettingChangedEventArgs e)
    {
        if (this.CheckAccess())
            this.OnConfigurationChanged(e);
        else
            Dispatcher.UIThread.Post(() => this.OnConfigurationChanged(e));
    }


    /// <summary>
    /// Called when one of application configuration has been changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnConfigurationChanged(SettingChangedEventArgs e)
    {
        var key = e.Key;
        if (key == ConfigurationKeys.ShowFpsDebugOverlay
            || key == ConfigurationKeys.ShowLayoutTimeGraphDebugOverlay
            || key == ConfigurationKeys.ShowRenderTimeGraphDebugOverlay)
        {
            this.UpdateDebugOverlays();
        }
    }


    /// <summary>
    /// Called to create view-model for application update dialog.
    /// </summary>
    /// <returns>View-model for application update dialog.</returns>
    protected virtual ApplicationUpdater OnCreateApplicationUpdater() => new();


    /// <summary>
    /// Called when the window has been moved to another desktop. The default implementation raises <see cref="DesktopChanged"/>.
    /// </summary>
    protected virtual void OnDesktopChanged() =>
        this.DesktopChanged?.Invoke(this, EventArgs.Empty);


    // Called when the desktop which contains the window may have been changed.
    internal void OnDesktopMayHaveChanged()
    {
        if (this.IsOpened && !this.IsClosed)
            this.checkDesktopAction.Reschedule(CheckDesktopDelay);
    }
    
    
    // Called when data dragged into window,
    void OnDragEnter(object? sender, DragEventArgs e) => this.ActivateAndBringToFront();
    
    
    /// <inheritdoc/>
    protected override void OnFirstMeasurementCompleted(Size measuredSize)
    {
        // call base
        base.OnFirstMeasurementCompleted(measuredSize);
        
        // update content padding
        this.updateContentPaddingAction.Execute();
    }


    /// <summary>
    /// Called when all dialogs which need to be shown after showing main window are closed.
    /// </summary>
    protected virtual void OnInitialDialogsClosed()
    { }


    // Called when list of main window changed.
    void OnMainWindowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        this.SetAndRaise(HasMultipleMainWindowsProperty, ref this.hasMultipleMainWindows, this.Application.MainWindows.Count > 1);
        this.UpdateHasMultipleMainWindowsInSameDesktop();
    }
    

    // Called when property of network manager changed.
	void OnNetworkManagerPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof(NetworkManager.IsNetworkConnected))
            this.CheckNetworkConnectionForActivatingProVersion();
	}
    

    /// <summary>
    /// Called to notify user that Pro-version is needed to be reactivated.
    /// </summary>
    /// <returns>Task of notifying user. The result will be true if user want to reactivate Pro-version.</returns>
    protected virtual async Task<bool> OnNotifyReactivatingProVersionNeededAsync()
    {
        // check state
        if (this.Application is not AppSuiteApplication asApp)
            return false;
        var productId = asApp.ProVersionProductId;
        if (string.IsNullOrEmpty(productId))
            return false;
        
        this.Logger.LogWarning("Notify user that Pro-version is needed to be reactivated");
        
        // show notification or message dialog
        var activate = false;
        var deactivate = false;
        // ReSharper disable once SuspiciousTypeConversion.Global
        if (this is INotificationPresenter notificationPresenter)
        {
            var taskCompletionSource = new TaskCompletionSource();
            notificationPresenter.AddNotification(new Notification().Also(notification =>
            {
                notification.Actions =
                [
                    new NotificationAction().Also(it =>
                    {
                        it.Command = new Command(() =>
                        {
                            if (!taskCompletionSource.Task.IsCompleted)
                            {
                                activate = true;
                                taskCompletionSource.TrySetResult();
                            }
                            notification.Dismiss();
                        });
                        it.Bind(NotificationAction.NameProperty, asApp.GetObservableString("Common.Reactivate.WithDialog"));
                    }),
                    new NotificationAction().Also(it =>
                    {
                        it.Command = new Command(() =>
                        {
                            if (!taskCompletionSource.Task.IsCompleted)
                            {
                                deactivate = true;
                                taskCompletionSource.TrySetResult();
                            }
                            notification.Dismiss();
                        });
                        it.Bind(NotificationAction.NameProperty, asApp.GetObservableString("ApplicationInfoDialog.DeactivateProduct"));
                    })
                ];
                notification.Dismissed += (_, _) =>
                {
                    if (ReferenceEquals(this.reactivateProVersionNotification, notification))
                        this.reactivateProVersionNotification = null;
                    taskCompletionSource.TrySetResult();
                };
                this.reactivateProVersionNotification = notification;
                notification.BindToResource(Notification.IconProperty, this, "Image/Icon.Warning.Colored.Gradient");
                notification.Bind(Notification.MessageProperty, new FormattedString().Also(it =>
                {
                    it.Bind(FormattedString.Arg1Property, asApp.GetObservableString($"Product.{productId}"));
                    it.Bind(FormattedString.FormatProperty, asApp.GetObservableString("MainWindow.ReactivateProductNeeded"));
                }));
                notification.Timeout = null;
            }));
            await taskCompletionSource.Task;
        }
        else
        {
            activate = await new MessageDialog
            {
                Buttons = MessageDialogButtons.YesNo,
                CustomNoText = asApp.GetObservableString("ApplicationInfoDialog.DeactivateProduct"),
                CustomYesText = asApp.GetObservableString("Common.Reactivate"),
                DefaultResult = MessageDialogResult.Yes,
                Icon = MessageDialogIcon.Warning,
                Message = new FormattedString().Also(it =>
                {
                    it.Bind(FormattedString.Arg1Property, asApp.GetObservableString($"Product.{productId}"));
                    it.Bind(FormattedString.FormatProperty, asApp.GetObservableString("MainWindow.ReactivateProductNeeded"));
                }),
            }.ShowDialog(this) == MessageDialogResult.Yes;
            deactivate = !activate;
        }
        
        // deactivate Pro-version
        if (deactivate)
            _ = asApp.ProductManager.DeactivateAndRemoveDeviceAsync(productId, this);
        
        // complete
        return activate;
    }


    /// <inheritdoc/>
    protected override void OnOpened(EventArgs e)
    {
        // get screen
        this.checkScreenAction.Execute();
        
        // start monitoring screens
        this.Screens.Changed += this.OnScreensChanged;
        
        // keep time
        this.openedTimestamp = Stopwatch.GetTimestamp();

        // call base
        base.OnOpened(e);

        // add event handlers
        this.Application.Configuration.SettingChanged += this.OnConfigurationChanged;
        ((INotifyCollectionChanged)this.Application.MainWindows).CollectionChanged += this.OnMainWindowsChanged;
        this.Application.PropertyChanged += this.OnApplicationPropertyChanged;
        this.Application.ProductManager.ProductStateChanged += this.OnProductStateChanged;
        NetworkManager.Default.PropertyChanged += this.OnNetworkManagerPropertyChanged;
        this.AddHandler(DragDrop.DragEnterEvent, this.OnDragEnter);

        // check main window count
        this.SetAndRaise(HasMultipleMainWindowsProperty, ref this.hasMultipleMainWindows, this.Application.MainWindows.Count > 1);
        this.UpdateHasMultipleMainWindowsInSameDesktop();
        
        // get desktop and monitor changes of desktop
        this.checkDesktopAction.Execute();
        if (Native.MacOS.IsWindowSpaceIdSupported)
        {
            this.GetOrCreateNSWindow()?.Let(it => this.macOSSpaceChangeMonitor = new(it, () =>
            {
                if (this.checkDesktopImmediatelyInNextOSCallback)
                    this.checkDesktopAction.Reschedule();
                else
                    this.OnDesktopMayHaveChanged();
            }));
        }

        // notify application update found
        if (this.Application.MainWindows.Count == 1)
            ApplicationUpdateDialog.ResetLatestShownInfo();
        this.showInitDialogsAction.Schedule();

        // show system chrome
        this.UpdateExtendClientAreaChromeHints(false);

        // check network state
        this.CheckNetworkConnectionForActivatingProVersion();

        // check Pro-version
        this.CheckIsReactivatingProVersionNeeded();
        
        // restart window state
        this.RestoreToSavedWindowState();
    }


    /// <inheritdoc/>
    protected override void OnOpening(EventArgs e)
    {
        // get screen
        this.checkScreenAction.Execute();
        
        // call base
        base.OnOpening(e);
        
        // restore to saved state and size
        if (!this.RestoreToSavedWindowState())
            this.RestoreToSavedSize();
    }


    // Called when position of window changed.
    void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (this.IsOpened && !this.IsClosed)
        {
            this.OnDesktopMayHaveChanged();
            this.checkScreenAction.Schedule(CheckScreenDelay);
        }
    }


    // Called when product state changed.
	void OnProductStateChanged(IProductManager productManager, string productId)
    {
        if (this.Application is not AppSuiteApplication asApp || productId != asApp.ProVersionProductId)
            return;
        this.CheckIsReactivatingProVersionNeeded();
    }


    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == BoundsProperty)
        {
            if (this.IsOpened && !this.IsClosed)
                this.checkScreenAction.Schedule(CheckScreenDelay);
        }
        else if (property == ContentProperty)
        {
            if (!this.Application.IsPrivacyPolicyAgreed || !this.Application.IsUserAgreementAgreed)
                (change.NewValue as Control)?.Let(it => it.IsEnabled = false);
        }
        else if (property == ExtendClientAreaToDecorationsHintProperty)
        {
            if (this.IsOpened)
                this.UpdateExtendClientAreaChromeHints(false);
        }
        else if (property == HasDialogsProperty)
        {
            if (!(bool)change.NewValue!)
            {
                if (this.Application.IsShutdownStarted)
                {
                    if (!this.isClosingScheduled && this.IsOpened)
                    {
                        this.isClosingScheduled = true;
                        this.SynchronizationContext.PostDelayed(() =>
                        {
                            if (this.IsOpened)
                                this.Close();
                        }, 300); // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
                    }
                }
                else
                {
                    if (this.Application.IsRestartingRootWindowsNeeded)
                        this.restartingRootWindowsAction.Reschedule(RestartingMainWindowsDelay);
                    if (!this.AreInitialDialogsClosed)
                        this.showInitDialogsAction.Schedule();
                    if (this.Application is AppSuiteApplication asApp && asApp.ProVersionProductId is not null)
                    {
                        if (!this.notifyNetworkConnForActivatingProVersionAction.IsScheduled
                            && !NetworkManager.Default.IsNetworkConnected
                            && !IsNetworkConnForActivatingProVersionNotified)
                        {
                            this.Logger.LogTrace("All dialogs were closed, notify user about network connection for activating Pro-version");
                            this.notifyNetworkConnForActivatingProVersionAction.Schedule();
                        }
                        if (IsReactivatingProVersionNeeded)
                            this.reactivateProVersionAction.Schedule();
                    }
                }
            }
        }
        else if (property == HeightProperty || property == WidthProperty)
            this.saveWindowSizeAction.Reschedule(SaveWindowSizeDelay);
        else if (property == IsActiveProperty)
        {
            // check desktop because the window may have been moved to another desktop while it was inactive
            if ((bool)change.NewValue!)
                this.checkDesktopAction.Execute();
            
            // handle activation
            if ((bool)change.NewValue!)
            {
                if (!this.AreInitialDialogsClosed)
                    this.showInitDialogsAction.Schedule();
                else
                {
                    this.SynchronizationContext.Post(() =>
                        _ = this.NotifyApplicationUpdateFoundAsync(false));
                }
                if (this.Application is AppSuiteApplication asApp && asApp.ProVersionProductId is not null)
                {
                    if (!this.notifyNetworkConnForActivatingProVersionAction.IsScheduled
                        && !NetworkManager.Default.IsNetworkConnected
                        && !IsNetworkConnForActivatingProVersionNotified)
                    {
                        this.Logger.LogTrace("Window activated, notify user about network connection for activating Pro-version");
                        this.notifyNetworkConnForActivatingProVersionAction.Schedule(this.Configuration.GetValueOrDefault(ConfigurationKeys.TimeoutToNotifyNetworkConnectionForProductActivation));
                    }
                    if (IsReactivatingProVersionNeeded)
                        this.reactivateProVersionAction.Schedule();
                }
            }
        }
        else if (property == WindowStateProperty)
        {
            if (this.IsOpened)
            {
                var windowState = (WindowState)change.NewValue!;
                if (windowState != WindowState.Minimized)
                {
                    // [Workaround] Need to restore window state (Maximized) twice on Linux (Fedora)
                    if (Platform.IsLinux
                        && windowState == WindowState.Normal
                        && !this.isRestoringWindowStateCancelled
                        && this.restoredWindowState != WindowState.Normal
                        && Stopwatch.GetElapsedTime(this.openedTimestamp).TotalMilliseconds < RestoringWindowStateOnLinuxDuration)
                    {
                        this.RestoreToSavedSize();
                        this.SynchronizationContext.PostDelayed(() => this.RestoreToSavedWindowState(), 100);
                        return;
                    }

                    // save window state
                    this.PersistentState.SetValue(WindowStateSettingKey, windowState);
                }
                if (windowState == WindowState.FullScreen || Platform.IsMacOS)
                    this.updateContentPaddingAction.Reschedule();
                else
                    this.updateContentPaddingAction.Reschedule(UpdateContentPaddingDelay);
                if (Platform.IsMacOS && (windowState == WindowState.FullScreen || (WindowState)change.OldValue! == WindowState.FullScreen))
                    this.checkDesktopImmediatelyInNextOSCallback = true;
            }
            this.RestoreToSavedSize();
            this.InvalidateTransparencyLevelHint();
            this.UpdateExtendClientAreaChromeHints(false);
        }
    }
    
    
    // Called when screens changed.
    void OnScreensChanged(object? sender, EventArgs e) => this.checkScreenAction.Execute();


    /// <summary>
    /// Called to select transparency level.
    /// </summary>
    /// <returns>Transparency level.</returns>
    protected override WindowTransparencyLevel OnSelectTransparentLevelHint() => this.WindowState switch
    {
        WindowState.FullScreen
        or WindowState.Maximized => WindowTransparencyLevel.None,
        _ => base.OnSelectTransparentLevelHint(),
    };
    
    
    // Re-activate Pro version.
    async Task ReactivateProVersionAsync()
    {
        if (this.Application is not AppSuiteApplication asApp)
            return;
        var productId = asApp.ProVersionProductId;
        if (productId is null 
            || !IsReactivatingProVersionNeeded
            || this.HasDialogs 
            || !this.IsActive 
            || asApp.IsActivatingProVersion
            || IsReactivatingProVersion)
        {
            return;
        }
        IsReactivatingProVersionNeeded = false;
        if (asApp.ProductManager.TryGetProductState(productId, out var state))
        {
            if (state == ProductState.Activated && asApp.Configuration.GetValueOrDefault(SimulationConfigurationKeys.FailToActivateProVersion))
                state = ProductState.Deactivated;
        }
        else if (asApp.Configuration.GetValueOrDefault(SimulationConfigurationKeys.FailToActivateProVersion))
            state = ProductState.Deactivated;
        else
            return;
        if (state == ProductState.Deactivated && await this.OnNotifyReactivatingProVersionNeededAsync())
        {
            IsReactivatingProVersion = true;
            await asApp.ActivateProVersionAsync(this);
            IsReactivatingProVersion = false;
        }
    }


    // Restore to saved window size if available.
    void RestoreToSavedSize()
    {
        if (this.WindowState == WindowState.Normal
            && double.IsFinite(this.restoredWidth)
            && double.IsFinite(this.restoredHeight))
        {
            var screen = this.Screens.ScreenFromWindow(this) ?? this.Screens.Primary;
            if (screen is null)
            {
                this.Logger.LogWarning("Cannot find screen for restoring size of window");
                return;
            }
            var workingAreaWidth = (double)screen.WorkingArea.Width;
            var workingAreaHeight = (double)screen.WorkingArea.Height;
            if (!Platform.IsMacOS)
            {
                workingAreaWidth /= screen.Scaling;
                workingAreaHeight /= screen.Scaling;
            }
            this.restoredWidth = Math.Min(this.restoredWidth, workingAreaWidth * 0.95);
            this.restoredHeight = Math.Min(this.restoredHeight, workingAreaHeight * 0.95);
            this.Width = this.restoredWidth;
            this.Height = this.restoredHeight;
            this.restoredWidth = double.NaN;
            this.restoredHeight = double.NaN;
        }
    }


    // Restore to saved window state if available.
    bool RestoreToSavedWindowState()
    {
        // check state
        if (this.isRestoringWindowStateCancelled)
            return false;

        // restore window state
        var savedWindowState = this.restoredWindowState;
        if (savedWindowState == WindowState.FullScreen)
        {
            if (!this.IsOpened)
                savedWindowState = WindowState.Normal;
            this.UpdateExtendClientAreaChromeHints(true); // [Workaround] Prevent making title bar be transparent
        }
        if (this.WindowState != savedWindowState)
        {
            if (Platform.IsNotLinux)
                this.WindowState = savedWindowState; // Size will also be restored in OnPropertyChanged()
            else
            {
                this.SynchronizationContext.PostDelayed(() =>
                {
                    if (!this.isRestoringWindowStateCancelled)
                        this.WindowState = savedWindowState;
                }, 300); // [Workaround] Prevent IsActive not changing to true after opening
            }
            return true;
        }
        return false;
    }


    /// <summary>
    /// Get the <see cref="Screen"/> which currently displays the window.
    /// </summary>
    /// <remarks>
    /// The change of property will also be raised when the window stays on the same screen but the bounds, working area, scaling, orientation or primary state of the screen changed.
    /// In that case the old and new values of the property can be the same instance.
    /// </remarks>
    public Screen? Screen => this.screen;


    // Show user agreement and privacy policy without owner window, and get whether both of them have been agreed or not.
    async Task<bool> ShowAgreementDialogsAsync()
    {
        // show user agreement
        var app = this.Application;
        if (!app.IsUserAgreementAgreed)
        {
            this.Logger.LogDebug("Show User Agreement dialog");
            var documentSource = app.UserAgreement;
            if (documentSource is not null)
            {
                var dialog = new AgreementDialog
                {
                    DocumentSource = documentSource,
                    Message = new FormattedString().Also(it =>
                    {
                        it.Arg1 = app.Name;
                        it.Bind(FormattedString.FormatProperty, app.GetObservableString(app.IsUserAgreementAgreedBefore
                            ? "MainWindow.UserAgreement.Message.Updated"
                            : "MainWindow.UserAgreement.Message"
                        ));
                    }),
                    Title = app.GetObservableString("Common.UserAgreement"),
                };
                var result = await ShowSharedInitialDialogAsync(dialog, dialog.TryCloseDialog);
                if (result == AgreementDialogResult.Declined)
                {
                    this.Logger.LogWarning("The current User Agreement was declined");
                    app.Shutdown(300); // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
                    return false;
                }
            }
            app.AgreeUserAgreement();
        }

        // show privacy policy
        if (!app.IsPrivacyPolicyAgreed)
        {
            this.Logger.LogDebug("Show Privacy Policy dialog");
            var documentSource = app.PrivacyPolicy;
            if (documentSource is not null)
            {
                var dialog = new AgreementDialog
                {
                    DocumentSource = documentSource,
                    Message = new FormattedString().Also(it =>
                    {
                        it.Arg1 = app.Name;
                        it.Bind(FormattedString.FormatProperty, app.GetObservableString(app.IsPrivacyPolicyAgreedBefore
                            ? "MainWindow.PrivacyPolicy.Message.Updated"
                            : "MainWindow.PrivacyPolicy.Message"
                        ));
                    }),
                    Title = app.GetObservableString("Common.PrivacyPolicy"),
                };
                var result = await ShowSharedInitialDialogAsync(dialog, dialog.TryCloseDialog);
                if (result == AgreementDialogResult.Declined)
                {
                    this.Logger.LogWarning("The current Privacy Policy was declined");
                    app.Shutdown(300); // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
                    return false;
                }
            }
            app.AgreePrivacyPolicy();
        }
        return true;
    }


    // Show application change list without owner window, and save its version as shown only if it was closed by user.
    async Task ShowApplicationChangeListAsync(DocumentSource changeList, Version version)
    {
        // show change list
        this.Logger.LogDebug("Show application change list dialog");
        IsAppChangeListClosedWithMainWindow = false;
        AppChangeListWindow = new DocumentViewerWindow
        {
            DocumentSource = changeList,
            IsApplicationTopmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        try
        {
            await AppChangeListWindow.ShowDialog<object?>();
        }
        finally
        {
            AppChangeListWindow = null;
        }

        // save version as shown, unless it was closed with the last main window (restarting main windows or shutting down) so that it is shown again
        if (IsAppChangeListClosedWithMainWindow)
            this.Logger.LogWarning("Application change list was closed with the last main window, show it again later");
        else
            this.PersistentState.SetValue(LatestAppChangeListShownVersionKey, version.ToString());
    }


    // Show result of importing application data without owner window.
    async Task ShowApplicationDataImportResultAsync(bool importResult, string directory)
    {
        this.Logger.LogDebug("Show application data import result dialog");
        var app = this.Application;
        var dialog = new MessageDialog
        {
            Icon = importResult ? MessageDialogIcon.Success : MessageDialogIcon.Error,
            Message = new FormattedString().Also(it =>
            {
                it.Arg1 = directory;
                it.Bind(FormattedString.FormatProperty, importResult
                    ? app.GetObservableString("MainWindow.ImportApplicationData.Succeeded")
                    : app.GetObservableString("MainWindow.ImportApplicationData.Failed"));
            }),
            Title = app.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
        };
        await ShowSharedInitialDialogAsync(dialog, dialog.TryCloseDialog);
    }


    // Show external dependencies dialog without owner window.
    async Task ShowExternalDependenciesDialogAsync()
    {
        this.Logger.LogDebug("Show external dependencies dialog");
        this.PersistentState.SetValue(ExtDepDialogShownVersionKey, this.Application.ExternalDependenciesVersion);
        var dialog = new ExternalDependenciesDialog();
        await ShowSharedInitialDialogAsync(dialog, dialog.TryCloseDialog);
    }


    // Show dialogs which are needed to be shown after showing main window.
    async Task ShowInitialDialogsAsync()
    {
        // check state
        if (this.AreInitialDialogsClosed)
            return;
        if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || this.Application.IsShutdownStarted)
            return;
        if (this.HasDialogs || this.isShowingInitialDialogs)
            return;

        // show later
        var delay = InitialDialogsDelay - (long)Stopwatch.GetElapsedTime(this.openedTimestamp).TotalMilliseconds;
        if (delay > 0)
        {
            this.showInitDialogsAction.Reschedule((int)delay);
            return;
        }

        // import application data, which may be being confirmed for another main window, the completed task is kept to confirm only once
        var app = this.Application;
        var asApp = app as AppSuiteApplication;
        if (app.IsFirstLaunch && AppDataImportTask is not { IsCompleted: true })
        {
            // wait for importing
            this.isShowingInitialDialogs = true;
            AppDataImportTask ??= this.ImportApplicationDataAsync();
            var isRestarting = await AppDataImportTask;
            this.isShowingInitialDialogs = false;
            if (isRestarting)
                return;

            // check state again because the window may have been closed or deactivated while showing dialogs
            if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                return;
        }

        // show application data import result, which may be being shown for another main window, the completed task is kept to show only once
        if (AppDataImportResultTask is not { IsCompleted: true }
            && asApp is not null
            && asApp.ApplicationDataImportResult.HasValue
            && asApp.ApplicationDataImportDirectory is { } appDataImportDirectory)
        {
            // wait for closing result
            this.isShowingInitialDialogs = true;
            AppDataImportResultTask ??= this.ShowApplicationDataImportResultAsync(asApp.ApplicationDataImportResult.Value, appDataImportDirectory);
            await AppDataImportResultTask;
            this.isShowingInitialDialogs = false;

            // check state again because the window may have been closed or deactivated while showing dialog
            if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                return;
        }

        // show user agreement and privacy policy, which may be being shown for another main window
        if (!app.IsUserAgreementAgreed || !app.IsPrivacyPolicyAgreed)
        {
            // wait for agreements
            this.isShowingInitialDialogs = true;
            AgreementDialogsTask ??= this.ShowAgreementDialogsAsync();
            var isAgreed = await AgreementDialogsTask;
            AgreementDialogsTask = null;
            this.isShowingInitialDialogs = false;
            if (!isAgreed)
                return;

            // check state again because the window may have been closed or deactivated while showing dialogs
            if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                return;
        }

        // show application change list if needed and it is not being shown for another main window, the version is saved after closing it
        if (AppChangeListTask is null)
        {
            var changeListShownVersion = this.PersistentState.GetValueOrDefault(LatestAppChangeListShownVersionKey).Let(it =>
            {
                if (Version.TryParse(it, out var v))
                    return v;
                return null;
            });
            var changeListVersion = app.Assembly.GetName().Version?.Let(it =>
                new Version(it.Major, it.Minor));
            if (changeListVersion is not null && changeListVersion > changeListShownVersion)
            {
                var changeList = app.ChangeList;
                if (changeList is not null)
                    AppChangeListTask = this.ShowApplicationChangeListAsync(changeList, changeListVersion);
                else
                    this.Logger.LogDebug("No application change list to show");
            }
        }

        // wait for closing application change list
        if (AppChangeListTask is not null)
        {
            // wait for closing change list
            this.isShowingInitialDialogs = true;
            await AppChangeListTask;
            AppChangeListTask = null;
            this.isShowingInitialDialogs = false;

            // check state again because the window may have been closed or deactivated while showing change list, the activation which comes with closing it may have been ignored while waiting
            if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                return;
        }

        // confirm usage data collection
        if (asApp is not null && asApp.UsageManager is not MockUsageManager)
        {
            var udcVersion = asApp.UsageDataCollectionVersion;
            var confirmedUdcVersion = this.PersistentState.GetValueOrDefault(ConfirmedUsageDataCollectionVersionKey);
            if (confirmedUdcVersion < udcVersion)
            {
                // wait for confirmation, which may be being shown for another main window
                this.isShowingInitialDialogs = true;
                UsageDataCollectionConfirmationTask ??= this.ConfirmUsageDataCollectionAsync(udcVersion);
                await UsageDataCollectionConfirmationTask;
                UsageDataCollectionConfirmationTask = null;
                this.isShowingInitialDialogs = false;

                // check state again because the window may have been closed or deactivated while showing dialog
                if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                    return;
            }
            else if (confirmedUdcVersion > udcVersion)
                this.PersistentState.SetValue(ConfirmedUsageDataCollectionVersionKey, udcVersion);
        }

        // notify application update found
        var task = this.NotifyApplicationUpdateFoundAsync(true);
        if (!task.IsCompleted)
        {
            this.isShowingInitialDialogs = true;
            await task;
            IsNotifyingAppUpdateFound = false;
        }

        // show external dependencies dialog if needed and it is not being shown for another main window
        if (ExternalDependenciesDialogTask is null)
        {
            var hasUnavailableExtDep = false;
            var hasUnavailableRequiredExtDep = false;
            foreach (var extDep in app.ExternalDependencies)
            {
                if (extDep.State != ExternalDependencyState.Available)
                {
                    hasUnavailableExtDep = true;
                    if (extDep.Priority == ExternalDependencyPriority.Required)
                        hasUnavailableRequiredExtDep = true;
                }
            }
            if (hasUnavailableRequiredExtDep || this.PersistentState.GetValueOrDefault(ExtDepDialogShownVersionKey) != app.ExternalDependenciesVersion)
            {
                if (hasUnavailableExtDep)
                    ExternalDependenciesDialogTask = this.ShowExternalDependenciesDialogAsync();
                else
                    this.PersistentState.SetValue(ExtDepDialogShownVersionKey, app.ExternalDependenciesVersion);
            }
        }

        // wait for external dependencies dialog, the shown version is saved before showing it so every main window waits while it is shown
        if (ExternalDependenciesDialogTask is not null)
        {
            // wait for closing dialog
            this.isShowingInitialDialogs = true;
            await ExternalDependenciesDialogTask;
            ExternalDependenciesDialogTask = null;
            this.isShowingInitialDialogs = false;

            // check state again because the window may have been closed or deactivated while showing dialog
            if (!this.IsOpened || !this.IsActive || this.isClosingScheduled || app.IsShutdownStarted)
                return;
        }

        // all dialogs closed
        if (!this.isClosingScheduled && !app.IsShutdownStarted)
        {
            this.Logger.LogWarning("All initial dialogs closed");
            this.SetAndRaise(AreInitialDialogsClosedProperty, ref this.areInitialDialogsClosed, true);
            this.OnInitialDialogsClosed();
        }
    }


    // Show initial dialog shared by main windows without owner window, with the closer to be called when the last main window is being closed.
    static async Task<TResult> ShowSharedInitialDialogAsync<TResult>(CommonDialog<TResult> dialog, Func<bool> closer)
    {
        SharedInitialDialogCloser = closer;
        try
        {
            return await dialog.ShowDialog(null);
        }
        finally
        {
            SharedInitialDialogCloser = null;
        }
    }
    
    
    // Update padding of client.
    void UpdateClientPadding()
    {
        // check state
        if (this.IsClosed || !this.ExtendClientAreaToDecorationsHint)
            return;
        var windowState = this.WindowState;
        if (windowState == WindowState.Minimized)
            return;

        // check content
        if (this.contentPresenter is null)
            return;

        // cancel current animation
        this.contentPaddingAnimator?.Cancel();

        // update content padding
        // [Workaround] cannot use padding of window because that thickness transition doesn't work on it
        var margin = windowState switch
        {
            WindowState.FullScreen
                or WindowState.Maximized => ExtendedClientAreaWindowConfiguration.ContentPaddingInMaximized,
            _ => ExtendedClientAreaWindowConfiguration.ContentPadding,
        };
        if (this.isFirstContentPaddingUpdate)
        {
            this.isFirstContentPaddingUpdate = false;
            this.contentPresenter.Padding = margin;
        }
        else
        {
            this.contentPaddingAnimator = new ThicknessRenderingAnimator(this, this.contentPresenter.Padding, margin).Also(it =>
            {
                it.Completed += (_, _) => this.contentPresenter.Padding = it.EndValue;
                it.Duration = this.FindResourceOrDefault("TimeSpan/MainWindow.ContentPaddingTransition", TimeSpan.FromMilliseconds(500));
                it.Interpolator = Interpolators.FastDeceleration;
                it.ProgressChanged += (_, _) => this.contentPresenter.Padding = it.Value;
                it.Start();
            });
        }
    }
    
    
    // Update rendered debug overlays.
    void UpdateDebugOverlays()
    {
        var overlays = RendererDebugOverlays.None;
        var config = this.Configuration;
        if (config.GetValueOrDefault(ConfigurationKeys.ShowFpsDebugOverlay))
            overlays |= RendererDebugOverlays.Fps;
        if (config.GetValueOrDefault(ConfigurationKeys.ShowLayoutTimeGraphDebugOverlay))
            overlays |= RendererDebugOverlays.LayoutTimeGraph;
        if (config.GetValueOrDefault(ConfigurationKeys.ShowRenderTimeGraphDebugOverlay))
            overlays |= RendererDebugOverlays.RenderTimeGraph;
        this.RendererDiagnostics.DebugOverlays = overlays;
    }


    // Update chrome hints for extending client area.
    void UpdateExtendClientAreaChromeHints(bool willBeFullScreen)
    {
        // check state
        if (this.IsClosed || !this.ExtendClientAreaToDecorationsHint || Platform.IsNotMacOS)
            return;

        // [Workaround] Use thick title bar to show large caption buttons, but restore to normal title bar
        // before entering full-screen mode to prevent showing empty toolbar with menu bar.
        // The same effect which was done by Avalonia 11 with ExtendClientAreaChromeHints.OSXThickTitleBar.
        var isFullScreen = willBeFullScreen || this.WindowState == WindowState.FullScreen;
        this.IsMacOSThickTitleBarEnabled = !isFullScreen;

        // setup controller to show window buttons in full-screen mode
        if (this.fullScreenWindowControls is null)
            this.GetOrCreateNSWindow()?.Let(it => this.fullScreenWindowControls = new FullScreenWindowControls(it));

        // use compact toolbar style to keep system title bar thin so that window buttons align with the title bar area drawn by application
        this.nsWindow?.Let(it => it.ToolbarStyle = NSWindowToolbarStyle.UnifiedCompact);

        // keep title in system title bar hidden because the title bar area drawn by application shows window buttons and title in full-screen mode
        this.nsWindow?.TitleVisibility = NSWindow.TitleAppearance.Hidden;
    }


    // Update client area extending state.
    void UpdateExtendingClientArea()
    {
        if (!this.IsExtendingClientAreaAllowed || !ExtendedClientAreaWindowConfiguration.IsExtendedClientAreaSupported)
        {
            this.ExtendClientAreaToDecorationsHint = false;
            return;
        }
        this.ExtendClientAreaToDecorationsHint = true;
    }


    // Update whether multiple main windows are in the same desktop as this window or not.
    void UpdateHasMultipleMainWindowsInSameDesktop()
    {
        var count = 0;
        foreach (var mainWindow in this.Application.MainWindows)
        {
            if (!this.IsInSameDesktop(mainWindow))
                continue;
            ++count;
            if (count > 1)
                break;
        }
        this.SetAndRaise(HasMultipleMainWindowsInSameDesktopProperty, ref this.hasMultipleMainWindowsInSameDesktop, count > 1);
    }
}


/// <summary>
/// Base class of main window pf application.
/// </summary>
/// <typeparam name="TViewModel">Type of view-model.</typeparam>
public abstract class MainWindow<TViewModel> : MainWindow, IMainWindow where TViewModel : MainWindowViewModel
{
    // Fields.
    TViewModel? attachedViewModel;


    /// <summary>
    /// Initialize new <see cref="MainWindow{TViewModel}"/> instance.
    /// </summary>
    protected MainWindow()
    {
        // observe self properties
        this.GetObservable(DataContextProperty).Subscribe(dataContext =>
        {
            if (this.attachedViewModel is not null)
            {
                this.OnDetachFromViewModel(this.attachedViewModel);
                this.attachedViewModel = null;
            }
            this.attachedViewModel = dataContext as TViewModel;
            if (this.attachedViewModel is not null)
                this.OnAttachToViewModel(this.attachedViewModel);
        });
    }


    /// <summary>
    /// Called to attach to view-model.
    /// </summary>
    /// <param name="viewModel">View-model.</param>
    protected virtual void OnAttachToViewModel(TViewModel viewModel)
    {
        // attach
        viewModel.PropertyChanged += this.OnViewModelPropertyChanged;

        // update title
        this.Title = viewModel.Title;
    }


    /// <summary>
    /// Called to detach from view-model.
    /// </summary>
    /// <param name="viewModel">View-model.</param>
    protected virtual void OnDetachFromViewModel(TViewModel viewModel)
    {
        // detach
        viewModel.PropertyChanged -= this.OnViewModelPropertyChanged;
    }
    
    
    // Called when property of view-model changed.
    void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => this.OnViewModelPropertyChanged(e);


    /// <summary>
    /// Called when property of view-model changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnViewModelPropertyChanged(PropertyChangedEventArgs e)
    {
        if (this.DataContext is not TViewModel viewModel)
            return;
        if (e.PropertyName == nameof(MainWindowViewModel.Title))
            this.Title = viewModel.Title;
    }
}


/// <summary>
/// Base class of main window pf application.
/// </summary>
/// <typeparam name="TApp">Type of application.</typeparam>
/// <typeparam name="TViewModel">Type of view-model.</typeparam>
public abstract class MainWindow<TApp, TViewModel> : MainWindow<TViewModel> where TApp : class, IAppSuiteApplication where TViewModel : MainWindowViewModel
{
    /// <summary>
    /// Get application instance.
    /// </summary>
    public new TApp Application => (TApp)base.Application;
}