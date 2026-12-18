using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Regression tests for the Cloud Sync fixes: the note must survive a background sync
/// that lands while the user is typing.
/// </summary>
public sealed class SyncRegressionTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShouldOverwriteNoteOnInitialize_FollowsDirtyFlag(bool noteDirty, bool expected)
    {
        Assert.Equal(expected, BackupAutomation.ShouldOverwriteNoteOnInitialize(noteDirty));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ShouldBumpPreferencesUpdatedAt_FollowsPreferenceChange(bool preferencesChanged, bool expected)
    {
        Assert.Equal(expected, BackupAutomation.ShouldBumpPreferencesUpdatedAt(preferencesChanged));
    }
}
