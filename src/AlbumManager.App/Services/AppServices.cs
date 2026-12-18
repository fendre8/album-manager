using AlbumManager.Core.Localization;
using AlbumManager.Core.Settings;

namespace AlbumManager.App.Services;

/// <summary>
/// The app's composition root. Kept deliberately small; a DI container can replace it when
/// the number of services grows.
/// </summary>
public sealed class AppServices
{
    private AppServices(UserSettingsStore settingsStore, UserSettings settings)
    {
        SettingsStore = settingsStore;
        Settings = settings;
    }

    public UserSettingsStore SettingsStore { get; }

    /// <summary>The settings as loaded at startup (the language in effect for this run).</summary>
    public UserSettings Settings { get; }

    public ILocalizer Localizer { get; } = new ResourceLocalizer();

    /// <summary>%LOCALAPPDATA%\AlbumManager — per-user, not roamed.</summary>
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlbumManager");

    public static AppServices Create()
    {
        var store = new UserSettingsStore(Path.Combine(DataFolder, "settings.json"));
        return new AppServices(store, store.Load());
    }
}
