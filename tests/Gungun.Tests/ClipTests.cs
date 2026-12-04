using Gungun.Pro.Clips;
using Xunit;

namespace Gungun.Tests;

public sealed class ClipClassifierTests
{
    [Theory]
    [InlineData("hello world", ClipKind.Text)]
    [InlineData("Lisbon trip\n- Check in online", ClipKind.Text)]
    [InlineData("https://www.notchowl.com/board", ClipKind.Link)]
    [InlineData("http://example.com", ClipKind.Link)]
    [InlineData("look at https://example.com", ClipKind.Text)]
    [InlineData("not a url", ClipKind.Text)]
    public void ClassificationFollowsWhatWasCopied(string text, ClipKind expected)
    {
        Assert.Equal(expected, ClipClassifier.Classify(text, hasImage: false));
    }

    [Fact]
    public void AnImageOutranksItsText()
    {
        Assert.Equal(ClipKind.Image, ClipClassifier.Classify("https://example.com", hasImage: true));
    }

    [Theory]
    [InlineData("https://www.notchowl.com/board", "notchowl.com")]
    [InlineData("https://example.com:8443/a/b?c=1", "example.com")]
    [InlineData("  http://sub.example.org  ", "sub.example.org")]
    public void DomainsLoseTheWwwAndAnyPath(string text, string expected)
    {
        Assert.Equal(expected, ClipClassifier.DomainOf(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://example.com/file")]
    [InlineData("two words")]
    [InlineData(null)]
    public void NonLinksHaveNoDomain(string? text)
    {
        Assert.Null(ClipClassifier.DomainOf(text));
    }

    [Fact]
    public void PreviewsCollapseNewlines()
    {
        Assert.Equal("first second third", ClipClassifier.PreviewOf("first\n\nsecond\tthird"));
    }

    [Fact]
    public void PreviewsTruncateWithAnEllipsis()
    {
        var preview = ClipClassifier.PreviewOf(new string('a', 500), maxLength: 20);

        Assert.Equal(21, preview.Length);
        Assert.EndsWith("…", preview);
    }
}

/// <summary>
/// The cache on a real directory, because the interesting behaviour is what happens to the files when
/// the fifty-first clip arrives.
/// </summary>
public sealed class ClipStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"gungun-clips-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp folder is not worth failing the suite over.
        }
    }

    private ClipStore NewStore(int capacity = 50) => new(_root, capacity);

    [Fact]
    public void TextSurvivesARestart()
    {
        var store = NewStore();
        store.Load();
        store.AddText("Lisbon trip", new DateTime(2026, 11, 15, 20, 12, 0));

        var reopened = NewStore();
        reopened.Load();

        var item = Assert.Single(reopened.Items);
        Assert.Equal("Lisbon trip", item.Text);
        Assert.Equal(ClipKind.Text, item.Kind);
        Assert.Equal("Copied · 8:12 PM", item.Caption);
    }

    [Fact]
    public void NewestIsFirst()
    {
        var store = NewStore();
        store.Load();
        store.AddText("first", DateTime.Now.AddMinutes(-5));
        store.AddText("second", DateTime.Now);

        Assert.Equal("second", store.Items[0].Text);
        Assert.Equal("first", store.Items[1].Text);
    }

    [Fact]
    public void CopyingTheSameTextRefloatsItInsteadOfDuplicating()
    {
        var store = NewStore();
        store.Load();
        store.AddText("same", DateTime.Now.AddMinutes(-5));
        store.AddText("other", DateTime.Now);
        store.AddText("same", DateTime.Now.AddMinutes(1));

        Assert.Equal(2, store.Items.Count);
        Assert.Equal("same", store.Items[0].Text);
    }

    [Fact]
    public void LinksKeepTheirDomain()
    {
        var store = NewStore();
        store.Load();
        var clip = store.AddText("https://www.notchowl.com/board", DateTime.Now);

        Assert.Equal(ClipKind.Link, clip.Kind);
        Assert.Equal("notchowl.com", clip.Domain);
    }

