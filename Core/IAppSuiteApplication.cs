using Avalonia.Controls;
using Avalonia.Styling;
using CarinaStudio.AppSuite.UsageData;
using CarinaStudio.IO;
using CarinaStudio.Threading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite;

/// <summary>
/// Interface of AppSuite application.
/// </summary>
public interface IAppSuiteApplication : IAvaloniaApplication
{
    /// <summary>
    /// Data for exception related events.
    /// </summary>
    public class ExceptionEventArgs : EventArgs
    {
        /// <summary>
        /// Initialize new <see cref="ExceptionEventArgs"/> instance.
        /// </summary>
        /// <param name="ex">Exception.</param>
        public ExceptionEventArgs(Exception ex) =>
            this.Exception = ex;
        
        /// <summary>
        /// Get exception.
        /// </summary>
        public Exception Exception { get; }
        
        /// <summary>
        /// Get or set whether exception has been handled or not.
        /// </summary>
        public bool Handled { get; set; }
    }
    
    
    /// <summary>
    /// Activate Pro version.
    /// </summary>
    /// <param name="window">Window.</param>
    /// <returns>Task of Pro version activation.</returns>
	Task ActivateProVersionAsync(Window? window);


    /// <summary>
    /// Add custom resource to application resource dictionary.
    /// </summary>
    /// <param name="resource">Resource.</param>
    /// <returns><see cref="IDisposable"/> which represents token of added resource.</returns>
    IDisposable AddCustomResource(IResourceProvider resource);


    /// <summary>
    /// Add custom style to application styles.
    /// </summary>
    /// <param name="style">Resource.</param>
    /// <returns><see cref="IDisposable"/> which represents token of added style.</returns>
    IDisposable AddCustomStyle(IStyle style);


    /// <summary>
    /// Get version of Privacy Policy which was agreed by user.
    /// </summary>
    Version? AgreedPrivacyPolicyVersion { get; }


    /// <summary>
    /// Get version of User Agreement which was agreed by user.
    /// </summary>
    Version? AgreedUserAgreementVersion { get; }


    /// <summary>
    /// Called when user agree the Privacy Policy.
    /// </summary>
    void AgreePrivacyPolicy();


    /// <summary>
    /// Called when user agree the User Agreement.
    /// </summary>
    void AgreeUserAgreement();
    
    
    /// <summary>
    /// Get application icon.
    /// </summary>
    WindowIcon ApplicationIcon { get; }
    
    
    /// <summary>
    /// Get version of Avalonia.
    /// </summary>
    [ThreadSafe]
    Version AvaloniaVersion { get; }


    /// <summary>
    /// Get document of change list of application.
    /// </summary>
    DocumentSource? ChangeList { get; }


    /// <summary>
    /// Check whether the given application culture is supported or not.
    /// </summary>
    /// <param name="culture">The application culture.</param>
    /// <returns>True if the application culture is supported.</returns>
    bool CheckApplicationCultureSupport(ApplicationCulture culture);


    /// <summary>
	/// Check for application update asynchronously.
	/// </summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="forceShowingDialog">True to show dialog whether or not an application update is available.</param>
    /// <returns>True if application update has been found and update has been started.</returns>
	Task<bool> CheckForApplicationUpdateAsync(Window? owner, bool forceShowingDialog);


    /// <summary>
    /// Check application update information asynchronously.
    /// </summary>
    /// <returns>Task to wait for checking.</returns>
    Task<ApplicationUpdateInfo?> CheckForApplicationUpdateAsync();
    
    
    /// <summary>
    /// Get current variant of Chinese.
    /// </summary>
    ChineseVariant ChineseVariant { get; }


    /// <summary>
    /// Get application configuration.
    /// </summary>
    [ThreadSafe]
    Configuration.ISettings Configuration { get; }


    /// <summary>
    /// Create builder to build arguments to launch application.
    /// </summary>
    /// <returns>Builder.</returns>
    ApplicationArgsBuilder CreateApplicationArgsBuilder();


    /// <summary>
    /// Create view-model of application info.
    /// </summary>
    /// <returns>View-model of application info.</returns>
    ViewModels.ApplicationInfo CreateApplicationInfoViewModel();


    /// <summary>
    /// Create view-model of application options.
    /// </summary>
    /// <returns>View-model of application options.</returns>
    ViewModels.ApplicationOptions CreateApplicationOptionsViewModel();
    
    
    /// <summary>
    /// Create view-model of application updater.
    /// </summary>
    /// <returns>View-model of application updater.</returns>
    ViewModels.ApplicationUpdater CreateApplicationUpdaterViewModel();


