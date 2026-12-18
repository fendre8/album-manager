using AlbumManager.Core.Localization;
using AlbumManager.Core.Settings;
using AlbumManager.Imaging.Analysis;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;
using AlbumManager.Imaging.Import;
using AlbumManager.Imaging.Projects;
using AlbumManager.Imaging.Thumbnails;

namespace AlbumManager.App.Services;

/// <summary>
/// The app's composition root. Kept deliberately small; a DI container can replace it when
/// the number of services grows.
/// </summary>
public sealed class AppServices
{
    private readonly Lazy<AnalysisRunner> _analysis;

    private AppServices(UserSettingsStore settingsStore, UserSettings settings)
    {
        SettingsStore = settingsStore;
        Settings = settings;
        var reader = new MagickImageReader();
        Reader = reader;
        ProjectLoader = new ProjectLoader(new FolderScanner(reader));
        // The face model is loaded on first use, not at startup.
        Thumbnails = new ThumbnailCache(reader, Path.Combine(DataFolder, "thumbnails"));
        Shell = new ViewModels.ShellViewModel(this);
        _analysis = new(() => new AnalysisRunner(new ImageAnalyzer(reader, MergedFaceDetector.CreateDefault(new YuNetFaceDetector()))));
    }

    public UserSettingsStore SettingsStore { get; }

    /// <summary>The settings as loaded at startup (the language in effect for this run).</summary>
    public UserSettings Settings { get; }

    public ILocalizer Localizer { get; } = new ResourceLocalizer();

    public IImageReader Reader { get; }

    public ProjectLoader ProjectLoader { get; }

    public AnalysisRunner Analysis => _analysis.Value;

    /// <summary>Review-grid previews, cached per user (never next to the photos).</summary>
    public ThumbnailCache Thumbnails { get; }

    /// <summary>Which project is open.</summary>
    public ViewModels.ShellViewModel Shell { get; }

    /// <summary>Folder and file pickers; MainWindow gives it its window.</summary>
    public PickerService Pickers { get; } = new();

    /// <summary>%LOCALAPPDATA%\AlbumManager — per-user, not roamed.</summary>
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlbumManager");

    public static AppServices Create()
    {
        var store = new UserSettingsStore(Path.Combine(DataFolder, "settings.json"));
        return new AppServices(store, store.Load());
    }
}
