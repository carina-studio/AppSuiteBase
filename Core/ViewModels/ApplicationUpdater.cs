using Avalonia.Media;
using CarinaStudio.AutoUpdate;
using CarinaStudio.AutoUpdate.Installers;
using CarinaStudio.AutoUpdate.Resolvers;
using CarinaStudio.Configuration;
using CarinaStudio.Controls;
using CarinaStudio.Logging;
using CarinaStudio.IO;
using CarinaStudio.Net;
using CarinaStudio.Threading;
using CarinaStudio.ViewModels;
using CarinaStudio.Windows.Input;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace CarinaStudio.AppSuite.ViewModels;

/// <summary>
/// Application updater.
/// </summary>
public class ApplicationUpdater : ViewModel<IAppSuiteApplication>
{
	// Installer which only moves the verified package into the target directory, so that it can be passed to installer or package manager later.
	class PackageFileInstaller(IAppSuiteApplication app, IPackageResolver packageResolver) : BasePackageInstaller(app)
	{
		// Check whether the package file can be installed by the way the application was installed or not.
		bool IsSupportedPackageFile(string fileName)
		{
			var extension = Path.GetExtension(fileName).ToLowerInvariant();
			return app.PackageType switch
			{
				ApplicationPackageType.Deb => extension == ".deb",
				ApplicationPackageType.Rpm => extension == ".rpm",
				ApplicationPackageType.WindowsInstaller => extension is ".exe" or ".msi",
				_ => false,
			};
		}

		// Path of the package file in the target directory.
		public string? MovedPackageFilePath { get; private set; }

