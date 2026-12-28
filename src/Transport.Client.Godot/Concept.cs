using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

public enum Pattern { None, Line, Circle }

// One or several equal shapes that were added together. All of them carry the layers glued to them.
// Percentages keep a layer in its place when its parent changes. Usual gives new layers their first numbers.
public sealed record Layer
{
    // The side of the first cube in metres.
    public const double Cube = 10;

    public int Id { get; init; }
    // Decides how copies stray from the symmetry.
    public int Seed { get; init; }
    // Random changes leave a locked layer as it is.
    public bool Locked { get; init; }
    // The side of the initial cube in metres. It stays the same when the parent is stretched.
    public double Unit { get; init; } = Cube;
    public double SizeX { get; init; } = 100;
    public double SizeY { get; init; } = 100;
    public double SizeZ { get; init; } = 100;
    public double Roundness { get; init; }
    public double Facets { get; init; } = 3;
    public double Taper { get; init; }
    // Rounds only the four upright edges, which leads to a cylinder instead of a sphere.
    public bool Upright { get; init; }
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    public double OffsetZ { get; init; }
    public Pattern Pattern { get; init; }
    // The axis that a circle goes around.
    public Vector3.Axis Along { get; init; }
    public double Count { get; init; } = 6;
    // How far each copy is from the one before, on top of the circle if there is one. Several directions at once make steps and overhangs.
    public double SpacingX { get; init; }
    public double SpacingY { get; init; }
    public double SpacingZ { get; init; }
    // Only in files from before there were three directions. Reading a file turns it into those.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Spacing { get; init; }
    public double Radius { get; init; }
    public double StrayPosition { get; init; }
    public double StraySize { get; init; }
    public double StrayTurn { get; init; }
    public double StrayRound { get; init; }
    public ImmutableArray<Layer> Children { get; init; } = [];

    [JsonIgnore] public int Copies => Pattern == Pattern.None ? 1 : (int)Count;
    [JsonIgnore] public Vector3 Half => new Vector3((float)SizeX, (float)SizeY, (float)SizeZ) * (float)(Unit / 200);
    [JsonIgnore] public Vector3 Offset => new Vector3((float)OffsetX, (float)OffsetY, (float)OffsetZ) / 100;

    [JsonIgnore] public Vector3 Step => new Vector3((float)SpacingX, (float)SpacingY, (float)SpacingZ) / 100;

    // A cube on the ground, or one on top of its parent.
    public static Layer Usual(Layer? parent) => parent == null
        ? new() { Radius = 150 }
        : new() { Unit = UnitOn(parent), OffsetY = 100, Radius = 70 };

    // A new line runs from left to right, and a new circle lies flat without steps.
    public Layer Arranged(Pattern pattern, Layer? parent) =>
        this with { Pattern = pattern, Along = Vector3.Axis.Y, SpacingX = pattern == Pattern.Line ? parent == null ? 120 : 50 : 0, SpacingY = 0, SpacingZ = 0 };

    // What a shape can start from. All sliders work on both.
    public Layer AsCube() => this with { SizeX = 100, SizeY = 100, SizeZ = 100, Roundness = 0, Taper = 0, Upright = false };
    public Layer AsRoundPlane() => this with { SizeX = 100, SizeY = 1, SizeZ = 100, Roundness = 100, Facets = 8, Taper = 0, Upright = true };

    private static double UnitOn(Layer parent) => Math.Clamp(parent.Unit * Math.Max(parent.SizeX, Math.Max(parent.SizeY, parent.SizeZ)) / 100 * 0.4, 0.001, 1000);

    // The same shape under another parent. Its place starts anew if it moves between the ground and a parent.
    public Layer Under(Layer? parent, bool moved)
    {
        var usual = Usual(parent).Arranged(Pattern, parent);
        var next = this with { Unit = usual.Unit };
        return !moved ? next : next with { OffsetX = usual.OffsetX, OffsetY = usual.OffsetY, OffsetZ = usual.OffsetZ, SpacingX = usual.SpacingX, SpacingY = usual.SpacingY, SpacingZ = usual.SpacingZ, Radius = usual.Radius };
    }

