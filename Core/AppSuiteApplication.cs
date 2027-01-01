#define APPLY_CONTROL_BRUSH_ANIMATIONS
//#define APPLY_ITEM_BRUSH_ANIMATIONS
//#define TRACING_FOR_LAUNCH

using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CarinaStudio.AppSuite.Controls;
using CarinaStudio.AppSuite.Media;
using CarinaStudio.AppSuite.Net;
using CarinaStudio.AppSuite.Product;
using CarinaStudio.AppSuite.Scripting;
using CarinaStudio.AppSuite.UsageData;
using CarinaStudio.AutoUpdate;
using CarinaStudio.AutoUpdate.Resolvers;
using CarinaStudio.Collections;
using CarinaStudio.Configuration;
using CarinaStudio.Controls;
using CarinaStudio.IO;
using CarinaStudio.Logging;
using CarinaStudio.Net;
using CarinaStudio.Threading;
using CarinaStudio.ViewModels;
using JetBrains.Profiler.SelfApi;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using NLog;
using NLog.Config;
using NLog.Extensions.Logging;
using RangeSlider.Avalonia.Themes.Fluent;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ThreadSafeAttribute = CarinaStudio.Threading.ThreadSafeAttribute;

namespace CarinaStudio.AppSuite;

/// <summary>
/// Base implementation of <see cref="IAppSuiteApplication"/>.
/// </summary>
public abstract partial class AppSuiteApplication : Application, IAppSuiteApplication
{
    /// <summary>
    /// Method to parse arguments to launch application.
    /// <param name="args">Arguments.</param>
    /// <param name="argIndex">Index of argument to be parsed.</param>
    /// <param name="launchOptions"><see cref="IDictionary{String,Object}"/> to keep parsed arguments as launch options.</param>
    /// <returns>Number of consumed arguments.</returns>
    /// </summary>
    public delegate int ArgumentsParser(string[] args, int argIndex, IDictionary<string, object> launchOptions);
    
    
    // Implementation of ILogSink to get logs from Avalonia.
    class AvaloniaLogSink(AppSuiteApplication app) : Avalonia.Logging.ILogSink
    {
        // Convert from Avalonia log level.
        Microsoft.Extensions.Logging.LogLevel ConvertToLogLevel(Avalonia.Logging.LogEventLevel level) => level switch
        {
            Avalonia.Logging.LogEventLevel.Debug => Microsoft.Extensions.Logging.LogLevel.Debug,
            Avalonia.Logging.LogEventLevel.Error => Microsoft.Extensions.Logging.LogLevel.Error,
            Avalonia.Logging.LogEventLevel.Fatal => Microsoft.Extensions.Logging.LogLevel.Critical,
            Avalonia.Logging.LogEventLevel.Information => this.IsInfoLoggingEnabled 
                ? Microsoft.Extensions.Logging.LogLevel.Information
                : Microsoft.Extensions.Logging.LogLevel.None,
            Avalonia.Logging.LogEventLevel.Verbose => this.IsVerboseLoggingEnabled 
                ? Microsoft.Extensions.Logging.LogLevel.Trace
                : Microsoft.Extensions.Logging.LogLevel.None,
            Avalonia.Logging.LogEventLevel.Warning => Microsoft.Extensions.Logging.LogLevel.Warning,
            _ => Microsoft.Extensions.Logging.LogLevel.None,
        };
        
        /// <inheritdoc/>
        public bool IsEnabled(Avalonia.Logging.LogEventLevel level, string area) =>
            app.avaloniaLogger.IsEnabled(this.ConvertToLogLevel(level));
        
        // Whether information logging is enabled or not.
        public volatile bool IsInfoLoggingEnabled;

        // Whether verbose logging is enabled or not.
        public volatile bool IsVerboseLoggingEnabled;
        
        /// <inheritdoc/>
        public void Log(Avalonia.Logging.LogEventLevel level, string area, object? source, string messageTemplate)
        {
            var convertedLevel = this.ConvertToLogLevel(level);
            if (convertedLevel != Microsoft.Extensions.Logging.LogLevel.None)
                app.OnPrintAvaloniaLog(convertedLevel, area, source, messageTemplate);
        }
        
        /// <inheritdoc/>
        public void Log(Avalonia.Logging.LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            var convertedLevel = this.ConvertToLogLevel(level);
            if (convertedLevel == Microsoft.Extensions.Logging.LogLevel.None)
                return;
            app.OnPrintAvaloniaLog(convertedLevel, area, source, messageTemplate, propertyValues);
        }
    }


    // Implementation of Configuration.
    class ConfigurationImpl() : PersistentSettings(JsonSettingsSerializer.Default)
    {
        // Implementations.
        protected override void OnUpgrade(int oldVersion)
        { }
        public override int Version => 1;
    }


    // Token of custom resources.
    class CustomResourceToken(AppSuiteApplication app, IResourceProvider resources) : IDisposable
    {
        // Dispose.
        public void Dispose() =>
            app.RemoveCustomResource(resources);
    }


    // Token of custom style.
    class CustomStyleToken(AppSuiteApplication app, IStyle style) : IDisposable
    {
        // Dispose.
        public void Dispose() =>
            app.RemoveCustomStyle(style);
    }
    
    
    // Class to receive call-back of downloading dotMemory.
    class DotMemoryDownloadingProgressCallback(AppSuiteApplication app) : IProgress<double>
    {
        /// <inheritdoc/>
        public void Report(double value)
        {
            if ((int)(value + 0.5) % 5 == 0)
                app.Logger.LogTrace("Downloading dotMemory: {progress:F2}%", value);
        }
    }
    
    
    // Class to receive call-back of downloading dotTrace.
    class DotTraceDownloadingProgressCallback(AppSuiteApplication app) : IProgress<double>
    {
        /// <inheritdoc/>
        public void Report(double value)
        {
            if ((int)(value + 0.5) % 5 == 0)
                app.Logger.LogTrace("Downloading dotTrace: {progress:F2}%", value);
        }
    }
    
    
    // Implementation of initial settings.
    class InitSettingsImpl() : PersistentSettings(JsonSettingsSerializer.Default)
    {
        // Implementations.
        protected override void OnUpgrade(int oldVersion)
        { }
        public override int Version => 1;
    }


    /// <summary>
    /// Predefined keys of launch options.
    /// </summary>
    protected static class LaunchOptionKeys
    {
        /// <summary>
        /// Path of directory to import application data from.
        /// </summary>
        public const string DirectoryToImportAppData = "DirectoryToImportAppData";
        /// <summary>
        /// Whether clean mode is requested or not.
        /// </summary>
        public const string IsCleanModeRequested = "IsCleanModeRequested";
        /// <summary>
        /// Whether debug mode is requested or not.
        /// </summary>
        public const string IsDebugModeRequested = "IsDebugModeRequested";
        /// <summary>
        /// Whether the application is restarted by system or not.
        /// </summary>
        public const string IsRestartedBySystem = "IsRestartedBySystem";
        /// <summary>
        /// Whether restoring main window is requested or not.
        /// </summary>
        public const string IsRestoringMainWindowsRequested = "IsRestoringMainWindowsRequested";
        /// <summary>
        /// Whether testing mode is requested or not.
        /// </summary>
        public const string IsTestingModeRequested = "IsTestingModeRequested";
        /// <summary>
        /// Fixed scale factor for displaying UI.
        /// </summary>
        public const string ScreenScaleFactor = "ScreenScaleFactor";
    }


    // Holder of main window.
    class MainWindowHolder(ViewModel viewModel, MainWindow? window, Action<MainWindow>? windowCreatedAction)
    {
        public bool IsRestartingRequested;
        public readonly ViewModel ViewModel = viewModel;
        public readonly MainWindow? Window = window;
        public Action<MainWindow>? WindowCreatedAction = windowCreatedAction;
    }


    // Implementation of PersistentState.
    class PersistentStateImpl(AppSuiteApplication app) : PersistentSettings(JsonSettingsSerializer.Default)
    {
        // Implementations.
        protected override void OnUpgrade(int oldVersion) => app.OnUpgradePersistentState(this, oldVersion, this.Version);
        public override int Version => app.PersistentStateVersion;
    }


    // Implementation of Settings.
    class SettingsImpl(AppSuiteApplication app) : PersistentSettings(JsonSettingsSerializer.Default)
    {
        // Implementations.
        protected override void OnUpgrade(int oldVersion) => app.OnUpgradeSettings(this, oldVersion, this.Version);
        public override int Version => app.SettingsVersion;
    }


    // Source to request shutting down.
    enum ShutdownSource
    {
        None,
        Application,
        System,
    }
    
    
    // Implementation of temporary settings.
    class TempSettingsImpl() : PersistentSettings(JsonSettingsSerializer.Default)
    {
        // Implementations.
        protected override void OnUpgrade(int oldVersion)
        { }
        public override int Version => int.MinValue;
    }
    
    
    // Session of tracing.
    class TracingSession(AppSuiteApplication app) : IDisposable
    {
        // Dispose.
        public void Dispose() =>
            app.StopTracing(this);
    }
    
    
    // Constants for usage events tracking.
    static class UsageEvents
    {
        public const string CultureChanged = "App.CultureChanged";
        public const string Launched = "App.Launched";
        public const string ProVersionActivated = "App.ProVersionActivated";
        public const string ProVersionDeactivated = "App.ProVersionDeactivated";
        public const string ThemeModeChanged = "App.ThemeModeChanged";
    }
    
    
    // Constants for usage metrics tracking.
    static class UsageMetrics
    {
        public const string MainWindowCount = "App.MainWindowCount";
    }
    
    
    // Constants for usage collection properties.
    static class UsageProperties
    {
        public const string Culture = "Culture";
        public const string IsDebugMode = "IsDebugMode";
        public const string IsProVersionActivated = "IsProVersion";
        public const string IsRunningAsAdministrator = "IsRunningAsAdmin";
        public const string LaunchTime = "LaunchTime";
        public const string SystemCulture = "SystemCulture";
        public const string SystemThemeMode = "SystemThemeMode";
        public const string ThemeMode = "ThemeMode";
    }


    /// <summary>
    /// Argument indicates to launch in clean mode.
    /// </summary>
    public const string CleanModeArgument = "-clean-mode";
    /// <summary>
    /// Argument indicates to enable debug mode.
    /// </summary>
    public const string DebugArgument = "-debug";
    /// <summary>
    /// Argument indicates to import application data from specific directory.
    /// </summary>
    public const string ImportAppDataArgument = "-import-app-data";
    /// <summary>
    /// Argument indicates to restore main windows.
    /// </summary>
    public const string RestoreMainWindowsArgument = "-restore-main-windows";
    /// <summary>
    /// Argument indicates fixed scale factor for displaying UI.
    /// </summary>
    public const string ScreenScaleFactorArgument = "-screen-scale-factor";
    /// <summary>
    /// Argument indicates to enable testing mode.
    /// </summary>
    public const string TestingArgument = "-test";


    // Constants.
    const int AutoSaveSettingsDelay = 1000;
    const int DeactivationDelay = 300;
    const int FlushingUsageDataInterval = 60 * 60000; // 1 hr
    const int FlushingUsageDataWhenShuttingDownTimeout = 10000;
    const string InitSettingsFileName = "InitSettings.json";
    const double MarkdownHeading3TextColorRatioDark = 0.4;
    const double MarkdownHeading3TextColorRatioLight = 0.5;
    const double MarkdownHeading4TextColorRatioDark = 0.72;
    const double MarkdownHeading4TextColorRatioLight = 0.8;
    const double MarkdownHeadingColorDesaturationDark = 0.3;
    const string PersistentStateFileName = "PersistentState.json";
    const int RemainingWindowsCheckingInterval = 5000;
    const string RestartedBySystemArgument = "-restarted-by-system";
    const int RestoreMinimizedMainWindowsTimeout = 1000;
    const double SelectionBackgroundLightness = 0.48;
    const double SelectionBackgroundLightnessDisabledDark = 0.36;
    const double SelectionBackgroundLightnessDisabledLight = 0.90;
    const double SelectionBackgroundLightnessWindowInactiveLight = 0.82;
    const double SelectionBackgroundPointerOverLightness = 0.44;
    const double SelectionBackgroundPointerOverLightnessWindowInactiveLight = 0.78;
    const string SettingsFileName = "Settings.json";
    const bool SimulateFirstLaunch = false;
    const bool SimulateImportInitSettingsFailure = false;
    const bool SimulateImportPersistentStateFailure = false;
    const bool SimulateImportSettingsFailure = false;
    const double StatusBarBackgroundDesaturationWindowInactive = 0.6;


    // Static fields.
    static readonly SettingKey<string> AgreedPrivacyPolicyVersionKey = new("AgreedPrivacyPolicyVersion", "");
    static readonly SettingKey<string> AgreedUserAgreementVersionKey = new("AgreedUserAgreementVersion", "");
    static Exception? AppDataImportException;
    static bool? AppDataImportResult;
    static string? AppDataDirectoryPath;
    static ApplicationInstallationMode AppInstallationMode = ApplicationInstallationMode.Default;
    static ApplicationPackageType AppPackageType = ApplicationPackageType.Unknown;
    static readonly SettingKey<string> AppVersionKey = new("ApplicationVersion", "");
    static ArgumentsParser? ArgsParser;
    [ThreadStatic]
    static object?[]? AvaloniaLoggingProperties;
    static double CachedCustomScreenScaleFactor = double.NaN;
    static readonly SettingKey<bool> DoNotPromptBeforeTakingMemorySnapshotKey = new("DoNotPromptBeforeTakingMemorySnapshot", false);
    static bool ForceThrowingUnhandledException;
    static IDictionary<string, object>? InitLaunchOptions;
    static string? InitSettingsFilePath;
    static InitSettingsImpl? InitSettingsInstance;
    static readonly SettingKey<bool> IsAcceptNonStableApplicationUpdateInitKey = new("IsAcceptNonStableApplicationUpdateInitialized", false);
    static readonly bool IsRunningFromSourceBuild;
    static ChineseVariant _LaunchChineseVariant;
    static CultureInfo _LaunchCultureInfo = CultureInfo.GetCultureInfo("en-US");
    static readonly SettingKey<int> LogOutputTargetPortKey = new("LogOutputTargetPort");
    static readonly SettingKey<byte[]> MainWindowViewModelStatesKey = new("MainWindowViewModelStates", []);
    static readonly Color MarkdownTextColorDark = Color.FromRgb(0xff, 0xff, 0xff);
    static readonly Color MarkdownTextColorLight = Color.FromRgb(0x1b, 0x1b, 0x1b);
    static readonly string[] MetricsNormalizedFontFileNames = ["NotoSansJP-Bold.ttf", "NotoSansJP-Regular.ttf", "NotoSansSC-Bold.ttf", "NotoSansSC-Regular.ttf", "NotoSansTC-Bold.ttf", "NotoSansTC-Regular.ttf"];
    static string? SettingsFilePath;


    // Fields.
    ResourceDictionary? accentColorResources;
    CancellationTokenSource? activationActionCancellationTokenSource;
    readonly ObservableList<MainWindow> activeMainWindowList = new();
    WindowIcon? appIcon;
    ApplicationInfoDialog? appInfoDialog;
    ApplicationUpdateDialog? appUpdateDialog;
    ScheduledAction? autoSavePersistentStateAction;
    ScheduledAction? autoSaveSettingsAction;
    readonly Microsoft.Extensions.Logging.ILogger avaloniaLogger;
    bool canRequestRestoringMainWindows;
    ScheduledAction? checkRemainingWindowsAction;
    ScheduledAction? checkUpdateInfoAction;
    volatile ISettings? configuration;
    readonly string configurationFilePath;
    Styles? coreThemeResourcesHost;
    readonly long creationTimestamp;
    volatile CultureInfo cultureInfo = CultureInfo.GetCultureInfo("en-US");
    IStyle? customTheme;
    Styles? customThemeHost;
    ScheduledAction? deactivateAction;
    CancellationTokenSource? deactivationActionCancellationTokenSource;
    string defaultFontFamilyName = "";
    readonly Styles extraStyles = new();
    ScheduledAction? flushUsageDataAction;
    long frameworkInitializedTimestamp;
    volatile HardwareInfo? hardwareInfo;
    bool isCriticalShutdownStarted;
    bool isLaunchedEventTracked;
    bool isRestartAsAdminRequested;
    bool isRestartingRootWindowsRequested;
    bool isRestartRequested;
    bool isShutdownStarted;
    bool isShuttingDownProcessStarted;
    readonly long launchStartTimestamp = Stopwatch.GetTimestamp();
    long launchTime = -1;
    IDisposable? launchTracingToken;
    Task? loadingInitPersistentStateTask;
    Task? loadingInitSettingsTask;
    int logOutputTargetPort;
    EventHandler? mainWindowClosedHandler;
    readonly Dictionary<MainWindow, MainWindowHolder> mainWindowHolders = new();
    EventHandler? mainWindowOpenedHandler;
    readonly ObservableList<MainWindow> mainWindows = new();
    readonly CancellationTokenSource multiInstancesServerCancellationTokenSource = new();
    NamedPipeServerStream? multiInstancesServerStream;
    string multiInstancesServerStreamName = "";
    IStyle? pendingCustomTheme;
    ThemeMode? pendingCustomThemeMode;
    readonly List<MainWindowHolder> pendingMainWindowHolders = new();
    ScheduledAction? performFullGCAction;
    volatile PersistentSettings? persistentState;
    readonly string persistentStateFilePath;
    int persistentStateLoadingCounter;
    Styles? platformThemeResourcesHost;
    string? platformThemeSuffix;
    long prepareStartingTimestamp;
    volatile ProcessInfo? processInfo;
    IDisposable? processInfoHfUpdateToken;
    [Obfuscation(Exclude = false)]
    IProductManager? productManager;
    readonly HashSet<TopLevel> readyTopLevels = new();
    ApplicationArgsBuilder? restartArgs;
    SelfTestingWindowImpl? selfTestingWindow;
    volatile SettingsImpl? settings;
    int settingsLoadingCounter;
    ShutdownSource shutdownSource = ShutdownSource.None;
    SplashWindowImpl? splashWindow;
    long splashWindowShownTimestamp;
    ScheduledAction? stopUserInteractionAction;
    ResourceDictionary? stringResource;
    CultureInfo? stringResourceCulture;
    Styles? styles;
    ThemeMode stylesThemeMode = ThemeMode.System;
    ThemeMode systemThemeMode = ThemeMode.Dark;
    IList<object>? textScaleFactorAwareResourceKeys;
    ResourceDictionary? textScaleFactorAwareResources;
    readonly Dictionary<string, IResourceDictionary> themeResources = new();
    readonly Dictionary<TopLevel, IDisposable> topLevelFontSizeBindingTokens = new();
    volatile TracingSession? tracingSession;
    readonly Lock tracingSyncLock = new();
    IUsageManager? usageManager;
    readonly Dictionary<Avalonia.Controls.Window, List<IDisposable>> windowObserverTokens = new();
    readonly ObservableList<Avalonia.Controls.Window> windows = new();


    // Static initializer.
    static AppSuiteApplication()
    {
        LogToConsole("Initialize AppSuiteApplication type");
        
        // check whether the process is running from source code build
        var dirSeparator = Path.DirectorySeparatorChar;
        var appContextBaseDirectory = AppContext.BaseDirectory;
        IsRunningFromSourceBuild = appContextBaseDirectory.Contains($"{dirSeparator}bin{dirSeparator}Debug{dirSeparator}") 
                                   || appContextBaseDirectory.Contains($"{dirSeparator}bin{dirSeparator}Release{dirSeparator}");
    }


    /// <summary>
    /// Initialize new <see cref="AppSuiteApplication"/> instance.
    /// </summary>
    protected AppSuiteApplication()
    {
        LogToConsole("Initialize AppSuiteApplication instance [start]");
        
        // get time for performance check
        this.creationTimestamp = Stopwatch.GetTimestamp();
        
        // check first launch
        // ReSharper disable VirtualMemberCallInConstructor
        this.persistentStateFilePath = Path.Combine(this.RootPrivateDirectoryPath, PersistentStateFileName);
        // ReSharper restore VirtualMemberCallInConstructor
#pragma warning disable CS0162 // Unreachable code detected
        this.IsFirstLaunch = !AppDataImportResult.HasValue 
                             && InitLaunchOptions?.ContainsKey(LaunchOptionKeys.DirectoryToImportAppData) != true
                             && Global.RunOrDefault(() => SimulateFirstLaunch || !System.IO.File.Exists(this.persistentStateFilePath), true);
#pragma warning restore CS0162 // Unreachable code detected

        // create logger
        LogManager.Configuration = new LoggingConfiguration().Also(it =>
        {
            if (this.IsFirstLaunch)
                ThreadPool.QueueUserWorkItem(s => this.SetupLogFileTarget((LoggingConfiguration)s!), it);
            else
                this.SetupLogFileTarget(it);
        });
        // ReSharper disable VirtualMemberCallInConstructor
        this.LoggerFactory = new LoggerFactory([ this.OnCreateLoggerProvider() ]);
        this.avaloniaLogger = this.LoggerFactory.CreateLogger("Avalonia");
        // ReSharper restore VirtualMemberCallInConstructor
        this.Logger.LogDebug("Created");

        // log error occurred while importing application data
        if (AppDataImportException is not null)
            this.Logger.LogError(AppDataImportException, "Error occurred when importing application data");
        
        // start tracing for launch
#if TRACING_FOR_LAUNCH
        var launchTracingFileName = $"Launch-{DateTime.Now:yyyyMMdd-HHmmss}";
        // ReSharper disable once VirtualMemberCallInConstructor
        this.launchTracingToken = this.StartTracing(Path.Combine(this.RootPrivateDirectoryPath, launchTracingFileName, launchTracingFileName));
#endif

        // setup logger for Avalonia
        Avalonia.Logging.Logger.Sink = new AvaloniaLogSink(this);

        // setup global exception handler
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var logger = this.Logger;
            var processInfo = this.processInfo;
            var osName = Platform.IsWindows
                ? "Windows"
                : Platform.IsMacOS
                    ? "macOS"
                    : Platform.IsLinux
                        ? $"Linux ({Platform.LinuxDistribution}, {Platform.LinuxDesktop})"
                        : "Unknown";
            logger.LogError("***** Unhandled application exception *****");
            logger.LogError("Name: {name}", this.Name);
            logger.LogError("Version: {name}", this.Assembly.GetName().Version);
            if (processInfo != null)
            {
                logger.LogError("Process Memory: {memory}", processInfo.PrivateMemoryUsage?.ToFileSizeString() ?? "N/A");
                logger.LogError("Managed Heap: {used}/{total}", processInfo.ManagedHeapUsage?.ToFileSizeString() ?? "N/A", processInfo.ManagedHeapUsage?.ToFileSizeString() ?? "N/A");
            }
            logger.LogError("Operation System: {osName} {version}", osName, Environment.OSVersion.Version);
            var exceptionObj = e.ExceptionObject;
            if (exceptionObj is Exception exception)
            {
                logger.LogError("Exception: ({ex}) {message}", exceptionObj.GetType().FullName, exception.Message);
                logger.LogError("{stackTrace}", exception.StackTrace);
                var innerException = exception.InnerException;
                while (innerException != null)
                {
                    logger.LogError("Inner Exception: ({ex}) {message}", innerException.GetType().FullName, innerException.Message);
                    logger.LogError("{stackTrace}", innerException.StackTrace);
                    innerException = innerException.InnerException;
                }
            }
            else
                logger.LogError("Exception object: {exceptionObj}", exceptionObj);
            logger.LogError("*******************************************");
        };

        // get file paths
        // ReSharper disable VirtualMemberCallInConstructor
        this.configurationFilePath = Path.Combine(this.RootPrivateDirectoryPath, "ConfigOverride.json");
        // ReSharper restore VirtualMemberCallInConstructor

        // check whether process is running as admin or not
        if (Platform.IsWindows)
            this.IsRunningAsAdministrator = IsRunningAsAdministratorOnWindows();
        if (this.IsRunningAsAdministrator)
            this.Logger.LogWarning("Application is running as administrator/superuser");

        // setup properties
        // ReSharper disable InvokeAsExtensionMethod
        this.ChineseVariant = _LaunchChineseVariant;
        this.MainWindows = ListExtensions.AsReadOnly(this.mainWindows);
        this.RecentlyActiveMainWindows = ListExtensions.AsReadOnly(this.activeMainWindowList);
        this.Windows = ListExtensions.AsReadOnly(this.windows);
        // ReSharper restore InvokeAsExtensionMethod

        // setup default culture
        CultureInfo.CurrentCulture = this.cultureInfo;
        CultureInfo.CurrentUICulture = this.cultureInfo;
        CultureInfo.DefaultThreadCurrentCulture = this.cultureInfo;
        CultureInfo.DefaultThreadCurrentUICulture = this.cultureInfo;
        
