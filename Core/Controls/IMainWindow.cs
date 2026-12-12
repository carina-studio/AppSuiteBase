using Avalonia.Platform;
using System.ComponentModel;
using System.Windows.Input;

namespace CarinaStudio.AppSuite.Controls;

/// <summary>
/// Main window interface.
/// </summary>
public interface IMainWindow : INotifyPropertyChanged
{
    /// <summary>
    /// Cancel pending window size saving.
    /// </summary>
    void CancelSavingSize();


    /// <summary>
    /// Check whether multiple main windows were opened or not.
    /// </summary>
    bool HasMultipleMainWindows { get; }


    /// <summary>
    /// Check whether multiple main windows were opened in the desktop which contains this window or not.
    /// </summary>
    bool HasMultipleMainWindowsInSameDesktop { get; }


    /// <summary>
    /// Command to layout main windows.
    /// </summary>
    /// <remarks>Type of parameter is <see cref="MultiWindowLayout"/>.</remarks>
    ICommand LayoutMainWindowsCommand { get; }


    /// <summary>
    /// Get the <see cref="Screen"/> which currently displays the window.
    /// </summary>
    public Screen? Screen { get; }
}