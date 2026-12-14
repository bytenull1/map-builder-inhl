using System;
using System.Buffers.Binary;
using System.IO;
using MapBuilder;
using Xunit;

public sealed class PrefabPhotoTests
{
    [Fact]
    public void GalleryKeepsCoverAndFirstElevenPhotos()
    {
        using var temp = new TestDirectory();
        string prefab = temp.PathAt("Depot.station.json");
        string folder = PrefabSummary.PhotosDirectory(prefab);
        Directory.CreateDirectory(folder);
        for (int index = 15; index >= 1; index--)
        {
            File.WriteAllBytes(Path.Combine(folder, $"{index:D2} Preview.png"), []);
        }
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(prefab)!, "Depot.png"), []);
        File.WriteAllText(Path.Combine(folder, "00 Readme.txt"), "Preview");

        var photos = PrefabSummary.FindPhotos(prefab);
        Assert.Equal(12, photos.Length);
        Assert.Equal("01 Preview.png", Path.GetFileName(photos[0].Path));
        Assert.Equal("12 Preview.png", Path.GetFileName(photos[^1].Path));
    }

    [Theory]
    [InlineData(1920u, 1080u, true)]
    [InlineData(1080u, 1920u, true)]
    [InlineData(1920u, 1081u, false)]
    [InlineData(2049u, 10u, false)]
    [InlineData(uint.MaxValue, uint.MaxValue, false)]
    [InlineData(0u, 20u, false)]
    public void PngSizeIsCheckedBeforeDecode(uint width, uint height, bool accepted)
    {
        using var temp = new TestDirectory();
        string path = temp.PathAt("preview.png");
        byte[] header = new byte[33];
        byte[] signatureAndChunk = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82];
        signatureAndChunk.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20), height);
        File.WriteAllBytes(path, header);

        if (accepted) Assert.Equal(header, PrefabPhoto.Read(path));
        else Assert.Throws<InvalidDataException>(() => PrefabPhoto.Read(path));
    }

    [Theory]
    [InlineData(1280, false, true)]
    [InlineData(2049, false, false)]
    [InlineData(1280, true, false)]
    public void JpegSizeIsCheckedAfterMetadataSegments(int width, bool truncated, bool accepted)
    {
        using var temp = new TestDirectory();
        string path = temp.PathAt("preview.jpg");
        byte[] header =
        [
            0xff, 0xd8,                                     // Start of image
            0xff, 0xe0, 0, 4, 0x12, 0x34,                  // Application metadata
            0xff, 0xc2, 0, 11, 8, 2, 208, 0, 0, 1, 1, 0x11, 0 // Progressive frame
        ];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(15), (ushort)width);
        File.WriteAllBytes(path, truncated ? header[..^1] : header);

        if (accepted) Assert.Equal(header, PrefabPhoto.Read(path));
        else Assert.Throws<InvalidDataException>(() => PrefabPhoto.Read(path));
    }

    [Fact]
    public void OversizedPhotoIsRejectedBeforeReadingImageBytes()
    {
        using var temp = new TestDirectory();
        string path = temp.PathAt("oversized.png");
        using (var file = File.Create(path))
        {
            file.SetLength(4 * 1024 * 1024 + 1);
        }

        Assert.Contains("4 MiB", Assert.Throws<InvalidDataException>(() => PrefabPhoto.Read(path)).Message);
    }
}
