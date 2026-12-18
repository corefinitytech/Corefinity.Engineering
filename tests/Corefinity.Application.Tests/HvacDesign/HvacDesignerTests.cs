using Corefinity.Application.HvacDesign;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.Tests.HvacDesign;

public sealed class HvacDesignerTests
{
    internal static ModelCatalog Catalog(params CatalogRoom[] rooms) => new(
        new ContractHeader(BuildContractTypes.ModelCatalog, RevitContractTypes.Version, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        Guid.NewGuid(),
        new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
        new RevitModelIdentity(Guid.NewGuid(), "MEP", null, false, null, 1),
        [new CatalogLevel("Level 1", 0)],
        [
            new CatalogFamilyType("Mechanical Equipment", "M_Air Handling Unit - Split System - Vertical", "05", "OneLevelBased"),
            new CatalogFamilyType("Mechanical Equipment", "M_Air Handling Unit - Split System - Vertical", "10", "OneLevelBased"),
            new CatalogFamilyType("Air Terminals", "M_Supply Diffuser", "600 x 600 Face 300 x 300 Connection", "OneLevelBased"),
            new CatalogFamilyType("Air Terminals", "M_Return Diffuser", "600 x 600 Face 300 x 300 Connection", "OneLevelBased"),
            new CatalogFamilyType("Air Terminals", "M_Exhaust Grill", "600 x 600 Face 300 x 300 Connection", "OneLevelBased"),
        ],
        [new CatalogDuctType("Radius Elbows / Tees", "Rectangular")],
        ["Supply Air", "Return Air", "Exhaust Air"],
        rooms);

    internal static CatalogRoom Room(string number, string name, double w, double d, double x = 0, double y = 0, double angleDegrees = 0, double level = 0, double? ceiling = 2700)
    {
        var a = angleDegrees * Math.PI / 180;
        CatalogPoint P(double u, double v) => new(x + (u * Math.Cos(a)) - (v * Math.Sin(a)), y + (u * Math.Sin(a)) + (v * Math.Cos(a)));
        return new CatalogRoom("host", number, number, name, level == 0 ? "Level 1" : "Level 2", level, w * d / 1e6, 3500, ceiling, [P(0, 0), P(w, 0), P(w, d), P(0, d)]);
    }

    private static HvacDesignSettings Settings(ModelCatalog catalog)
    {
        var (settings, missing) = DesignRules.FromCatalog(catalog);
        Assert.Null(missing);
        return settings!;
    }

    private static HvacDesignResult Design(params CatalogRoom[] rooms)
    {
        var catalog = Catalog(rooms);
        return HvacDesigner.Design(rooms, catalog.Levels, Settings(catalog));
    }

    [Theory]
    [InlineData("Office Unit", "Office")]
    [InlineData("Live/Work Unit", "Residential unit")]
    [InlineData("Café Kitchen", "Commercial kitchen")]
    [InlineData("Parking Garage", "Parking garage")]
    [InlineData("Stair", "Not served (stairs, lifts, shafts, outdoor)")]
    [InlineData("Pocket Park", "Not served (stairs, lifts, shafts, outdoor)")]
    [InlineData("Commercial/Retail", "Retail")]
    [InlineData("Server Hall X", "Corridor")]
    [InlineData("Something else", "Unmatched (designed as office)")]
    public void Rooms_AreClassified_ByTheFirstMatchingName(string name, string expected) =>
        Assert.Equal(expected, DesignRules.Classify(name, DesignRules.AshraeDefaults).Name);

    [Fact]
    public void Office_Airflow_FollowsAshrae621_AndTheCoolingEstimate()
    {
        var room = Assert.Single(Design(Room("301", "Office", 20000, 10000)).Rooms);

        // 200 m², 10 people: 2.5 × 10 + 0.3 × 200 = 85 L/s outdoor air; supply 5 L/s·m² = 1000 L/s.
        Assert.Equal(85, room.OutdoorAirLps);
        Assert.Equal(1000, room.SupplyLps);
        Assert.True(room.SupplyTerminals >= 6, $"{room.SupplyTerminals} diffusers for 1000 L/s at 180 L/s each");
        Assert.True(room.ReturnTerminals > 0);
        Assert.Equal(1, room.Units);
    }

    [Fact]
    public void TheDesignBasis_Drives_SpaceTypes_Terminals_ReturnAir_AndDucts()
    {
        var room = Room("301", "Laboratory", 20000, 10000);
        var catalog = Catalog(room);
        var lab = new RoomTypeRule("Laboratory", ["laboratory"], true, 5, 0.9, 25, 8, 0, "Project rule", 15, 30);
        var basis = DesignBasisDocument.Default with
        {
            SpaceTypes = [lab, .. DesignBasisDocument.Default.SpaceTypes],
            System = DesignBasisDocument.Default.System with { SupplyTerminalLps = 300, ReturnAirPercent = 50 },
            Ducts = DesignBasisDocument.Default.Ducts with { FrictionPaPerM = 0.5, MaxDuctHeightMm = 300 },
        };
        Assert.Empty(basis.Validate());

        var result = HvacDesigner.Design([room], catalog.Levels, basis.Apply(Settings(catalog)));
        var design = Assert.Single(result.Rooms);

        // 200 m², 50 people: 5 × 50 + 0.9 × 200 = 430 L/s outdoor air; supply 8 L/s·m² = 1600 L/s over 300 L/s diffusers.
        Assert.Equal("Laboratory", design.RoomType);
        Assert.Equal(430, design.OutdoorAirLps);
        Assert.Equal(1600, design.SupplyLps);
        Assert.InRange(design.SupplyTerminals, 6, 9);
        Assert.Equal((int)Math.Ceiling(1600 * 0.5 / 250), design.ReturnTerminals);
        var ducts = result.Levels.Single().Items.Where(i => i.Kind == BuildElementKind.Duct).ToList();
        Assert.All(ducts, d => Assert.True(d.HeightMm <= 300));
        Assert.Contains(ducts, d => d.WidthMm == DuctSizer.Size(1600, 0.5, 7.5, 300).WidthMm);
    }

    [Fact]
    public void WithACompleteBasis_SupplyAirFollowsTheRoomsCoolingLoad()
    {
        var room = Room("301", "Office", 20000, 10000) with { Exposures = [new CatalogExposure(270, 70, 28)] };
        var catalog = Catalog(room);
        var basis = CoolingLoadTests.CompleteBasis();

        var design = Assert.Single(HvacDesigner.Design([room], catalog.Levels, basis.Apply(Settings(catalog))).Rooms);
        var load = Assert.IsType<RoomLoad>(design.Load);

        Assert.Equal(Math.Round(Math.Max(85, load.SupplyLps(24, 13))), design.SupplyLps);
        Assert.True(load.GlassSolarW > 0 && load.RoofW > 0, "west glass and the roof (no room above) carry load");
        Assert.NotNull(design.CoilLoadKw);

        // Without exterior walls reported, the per-m² rate is used and the room says nothing about loads.
        var plain = Assert.Single(HvacDesigner.Design([Room("301", "Office", 20000, 10000)], catalog.Levels, basis.Apply(Settings(catalog))).Rooms);
        Assert.Null(plain.Load);
        Assert.Equal(1000, plain.SupplyLps);
    }

    [Fact]
    public void Terminals_StayInsideTheRoom_AwayFromTheWalls_EvenWhenTheRoomIsRotated()
    {
        var result = Design(Room("1", "Office", 15000, 9000, x: 50000, y: -20000, angleDegrees: 30));
        var terminals = result.Levels.Single().Items.Where(i => i.Kind == BuildElementKind.AirTerminal).ToList();

        Assert.NotEmpty(terminals);
        foreach (var t in terminals)
        {
            // Back into the room's frame.
            var a = -30 * Math.PI / 180;
            var u = ((t.X - 50000) * Math.Cos(a)) - ((t.Y + 20000) * Math.Sin(a));
            var v = ((t.X - 50000) * Math.Sin(a)) + ((t.Y + 20000) * Math.Cos(a));
            Assert.InRange(u, 300, 14700);
            Assert.InRange(v, 300, 8700);
            Assert.Equal(30, t.RotationDegrees, 3);
        }
    }

    [Fact]
    public void Ducts_RunAboveTheCeiling_SizedFromTheirAir_TrunkNoSmallerThanBranches()
    {
        var level = Design(Room("1", "Office", 20000, 10000)).Levels.Single();
        var supply = level.Items.Where(i => i.Kind == BuildElementKind.Duct && i.SystemTypeName == "Supply Air").ToList();

        Assert.NotEmpty(supply);
        Assert.All(supply, d => Assert.True(d.OffsetMm > 2700, "above the ceiling"));
        Assert.All(supply, d => Assert.True(d.X == d.X2 || d.Y == d.Y2, "parallel to the walls"));
        // Equal friction: every piece at or under 0.8 Pa/m and its velocity limit; the trunk at the unit carries all the air.
        Assert.All(supply, d => Assert.True(d.WidthMm >= d.HeightMm));
        var first = DuctSizer.Size(1000, 0.8, 7.5, 400);
        Assert.Contains(supply, d => d.WidthMm == first.WidthMm && d.HeightMm == first.HeightMm);
        Assert.Contains(level.Items, i => i.Kind == BuildElementKind.Duct && i.SystemTypeName == "Return Air" && i.OffsetMm > supply[0].OffsetMm);
    }

    [Fact]
    public void Exhaust_Rooms_GetExhaustGrilles_AndNotServed_RoomsGetNothing()
    {
        var result = Design(Room("P1", "Parking Garage", 30000, 20000), Room("S1", "Stair", 3000, 6000));

        var parking = result.Rooms.Single(r => r.Number == "P1");
        Assert.Equal(Math.Round(3.7 * 600), parking.ExhaustLps);
        Assert.True(parking.ExhaustTerminals > 0);
        Assert.Equal(0, parking.Units);
        var stair = result.Rooms.Single(r => r.Number == "S1");
        Assert.Equal(0, stair.SupplyTerminals + stair.ExhaustTerminals + stair.Units);
        Assert.All(result.Levels.Single().Items.Where(i => i.Kind == BuildElementKind.AirTerminal), t => Assert.Equal("M_Exhaust Grill", t.FamilyName));
    }

    [Fact]
    public void A_TinySuppliedRoom_GetsNoUnitOfItsOwn_ButATinyExhaustRoomIsStillExhausted()
    {
        var result = Design(Room("P4", "Storage", 2500, 2000), Room("P2", "Machine RM", 2500, 2000));

        var storage = result.Rooms.Single(r => r.Number == "P4");
        Assert.Equal(0, storage.Units + storage.SupplyTerminals);
        Assert.Contains("no unit of its own", storage.Note, StringComparison.Ordinal);
        Assert.True(result.Rooms.Single(r => r.Number == "P2").ExhaustTerminals > 0);
    }

    [Fact]
    public void A_LargeRoom_IsSplit_IntoUnitsTheFamilyCanHandle()
    {
        // 1500 m² retail at 6 L/s·m² = 9000 L/s; the largest unit ("10" → 1888 L/s) needs five of them.
        var room = Assert.Single(Design(Room("1", "Retail", 50000, 30000)).Rooms);

        Assert.Equal(9000, room.SupplyLps);
        Assert.Equal(5, room.Units);
    }

    [Fact]
    public void Levels_AreGrouped_AndLinkedLevelsMissingFromTheModel_CarryTheirElevation()
    {
        var result = Design(Room("1", "Office", 10000, 8000), Room("2", "Office", 10000, 8000, level: 4000));

        Assert.Equal(2, result.Levels.Count);
        Assert.Equal(("Level 1", 0.0), (result.Levels[0].LevelName, result.Levels[0].ElevationMm));
        Assert.Equal(("Level 2", 4000.0), (result.Levels[1].LevelName, result.Levels[1].ElevationMm));
        Assert.All(result.Levels, l => Assert.Equal(Enumerable.Range(1, l.Items.Count), l.Items.Select(i => i.Sequence)));
    }

    [Fact]
    public void A_ModelWithoutTheNeededFamilies_IsToldWhatToLoad()
    {
        var catalog = Catalog() with { FamilyTypes = [], DuctTypes = [] };

        var (settings, missing) = DesignRules.FromCatalog(catalog);

        Assert.Null(settings);
        Assert.Contains("supply air terminal", missing, StringComparison.Ordinal);
        Assert.Contains("rectangular duct type", missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("05", 944)]
    [InlineData("10", 1888)]
    [InlineData("Large", 0)]
    public void EquipmentCapacity_IsReadFromTheTypeNameAsNominalTons(string type, double expected) =>
        Assert.Equal(expected, DesignRules.NominalCapacityLps(type));
}
