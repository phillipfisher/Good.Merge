using System.Buffers.Binary;
using System.IO.Compression;

namespace Good.Merge.Content;

/// <summary>
/// Fully decodes untrusted media structure without a platform decoder, so that a package is rejected at installation
/// rather than failing to draw later.
/// </summary>
public static class MediaInspector
{
    public const int MaxDimension = 4096;
    private const int MaxDecodedBytes = 64 * 1024 * 1024;
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Verifies an 8-bit RGB or RGBA PNG completely and returns its pixel size.</summary>
    public static (int Width, int Height) CheckPng(ReadOnlySpan<byte> data, string name)
    {
        if (!data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            throw Bad(name, "is not a PNG");
        }

        var position = 8;
        int width = 0, height = 0, channels = 0;
        var idatDone = false;
        using var compressed = new MemoryStream();
        while (true)
        {
            if (data.Length - position < 12)
            {
                throw Bad(name, "ends too early");
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
            if (length > data.Length - position - 12)
            {
                throw Bad(name, "has a damaged chunk");
            }

            var type = data.Slice(position + 4, 4);
            var body = data.Slice(position + 8, (int)length);
            if (Crc(data.Slice(position + 4, (int)length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(data[(position + 8 + (int)length)..]))
            {
                throw Bad(name, "has a wrong checksum");
            }

            if (width == 0)
            {
                if (!type.SequenceEqual("IHDR"u8) || body.Length != 13)
                {
                    throw Bad(name, "has no header");
                }

                var w = BinaryPrimitives.ReadUInt32BigEndian(body);
                var h = BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                if (w is 0 or > MaxDimension || h is 0 or > MaxDimension)
                {
                    throw Bad(name, "has an unsupported size");
                }

                if (body[8] != 8 || body[9] is not (2 or 6) || body[10] != 0 || body[11] != 0 || body[12] != 0)
                {
                    throw Bad(name, "must be a plain 8-bit RGB or RGBA image");
                }

                (width, height, channels) = ((int)w, (int)h, body[9] == 6 ? 4 : 3);
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (idatDone)
                {
                    throw Bad(name, "has scattered image data");
                }

                compressed.Write(body);
            }
            else
            {
                idatDone = compressed.Length > 0;
                if (type.SequenceEqual("IEND"u8))
                {
                    if (position + 12 != data.Length)
                    {
                        throw Bad(name, "has data after its end");
                    }

                    break;
                }

                // Upper case marks a chunk a decoder has to understand.
                if ((type[0] & 0x20) == 0 && !type.SequenceEqual("PLTE"u8))
                {
                    throw Bad(name, "needs an unsupported feature");
                }
            }

            position += 12 + (int)length;
        }

        CheckPixels(compressed, width, height, channels, name);
        return (width, height);
    }

    public static void CheckAudio(ReadOnlySpan<byte> data, string name)
    {
        if (data.StartsWith("OggS"u8) && data.Length > 35 && data.Slice(29, 6).SequenceEqual("vorbis"u8))
        {
            return;
        }

        // RIFF....WAVEfmt , format tag 1 is PCM.
        if (data.Length > 44 && data.StartsWith("RIFF"u8) && data.Slice(8, 8).SequenceEqual("WAVEfmt "u8) && BinaryPrimitives.ReadUInt16LittleEndian(data[20..]) == 1)
        {
            return;
        }

        throw Bad(name, "is neither Ogg Vorbis nor PCM WAV");
    }

    private static void CheckPixels(MemoryStream compressed, int width, int height, int channels, string name)
    {
        var stride = 1 + (width * channels);
        if ((long)stride * height > MaxDecodedBytes + height)
        {
            throw Bad(name, "is too large when decoded");
        }

        compressed.Position = 0;
        var row = new byte[stride];
        try
        {
            using var pixels = new ZLibStream(compressed, CompressionMode.Decompress);
            for (var y = 0; y < height; y++)
            {
                pixels.ReadExactly(row);
                if (row[0] > 4)
                {
                    throw Bad(name, "has a damaged row");
                }
            }

            if (pixels.ReadByte() >= 0)
            {
                throw Bad(name, "has too much image data");
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new PackageException(PackageError.Invalid, $"{name} has damaged image data", ex);
        }
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in data)
        {
            crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < 256; i++)
        {
            var c = i;
            for (var bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[i] = c;
        }

        return table;
    }

    private static PackageException Bad(string name, string problem) => new(PackageError.Invalid, $"{name} {problem}");
}
