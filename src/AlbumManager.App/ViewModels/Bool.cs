using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace AlbumManager.App.ViewModels;

/// <summary>Small functions for x:Bind.</summary>
public static class Bool
{
    public static bool Not(bool value) => !value;

    /// <summary>Dims items that are not available (e.g. a recent project whose file is gone).</summary>
    public static double Opacity(bool available) => available ? 1.0 : 0.5;

    /// <summary>Places a child of a Canvas-like panel by its margin.</summary>
    public static Thickness Offset(double left, double top) => new(left, top, 0, 0);

    /// <summary>Visible when the value is false.</summary>
    public static Visibility Collapsed(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>What the user set by hand is shown in semibold.</summary>
    public static FontWeight Weight(bool manual) => manual ? FontWeights.SemiBold : FontWeights.Normal;

    /// <summary>A missing value (e.g. no date) in the caution colour.</summary>
    public static Brush CautionText(bool caution) =>
        (Brush)Application.Current.Resources[caution ? "SystemFillColorCautionBrush" : "TextFillColorPrimaryBrush"];

    /// <summary>A check result: secondary text when fine, the critical colour when not.</summary>
    public static Brush ValidText(bool valid) =>
        (Brush)Application.Current.Resources[valid ? "TextFillColorSecondaryBrush" : "SystemFillColorCriticalBrush"];

    /// <summary>Caution badges stand out; information badges stay quiet.</summary>
    public static Brush BadgeBrush(bool isWarning) =>
        (Brush)Application.Current.Resources[isWarning ? "SystemFillColorCautionBackgroundBrush" : "ControlFillColorSecondaryBrush"];
}
