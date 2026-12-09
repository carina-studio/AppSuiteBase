using Avalonia;
using Avalonia.Controls;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Attached properties for elements inside items of <see cref="ListBox"/>, <see cref="TreeView"/> and <see cref="ComboBox"/>.
/// </summary>
public static class SelectionElement
{
    /// <summary>
    /// Inherited property to indicate whether the element is inside the content of an item which is selected and enabled.
    /// </summary>
    /// <remarks>The value is set by styles on the template part which hosts the content of the item, and is inherited only by the content of that item, not by its child items.</remarks>
    public static readonly AttachedProperty<bool> IsInSelectedItemProperty = AvaloniaProperty.RegisterAttached<Control, bool>("IsInSelectedItem", typeof(SelectionElement), false, inherits: true);


    /// <summary>
    /// Check whether the element is inside the content of an item which is selected and enabled.
    /// </summary>
    /// <param name="control">The element control.</param>
    /// <returns>True if the element is inside the content of a selected item.</returns>
    public static bool GetIsInSelectedItem(Control control) =>
        control.GetValue(IsInSelectedItemProperty);


    /// <summary>
    /// Set whether the element is inside the content of an item which is selected and enabled.
    /// </summary>
    /// <param name="control">The element control.</param>
    /// <param name="isInSelectedItem">True if the element is inside the content of a selected item.</param>
    /// <remarks>The value is normally set by styles of AppSuite.</remarks>
    public static void SetIsInSelectedItem(Control control, bool isInSelectedItem) =>
        control.SetValue(IsInSelectedItemProperty, isInSelectedItem);
}