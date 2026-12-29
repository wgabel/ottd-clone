using Transport.World;

namespace Transport.Presentation;

public enum GroundKind : byte { Flowers, Tuft, Rubble }
// Look is the color of flowers and a free choice between models for the others. Turn is in radians.
public readonly record struct GroundObject(double X, double Y, float Size, double Turn, GroundKind Kind, int Look);

// At most one flower clump, edge tuft or piece of rubble for every 50 square metres. Each asks what it would stand on.
public static class GroundObjects
{
    private const double Step = 7.1, Setback = 4.2;

    public static IEnumerable<GroundObject> Sample(ScenerySnapshot world, Window w, Surface? ground = null, Relief? relief = null)
    {
        relief = world.Relief(relief);
        ground ??= Surface.Around(world.Seed, relief, w);
        for (long j = (long)Math.Floor(w.Bottom / Step); j * Step < w.Top; j++)
        for (long i = (long)Math.Floor(w.Left / Step); i * Step < w.Right; i++)
        {
            // Depends only on the seed and the cell, so windows agree along their borders.
            var random = new Random(unchecked((int)((world.Seed ^ (uint)i * 0x9e3779b1u) * 0x2c1b3c6du ^ (uint)j * 0x85ebca77u)));
            for (int attempt = 0; attempt < 14; attempt++)
            {
                double x = (i + random.NextDouble()) * Step, y = (j + random.NextDouble()) * Step, chance = random.NextDouble(), turn = random.NextDouble() * Math.Tau;
                float size = 0.8f + random.NextSingle() * 0.5f;
                int look = random.Next(1 << 20);
                var (kind, depth) = ground.At(x, y);
                GroundKind thing;
                if (kind == Ground.Grass)
                {
                    if (chance >= ground.Bloom(x, y) * 0.2) continue;
                    (thing, look) = (GroundKind.Flowers, ground.Color(x, y));
                }
                else if (depth is > 0.1 and < 0.8)
                {
                    // Leans from the grass over the splat.
                    turn = -Math.Atan2(ground.At(x, y + 0.6).Depth - ground.At(x, y - 0.6).Depth, ground.At(x + 0.6, y).Depth - ground.At(x - 0.6, y).Depth);
                    thing = GroundKind.Tuft;
                }
                else if (kind == Ground.Concrete && depth > 1.6 && chance < Planting.Rubble.At(Planting.Look(world.Seed, relief, x, y))) thing = GroundKind.Rubble;
                else continue;
                if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top) break;
                if (!relief.At(x, y).Usable || relief.Shift(x, y) != 0) break;
                if (world.Built.Any(t => t.Path.Within(x, y, Setback)) || world.Sites.Any(s => s.Holds(x, y)) || world.Places.Cleared(x, y, (uint)random.Next()) || world.Places.OnRoad(x, y, OldRoads.Plants) || world.Alignment?.Within(x, y, Setback) == true) break;
                yield return new(x, y, size, turn, thing, look);
                break;
            }
        }
    }
}
