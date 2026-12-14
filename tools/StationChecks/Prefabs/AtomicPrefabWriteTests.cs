using System.IO;
using MapBuilder;
using Xunit;

public sealed class AtomicPrefabWriteTests
{
    [Fact]
    public void AtomicWriteRemovesIncompleteFileWhenWriterThrows()
    {
        using var temp = new MapBuilder.TestDirectory();
        string directory = temp.PathAt();
        string path = Path.Combine(directory, "draft.station.json");
        File.WriteAllText(path, "saved");
        Assert.Throws<IOException>(() => StationFile.WriteAtomic(path, replace: true, stream =>
        {
            stream.WriteByte(42);
            throw new IOException("Write interrupted");
        }));
        Assert.Equal("saved", File.ReadAllText(path));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory)));
    }

    [Fact]
    public void AtomicWriteKeepsAnExistingPhotoWhenPublicationFails()
    {
        using var temp = new MapBuilder.TestDirectory();
        string directory = temp.PathAt();
        string path = Path.Combine(directory, "02 View.png");
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(path, existing);

        Assert.Throws<IOException>(() => StationFile.WriteAtomic(path, replace: false, stream => stream.WriteByte(42)));
        Assert.Equal(existing, File.ReadAllBytes(path));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory)));
    }
}
