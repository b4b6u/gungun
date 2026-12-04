using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;
using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The guard is the runtime proof of the offline promise: calendar hosts pass, everything else is
/// logged. These tests exercise the same subscription path HttpClient uses, without opening a socket.
/// </summary>
public sealed class NetworkGuardTests
{
    /// <summary>
    /// One collector for the class: the guard subscribes once per process and keeps the sink it was
    /// started with, so a second Start with a fresh list would be ignored. A concurrent queue because
    /// the socket tests run in parallel and their loopback requests warn through the same guard.
    /// </summary>
    private static readonly ConcurrentQueue<string> Warnings = new();

    static NetworkGuardTests() => NetworkGuard.Start(Warnings.Enqueue);

    [Theory]
    [InlineData("https://accounts.google.com/o/oauth2/v2/auth")]
    [InlineData("https://oauth2.googleapis.com/token")]
    [InlineData("https://www.googleapis.com/calendar/v3/calendars/primary/events")]
    [InlineData("https://login.microsoftonline.com/common/oauth2/v2.0/token")]
    [InlineData("https://graph.microsoft.com/v1.0/me/calendarView")]
    [InlineData("https://getgungun.pages.dev/support.json")]
    [InlineData("https://api.github.com/repos/b4b6u/gungun/releases/latest")]
    [InlineData("https://github.com/b4b6u/gungun/releases/tag/v1.2.0")]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset/x")]
    public void KnownHosts_AreAllowed(string url)
    {
        Assert.True(NetworkGuard.IsAllowed(new Uri(url)));
    }

    [Theory]
    [InlineData("https://example.com/collect")]
    [InlineData("https://gungun.app/download")]
    [InlineData("https://google.com/calendar")]
    [InlineData("https://www.googleapis.com.evil.test/steal")]
    [InlineData("https://graph.microsoft.com.evil.test/steal")]
    [InlineData("http://www.googleapis.com/calendar")] // calendar traffic must be https
    public void AnythingElse_IsNotAllowed(string url)
    {
        Assert.False(NetworkGuard.IsAllowed(new Uri(url)));
    }

    [Fact]
    public void ASecondListenerDoesNotSilenceTheFirst()
    {
        // The listener the guard subscribes to, then a second one of the same name arriving later -
        // which is what happens when HttpClient's own listener is created after Start, and what made
        // the test below fail whenever the socket tests ran beside it. Each listener carries only its
        // own writes, so replacing the subscription lost whatever was written on the other.
        using var first = new DiagnosticListener("HttpHandlerDiagnosticListener");
        using var second = new DiagnosticListener("HttpHandlerDiagnosticListener");

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://first-listener.example.test/v1/events");
        first.Write("System.Net.Http.HttpRequestOut.Start", new { Request = request });

        var warning = Assert.Single(WarningsFor("first-listener.example.test"));
        Assert.Contains("first-listener.example.test", warning);
    }

    [Fact]
    public void HttpClientDiagnostics_WarnForUnknownHosts_AndStayQuietForCalendarHosts()
    {
        using var listener = new DiagnosticListener("HttpHandlerDiagnosticListener");

        using var allowed = new HttpRequestMessage(
            HttpMethod.Get,
            "https://www.googleapis.com/calendar/v3/calendars/primary/events?key=not-logged");
        listener.Write("System.Net.Http.HttpRequestOut.Start", new { Request = allowed });
        Assert.Empty(WarningsFor("googleapis"));

        using var unexpected = new HttpRequestMessage(
            HttpMethod.Post,
            "https://telemetry.example.test/v1/events?token=secret");
        listener.Write("System.Net.Http.HttpRequestOut.Start", new { Request = unexpected });

        var warning = Assert.Single(WarningsFor("telemetry.example.test"));
        Assert.Contains("telemetry.example.test", warning);
        Assert.DoesNotContain("secret", warning);
        Assert.DoesNotContain("?", warning);
    }

    /// <summary>
    /// The class shares one collector, so a test reads only the lines about the host it wrote on.
    /// </summary>
    private static string[] WarningsFor(string host) =>
        Warnings.Where(line => line.Contains(host, StringComparison.Ordinal)).ToArray();
}
