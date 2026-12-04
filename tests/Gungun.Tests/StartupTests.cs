using Gungun.Services.Startup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The parts of "start with Windows" that can be decided without Windows: how the command line is
/// spelled, and how the record that says "switched off in Task Manager" is read.
/// </summary>
/// <remarks>
/// The registry itself is not touched here. What is worth pinning down is the two places this
/// feature can silently be wrong - a command Windows splits at the first space, and a toggle that
/// reports on while Windows has the entry switched off.
/// </remarks>
public sealed class StartupTests
{
    [Fact]
    public void A_path_with_a_space_survives_being_handed_to_windows()
    {
        // The installer puts Gungun under Program Files, so the unquoted command would be taken
        // as "C:\Program" with an argument of "Files\Gungun\Gungun.exe" and never launch.
        Assert.Equal(
            "\"C:\\Program Files\\Gungun\\Gungun.exe\"",
            StartupCommand.Quote("C:\\Program Files\\Gungun\\Gungun.exe"));
    }

    [Fact]
    public void A_path_without_a_space_is_quoted_too()
    {
        // Quoting is unconditional: one spelling of the command is one thing to reason about, and
        // Windows has never objected to a quoted path that did not need it.
        Assert.Equal("\"C:\\Gungun\\Gungun.exe\"", StartupCommand.Quote("C:\\Gungun\\Gungun.exe"));
    }

    [Fact]
    public void A_command_that_arrived_quoted_is_not_quoted_twice()
    {
        Assert.Equal(
            "\"C:\\Gungun\\Gungun.exe\"",
            StartupCommand.Quote("\"C:\\Gungun\\Gungun.exe\""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_executable_means_no_command(string? path)
    {
        // Writing a bare pair of quotes would register an entry that fails at every sign-in.
        Assert.Equal(string.Empty, StartupCommand.Quote(path));
    }

    [Fact]
    public void A_quote_inside_the_path_is_left_alone_rather_than_escaped_into_a_different_path()
    {
        // Windows cannot represent this in a Run value at all, and no real path contains one, so
        // the path is passed through untouched instead of being turned into something that would
        // silently launch elsewhere.
        Assert.Equal("C:\\odd\"name\\Gungun.exe", StartupCommand.Quote("C:\\odd\"name\\Gungun.exe"));
    }

    [Fact]
    public void The_entry_is_filed_under_the_brand()
    {
        // This is the name Task Manager's Startup tab and Settings show, so it stays untranslated.
        Assert.Equal("Gungun", StartupCommand.ValueName);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(new byte[0], false)]
    [InlineData(new byte[] { 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, false)]
    [InlineData(new byte[] { 0x06, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, false)]
    [InlineData(new byte[] { 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, true)]
    [InlineData(new byte[] { 0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, true)]
    public void A_switch_off_in_task_manager_reads_as_blocked(byte[]? approval, bool blocked)
    {
        // Windows keeps the command and adds a record rather than deleting anything, so an entry
        // that is "on" in the Run key can still be one Windows has been told not to run. The first
        // byte is even while the entry may run and odd once it has been switched off.
        Assert.Equal(blocked, StartupCommand.IsBlocked(approval));
    }
}