    [JsonIgnore]
    public string Title
    {
        get
        {
            string shape = Roundness < 1 ? Taper >= 95 ? "Pyramid" : "Box" : Upright ? Taper >= 95 ? "Cone" : Roundness >= 90 ? SizeY * 10 <= Math.Min(SizeX, SizeZ) ? "Round plane" : "Cylinder" : "Rounded box" : Roundness >= 90 ? "Ball" : "Rounded box";
            return Pattern == Pattern.None ? shape : $"{Copies} x {shape.ToLowerInvariant()}, {Pattern.ToString().ToLowerInvariant()}";
        }
    }
}

// One number of a layer with the range of its slider.
internal sealed record Dial(string Group, string Name, string Hint, double From, double To, Func<Layer, double> Get, Func<Layer, double, Layer> Set, Func<Layer, bool>? Applies = null, bool Curved = false)
{
    // Sizes reach from 0.1 to 300 percent. The curve puts 100 in the middle and leaves room for thin plates.
    public double Place(double value) => !Curved ? (value - From) / (To - From) : value <= 100 ? Math.Log(value / From) / Math.Log(100 / From) / 2 : 0.5 + Math.Log(value / 100) / Math.Log(To / 100) / 2;

    public double At(double place)
    {
        if (!Curved) return Math.Clamp(Math.Round(From + place * (To - From)), From, To);
        double value = place <= 0.5 ? From * Math.Pow(100 / From, place * 2) : 100 * Math.Pow(To / 100, place * 2 - 1);
        // Three digits are enough at every size.
        return Math.Clamp(Math.Round(value, value < 1 ? 3 : value < 10 ? 2 : value < 100 ? 1 : 0), From, To);
    }

    private static bool Several(Layer l) => l.Pattern != Pattern.None;
    private static bool Round(Layer l) => l.Roundness > 0 || l.StrayRound > 0;

    public static readonly Dial[] All =
    [
        new("Size", "X", "Width in percent of the initial cube", 0.1, 300, l => l.SizeX, (l, v) => l with { SizeX = v }, Curved: true),
        new("Size", "Y", "Height in percent of the initial cube", 0.1, 300, l => l.SizeY, (l, v) => l with { SizeY = v }, Curved: true),
        new("Size", "Z", "Depth in percent of the initial cube", 0.1, 300, l => l.SizeZ, (l, v) => l with { SizeZ = v }, Curved: true),
        new("Form", "Roundness", "0 is a cube and 100 a sphere. A long box becomes a pill", 0, 100, l => l.Roundness, (l, v) => l with { Roundness = v }),
        new("Form", "Facets", "Flat faces along each rounded edge. 1 is a bevel", 1, 8, l => l.Facets, (l, v) => l with { Facets = v }, Round),
        new("Form", "Taper", "Makes the top narrower. 100 ends in a point", 0, 100, l => l.Taper, (l, v) => l with { Taper = v }),
        new("Offset", "X", "From the centre of the parent in percent. 100 is its surface", -400, 400, l => l.OffsetX, (l, v) => l with { OffsetX = v }),
        new("Offset", "Y", "From the centre of the parent in percent. 100 stands on top of it. On the first level from the ground", -400, 400, l => l.OffsetY, (l, v) => l with { OffsetY = v }),
        new("Offset", "Z", "From the centre of the parent in percent. 100 is its surface", -400, 400, l => l.OffsetZ, (l, v) => l with { OffsetZ = v }),
        new("Symmetry", "Count", "How many shapes", 2, 40, l => l.Count, (l, v) => l with { Count = v }, Several),
        new("Symmetry", "Spacing X", "How far each shape is to the side of the one before, compared with the parent", -400, 400, l => l.SpacingX, (l, v) => l with { SpacingX = v }, Several),
        new("Symmetry", "Spacing Y", "How far each shape is above the one before. Together with X or Z it makes steps and overhangs, and with a circle a spiral", -400, 400, l => l.SpacingY, (l, v) => l with { SpacingY = v }, Several),
        new("Symmetry", "Spacing Z", "How far each shape is in front of the one before, compared with the parent", -400, 400, l => l.SpacingZ, (l, v) => l with { SpacingZ = v }, Several),
        new("Symmetry", "Radius", "Compared with the parent. 100 is its surface", 0, 400, l => l.Radius, (l, v) => l with { Radius = v }, l => l.Pattern == Pattern.Circle),
        new("Deviation", "Position", "How far shapes stray from their place", 0, 100, l => l.StrayPosition, (l, v) => l with { StrayPosition = v }),
        new("Deviation", "Size", "How much sizes differ", 0, 100, l => l.StraySize, (l, v) => l with { StraySize = v }),
        new("Deviation", "Rotation", "How far shapes turn and lean", 0, 100, l => l.StrayTurn, (l, v) => l with { StrayTurn = v }),
        new("Deviation", "Roundness", "How much the roundness differs", 0, 100, l => l.StrayRound, (l, v) => l with { StrayRound = v })
    ];
}