    /// <summary>
    /// Get instance of <see cref="IAppSuiteApplication"/> of current process.
    /// </summary>
    public static new IAppSuiteApplication Current
    {
        get
        {
            if (Avalonia.Application.Current is { } avaloniaApp)
                return (IAppSuiteApplication)avaloniaApp;
            return MockInstance ?? throw new InvalidOperationException("Application instance is not ready.");
        }
    }


    /// <summary>
    /// Get instance of <see cref="IAppSuiteApplication"/> of current process, or Null if instance doesn't exist.
    /// </summary>
    public static new IAppSuiteApplication? CurrentOrNull
    {
        get
        {
            if (Avalonia.Application.Current is { } avaloniaApp)
                return avaloniaApp as IAppSuiteApplication;
            return MockInstance;
        }
    }


    /// <summary>
    /// Get or set custom screen scale factor for Linux.
    /// </summary>
    double CustomScreenScaleFactor { get; set; }
    
    
    /// <summary>
    /// Deactivate Pro version and remove current device from product.
    /// </summary>
    /// <param name="window">Window.</param>
    /// <returns>Task of deactivating Pro version.</returns>
    Task DeactivateProVersionAndRemoveDeviceAsync(Window? window);


    /// <summary>
    /// Get effective custom screen scale factor for Linux.
    /// </summary>
    double EffectiveCustomScreenScaleFactor { get; }


    /// <summary>
    /// Get theme mode which is currently applied to application.
    /// </summary>
    ThemeMode EffectiveThemeMode { get; }


    /// <summary>
    /// Get all external dependencies of application.
    /// </summary>
    IEnumerable<ExternalDependency> ExternalDependencies { get; }


    /// <summary>
    /// Get version to identify the collection of external dependencies.
    /// </summary>
    int ExternalDependenciesVersion { get; }


    /// <summary>
    /// Raised when unhandled exception occurred in application lifetime.
    /// </summary>
    event EventHandler<ExceptionEventArgs>? ExceptionOccurredInApplicationLifetime;


    /// <summary>
    /// Get information of hardware.
    /// </summary>
    [ThreadSafe]
    HardwareInfo HardwareInfo { get; }
    
    
    /// <summary>
    /// Check the mode of how the application should be installed on device.
    /// </summary>
    [ThreadSafe]
    ApplicationInstallationMode InstallationMode { get; }
    
    
    /// <summary>
    /// Check whether at least one window of application is active or not.
    /// </summary>
    [ThreadSafe]
    bool IsActive { get; }
    
    
    /// <summary>
    /// Check whether checking and applying application update is supported or not.
    /// </summary>
    /// <remarks>It is not supported when the application is installed and managed by package manager with unknown <see cref="PackageType"/>, or no package manifest URI is specified.</remarks>
    bool IsApplicationUpdateSupported { get; }
    
    
    /// <summary>
    /// Check whether applying system text scale factor to <see cref="TextScaleFactor"/> is supported or not.
    /// </summary>
    [ThreadSafe]
    bool IsApplyingSystemTextScaleFactorSupported { get; }


    /// <summary>
    /// Check whether application is running in background mode or not.
    /// </summary>
    [ThreadSafe]
    bool IsBackgroundMode { get; }


    /// <summary>
    /// Check whether application is launched in clean mode or not.
    /// </summary>
    [ThreadSafe]
    bool IsCleanMode { get; }
    
    
    /// <summary>
    /// Check whether shutting down for critical case/reason has been started or not.
    /// </summary>
    [ThreadSafe]
    bool IsCriticalShutdownStarted { get; }


    /// <summary>
    /// Check whether application is running in debug mode or not.
    /// </summary>
    [ThreadSafe]
    bool IsDebugMode { get; }


    /// <summary>
    /// Check whether this is the first time application launch or not.
    /// </summary>
    [ThreadSafe]
    bool IsFirstLaunch { get; }


    /// <summary>
    /// Check whether the current Privacy Policy has been agreed by user or not.
    /// </summary>
    bool IsPrivacyPolicyAgreed { get; }


    /// <summary>
    /// Check whether the Privacy Policy has been agreed by user before or not.
    /// </summary>
    bool IsPrivacyPolicyAgreedBefore { get; }