        LogToConsole("Initialize AppSuiteApplication instance [end]");
    }
    
    
    // Activate the application.
    void Activate()
    {
        // check and update state
        this.deactivateAction?.Cancel();
        if (this.IsActive)
            return;
        this.IsActive = true;
        this.OnPropertyChanged(nameof(IsActive));
        if (this.deactivateAction?.IsScheduled == true)
        {
            this.Logger.LogWarning("Activation has been interrupted");
            return;
        }
        
        // cancel deactivation action
        if (this.deactivationActionCancellationTokenSource is not null)
        {
            this.Logger.LogWarning("Cancel deactivation action");
            this.deactivationActionCancellationTokenSource.Cancel();
        }
        
        // perform activation action
        var cancellationTokenSource = new CancellationTokenSource();
        this.activationActionCancellationTokenSource = cancellationTokenSource;
        var activationTask = this.OnActivatedAsync(cancellationTokenSource.Token);
        activationTask.GetAwaiter().OnCompleted(() =>
        {
            if (cancellationTokenSource.IsCancellationRequested)
                this.Logger.LogWarning("Activation action has been cancelled");
            cancellationTokenSource.Dispose();
            if (this.activationActionCancellationTokenSource == cancellationTokenSource)
                this.activationActionCancellationTokenSource = null;
            if (activationTask.IsFaulted)
                throw activationTask.Exception?.InnerException ?? new Exception("Error occurred while performing activation action.");
        });
    }


    /// <inheritdoc/>
    public async Task ActivateProVersionAsync(Avalonia.Controls.Window? window)
	{
		this.VerifyAccess();
		if (this.IsActivatingProVersion)
			return;
        var productId = this.ProVersionProductId;
        if (productId == null)
            return;
		this.IsActivatingProVersion = true;
        this.OnPropertyChanged(nameof(IsActivatingProVersion));
		await this.ProductManager.ActivateProductAsync(productId, window);
		this.IsActivatingProVersion = false;
        this.OnPropertyChanged(nameof(IsActivatingProVersion));
	}


    /// <inheritdoc/>
    public IDisposable AddCustomResource(IResourceProvider resource)
    {
        this.VerifyAccess();
        this.Resources.MergedDictionaries.Add(resource);
        return new CustomResourceToken(this, resource);
    }


    /// <inheritdoc/>
    public IDisposable AddCustomStyle(IStyle style)
    {
        this.VerifyAccess();
        this.Styles.Add(style);
        return new CustomStyleToken(this, style);
    }


    // Add embedded font collections to given font manager. Vertical metrics of CJK fonts are normalized to keep their line metrics consistent with Inter (see FontVerticalMetricsNormalizer).
    internal static void AddEmbeddedFontCollections(FontManager fontManager)
    {
        var fontBaseUri = $"avares://{Assembly.GetExecutingAssembly().GetName().Name}/Fonts";
        fontManager.AddFontCollection(new EmbeddedFontCollection(new("fonts:Inter", UriKind.Absolute), new($"{fontBaseUri}/Inter", UriKind.Absolute)));
        fontManager.AddFontCollection(new MetricsNormalizedFontCollection(new("fonts:Noto", UriKind.Absolute), new($"{fontBaseUri}/Noto", UriKind.Absolute), MetricsNormalizedFontFileNames));
    }


    /// <inheritdoc/>
    public Version? AgreedPrivacyPolicyVersion { get; private set; }


    /// <inheritdoc/>
    public Version? AgreedUserAgreementVersion { get; private set; }


    /// <inheritdoc/>
    public void AgreePrivacyPolicy()
    {
        // check state
        this.VerifyAccess();
        if (this.IsPrivacyPolicyAgreed)
            return;
        if (this.IsShutdownStarted)
        {
            this.Logger.LogWarning("Cannot change Privacy Policy state when shutting down");
            return;
        }

        this.Logger.LogWarning("User agreed the Privacy Policy");

        // update state and save
        this.PrivacyPolicyVersion?.Let(version =>
        {
            this.PersistentState.SetValue(AgreedPrivacyPolicyVersionKey, version.ToString());
            _ = this.SavePersistentStateAsync();
            this.AgreedPrivacyPolicyVersion = version;
            this.OnPropertyChanged(nameof(AgreedPrivacyPolicyVersion));
        });
        this.IsPrivacyPolicyAgreed = true;
        this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreed));
        if (!this.IsPrivacyPolicyAgreedBefore)
        {
            this.IsPrivacyPolicyAgreedBefore = true;
            this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreedBefore));
        }
    }


    /// <inheritdoc/>
    public void AgreeUserAgreement()
    {
        // check state
        this.VerifyAccess();
        if (this.IsUserAgreementAgreed)
            return;
        if (this.IsShutdownStarted)
        {
            this.Logger.LogWarning("Cannot change User Agreement state when shutting down");
            return;
        }

        this.Logger.LogWarning("User agreed the User Agreement");

        // update state and save
        this.UserAgreementVersion?.Let(version =>
        {
            this.PersistentState.SetValue(AgreedUserAgreementVersionKey, version.ToString());
            _ = this.SavePersistentStateAsync();
            this.AgreedUserAgreementVersion = version;
            this.OnPropertyChanged(nameof(AgreedUserAgreementVersion));
        });
        this.IsUserAgreementAgreed = true;
        this.OnPropertyChanged(nameof(IsUserAgreementAgreed));
        if (!this.IsUserAgreementAgreedBefore)
        {
            this.IsUserAgreementAgreedBefore = true;
            this.OnPropertyChanged(nameof(IsUserAgreementAgreedBefore));
        }
    }


    /// <summary>
    /// Check whether multiple main windows are allowed or not.
    /// </summary>
    protected virtual bool AllowMultipleMainWindows => false;
    
    
    /// <summary>
    /// Check whether transparent Window(s) are allowed or not.
    /// </summary>
    public bool AllowTransparentWindows { get; private set; }


    /// <summary>
    /// Result of importing application data.
    /// </summary>
    internal bool? ApplicationDataImportResult => AppDataImportResult;


    /// <summary>
    /// Path of directory to import application data from.
    /// </summary>
    internal string? ApplicationDataImportDirectory => this.LaunchOptions.TryGetValue(LaunchOptionKeys.DirectoryToImportAppData, out string directory)
        ? directory
        : null;

    
    /// <inheritdoc/>
    public WindowIcon ApplicationIcon
    {
        get
        {
            this.appIcon ??= this.OpenApplicationIconStream().Use(it => new WindowIcon(it));
            return this.appIcon;
        }
    }


    /// <inheritdoc/>
    [ThreadSafe]
    public Version AvaloniaVersion { get; } = typeof(Avalonia.Application).Assembly.GetName().Version ?? throw new NotSupportedException("Unable to get version of Avalonia.");


    /// <summary>
    /// Build application.
    /// </summary>
    /// <param name="args">Arguments to launch application.</param>
    /// <param name="setupAction">Action to do further setup.</param>
    /// <param name="argsParser">Method to parse arguments to launch application.</param>
    /// <param name="installationMode">Define how the application should be installed on device.</param>
    /// <param name="packageType">Type of package which the application was installed from.</param>
    /// <typeparam name="TApp">Type of application.</typeparam>
    /// <returns><see cref="AppBuilder"/>.</returns>
    [Obsolete("Use BuildApplicationAndStart() instead.")]
    protected static AppBuilder BuildApplication<TApp>(string[] args, Action<AppBuilder>? setupAction = null, ArgumentsParser? argsParser = null, ApplicationInstallationMode installationMode = ApplicationInstallationMode.Default, ApplicationPackageType packageType = ApplicationPackageType.Unknown) where TApp: AppSuiteApplication, new()
    {
        LogToConsole("Build application [start]");
        
        // setup installation mode, package type and working directories
        AppInstallationMode = installationMode;
        AppPackageType = packageType;
        SetupWorkingDirectories();
        
        // parse arguments
        ArgsParser = argsParser;
        InitLaunchOptions = ParseArguments(args, argsParser);
        
        // apply screen scale factor
        if (Platform.IsLinux && InitLaunchOptions.TryGetValue(LaunchOptionKeys.ScreenScaleFactor, out double screenScaleFactor))
            ApplyScreenScaleFactorOnLinux(screenScaleFactor);

        // setup initial culture info
        CultureInfo cultureInfo = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentCulture = cultureInfo;
        CultureInfo.CurrentUICulture = cultureInfo;
        CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
        CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;
        
        // import settings files
        if (InitLaunchOptions.TryGetValue(LaunchOptionKeys.DirectoryToImportAppData, out string dirToImportAppData))
        {
            if (System.IO.Directory.Exists(dirToImportAppData))
            {
                // initial settings
                var srcFilePath = Platform.IsNotMacOS
                    ? Path.Combine(dirToImportAppData, InitSettingsFileName)
                    : Path.Combine(dirToImportAppData, "Contents", "MacOS", InitSettingsFileName);
                if (System.IO.File.Exists(srcFilePath))
                {
                    try
                    {
                        LogToConsole("Import initial settings");
#pragma warning disable CS0162 // Unreachable code detected
                        if (SimulateImportInitSettingsFailure)
                            throw new Exception("Simulate import failure.");
                        System.IO.File.Copy(srcFilePath, InitSettingsFilePath, overwrite: true);
#pragma warning restore CS0162 // Unreachable code detected
                    }
                    catch (Exception ex)
                    {
                        LogToConsole($"Failed to import initial settings. {ex.GetType().Name}: {ex.Message}");
                        AppDataImportResult = false;
                        AppDataImportException = ex;
                        if (!RestoreSettingsFileFromBackup(InitSettingsFilePath))
                            LogToConsole("Failed to restore initial settings.");
                    }
                }
                
                // settings
                srcFilePath = Platform.IsNotMacOS
                    ? Path.Combine(dirToImportAppData, SettingsFileName)
                    : Path.Combine(dirToImportAppData, "Contents", "MacOS", SettingsFileName);
                if (System.IO.File.Exists(srcFilePath))
                {
                    try
                    {
                        LogToConsole("Import settings");
#pragma warning disable CS0162 // Unreachable code detected
                        if (SimulateImportSettingsFailure)
                            throw new Exception("Simulate import failure.");
                        System.IO.File.Copy(srcFilePath, SettingsFilePath, overwrite: true);
#pragma warning restore CS0162 // Unreachable code detected
                    }
                    catch (Exception ex)
                    {
                        LogToConsole($"Failed to import settings. {ex.GetType().Name}: {ex.Message}");
                        AppDataImportResult = false;
                        AppDataImportException = ex;
                        if (!RestoreSettingsFileFromBackup(InitSettingsFilePath))
                            LogToConsole("Failed to restore initial settings.");
                        if (!RestoreSettingsFileFromBackup(SettingsFilePath))
                            LogToConsole("Failed to restore settings.");
                    }
                }
            }
            else
            {
                LogToConsole($"Directory '{dirToImportAppData}' not found to import app data");
                AppDataImportResult = false;
                AppDataImportException = new DirectoryNotFoundException($"Directory '{dirToImportAppData}' not found.");
            }
        }
        
        // load initial settings
        LogToConsole("Start loading initial settings");
        InitSettingsInstance = new InitSettingsImpl();
        try
        {
            if (System.IO.File.Exists(InitSettingsFilePath))
                InitSettingsInstance.Load(InitSettingsFilePath);
            LogToConsole("Complete loading initial settings");
        }
        catch (Exception ex)
        {
            LogToConsole($"Unable to load initial settings. {ex.GetType().Name}: {ex.Message}");
        }
        
        // load temp settings
        LogToConsole("Start loading temporary settings");
        var tempSettings = new TempSettingsImpl();
        try
        {
            if (System.IO.File.Exists(SettingsFilePath))
                tempSettings.Load(SettingsFilePath);
            LogToConsole("Complete loading temporary settings");
        }
        catch (Exception ex)
        {
            LogToConsole($"Unable to load temporary settings. {ex.GetType().Name}: {ex.Message}");
        }

        // build application
        return AppBuilder.Configure<TApp>().Also(it =>
        {
            // use default settings
            it.LogToTrace()
                .UsePlatformDetect();
            
            // check culture and variant of Chinese
            var launchCulture = tempSettings.GetValueOrDefault(SettingKeys.Culture);
            _LaunchCultureInfo = launchCulture.GetCultureInfo();
            _LaunchChineseVariant = launchCulture.GetChineseVariant();
            LogToConsole($"Culture: {_LaunchCultureInfo.Name}, Chinese variant: {_LaunchChineseVariant}");

            // load embedded fonts
            it.ConfigureFonts(AddEmbeddedFontCollections);

            // setup font manager with an Inter Latin-primary composite default; CJK runs fall through to the culture-preferred Noto Sans JP/SC/TC face. Line height across scripts is normalized at the TextBlock level (see TextBlock LineHeight style) since Inter and Noto Sans CJK faces don't share intrinsic line metrics. The same composite is also applied to all controls through the 'ContentControlThemeFontFamily' resource override (see OnFrameworkInitializationCompleted) because controls carrying the default font family don't route per-codepoint fallback through this composite.
            it.With(new FontManagerOptions
            {
                DefaultFamilyName = GetDefaultFontFamilyName(_LaunchCultureInfo)
            });
            
            // setup platform specific settings
            if (Platform.IsWindows)
                SetupWindowsAppBuilder(it, InitSettingsInstance);
            else if (Platform.IsMacOS)
                SetupMacOSAppBuilder(it);
            else if (Platform.IsLinux)
                SetupLinuxAppBuilder(it);
            
            // custom settings
            setupAction?.Invoke(it);
            
            LogToConsole("Build application [end]");
        });
    }


    /// <summary>
    /// Build application and start running.
    /// </summary>
    /// <param name="args">Arguments to launch application.</param>
    /// <param name="setupAction">Action to do further setup.</param>
    /// <param name="argsParser">Method to parse arguments to launch application.</param>
    /// <param name="installationMode">Define how the application should be installed on device.</param>
    /// <param name="packageType">Type of package which the application was installed from.</param>
    /// <typeparam name="TApp">Type of application.</typeparam>
    /// <returns>Exit code of application.</returns>
    protected static int BuildApplicationAndStart<TApp>(string[] args, Action<AppBuilder>? setupAction = null, ArgumentsParser? argsParser = null, ApplicationInstallationMode installationMode = ApplicationInstallationMode.Default, ApplicationPackageType packageType = ApplicationPackageType.Unknown) where TApp : AppSuiteApplication, new()
    {
#pragma warning disable CS0618
        var builder = BuildApplication<TApp>(args, setupAction, argsParser, installationMode, packageType);
#pragma warning restore CS0618
        var app = default(Avalonia.Application);
        var asApp = default(IAppSuiteApplication);
        var asAppImpl = default(AppSuiteApplication);
        var logger = default(Microsoft.Extensions.Logging.ILogger);
        var exitCode = 0;
        void SetupAppAndLogger()
        {
            if (app is not null)
                return;
            app = builder.Instance;
            asApp = app as IAppSuiteApplication;
            asAppImpl = app as AppSuiteApplication;
            logger = asApp?.LoggerFactory.CreateLogger(asApp.GetType().Name);
        }
        while (true)
        {
            SetupAppAndLogger();
            try
            {
                if (app?.ApplicationLifetime is ClassicDesktopStyleApplicationLifetime desktopLifetime)
                {
                    logger?.LogWarning("Restart application lifetime");
                    try
                    {
                        exitCode = desktopLifetime.Start(args);
                    }
                    catch (TargetInvocationException ex)
                    {
                        if (!ForceThrowingUnhandledException && ex.InnerException is { } innerEx)
                        {
                            logger?.LogError(ex, "Unhandled exception occurred in application lifetime");
                            LogToConsole($"Unhandled exception occurred in application lifetime: {innerEx.GetType().Name}, {innerEx.Message}");
                            LogToConsole(innerEx.StackTrace);
                            if (asAppImpl is null || !asAppImpl.HandleExceptionOccurredInApplicationLifetime(innerEx))
                            {
                                ForceThrowingUnhandledException = true;
                                throw;
                            }
                            logger?.LogWarning("Exception was handled");
                        }
                        else
                            throw;
                    }
                }
                else
                    exitCode = builder.StartWithClassicDesktopLifetime(args);
            }
            catch (Exception ex)
            {
                if (ForceThrowingUnhandledException)
                    throw;
                SetupAppAndLogger();
                logger?.LogError(ex, "Unhandled exception occurred in application lifetime");
                LogToConsole($"Unhandled exception occurred in application lifetime: {ex.GetType().Name}, {ex.Message}");
                LogToConsole(ex.StackTrace);
                if (asAppImpl is null || !asAppImpl.HandleExceptionOccurredInApplicationLifetime(ex))
                    throw;
                logger?.LogWarning("Exception was handled");
            }
            SetupAppAndLogger();
            if (asApp?.IsShutdownStarted == false)
                continue;
            logger?.LogWarning("Application lifetime was exited with code {code}", exitCode);
            return exitCode;
        }
    }


    /// <inheritdoc/>
    // ReSharper disable UnassignedGetOnlyAutoProperty
    public virtual DocumentSource? ChangeList { get; }
    // ReSharper restore UnassignedGetOnlyAutoProperty


    /// <inheritdoc/>
    public virtual bool CheckApplicationCultureSupport(ApplicationCulture culture) => true;


    // Check whether restarting all root windows is needed or not.
    void CheckRestartingRootWindowsNeeded()
    {
        if (this.IsShutdownStarted)
            return;
        var isRestartingNeeded = Global.Run(() =>
        {
            if (!this.HasRootWindows())
                return false;
            return this.IsRestartingRootWindowsNeededForThemeChange && this.SelectCurrentThemeMode() != this.stylesThemeMode;
        });
        if (this.IsRestartingRootWindowsNeeded != isRestartingNeeded)
        {
            // ReSharper disable once ConvertIfStatementToConditionalTernaryExpression
            if (isRestartingNeeded)
                this.Logger.LogWarning("Need to restart root windows");
            else
                this.Logger.LogWarning("No need to restart root windows");
            this.IsRestartingRootWindowsNeeded = isRestartingNeeded;
            this.OnPropertyChanged(nameof(IsRestartingRootWindowsNeeded));
        }
    }


    /// <inheritdoc/>
	public Task<bool> CheckForApplicationUpdateAsync(Avalonia.Controls.Window? owner, bool forceShowingDialog)
    {
        this.VerifyAccess();
        if (!forceShowingDialog)
        {
            var updateInfo = this.UpdateInfo;
            if (updateInfo == null || updateInfo.Version <= ApplicationUpdateDialog.LatestShownVersion)
                return Task.FromResult(false);
        }
        if (!this.IsApplicationUpdateSupported)
        {
            this.LogApplicationUpdateNotSupported();
            return Task.FromResult(false);
        }
        this.Logger.LogDebug("Show application update dialog");
        return this.ShowAppUpdateDialogAsync(owner, forceShowingDialog);
    }


    /// <summary>
    /// Check application update information asynchronously.
    /// </summary>
    /// <returns>Task to wait for checking.</returns>
    public async Task<ApplicationUpdateInfo?> CheckForApplicationUpdateAsync()
    {
        // check state
        this.VerifyAccess();
        if (this.IsShutdownStarted)
            return null;

        // check whether application update is supported or not
        if (!this.IsApplicationUpdateSupported)
        {
            this.LogApplicationUpdateNotSupported();
            return null;
        }

        // get package manifest URIs
        var manifestUris = this.PackageManifestUris.ToArray();

        // schedule next checking
        this.checkUpdateInfoAction?.Reschedule(Math.Max(10 * 60 * 1000 /* 10 mins */, this.Configuration.GetValueOrDefault(ConfigurationKeys.AppUpdateInfoCheckingInterval)));

        // check update by package manifest
        var checkingStartTimestamp = Stopwatch.GetTimestamp();
        var checkingTasks = new Task[manifestUris.Length];
        var packageResolvers = new IPackageResolver[manifestUris.Length];
        var selectedAppUpdateInfo = default(ApplicationUpdateInfo);
        for (var i = manifestUris.Length - 1; i >= 0 ; --i)
        {
            var manifestUri = manifestUris[i];
            var packageResolver = new JsonPackageResolver(this, null) { Source = new WebRequestStreamProvider(manifestUri) };
            this.Logger.LogInformation("Start checking update from {uri}", manifestUri);
            packageResolvers[i] = packageResolver;
            checkingTasks[i] = packageResolver.StartAndWaitAsync();
        }
        for (var i = manifestUris.Length - 1; i >= 0 ; --i)
        {
            // wait for completion
            var manifestUri = manifestUris[i];
            var packageResolver = packageResolvers[i];
            try
            {
                await checkingTasks[i];
                this.Logger.LogInformation("Complete checking update from {uri}", manifestUri);
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Failed to check update from {uri}", manifestUri);
                continue;
            }

            // check version
            var packageVersion = packageResolver.PackageVersion;
            if (packageVersion is null)
            {
                this.Logger.LogError("No application version gotten from {uri}", manifestUri);
                continue;
            }
            if (selectedAppUpdateInfo == null || selectedAppUpdateInfo.Version < packageVersion)
                selectedAppUpdateInfo = new ApplicationUpdateInfo(packageVersion, packageResolver.PackageInformationalVersion, manifestUri, packageResolver.PageUri, packageResolver.PackageUri);
        }

        // release resources
        for (var i = manifestUris.Length - 1; i >= 0 ; --i)
            packageResolvers[i].Dispose();

        // delay to make UX better
        var delay = (1000 - (long)Stopwatch.GetElapsedTime(checkingStartTimestamp).TotalMilliseconds);
        if (delay > 0)
            await Task.Delay((int)delay);

        // check version
        if (selectedAppUpdateInfo == null)
            return null;
        if (!this.Configuration.GetValueOrDefault(ConfigurationKeys.ForceAcceptingAppUpdateInfo) && selectedAppUpdateInfo.Version <= this.Assembly.GetName().Version)
        {
            this.Logger.LogInformation("This is the latest application");
            if (this.UpdateInfo is not null)
            {
                this.UpdateInfo = null;
                this.OnPropertyChanged(nameof(UpdateInfo));
            }
            return null;
        }

        // complete
        this.Logger.LogDebug("New application version found: {packageVersion}", selectedAppUpdateInfo.Version);
        if (selectedAppUpdateInfo != this.UpdateInfo)
        {
            this.UpdateInfo = selectedAppUpdateInfo;
            this.OnPropertyChanged(nameof(UpdateInfo));
        }
        return this.UpdateInfo;
    }


    /// <inheritdoc/>
    public ChineseVariant ChineseVariant { get; private set; }


    /// <inheritdoc/>
    [ThreadSafe]
    public ISettings Configuration => this.configuration ?? throw new InvalidOperationException("Application is not initialized yet.");


    /// <summary>
    /// Get beginning year of copyright.
    /// </summary>
    internal protected virtual int CopyrightBeginningYear => 2021;


    /// <summary>
    /// Get ending year of copyright.
    /// </summary>
    internal protected virtual int CopyrightEndingYear => BuildInfo.CopyrightEndingYear;


    // Create darker and lighter variants of accent color.
    static (Color Dark1, Color Dark2, Color Dark3, Color Light1, Color Light2, Color Light3) CreateAccentColorVariants(Color color)
    {
        const double gammaLight1 = 0.8;
        const double gammaLight2 = 0.65;
        const double gammaLight3 = 0.5;
        return (
            color.GammaTransform(1 / gammaLight1),
            color.GammaTransform(1 / gammaLight2),
            color.GammaTransform(1 / gammaLight3),
            color.GammaTransform(gammaLight1),
            color.GammaTransform(gammaLight2),
            color.GammaTransform(gammaLight3)
        );
    }


    /// <inheritdoc/>
    public virtual ApplicationArgsBuilder CreateApplicationArgsBuilder() => new()
    {
        IsCleanMode = this.IsCleanMode,
        IsDebugMode = this.IsDebugMode,
        IsTestingMode = this.IsTestingMode
    };


    /// <inheritdoc/>
    public virtual ViewModels.ApplicationInfo CreateApplicationInfoViewModel() => new();


    /// <inheritdoc/>
    public abstract ViewModels.ApplicationOptions CreateApplicationOptionsViewModel();


    /// <inheritdoc/>
    public virtual ViewModels.ApplicationUpdater CreateApplicationUpdaterViewModel() => new();


    // Create server stream for multi-instances.
    bool CreateMultiInstancesServerStream(bool canRetry, bool printErrorStackTrace)
    {
        if (this.multiInstancesServerStream is not null)
            return true;
        if (this.IsShutdownStarted)
        {
            this.Logger.LogWarning("No need to create multi-instances server stream when shutting down");
            return false;
        }
        var retryCount = 20;
        while (true)
        {
            try
            {
                this.multiInstancesServerStream = new NamedPipeServerStream(this.multiInstancesServerStreamName, PipeDirection.In, 1);
                this.Logger.LogWarning("Multi-instances server stream created");
                return true;
            }
            catch (Exception ex)
            {
                --retryCount;
                if (retryCount > 0 && canRetry)
                {
                    if (printErrorStackTrace)
                        this.Logger.LogError(ex, "Unable to create multi-instances server stream, retry later");
                    else
                        this.Logger.LogWarning("Unable to create multi-instances server stream, retry later");
                    Thread.Sleep(500);
                }
                else
                {
                    if (printErrorStackTrace)
                        this.Logger.LogError(ex, "Unable to create multi-instances server stream");
                    else
                        this.Logger.LogWarning("Unable to create multi-instances server stream");
                    return false;
                }
            }
        }
    }


    /// <summary>
    /// Get current culture info of application.
    /// </summary>
    [ThreadSafe]
    public override CultureInfo CultureInfo => cultureInfo;


    /// <summary>
    /// Get or set custom screen scale factor for Linux.
    /// </summary>
    public double CustomScreenScaleFactor 
    {
        get => CachedCustomScreenScaleFactor;
        set
        {
            if (Platform.IsNotLinux)
                return;
            if (!double.IsFinite(value))
                throw new ArgumentException("Scale should be finite number.");
            CachedCustomScreenScaleFactor = Math.Max(1, value);
            this.OnPropertyChanged(nameof(CustomScreenScaleFactor));
        }
    }
    
    
    // Deactivate the application.
    void Deactivate()
    {
        // check and update state
        if (!this.IsActive)
            return;
        this.deactivateAction?.Cancel();
        this.IsActive = false;
        this.OnPropertyChanged(nameof(IsActive));
        if (this.IsActive)
        {
            this.Logger.LogWarning("Deactivation has been interrupted");
            return;
        }
        
        // cancel activation action
        if (this.activationActionCancellationTokenSource is not null)
        {
            this.Logger.LogWarning("Cancel activation action");
            this.activationActionCancellationTokenSource.Cancel();
        }
        
        // perform activation action
        var cancellationTokenSource = new CancellationTokenSource();
        this.deactivationActionCancellationTokenSource = cancellationTokenSource;
        var deactivationTask = this.OnDeactivatedAsync(cancellationTokenSource.Token);
        deactivationTask.GetAwaiter().OnCompleted(() =>
        {
            if (cancellationTokenSource.IsCancellationRequested)
                this.Logger.LogWarning("Deactivation action has been cancelled");
            cancellationTokenSource.Dispose();
            if (this.deactivationActionCancellationTokenSource == cancellationTokenSource)
                this.deactivationActionCancellationTokenSource = null;
            if (deactivationTask.IsFaulted)
                throw deactivationTask.Exception?.InnerException ?? new Exception("Error occurred while performing deactivation action.");
        });
    }


    /// <inheritdoc/>
    public Task DeactivateProVersionAndRemoveDeviceAsync(Avalonia.Controls.Window? window)
    {
        var id = this.ProVersionProductId;
        if (string.IsNullOrEmpty(id))
            return Task.CompletedTask;
        return this.ProductManager.DeactivateAndRemoveDeviceAsync(id, window);
    }


    /// <summary>
    /// Default port at localhost to receive log output.
    /// </summary>
    [ThreadSafe]
    public virtual int DefaultLogOutputTargetPort => 0;


    // Define extra styles by code.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields, typeof(PopupRoot))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.NonPublicProperties, typeof(TopLevel))]
    [RequiresUnreferencedCode("Get internal state from Avalonia.")]
    void DefineExtraStyles()
    {
        // check state
        if (this.extraStyles.IsNotEmpty())
            return;

        // get resources
        var duration = this.FindResourceOrDefault<TimeSpan>("TimeSpan/Animation");
        var easing = this.FindResourceOrDefault<Easing>("Easing/Animation", new LinearEasing());

        // define styles
#if APPLY_CONTROL_BRUSH_ANIMATIONS
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Button))
            .Template().Name("PART_ContentPresenter"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ButtonSpinner))
            .Template().Name("PART_IncreaseButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ButtonSpinner))
            .Template().Name("PART_DecreaseButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(CheckBox))
            .Template().Name("NormalRectangle"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ComboBox))
            .Template().Name("Background"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.DatePicker))
            .Template().Name("FlyoutButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Expander))
            .Template().Name("ExpanderHeader").Template().Name("ToggleButtonBackground"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.ListBox)), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(RepeatButton))
            .Template().Name("PART_ContentPresenter"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ScrollBar))
            .Template().OfType(typeof(RepeatButton)).Class("line").Template().Name("Root"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ScrollBar))
            .Template().OfType(typeof(Thumb)).Class("thumb"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Slider))
            .Template().Name("SliderContainer"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Slider))
            .Template().Name("PART_IncreaseButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Slider))
            .Template().Name("PART_DecreaseButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(TextBox))
            .Template().Name("PART_BorderElement"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Thumb)), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.TimePicker))
            .Template().Name("FlyoutButton"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ToggleButton))
            .Template().Name("PART_ContentPresenter"), duration));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(ToggleSwitch))
            .Template().Name("OuterBorder"), duration));
#endif
#if APPLY_ITEM_BRUSH_ANIMATIONS
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.ComboBoxItem))
           .Template().Name("PART_ContentPresenter"), durationFast));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.ListBoxItem))
            .Template().Name("PART_ContentPresenter"), durationFast));
        this.extraStyles.Add(this.DefineBrushTransitionsStyle(s => s.OfType(typeof(Avalonia.Controls.MenuItem))
            .Template().Name("PART_LayoutRoot"), durationFast));
