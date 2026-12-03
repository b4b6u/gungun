using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Gungun.Services;
using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;

namespace Gungun;

/// <summary>What came of pressing "Report a bug".</summary>
internal enum BugReportOutcome
{
 /// <summary>A mail client took the draft.</summary>
 MailClientOpened,

 /// <summary>Nothing could open mail, so the address is on the clipboard instead.</summary>
 AddressCopied,

 /// <summary>Neither worked; only the log knows why.</summary>
 Failed,
}

/// <summary>
/// Opens the prefilled bug report, and stays quiet if the machine has no mail client at all.
/// </summary>
/// <remarks>
/// Two launch routes, in order: the WinRT launcher, then the shell, which honours a mailto: on
/// machines where the first one reports no handler. If both refuse - a fresh Windows install with
/// the Mail app removed is the usual case - the address is copied so the report can still be sent,
/// and nothing throws at the person who only wanted to report a bug.
/// </remarks>
internal static class BugReportLauncher
{
 internal static async Task<BugReportOutcome> SendAsync(Uri mailto, string address)
 {
  // The one gate both launch routes pass through: a mailto: draft and nothing else, however the
  // address was typed or assembled. Everything else is refused before Windows sees it.
  if (!ShellTarget.IsAllowed(mailto.AbsoluteUri))
  {
   AppLogger.Log($"Refused the bug report target {mailto.Scheme}: not an allowed shell target.");
   return BugReportOutcome.Failed;
  }

  try
  {
   if (await global::Windows.System.Launcher.LaunchUriAsync(mailto))
   {
    return BugReportOutcome.MailClientOpened;
   }
  }
  catch (Exception ex)
  {
   AppLogger.Log("The Windows launcher could not open the bug report mail", ex);
  }

  try
  {
   using var process = Process.Start(new ProcessStartInfo(mailto.AbsoluteUri) { UseShellExecute = true });
   return BugReportOutcome.MailClientOpened;
  }
  catch (Exception ex)
  {
   AppLogger.Log("No mail client would open the bug report mail", ex);
  }

  try
  {
   var package = new DataPackage();
   package.SetText(address);
   Clipboard.SetContent(package);

   AppLogger.Log($"The bug report address {address} was copied: this machine has no mail client");
   return BugReportOutcome.AddressCopied;
  }
  catch (Exception ex)
  {
   AppLogger.Log("Could not copy the bug report address", ex);
   return BugReportOutcome.Failed;
  }
 }

 /// <summary>
 /// What this machine calls its Windows, for the report's second line: the product name when the
 /// registry has one, the version and build always, and the bitness nobody should have to ask for.
 /// </summary>
 internal static string OsDescription()
 {
  var name = "Windows";

  try
  {
   using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
   if (key?.GetValue("ProductName") is string product && !string.IsNullOrWhiteSpace(product))
   {
    name = product.Trim();
   }
  }
  catch (Exception ex)
  {
   // A locked-down registry is not a reason to lose the rest of the report.
   AppLogger.Log("Could not read the Windows product name", ex);
  }

  return BugReport.OsText(
   name,
   Environment.OSVersion.Version,
   Environment.Is64BitOperatingSystem);
 }
}