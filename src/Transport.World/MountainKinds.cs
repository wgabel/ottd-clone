namespace Transport.World;

// How the main shape becomes height. Every kind of mountain has its own form and everything else in common.
public enum MountainForm { Peak, Round, Table, Tower, Dome, Cone }
public enum MountainKind { Alpine, Old, Tables, Towers, Domes, Volcanoes }

// How much of the rock at a place belongs to a kind with a color of its own, from 0 to 1. The rest has the usual one.
public readonly record struct RockMix(double Table, double Tower, double Dome, double Volcano);

// The kinds of mountains beside the alpine one, and where they stand. Only the mountain workshop uses them.
public sealed record MountainMix
{
    // The kind that stands everywhere, or none for all of them, each in areas of its own.
    public MountainKind? Shown { get; init; } = MountainKind.Alpine;
    // Usual size of an area with one kind in metres.
    public double Area { get; init; } = 8000;
    // How common kinds are compared with each other. Without this step all are equally common.
    public bool Shares { get; init; } = true;
    public double AlpineShare { get; init; } = 1;
    public double OldShare { get; init; } = 1;
    public double TablesShare { get; init; } = 1;
    public double TowersShare { get; init; } = 1;
    public double DomesShare { get; init; } = 1;
    public double VolcanoesShare { get; init; } = 1;

    // Low, wide and green almost everywhere.
    public MassifRecipe Old { get; init; } = new()
    {
        Form = MountainForm.Round, Height = 170, SpurSize = 300, SpurDepth = 0.35, BumpHeight = 40, Ledges = false, Tables = false, GrowthLine = 600, GrowthSlope = 130
    };
    // Cliffs around a flat green top.
    public MassifRecipe Tables { get; init; } = new()
    {
        Form = MountainForm.Table, Height = 220, SpurDepth = 0.25, Bumps = false, LedgeHeight = 28, LedgeStrength = 0.5, Tables = false, GrowthLine = 500, GrowthSlope = 60
    };
    public MassifRecipe Towers { get; init; } = new()
    {
        Form = MountainForm.Tower, Height = 200, Spurs = false, Bumps = false, Ledges = false, Tables = false, GrowthSlope = 90
    };
    // Smooth and bare.
    public MassifRecipe Domes { get; init; } = new()
    {
        Form = MountainForm.Dome, Height = 260, SpurDepth = 0.15, Bumps = false, Ledges = false, Tables = false, GrowthLine = 200, GrowthSlope = 45
    };
    public MassifRecipe Volcanoes { get; init; } = new()
    {
        Form = MountainForm.Cone, Height = 320, SpurSize = 160, SpurDepth = 0.4, Bumps = false, Ledges = false, Tables = false, GrowthLine = 230, GrowthSlope = 80
    };

    public double Share(MountainKind kind) => !Shares ? 1 : kind switch
    {
        MountainKind.Alpine => AlpineShare, MountainKind.Old => OldShare, MountainKind.Tables => TablesShare, MountainKind.Towers => TowersShare, MountainKind.Domes => DomesShare, _ => VolcanoesShare
    };
}

// All kinds together. They read the same maps with the same sizes, so mountains stand at the same places whatever their kind.
public sealed record MixedRecipe(MassifRecipe Alpine, MountainMix Mix) : LandRecipe
{
    internal const int Kinds = 6;

    public MassifRecipe Of(MountainKind kind) => kind switch
    {
        MountainKind.Alpine => Alpine, MountainKind.Old => Mix.Old, MountainKind.Tables => Mix.Tables, MountainKind.Towers => Mix.Towers, MountainKind.Domes => Mix.Domes, _ => Mix.Volcanoes
    };
    // With the regions and the main shape that all kinds have in common.
    internal MassifRecipe Whole(MountainKind kind) => Of(kind) with { Regions = Alpine.Regions, Plain = Alpine.Plain, RegionSize = Alpine.RegionSize, Shape = Alpine.Shape, ShapeSize = Alpine.ShapeSize };

    private IEnumerable<MassifRecipe> Seen => Mix.Shown is { } one ? [Of(one)] : Enum.GetValues<MountainKind>().Select(Of);
    internal override double Highest => Seen.Max(r => r.Highest);
    // Only alpine summits have ash.
    internal override double Ashen => Alpine.Highest;
    public override bool Green => Seen.Any(r => r.Growth);
    internal override ILandShapes Shapes(uint seed) => new MixedShapes(seed, this);
}

