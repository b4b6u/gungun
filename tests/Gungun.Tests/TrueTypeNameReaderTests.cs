using System;
using System.Collections.Generic;
using System.Text;
using Gungun.Services.Fonts;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The name table is the only part of a font file Gungun reads, and it is the part that decides
/// whether an imported face is addressed by the family it calls itself or quietly becomes Segoe UI.
/// These use hand-built sfnt files so the awkward layouts (Mac first, non-English Windows first,
/// only a typographic family) are covered without depending on the fonts installed on a machine.
/// </summary>
public sealed class TrueTypeNameReaderTests
{
    private const int Windows = 3;
    private const int Unicode = 0;
    private const int Macintosh = 1;
    private const int EnglishUs = 0x0409;
    private const int EnglishUk = 0x0809;

    [Fact]
    public void ReadsTheWindowsFamilyName()
    {
        var file = Font((Windows, EnglishUs, 1, "Ink Free"));
        Assert.Equal("Ink Free", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void PrefersWindowsEnglishOverAnEarlierMacRecord()
    {
        var file = Font(
            (Macintosh, 0, 1, "Mac Face"),
            (Windows, EnglishUs, 1, "Windows Face"));

        Assert.Equal("Windows Face", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void PrefersEnglishWhenWindowsCarriesSeveralLanguages()
    {
        var file = Font(
            (Windows, 0x0407, 1, "Deutsche Schrift"),
            (Windows, EnglishUs, 1, "English Face"));

        Assert.Equal("English Face", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void FallsBackToAnyWindowsLanguage()
    {
        var file = Font((Windows, EnglishUk, 1, "Only British"));
        Assert.Equal("Only British", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void ReadsUnicodeNamesAsUtf16()
    {
        var file = Font((Unicode, 0, 1, "Unicode Face"));
        Assert.Equal("Unicode Face", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void FallsBackToTheTypographicFamily()
    {
        var file = Font((Windows, EnglishUs, 16, "Segoe UI"));
        Assert.Equal("Segoe UI", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void PrefersTheFamilyOverTheTypographicFamily()
    {
        var file = Font(
            (Windows, EnglishUs, 16, "Typographic"),
            (Windows, EnglishUs, 1, "Legacy"));

        Assert.Equal("Legacy", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void TrimsNulPadding()
    {
        var file = Font((Windows, EnglishUs, 1, "Padded\0\0"));
        Assert.Equal("Padded", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Fact]
    public void IgnoresWeightAndPostscriptNames()
    {
        var file = Font(
            (Windows, EnglishUs, 2, "Bold"),
            (Windows, EnglishUs, 6, "SomeFace-Bold"),
            (Windows, EnglishUs, 1, "Some Face"));

        Assert.Equal("Some Face", TrueTypeNameReader.ReadFamilyName(file));
    }

    [Theory]
    [MemberData(nameof(MalformedFiles))]
    public void MalformedFilesAnswerNullInsteadOfThrowing(byte[] file)
    {
        Assert.Null(TrueTypeNameReader.ReadFamilyName(file));
    }

    public static IEnumerable<object[]> MalformedFiles()
    {
        yield return new object[] { Array.Empty<byte>() };
        yield return new object[] { Encoding.ASCII.GetBytes("this is not a font file at all") };

        // A real header that claims one table, but the table record points past the end.
        var truncated = Font((Windows, EnglishUs, 1, "Ghost"));
        yield return new object[] { truncated[..20] };

        // A name table whose string offset is outside the table.
        var badStrings = Font((Windows, EnglishUs, 1, "Ghost"));
        var nameTable = FindNameTable(badStrings, out var nameStart, out _);
        badStrings[nameStart + 4] = 0xFF;
        badStrings[nameStart + 5] = 0xFF;
        Assert.True(nameTable);
        yield return new object[] { badStrings };
    }

    [Fact]
    public void EmptyNamesAreIgnored()
    {
        var file = Font(
            (Windows, EnglishUs, 1, string.Empty),
            (Windows, EnglishUs, 1, "Real Face"));

        Assert.Equal("Real Face", TrueTypeNameReader.ReadFamilyName(file));
    }

    /// <summary>Builds a one-table sfnt: a header, a table directory and a format 0 name table.</summary>
    private static byte[] Font(params (int Platform, int Language, int NameId, string Text)[] names)
    {
        var stringBytes = new List<byte>();
        var records = new List<byte>();

        foreach (var (platform, language, nameId, text) in names)
        {
            var utf16 = platform is Windows or Unicode;
            var bytes = utf16 ? Encoding.BigEndianUnicode.GetBytes(text) : Encoding.ASCII.GetBytes(text);
            var offset = stringBytes.Count;
            stringBytes.AddRange(bytes);

            records.AddRange(UInt16(platform));
            records.AddRange(UInt16(1)); // encoding id: Unicode BMP / Roman
            records.AddRange(UInt16(language));
            records.AddRange(UInt16(nameId));
            records.AddRange(UInt16(bytes.Length));
            records.AddRange(UInt16(offset));
        }

        var nameTable = new List<byte>();
        nameTable.AddRange(UInt16(0)); // format 0
        nameTable.AddRange(UInt16(names.Length));
        nameTable.AddRange(UInt16(6 + (names.Length * 12))); // storage starts after the records
        nameTable.AddRange(records);
        nameTable.AddRange(stringBytes);

        var tableOffset = 12 + 16;
        var file = new List<byte>();
        file.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x00 }); // TrueType outlines
        file.AddRange(UInt16(1));
        file.AddRange(UInt16(0));
        file.AddRange(UInt16(0));
        file.AddRange(UInt16(0));
        file.AddRange(Encoding.ASCII.GetBytes("name"));
        file.AddRange(new byte[4]); // checksum, never read
        file.AddRange(UInt32(tableOffset));
        file.AddRange(UInt32(nameTable.Count));
        file.AddRange(nameTable);

        return file.ToArray();
    }

    private static bool FindNameTable(byte[] file, out int start, out int length)
    {
        start = (int)((uint)(file[20] << 24 | file[21] << 16 | file[22] << 8 | file[23]));
        length = (int)((uint)(file[24] << 24 | file[25] << 16 | file[26] << 8 | file[27]));
        return file[12] == (byte)'n' && file[13] == (byte)'a' && file[14] == (byte)'m' && file[15] == (byte)'e';
    }

    private static byte[] UInt16(int value) => new[] { (byte)(value >> 8), (byte)value };

    private static byte[] UInt32(int value) =>
        new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
}
