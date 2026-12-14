using System;
using System.Buffers.Binary;
using System.IO;

namespace MapBuilder;

internal static class PrefabPhoto
{
    internal const int MaxGalleryPhotos = 12;
    internal const int MaxFileBytes = 4 * 1024 * 1024;
    private const int MaxSide = 2048;
    private const int MaxPixels = 1920 * 1080;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    internal static byte[] Read(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        long length = reader.BaseStream.Length;
        if (length > MaxFileBytes) throw new InvalidDataException("Preview exceeds 4 MiB.");

        byte[] bytes = reader.ReadBytes((int)length);
        if (bytes.Length != length) throw new IOException("Preview changed while it was read.");
        Validate(bytes);
        return bytes;
    }

    internal static void Validate(byte[] bytes)
    {
        if (bytes.Length > MaxFileBytes) throw new InvalidDataException("Preview exceeds 4 MiB.");
        if (!TryReadDimensions(bytes, out uint width, out uint height))
            throw new InvalidDataException("Preview has an invalid PNG or JPEG header.");
        if (width == 0 || height == 0 || width > MaxSide || height > MaxSide || width * height > MaxPixels)
            throw new InvalidDataException("Preview exceeds the size limit (2048 px per side and 1920 × 1080 pixels total).");
    }

    private static bool TryReadDimensions(ReadOnlySpan<byte> bytes, out uint width, out uint height)
    {
        width = height = 0;
        if (bytes.Length >= 33 && bytes.StartsWith(PngSignature) &&
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) == 13 && bytes[12..16].SequenceEqual("IHDR"u8))
        {
            width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
            height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
            return true;
        }

        if (bytes.Length < 2 || bytes[0] != 0xff || bytes[1] != 0xd8) return false;
        int offset = 2;
        while (offset < bytes.Length && bytes[offset++] == 0xff)
        {
            while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
            if (bytes.Length - offset < 3) return false;

            byte marker = bytes[offset++];
            if (marker is 0x00 or 0x01 or >= 0xd0 and <= 0xd9 or 0xda) return false;

            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || length > bytes.Length - offset) return false;
            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
            {
                if (length < 8) return false;
                height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 3)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 5)..]);
                return true;
            }
            offset += length;
        }
        return false;
    }
}