// A model made of layers. It never changes. Every edit makes a new one, which makes undo simple.
public sealed record Concept
{
    // More would make dragging a slider slow. The number is a first guess and has not been measured.
    public const int MostTriangles = 150_000;
    // Nested layers go deeper than the reader allows by itself.
    private static readonly JsonSerializerOptions format = new() { WriteIndented = true, MaxDepth = 1000, Converters = { new JsonStringEnumConverter() } };

    public ImmutableArray<Layer> Layers { get; init; } = [];

    // Parents come before their children.
    public IEnumerable<(Layer Layer, int Level, Layer? Parent)> All()
    {
        return Walk(Layers, 1, null);
        static IEnumerable<(Layer, int, Layer?)> Walk(ImmutableArray<Layer> layers, int level, Layer? parent)
        {
            foreach (var layer in layers)
            {
                yield return (layer, level, parent);
                foreach (var below in Walk(layer.Children, level + 1, layer)) yield return below;
            }
        }
    }

    [JsonIgnore] public int Depth => All().Select(l => l.Level).DefaultIfEmpty().Max();
    [JsonIgnore] public int NextId => All().Select(l => l.Layer.Id).DefaultIfEmpty().Max() + 1;
    public Layer? Find(int? id) => id == null ? null : All().Select(l => l.Layer).FirstOrDefault(l => l.Id == id);
    public Layer? ParentOf(int? id) => id == null ? null : All().FirstOrDefault(l => l.Layer.Id == id).Parent;

    public (double Shapes, double Triangles) Cost()
    {
        return Sum(Layers, 1);
        static (double, double) Sum(ImmutableArray<Layer> layers, double times)
        {
            double shapes = 0, triangles = 0;
            foreach (var layer in layers)
            {
                double here = times * layer.Copies;
                var (more, faces) = Sum(layer.Children, here);
                shapes += here + more;
                triangles += here * Body.Faces(layer) + faces;
            }
            return (shapes, triangles);
        }
    }
    [JsonIgnore] public bool Fits => Cost().Triangles <= MostTriangles;

    public Concept Add(Layer layer, int? parent) =>
        parent is { } id ? Change(id, p => p with { Children = p.Children.Add(layer) }) : this with { Layers = Layers.Add(layer) };

    public Concept Remove(int id) => Change(id, _ => null);