    /// <summary>
    /// Check whether restarting all root windows is needed or not.
    /// </summary>
    bool IsRestartingRootWindowsNeeded { get; }


    /// <summary>
    /// Check whether application is running as Administrator/Superuser or not.
    /// </summary>
    [ThreadSafe]
    bool IsRunningAsAdministrator { get; }


    /// <summary>
    /// Check whether <see cref="ThemeMode.System"/> is supported or not.
    /// </summary>
    [ThreadSafe]
    bool IsSystemThemeModeSupported { get; }
    
    
    /// <summary>
    /// Check whether application is running in testing mode or not.
    /// </summary>
    [ThreadSafe]
    bool IsTestingMode { get; }


    /// <summary>
    /// Check whether the current User Agreement has been agreed by user or not.
    /// </summary>
    bool IsUserAgreementAgreed { get; }


    /// <summary>
    /// Check whether the User Agreement has been agreed by user before or not.
    /// </summary>
    bool IsUserAgreementAgreedBefore { get; }


    /// <summary>
    /// Check whether application is user interactive or not.
    /// </summary>
    bool IsUserInteractive { get; }


    /// <summary>
    /// Get latest active main window.
    /// </summary>
    Controls.MainWindow? LatestActiveMainWindow { get; }


    /// <summary>
    /// Get latest active window.
    /// </summary>
    Window? LatestActiveWindow { get; }
    
    
    /// <summary>
    /// Get variant of Chinese to launch application.
    /// </summary>
    ChineseVariant LaunchChineseVariant { get; }


    /// <summary>
    /// Get options to launch application which is converted by arguments passed to application.
    /// </summary>
    IDictionary<string, object> LaunchOptions { get; }


    /// <summary>
    /// Layout existing main windows.
    /// </summary>
    /// <param name="screen"><see cref="Avalonia.Platform.Screen"/> to layout main windows.</param>
    /// <param name="layout">Layout.</param>
    /// <param name="activeMainWindow">Main window which should be active one after layout.</param>
    /// <remarks>Only main windows in the same desktop as <paramref name="activeMainWindow"/> (or the latest active main window) will be laid out on platforms which support getting the desktop of window.</remarks>
    void LayoutMainWindows(Avalonia.Platform.Screen screen, Controls.MultiWindowLayout layout, Controls.MainWindow? activeMainWindow);


    /// <summary>
    /// Raised when start loading string resources for given culture.
    /// </summary>
    event EventHandler<IAppSuiteApplication, CultureInfo>? LoadingStrings;


    /// <summary>
    /// Load <see cref="IApplication.PersistentState"/> from file.
    /// </summary>
    /// <returns>Task of loading.</returns>
    Task LoadPersistentStateAsync();


    /// <summary>
    /// Load <see cref="IApplication.Settings"/> from file.
    /// </summary>
    /// <returns>Task of loading.</returns>
    Task LoadSettingsAsync();


    /// <summary>
    /// Load string resource in XAML format.
    /// </summary>
    /// <param name="uri">URI of string resource.</param>
    /// <returns>Loaded string resource, or Null if failed to load.</returns>
    IResourceProvider? LoadStringResource(Uri uri);


    /// <summary>
    /// Get list of main windows.
    /// </summary>
    IList<Controls.MainWindow> MainWindows { get; }
    
    
    /// <summary>
    /// Get or set mock instance of <see cref="IAppSuiteApplication"/>.
    /// </summary>
    internal static IAppSuiteApplication? MockInstance { get; set; }


    /// <summary>
    /// Get name of application.
    /// </summary>
    [ThreadSafe]
    string Name { get; }


    /// <summary>
    /// Get URIs of application package manifest.
    /// </summary>
    IEnumerable<Uri> PackageManifestUris { get; }


    /// <summary>
    /// Get type of package which the application was installed from.
    /// </summary>
    /// <remarks>The value is meaningful only when <see cref="InstallationMode"/> is <see cref="ApplicationInstallationMode.PackageManager"/>.</remarks>
    [ThreadSafe]
    ApplicationPackageType PackageType { get; }


    /// <summary>
    /// Perform garbage collection.
    /// </summary>
    /// <param name="collectionMode">GC mode.</param>
    void PerformGC(GCCollectionMode collectionMode = GCCollectionMode.Default);


    /// <summary>
    /// Get version of application in previous launch.
    /// </summary>
    [ThreadSafe]
    Version? PreviousVersion { get; }


