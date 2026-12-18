using AlbumManager.Core.Settings;

namespace AlbumManager.Core.Tests.Settings;

public sealed class RecentProjectsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("recent-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Most_recent_first_without_duplicates_and_capped()
    {
        var settings = UserSettings.Default;
        for (int i = 0; i < 12; i++)
        {
            settings = settings.WithRecentProject($@"C:\p\{i}.albumproj");
        }
        settings = settings.WithRecentProject(@"c:\P\5.ALBUMPROJ");

        Assert.Equal(UserSettings.MaxRecentProjects, settings.RecentProjects.Count);
        Assert.Equal(@"c:\P\5.ALBUMPROJ", settings.RecentProjects[0]);
        Assert.Equal(@"C:\p\11.albumproj", settings.RecentProjects[1]);
        Assert.Single(settings.RecentProjects, p => p.Contains('5', StringComparison.Ordinal));
        Assert.DoesNotContain(@"C:\p\5.albumproj", settings.WithoutRecentProject(@"C:\p\5.albumproj").RecentProjects, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Update_keeps_what_others_saved()
    {
        var store = new UserSettingsStore(Path.Combine(_folder, "settings.json"));
        store.Update(s => s with { Language = "hu-HU" });

        store.Update(s => s.WithRecentProject(@"C:\p\a.albumproj"));

        Assert.Equal(("hu-HU", 1), (store.Load().Language, store.Load().RecentProjects.Count));
    }
}
