namespace AlbumManager.Core.Model;

/// <summary>A crop rectangle in upright source pixels.</summary>
public readonly record struct CropRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    /// <summary>True if the rectangle is non-empty and inside a <paramref name="width"/> × <paramref name="height"/> image.</summary>
    public bool IsInside(int width, int height) => Width > 0 && Height > 0 && X >= 0 && Y >= 0 && Right <= width && Bottom <= height;

    public override string ToString() => $"{Width}×{Height}+{X}+{Y}";
}
