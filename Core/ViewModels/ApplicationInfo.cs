using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CarinaStudio.Collections;
using CarinaStudio.Data.Converters;
using CarinaStudio.Logging;
using CarinaStudio.Threading;
using CarinaStudio.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CarinaStudio.AppSuite.ViewModels;

/// <summary>
/// View-model of application information UI.
/// </summary>
public class ApplicationInfo : ViewModel<IAppSuiteApplication>
{
    /// <summary>
    /// Define property of <see cref="Badges"/>.
    /// </summary>
    public static readonly ObservableProperty<IList<IImage>> BadgesProp = ObservableProperty.Register<ApplicationInfo, IList<IImage>>(nameof(Badges), Array.Empty<IImage>());
    /// <summary>
    /// Define property of <see cref="BannerImage"/>.
    /// </summary>
    public static readonly ObservableProperty<IImage?> BannerImageProp = ObservableProperty.Register<ApplicationInfo, IImage?>(nameof(BannerImage), null);
    /// <summary>
    /// Define property of <see cref="BannerImageHeightScale"/>.
    /// </summary>
    public static readonly ObservableProperty<double> BannerImageHeightScaleProp = ObservableProperty.Register<ApplicationInfo, double>(nameof(BannerImageHeightScale), 1.0);
    /// <summary>
    /// Define property of <see cref="BannerImageOpacity"/>.
    /// </summary>
    public static readonly ObservableProperty<double> BannerImageOpacityProp = ObservableProperty.Register<ApplicationInfo, double>(nameof(BannerImageOpacity), 1.0);
    
    
    /// <summary>
    /// Creator of application icon.
    /// </summary>
    public enum ApplicationIconCreator
    {
        /// <summary>
        /// None.
        /// </summary>
        None,
        /// <summary>
        /// Freepik.
        /// </summary>
        Freepik,
    }


