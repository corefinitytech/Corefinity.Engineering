using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;

using CSMath;

namespace Corefinity.SampleGenerator;

/// <summary>
/// A synthetic level-1 HVAC plan (millimetres) for the HVAC builder demonstration (D-030): an AHU, an HRU and two
/// FCUs as blocks on M-EQPM, supply diffusers and return grilles as blocks, supply and return duct centrelines as
/// lines and polylines, tags as block attributes (AHU, HRU) and as nearby texts (FCUs), and a wall outline that the
/// builder ignores. Invented for the demonstration; nothing comes from a customer drawing.
/// </summary>
internal static class HvacDrawing
{
    public static void Write(string path)
    {
        var doc = new CadDocument();
        doc.Header.InsUnits = UnitsType.Millimeters;
        var layers = new Dictionary<string, Layer>(StringComparer.Ordinal);
        Layer L(string name, short color)
        {
            if (!layers.TryGetValue(name, out var layer))
            {
                layer = new Layer(name) { Color = new Color(color) };
                doc.Layers.Add(layer);
                layers[name] = layer;
            }

            return layer;
        }

        var ahu = Box(doc, "AHU", 3000, 1500, withTag: true);
        var hru = Box(doc, "HRU", 2000, 1000, withTag: true);
        var fcu = Box(doc, "FCU", 1200, 600, withTag: false);
        var supply = Box(doc, "SUPPLY DIFFUSER 600x600", 600, 600, withTag: false);
        var grille = Box(doc, "RETURN GRILLE 600x300", 600, 300, withTag: false);

        // walls: a 30 m x 20 m outline
        var wall = new LwPolyline { IsClosed = true, Layer = L("A-WALL", 8) };
        foreach (var (x, y) in new[] { (0.0, 0.0), (30000.0, 0.0), (30000.0, 20000.0), (0.0, 20000.0) })
        {
            wall.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
        }

        doc.Entities.Add(wall);

        Place(doc, ahu, L("M-EQPM", 4), 3000, 10000, 0, "AHU-01");
        Place(doc, hru, L("M-EQPM", 4), 3000, 3000, 0, "HRU-01");
        Place(doc, fcu, L("M-EQPM", 4), 26440, 4000, 270, null);
        Place(doc, fcu, L("M-EQPM", 4), 27000, 16000, 90, null);
        doc.Entities.Add(new TextEntity { Value = "FCU-01", InsertPoint = new XYZ(27600, 4800, 0), Height = 250, Layer = L("M-TAG", 2) });
        doc.Entities.Add(new TextEntity { Value = "FCU-02", InsertPoint = new XYZ(27600, 16800, 0), Height = 250, Layer = L("M-TAG", 2) });

        // supply: a main from the AHU east along y = 10000, branches north and south to diffusers
        var supplyLayer = L("M-DUCT-SUPPLY", 5);
        doc.Entities.Add(new Line(new XYZ(4500, 10000, 0), new XYZ(23000, 10000, 0)) { Layer = supplyLayer });
        foreach (var x in new[] { 8000.0, 13000, 18000, 23000 })
        {
            doc.Entities.Add(new Line(new XYZ(x, 10000, 0), new XYZ(x, 14000, 0)) { Layer = supplyLayer });
            doc.Entities.Add(new Line(new XYZ(x, 10000, 0), new XYZ(x, 6000, 0)) { Layer = supplyLayer });
            Place(doc, supply, L("M-DIFF-SUPPLY", 5), x, 14000, 0, null);
            Place(doc, supply, L("M-DIFF-SUPPLY", 5), x, 6000, 0, null);
        }

        // the main carries on east and splits north and south to the two FCUs, ending in line with their inlets
        doc.Entities.Add(new Line(new XYZ(23000, 10000, 0), new XYZ(26720, 10000, 0)) { Layer = supplyLayer });
        doc.Entities.Add(new Line(new XYZ(26720, 10000, 0), new XYZ(26720, 14000, 0)) { Layer = supplyLayer });
        doc.Entities.Add(new Line(new XYZ(26720, 10000, 0), new XYZ(26720, 6000, 0)) { Layer = supplyLayer });

        // the HRU supplies the south-west zone and takes its return from a grille to its south
        doc.Entities.Add(new Line(new XYZ(4500, 3000, 0), new XYZ(10500, 3000, 0)) { Layer = supplyLayer });
        Place(doc, supply, L("M-DIFF-SUPPLY", 5), 10500, 3000, 0, null);

        // return: one polyline from the grilles back to the AHU
        var returnLayer = L("M-DUCT-RETURN", 1);
        var back = new LwPolyline { Layer = returnLayer };
        foreach (var (x, y) in new[] { (20500.0, 17000.0), (2500.0, 17000.0), (2500.0, 10750.0) })
        {
            back.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
        }

        doc.Entities.Add(back);
        doc.Entities.Add(new Line(new XYZ(10500, 1000, 0), new XYZ(4000, 1000, 0)) { Layer = returnLayer });
        Place(doc, grille, L("M-GRILLE-RETURN", 1), 10500, 1000, 0, null);
        foreach (var x in new[] { 10500.0, 15500, 20500 })
        {
            Place(doc, grille, L("M-GRILLE-RETURN", 1), x, 17000, 0, null);
        }

        using var writer = new DwgWriter(path, doc);
        writer.Write();
    }

    /// <summary>A rectangle block centred on its base point, with a TAG attribute when asked.</summary>
    private static BlockRecord Box(CadDocument doc, string name, double width, double depth, bool withTag)
    {
        var block = new BlockRecord(name);
        var outline = new LwPolyline { IsClosed = true };
        foreach (var (x, y) in new[] { (-width / 2, -depth / 2), (width / 2, -depth / 2), (width / 2, depth / 2), (-width / 2, depth / 2) })
        {
            outline.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
        }

        block.Entities.Add(outline);
        block.Entities.Add(new Line(new XYZ(-width / 2, -depth / 2, 0), new XYZ(width / 2, depth / 2, 0)));
        if (withTag)
        {
            block.Entities.Add(new AttributeDefinition { Tag = "TAG", Prompt = "Tag", Value = string.Empty, Height = 250, InsertPoint = new XYZ(-width / 2, (depth / 2) + 100, 0) });
        }

        doc.BlockRecords.Add(block);
        return block;
    }

    private static void Place(CadDocument doc, BlockRecord block, Layer layer, double x, double y, double degrees, string? tag)
    {
        var insert = new Insert(block) { InsertPoint = new XYZ(x, y, 0), Rotation = degrees * Math.PI / 180, Layer = layer };
        if (tag is not null)
        {
            foreach (var attribute in insert.Attributes.Where(a => a.Tag == "TAG"))
            {
                attribute.Value = tag;
            }
        }

        doc.Entities.Add(insert);
    }
}
