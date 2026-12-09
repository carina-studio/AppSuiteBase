using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using CarinaStudio.Configuration;
using System;
using System.Reflection;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// <see cref="Decorator"/> which blurs the content behind it and draws <see cref="Tint"/> over the blurred backdrop, behind its child.
/// </summary>
public class Backdrop : Decorator
{
    /// <summary>
    /// Define <see cref="IsBackdropEffectActive"/> property.
    /// </summary>
    public static readonly DirectProperty<Backdrop, bool> IsBackdropEffectActiveProperty = AvaloniaProperty.RegisterDirect<Backdrop, bool>(nameof(IsBackdropEffectActive), o => o.IsBackdropEffectActive);
    /// <summary>
    /// Define <see cref="Strength"/> property.
    /// </summary>
    public static readonly StyledProperty<double> StrengthProperty = AvaloniaProperty.Register<Backdrop, double>(nameof(Strength), SettingKeys.DefaultBackdropEffectStrength.DefaultValue, coerce: (_, strength) => CoerceStrength(strength));
    /// <summary>
    /// Define <see cref="Tint"/> property.
    /// </summary>
    public static readonly StyledProperty<IBrush?> TintProperty = AvaloniaProperty.Register<Backdrop, IBrush?>(nameof(Tint));


    // Constants.
    const double ClearBlurRadius = 16;
    const double ClearTintOpacity = 0.6;
    const double RegularBlurRadius = 32;
    const double RegularStrength = 0.5;
    const double RegularTintOpacity = 0.8;


    // Static fields.
    static bool? isSupported;


    // Fields.
    IDisposable? backdropEffectToken;
    ImmutableBlurEffect? blurEffect;
    ISettings? configuration;
    IDisposable? defaultStrengthToken;
    bool isBackdropEffectActive;
    bool isBackdropEffectEnabled = ConfigurationKeys.EnableBackdropEffect.DefaultValue;
    ISettings? settings;


    // Static initializer.
    static Backdrop()
    {
        AffectsRender<Backdrop>(StrengthProperty, TintProperty);
    }


    // Apply the default strength from settings to the Strength property at Style priority, so an explicit Strength (LocalValue) on the consumer overrides it.
    void ApplyDefaultStrength()
    {
        this.defaultStrengthToken = this.defaultStrengthToken.DisposeAndReturnNull();
        if (this.settings is not null)
            this.defaultStrengthToken = this.SetValue(StrengthProperty, GetValidDefaultStrength(this.settings), BindingPriority.Style);
    }


    // Coerce given backdrop effect strength to a valid value within [0, 1].
    static double CoerceStrength(double strength)
    {
        if (!double.IsFinite(strength))
            return SettingKeys.DefaultBackdropEffectStrength.DefaultValue;
        return Math.Clamp(strength, 0, 1);
    }


    // Get the blur radius for given strength: Liquid Glass 'Regular' up to RegularStrength, easing to 'Clear' at strength 1.
    static double GetBlurRadius(double strength)
    {
        strength = CoerceStrength(strength);
        if (strength <= RegularStrength)
            return RegularBlurRadius;
        return RegularBlurRadius + (ClearBlurRadius - RegularBlurRadius) * (strength - RegularStrength) / (1 - RegularStrength);
    }


    // Get the opacity of the tint for given strength: opaque at 0, Liquid Glass 'Regular' at RegularStrength, and 'Clear' at 1.
    static double GetTintOpacity(double strength)
    {
        strength = CoerceStrength(strength);
        if (strength <= RegularStrength)
            return 1 + (RegularTintOpacity - 1) * strength / RegularStrength;
        return RegularTintOpacity + (ClearTintOpacity - RegularTintOpacity) * (strength - RegularStrength) / (1 - RegularStrength);
    }


    // Get a valid default strength from settings.
    static double GetValidDefaultStrength(ISettings settings) =>
        CoerceStrength(settings.GetValueOrDefault(SettingKeys.DefaultBackdropEffectStrength));


    /// <summary>
    /// Check whether the backdrop effect is active, i.e. the application is rendering with the GPU pipeline and the effect is enabled by <see cref="ConfigurationKeys.EnableBackdropEffect"/>.
    /// </summary>
    public bool IsBackdropEffectActive
    {
        get => this.isBackdropEffectActive;
        private set => this.SetAndRaise(IsBackdropEffectActiveProperty, ref this.isBackdropEffectActive, value);
    }


