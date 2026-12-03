using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The shell allowlist is the guard on the only place the app executes something with the user's
/// rights, so the interesting cases are the ones that must be refused: a scheme that turns a link
/// into a command, and a bare program name.
/// </summary>
public sealed class ShellTargetTests
{
    [Theory]
    [InlineData("https://github.com/b4b6u/Gungun/releases")]
    [InlineData("https://accounts.google.com/o/oauth2/v2/auth?client_id=x")]
    [InlineData("HTTPS://EXAMPLE.COM")]
    [InlineData("mailto:yogjain2+gungun@gmail.com?subject=Bug")]
    [InlineData("ms-settings:privacy-microphone")]
    [InlineData("explorer.exe")]
    [InlineData("EXPLORER.EXE")]
    public void Allowed(string target) => Assert.True(ShellTarget.IsAllowed(target));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://github.com/b4b6u/Gungun")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("shell:startup")]
    [InlineData("ms-settings-evil:x")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData(@"\\server\share\payload.exe")]
    [InlineData("powershell.exe")]
    [InlineData("cmd.exe /c whoami")]
    [InlineData("calc")]
    [InlineData(@"..\..\Windows\notepad.exe")]
    public void Refused(string? target) => Assert.False(ShellTarget.IsAllowed(target));
}
