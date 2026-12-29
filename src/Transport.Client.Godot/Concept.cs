using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

public enum Pattern { None, Line, Circle, Mirror, Scatter }
public enum Form { Box, Flowing, Roof, Arch }

// One or several equal shapes that were added together. All of them carry the layers glued to them.
// Percentages keep a layer in its place when its parent changes. Usual gives new layers their first numbers.
public sealed record Layer
{
    // The side of the first cube in metres.
    public const double Cube = 10;
    public const int LongestName = 40;

    public int Id { get; init; }
    // What the player calls it, if anything.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; init; }
    // Decides how copies stray from the symmetry.
    public int Seed { get; init; }
    // Random changes leave a locked layer as it is.
    public bool Locked { get; init; }
    // The side of the initial cube in metres. It stays the same when the parent is stretched.
    public double Unit { get; init; } = Cube;
    public Form Form { get; init; }
    public double SizeX { get; init; } = 100;
    public double SizeY { get; init; } = 100;
    public double SizeZ { get; init; } = 100;
    public double Roundness { get; init; }
    public double Facets { get; init; } = 3;
    public double Taper { get; init; }
    // Only for an arch: how much of it is open, and whether it is round or pointed.
    public double Opening { get; init; }
    public double Pointed { get; init; }
    // Rounds only the four upright edges, which leads to a cylinder instead of a sphere.
    public bool Upright { get; init; }
    // Only for a flowing shape. Flow.cs tells what they do.
    public ImmutableArray<Spot> Outline { get; init; } = Flow.Starts[0].Outline;
    public double Lobes { get; init; }
    public double LobeDepth { get; init; }
    public double Droop { get; init; }
    public double Twist { get; init; }
    public double Bend { get; init; }
    public double Uneven { get; init; }
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    public double OffsetZ { get; init; }
    public Pattern Pattern { get; init; }
    // Turns every copy around its own middle, in degrees.
    public double TurnX { get; init; }
    public double TurnY { get; init; }
    public double TurnZ { get; init; }
    // The axis that a circle goes around. A mirror has X for left and right, Z for front and back, and Y for both.
    public Vector3.Axis Along { get; init; } = Vector3.Axis.Y;
    public double Count { get; init; } = 6;
    // How far each copy is from the one before, on top of the circle if there is one. Several directions at once make steps and overhangs.
    public double SpacingX { get; init; }
    public double SpacingY { get; init; }
    public double SpacingZ { get; init; }
    // Only in files from before there were three directions. Reading a file turns it into those.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Spacing { get; init; }
    public double Radius { get; init; }
    // Only for scattered copies: the room each has for itself, compared with its own size with everything glued to it.
    public double Room { get; init; } = 110;
    public double StrayPosition { get; init; }
    public double StraySize { get; init; }
    public double StrayTurn { get; init; }
    public double StrayRound { get; init; }
    // Six digits like "9a4f2c". Without a color a layer has that of its parent.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Color { get; init; }
    // A light source shines in its color and lights nothing around it. The layers glued to it do not shine.
    public bool Light { get; init; }
    public double Strength { get; init; } = 40;
    public ImmutableArray<Layer> Children { get; init; } = [];

    [JsonIgnore] public int Copies => Pattern switch { Pattern.None => 1, Pattern.Mirror => Along == Vector3.Axis.Y ? 4 : 2, _ => (int)Count };
    [JsonIgnore] public Vector3 Half => new Vector3((float)SizeX, (float)SizeY, (float)SizeZ) * (float)(Unit / 200);
    [JsonIgnore] public Vector3 Offset => new Vector3((float)OffsetX, (float)OffsetY, (float)OffsetZ) / 100;

    [JsonIgnore] public Basis Turn => TurnX == 0 && TurnY == 0 && TurnZ == 0 ? Basis.Identity
        : Basis.FromEuler(new(Mathf.DegToRad((float)TurnX), Mathf.DegToRad((float)TurnY), Mathf.DegToRad((float)TurnZ)));
    [JsonIgnore] public Vector3 Step => new Vector3((float)SpacingX, (float)SpacingY, (float)SpacingZ) / 100;

    // A cube on the ground, or one on top of its parent.
    public static Layer Usual(Layer? parent) => parent == null
        ? new() { Radius = 150 }
        : new() { Unit = UnitOn(parent), OffsetY = 100, Radius = 70 };

