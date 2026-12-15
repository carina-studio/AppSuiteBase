//#define ALLOW_MOCK_PRODUCT_MANAGER

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CarinaStudio.AppSuite.Converters;
using CarinaStudio.AppSuite.Net;
using CarinaStudio.AppSuite.Product;
using CarinaStudio.AppSuite.Scripting;
using CarinaStudio.AppSuite.ViewModels;
using CarinaStudio.Collections;
using CarinaStudio.Configuration;
using CarinaStudio.Controls;
using CarinaStudio.IO;
using CarinaStudio.Threading;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Path = System.IO.Path;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Application info dialog.
/// </summary>
class ApplicationInfoDialogImpl : Dialog
{
	/// <summary>
	/// Converter to convert from <see cref="System.Net.NetworkInformation.NetworkInterfaceType"/> to string.
	/// </summary>
	public static readonly IValueConverter NetworkInterfaceTypeConverter = new EnumConverter(IAppSuiteApplication.CurrentOrNull, typeof(System.Net.NetworkInformation.NetworkInterfaceType));


	// Static fields.
	static readonly DirectProperty<ApplicationInfoDialogImpl, string?> ApplicationNameProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, string?>(nameof(ApplicationName), w => w.appName);
	static readonly DirectProperty<ApplicationInfoDialogImpl, RelativePoint> BannerImageOpacityMaskEndPointProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, RelativePoint>(nameof(BannerImageOpacityMaskEndPoint), w => w.bannerImageOpacityMaskEndPoint);
	static readonly DirectProperty<ApplicationInfoDialogImpl, Color> BannerImageOpacityMaskStartColorProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, Color>(nameof(BannerImageOpacityMaskStartColor), w => w.bannerImageOpacityMaskStartColor); 
	static readonly StyledProperty<bool> HasApplicationChangeListProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>(nameof(HasApplicationChangeList));
	static readonly StyledProperty<bool> HasExternalDependenciesProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>("HasExternalDependencies");
	static readonly StyledProperty<bool> HasPrivacyPolicyProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>("HasPrivacyPolicy");
	static readonly StyledProperty<bool> HasTotalPhysicalMemoryProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>(nameof(HasTotalPhysicalMemory));
	static readonly StyledProperty<bool> HasUserAgreementProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>("HasUserAgreement");
	static readonly StyledProperty<string?> InformationalVersionProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, string?>(nameof(InformationalVersion));
	static readonly StyledProperty<bool> IsAssembliesPanelExpandedProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, bool>(nameof(IsAssembliesPanelExpanded));
	static readonly SettingKey<bool> IsRestartingInDebugModeConfirmationShownKey = new("ApplicationInfoDialog.IsRestartingInDebugModeConfirmationShown");
	static readonly DirectProperty<ApplicationInfoDialogImpl, PixelSize> PhysicalScreenSizeProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, PixelSize>(nameof(PhysicalScreenSize), w => w.physicalScreenSize);
	static readonly DirectProperty<ApplicationInfoDialogImpl, PixelRect> PhysicalScreenWorkingAreaProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, PixelRect>(nameof(PhysicalScreenWorkingArea), w => w.physicalScreenWorkingArea);
	static readonly StyledProperty<string?> PrimaryNetworkInterfacePhysicalAddressProperty = AvaloniaProperty.Register<ApplicationInfoDialogImpl, string?>("PrimaryNetworkInterfacePhysicalAddress");
	public static readonly IValueConverter RectToStringConverter = new FuncValueConverter<object?, string?>(value =>
	{
		if (value is PixelRect pixelRect)
			return $"[{pixelRect.X}, {pixelRect.Y}, {pixelRect.Width}x{pixelRect.Height}]";
		if (value is Rect rect)
			return $"[{rect.X:F0}, {rect.Y:F0}, {rect.Width:F0}x{rect.Height:F0}]";
		return null;
	});
	static readonly DirectProperty<ApplicationInfoDialogImpl, double> ScreenPixelDensityProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, double>(nameof(ScreenPixelDensity), w => w.screenPixelDensity);
	static readonly DirectProperty<ApplicationInfoDialogImpl, Size> ScreenSizeProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, Size>(nameof(ScreenSize), w => w.screenSize);
	static readonly DirectProperty<ApplicationInfoDialogImpl, Rect> ScreenWorkingAreaProperty = AvaloniaProperty.RegisterDirect<ApplicationInfoDialogImpl, Rect>(nameof(ScreenWorkingArea), w => w.screenWorkingArea);
	public static readonly IValueConverter SizeToStringConverter = new FuncValueConverter<object?, string?>(value =>
	{
		if (value is PixelSize pixelSize)
			return $"{pixelSize.Width}x{pixelSize.Height}";
		if (value is Size size)
			return $"{size.Width:F0}x{size.Height:F0}";
		return null;
	});


