using System;
using System.Collections.Generic;
using System.Linq;

// What a random place looks like. ActorStyles.cs has the shapes of each style.
internal enum Style { Industrial, Organic, Gothic, Byzantine, ArtDeco, Brutalist }

// What the player asked for. All numbers go from 0 to 100, except for the most shapes.
internal sealed record Story(Style Founded, Style Extended, double Later, double Order, double Damage, double Detail, int Most);

// Each ingredient has random numbers of its own, so one can be rolled again while the others stay.
internal enum Ingredient { Core, Motif, Layout, History, Details }

internal sealed class Dice(int seed)
{
    private readonly Random random = new(seed);
    public double Real(double from, double to) => from + random.NextDouble() * (to - from);
    public int Whole(int from, int to) => random.Next(from, to + 1);
    public bool Chance(double share) => random.NextDouble() < share;
    public int Sign => random.Next(2) * 2 - 1;
    public int Seed => random.Next();
    public T Pick<T>(params T[] from) => from[random.Next(from.Length)];
}

// Makes a place out of five ingredients: a core that is seen from far away, a motif that comes back in several sizes, a layout of the
// ground, a history of additions and damage, and details that belong to something.
internal static class ActorMaker
{
    // Nothing reaches further from the middle, which leaves a little room to the track around a place.
    private const double Reach = 40;

    public static Concept Make(Story story, IReadOnlyDictionary<Ingredient, int> rolls)
    {
        Dice For(Ingredient one) => new(rolls[one]);
        double later = story.Later / 100, order = story.Order / 100, damage = story.Damage / 100, detail = story.Detail / 100;
        var history = For(Ingredient.History);
        var core = ActorStyles.Core(story.Founded, For(Ingredient.Core));
        // Both styles have a motif. The one of the founders is made first, so that the other never changes it.
        var motifs = For(Ingredient.Motif);
        var motif = ActorStyles.Motif(story.Founded, motifs);
        var second = ActorStyles.Motif(story.Extended, motifs);

        var concept = new Concept();
        void Add(Layer layer) => concept = concept.Add(Numbered(layer, concept.NextId), null);

        // Core and additions.
        var body = core.Holding([.. Additions(core, second, story.Extended, later, order, history)]);
        if (damage > 0)
        {
            double lean = history.Real(2, 7) * damage * history.Sign;
            body = Broken(body, damage, history);
            // A leaning core sinks in, so that no side of it hangs in the air.
            if (damage > 0.25) body = body with { TurnZ = Math.Round(lean, 1), OffsetY = -Math.Round(Math.Abs(Math.Sin(lean * Math.PI / 180)) * Wide(body) * 5, 1) };
        }

        foreach (var layer in Laid(body, motif, second, later, order, damage, For(Ingredient.Layout), history)) Add(layer);
        if (damage > 0.1) foreach (var layer in Rubble(motif, damage, history)) Add(layer);
        concept = Detailed(concept, story, later, detail, For(Ingredient.Details));
        concept = Trimmed(concept, story.Most, 2.6 * Math.Pow(1 - detail, 2));
        return Fitted(concept);
    }

    // Layout -------------------------------------------------------------------------------------------------------------

