using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Structure;

using Corefinity.Contracts.Revit;
using Corefinity.Revit.Addin.Logging;
using Corefinity.Revit.Addin.Operations;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Creates the elements of an engineer-approved build package (D-030). API thread only.
/// 1. Every item is checked first (level, family type, duct type, duct system); if any check fails, nothing changes.
/// 2. One transaction creates everything. An item Revit refuses is rolled back on its own (sub-transaction) and
///    reported; if no item could be created, the whole transaction is rolled back.
/// 3. Ducts that meet end to end, or where a branch starts, are joined with the duct type's elbows, tees and crosses;
///    a terminal with an open duct end right above it gets a vertical drop and an elbow; a unit with a duct end of its
///    system within 3 m is routed to it with straight pieces and elbows.
/// 4. Read back: an item is built only if its element exists afterwards (and carries its Mark when one was given).
/// </summary>
internal static class BuildExecutor
{
    public const string TransactionName = "Corefinity: build from drawing";

    /// <summary>Duct ends closer than this (feet, about 5 mm) meet.</summary>
    private const double JoinTolerance = 5 / 304.8;

    /// <summary>A duct end this close in plan (feet, about 50 mm) above a terminal is the terminal's duct.</summary>
    private const double ConnectTolerance = 50 / 304.8;

    public static (PackageOutcome Outcome, string Message, IReadOnlyList<BuildItemResult> Results) Execute(Document document, BuildPackage package)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(package);