		/// <inheritdoc/>
		protected override async Task PerformOperationAsync(CancellationToken cancellationToken)
		{
			// make sure that the package has been verified, because it will be installed with administrator permission
			if (string.IsNullOrEmpty(packageResolver.SHA256) && string.IsNullOrEmpty(packageResolver.SHA512))
				throw new InvalidOperationException("Neither SHA256 nor SHA512 of update package is specified.");

			// check type of package
			var fileName = Path.GetFileName(packageResolver.PackageUri.AsNonNull().LocalPath);
			if (!this.IsSupportedPackageFile(fileName))
				throw new NotSupportedException($"Update package '{fileName}' is not supported by package type {app.PackageType}.");

			// move package
			var filePath = Path.Combine(this.TargetDirectoryPath.AsNonNull(), fileName);
			await Task.Run(() =>
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (!this.OnInstallingFile(filePath))
					throw new OperationCanceledException();
				this.ReportInstalledFilePath(filePath);
				System.IO.File.Move(this.PackageFileName.AsNonNull(), filePath, true);
			}, cancellationToken);
			this.MovedPackageFilePath = filePath;
		}
	}


	// Constants.
	// Arguments: process ID of application, directory of package, path to executable of application, command to install package.
	const string InstallPackageOnLinuxScript = "trap '' HUP; " +
		"pid=\"$1\"; dir=\"$2\"; exe=\"$3\"; shift 3; " +
		"while kill -0 \"$pid\" 2>/dev/null; do sleep 0.5; done; " +
		"\"$@\"; " +
		"rm -rf \"$dir\"; " +
		$"exec \"$exe\" {AppSuiteApplication.RestoreMainWindowsArgument}";
	const string TempUpdatePackageDirNamePrefix = "UpdatePackage-Temp-";
	const int Win32ErrorCancelled = 1223; // ERROR_CANCELLED
	static readonly string TempAutoUpdaterDirName = $"AutoUpdater-Temp-{Environment.ProcessId}";


	// Static fields.
	static readonly Regex AutoUpdaterDirNameRegex = new("^AutoUpdater\\-(?<Version>[\\d\\.]+)$", RegexOptions.IgnoreCase);
	static readonly Uri AutoUpdaterPackageManifestUri = new("https://raw.githubusercontent.com/carina-studio/AutoUpdater/master/PackageManifest-Avalonia.json");
	static readonly Version AutoUpdaterVersionSupportsAppSuiteVersion = new(2, 2, 0, 1225);
	static readonly Version AutoUpdaterVersionSupportsBaseVersion = new(1, 1, 0, 713);
	static readonly ObservableProperty<bool> HasReleasePageUriProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(HasReleasePageUri));
	static readonly ObservableProperty<bool> IsAutoUpdateSupportedProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsAutoUpdateSupported));
	static readonly ObservableProperty<bool> IsCheckingForUpdateProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsCheckingForUpdate));
	static readonly ObservableProperty<bool> IsLatestVersionProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsLatestVersion));
	static readonly ObservableProperty<bool> IsPreparingForUpdateProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsPreparingForUpdate));
	static readonly ObservableProperty<bool> IsShutdownNeededToContinueUpdateProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsShutdownNeededToContinueUpdate));
	static readonly ObservableProperty<bool> IsUpdatePreparationProgressAvailableProp = ObservableProperty.Register<ApplicationUpdater, bool>(nameof(IsUpdatePreparationProgressAvailable));
	static readonly ObservableProperty<Uri?> ReleasePageUriProp = ObservableProperty.Register<ApplicationUpdater, Uri?>(nameof(ReleasePageUri));
	static readonly ObservableProperty<string?> UpdateInformationalVersionProp = ObservableProperty.Register<ApplicationUpdater, string?>(nameof(UpdateInformationalVersion));
	static readonly ObservableProperty<Uri?> UpdatePackageUriProp = ObservableProperty.Register<ApplicationUpdater, Uri?>(nameof(UpdatePackageUri));
	static readonly ObservableProperty<string?> UpdatePreparationMessageProp = ObservableProperty.Register<ApplicationUpdater, string?>(nameof(UpdatePreparationMessage));
	static readonly ObservableProperty<double> UpdatePreparationProgressPercentageProp = ObservableProperty.Register<ApplicationUpdater, double>(nameof(UpdatePreparationProgressPercentage));
	static readonly ObservableProperty<Version?> UpdateVersionProp = ObservableProperty.Register<ApplicationUpdater, Version?>(nameof(UpdateVersion));
	static readonly ObservableProperty<string?> UpdateVersionStringProp = ObservableProperty.Register<ApplicationUpdater, string?>(nameof(UpdateVersionString));


	// Fields.
	Updater? auUpdater;
	Version? auVersion;
	readonly MutableObservableBoolean canCheckForUpdate = new(true);
	readonly MutableObservableBoolean canStartUpdating = new();
	Uri? packageManifestUri;
	Updater? packageUpdater;
	CancellationTokenSource? updatePreparationCancellationTokenSource;


	/// <summary>
	/// Initialize new <see cref="ApplicationUpdater"/> instance.
	/// </summary>
	public ApplicationUpdater() : base(IAppSuiteApplication.Current)
	{
		this.CancelUpdatingCommand = new Command(this.CancelUpdating, this.GetValueAsObservable(IsPreparingForUpdateProp));
		this.CheckForUpdateCommand = new Command(this.CheckForUpdateAsync, this.canCheckForUpdate);
		this.StartUpdatingCommand = new Command(this.StartUpdatingAsync, this.canStartUpdating);
		this.ReportUpdateInfo();
	}
	
	
	/// <summary>
	/// Get or set whether to accept application update with non-stable version or not.
	/// </summary>
	public bool AcceptNonStableApplicationUpdate
	{
		get => this.Settings.GetValueOrDefault(SettingKeys.AcceptNonStableApplicationUpdate);
		set => this.Settings.SetValue(SettingKeys.AcceptNonStableApplicationUpdate, value);
	}


	// Cancel auto updating.
	void CancelUpdating()
	{
		// check state
		this.VerifyAccess();
		this.VerifyDisposed();
		if (!this.IsPreparingForUpdate)
			return;

		this.Logger.LogWarning("Cancel auto updating");

		// cancel
		this.updatePreparationCancellationTokenSource?.Cancel();
		this.auUpdater?.Cancel();
		this.packageUpdater?.Cancel();
	}


	/// <summary>
	/// Command to cancel auto updating.
	/// </summary>
	public ICommand CancelUpdatingCommand { get; }


	// Check for update.
	async Task CheckForUpdateAsync()
	{
		// check state
		this.VerifyAccess();
		this.VerifyDisposed();
		if (this.IsCheckingForUpdate)
			return;

		// check for update
		this.canCheckForUpdate.Update(false);
		this.canStartUpdating.Update(false);
		this.SetValue(IsCheckingForUpdateProp, true);
		await this.Application.CheckForApplicationUpdateAsync();
		if (!this.IsDisposed)
		{
			this.SetValue(IsCheckingForUpdateProp, false);
			this.canCheckForUpdate.Update(true);
			this.canStartUpdating.Update(this.IsAutoUpdateSupported && !this.IsPreparingForUpdate);
		}
	}


	/// <summary>
	/// Command to check for application update.
	/// </summary>
	public ICommand CheckForUpdateCommand { get; }


	// Complete update preparation. Return True if preparation was succeeded.
	bool CompleteUpdatePreparation(UpdaterState state)
	{
		// update state
		this.SetValue(IsPreparingForUpdateProp, false);
		this.canStartUpdating.Update(!this.IsCheckingForUpdate);
		this.RefreshMessages();

		// check state
		switch (state)
		{
			case UpdaterState.Succeeded:
				return true;
			case UpdaterState.Cancelled:
				this.Logger.LogWarning("Update preparation was cancelled");
				return false;
			default:
				this.Logger.LogError("Update preparation was failed");
				this.ErrorMessageGenerated?.Invoke(this, new MessageEventArgs(this.Application.GetStringNonNull("ApplicationUpdater.FailedToPrepareForUpdate")));
				return false;
		}
	}


	/// <summary>
	/// Dispose the instance.
	/// </summary>
	/// <param name="disposing">True to release managed resources.</param>
	protected override void Dispose(bool disposing)
	{
		// cancel updating
		this.auUpdater?.Dispose();
		this.packageUpdater?.Dispose();

		// call base
		base.Dispose(disposing);
	}


	// Download the package of application and place it into given directory.
	async Task<UpdaterState> DownloadPackageAsync(IPackageResolver packageResolver, IPackageInstaller packageInstaller, string packageDirectory)
	{
		// prepare updater
		var completionSource = new TaskCompletionSource<UpdaterState>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var updater = new Updater(this.Application).Setup(it =>
		{
			it.ApplicationDirectoryPath = packageDirectory;
			it.PackageInstaller = packageInstaller;
			it.PackageResolver = packageResolver;
		});
		updater.PropertyChanged += (_, e) =>
		{
			// complete
			if (e.PropertyName == nameof(Updater.State)
				&& updater.State is UpdaterState.Cancelled or UpdaterState.Disposed or UpdaterState.Failed or UpdaterState.Succeeded)
			{
				completionSource.TrySetResult(updater.State);
			}
			if (this.IsDisposed)
				return;

			// report progress
			switch (e.PropertyName)
			{
				case nameof(Updater.DownloadedPackageSize):
				case nameof(Updater.PackageSize):
				case nameof(Updater.State):
					this.RefreshMessages();
					break;
				case nameof(Updater.Progress):
					if (this.IsPreparingForUpdate)
						this.SetValue(UpdatePreparationProgressPercentageProp, updater.Progress * 100);
					break;
			}
		};

		// download
		this.packageUpdater = updater;
		try
		{
			this.Logger.LogWarning("Start downloading update package to '{packageDirectory}'", packageDirectory);
			if (!updater.Start())
			{
				this.Logger.LogError("Failed to start downloading update package");
				return UpdaterState.Failed;
			}
			var state = await completionSource.Task;
			if (state == UpdaterState.Failed)
				this.Logger.LogError(updater.Exception, "Failed to download update package");
			return state;
		}
		finally
		{
			this.packageUpdater = null;
		}
	}


	/// <summary>
	/// Raised when error message generated.
	/// </summary>
	public event EventHandler<MessageEventArgs>? ErrorMessageGenerated;


	// Find the command to install package. Return empty command if package can be opened directly, or Null if installing package is unsupported.
	string[]? FindPackageInstallationCommand()
	{
		// find executable in system directories only because it will be run with administrator permission
		static string? FindSystemExecutable(string name)
		{
			foreach (var directory in new[] { "/usr/bin", "/bin" })
			{
				var path = Path.Combine(directory, name);
				if (System.IO.File.Exists(path))
					return path;
			}
			return null;
		}

		// open package directly on Windows
		var packageType = this.Application.PackageType;
		if (Platform.IsWindows)
			return packageType == ApplicationPackageType.WindowsInstaller ? [] : null;
		if (!Platform.IsLinux)
			return null;

		// find command to get administrator permission
		if (FindSystemExecutable("pkexec") is not { } pkexecPath)
		{
			this.Logger.LogError("Unable to find pkexec to install update package");
			return null;
		}

		// find package manager
		switch (packageType)
		{
			case ApplicationPackageType.Deb:
				if (FindSystemExecutable("apt-get") is { } aptGetPath)
					return [pkexecPath, aptGetPath, "install", "-y"];
				break;
			case ApplicationPackageType.Rpm:
				if (FindSystemExecutable("dnf") is { } dnfPath)
					return [pkexecPath, dnfPath, "install", "-y"];
				if (FindSystemExecutable("zypper") is { } zypperPath)
					return [pkexecPath, zypperPath, "--non-interactive", "install", "--allow-unsigned-rpm"];
				break;
		}
		this.Logger.LogError("Unable to find package manager to install update package with type {type}", packageType);
		return null;
	}


	// Get the effective URI of auto-updater package manifest, applying the debug-mode override when available.
	Uri GetEffectiveAutoUpdaterPackageManifestUri()
	{
		if (this.Application.IsDebugMode)
		{
			var overrideString = this.Application.Configuration.GetValueOrDefault(ConfigurationKeys.AutoUpdaterPackageManifestUriOverride);
			if (!string.IsNullOrWhiteSpace(overrideString)
				&& Uri.TryCreate(overrideString, UriKind.Absolute, out var overrideUri))
			{
				this.Logger.LogWarning("Use overridden auto updater package manifest URI '{uri}'", overrideUri);
				return overrideUri;
			}
		}
		return AutoUpdaterPackageManifestUri;
	}


	/// <summary>
	/// Check whether <see cref="ReleasePageUri"/> is valid or not.
	/// </summary>
	public bool HasReleasePageUri => this.GetValue(HasReleasePageUriProp);


	/// <summary>
	/// Check whether auto update is supported or not.
	/// </summary>
	public bool IsAutoUpdateSupported => this.GetValue(IsAutoUpdateSupportedProp);


	/// <summary>
	/// Check whether application update checking is on-going or not.
	/// </summary>
	public bool IsCheckingForUpdate => this.GetValue(IsCheckingForUpdateProp);


	/// <summary>
	/// Check whether application version is the latest or not.
	/// </summary>
	public bool IsLatestVersion => this.GetValue(IsLatestVersionProp);


	/// <summary>
	/// Check whether update preparation is on-going or not.
	/// </summary>
	public bool IsPreparingForUpdate => this.GetValue(IsPreparingForUpdateProp);


	/// <summary>
	/// Check whether shutting down is needed to continue update or not.
	/// </summary>
	public bool IsShutdownNeededToContinueUpdate => this.GetValue(IsShutdownNeededToContinueUpdateProp);


	/// <summary>
	/// Check whether value of <see cref="UpdatePreparationProgressPercentage"/> is available or not.
	/// </summary>
	public bool IsUpdatePreparationProgressAvailable => this.GetValue(IsUpdatePreparationProgressAvailableProp);


	// Launch installer or package manager to install the package. Return False if it was cancelled by user.
	Task<bool> LaunchPackageInstallationAsync(string[] installationCommand, string packageFilePath) => Task.Run(() =>
	{
		// open package directly
		var packageDirectory = Path.GetDirectoryName(packageFilePath).AsNonNull();
		if (Platform.IsWindows)
		{
			this.Logger.LogWarning("Open update package '{path}'", packageFilePath);
			try
			{
				using var process = Process.Start(new ProcessStartInfo
				{
					FileName = packageFilePath,
					UseShellExecute = true,
					WorkingDirectory = packageDirectory, // prevent keeping installation directory in use
				});
				return true;
			}
			catch (Win32Exception ex) when (ex.NativeErrorCode == Win32ErrorCancelled)
			{
				this.Logger.LogWarning("Opening update package was cancelled by user");
				return false;
			}
		}

		// install package by package manager after closing application
		this.Logger.LogWarning("Install update package '{path}' by '{command}'", packageFilePath, string.Join(' ', installationCommand));
		using var shellProcess = Process.Start(new ProcessStartInfo("/bin/sh").Also(it =>
		{
			it.ArgumentList.Add("-c");
			it.ArgumentList.Add(InstallPackageOnLinuxScript);
			it.ArgumentList.Add("sh");
			it.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
			it.ArgumentList.Add(packageDirectory);
			it.ArgumentList.Add(Environment.ProcessPath.AsNonNull());
			foreach (var arg in installationCommand)
				it.ArgumentList.Add(arg);
			it.ArgumentList.Add(packageFilePath);
		}));
		return true;
	});


	/// <summary>
    /// Get or set whether to notify user when application update found or not.
    /// </summary>
    public bool NotifyApplicationUpdate
    {
        get => this.Settings.GetValueOrDefault(SettingKeys.NotifyApplicationUpdate);
        set => this.Settings.SetValue(SettingKeys.NotifyApplicationUpdate, value);
    }


	/// <summary>
	/// Called when property of application changed.
	/// </summary>
	/// <param name="e">Event data</param>
	protected override void OnApplicationPropertyChanged(PropertyChangedEventArgs e)
	{
		base.OnApplicationPropertyChanged(e);
		if (e.PropertyName == nameof(IAppSuiteApplication.UpdateInfo))
			this.ReportUpdateInfo();
	}
	
	
	// Called when property of updater of AutoUpdater changed.
	void OnAuUpdaterPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (sender is Updater updater)
			_ = this.OnAuUpdaterPropertyChangedAsync(updater, e);
	}


	// Called when property of updater of AutoUpdater changed.
	async Task OnAuUpdaterPropertyChangedAsync(Updater updater, PropertyChangedEventArgs e)
	{
		switch (e.PropertyName)
		{
			case nameof(Updater.DownloadedPackageSize):
			case nameof(Updater.PackageSize):
				this.RefreshMessages();
				break;
			case nameof(Updater.Progress):
				if (this.IsPreparingForUpdate)
					this.SetValue(UpdatePreparationProgressPercentageProp, updater.Progress * 100);
				break;
			case nameof(Updater.State):
				this.RefreshMessages();
				switch (updater.State)
				{
					case UpdaterState.Cancelled:
					case UpdaterState.Failed:
						Global.RunWithoutErrorAsync(() =>
						{
							var tempDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, TempAutoUpdaterDirName);
							this.Logger.LogWarning("Delete auto updater download directory '{tempDirectory}'", tempDirectory);
							System.IO.Directory.Delete(tempDirectory, true);
						});
						await this.OnUpdatePreparationCompletedAsync(updater.State, updater.ApplicationDirectoryPath.AsNonNull(), updater.PackageResolver?.PackageVersion);
						break;
					case UpdaterState.Succeeded:
						// rename to final auto updater directory
						var tempDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, TempAutoUpdaterDirName);
						var finalDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, $"AutoUpdater-{this.auVersion}");
						var success = await Task.Run(() =>
						{
							var retryCount = 20;
							while (true)
							{
								try
								{
									this.Logger.LogDebug("Rename auto updater directory from '{tempDirectory}' to '{finalDirectory}'", tempDirectory, finalDirectory);
									System.IO.Directory.Move(tempDirectory, finalDirectory);
									return true;
								}
								catch (Exception ex)
								{
									if (this.updatePreparationCancellationTokenSource?.IsCancellationRequested == true)
									{
										Global.RunWithoutError(() => System.IO.Directory.Delete(tempDirectory, true));
										return false;
									}
									if (retryCount > 0)
									{
										--retryCount;
										this.Logger.LogError(ex, "Unable to rename auto updater directory from '{tempDirectory}' to '{finalDirectory}', try again", tempDirectory, finalDirectory);
										Thread.Sleep(500);
									}
									else
									{
										this.Logger.LogError(ex, "Unable to rename auto updater directory from '{tempDirectory}' to '{finalDirectory}'", tempDirectory, finalDirectory);
										Global.RunWithoutError(() => System.IO.Directory.Delete(tempDirectory, true));
										return false;
									}
								}
							}
						});

						// complete
						if (this.updatePreparationCancellationTokenSource?.IsCancellationRequested == true)
						{
							Global.RunWithoutErrorAsync(() => System.IO.Directory.Delete(tempDirectory, true));
							await this.OnUpdatePreparationCompletedAsync(UpdaterState.Cancelled, "", updater.PackageResolver?.PackageVersion);
						}
						else if (success)
							await this.OnUpdatePreparationCompletedAsync(UpdaterState.Succeeded, finalDirectory, updater.PackageResolver?.PackageVersion);
						else
							await this.OnUpdatePreparationCompletedAsync(UpdaterState.Failed, "", updater.PackageResolver?.PackageVersion);
						break;
				}
				break;
		}
	}
		
		
	/// <summary>
	/// Called to check whether the application can be updated to specific version automatically or not.
	/// </summary>
	/// <param name="version">Version to upgrade to.</param>
	/// <returns>True if the application can be updated automatically, or False otherwise.</returns>
	protected virtual bool OnCheckAutoUpdateSupport(Version version) => true;


	/// <summary>
	/// Called when property changed.
	/// </summary>
	/// <param name="property">Changed property.</param>
	/// <param name="oldValue">Old value.</param>
	/// <param name="newValue">New value.</param>
	protected override void OnPropertyChanged(ObservableProperty property, object? oldValue, object? newValue)
	{
		base.OnPropertyChanged(property, oldValue, newValue);
		if (property == ReleasePageUriProp)
			this.SetValue(HasReleasePageUriProp, newValue is not null);
		else if (property == UpdatePreparationProgressPercentageProp)
			this.SetValue(IsUpdatePreparationProgressAvailableProp, double.IsFinite(this.UpdatePreparationProgressPercentage));
	}


	/// <inheritdoc/>
    protected override void OnSettingChanged(SettingChangedEventArgs e)
    {
        base.OnSettingChanged(e);
        if (e.Key == SettingKeys.AcceptNonStableApplicationUpdate)
            this.OnPropertyChanged(nameof(AcceptNonStableApplicationUpdate));
		else if (e.Key == SettingKeys.NotifyApplicationUpdate)
			this.OnPropertyChanged(nameof(NotifyApplicationUpdate));
	}


	// Called when update preparation completed.
	async Task OnUpdatePreparationCompletedAsync(UpdaterState state, string autoUpdaterDirectory, Version? autoUpdaterVersion)
	{
		// release updater
		this.auUpdater?.Let(it =>
		{
			it.PropertyChanged -= this.OnAuUpdaterPropertyChanged;
			it.Dispose();
			this.auUpdater = null;
		});

		// complete preparation
		if (!this.CompleteUpdatePreparation(state))
			return;

		// prepare auto updater
		var autoUpdaterPath = autoUpdaterDirectory.Let(it =>
		{
			if (Platform.IsWindows)
				return Path.Combine(it, "AutoUpdater.Avalonia.exe");
			if (Platform.IsMacOS)
				return Path.Combine(it, "AutoUpdater.Avalonia.app/Contents/MacOS/AutoUpdater.Avalonia");
			return Path.Combine(it, "AutoUpdater.Avalonia");
		});
		if (Platform.IsLinux)
		{
			try
			{
				await Task.Run(() => 
				{
#pragma warning disable CA1416
					System.IO.File.SetUnixFileMode(autoUpdaterPath, System.IO.File.GetUnixFileMode(autoUpdaterPath) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute);
#pragma warning restore CA1416
				});
			}
			catch (Exception ex)
			{
				this.Logger.LogError(ex, "Unable to mark '{autoUpdaterPath}' as executable", autoUpdaterPath);
			}
		}

		// start auto updater
		try
		{
			var currentProcess = Process.GetCurrentProcess();
			var mainModule = currentProcess.MainModule;
			if (mainModule is null)
			{
				this.Logger.LogError("Unable to get information of current process");
				this.ErrorMessageGenerated?.Invoke(this, new MessageEventArgs(this.Application.GetStringNonNull("ApplicationUpdater.FailedToPrepareForUpdate")));
				return;
			}
			var useDarkMode = this.Application.EffectiveThemeMode == ThemeMode.Dark;
			this.Logger.LogWarning("Start auto updater");
			using var process = Process.Start(new ProcessStartInfo().Also(it =>
			{
				// get accent color
				var accentColor = Colors.Transparent;
				(this.Application as AppSuiteApplication)?.Let(app =>
				{
					if (app.TryGetResource("SystemAccentColor", out Color? color))
						accentColor = color.Value;
				});

				// get screen scale factor
				var screenScaleFactor = 0.0;
				if (Platform.IsLinux)
					double.TryParse(Environment.GetEnvironmentVariable("AVALONIA_GLOBAL_SCALE_FACTOR"), CultureInfo.InvariantCulture, out screenScaleFactor);

				// get application directory
				var appDirectory = Global.Run(() =>
				{
					var directory = Path.GetDirectoryName(mainModule.FileName);
					if (!Platform.IsMacOS || directory?.EndsWith(".app/Contents/MacOS") != true)
						return directory;
					return directory[..^15];
				});

				// prepare arguments
				var argsBuilder = new StringBuilder($"-culture {this.Application.CultureInfo}" +
					$" {(useDarkMode ? "-dark-mode" : "")}" +
					$" -directory \"{appDirectory}\"" +
					$" -name \"{this.Application.Name}\"" +
					(autoUpdaterVersion >= AutoUpdaterVersionSupportsBaseVersion
						? $" -base-version {this.Application.Assembly.GetName().Version?.ToString() ?? "0.0.0.0"}"
						: ""
					) +
					$" -package-manifest \"{this.packageManifestUri}\"" +
					$" -wait-for-process {currentProcess.Id}");
				mainModule.FileName.Let(it =>
				{
					argsBuilder.AppendFormat(" -executable \"{0}\"", it);
					argsBuilder.AppendFormat(" -executable-args \"{0}\"", AppSuiteApplication.RestoreMainWindowsArgument);
				});
				if (accentColor.A > 0)
					argsBuilder.AppendFormat(" -accent-color #{0:x2}{1:x2}{2:x2}{3:x2}", accentColor.A, accentColor.R, accentColor.G, accentColor.B);
				if (double.IsFinite(screenScaleFactor) && screenScaleFactor > 0.0)
					argsBuilder.AppendFormat(CultureInfo.InvariantCulture, " -screen-scale-factor {0:F2}", screenScaleFactor);
				if (this.Application.IsDebugMode)
					argsBuilder.Append(" -debug-mode");
				if (Platform.IsMacOS)
					argsBuilder.Append(" -discard-unrelated-files");
				if (autoUpdaterVersion >= AutoUpdaterVersionSupportsAppSuiteVersion
				    && this.GetType().Assembly.GetName().Version is { } asVersion)
				{
					argsBuilder.AppendFormat(" -app-suite-version {0}", asVersion);
				}
				it.Arguments = argsBuilder.ToString();
				it.FileName = autoUpdaterPath;
			}));
		}
		catch (Exception ex)
		{
			this.Logger.LogError(ex, "Unable to start auto updater");
			this.ErrorMessageGenerated?.Invoke(this, new MessageEventArgs(this.Application.GetStringNonNull("ApplicationUpdater.FailedToStartAutoUpdater")));
			return;
		}

		// shutdown
		this.Logger.LogWarning("Need to shutdown to continue updating");
		this.SetValue(IsShutdownNeededToContinueUpdateProp, true);
	}


	// Refresh messages according to current state.
	void RefreshMessages()
	{
		if (this.IsDisposed)
			return;
		if (this.IsPreparingForUpdate)
		{
			var updater = this.packageUpdater ?? this.auUpdater;
			if (updater?.State == UpdaterState.DownloadingPackage)
			{
				var messageKey = this.packageUpdater is not null
					? "ApplicationUpdater.DownloadingUpdatePackage"
					: "ApplicationUpdater.DownloadingAutoUpdater";
				var downloadedSizeString = updater.DownloadedPackageSize.ToFileSizeString();
				var packageSize = updater.PackageSize.GetValueOrDefault();
				this.SetValue(UpdatePreparationMessageProp, packageSize > 0 
					? this.Application.GetFormattedString(messageKey, $"{downloadedSizeString} / {packageSize.ToFileSizeString()}") 
					: this.Application.GetFormattedString(messageKey, downloadedSizeString));
			}
			else
				this.SetValue(UpdatePreparationMessageProp, this.Application.GetString("ApplicationUpdater.PreparingForUpdate"));
		}
		else
			this.SetValue(UpdatePreparationMessageProp, null);
	}


	/// <summary>
	/// Get URI of update releasing page.
	/// </summary>
	public Uri? ReleasePageUri => this.GetValue(ReleasePageUriProp);


	// Report current application update info.
	void ReportUpdateInfo()
	{
		var updateInfo = this.Application.UpdateInfo;
		if (updateInfo is null)
		{
			this.canStartUpdating.Update(false);
			this.packageManifestUri = null;
			this.ResetValue(IsAutoUpdateSupportedProp);
			this.SetValue(IsLatestVersionProp, true);
			this.ResetValue(ReleasePageUriProp);
			this.ResetValue(UpdateInformationalVersionProp);
			this.ResetValue(UpdatePackageUriProp);
			this.ResetValue(UpdateVersionProp);
			this.ResetValue(UpdateVersionStringProp);
		}
		else
		{
			this.SetValue(IsAutoUpdateSupportedProp, this.Application.IsApplicationUpdateSupported
				&& this.OnCheckAutoUpdateSupport(updateInfo.Version));
			this.SetValue(IsLatestVersionProp, false);
			this.SetValue(ReleasePageUriProp, updateInfo.ReleasePageUri);
			this.SetValue(UpdateInformationalVersionProp, updateInfo.InformationalVersion);
			this.SetValue(UpdatePackageUriProp, updateInfo.PackageUri);
			this.SetValue(UpdateVersionProp, updateInfo.Version);
			this.SetValue(UpdateVersionStringProp, updateInfo.InformationalVersion.Let(it =>
			{
				if (string.IsNullOrWhiteSpace(it))
					return updateInfo.Version.ToString();
				return it;
			}));
			this.canStartUpdating.Update(IsAutoUpdateSupported && !this.IsPreparingForUpdate && !this.IsCheckingForUpdate);
			this.packageManifestUri = updateInfo.PackageManifestUri;
		}
	}


	// Start auto updating.
	async Task StartUpdatingAsync()
	{
		// check state
		this.VerifyAccess();
		this.VerifyDisposed();
		if (!this.Application.IsApplicationUpdateSupported)
		{
			this.Logger.LogWarning("Cannot update application automatically because application update is not supported");
			return;
		}
		if (!this.canStartUpdating.Value
			|| !this.IsAutoUpdateSupported
			|| this.IsPreparingForUpdate
			|| this.packageManifestUri is null)
		{
			return;
		}

		// update state
		this.canStartUpdating.Update(false);
		this.SetValue(UpdatePreparationProgressPercentageProp, double.NaN);
		this.SetValue(IsPreparingForUpdateProp, true);

		// update message
		this.RefreshMessages();

		// update by installer or package manager
		if (this.Application.InstallationMode == ApplicationInstallationMode.PackageManager)
		{
			await this.StartUpdatingByPackageAsync(this.packageManifestUri);
			return;
		}

		// find local version of auto updater
		var localAuVersion = await Task.Run(() =>
		{
			try
			{
				var latestVersion = (Version?)null;
				foreach (var path in System.IO.Directory.EnumerateDirectories(this.Application.RootPrivateDirectoryPath))
				{
					var match = AutoUpdaterDirNameRegex.Match(Path.GetFileName(path));
					if (match.Success)
					{
						if (Version.TryParse(match.Groups["Version"].Value, out var version)
							&& (latestVersion is null || version > latestVersion))
						{
							latestVersion = version;
						}
					}
				}
				return latestVersion;
			}
			catch (Exception ex)
			{
				this.Logger.LogError(ex, "Error occurred while deleting auto updater");
				return null;
			}
		});

		// resolve info of auto updater
		this.updatePreparationCancellationTokenSource = new CancellationTokenSource();
		var auPackageManifestUri = this.GetEffectiveAutoUpdaterPackageManifestUri();
		var auPackageResolver = new JsonPackageResolver(this.Application, localAuVersion) { Source = new WebRequestStreamProvider(auPackageManifestUri) };
		try
		{
			await auPackageResolver.StartAndWaitAsync(this.updatePreparationCancellationTokenSource.Token);
		}
		catch (TaskCanceledException)
		{ }
		catch (Exception ex)
		{
			this.Logger.LogError(ex, "Failed to resolve package info of auto updater");
		}
		if (this.IsDisposed)
			return;
		if (this.updatePreparationCancellationTokenSource.IsCancellationRequested)
		{
			await this.OnUpdatePreparationCompletedAsync(UpdaterState.Cancelled, "", auPackageResolver.PackageVersion);
			return;
		}

		// delete current auto updater version
		this.auVersion = auPackageResolver.PackageVersion;
		var isAutoUpdaterInstalled = false;
		await Task.Run(() =>
		{
			try
			{
				foreach (var path in System.IO.Directory.EnumerateDirectories(this.Application.RootPrivateDirectoryPath))
				{
					var match = AutoUpdaterDirNameRegex.Match(Path.GetFileName(path));
					if (match.Success)
					{
						if (Version.TryParse(match.Groups["Version"].Value, out var version) && version == auPackageResolver.PackageVersion)
						{
							isAutoUpdaterInstalled = true;
							continue;
						}
						try
						{
							this.Logger.LogDebug("Delete auto updater '{path}'", path);
							System.IO.Directory.Delete(path, true);
						}
						catch (Exception ex)
						{
							this.Logger.LogError(ex, "Failed to delete auto updater '{path}'", path);
						}
					}
				}
			}
			catch (Exception ex)
			{
				this.Logger.LogError(ex, "Error occurred while deleting auto updater");
			}
		});
		if (this.IsDisposed)
			return;
		if (this.updatePreparationCancellationTokenSource.IsCancellationRequested)
		{
			await this.OnUpdatePreparationCompletedAsync(UpdaterState.Cancelled, "", auPackageResolver.PackageVersion);
			return;
		}

		// continue updating if auto updater is already installed
		if (isAutoUpdaterInstalled)
		{
			this.Logger.LogDebug("Auto updater {packageVersion} is already installed before", auPackageResolver.PackageVersion);
			await this.OnUpdatePreparationCompletedAsync(UpdaterState.Succeeded, Path.Combine(this.Application.RootPrivateDirectoryPath, $"AutoUpdater-{auPackageResolver.PackageVersion}"), auPackageResolver.PackageVersion);
			return;
		}

		// create directory to download auto updater
		var tempAutoUpdaterDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, TempAutoUpdaterDirName);
		await Task.Run(() =>
		{
			try
			{
				System.IO.Directory.CreateDirectory(tempAutoUpdaterDirectory);
			}
			catch (Exception ex)
			{
				this.Logger.LogError(ex, "Fail to create '{tempAutoUpdaterDirectory}'", tempAutoUpdaterDirectory);
			}
		});
		if (this.IsDisposed)
			return;
		if (this.updatePreparationCancellationTokenSource.IsCancellationRequested)
		{
			await this.OnUpdatePreparationCompletedAsync(UpdaterState.Cancelled, "", auPackageResolver.PackageVersion);
			return;
		}

		// download auto updater
		this.auUpdater = new Updater(this.Application)
		{
			ApplicationDirectoryPath = tempAutoUpdaterDirectory,
			PackageInstaller = new ZipPackageInstaller(this.Application),
			PackageResolver = new JsonPackageResolver(this.Application, localAuVersion) { Source = new WebRequestStreamProvider(auPackageManifestUri) },
		};
		this.Logger.LogWarning("Start downloading auto updater to '{tempAutoUpdaterDirectory}'", tempAutoUpdaterDirectory);
		this.auUpdater.PropertyChanged += this.OnAuUpdaterPropertyChanged;
		if (!this.auUpdater.Start())
		{
			this.Logger.LogError("Failed to start downloading auto updater");
			await this.OnUpdatePreparationCompletedAsync(UpdaterState.Failed, "", auPackageResolver.PackageVersion);
		}
	}


	// Download the package of application and start updating by launching installer or package manager.
	async Task StartUpdatingByPackageAsync(Uri packageManifestUri)
	{
		// find command to install package
		var cancellationTokenSource = new CancellationTokenSource();
		this.updatePreparationCancellationTokenSource = cancellationTokenSource;
		var installationCommand = await Task.Run(this.FindPackageInstallationCommand);
		if (this.IsDisposed)
			return;
		if (installationCommand is null)
		{
			this.Logger.LogError("Installing update package with type {type} is unsupported", this.Application.PackageType);
			this.CompleteUpdatePreparation(UpdaterState.Failed);
			return;
		}

		// create directory to place package, the package left by previous updating is no longer needed
		var packageDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, $"{TempUpdatePackageDirNamePrefix}{Environment.ProcessId}");
		var isPackageDirectoryCreated = await Task.Run(() =>
		{
			try
			{
				foreach (var path in System.IO.Directory.EnumerateDirectories(this.Application.RootPrivateDirectoryPath, $"{TempUpdatePackageDirNamePrefix}*"))
				{
					this.Logger.LogDebug("Delete update package directory '{path}'", path);
					try
					{
						System.IO.Directory.Delete(path, true);
					}
					catch (Exception ex)
					{
						this.Logger.LogWarning(ex, "Failed to delete update package directory '{path}'", path);
					}
				}
				System.IO.Directory.CreateDirectory(packageDirectory);
				return true;
			}
			catch (Exception ex)
			{
				this.Logger.LogError(ex, "Failed to create update package directory '{path}'", packageDirectory);
				return false;
			}
		});
		void DeletePackageDirectory() =>
			Global.RunWithoutErrorAsync(() => System.IO.Directory.Delete(packageDirectory, true));
		if (this.IsDisposed)
		{
			DeletePackageDirectory();
			return;
		}
		if (!isPackageDirectoryCreated || cancellationTokenSource.IsCancellationRequested)
		{
			DeletePackageDirectory();
			this.CompleteUpdatePreparation(isPackageDirectoryCreated ? UpdaterState.Cancelled : UpdaterState.Failed);
			return;
		}

		// download and verify package
		using var packageResolver = new JsonPackageResolver(this.Application, null).Setup(it =>
			it.Source = new WebRequestStreamProvider(packageManifestUri));
		using var packageInstaller = new PackageFileInstaller(this.Application, packageResolver);
		var state = await this.DownloadPackageAsync(packageResolver, packageInstaller, packageDirectory);
		if (this.IsDisposed)
		{
			DeletePackageDirectory();
			return;
		}
		if (state == UpdaterState.Succeeded && cancellationTokenSource.IsCancellationRequested)
			state = UpdaterState.Cancelled;
		if (!this.CompleteUpdatePreparation(state))
		{
			DeletePackageDirectory();
			return;
		}

		// launch installer or package manager
		this.canStartUpdating.Update(false);
		try
		{
			var isLaunched = await this.LaunchPackageInstallationAsync(installationCommand, packageInstaller.MovedPackageFilePath.AsNonNull());
			if (this.IsDisposed)
				return;
			if (!isLaunched)
			{
				DeletePackageDirectory();
				this.canStartUpdating.Update(!this.IsCheckingForUpdate);
				return;
			}
		}
		catch (Exception ex)
		{
			this.Logger.LogError(ex, "Unable to launch installer or package manager");
			DeletePackageDirectory();
			if (!this.IsDisposed)
			{
				this.canStartUpdating.Update(!this.IsCheckingForUpdate);
				this.ErrorMessageGenerated?.Invoke(this, new MessageEventArgs(this.Application.GetStringNonNull("ApplicationUpdater.FailedToStartInstaller")));
			}
			return;
		}

		// shutdown
		this.Logger.LogWarning("Need to shutdown to continue updating");
		this.SetValue(IsShutdownNeededToContinueUpdateProp, true);
	}


	/// <summary>
	/// Command to start updating application.
	/// </summary>
	public ICommand StartUpdatingCommand { get; }
	
	
	/// <summary>
	/// Get information version which application can be updated to.
	/// </summary>
	public string? UpdateInformationalVersion => this.GetValue(UpdateInformationalVersionProp);


	/// <summary>
	/// Get URI of update package.
	/// </summary>
	public Uri? UpdatePackageUri => this.GetValue(UpdatePackageUriProp);


	/// <summary>
	/// Get message to describe the status of update preparation.
	/// </summary>
	public string? UpdatePreparationMessage => this.GetValue(UpdatePreparationMessageProp);


	/// <summary>
	/// Get current progress percentage of update preparation.
	/// </summary>
	public double UpdatePreparationProgressPercentage => this.GetValue(UpdatePreparationProgressPercentageProp);


	/// <summary>
	/// Get version which application can be updated to.
	/// </summary>
	public Version? UpdateVersion => this.GetValue(UpdateVersionProp);


	/// <summary>
	/// Get proper string to describe version which application can be updated to.
	/// </summary>
	public string? UpdateVersionString => this.GetValue(UpdateVersionStringProp);
}