    [Fact]
    public void TheFiftyFirstClipEvictsTheOldestAndItsFiles()
    {
        var store = NewStore(capacity: 3);
        store.Load();

        var created = new List<ClipItem>();
        for (var index = 0; index < 5; index++)
        {
            var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
            File.WriteAllBytes(source, new byte[] { 1, 2, 3, 4 });
            created.Add(store.AddImage(source, null, DateTime.Now.AddSeconds(index)));
        }

        Assert.Equal(3, store.Items.Count);
        Assert.Equal(created[4].Id, store.Items[0].Id);

        // The two oldest images are gone from disk, not just from the list.
        Assert.False(File.Exists(store.PathOf(created[0])));
        Assert.False(File.Exists(store.PathOf(created[1])));
        Assert.True(File.Exists(store.PathOf(created[4])));
    }

    [Fact]
    public void ImagesMoveIntoTheStoreWithAThumbnail()
    {
        var store = NewStore();
        store.Load();

        var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
        var thumb = Path.Combine(Path.GetTempPath(), $"gungun-thumb-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(source, new byte[] { 9, 9, 9, 9 });
        File.WriteAllBytes(thumb, new byte[] { 7, 7 });

        var clip = store.AddImage(source, thumb, DateTime.Now);

        Assert.Equal(ClipKind.Image, clip.Kind);
        Assert.True(File.Exists(store.PathOf(clip)));
        Assert.True(File.Exists(store.ThumbnailOf(clip)));
        Assert.False(File.Exists(source));
        Assert.DoesNotContain("Copied", clip.Caption);
    }

    [Fact]
    public void AClipWhoseImageVanishedIsDroppedOnLoad()
    {
        var store = NewStore();
        store.Load();

        var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(source, new byte[] { 1 });
        var clip = store.AddImage(source, null, DateTime.Now);

        File.Delete(store.PathOf(clip));

        var reopened = NewStore();
        reopened.Load();

        Assert.Empty(reopened.Items);
    }

    [Theory]
    [InlineData("{\"Items\": [")]
    [InlineData("not json at all")]
    [InlineData("{\"Items\":[{\"Kind\":\"Hologram\",\"Id\":\"6f9619ff-8b86-d011-b42d-00c04fc964ff\"}]}")]
    public void AnIndexTheBuildCannotReadStartsTheHistoryOver(string index)
    {
        // Truncated index, junk, and an enum value from a newer build: all three used to be able to
        // throw out of Load and take the board with them.
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "clips.json"), index);

        var store = NewStore();
        store.Load();

        Assert.Empty(store.Items);

        // The board still works afterwards: the next capture rewrites a readable index.
        store.AddText("after the damage", new DateTime(2026, 11, 21, 9, 0, 0));

        var reopened = NewStore();
        reopened.Load();