#endif
        this.extraStyles.Add(new Style(s => s.OfType(typeof(Avalonia.Controls.Window))
            .Template().Name("PART_Background")).Also(style =>
        {
            style.Setters.Add(new Setter(Animatable.TransitionsProperty, new Transitions().Also(transitions =>
            {
                transitions.Add(new BrushTransition
                {
                    Duration = duration,
                    Easing = easing,
                    Property = TemplatedControl.BackgroundProperty,
                });
            })));
        }));
        
        // reset pointer over state of window when showing modal dialog
        CarinaStudio.Controls.Window.HasDialogsProperty.Changed.Subscribe(e =>
        {
            if (e.NewValue.Value && e.Sender is TopLevel topLevel)
                topLevel.ClearPointerOver();
        }, skipOnNextDuringSubscription: true);

        // disable pointer wheel on ComboBox/NumericUpDown
        InputElement.PointerWheelChangedEvent.AddClassHandler(typeof(ComboBox), (s, e) =>
        {
            var comboBox = (ComboBox)s.AsNonNull();
            if (!comboBox.IsDropDownOpen)
            {
                (comboBox.Parent as Interactive)?.Let(parent =>
                    parent.RaiseEvent(e));
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        InputElement.PointerWheelChangedEvent.AddClassHandler(typeof(NumericUpDown), (s, e) =>
        {
            (((NumericUpDown)s.AsNonNull()).Parent as Interactive)?.Let(parent =>
                parent.RaiseEvent(e));
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    
        // [Workaround] Focus on SelectableTextBlock before opening its context menu
        InputElement.PointerPressedEvent.AddClassHandler(typeof(Avalonia.Controls.SelectableTextBlock), (s, e) =>
        {
            var control = s as Control;
            var pointer = ((PointerPressedEventArgs)e).GetCurrentPoint(control);
            if (pointer.Properties.IsRightButtonPressed && (control?.ContextFlyout is not null || control?.ContextMenu is not null))
                control.Focus();
        }, RoutingStrategies.Tunnel);

        // 1. [Workaround] Prevent tooltip stays open after changing focus to another window
        // 2. Attach WndProc to host window of ToolTip.
        if (Platform.IsWindows)
        {
            var popupField = typeof(ToolTip).GetField("_popup", BindingFlags.Instance | BindingFlags.NonPublic).AsNonNull();
            var popupOpenStateField = typeof(Popup).GetField("_openState", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).AsNonNull();
            var popupOpenStatePopupHostProperty = typeof(Popup).GetNestedType("PopupOpenState", BindingFlags.NonPublic | BindingFlags.Public)!.GetProperty("PopupHost", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).AsNonNull();
            var toolTopProperty = (AttachedProperty<ToolTip?>)typeof(ToolTip).GetField("ToolTipProperty", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!.GetValue(null).AsNonNull();
            ToolTip.IsOpenProperty.Changed.Subscribe(e =>
            {
                if (e.NewValue.Value && e.Sender.GetValue(toolTopProperty) is { } toolTip)
                {
                    var topLevel = popupField.GetValue(toolTip) is Popup popup
                                   && popupOpenStateField.GetValue(popup) is { } popupOpenState
                        ? popupOpenStatePopupHostProperty.GetValue(popupOpenState) as TopLevel
                        : null;
                    if (topLevel is not null)
                        AttachWndProc(topLevel);
                }
            });
        } 
        else if (Platform.IsMacOS)
        {
            ToolTip.IsOpenProperty.Changed.Subscribe(e =>
            {
                if (e.NewValue.Value && e.Sender is Control control && TopLevel.GetTopLevel(control) is Avalonia.Controls.Window window && !window.IsActive)
                    ToolTip.SetIsOpen(control, false);
            });
        }

        // close popup when clicking on its shadows
        var topLevelInputManagerField = typeof(TopLevel).GetField("_inputManager", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new NotSupportedException();
        if (topLevelInputManagerField.FieldType != typeof(IInputManager))
            throw new NotSupportedException();
        var topLevelInputRootProperty = typeof(TopLevel).GetProperty("InputRoot", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new NotSupportedException();
        if (topLevelInputRootProperty.PropertyType != typeof(IInputRoot))
            throw new NotSupportedException();
        var processRawInputEventProperty = typeof(IInputManager).GetProperty("Process", BindingFlags.Instance | BindingFlags.Public) ?? throw new NotSupportedException();
        if (processRawInputEventProperty.PropertyType != typeof(IObservable<RawInputEventArgs>))
            throw new NotSupportedException();
        var inputRootProperty = typeof(RawInputEventArgs).GetProperty("Root", BindingFlags.Instance | BindingFlags.Public) ?? throw new NotSupportedException();
        if (inputRootProperty.PropertyType != typeof(IInputRoot))
            throw new NotSupportedException();
        var rawPointerEventTypeProperty = typeof(RawPointerEventArgs).GetProperty("Type", BindingFlags.Instance | BindingFlags.Public) ?? throw new NotSupportedException();
        if (rawPointerEventTypeProperty.PropertyType != typeof(RawPointerEventType))
            throw new NotSupportedException();
        var rawPointerPositionProperty = typeof(RawPointerEventArgs).GetProperty("Position", BindingFlags.Instance | BindingFlags.Public) ?? throw new NotSupportedException();
        if (rawPointerPositionProperty.PropertyType != typeof(Point))
            throw new NotSupportedException();
        void OnProcessPopupRootRawPointerEvent(TopLevel hostWindow, Popup popup, RawInputEventArgs e)
        {
            if (e is not RawPointerEventArgs pointerEventArgs)
                return;
            var inputRoot = inputRootProperty.GetValue(e);
            if (!ReferenceEquals(inputRoot, topLevelInputRootProperty.GetValue(hostWindow)))
                return;
            switch ((RawPointerEventType)rawPointerEventTypeProperty.GetValue(pointerEventArgs)!)
            {
                case RawPointerEventType.LeftButtonDown:
                case RawPointerEventType.RightButtonDown:
                {
                    // get size of shadow
                    if (popup.Child is not { } child || child is not (ContextMenu or Border))
                        return;
                    var shadowMargin = child.Margin;
                    if (shadowMargin == default)
                        return;

                    // close if pointer pressed on shadow
                    var position = (Point)rawPointerPositionProperty.GetValue(pointerEventArgs)!;
                    var hostWindowSize = hostWindow.Bounds.Size;
                    if (position.X < shadowMargin.Left
                        || position.X >= hostWindowSize.Width - shadowMargin.Right
                        || position.Y < shadowMargin.Top
                        || position.Y >= hostWindowSize.Height - shadowMargin.Bottom)
                    {
                        popup.Close();
                    }
                    break;
                }
            }
        }

        // 1. Animate popup.
        // 2. Attach WndProc to host window of Popup.
        var popupHostProperty = typeof(Popup).GetProperty("Host", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) ?? throw new NotSupportedException();
        var processPopupRawInputHandlerTokens = new Dictionary<Popup, IDisposable>();
        Popup.IsOpenProperty.Changed.Subscribe(e =>
        {
            // check event source
            if (e.Sender is not Popup popup)
                return;

            // attach WndProc
            if (Platform.IsWindows && popupHostProperty.GetValue(popup) is TopLevel popupTopLevel && e.NewValue.Value)
                this.AttachWndProc(popupTopLevel);

            // find root border
            Border rootBorder;
            if (popup.Child is ContextMenu contextMenu)
            {
                using var childrenEnumerator = contextMenu.GetVisualChildren().GetEnumerator();
                if (!childrenEnumerator.MoveNext() || childrenEnumerator.Current is not Border border)
                    return;
                rootBorder = border;
            }
            else if (popup.Child is Border border)
                rootBorder = border;
            else
                return;

            // handle closing popup
            if (!e.NewValue.Value)
            {
                if (processPopupRawInputHandlerTokens.Remove(popup, out var handlerToken))
                    handlerToken.Dispose();
                var transitions = rootBorder.Transitions;
                rootBorder.Transitions = null;
                rootBorder.Opacity = this.FindResourceOrDefault("Double/Popup.InitialOpacity", 0.0);
                rootBorder.Transitions = transitions;
                (rootBorder.RenderTransform as ScaleTransform)?.Let(it =>
                {
                    var transitions = it.Transitions;
                    var scaling = this.FindResourceOrDefault("Double/Popup.InitialScaling", 0.9);
                    it.Transitions = null;
                    it.ScaleX = scaling;
                    it.ScaleY = scaling;
                    it.Transitions = transitions;
                });
                return;
            }

            // handle opening popup
            if (popupHostProperty.GetValue(popup) is PopupRoot hostWindow)
            {
                // setup background if transparent windows are not allowed
                if (!this.AllowTransparentWindows)
                    hostWindow.Bind(TemplatedControl.BackgroundProperty, rootBorder.GetObservable(Border.BackgroundProperty));
                
                // animate
                rootBorder.Opacity = 1;
                (rootBorder.RenderTransform as ScaleTransform)?.Let(it =>
                {
                    it.ScaleX = 1;
                    it.ScaleY = 1;
                });

                // intercept pointer pressed event
                if (topLevelInputManagerField.GetValue(hostWindow) is IInputManager inputManager
                    && processRawInputEventProperty.GetValue(inputManager) is IObservable<RawInputEventArgs> process)
                {
                    processPopupRawInputHandlerTokens[popup] = process.Subscribe(e => OnProcessPopupRootRawPointerEvent(hostWindow, popup, e));
                }
            }
        });

        // add to top styles
        this.Styles.Add(this.extraStyles);
    }


    // Define style for brush transitions of control.
#if APPLY_CONTROL_BRUSH_ANIMATIONS
    Style DefineBrushTransitionsStyle(Func<Selector?, Selector> selector, TimeSpan duration)
    {
        var easing = this.TryFindResource<Easing>("Easing/Animation", out var easingRes) ? easingRes : new LinearEasing();
        return new Style(selector).Also(style =>
        {
            style.Setters.Add(new Setter(Animatable.TransitionsProperty, new Transitions().Also(transitions =>
            {
                transitions.Add(new BrushTransition()
                {
                    Duration = duration,
                    Easing = easing,
                    Property = TemplatedControl.BackgroundProperty,
                });
                transitions.Add(new BrushTransition()
                {
                    Duration = duration,
                    Easing = easing,
                    Property = TemplatedControl.BorderBrushProperty,
                });
            })));
        });
    }
#endif


    // Root directory path of dotMemory.
    [ThreadSafe]
    string DotMemoryRootDirectoryPath => Path.Combine(this.RootPrivateDirectoryPath, "dotMemory");
    
    
    // Root directory path of dotTrace.
    [ThreadSafe]
    string DotTraceRootDirectoryPath => Path.Combine(this.RootPrivateDirectoryPath, "dotTrace");


    /// <inheritdoc/>
    public double EffectiveCustomScreenScaleFactor { get; } = CachedCustomScreenScaleFactor;


    /// <summary>
    /// Get theme mode which is currently applied to application.
    /// </summary>
    public ThemeMode EffectiveThemeMode { get; private set; } = ThemeMode.Dark;


    // Enter background mode.
    bool EnterBackgroundMode()
    {
        // check state
        if (!this.IsBackgroundModeSupported
            || this.isShutdownStarted 
            || this.isRestartRequested 
            || this.windows.IsNotEmpty())
        {
            return false;
        }
        if (this.IsBackgroundMode)
            return true;
        
        this.Logger.LogDebug("Enter background mode");
        
        // enter background mode
        this.IsBackgroundMode = true;
        this.OnPropertyChanged(nameof(IsBackgroundMode));
        if (this.IsBackgroundMode)
            this.OnBackgroundModeEntered();
        return this.IsBackgroundMode;
    }


    /// <inheritdoc/>
    public event EventHandler<IAppSuiteApplication.ExceptionEventArgs>? ExceptionOccurredInApplicationLifetime;


    // Exit background mode.
    void ExitBackgroundMode()
    {
        // check state
        if (!this.IsBackgroundModeSupported
            || !this.IsBackgroundMode)
        {
            return;
        }

        this.Logger.LogDebug("Exit background mode");

        // exit background mode
        this.IsBackgroundMode = false;
        this.OnPropertyChanged(nameof(IsBackgroundMode));
        if (!this.IsBackgroundMode)
            this.OnBackgroundModeExited();
    }


    /// <inheritdoc/>
    public virtual IEnumerable<ExternalDependency> ExternalDependencies { get; } = [];


    /// <inheritdoc/>
    public abstract int ExternalDependenciesVersion { get; }


    /// <summary>
    /// Get fall-back theme mode if <see cref="IsSystemThemeModeSupported"/> is false.
    /// </summary>
    protected virtual ThemeMode FallbackThemeMode { get; } = Platform.IsMacOS ? ThemeMode.Light : ThemeMode.Dark;
    
    
    // Flush collected usage data.
    async Task FlushUsageDataAsync()
    {
        if (this.usageManager is null || !this.usageManager.IsEnabled)
            return;
        this.flushUsageDataAction?.Cancel();
        if (this.isShutdownStarted)
        {
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.CancelAfter(FlushingUsageDataWhenShuttingDownTimeout);
            cancellationTokenSource.Token.Register(_ => this.Logger.LogError("Timeout waiting for flushing collected usage data"), null);
            try
            {
                await this.usageManager.FlushAsync(cancellationTokenSource.Token);
            }
            catch
            {
                // ignored
            }
        }
        else
        {
            await this.usageManager.FlushAsync();
            if (!this.isShutdownStarted)
                this.flushUsageDataAction?.Schedule(FlushingUsageDataInterval);
        }
    }


    // Get name of default font family according to given culture.
    internal static string GetDefaultFontFamilyName(CultureInfo preferredCultureInfo)
    {
        // define culture names
        const string JADefaultCultureName = "ja-JP";
        const string ZHDefaultCultureName = "zh-CN";

        // define font families
        const string JAFontFamilyNames = "fonts:Noto#Noto Sans JP";
        const string ZHFontFamilyNames = "fonts:Noto#Noto Sans SC, fonts:Noto#Noto Sans TC";
        const string ZHFontFamilyNamesTC = "fonts:Noto#Noto Sans TC, fonts:Noto#Noto Sans SC";

        // build list of culture infos
        var cultureInfoList = new List<CultureInfo> { preferredCultureInfo };
        var hasJaCultureInfo = preferredCultureInfo.IsJapanese;
        var hasZhCultureInfo = preferredCultureInfo.IsChinese;
        ApplicationCulture.System.GetCultureInfo().Let(sysCultureInfo =>
        {
            if (sysCultureInfo.IsJapanese)
            {
                if (!hasJaCultureInfo)
                {
                    hasJaCultureInfo = true;
                    cultureInfoList.Add(sysCultureInfo);
                }
            }
            else if (sysCultureInfo.IsChinese)
            {
                if (!hasZhCultureInfo)
                {
                    hasZhCultureInfo = true;
                    cultureInfoList.Add(sysCultureInfo);
                }
            }
            else if (!cultureInfoList.Contains(sysCultureInfo))
                cultureInfoList.Add(sysCultureInfo);
        });
        if (!hasJaCultureInfo)
            cultureInfoList.Add(CultureInfo.GetCultureInfo(JADefaultCultureName));
        if (!hasZhCultureInfo)
            cultureInfoList.Add(CultureInfo.GetCultureInfo(ZHDefaultCultureName));

        // build font list
        var fontFamilyNameBuffer = new StringBuilder("fonts:Inter#Inter");
        foreach (var cultureInfo in cultureInfoList)
        {
            if (cultureInfo.IsJapanese)
                fontFamilyNameBuffer.Append(", ").Append(JAFontFamilyNames);
            else if (cultureInfo.IsChinese)
            {
                fontFamilyNameBuffer.Append(", ").Append(cultureInfo.ChineseVariant switch
                {
                    ChineseVariant.Taiwan => ZHFontFamilyNamesTC,
                    _ => ZHFontFamilyNames
                });
            }
        }

        // complete
        return fontFamilyNameBuffer.ToString();
    }


    /// <inheritdoc/>
    public override IObservable<string?> GetObservableString(string key) =>
        new CachedResource<string?>(this, $"String/{key}");


    /// <summary>
    /// Get string from resources.
    /// </summary>
    /// <param name="key">Key of string.</param>
    /// <param name="defaultValue">Default value.</param>
    /// <returns>String from resources.</returns>
    public override string? GetString(string key, string? defaultValue = null) =>
        this.FindResourceOrDefault($"String/{key}", defaultValue);


    // Get theme mode of system.
    internal Task<ThemeMode> GetSystemThemeModeAsync()
    {
        if (Platform.IsWindows)
            return Task.FromResult(this.GetWindowsThemeMode());
        if (Platform.IsMacOS)
            return this.GetMacOSThemeModeAsync();
        if (Platform.IsLinux)
            return this.GetLinuxThemeModeAsync();
        return Task.FromResult(this.FallbackThemeMode);
    }


    // Try handling exception occurred in application lifetime.
    bool HandleExceptionOccurredInApplicationLifetime(Exception ex)
    {
        var handled = this.OnExceptionOccurredInApplicationLifetime(ex);
        var e = new IAppSuiteApplication.ExceptionEventArgs(ex) { Handled = handled };
        this.ExceptionOccurredInApplicationLifetime?.Invoke(this, e);
        handled |= e.Handled;
        try
        {
            var properties = new Dictionary<string, string>
            {
                ["Handled"] = handled.ToString()
            };
            this.usageManager?.TrackException(ex, UsageSeverityLevel.Critical, properties);
        }
        catch
        {
            // ignored
        }
        return handled;
    }


    /// <summary>
    /// Get information of hardware.
    /// </summary>
    [ThreadSafe]
    public HardwareInfo HardwareInfo => this.hardwareInfo ?? throw new InvalidOperationException("Application is not initialized yet.");


    // Check whether at least one root window is opened or not.
    bool HasRootWindows()
    {
        foreach (var window in this.windows)
        {
            if (window.Parent is null)
                return true;
        }
        return false;
    }


    // Check whether given style or its children contain setters or animations or not.
    static bool HasSettersOrAnimations(IStyle? style)
    {
        // check style
        if (style is null)
            return false;
        if (style is StyleBase styleBase && (styleBase.Setters.Count > 0 || styleBase.Animations.Count > 0))
            return true;
        if (style is StyleInclude styleInclude)
            return HasSettersOrAnimations(styleInclude.Loaded);

        // check children
        foreach (var child in style.Children)
        {
            if (HasSettersOrAnimations(child))
                return true;
        }
        return false;
    }


    //  import application data from specific directory asynchronously.
    async Task ImportApplicationDataAsync(string directory)
    {
        try
        {
            this.Logger.LogWarning("Start importing application data from '{dir}'", directory);
            await this.OnImportApplicationDataAsync(directory);
            AppDataImportResult = true;
            this.Logger.LogWarning("Complete importing application data");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Error occurred while importing application data");
            AppDataImportResult = false;
            AppDataImportException = ex;
        }
    }


    /// <summary>
    /// Initial settings.
    /// </summary>
    [ThreadSafe]
    internal ISettings InitSettings => InitSettingsInstance ?? throw new InvalidOperationException();


    /// <inheritdoc/>
    [ThreadSafe]
    public ApplicationInstallationMode InstallationMode => AppInstallationMode;


    /// <summary>
    /// Check whether Pro-version is being activated or not.
    /// </summary>
    public bool IsActivatingProVersion { get; private set; }
    
    
    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsActive { get; private set; }


    /// <inheritdoc/>
    public virtual bool IsApplicationUpdateSupported =>
        (this.InstallationMode != ApplicationInstallationMode.PackageManager || this.PackageType != ApplicationPackageType.Unknown)
        // ReSharper disable once GenericEnumeratorNotDisposed
        && this.PackageManifestUris.GetEnumerator().Use(it => it.MoveNext());


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsApplyingSystemTextScaleFactorSupported => Platform.IsWindows || Platform.IsMacOS;


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsBackgroundMode { get; private set; }


    /// <summary>
    /// Check whether application can run in background mode or not.
    /// </summary>
#pragma warning disable CA1822
    [ThreadSafe]
    protected bool IsBackgroundModeSupported => Platform.IsMacOS;
#pragma warning restore CA1822


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsCleanMode { get; private set; }


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsCriticalShutdownStarted => this.isCriticalShutdownStarted;


    /// <summary>
    /// Check whether application is running in debug mode or not.
    /// </summary>
    [ThreadSafe]
    public bool IsDebugMode { get; private set; }


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsFirstLaunch { get; }


    /// <summary>
    /// Check whether multiple application processes is supported or not.
    /// </summary>
    protected virtual bool IsMultipleProcessesSupported => false;


    /// <inheritdoc/>
    public bool IsPrivacyPolicyAgreed { get; private set; }


    /// <inheritdoc/>
    public bool IsPrivacyPolicyAgreedBefore { get; private set; }


    // Check whether given main window is being closed to be restarted or not.
    internal bool IsRestartingMainWindow(MainWindow mainWindow) =>
        this.mainWindowHolders.TryGetValue(mainWindow, out var mainWindowHolder) && mainWindowHolder.IsRestartingRequested;


    /// <summary>
    /// Check whether restarting all main windows is needed or not.
    /// </summary>
    public bool IsRestartingRootWindowsNeeded { get; private set; }


    /// <summary>
    /// Check whether restarting root windows is needed to apply the change of theme mode or not. The default value is False, which applies the change to all opened windows immediately.
    /// </summary>
    /// <remarks>Override and return True if the styles loaded by <see cref="OnLoadTheme"/> cannot be replaced while windows are opened, for example, because they change templates of controls.</remarks>
    protected virtual bool IsRestartingRootWindowsNeededForThemeChange => false;


    /// <summary>
    /// Check whether restoring main windows when launching is requested or not.
    /// </summary>
    protected bool IsRestoringMainWindowsRequested { get; private set; }


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsRunningAsAdministrator { get; }


    /// <summary>
    /// Check whether application is shutting down or not.
    /// </summary>
    [ThreadSafe]
    public override bool IsShutdownStarted => isShutdownStarted;


    /// <summary>
    /// Check whether splash window is needed when launching application or not.
    /// </summary>
    protected virtual bool IsSplashWindowNeeded => Platform.IsNotMacOS 
                                                   || this.Configuration.GetValueOrDefault(ConfigurationKeys.ForceShowingSplashWindow)
                                                   || this.Configuration.GetValueOrDefault(ConfigurationKeys.ForceUsingWindowsStyles);


    /// <summary>
    /// Check whether <see cref="ThemeMode.System"/> is supported or not.
    /// </summary>
    public bool IsSystemThemeModeSupported 
    {
        get
        {
            if (Platform.IsWindows10OrAbove || Platform.IsMacOS)
                return true;
            if (Platform.IsLinux)
                return this.IsSystemThemeModeSupportedOnLinux;
            return false;
        }
    }


    /// <inheritdoc/>
    [ThreadSafe]
    public bool IsTestingMode { get; private set; }


    /// <inheritdoc/>
    public bool IsUserAgreementAgreed { get; private set; }


    /// <inheritdoc/>
    public bool IsUserAgreementAgreedBefore { get; private set; }


    /// <inheritdoc/>
    public bool IsUserInteractive { get; private set; }
    
    
    // Touch compiled Avalonia XAML to prevent being trimmed.
    [RequiresUnreferencedCode("Load Avalonia resource dynamically.")]
    static void KeepCompiledAvaloniaXaml()
    {
        static void KeepTypeFromTrimming(Assembly assembly, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] string typeName)
        {
            if (assembly.GetType(typeName) is null)
                throw new InternalStateCorruptedException("Compiled Avalonia XAML not found.");
        }
        var assembly = Assembly.GetCallingAssembly();
        KeepTypeFromTrimming(assembly, "CompiledAvaloniaXaml.!AvaloniaResources");
        KeepTypeFromTrimming(assembly, "CompiledAvaloniaXaml.!XamlLoader");
        var appAssembly = Assembly.GetEntryAssembly();
        if (!ReferenceEquals(assembly, appAssembly) && appAssembly is not null)
        {
            KeepTypeFromTrimming(appAssembly, "CompiledAvaloniaXaml.!AvaloniaResources");
            KeepTypeFromTrimming(appAssembly, "CompiledAvaloniaXaml.!XamlLoader");
        }
    }


    /// <inheritdoc/>
    public MainWindow? LatestActiveMainWindow => this.activeMainWindowList.IsNotEmpty() ? this.activeMainWindowList[0] : null;


    /// <inheritdoc/>
    public ChineseVariant LaunchChineseVariant => _LaunchChineseVariant;


    /// <inheritdoc/>
    public Avalonia.Controls.Window? LatestActiveWindow { get; private set; }


    /// <summary>
    /// Get options to launch application which is converted by arguments passed to application.
    /// </summary>
    // ReSharper disable once InvokeAsExtensionMethod
    public IDictionary<string, object> LaunchOptions { get; private set; } = InitLaunchOptions ?? ImmutableDictionary<string, object>.Empty;


    /// <inheritdoc/>
    public void LayoutMainWindows(Screen screen, MultiWindowLayout layout, MainWindow? activeMainWindow) =>
        _ = this.LayoutMainWindowsAsync(screen, layout, activeMainWindow);


    // Laying out main windows.
    async Task LayoutMainWindowsAsync(Screen screen, MultiWindowLayout layout, MainWindow? activeMainWindow)
    {
        // check state
        this.VerifyAccess();
        if (this.isShutdownStarted)
        {
            this.Logger.LogError("Cannot layout main windows when shutting down");
            return;
        }
        if (this.mainWindows.Count <= 0)
        {
            this.Logger.LogWarning("No main window to layout");
            return;
        }

        // select main windows in the same desktop as the active one
        activeMainWindow ??= this.LatestActiveMainWindow ?? this.mainWindows[0];
        foreach (var mainWindow in this.mainWindows)
            mainWindow.CheckDesktop();
        var mainWindows = this.mainWindows.Where(activeMainWindow.IsInSameDesktop).ToArray();
        var mainWindowCount = mainWindows.Length;
        if (mainWindowCount <= 0)
        {
            this.Logger.LogWarning("No main window in the same desktop to layout");
            return;
        }

        // layout single main window
        if (mainWindowCount == 1)
        {
            mainWindows[0].Let(it =>
            {
                it.CancelRestoringWindowState();
                switch (it.WindowState)
                {
                    case WindowState.FullScreen:
                    case WindowState.Maximized:
                        break;
                    default:
                        it.WindowState = WindowState.Maximized;
                        break;
                }
                // ReSharper disable InvokeAsExtensionMethod
                Controls.WindowExtensions.ActivateAndBringToFront(it);
                // ReSharper restore InvokeAsExtensionMethod
            });
            return;
        }

        // confirm layout of lots of main windows
        if (mainWindowCount > 4)
        {
            // ReSharper disable InvokeAsExtensionMethod
            Controls.WindowExtensions.ActivateAndBringToFront(activeMainWindow);
            // ReSharper restore InvokeAsExtensionMethod
            var result = await new MessageDialog
            {
                Buttons = MessageDialogButtons.YesNo,
                Icon = MessageDialogIcon.Question,
                Message = Avalonia.Controls.ResourceNodeExtensions.GetResourceObservable(this, "String/MainWindow.ConfirmLayingOutLotsOfMainWindows"),
            }.ShowDialog(activeMainWindow);
            if (result != MessageDialogResult.Yes)
                return;
        }

        // [Workaround] Restore minimized main windows before layout on macOS, otherwise activating a minimized main window blocks UI thread until restoring completed and the activations queued by restoring take focus from the active main window later
        var minimizedMainWindows = Platform.IsMacOS
            ? mainWindows.Where(it => it.WindowState == WindowState.Minimized).ToArray()
            : Array.Empty<MainWindow>();
        if (minimizedMainWindows.IsNotEmpty())
        {
            // restore main windows and wait for activation which happens when restoring completed
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.CancelAfter(RestoreMinimizedMainWindowsTimeout);
            var waitingTasks = new Task[minimizedMainWindows.Length];
            for (var i = 0; i < minimizedMainWindows.Length; ++i)
            {
                var mainWindow = minimizedMainWindows[i];
                waitingTasks[i] = mainWindow.WaitForPropertyChangeAsync(WindowBase.IsActiveProperty, true, cancellationTokenSource.Token);
                mainWindow.CancelRestoringWindowState();
                mainWindow.WindowState = WindowState.Normal;
            }
            try
            {
                await Task.WhenAll(waitingTasks);
            }
            catch (OperationCanceledException)
            {
                this.Logger.LogWarning("Timeout waiting for restoring {count} of {total} minimized main window(s)", waitingTasks.Count(it => !it.IsCompletedSuccessfully), minimizedMainWindows.Length);
            }

            // check state
            if (this.isShutdownStarted)
            {
                this.Logger.LogError("Cannot layout main windows when shutting down");
                return;
            }
        }

        // layout main windows
        var workingArea = screen.WorkingArea;
        var scaling = screen.Scaling;
        var windowBounds = new PixelRect[mainWindowCount];
        switch (layout)
        {
            case MultiWindowLayout.Horizontal:
                {
                    var width = (workingArea.Width / mainWindowCount);
                    var height = workingArea.Height;
                    var left = workingArea.Right - width;
                    var top = workingArea.Y;
                    for (var i = mainWindowCount - 1; i >= 0; --i, left -= width)
                    {
                        if (i > 0)
                            windowBounds[i] = new PixelRect(left, top, width, height);
                        else
                            windowBounds[i] = new PixelRect(workingArea.X, top, windowBounds[1].X - workingArea.X, height);
                    }
                }
                break;
            case MultiWindowLayout.Tile:
                {
                    var columnCount = (int)(Math.Ceiling(Math.Sqrt(mainWindowCount)) + 0.1);
                    var rowCount = (mainWindowCount / columnCount);
                    if (mainWindowCount > (columnCount * rowCount))
                        ++rowCount;
                    var width = workingArea.Width / columnCount;
                    var height = workingArea.Height / rowCount;
                    var left = workingArea.X;
                    var top = workingArea.Y;
                    var column = 0;
                    for (var i = 0; i < mainWindowCount; ++i)
                    {
                        windowBounds[i] = new PixelRect(left, top, width, height);
                        ++column;
                        if (column < columnCount)
                            left += width;
                        else
                        {
                            column = 0;
                            left = workingArea.X;
                            top += height;
                        }
                    }
                }
                break;
            case MultiWindowLayout.Vertical:
                {
                    var width = workingArea.Width;
                    var height = (workingArea.Height / mainWindowCount);
                    var left = workingArea.X;
                    var top = workingArea.Bottom - height;
                    for (var i = mainWindowCount - 1; i >= 0; --i, top -= height)
                    {
                        if (i > 0)
                            windowBounds[i] = new PixelRect(left, top, width, height);
                        else
                            windowBounds[i] = new PixelRect(left, workingArea.Y, width, windowBounds[1].Y - workingArea.Y);
                    }
                }
                break;
            default:
                return;
        }
        // ReSharper disable InvokeAsExtensionMethod
        for (var i = mainWindowCount - 1; i >= 0; --i)
        {
            mainWindows[i].Let(it =>
            {
                var bounds = windowBounds[i];
                var sysDecorSizes = it.IsExtendedIntoWindowDecorations
                    ? new Thickness()
                    : Controls.WindowExtensions.GetSystemDecorationSizes(it);
                it.CancelRestoringWindowState();
                it.WindowState = WindowState.Normal;
                it.Position = new PixelPoint(bounds.X, bounds.Y);
                if (Platform.IsLinux)
                {
                    // [Workaround] Sometimes the first position setting won't be applied
                    this.SynchronizationContext.PostDelayed(() =>
                        it.Position = new PixelPoint(bounds.X, bounds.Y), 100);
                }
                if (!it.IsExtendedIntoWindowDecorations)
                {
                    // [Workaround] Height of window may be changed automatically later after setting size of window
                    this.SynchronizationContext.PostDelayed(() =>
                        (it as IMainWindow)?.CancelSavingSize(), 300);
                }
                if (Platform.IsMacOS)
                {
                    it.Width = bounds.Width - sysDecorSizes.Left - sysDecorSizes.Right;
                    it.Height = bounds.Height - sysDecorSizes.Top - sysDecorSizes.Bottom;
                }
                else
                {
                    it.Width = (bounds.Width / scaling) - sysDecorSizes.Left - sysDecorSizes.Right;
                    it.Height = (bounds.Height / scaling) - sysDecorSizes.Top - sysDecorSizes.Bottom;
                }
                (it as IMainWindow)?.CancelSavingSize();
                Controls.WindowExtensions.ActivateAndBringToFront(it);
            });
        }
        Controls.WindowExtensions.ActivateAndBringToFront(activeMainWindow);
        // ReSharper restore InvokeAsExtensionMethod
    }


    // Load configuration.
    async Task LoadConfigurationAsync()
    {
        if (!this.IsCleanMode && this.IsDebugMode)
        {
            // create instance
            var config = new ConfigurationImpl();
            this.configuration = config;
            this.configuration.SettingChanged += this.OnConfigurationChanged;

            // load from file
            this.Logger.LogDebug("Start loading configuration");
            try
            {
                await config.LoadAsync(this.configurationFilePath);
                this.Logger.LogDebug("Complete loading configuration");
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Failed to load configuration from '{configurationFilePath}'", this.configurationFilePath);
            }
        }
        else
        {
            this.configuration = new MemorySettings();
            this.configuration.SettingChanged += this.OnConfigurationChanged;
        }
    }


    /// <inheritdoc/>
    public event EventHandler<IAppSuiteApplication, CultureInfo>? LoadingStrings;


    /// <summary>
    /// Load <see cref="PersistentState"/> from file.
    /// </summary>
    /// <returns>Task of loading.</returns>
    public Task LoadPersistentStateAsync() =>
        this.LoadPersistentStateAsync(false);


    // Load persistent state from file.
    async Task LoadPersistentStateAsync(bool isFirstLoad)
    {
        // check performance
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;

        // check state
        this.VerifyAccess();

        // create persistent state
        // ReSharper disable once NonAtomicCompoundOperator
        this.persistentState ??= new PersistentStateImpl(this);

        // skip in clean mode
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip loading persistent state in clean mode");
            return;
        }

        // load from file
        this.Logger.LogDebug("Start loading persistent state");
        ++this.persistentStateLoadingCounter;
        try
        {
            // load from file
            if (!isFirstLoad || !this.IsFirstLaunch)
                await this.persistentState.LoadAsync(this.persistentStateFilePath);
            this.Logger.LogDebug("Complete loading persistent state");

            // save immediately for first launch
            if (this.IsFirstLaunch && this.IsMultipleProcessesSupported)
            {
                this.Logger.LogDebug("Save persistent state for first launch");
                await this.persistentState.SaveAsync(this.persistentStateFilePath);
            }
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to load persistent state from '{persistentStateFilePath}'", this.persistentStateFilePath);
        }
        finally
        {
            --this.persistentStateLoadingCounter;
        }

        // check application version
        var currentVersion = this.Assembly.GetName().Version;
        if (Version.TryParse(this.PersistentState.GetValueOrDefault(AppVersionKey), out var version))
        {
            this.PreviousVersion = version;
            if (currentVersion != version)
            {
                this.persistentState.SetValue<string>(AppVersionKey, currentVersion?.ToString() ?? "");
                _ = this.SavePersistentStateAsync();
            }
        }
        else if (currentVersion is not null)
        {
            this.PreviousVersion = null;
            this.persistentState.SetValue<string>(AppVersionKey, currentVersion.ToString());
            _ = this.SavePersistentStateAsync();
        }

        // check privacy policy state
        this.PrivacyPolicyVersion?.Let(version =>
        {
            var agreedVersion = this.persistentState.GetValueOrDefault(AgreedPrivacyPolicyVersionKey).Let(it =>
            {
                if (Version.TryParse(it, out var v))
                    return v;
                return null;
            });
            if (agreedVersion is not null)
            {
                this.AgreedPrivacyPolicyVersion = agreedVersion;
                this.OnPropertyChanged(nameof(AgreedPrivacyPolicyVersion));
            }
            bool isAgreed = (agreedVersion is not null && agreedVersion >= version);
            if (agreedVersion is not null)
            {
                if (!this.IsPrivacyPolicyAgreedBefore)
                {
                    this.IsPrivacyPolicyAgreedBefore = true;
                    this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreedBefore));
                }
            }
            else
            {
                if (this.IsPrivacyPolicyAgreedBefore)
                {
                    this.IsPrivacyPolicyAgreedBefore = false;
                    this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreedBefore));
                }
            }
            if (isAgreed)
                this.Logger.LogDebug("Current Privacy Policy has been agreed");
            else if (this.IsPrivacyPolicyAgreedBefore)
                this.Logger.LogWarning("Privacy Policy has been updated and is not agreed yet");
            else
                this.Logger.LogWarning("Privacy Policy is not agreed yet");
            if (isAgreed != this.IsPrivacyPolicyAgreed)
            {
                this.IsPrivacyPolicyAgreed = isAgreed;
                this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreed));
            }
        });

        // check user agreement state
        this.UserAgreementVersion?.Let(version =>
        {
            var agreedVersion = this.persistentState.GetValueOrDefault(AgreedUserAgreementVersionKey).Let(it =>
            {
                if (Version.TryParse(it, out var v))
                    return v;
                return null;
            });
            if (agreedVersion is not null)
            {
                this.AgreedUserAgreementVersion = agreedVersion;
                this.OnPropertyChanged(nameof(AgreedUserAgreementVersion));
            }
            bool isAgreed = (agreedVersion is not null && agreedVersion >= version);
            if (agreedVersion is not null)
            {
                if (!this.IsUserAgreementAgreedBefore)
                {
                    this.IsUserAgreementAgreedBefore = true;
                    this.OnPropertyChanged(nameof(IsUserAgreementAgreedBefore));
                }
            }
            else
            {
                if (this.IsUserAgreementAgreedBefore)
                {
                    this.IsUserAgreementAgreedBefore = false;
                    this.OnPropertyChanged(nameof(IsUserAgreementAgreedBefore));
                }
            }
            if (isAgreed)
                this.Logger.LogDebug("Current User Agreement has been agreed");
            else if (this.IsUserAgreementAgreedBefore)
                this.Logger.LogWarning("User Agreement has been updated and is not agreed yet");
            else
                this.Logger.LogWarning("User Agreement is not agreed yet");
            if (isAgreed != this.IsUserAgreementAgreed)
            {
                this.IsUserAgreementAgreed = isAgreed;
                this.OnPropertyChanged(nameof(IsUserAgreementAgreed));
            }
        });

        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to load persistent state", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }


    /// <summary>
    /// Load <see cref="Settings"/> from file.
    /// </summary>
    /// <returns>Task of loading.</returns>
    public async Task LoadSettingsAsync()
    {
        // check performance
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;

        // check state
        this.VerifyAccess();

        // create settings
        // ReSharper disable once NonAtomicCompoundOperator
        this.settings ??= new SettingsImpl(this);

        // skip in clean mode
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip loading settings in clean mode");
            return;
        }

        // load from file
        this.Logger.LogDebug("Start loading settings");
        ++this.settingsLoadingCounter;
        try
        {
            await this.settings.LoadAsync(SettingsFilePath!);
            this.Logger.LogDebug("Complete loading settings");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to load settings from '{settingsFilePath}'", SettingsFilePath);
        }
        finally
        {
            --this.settingsLoadingCounter;
        }

        // setup accepting non-stable update
        if (!this.PersistentState.GetValueOrDefault(IsAcceptNonStableApplicationUpdateInitKey))
        {
            this.settings.SetValue<bool>(SettingKeys.AcceptNonStableApplicationUpdate, this.ReleasingType != ApplicationReleasingType.Stable);
            this.PersistentState.SetValue(IsAcceptNonStableApplicationUpdateInitKey, true);
        }

        // Fall-back to default theme mode if 'System' is unsupported
        if (this.settings.GetValueOrDefault(SettingKeys.ThemeMode) == ThemeMode.System
            && !this.IsSystemThemeModeSupported)
        {
            this.settings.SetValue<ThemeMode>(SettingKeys.ThemeMode, this.FallbackThemeMode);
        }

        // check settings
        if (!this.settings.GetValueOrDefault(SettingKeys.ShowProcessInfo))
            this.processInfoHfUpdateToken = this.processInfoHfUpdateToken.DisposeAndReturnNull();
        else
            this.processInfoHfUpdateToken ??= this.processInfo?.RequestHighFrequencyUpdate();
        
        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to load settings", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }


    /// <summary>
    /// Load string resource in XAML format.
    /// </summary>
    /// <param name="uri">URI of string resource.</param>
    /// <returns>Loaded string resource, or Null if failed to load.</returns>
    public IResourceProvider? LoadStringResource(Uri uri)
    {
        try
        {
#pragma warning disable IL2026
            var resources = new ResourceInclude(new Uri($"{uri.Scheme}://{uri.Host}"));
#pragma warning restore IL2026
            return resources.Also(it =>
            {
                it.Source = uri;
                var resDictionary = it.Loaded;  // trigger error if resource not found
                foreach (var pair in resDictionary.ToArray())
                {
                    if (pair.Value is not string str)
                        continue;
                    if (str.EndsWith(':'))
                        resDictionary[pair.Key] = str + " ";
                }
            });
        }
        catch
        {
            this.Logger.LogWarning("Unable to load string resource from {uri}", uri);
            return null;
        }
    }


    // Load resources of theme from given file in Themes folder.
    [RequiresUnreferencedCode("Load Avalonia resource dynamically.")]
    IResourceDictionary LoadThemeResources(string fileName)
    {
        // use loaded resources
        if (this.themeResources.TryGetValue(fileName, out var resources))
            return resources;

        // load resources
        resources = new ResourceInclude(new Uri("avares://CarinaStudio.AppSuite.Core/"))
        {
            Source = new Uri($"avares://CarinaStudio.AppSuite.Core/Themes/{fileName}"),
        }.Loaded;
        this.themeResources[fileName] = resources;
        return resources;
    }


    // Write log to describe why application update is not supported.
    void LogApplicationUpdateNotSupported()
    {
        if (this.InstallationMode == ApplicationInstallationMode.PackageManager && this.PackageType == ApplicationPackageType.Unknown)
            this.Logger.LogInformation("Application update is managed by package manager");
        else
            this.Logger.LogWarning("No package manifest URI specified to check update");
    }


    /// <summary>
    /// Get logger factory.
    /// </summary>
    [ThreadSafe]
    public override ILoggerFactory LoggerFactory { get; }


    /// <summary>
    /// Get or set port at localhost to receive log output.
    /// </summary>
    public int LogOutputTargetPort
    {
        get => this.logOutputTargetPort;
        set
        {
            this.VerifyAccess();
            if (this.logOutputTargetPort == value)
                return;
            this.logOutputTargetPort = value;
            this.PersistentState.SetValue(LogOutputTargetPortKey, value);
            this.UpdateLogOutputToLocalhost();
            this.OnPropertyChanged(nameof(LogOutputTargetPort));
        }
    }


    /// <summary>
    /// Write log to standard output.
    /// </summary>
    /// <param name="message">Message.</param>
    protected static void LogToConsole(string? message)
    {
        // check message
        if (string.IsNullOrEmpty(message))
            return;
        
        // write message
        if (message.Contains('\n'))
        {
            var prefix = $"[{DateTime.Now:HH:mm:ss.fff}] ";
            var lines = message.Split('\n');
            foreach (var line in lines)
                Console.WriteLine($"{prefix}{line}");
        }
        else
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
    }


    /// <summary>
    /// Get list of main windows.
    /// </summary>
    public IList<MainWindow> MainWindows { get; }


    /// <summary>
    /// Called when abnormal UI response detected.
    /// </summary>
    internal protected virtual void OnAbnormalUIResponse() =>
        this.Logger.LogWarning("Abnormal UI response detected");


    /// <summary>
    /// Called when at least one window of application becomes active.
    /// </summary>
    /// <param name="cancellationToken"><see cref="CancellationToken"/> to cancel the action.</param>
    /// <returns>Task of handling activation of application window.</returns>
    protected virtual async Task OnActivatedAsync(CancellationToken cancellationToken)
    {
        if (this.windows.IsEmpty() || this.splashWindow is null || !ReferenceEquals(this.windows[0], this.splashWindow))
            await this.UpdateTextScaleFactorAsync(cancellationToken);
    }


    /// <summary>
    /// Called after entering background mode.
    /// </summary>
    protected virtual void OnBackgroundModeEntered()
    { 
        this.PerformGC(GCCollectionMode.Optimized);
        var delay = this.Configuration.GetValueOrDefault(ConfigurationKeys.DelayToPerformFullGCInBackgroundMode);
        if (delay >= 0)
            this.performFullGCAction?.Reschedule(delay);
    }


    /// <summary>
    /// Called after exiting background mode.
    /// </summary>
    protected virtual void OnBackgroundModeExited()
    { 
        this.performFullGCAction?.Cancel();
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
    /// Called when one of configuration has been changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnConfigurationChanged(SettingChangedEventArgs e)
    {
        if (e.Key == ConfigurationKeys.AppUpdateInfoCheckingInterval 
            || e.Key == ConfigurationKeys.ForceAcceptingAppUpdateInfo)
        {
            _ = this.CheckForApplicationUpdateAsync();
        }
        else if (e.Key == ConfigurationKeys.EnableAvaloniaVerboseLogging)
        {
            (Avalonia.Logging.Logger.Sink as AvaloniaLogSink)?.Let(it =>
            {
                var enabled = (bool)e.Value;
                it.IsInfoLoggingEnabled = enabled;
                it.IsVerboseLoggingEnabled = enabled;
            });
        }
    }


    /// <summary>
    /// Called to create <see cref="ILoggerProvider"/> for <see cref="LogFactory"/>.
    /// </summary>
    /// <returns><see cref="ILoggerProvider"/>.</returns>
    /// <remarks>The method will be called DIRECTLY in constructor.</remarks>
    protected virtual ILoggerProvider OnCreateLoggerProvider()
    {
        return new NLogLoggerProvider();
    }


    /// <summary>
    /// Called to create main window.
    /// </summary>
    /// <returns>Main window.</returns>
    protected abstract MainWindow OnCreateMainWindow();


    /// <summary>
    /// Called to create view-model of main window.
    /// </summary>
    /// <param name="savedState">Saved state in JSON format generated by <see cref="ViewModels.MainWindowViewModel.SaveState(Utf8JsonWriter)"/>.</param>
    /// <returns>View-model.</returns>
    protected abstract ViewModel OnCreateMainWindowViewModel(JsonElement? savedState);
    
    
    /// <summary>
    /// Called when all windows of application become inactive.
    /// </summary>
    /// <param name="cancellationToken"><see cref="CancellationToken"/> to cancel the action.</param>
    /// <returns>Task of handling deactivation of application window.</returns>
    protected virtual Task OnDeactivatedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }


    /// <summary>
    /// Called to dispose view-model of main window.
    /// </summary>
    /// <param name="viewModel">View-model to dispose.</param>
    /// <param name="isCritical">True if disposing view-model for critical reason.</param>
    /// <returns>Task of disposing view-model.</returns>
    protected virtual async Task OnDisposeMainWindowViewModelAsync(ViewModel viewModel, bool isCritical = false)
    {
        if (isCritical)
            this.Logger.LogWarning("Skip waiting for necessary tasks of view-model of main window because of critical case");
        else
            await viewModel.WaitForNecessaryTasksAsync();
        viewModel.Dispose();
    }


    /// <summary>
    /// Called when unhandled exception was thrown in application lifetime.
    /// </summary>
    /// <param name="ex">Exception.</param>
    /// <returns>True if exception was handled properly.</returns>
    protected virtual bool OnExceptionOccurredInApplicationLifetime(Exception ex)
    {
        if (ex is IndexOutOfRangeException)
        {
            var stackTrace = ex.StackTrace ?? "";
            if (stackTrace.Contains("at Avalonia.Media.GlyphRun.FindNearestCharacterHit("))
            {
                this.Logger.LogWarning("Ignore IndexOutOfRangeException thrown by GlyphRun.FindNearestCharacterHit() caused by unknown reason");
                return true;
            }
            if (stackTrace.Contains("at Avalonia.Media.GlyphRun.GetDistanceFromCharacterHit("))
            {
                this.Logger.LogWarning("Ignore IndexOutOfRangeException thrown by GlyphRun.GetDistanceFromCharacterHit() caused by unknown reason");
                return true;
            }
        }
        return false;
    }


    /// <summary>
    /// Called when Avalonia framework initialized.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        LogToConsole("Avalonia framework initialization completed");

        // override default font family of controls with the culture-aware composite. Fluent theme sets FontFamily of all TopLevels (Window/PopupRoot/OverlayPopupHost/EmbeddableControlRoot) from this resource, so every control inherits the composite and per-codepoint CJK fallback follows the culture specific ordering. Without the override, controls carry the theme default family whose fallback bypasses the composite and lets the system font (selected by OS language instead of application setting) render CJK text.
        this.defaultFontFamilyName = GetDefaultFontFamilyName(_LaunchCultureInfo);
        this.Resources["ContentControlThemeFontFamily"] = new FontFamily(this.defaultFontFamilyName);

        // setup unhandled exception handler.
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            var ex = e.Exception;
            Logger.LogError(ex, "Unhandled exception occurred in dispatcher");
            LogToConsole($"Unhandled exception occurred in dispatcher: {ex.GetType().Name}, {ex.Message}");
            LogToConsole(ex.StackTrace);
            if (HandleExceptionOccurredInApplicationLifetime(ex))
            {
                Logger.LogWarning("Exception was handled");
                e.Handled = true;
            }
            else
                ForceThrowingUnhandledException = true;
        };
        
        // check performance
        this.frameworkInitializedTimestamp = Stopwatch.GetTimestamp();
        this.Logger.LogTrace("[Performance] Took {duration} ms to initialize Avalonia framework", (long)Stopwatch.GetElapsedTime(this.creationTimestamp, this.frameworkInitializedTimestamp).TotalMilliseconds);
        
        // call base
        base.OnFrameworkInitializationCompleted();

        // start multi-instances server or send arguments to server
        var desktopLifetime = (this.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime);
        if (!this.IsMultipleProcessesSupported && desktopLifetime is not null && Platform.IsNotMacOS)
        {
            // build pipe name from sanitized application name and a deterministic hash of root private directory path
            this.multiInstancesServerStreamName = this.Name.Let(it =>
            {
                var nameBuilder = new StringBuilder(it);
                for (var i = nameBuilder.Length - 1; i >= 0; --i)
                {
                    if (!char.IsLetterOrDigit(nameBuilder[i]))
                        nameBuilder[i] = '_';
                }
                nameBuilder.Append('-');
                nameBuilder.Append(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(this.RootPrivateDirectoryPath)).AsSpan(0, 16)));
                return nameBuilder.ToString();
            });

            // try forwarding arguments to an existing instance first
            if (this.SendArgumentsToMultiInstancesServer(desktopLifetime.Args ?? []))
            {
                this.Logger.LogWarning("Existing instance detected, shutting down");
                this.SynchronizationContext.Post(() => desktopLifetime.Shutdown());
                return;
            }

            // no existing server reachable, become the server
            if (this.CreateMultiInstancesServerStream(true, false))
                _ = this.WaitForMultiInstancesClient();
            else
            {
                // race: another process became server in the meantime
                this.Logger.LogWarning("Unable to create multi-instance server, try forwarding arguments to the existing instance and shut down");
                this.SendArgumentsToMultiInstancesServer(desktopLifetime.Args ?? []);
                this.SynchronizationContext.Post(() => desktopLifetime.Shutdown());
                return;
            }
        }
        
        // setup special resources
        // [Note] The buffer is allocated for the lifetime of the application and never freed, because the bitmap may reference it directly instead of copying it.
        var emptyRgba8888Pixel = Marshal.AllocHGlobal(4);
        Marshal.WriteInt32(emptyRgba8888Pixel, 0);
        this.Resources["Bitmap/Empty"] = new Bitmap(PixelFormat.Rgba8888, AlphaFormat.Unpremul, emptyRgba8888Pixel, new(1, 1), new(96, 96), 4);

        // allow requesting restoring main windows
        this.canRequestRestoringMainWindows = true;
        
        // check init settings
        if (this.InitSettings.GetValueOrDefault(InitSettingKeys.DisableAngle) && Platform.IsWindows)
        {
            this.Logger.LogWarning("Disallow transparent windows because rendering through ANGLE has been disabled");
            this.AllowTransparentWindows = false;
        }
        else
            this.AllowTransparentWindows = true;

        // enter clean mode
        if (this.LaunchOptions.TryGetValue(LaunchOptionKeys.IsCleanModeRequested, out bool isCleanMode) && isCleanMode)
        {
            this.Logger.LogWarning("Launch in clean mode");
            this.IsCleanMode = isCleanMode;
        }
        
        // restore main windows
        if (!this.IsCleanMode && this.LaunchOptions.TryGetValue(LaunchOptionKeys.IsRestoringMainWindowsRequested, out bool boolValue) && boolValue)
            this.RequestRestoringMainWindows();

        // enter testing mode
        if (this.OnSelectEnteringTestingMode())
        {
            this.Logger.LogWarning("Enter testing mode");
            this.IsTestingMode = true;
        }

        // enter debug mode
        if (this.OnSelectEnteringDebugMode())
        {
            this.Logger.LogWarning("Enter debug mode");
            this.IsDebugMode = true;
        }
        else
        {
            try
            {
                LogManager.Configuration?.FindRuleByName("logToFile")?.SetLoggingLevels(NLog.LogLevel.Debug, NLog.LogLevel.Error);
                LogManager.ReconfigExistingLoggers();
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Failed to setup default NLog rule");
            }
        }

        // initialize test manager
        if (this.IsTestingMode)
            Testing.TestManager.Initialize(this);

        // setup NSApplication and dock tile on macOS
        if (Platform.IsMacOS)
            this.SetupMacOSApp();
        
        // handle application icon click
        this.TryGetFeature<IActivatableLifetime>()?.Let(lifetime =>
        {
            lifetime.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen && this.IsBackgroundMode)
                    this.OnTryExitingBackgroundMode();
            };
        });

        // start monitoring top levels.
        Avalonia.Controls.Window.WindowClosedEvent.AddClassHandler(typeof(Avalonia.Controls.Window), (sender, _) =>
        {
            if (sender is Avalonia.Controls.Window window)
            {
                this.windows.Remove(window);
                this.OnWindowClosed(window);
            }
        }, RoutingStrategies.Direct);
        Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler(typeof(Avalonia.Controls.Window), (sender, _) =>
        {
            if (sender is Avalonia.Controls.Window window)
            {
                if (window is not MainWindow mainWindow || !this.mainWindowHolders.ContainsKey(mainWindow))
                    this.windows.Add(window);
                this.OnWindowOpened(window);
            }
        }, RoutingStrategies.Direct);
        Control.UnloadedEvent.AddClassHandler(typeof(TopLevel), (sender, _) =>
        {
            if (sender is TopLevel topLevel && this.readyTopLevels.Remove(topLevel))
                this.OnTopLevelUnloaded(topLevel);
        });
        TemplatedControl.TemplateAppliedEvent.AddClassHandler(typeof(TopLevel), (sender, _) =>
        {
            if (sender is TopLevel topLevel && this.readyTopLevels.Add(topLevel))
                this.OnTopLevelReady(topLevel);
        });
        if (Platform.IsWindows)
            this.AttachToMessageWindow();
        
        // start importing application data
        var importAppDataTask = this.LaunchOptions.TryGetValue(LaunchOptionKeys.DirectoryToImportAppData, out string dirToImportAppData) && !AppDataImportResult.HasValue
            ? this.ImportApplicationDataAsync(dirToImportAppData)
            : Task.CompletedTask;

        // start loading persistent state and settings
        this.loadingInitPersistentStateTask = importAppDataTask.ContinueWith(_ => this.LoadPersistentStateAsync(true), TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();
        this.loadingInitSettingsTask = importAppDataTask.ContinueWith(_ => this.LoadSettingsAsync(), TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();

        // create hardware and process information
        this.hardwareInfo = new HardwareInfo(this);
        this.processInfo = new ProcessInfo(this);

        // attach to lifetime
        if (desktopLifetime is not null)
        {
            desktopLifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktopLifetime.ShutdownRequested += (_, _) =>
            {
                if (!this.isShutdownStarted && Platform.IsNotMacOS)
                {
                    // mark application as shutting down due to system request
                    this.Logger.LogWarning("Application has been shut down unexpectedly");
                    this.isShutdownStarted = true;
                    if (this.shutdownSource == ShutdownSource.None)
                        this.shutdownSource = ShutdownSource.System;
                    this.OnPropertyChanged(nameof(IsShutdownStarted));

                    // request relaunch after system reboot
                    if (Platform.IsWindows)
                        this.WriteRunOnceEntryForRestartOnWindows();
                }
            };
        }

        // check first launch
        if (this.IsFirstLaunch)
            this.Logger.LogWarning("This is the first launch");
        else
            this.Logger.LogTrace("This is not the first launch");

        // check privacy policy version
        if (this.PrivacyPolicyVersion is null)
        {
            this.Logger.LogWarning("No Privacy Policy");
            this.IsPrivacyPolicyAgreed = true;
            this.OnPropertyChanged(nameof(IsPrivacyPolicyAgreed));
        }

        // check user agreement version
        if (this.UserAgreementVersion is null)
        {
            this.Logger.LogWarning("No User Agreement");
            this.IsUserAgreementAgreed = true;
            this.OnPropertyChanged(nameof(IsUserAgreementAgreed));
        }

        // prepare
        // ReSharper disable once AsyncVoidLambda
        this.SynchronizationContext.Post([RequiresUnreferencedCode("")] async () =>
        {
            // check state
            if (this.IsShutdownStarted)
                return;
            
            // check performance
            this.prepareStartingTimestamp = Stopwatch.GetTimestamp();
            this.Logger.LogTrace("[Performance] Took {duration} ms to perform actions before starting", (long)Stopwatch.GetElapsedTime(this.frameworkInitializedTimestamp, this.prepareStartingTimestamp).TotalMilliseconds);

            // load configuration
            var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
            await this.LoadConfigurationAsync();
            if (timestamp != 0)
                this.Logger.LogTrace("[Performance] Took {duration} ms to load configuration", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
            if (this.Configuration.GetValueOrDefault(ConfigurationKeys.EnableAvaloniaVerboseLogging))
            {
                (Avalonia.Logging.Logger.Sink as AvaloniaLogSink)?.Let(it =>
                {
                    it.IsInfoLoggingEnabled = true;
                    it.IsVerboseLoggingEnabled = true;
                });
            }

            // prepare
            await this.OnPrepareStartingAsync();

            // disallow requesting restoring main windows
            this.canRequestRestoringMainWindows = false;

            // restore main windows
            if (this.IsRestoringMainWindowsRequested)
                _ = this.OnRestoreMainWindowsAsync();
        });
    }


    /// <summary>
    /// Called to import application data from specific directory asynchronously.
    /// </summary>
    /// <param name="directory">Path of directory to import application data from.</param>
    /// <returns>Task of importing application data.</returns>
    protected virtual async Task OnImportApplicationDataAsync(string directory)
    {
        await Task.Run(() =>
        {
            var srcFilePath = Platform.IsNotMacOS
                ? Path.Combine(directory, PersistentStateFileName)
                : Path.Combine(directory, "Contents", "MacOS", PersistentStateFileName);
            if (System.IO.File.Exists(srcFilePath))
            {
                try
                {
                    this.Logger.LogWarning("Import persistent state");
#pragma warning disable CS0162 // Unreachable code detected
                    if (SimulateImportPersistentStateFailure)
                        throw new Exception("Simulate import failure.");
                    System.IO.File.Copy(srcFilePath, this.persistentStateFilePath, overwrite: true);
#pragma warning restore CS0162 // Unreachable code detected
                }
                catch (Exception ex)
                {
                    this.Logger.LogError(ex, "Failed to import persistent state");
                    RestoreSettingsFileFromBackup(this.persistentStateFilePath);
                    throw;
                }
            }
        });
    }


    /// <summary>
    /// Called to load default string resource.
    /// </summary>
    /// <returns>Default string resource.</returns>
    protected virtual IResourceProvider? OnLoadDefaultStringResource() => null;


    /// <summary>
    /// Called to load string resource for given culture.
    /// </summary>
    /// <param name="cultureInfo">Culture info.</param>
    /// <returns>String resource.</returns>
    protected virtual IResourceProvider? OnLoadStringResource(CultureInfo cultureInfo) => null;


    /// <summary>
    /// Called to load <see cref="IStyle"/> which doesn't depend on theme mode. It will be called only once, and the styles will be placed before the styles loaded by <see cref="OnLoadTheme"/>.
    /// </summary>
    /// <returns><see cref="IStyle"/>.</returns>
    protected virtual IStyle? OnLoadStyles() => null;


    /// <summary>
    /// Called to load <see cref="IStyle"/> for given theme mode. It will be called every time theme mode changes, and the returned styles will replace the ones returned last time.
    /// </summary>
    /// <param name="themeMode">Theme mode.</param>
    /// <returns><see cref="IStyle"/>.</returns>
    /// <remarks>Replacing styles which contain setters or animations while windows are opened makes all controls apply styles again, which may also apply their templates again. Put the styles which don't depend on theme mode into <see cref="OnLoadStyles"/>, or override <see cref="IsRestartingRootWindowsNeededForThemeChange"/> to restart root windows instead.</remarks>
    protected virtual IStyle? OnLoadTheme(ThemeMode themeMode) => null;


    // Called when IsActive of main window changed.
    void OnMainWindowActivationChanged(MainWindow mainWindow, bool isActive)
    {
        if (isActive)
        {
            if (Platform.IsWindows)
                this.OnMainWindowActivationChangedOnWindows(isActive);
            else if (Platform.IsMacOS)
                this.OnMainWindowActivationChangedOnMacOS(isActive);
            else if (Platform.IsLinux)
                this.OnMainWindowActivationChangedOnLinux(isActive);
            if (this.activeMainWindowList.IsNotEmpty() && this.activeMainWindowList[0] == mainWindow)
                return;
            if (this.mainWindowHolders.ContainsKey(mainWindow))
            {
                var index = this.activeMainWindowList.IndexOf(mainWindow);
                if (index > 0)
                    this.activeMainWindowList.Move(index, 0);
                else
                    this.activeMainWindowList.Insert(0, mainWindow);
                this.OnPropertyChanged(nameof(LatestActiveMainWindow));
            }
        }
    }


    // Called when main window closed.
    async Task OnMainWindowClosedAsync(MainWindow mainWindow)
    {
        // detach from main window
        if (!this.mainWindowHolders.TryGetValue(mainWindow, out var mainWindowHolder))
            return;
        if (this.activeMainWindowList.IsNotEmpty() && this.activeMainWindowList[0] == mainWindow)
        {
            this.activeMainWindowList.RemoveAt(0);
            this.OnPropertyChanged(nameof(LatestActiveMainWindow));
            this.updateMacOSAppDockTileProgressAction?.Schedule();
        }
        else
            this.activeMainWindowList.Remove(mainWindow);
        this.mainWindows.Remove(mainWindow);
        this.windows.Remove(mainWindow);
        if (Platform.IsWindows)
            this.UpdateWindowsCloakingEventHook();
        if (this.mainWindowClosedHandler is not null)
            mainWindow.Closed -= this.mainWindowClosedHandler;
        if (this.mainWindowOpenedHandler is not null)
            mainWindow.Opened -= this.mainWindowOpenedHandler;

        this.Logger.LogDebug("Main window {id:x8} closed, {count} remains", mainWindow.GetHashCode(), this.mainWindows.Count);

        // perform operations, the error is reported instead of being thrown so that the application is still able to shut down
        try
        {
            await this.OnMainWindowClosedAsync(mainWindow, mainWindowHolder.ViewModel);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Error occurred while performing operations after closing main window");
        }

        // restart main window
        if (mainWindowHolder.IsRestartingRequested)
        {
            if (!this.IsShutdownStarted)
            {
                if (this.isRestartingRootWindowsRequested)
                {
                    this.mainWindowHolders.Remove(mainWindow);
                    this.pendingMainWindowHolders.Add(new MainWindowHolder(mainWindowHolder.ViewModel, null, mainWindowHolder.WindowCreatedAction));
                    if (this.mainWindowHolders.IsEmpty())
                    {
                        this.Logger.LogWarning("Restart all main windows");
                        this.isRestartingRootWindowsRequested = false;
                        var pendingMainWindowHolders = this.pendingMainWindowHolders.ToArray().Also(_ =>
                        {
                            this.pendingMainWindowHolders.Clear();
                        });
                        foreach (var pendingMainWindowHolder in pendingMainWindowHolders)
                        {
                            if (!await this.ShowMainWindowAsync(pendingMainWindowHolder.ViewModel, pendingMainWindowHolder.WindowCreatedAction))
                            {
                                this.Logger.LogError("Unable to restart main window");
                                await this.OnDisposeMainWindowViewModelAsync(pendingMainWindowHolder.ViewModel);
                            }
                        }
                    }
                    else
                        this.Logger.LogWarning("Restart main window later after closing all main windows");
                    return;
                }
                else
                {
                    this.Logger.LogWarning("Restart single main window requested");
                    this.mainWindowHolders.Remove(mainWindow);
                    if (await this.ShowMainWindowAsync(mainWindowHolder.ViewModel, mainWindowHolder.WindowCreatedAction))
                        return;
                    this.Logger.LogError("Unable to restart single main window");
                }
            }
            else
                this.Logger.LogError("Unable to restart main window when shutting down");
        }

        // dispose view model, the error is reported instead of being thrown so that the application is still able to shut down
        try
        {
            await this.OnDisposeMainWindowViewModelAsync(mainWindowHolder.ViewModel, this.isCriticalShutdownStarted);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Error occurred while disposing view-model of closed main window");
        }

        // remove from window list
        this.mainWindowHolders.Remove(mainWindow);

        // enter background mode or shut down
        if (!this.EnterBackgroundMode() && this.mainWindowHolders.IsEmpty() && this.windows.IsEmpty() && !this.isCriticalShutdownStarted)
        {
            this.Logger.LogWarning("All main windows were closed, start shutting down");
            if (this.IsShutdownStarted)
                this.Shutdown(0, this.ShutdownReason); // 2nd trigger: resume the deferred shutdown with its captured reason
            else
                this.Shutdown();
        }
    }


    /// <summary>
    /// Called to perform asynchronous operations after closing main window.
    /// </summary>
    /// <param name="mainWindow">Closed main window.</param>
    /// <param name="viewModel">View-model of main window.</param>
    /// <returns>Task of performing operations.</returns>
    protected virtual async Task OnMainWindowClosedAsync(MainWindow mainWindow, ViewModel viewModel)
    {
        // save settings
        if (this.isCriticalShutdownStarted)
            this.Logger.LogWarning("Skip saving settings because of shutting down for critical reason");
        else
            await this.SaveSettingsAsync();
        
        // track usage
        this.usageManager?.TrackMetric(UsageMetrics.MainWindowCount, this.mainWindows.Count);
    }


    /// <summary>
    /// Called when a main window has been opened.
    /// </summary>
    /// <param name="mainWindow">The main window.</param>
    /// <param name="viewModel">The view-model of the main window.</param>
    protected virtual void OnMainWindowOpened(MainWindow mainWindow, ViewModel viewModel)
    {
        if (this.launchTime < 0)
            this.launchTime = (long)Stopwatch.GetElapsedTime(this.launchStartTimestamp).TotalMilliseconds;
        this.TrackLaunchedEvent();
        this.usageManager?.TrackMetric(UsageMetrics.MainWindowCount, this.mainWindows.Count);
    }


    /// <summary>
    /// Called when new application instance has been launched and be redirected to current application instance.
    /// </summary>
    /// <remarks>The method will be call ONLY when <see cref="IsMultipleProcessesSupported"/> is False.</remarks>
    /// <param name="launchOptions">Options to launch new instance.</param>
    protected virtual void OnNewInstanceLaunched(IDictionary<string, object> launchOptions)
    { }
    
    
    /// <summary>
    /// Called when persistent state changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnPersistentStateChanged(SettingChangedEventArgs e)
    {
        if (this.persistentStateLoadingCounter <= 0)
        {
            if (this.autoSavePersistentStateAction is not null)
                this.autoSavePersistentStateAction.Reschedule(AutoSaveSettingsDelay);
            else
            {
                this.autoSavePersistentStateAction = new(() => this.SavePersistentStateAsync());
                this.autoSavePersistentStateAction.Schedule(AutoSaveSettingsDelay);
            }
        }
    }


    /// <summary>
    /// Called to perform asynchronous operations before shutting down.
    /// </summary>
    /// <param name="reason">Reason of shutting down.</param>
    /// <returns>Task of performing operations.</returns>
    protected virtual async Task OnPrepareShuttingDownAsync(ApplicationShutdownReason reason)
    {
        // check whether shutting down for critical reason
        var isCritical = reason == ApplicationShutdownReason.Critical;

        // dispose pending view-model of main windows
        if (this.pendingMainWindowHolders.IsNotEmpty())
        {
            this.Logger.LogWarning("Dispose {count} pending view-model of main windows before shutting down", this.pendingMainWindowHolders.Count);
            foreach (var mainWindowHolder in this.pendingMainWindowHolders)
                await this.OnDisposeMainWindowViewModelAsync(mainWindowHolder.ViewModel, isCritical);
            this.pendingMainWindowHolders.Clear();
        }

        // detach from system event
#pragma warning disable CA1416
        if (Platform.IsWindows)
            SystemEvents.UserPreferenceChanged -= this.OnWindowsUserPreferenceChanged;
#pragma warning restore CA1416

        // cancel checking update
        this.checkUpdateInfoAction?.Cancel();

        // close server stream for multi-instances
        this.multiInstancesServerCancellationTokenSource.Cancel();
        if (this.multiInstancesServerStream is not null)
        {
            this.Logger.LogWarning("Close multi-instances server stream");
            Global.RunWithoutError(() => this.multiInstancesServerStream.Close());
            this.multiInstancesServerStream = null;
        }
        
        // save initial settings
        await this.SaveInitSettingsAsync(isCritical);

        // save configuration
        await this.SaveConfigurationAsync(isCritical);

        // save persistent state
        await this.SavePersistentStateAsync(isCritical);
        
        // save settings
        if (isCritical)
            await this.SaveSettingsAsync(true);

        // flush usage data
        await this.FlushUsageDataAsync();
    }


    /// <summary>
    /// Called to prepare showing splash window when launching application.
    /// </summary>
    /// <returns>Parameters of splash window.</returns>
    protected virtual SplashWindowParams OnPrepareSplashWindow() => new SplashWindowParams().Also((ref SplashWindowParams it) =>
    {
        it.BackgroundImageOpacity = 1;
        it.BackgroundImageUri = Global.Run(() =>
        {
            var uri = new Uri($"avares://{this.Assembly.GetName().Name}/SplashWindowBackground.jpg");
            if (AssetLoader.Exists(uri))
                return uri;
            uri = new Uri($"avares://{this.Assembly.GetName().Name}/SplashWindowBackground.png");
            return AssetLoader.Exists(uri) 
                ? uri
                : null;
        });
        it.IconUri = Global.Run(() =>
        {
            var uri = new Uri($"avares://{this.Assembly.GetName().Name}/{this.Name}.ico");
            if (AssetLoader.Exists(uri))
                return uri;
            uri = new Uri($"avares://{this.Assembly.GetName().Name}/AppIcon.ico");
            return AssetLoader.Exists(uri) 
                ? uri 
                : throw new NotSupportedException("Cannot get default icon.");
        });
        it.MessageColor = Colors.White;
        it.TitleBackgroundOpacity = 0.93;
    });


    /// <summary>
    /// Called to prepare application after Avalonia framework initialized.
    /// </summary>
    /// <returns>Task of preparation.</returns>
    [RequiresUnreferencedCode("Create internal components.")]
    protected virtual async Task OnPrepareStartingAsync()
    {
        LogToConsole("Prepare starting");

        // prevent trimming compiled Avalonia XAML
        KeepCompiledAvaloniaXaml();
        
        // complete loading persistent state
        if (this.loadingInitPersistentStateTask is not null)
        {
            await this.loadingInitPersistentStateTask;
            this.loadingInitPersistentStateTask = null;
            this.PersistentState.SettingChanged += (_, e) =>
            {
                if (this.CheckAccess())
                    this.OnPersistentStateChanged(e);
                else
                    this.SynchronizationContext.Post(() => this.OnPersistentStateChanged(e));
            };
        }
        
        // start log output to localhost
        this.logOutputTargetPort = this.PersistentState.GetValueOrDefault(LogOutputTargetPortKey);
        if (this.logOutputTargetPort == 0)
            this.logOutputTargetPort = this.DefaultLogOutputTargetPort;
        this.UpdateLogOutputToLocalhost();

        // setup scheduled actions
        this.checkUpdateInfoAction = new(this.CheckForApplicationUpdateAsync);
        this.deactivateAction = new(this.Deactivate);
        this.flushUsageDataAction = new(this.FlushUsageDataAsync);
        this.performFullGCAction = new(() => this.PerformGC(GCCollectionMode.Forced));
        this.stopUserInteractionAction = new(() =>
        {
            if (this.LatestActiveWindow?.IsActive == true
                || !this.IsUserInteractive)
            {
                return;
            }
            this.Logger.LogWarning("Leave user interactive mode");
            this.IsUserInteractive = false;
            this.OnPropertyChanged(nameof(IsUserInteractive));
            this.OnUserInteractionStopped();
        });

        // complete loading settings
        if (this.loadingInitSettingsTask is not null)
        {
            await this.loadingInitSettingsTask!;
            this.loadingInitSettingsTask = null;
            this.Settings.SettingChanged += this.OnSettingChanged;
        }

        // setup culture info
        await this.UpdateCultureInfoAsync(false);

        // load strings
        this.Resources.MergedDictionaries.Add(this.LoadStringResource(new Uri("avares://CarinaStudio.AppSuite.Core/Strings/Default.axaml")).AsNonNull());
        if (Platform.IsLinux)
            this.Resources.MergedDictionaries.Add(this.LoadStringResource(new Uri("avares://CarinaStudio.AppSuite.Core/Strings/Default-Linux.axaml")).AsNonNull());
        else if (Platform.IsMacOS)
            this.Resources.MergedDictionaries.Add(this.LoadStringResource(new Uri("avares://CarinaStudio.AppSuite.Core/Strings/Default-OSX.axaml")).AsNonNull());
        this.OnLoadDefaultStringResource()?.Let(it => this.Resources.MergedDictionaries.Add(it));
        this.UpdateStringResources();

        // get current system theme mode
        await this.UpdateSystemThemeModeAsync(false);
        
        // setup effective theme mode
        this.SelectCurrentThemeMode().Let(themeMode =>
        {
            if (this.EffectiveThemeMode != themeMode)
            {
                this.EffectiveThemeMode = themeMode;
                this.OnPropertyChanged(nameof(EffectiveThemeMode));
            }
        });

        // create base themes
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
        this.Styles.Add(new FluentTheme());
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {duration} ms to create fluent theme", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
            timestamp = Stopwatch.GetTimestamp();
        }
        this.Styles.Add(new RangeSliderTheme());
        if (timestamp != 0)
            this.Logger.LogTrace("[Performance] Took {duration} ms to create range slider theme", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);

        // show splash window
        var showSplashWindow = this.IsSplashWindowNeeded && this.Settings.GetValueOrDefault(SettingKeys.LaunchWithSplashWindow);
        if (showSplashWindow)
        {
            LogToConsole("Show splash window");
            timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
            var splashWindowParams = this.OnPrepareSplashWindow();
            if (timestamp != 0)
            {
                var currentTimestamp = Stopwatch.GetTimestamp();
                this.Logger.LogTrace("[Performance] Took {duration} ms to prepare parameters of splash window", (long)Stopwatch.GetElapsedTime(timestamp, currentTimestamp).TotalMilliseconds);
                timestamp = currentTimestamp;
            }
            this.splashWindow = new SplashWindowImpl
            {
                AccentColor = splashWindowParams.AccentColor,
                BackgroundImageOpacity = splashWindowParams.BackgroundImageOpacity,
                BackgroundImageUri = splashWindowParams.BackgroundImageUri,
                IconUri = splashWindowParams.IconUri,
                MessageColor = splashWindowParams.MessageColor,
                TitleBackgroundOpacity = splashWindowParams.TitleBackgroundOpacity
            };
            if (timestamp != 0)
            {
                var currentTimestamp = Stopwatch.GetTimestamp();
                this.Logger.LogTrace("[Performance] Took {duration} ms to create splash window", (long)Stopwatch.GetElapsedTime(timestamp, currentTimestamp).TotalMilliseconds);
                //timestamp = currentTimestamp;
            }
            this.splashWindow.Show();
            this.splashWindowShownTimestamp = Stopwatch.GetTimestamp();
            await this.splashWindow.WaitForInitialAnimationAsync();
        }

        // load built-in resources
        if (showSplashWindow)
        {
            this.UpdateSplashWindowMessage(this.GetStringNonNull("AppSuiteApplication.LoadingTheme"));
            await this.splashWindow!.WaitForRenderingAsync();
        }
#pragma warning disable IL2026
        this.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://CarinaStudio.AppSuite.Core"))
        {
            Source = new Uri("Resources/Icons.axaml", UriKind.Relative)
        });
#pragma warning restore IL2026

        // start initializing network manager
        if (showSplashWindow)
        {
            this.UpdateSplashWindowMessage(this.GetStringNonNull("AppSuiteApplication.InitializingComponents"));
            await this.splashWindow!.WaitForRenderingAsync();
        }
        var initNetworkManagerTask = NetworkManager.InitializeAsync(this);

        // start initializing text shell manager
        var initTextShellManagerTask = TextShellManager.InitializeAsync(this);

        // setup styles
        this.UpdateStyles();

        // attach to system event
#pragma warning disable CA1416
        if (Platform.IsWindows)
            SystemEvents.UserPreferenceChanged += this.OnWindowsUserPreferenceChanged;
#pragma warning restore CA1416

        // clean any stale RunOnce entry left from a previous shutdown
        if (Platform.IsWindows)
            this.RemoveRunOnceEntryForRestartOnWindows();

        // setup text scale factor
        if (Platform.IsMacOS)
            await this.UpdateTextScaleFactorAsync(CancellationToken.None);

        // start checking external dependencies
        var checkExtDepTasks = new List<Task>();
        foreach (var externalDependency in this.ExternalDependencies)
            checkExtDepTasks.Add(externalDependency.WaitForCheckingAvailability());

        // complete initializing network manager and text shell manager
        await initNetworkManagerTask;
        await initTextShellManagerTask;

        // initialize product manager
        try
        {
            var pmType = this.ProductManagerImplType;
            if (pmType is not null)
            {
                if (pmType.Assembly.GetName().FullName.StartsWith("CarinaStudio.AppSuite.Product,"))
                {
                    // initialize
                    await (Task)pmType.GetMethod("InitializeAsync", BindingFlags.Public | BindingFlags.Static, [ typeof(IAppSuiteApplication) ])!.Invoke(null, [ this ])!;

                    // get instance
                    this.productManager = (IProductManager)pmType.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!.GetGetMethod()!.Invoke(null, [])!;
                    this.productManager.ProductActivationChanged += (_, productId, isActivated) => this.OnProductActivationStateChanged(productId, isActivated);
                }
                else
                    this.Logger.LogError("Unexpected type of implementation of product manager");
            }
            else
                this.Logger.LogWarning("No implementation of product manager");
        }
        catch (Exception ex)
        { 
            this.Logger.LogError(ex, "Failed to create implementation of product manager");
        }
        if (this.productManager is null)
        {
            this.Logger.LogDebug("Use mock product manager");
            this.productManager = new MockProductManager(this);
        }

        // initialize usage manager
        var umType = this.UsageManagerImplType;
        if (umType is not null)
        {
            try
            {
                // initialize
                await (Task)umType.GetMethod("InitializeAsync", BindingFlags.Public | BindingFlags.Static, [ typeof(IAppSuiteApplication) ])!.Invoke(null, [ this ])!;

                // get instance
                this.usageManager = (IUsageManager)umType.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!.GetGetMethod()!.Invoke(null, [])!;
                this.usageManager.PropertyChanged += (_, e) => this.OnUsageManagerPropertyChanged(e);
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Failed to create implementation of usage manager");
            }
        }
        else
            this.Logger.LogWarning("No implementation of usage manager");
        if (this.usageManager is null)
        {
            this.Logger.LogDebug("Use mock usage manager");
            this.usageManager = new MockUsageManager(this);
        }

        // complete checking external dependencies
        await Task.WhenAll(checkExtDepTasks);
        
        // start checking update
        if (this.IsApplicationUpdateSupported)
            this.checkUpdateInfoAction?.Schedule();

        // initialize script manager
        await ScriptManager.InitializeAsync(this, this.ScriptManagerImplType);
    }


    /// <summary>
    /// Called to print log from Avalonia.
    /// </summary>
    /// <param name="level">Level.</param>
    /// <param name="area">Area.</param>
    /// <param name="source">Source.</param>
    /// <param name="messageTemplate">Message template.</param>
    /// <param name="propertyValues">Properties to log.</param>
    protected virtual void OnPrintAvaloniaLog(Microsoft.Extensions.Logging.LogLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (propertyValues.Length == 0)
            this.avaloniaLogger.Log(level, "[{__area__}][{__source__}] {__message__}", area, source?.GetType().Name, messageTemplate);
        else
        {
            var expandedProperties = AvaloniaLoggingProperties?.Let(it => it.Length >= propertyValues.Length + 2 ? it : null) 
                                     ?? new object?[propertyValues.Length + 8].Also(it => AvaloniaLoggingProperties = it);
            expandedProperties[0] = area;
            expandedProperties[1] = source?.GetType().Name;
            Array.Copy(propertyValues, 0, expandedProperties, 2, propertyValues.Length);
#pragma warning disable CA2254
            // ReSharper disable TemplateIsNotCompileTimeConstantProblem
            this.avaloniaLogger.Log(level, "[{__area__}][{__source__}] " + messageTemplate, expandedProperties);
            // ReSharper restore TemplateIsNotCompileTimeConstantProblem
#pragma warning restore CA2254
        }
    }


    // Called when product activation state changed.
    void OnProductActivationStateChanged(string productId, bool isActivated)
    {
        if (productId == this.ProVersionProductId)
        {
            if (isActivated)
                this.usageManager?.TrackEvent(UsageEvents.ProVersionActivated);
            else
                this.usageManager?.TrackEvent(UsageEvents.ProVersionDeactivated);
        }
    }


    /// <summary>
    /// Called to restore main windows asynchronously when starting application.
    /// </summary>
    /// <returns>Task of restoring main windows. The result will be True if main windows have been restored successfully.</returns>
    [RequiresUnreferencedCode("")]
    protected virtual async Task<bool> OnRestoreMainWindowsAsync()
    {
        // load saved states
        using var stateStream = new MemoryStream(this.PersistentState.GetValueOrDefault(MainWindowViewModelStatesKey));
        var jsonDocument = await Global.RunOrDefaultAsync(async () => await JsonDocument.ParseAsync(stateStream));
        if (jsonDocument is null)
        {
            this.Logger.LogWarning("No main windows to restore");
            return false;
        }

        // restore
        using (jsonDocument)
        {
            if (jsonDocument.RootElement.ValueKind != JsonValueKind.Array)
            {
                this.Logger.LogWarning("Invalid root JSON element to restore main windows");
                return false;
            }
            if (jsonDocument.RootElement.GetArrayLength() <= 0)
            {
                this.Logger.LogWarning("Empty root JSON element to restore main windows");
                return false;
            }
            this.Logger.LogWarning("Restore main windows");
            foreach (var stateElement in jsonDocument.RootElement.EnumerateArray())
                await this.ShowMainWindowAsync(this.OnCreateMainWindowViewModel(stateElement), null);
        }
        if (this.mainWindows.IsNotEmpty())
            return true;
        this.Logger.LogWarning("No main windows restored");
        return false;
    }


    /// <summary>
    /// Called to check whether application needs to enter debug mode or not.
    /// </summary>
    /// <returns>True if application needs to enter debug mode.</returns>
    protected virtual bool OnSelectEnteringDebugMode()
    {
        if (this.IsTestingMode)
            return true;
        if (this.LaunchOptions.TryGetValue(LaunchOptionKeys.IsDebugModeRequested, out bool boolValue))
            return boolValue;
        return this.ReleasingType == ApplicationReleasingType.Development;
    }


    /// <summary>
    /// Called to check whether application needs to enter testing mode or not.
    /// </summary>
    /// <returns>True if application needs to enter testing mode.</returns>
    protected virtual bool OnSelectEnteringTestingMode()
    {
        if (this.LaunchOptions.TryGetValue(LaunchOptionKeys.IsTestingModeRequested, out bool boolValue))
            return boolValue;
        return this.ReleasingType == ApplicationReleasingType.Development;
    }


    /// <summary>
    /// Called to collect all keys of resources which are text scale factor aware.
    /// </summary>
    /// <param name="resourceKeys"><see cref="List{T}"/> to collect keys of resources which can be scaled with text scale factor.</param>
    protected virtual void OnSelectTextScaleFactorAwareResourceKeys(IList<object> resourceKeys)
    {
        resourceKeys.AddAll([
            "Double/MarkdownViewer.Markdown.Heading1",
            "Double/MarkdownViewer.Markdown.Heading2",
            "Double/MarkdownViewer.Markdown.Heading3",
            "Double/MarkdownViewer.Markdown.Heading4",
            "Double/MarkdownViewer.Markdown.Heading5",
            "Double/MarkdownViewer.Markdown.Heading6",
            "Double/MarkdownViewer.Markdown.Text",
            "Double/MarkdownViewer.Markdown.Text.LineSpacing",
            "Thickness/MarkdownViewer.Markdown.Blockquote.Margin",
            "Thickness/MarkdownViewer.Markdown.Blockquote.Padding",
            "Thickness/MarkdownViewer.Markdown.InlineCode.Margin",
            "Thickness/MarkdownViewer.Markdown.InlineCode.Padding",
            "Thickness/MarkdownViewer.Markdown.List.Margin",
            "Thickness/MarkdownViewer.Markdown.List.Text.Margin",
            "Thickness/MarkdownViewer.Markdown.ListMarker.Margin",
            "Thickness/MarkdownViewer.Markdown.Heading1",
            "Thickness/MarkdownViewer.Markdown.Heading2",
            "Thickness/MarkdownViewer.Markdown.Heading3",
            "Thickness/MarkdownViewer.Markdown.Heading4",
            "Thickness/MarkdownViewer.Markdown.Heading5",
            "Thickness/MarkdownViewer.Markdown.Heading6",
            "Thickness/MarkdownViewer.Markdown.Text.Margin",
            "Thickness/MarkdownViewer.Rule.Margin",
        ]);
    }


    /// <summary>
    /// Called to select proper scale factor for specific text scale factor aware resource.
    /// </summary>
    /// <param name="resourceKey">Key of resource.</param>
    /// <param name="value">Value of resource.</param>
    /// <param name="textScaleFactor">Text scale factor.</param>
    /// <returns>Selected scale factor for resource.</returns>
    protected virtual double OnSelectTextScaleFactorAwareResourceScaleFactor(object resourceKey, object value, double textScaleFactor)
    {
        return textScaleFactor;
    }


    // Called when application setting changed.
    void OnSettingChanged(object? sender, SettingChangedEventArgs e)
    {
        if (this.CheckAccess())
            this.OnSettingChanged(e);
        else
            Dispatcher.UIThread.Post(() => this.OnSettingChanged(e));
    }


    /// <summary>
    /// Called when application setting changed.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnSettingChanged(SettingChangedEventArgs e)
    {
        if (e.Key == SettingKeys.AcceptNonStableApplicationUpdate)
            _ = this.CheckForApplicationUpdateAsync();
        else if (e.Key == SettingKeys.ApplySystemTextScaleFactor)
            _ = this.UpdateTextScaleFactorAsync(CancellationToken.None);
        else if (e.Key == SettingKeys.Culture)
        {
            this.usageManager?.TrackEvent(UsageEvents.CultureChanged, UsageProperties.Culture, e.Value.ToString()!);
            _ = this.UpdateCultureInfoAsync(true);
        }
        else if (e.Key == SettingKeys.ShowProcessInfo)
        {
            if (!(bool)e.Value)
                this.processInfoHfUpdateToken = this.processInfoHfUpdateToken.DisposeAndReturnNull();
            else
                this.processInfoHfUpdateToken ??= this.processInfo?.RequestHighFrequencyUpdate();
        }
        else if (e.Key == SettingKeys.ThemeMode)
        {
            this.usageManager?.TrackEvent(UsageEvents.ThemeModeChanged, UsageProperties.ThemeMode, e.Value.ToString()!);
            if ((ThemeMode)e.Value == ThemeMode.System)
            {
                // ReSharper disable once AsyncVoidLambda
                Dispatcher.UIThread.Post(async () =>
                {
                    await this.UpdateSystemThemeModeAsync(false);
#pragma warning disable IL2026
                    this.UpdateStylesForThemeModeChange();
#pragma warning restore IL2026
                }, DispatcherPriority.Send);
            }
            else
            {
#pragma warning disable IL2026
                this.UpdateStylesForThemeModeChange();
#pragma warning restore IL2026
            }
        }
        if (this.settingsLoadingCounter <= 0)
        {
            if (this.autoSaveSettingsAction is not null)
                this.autoSaveSettingsAction.Reschedule(AutoSaveSettingsDelay);
            else
            {
                this.autoSaveSettingsAction = new(() => this.SaveSettingsAsync());
                this.autoSaveSettingsAction.Schedule(AutoSaveSettingsDelay);
            }
        }
    }


    /// <summary>
    /// Called when text scale factor changed.
    /// </summary>
    /// <param name="textScaleFactor">New scale factor of text.</param>
    /// <param name="cancellationToken"><see cref="CancellationToken"/> to cancel related actions.</param>
    protected virtual Task OnTextScaleFactorChangedAsync(double textScaleFactor, CancellationToken cancellationToken) => Task.CompletedTask;
    
    
    // Called when a TopLevel be ready.
    void OnTopLevelReady(TopLevel topLevel)
    {
        this.topLevelFontSizeBindingTokens[topLevel] = topLevel.BindToResource(Avalonia.Controls.Documents.TextElement.FontSizeProperty, "Double/Window.FontSize");
    }
    
    
    // Called when a TopLevel unloaded.
    void OnTopLevelUnloaded(TopLevel topLevel)
    {
        if (this.topLevelFontSizeBindingTokens.TryGetValue(topLevel, out var token))
        {
            token.Dispose();
            this.topLevelFontSizeBindingTokens.Remove(topLevel);
        }
    }


    /// <summary>
    /// Called when user trying to exit background mode.
    /// </summary>
    /// <returns>True if background mode has been exited successfully.</returns>
    protected virtual bool OnTryExitingBackgroundMode()
    { 
        if (this.LatestActiveWindow is not null)
        {
            // ReSharper disable InvokeAsExtensionMethod
            Controls.WindowExtensions.ActivateAndBringToFront(this.LatestActiveWindow);
            // ReSharper restore InvokeAsExtensionMethod
            return true;
        }
        return false;
    }


    /// <summary>
    /// Called to upgrade data in <see cref="PersistentState"/>.
    /// </summary>
    /// <param name="persistentState">Persistent state to upgrade.</param>
    /// <param name="oldVersion">Old version.</param>
    /// <param name="newVersion">New version.</param>
    protected virtual void OnUpgradePersistentState(ISettings persistentState, int oldVersion, int newVersion)
    { }


    /// <summary>
    /// Called to upgrade data in <see cref="Settings"/>.
    /// </summary>
    /// <param name="settings">Persistent state to upgrade.</param>
    /// <param name="oldVersion">Old version.</param>
    /// <param name="newVersion">New version.</param>
    protected virtual void OnUpgradeSettings(ISettings settings, int oldVersion, int newVersion)
    { }
    
    
    // Called when property of the usage manager changed.
    void OnUsageManagerPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IUsageManager.IsEnabled) && this.usageManager?.IsEnabled == true)
        {
            this.TrackLaunchedEvent();
            this.usageManager.TrackMetric(UsageMetrics.MainWindowCount, this.mainWindows.Count);
        }
    }


    /// <summary>
    /// Called when entering user interactive mode.
    /// </summary>
    protected virtual void OnUserInteractionStarted()
    { 
        this.performFullGCAction?.Cancel();
    }


    /// <summary>
    /// Called when leaving user interactive mode.
    /// </summary>
    protected virtual void OnUserInteractionStopped()
    { 
        this.flushUsageDataAction?.Execute();
        this.PerformGC(GCCollectionMode.Optimized);
        var delay = this.Configuration.GetValueOrDefault(ConfigurationKeys.DelayToPerformFullGCWhenUserInteractionStopped);
        if (delay >= 0)
            this.performFullGCAction?.Schedule(delay);
    }


    /// <summary>
    /// Called to validate whether the data inside the specific directory is valid for application data import or not.
    /// </summary>
    /// <param name="directory">Path of directory to import application data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task of validation. The result will be True if the data inside the directory is valid.</returns>
    protected virtual Task<bool> OnValidateApplicationDataImportAsync(string directory, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            // check state
            cancellationToken.ThrowIfCancellationRequested();
            
            // check directory
            if (!directory.IsValidFilePath())
            {
                this.Logger.LogError("Invalid directory to import application data: {path}", directory);
                return false;
            }
            try
            {
                if (!System.IO.Directory.Exists(directory))
                {
                    this.Logger.LogError("Directory not found to import application data: {path}", directory);
                    return false;
                }
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Failed to check directory to import application data");
                return false;
            }
            
            // check settings
            var baseSettingsPath = Platform.IsNotMacOS
                ? directory
                : Path.Combine(directory, "Contents", "MacOS");
            if (!Global.RunOrDefault(() => System.IO.File.Exists(Path.Combine(baseSettingsPath, SettingsFileName))))
            {
                this.Logger.LogWarning("Settings not found in directory to import application data: {path}", directory);
                return false;
            }
            if (!Global.RunOrDefault(() => System.IO.File.Exists(Path.Combine(baseSettingsPath, PersistentStateFileName))))
            {
                this.Logger.LogWarning("Persistent state not found in directory to import application data: {path}", directory);
                return false;
            }

            // complete
            return true;
        }, cancellationToken);


    /// <summary>
    /// Called when window closed.
    /// </summary>
    /// <param name="window">Closed window.</param>
    protected virtual void OnWindowClosed(Avalonia.Controls.Window window)
    {
        // detach from window
        if (this.windowObserverTokens.Remove(window, out var tokens))
        {
            foreach (var token in tokens)
                token.Dispose();
        }

        // update property
        if (this.LatestActiveWindow == window)
        {
            this.LatestActiveWindow = null;
            this.OnPropertyChanged(nameof(LatestActiveWindow));
            this.stopUserInteractionAction?.Reschedule(this.Configuration.GetValueOrDefault(ConfigurationKeys.UserInteractionTimeout));
        }

        // enter background mode or shut down
        if (this.windows.IsEmpty())
        {
            this.deactivateAction?.Execute();
            if (!this.EnterBackgroundMode() && this.mainWindowHolders.IsEmpty() && !this.isCriticalShutdownStarted)
            {
                this.Logger.LogWarning("All windows were closed, start shutting down");
                if (this.IsShutdownStarted)
                    this.Shutdown(0, this.ShutdownReason); // 2nd trigger: resume the deferred shutdown with its captured reason
                else
                    this.Shutdown();
            }
        }
    }


    /// <summary>
    /// Called when window opened.
    /// </summary>
    /// <param name="window">Opened window.</param>
    protected virtual void OnWindowOpened(Avalonia.Controls.Window window)
    {
        // setup window
        if (Platform.IsWindows)
        {
            this.AttachWndProc(window);
            this.ApplyThemeModeOnWindows(window);
        }

        // attach to window
        var tokens = new List<IDisposable>
        {
            window.GetObservable(WindowBase.IsActiveProperty).Subscribe(isActive =>
            {
                if (isActive)
                {
                    if (this.LatestActiveWindow != window)
                    {
                        this.LatestActiveWindow = window;
                        this.OnPropertyChanged(nameof(LatestActiveWindow));
                    }
                    this.stopUserInteractionAction?.Cancel();
                    this.Activate();
                    if (!this.IsUserInteractive && this.IsActive)
                    {
                        this.Logger.LogWarning("Enter user interactive mode");
                        this.IsUserInteractive = true;
                        this.OnPropertyChanged(nameof(IsUserInteractive));
                        this.OnUserInteractionStarted();
                    }
                }
                else
                {
                    this.deactivateAction?.Schedule(DeactivationDelay);
                    this.stopUserInteractionAction?.Reschedule(this.Configuration.GetValueOrDefault(ConfigurationKeys.UserInteractionTimeout));
                }
            }),
        };
        this.windowObserverTokens.Add(window, tokens);

        // update latest active window
        if (window is MainWindow mainWindow && this.mainWindowHolders.ContainsKey(mainWindow))
        {
            // add main window to active list
            if (!this.activeMainWindowList.Contains(mainWindow))
            {
                this.activeMainWindowList.Add(mainWindow);
                if (this.activeMainWindowList.Count == 1)
                    this.OnPropertyChanged(nameof(LatestActiveMainWindow));
            }

            // make it as latest active window
            if (this.LatestActiveWindow is null)
            {
                this.LatestActiveWindow = window;
                this.OnPropertyChanged(nameof(LatestActiveWindow));
            }
        }

        // exit background mode
        this.ExitBackgroundMode();
    }
    
    
    /// <summary>
    /// Open the stream of application icon.
    /// </summary>
    /// <returns>Stream of application icon.</returns>
    internal protected virtual Stream OpenApplicationIconStream()
    {
        var assembly = Assembly.GetEntryAssembly().AsNonNull();
        var uri = new Uri($"avares://{assembly.GetName().Name}/{this.Name}.ico");
        if (AssetLoader.Exists(uri))
            return AssetLoader.Open(uri);
        uri = new Uri($"avares://{assembly.GetName().Name}/AppIcon.ico");
        if (AssetLoader.Exists(uri))
            return AssetLoader.Open(uri);
        throw new NotImplementedException("Cannot open stream of application icon.");
    }


    /// <summary>
    /// Get URIs of application package manifest.
    /// </summary>
    public virtual IEnumerable<Uri> PackageManifestUris { get; } = [];


    /// <inheritdoc/>
    [ThreadSafe]
    public ApplicationPackageType PackageType => AppPackageType;


    // Parse arguments to launch options.
    static IDictionary<string, object> ParseArguments(string[] args, ArgumentsParser? argsParser = null)
    {
        var launchOptions = new Dictionary<string, object>();
        var argCount = args.Length;
        for (var index = 0; index < argCount;)
        {
            var consumedArgsCount = argsParser?.Invoke(args, index, launchOptions) ?? 0;
            if (consumedArgsCount >= 1)
                index += consumedArgsCount;
            else
            {
                var arg = args[index];
                switch (arg)
                {
                    case CleanModeArgument:
                        launchOptions[LaunchOptionKeys.IsCleanModeRequested] = true;
                        ++index;
                        break;
                    case DebugArgument:
                        launchOptions[LaunchOptionKeys.IsDebugModeRequested] = true;
                        ++index;
                        break;
                    case ImportAppDataArgument:
                        if (index + 1 >= args.Length)
                        {
                            LogToConsole("No directory specified to import app data");
                            ++index;
                        }
                        else
                        {
                            index += 2;
                            var directory = args[index - 1].Let(it =>
                                it.Length > 0 && it[^1] == Path.DirectorySeparatorChar
                                    ? it[..^1]
                                    : it);
                            if (!string.IsNullOrWhiteSpace(directory) && directory.IsValidFilePath() && !PathEqualityComparer.Default.Equals(directory, AppDataDirectoryPath))
                                launchOptions[LaunchOptionKeys.DirectoryToImportAppData] = directory;
                            else
                                LogToConsole($"Invalid directory to import app data: {directory}");
                        }
                        break;
                    case RestartedBySystemArgument:
                        launchOptions[LaunchOptionKeys.IsRestartedBySystem] = true;
                        ++index;
                        break;
                    case RestoreMainWindowsArgument:
                        launchOptions[LaunchOptionKeys.IsRestoringMainWindowsRequested] = true;
                        ++index;
                        break;
                    case ScreenScaleFactorArgument:
                        if (index + 1 >= args.Length)
                        {
                            LogToConsole("No screen scale factor specified");
                            ++index;
                            break;
                        }
                        index += 2;
                        if (!double.TryParse(args[index - 1], CultureInfo.GetCultureInfo("en-US"), out var screenScaleFactor))
                            LogToConsole($"Invalid screen scale factor: {args[index - 1]}");
                        else if (!double.IsFinite(screenScaleFactor) || screenScaleFactor <= 0.0)
                            LogToConsole($"Invalid screen scale factor: {screenScaleFactor}");
                        else
                            launchOptions[LaunchOptionKeys.ScreenScaleFactor] = screenScaleFactor;
                        break;
                    case TestingArgument:
                        launchOptions[LaunchOptionKeys.IsTestingModeRequested] = true;
                        ++index;
                        break;
                    default:
                        LogToConsole($"Unknown argument: {arg}");
                        ++index;
                        break;
                }
            }
        }
        return ImmutableDictionary.CreateRange(launchOptions);
    }


    /// <inheritdoc/>
    public void PerformGC(GCCollectionMode collectionMode = GCCollectionMode.Default)
    { 
        this.Logger.LogWarning("Perform GC with mode {mode}", collectionMode);
        var startTimestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
        switch (collectionMode)
        {
#if NET7_0_OR_GREATER
            case GCCollectionMode.Aggressive:
#endif
            case GCCollectionMode.Forced:
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                break;
            case GCCollectionMode.Optimized:
                GC.Collect(Math.Min(1, GC.MaxGeneration), GCCollectionMode.Optimized, false);
                break;
            default:
                GC.Collect(Math.Min(1, GC.MaxGeneration), GCCollectionMode.Default, true);
                break;
        }
        if (startTimestamp != 0)
            this.Logger.LogTrace("[Performance] Took {time} ms to perform GC with mode {mode}", (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds, collectionMode);
    }


    /// <summary>
    /// Get persistent state of application.
    /// </summary>
    [ThreadSafe]
    public override ISettings PersistentState => this.persistentState ?? throw new InvalidOperationException("Application is not initialized yet.");


    /// <summary>
    /// Get version of <see cref="PersistentState"/>.
    /// </summary>
    [ThreadSafe]
    protected virtual int PersistentStateVersion => 1;


    /// <inheritdoc/>
    [ThreadSafe]
    public Version? PreviousVersion { get; private set; }


    /// <inheritdoc/>
    public abstract DocumentSource? PrivacyPolicy { get; }


    /// <inheritdoc/>
    public abstract Version? PrivacyPolicyVersion { get; }


    /// <summary>
    /// Product ID of Pro-version.
    /// </summary>
    [ThreadSafe]
    internal protected virtual string? ProVersionProductId => null;


    /// <summary>
    /// Get information of current process.
    /// </summary>
    [ThreadSafe]
    public ProcessInfo ProcessInfo => this.processInfo ?? throw new InvalidOperationException("Application is not initialized yet.");


    /// <inheritdoc/>
    public IProductManager ProductManager => this.productManager ?? throw new InvalidOperationException("Application is not initialized yet.");


    /// <summary>
    /// Get type of implementation of <see cref="IProductManager"/>.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties)]
    // ReSharper disable UnassignedGetOnlyAutoProperty
    protected virtual Type? ProductManagerImplType { get; }
    // ReSharper restore UnassignedGetOnlyAutoProperty


    /// <inheritdoc/>
    public void PurchaseProVersion(Avalonia.Controls.Window? window)
    {
        this.VerifyAccess();
        var productId = this.ProVersionProductId;
        if (productId is not null)
            this.ProductManager.PurchaseProduct(productId, window);
    }


    /// <inheritdoc/>
    public IList<MainWindow> RecentlyActiveMainWindows { get; }


    /// <summary>
    /// Get type of application releasing.
    /// </summary>
    [ThreadSafe]
    public virtual ApplicationReleasingType ReleasingType => ApplicationReleasingType.Development;


    // Remove custom resource.
    void RemoveCustomResource(IResourceProvider resource)
    {
        this.VerifyAccess();
        this.Resources.MergedDictionaries.Remove(resource);
    }


    // Remove custom style.
    void RemoveCustomStyle(IStyle style)
    {
        this.VerifyAccess();
        this.Styles.Remove(style);
    }


    /// <summary>
    /// Request restoring main windows when launching application.
    /// </summary>
    /// <returns>True if request has been accepted.</returns>
    protected bool RequestRestoringMainWindows()
    {
        this.VerifyAccess();
        if (!this.canRequestRestoringMainWindows)
            return false;
        if (this.IsRestoringMainWindowsRequested)
            return true;
        this.Logger.LogWarning("Restoring main windows has been requested");
        this.IsRestoringMainWindowsRequested = true;
        return true;
    }


    /// <summary>
    /// Restart application and restore main windows.
    /// </summary>
    /// <returns>True if restarting has been accepted.</returns>
    public bool Restart() =>
        this.Restart(this.IsRunningAsAdministrator);


    /// <summary>
    /// Restart application and restore main windows.
    /// </summary>
    /// <param name="asAdministrator">True to restart application as Administrator/Superuser.</param>
    /// <returns>True if restarting has been accepted.</returns>
    public bool Restart(bool asAdministrator)
    {
        var argsBuilder = this.CreateApplicationArgsBuilder();
        argsBuilder.RestoringMainWindows = true;
        return this.Restart(argsBuilder, asAdministrator);
    }


    /// <summary>
    /// Restart application.
    /// </summary>
    /// <param name="argsBuilder">Builder to build arguments to restart.</param>
    /// <returns>True if restarting has been accepted.</returns>
    public bool Restart(ApplicationArgsBuilder argsBuilder) =>
        this.Restart(argsBuilder, this.IsRunningAsAdministrator);


    /// <inheritdoc/>
    public bool Restart(ApplicationArgsBuilder argsBuilder, bool asAdministrator, ApplicationShutdownReason reason = ApplicationShutdownReason.None)
    {
        // check state
        this.VerifyAccess();
        if (this.isRestartRequested)
        {
            if (argsBuilder.Equals(this.restartArgs))
            {
                this.isRestartAsAdminRequested |= asAdministrator;
                return true;
            }
            this.Logger.LogError("Cannot restart with different arguments");
            return false;
        }

        // update state
        this.Logger.LogWarning("Request restarting");
        this.isRestartRequested = true;
        this.isRestartAsAdminRequested = asAdministrator;
        this.restartArgs = argsBuilder.Clone();

        // shutdown to restart
        this.Shutdown(0, reason);
        return true;
    }


    /// <inheritdoc/>
    public Task<bool> RestartMainWindowAsync(MainWindow mainWindow)
    {
        // check state
        this.VerifyAccess();
        if (this.IsShutdownStarted)
        {
            this.Logger.LogWarning("Cannot restart main window when shutting down");
            return Task.FromResult(false);
        }
        if (!this.mainWindowHolders.TryGetValue(mainWindow, out var mainWindowHolder))
        {
            this.Logger.LogError("Unknown main window to restart");
            return Task.FromResult(false);
        }
        if (mainWindowHolder.IsRestartingRequested)
            return Task.FromResult(true);

        // restart
        this.Logger.LogWarning("Request restarting main window");
        mainWindowHolder.IsRestartingRequested = true;
        this.SynchronizationContext.Post(() =>
        {
            if (!mainWindow.IsClosed)
                mainWindow.Close();
        });
        return Task.FromResult(true);
    }


    /// <inheritdoc/>
    public Task<bool> RestartRootWindowsAsync()
    {
        // check state
        this.VerifyAccess();
        if (this.IsShutdownStarted)
        {
            this.Logger.LogWarning("Cannot restart main windows when shutting down");
            return Task.FromResult(false);
        }
        if (this.windows.IsEmpty())
        {
            this.Logger.LogWarning("No root window to restart");
            return Task.FromResult(false);
        }
        if (this.isRestartingRootWindowsRequested)
            return Task.FromResult(true);

        // restart
        this.Logger.LogWarning("Request restarting all {count} main window(s)", this.mainWindowHolders.Count);
        this.isRestartingRootWindowsRequested = true;
        foreach (var window in this.windows)
        {
            if (window.Parent is not null)
                continue;
            if (window is MainWindow mainWindow && this.mainWindowHolders.TryGetValue(mainWindow, out var mainWindowHolder))
                mainWindowHolder.IsRestartingRequested = true;
        }
        var taskCompletionSource = new TaskCompletionSource<bool>();
        this.SynchronizationContext.Post(() =>
        {
            foreach (var window in this.windows.ToArray())
            {
                if (window == this.selfTestingWindow)
                    continue;
                if (window is not Controls.Window csWindow)
                    Global.RunWithoutError(window.Close);
                else if (!csWindow.IsClosed)
                    csWindow.Close();
            }
            if (this.mainWindowHolders.IsEmpty())
                this.isRestartingRootWindowsRequested = false;
            taskCompletionSource.SetResult(true);
        });
        return taskCompletionSource.Task;
    }
    
    
    /// <summary>
    /// Check whether main windows should be restored after system reboot.
    /// </summary>
    protected virtual bool RestoreMainWindowsAfterSystemReboot => false;


    // Restore specific settings file from its backup.
    static bool RestoreSettingsFileFromBackup(string filePath)
    {
        try
        {
            var backupFilePath = $"{filePath}.backup";
            if (System.IO.File.Exists(backupFilePath))
                System.IO.File.Copy(backupFilePath, filePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            LogToConsole($"Failed to restore file. {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }


    /// <inheritdoc/>
    [ThreadSafe]
    public override string RootPrivateDirectoryPath => AppDataDirectoryPath ?? throw new InvalidOperationException("Application is not initialized yet.");


    // Save configuration.
    async Task SaveConfigurationAsync(bool isCritical = false)
    {
        // check state
        if (this.configuration is not ConfigurationImpl config)
            return;
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip saving configuration in clean mode");
            return;
        }

        // save
        try
        {
            if (isCritical)
            {
                this.Logger.LogWarning("Start saving configuration for critical reason");
                config.Save(this.configurationFilePath, keepUnknownKeys: true);
            }
            else
            {
                this.Logger.LogDebug("Start saving configuration");
                await config.SaveAsync(this.configurationFilePath, keepUnknownKeys: true);
            }
            this.Logger.LogDebug("Complete saving configuration");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to save configuration to '{configurationFilePath}'", this.configurationFilePath);
        }
    }
    
    
    /// <summary>
    /// Save <see cref="InitSettings"/> to file.
    /// </summary>
    /// <returns>Task of saving.</returns>
    internal async Task SaveInitSettingsAsync(bool isCritical = false)
    {
        // check state
        this.VerifyAccess();
        if (this.settings is null)
            return;
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip saving initial settings in clean mode");
            return;
        }

        // save
        try
        {
            if (isCritical)
            {
                this.Logger.LogWarning("Start saving initial settings for critical reason");
                InitSettingsInstance!.Save(InitSettingsFilePath!, keepUnknownKeys: true);
            }
            else
            {
                this.Logger.LogDebug("Start saving initial settings");
                await InitSettingsInstance!.SaveAsync(InitSettingsFilePath!, keepUnknownKeys: true);
            }
            this.Logger.LogDebug("Complete saving initial settings");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to save initial settings to '{filePath}'", InitSettingsFilePath);
        }
    }


    /// <inheritdoc/>
    public async Task SavePersistentStateAsync(bool isCritical = false)
    {
        // check state
        this.VerifyAccess();
        if (this.persistentState is null)
            return;
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip saving persistent state in clean mode");
            return;
        }
        
        // cancel auto saving
        this.autoSavePersistentStateAction?.Cancel();

        // save
        try
        {
            if (isCritical)
            {
                this.Logger.LogWarning("Start saving persistent state for critical reason");
                this.persistentState.Save(this.persistentStateFilePath, keepUnknownKeys: true);
            }
            else
            {
                this.Logger.LogDebug("Start saving persistent state");
                await this.persistentState.SaveAsync(this.persistentStateFilePath, keepUnknownKeys: true);
            }
            this.Logger.LogDebug("Complete saving persistent state");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to save persistent state to '{persistentStateFilePath}'", this.persistentStateFilePath);
        }
    }


    /// <inheritdoc/>
    public async Task SaveSettingsAsync(bool isCritical = false)
    {
        // check state
        this.VerifyAccess();
        if (this.settings is null)
            return;
        if (this.IsCleanMode)
        {
            this.Logger.LogWarning("Skip saving settings in clean mode");
            return;
        }
        
        // cancel pending auto save
        this.autoSaveSettingsAction?.Cancel();

        // save
        try
        {
            if (isCritical)
            {
                this.Logger.LogWarning("Start saving settings for critical reason");
                this.settings.Save(SettingsFilePath!, keepUnknownKeys: true);
            }
            else
            {
                this.Logger.LogDebug("Start saving settings");
                await this.settings.SaveAsync(SettingsFilePath!, keepUnknownKeys: true);
            }
            this.Logger.LogDebug("Complete saving settings");
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to save settings to '{settingsFilePath}'", SettingsFilePath);
        }
    }


    /// <summary>
    /// Get type of implementation of <see cref="IScriptManager"/>.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicMethods)]
    // ReSharper disable UnassignedGetOnlyAutoProperty
    protected virtual Type? ScriptManagerImplType { get; }
    // ReSharper restore UnassignedGetOnlyAutoProperty


    // Select current theme mode.
    ThemeMode SelectCurrentThemeMode() => this.Settings.GetValueOrDefault(SettingKeys.ThemeMode).Let(it => it == ThemeMode.System ? this.systemThemeMode : it);


    // Try sending arguments to multi-instances server.
    bool SendArgumentsToMultiInstancesServer(string[] args)
    {
        try
        {
            // connect
            this.Logger.LogWarning("Try connect to multi-instances server");
            using var clientStream = new NamedPipeClientStream(".", this.multiInstancesServerStreamName, PipeDirection.Out);
            clientStream.Connect(500);
            
            // skip if the application is restarted by system
            if (this.LaunchOptions.TryGetValue(LaunchOptionKeys.IsRestartedBySystem, out bool isRestartedBySystem) && isRestartedBySystem)
            {
                this.Logger.LogWarning("Connected to multi-instances server, skip because the application is restarted by system");
                return true;
            }

            // send arguments
            this.Logger.LogWarning("Send application arguments to multi-instances server");
            using var writer = new BinaryWriter(clientStream);
            writer.Write(args.Length);
            foreach (var arg in args)
                writer.Write(arg);
            return true;
        }
        catch (TimeoutException)
        {
            this.Logger.LogWarning("Unable to connect to multi-instances server");
            return false;
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Unable to send application arguments to multi-instances server");
            return false;
        }
    }


    /// <summary>
    /// Get application settings.
    /// </summary>
    [ThreadSafe]
    public override ISettings Settings => this.settings ?? throw new InvalidOperationException("Application is not initialized yet.");


    /// <summary>
    /// Get version of <see cref="Settings"/>.
    /// </summary>
    [ThreadSafe]
    protected virtual int SettingsVersion => 2;


    // Setup file target for log output.
    void SetupLogFileTarget(LoggingConfiguration config)
    {
        // create target
        var fileTarget = new NLog.Targets.FileTarget("file")
        {
            ArchiveAboveSize = 10L << 20, // 10 MB per log file
            ArchiveFileName = Path.Combine(this.RootPrivateDirectoryPath, "Log", "log.txt"),
            ArchiveSuffixFormat = "{0:00}",
            FileName = Path.Combine(this.RootPrivateDirectoryPath, "Log", "log.txt"),
            // ReSharper disable StringLiteralTypo
            Layout = "${longdate} ${pad:padding=-5:inner=${processid}} ${pad:padding=-4:inner=${threadid}} ${pad:padding=-5:inner=${level:uppercase=true}} ${logger:shortName=true}: ${message} ${exception:format=tostring}",
            // ReSharper restore StringLiteralTypo
            MaxArchiveFiles = 10,
        };
        
        // setup rule
        var rule = new LoggingRule("logToFile").Also(rule =>
        {
            rule.LoggerNamePattern = "*";
            rule.SetLoggingLevels(NLog.LogLevel.Trace, NLog.LogLevel.Error);
            rule.Targets.Add(fileTarget);
        });
        config.AddTarget(fileTarget);
        config.LoggingRules.Add(rule);
        
        // update loggers
        LogManager.ReconfigExistingLoggers();
    }


    // Setup network target for log output.
    void SetupLogNetworkTarget(LoggingConfiguration config, int port)
    {
        // create target
        var target = config.AllTargets.FirstOrDefault(it => it.Name == "outputToLocalhost") as NLog.Targets.NetworkTarget;
        target ??= new NLog.Targets.NetworkTarget("outputToLocalhost")
        {
            Layout = new NLog.Layouts.Log4JXmlEventLayout(),
            NewLine = true,
        };
        config.RemoveTarget("outputToLocalhost");
        target.Address = new NLog.Layouts.SimpleLayout($"tcp://127.0.0.1:{port}");
        config.AddTarget(target);
        this.Logger.LogWarning("Set log output target to tcp://127.0.0.1:{port}", port);

        // setup rule
        config.RemoveRuleByName("outputToLocalhost");
        config.LoggingRules.Add(new LoggingRule().Also(it =>
        {
            it.EnableLoggingForLevels(NLog.LogLevel.Trace, NLog.LogLevel.Fatal);
            it.LoggerNamePattern = "*";
            it.RuleName = "outputToLocalhost";
            it.Targets.Add(target);
        }));

        // update loggers
        LogManager.ReconfigExistingLoggers();
    }


    // Setup the directory to store data of application inside the directory of current user, and create the directory if it doesn't exist.
    static string SetupUserApplicationDataDirectory(string rootDirectoryPath, string[] parentDirectoryNames, string fallbackDirectoryPath)
    {
        // check root directory
        if (string.IsNullOrEmpty(rootDirectoryPath))
        {
            LogToConsole($"Unable to get the root directory of application data directory, fall back to '{fallbackDirectoryPath}'");
            return fallbackDirectoryPath;
        }

        // get name of application
        var appName = Assembly.GetEntryAssembly()?.GetName().Name;
        if (string.IsNullOrEmpty(appName))
        {
            LogToConsole($"Unable to get the name of entry assembly to select application data directory, fall back to '{fallbackDirectoryPath}'");
            return fallbackDirectoryPath;
        }

        // build path of application data directory, lower-case name is used on Linux by convention
        string[] pathComponents = [rootDirectoryPath, ..parentDirectoryNames, Platform.IsLinux ? appName.ToLowerInvariant() : appName];
        var directory = Path.Combine(pathComponents);

        // use dedicated directory for source build to keep the data of installed application untouched
        if (IsRunningFromSourceBuild)
            directory += Platform.IsLinux ? "-debug" : "-Debug";

        // create application data directory
        if (!System.IO.Directory.Exists(directory))
        {
            try
            {
                LogToConsole($"Create application data directory '{directory}'");
                System.IO.Directory.CreateDirectory(directory);
            }
            catch (Exception ex)
            {
                LogToConsole($"Failed to create application data directory '{directory}'. {ex.GetType().Name}: {ex.Message}");
            }
        }
        return directory;
    }


    // Setup all working directories needed by the application
    [MemberNotNull(nameof(AppDataDirectoryPath), nameof(InitSettingsFilePath), nameof(SettingsFilePath))]
    static void SetupWorkingDirectories()
    {
        // get directory of application
        var appContextBaseDirectory = AppContext.BaseDirectory.Let(path => path.EndsWith(Path.DirectorySeparatorChar) ? path[..^1] : path);

        // select directory for application data
        if (Platform.IsWindows)
        {
            AppDataDirectoryPath = AppInstallationMode switch
            {
                ApplicationInstallationMode.PackageManager => SetupUserApplicationDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ["Carina Studio"], appContextBaseDirectory),
                _ => appContextBaseDirectory
            };
        }
        else if (Platform.IsMacOS)
            AppDataDirectoryPath = SetupUserApplicationDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ["Library", "Application Support", "Carina Studio"], appContextBaseDirectory);
        else if (Platform.IsLinux)
        {
            AppDataDirectoryPath = AppInstallationMode switch
            {
                ApplicationInstallationMode.PackageManager => SetupUserApplicationDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ["carina-studio"], appContextBaseDirectory),
                _ => appContextBaseDirectory
            };
        }
        else
        {
            LogToConsole("Unrecognised operation systems");
            AppDataDirectoryPath = appContextBaseDirectory;
        }

        // select files of settings
        InitSettingsFilePath = Path.Combine(AppDataDirectoryPath, InitSettingsFileName);
        SettingsFilePath = Path.Combine(AppDataDirectoryPath, SettingsFileName);
    }


    /// <inheritdoc/>
    public async Task ShowApplicationInfoDialogAsync(Avalonia.Controls.Window? owner)
    {
        // wait for current dialog
        this.VerifyAccess();
        if (this.appInfoDialog is not null
            && this.appInfoDialog.Activate())
        {
            await this.appInfoDialog.WaitForClosingDialogAsync();
            return;
        }

        // show dialog
        using var appInfo = this.CreateApplicationInfoViewModel();
        this.appInfoDialog = new(appInfo);
        try
        {
            await this.appInfoDialog.ShowDialog(owner);
        }
        finally
        {
            this.appInfoDialog = null;
        }
    }


    /// <inheritdoc/>
    public abstract Task ShowApplicationOptionsDialogAsync(Avalonia.Controls.Window? owner, string? section = null);


    // Show application update dialog.
    async Task<bool> ShowAppUpdateDialogAsync(Avalonia.Controls.Window? owner, bool checkAppUpdateWhenOpening)
    {
        // wait for current dialog
        ApplicationUpdateDialogResult result;
        if (this.appUpdateDialog is not null
            && this.appUpdateDialog.Activate())
        {
            result = await this.appUpdateDialog.WaitForClosingDialogAsync();
            return (result == ApplicationUpdateDialogResult.ShutdownNeeded);
        }

        // check for update
        using var appUpdater = this.CreateApplicationUpdaterViewModel(); 
        this.appUpdateDialog = new(appUpdater) 
        {
            CheckForUpdateWhenShowing = checkAppUpdateWhenOpening
        };
        try
        {
            result = await this.appUpdateDialog.ShowDialog(owner);
        }
        finally
        {
            this.appUpdateDialog = null;
        }

		// shutdown to update
		if (result == ApplicationUpdateDialogResult.ShutdownNeeded)
		{
            this.Logger.LogWarning("Shut down to update application");
            this.Shutdown(300, ApplicationShutdownReason.UpdatingApplication); // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
            return true;
		}
        return false;
    }


    /// <summary>
    /// Show main window asynchronously.
    /// </summary>
    /// <returns>Task of showing main window.</returns>
    [RequiresUnreferencedCode("")]
    public Task<bool> ShowMainWindowAsync() =>
        this.ShowMainWindowAsync(null, null);


    /// <inheritdoc/>
    [RequiresUnreferencedCode("")]
    public Task<bool> ShowMainWindowAsync(Action<MainWindow>? windowCreatedAction) => 
        this.ShowMainWindowAsync(null, windowCreatedAction);


    // Create and show main window.
    [RequiresUnreferencedCode("Get internal state from Avalonia.")]
    async Task<bool> ShowMainWindowAsync(ViewModel? viewModel, Action<MainWindow>? windowCreatedAction)
    {
        // check state
        this.VerifyAccess();
        if (this.isShutdownStarted)
        {
            this.Logger.LogError("Cannot show main window when shutting down");
            return false;
        }
        var mainWindowCount = this.mainWindows.Count;
        if (mainWindowCount > 0 && !this.AllowMultipleMainWindows)
        {
            this.Logger.LogError("Multiple main windows are not allowed");
            if (viewModel is not null)
                _ = this.OnDisposeMainWindowViewModelAsync(viewModel);
            return false;
        }

        // update message on splash window
        this.UpdateSplashWindowMessage(this.GetStringNonNull("SplashWindow.ShowingMainWindow"));
        if (this.splashWindow is not null)
        {
            if (!double.IsNaN(this.splashWindow.Progress) && this.splashWindow.Progress < 0.99)
                this.splashWindow.Progress = 1.0;
            await this.splashWindow.WaitForAnimationAsync();
        }

        // update styles and culture
        if (mainWindowCount == 0)
            this.UpdateStyles();

        // create view-model
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
        if (viewModel is null)
        {
            viewModel = this.OnCreateMainWindowViewModel(null);
            if (timestamp != 0)
                this.Logger.LogTrace("[Performance] Took {time} ms to create view-model of main window", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }

        // create and show window later if restarting main windows
        if (this.isRestartingRootWindowsRequested)
        {
            this.Logger.LogWarning("Show main window later after closing all main windows");
            this.pendingMainWindowHolders.Add(new MainWindowHolder(viewModel, null, windowCreatedAction));
            return true;
        }

        // create main window
        timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
        var mainWindow = this.OnCreateMainWindow();
        if (mainWindowCount != this.mainWindows.Count)
        {
            viewModel.Dispose();
            throw new InternalStateCorruptedException("Nested main window showing found.");
        }
        if (timestamp != 0)
            this.Logger.LogTrace("[Performance] Took {time} ms to create main window", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);

        // attach to main window
        var mainWindowHolder = new MainWindowHolder(viewModel, mainWindow, windowCreatedAction);
        this.mainWindowHolders[mainWindow] = mainWindowHolder;
        this.mainWindows.Add(mainWindow);
        this.windows.Add(mainWindow);
        if (Platform.IsWindows)
            this.UpdateWindowsCloakingEventHook();
        mainWindow.Closed += this.mainWindowClosedHandler ?? new EventHandler((sender, e) =>
        {
            if (sender is MainWindow mainWindow)
                _ = this.OnMainWindowClosedAsync(mainWindow);
        }).Also(it => this.mainWindowClosedHandler = it);
        mainWindow.Opened += this.mainWindowOpenedHandler ?? new EventHandler((sender, _) =>
        {
            if (sender is MainWindow mainWindow)
                this.OnMainWindowOpened(mainWindow, viewModel);
        }).Also(it => this.mainWindowOpenedHandler = it);
        mainWindow.GetObservable(WindowBase.IsActiveProperty).Subscribe(new Observer<bool>(value =>
        {
            this.OnMainWindowActivationChanged(mainWindow, value);
        }));

        this.Logger.LogDebug("Show main window {id:x8}, {count} created", mainWindow.GetHashCode(), this.mainWindows.Count);

        // show main window
        await this.ShowMainWindowAsync(mainWindowHolder);
        return true;
    }


    // Show given main window.
    async Task ShowMainWindowAsync(MainWindowHolder mainWindowHolder)
    {
        if (mainWindowHolder.Window is null)
        {
            this.Logger.LogError("No main window instance created to show");
            return;
        }
        if (this.splashWindow is not null)
        {
            var duration = (long)Stopwatch.GetElapsedTime(this.splashWindowShownTimestamp).TotalMilliseconds;
            var minDuration = Math.Max(0, this.Configuration.GetValueOrDefault(ConfigurationKeys.MinSplashWindowDuration));
            this.Logger.LogTrace("[Performance] Took {duration} ms between showing splash window and main window", duration);
            var delay = minDuration - duration;
            if (delay > 0)
            {
                this.Logger.LogDebug("Delay for showing splash window");
                await Task.Delay((int)delay);
            }
        }
        Dispatcher.UIThread.Let(dispatcher =>
        {
            // [Workaround] sync culture back to system because it may be reset
            dispatcher.Post(() =>
            {
                CultureInfo.CurrentCulture = this.cultureInfo;
                CultureInfo.CurrentUICulture = this.cultureInfo;
                CultureInfo.DefaultThreadCurrentCulture = this.cultureInfo;
                CultureInfo.DefaultThreadCurrentUICulture = this.cultureInfo;
            });
            
            // setup data context
            dispatcher.Post(() =>
            {
                if (!mainWindowHolder.Window.IsClosed)
                {
                    var startTimestamp = Stopwatch.GetTimestamp();
                    mainWindowHolder.Window.DataContext = mainWindowHolder.ViewModel;
                    this.Logger.LogTrace("[Performance] Took {duration} ms to set view-model to main window {id:x8}", (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds, mainWindowHolder.Window.GetHashCode());
                }
            });
            
            // notify window created
            dispatcher.Post(() =>
            {
                if (mainWindowHolder.WindowCreatedAction is not null)
                {
                    mainWindowHolder.WindowCreatedAction(mainWindowHolder.Window);
                    mainWindowHolder.WindowCreatedAction = null;
                }
            });
            
            // show window
            dispatcher.Post(() =>
            {
                if (!mainWindowHolder.Window.IsClosed)
                {
                    this.Logger.LogTrace("Show main window {id:x8}", mainWindowHolder.Window.GetHashCode());
                    var startTimestamp = Stopwatch.GetTimestamp();
                    mainWindowHolder.Window.Show();
                    this.Logger.LogTrace("[Performance] Took {duration} ms to show main window {id:x8}", (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds, mainWindowHolder.Window.GetHashCode());
                }
            });
            
            // close splash window and stop tracing
            dispatcher.Post(() =>
            {
                this.splashWindow = this.splashWindow?.Let(it =>
                {
                    it.Close();
                    return (SplashWindowImpl?)null;
                });
                this.launchTracingToken = this.launchTracingToken.DisposeAndReturnNull();
            }, DispatcherPriority.Background);
        });
    }


    /// <summary>
    /// Open the window for self testing.
    /// </summary>
    /// <returns>True if window has been opened successfully.</returns>
    public bool ShowSelfTestingWindow()
    {
        // check state
        this.VerifyAccess();
        if (!this.IsTestingMode)
            return false;
        if (this.selfTestingWindow is not null)
        {
            // ReSharper disable InvokeAsExtensionMethod
            Controls.WindowExtensions.ActivateAndBringToFront(this.selfTestingWindow);
            // ReSharper restore InvokeAsExtensionMethod
            return true;
        }

        // create and show the window
        this.selfTestingWindow = new SelfTestingWindowImpl().Also(window =>
        {
            window.Closed += (_, _) => this.selfTestingWindow = null;
        });
        this.selfTestingWindow.Show();
        return true;
    }


    /// <inheritdoc/>
    public void Shutdown(int delay = 0, ApplicationShutdownReason reason = ApplicationShutdownReason.None) =>
        _ = this.ShutdownAsync(delay, reason);


    // Start shutting down the application.
    async Task ShutdownAsync(int delay, ApplicationShutdownReason reason)
    {
        // check state
        this.VerifyAccess();

        // check whether shutting down for critical reason
        var isCritical = reason == ApplicationShutdownReason.Critical;
        var wasCriticalShutdownStarted = this.isCriticalShutdownStarted;

        // update state
        if (isCritical)
            this.Logger.LogWarning("Shut down for critical reason");
        if (this.shutdownSource == ShutdownSource.None)
            this.shutdownSource = ShutdownSource.Application;
        switch (this.shutdownSource)
        {
            case ShutdownSource.Application:
                this.Logger.LogWarning("Shut down requested by application");
                break;
            case ShutdownSource.System:
                this.Logger.LogWarning("Shut down requested by system");
                break;
        }
        bool isFirstCall = !this.isShutdownStarted;
        if (!this.isShutdownStarted)
        {
            if (reason != ApplicationShutdownReason.None)
            {
                this.ShutdownReason = reason;
                this.OnPropertyChanged(nameof(ShutdownReason));
            }
            if (isCritical)
                this.isCriticalShutdownStarted = true;
            this.isShutdownStarted = true;
            if (isCritical)
                this.OnPropertyChanged(nameof(IsCriticalShutdownStarted));
            this.OnPropertyChanged(nameof(IsShutdownStarted));

            // start checking windows which are not closed yet
            this.checkRemainingWindowsAction ??= new(() =>
            {
                // check windows which are not closed yet
                if (!this.isShutdownStarted || this.windows.IsEmpty())
                    return;

                // report and check again later
                this.Logger.LogWarning("{count} window(s) are still opened after shutting down started: {windows}", 
                    this.windows.Count, 
                    string.Join(", ", this.windows.Select(it => it.GetType().Name)));
                this.checkRemainingWindowsAction?.Schedule(RemainingWindowsCheckingInterval);
            });
            this.checkRemainingWindowsAction.Schedule(RemainingWindowsCheckingInterval);
        }
        else if (isCritical && !this.isCriticalShutdownStarted)
        {
            if (this.ShutdownReason != reason)
            {
                this.ShutdownReason = reason;
                this.OnPropertyChanged(nameof(ShutdownReason));
            }
            this.isCriticalShutdownStarted = true;
            this.OnPropertyChanged(nameof(IsCriticalShutdownStarted));
        }

        // clean RunOnce restart entry on non-critical shutdown — a cancelled system shutdown that
        // previously wrote one is now confirmed obsolete; for normal user-initiated exits this is
        // a no-op
        if (!isCritical && Platform.IsWindows && this.shutdownSource == ShutdownSource.Application)
            this.RemoveRunOnceEntryForRestartOnWindows();

        // delay
        if (!isCritical && isFirstCall && delay > 0)
        {
            this.Logger.LogWarning("Delay {delay} ms before starting shutting down process", delay);
            await Task.Delay(delay);
        }

        // close all main windows
        var areMainWindowVmStateSaved = false;
        if (this.mainWindowHolders.IsNotEmpty()) // check 'mainWindowHolders' because it will be updated after all tasks of closing main window are completed
        {
            if (isFirstCall && this.mainWindows.IsNotEmpty())
            {
                this.Logger.LogWarning("Close {count} main window(s) to shut down", this.mainWindows.Count);
                using var stateStream = new MemoryStream();
                await using (var stateWriter = new Utf8JsonWriter(stateStream))
                {
                    stateWriter.WriteStartArray();
                    foreach (var mainWindow in this.mainWindows.ToArray())
                    {
                        if (mainWindow.DataContext is ViewModels.MainWindowViewModel viewModel)
                            viewModel.SaveState(stateWriter);
                        mainWindow.Close();
                    }
                    stateWriter.WriteEndArray();
                }
                this.Logger.LogWarning("Save main window view-model states");
                this.PersistentState.SetValue(MainWindowViewModelStatesKey, stateStream.ToArray());
                areMainWindowVmStateSaved = true;
            }
            if (!isCritical)
                return;
        }

        // prevent performing the rest of shutting down process more than once, except escalating to critical shutdown
        var wasShuttingDownProcessStarted = this.isShuttingDownProcessStarted;
        this.isShuttingDownProcessStarted = true;
        if (wasShuttingDownProcessStarted && (!isCritical || wasCriticalShutdownStarted))
        {
            this.Logger.LogWarning("Shutting down process has already been started");
            return;
        }

        // reset main window state
        if (isFirstCall && !areMainWindowVmStateSaved)
        {
            this.Logger.LogWarning("Clear main window view-model states because of shutting down without main windows");
            this.PersistentState.ResetValue(MainWindowViewModelStatesKey);
        }

        // prepare
        if (isCritical)
        {
            this.Logger.LogWarning("Prepare shutting down for critical reason");
            Task? task;
            try
            {
                task = this.OnPrepareShuttingDownAsync(reason);
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Error occurred while preparing shutting down for critical reason");
                task = null;
            }
            if (task is not null)
            {
                if (task.IsFaulted)
                {
                    var ex = task.Exception;
                    this.Logger.LogError(ex?.InnerException ?? ex, "Error occurred while preparing shutting down for critical reason");
                }
                else if (!task.IsCompleted)
                    throw new InvalidOperationException("Cannot perform asynchronous OnPrepareShuttingDownAsync() when shutting down for critical reason");
            }
        }
        else
        {
            this.Logger.LogWarning("Prepare shutting down");
            try
            {
                await this.OnPrepareShuttingDownAsync(reason);
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Error occurred while preparing shutting down");
            }
        }

        // shut down Avalonia
        if (Platform.IsNotMacOS)
        {
            this.Logger.LogWarning("Shut down");
            (this.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        }

        // restart application
        if (isRestartRequested)
        {
            try
            {
                // ReSharper disable once ConvertIfStatementToConditionalTernaryExpression
                if (this.isRestartAsAdminRequested)
                    this.Logger.LogWarning("Restart as administrator/superuser");
                else
                    this.Logger.LogWarning("Restart");
                var process = new Process().Also(process =>
                {
                    process.StartInfo.Let(it =>
                    {
                        var useDotnetHost = IsRunningFromSourceBuild || Environment.ProcessPath.Let(it =>
                        {
                            if (Platform.IsWindows)
                                return it?.EndsWith("\\dotnet.exe", StringComparison.OrdinalIgnoreCase) == true;
                            return it?.EndsWith("/dotnet") == true;
                        });
                        var exeName = useDotnetHost
                            ? Environment.CommandLine.Let(it =>
                            {
                                if (it.Length == 0)
                                    return it;
                                var c = it[0];
                                if (c == '\'' || c == '\"')
                                {
                                    int end = it.IndexOf(c, 1);
                                    return end >= 0
                                        ? it[1..end]
                                        : it;
                                }
                                else
                                {
                                    int end = it.IndexOf(' ', 1);
                                    return end >= 0
                                        ? it[..end]
                                        : it;
                                }
                            })
                            : Environment.ProcessPath ?? "";
                        var args = useDotnetHost
                            ? $"\"{exeName}\" {this.restartArgs}"
                            : this.restartArgs?.ToString() ?? "";
                        if (Platform.IsNotMacOS)
                        {
                            it.Arguments = args;
                            it.FileName = useDotnetHost ? "dotnet" : exeName;
                            if (this.isRestartAsAdminRequested && Platform.IsWindows)
                            {
                                it.UseShellExecute = true;
                                it.Verb = "runas";
                            }
                        }
                        else
                        {
                            var command = useDotnetHost
                                ? $"dotnet {args}"
                                : $"\"{exeName}\" {args}";
                            it.Arguments = $"-c \"nohup /bin/sh -c 'while kill -0 {Environment.ProcessId} 2>/dev/null; do sleep 0.5; done; exec {command} &'\"";
                            it.FileName = "/bin/sh";
                        }
                    });
                });
                process.Start();
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Unable to restart");
            }
        }

        // complete shutting down
        if (Platform.IsMacOS)
            this.ShutdownMacOSApp();
    }


    /// <inheritdoc/>
    [ThreadSafe]
    public ApplicationShutdownReason ShutdownReason { get; private set; } = ApplicationShutdownReason.None;


    /// <inheritdoc/>
    public IDisposable StartTracing(string outputFileName)
    {
        // check state
        if (!outputFileName.IsValidFilePath())
        {
            this.Logger.LogError("Invalid file name to save tracing: {fileName}", outputFileName);
            return EmptyDisposable.Default;
        }
        if (this.tracingSession is not null)
        {
            this.Logger.LogWarning("Unable to start multiple tracings");
            return EmptyDisposable.Default;
        }
        
        // initialize
        this.Logger.LogTrace("Prepare for tracing");
        try
        {
            using var _ = this.tracingSyncLock.EnterScope();
            DotTrace.InitAsync(progress: new DotTraceDownloadingProgressCallback(this), downloadTo: this.DotTraceRootDirectoryPath).Wait();
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Unable to prepare for tracing");
            return EmptyDisposable.Default;
        }
        
        // start tracing
        using (_ = this.tracingSyncLock.EnterScope())
        {
            if (this.tracingSession is not null)
            {
                this.Logger.LogWarning("Unable to start multiple tracings");
                return EmptyDisposable.Default;
            }
            try
            {
                var outputFileInfo = new FileInfo(outputFileName);
                var directory = Path.GetDirectoryName(outputFileName);
                if (outputFileInfo.Exists)
                    outputFileInfo.Delete();
                if (!string.IsNullOrEmpty(directory) && !System.IO.Directory.Exists(directory))
                    System.IO.Directory.CreateDirectory(directory);
                var config = new DotTrace.Config().Also(it =>
                {
                    it.SaveToFile(outputFileName);
                    it.UseCustomResponseTimeout(5 * 60 * 1000); // 5 mins
                });
                DotTrace.Attach(config);
                this.Logger.LogWarning("Profiler attached for tracing");
                this.Logger.LogTrace("Start tracing");
                DotTrace.StartCollectingData();
                this.tracingSession = new(this);
                return this.tracingSession;
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Unable to start tracing which saves to '{fileName}'", outputFileName);
                return EmptyDisposable.Default;
            }
        }
    }
    
    
    // Stop tracing.
    void StopTracing(TracingSession session)
    {
        using (_ = this.tracingSyncLock.EnterScope())
        {
            if (this.tracingSession != session)
                return;
            this.Logger.LogWarning("Stop tracing");
            try
            {
                DotTrace.StopCollectingData();
                DotTrace.SaveData();
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Error occurred while stopping tracing");
            }
            finally
            {
                this.tracingSession = null;
                DotTrace.Detach();
                this.Logger.LogWarning("Profiler detached for tracing");
            }
        }
    }
    
    
    /// <summary>
    /// Get scale factor of text defined by system.
    /// </summary>
    [ThreadSafe]
    public double SystemTextScaleFactor { get; private set; } = 1.0;


    /// <inheritdoc/>
    public ThemeMode SystemThemeMode => this.systemThemeMode;


    /// <inheritdoc/>
    public bool TakeMemorySnapshot(string outputFileName)
    {
        // check state
        if (!this.IsDebugMode)
        {
            this.Logger.LogWarning("Unable to take memory snapshot in non-debug mode");
            return false;
        }
        if (!outputFileName.IsValidFilePath())
        {
            this.Logger.LogError("Invalid file name to save memory snapshot: {fileName}", outputFileName);
            return false;
        }
        
        // initialize
        this.Logger.LogTrace("Prepare taking memory snapshot");
        try
        {
            DotMemory.InitAsync(progress: new DotMemoryDownloadingProgressCallback(this), downloadTo: this.DotMemoryRootDirectoryPath).Wait();
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Unable to prepare taking memory snapshot");
            return false;
        }
        
        // get snapshot
        this.Logger.LogTrace("Start taking memory snapshot");
        try
        {
            var outputFileInfo = new FileInfo(outputFileName);
            var directory = Path.GetDirectoryName(outputFileName);
            if (outputFileInfo.Exists)
                outputFileInfo.Delete();
            if (!string.IsNullOrEmpty(directory) && !System.IO.Directory.Exists(directory))
                System.IO.Directory.CreateDirectory(directory);
            var config = new DotMemory.Config().Also(it =>
            {
                it.SaveToFile(outputFileName);
                it.UseCustomResponseTimeout(5 * 60 * 1000); // 5 mins
                it.UseLogLevelTrace();
            });
            DotMemory.GetSnapshotOnce(config);
            this.Logger.LogTrace("Complete taking memory snapshot");
            return true;
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Unable to take memory snapshot to '{fileName}'", outputFileName);
            return false;
        }
    }


    /// <summary>
    /// Take single memory snapshot asynchronously.
    /// </summary>
    /// <param name="window">Window.</param>
    /// <returns>Task of getting memory snapshot.</returns>
    public async Task<bool> TakeMemorySnapshotAsync(Avalonia.Controls.Window window)
    {
        // check state
        if (!this.IsDebugMode)
        {
            this.Logger.LogWarning("Unable to take memory snapshot in non-debug mode");
            return false;
        }
        
        // start preparation of taking snapshot
        this.Logger.LogTrace("Prepare taking memory snapshot");
        var cancellationTokenSource = new CancellationTokenSource();
        var preparationTask = DotMemory.InitAsync(cancellationTokenSource.Token, progress: new DotMemoryDownloadingProgressCallback(this), downloadTo: this.DotMemoryRootDirectoryPath);
        
        // notify user about taking memory snapshot
        if (!this.PersistentState.GetValueOrDefault(DoNotPromptBeforeTakingMemorySnapshotKey))
        {
            var messageDialog = new MessageDialog
            {
                DoNotAskOrShowAgain = false,
                Icon = MessageDialogIcon.Warning,
                Message = this.GetObservableString("AppSuiteApplication.TakeMemorySnapshot.Description"),
            };
            await messageDialog.ShowDialog(window);
            if (messageDialog.DoNotAskOrShowAgain == true)
                this.PersistentState.SetValue(DoNotPromptBeforeTakingMemorySnapshotKey, true);
        }

        // select output file
        var fileName = (await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            DefaultExtension = ".dmw",
            FileTypeChoices =
            [
                new FilePickerFileType("DotMemory Workspace")
                {
                    Patterns = ["*.dmw"],
                }
            ],
            ShowOverwritePrompt = true,
            SuggestedFileName = $"{this.Name}-{DateTime.Now:yyyyMMdd-HHmmss}.dmw",
        })).Let(it =>
        {
            if (it is null)
                return null;
            var path = it.TryGetLocalPath();
            if (!PathEqualityComparer.Default.Equals(Path.GetExtension(path), ".dmw"))
                path += ".dmw";
            return path;
        });
        
        // take snapshot
        if (!string.IsNullOrEmpty(fileName))
        {
            var processingDialog = new ProcessingDialog().Also(it =>
            {
                it.Message = this.GetObservableString("AppSuiteApplication.TakeMemorySnapshot.Processing");
                it.ShowDialog(window);
            });
            await Task.Delay(500, CancellationToken.None);
            var prepared = await preparationTask.LetAsync(async it =>
            {
                try
                {
                    await it;
                    this.Logger.LogTrace("Taking memory snapshot prepared");
                    return true;
                }
                catch (Exception ex)
                {
                    this.Logger.LogError(ex, "Unable to prepare taking memory snapshot");
                    return false;
                }
            });
            if (prepared && this.TakeMemorySnapshot(fileName))
            {
                processingDialog.Complete();
                await new MessageDialog
                {
                    Icon = MessageDialogIcon.Success,
                    Message = new FormattedString().Also(it =>
                    {
                        it.Arg1 = fileName;
                        it.Bind(FormattedString.FormatProperty, this.GetObservableString("AppSuiteApplication.TakeMemorySnapshot.Succeeded"));
                    })
                }.ShowDialog(window);
                return true;
            }
            processingDialog.Complete();
            await new MessageDialog
            {
                Icon = MessageDialogIcon.Error,
                Message = this.GetObservableString("AppSuiteApplication.TakeMemorySnapshot.Failed"),
            }.ShowDialog(window);
        }
        
        // cancel preparation
        try
        {
            cancellationTokenSource.Cancel();
            await preparationTask;
        }
        // ReSharper disable EmptyGeneralCatchClause
        catch
        { }
        // ReSharper restore EmptyGeneralCatchClause
        return false;
    }


    /// <inheritdoc/>
    [ThreadSafe]
    public double TextScaleFactor { get; private set; } = 1.0;
    
    
    // Track launched usage event.
    void TrackLaunchedEvent()
    {
        if (this.isLaunchedEventTracked
            || this.launchTime < 0
            || this.settings is null
            || this.usageManager?.IsEnabled != true)
        {
            return;
        }
        this.isLaunchedEventTracked = true;
        var properties = new Dictionary<string, string>
        {
            [UsageProperties.Culture] = this.settings.GetValueOrDefault(SettingKeys.Culture).ToString(),
            [UsageProperties.IsDebugMode] = this.IsDebugMode.ToString(CultureInfo.InvariantCulture),
            [UsageProperties.IsProVersionActivated] = this.productManager is null || string.IsNullOrEmpty(this.ProVersionProductId) 
                ? false.ToString(CultureInfo.InvariantCulture) 
                : this.productManager.IsProductActivated(this.ProVersionProductId).ToString(CultureInfo.InvariantCulture),
            [UsageProperties.IsRunningAsAdministrator] = this.IsRunningAsAdministrator.ToString(CultureInfo.InvariantCulture),
            [UsageProperties.LaunchTime] = this.launchTime.ToString(CultureInfo.InvariantCulture),
            [UsageProperties.SystemCulture] = CultureInfo.CurrentUICulture.Name,
            [UsageProperties.SystemThemeMode] = this.systemThemeMode.ToString(),
            [UsageProperties.ThemeMode] = this.settings.GetValueOrDefault(SettingKeys.ThemeMode).ToString(),
        };
        this.usageManager.TrackEvent(UsageEvents.Launched, properties);
        this.flushUsageDataAction?.Schedule(FlushingUsageDataInterval);
    }


    // Update culture info according to settings.
    async Task UpdateCultureInfoAsync(bool updateStringResources)
    {
        // get culture info
        var culture = this.Settings.GetValueOrDefault(SettingKeys.Culture).Let(it =>
        {
            if (it == ApplicationCulture.System || this.CheckApplicationCultureSupport(it))
                return it;
            this.Logger.LogWarning("Application culture {culture} is not supported, fall-back to System", it);
            return ApplicationCulture.System;
        });
        var cultureInfo = await culture.GetCultureInfoAsync(true);
        cultureInfo.ClearCachedData();
        if (Equals(cultureInfo, this.cultureInfo))
            return;

        this.Logger.LogDebug("Change culture info from {prevName} to {name}", this.cultureInfo.Name, cultureInfo.Name);

        // change culture info
        this.cultureInfo = cultureInfo;
        var taskCompletionSource = new TaskCompletionSource();
        Dispatcher.UIThread.Post(() => // Prevent setting CultureInfo.Current(UI)Culture in task context
        {
            CultureInfo.CurrentCulture = cultureInfo;
            CultureInfo.CurrentUICulture = cultureInfo;
            CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
            CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;
            taskCompletionSource.TrySetResult();
        }, DispatcherPriority.Send);
        this.OnPropertyChanged(nameof(CultureInfo));

        // update string
        if (updateStringResources)
            this.UpdateStringResources();
        
        // update chinese variant
        var chineseVariant = culture.GetChineseVariant();
        if (this.ChineseVariant != chineseVariant)
        {
            this.Logger.LogDebug("Change variant of Chinese from {prevVariant} to {variant}", this.ChineseVariant, chineseVariant);
            this.ChineseVariant = chineseVariant;
            this.OnPropertyChanged(nameof(ChineseVariant));
        }

        // update default font family
        var defaultFontFamilyName = GetDefaultFontFamilyName(cultureInfo);
        if (this.defaultFontFamilyName != defaultFontFamilyName)
        {
            this.Logger.LogDebug("Change default font family from '{prevName}' to '{name}'", this.defaultFontFamilyName, defaultFontFamilyName);
            this.defaultFontFamilyName = defaultFontFamilyName;
            this.Resources["ContentControlThemeFontFamily"] = new FontFamily(defaultFontFamilyName); // propagates through DynamicResource to all top-levels so no restart is needed to apply the culture specific font selection
        }

        // wait for completion
        await taskCompletionSource.Task;
    }


    /// <summary>
    /// Get latest checked application update information.
    /// </summary>
    public ApplicationUpdateInfo? UpdateInfo { get; private set; }


    /// <summary>
    /// Get version of usage data to be collected.
    /// </summary>
    internal protected virtual int UsageDataCollectionVersion => 1;


    /// <inheritdoc/>
    public abstract DocumentSource? UserAgreement { get; }


    /// <inheritdoc/>
    public abstract Version? UserAgreementVersion { get; }
    

    // Update log output.
    void UpdateLogOutputToLocalhost()
    {
        // check performance
        var timestamp = this.IsDebugMode && !this.IsFirstLaunch ? Stopwatch.GetTimestamp() : 0L;

        // get port
        var port = this.PersistentState.GetValueOrDefault(LogOutputTargetPortKey);
        if (LogManager.Configuration is not { } config)
        {
            LogToConsole("No log configuration");
            return;
        }
        if (port == 0 || !this.IsDebugMode)
        {
            port = this.IsDebugMode ? this.DefaultLogOutputTargetPort : 0;
            if (port <= 0 || port > ushort.MaxValue)
            {
                this.Logger.LogDebug("No need to output log to localhost");
                config.RemoveRuleByName("outputToLocalhost");
                return;
            }
        }

        // setup target
        if (this.IsFirstLaunch)
            ThreadPool.QueueUserWorkItem(_ => this.SetupLogNetworkTarget(config, port), null);
        else
            this.SetupLogNetworkTarget(config, port);

        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to update log output to localhost", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }


    /// <summary>
    /// Update message shown on splash window.
    /// </summary>
    /// <param name="message">Message to show.</param>
    protected void UpdateSplashWindowMessage(string message)
    {
        this.VerifyAccess();
        this.splashWindow?.Let(it => it.Message = message);
    }


    /// <summary>
    /// Update progress shown on splash window.
    /// </summary>
    /// <param name="progress">Progress, the range is [0.0, 1.0].</param>
    protected void UpdateSplashWindowProgress(double progress)
    {
        this.VerifyAccess();
        this.splashWindow?.Let(it => it.Progress = progress);
    }


    // Update string resource according to current culture.
    void UpdateStringResources()
    {
        // check performance
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;

        // update string resources
        var resourceUpdated = false;
        if (this.cultureInfo.Name != "en-US")
        {
            if (this.stringResource is null || !Equals(this.stringResourceCulture, this.cultureInfo))
            {
                // remove previous resource
                if (this.stringResource is not null)
                {
                    this.Resources.MergedDictionaries.Remove(this.stringResource);
                    this.stringResource = null;
                    resourceUpdated = true;
                }

                // load built-in resource
                var builtInResource = this.LoadStringResource(new Uri($"avares://CarinaStudio.AppSuite.Core/Strings/{this.cultureInfo.Name}.axaml"));
                if (builtInResource is not null)
                {
                    if (Platform.IsLinux)
                    {
                        var builtInResourcesForOS = this.LoadStringResource(new Uri($"avares://CarinaStudio.AppSuite.Core/Strings/{this.cultureInfo.Name}-Linux.axaml"));
                        if (builtInResourcesForOS is not null)
                        {
                            builtInResource = new ResourceDictionary().Also(it =>
                            {
                                it.MergedDictionaries.Add(builtInResource);
                                it.MergedDictionaries.Add(builtInResourcesForOS);
                            });
                        }
                        else
                            this.Logger.LogWarning("No built-in string resource for {cultureInfoName} (Linux)", this.cultureInfo.Name);
                    }
                    else if (Platform.IsMacOS)
                    {
                        var builtInResourcesForOS = this.LoadStringResource(new Uri($"avares://CarinaStudio.AppSuite.Core/Strings/{this.cultureInfo.Name}-OSX.axaml"));
                        if (builtInResourcesForOS is not null)
                        {
                            builtInResource = new ResourceDictionary().Also(it =>
                            {
                                it.MergedDictionaries.Add(builtInResource);
                                it.MergedDictionaries.Add(builtInResourcesForOS);
                            });
                        }
                        else
                            this.Logger.LogWarning("No built-in string resource for {cultureInfoName} (Linux)", this.cultureInfo.Name);
                    }
                }
                else
                    this.Logger.LogWarning("No built-in string resource for {cultureInfoName}", this.cultureInfo.Name);

                // load custom resource
                var resource = (IResourceProvider?)null;
                try
                {
                    resource = this.OnLoadStringResource(this.cultureInfo);
                }
                catch
                {
                    this.Logger.LogWarning("No string resource for {cultureInfoName}", this.cultureInfo.Name);
                }

                // merge resources
                if (builtInResource is not null || resource is not null)
                {
                    this.stringResource = new ResourceDictionary();
                    builtInResource?.Let(it => this.stringResource.MergedDictionaries.Add(it));
                    resource?.Let(it => this.stringResource.MergedDictionaries.Add(it));
                    this.stringResourceCulture = this.cultureInfo;
                    this.Resources.MergedDictionaries.Add(this.stringResource);
                    resourceUpdated = true;
                }
            }
            else if (!this.Resources.MergedDictionaries.Contains(this.stringResource))
            {
                this.Resources.MergedDictionaries.Add(this.stringResource);
                resourceUpdated = true;
            }
        }
        else if (this.stringResource is not null)
        {
            this.Resources.MergedDictionaries.Remove(this.stringResource);
            resourceUpdated = true;
        }

        // update fall-back font families
        if (resourceUpdated)
            this.LoadingStrings?.Invoke(this, cultureInfo);

        // raise event
        if (resourceUpdated)
            this.OnStringUpdated(EventArgs.Empty);
        
        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to update string resources", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }


    // Update styles.
    [RequiresUnreferencedCode("Get internal state from Avalonia.")]
    void UpdateStyles()
    {
        // get theme mode
        var themeMode = this.SelectCurrentThemeMode();

        // load styles
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;
        var subTimestamp = timestamp;
        var isStylesLoaded = false;
        if (this.styles is null)
        {
            // load base styles
            this.styles = new Styles();
#pragma warning disable IL2026
            this.styles.Add(new StyleInclude(new Uri("avares://CarinaStudio.AppSuite.Core/"))
            {
                Source = new Uri("avares://CarinaStudio.AppSuite.Core/Themes/Base.axaml"),
            });
#pragma warning restore IL2026
            this.coreThemeResourcesHost = new Styles();
            this.styles.Add(this.coreThemeResourcesHost);

            // load platform-specific styles
            if (Platform.IsMacOS || this.Configuration.GetValueOrDefault(ConfigurationKeys.ForceUsingMacOSStyles))
                this.platformThemeSuffix = "OSX";
            else if (Platform.IsWindows || this.Configuration.GetValueOrDefault(ConfigurationKeys.ForceUsingWindowsStyles))
                this.platformThemeSuffix = "Windows";
            if (this.platformThemeSuffix is not null)
            {
#pragma warning disable IL2026
                this.styles.Add(new StyleInclude(new Uri("avares://CarinaStudio.AppSuite.Core/"))
                {
                    Source = new Uri($"avares://CarinaStudio.AppSuite.Core/Themes/Base-{this.platformThemeSuffix}.axaml"),
                });
#pragma warning restore IL2026
                this.platformThemeResourcesHost = new Styles();
                this.styles.Add(this.platformThemeResourcesHost);
            }

            // load styles for windows without transparency
            if (!this.AllowTransparentWindows)
            {
#pragma warning disable IL2026
                this.styles.Add(new StyleInclude(new Uri("avares://CarinaStudio.AppSuite.Core/"))
                {
                    Source = new Uri("avares://CarinaStudio.AppSuite.Core/Themes/Base-NoTransparentWindows.axaml"),
                });
#pragma warning restore IL2026
            }

            // load custom styles
            this.OnLoadStyles()?.Let(it => this.styles.Add(it));
            this.customThemeHost = new Styles();
            this.styles.Add(this.customThemeHost);
            isStylesLoaded = true;
            if (subTimestamp != 0)
            {
                var currentTimestamp = Stopwatch.GetTimestamp();
                this.Logger.LogTrace("[Performance] Took {time} ms to load styles", (long)Stopwatch.GetElapsedTime(subTimestamp, currentTimestamp).TotalMilliseconds);
                subTimestamp = currentTimestamp;
            }
        }

        // apply theme mode
        var isThemeModeChanged = false;
        if (isStylesLoaded || this.stylesThemeMode != themeMode)
        {
            // setup base theme
            this.RequestedThemeVariant = themeMode switch
            {
                ThemeMode.Light => ThemeVariant.Light,
                _ => ThemeVariant.Dark,
            };

            // apply theme resources
            this.coreThemeResourcesHost.AsNonNull().Resources = this.LoadThemeResources($"{themeMode}.axaml");
            if (this.platformThemeResourcesHost is not null)
                this.platformThemeResourcesHost.Resources = this.LoadThemeResources($"{themeMode}-{this.platformThemeSuffix}.axaml");

            // load custom theme
            var customTheme = this.pendingCustomThemeMode == themeMode
                ? this.pendingCustomTheme
                : this.OnLoadTheme(themeMode);
            this.pendingCustomTheme = null;
            this.pendingCustomThemeMode = null;

            // apply custom theme
            if (!ReferenceEquals(this.customTheme, customTheme))
            {
                if (this.IsDebugMode 
                    && !isStylesLoaded 
                    && this.HasRootWindows() 
                    && (HasSettersOrAnimations(this.customTheme) || HasSettersOrAnimations(customTheme)))
                {
                    this.Logger.LogWarning("Replacing theme styles which contain setters or animations, templates of controls may be applied again");
                }
                var customThemeHost = this.customThemeHost.AsNonNull();
                if (this.customTheme is not null)
                    customThemeHost.Remove(this.customTheme);
                if (customTheme is not null)
                    customThemeHost.Add(customTheme);
                this.customTheme = customTheme;
            }
            this.stylesThemeMode = themeMode;
            isThemeModeChanged = true;
            if (subTimestamp != 0)
            {
                var currentTimestamp = Stopwatch.GetTimestamp();
                this.Logger.LogTrace("[Performance] Took {time} ms to apply theme mode {themeMode}", (long)Stopwatch.GetElapsedTime(subTimestamp, currentTimestamp).TotalMilliseconds, themeMode);
                subTimestamp = currentTimestamp;
            }
        }

        // add styles to application
        if (!this.Styles.Contains(this.styles))
            this.Styles.Add(this.styles);

        // define extra styles
        this.DefineExtraStyles();

        // update accent color
        if (this.TryFindResource<Color>("Color/Accent", out var color))
        {
            // create resources
            if (this.accentColorResources is null)
            {
                this.accentColorResources = new ResourceDictionary();
                this.Resources.MergedDictionaries.Add(this.accentColorResources);
            }

            // accent colors
            var accentColor = color.Value;
            var (sysAccentColorDark1, sysAccentColorDark2, sysAccentColorDark3, sysAccentColorLight1, sysAccentColorLight2, sysAccentColorLight3) = CreateAccentColorVariants(accentColor);
            this.accentColorResources["SystemAccentColor"] = accentColor;
            this.accentColorResources["SystemAccentColorDark1"] = sysAccentColorDark1;
            this.accentColorResources["SystemAccentColorDark2"] = sysAccentColorDark2;
            this.accentColorResources["SystemAccentColorDark3"] = sysAccentColorDark3;
            this.accentColorResources["SystemAccentColorLight1"] = sysAccentColorLight1;
            this.accentColorResources["SystemAccentColorLight2"] = sysAccentColorLight2;
            this.accentColorResources["SystemAccentColorLight3"] = sysAccentColorLight3;
            this.accentColorResources["Color/Accent.WithOpacity.0.75"] = Color.FromArgb((byte)(accentColor.A * 0.75 + 0.5), accentColor.R, accentColor.G, accentColor.B);
            this.accentColorResources["Color/Accent.WithOpacity.0.67"] = Color.FromArgb((byte)(accentColor.A * 0.67 + 0.5), accentColor.R, accentColor.G, accentColor.B);
            this.accentColorResources["Color/Accent.WithOpacity.0.5"] = Color.FromArgb((byte)(accentColor.A * 0.5 + 0.5), accentColor.R, accentColor.G, accentColor.B);
            this.accentColorResources["Color/Accent.WithOpacity.0.33"] = Color.FromArgb((byte)(accentColor.A * 0.33 + 0.5), accentColor.R, accentColor.G, accentColor.B);
            this.accentColorResources["Color/Accent.WithOpacity.0.25"] = Color.FromArgb((byte)(accentColor.A * 0.25 + 0.5), accentColor.R, accentColor.G, accentColor.B);
            this.accentColorResources["Color/Accent.Transparent"] = Color.FromArgb(0, accentColor.R, accentColor.G, accentColor.B);

            // inactive accent colors
            if (this.TryFindResource<Color>("Color/Accent.Inactive", out var inactiveColor))
            {
                var (inactiveDark1, inactiveDark2, inactiveDark3, inactiveLight1, inactiveLight2, inactiveLight3) = CreateAccentColorVariants(inactiveColor.Value);
                this.accentColorResources["Color/Accent.Inactive.Dark.1"] = inactiveDark1;
                this.accentColorResources["Color/Accent.Inactive.Dark.2"] = inactiveDark2;
                this.accentColorResources["Color/Accent.Inactive.Dark.3"] = inactiveDark3;
                this.accentColorResources["Color/Accent.Inactive.Light.1"] = inactiveLight1;
                this.accentColorResources["Color/Accent.Inactive.Light.2"] = inactiveLight2;
                this.accentColorResources["Color/Accent.Inactive.Light.3"] = inactiveLight3;
            }

            // status bar colors
            this.accentColorResources["Color/StatusBar.Background.WindowInactive"] = sysAccentColorDark1.Desaturate(StatusBarBackgroundDesaturationWindowInactive);

            // icon colors
            this.accentColorResources["Brush.Icon.Active"] = new SolidColorBrush(sysAccentColorLight1);

            // colors of headings in Markdown document
            var isLightThemeMode = themeMode == ThemeMode.Light;
            var markdownTextColor = isLightThemeMode
                ? MarkdownTextColorLight
                : MarkdownTextColorDark;
            var markdownHeadingColor = isLightThemeMode
                ? sysAccentColorDark2
                : sysAccentColorLight2.Desaturate(MarkdownHeadingColorDesaturationDark);
            var markdownHeading3TextColorRatio = isLightThemeMode
                ? MarkdownHeading3TextColorRatioLight
                : MarkdownHeading3TextColorRatioDark;
            var markdownHeading4TextColorRatio = isLightThemeMode
                ? MarkdownHeading4TextColorRatioLight
                : MarkdownHeading4TextColorRatioDark;
            var markdownHeading3Color = markdownHeadingColor.Blend(markdownTextColor, markdownHeading3TextColorRatio);
            var markdownHeading4Color = markdownHeadingColor.Blend(markdownTextColor, markdownHeading4TextColorRatio);
            var markdownHeadingBrush = new SolidColorBrush(markdownHeadingColor);
            this.accentColorResources["Color/MarkdownViewer.Markdown.Heading1.Foreground"] = markdownHeadingColor;
            this.accentColorResources["Color/MarkdownViewer.Markdown.Heading2.Foreground"] = markdownHeadingColor;
            this.accentColorResources["Color/MarkdownViewer.Markdown.Heading3.Foreground"] = markdownHeading3Color;
            this.accentColorResources["Color/MarkdownViewer.Markdown.Heading4.Foreground"] = markdownHeading4Color;
            this.accentColorResources["Brush/MarkdownViewer.Markdown.Heading1.Foreground"] = markdownHeadingBrush;
            this.accentColorResources["Brush/MarkdownViewer.Markdown.Heading2.Foreground"] = markdownHeadingBrush;
            this.accentColorResources["Brush/MarkdownViewer.Markdown.Heading3.Foreground"] = new SolidColorBrush(markdownHeading3Color);
            this.accentColorResources["Brush/MarkdownViewer.Markdown.Heading4.Foreground"] = new SolidColorBrush(markdownHeading4Color);

            // colors of selection background
            var selectionColor = accentColor.AdjustOklch(SelectionBackgroundLightness, 1);
            var selectionPointerOverColor = accentColor.AdjustOklch(SelectionBackgroundPointerOverLightness, 1);
            var selectionDisabledColor = accentColor.AdjustOklch(isLightThemeMode
                ? SelectionBackgroundLightnessDisabledLight
                : SelectionBackgroundLightnessDisabledDark, 0);
            var selectionInactiveColor = accentColor.AdjustOklch(isLightThemeMode
                ? SelectionBackgroundLightnessWindowInactiveLight
                : SelectionBackgroundLightness, 0);
            var selectionPointerOverInactiveColor = accentColor.AdjustOklch(isLightThemeMode
                ? SelectionBackgroundPointerOverLightnessWindowInactiveLight
                : SelectionBackgroundPointerOverLightness, 0);
            var selectionBrush = new SolidColorBrush(selectionColor);
            var selectionDisabledBrush = new SolidColorBrush(selectionDisabledColor);
            var selectionPointerOverBrush = new SolidColorBrush(selectionPointerOverColor);
            this.accentColorResources["Color/Selection.Background"] = selectionColor;
            this.accentColorResources["Color/Selection.Background.Disabled"] = selectionDisabledColor;
            this.accentColorResources["Color/Selection.Background.PointerOver"] = selectionPointerOverColor;
            this.accentColorResources["Color/Selection.Background.PointerOver.WindowInactive"] = selectionPointerOverInactiveColor;
            this.accentColorResources["Color/Selection.Background.WindowInactive"] = selectionInactiveColor;
            this.accentColorResources["Brush/Selection.Background"] = selectionBrush;
            this.accentColorResources["Brush/Selection.Background.Disabled"] = selectionDisabledBrush;
            this.accentColorResources["Brush/Selection.Background.PointerOver"] = selectionPointerOverBrush;
            this.accentColorResources["Brush/Selection.Background.PointerOver.WindowInactive"] = new SolidColorBrush(selectionPointerOverInactiveColor);
            this.accentColorResources["Brush/Selection.Background.WindowInactive"] = new SolidColorBrush(selectionInactiveColor);

            // background brushes of selected items
            this.accentColorResources["ComboBoxItemBackgroundSelected"] = selectionBrush;
            this.accentColorResources["ComboBoxItemBackgroundSelectedDisabled"] = selectionDisabledBrush;
            this.accentColorResources["ComboBoxItemBackgroundSelectedPointerOver"] = selectionPointerOverBrush;
            this.accentColorResources["ComboBoxItemBackgroundSelectedPressed"] = selectionPointerOverBrush;
            this.accentColorResources["TreeViewItemBackgroundSelected"] = selectionBrush;
            this.accentColorResources["TreeViewItemBackgroundSelectedDisabled"] = selectionDisabledBrush;
            this.accentColorResources["TreeViewItemBackgroundSelectedPointerOver"] = selectionPointerOverBrush;
            this.accentColorResources["TreeViewItemBackgroundSelectedPressed"] = selectionPointerOverBrush;

            // [Workaround] Brushes of ToggleSwitch
            this.accentColorResources["ToggleSwitchFillOnPointerOver"] = new SolidColorBrush(sysAccentColorLight1);
            this.accentColorResources["ToggleSwitchFillOnPressed"] = new SolidColorBrush(sysAccentColorDark1);
            this.accentColorResources["ToggleSwitchStrokeOnPointerOver"] = new SolidColorBrush(sysAccentColorLight1);
            this.accentColorResources["ToggleSwitchStrokeOnPressed"] = new SolidColorBrush(sysAccentColorDark1);
        }

        // update property
        if (this.EffectiveThemeMode != themeMode)
        {
            this.EffectiveThemeMode = themeMode;
            this.OnPropertyChanged(nameof(EffectiveThemeMode));
        }

        // apply theme mode to system
        if (Platform.IsMacOS)
            this.ApplyThemeModeOnMacOS();
        else if (Platform.IsWindows && isThemeModeChanged)
        {
            foreach (var window in this.windows)
                this.ApplyThemeModeOnWindows(window);
        }

        // check state
        this.CheckRestartingRootWindowsNeeded();

        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to update styles", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }


    // Update styles after changing theme mode.
    [RequiresUnreferencedCode("Get internal state from Avalonia.")]
    void UpdateStylesForThemeModeChange()
    {
        // check state
        if (this.styles is null || this.IsShutdownStarted)
            return;

        // no need to change theme mode
        var themeMode = this.SelectCurrentThemeMode();
        if (themeMode == this.stylesThemeMode)
        {
            this.pendingCustomTheme = null;
            this.pendingCustomThemeMode = null;
            this.CheckRestartingRootWindowsNeeded();
            return;
        }

        // update styles directly
        if (!this.IsRestartingRootWindowsNeededForThemeChange || !this.HasRootWindows())
        {
            this.UpdateStyles();
            return;
        }

        // load custom theme and wait for restarting root windows
        if (this.pendingCustomThemeMode != themeMode)
        {
            this.pendingCustomTheme = this.OnLoadTheme(themeMode);
            this.pendingCustomThemeMode = themeMode;
        }
        this.CheckRestartingRootWindowsNeeded();
    }


    // Update system theme mode.
    async Task UpdateSystemThemeModeAsync(bool updateStyles)
    {
        // check performance
        var timestamp = this.IsDebugMode ? Stopwatch.GetTimestamp() : 0L;

        // get current theme
        var themeMode = await this.GetSystemThemeModeAsync();
        if (this.systemThemeMode == themeMode)
            return;

        this.Logger.LogDebug("System theme mode changed to {themeMode}", themeMode);

        // update state
        this.systemThemeMode = themeMode;
        this.OnPropertyChanged(nameof(SystemThemeMode));
        if (updateStyles)
        {
#pragma warning disable IL2026
            this.UpdateStylesForThemeModeChange();
#pragma warning restore IL2026
        }
        
        // check performance
        if (timestamp != 0)
        {
            this.Logger.LogTrace("[Performance] Took {time} ms to update system theme mode", (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        }
    }
    
    
    // Update text scale factor.
    async Task UpdateTextScaleFactorAsync(CancellationToken cancellationToken)
    {
        // get system text scale factor
        double systemTextScaleFactor;
        if (Platform.IsWindows)
            systemTextScaleFactor = await this.GetSystemTextScaleFactorOnWindowsAsync(cancellationToken);
        else if (Platform.IsMacOS)
            systemTextScaleFactor = await this.GetSystemTextScaleFactorOnMacOSAsync(cancellationToken);
        else
            systemTextScaleFactor = 1;
        if (Math.Abs(this.SystemTextScaleFactor - systemTextScaleFactor) > 0.01)
        {
            this.Logger.LogTrace($"System text scale factor changed from {this.SystemTextScaleFactor} to {systemTextScaleFactor}");
            this.SystemTextScaleFactor = systemTextScaleFactor;
            this.OnPropertyChanged(nameof(SystemTextScaleFactor));
        }

        // select text scale factor
        var textScaleFactor = this.Settings.GetValueOrDefault(SettingKeys.ApplySystemTextScaleFactor) ? systemTextScaleFactor : 1.0;
        if (Math.Abs(this.TextScaleFactor - textScaleFactor) < 0.01)
            return;
        this.Logger.LogTrace($"Change text scale factor from {this.TextScaleFactor} to {textScaleFactor}");
        this.TextScaleFactor = textScaleFactor;
        this.OnPropertyChanged(nameof(TextScaleFactor));
        await this.OnTextScaleFactorChangedAsync(textScaleFactor, cancellationToken);
        
        // update resources
        this.UpdateTextScaleFactorAwareResources();
    }
    
    
    // Update text scale factor aware resources.
    void UpdateTextScaleFactorAwareResources()
    {
        var resourceKeys = this.textScaleFactorAwareResourceKeys ?? ImmutableList.CreateBuilder<object>().Let(builder =>
        {
            this.OnSelectTextScaleFactorAwareResourceKeys(builder);
            this.textScaleFactorAwareResourceKeys = builder.ToImmutable();
            return this.textScaleFactorAwareResourceKeys;
        });
        if (resourceKeys.IsEmpty())
            return;
        var textScaleFactor = this.TextScaleFactor;
        var themeVariant = this.ActualThemeVariant;
        var styles = this.Styles;
        var resources = this.textScaleFactorAwareResources ?? new ResourceDictionary().Also(it =>
        {
            this.textScaleFactorAwareResources = it;
            this.Resources.MergedDictionaries.Add(it);
        });
        foreach (var resourceKey in resourceKeys)
        {
            if (!styles.TryGetResource(themeVariant, resourceKey, out object? baseResource))
            {
                if (this.IsDebugMode)
                    throw new ArgumentException($"text scale factor aware resource '{resourceKey}' not found.");
                this.Logger.LogError("text scale factor aware resource '{key}' not found", resourceKey);
                continue;
            }
            var scaleFactor = this.OnSelectTextScaleFactorAwareResourceScaleFactor(resourceKey, baseResource, textScaleFactor);
            var scaledResource = baseResource switch
            {
                double doubleValue => Math.Round(doubleValue * scaleFactor),
                // ReSharper disable once HeapView.BoxingAllocation
                CornerRadius cornerRadius => new CornerRadius(
                    Math.Round(cornerRadius.TopLeft * scaleFactor),
                    Math.Round(cornerRadius.TopRight * scaleFactor),
                    Math.Round(cornerRadius.BottomRight * scaleFactor),
                    Math.Round(cornerRadius.BottomLeft * scaleFactor)
                ),
                // ReSharper disable once HeapView.BoxingAllocation
                Thickness thickness => new Thickness(
                    Math.Round(thickness.Left * scaleFactor),
                    Math.Round(thickness.Top * scaleFactor),
                    Math.Round(thickness.Right * scaleFactor),
                    Math.Round(thickness.Bottom * scaleFactor)
                ),
                GridLength gridLength => Global.Run<object?>(() =>
                {
                    if (gridLength.IsAbsolute)
                        return new GridLength(gridLength.Value * scaleFactor);
                    if (this.IsDebugMode)
                        throw new ArgumentException($"Unit of GridLength text scale factor aware resource '{resourceKey}' should be Pixel.");
                    this.Logger.LogError("Unit of GridLength text scale factor aware resource '{key}' should be Pixel", resourceKey);
                    return null;
                }),
                _ => Global.Run<object?>(() =>
                {
                    if (this.IsDebugMode)
                        throw new ArgumentException($"Unknown type of text scale factor aware resource '{resourceKey}': {baseResource.GetType().Name}.");
                    this.Logger.LogError("Unknown type of text scale factor aware resource '{key}': {type}", resourceKey, baseResource.GetType().Name);
                    return null;
                })
            };
            if (scaledResource is not null)
                resources[resourceKey] = scaledResource;
            else
                resources.Remove(resourceKey);
        }
    }


    /// <inheritdoc/>
    public IUsageManager UsageManager => this.usageManager ?? throw new InvalidOperationException("Application is not initialized yet.");
    
    
    /// <summary>
    /// Get type of the implementation of <see cref="IUsageManager"/>.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties)]
    // ReSharper disable UnassignedGetOnlyAutoProperty
    protected virtual Type? UsageManagerImplType { get; }
    // ReSharper restore UnassignedGetOnlyAutoProperty


    /// <summary>
    /// Validate whether the data inside the specific directory is valid for application data import or not.
    /// </summary>
    /// <param name="directory">Path of directory to import application data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task of validation. The result will be True if the data inside the directory is valid.</returns>
    internal async Task<bool> ValidateApplicationDataImportAsync(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await this.OnValidateApplicationDataImportAsync(directory, cancellationToken);
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException)
                this.Logger.LogError(ex, "Failed to validate directory to import application data");
            return false;
        }
    }


    // Wait for client of multi-instances and handle incoming messages.
    async Task WaitForMultiInstancesClient()
    {
        if (this.multiInstancesServerStream is null)
        {
            this.Logger.LogError("No multi-instances server stream");
            return;
        }
        try
        {
            // wait for connection
            this.Logger.LogWarning("Start waiting for multi-instances client");
            await this.multiInstancesServerStream.WaitForConnectionAsync(this.multiInstancesServerCancellationTokenSource.Token);

            // read arguments and parse
            this.Logger.LogWarning("Start reading arguments from multi-instances client");
            var launchOptions = await Task.Run(() =>
            {
                // read arguments
                using var reader = new BinaryReader(this.multiInstancesServerStream, Encoding.UTF8);
                var argCount = Math.Max(0, reader.ReadInt32());
                var argList = new List<string>(argCount);
                for (var i = argCount; i > 0; --i)
                    argList.Add(reader.ReadString());

                // parse arguments
                return ParseArguments(argList.ToArray(), ArgsParser);
            });

            // handle new instance
            this.OnNewInstanceLaunched(launchOptions);
        }
        catch (Exception ex)
        {
            if (!this.multiInstancesServerCancellationTokenSource.IsCancellationRequested)
                this.Logger.LogError(ex, "Error occurred while waiting for or handling multi-instances client");
        }
        finally
        {
            // close server stream
            Global.RunWithoutError(() => this.multiInstancesServerStream?.Close());
            this.multiInstancesServerStream = null;

            // handle next connection
            if (!this.multiInstancesServerCancellationTokenSource.IsCancellationRequested)
            {
                this.SynchronizationContext.Post(() =>
                {
                    if (this.CreateMultiInstancesServerStream(false, true))
                        _ = this.WaitForMultiInstancesClient();
                });
            }
        }
    }


    /// <summary>
    /// Wait for completion of animation of splash window.
    /// </summary>
    /// <returns>Task of waiting for completion.</returns>
    protected Task WaitForSplashWindowAnimationAsync() =>
        this.splashWindow?.WaitForAnimationAsync() ?? Task.CompletedTask;


    /// <inheritdoc/>
    public IList<Avalonia.Controls.Window> Windows { get; }


    // Interface implementations.
    [ThreadSafe]
    string IAppSuiteApplication.Name => this.Name ?? "";
}