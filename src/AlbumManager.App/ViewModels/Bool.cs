namespace AlbumManager.App.ViewModels;

/// <summary>Small functions for x:Bind.</summary>
public static class Bool
{
    public static bool Not(bool value) => !value;

    /// <summary>Dims items that are not available (e.g. a recent project whose file is gone).</summary>
    public static double Opacity(bool available) => available ? 1.0 : 0.5;
}
