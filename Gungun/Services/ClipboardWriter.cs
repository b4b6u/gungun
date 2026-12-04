using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace Gungun.Services;

/// <summary>
/// Writes to the system clipboard the way a user would expect a button to: once, and if Windows is
/// momentarily holding the clipboard open for another process, a few more times after that. The
/// clipboard is one shared resource, so CLIPBRD_E_CANT_OPEN is a normal answer rather than a
/// failure - and it must never escape as an unhandled exception on the UI thread.
/// </summary>
internal static class ClipboardWriter
{
    private const int Attempts = 4;
    private const int RetryDelayMs = 60;

    internal static Task<bool> SetTextAsync(string text) => SetAsync(package => package.SetText(text));

    internal static async Task<bool> SetAsync(Action<DataPackage> fill)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
                fill(package);
                Clipboard.SetContent(package);
                Clipboard.Flush();
                return true;
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                if (attempt >= Attempts)
                {
                    AppLogger.Log("The clipboard refused a copy", ex);
                    return false;
                }

                await Task.Delay(RetryDelayMs);
            }
        }
    }
}