    private static IEnumerable<Layer> Laid(Layer core, Layer motif, Layer second, double later, double order, double damage, Dice dice, Dice history)
    {
        double free = 1 - order, wide = Wide(core) / 2;
        double Size() => dice.Real(0.75, 1.25);
        // Whether the founders or those who came later built a group.
        Layer Any() => history.Chance(later * 0.6) ? second : motif;
        Layer Loose(Layer l) => l with { Seed = dice.Seed, StrayPosition = Math.Round(free * 35), StraySize = Math.Round(free * 40), StrayTurn = Math.Round(Math.Min(100, free * free * 30 + damage * 35)) };
        double near = Math.Min(33, wide + 6);

        // Strict places have an axis or one ring. Wild ones have heaps and clusters without a common middle.
        int kind = dice.Chance(free) ? dice.Pick(3, 4, 5) : dice.Pick(0, 1, 2);
        switch (kind)
        {
            // One ring around the core, on a common floor.
            case 0:
            {
                int count = dice.Whole(4, 8);
                double tall = Size() * Math.Clamp(wide * 0.9, 6, 12);
                double round = Math.Min(33, Math.Max(near, count * tall * 0.75 / Math.PI));
                yield return Part.Drum("floor", (round + 5) * 2, 0.8, (round + 5) * 2);
                yield return core;
                foreach (var layer in Ring(Loose(Any().Tall(tall)), count, round, damage, history)) yield return layer;
                break;
            }
            // Wings on both sides.
            case 1:
                yield return core;
                yield return Loose(Any().Tall(Size() * 13)) with { Pattern = Pattern.Mirror, Along = Godot.Vector3.Axis.X, OffsetX = R(near * 10), OffsetZ = R(dice.Real(-60, 60)) };
                yield return Loose(Any().Tall(Size() * 7)) with { Pattern = Pattern.Mirror, Along = Godot.Vector3.Axis.X, OffsetX = R(near * 10 + 90), OffsetZ = R(dice.Real(60, 160)) };
                if (dice.Chance(0.6)) yield return Loose(Any().Tall(Size() * 6)) with { Pattern = Pattern.Mirror, Along = Godot.Vector3.Axis.Y, OffsetX = R(near * 5), OffsetZ = R(near * 10) };
                break;
            // Rows in front of the core and behind it, like a yard.
            case 2:
            {
                yield return core with { OffsetZ = -60 };
                int count = dice.Whole(3, 6);
                double tall = Size() * 7, gap = Math.Min(130, 640.0 / count);
                foreach (double z in dice.Chance(0.5) ? [near * 10 - 20] : new[] { near * 10 - 20, near * 10 + 110 })
                    yield return Loose(Any().Tall(tall)) with { Pattern = Pattern.Line, Count = count, SpacingX = R(gap), OffsetZ = R(z) };
                break;
            }
            // Several small rings, scattered. Each has its own middle.
            case 3:
            {
                var spots = new Spots(dice);
                double x = dice.Real(-12, 12), z = dice.Real(-14, 0);
                yield return Moved(Smaller(core, 0.85), x, z);
                spots.Take(x, z, wide * 0.85);
                var ring = Any().Tall(Size() * 4.2);
                bool grand = history.Chance(later * 0.6);
                for (int i = dice.Whole(3, 5); i > 0; i--)
                {
                    double round = dice.Real(5, 7.5);
                    var (at, to) = spots.Find(round + 1);
                    var middle = (grand ? second : motif).Tall(dice.Real(6, 9)).Top();
                    yield return Moved(Part.Drum("yard", round * 2, 0.7, round * 2), at, to).Holding(ring.Around(dice.Whole(4, 6), 80, 100), middle) with
                    {
                        Seed = dice.Seed, TurnY = R(dice.Real(-180, 180)), StrayTurn = Math.Round(damage * 10)
                    };
                }
                break;
            }
            // A crowd of the same thing in many sizes, pressed against the core.
            case 4:
                yield return core;
                foreach (var (tall, count, from) in new[] { (dice.Real(8, 11), dice.Whole(2, 3), 0.0), (dice.Real(5, 7), dice.Whole(4, 6), 30.0), (dice.Real(3, 4.5), dice.Whole(5, 9), 90.0) })
                    yield return Loose(Any().Tall(tall)) with { Pattern = Pattern.Circle, Count = count, Radius = R(Math.Min(330, wide * 10 + 25 + from)), TurnY = Math.Round(dice.Real(-180, 180)), OffsetX = R(dice.Real(-30, 30)), OffsetZ = R(dice.Real(-30, 30)) };
                break;
            // A small city: many places of different height, with room between them.
            default:
            {
                yield return Smaller(core, 0.75);
                var spots = new Spots(dice);
                spots.Take(0, 0, wide * 0.75);
                for (int i = dice.Whole(9, 14); i > 0; i--)
                {
                    // A few are high and most are low.
                    double tall = 4 + 9 * Math.Pow(dice.Real(0, 1), 2);
                    var (at, to) = spots.Find(tall * 0.5 + 1.2);
                    // Streets are straight where there is order.
                    yield return Moved(Any().Tall(tall), at, to) with { Seed = dice.Seed, TurnY = R(Turned(dice.Whole(0, 3) * 90 + dice.Real(-45, 45) * free)), StrayTurn = Math.Round(damage * 30) };
                }
                break;
            }
        }
    }

