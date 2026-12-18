using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Gungun.Services.Updates;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The updater's decisions, proven without a window and without a network: how two tags order,
/// which releases may be offered at all, how often a background look may run, and whether a
/// downloaded file is the one the release published.
/// </summary>
/// <remarks>
/// Each of these is a place where being wrong is expensive and quiet. A lexical version compare
/// offers 1.9.9 over 1.10.0; a release with no setup exe downloads nothing and says nothing; a
/// checksum that is not checked is a stranger's executable with a familiar name.
/// </remarks>
public sealed class UpdateServiceTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------ ordering

    [Fact]
    public void ANewerReleaseSortsAboveTheRunningBuild()
    {
        Assert.True(Parse("v1.2.0") > Parse("1.0.0"));
        Assert.True(Parse("1.10.0") > Parse("1.9.9"));
        Assert.True(Parse("2.0.0") > Parse("1.99.99"));
        Assert.False(Parse("1.0.0") > Parse("1.2.0"));
    }

    [Fact]
    public void TheSameBuildWrittenTwoWaysIsNotAnUpdate()
    {
        var assembly = UpdateVersion.From(new Version(1, 0, 0, 0));

        Assert.Equal(0, Parse("v1.0.0").CompareTo(assembly));
        Assert.Equal(0, Parse("1.0.0.0").CompareTo(Parse("v1.0.0")));
        Assert.False(Parse("v1.0.0") > assembly);
        Assert.False(Parse("v1.0.0") < assembly);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nightly")]
    [InlineData("v")]
    [InlineData("1.x")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.2.3-")]
    [InlineData("-1.0")]
    public void ATagThatIsNotAVersionIsRejected(string tag)
    {
        Assert.False(UpdateVersion.TryParse(tag, out _));
    }

    [Fact]
    public void ABetaSortsBelowItsRelease()
    {
        var beta = Parse("1.2.0-beta.1");

        Assert.True(beta.IsPrerelease);
        Assert.True(beta < Parse("1.2.0"));
    }

    // ------------------------------------------------------------------- releases

    [Fact]
    public void AReleaseCarriesItsNotesPageAndInstaller()
    {
        var info = UpdateInfo.Parse(Release("v1.4.0"), out var failure);

        Assert.Null(failure);
        Assert.NotNull(info);
        Assert.Equal("1.4.0", info!.Version);
        Assert.Equal("v1.4.0", info.TagName);
        Assert.Equal("Notes for v1.4.0", info.Notes);
        Assert.Equal("https://github.com/b4b6u/gungun/releases/tag/v1.4.0", info.HtmlUrl);
        Assert.Equal(UpdateInfo.InstallerName, info.Installer!.Name);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("prerelease")]
    public void OnlyPublishedReleasesAreOffered(string flag)
    {
        var json = Release("v1.4.0").Replace("\"draft\": false", "\"draft\": " + (flag == "draft" ? "true" : "false"))
            .Replace("\"prerelease\": false", "\"prerelease\": " + (flag == "prerelease" ? "true" : "false"));

        Assert.Null(UpdateInfo.Parse(json, out var failure));
        Assert.Contains("draft", failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ABetaTagIsNotOfferedEvenWhenGitHubDidNotFlagIt()
    {
        Assert.Null(UpdateInfo.Parse(Release("v1.4.0-beta.2"), out var failure));
        Assert.Contains("pre-release", failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AReleaseWithNoSetupExeIsNotAnUpdate()
    {
        var json = Release("v1.4.0").Replace("Gungun-Setup.exe", "Gungun-Portable.zip");

        Assert.Null(UpdateInfo.Parse(json, out var failure));
        Assert.Contains(UpdateInfo.InstallerName, failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AChecksumSidecarIsFoundByItsOwnNameOrInsideASumsFile()
    {
        var own = UpdateInfo.Parse(Release("v1.4.0", "Gungun-Setup.exe.sha256"), out _);
        var sums = UpdateInfo.Parse(Release("v1.4.0", "SHA256SUMS.txt"), out _);
        var none = UpdateInfo.Parse(Release("v1.4.0"), out _);

        Assert.Equal("Gungun-Setup.exe.sha256", own!.Checksum!.Name);
        Assert.Equal("SHA256SUMS.txt", sums!.Checksum!.Name);
        Assert.Null(none!.Checksum);
    }

    [Fact]
    public void AnEmptyOrUnreadablePayloadIsNoAnswer()
    {
        Assert.Null(UpdateInfo.Parse(null, out _));
        Assert.Null(UpdateInfo.Parse("not json", out var failure));
        Assert.False(string.IsNullOrEmpty(failure));
    }

    // ------------------------------------------------------------------- cooldown

    [Fact]
    public void ABackgroundCheckHoldsForSixHours()
    {
        var service = new UpdateService("1.0.0", now: () => Now);
        var settings = new WorkspaceSettings();

        Assert.False(service.IsWithinCooldown(null));
        Assert.True(service.ShouldCheck(settings));

        settings.LastUpdateCheckUtc = Now.AddHours(-5).AddMinutes(-59);
        Assert.False(service.ShouldCheck(settings));

        settings.LastUpdateCheckUtc = Now.AddHours(-6);
        Assert.False(service.IsWithinCooldown(settings.LastUpdateCheckUtc));
        Assert.True(service.ShouldCheck(settings));
    }

    [Fact]
    public void AManualCheckIgnoresTheCooldown()
    {
        var service = new UpdateService("1.0.0", now: () => Now);
        var settings = new WorkspaceSettings { LastUpdateCheckUtc = Now.AddMinutes(-1) };

        Assert.False(service.ShouldCheck(settings));
        Assert.True(service.ShouldCheck(settings, force: true));
    }

    [Fact]
    public void AStampFromTheFutureIsNotACooldown()
    {
        // A clock that moved backwards must not lock the updater out for the length of the jump.
        var service = new UpdateService("1.0.0", now: () => Now);

        Assert.False(service.IsWithinCooldown(Now.AddDays(3)));
    }

    [Fact]
    public void TheStampIsWrittenInUtc()
    {
        var service = new UpdateService("1.0.0", now: () => Now);
        var settings = new WorkspaceSettings();

        service.StampCheck(settings);

        Assert.Equal(Now, settings.LastUpdateCheckUtc);
        Assert.Equal(DateTimeKind.Utc, settings.LastUpdateCheckUtc!.Value.Kind);
    }

    // ------------------------------------------------------------------ checksums

    [Fact]
    public async Task AFileThatMatchesItsPublishedDigestVerifies()
    {
        var path = WriteTempFile("hello gungun");
        var digest = Digest(File.ReadAllBytes(path));

        Assert.True(await UpdateChecksum.MatchesAsync(path, digest));
        Assert.True(await UpdateChecksum.MatchesAsync(path, digest.ToUpperInvariant() + "  Gungun-Setup.exe"));
    }

    [Fact]
    public async Task AFileThatDoesNotMatchIsRejected()
    {
        var path = WriteTempFile("hello gungun");
        var other = Digest(Encoding.UTF8.GetBytes("something else"));

        Assert.False(await UpdateChecksum.MatchesAsync(path, other));
        Assert.False(await UpdateChecksum.MatchesAsync(path, null));
        Assert.False(await UpdateChecksum.MatchesAsync(path, "not a digest at all"));
        Assert.False(await UpdateChecksum.MatchesAsync(path + ".missing", Digest(new byte[] { 1 })));
    }

    [Fact]
    public void ASumsFileIsReadForTheLineThatNamesTheInstaller()
    {
        var first = Digest(Encoding.UTF8.GetBytes("one"));
        var second = Digest(Encoding.UTF8.GetBytes("two"));
        var sums = second + "  Gungun-Portable.zip\n" + first + " *Gungun-Setup.exe\n";

        Assert.Equal(first, UpdateChecksum.ParseFor(sums, UpdateInfo.InstallerName));
        Assert.Null(UpdateChecksum.ParseFor(sums, "Gungun-MSI.msi"));
        Assert.Equal(second, UpdateChecksum.Parse(sums));
    }

    // ------------------------------------------------------------------- download

    [Fact]
    public async Task AVerifiedDownloadBecomesTheInstallerThatWillBeLaunched()
    {
        var payload = Encoding.UTF8.GetBytes("installer bytes");
        var digest = Digest(payload);
        var info = UpdateInfo.Parse(Release("v1.9.0", "Gungun-Setup.exe.sha256"), out _)!;
        var service = Service(payload, Encoding.UTF8.GetBytes(digest + "  Gungun-Setup.exe\n"));

        var result = await service.DownloadAsync(info);

        Assert.True(result.Success);
        Assert.Equal(UpdateStaging.InstallerPath, result.Path);
        Assert.True(File.Exists(result.Path));
        Assert.Equal(payload, await File.ReadAllBytesAsync(result.Path!));
        Assert.False(File.Exists(UpdateStaging.PartialPath));
    }

    [Fact]
    public async Task AReleaseWithoutAChecksumSidecarIsRefused()
    {
        var payload = Encoding.UTF8.GetBytes("installer bytes");
        var info = UpdateInfo.Parse(Release("v1.9.0"), out _)!;
        var service = Service(payload, Array.Empty<byte>());

        var result = await service.DownloadAsync(info);

        Assert.False(result.Success);
        Assert.Contains("checksum", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(UpdateStaging.InstallerPath));
        Assert.False(File.Exists(UpdateStaging.PartialPath));
    }

    [Fact]
    public async Task ADownloadThatFailsItsChecksumIsDeleted()
    {
        var payload = Encoding.UTF8.GetBytes("installer bytes");
        var wrong = Digest(Encoding.UTF8.GetBytes("a different file"));
        var info = UpdateInfo.Parse(Release("v1.9.0", "Gungun-Setup.exe.sha256"), out _)!;
        var service = Service(payload, Encoding.UTF8.GetBytes(wrong + "  Gungun-Setup.exe\n"));

        var result = await service.DownloadAsync(info);

        Assert.False(result.Success);
        Assert.Contains("checksum", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(UpdateStaging.InstallerPath));
        Assert.False(File.Exists(UpdateStaging.PartialPath));
    }

    // -------------------------------------------------------------------- helpers

    private static UpdateVersion Parse(string tag)
    {
        Assert.True(UpdateVersion.TryParse(tag, out var version), tag + " should parse as a version");
        return version;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string WriteTempFile(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), "gungun-update-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllText(path, text);
        return path;
    }

    private static UpdateService Service(byte[] installer, byte[] sidecar) =>
        new("1.0.0", new HttpClient(new StubHandler(installer, sidecar)), () => Now);

    private static string Release(string tag, params string[] extraAssets)
    {
        var assets = new List<string>
        {
            Asset(UpdateInfo.InstallerName, 4096),
        };

        foreach (var name in extraAssets)
        {
            assets.Add(Asset(name, 80));
        }

        return """
        {
          "tag_name": "TAG",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/b4b6u/gungun/releases/tag/TAG",
          "body": "Notes for TAG",
          "assets": [ASSETS]
        }
        """.Replace("TAG", tag, StringComparison.Ordinal).Replace("ASSETS", string.Join(",", assets), StringComparison.Ordinal);
    }

    private static string Asset(string name, long size) =>
        "{\"name\":\"" + name + "\",\"browser_download_url\":\"https://example.invalid/" + name
        + "\",\"size\":" + size + "}";

    /// <summary>A release page that answers with the two files a download asks for, and nothing else.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly byte[] _installer;
        private readonly byte[] _sidecar;

        public StubHandler(byte[] installer, byte[] sidecar)
        {
            _installer = installer;
            _sidecar = sidecar;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.RequestUri!.AbsolutePath.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)
                || request.RequestUri.AbsolutePath.EndsWith("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)
                ? _sidecar
                : _installer;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body),
            });
        }
    }
}
