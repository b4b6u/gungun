using System.Runtime.InteropServices;
using System.Text;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Gungun.Services;

/// <summary>
/// The user's desktop wallpaper, for previewing the shell against something real.
/// </summary>
/// <remarks>
/// A preview over a flat dark rectangle answers the wrong question. The one that matters is "will I
/// be able to read this over my own desktop?", and the answer depends on the picture that happens to
/// be behind it. So the shell page shows the tint over the actual wallpaper.
///
/// Two ways to find it: the configured path from <c>SPI_GETDESKWALLPAPER</c>, and the transcoded copy
/// Windows keeps for slideshows and for pictures set from a theme pack, where the configured path is
/// often empty. A failure is normal - a solid-colour desktop has no picture - and is not worth a log
/// line per appearance change.
/// </remarks>
internal static class Wallpaper
{
    private const int GetWallpaper = 0x0073;
    private const int MaxPath = 520;

    private static bool _loaded;
    private static ImageSource? _image;

    /// <summary>The wallpaper as a small image, or null when there is none to show.</summary>
    internal static ImageSource? TryLoad()
    {
        if (_loaded)
        {
            return _image;
        }

        _loaded = true;

        try
        {
            var path = TryPath();
            if (path is null)
            {
                return null;
            }

            var bitmap = new BitmapImage
            {
                // The preview is a 56 px strip; decoding the full 4K file for it would stall the
                // settings page for no visible gain.
                DecodePixelWidth = 480,

                // A bare "C:\..." string parses as a URI with scheme "c", which BitmapImage
                // refuses; the file builder is what makes it a file:// URI.
                UriSource = new UriBuilder { Scheme = Uri.UriSchemeFile, Path = path }.Uri,
            };

            // A wallpaper that fails to decode simply leaves the preview on its plain backdrop;
            // the page says so in words rather than leaving a half-drawn picture.
            bitmap.ImageFailed += (_, e) => AppLogger.Log($"The wallpaper preview could not decode: {e.ErrorMessage}");
            _image = bitmap;
            return _image;
        }
        catch (Exception ex)
        {
            AppLogger.Log("The wallpaper preview could not be loaded", ex);
            return null;
        }
    }

    /// <summary>The file the desktop is currently painted with, if Windows knows it.</summary>
    internal static string? TryPath()
    {
        try
        {
            var buffer = new StringBuilder(MaxPath);
            if (SystemParametersInfo(GetWallpaper, buffer.Capacity, buffer, 0)
                && buffer.Length > 0
                && File.Exists(buffer.ToString()))
            {
                return buffer.ToString();
            }
        }
        catch (Exception)
        {
            // Fall through to the transcoded copy.
        }

        try
        {
            var roaming = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft",
                "Windows",
                "Themes");

            foreach (var name in new[] { "TranscodedWallpaper", "TranscodedWallpaper.jpg" })
            {
                var candidate = Path.Combine(roaming, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch (Exception)
        {
            // No wallpaper is a supported state, not an error.
        }

        return null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfo(
        uint action,
        int parameter,
        StringBuilder value,
        uint update);
}
