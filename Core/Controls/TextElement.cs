using Avalonia;
using Avalonia.Controls;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Provide attached properties for text elements.
/// </summary>
public static class TextElement
{
    /// <summary>
    /// Define property for role of text.
    /// </summary>
    public static readonly AttachedProperty<TextRole> RoleProperty = AvaloniaProperty.RegisterAttached<TextBlock, TextRole>("Role", typeof(TextElement), TextRole.None);
    /// <summary>
    /// Define property to indicate whether the text should use the foreground of description text or not, without changing other properties such as font size and layout.
    /// </summary>
    public static readonly AttachedProperty<bool> UseDescriptionForegroundProperty = AvaloniaProperty.RegisterAttached<TextBlock, bool>("UseDescriptionForeground", typeof(TextElement), false);


    /// <summary>
    /// Get the role of the text.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <returns>The role of the text.</returns>
    public static TextRole GetRole(TextBlock textBlock) =>
        textBlock.GetValue(RoleProperty);


    /// <summary>
    /// Check whether the text should use the foreground of description text or not.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <returns>True if the text should use the foreground of description text.</returns>
    public static bool GetUseDescriptionForeground(TextBlock textBlock) =>
        textBlock.GetValue(UseDescriptionForegroundProperty);


    /// <summary>
    /// Set the role of the text.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <param name="role">The role of the text.</param>
    public static void SetRole(TextBlock textBlock, TextRole role) =>
        textBlock.SetValue(RoleProperty, role);


    /// <summary>
    /// Set whether the text should use the foreground of description text or not.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <param name="use">True to use the foreground of description text.</param>
    public static void SetUseDescriptionForeground(TextBlock textBlock, bool use) =>
        textBlock.SetValue(UseDescriptionForegroundProperty, use);
}


/// <summary>
/// Role of text.
/// </summary>
public enum TextRole
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Body text in dialog, which wraps.
    /// </summary>
    DialogBody,
    /// <summary>
    /// Header of an items group in dialog.
    /// </summary>
    DialogItemsGroupHeader,
    /// <summary>
    /// Label.
    /// </summary>
    Label,
    /// <summary>
    /// Label above an input control.
    /// </summary>
    LabelAboveInputControl,
    /// <summary>
    /// Label next to an icon.
    /// </summary>
    LabelNextToIcon,
    /// <summary>
    /// Standalone description.
    /// </summary>
    Description,
    /// <summary>
    /// Description below a checkbox or radio button.
    /// </summary>
    DescriptionBelowCheckBox,
    /// <summary>
    /// Description below an input control.
    /// </summary>
    DescriptionBelowInputControl,
    /// <summary>
    /// Description below a label.
    /// </summary>
    DescriptionBelowLabel,
    /// <summary>
    /// Description with error below a checkbox or radio button.
    /// </summary>
    ErrorDescriptionBelowCheckBox,
    /// <summary>
    /// Description with error below an input control.
    /// </summary>
    ErrorDescriptionBelowInputControl,
    /// <summary>
    /// Description with error below a label.
    /// </summary>
    ErrorDescriptionBelowLabel,
    /// <summary>
    /// Description with warning below a checkbox or radio button.
    /// </summary>
    WarningDescriptionBelowCheckBox,
    /// <summary>
    /// Description with warning below an input control.
    /// </summary>
    WarningDescriptionBelowInputControl,
    /// <summary>
    /// Description with warning below a label.
    /// </summary>
    WarningDescriptionBelowLabel,
}