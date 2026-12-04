using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The rule that decides whether a run may touch the real data folder. A false positive here is a
/// screenshot of somebody's real tasks; a false negative is a demo that quietly reads them anyway,
/// so the switch is deliberately narrow.
/// </summary>
public class DemoModeTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData("yes")]
    [InlineData(" true ")]
    public void The_environment_variable_asks_for_demo_mode(string value) =>
        Assert.True(DemoToggle.IsOn(value, Array.Empty<string>()));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("false")]
    [InlineData("no")]
    [InlineData("demo")]
    public void Anything_else_leaves_the_real_data_alone(string value) =>
        Assert.False(DemoToggle.IsOn(value, Array.Empty<string>()));

    [Fact]
    public void The_switch_on_the_command_line_also_works() =>
        Assert.True(DemoToggle.IsOn(null, new[] { "Gungun.exe", "--demo" }));

    [Fact]
    public void The_switch_is_read_whatever_its_case() =>
        Assert.True(DemoToggle.IsOn(null, new[] { "Gungun.exe", "  --DEMO " }));

    [Fact]
    public void Nothing_asked_for_means_the_real_workspace() =>
        Assert.False(DemoToggle.IsOn(null, new[] { "Gungun.exe" }));

    [Fact]
    public void A_missing_command_line_is_not_an_error() =>
        Assert.False(DemoToggle.IsOn(null, null));
}
