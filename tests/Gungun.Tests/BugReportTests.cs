using System;
using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The bug report mail. The address is the one thing a report cannot get wrong, and the body is the
/// part a maintainer reads before asking anything, so both are checked without opening a mail client.
/// </summary>
public sealed class BugReportTests
{
 private static readonly Version Shipping = new(1, 0, 0, 0);

 [Fact]
 public void TheAddressIsTheProjectsPlusAddress()
 {
  // A '+' is part of the address taken before the question mark, not a space and not an escape.
  Assert.Equal("yogjain2+gungun@gmail.com", BugReport.Address);
  Assert.StartsWith("mailto:yogjain2+gungun@gmail.com?", BugReport.Mailto("1.0.0", "Windows 11").AbsoluteUri, StringComparison.Ordinal);
 }

 [Fact]
 public void TheSubjectCarriesTheBuildNumber()
 {
  Assert.Equal("Gungun Bug Report (v1.0.0)", BugReport.SubjectFor("1.0.0"));

  var subject = Query(BugReport.Mailto("1.0.0", "Windows 11"), "subject");
  Assert.Equal("Gungun Bug Report (v1.0.0)", subject);
 }

 [Fact]
 public void TheBodyAsksThreeQuestionsAndAnswersTheFirstTwoItself()
 {
  var body = Query(BugReport.Mailto("1.0.0", "Windows 11, version 10.0 (build 26100), 64-bit"), "body");

  Assert.Equal("App version: 1.0.0", body.Split(Environment.NewLine)[0]);
  Assert.Contains("OS: Windows 11, version 10.0 (build 26100), 64-bit", body, StringComparison.Ordinal);
  Assert.Contains("What happened:", body, StringComparison.Ordinal);
  Assert.Contains("Steps to reproduce:", body, StringComparison.Ordinal);
  Assert.Contains("1.", body, StringComparison.Ordinal);
  Assert.Contains("2.", body, StringComparison.Ordinal);
  Assert.Contains("Expected behavior:", body, StringComparison.Ordinal);

  // The headings come before the answers, in the order a report is written in.
  Assert.True(body.IndexOf("What happened:", StringComparison.Ordinal) < body.IndexOf("Steps to reproduce:", StringComparison.Ordinal));
  Assert.True(body.IndexOf("Steps to reproduce:", StringComparison.Ordinal) < body.IndexOf("Expected behavior:", StringComparison.Ordinal));
 }

 [Fact]
 public void TheVersionIsTheThreePartoneTheAboutBoxShows()
 {
  Assert.Equal("1.0.0", BugReport.VersionText(Shipping));
  Assert.Equal("1.0.0", BugReport.VersionText(new Version(1, 0, 0, 42)));

  // An unversioned build says what it knows rather than printing 0.0.0.
  Assert.Equal("1.0", BugReport.VersionText(new Version(1, 0)));
  Assert.Equal("unknown", BugReport.VersionText(null));
 }

 [Fact]
 public void TheOperatingSystemLineIsReadableWithoutTheUserDoingAnything()
 {
  var line = BugReport.OsText("Windows 11 Pro", new Version(10, 0, 22631, 0), is64Bit: true);

  Assert.Equal("Windows 11 Pro, version 10.0 (build 22631), 64-bit", line);

  // A machine that will not say what it is called still gets the rest of the line.
  Assert.Equal("Windows, version 10.0, 32-bit", BugReport.OsText("  ", new Version(10, 0), is64Bit: false));
 }

 [Fact]
 public void TheLinkSurvivesSpacesCommasAndNewlines()
 {
  var uri = BugReport.Mailto("1.0.0", "Windows 11, version 10.0 (build 26100), 64-bit");

  // Only the address and the one '?' stay literal; a raw newline in a mailto is how a link
  // gets truncated by whatever client receives it.
  Assert.DoesNotContain(" ", uri.AbsoluteUri, StringComparison.Ordinal);
  Assert.DoesNotContain(Environment.NewLine, uri.AbsoluteUri, StringComparison.Ordinal);
  Assert.Equal(1, uri.AbsoluteUri.Split('?').Length - 1);
 }

 /// <summary>The decoded value of one query parameter, the way a mail client reads it.</summary>
 private static string Query(Uri mailto, string name)
 {
  var query = mailto.AbsoluteUri[(mailto.AbsoluteUri.IndexOf('?') + 1)..];

  foreach (var pair in query.Split('&'))
  {
   var split = pair.Split('=', 2);
   if (split.Length == 2 && split[0] == name)
   {
    return Uri.UnescapeDataString(split[1]);
   }
  }

  throw new InvalidOperationException("No " + name + " in the link");
 }
}