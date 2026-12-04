using Microsoft.UI.Dispatching;
using Gungun.Services;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Gungun.Pro.Clips;

/// <summary>
/// Reads the text out of captured shots with the system's own recognizer
/// (<see cref="OcrEngine"/>). Nothing leaves the machine and nothing is uploaded: this is the
/// Windows OCR language pack doing the work locally, which is why a screenshot of a receipt can
/// become selectable text with no network in sight.
/// </summary>
/// <remarks>
/// Recognition is opt-in per shot and runs once. The answer is stored on the clip, so the "Copy
/// Text" action survives a restart without paying for the OCR again. When the machine has no OCR
/// language installed there is nothing to offer, so the card simply never grows the action.
/// </remarks>
internal sealed class ClipOcrService : IDisposable
{
    private readonly ClipStore _store;
    private readonly DispatcherQueue _dispatcher;

    private OcrEngine? _engine;
    private bool _engineChecked;
    private readonly HashSet<Guid> _running = new();

    // One recognizer, one recognition at a time: the engine rejects a second call made while it is
    // working ("Another RecognizeAsync operation is already running") and the warm-up start would
    // otherwise trip over itself on every board open.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    internal ClipOcrService(ClipStore store, DispatcherQueue dispatcher)
    {
        _store = store;
        _dispatcher = dispatcher;
    }

    /// <summary>Raised on the UI thread when a recognition starts or finishes, so cards can repaint.</summary>
    internal event EventHandler? StateChanged;

    /// <summary>False when this machine has no recognizer, in which case no shot ever offers text.</summary>
    internal bool IsAvailable => Engine() is not null;

    /// <summary>Whether a shot is being read right now, which is what the card's "Reading text…" needs.</summary>
    internal bool IsReading(Guid clipId) => _running.Contains(clipId);

    /// <summary>
    /// Reads every shot that has never been read - the ones captured before this feature existed,
    /// say. Bounded to the newest few so opening the board does not start a long crawl.
    /// </summary>
    internal void Warm(int limit = 8)
    {
        if (!IsAvailable)
        {
            return;
        }

        foreach (var clip in _store.Items.Where(clip => clip.Kind == ClipKind.Image && clip.OcrText is null).Take(limit))
        {
            _ = ReadAsync(clip);
        }
    }

    /// <summary>
    /// Recognizes a shot and files the answer against the clip. Safe to call twice: a clip that is
    /// already being read is left alone.
    /// </summary>
    internal async Task<string?> ReadAsync(ClipItem clip)
    {
        if (_disposed || !clip.HasImage || _running.Contains(clip.Id))
        {
            return clip.OcrText;
        }

        if (Engine() is not { } engine)
        {
            return null;
        }

        Post(() =>
        {
            if (_running.Add(clip.Id))
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        });

        string? text = null;

        try
        {
            using var bitmap = await DecodeAsync(_store.PathOf(clip), OcrEngine.MaxImageDimension);
            if (bitmap is not null)
            {
                await _gate.WaitAsync();
                try
                {
                    var result = await engine.RecognizeAsync(bitmap);
                    text = OcrText.Compose(result.Lines.Select(line => line.Text));
                }
                finally
                {
                    _gate.Release();
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("The shot's text could not be read", ex);
        }

        // Nothing worth copying is remembered as "read, but empty" so it is not retried forever.
        var stored = OcrText.IsWorthKeeping(text) ? text!.Trim() : string.Empty;

        Post(() =>
        {
            _running.Remove(clip.Id);
            _store.SetOcrText(clip.Id, stored);
            StateChanged?.Invoke(this, EventArgs.Empty);
        });

        return stored;
    }

    /// <summary>
    /// Decodes the PNG to the pixel format the recognizer wants, scaled down to the size it can
    /// accept. A 5K screenshot would otherwise be rejected outright by the engine.
    /// </summary>
    private static async Task<SoftwareBitmap?> DecodeAsync(string path, uint maxEdge)
    {
        using var stream = await FileRandomAccessStream.OpenAsync(path, FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);

        var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        var ratio = maxEdge == 0 || longest <= maxEdge ? 1d : (double)maxEdge / longest;

        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * ratio)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * ratio)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };

        return await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
    }

    /// <summary>
    /// The recognizer for the user's own languages, built once. A machine with no OCR pack answers
    /// null, and that answer is remembered: asking again on every shot would only be slower.
    /// </summary>
    private OcrEngine? Engine()
    {
        if (_engine is not null || _engineChecked)
        {
            return _engine;
        }

        _engineChecked = true;

        try
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages();

            if (_engine is null)
            {
                AppLogger.Log("No OCR language is installed; shots will not offer text");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("The OCR engine could not be created", ex);
        }

        return _engine;
    }

    private void Post(Action action)
    {
        if (_disposed)
        {
            return;
        }

        if (_dispatcher.HasThreadAccess)
        {
            action();
            return;
        }

        _dispatcher.TryEnqueue(() => action());
    }

    public void Dispose()
    {
        _disposed = true;
        _gate.Dispose();
    }
}
