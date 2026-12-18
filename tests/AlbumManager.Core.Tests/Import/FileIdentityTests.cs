using AlbumManager.Core.Import;

namespace AlbumManager.Core.Tests.Import;

public sealed class FileIdentityTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"identity-{Guid.NewGuid():N}.bin");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Identity_is_size_and_whole_second_time()
    {
        File.WriteAllBytes(_path, [1, 2, 3]);
        File.SetLastWriteTimeUtc(_path, new DateTime(2025, 6, 14, 16, 30, 12, 789, DateTimeKind.Utc));

        var identity = FileIdentity.Of(new FileInfo(_path));

        Assert.Equal(3, identity.Size);
        Assert.Equal(new DateTimeOffset(2025, 6, 14, 16, 30, 12, TimeSpan.Zero), identity.ModifiedUtc);
        Assert.Null(identity.Sha256);
    }

    [Fact]
    public async Task Hash_is_computed_on_demand()
    {
        File.WriteAllText(_path, "abc");

        var identity = await FileIdentity.Of(new FileInfo(_path)).WithHashAsync(_path, TestContext.Current.CancellationToken);

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", identity.Sha256);
    }

    [Fact]
    public void Matching_uses_size_and_time_unless_both_have_a_hash()
    {
        var t = new DateTimeOffset(2025, 6, 14, 16, 30, 12, TimeSpan.Zero);
        var a = new FileIdentity(100, t);

        Assert.True(a.Matches(new FileIdentity(100, t)));
        Assert.False(a.Matches(new FileIdentity(101, t)));
        Assert.False(a.Matches(new FileIdentity(100, t.AddSeconds(1))));
        Assert.True(a.Matches(new FileIdentity(100, t, "ab")));
        Assert.True((a with { Sha256 = "AB" }).Matches(new FileIdentity(100, t.AddHours(1), "ab")));
        Assert.False((a with { Sha256 = "ab" }).Matches(new FileIdentity(100, t, "cd")));
    }
}
