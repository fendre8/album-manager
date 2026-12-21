using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using AlbumManager.Imaging.Thumbnails;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AlbumManager.App.ViewModels;

/// <summary>
/// The crop editor (REQ-CROP-05, -07, -08): one image of the list it was opened from, its
/// plan, and the edits. Every change goes to the project at once and is saved; the frame
/// position while dragging is only shown, and stored when the drag ends.
/// </summary>
public sealed partial class CropEditorViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly ILocalizer _l;
    private readonly ThumbnailCache _thumbnails;
    private readonly IReadOnlyList<string> _files;
    private int _index;

    public CropEditorViewModel(ProjectViewModel project, IReadOnlyList<string> files, string file, ILocalizer localizer, ThumbnailCache thumbnails)
    {
        _project = project;
        _files = files;
        _l = localizer;
        _thumbnails = thumbnails;
        _index = Math.Max(0, files.ToList().IndexOf(file));
        Fits =
        [
            new FilterChoice<FitMode?>(null, _l.Get("Fit_Automatic")),
            new FilterChoice<FitMode?>(FitMode.Crop, _l.Get("Fit_Crop")),
            new FilterChoice<FitMode?>(FitMode.Pad, _l.Get("Fit_Pad")),
            new FilterChoice<FitMode?>(FitMode.PadTrim, _l.Get("Fit_PadTrim")),
        ];
        _project.EditsRestored += OnEditsRestored;
        Load();
    }

    /// <summary>The open project, for the undo and redo buttons.</summary>
    public ProjectViewModel Project => _project;

    /// <summary>Stops following undo and redo (the page is left).</summary>
    public void Detach() => _project.EditsRestored -= OnEditsRestored;

    /// <summary>Raised when the plan changed (the page redraws the frame).</summary>
    public event EventHandler? PlanChanged;

    public IReadOnlyList<FilterChoice<FitMode?>> Fits { get; }

    public string File => _files[_index];

    public ProjectImage Image { get; private set; } = null!;

    public ImagePlan Plan { get; private set; } = null!;

    public ProjectSettings Settings => _project.Project.Settings;

    public bool IsCrop => Plan.Fit == FitMode.Crop;

    /// <summary>Whether "reset to automatic" has a manual crop or fit to undo.</summary>
    public bool CanReset => ImageEditing.CanReset(Image);

    public string Position => _l.Format("Editor_Position", _index + 1, _files.Count);

    [ObservableProperty]
    public partial ImageSource? Preview { get; set; }

    [ObservableProperty]
    public partial FilterChoice<FitMode?> SelectedFit { get; set; }

    [ObservableProperty]
    public partial string? ResolutionWarning { get; set; }

    [ObservableProperty]
    public partial string Details { get; set; } = "";

    /// <summary>The largest sharp print of the crop at the profile's DPI, and the DPI it gets at the profile's print size.</summary>
    [ObservableProperty]
    public partial string PrintSize { get; set; } = "";

    public bool HasResolutionWarning => ResolutionWarning is not null;

    public bool CanGoPrevious => _index > 0;

    public bool CanGoNext => _index < _files.Count - 1;

    partial void OnResolutionWarningChanged(string? value) => OnPropertyChanged(nameof(HasResolutionWarning));

    partial void OnSelectedFitChanged(FilterChoice<FitMode?> value)
    {
        if (value is not null && value.Value != Image.Edits.Fit)
        {
            Edit(EditKind.Fit, i => ImageEditing.SetFit(i, value.Value));
        }
    }

    /// <summary>Shows a frame while it is dragged, with its resolution warning.</summary>
    public void ShowFrame(CropRect rect) => UpdateDetails(rect);

    /// <summary>Stores a frame the user set by mouse or keyboard.</summary>
    public void SetCrop(CropRect rect) => Edit(EditKind.Crop, i => ImageEditing.SetCrop(i, rect, Settings));

    [RelayCommand]
    private void ResetCrop() => Edit(EditKind.Reset, ImageEditing.ResetCrop);

    [RelayCommand]
    private void RotateLeft() => Edit(EditKind.Rotation, i => ImageEditing.Rotate(i, -90));

    [RelayCommand]
    private void RotateRight() => Edit(EditKind.Rotation, i => ImageEditing.Rotate(i, 90));

    [RelayCommand]
    private void Previous()
    {
        if (CanGoPrevious)
        {
            _index--;
            Load();
        }
    }

    [RelayCommand]
    private void Next()
    {
        if (CanGoNext)
        {
            _index++;
            Load();
        }
    }

    private void Edit(EditKind kind, Func<ProjectImage, ImageEdits> change)
    {
        int before = Image.Edits.Rotation;
        _project.UpdateEdits(File, kind, change);
        Refresh(reloadPreview: _project.Project.Find(File)!.Edits.Rotation != before);
    }

    // An undo or redo may have changed this image (from here or from another view).
    private void OnEditsRestored(object? sender, EventArgs e)
    {
        int before = Image.Edits.Rotation;
        Refresh(reloadPreview: _project.Project.Find(File)!.Edits.Rotation != before);
    }

    private void Load()
    {
        _project.LastEditedFile = File;
        Refresh(reloadPreview: true);
    }

    private void Refresh(bool reloadPreview)
    {
        Image = _project.Project.Find(File)!;
        Plan = ImagePlanner.Plan(Image, Settings)!;
        SelectedFit = Fits.First(f => f.Value == Image.Edits.Fit);
        UpdateDetails(Plan.Crop);
        OnPropertyChanged(nameof(File));
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(IsCrop));
        OnPropertyChanged(nameof(CanReset));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        if (reloadPreview)
        {
            Preview = null;
            _ = LoadPreviewAsync(File, Image);
        }
        PlanChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDetails(CropRect? crop)
    {
        string fit = Plan.Fit switch
        {
            FitMode.Pad => _l.Format("Editor_DetailsPad", Plan.Width, Plan.Height, Plan.Pad!.CanvasWidth, Plan.Pad.CanvasHeight),
            FitMode.PadTrim => _l.Format("Editor_DetailsPadTrim", Plan.Width, Plan.Height, Plan.Pad!.CanvasWidth, Plan.Pad.CanvasHeight),
            _ => _l.Format("Editor_DetailsCrop", Plan.Width, Plan.Height, crop?.Width ?? 0, crop?.Height ?? 0),
        };
        Details = Image.Edits.Crop is not null && IsCrop ? fit + " · " + _l.Get("Editor_Manual") : fit;

        ResolutionWarning = null;
        PrintSize = "";
        // A padded canvas is printed at the print size too, so it is checked the same way.
        // The print size and DPI come from the export profile, which also sets the needed pixels.
        var profile = Settings.Export;
        var area = IsCrop ? crop : Plan.Pad?.Window;
        if (area is { } c && ImageEditing.Resolution(c, Settings) is { IsLow: true } r)
        {
            ResolutionWarning = _l.Format(IsCrop ? "Editor_LowResolution" : "Editor_LowResolutionPad", r.Width, r.Height, r.NeededWidth, r.NeededHeight,
                ExportViewModel.Cm(profile.PrintShortMm), ExportViewModel.Cm(profile.PrintLongMm), profile.Dpi);
        }
        if (area is { Width: > 0, Height: > 0 } a)
        {
            var (longMm, shortMm) = PrintResolution.LargestPrint(a.Width, a.Height, profile);
            double dpi = Math.Round(PrintResolution.EffectiveDpi(a.Width, a.Height, profile));
            PrintSize = _l.Format("Editor_PrintSize", ExportViewModel.Cm(shortMm), ExportViewModel.Cm(longMm), profile.Dpi,
                ExportViewModel.Cm(profile.PrintShortMm), ExportViewModel.Cm(profile.PrintLongMm), dpi);
        }
    }

    private async Task LoadPreviewAsync(string file, ProjectImage image)
    {
        string full = Path.Combine(_project.SourceFolder, file.Replace('/', Path.DirectorySeparatorChar));
        string? path = await _thumbnails.GetAsync(full, image.Identity, image.Edits.Rotation, longSide: ThumbnailCache.PreviewLongSide);
        if (path is not null && File == file && Image.Edits.Rotation == image.Edits.Rotation)
        {
            Preview = new BitmapImage(new Uri(path));
        }
    }
}