	// Fields.
	ApplicationInfo? appInfo;
	string? appName;
	readonly Panel badgesPanel;
	readonly double bannerImageBaseHeight;
	RelativePoint bannerImageOpacityMaskEndPoint;
	Color bannerImageOpacityMaskStartColor = Color.FromArgb(255, 0, 0, 0);
	readonly TaskCompletionSource closingTaskSource = new();
	readonly bool isProprietaryApp;
	PixelSize physicalScreenSize;
	PixelRect physicalScreenWorkingArea;
	IDisposable processInfoHfuToken = EmptyDisposable.Default;
	readonly Panel productListPanel;
	double screenPixelDensity = 1;
	Size screenSize;
	Rect screenWorkingArea;
	readonly ScheduledAction updateScreenInfoAction;


	// Constructor.
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NetworkManager))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ProcessInfo))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ScriptManager))]
	[DynamicDependency(nameof(Copyright))]
	[DynamicDependency(nameof(DeactivateProduct))]
	[DynamicDependency(nameof(ExportLogs))]
	[DynamicDependency(nameof(RestartInDebugMode))]
	[DynamicDependency(nameof(ShowApplicationChangeList))]
	[DynamicDependency(nameof(ShowAppUpdateDialog))]
	[DynamicDependency(nameof(ShowExternalDependencies))]
	[DynamicDependency(nameof(ShowPrivacyPolicy))]
	[DynamicDependency(nameof(ShowUserAgreement))]
	[DynamicDependency(nameof(TakeMemorySnapshot))]
	public ApplicationInfoDialogImpl()
	{
		// check proprietary application
		foreach (var itf in this.Application.GetType().GetInterfaces())
		{
			if (itf.FullName == "CarinaStudio.AppSuite.IProprietaryApplication"
				&& itf.Assembly.FullName?.StartsWith("CarinaStudio.AppSuite.Proprietary,") == true)
			{
				this.isProprietaryApp = true;
				break;
			}
		}

		// setup copyright
		this.Copyright = ((this.Application as AppSuiteApplication)?.CopyrightBeginningYear ?? AppSuiteApplication.CopyrightEndingYear).Let(beginningYear =>
		{
			if (beginningYear < AppSuiteApplication.CopyrightEndingYear)
				return $"© {beginningYear}-{AppSuiteApplication.CopyrightEndingYear} Carina Studio";
			return $"© {AppSuiteApplication.CopyrightEndingYear} Carina Studio";
		});

		// check user agreement and privacy policy
		this.SetValue(HasPrivacyPolicyProperty, this.Application.PrivacyPolicyVersion is not null && this.Application.PrivacyPolicy is not null);
		this.SetValue(HasUserAgreementProperty, this.Application.UserAgreementVersion is not null && this.Application.UserAgreement is not null);

		// check MAC address
		NetworkManager.Default.PrimaryPhysicalAddress?.Let(address =>
		{
			var buffer = new StringBuilder();
			foreach (var b in address.GetAddressBytes())
			{
				if (buffer.Length > 0)
					buffer.Append(':');
				buffer.AppendFormat("{0:x2}", b);
			}
			this.SetValue(PrimaryNetworkInterfacePhysicalAddressProperty, buffer.ToString());
		});
		
		// check application update
		this.IsApplicationUpdateCheckAvailable = this.Application.IsApplicationUpdateSupported;
		
		// setup controls
		this.bannerImageBaseHeight = this.Application.FindResourceOrDefault("Double/ApplicationInfoDialog.Header.Background.Height", 0.0);
		this.bannerImageOpacityMaskEndPoint = new(new(0, this.bannerImageBaseHeight), RelativeUnit.Absolute);
		AvaloniaXamlLoader.Load(this);
		this.badgesPanel = this.Get<Panel>(nameof(badgesPanel)).AsNonNull();
		this.Get<Panel>("itemsPanel").Also(it =>
		{
			it.AddHandler(PointerPressedEvent, (_, e) =>
			{
				if (e.Source is not Avalonia.Controls.SelectableTextBlock)
					it.Focus();
			}, Avalonia.Interactivity.RoutingStrategies.Tunnel);
		});
		this.productListPanel = this.Get<Panel>(nameof(productListPanel)).AsNonNull();

		// setup actions
		this.updateScreenInfoAction = new(() =>
		{
			if (!this.IsOpened)
				return;
			var screen = this.Screens.ScreenFromWindow(this) ?? this.Screens.Primary;
			if (screen is null)
				return;
			var screenBounds = screen.Bounds;
			var scaling = screen.Scaling;
			if (Platform.IsMacOS)
			{
				var windowBounds = this.Bounds;
				if (windowBounds.Width > 0 || windowBounds.Height > 0)
				{
					var displayWidth = Native.MacOS.GetDisplayPixelWidth(new(windowBounds.X, windowBounds.Y, windowBounds.Width, windowBounds.Height));
					if (displayWidth > 0)
						scaling = (double)displayWidth / screenBounds.Width;
				}
			}
			var screenSizePx = Platform.IsMacOS
				? new PixelSize((int)(screenBounds.Width * scaling + 0.5), (int)(screenBounds.Height * scaling + 0.5))
				: screenBounds.Size;
			var screenSizeDip = Platform.IsMacOS
				? new Size(screenBounds.Width, screenBounds.Height)
				: new Size(screenBounds.Width / scaling, screenBounds.Height / scaling);
			var workingAreaPx = screen.WorkingArea.Let(it => Platform.IsMacOS
				? new PixelRect((int)(it.X * scaling + 0.5), (int)(it.Y * scaling + 0.5), (int) (it.Width * scaling + 0.5), (int) (it.Height * scaling + 0.5))
				: it);
			var workingAreaDip = screen.WorkingArea.Let(it => Platform.IsMacOS
				? new Rect(it.X, it.Y, it.Width, it.Height)
				: new Rect(it.X / scaling, it.Y / scaling, it.Width / scaling, it.Height / scaling));
			this.SetAndRaise(PhysicalScreenSizeProperty, ref this.physicalScreenSize, screenSizePx);
			this.SetAndRaise(PhysicalScreenWorkingAreaProperty, ref this.physicalScreenWorkingArea, workingAreaPx);
			this.SetAndRaise(ScreenPixelDensityProperty, ref this.screenPixelDensity, scaling);
			this.SetAndRaise(ScreenSizeProperty, ref this.screenSize, screenSizeDip);
			this.SetAndRaise(ScreenWorkingAreaProperty, ref this.screenWorkingArea, workingAreaDip);
		});

		// setup properties
		this.SetValue(HasExternalDependenciesProperty, this.Application.ExternalDependencies.ToArray().IsNotEmpty());
		this.SetValue(HasTotalPhysicalMemoryProperty, this.Application.HardwareInfo.TotalPhysicalMemory.HasValue);

		// observe properties
		this.GetObservable(BoundsProperty).Subscribe(_ => this.updateScreenInfoAction.Schedule(500));
	}


	/// <summary>
	/// Get name of application.
	/// </summary>
	public string? ApplicationName => this.appName;
	
	
	/// <summary>
	/// Get end point of opacity mask for banner image.
	/// </summary>
	public RelativePoint BannerImageOpacityMaskEndPoint => this.bannerImageOpacityMaskEndPoint;


	/// <summary>
	/// Get the color for start point of the opacity mask for the banner image.
	/// </summary>
	public Color BannerImageOpacityMaskStartColor => this.bannerImageOpacityMaskStartColor;


	/**
	 * Collapse panel of loaded assemblies.
	 */
	public void CollapseAssembliesPanel() => this.SetValue(IsAssembliesPanelExpandedProperty, false);


	/// <summary>
	/// Copyright.
	/// </summary>
	public string Copyright { get; }
	
	
	// Deactivate product.
	void DeactivateProduct(string id) =>
		this.Application.ProductManager.DeactivateAndRemoveDeviceAsync(id, this);
	
	
	/**
	 * Expand panel of loaded assemblies.
	 */
	public void ExpandAssembliesPanel() => this.SetValue(IsAssembliesPanelExpandedProperty, true);


	/// <summary>
	/// Export application logs to file.
	/// </summary>
	public async Task ExportLogs()
	{
		// check state
		if (this.DataContext is not ApplicationInfo appInfo)
			return;

		// select file
		var options = new FilePickerSaveOptions().Also(options =>
		{
			var dateTime = DateTime.Now;
			options.FileTypeChoices = 
			[
				new FilePickerFileType(this.Application.GetStringNonNull("FileFormat.Zip")).Also(type =>
				{
					type.Patterns = [ "*.zip" ];
				}),
			];
			options.SuggestedFileName = $"{this.Application.Name}-Logs-{dateTime:yyyyMMdd-HHmmss}.zip";
		});
		var fileName = (await this.StorageProvider.SaveFilePickerAsync(options))?.Let(it =>
		{
			var path = it.TryGetLocalPath();
			if (!PathEqualityComparer.Default.Equals(Path.GetExtension(path), ".zip"))
				path += ".zip";
			return path;
		});
		if (string.IsNullOrEmpty(fileName))
			return;

		// export
		var processingDialog = new ProcessingDialog().Also(it => it.ShowDialog(this));
		await Task.Delay(500);
		var success = await appInfo.ExportLogs(fileName);
		processingDialog.Complete();

		// show result
		if (!this.IsOpened)
			return;
		if (success)
		{
			_ = new MessageDialog
			{
				Icon = MessageDialogIcon.Success,
				Message = this.Application.GetString("ApplicationInfoDialog.SucceededToExportAppLogs"),
			}.ShowDialog(this);
		}
		else
		{
			_ = new MessageDialog
			{
				Icon = MessageDialogIcon.Error,
				Message = this.Application.GetString("ApplicationInfoDialog.FailedToExportAppLogs"),
			}.ShowDialog(this);
		}
	}


	// Check whether application change list is available or not.
	public bool HasApplicationChangeList => this.GetValue(HasApplicationChangeListProperty);


	/// <summary>
	/// Check whether there is any external dependency or not.
	/// </summary>
	public bool HasExternalDependencies => this.GetValue(HasExternalDependenciesProperty);


	/// <summary>
	/// Check whether privacy policy is available or not.
	/// </summary>
	public bool HasPrivacyPolicy => this.GetValue(HasPrivacyPolicyProperty);


	// Check whether total physical memory info is valid or not.
	public bool HasTotalPhysicalMemory => this.GetValue(HasTotalPhysicalMemoryProperty);


	/// <summary>
	/// Check whether user agreement is available or not.
	/// </summary>
	public bool HasUserAgreement => this.GetValue(HasUserAgreementProperty);


	// Import application data from specific directory.
	public async Task ImportApplicationData()
	{
		// select directory
		var directory = await new ApplicationDataImportDirectorySelectionDialog().ShowDialog(this);
		if (string.IsNullOrEmpty(directory) || this.IsClosed)
			return;
		
		// confirm
		var confirmationResult = await new MessageDialog
		{
			Buttons = MessageDialogButtons.OKCancel,
			Icon = MessageDialogIcon.Warning,
			Message = this.Application.GetObservableString("ApplicationInfoDialog.ImportApplicationData.Confirmation"),
			Title = this.Application.GetObservableString("ApplicationDataImportDirectorySelectionDialog.Title")
		}.ShowDialog(this);
		if (confirmationResult != MessageDialogResult.OK || this.IsClosed)
			return;

		// restart to import application data
		this.Application.Restart(new ApplicationArgsBuilder
		{
			DirectoryToImportAppData = directory
		});
	}
	
	
	/// <summary>
	/// Get informational version name.
	/// </summary>
	public string? InformationalVersion => this.GetValue(InformationalVersionProperty);
	
	
	/// <summary>
	/// Check whether the application update check is available or not.
	/// </summary>
	public bool IsApplicationUpdateCheckAvailable { get; }


	/// <summary>
	/// Check whether the panel of loaded assemblies has been expanded or not.
	/// </summary>
	public bool IsAssembliesPanelExpanded => this.GetValue(IsAssembliesPanelExpandedProperty);
	
	
	// Manage devices for products.
	void ManageProductDevices(string productId)
	{
		var productManager = this.Application.ProductManager;
		if (!productManager.IsMock && productManager.IsProductActivated(productId))
			_ = productManager.ManageDevicesAsync(productId, this);
	}


	// Called when property of application info changed.
	void OnAppInfoPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		switch (e.PropertyName)
		{
			case nameof(ApplicationInfo.Badges):
				this.UpdateBadges();
				break;
			case nameof(ApplicationInfo.BannerImageHeightScale):
			case nameof(ApplicationInfo.BannerImageOpacity):
				this.UpdateBannerImageProperties();
				break;
		}
	}


	// Called when application string resources updated.
	void OnAppStringsUpdated(object? sender, EventArgs e)
	{
		foreach (var child in this.productListPanel.Children)
		{
			if (child is Panel itemView)
				this.ShowProductInfo(itemView);
		}
		this.UpdateTitle();
		this.UpdateVersionString();
	}


	/// <inheritdoc/>
	protected override void OnClosed(EventArgs e)
	{
		// detach from application info
		this.appInfo?.PropertyChanged -= this.OnAppInfoPropertyChanged;
		this.appInfo = null;

		// release resources
		this.processInfoHfuToken.Dispose();
		this.Application.StringsUpdated -= this.OnAppStringsUpdated;
		this.Application.ProductManager.ProductStateChanged -= this.OnProductStateChanged;
		this.closingTaskSource.SetResult();
		base.OnClosed(e);
	}


	/// <inheritdoc/>
	protected override void OnDataContextChanged(EventArgs e)
	{
		// call base
		base.OnDataContextChanged(e);

		// attach to application info
		this.appInfo?.PropertyChanged -= this.OnAppInfoPropertyChanged;
		this.appInfo = this.DataContext as ApplicationInfo;
		this.appInfo?.PropertyChanged += this.OnAppInfoPropertyChanged;

		// update UI
		if (this.appInfo is { } appInfo)
		{
			// sync state
			this.UpdateTitle();
			this.UpdateVersionString();
			
			// update banner image properties
			this.UpdateBannerImageProperties();
			
			// update application name
			var appName = appInfo.IsOpenSourceBased && !this.isProprietaryApp
				? $"{appInfo.Name} (OSS)"
				: appInfo.Name;
			this.SetAndRaise(ApplicationNameProperty, ref this.appName, appName);

			// show badges
			this.UpdateBadges();

			// check change list
			this.SetValue(HasApplicationChangeListProperty, this.Application.ChangeList is not null);

			// show products
			this.productListPanel.Let(panel =>
			{
				panel.Children.Clear();
#if ALLOW_MOCK_PRODUCT_MANAGER
				if (appInfo.Products.IsNotEmpty())
#else
				if (appInfo.Products.IsNotEmpty() && !this.Application.ProductManager.IsMock)
#endif
				{
					foreach (var productId in appInfo.Products)
					{
						if (panel.Children.Count > 0)
						{
							panel.Children.Add(new Separator().Also(it => 
								DialogElement.SetSeparatorType(it, DialogSeparatorType.Item)));
						}
						panel.Children.Add(new StackPanel().Also(stackPanel =>
						{
							stackPanel.Tag = productId;
							stackPanel.Children.Add(new DialogItem().Also(itemPanel =>
							{
								itemPanel.ItemSize = DialogItemSize.Small;
								itemPanel.Children.Add(new Avalonia.Controls.SelectableTextBlock().Also(it =>
								{
									TextElement.SetRole(it, TextRole.Label);
								}));
								itemPanel.Children.Add(new Avalonia.Controls.SelectableTextBlock().Also(it =>
								{
									TextElement.SetRole(it, TextRole.DialogBody);
									it.HorizontalAlignment = HorizontalAlignment.Right;
									it.TextTrimming = TextTrimming.CharacterEllipsis;
									Grid.SetColumn(it, 1);
								}));
							}));
							var buttonsPanel = new StackPanel().Also(buttonsPanel =>
							{
								buttonsPanel.HorizontalAlignment = HorizontalAlignment.Right;
								buttonsPanel.Orientation = Orientation.Horizontal;
								buttonsPanel.Children.Add(new Button().Also(it =>
								{
									DialogElement.SetIsDialogItemInput(it, true);
									it.Click += (_, _) => this.ManageProductDevices(productId);
									it.Bind(ContentProperty, this.Application.GetObservableString("ApplicationInfoDialog.ManageProductDevices"));
								}));
								buttonsPanel.Children.Add(new Separator().Also(it =>
								{
									DialogElement.SetSeparatorType(it, DialogSeparatorType.Small);
								}));
								buttonsPanel.Children.Add(new Button().Also(it =>
								{
									DialogElement.SetIsDialogItemInput(it, true);
									it.Click += (_, _) => this.DeactivateProduct(productId);
									it.Bind(ContentProperty, this.Application.GetObservableString("ApplicationInfoDialog.DeactivateProduct"));
								}));
							});
							stackPanel.Children.Add(new Separator().Also(it =>
							{
								DialogElement.SetSeparatorType(it, DialogSeparatorType.InnerItem);
								it.Bind(IsVisibleProperty, buttonsPanel.GetObservable(IsVisibleProperty));
							}));
							stackPanel.Children.Add(buttonsPanel);
							this.ShowProductInfo(stackPanel);
						}));
					}
					this.Get<Panel>("productListSectionPanel").IsVisible = true;
				}
				else
					this.Get<Panel>("productListSectionPanel").IsVisible = false;
			});

			// show assemblies
			this.FindControl<Panel>("assembliesPanel")?.Let(panel =>
			{
				panel.Children.Clear();
				foreach (var assembly in appInfo.Assemblies)
				{
					if (panel.Children.Count > 0)
						panel.Children.Add(new Separator().Also(it => DialogElement.SetSeparatorType(it, DialogSeparatorType.Item)));
					var assemblyName = assembly.GetName();
					var assemblyVersion = assemblyName.Version ?? new Version();
					panel.Children.Add(new DialogItem().Also(it =>
					{
						it.ItemSize = DialogItemSize.Small;
						it.Children.Add(new Avalonia.Controls.SelectableTextBlock().Also(it =>
						{
							TextElement.SetRole(it, TextRole.Label);
							it.Text = assemblyName.Name;
						}));
						if (assemblyVersion.Major != 0 
							|| assemblyVersion.Minor != 0 
							|| assemblyVersion.Revision != 0 
							|| assemblyVersion.Build != 0)
						{
							it.Children.Add(new Avalonia.Controls.SelectableTextBlock().Also(it =>
							{
								TextElement.SetRole(it, TextRole.DialogBody);
								it.HorizontalAlignment = HorizontalAlignment.Right;
								it.Text = assemblyVersion.ToString();
								Grid.SetColumn(it, 1);
							}));
						}
					}));
				}
			});
		}
	}


	/// <inheritdoc/>
	protected override void OnOpened(EventArgs e)
	{
		base.OnOpened(e);
		this.processInfoHfuToken = this.Application.ProcessInfo.RequestHighFrequencyUpdate();
		this.Application.StringsUpdated += this.OnAppStringsUpdated;
		this.Application.ProductManager.ProductStateChanged += this.OnProductStateChanged;
	}


	/// <inheritdoc/>
	protected override void OnOpening(EventArgs e)
	{
		base.OnOpening(e);
		if (this.isProprietaryApp)
			this.Get<Panel>("scriptInfoPanel").IsVisible = true;
		this.updateScreenInfoAction.Execute();
	}


	// Called when product state changed.
	void OnProductStateChanged(IProductManager? productManager, string productId)
	{
		foreach (var child in this.productListPanel.Children)
		{
			if (child is Panel itemView && itemView.Tag as string == productId)
			{
				this.ShowProductInfo(itemView);
				break;
			}
		}
	}


	// Screen size in pixels.
	public PixelSize PhysicalScreenSize => this.physicalScreenSize;


	// Screen working area in pixels.
	public PixelRect PhysicalScreenWorkingArea => this.physicalScreenWorkingArea;


	/// <summary>
	/// Get physical address of primary network interface.
	/// </summary>
	public string? PrimaryNetworkInterfacePhysicalAddress => this.GetValue(PrimaryNetworkInterfacePhysicalAddressProperty);


	/// <summary>
	/// Restart in debug mode.
	/// </summary>
	public async Task RestartInDebugMode()
	{
		// check state
		if (this.Application.IsDebugMode)
			return;
		
		// show message
		if (!this.PersistentState.GetValueOrDefault(IsRestartingInDebugModeConfirmationShownKey))
		{
			await new MessageDialog
			{
				Icon = MessageDialogIcon.Information,
				Message = this.Application.GetString("ApplicationInfoDialog.ConfirmRestartingInDebugMode"),
			}.ShowDialog(this);
			this.PersistentState.SetValue(IsRestartingInDebugModeConfirmationShownKey, true);
		}

		// restart
		this.Close();
		this.SynchronizationContext.PostDelayed(() => // [Workaround] Prevent crashing on macOS if shutting down immediately after closing dialog.
		{
			var argsBuilder = this.Application.CreateApplicationArgsBuilder().Also(it => it.IsDebugMode = true);
			this.Application.Restart(argsBuilder);
		}, 300);
	}


	// Pixel density of current screen.
	public double? ScreenPixelDensity => this.screenPixelDensity;


	// Size of current screen.
	public Size ScreenSize => this.screenSize;


	// Working area of screen.
	public Rect ScreenWorkingArea => this.screenWorkingArea;


	/// <summary>
	/// Show change list of application.
	/// </summary>
	public void ShowApplicationChangeList()
    {
		_ = new DocumentViewerWindow
		{
			DocumentSource = this.Application.ChangeList,
			Topmost = this.Topmost,
		}.ShowDialog(this);
	}


	/// <summary>
	/// Show application update dialog.
	/// </summary>
	public void ShowAppUpdateDialog() =>
		this.Application.CheckForApplicationUpdateAsync(this, true);


	/// <summary>
	/// Show external dependencies.
	/// </summary>
	public void ShowExternalDependencies() =>
		new ExternalDependenciesDialog().ShowDialog(this);
	

	/// <summary>
	/// Show Privacy Policy.
	/// </summary>
	public void ShowPrivacyPolicy()
	{
		if (this.Application.PrivacyPolicy is not { } documentSource)
			return;
		_ = new AgreementDialog
		{
			DocumentSource = documentSource,
			IsAgreedBefore = true,
			Message = this.GetResourceObservable("String/ApplicationInfoDialog.PrivacyPolicyWasAgreedBefore"),
			Title = this.GetResourceObservable("String/Common.PrivacyPolicy"),
		}.ShowDialog(this);
	}


	// Show product information on given view.
	void ShowProductInfo(Panel view)
	{
		// check state
		var productManager = this.Application.ProductManager;
#if !ALLOW_MOCK_PRODUCT_MANAGER
		if (productManager.IsMock)
			return;
#endif
		if (this.DataContext is not ApplicationInfo)
			return;
		if (view.Tag is not string productId)
			return;
		
		// get state
		if (!productManager.TryGetProductState(productId, out var state))
			state = ProductState.Deactivated;
		
		// show name
		var dialogItem = (DialogItem)view.Children.First(it => it is DialogItem);
		if (!productManager.TryGetProductName(productId, out string? name))
			name = productId;
		if (dialogItem.Children[0] is Avalonia.Controls.TextBlock nameTextBlock)
			nameTextBlock.Text = name;
		
		// show authorization state
		var buttonsPanel = view.Children.First(it => it is StackPanel { Orientation: Orientation.Horizontal });
		if (state == ProductState.Activated 
			&& productManager.TryGetProductEmailAddress(productId, out var emailAddress))
		{
			if (dialogItem.Children[1] is Avalonia.Controls.TextBlock emailAddressTextBlock)
			{
				emailAddressTextBlock.IsVisible = true;
				emailAddressTextBlock.Text = this.Application.GetFormattedString("ApplicationInfoDialog.ProductAuthorizationInfo", emailAddress);
			}
			buttonsPanel.IsVisible = true;
		}
		else
		{
			if (dialogItem.Children[1] is Avalonia.Controls.TextBlock emailAddressTextBlock)
				emailAddressTextBlock.IsVisible = false;
			buttonsPanel.IsVisible = false;
		}
	}


	/// <summary>
	/// Show User Agreement.
	/// </summary>
	public void ShowUserAgreement()
	{
		if (this.Application.UserAgreement is not { } documentSource)
			return;
		_ = new AgreementDialog
		{
			DocumentSource = documentSource,
			IsAgreedBefore = true,
			Message = this.GetResourceObservable("String/ApplicationInfoDialog.UserAgreementWasAgreedBefore"),
			Title = this.GetResourceObservable("String/Common.UserAgreement"),
		}.ShowDialog(this);
	}


	/// <summary>
	/// Take memory snapshot.
	/// </summary>
	public void TakeMemorySnapshot() =>
		(this.Application as AppSuiteApplication)?.TakeMemorySnapshotAsync(this);


	// Update badges of application.
	void UpdateBadges()
	{
		// clear badges
		this.badgesPanel.Children.Clear();
		if (this.appInfo is not { } appInfo)
			return;

		// show badges
		this.TryFindResource<double>("Double/ApplicationInfoDialog.AppBadge.Size", out var badgeSize);
		this.TryFindResource<Thickness>("Thickness/ApplicationInfoDialog.AppBadge.Margin", out var badgeMargin);
		foreach (var badge in appInfo.Badges)
		{
			this.badgesPanel.Children.Add(new Image
			{
				Height = badgeSize.GetValueOrDefault(),
				Margin = badgeMargin.GetValueOrDefault(),
				Source = badge,
				Stretch = Stretch.Uniform,
				Width = badgeSize.GetValueOrDefault(),
			});
		}
	}


	// Update properties of banner image.
	void UpdateBannerImageProperties()
	{
		// check state
		if (this.appInfo is not { } appInfo)
			return;

		// get opacity and height scale
		var bannerImageOpacity = appInfo.BannerImageOpacity.Let(it =>
		{
			if (double.IsFinite(it))
				return Math.Clamp(it, 0.0, 1.0);
			return 1.0;
		});
		var bannerImageHeightScale = appInfo.BannerImageHeightScale.Let(it =>
		{
			if (double.IsFinite(it))
				return Math.Max(0.0, it);
			return 1.0;
		});

		// update opacity mask
		this.SetAndRaise(BannerImageOpacityMaskEndPointProperty, ref this.bannerImageOpacityMaskEndPoint, new(new(0, Math.Round(this.bannerImageBaseHeight * bannerImageHeightScale)), RelativeUnit.Absolute));
		this.SetAndRaise(BannerImageOpacityMaskStartColorProperty, ref this.bannerImageOpacityMaskStartColor, Color.FromArgb((byte)(bannerImageOpacity * 255 + 0.5), 0, 0, 0));
	}


	// Update title of window.
	void UpdateTitle()
	{
		if (this.DataContext is not ApplicationInfo appInfo)
			return;
		this.Title = this.Application.GetFormattedString("ApplicationInfoDialog.Title", appInfo.Name);
	}


	// Update version string.
	void UpdateVersionString()
	{
		if (this.DataContext is not ApplicationInfo appInfo)
			return;
		this.SetValue(InformationalVersionProperty, Global.Run(() =>
		{
			var buffer = new StringBuilder(appInfo.InformationalVersion);
			if (this.isProprietaryApp)
			{
				buffer.Append(' ');
				buffer.Append(this.Application.GetString("ApplicationInfoDialog.ProprietaryVersion"));
			}
			return buffer.ToString();
		}));
	}


    /// <summary>
	/// Wait for closing dialog.
	/// </summary>
	/// <returns>Task of waiting.</returns>
	public Task WaitForClosingAsync() =>
		this.closingTaskSource.Task;
}