    // A new line runs from left to right, and a new circle lies flat without steps. In the middle of a mirror nothing would change, so
    // the shape moves aside.
    public Layer Arranged(Pattern pattern, Layer? parent) =>
        this with
        {
            Pattern = pattern, Along = pattern == Pattern.Mirror ? Vector3.Axis.X : Vector3.Axis.Y, OffsetX = pattern == Pattern.Mirror && OffsetX == 0 ? parent == null ? 100 : 60 : OffsetX,
            SpacingX = pattern == Pattern.Line ? parent == null ? 120 : 50 : 0, SpacingY = 0, SpacingZ = 0
        };

    // What a shape can start from.
    public Layer AsCube() => this with { Form = Form.Box, SizeX = 100, SizeY = 100, SizeZ = 100, Roundness = 0, Taper = 0, Upright = false };
    public Layer AsRoundPlane() => this with { Form = Form.Box, SizeX = 100, SizeY = 1, SizeZ = 100, Roundness = 100, Facets = 8, Taper = 0, Upright = true };
    public Layer AsRoof() => this with { Form = Form.Roof, SizeX = 100, SizeY = 60, SizeZ = 100, Taper = 0 };
    public Layer AsArch() => this with { Form = Form.Arch, SizeX = 80, SizeY = 100, SizeZ = 25, Facets = 5, Opening = 60 };
    public Layer AsFlowing() => this with { Form = Form.Flowing, SizeX = 100, SizeY = 60, SizeZ = 100, Facets = 5 };

    private static double UnitOn(Layer parent) => Math.Clamp(parent.Unit * Math.Max(parent.SizeX, Math.Max(parent.SizeY, parent.SizeZ)) / 100 * 0.4, 0.001, 1000);

    // The same shape under another parent. Its place starts anew if it moves between the ground and a parent.
    public Layer Under(Layer? parent, bool moved)
    {
        var usual = Usual(parent).Arranged(Pattern, parent);
        var next = this with { Unit = usual.Unit };
        return !moved ? next : next with { OffsetX = usual.OffsetX, OffsetY = usual.OffsetY, OffsetZ = usual.OffsetZ, SpacingX = usual.SpacingX, SpacingY = usual.SpacingY, SpacingZ = usual.SpacingZ, Radius = usual.Radius };
    }

    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(Name) ? Shape : Copies == 1 ? Name : $"{Copies} x {Name}";

