using Microsoft.UI.Dispatching;
using Gungun.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Gungun.Pro.Clips;

/// <summary>
/// Watches the Windows clipboard. Text and links are kept as text; bitmaps are written to disk twice,
/// once at full size and once as a thumbnail, because holding screenshots in memory until the app
/// closes is how a clipboard manager becomes the reason a laptop swaps.
///
/// Everything runs through the overlay's dispatcher: the WinRT clipboard is apartment-bound, and
/// <see cref="Clipboard.ContentChanged"/> arrives on a pool thread.
/// </summary>
internal sealed class ClipboardWatcher : IDisposable
{
    private const int ThumbnailEdge = 480;

    private readonly ClipStore _store;
    private readonly DispatcherQueue _dispatcher;
    private readonly Action<ClipItem> _onCaptured;

    private DateTime _ignoreUntil = DateTime.MinValue;
    private bool _started;

    internal ClipboardWatcher(ClipStore store, DispatcherQueue dispatcher, Action<ClipItem> onCaptured)
    {
        _store = store;
        _dispatcher = dispatcher;
        _onCaptured = onCaptured;
    }

    internal void Start()
    {
        if (_started)
        {
            return;
        }

        Clipboard.ContentChanged += OnContentChanged;
        _started = true;
    }

    /// <summary>
    /// Puts text back on the clipboard for the click-to-copy action, and tells the watcher to ignore
    /// the change it is about to see so the card does not jump to the front of the line every time it
    /// is clicked. False means Windows refused the clipboard just now.
    /// </summary>
    internal Task<bool> CopyTextAsync(string text) => SetClipboardAsync(package => package.SetText(text));

    internal async Task<bool> CopyImageAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            return await SetClipboardAsync(package =>
                package.SetBitmap(RandomAccessStreamReference.CreateFromFile(file)));
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException)
        {
            // The file was evicted from the cache; nothing to copy and nothing to repair.
            return false;
        }
    }

    /// <summary>
    /// Replaces the clipboard through the shared writer, which absorbs the transient
    /// CLIPBRD_E_CANT_OPEN refusals that used to reach the user as an unhandled crash, and tells
    /// the watcher to ignore the change it is about to see.
    /// </summary>
    private Task<bool> SetClipboardAsync(Action<DataPackage> fill)
    {
        _ignoreUntil = DateTime.UtcNow.AddSeconds(2);
        return ClipboardWriter.SetAsync(fill);
    }

    private void OnContentChanged(object? sender, object e)
    {
        if (!_dispatcher.TryEnqueue(() => _ = CaptureAsync()))
        {
            // The dispatcher is gone, which means the app is closing.
        }
    }

    private async Task CaptureAsync()
    {
        if (DateTime.UtcNow < _ignoreUntil)
        {
            return;
        }

        try
        {
            var view = Clipboard.GetContent();
            var now = DateTime.Now;

            if (view.Contains(StandardDataFormats.Bitmap))
            {
                var clip = await CaptureBitmapAsync(view, now);
                if (clip is not null)
                {
                    _onCaptured(clip);
                }

                return;
            }

            if (view.Contains(StandardDataFormats.Text))
            {
                var text = await view.GetTextAsync();
                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                _onCaptured(_store.AddText(text, now));
            }
        }
        catch (Exception)
        {
            // The clipboard is owned by another process while it is being written; the next change
            // will arrive on its own. A missed clip is not worth a dialog.
        }
    }

    private async Task<ClipItem?> CaptureBitmapAsync(DataPackageView view, DateTime now)
    {
        var reference = await view.GetBitmapAsync();
        using var stream = await reference.OpenReadAsync();

        var tempPng = Path.Combine(Path.GetTempPath(), $"gungun-clip-{Guid.NewGuid():N}.png");
        var tempThumb = Path.Combine(Path.GetTempPath(), $"gungun-thumb-{Guid.NewGuid():N}.png");

        try
        {
            using (var destination = File.Create(tempPng))
            {
                await RandomAccessStream.CopyAsync(stream, destination.AsRandomAccessStream());
            }

            if (await TryWriteThumbnailAsync(tempPng, tempThumb) is false)
            {
                // No thumbnailer: the board falls back to the full image.
                tempThumb = null!;
            }

            // AddImage moves both files into the clip folder, so this is a no-op on success.
            return _store.AddImage(tempPng, tempThumb, now);
        }
        finally
        {
            // A failed capture must not leave a screenshot of whatever was on screen in %TEMP%.
            TryDeleteTemp(tempPng);
            TryDeleteTemp(tempThumb);
        }
    }

    private static void TryDeleteTemp(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.Log("A temporary clip file could not be removed", ex);
        }
    }

    /// <summary>
    /// Writes a small copy for the board. Decodes once at the scaled size we want and re-encodes as
    /// PNG: the platform thumbnailer can hand back the original bytes, which would defeat the point of
    /// a thumbnail and cost as much disk as the full shot.
    /// </summary>
    private static async Task<bool> TryWriteThumbnailAsync(string sourcePath, string destinationPath)
    {
        try
        {
            using var source = await FileRandomAccessStream.OpenAsync(sourcePath, FileAccessMode.Read);
            var decoder = await BitmapDecoder.CreateAsync(source);

            var ratio = Math.Min(
                1.0,
                Math.Min((double)ThumbnailEdge / decoder.PixelWidth, (double)ThumbnailEdge / decoder.PixelHeight));

            var width = (uint)Math.Max(1, decoder.PixelWidth * ratio);
            var height = (uint)Math.Max(1, decoder.PixelHeight * ratio);

            var transform = new BitmapTransform
            {
                ScaledWidth = width,
                ScaledHeight = height,
                InterpolationMode = BitmapInterpolationMode.Fant,
            };

            var pixels = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage);

            using var scaled = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, scaled);
            encoder.SetPixelData(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                width,
                height,
                decoder.DpiX,
                decoder.DpiY,
                pixels.DetachPixelData());
            await encoder.FlushAsync();

            scaled.Seek(0);
            using var output = File.Create(destinationPath);
            await RandomAccessStream.CopyAsync(scaled, output.AsRandomAccessStream());
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (!_started)
        {
            return;
        }

        Clipboard.ContentChanged -= OnContentChanged;
        _started = false;
    }
}
