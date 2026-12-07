using Avalonia;
using Avalonia.Controls;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Provide attached properties for dialog elements.
/// </summary>
public static class DialogElement
{
    /// <summary>
    /// Define property for role of button in dialog.
    /// </summary>
    public static readonly AttachedProperty<DialogButtonRole> ButtonRoleProperty = AvaloniaProperty.RegisterAttached<Button, DialogButtonRole>("ButtonRole", typeof(DialogElement), DialogButtonRole.None);
    /// <summary>
    /// Define property for type of icon in dialog.
    /// </summary>
    public static readonly AttachedProperty<DialogIconType> IconTypeProperty = AvaloniaProperty.RegisterAttached<Avalonia.Controls.Image, DialogIconType>("IconType", typeof(DialogElement), DialogIconType.None);
    /// <summary>
    /// Define property to indicate whether the control is an input for dialog item or not.
    /// </summary>
    public static readonly AttachedProperty<bool> IsDialogItemInputProperty = AvaloniaProperty.RegisterAttached<Control, bool>("IsDialogItemInput", typeof(DialogElement), false);
    /// <summary>
    /// Define property for type of separator in dialog.
    /// </summary>
    public static readonly AttachedProperty<DialogSeparatorType> SeparatorTypeProperty = AvaloniaProperty.RegisterAttached<Separator, DialogSeparatorType>("SeparatorType", typeof(DialogElement), DialogSeparatorType.None);
    /// <summary>
    /// Define property for role of text in dialog.
    /// </summary>
    public static readonly AttachedProperty<DialogTextRole> TextRoleProperty = AvaloniaProperty.RegisterAttached<TextBlock, DialogTextRole>("TextRole", typeof(DialogElement), DialogTextRole.None);
    
    
    /// <summary>
    /// Get the role of the button in dialog.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <returns>The role of the button</returns>
    public static DialogButtonRole GetButtonRole(Button button) => 
        button.GetValue(ButtonRoleProperty);
    
    
    /// <summary>
    /// Get the type of the icon in dialog.
    /// </summary>
    /// <param name="image"><see cref="Avalonia.Controls.Image"/> which show the icon.</param>
    /// <returns>The type of the icon.</returns>
    public static DialogIconType GetIconType(Avalonia.Controls.Image image) => 
        image.GetValue(IconTypeProperty);
    
    
    /// <summary>
    /// Check whether the control is an input of a dialog item or not.
    /// </summary>
    /// <param name="control">The control.</param>
    /// <returns>True if the control is an input of a dialog item.</returns>
    public static bool GetIsDialogItemInput(Control control) =>
        control.GetValue(IsDialogItemInputProperty);
    
    
    /// <summary>
    /// Get the type of the separator in dialog.
    /// </summary>
    /// <param name="separator">The <see cref="Separator"/>.</param>
    /// <returns>The type of the separator.</returns>
    public static DialogSeparatorType GetSeparatorType(Separator separator) => 
        separator.GetValue(SeparatorTypeProperty);
    
    
    /// <summary>
    /// Get the role of the text in dialog.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <returns>The role of the text.</returns>
    public static DialogTextRole GetTextRole(TextBlock textBlock) => 
        textBlock.GetValue(TextRoleProperty);
    
    
    /// <summary>
    /// Set the role of the button in dialog.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="role">The role of the button.</param>
    public static void SetButtonRole(Button button, DialogButtonRole role) => 
        button.SetValue(ButtonRoleProperty, role);
    
    
    /// <summary>
    /// Set the type of the icon in dialog.
    /// </summary>
    /// <param name="image"><see cref="Avalonia.Controls.Image"/> which show the icon.</param>
    /// <param name="type">The type of the icon.</param>
    public static void SetIconType(Avalonia.Controls.Image image, DialogIconType type) => 
        image.SetValue(IconTypeProperty, type);
    
    
    /// <summary>
    /// Set the control as an input of a dialog item.
    /// </summary>
    /// <param name="control">The control.</param>
    /// <param name="isInput">True to set as input.</param>
    public static void SetIsDialogItemInput(Control control, bool isInput) =>
        control.SetValue(IsDialogItemInputProperty, isInput);
    
    
    /// <summary>
    /// Set the type of the separator in dialog.
    /// </summary>
    /// <param name="separator">The <see cref="Separator"/>.</param>
    /// <param name="type">The type of the separator.</param>
    public static void SetSeparatorType(Separator separator, DialogSeparatorType type) => 
        separator.SetValue(SeparatorTypeProperty, type);
    
    
    /// <summary>
    /// Set the role of the text in dialog.
    /// </summary>
    /// <param name="textBlock"><see cref="TextBlock"/> which show the text.</param>
    /// <param name="role">The role of the text.</param>
    public static void SetTextRole(TextBlock textBlock, DialogTextRole role) => 
        textBlock.SetValue(TextRoleProperty, role);
}


/// <summary>
/// Role of button in dialog.
/// </summary>
public enum DialogButtonRole
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Control button.
    /// </summary>
    Control,
    /// <summary>
    /// Control button with icon.
    /// </summary>
    IconControl,
    /// <summary>
    /// Control button with accent color.
    /// </summary>
    ControlWithAccentColor,
    /// <summary>
    /// Input of a dialog item.
    /// </summary>
    ItemInput,
    /// <summary>
    /// To show more information.
    /// </summary>
    ShowInformation,
}


/// <summary>
/// Type of icon in dialog.
/// </summary>
public enum DialogIconType
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Icon with default size.
    /// </summary>
    Default,
    /// <summary>
    /// Icon with large size.
    /// </summary>
    Large,
    /// <summary>
    /// Icon for standalone description.
    /// </summary>
    Description,
    /// <summary>
    /// Icon for description below an input control.
    /// </summary>
    DescriptionBelowInputControl,
    /// <summary>
    /// Icon for description below a label.
    /// </summary>
    DescriptionBelowLabel,
    /// <summary>
    /// Icon in the icon button.
    /// </summary>
    IconControlButton,
}


/// <summary>
/// Type of separator in dialog.
/// </summary>
public enum DialogSeparatorType
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Separator between control buttons.
    /// </summary>
    ControlButton,
    /// <summary>
    /// Separator between items.
    /// </summary>
    Item,
    /// <summary>
    /// Separator between inner items.
    /// </summary>
    InnerItem,
    /// <summary>
    /// Separator with micro size.
    /// </summary>
    Micro,
    /// <summary>
    /// Separator with small size.
    /// </summary>
    Small,
    /// <summary>
    /// Separator with default size.
    /// </summary>
    Default,
    /// <summary>
    /// Separator with large size.
    /// </summary>
    Large,
}


/// <summary>
/// Role of text in dialog.
/// </summary>
public enum DialogTextRole
{
    /// <summary>
    /// None.
    /// </summary>
    None,
    /// <summary>
    /// Default.
    /// </summary>
    Default,
    /// <summary>
    /// Header of an items group.
    /// </summary>
    ItemsGroupHeader,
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