    // What the shape is, whatever its name.
    [JsonIgnore]
    public string Shape
    {
        get
        {
            string shape = Form == Form.Flowing ? "Flowing shape" : Form == Form.Roof ? "Pitched roof" : Form == Form.Arch ? "Arch" : Roundness < 1 ? Taper >= 95 ? "Pyramid" : "Box" : Upright ? Taper >= 95 ? "Cone" : Roundness >= 90 ? SizeY * 10 <= Math.Min(SizeX, SizeZ) ? "Round plane" : "Cylinder" : "Rounded box" : Roundness >= 90 ? "Ball" : "Rounded box";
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

    // Random changes leave this group alone.
    public const string Paint = "Color";
    private static bool Several(Layer l) => l.Pattern is Pattern.Line or Pattern.Circle;
    private static bool Counted(Layer l) => Several(l) || l.Pattern == Pattern.Scatter;
    private static bool Boxed(Layer l) => l.Form == Form.Box;
    private static bool Flowing(Layer l) => l.Form == Form.Flowing;
    private static bool Arched(Layer l) => l.Form == Form.Arch;
    private static bool Lobed(Layer l) => Flowing(l) && l.Lobes > 0;
    private static bool Round(Layer l) => Flowing(l) || Arched(l) || Boxed(l) && (l.Roundness > 0 || l.StrayRound > 0);

    public static readonly Dial[] All =
    [
        new("Size", "X", "Width in percent of the initial cube", 0.1, 300, l => l.SizeX, (l, v) => l with { SizeX = v }, Curved: true),
        new("Size", "Y", "Height in percent of the initial cube", 0.1, 300, l => l.SizeY, (l, v) => l with { SizeY = v }, Curved: true),
        new("Size", "Z", "Depth in percent of the initial cube", 0.1, 300, l => l.SizeZ, (l, v) => l with { SizeZ = v }, Curved: true),
        new("Form", "Roundness", "0 is a cube and 100 a sphere. A long box becomes a pill", 0, 100, l => l.Roundness, (l, v) => l with { Roundness = v }, Boxed),
        new("Form", "Facets", "Flat faces along each rounded edge, where 1 is a bevel. More make a flowing shape smoother", 1, 8, l => l.Facets, (l, v) => l with { Facets = v }, Round),
        new("Form", "Taper", "Makes the top narrower. 100 ends in a point. On a pitched roof it slants both ends", 0, 100, l => l.Taper, (l, v) => l with { Taper = v }, l => l.Form is Form.Box or Form.Roof),
        new("Form", "Opening", "How much of the arch is open. 0 is solid, for windows and doors", 0, 95, l => l.Opening, (l, v) => l with { Opening = v }, Arched),
        new("Form", "Pointed", "0 is a round arch and 100 a pointed one", 0, 100, l => l.Pointed, (l, v) => l with { Pointed = v }, Arched),
        new("Flow", "Lobes", "Waves around the edge. 0 is perfectly round", 0, 24, l => l.Lobes, (l, v) => l with { Lobes = v }, Flowing),
        new("Flow", "Lobe depth", "How far the waves go in and out", 0, 100, l => l.LobeDepth, (l, v) => l with { LobeDepth = v }, Lobed),
        new("Flow", "Droop", "How far the edge hangs down between the lobes, like cloth", 0, 100, l => l.Droop, (l, v) => l with { Droop = v }, Lobed),
        new("Flow", "Twist", "Turns the top against the bottom, in degrees. It shows with lobes or an uneven shape", -180, 180, l => l.Twist, (l, v) => l with { Twist = v }, Flowing),
        new("Flow", "Bend", "Leans the shape over in a smooth curve. 100 is a quarter of a circle", -100, 100, l => l.Bend, (l, v) => l with { Bend = v }, Flowing),
        new("Flow", "Unevenness", "Breaks the symmetry, as if it had grown", 0, 100, l => l.Uneven, (l, v) => l with { Uneven = v }, Flowing),
        new("Offset", "X", "From the centre of the parent in percent. 100 is its surface", -400, 400, l => l.OffsetX, (l, v) => l with { OffsetX = v }),
        new("Offset", "Y", "From the centre of the parent in percent. 100 stands on top of it. On the first level from the ground", -400, 400, l => l.OffsetY, (l, v) => l with { OffsetY = v }),
        new("Offset", "Z", "From the centre of the parent in percent. 100 is its surface", -400, 400, l => l.OffsetZ, (l, v) => l with { OffsetZ = v }),
        new("Rotation", "X", "Tips each shape forwards or backwards, in degrees", -180, 180, l => l.TurnX, (l, v) => l with { TurnX = v }),
        new("Rotation", "Y", "Turns each shape around, in degrees", -180, 180, l => l.TurnY, (l, v) => l with { TurnY = v }),
        new("Rotation", "Z", "Tips each shape to the side, in degrees", -180, 180, l => l.TurnZ, (l, v) => l with { TurnZ = v }),
        new("Symmetry", "Count", "How many shapes", 2, 40, l => l.Count, (l, v) => l with { Count = v }, Counted),
        new("Symmetry", "Spacing X", "How far each shape is to the side of the one before, compared with the parent", -400, 400, l => l.SpacingX, (l, v) => l with { SpacingX = v }, Several),
        new("Symmetry", "Spacing Y", "How far each shape is above the one before. Together with X or Z it makes steps and overhangs, and with a circle a spiral", -400, 400, l => l.SpacingY, (l, v) => l with { SpacingY = v }, Several),
        new("Symmetry", "Spacing Z", "How far each shape is in front of the one before, compared with the parent", -400, 400, l => l.SpacingZ, (l, v) => l with { SpacingZ = v }, Several),
        new("Symmetry", "Radius", "Compared with the parent. 100 is its surface", 0, 400, l => l.Radius, (l, v) => l with { Radius = v }, l => l.Pattern is Pattern.Circle or Pattern.Scatter),
        new("Symmetry", "Room", "How much room each scattered shape keeps for itself. 100 is as much as it needs with everything glued to it", 0, 300, l => l.Room, (l, v) => l with { Room = v }, l => l.Pattern == Pattern.Scatter),
        new("Deviation", "Position", "How far shapes stray from their place", 0, 100, l => l.StrayPosition, (l, v) => l with { StrayPosition = v }),
        new("Deviation", "Size", "How much sizes differ", 0, 100, l => l.StraySize, (l, v) => l with { StraySize = v }),
        new("Deviation", "Rotation", "How far shapes turn and lean", 0, 100, l => l.StrayTurn, (l, v) => l with { StrayTurn = v }),
        new("Deviation", "Roundness", "How much the roundness differs", 0, 100, l => l.StrayRound, (l, v) => l with { StrayRound = v }, Boxed),
        new(Paint, "Strength", "How bright the light source is and how far its halo reaches", 0, 100, l => l.Strength, (l, v) => l with { Strength = v }, l => l.Light)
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

    // About how many triangles each layer has, with all copies.
    public Dictionary<int, double> Triangles()
    {
        var all = new Dictionary<int, double>();
        Sum(Layers, 1);
        return all;
        void Sum(ImmutableArray<Layer> layers, double times)
        {
            foreach (var layer in layers)
            {
                all[layer.Id] = times * layer.Copies * Body.Faces(layer);
                Sum(layer.Children, times * layer.Copies);
            }
        }
    }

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

    // Adds a copy of a layer with everything glued to it. It keeps its size. From is the parent it had when it was copied.
    public Concept Paste(Layer copied, Layer? from, int? parent)
    {
        int id = NextId;
        var to = Find(parent);
        var layer = Numbered(copied);
        if (from == null != (to == null))
        {
            // Percentages mean other lengths on the ground than on a parent, so the arrangement is worked out again.
            var ratio = Scale(from) / Scale(to);
            var usual = Layer.Usual(to);
            double Same(double value, float times, double least) => Math.Clamp(Math.Round(value * times), least, 400);
            layer = layer with
            {
                OffsetX = usual.OffsetX, OffsetY = usual.OffsetY, OffsetZ = usual.OffsetZ, Radius = Same(layer.Radius, ratio.X, 0),
                SpacingX = Same(layer.SpacingX, ratio.X, -400), SpacingY = Same(layer.SpacingY, ratio.Y, -400), SpacingZ = Same(layer.SpacingZ, ratio.Z, -400)
            };
        }
        // A copy in the place of the first one would be invisible, so it moves aside.
        var beside = to?.Children ?? Layers;
        double wide = to != null ? 40 : 20 + layer.SizeX * layer.Unit / Layer.Cube
            + (layer.Pattern == Pattern.Circle ? 2 * layer.Radius : layer.Pattern == Pattern.Line ? Math.Abs(layer.SpacingX) * (layer.Copies - 1) : 0);
        // On the side of a parent it moves along that side.
        bool sideways = to == null || Math.Abs(layer.OffsetX) < 100;
        while (beside.Any(l => l.Offset == layer.Offset))
        {
            double at = sideways ? layer.OffsetX : layer.OffsetZ, next = Math.Min(400, Math.Round(at + wide));
            if (next == at) break;
            layer = sideways ? layer with { OffsetX = next } : layer with { OffsetZ = next };
        }
        return Add(layer, parent);

        Layer Numbered(Layer l) => l with { Id = id++, Children = [.. l.Children.Select(Numbered)] };
        static Vector3 Scale(Layer? on) => on?.Half ?? Vector3.One * (float)Layer.Cube;
    }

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
                if (!Enum.IsDefined(layer.Pattern) || !Enum.IsDefined(layer.Along) || !Enum.IsDefined(layer.Form)) throw new InvalidDataException("A layer has an unknown shape or symmetry.");
                if (layer.Name?.Length > Layer.LongestName) throw new InvalidDataException($"A name can have {Layer.LongestName} letters.");
                if (layer.Color != null && (layer.Color.Length != 6 || !layer.Color.All(char.IsAsciiHexDigit))) throw new InvalidDataException("A color needs six digits, such as 9a4f2c.");
                if (!(layer.Unit is >= 0.001 and <= 1000)) throw new InvalidDataException("The initial cube of a layer has a wrong size.");
                foreach (var dial in Dial.All)
                    if (!(dial.Get(layer) >= dial.From && dial.Get(layer) <= dial.To)) throw new InvalidDataException($"{dial.Group} {dial.Name} must be between {dial.From} and {dial.To}.");
                if (layer.Spacing is { } spacing && !(spacing is >= 0 and <= 400)) throw new InvalidDataException("Spacing must be between 0 and 400.");
                if (layer.Outline.IsDefault || layer.Outline.Length != Flow.Spots || !layer.Outline.All(s => s.Out is >= 0 and <= 100 && s.Up is >= -100 and <= 100))
                    throw new InvalidDataException($"An outline needs {Flow.Spots} points inside its frame.");
                if (layer.Count % 1 != 0 || layer.Facets % 1 != 0 || layer.Lobes % 1 != 0) throw new InvalidDataException("Count, facets and lobes must be whole numbers.");
                Check(layer.Children);
            }
        }
    }
}

