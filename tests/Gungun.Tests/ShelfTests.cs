using Gungun.Pro.Shelf;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The rules a drop follows. The shelf refers to files rather than holding them, so what it keeps
/// matters more than usual: a dead path on the shelf is a card that does nothing when dragged.
/// </summary>
public sealed class ShelfTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "gungun-shelf-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public ShelfTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temp folder that will not delete is not a test failure.
        }
    }

    private string MakeFile(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void ADropKeepsItsOrder()
    {
        var first = MakeFile("one.txt");
        var second = MakeFile("two.txt");

        var admitted = ShelfPaths.Admit(new[] { first, second }, File.Exists);

        Assert.Equal(new[] { first, second }, admitted);
    }

    [Fact]
    public void TheSamePathTwiceIsOneEntry()
    {
        var file = MakeFile("one.txt");

        var admitted = ShelfPaths.Admit(new[] { file, file.ToUpperInvariant() }, _ => true);

        Assert.Single(admitted);
    }

    [Fact]
    public void APathThatIsNotThereIsNotShelved()
    {
        var admitted = ShelfPaths.Admit(
            new[] { Path.Combine(_root, "gone.txt"), MakeFile("here.txt") },
            File.Exists);

        Assert.Single(admitted);
        Assert.EndsWith("here.txt", admitted[0], StringComparison.Ordinal);
    }

    [Fact]
    public void BlanksAreIgnored()
    {
        var admitted = ShelfPaths.Admit(new[] { null, "", "   " }, _ => true);

        Assert.Empty(admitted);
    }

    [Fact]
    public void SurroundingSpaceIsTrimmed()
    {
        var file = MakeFile("one.txt");

        var admitted = ShelfPaths.Admit(new[] { "  " + file + "  " }, File.Exists);

        Assert.Equal(new[] { file }, admitted);
    }

    [Fact]
    public void TheNameIsTheLastSegment()
    {
        var file = MakeFile("quarterly report.pdf");

        Assert.Equal("quarterly report.pdf", new ShelfItem { Path = file }.Name);
    }

    [Fact]
    public void ADriveRootKeepsItsName()
    {
        Assert.Equal("C:", new ShelfItem { Path = @"C:\" }.Name);
    }

    [Fact]
    public void AFileIsNamedByItsExtension()
    {
        Assert.Equal("PDF file", new ShelfItem { Path = @"C:\drafts\report.PDF" }.Kind);
    }

    [Fact]
    public void AFileWithoutAnExtensionIsJustAFile()
    {
        Assert.Equal("File", new ShelfItem { Path = @"C:\drafts\LICENCE" }.Kind);
    }

    [Fact]
    public void ARealFolderSaysSo()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "photos")).FullName;

        Assert.Equal("Folder", new ShelfItem { Path = folder }.Kind);
        Assert.Equal(ShelfItem.FolderGlyph, new ShelfItem { Path = folder }.Glyph);
    }

    [Theory]
    [InlineData("shot.PNG", ShelfItem.PictureGlyph)]
    [InlineData("shot.jpeg", ShelfItem.PictureGlyph)]
    [InlineData("notes.txt", ShelfItem.FileGlyph)]
    [InlineData("bundle.zip", ShelfItem.FileGlyph)]
    public void APictureGetsAPictureGlyph(string name, string expected)
    {
        var file = MakeFile(name);

        Assert.Equal(expected, new ShelfItem { Path = file }.Glyph);
    }

    [Fact]
    public void ACardIsStampedWithWhenItArrived()
    {
        var item = new ShelfItem { Path = @"C:\a.txt" };

        Assert.StartsWith("Shelved · ", item.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void AddShelvesWhatExistsAndReportsIt()
    {
        var store = new ShelfStore(_root, capacity: 4);
        var first = MakeFile("one.txt");
        var second = MakeFile("two.txt");

        Assert.Equal(2, store.Add(new[] { first, second }));
        Assert.Equal(new[] { first, second }, store.Items.Select(item => item.Path));
        Assert.Equal(0, store.Add(new[] { first }));
        Assert.Equal(new[] { first, second }, store.Items.Select(item => item.Path));
    }

    [Fact]
    public void DroppingSomethingAlreadyShelvedFloatsItToTheFront()
    {
        var store = new ShelfStore(_root, capacity: 4);
        var first = MakeFile("one.txt");
        var second = MakeFile("two.txt");
        store.Add(new[] { first, second });

        Assert.Equal(0, store.Add(new[] { second }));
        Assert.Equal(new[] { second, first }, store.Items.Select(item => item.Path));
    }

    [Fact]
    public void TheShelfForgetsItsOldestEntryAtCapacity()
    {
        var store = new ShelfStore(_root, capacity: 2);

        foreach (var name in new[] { "one.txt", "two.txt", "three.txt" })
        {
            store.Add(new[] { MakeFile(name) });
        }

        Assert.Equal(2, store.Items.Count);
        Assert.Equal(new[] { "three.txt", "two.txt" }, store.Items.Select(item => item.Name));
    }

    [Fact]
    public void TheShelfSurvivesARestart()
    {
        var first = MakeFile("one.txt");
        new ShelfStore(_root).Add(new[] { first });

        var reopened = new ShelfStore(_root);
        reopened.Load();

        Assert.Equal(new[] { first }, reopened.Items.Select(item => item.Path));
    }

    [Fact]
    public void LoadingForgetsPathsThatHaveGone()
    {
        var file = MakeFile("one.txt");
        new ShelfStore(_root).Add(new[] { file });
        File.Delete(file);

        var reopened = new ShelfStore(_root);
        reopened.Load();

        Assert.Empty(reopened.Items);
    }

    [Fact]
    public void RemoveTakesOneCardOff()
    {
        var store = new ShelfStore(_root, capacity: 4);
        var first = MakeFile("one.txt");
        var second = MakeFile("two.txt");
        store.Add(new[] { first, second });

        store.Remove(store.Items.Single(item => item.Path == first).Id);

        Assert.Equal(new[] { second }, store.Items.Select(item => item.Path));
    }

    [Fact]
    public void ClearEmptiesTheShelf()
    {
        var store = new ShelfStore(_root, capacity: 4);
        store.Add(new[] { MakeFile("one.txt") });

        store.Clear();

        Assert.Empty(store.Items);
        var reopened = new ShelfStore(_root);
        reopened.Load();
        Assert.Empty(reopened.Items);
    }

    [Fact]
    public void TheShelfTellsItsViewWhenItChanges()
    {
        var store = new ShelfStore(_root, capacity: 4);
        var changes = 0;
        store.Changed += (_, _) => changes++;

        store.Add(new[] { MakeFile("one.txt") });
        store.Add(new[] { Path.Combine(_root, "gone.txt") });

        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData(".png", true)]
    [InlineData(".pdf", true)]
    [InlineData(".docx", true)]
    [InlineData(".txt", true)]
    [InlineData(".exe", false)]
    [InlineData(".lnk", false)]
    [InlineData(".bat", false)]
    [InlineData(".ps1", false)]
    [InlineData(".msi", false)]
    [InlineData(".scr", false)]
    [InlineData(".vbs", false)]
    [InlineData(".js", false)]
    [InlineData("", false)]
    public void ADoubleClickOnlyLaunchesDocumentsAndPictures(string extension, bool mayOpen)
    {
        var path = Path.Combine(_root, "dropped" + extension);

        Assert.Equal(mayOpen, ShelfItem.MayOpenPath(path, isFolder: false));
    }

    [Fact]
    public void AFolderMayBeOpenedButANetworkPathMayNot()
    {
        Assert.True(ShelfItem.MayOpenPath(_root, isFolder: true));
        Assert.True(ShelfItem.MayOpenPath(_root, isFolder: true));

        // Opening a UNC path makes Windows authenticate to that host; the card is revealed instead.
        Assert.False(ShelfItem.MayOpenPath(@"\\server\share\photo.png", isFolder: true));
        Assert.False(ShelfItem.MayOpenPath(@"\\server\share\photo.png", isFolder: false));
        Assert.False(ShelfItem.MayOpenPath(string.Empty, isFolder: false));
    }
}