    // Random places on the ground that do not overlap. If there is no room left, it takes the least crowded one.
    private sealed class Spots(Dice dice)
    {
        private readonly List<(double X, double Z, double Round)> taken = [];
        public void Take(double x, double z, double round) => taken.Add((x, z, round));
        public (double X, double Z) Find(double round)
        {
            (double X, double Z) best = default;
            double most = double.MinValue;
            for (int i = 0; i < 80 && most < 0; i++)
            {
                double angle = dice.Real(0, 2 * Math.PI), far = (Reach - round) * Math.Sqrt(dice.Real(0, 1)), x = Math.Cos(angle) * far, z = Math.Sin(angle) * far;
                double room = taken.Min(t => Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z)) - t.Round - round);
                if (room > most) (most, best) = (room, (x, z));
            }
            Take(best.X, best.Z, round);
            return best;
        }
    }

    private static Layer Moved(Layer l, double x, double z) => l with { OffsetX = R(x * 10), OffsetZ = R(z * 10) };
    // A core sinks in by its offset, which is in metres and shrinks with it.
    private static Layer Smaller(Layer l, double by) => Part.Scaled(l, by) with { OffsetY = R(l.OffsetY * by) };

    // A ring on the ground. Damage leaves holes in it.
    private static IEnumerable<Layer> Ring(Layer layer, int count, double radius, double damage, Dice history)
    {
        bool[] gone = [.. Enumerable.Range(0, count).Select(_ => history.Chance(damage * 0.45))];
        if (!gone.Contains(true)) { yield return layer with { Pattern = Pattern.Circle, Count = count, Radius = R(radius * 10) }; yield break; }
        for (int i = 0; i < count; i++)
        {
            double angle = 2 * Math.PI * i / count;
            if (!gone[i]) yield return layer with { Seed = layer.Seed + i, OffsetX = R(Math.Cos(angle) * radius * 10), OffsetZ = R(Math.Sin(angle) * radius * 10), TurnY = R(-angle * 180 / Math.PI + (angle > Math.PI ? 360 : 0)) };
        }
    }

    // History ------------------------------------------------------------------------------------------------------------

    // Rooms that were added later. They lean on the core, stand on its ground or hang on its walls.
    private static IEnumerable<Layer> Additions(Layer core, Layer second, Style style, double later, double order, Dice dice)
    {
        int count = (int)Math.Round(later * 8);
        double high = High(core), wide = Wide(core), turn = dice.Real(0, 360);
        for (int i = 0; i < count; i++)
        {
            // The first ones are the largest. Without order they go anywhere, and with it evenly around.
            double size = Math.Min(wide * 0.42, 10) * (1 - i * 0.07) * dice.Real(0.75, 1.1);
            double angle = (turn + (order > 0.5 ? i * 360.0 / count : i * 137.5 + dice.Real(-30, 30))) % 360 * Math.PI / 180;
            var room = i % 3 == 2 ? second.Tall(size * 1.3) : ActorStyles.Annex(style, dice, size);
            double x = Math.Cos(angle), z = Math.Sin(angle), far = 100 / Math.Max(Math.Abs(x), Math.Abs(z));
            bool hangs = i % 3 == 1 && high > 12;
            double up = hangs ? dice.Real(-20, 55) : Ground(high, High(room));
            room = room with { Name = room.Name, OffsetX = R(x * far), OffsetZ = R(z * far), OffsetY = R(up), TurnY = R(Turned(90 - angle * 180 / Math.PI)), TurnZ = order > 0.8 ? 0 : R(dice.Real(-3, 3)) };
            yield return hangs ? Part.Scaled(room, 0.6) with { OffsetX = room.OffsetX, OffsetY = room.OffsetY, OffsetZ = room.OffsetZ } : room;
        }
    }

    // The offset at which something on a wall stands on the same ground as the wall.
    private static double Ground(double parent, double child) => -100 * (parent - child) / (parent + child);
    private static double Turned(double degrees) => (degrees + 540) % 360 - 180;

    // Tops fall off and leave a jagged edge.
    private static Layer Broken(Layer layer, double damage, Dice dice)
    {
        List<Layer> children = [];
        foreach (var child in layer.Children)
        {
            if (ActorStyles.Tops.Contains(child.Name ?? "") && dice.Chance(damage * 0.7))
            {
                double size = Math.Max(0.8, Math.Min(Wide(child), Wide(layer)) * 0.3);
                children.Add((Part.Box("broken wall", size, size * dice.Real(0.8, 1.6), size * 0.6) with { Seed = dice.Seed, Taper = 45, StraySize = 60, StrayTurn = 35, TurnY = 20 }).Around(dice.Whole(4, 6), 72, 100));
            }
            else children.Add(Broken(child, damage, dice));
        }
        return layer with { Children = children.ToImmutable() };
    }

    private static IEnumerable<Layer> Rubble(Layer motif, double damage, Dice dice)
    {
        yield return Part.Box("rubble", 2.4, 1.3, 1.8) with
        {
            Seed = dice.Seed, Pattern = Pattern.Scatter, Count = Math.Round(5 + damage * 20), Radius = 330, Room = 60, Taper = 25, StraySize = 75, StrayTurn = 100, OffsetY = -4
        };
        if (damage < 0.35) yield break;
        // One of the things that stood here lies on its side.
        double angle = dice.Real(0, 2 * Math.PI), tall = dice.Real(8, 12);
        yield return motif.Tall(tall) with { Name = $"fallen {motif.Name}", TurnX = 84, TurnY = R(dice.Real(-180, 180)), OffsetX = R(Math.Cos(angle) * 270), OffsetZ = R(Math.Sin(angle) * 270), OffsetY = -10 };
    }

    // Details ------------------------------------------------------------------------------------------------------------

    private static Concept Detailed(Concept concept, Story story, double later, double detail, Dice dice)
    {
        // Large plain walls get the most. What was built in large numbers gets few, because each of its copies has them too.
        var walls = concept.All().Where(l => l.Layer.Form == Form.Box && High(l.Layer) > 3 && Wide(l.Layer) > 2.5 && l.Layer.Name?.StartsWith("fallen", StringComparison.Ordinal) != true)
            .Select(l => (l.Layer, Size: High(l.Layer) * Wide(l.Layer), Copies: Copies(concept, l.Layer.Id))).OrderByDescending(l => l.Size).Take(9).ToArray();
        foreach (var (wall, size, copies) in walls)
        {
            int count = (int)Math.Round(detail * Math.Min(6, 1 + size / 60) * (copies > 1 ? 0.5 : 1) * dice.Real(0.7, 1.3));
            for (int i = 0; i < count; i++)
            {
                var bit = ActorStyles.Bit(dice.Chance(later * 0.7) ? story.Extended : story.Founded, dice, Wide(wall), High(wall));
                concept = concept.Add(Numbered(bit, concept.NextId), wall.Id);
            }
        }
        return concept;
    }

    private static double Copies(Concept concept, int id)
    {
        double all = 1;
        for (var layer = concept.Find(id); layer != null; layer = concept.ParentOf(layer.Id)) all *= layer.Copies;
        return all;
    }

    // Leaves out what is too small, and then the least visible layers until the model is within its limit.
    private static Concept Trimmed(Concept concept, int most, double least)
    {
        while (true)
        {
            var (shapes, _) = concept.Cost();
            var ends = concept.All().Where(l => l.Layer.Children.IsEmpty).Select(l => (l.Layer, Size: Largest(l.Layer), Copies: Copies(concept, l.Layer.Id))).ToArray();
            var small = ends.Where(l => l.Size < least).ToArray();
            if (small.Length > 0) { foreach (var (layer, _, _) in small) concept = concept.Remove(layer.Id); continue; }
            if (shapes <= most && concept.Fits) return concept;
            // Of the last thing on the ground only one copy stays.
            if (ends.Length == 1 && concept.Layers[0].Children.IsEmpty) return concept.Change(ends[0].Layer.Id, l => l with { Pattern = Pattern.None });
            var worst = ends.MinBy(l => Seen(l.Layer) / Math.Sqrt(l.Copies));
            // Fewer rings and crowds are better than none.
            if (worst.Layer.Pattern is Pattern.Circle or Pattern.Scatter && worst.Layer.Count > 6) concept = concept.Change(worst.Layer.Id, l => l with { Count = Math.Ceiling(l.Count / 2) });
            else concept = concept.Remove(worst.Layer.Id);
        }
    }

    // Makes a place smaller until it keeps away from the track.
    private static Concept Fitted(Concept concept)
    {
        double reach = ConceptMesh.Build(concept).SelectMany(m => m.Points).Select(p => Math.Sqrt(p.X * (double)p.X + p.Z * (double)p.Z)).DefaultIfEmpty().Max();
        if (reach <= Reach) return concept;
        double by = Reach / reach;
        return concept with
        {
            Layers = concept.Layers.Select(l => Part.Scaled(l, by) with { OffsetX = R(l.OffsetX * by), OffsetY = R(l.OffsetY * by), OffsetZ = R(l.OffsetZ * by), SpacingX = R(l.SpacingX * by), SpacingZ = R(l.SpacingZ * by), Radius = R(l.Radius * by) }).ToImmutable()
        };
    }

    private static Layer Numbered(Layer layer, int id)
    {
        return Next(layer);
        Layer Next(Layer l) { int own = id++; return l with { Id = own, Children = l.Children.Select(Next).ToImmutable() }; }
    }

    private static double Wide(Layer l) => Math.Max(l.SizeX, l.SizeZ) * l.Unit / 100;
    private static double High(Layer l) => l.SizeY * l.Unit / 100;
    // How much of it can be seen from its best side, as the length of a square. Thin bars count little.
    private static double Seen(Layer l) => Math.Sqrt(l.SizeX * l.SizeY * l.SizeZ / Math.Min(l.SizeX, Math.Min(l.SizeY, l.SizeZ))) * l.Unit / 100;
    private static double Largest(Layer l) => Math.Max(Wide(l), High(l));
    private static double R(double value) => Math.Clamp(Math.Round(value, 1), -400, 400);
}
