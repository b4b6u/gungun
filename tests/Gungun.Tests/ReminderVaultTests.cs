using System.Text;
using System.Text.Json;
using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Reminder storage is the one place a calendar subject is written to disk, so these tests assert
/// both directions: that what is written is not readable, and that anything unreadable degrades to
/// "no reminders" instead of throwing at startup.
/// </summary>
public sealed class ReminderVaultTests : IDisposable
{
    private const string SampleJson =
        "[{\"Id\":\"5c1c9c34-1f36-4b9e-9d3c-0e5f2b1a7d10\",\"EventId\":\"evt-1\"," +
        "\"Title\":\"Dentist - Dr. Rao\",\"StartsAt\":\"2026-12-15T09:30:00+05:30\"," +
        "\"LeadMinutes\":10,\"FireAt\":\"2026-12-15T09:20:00+05:30\",\"Notified\":false}]";

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "gungun-reminder-vault-tests",
        Guid.NewGuid().ToString("N"));

    public ReminderVaultTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception)
        {
            // A leftover temp folder is not a test failure.
        }
    }

    [Fact]
    public void Save_then_load_returns_the_same_json()
    {
        ReminderVault.Save(_folder, Encoding.UTF8.GetBytes(SampleJson));

        var loaded = ReminderVault.Load(_folder);

        Assert.NotNull(loaded);
        Assert.Equal(SampleJson, Encoding.UTF8.GetString(loaded!));
    }

    [Fact]
    public void Stored_file_is_sealed_and_does_not_contain_the_event_subject()
    {
        ReminderVault.Save(_folder, Encoding.UTF8.GetBytes(SampleJson));

        var raw = File.ReadAllBytes(ReminderVault.PathFor(_folder));
        var asText = Encoding.UTF8.GetString(raw);

        Assert.False(raw.AsSpan().IndexOf("Dentist"u8) >= 0, "the plaintext subject is on disk");
        Assert.False(raw.AsSpan().IndexOf("evt-1"u8) >= 0, "the event id is on disk");
        Assert.DoesNotContain("Title", asText);
    }

    [Fact]
    public void Load_returns_null_for_a_corrupt_blob_instead_of_throwing()
    {
        File.WriteAllBytes(ReminderVault.PathFor(_folder), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        Assert.Null(ReminderVault.Load(_folder));
    }

    [Fact]
    public void Load_returns_null_when_nothing_is_stored()
    {
        Assert.Null(ReminderVault.Load(_folder));
    }

    [Fact]
    public void Plaintext_legacy_file_is_migrated_and_removed()
    {
        File.WriteAllText(ReminderVault.LegacyPathFor(_folder), SampleJson);

        var loaded = ReminderVault.Load(_folder);

        Assert.NotNull(loaded);
        Assert.Equal(SampleJson, Encoding.UTF8.GetString(loaded!));
        Assert.True(File.Exists(ReminderVault.PathFor(_folder)), "the sealed file was not written");
        Assert.False(File.Exists(ReminderVault.LegacyPathFor(_folder)), "the plaintext file was left behind");
        Assert.DoesNotContain(
            "Dentist",
            File.ReadAllText(Path.Combine(_folder, "reminders.bin"), Encoding.UTF8));
    }

    [Fact]
    public void Invalid_legacy_json_is_left_alone_and_does_not_throw()
    {
        File.WriteAllText(ReminderVault.LegacyPathFor(_folder), "{ this is not the file we wrote");

        Assert.Null(ReminderVault.Load(_folder));
        Assert.True(File.Exists(ReminderVault.LegacyPathFor(_folder)), "the unreadable original was deleted");
        Assert.False(File.Exists(ReminderVault.PathFor(_folder)), "a sealed copy was written from invalid JSON");
    }

    [Fact]
    public void Sealed_blob_is_valid_json_once_unsealed()
    {
        var reminders = new[] { new { Title = "Standup", FireAt = "2026-12-15T09:00:00Z" } };
        ReminderVault.Save(_folder, JsonSerializer.SerializeToUtf8Bytes(reminders));

        var loaded = ReminderVault.Load(_folder);

        Assert.NotNull(loaded);
        using var document = JsonDocument.Parse(loaded!);
        Assert.Equal("Standup", document.RootElement[0].GetProperty("Title").GetString());
    }
}
