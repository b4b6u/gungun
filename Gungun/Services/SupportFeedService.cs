using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Gungun.Settings;

namespace Gungun.Services;

/// <summary>
/// The month's published figures: reads them from the site's static feed, keeps the last good copy
/// on disk, and never blocks a window from opening.
/// </summary>
/// <remarks>
/// The feed is one small file the website publishes; the app only reads it. Three rules keep a
/// support page from lying or from hanging: whatever is cached is shown at once, the fetch has a
/// short budget, and any failure leaves the previous figures in place. A demo run never fetches,
/// so a screenshot says the same thing twice.
/// </remarks>
internal static class SupportFeedService
{
 /// <summary>The cached copy, beside the other state files, so it survives a restart offline.</summary>
 private const string CacheFileName = "support.json";

 /// <summary>Short enough that a page opened offline is not waiting on it.</summary>
 private static readonly TimeSpan Budget = TimeSpan.FromSeconds(4);

 private static readonly object Gate = new();

 private static readonly HttpClient Http = new() { Timeout = Budget };

 private static SupportSnapshot _current = SupportSnapshot.Empty;

 /// <summary>The last figures read, from disk or from the feed. Never null, never a guess.</summary>
 internal static SupportSnapshot Current
 {
  get
  {
   lock (Gate)
   {
    return _current;
   }
  }
 }

 internal static string CachePath => AppData.File(CacheFileName);

 /// <summary>
 /// The figures as of the last run. Cheap and synchronous: it runs while the settings window is
 /// being built, so it cannot be a request.
 /// </summary>
 internal static void LoadCache()
 {
  try
  {
   if (!File.Exists(CachePath))
   {
    return;
   }

   var snapshot = SupportCopy.ParseFeed(File.ReadAllText(CachePath));
   if (!string.IsNullOrEmpty(snapshot.Month))
   {
    Set(snapshot);
   }
  }
  catch (Exception ex)
  {
   AppLogger.Log("Could not read the cached support figures", ex);
  }
 }

 /// <summary>
 /// Asks the site for the current figures. Returns whatever is current on any failure, so a caller
 /// can always render the result without checking for null or catching anything.
 /// </summary>
 internal static async Task<SupportSnapshot> RefreshAsync(CancellationToken cancellationToken = default)
 {
  if (AppData.IsDemo)
  {
   return Current;
  }

  try
  {
   using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
   budget.CancelAfter(Budget);

   var json = await Http.GetStringAsync(SupportCopy.FeedUrl, budget.Token).ConfigureAwait(false);
   var snapshot = SupportCopy.ParseFeed(json);

   // A feed without a month is a page that failed to publish, not a month with nothing in it:
   // writing that over the cache would replace real figures with zeros.
   if (!string.IsNullOrEmpty(snapshot.Month))
   {
    Set(snapshot);
    Persist(snapshot);
   }

   return snapshot;
  }
  catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
  {
   AppLogger.Log("The support feed could not be read; keeping the last figures", ex);
   return Current;
  }
 }

 /// <summary>
 /// Replaces the cache only after a good read, so the file on disk is always the last set of
 /// figures the app could believe.
 /// </summary>
 private static void Persist(SupportSnapshot snapshot)
 {
  try
  {
   var payload = JsonSerializer.Serialize(new
   {
    month = snapshot.Month,
    goalPercent = snapshot.GoalPercent,
    source = "ko-fi",
    supporters = snapshot.Supporters,
   });

   AtomicFile.WriteAllText(CachePath, payload);
  }
  catch (Exception ex)
  {
   AppLogger.Log("Could not cache the support figures", ex);
  }
 }

 private static void Set(SupportSnapshot snapshot)
 {
  lock (Gate)
  {
   _current = snapshot;
  }
 }
}