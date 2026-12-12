using Avalonia;
using CarinaStudio.AppSuite.Native;
using CarinaStudio.MacOS.AppKit;
using CarinaStudio.MacOS.ObjectiveC;
using System;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Extensions for <see cref="Avalonia.Controls.Window"/>.
/// </summary>
public static class WindowExtensions
{
	/// <summary>
	/// Activate window and bring window to foreground.
	/// </summary>
	/// <param name="window"><see cref="Avalonia.Controls.Window"/>.</param>
	public static void ActivateAndBringToFront(this Avalonia.Controls.Window window)
	{
		window.VerifyAccess();
		window.Activate();
		if (Platform.IsWindows)
			Win32.SetForegroundWindow((window.TryGetPlatformHandle()?.Handle).GetValueOrDefault());
	}


	// Get ID of the desktop which contains the window, or null if it is unknown.
	internal static object? GetDesktopId(this Avalonia.Controls.Window window)
	{
		// get from virtual desktop on Windows
		if (Platform.IsWindows)
			return (IAppSuiteApplication.CurrentOrNull as AppSuiteApplication)?.GetWindowsVirtualDesktopId(window);
		if (Platform.IsNotMacOS)
			return null;

		// get from space of the NSWindow kept by main window on macOS
		if (window is MainWindow mainWindow)
		{
			var nsWindow = mainWindow.GetOrCreateNSWindow();
			if (nsWindow is not null && Native.MacOS.TryGetWindowSpaceId(nsWindow, out var mainWindowSpaceId))
				return mainWindowSpaceId;
			return null;
		}

		// get from space of a temporary NSWindow on macOS
		var handle = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
		if (handle == IntPtr.Zero)
			return null;
		using var tempNSWindow = NSObject.FromHandle<NSWindow>(handle);
		if (tempNSWindow is not null && Native.MacOS.TryGetWindowSpaceId(tempNSWindow, out var spaceId))
			return spaceId;
		return null;
	}


	/// <summary>
	/// Get size of system decorations.
	/// </summary>
	/// <param name="window"><see cref="Avalonia.Controls.Window"/>.</param>
	/// <returns>Size of system decorations.</returns>
	public static Thickness GetSystemDecorationSizes(this Avalonia.Controls.Window window)
    {
		var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
		if (screen == null)
			return default;
		var scaling = screen.Scaling;
		if (Platform.IsLinux)
			return new Thickness(0, 75 / scaling, 0, 0); // Ubuntu
		if (Platform.IsWindows)
        {
            if (Win32.GetWindowRect((window.TryGetPlatformHandle()?.Handle).GetValueOrDefault(), out var rect))
            {
				var clientSize = window.ClientSize;
				var windowWidth = (rect.right - rect.left) / scaling;
				var windowHeight = (rect.bottom - rect.top) / scaling;
				var borderWidth = Math.Max(0, (windowWidth - clientSize.Width) / 2);
				return new Thickness(borderWidth, Math.Max(0, windowHeight - clientSize.Height - borderWidth), borderWidth, borderWidth);
			}
        }
		return default;
	}


	/// <summary>
	/// Hide all buttons on caption (title bar) of window.
	/// </summary>
	/// <param name="window">Window.</param>
	public static void HideCaptionButtons(this Avalonia.Controls.Window window)
	{
		var handle = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
		if (handle == default)
			return;
		if (Platform.IsWindows)
		{
			var style = (Win32.WS)Win32.GetWindowLong(handle, Win32.GWL.STYLE);
			if (style == default)
				return;
			Win32.SetWindowLong(handle, Win32.GWL.STYLE, (int)(style & ~Win32.WS.SYSMENU));
		}
		else if (Platform.IsMacOS)
		{
			NSObject.FromHandle<NSWindow>(handle)?.Use(nsWindow =>
			{
				nsWindow.StandardWindowButton(NSWindow.ButtonType.CloseButton)?.Use(it => it.IsHidden = true);
				nsWindow.StandardWindowButton(NSWindow.ButtonType.MiniaturizeButton)?.Use(it => it.IsHidden = true);
				nsWindow.StandardWindowButton(NSWindow.ButtonType.ZoomButton)?.Use(it => it.IsHidden = true);
			});
		}
	}


	/// <summary>
	/// Check whether the given window is in the same desktop (virtual desktop on Windows, space on macOS) as the window or not.
	/// </summary>
	/// <param name="window"><see cref="Avalonia.Controls.Window"/>.</param>
	/// <param name="otherWindow">The other window.</param>
	/// <returns>True if both windows are in the same desktop.</returns>
	/// <remarks>
	/// A window whose desktop is unknown, including every window on platforms which don't support getting the desktop of window, is treated as in the same desktop.
	/// For <see cref="MainWindow"/>, the desktop which the main window keeps track of is used, while the desktop of other windows is got when calling the method.
	/// </remarks>
	public static bool IsInSameDesktop(this Avalonia.Controls.Window window, Avalonia.Controls.Window otherWindow)
	{
		// check state
		window.VerifyAccess();
		otherWindow.VerifyAccess();
		if (ReferenceEquals(window, otherWindow))
			return true;

		// get desktops
		var desktopId = window is MainWindow mainWindow ? mainWindow.KnownDesktopId : window.GetDesktopId();
		if (desktopId is null)
			return true;
		var otherDesktopId = otherWindow is MainWindow otherMainWindow ? otherMainWindow.KnownDesktopId : otherWindow.GetDesktopId();
		if (otherDesktopId is null)
			return true;

		// compare desktops
		return desktopId.Equals(otherDesktopId);
	}
}