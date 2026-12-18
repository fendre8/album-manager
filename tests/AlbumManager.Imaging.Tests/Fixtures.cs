namespace AlbumManager.Imaging.Tests;

/// <summary>Paths of the files in tests/fixtures (copied next to the test assembly).</summary>
internal static class Fixtures
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", name);
}