    public Concept Change(int id, Func<Layer, Layer?> change)
    {
        return this with { Layers = In(Layers) };
        ImmutableArray<Layer> In(ImmutableArray<Layer> layers)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].Id == id) return change(layers[i]) is { } next ? layers.SetItem(i, next) : layers.RemoveAt(i);
                var below = In(layers[i].Children);
                if (below != layers[i].Children) return layers.SetItem(i, layers[i] with { Children = below });
            }
            return layers;
        }
    }

    public string Write() => JsonSerializer.Serialize(this, format);

    public static Concept Read(string text)
    {
        Concept? concept;
        try { concept = JsonSerializer.Deserialize<Concept>(text, format); }
        catch (JsonException e) { throw new InvalidDataException($"This is not a concept. {e.Message}"); }
        if (concept == null) throw new InvalidDataException("This is not a concept.");
        Check(concept.Layers);
        concept = concept with { Layers = Mend(concept.Layers) };
        if (concept.All().Select(l => l.Layer.Id).Distinct().Count() != concept.All().Count()) throw new InvalidDataException("Two layers have the same number.");
        if (!concept.Fits) throw new InvalidDataException("This concept has too many shapes.");
        return concept;

        static ImmutableArray<Layer> Mend(ImmutableArray<Layer> layers) =>
        [
            .. layers.Select(l => l with { Children = Mend(l.Children), Spacing = null }).Zip(layers, (l, old) => old.Spacing is not { } by || l.Pattern != Pattern.Line ? l
                : l.Along switch { Vector3.Axis.X => l with { SpacingX = by }, Vector3.Axis.Y => l with { SpacingY = by }, _ => l with { SpacingZ = by } })
        ];

        static void Check(ImmutableArray<Layer> layers)
        {
            if (layers.IsDefault) throw new InvalidDataException("A list of layers is missing.");
            foreach (var layer in layers)
            {
                if (layer == null) throw new InvalidDataException("A layer is empty.");
                if (!Enum.IsDefined(layer.Pattern) || !Enum.IsDefined(layer.Along)) throw new InvalidDataException("A layer has an unknown symmetry.");
                if (!(layer.Unit is >= 0.001 and <= 1000)) throw new InvalidDataException("The initial cube of a layer has a wrong size.");
                foreach (var dial in Dial.All)
                    if (!(dial.Get(layer) >= dial.From && dial.Get(layer) <= dial.To)) throw new InvalidDataException($"{dial.Group} {dial.Name} must be between {dial.From} and {dial.To}.");
                if (layer.Spacing is { } spacing && !(spacing is >= 0 and <= 400)) throw new InvalidDataException("Spacing must be between 0 and 400.");
                if (layer.Count % 1 != 0 || layer.Facets % 1 != 0) throw new InvalidDataException("Count and facets must be whole numbers.");
                Check(layer.Children);
            }
        }
    }
}

// Random layers, and random changes of layers that are there.
internal static class Chance
{
    private const int Tries = 30;

    // A layer that fits into the model, or nothing if there is no room for one.
    public static Layer? Add(Concept concept, int? parent, Random random)
    {
        for (int i = 0; i < Tries; i++)
        {
            var layer = Any(concept.Find(parent), random) with { Id = concept.NextId };
            if (concept.Add(layer, parent).Fits) return layer;
        }
        return null;
    }

    // Much is from 0 to 1. At 1 nothing of the old numbers is left. Layers below keep theirs.
    public static Concept? Vary(Concept concept, IReadOnlyCollection<int> layers, double much, Random random)
    {
        for (int i = 0; i < Tries; i++)
        {
            var next = concept;
            foreach (int id in layers)
            {
                var parent = next.ParentOf(id);
                next = next.Change(id, l => l.Locked ? l : Vary(l, parent, much, random));
            }
            if (next.Fits) return next;
        }
        return null;
    }

    private static Layer Vary(Layer now, Layer? parent, double much, Random random)
    {
        var to = Any(parent, random);
        var next = now;
        // Small changes rarely replace a whole choice.
        bool Jump() => random.NextDouble() < much * much;
        if (Jump()) next = next with { Upright = to.Upright };
        if (Jump()) next = next with { Pattern = to.Pattern, Along = to.Along, SpacingX = to.SpacingX, SpacingY = to.SpacingY, SpacingZ = to.SpacingZ, OffsetX = to.OffsetX, OffsetY = to.OffsetY, OffsetZ = to.OffsetZ };
        if (random.NextDouble() < much) next = next with { Seed = to.Seed };
        foreach (var dial in Dial.All)
        {
            // Numbers without a meaning for this shape stay ready for later.
            if (dial.Applies?.Invoke(next) == false) continue;
            double from = dial.Get(now), goal = dial.Get(to);
            // What was just replaced stays.
            if (dial.Get(next) != from) continue;
            if (dial.Group == "Offset")
            {
                // So does what touches the surface of its parent or the ground.
                if (Math.Abs(from) >= 100 && parent != null || dial.Name == "Y" && parent == null) continue;
                if (parent != null) goal = Math.Clamp(goal, -95, 95);
            }
            double place = dial.Place(from) + (dial.Place(goal) - dial.Place(from)) * much;
            double value = dial.At(place);
            // Without this a small change would never reach the next whole number.
            if (dial.Name is "Count" or "Facets") value = Math.Clamp(Math.Floor(dial.From + place * (dial.To - dial.From) + random.NextDouble()), dial.From, dial.To);
            next = dial.Set(next, value);
        }
        return next;
    }