    /// <summary>
    /// Get latest document of Privacy Policy.
    /// </summary>
    DocumentSource? PrivacyPolicy { get; }


    /// <summary>
    /// Get version of the Privacy Policy. Null means there is no Privacy Policy.
    /// </summary>
    Version? PrivacyPolicyVersion { get; }


    /// <summary>
    /// Get information of current process.
    /// </summary>
    [ThreadSafe]
    ProcessInfo ProcessInfo { get; }


    /// <summary>
    /// Get <see cref="Product.IProductManager"/> for product management.
    /// </summary>
    Product.IProductManager ProductManager { get; }


    /// <summary>
    /// Start purchasing Pro version.
    /// </summary>
    /// <param name="window">Window.</param>
    void PurchaseProVersion(Window? window);


    /// <summary>
    /// Get read-only list of main windows ordered from the most recently active one.
    /// </summary>
    /// <remarks>
    /// A main window is moved to the front when it is activated, and joins at the back when it is opened, so main windows which have never been activated are placed last.
    /// A main window is removed once it is closed. Main windows which have been created but not opened yet are not included, while main windows which are closing are still included.
    /// The same list instance is returned every time and is updated on UI thread. Observe it through <see cref="System.Collections.Specialized.INotifyCollectionChanged"/> when the list implements it.
    /// </remarks>
    IList<Controls.MainWindow> RecentlyActiveMainWindows { get; }


    /// <summary>
    /// Get type of application releasing.
    /// </summary>
    ApplicationReleasingType ReleasingType { get; }


    /// <summary>
    /// Restart application.
    /// </summary>
    /// <param name="argsBuilder">Builder to build arguments to restart.</param>
    /// <param name="asAdministrator">True to restart application as Administrator/Superuser.</param>
    /// <param name="reason">Reason of shutting down to restart.</param>
    /// <returns>True if restarting has been accepted.</returns>
    bool Restart(ApplicationArgsBuilder argsBuilder, bool asAdministrator = false, ApplicationShutdownReason reason = ApplicationShutdownReason.None);


    /// <summary>
    /// Request restarting given main window asynchronously.
    /// </summary>
    /// <param name="mainWindow">Main window to restart.</param>
    /// <returns>Task of restarting main window. The result will be True if restarting has been accepted.</returns>
    Task<bool> RestartMainWindowAsync(Controls.MainWindow mainWindow);


    /// <summary>
    /// Request restarting all root windows asynchronously.
    /// </summary>
    /// <returns>Task of restarting all root windows. The result will be True if restarting has been accepted.</returns>
    Task<bool> RestartRootWindowsAsync();


    /// <summary>
    /// Save <see cref="IApplication.PersistentState"/> to file.
    /// </summary>
    /// <param name="isCritical">True if saving persistent state for critical reason.</param>
    /// <returns>Task of saving.</returns>
    Task SavePersistentStateAsync(bool isCritical = false);


    /// <summary>
    /// Save <see cref="IApplication.Settings"/> to file.
    /// </summary>
    /// <param name="isCritical">True if saving settings for critical reason.</param>
    /// <returns>Task of saving.</returns>
    Task SaveSettingsAsync(bool isCritical = false);


    /// <summary>
    /// Show dialog of application information.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <returns>Task of showing dialog.</returns>
    Task ShowApplicationInfoDialogAsync(Window? owner);


    /// <summary>
    /// Show dialog of application options.
    /// </summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="section">Section of options to show.</param>
    /// <returns>Task of showing dialog.</returns>
    Task ShowApplicationOptionsDialogAsync(Window? owner, string? section = null);


    /// <summary>
    /// Create and show main window asynchronously.
    /// </summary>
    /// <param name="windowCreatedAction">Action to perform when window created.</param>
    /// <returns>Task of showing main window. The result will be True if main window created and shown successfully.</returns>
    Task<bool> ShowMainWindowAsync(Action<Controls.MainWindow>? windowCreatedAction = null);


    /// <summary>
    /// Close all main windows and shut down application.
    /// </summary>
    /// <param name="delay">Delay before start process of shutting down in milliseconds.</param>
    /// <param name="reason">Reason of shutting down.</param>
    void Shutdown(int delay = 0, ApplicationShutdownReason reason = ApplicationShutdownReason.None);


    /// <summary>
    /// Get reason of shutting down the application.
    /// </summary>
    [ThreadSafe]
    ApplicationShutdownReason ShutdownReason { get; }


