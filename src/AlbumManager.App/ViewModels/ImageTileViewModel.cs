using AlbumManager.Core.Import;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using AlbumManager.Imaging.Thumbnails;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AlbumManager.App.ViewModels;

/// <summary>A rectangle in tile pixels.</summary>
public sealed record TileRect(double Left, double Top, double Width, double Height);

/// <summary>A small label on a tile.</summary>
/// <param name="Text">Localized text.</param>
/// <param name="IsWarning">Drawn in the caution colour.</param>
/// <param name="DuplicateOf">For the duplicate badge: the image, so a click opens its comparison (#62).</param>
/// <param name="Tip">The tooltip of a badge that is a link.</param>
public sealed record Badge(string Text, bool IsWarning, string? DuplicateOf = null, string? Tip = null)
{
    public bool IsLink => DuplicateOf is not null;
}

/// <summary>Whether an image is in a duplicate group (#62).</summary>
public enum DuplicateHint
{
    None,

    /// <summary>Two or more copies are exported: a decision is needed.</summary>
    Open,

    /// <summary>All copies but one are excluded (or all of them).</summary>
    Settled,
}

/// <summary>
/// One tile of the review grid (REQ-CROP-09): the thumbnail, the print window with the
/// outside darkened, the faces and the flags. Geometry is in tile pixels, computed from the
/// image plan, so the XAML only places rectangles.
/// </summary>
public sealed partial class ImageTileViewModel : ObservableObject
{
    /// <summary>The square the picture is fitted into.</summary>
    public const double Box = 184;

    private readonly ILocalizer _l;
    private readonly ThumbnailCache _thumbnails;
    private readonly string _sourceFolder;
    private ProjectImage _image;
    private bool _thumbnailRequested;
    private string? _thumbnailKey;

    public ImageTileViewModel(ProjectImage image, ImagePlan plan, string sourceFolder, ILocalizer localizer, ThumbnailCache thumbnails)
    {
        _l = localizer;
        _thumbnails = thumbnails;
        _sourceFolder = sourceFolder;
        _image = image;
        Plan = plan;
        File = image.File;
        Update(image, plan, DuplicateHint.None, isUndated: false);
    }

    public string File { get; }

    public string Name => Path.GetFileName(File);

    public ProjectImage Image => _image;

    public ImagePlan Plan { get; private set; }

    public DuplicateHint Duplicate { get; private set; }

    /// <summary>In a duplicate group, settled or not (the <i>possible duplicates</i> filter).</summary>
    public bool IsDuplicate => Duplicate != DuplicateHint.None;

    /// <summary>In a group that still needs a decision (the <i>needs a look</i> filter).</summary>
    public bool IsOpenDuplicate => Duplicate == DuplicateHint.Open;

    public bool IsUndated { get; private set; }

    public bool IsExcluded => _image.Edits.Excluded;

    public double Opacity => IsExcluded ? 0.4 : 1.0;

    [ObservableProperty]
    public partial ImageSource? Thumbnail { get; set; }

    [ObservableProperty]
    public partial bool ShowFaces { get; set; }

    // ---- geometry (tile pixels) ----

    public double CanvasWidth { get; private set; }

    public double CanvasHeight { get; private set; }

    /// <summary>Margin that centres the canvas in the box.</summary>
    public Microsoft.UI.Xaml.Thickness CanvasMargin => new((Box - CanvasWidth) / 2, (Box - CanvasHeight) / 2, 0, 0);

    public TileRect Picture { get; private set; } = new(0, 0, 0, 0);

    public TileRect Window { get; private set; } = new(0, 0, 0, 0);

    public TileRect ShadeTop { get; private set; } = new(0, 0, 0, 0);

    public TileRect ShadeBottom { get; private set; } = new(0, 0, 0, 0);

    public TileRect ShadeLeft { get; private set; } = new(0, 0, 0, 0);

    public TileRect ShadeRight { get; private set; } = new(0, 0, 0, 0);

    public IReadOnlyList<TileRect> Faces { get; private set; } = [];

    public IReadOnlyList<Badge> Badges { get; private set; } = [];

    public string AccessibleName => string.Join(", ", new[] { Name }.Concat(Badges.Select(b => b.Text)));

    /// <summary>Takes a new state of the image (edits, analysis) and its plan.</summary>
    public void Update(ProjectImage image, ImagePlan plan, DuplicateHint duplicate, bool isUndated)
    {
        _image = image;
        Plan = plan;
        Duplicate = duplicate;
        IsUndated = isUndated;
        Layout();
        Badges = MakeBadges();
        OnPropertyChanged(string.Empty);

        // A turned image needs a new thumbnail.
        if (_thumbnailRequested && _thumbnailKey != Key())
        {
            _thumbnailRequested = false;
            _ = LoadThumbnailAsync();
        }
    }