    /// <summary>
    /// Website of application icon.
    /// </summary>
    public enum ApplicationIconWebSite
    {
        /// <summary>
        /// None.
        /// </summary>
        None,
        /// <summary>
        /// Flaticon.
        /// </summary>
        Flaticon,
    }
    
    
    // Static fields.
    static readonly IValueConverter AppReleasingTypeConverter = new Converters.EnumConverter(IAppSuiteApplication.Current, typeof(ApplicationReleasingType));
    static readonly Regex InformationalVersionRegex = new("^(?<Version>.+)(\\+[a-z0-9]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);


    /// <summary>
    /// Initialize new <see cref="ApplicationInfo"/> instance.
    /// </summary>
    public ApplicationInfo() : base(IAppSuiteApplication.Current)
    {
        // get system info
        _ = Task.Run(() =>
        {
            var version = Platform.GetInstalledRuntimeVersion();
            if (version is not null)
            {
                this.SynchronizationContext.Post(() =>
                {
                    if (!this.IsDisposed)
                    {
                        this.InstalledFrameworkVersion = version;
                        this.OnPropertyChanged(nameof(InstalledFrameworkVersion));
                        this.IsFrameworkInstalled = true;
                        this.OnPropertyChanged(nameof(IsFrameworkInstalled));
                    }
                });
            }
        });
        
        // get informational version name
        this.InformationalVersion = Global.Run(() =>
        {
            var version = Assembly.GetEntryAssembly().AsNonNull().GetCustomAttribute(typeof(AssemblyInformationalVersionAttribute))?.Let(attr =>
            {
                var version = ((AssemblyInformationalVersionAttribute)attr).InformationalVersion;
                var matcher = InformationalVersionRegex.Match(version);
                if (matcher.Success)
                    return matcher.Groups["Version"].Value;
                return version;
            }) ?? this.Version.ToString();
            if (this.ReleasingType == ApplicationReleasingType.Stable)
                return version;
            var releasingType = AppReleasingTypeConverter.Convert<string?>(this.ReleasingType);
            return $"{version} {releasingType}";
        });

        // get assemblies
        var appAssembly = this.Application.Assembly;
        // ReSharper disable InvokeAsExtensionMethod
        this.Assemblies = ListExtensions.AsReadOnly(AppDomain.CurrentDomain.GetAssemblies()
            .Where(it => it != appAssembly && !it.IsDynamic && it.GetName().Name?.StartsWith("ℛ*") == false)
            .OrderBy(it => it.GetName().Name, StringComparer.InvariantCulture)
            .ToArray());
        // ReSharper restore InvokeAsExtensionMethod
    }


    /// <summary>
    /// Get assemblies of this application.
    /// </summary>
    public IList<Assembly> Assemblies { get; }


    /// <summary>
    /// Get list of badge of application.
    /// </summary>
    public IList<IImage> Badges => this.GetValue(BadgesProp);


    /// <summary>
    /// Get image for the banner.
    /// </summary>
    public IImage? BannerImage => this.GetValue(BannerImageProp);


    /// <summary>
    /// Get scale applied on the height of banner image.
    /// </summary>
    public double BannerImageHeightScale => this.GetValue(BannerImageHeightScaleProp);


    /// <summary>
    /// Get opacity applied on the <see cref="BannerImage"/>.
    /// </summary>
    public double BannerImageOpacity => this.GetValue(BannerImageOpacityProp);


    /// <summary>
    /// Export application logs to given file.
    /// </summary>
    /// <param name="outputFileName">Name of file to output logs to.</param>
    /// <returns>Task to export logs and get whether logs are exported successfully or not.</returns>
    public virtual Task<bool> ExportLogs(string outputFileName) => Task.Run(() =>
    {
        // create directory for log files to export
        var random = new Random();
        var rootLogDirectory = Path.Combine(this.Application.RootPrivateDirectoryPath, "Log");
        var exportLogDirectory = Path.Combine(rootLogDirectory, $"Export-{DateTime.UtcNow.Ticks}-{random.Next()}");
        try
        {
            if (this.Application.IsDebugMode)
                this.Logger.LogDebug("Create directory '{exportLogDirectory}' for log files to export", exportLogDirectory);
            Directory.CreateDirectory(exportLogDirectory);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to create directory '{exportLogDirectory}' for log files to export", exportLogDirectory);
            return false;
        }

        // copy logs files
        try
        {
            foreach (var filePath in Directory.EnumerateFiles(rootLogDirectory))
            {
                var fileName = Path.GetFileName(filePath);
                if (this.Application.IsDebugMode)
                    this.Logger.LogDebug("Copy '{fileName}' to export directory", fileName);
                File.Copy(filePath, Path.Combine(exportLogDirectory, fileName));
            }
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to copy log files to directory '{exportLogDirectory}'", exportLogDirectory);
            Global.RunWithoutError(() => Directory.Delete(exportLogDirectory, true));
            return false;
        }

        // archive log files
        try
        {
            if (File.Exists(outputFileName))
            {
                this.Logger.LogWarning("Delete '{outputFileName}' before archiving log file", outputFileName);
                File.Delete(outputFileName);
            }
            ZipFile.CreateFromDirectory(exportLogDirectory, outputFileName, CompressionLevel.Optimal, false);
            return true;
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Failed to export logs to '{outputFileName}'", outputFileName);
            return false;
        }
        finally 
        {
            Global.RunWithoutError(() => Directory.Delete(exportLogDirectory, true));
        }
    });


    /// <summary>
    /// Version of .NET currently used by application.
    /// </summary>
    public Version FrameworkVersion { get; } = Environment.Version;


    /// <summary>
    /// Get URI of project on GitHub.
    /// </summary>
    // ReSharper disable once UnassignedGetOnlyAutoProperty
    public virtual Uri? GitHubProjectUri { get; }


    /// <summary>
    /// Get application icon.
    /// </summary>
    public virtual Bitmap Icon
    {
        get
        {
            if (field is not null)
                return field;
            if (this.Application is AppSuiteApplication asApp)
                field = asApp.OpenApplicationIconStream().Use(it => new Bitmap(it));
            else
                throw new NotImplementedException("Cannot load default icon.");
            return field;
        }
    }


    /// <summary>
    /// Get creator of application icon.
    /// </summary>
    public virtual ApplicationIconCreator IconCreator => ApplicationIconCreator.None;


    /// <summary>
    /// Get website of application icon.
    /// </summary>
    public virtual ApplicationIconWebSite IconWebSite => ApplicationIconWebSite.None;
    
    
    /// <summary>
    /// Get informational version name.
    /// </summary>
    public string InformationalVersion { get; }


    /// <summary>
    /// Version of .NET installed on device.
    /// </summary>
    public Version? InstalledFrameworkVersion { get; private set; }


    /// <summary>
    /// Check whether .NET has been installed on device or not.
    /// </summary>
    public bool IsFrameworkInstalled { get; private set; }


    /// <summary>
    /// CHeck whether application is open source based or not.
    /// </summary>
    public virtual bool IsOpenSourceBased => true;


    /// <summary>
    /// Get name of application.
    /// </summary>
    public string Name => this.Application.Name;


    /// <summary>
    /// Description of operating system.
    /// </summary>
    public string OperatingSystemDescription { get; } = Global.Run(() =>
    {
        var osArchName = RuntimeInformation.OSArchitecture.ToString().ToUpperInvariant();
        var osVersion = Environment.OSVersion.Version;
        if (Platform.IsWindows)
        {
            return Platform.WindowsVersion switch
            {
                WindowsVersion.Windows11 => "Windows 11",
                WindowsVersion.Windows10 => "Windows 10",
                WindowsVersion.Windows8 => "Windows 8",
                WindowsVersion.Windows7 => "Windows 7",
                _ => "Windows",
            } + $" ({osVersion}, {osArchName})";
        }
        if (Platform.IsMacOS)
            return $"macOS {osVersion} ({osArchName})";
        if (Platform.IsLinux)
        {
            return Platform.LinuxDistribution switch
            {
                LinuxDistribution.Debian => $"Debian (Linux kernel {osVersion}, {osArchName})",
                LinuxDistribution.Fedora => $"Fedora (Linux kernel {osVersion}, {osArchName})",
                LinuxDistribution.Ubuntu => $"Ubuntu (Linux kernel {osVersion}, {osArchName})",
                _ => $"Linux kernel {osVersion} ({osArchName})",
            };
        }
        return $"{RuntimeInformation.OSDescription} ({osArchName})";
    });


    /// <summary>
    /// Get URI of PayPal for donation.
    /// </summary>
    // ReSharper disable once UnassignedGetOnlyAutoProperty
    public virtual Uri? PayPalUri { get; }


    /// <summary>
    /// Get all ID of products.
    /// </summary>
    public virtual IList<string> Products { get; } = Array.Empty<string>();


    /// <summary>
    /// Get type of application releasing.
    /// </summary>
    public ApplicationReleasingType ReleasingType => this.Application.ReleasingType;


    /// <summary>
    /// Get application version.
    /// </summary>
    public Version Version { get; } = Assembly.GetEntryAssembly().AsNonNull().GetName().Version.AsNonNull();


    /// <summary>
    /// Get URI of application website.
    /// </summary>
    // ReSharper disable once UnassignedGetOnlyAutoProperty
    public virtual Uri? WebsiteUri { get; }
}