    /// <summary>
    /// Start tracing for performance profiling.
    /// </summary>
    /// <param name="outputFileName">Name of output file.</param>
    /// <returns>Token of the tracing. Call <see cref="IDisposable.Dispose"/> to stop the tracing.</returns>
    IDisposable StartTracing(string outputFileName);
    
    
    /// <summary>
    /// Get the theme mode which is currently applied by system.
    /// </summary>
    ThemeMode SystemThemeMode { get; }
    
    
    /// <summary>
    /// Take single memory snapshot.
    /// </summary>
    /// <param name="outputFileName">Name of output snapshot file.</param>
    /// <returns>True if memory snapshot has been taken successfully.</returns>
    bool TakeMemorySnapshot(string outputFileName);
    
    
    /// <summary>
    /// Scale factor for text.
    /// </summary>
    [ThreadSafe]
    double TextScaleFactor { get; }


    /// <summary>
    /// Get latest checked application update information.
    /// </summary>
    ApplicationUpdateInfo? UpdateInfo { get; }
    
    
    /// <summary>
    /// Get the component to collect the application usage data.
    /// </summary>
    IUsageManager UsageManager { get; }


    /// <summary>
    /// Get latest document of User Agreement.
    /// </summary>
    DocumentSource? UserAgreement { get; }


    /// <summary>
    /// Get version of the User Agreement. Null means there is no User Agreement.
    /// </summary>
    Version? UserAgreementVersion { get; }


    /// <summary>
    /// Get all windows of application.
    /// </summary>
    IList<Window> Windows { get; }
}


/// <summary>
/// Builder for arguments to launch application.
/// </summary>
public class ApplicationArgsBuilder : ICloneable, IEquatable<ApplicationArgsBuilder>
{
    /// <summary>
    /// Initialize new <see cref="ApplicationArgsBuilder"/> instance.
    /// </summary>
    public ApplicationArgsBuilder()
    { }


    /// <summary>
    /// Initialize new <see cref="ApplicationArgsBuilder"/> instance.
    /// </summary>
    /// <param name="template">Template.</param>
    public ApplicationArgsBuilder(ApplicationArgsBuilder template)
    {
        this.DirectoryToImportAppData = template.DirectoryToImportAppData;
        this.IsCleanMode = template.IsCleanMode;
        this.IsDebugMode = template.IsDebugMode;
        this.IsTestingMode = template.IsTestingMode;
        this.RestoringMainWindows = template.RestoringMainWindows;
    }


    /// <summary>
    /// Clone the builder.
    /// </summary>
    /// <returns>Cloned builder.</returns>
    public virtual ApplicationArgsBuilder Clone() => 
        new(this);
    

    /// <inheritdoc/>
    object ICloneable.Clone() =>
        this.Clone();
    
    
    /// <summary>
    /// Get or set path of directory to import application data from.
    /// </summary>
    public string? DirectoryToImportAppData { get; set; }


    /// <inheritdoc/>
    public virtual bool Equals(ApplicationArgsBuilder? builder) =>
        builder is not null
        && PathEqualityComparer.Default.Equals(this.DirectoryToImportAppData, builder.DirectoryToImportAppData)
        && this.IsCleanMode == builder.IsCleanMode
        && this.IsDebugMode == builder.IsDebugMode
        && this.IsTestingMode == builder.IsTestingMode
        && this.RestoringMainWindows == builder.RestoringMainWindows;


    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is ApplicationArgsBuilder builder && this.Equals(builder);


    /// <inheritdoc/>
    // ReSharper disable NonReadonlyMemberInGetHashCode
    public override int GetHashCode() =>
        ((this.IsDebugMode ? 1 : 0) << 31) | ((this.IsTestingMode ? 1 : 0) << 30);
    // ReSharper restore NonReadonlyMemberInGetHashCode
    

    /// <summary>
    /// Get or set whether application should be launched in clean mode or not.
    /// </summary>
    public bool IsCleanMode { get; set; }


    /// <summary>
    /// Get or set whether application should be launched in debug mode or not.
    /// </summary>
    public bool IsDebugMode { get; set; }


    /// <summary>
    /// Get or set whether application should be launched in testing mode or not.
    /// </summary>
    public bool IsTestingMode { get; set; }


    /// <summary>
    /// Get or set whether main windows should be restored after launching application or not.
    /// </summary>
    public bool RestoringMainWindows { get; set; }


