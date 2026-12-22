using Corefinity.Application.HvacDesign;
using Corefinity.Contracts.Cad;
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
        return new CatalogRoom("host", number, number, name, level == 0 ? "Level 1" : "Level 2", level, w * d / 1e6, 4500, ceiling, [P(0, 0), P(w, 0), P(w, d), P(0, d)]);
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
    public void A_StairCoreOnItsOwnLevelJustAboveTheFloor_IsDesignedWithThatStorey()
    {
        var core = Room("C1", "Corridor", 6000, 2400, x: 0, y: -2400) with { LevelName = "Level 1 core", LevelElevationMm = 20, HeightMm = 4480, CeilingMm = 2680 };
        var result = Design(Room("1", "Office", 10000, 8000), core);

        Assert.Single(result.Levels);
        var corridor = result.Rooms.Single(r => r.Name == "Corridor");
        Assert.Equal("Level 1", corridor.LevelName);
        Assert.Contains(result.Notes, n => n.Contains("as one storey", StringComparison.Ordinal));
    }

    [Fact]
    public void An_LShapedRoomTooSmallForTheGrid_GetsItsTerminalInsideIt()
    {
        // An L of two 1 m wide legs: its centroid lies outside it.
        List<CadPoint> outline = [new(0, 0), new(3000, 0), new(3000, 1000), new(1000, 1000), new(1000, 3000), new(0, 3000)];
        var p = HvacDesigner.Deepest(outline);
        Assert.True(HvacDesigner.Inside(outline, p, 400), $"{p.X},{p.Y}");
    }

    [Fact]
    public void A_RoomNoSpaceTypeMatches_IsDesignedAsAnOffice_AndTheCheckSaysSo()
    {
        var result = Design(Room("1", "Office", 10000, 8000), Room("2", "Büro", 10000, 8000, x: 12000));
        Assert.Equal(DesignRules.Unmatched.Name, result.Rooms.Single(r => r.Name == "Büro").RoomType);
        var check = result.Checks.Single(c => c.Check.StartsWith("Every room has a space type", StringComparison.Ordinal));
        Assert.Equal(CheckOutcome.Fail, check.Outcome);
        Assert.Contains("1 of 2", check.Detail, StringComparison.Ordinal);
        Assert.Contains("Büro", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("Office,", check.Detail, StringComparison.Ordinal);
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
    [Fact]
    public void Zoned_RoomsShareOneUnitInThePlantRoom_WithConnectedSupplyAndReturnMains()
    {
        CatalogRoom[] rooms =
        [
            Room("C1", "Corridor", 30000, 2400),
            Room("101", "Office", 7000, 6000, 0, 2400),
            Room("102", "Office", 7000, 6000, 7500, 2400),
            Room("103", "Office", 7000, 6000, 15000, 2400),
            Room("104", "Office", 7000, 6000, 22500, 2400),
            Room("M1", "Mechanical Room", 5000, 6000, 30000, 0),
        ];
        var catalog = Catalog(rooms);
        var settings = Settings(catalog) with { Zoned = true };

        var result = HvacDesigner.Design(rooms, catalog.Levels, settings);

        var items = Assert.Single(result.Levels).Items;
        var unit = Assert.Single(items, i => i.Kind == BuildElementKind.Equipment);
        Assert.Equal("AHU-Level1-1", unit.Tag);
        Assert.InRange(unit.X, 30000, 35000);
        Assert.InRange(unit.Y, 0, 6000);
        Assert.All(result.Rooms.Where(r => r.Name is "Office" or "Corridor"), r =>
        {
            Assert.Equal("AHU-Level1-1", r.ServedBy);
            Assert.Equal(0, r.Units);
        });
        Assert.Equal(1, Components(items, "Supply Air"));
        Assert.Equal(1, Components(items, "Return Air"));
        Assert.Contains(result.Notes, n => n.Contains("zoned", StringComparison.Ordinal));
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Standard.StartsWith("ASHRAE 62.1 §6.2.2", StringComparison.Ordinal)).Outcome);
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Check.StartsWith("Equal friction", StringComparison.Ordinal)).Outcome);
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Check.StartsWith("Each unit carries", StringComparison.Ordinal)).Outcome);
        Assert.Contains(result.Checks, c => c.Outcome == CheckOutcome.NotChecked && c.Check.Contains("beams", StringComparison.Ordinal));

        // A piece joined at both ends is longer than its width, or the fittings on it cannot be built.
        var ducts = items.Where(i => i.Kind == BuildElementKind.Duct).ToList();
        bool Touches(BuildItem d, double x, double y) => ducts.Any(o => o != d && Math.Abs(o.OffsetMm - d.OffsetMm) < 1 && (Near(o.X, o.Y, x, y) || Near(o.X2!.Value, o.Y2!.Value, x, y)));
        Assert.All(ducts.Where(d => Touches(d, d.X, d.Y) && Touches(d, d.X2!.Value, d.Y2!.Value)), d =>
            Assert.True(Math.Sqrt(Math.Pow(d.X2!.Value - d.X, 2) + Math.Pow(d.Y2!.Value - d.Y, 2)) >= d.WidthMm!.Value, $"{d.Source}: piece ({d.X:0},{d.Y:0})-({d.X2:0},{d.Y2:0}) w {d.WidthMm} shorter than its width"));
    }

    [Fact]
    public void Zoned_ResidentialUnitsKeepAUnitOfTheirOwn()
    {
        CatalogRoom[] rooms = [Room("201", "Apartment", 9000, 7000), Room("202", "Office", 9000, 7000, 9500)];
        var catalog = Catalog(rooms);

        var result = HvacDesigner.Design(rooms, catalog.Levels, Settings(catalog) with { Zoned = true });

        Assert.Equal(1, result.Rooms.Single(r => r.Number == "201").Units);
        Assert.Null(result.Rooms.Single(r => r.Number == "201").ServedBy);
        Assert.Equal("AHU-Level1-1", result.Rooms.Single(r => r.Number == "202").ServedBy);
    }

    /// <summary>Duct runs of a system joined end to end (within 1 mm): 1 means every duct of it is one network.</summary>
    [Fact]
    public void Beams_LimitTheDuctDepth_AndTheDesignPassesTheClashCheck()
    {
        CatalogRoom[] rooms =
        [
            Room("C1", "Corridor", 30000, 2400) with { HeightMm = 4500 },
            Room("101", "Office", 7000, 6000, 0, 2400) with { HeightMm = 4500 },
            Room("102", "Office", 7000, 6000, 7500, 2400) with { HeightMm = 4500 },
            Room("M1", "Mechanical Room", 5000, 6000, 30000, 0) with { HeightMm = 4500 },
        ];
        var catalog = Catalog(rooms);
        var settings = Settings(catalog) with { Zoned = true };

        // Beams every 7.5 m across the building, soffit 3600 mm: 3600 - 50 - 2700 - 350 - 100 = 400 mm for two layers.
        CatalogBeam[] beams = [.. Enumerable.Range(0, 5).Select(i => new CatalogBeam("Structure", (i * 7500) + 3700, -500, (i * 7500) + 3700, 9000, 3600, 4200, 300))];
        var result = HvacDesigner.Design(rooms, catalog.Levels, settings, beams);

        var ducts = Assert.Single(result.Levels).Items.Where(i => i.Kind == BuildElementKind.Duct).ToList();
        Assert.All(ducts, d => Assert.True(d.HeightMm <= 200, $"{d.Source}: {d.HeightMm} mm deep"));
        Assert.Contains(result.Levels[0].Notes, n => n.Contains("beams", StringComparison.Ordinal));
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Check == "Ducts below the beams").Outcome);
    }

    [Fact]
    public void BeamsTooLowForAnyDuct_KeepTheDesignSize_AndTheClashIsReported_NotHiddenInUndersizedDucts()
    {
        CatalogRoom[] rooms =
        [
            Room("C1", "Corridor", 30000, 2400) with { HeightMm = 4500 },
            Room("101", "Office", 7000, 6000, 0, 2400) with { HeightMm = 4500 },
            Room("102", "Office", 7000, 6000, 7500, 2400) with { HeightMm = 4500 },
            Room("M1", "Mechanical Room", 5000, 6000, 30000, 0) with { HeightMm = 4500 },
        ];
        var catalog = Catalog(rooms);
        var settings = Settings(catalog) with { Zoned = true };

        // Soffit 2900 mm over a 2700 mm ceiling (no lower ceiling is assumed: the model gives one): no room for ducts.
        CatalogBeam[] beams = [.. Enumerable.Range(0, 5).Select(i => new CatalogBeam("Structure", (i * 7500) + 3700, -500, (i * 7500) + 3700, 9000, 2900, 3500, 300))];
        var result = HvacDesigner.Design(rooms, catalog.Levels, settings, beams);

        Assert.Contains(result.Levels[0].Notes, n => n.Contains("keep their design size", StringComparison.Ordinal));
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Check.StartsWith("Equal friction", StringComparison.Ordinal)).Outcome);
        Assert.Equal(CheckOutcome.Fail, result.Checks.Single(c => c.Check == "Ducts below the beams").Outcome);
    }

    [Fact]
    public void TwoStoreys_GetOutdoorAirAndExhaustRisers_ToTheRoof_SizedForTheLevelsTheyServe()
    {
        CatalogRoom Floor(string n, string name, double w, double d, double x, double y, double level) => Room(n, name, w, d, x, y, level: level);
        CatalogRoom[] Storey(double level, string p) =>
        [
            Floor($"{p}C", "Corridor", 30000, 2400, 0, 0, level),
            Floor($"{p}01", "Office", 7000, 6000, 0, 2400, level),
            Floor($"{p}02", "Office", 7000, 6000, 7500, 2400, level),
            Floor($"{p}03", "Toilet", 4000, 4000, 15000, 2400, level),
            Floor($"{p}M", "Mechanical Room", 5000, 6000, 30000, 0, level),
            Floor($"{p}S", "Stair", 4000, 6000, 20000, 2400, level),
        ];
        CatalogRoom[] rooms = [.. Storey(0, "1"), .. Storey(4500, "2")];
        var catalog = Catalog(rooms);
        var result = HvacDesigner.Design(rooms, catalog.Levels, Settings(catalog) with { Zoned = true });

        Assert.Equal(2, result.Levels.Count);
        var risers = result.Levels.SelectMany(l => l.Items.Where(i => i.TopOffsetMm is not null).Select(i => (Level: l, Riser: i))).ToList();
        var outdoor = risers.Where(r => r.Riser.Source.Contains("Outdoor air riser", StringComparison.Ordinal)).ToList();
        var exhaust = risers.Where(r => r.Riser.Source.Contains("Exhaust riser", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, outdoor.Count);
        Assert.Equal(2, exhaust.Count);
        // One stack: every piece at the same point, each rising past the next level.
        Assert.Single(outdoor.Select(r => (r.Riser.X, r.Riser.Y)).Distinct());
        Assert.All(risers, r => Assert.True(r.Riser.TopOffsetMm > 4500, "up past the floor above or the roof"));
        // The piece above level 2 carries both levels' air, so it is no smaller.
        Assert.True(outdoor[1].Riser.WidthMm * outdoor[1].Riser.HeightMm >= outdoor[0].Riser.WidthMm * outdoor[0].Riser.HeightMm);
        var top = result.Levels[^1].Items;
        Assert.Contains(top, i => i.Kind == BuildElementKind.Equipment && i.Tag == "FAHU-1");
        Assert.All(result.Levels, l => Assert.Contains(l.Items, i => i.Source.Contains("outdoor air from the riser", StringComparison.Ordinal)));
        Assert.All(result.Levels, l => Assert.Contains(l.Items, i => i.Source.Contains("exhaust to the riser", StringComparison.Ordinal)));
        Assert.Contains(result.Notes, n => n.Contains("beside", StringComparison.Ordinal) && n.Contains("Stair", StringComparison.Ordinal));
        // Each level's toilet exhaust, its main and the riser are one connected system.
        Assert.All(result.Levels, l => Assert.Equal(1, Components(l.Items, "Exhaust Air")));
        Assert.Equal(CheckOutcome.Pass, result.Checks.Single(c => c.Check.StartsWith("Equal friction", StringComparison.Ordinal)).Outcome);
    }

    [Fact]
    public void WithoutBeams_TheClashCheckSaysItWasNotChecked()
    {
        var result = Design(Room("101", "Office", 7000, 6000));
        Assert.Equal(CheckOutcome.NotChecked, result.Checks.Single(c => c.Check == "Ducts below the beams").Outcome);
    }

    private static bool Near(double x1, double y1, double x2, double y2) => Math.Abs(x1 - x2) < 1 && Math.Abs(y1 - y2) < 1;

    private static int Components(IReadOnlyList<BuildItem> items, string system)
    {
        var ducts = items.Where(i => i.Kind == BuildElementKind.Duct && i.SystemTypeName == system).ToList();
        var parent = Enumerable.Range(0, ducts.Count).ToArray();
        int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);
        static (double, double)[] Ends(BuildItem d) => [(d.X, d.Y), (d.X2!.Value, d.Y2!.Value)];
        for (var a = 0; a < ducts.Count; a++)
        {
            for (var b = a + 1; b < ducts.Count; b++)
            {
                if (Math.Abs(ducts[a].OffsetMm - ducts[b].OffsetMm) < 1
                    && Ends(ducts[a]).Any(p => Ends(ducts[b]).Any(q => Math.Abs(p.Item1 - q.Item1) < 1 && Math.Abs(p.Item2 - q.Item2) < 1)))
                {
                    parent[Find(a)] = Find(b);
                }
            }
        }

        return Enumerable.Range(0, ducts.Count).Select(Find).Distinct().Count();
    }
}