// What random shapes can be. The player chooses which of them to use.
public enum Kind { Box, RoundedBox, Ball, Cylinder, Cone, Pyramid, RoundPlane, Flowing, Roof, Arch }

// Random layers, and random changes of layers that are there.
internal static class Chance
{
    private const int Tries = 30;
    // More layers in a random model would only hide each other.
    private const int MostLayers = 10;

    // A whole model with a random number of shapes, at most as many as asked for. Each layer stands on the ground or on any layer
    // that is already there.
    public static Concept Model(int most, IReadOnlySet<Kind> kinds, Random random)
    {
        var concept = new Concept();
        int goal = random.Next(Math.Min(3, most), most + 1), layers = 0;
        for (int i = 0; i < Tries * 4 && layers < MostLayers && concept.Cost().Shapes < goal; i++)
        {
            var all = concept.All().Select(l => l.Layer.Id).ToArray();
            int? parent = all.Length > 0 && random.NextDouble() < 0.7 ? all[random.Next(all.Length)] : null;
            if (Add(concept, parent, kinds, random) is not { } layer) continue;
            // Every copy of the parent gets the new layer, so this can add many shapes at once.
            var next = concept.Add(layer, parent);
            if (next.Cost().Shapes > goal) continue;
            (concept, layers) = (next, layers + 1);
        }
        return concept;
    }

