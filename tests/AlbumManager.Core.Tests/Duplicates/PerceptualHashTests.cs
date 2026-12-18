using AlbumManager.Core.Duplicates;

namespace AlbumManager.Core.Tests.Duplicates;

public class PerceptualHashTests
{
    private static byte[] Pattern(int width, int height, int seed)
    {
        var rnd = new Random(seed);
        var cells = new byte[8, 8];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                cells[y, x] = (byte)rnd.Next(256);
            }
        }
        var gray = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                gray[(y * width) + x] = cells[y * 8 / height, x * 8 / width];
            }
        }
        return gray;
    }

    [Fact]
    public void Same_picture_at_different_sizes_hashes_alike()
    {
        var small = PerceptualHash.Compute(Pattern(64, 48, 1), 64, 48);
        var large = PerceptualHash.Compute(Pattern(400, 300, 1), 400, 300);

        Assert.True(small.DistanceTo(large) <= 2, $"distance {small.DistanceTo(large)}");
    }

    [Fact]
    public void Brightness_shift_keeps_the_hash()
    {
        byte[] gray = Pattern(128, 96, 1);
        byte[] brighter = gray.Select(v => (byte)Math.Min(255, v + 20)).ToArray();

        Assert.True(PerceptualHash.Compute(gray, 128, 96).DistanceTo(PerceptualHash.Compute(brighter, 128, 96)) <= 4);
    }

    [Fact]
    public void Different_pictures_are_far_apart()
    {
        var a = PerceptualHash.Compute(Pattern(128, 96, 1), 128, 96);
        var b = PerceptualHash.Compute(Pattern(128, 96, 2), 128, 96);

        Assert.True(a.DistanceTo(b) > DuplicateFinder.DefaultThreshold, $"distance {a.DistanceTo(b)}");
    }

    [Fact]
    public void Tiny_images_are_upscaled_not_rejected() =>
        _ = PerceptualHash.Compute(Pattern(8, 8, 1), 8, 8);

    [Fact]
    public void Wrong_buffer_size_is_rejected() =>
        Assert.Throws<ArgumentException>(() => PerceptualHash.Compute(new byte[10], 4, 4));

    [Fact]
    public void Hex_round_trip()
    {
        var hash = new PerceptualHash(0x0123456789abcdefUL);

        Assert.Equal("0123456789abcdef", hash.ToString());
        Assert.Equal(hash, PerceptualHash.Parse("0123456789abcdef"));
        Assert.Equal(64, new PerceptualHash(0).DistanceTo(new PerceptualHash(ulong.MaxValue)));
    }
}