        // 1. Preconditions.
        var level = new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => string.Equals(l.Name, package.LevelName, StringComparison.Ordinal));
        if (level is null && package.LevelElevationMm is null)
        {
            var names = new FilteredElementCollector(document).OfClass(typeof(Level)).Select(l => l.Name).Take(20);
            return Reject(package, $"The model has no level '{package.LevelName}'. Levels: {string.Join(", ", names)}.");
        }

        var symbols = CatalogReader.Symbols(document, BuiltInCategory.OST_MechanicalEquipment).Select(s => (Kind: BuildItemKind.Equipment, Symbol: s))
            .Concat(CatalogReader.Symbols(document, BuiltInCategory.OST_DuctTerminal).Select(s => (Kind: BuildItemKind.AirTerminal, Symbol: s)))
            .ToList();
        var ductTypes = new FilteredElementCollector(document).OfClass(typeof(DuctType)).Cast<DuctType>().ToList();
        var systemTypes = new FilteredElementCollector(document).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>().ToList();

        var plans = new List<Planned>();
        var problems = new List<(Guid ItemId, string Reason)>();
        foreach (var item in package.Items)
        {
            if (item.Kind == BuildItemKind.Duct)
            {
                // Revit's default duct types share names across shapes ("Mitered Elbows / Taps" is both rectangular and
                // oval), so the shape the rule asks for decides: a diameter means round, width and height rectangular.
                var wanted = item.DiameterMm is null ? ConnectorProfileType.Rectangular : ConnectorProfileType.Round;
                var ductType = ductTypes.Where(d => string.Equals(d.Name, item.TypeName, StringComparison.Ordinal))
                    .OrderBy(d => d.Shape == wanted ? 0 : 1).FirstOrDefault();
                var systemType = systemTypes.FirstOrDefault(s => string.Equals(s.Name, item.SystemTypeName, StringComparison.Ordinal));
                if (ductType is null)
                {
                    problems.Add((item.ItemId, $"No duct type '{item.TypeName}'. Duct types: {string.Join(", ", ductTypes.Select(d => $"{d.Name} ({d.Shape})").Take(15))}."));
                }
                else if (systemType is null)
                {
                    problems.Add((item.ItemId, $"No duct system type '{item.SystemTypeName}'. Systems: {string.Join(", ", systemTypes.Select(s => s.Name).Take(15))}."));
                }
                else if (item.X2 is null || item.Y2 is null)
                {
                    problems.Add((item.ItemId, "A duct needs an end point."));
                }
                else if (item.DiameterMm is null && ductType.Shape == ConnectorProfileType.Round)
                {
                    problems.Add((item.ItemId, $"'{ductType.Name}' is round; the rule gives a width and height."));
                }
                else if (item.DiameterMm is not null && ductType.Shape != ConnectorProfileType.Round)
                {
                    problems.Add((item.ItemId, $"'{ductType.Name}' is {ductType.Shape}; the rule gives a diameter."));
                }
                else
                {
                    plans.Add(new Planned(item, null, ductType, systemType));
                }

                continue;
            }

            var symbol = symbols.FirstOrDefault(s => s.Kind == item.Kind
                && string.Equals(s.Symbol.FamilyName, item.FamilyName, StringComparison.Ordinal)
                && string.Equals(s.Symbol.Name, item.TypeName, StringComparison.Ordinal)).Symbol;
            if (symbol is null)
            {
                var category = item.Kind == BuildItemKind.Equipment ? CatalogReader.MechanicalEquipment : CatalogReader.AirTerminals;
                var available = symbols.Where(s => s.Kind == item.Kind).Select(s => $"{s.Symbol.FamilyName} : {s.Symbol.Name}").Take(15).ToList();
                problems.Add((item.ItemId, $"No loaded {category} type '{item.FamilyName} : {item.TypeName}'. Load the family first. Loaded: {(available.Count == 0 ? "none" : string.Join(", ", available))}."));
                continue;
            }

            var placement = symbol.Family?.FamilyPlacementType ?? FamilyPlacementType.Invalid;
            if (placement is not (FamilyPlacementType.OneLevelBased or FamilyPlacementType.WorkPlaneBased or FamilyPlacementType.OneLevelBasedHosted))
            {
                problems.Add((item.ItemId, $"'{item.FamilyName}' is placed {placement}; the builder places level- and work-plane-based families only."));
                continue;
            }

            plans.Add(new Planned(item, symbol, null, null));
        }

        if (problems.Count > 0)
        {
            var reasons = problems.Select(p => p.Reason).Distinct(StringComparer.Ordinal).ToList();
            var message = $"Preconditions failed for {problems.Count} item(s); the model was not changed. {string.Join(" ", reasons.Take(5))}";
            AddinLog.Warning(message);
            var byId = problems.ToDictionary(p => p.ItemId, p => p.Reason);
            return (PackageOutcome.Rejected, Truncate(message, 8000),
                [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, Truncate(byId.TryGetValue(i.ItemId, out var reason) ? reason : "Not attempted: another item failed its check.", 2000)))]);
        }

        // 2. One transaction for the elements, then one per equipment connection, grouped so Undo removes the build.
        using var group = new TransactionGroup(document, TransactionName);
        group.Start();
        if (level is null)
        {
            // The plan names a level the model does not have yet (a design from a linked building): make it at the
            // linked level's elevation, inside the group so Undo removes it with the build.
            level = CreateLevel(document, package.LevelName, package.LevelElevationMm!.Value);
            if (level is null)
            {
                return Fail(package, $"Revit did not create level '{package.LevelName}'; the model was not changed.");
            }
        }

        var failures = new OperationExecutor.FailureCollector();
        var created = new Dictionary<Guid, ElementId>();
        var itemErrors = new Dictionary<Guid, string>();
        var fittingNote = string.Empty;
        List<ElementId> equipmentIds;
        List<ElementId> terminalIds;
        List<ElementId> ductIds;
        using (var transaction = new Transaction(document, "Corefinity: build elements"))
        {
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(failures);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);
            if (transaction.Start() != TransactionStatus.Started)
            {
                return Fail(package, "Revit did not start the transaction; the model was not changed.");
            }

            foreach (var plan in plans.Where(p => p.Symbol is not null).Select(p => p.Symbol!).Distinct(new ElementIdComparer()).Where(s => !s.IsActive))
            {
                plan.Activate();
            }

            document.Regenerate();
            foreach (var plan in plans)
            {
                using var sub = new SubTransaction(document);
                sub.Start();
                try
                {
                    var id = plan.Symbol is not null ? PlaceInstance(document, level, plan.Symbol, plan.Item) : PlaceDuct(document, level, plan.DuctType!, plan.SystemType!, plan.Item);
                    sub.Commit();
                    created[plan.Item.ItemId] = id;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    sub.RollBack();
                    itemErrors[plan.Item.ItemId] = $"Revit refused it: {ex.Message}";
                }
                catch (InvalidOperationException ex)
                {
                    sub.RollBack();
                    itemErrors[plan.Item.ItemId] = ex.Message;
                }
            }

            if (created.Count == 0)
            {
                transaction.RollBack();
                return Fail(package, $"No item could be created; the model was not changed. {string.Join(" ", itemErrors.Values.Distinct(StringComparer.Ordinal).Take(5))}", itemErrors);
            }

            document.Regenerate();
            ductIds = plans.Where(p => p.DuctType is not null && created.ContainsKey(p.Item.ItemId)).Select(p => created[p.Item.ItemId]).ToList();
            terminalIds = plans.Where(p => p.Item.Kind == BuildItemKind.AirTerminal && created.ContainsKey(p.Item.ItemId)).Select(p => created[p.Item.ItemId]).ToList();
            equipmentIds = plans.Where(p => p.Item.Kind == BuildItemKind.Equipment && created.ContainsKey(p.Item.ItemId)).Select(p => created[p.Item.ItemId]).ToList();

            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                var detail = failures.Messages.Count > 0 ? " " + string.Join(" ", failures.Messages.Distinct(StringComparer.Ordinal).Take(5)) : string.Empty;
                return Fail(package, $"The transaction ended as {status}; the model was not changed.{detail}");
            }
        }

        // A joint or route Revit rejects only when its own transaction ends, so each one is separate and the build
        // above stays whatever happens to them.
        try
        {
            fittingNote = DuctJoiner.Join(document, ductIds, JoinTolerance);
            fittingNote += TerminalConnector.Connect(document, level, terminalIds, ductIds, ConnectTolerance);
            fittingNote += EquipmentConnector.Connect(document, level, equipmentIds, ductIds);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            AddinLog.Error("Connecting terminals and equipment stopped.", ex);
            fittingNote += $" Connecting terminals and equipment stopped: {ex.Message}";
        }

        group.Assimilate();

        // 3. Read back.
        var results = new List<BuildItemResult>();
        foreach (var item in package.Items)
        {
            if (!created.TryGetValue(item.ItemId, out var id))
            {
                results.Add(new BuildItemResult(item.ItemId, false, null, Truncate(itemErrors.GetValueOrDefault(item.ItemId, "Not created."), 2000)));
                continue;
            }

            var element = document.GetElement(id);
            var mark = element?.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            if (element is null)
            {
                results.Add(new BuildItemResult(item.ItemId, false, null, "Created, but not found after the transaction."));
            }
            else if (item.Mark is not null && !string.Equals(mark, item.Mark, StringComparison.Ordinal))
            {
                results.Add(new BuildItemResult(item.ItemId, true, element.UniqueId, $"Created, but Mark reads '{mark}' instead of '{item.Mark}'."));
            }
            else
            {
                results.Add(new BuildItemResult(item.ItemId, true, element.UniqueId, $"Created (element {element.Id.Value})."));
            }
        }

        var built = results.Count(r => r.Built);
        var warnings = failures.Messages.Count > 0 ? $" Revit warnings: {string.Join(" ", failures.Messages.Distinct(StringComparer.Ordinal).Take(5))}" : string.Empty;
        var summary = $"Created {built} of {package.Items.Count} element(s) on {level.Name}.{fittingNote}{warnings}";
        AddinLog.Info(summary);
        var complete = built == package.Items.Count && results.All(r => r.Message.StartsWith("Created (", StringComparison.Ordinal));
        return (complete ? PackageOutcome.Completed : PackageOutcome.PartiallyCompleted, Truncate(summary, 8000), results);
    }

    private static Level? CreateLevel(Document document, string name, double elevationMm)
    {
        using var transaction = new Transaction(document, $"Corefinity: create level {name}");
        if (transaction.Start() != TransactionStatus.Started)
        {
            return null;
        }

        var level = Level.Create(document, UnitUtils.ConvertToInternalUnits(elevationMm, UnitTypeId.Millimeters));
        level.Name = name;
        if (transaction.Commit() != TransactionStatus.Committed)
        {
            return null;
        }

        AddinLog.Info($"Created level '{name}' at {elevationMm} mm.");
        return level;
    }

    private static ElementId PlaceInstance(Document document, Level level, FamilySymbol symbol, BuildItemSpec item)
    {
        var point = new XYZ(Feet(item.X), Feet(item.Y), level.Elevation);
        FamilyInstance instance;
        if (symbol.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased)
        {
            // A work plane at the requested height; the instance is hosted on it.
            var z = level.Elevation + Feet(item.OffsetMm);
            var view = document.ActiveView;
            var plane = document.Create.NewReferencePlane(new XYZ(0, 0, z), new XYZ(1, 0, z), new XYZ(0, 1, 0), view);
            plane.Name = $"Corefinity {item.Mark ?? item.ItemId.ToString("N")[..8]}";
            instance = document.Create.NewFamilyInstance(plane.GetReference(), new XYZ(point.X, point.Y, z), XYZ.BasisX, symbol);
        }
        else
        {
            instance = document.Create.NewFamilyInstance(point, symbol, level, StructuralType.NonStructural);
            Set(instance, BuiltInParameter.INSTANCE_ELEVATION_PARAM, Feet(item.OffsetMm));
        }

        if (Math.Abs(item.RotationDegrees) > 1e-6)
        {
            // About a vertical axis through the requested insertion point: an instance's LocationPoint is not reliable
            // before the document regenerates, and rotating about a stale one moved units across the model.
            ElementTransformUtils.RotateElement(document, instance.Id, Line.CreateBound(point, point + XYZ.BasisZ), item.RotationDegrees * Math.PI / 180);
        }

        if (item.Mark is not null)
        {
            instance.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(item.Mark);
        }

        return instance.Id;
    }

    private static ElementId PlaceDuct(Document document, Level level, DuctType ductType, MechanicalSystemType systemType, BuildItemSpec item)
    {
        var z = level.Elevation + Feet(item.OffsetMm);
        // A riser runs straight up from its offset to its top offset; Revit keeps a vertical duct's ends where given.
        var top = item.TopOffsetMm is { } t ? level.Elevation + Feet(t) : z;
        var duct = Duct.Create(document, systemType.Id, ductType.Id, level.Id, new XYZ(Feet(item.X), Feet(item.Y), z), new XYZ(Feet(item.X2!.Value), Feet(item.Y2!.Value), top));
        if (item.DiameterMm is { } diameter)
        {
            Set(duct, BuiltInParameter.RBS_CURVE_DIAMETER_PARAM, Feet(diameter));
        }
        else
        {
            Set(duct, BuiltInParameter.RBS_CURVE_WIDTH_PARAM, Feet(item.WidthMm!.Value));
            Set(duct, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM, Feet(item.HeightMm!.Value));
        }

        if (item.TopOffsetMm is null)
        {
            Set(duct, BuiltInParameter.RBS_OFFSET_PARAM, Feet(item.OffsetMm));
        }

        if (item.Mark is not null)
        {
            duct.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(item.Mark);
        }

        return duct.Id;
    }

    private static void Set(Element element, BuiltInParameter parameter, double value)
    {
        var p = element.get_Parameter(parameter);
        if (p is not null && !p.IsReadOnly)
        {
            p.Set(value);
        }
    }

    private static double Feet(double millimetres) => UnitUtils.ConvertToInternalUnits(millimetres, UnitTypeId.Millimeters);

    private static (PackageOutcome, string, IReadOnlyList<BuildItemResult>) Reject(BuildPackage package, string message)
    {
        AddinLog.Warning(message);
        return (PackageOutcome.Rejected, Truncate(message, 8000), [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, Truncate(message, 2000)))]);
    }

    private static (PackageOutcome, string, IReadOnlyList<BuildItemResult>) Fail(BuildPackage package, string message, IReadOnlyDictionary<Guid, string>? reasons = null)
    {
        AddinLog.Warning(message);
        return (PackageOutcome.Failed, Truncate(message, 8000),
            [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, Truncate(reasons?.GetValueOrDefault(i.ItemId) ?? message, 2000)))]);
    }

    private static string Truncate(string text, int max) => text.Length > max ? text[..max] : text;

    private sealed record Planned(BuildItemSpec Item, FamilySymbol? Symbol, DuctType? DuctType, MechanicalSystemType? SystemType);

    private sealed class ElementIdComparer : IEqualityComparer<FamilySymbol>
    {
        public bool Equals(FamilySymbol? x, FamilySymbol? y) => x?.Id == y?.Id;

        public int GetHashCode(FamilySymbol obj) => obj.Id.GetHashCode();
    }
}
