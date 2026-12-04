using System;
using Gungun.Localization;

namespace Gungun.Services;

/// <summary>
/// The "Report a bug" mail: where it goes, what it says before anyone types, and the one line of
/// machine detail a maintainer cannot ask for afterwards.
/// </summary>
/// <remarks>
/// WinUI-free on purpose, so the template and the link can be tested without a window. The body is
/// plain text with no markdown and no em dashes: it is going to be read in a mail client whose
/// font nobody here controls.
/// </remarks>
public static class BugReport
{
 /// <summary>
 /// Where a report goes. The plus address keeps bug reports apart from ordinary mail in the same
 /// inbox; a '+' in the address part needs no encoding, but nothing downstream may strip it.
 /// </summary>
 public const string Address = "yogjain2+gungun@gmail.com";

 /// <summary>The visible subject, before the version is added.</summary>
 public const string SubjectLine = "Gungun Bug Report";

 /// <summary>
 /// The three questions a report has to answer, in the order someone can answer them. The steps
 /// carry their own numbers so a person only types after them.
 /// </summary>
 public static readonly string Body =
 "App version: {version}" + NewLine +
 "OS: {os}" + NewLine +
 NewLine +
 "What happened:" + NewLine +
 NewLine +
 "Steps to reproduce:" + NewLine +
 "1." + NewLine +
 "2." + NewLine +
 NewLine +
 "Expected behavior:" + NewLine;

 private static string NewLine => Environment.NewLine;

 /// <summary>The build a report is about, taken from the assembly that ships it.</summary>
 public static string VersionText(Version? version) => version switch
 {
 null => "unknown",
 // A build number of 0 or -1 is an unversioned local build: say the part that exists.
 { Build: >= 0 } => $"{version.Major}.{version.Minor}.{version.Build}",
 _ => $"{version.Major}.{version.Minor}",
 };

 /// <summary>
 /// What Windows calls itself: display name, version, build and the bitness someone would have
 /// to ask about next if it were missing.
 /// </summary>
 public static string OsText(string displayName, Version version, bool is64Bit)
 {
 var name = string.IsNullOrWhiteSpace(displayName) ? "Windows" : displayName.Trim();
 var build = version.Build > 0 ? $" (build {version.Build})" : string.Empty;
 var bits = is64Bit ? "64-bit" : "32-bit";

 return $"{name}, version {version.Major}.{version.Minor}{build}, {bits}";
 }

 /// <summary>The subject as the mail client shows it.</summary>
 public static string SubjectFor(string version) =>
 $"{SubjectLine} (v{version})";

 /// <summary>The body with the machine's own two lines filled in.</summary>
 public static string BodyFor(string version, string os) =>
 Body.Replace("{version}", version, StringComparison.Ordinal)
 .Replace("{os}", os, StringComparison.Ordinal);

 /// <summary>
 /// The mailto: the address is written as it is published - a '+' in it is an address, not a
 /// space - and everything after the question mark is escaped, newlines included.
 /// </summary>
 public static Uri Mailto(string version, string os) =>
 new("mailto:" + Address +
 "?subject=" + Uri.EscapeDataString(SubjectFor(version)) +
  "&body=" + Uri.EscapeDataString(BodyFor(version, os)));
}