        Assert.Equal("after the damage", Assert.Single(reopened.Items).Text);
    }

    [Fact]
    public void AnIndexThatCannotBeReadThisTimeKeepsItsImagesAndItsFile()
    {
        // A share lock or a busy disk says nothing about what the index holds. The images it names
        // are still the user's, so the load must neither sweep them nor overwrite the index with the
        // one or two clips this session happens to know about.
        var store = NewStore();
        store.Load();

        var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(source, new byte[] { 5, 5, 5 });
        var clip = store.AddImage(source, null, DateTime.Now);

        var index = Path.Combine(_root, "clips.json");
        var before = File.ReadAllText(index);

        using (new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var locked = NewStore();
            locked.Load();

            Assert.Empty(locked.Items);

            // Capturing while the index is unreadable is kept for the session and not written over it.
            locked.AddText("while the index was locked", DateTime.Now);
        }

        Assert.Equal(before, File.ReadAllText(index));
        Assert.True(File.Exists(store.PathOf(clip)));

        // The lock is gone, so the line comes back whole.
        var reopened = NewStore();
        reopened.Load();

        var restored = Assert.Single(reopened.Items);
        Assert.Equal(clip.Id, restored.Id);
    }

    [Fact]
    public void ACorruptIndexTakesItsOrphanedImagesWithIt()
    {
        // The index is gone, so nothing on the board names these files; before the sweep they would
        // have stayed in the folder for the life of the install.
        Directory.CreateDirectory(_root);
        const string Id = "0123456789abcdef0123456789abcdef";
        var clip = Path.Combine(_root, $"clip-20261121-090000-{Id}.png");
        var thumb = Path.Combine(_root, $"thumb-20261121-090000-{Id}.png");
        var mine = Path.Combine(_root, "holiday-photo.png");
        var lookalike = Path.Combine(_root, "clip-notes.png");
        File.WriteAllText(Path.Combine(_root, "clips.json"), "not json at all");
        foreach (var path in new[] { clip, thumb, mine, lookalike })
        {
            File.WriteAllBytes(path, new byte[] { 1 });
        }

        var store = NewStore();
        store.Load();

        Assert.Empty(store.Items);
        Assert.False(File.Exists(clip));
        Assert.False(File.Exists(thumb));

        // Only the store's own names are its to delete: not a stray screenshot, and not a user file
        // that merely starts with the same prefix.
        Assert.True(File.Exists(mine));
        Assert.True(File.Exists(lookalike));
    }

    [Fact]
    public void AReadableIndexKeepsItsImagesAndSweepsTheRest()
    {
        var store = NewStore();
        store.Load();

        var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
        var thumb = Path.Combine(Path.GetTempPath(), $"gungun-thumb-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(source, new byte[] { 5 });
        File.WriteAllBytes(thumb, new byte[] { 6 });
        var kept = store.AddImage(source, thumb, DateTime.Now);

        var stale = Path.Combine(_root, "clip-20261120-120000-fedcba9876543210fedcba9876543210.png");
        File.WriteAllBytes(stale, new byte[] { 7 });

        var reopened = NewStore();
        reopened.Load();

        Assert.Single(reopened.Items);
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(reopened.PathOf(kept)));
        Assert.True(File.Exists(reopened.ThumbnailOf(kept)));
    }

    [Fact]
    public void ClearEmptiesTheLineAndTheFolder()
    {
        var store = NewStore();
        store.Load();

        var source = Path.Combine(Path.GetTempPath(), $"gungun-test-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(source, new byte[] { 1, 2 });
        var clip = store.AddImage(source, null, DateTime.Now);
        var path = store.PathOf(clip);

        store.Clear();

        Assert.Empty(store.Items);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void TheStoreAnnouncesEveryChange()
    {
        var store = NewStore();
        store.Load();

        var changes = 0;
        store.Changed += (_, _) => changes++;

        store.AddText("one", DateTime.Now);
        store.AddText("one", DateTime.Now);
        store.Clear();

        Assert.Equal(3, changes);
    }
}

/// <summary>
/// The rule that decides whether a shot's recognition result becomes a "Copy Text" action. An OCR
/// engine always returns something; the job here is to know when that something is noise.
/// </summary>
public sealed class OcrTextTests
{
    [Fact]
    public void LinesKeepTheirShape()
    {
        var text = OcrText.Compose(new[] { "  Total 42.50 GBP ", "", "Paid by card" });

        Assert.Equal("Total 42.50 GBP" + Environment.NewLine + "Paid by card", text);
    }

    [Fact]
    public void BlankLinesAreDropped()
    {
        Assert.Equal(string.Empty, OcrText.Compose(new[] { "   ", "\t", "" }));
    }

    [Fact]
    public void ATinyFragmentIsNotWorthKeeping()
    {
        Assert.False(OcrText.IsWorthKeeping(null));
        Assert.False(OcrText.IsWorthKeeping("  "));
        Assert.False(OcrText.IsWorthKeeping("ab"));
        Assert.True(OcrText.IsWorthKeeping("abc"));
        Assert.True(OcrText.IsWorthKeeping("  abc  "));
    }

    [Fact]
    public void TheSummaryIsTheFirstLine()
    {
        Assert.Equal("Total 42.50 GBP", OcrText.Summary("Total 42.50 GBP\nPaid by card"));
    }

    [Fact]
    public void ALongSummaryIsShortened()
    {
        var summary = OcrText.Summary(new string('a', 100), maxLength: 10);

        Assert.Equal("aaaaaaaaaa…", summary);
    }

    [Fact]
    public void AnEmptySummaryIsEmpty()
    {
        Assert.Equal(string.Empty, OcrText.Summary(null));
        Assert.Equal(string.Empty, OcrText.Summary("   "));
    }
}
