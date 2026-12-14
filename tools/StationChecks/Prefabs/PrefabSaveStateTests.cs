using System;
using System.IO;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class PrefabSaveStateTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void RejectedSaveKeepsTheDraftActiveAndDirty()
    {
        var library = files.Open();
        string path = library.PathForName("Workshop");
        library.Save(path, "Workshop", replace: false);
        library.Draft.SetEntryPoint(new Pose(new Vector3(2, 0, 0), Quaternion.identity));

        Assert.ThrowsAny<IOException>(() => library.Save(path, "Collision", replace: false));

        Assert.Equal("Workshop", library.Draft.Name);
        Assert.Equal(path, library.CurrentPath);
        Assert.True(library.Dirty);
    }

    [Fact]
    public void RejectedSaveLeavesTheFileUntouched()
    {
        var library = files.Open();
        string path = library.PathForName("Workshop");
        library.Save(path, "Workshop", replace: false);
        string original = File.ReadAllText(path);
        library.Draft.SetEntryPoint(new Pose(new Vector3(2, 0, 0), Quaternion.identity));

        Assert.ThrowsAny<IOException>(() => library.Save(path, "Collision", replace: false));

        Assert.Equal(original, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(library.PrefabDirectory, "*.tmp"));
    }

    [Fact]
    public void UndoToLastSaveClearsDirtyFlag()
    {
        var library = files.Open();
        var target = library.PathForName("Workshop");
        library.Save(target, "Workshop", replace: false);
        var draft = library.Draft;
        var pose = new Pose(new Vector3(2, 0, 0), Quaternion.identity);
        draft.SetEntryPoint(pose);
        Assert.True(library.Dirty);
        draft.Undo();
        Assert.False(library.Dirty);
    }

    public void Dispose() => files.Dispose();
}
