using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace AlbumManager.App.ViewModels;

/// <summary>Small functions for x:Bind.</summary>
public static class Bool
{
    public static bool Not(bool value) => !value;

    /// <summary>Dims items that are not available (e.g. a recent project whose file is gone).</summary>
    public static double Opacity(bool available) => available ? 1.0 : 0.5;

    /// <summary>Places a child of a Canvas-like panel by its margin.</summary>
    public static Thickness Offset(double left, double top) => new(left, top, 0, 0);

    /// <summary>Caution badges stand out; information badges stay quiet.</summary>
    public static Brush BadgeBrush(bool isWarning) =>
        (Brush)Application.Current.Resources[isWarning ? "SystemFillColorCautionBackgroundBrush" : "ControlFillColorSecondaryBrush"];
}
