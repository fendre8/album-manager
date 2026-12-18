using AlbumManager.Core.Export;
using AlbumManager.Core.Settings;

namespace AlbumManager.Core.Tests.Settings;

public sealed class UserSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "AlbumManager.Tests", Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Missing_file_gives_defaults() =>
        Assert.Equal(UserSettings.Default, new UserSettingsStore(SettingsPath).Load());

    [Fact]
    public void Saved_settings_round_trip_and_create_the_folder()
    {
        var store = new UserSettingsStore(SettingsPath);

        store.Save(new UserSettings { Language = "en-US" });

        Assert.Equal("en-US", store.Load().Language);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void Window_state_and_faces_round_trip_and_a_broken_size_is_dropped()
    {
        var store = new UserSettingsStore(SettingsPath);

        store.Save(new UserSettings { Window = new WindowState(1400, 900, IsMaximized: true), ShowFaces = true });
        var loaded = store.Load();

        Assert.Equal((new WindowState(1400, 900, true), true), (loaded.Window, loaded.ShowFaces));

        store.Save(new UserSettings { Window = new WindowState(0, 900, false) });
        Assert.Null(store.Load().Window);
    }

    [Fact]
    public void Export_profiles_round_trip_and_replace_by_name()
    {
        var store = new UserSettingsStore(SettingsPath);
        var lab = ExportPresets.BuiltIn[2] with { Name = "Lab", JpegQuality = 90 };

        var settings = UserSettings.Default.WithExportProfile(lab).WithExportProfile(ExportProfile.Default with { Name = "Mini", PrintLongMm = 90, PrintShortMm = 60 });
        settings = settings.WithExportProfile(lab with { Name = " lab ", JpegQuality = 80 });
        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(["lab", "Mini"], loaded.ExportProfiles.Select(p => p.Name)); // the replacement keeps the place, the name is trimmed
        Assert.Equal(80, loaded.ExportProfiles[0].JpegQuality);
        Assert.Equal(["Mini"], loaded.WithoutExportProfile("LAB").ExportProfiles.Select(p => p.Name));
        Assert.Throws<ArgumentException>(() => settings.WithExportProfile(lab with { Dpi = 1 }));
    }

    [Fact]
    public void Repeated_export_profiles_from_a_hand_edit_keep_the_first()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """
            { "exportProfiles": [ { "name": "A", "dpi": 200 }, { "name": "a", "dpi": 400 }, null ] }
            """);

        var profiles = new UserSettingsStore(SettingsPath).Load().ExportProfiles;

        Assert.Equal(("A", 200), (profiles.Single().Name, profiles.Single().Dpi));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    public void Unreadable_file_gives_defaults(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);

        Assert.Equal(UserSettings.Default, new UserSettingsStore(SettingsPath).Load());
    }

    [Theory]
    [InlineData("""{ "language": "de-DE" }""", null)]
    [InlineData("""{ "language": "hu" }""", "hu-HU")]
    public void Unsupported_or_partial_language_is_normalized(string json, string? expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, json);

        Assert.Equal(expected, new UserSettingsStore(SettingsPath).Load().Language);
    }

    [Fact]
    public void Saving_overwrites_the_previous_file()
    {
        var store = new UserSettingsStore(SettingsPath);
        store.Save(new UserSettings { Language = "hu-HU" });

        store.Save(new UserSettings { Language = null });

        Assert.Null(store.Load().Language);
    }
}
