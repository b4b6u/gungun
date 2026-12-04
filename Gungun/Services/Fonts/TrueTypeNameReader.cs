using System.Text;

namespace Gungun.Services.Fonts;

/// <summary>
/// Reads the one thing Gungun needs from a font file: the family name a <c>FontFamily</c> can
/// address it by. Only the sfnt table directory and the TrueType/OpenType <c>name</c> table are
/// parsed, which is all it takes to stop an import from silently resolving to Segoe UI.
/// </summary>
/// <remarks>
/// The file is treated as hostile input: every offset and length is bounds-checked and a malformed
/// table answers null instead of throwing. Fonts in the wild disagree about which record carries the
/// family, so a Windows English name (platform 3, language 0x0409) wins, then any Windows name, then
/// the Unicode platform, then the legacy Macintosh record.
/// </remarks>
public static class TrueTypeNameReader
{
    /// <summary>The longest plausible family name; anything longer is a mis-read offset.</summary>
    private const int MaxNameLength = 128;

    private const int NameIdFamily = 1;

    private const int NameIdTypographicFamily = 16;

    private const ushort WindowsPlatform = 3;

    private const ushort UnicodePlatform = 0;

    private const ushort MacintoshPlatform = 1;

    private const ushort EnglishUnitedStates = 0x0409;

    /// <summary>TrueType outlines, CFF outlines, and the two Apple sfnt tags.</summary>
    private static readonly uint[] SfntSignatures =
    {
        0x00010000, // '\0\1\0\0' - TrueType
        0x4F54544F, // 'OTTO'     - OpenType with CFF outlines
        0x74727565, // 'true'     - Apple TrueType
        0x74797031, // 'typ1'     - Apple Type 1 in sfnt
    };

    /// <summary>A TrueType/OpenType collection: a header, then one offset table per face.</summary>
    private const uint CollectionTag = 0x74746366; // 'ttcf'

    /// <summary>The family name in <paramref name="file"/>, or null if there is not a usable one.</summary>
    public static string? ReadFamilyName(byte[]? file)
    {
        if (file is null || !TryFindNameTable(file, out var nameStart, out var nameEnd))
        {
            return null;
        }

        var count = ReadUInt16(file, nameStart + 2);
        var strings = nameStart + ReadUInt16(file, nameStart + 4);

        string? family = null;
        var familyScore = int.MaxValue;
        string? typographic = null;
        var typographicScore = int.MaxValue;

        for (var i = 0; i < count; i++)
        {
            var record = nameStart + 6 + (i * 12);
            if (record + 12 > nameEnd)
            {
                break;
            }

            var nameId = ReadUInt16(file, record + 6);
            if (nameId != NameIdFamily && nameId != NameIdTypographicFamily)
            {
                continue;
            }

            var readable = TryReadString(file, record, strings, nameEnd);
            if (readable is null)
            {
                continue;
            }

            var score = Score(readable.Value.Platform, readable.Value.Language);
            if (nameId == NameIdFamily)
            {
                if (score < familyScore)
                {
                    family = readable.Value.Text;
                    familyScore = score;
                }
            }
            else if (score < typographicScore)
            {
                typographic = readable.Value.Text;
                typographicScore = score;
            }
        }

        // Name id 1 is the family GDI and XAML address; id 16 only splits a family such as
        // "Segoe UI" from a weight such as "Segoe UI Semibold", so it is the fallback.
        return family ?? typographic;
    }

    /// <summary>Locates the name table's payload inside the file, for the first face of a collection.</summary>
    private static bool TryFindNameTable(byte[] file, out int start, out int end)
    {
        start = 0;
        end = 0;

        if (file.Length < 12)
        {
            return false;
        }

        // A .ttc holds several faces behind one header; the first face is the one the user sees
        // listed, and it is the one whose family the app can address.
        var directory = 0;
        var signature = ReadUInt32(file, 0);
        if (signature == CollectionTag)
        {
            if (file.Length < 16)
            {
                return false;
            }

            directory = (int)ReadUInt32(file, 12);
            if (directory < 0 || directory + 12 > file.Length)
            {
                return false;
            }

            signature = ReadUInt32(file, directory);
        }

        if (Array.IndexOf(SfntSignatures, signature) < 0)
        {
            return false;
        }

        int tableCount = ReadUInt16(file, directory + 4);
        for (var i = 0; i < tableCount; i++)
        {
            var record = directory + 12 + (i * 16);
            if (record + 16 > file.Length)
            {
                return false;
            }

            // A short file with a 4-byte tag where the name table should be: sig, not strokes.
            if (file[record] != (byte)'n'
                || file[record + 1] != (byte)'a'
                || file[record + 2] != (byte)'m'
                || file[record + 3] != (byte)'e')
            {
                continue;
            }

            var offset = ReadUInt32(file, record + 8);
            var length = ReadUInt32(file, record + 12);
            if (offset > (uint)file.Length || offset + 6 > (uint)file.Length)
            {
                return false;
            }

            start = (int)offset;
            end = (int)Math.Min(file.Length, (long)offset + length);
            return end > start + 6;
        }

        return false;
    }

    /// <summary>Reads one name record, or null if its bytes are outside the table.</summary>
    private static (string Text, ushort Platform, ushort Language)? TryReadString(
        byte[] file,
        int record,
        int strings,
        int tableEnd)
    {
        var platform = ReadUInt16(file, record);
        var language = ReadUInt16(file, record + 4);
        int length = ReadUInt16(file, record + 8);
        var offset = strings + ReadUInt16(file, record + 10);

        if (length <= 0 || offset < 0 || offset + length > tableEnd)
        {
            return null;
        }

        // Platform 3 (Windows) and 0 (Unicode) are UTF-16BE; a Macintosh name is single byte.
        var utf16 = platform is WindowsPlatform or UnicodePlatform;
        if (utf16 && length % 2 != 0)
        {
            return null;
        }

        var text = utf16
            ? Encoding.BigEndianUnicode.GetString(file, offset, length)
            : Encoding.ASCII.GetString(file, offset, length);

        // Font names in the wild carry a trailing NUL padding; strip it and refuse anything that
        // still looks like a byte offset read as text.
        text = text.Replace("\0", string.Empty).Trim();
        if (text.Length is 0 or > MaxNameLength || text.Any(char.IsControl))
        {
            return null;
        }

        return (text, platform, language);
    }

    /// <summary>Lower is better: a Windows English name, a Windows name, Unicode, then Mac.</summary>
    private static int Score(ushort platform, ushort language) => platform switch
    {
        WindowsPlatform when language == EnglishUnitedStates => 0,
        WindowsPlatform => 1,
        UnicodePlatform => 2,
        MacintoshPlatform when language == 0 => 3,
        _ => 4,
    };

    private static ushort ReadUInt16(byte[] file, int at) => (ushort)((file[at] << 8) | file[at + 1]);

    private static uint ReadUInt32(byte[] file, int at) =>
        ((uint)file[at] << 24) | ((uint)file[at + 1] << 16) | ((uint)file[at + 2] << 8) | file[at + 3];
}