    /// <inheritdoc/>
    public override string ToString()
    {
        var buffer = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(this.DirectoryToImportAppData))
        {
            if (buffer.Length > 0)
                buffer.Append(' ');
            buffer.Append(AppSuiteApplication.ImportAppDataArgument);
            buffer.Append(" \"");
            buffer.Append(this.DirectoryToImportAppData.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            buffer.Append('\"');
        }
        if (this.IsCleanMode)
        {
            if (buffer.Length > 0)
                buffer.Append(' ');
            buffer.Append(AppSuiteApplication.CleanModeArgument);
        }
        if (this.IsDebugMode)
        {
            if (buffer.Length > 0)
                buffer.Append(' ');
            buffer.Append(AppSuiteApplication.DebugArgument);
        }
        if (this.IsTestingMode)
        {
            if (buffer.Length > 0)
                buffer.Append(' ');
            buffer.Append(AppSuiteApplication.TestingArgument);
        }
        if (this.RestoringMainWindows)
        {
            if (buffer.Length > 0)
                buffer.Append(' ');
            buffer.Append(AppSuiteApplication.RestoreMainWindowsArgument);
        }
        return buffer.ToString();
    }
}


/// <summary>
/// Extensions for <see cref="IAppSuiteApplication"/>.
/// </summary>
public static class AppSuiteApplicationExtensions
{
    // Fields.
    static Uri? baseAvaloniaResourceUri;
    
    
    /// <summary>
    /// Activate Pro version.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <returns>Task of Pro version activation.</returns>
    public static Task ActivateProVersionAsync(this IAppSuiteApplication app) =>
        app.ActivateProVersionAsync(null);


    /// <summary>
    /// Check whether the version of Avalonia is equivalent to or greater than given version or not.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <param name="major">Major version.</param>
    /// <param name="minor">Minor version.</param>
    /// <param name="build">Build number.</param>
    /// <returns>True if the version of Avalonia is equivalent to or greater than given version.</returns>
    public static bool CheckAvaloniaVersion(this IAppSuiteApplication app, int major, int minor, int build = 0)
    {
        var version = app.AvaloniaVersion;
        if (version.Major > major)
            return true;
        if (version.Major < major)
            return false;
        if (version.Minor > minor)
            return true;
        if (version.Minor < minor)
            return false;
        return version.Build >= build;
    }
    
    
    /// <summary>
    /// Check for application update asynchronously.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <param name="forceShowingDialog">True to show dialog whether or not an application update is available.</param>
    /// <returns>True if application update has been found and update has been started.</returns>
    public static Task<bool> CheckForApplicationUpdateAsync(this IAppSuiteApplication app, bool forceShowingDialog) =>
        app.CheckForApplicationUpdateAsync(null, forceShowingDialog);


    /// <summary>
    /// Create URI of avalonia resource in assembly of application.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <param name="path">Path to resource.</param>
    /// <returns>URI of avalonia resource.</returns>
    public static Uri CreateAvaloniaResourceUri(this IAppSuiteApplication app, string path)
    {
        baseAvaloniaResourceUri ??= new($"avares://{app.Assembly.GetName().Name}");
        return new(baseAvaloniaResourceUri, path);
    }
    
    
    /// <summary>
    /// Deactivate Pro version and remove current device from product.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <returns>Task of deactivating Pro version.</returns>
    public static Task DeactivateProVersionAndRemoveDeviceAsync(this IAppSuiteApplication app) =>
        app.DeactivateProVersionAndRemoveDeviceAsync(null);
    
    
    /// <summary>
    /// Start purchasing Pro version.
    /// </summary>
    /// <param name="app">Application.</param>
    public static void PurchaseProVersion(this IAppSuiteApplication app) =>
        app.PurchaseProVersion(null);
    
    
    /// <summary>
    /// Show dialog of application information without specific owner window.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <returns>Task of showing dialog.</returns>
    public static Task ShowApplicationInfoDialogAsync(this IAppSuiteApplication app) =>
        app.ShowApplicationInfoDialogAsync(null);
    
    
    /// <summary>
    /// Show dialog of application options without specific owner window.
    /// </summary>
    /// <param name="app">Application.</param>
    /// <param name="section">Section of options to show.</param>
    /// <returns>Task of showing dialog.</returns>
    public static Task ShowApplicationOptionsDialogAsync(this IAppSuiteApplication app, string? section = null) =>
        app.ShowApplicationOptionsDialogAsync(null, section);
}