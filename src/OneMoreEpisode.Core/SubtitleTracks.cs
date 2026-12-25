using System.Buffers.Binary;
using System.Text;

namespace OneMoreEpisode.Core;

/// <summary>Finds the subtitles inside a video from the list of tracks it carries, without reading the picture or sound.</summary>
public static class SubtitleTracks
{
    /// <summary>Null if it's a kind of file this can't read, or a broken one.</summary>
    public static IReadOnlyList<Subtitle>? Read(string video)
    {
        var isMatroska = Path.GetExtension(video).ToLowerInvariant() switch
        {
            ".mkv" or ".webm" => true,
            ".mp4" or ".m4v" or ".mov" => false,
            _ => (bool?)null,
        };
        if (isMatroska is null) return null;
        try
        {
            // Opening a file that's only in OneDrive would download it.
            const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
            if ((File.GetAttributes(video) & (FileAttributes.Offline | RecallOnDataAccess)) != 0) return null;

            using var file = new FileStream(video, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return isMatroska.Value ? Matroska(file) : Mp4(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private static Subtitle Track(string? language, string name, bool isForced, int index) =>
        new(language is null ? null : Language.CodeFor(language),
            isForced || name.Contains("forced", StringComparison.OrdinalIgnoreCase) || name.Contains("signs", StringComparison.OrdinalIgnoreCase),
            index);

    // Matroska: elements inside elements, each an id, a size and a body. https://www.rfc-editor.org/rfc/rfc9559

    private const uint Header = 0x1A45DFA3, Segment = 0x18538067, SeekHead = 0x114D9B74, Seek = 0x4DBB, SeekId = 0x53AB, SeekPosition = 0x53AC,
        Cluster = 0x1F43B675, Tracks = 0x1654AE6B, TrackEntry = 0xAE, TrackType = 0x83, TrackLanguage = 0x22B59C, TrackLanguageTag = 0x22B59D,
        TrackName = 0x536E, FlagForced = 0x55AA;

    /// <param name="End">Past the end of the file if the size isn't known.</param>
    private readonly record struct Element(uint Id, long Start, long End);

    private static List<Subtitle>? Matroska(Stream file)
    {
        if (Next(file, 0, file.Length) is not { Id: Header } header) return null;
        if (Next(file, header.End, file.Length) is not { Id: Segment } segment) return null;

        long? tracksAt = null;
        var end = Math.Min(segment.End, file.Length);
        for (var at = segment.Start; Next(file, at, end) is { } element; at = element.End)
        {
            if (element.Id == Tracks) return ReadTracks(file, element);
            if (element.Id == SeekHead) tracksAt ??= FindTracks(file, element, segment.Start);
            if (element.Id == Cluster) break; // The video itself. Tracks are nearly always before it.
        }
        return tracksAt is { } place && Next(file, place, end) is { Id: Tracks } tracks ? ReadTracks(file, tracks) : null;
    }

    private static long? FindTracks(Stream file, Element seekHead, long segmentStart)
    {
        foreach (var seek in Children(file, seekHead).Where(e => e.Id == Seek))
        {
            var parts = Children(file, seek).ToList();
            if (parts.Find(e => e.Id == SeekId) is { Id: not 0 } id && Number(file, id) == Tracks
                && parts.Find(e => e.Id == SeekPosition) is { Id: not 0 } position)
                return segmentStart + Number(file, position);
        }
        return null;
    }

    private static List<Subtitle> ReadTracks(Stream file, Element tracks)
    {
        var found = new List<Subtitle>();
        foreach (var entry in Children(file, tracks).Where(e => e.Id == TrackEntry))
        {
            long type = 0, forced = 0;
            var name = "";
            string? tag = null;
            var language = "eng"; // What the format says it is when it's left out.
            foreach (var part in Children(file, entry))
                switch (part.Id)
                {
                    case TrackType: type = Number(file, part); break;
                    case FlagForced: forced = Number(file, part); break;
                    case TrackName: name = Text(file, part.Start, part.End); break;
                    case TrackLanguage: language = Text(file, part.Start, part.End); break;
                    case TrackLanguageTag: tag = Text(file, part.Start, part.End); break;
                }
            if (type == 17) found.Add(Track(tag ?? language, name, forced == 1, found.Count));
        }
        return found;
    }

    private static IEnumerable<Element> Children(Stream file, Element parent)
    {
        for (var at = parent.Start; Next(file, at, parent.End) is { } child; at = child.End) yield return child;
    }

    /// <summary>Null at the end.</summary>
    private static Element? Next(Stream file, long at, long end)
    {
        if (at < 0 || at >= end || at >= file.Length) return null;
        file.Position = at;
        var (id, _) = VariableNumber(file, 4, keepMarker: true);
        var (size, isUnknown) = VariableNumber(file, 8, keepMarker: false);
        var start = file.Position;
        return new((uint)id, start, isUnknown || size > long.MaxValue - start ? long.MaxValue : start + size);
    }

    /// <summary>The zeros before the first 1 say how many more bytes there are. All ones after that means unknown.</summary>
    private static (long Value, bool IsUnknown) VariableNumber(Stream file, int longest, bool keepMarker)
    {
        var first = file.ReadByte();
        if (first <= 0) throw new InvalidDataException();
        var length = 1;
        while ((first & (0x80 >> (length - 1))) == 0) length++;
        if (length > longest) throw new InvalidDataException();

        long value = keepMarker ? first : first & (0xFF >> length);
        for (var i = 1; i < length; i++) value = value << 8 | (uint)Bytes(file, 1)[0];
        return (value, !keepMarker && value == (1L << (7 * length)) - 1);
    }

    private static long Number(Stream file, Element element)
    {
        if (element.End - element.Start > 8) throw new InvalidDataException();
        file.Position = element.Start;
        return Bytes(file, (int)(element.End - element.Start)).Aggregate(0L, (all, next) => all << 8 | next);
    }

    // MP4 and MOV: boxes inside boxes, each a size, a four-letter name and a body.

    private readonly record struct Box(string Name, long Start, long End);

    private static List<Subtitle>? Mp4(Stream file)
    {
        if (Boxes(file, 0, file.Length).FirstOrDefault(b => b.Name == "moov") is not { Name: not null } movie) return null;

        var found = new List<(uint Id, string? Language)>();
        var chapters = new HashSet<uint>();
        foreach (var track in Boxes(file, movie.Start, movie.End).Where(b => b.Name == "trak"))
        {
            uint id = 0;
            string? kind = null, language = null, tag = null;
            foreach (var part in Boxes(file, track.Start, track.End))
            {
                if (part.Name == "tkhd") id = BinaryPrimitives.ReadUInt32BigEndian(At(file, part, IsLong(file, part) ? 20 : 12, 4));
                if (part.Name == "tref")
                    foreach (var list in Boxes(file, part.Start, part.End).Where(b => b.Name == "chap"))
                        for (var at = 0; at + 4 <= list.End - list.Start; at += 4) chapters.Add(BinaryPrimitives.ReadUInt32BigEndian(At(file, list, at, 4)));
                if (part.Name != "mdia") continue;
                foreach (var detail in Boxes(file, part.Start, part.End))
                {
                    if (detail.Name == "hdlr") kind = Encoding.Latin1.GetString(At(file, detail, 8, 4));
                    if (detail.Name == "mdhd") language = PackedLanguage(BinaryPrimitives.ReadUInt16BigEndian(At(file, detail, IsLong(file, detail) ? 32 : 20, 2)));
                    if (detail.Name == "elng") tag = Text(file, detail.Start + 4, detail.End);
                }
            }
            if (kind is "sbtl" or "subt" or "subp" or "text" or "clcp") found.Add((id, tag ?? language));
        }
        // Chapter names are stored as text too.
        return [.. found.Where(t => !chapters.Contains(t.Id)).Select((t, index) => Track(t.Language, "", false, index))];
    }

    /// <summary>Whether its times take 8 bytes instead of 4.</summary>
    private static bool IsLong(Stream file, Box box) => At(file, box, 0, 1)[0] == 1;

    /// <summary>Three letters of five bits each. Older QuickTime files have a number there instead, which isn't read.</summary>
    private static string? PackedLanguage(ushort packed) =>
        packed < 0x400 ? null : string.Concat(((int[])[10, 5, 0]).Select(shift => (char)((packed >> shift & 31) + 0x60)));

    private static IEnumerable<Box> Boxes(Stream file, long at, long end)
    {
        end = Math.Min(end, file.Length);
        while (at + 8 <= end)
        {
            file.Position = at;
            var head = Bytes(file, 8);
            long size = BinaryPrimitives.ReadUInt32BigEndian(head);
            var start = at + 8;
            if (size == 1)
            {
                size = BinaryPrimitives.ReadInt64BigEndian(Bytes(file, 8));
                start += 8;
            }
            else if (size == 0) size = end - at; // The rest of the file.
            if (size < start - at || size > end - at) throw new InvalidDataException();
            yield return new(Encoding.Latin1.GetString(head, 4, 4), start, at + size);
            at += size;
        }
    }

    private static byte[] At(Stream file, Box box, long offset, int count)
    {
        if (box.Start + offset + count > box.End) throw new InvalidDataException();
        file.Position = box.Start + offset;
        return Bytes(file, count);
    }

    private static string Text(Stream file, long start, long end)
    {
        if (end - start is < 0 or > 4096) return "";
        file.Position = start;
        return Encoding.UTF8.GetString(Bytes(file, (int)(end - start))).TrimEnd('\0');
    }

    private static byte[] Bytes(Stream file, int count)
    {
        var bytes = new byte[count];
        file.ReadExactly(bytes);
        return bytes;
    }
}