internal sealed class MixedShapes : ILandShapes
{
    private readonly MixedRecipe recipe;
    private readonly uint key;
    private readonly MassifShapes[] kinds;
    // Shares added up, so that a random number between 0 and the last one chooses a kind.
    private readonly double[] upTo = new double[MixedRecipe.Kinds];

    public MixedShapes(uint seed, MixedRecipe recipe)
    {
        (this.recipe, key) = (recipe, Noise.Mix(unchecked(seed + 0x3c6ef372u)));
        kinds = [.. Enum.GetValues<MountainKind>().Select(k => new MassifShapes(seed, recipe.Whole(k)))];
        double sum = 0;
        for (int k = 0; k < upTo.Length; k++) upTo[k] = sum += Math.Max(0, recipe.Mix.Share((MountainKind)k));
    }

    // How much of a place belongs to each kind. Every random point rules the area around it, and at borders they blend.
    private void Weigh(double x, double y, Span<double> shares)
    {
        shares.Clear();
        if (recipe.Mix.Shown is { } one || upTo[^1] <= 0) { shares[(int)(recipe.Mix.Shown ?? MountainKind.Alpine)] = 1; return; }
        const int reach = 2, side = 2 * reach + 1;
        const double border = 0.12;
        double size = recipe.Mix.Area, u = (x + Noise.Smooth(unchecked(key + 1), x / 2500, y / 2500) * 900) / size, v = (y + Noise.Smooth(unchecked(key + 2), x / 2500, y / 2500) * 900) / size, least = double.MaxValue;
        double i = Math.Floor(u), j = Math.Floor(v);
        Span<double> far = stackalloc double[side * side];
        Span<uint> own = stackalloc uint[side * side];
        for (int k = 0; k < far.Length; k++)
        {
            double a = i + k % side - reach, b = j + k / side - reach;
            uint n = own[k] = Noise.Mix(unchecked(Noise.Mix(key ^ (uint)(int)a) + (uint)(int)b));
            double px = a + 0.2 + 0.6 * (n & 0xffff) / 65536.0 - u, py = b + 0.2 + 0.6 * (n >> 16) / 65536.0 - v;
            far[k] = Math.Sqrt(px * px + py * py);
            least = Math.Min(least, far[k]);
        }
        double all = 0;
        for (int k = 0; k < far.Length; k++)
        {
            double w = 1 - (far[k] - least) / border;
            if (w <= 0) continue;
            double chosen = Noise.Mix(unchecked(own[k] + 7)) / 4294967296.0 * upTo[^1];
            int kind = 0;
            while (upTo[kind] <= chosen) kind++;
            shares[kind] += w * w;
            all += w * w;
        }
        foreach (ref double share in shares) share /= all;
    }

    public double Height(double x, double y)
    {
        Span<double> shares = stackalloc double[MixedRecipe.Kinds];
        Weigh(x, y, shares);
        double h = 0;
        for (int k = 0; k < shares.Length; k++) if (shares[k] > 0) h += shares[k] * kinds[k].Height(x, y);
        return h;
    }

    public double Bareness(LandShape shape, double x, double y, double height, double slope)
    {
        Span<double> shares = stackalloc double[MixedRecipe.Kinds];
        Weigh(x, y, shares);
        double bare = 0;
        for (int k = 0; k < shares.Length; k++) if (shares[k] > 0) bare += shares[k] * kinds[k].Bareness(shape, x, y, height, slope);
        return bare;
    }

    public double TreeLine(LandShape shape, double x, double y)
    {
        Span<double> shares = stackalloc double[MixedRecipe.Kinds];
        Weigh(x, y, shares);
        double line = 0;
        for (int k = 0; k < shares.Length; k++) if (shares[k] > 0) line += shares[k] * kinds[k].TreeLine(shape, x, y);
        return line;
    }

    public RockMix Rocks(double x, double y)
    {
        Span<double> shares = stackalloc double[MixedRecipe.Kinds];
        Weigh(x, y, shares);
        return new(shares[(int)MountainKind.Tables], shares[(int)MountainKind.Towers], shares[(int)MountainKind.Domes], shares[(int)MountainKind.Volcanoes]);
    }
}