    // A layer that fits into the model, or nothing if there is no room for one.
    public static Layer? Add(Concept concept, int? parent, IReadOnlySet<Kind> kinds, Random random)
    {
        for (int i = 0; i < Tries; i++)
        {
            var layer = Any(concept.Find(parent), kinds, random) with { Id = concept.NextId };
            if (concept.Add(layer, parent).Fits) return layer;
        }
        return null;
    }

    // Much is from 0 to 1. At 1 nothing of the old numbers is left. Layers below keep theirs.
    public static Concept? Vary(Concept concept, IReadOnlyCollection<int> layers, double much, IReadOnlySet<Kind> kinds, Random random)
    {
        for (int i = 0; i < Tries; i++)
        {
            var next = concept;
            foreach (int id in layers)
            {
                var parent = next.ParentOf(id);
                next = next.Change(id, l => l.Locked ? l : Vary(l, parent, much, kinds, random));
            }
            if (next.Fits) return next;
        }
        return null;
    }

    private static Layer Vary(Layer now, Layer? parent, double much, IReadOnlySet<Kind> kinds, Random random)
    {
        if (much <= 0) return now;
        var to = Any(parent, kinds, random);
        var next = now;
        // Small changes rarely replace a whole choice.
        bool Jump() => random.NextDouble() < much * much;
        if (Jump()) next = next with { Upright = to.Upright };
        if (Jump()) next = next with { Form = to.Form, Outline = to.Outline };
        else next = next with { Outline = [.. now.Outline.Zip(to.Outline, (a, b) => new Spot(Math.Round(a.Out + (b.Out - a.Out) * much), Math.Round(a.Up + (b.Up - a.Up) * much)))] };
        if (Jump()) next = next with { Pattern = to.Pattern, Along = to.Along, SpacingX = to.SpacingX, SpacingY = to.SpacingY, SpacingZ = to.SpacingZ, OffsetX = to.OffsetX, OffsetY = to.OffsetY, OffsetZ = to.OffsetZ };
        if (random.NextDouble() < much) next = next with { Seed = to.Seed };
        foreach (var dial in Dial.All)
        {
            // Numbers without a meaning for this shape stay ready for later.
            if (dial.Group == Dial.Paint || dial.Applies?.Invoke(next) == false) continue;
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
            if (dial.Name is "Count" or "Facets" or "Lobes") value = Math.Clamp(Math.Floor(dial.From + place * (dial.To - dial.From) + random.NextDouble()), dial.From, dial.To);
            next = dial.Set(next, value);
        }
        return next;
    }

