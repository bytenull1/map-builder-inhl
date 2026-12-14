using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftEntryTests
{
    [Fact]
    public void EntryMustBelongToExactlyOneRoomIncludingItsBoundary()
    {
        var draft = new StationDraft("0.9.0.2");
        var west = draft.AddRoom("West", new Bounds(Vector3.left, Vector3.one * 2));
        var east = draft.AddRoom("East", new Bounds(Vector3.right, Vector3.one * 2));
        Assert.Equal(west, draft.UniqueRoomAt(Vector3.left * 2));
        Assert.Equal(east, draft.UniqueRoomAt(Vector3.right * 2));
        Assert.Null(draft.UniqueRoomAt(Vector3.zero));
        Assert.Null(draft.UniqueRoomAt(Vector3.up * 2));
        Assert.Null(draft.UniqueRoomAt(Vector3.down * 2));
        Assert.Null(draft.UniqueRoomAt(Vector3.forward * 2));
        Assert.Null(draft.UniqueRoomAt(Vector3.back * 2));
    }
}
