namespace CarinaStudio.AppSuite;

/// <summary>
/// Type of package which the application was installed from.
/// </summary>
public enum ApplicationPackageType
{
    /// <summary>
    /// Unknown, or the application was not installed from a package.
    /// </summary>
    Unknown,
    /// <summary>
    /// Debian package (.deb).
    /// </summary>
    Deb,
    /// <summary>
    /// RPM package (.rpm).
    /// </summary>
    Rpm,
    /// <summary>
    /// Windows Installer package (.msi) or setup program (.exe).
    /// </summary>
    WindowsInstaller,
}
