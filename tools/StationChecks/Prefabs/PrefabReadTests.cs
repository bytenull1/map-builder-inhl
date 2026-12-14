using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class PrefabReadTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void ReadsAnIsoTimestampAsAStationName()
    {
        const string name = "2026-12-08T12:34:56Z";
        var library = files.Open();
        string path = library.PathForName("Timestamp station");
        library.Save(path, name, replace: false);

        Assert.Equal(name, library.Read(path).Name);
    }

    [Fact]
    public void PreservesEntryRotationAroundZ()
    {
        var library = files.Open();
        var pose = new Pose(Vector3.one, new Quaternion(0f, 0f, 1f, 0f));
        library.Draft.SetEntryPoint(pose);
        string path = library.PathForName("Rotated entry");
        library.Save(path, "Rotated entry", replace: false);

        Assert.Equal(pose, library.Read(path).EntryPoint);
    }

    public void Dispose() => files.Dispose();
}