    /// <summary>Called when the tile becomes visible: loads the thumbnail once.</summary>
    public async Task LoadThumbnailAsync()
    {
        if (_thumbnailRequested)
        {
            return;
        }
        _thumbnailRequested = true;
        string key = Key();
        _thumbnailKey = key;
        string full = Path.Combine(_sourceFolder, File.Replace('/', Path.DirectorySeparatorChar));
        string? path = await _thumbnails.GetAsync(full, _image.Identity, _image.Edits.Rotation);
        if (path is not null && _thumbnailKey == key)
        {
            Thumbnail = new BitmapImage(new Uri(path)) { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = (int)Math.Ceiling(Picture.Width) };
        }
    }

    private string Key() => $"{_image.Identity.Size}|{_image.Identity.ModifiedUtc.UtcTicks}|{_image.Edits.Rotation}";

    private void Layout()
    {
        // The canvas is the image (crop) or the padded canvas (pad); the window is what prints.
        double cw, ch, ix, iy;
        CropRect window;
        if (Plan.Pad is { } pad)
        {
            (cw, ch, ix, iy, window) = (pad.CanvasWidth, pad.CanvasHeight, pad.ImageX, pad.ImageY, pad.Window);
        }
        else
        {
            (cw, ch, ix, iy, window) = (Plan.Width, Plan.Height, 0, 0, Plan.Crop ?? new CropRect(0, 0, Plan.Width, Plan.Height));
        }

        double s = Box / Math.Max(cw, ch);
        CanvasWidth = cw * s;
        CanvasHeight = ch * s;
        Picture = new TileRect(ix * s, iy * s, Plan.Width * s, Plan.Height * s);
        var w = new TileRect(window.X * s, window.Y * s, window.Width * s, window.Height * s);
        Window = w;
        ShadeTop = new TileRect(0, 0, CanvasWidth, w.Top);
        ShadeBottom = new TileRect(0, w.Top + w.Height, CanvasWidth, Math.Max(0, CanvasHeight - w.Top - w.Height));
        ShadeLeft = new TileRect(0, w.Top, w.Left, w.Height);
        ShadeRight = new TileRect(w.Left + w.Width, w.Top, Math.Max(0, CanvasWidth - w.Left - w.Width), w.Height);
        Faces = Plan.Faces.Select(f => new TileRect(Picture.Left + f.X * Picture.Width, Picture.Top + f.Y * Picture.Height, f.Width * Picture.Width, f.Height * Picture.Height)).ToList();
    }

    private List<Badge> MakeBadges()
    {
        var badges = new List<Badge>();
        if (IsExcluded)
        {
            badges.Add(new(_l.Get("Badge_Excluded"), false));
        }
        if (!Plan.IsAnalysed)
        {
            badges.Add(new(_l.Get("Badge_Pending"), false));
        }
        var f = Plan.Flags;
        if (f.HasFlag(CropFlags.NoFace)) badges.Add(new(_l.Get("Badge_NoFace"), true));
        if (f.HasFlag(CropFlags.MainFacesDontFit)) badges.Add(new(_l.Get("Badge_FacesDontFit"), true));
        if (f.HasFlag(CropFlags.FaceAtEdge)) badges.Add(new(_l.Get("Badge_FaceAtEdge"), true));
        if (f.HasFlag(CropFlags.WrongOrientation)) badges.Add(new(_l.Get("Badge_WrongOrientation"), true));
        if (f.HasFlag(CropFlags.LowResolution)) badges.Add(new(_l.Get("Badge_LowResolution"), true));
        if (f.HasFlag(CropFlags.Manual)) badges.Add(new(_l.Get("Badge_Manual"), false));
        if (Plan.Fit != FitMode.Crop) badges.Add(new(_l.Get(Plan.Fit == FitMode.Pad ? "Badge_Pad" : "Badge_PadTrim"), false));
        if (IsDuplicate) badges.Add(new(_l.Get(IsOpenDuplicate ? "Badge_Duplicate" : "Badge_DuplicateSettled"), IsOpenDuplicate, File, _l.Get("Badge_DuplicateTip")));
        if (IsUndated) badges.Add(new(_l.Get("Badge_Undated"), true));
        return badges;
    }

    /// <summary>The category, for the source filter.</summary>
    public SourceCategory? Category => _image.Classification?.Category;
}
