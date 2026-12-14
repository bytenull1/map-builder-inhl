using System;
using System.Collections.Generic;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftTransformTests
{
    [Fact]
    public void GroupMoveAndRotationPreserveOffsetsAndUndoAsOneEdit()
    {
        var draft = new StationDraft("0.9.0.5");
        var room = draft.AddRoom("Hall", default);
        var left = draft.Place("test.left", new Pose(new Vector3(3f, 0f, 0f), Quaternion.identity), Vector3.one, room.Id);
        var right = draft.Place("test.right", new Pose(new Vector3(7f, 0f, 0f), Quaternion.identity), Vector3.one, null, shared: true);
        var pivot = new Vector3(5f, 0f, 0f);
        var turn = new Quaternion(0f, 1f, 0f, 0f);
        var poses = new Dictionary<Guid, Pose>
        {
            [left.Id] = left.TransformedPose(pivot, Vector3.up, turn),
            [right.Id] = right.TransformedPose(pivot, Vector3.up, turn)
        };

        draft.SetPoses(poses);

        Assert.Equal(new Pose(new Vector3(7f, 1f, 0f), turn), draft.Modules[left.Id].Pose);
        Assert.Equal(new Pose(new Vector3(3f, 1f, 0f), turn), draft.Modules[right.Id].Pose);
        Assert.Equal(room.Id, draft.Modules[left.Id].RoomId);
        Assert.True(draft.Modules[right.Id].Shared);
        int version = draft.Version;
        draft.SetPoses(poses);
        Assert.Equal(version, draft.Version);
        draft.Undo();
        Assert.Equal(left, draft.Modules[left.Id]);
        Assert.Equal(right, draft.Modules[right.Id]);
        draft.Redo();
        Assert.Equal(poses[left.Id], draft.Modules[left.Id].Pose);
        Assert.Equal(poses[right.Id], draft.Modules[right.Id].Pose);
    }

    [Fact]
    public void ScaleAndTransformEditsUndoRedoCleanly()
    {
        var draft = new StationDraft("0.9.0.2");
        var asteroid = draft.Place("stock.prop.asteroid-small", Pose.identity, Vector3.one, null, shared: true);
        var scaled = new Vector3(2.5f, 1.25f, 0.75f);
        var moved = new Pose(new Vector3(4f, 1f, -2f), new Quaternion(0f, 1f, 0f, 0f));

        draft.SetScale(asteroid.Id, scaled);
        Assert.Equal(scaled, draft.Modules[asteroid.Id].Scale);
        Assert.Equal(Pose.identity, draft.Modules[asteroid.Id].Pose);

        draft.SetTransform(asteroid.Id, moved, Vector3.one * 3f);
        Assert.Equal(moved, draft.Modules[asteroid.Id].Pose);
        Assert.Equal(Vector3.one * 3f, draft.Modules[asteroid.Id].Scale);

        int version = draft.Version;
        draft.SetTransform(asteroid.Id, moved, Vector3.one * 3f);
        Assert.Equal(version, draft.Version);

        draft.Undo();
        Assert.Equal(Pose.identity, draft.Modules[asteroid.Id].Pose);
        Assert.Equal(scaled, draft.Modules[asteroid.Id].Scale);

        draft.Undo();
        Assert.Equal(Vector3.one, draft.Modules[asteroid.Id].Scale);

        draft.Redo();
        Assert.Equal(scaled, draft.Modules[asteroid.Id].Scale);
    }
}
