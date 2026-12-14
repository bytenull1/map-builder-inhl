using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

namespace MapBuilder;

public sealed class CampaignPlacementTests
{

    [Fact]
    public void RelocatesReservedPositionsDeterministically()
    {
        Vector2 target = new(0f, 1200f);
        Vector2 ship = new(0f, 300f);
        CampaignPlacement.MapArea stock = new("Stock", new Vector2(-1000f, 400f), 100f, false,
            new Vector3(0f, 0f, -1200f), 0.5f);
        var areas = new List<CampaignPlacement.MapArea> { stock };
        Assert.Contains("reserved for Stock", CampaignPlacement.PlacementProblem(target, 75f, ship, areas));
        Vector2 first = CampaignPlacement.Resolve(target, 2000f, -9, "example.alpha", "dock", 75f, ship, areas);
        Assert.NotEqual(target, first);
        Assert.Equal(first, CampaignPlacement.Resolve(target, 2000f, -9, "EXAMPLE.ALPHA", "DOCK", 75f, ship, areas));
        Assert.Null(CampaignPlacement.PlacementProblem(first, 75f, ship, areas));
    }

    [Fact]
    public void AvoidsPreviouslyPlacedStations()
    {
        Vector2 target = new(0f, 1200f);
        Vector2 ship = new(0f, 300f);
        CampaignPlacement.MapArea stock = new("Stock", new Vector2(-1000f, 400f), 100f, false,
            new Vector3(0f, 0f, -1200f), 0.5f);
        var areas = new List<CampaignPlacement.MapArea> { stock };
        Vector2 first = CampaignPlacement.Resolve(target, 2000f, -9, "example.alpha", "dock", 75f, ship, areas);
        areas.Add(new("First", first, 75f, true, Vector3.zero, 0f));
        Vector2 second = CampaignPlacement.Resolve(first, 2000f, -9, "example.beta", "dock", 75f, ship, areas);
        Assert.True(Vector2.Distance(first, second) > 150f);
        Assert.Null(CampaignPlacement.PlacementProblem(second, 75f, ship, areas));
    }

    [Fact]
    public void AutomaticPlacementUsesRequestedRadiusAndSeed()
    {
        Vector2 target = new(0f, 1200f);
        Vector2 ship = new(0f, 300f);
        CampaignPlacement.MapArea stock = new("Stock", new Vector2(-1000f, 400f), 100f, false,
            new Vector3(0f, 0f, -1200f), 0.5f);
        var areas = new List<CampaignPlacement.MapArea> { stock };
        Vector2 auto = CampaignPlacement.Resolve(null, 2500f, -17, "example.annex", "Relay", 75f, ship, areas);
        Assert.Equal(2500f, auto.magnitude, 3);
        Assert.NotEqual(auto, CampaignPlacement.Resolve(null, 2500f, -18, "example.annex", "Relay", 75f, ship, areas));
    }

    [Fact]
    public void ChoosesTheFirstAvailableName()
    {
        Assert.Equal("Shared-3", CampaignPlacement.AvailableName("Shared", name => name is "Shared" or "Shared-2"));
    }
}