    private static Layer Any(Layer? parent, IReadOnlySet<Kind> kinds, Random random)
    {
        double Between(double a, double b) => a + random.NextDouble() * (b - a);
        // As likely to be half as large as twice as large.
        double Size(double a, double b) => Dial.All[0].At(Dial.All[0].Place(Math.Exp(Between(Math.Log(a), Math.Log(b)))));
        bool Half(double p = 0.5) => random.NextDouble() < p;
        double Whole(double a, double b) => Math.Round(Between(a, b));
        double Stray() => Half() ? 0 : Math.Round(Math.Pow(random.NextDouble(), 2) * 50);

        var (small, large) = parent == null ? (30, 250) : (12, 170);
        var layer = Layer.Usual(parent) with
        {
            Seed = random.Next(), SizeX = Size(small, large), SizeY = Size(small, large), SizeZ = Size(small, large), Facets = random.Next(3, 7), Taper = Half(0.65) ? 0 : Whole(5, 60),
            Pattern = (Pattern)random.Next(5), Count = random.Next(2, 13), StrayPosition = Stray(), StraySize = Stray(), StrayTurn = Stray()
        };
        // One of the outlines that a flowing shape can start from, with its points moved. The top stays closed.
        double Moved(double value, double least) => Math.Clamp(Math.Round(value + Between(-14, 14)), least, 100);
        layer = layer with
        {
            Outline = [.. Flow.Starts[random.Next(Flow.Starts.Length)].Outline.Select((s, i) => i == 0 ? s : new Spot(Moved(s.Out, 0), Moved(s.Up, -100)))],
            Lobes = Half() ? 0 : random.Next(3, 13), LobeDepth = Whole(0, 80), Droop = Half() ? 0 : Whole(5, 70), Twist = Half(0.7) ? 0 : Whole(-90, 90),
            Bend = Half(0.75) ? 0 : Whole(-60, 60), Uneven = Half(0.6) ? 0 : Whole(5, 70)
        };
        var ready = kinds.ToArray();
        // Round shapes are as deep as they are wide, or they would become pills.
        layer = ready[random.Next(ready.Length)] switch
        {
            Kind.RoundedBox => layer with { Roundness = Whole(8, 75), Upright = Half(), Facets = random.Next(1, 6), StrayRound = Stray() },
            Kind.Ball => layer with { Roundness = 100, Taper = 0, SizeY = layer.SizeX, SizeZ = layer.SizeX },
            Kind.Cylinder => layer with { Roundness = 100, Upright = true, SizeY = Math.Max(layer.SizeY, layer.SizeX * 0.2), SizeZ = layer.SizeX },
            Kind.Cone => layer with { Roundness = 100, Upright = true, Taper = 100, SizeZ = layer.SizeX },
            Kind.Pyramid => layer with { Taper = 100 },
            Kind.RoundPlane => layer.AsRoundPlane() with { SizeX = layer.SizeX, SizeY = Size(layer.SizeX * 0.01, layer.SizeX * 0.08), SizeZ = layer.SizeX },
            Kind.Roof => layer with { Form = Form.Roof, Taper = Half() ? 0 : Whole(10, 90) },
            Kind.Arch => layer with { Form = Form.Arch, SizeZ = Size(layer.SizeX * 0.1, layer.SizeX * 0.6), Opening = Half(0.3) ? 0 : Whole(30, 85), Pointed = Half() ? 0 : Whole(20, 100) },
            Kind.Flowing => layer with { Form = Form.Flowing, Facets = random.Next(3, 6) },
            _ => layer
        };
        layer = layer with { Along = Vector3.Axis.Y };
        // Some circles climb like a spiral.
        if (layer.Pattern == Pattern.Circle && Half(0.25)) layer = layer with { SpacingY = Whole(5, 30) };
        if (parent == null)
        {
            layer = layer with { Radius = Whole(80, 300) };
            if (layer.Pattern == Pattern.Mirror) return layer with { Along = Vector3.Axis.X, OffsetX = Whole(70, 200) };
            if (layer.Pattern == Pattern.Line) layer = Row(layer, Half() ? 0 : 2, 80, 250);
            return layer.Pattern != Pattern.None || Half() ? layer : layer with { OffsetX = Whole(-150, 150), OffsetZ = Whole(-150, 150) };
        }
        // A ring around the parent.
        if (layer.Pattern == Pattern.Circle && Half()) return layer with { OffsetY = Whole(-90, 90), Radius = 100 };
        // A slant now and then.
        if (Half(0.25)) layer = layer with { TurnX = Whole(-40, 40), TurnZ = Whole(-40, 40) };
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
        if (layer.Pattern == Pattern.Mirror && face != 0) at[0] = Whole(25, 95);
        return layer with { OffsetX = at[0], OffsetY = at[1], OffsetZ = at[2], Along = layer.Pattern == Pattern.Mirror ? Vector3.Axis.X : (Vector3.Axis)face, Radius = Whole(30, 90) };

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
