namespace Gungun.Services.Glass;

/// <summary>
/// The paper grain, generated rather than shipped as a texture. Two octaves of wrapped value noise
/// at 96x96 tile seamlessly, so the overlay can repeat across the shell without a visible seam and
/// the repository carries no borrowed bitmap.
///
/// Pixels come out premultiplied BGRA: light specks are white, dark specks are black, and both
/// carry the noise amplitude in their alpha, which is what lets one texture add tooth to a near-black
/// glass card and to an opaque paper card at the same time.
/// </summary>
public static class PaperNoise
{
    public const int DefaultSize = 96;

    public const int DefaultSeed = 0x67756E67; // "gung"

    /// <summary>Alpha of the strongest speck, before the overlay's own opacity is applied.</summary>
    public const double SpeckAlpha = 0.8;

    /// <summary>Grain strength per card style: a hint on glass, real tooth on paper.</summary>
    public const double LiquidOpacity = 0.035;

    public const double SolidOpacity = 0.075;

    public static double OpacityFor(string cardStyle) =>
        string.Equals(cardStyle, Settings.CardStyles.Solid, StringComparison.OrdinalIgnoreCase)
            ? SolidOpacity
            : LiquidOpacity;

    /// <summary>
    /// Premultiplied BGRA pixels for a tile of the given size. The lattice wraps at the tile edges,
    /// so a square tile repeats seamlessly; the shell fits one tile to itself and never repeats.
    /// </summary>
    public static byte[] Build(int width, int height, int seed = DefaultSeed)
    {
        if (width < 8 || height < 8)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "A grain tile needs at least 8 pixels a side.");
        }

        var pixels = new byte[width * height * 4];
        var coarse = 8;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)width;
                var v = y / (double)height;

                // Two octaves: the 8-cell base gives the paper tooth, the 24-cell detail breaks it up.
                var value = 0.72 * WrappedNoise(u, v, coarse, seed)
                          + 0.28 * WrappedNoise(u, v, coarse * 3, seed ^ 0x5EED);

                value = Math.Clamp((value - 0.5) * 1.9, -1.0, 1.0);
                var alpha = Math.Abs(value) * SpeckAlpha;
                var offset = (y * width + x) * 4;

                // Premultiplied: white speck = (a,a,a,a), black speck = (0,0,0,a).
                var grey = value > 0 ? alpha : 0.0;
                var byteValue = (byte)Math.Clamp(Math.Round(grey * 255.0), 0, 255);
                pixels[offset] = byteValue;
                pixels[offset + 1] = byteValue;
                pixels[offset + 2] = byteValue;
                pixels[offset + 3] = (byte)Math.Clamp(Math.Round(alpha * 255.0), 0, 255);
            }
        }

        return pixels;
    }

    /// <summary>Value noise on a periodic lattice, bilinearly interpolated and wrapped at the tile.</summary>
    private static double WrappedNoise(double u, double v, int cells, int seed)
    {
        var x = u * cells;
        var y = v * cells;
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        var sx = fx * fx * (3 - 2 * fx);
        var sy = fy * fy * (3 - 2 * fy);

        var n00 = Hash(x0, y0, cells, seed);
        var n10 = Hash(x0 + 1, y0, cells, seed);
        var n01 = Hash(x0, y0 + 1, cells, seed);
        var n11 = Hash(x0 + 1, y0 + 1, cells, seed);

        var top = n00 + (n10 - n00) * sx;
        var bottom = n01 + (n11 - n01) * sx;
        return top + (bottom - top) * sy;
    }

    private static double Hash(int x, int y, int cells, int seed)
    {
        // Wrapping the lattice is what makes the tile seamless.
        var wx = ((x % cells) + cells) % cells;
        var wy = ((y % cells) + cells) % cells;

        unchecked
        {
            var h = (uint)(wx * 374761393 + wy * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }
}
