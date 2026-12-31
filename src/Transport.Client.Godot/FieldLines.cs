using Godot;
using System.Linq;
using Transport.Simulation;
using Transport.World;

// Tells the ground where the fields of the city are and what becomes of them, see CityFields.cs. The shader draws the lines, see
// fielded in ground.gdshader. It finds the sides between fields as it does for regions.
internal static class FieldLines
{
    // What the shader knows about a field. Those of the district that grows now stand out.
    private enum Use { None, City, Checkpoint, Growing, Park }
    private const int Pitch = 20;
    private static (CityFields? Fields, int Own, int Next) known;
    // The fields of the city and all cells beside them. Only these are drawn.
    private static int[] cells = [];

    public static void Display(CityState? now, CityFields? all)
    {
        if (now is not { } city || all is not { } fields)
        {
            if (known.Fields != null) Ink.FieldFrame(Vector3.Zero);
            known = default;
            return;
        }
        var state = (fields, City.FieldsOf(city), City.FieldsNext(city));
        if (known == state) return;
        bool moved = known.Fields != fields;
        known = state;
        if (moved) cells = [.. fields.Homes.Concat(fields.Parks).SelectMany(f => fields.NeighboursOf(f.Cell).Append(f.Cell)).Distinct().Order()];

        var (_, own, next) = state;
        var uses = new Use[fields.Cells.All.Length];
        // The next field tells which district grows. All parks of districts that the city begins before its checkpoint show.
        int growing = own < fields.Homes.Length ? fields.Homes[own].District : -1, last = fields.Homes[System.Math.Min(next, fields.Homes.Length) - 1].District;
        for (int i = 0; i < fields.Homes.Length && i < next; i++) uses[fields.Homes[i].Cell] = i < own ? Use.City : fields.Homes[i].District == growing ? Use.Growing : Use.Checkpoint;
        foreach (var park in fields.Parks) if (park.District <= last) uses[park.Cell] = Use.Park;
        Ink.FieldCells(RegionLines.Texture(cells.Length, 1, [.. cells.SelectMany(c => new[] { fields.Cells.All[c].X, fields.Cells.All[c].Y, (float)uses[c], 0f })]));
        if (!moved) return;
        var (tiles, frame) = RegionLines.Tiles([.. cells.Select(c => new Vector2(fields.Cells.All[c].X, fields.Cells.All[c].Y))], Pitch);
        Ink.FieldTiles(tiles);
        Ink.FieldFrame(frame);
    }
}
