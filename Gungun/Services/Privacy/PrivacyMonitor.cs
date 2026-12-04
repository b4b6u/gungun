using Microsoft.UI.Dispatching;

namespace Gungun.Services.Privacy;

/// <summary>
/// Watches whether anything on the machine is holding the microphone or the camera open, and
/// reports it as two booleans for the lamps in the header.
/// </summary>
/// <remarks>
/// Windows has no event that says a capture session started, so this is a poll - a read of the
/// consent store that costs a handful of registry keys, made off the UI thread once a second.
/// <see cref="Changed"/> is only raised when the answer actually flips, so a quiet machine leaves
/// the header alone. A read that fails leaves the last known state in place and is logged once,
/// not once a second.
/// </remarks>
internal sealed class PrivacyMonitor : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly DispatcherQueue _dispatcher;
    private readonly Timer _timer;

    private bool _started;
    private bool _disposed;
    private bool _failing;
    private int _polling;

    internal PrivacyMonitor(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = new Timer(_ => Poll(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised on the UI thread when either answer changed.</summary>
    internal event EventHandler? Changed;

    internal bool MicrophoneInUse { get; private set; }

    internal bool CameraInUse { get; private set; }

    /// <summary>Starts polling; the first read lands as soon as the pool picks it up.</summary>
    internal void Start()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;
        _timer.Change(TimeSpan.Zero, Interval);
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }

    private void Poll()
    {
        if (_disposed)
        {
            return;
        }

        // A read that is somehow slower than the interval skips the tick rather than queueing up.
        if (Interlocked.Exchange(ref _polling, 1) == 1)
        {
            return;
        }

        try
        {
            bool microphone;
            bool camera;

            try
            {
                microphone = PrivacyUsageReader.MicrophoneInUse();
                camera = PrivacyUsageReader.CameraInUse();
            }
            catch (Exception ex)
            {
                if (!_failing)
                {
                    _failing = true;
                    AppLogger.Log("The privacy stamps could not be read; the lamps keep their last state", ex);
                }

                return;
            }

            if (_failing)
            {
                _failing = false;
                AppLogger.Log("The privacy stamps are readable again.");
            }

            if (microphone == MicrophoneInUse && camera == CameraInUse)
            {
                return;
            }

            MicrophoneInUse = microphone;
            CameraInUse = camera;

            // One line per flip, not per poll: enough to explain a lamp in a support log.
            AppLogger.Log($"Privacy lamps: microphone {(microphone ? "in use" : "free")}, camera {(camera ? "in use" : "free")}.");

            UiThread.Post(_dispatcher, () => Changed?.Invoke(this, EventArgs.Empty), "privacy lamps");
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }
}