    private static Layer Any(Layer? parent, Random random)
    {
        double Between(double a, double b) => a + random.NextDouble() * (b - a);
        // As likely to be half as large as twice as large.
        double Size(double a, double b) => Math.Round(Math.Exp(Between(Math.Log(a), Math.Log(b))), 1);
        bool Half(double p = 0.5) => random.NextDouble() < p;
        double Whole(double a, double b) => Math.Round(Between(a, b));
        double Stray() => Half() ? 0 : Math.Round(Math.Pow(random.NextDouble(), 2) * 50);

        var (small, large) = parent == null ? (30, 250) : (12, 170);
        var layer = Layer.Usual(parent) with
        {
            Seed = random.Next(), SizeX = Size(small, large), SizeY = Size(small, large), SizeZ = Size(small, large),
            Roundness = Half(0.4) ? 0 : Whole(5, 100), Facets = random.Next(1, 6), Taper = Half(0.65) ? 0 : Whole(5, 100), Upright = Half(),
            Pattern = (Pattern)random.Next(3), Count = random.Next(2, 13), StrayPosition = Stray(), StraySize = Stray(), StrayTurn = Stray(), StrayRound = Stray()
        };
        if (Half(0.15)) layer = layer.AsRoundPlane() with { SizeX = layer.SizeX, SizeY = Size(0.5, 6), SizeZ = layer.SizeZ };
        layer = layer with { Along = Vector3.Axis.Y };
        // Some circles climb like a spiral.
        if (layer.Pattern == Pattern.Circle && Half(0.25)) layer = layer with { SpacingY = Whole(5, 30) };
        if (parent == null)
        {
            layer = layer with { Radius = Whole(80, 300) };
            if (layer.Pattern == Pattern.Line) layer = Row(layer, Half() ? 0 : 2, 80, 250);
            return layer.Pattern != Pattern.None || Half() ? layer : layer with { OffsetX = Whole(-150, 150), OffsetZ = Whole(-150, 150) };
        }
        // A ring around the parent.
        if (layer.Pattern == Pattern.Circle && Half()) return layer with { OffsetY = Whole(-90, 90), Radius = 100 };
        // Otherwise on one face, more often on top.
        int face = Half() ? 1 : Half() ? 0 : 2;
        var at = new double[3];
        for (int i = 0; i < 3; i++) at[i] = i == face ? face == 1 || Half() ? 100 : -100 : layer.Pattern == Pattern.None && Half() ? Whole(-70, 70) : 0;
        if (layer.Pattern == Pattern.Line)
        {
            int along = (face + (Half() ? 1 : 2)) % 3;
            // Stacks grow upwards from their first shape.
            if (along == 1) at[1] = -80;
            layer = Row(layer, along, 12, 45);
        }
        return layer with { OffsetX = at[0], OffsetY = at[1], OffsetZ = at[2], Along = (Vector3.Axis)face, Radius = Whole(30, 90) };

        // A line in one direction, and sometimes with steps in another.
        Layer Row(Layer l, int along, double least, double most)
        {
            var by = new double[3];
            by[along] = Whole(least, most);
            if (Half(0.35)) by[(along + (Half() ? 1 : 2)) % 3] = Whole(least / 3, most / 2);
            return l with { SpacingX = by[0], SpacingY = by[1], SpacingZ = by[2] };
        }
    }
}