    /// <summary>
    /// Check whether the backdrop is supported by the current rendering pipeline or not. The backdrop requires the GPU pipeline and is not supported with software rendering.
    /// </summary>
    // The GPU pipeline registers an IPlatformGraphics; software rendering registers none. The locator is internal in 11.3, so it is reached by reflection (fail-fast on Avalonia upgrade).
    public static bool IsSupported
    {
        get
        {
            if (isSupported.HasValue)
                return isSupported.Value;
            var resolver = typeof(AvaloniaLocator).GetProperty("Current", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).AsNonNull().GetValue(null).AsNonNull();
            var getService = typeof(IAvaloniaDependencyResolver).GetMethod("GetService", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).AsNonNull();
            isSupported = getService.Invoke(resolver, [typeof(IPlatformGraphics)]) is not null;
            return isSupported.Value;
        }
    }


    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // start applying the default backdrop strength from the application setting
        base.OnAttachedToVisualTree(e);
        if (IAppSuiteApplication.CurrentOrNull is { } app)
        {
            this.configuration = app.Configuration;
            this.configuration.SettingChanged += this.OnConfigChanged;
            this.settings = app.Settings;
            this.settings.SettingChanged += this.OnSettingChanged;
            this.isBackdropEffectEnabled = this.configuration.GetValueOrDefault(ConfigurationKeys.EnableBackdropEffect);
            this.ApplyDefaultStrength();
        }
        else
            this.isBackdropEffectEnabled = ConfigurationKeys.EnableBackdropEffect.DefaultValue;

        // update state
        this.UpdateBackdropEffect();
    }


    // Called when an application config is changed.
    void OnConfigChanged(object? sender, SettingChangedEventArgs e)
    {
        if (this.CheckAccess())
            this.OnConfigChanged(e);
        else
            Dispatcher.UIThread.Post(() => this.OnConfigChanged(e));
    }


    // Called when an application config is changed.
    void OnConfigChanged(SettingChangedEventArgs e)
    {
        if (e.Key == ConfigurationKeys.EnableBackdropEffect)
        {
            this.isBackdropEffectEnabled = (bool)e.Value;
            this.UpdateBackdropEffect();
            this.InvalidateVisual();
        }
    }


    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // stop applying the default backdrop strength
        if (this.configuration is not null)
        {
            this.configuration.SettingChanged -= this.OnConfigChanged;
            this.configuration = null;
        }
        if (this.settings is not null)
        {
            this.settings.SettingChanged -= this.OnSettingChanged;
            this.settings = null;
        }
        this.defaultStrengthToken = this.defaultStrengthToken.DisposeAndReturnNull();
        base.OnDetachedFromVisualTree(e);
    }


    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StrengthProperty)
            this.UpdateBackdropEffect();
    }


    // Called when an application setting is changed.
    void OnSettingChanged(object? sender, SettingChangedEventArgs e)
    {
        if (this.CheckAccess())
            this.OnSettingChanged(e);
        else
            Dispatcher.UIThread.Post(() => this.OnSettingChanged(e));
    }


    // Called when an application setting is changed.
    void OnSettingChanged(SettingChangedEventArgs e)
    {
        if (e.Key == SettingKeys.DefaultBackdropEffectStrength)
            this.ApplyDefaultStrength();
    }


    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // check the tint to draw
        var tint = this.Tint;
        if (tint is null)
            return;

        // draw the tint over the blurred backdrop, letting the backdrop show through according to the strength (fully opaque when the backdrop effect is inactive)
        var opacity = this.isBackdropEffectActive
            ? GetTintOpacity(this.Strength)
            : 1;
        using (context.PushOpacity(opacity))
            context.FillRectangle(tint, new Rect(this.Bounds.Size));
    }


    /// <summary>
    /// Get or set the strength of the backdrop effect, in range [0, 1]. Defaults to the application's <see cref="SettingKeys.DefaultBackdropEffectStrength"/> setting until set explicitly.
    /// </summary>
    public double Strength
    {
        get => this.GetValue(StrengthProperty);
        set => this.SetValue(StrengthProperty, value);
    }


    /// <summary>
    /// Get or set the brush drawn over the blurred backdrop and behind the child. The blurred backdrop shows through it according to <see cref="Strength"/>, and it is drawn fully opaque when the backdrop effect is inactive.
    /// </summary>
    public IBrush? Tint
    {
        get => this.GetValue(TintProperty);
        set => this.SetValue(TintProperty, value);
    }


    // Update IsBackdropEffectActive and the blur applied to the backdrop by the compositor.
    void UpdateBackdropEffect()
    {
        // update state
        this.IsBackdropEffectActive = IsSupported && this.isBackdropEffectEnabled;

        // skip the blur when it is inactive or the tint would fully cover the blurred backdrop
        this.backdropEffectToken = this.backdropEffectToken.DisposeAndReturnNull();
        var strength = this.Strength;
        if (!this.isBackdropEffectActive || GetTintOpacity(strength) >= 1)
            return;

        // apply the blur for the strength at Style priority so an explicit BackdropEffect on the consumer overrides it, creating a new effect only when the radius changes
        var blurRadius = GetBlurRadius(strength);
        if (this.blurEffect is null || this.blurEffect.Radius != blurRadius)
            this.blurEffect = new(blurRadius);
        this.backdropEffectToken = this.SetValue(BackdropEffectProperty, this.blurEffect, BindingPriority.Style);
    }
}