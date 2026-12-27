using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.World;

// Everything that decides how mountains look. The workshop reads and writes it as a file.
public sealed record MountainDesign(MassifRecipe Land, GullyRecipe Gullies, RockPaint Paint) : IDesign
{
    // Old files have no mix and show alpine mountains, which are the ones in Land.
    public MountainMix Mix { get; init; } = new();
    // Where the workshop starts.
    public static readonly MountainDesign Usual = new(MassifRecipe.Usual, GullyRecipe.Game, RockPaint.Game) { Mix = new() { Shown = null } };
    LandRecipe IDesign.Land => new MixedRecipe(Land, Mix);
    IDesign IDesign.First => Usual with { Mix = Usual.Mix with { Shown = Mix.Shown } };
    IEnumerable<IDesign> IDesign.Views => Choices.Select(c => c.Pick(this));

    // The summit of a giant is where both maps are high.
    public double Region(uint seed, double x, double y) => WorldMaps.Mountains.At(seed, x, y, Land.RegionSize) * (View > 850 ? WorldMaps.MountainMass.At(seed, x, y, Land.ShapeSize) : 1);
    // Wide enough for a whole giant, and for the areas of several kinds.
    public float View => Mix.Shown == null ? 6000 : Edited.Giants ? 4000 : 850;

    // The kind that sliders change. What all kinds have in common is kept with the alpine one.
    private MassifRecipe Edited => new MixedRecipe(Land, Mix).Of(Mix.Shown ?? MountainKind.Alpine);
    private MountainDesign With(MassifRecipe r) => Mix.Shown switch
    {
        MountainKind.Old => this with { Mix = Mix with { Old = r } },
        MountainKind.Tables => this with { Mix = Mix with { Tables = r } },
        MountainKind.Towers => this with { Mix = Mix with { Towers = r } },
        MountainKind.Domes => this with { Mix = Mix with { Domes = r } },
        MountainKind.Volcanoes => this with { Mix = Mix with { Volcanoes = r } },
        _ => this with { Land = r }
    };

    internal static readonly Choice[] Choices =
    [
        Kind("All mixed", "Every kind in areas of its own", null),
        Kind("Alpine", "Sharp peaks with spurs", MountainKind.Alpine),
        Kind("Old", "Low, wide and green", MountainKind.Old),
        Kind("Tables", "Flat tops above cliffs", MountainKind.Tables),
        Kind("Towers", "Groups of steep pillars", MountainKind.Towers),
        Kind("Domes", "Round and bare", MountainKind.Domes),
        Kind("Volcanoes", "Cones with a crater", MountainKind.Volcanoes)
    ];
    private static Choice Kind(string name, string hint, MountainKind? kind) =>
        new(name, hint, d => (MountainDesign)d with { Mix = ((MountainDesign)d).Mix with { Shown = kind } }, d => ((MountainDesign)d).Mix.Shown == kind);

    private static bool Single(IDesign d) => ((MountainDesign)d).Mix.Shown != null;
    private static Func<IDesign, bool> Only(MountainForm form) => d => Single(d) && ((MountainDesign)d).Edited.Form == form;
    // Belongs to the chosen kind.
    private static Knob Ground(string name, string hint, double from, double to, double by, Func<MassifRecipe, double> get, Func<MassifRecipe, double, MassifRecipe> set, MountainForm? only = null) =>
        new(name, hint, from, to, by, d => get(((MountainDesign)d).Edited), (d, v) => ((MountainDesign)d).With(set(((MountainDesign)d).Edited, v)), only is { } form ? Only(form) : null);
    // All kinds have it in common.
    private static Knob Shared(string name, string hint, double from, double to, double by, Func<MassifRecipe, double> get, Func<MassifRecipe, double, MassifRecipe> set) =>
        new(name, hint, from, to, by, d => get(((MountainDesign)d).Land), (d, v) => (MountainDesign)d with { Land = set(((MountainDesign)d).Land, v) });
    private static Knob Mixed(string name, string hint, double from, double to, double by, Func<MountainMix, double> get, Func<MountainMix, double, MountainMix> set) =>
        new(name, hint, from, to, by, d => get(((MountainDesign)d).Mix), (d, v) => (MountainDesign)d with { Mix = set(((MountainDesign)d).Mix, v) });
    private static Knob Gully(string name, string hint, double from, double to, double by, Func<GullyRecipe, double> get, Func<GullyRecipe, double, GullyRecipe> set) =>
        new(name, hint, from, to, by, d => get(((MountainDesign)d).Gullies), (d, v) => (MountainDesign)d with { Gullies = set(((MountainDesign)d).Gullies, v) });
    private static Knob Rock(string name, string hint, double from, double to, double by, Func<RockPaint, double> get, Func<RockPaint, double, RockPaint> set) =>
        new(name, hint, from, to, by, d => get(((MountainDesign)d).Paint), (d, v) => (MountainDesign)d with { Paint = set(((MountainDesign)d).Paint, v) });
    private static DesignStep Step(string name, string hint, Func<MassifRecipe, bool> get, Func<MassifRecipe, bool, MassifRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(((MountainDesign)d).Edited), (d, v) => ((MountainDesign)d).With(set(((MountainDesign)d).Edited, v)), knobs, Single);
    private static DesignStep Common(string name, string hint, Func<MassifRecipe, bool> get, Func<MassifRecipe, bool, MassifRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(((MountainDesign)d).Land), (d, v) => (MountainDesign)d with { Land = set(((MountainDesign)d).Land, v) }, knobs);

    // In the order in which the land is made. Limits keep every combination fast enough and free of broken shapes.
    internal static readonly DesignStep[] Steps =
    [
        Common("Regions", "For all kinds. Where mountains are and where the plain is. Off puts them everywhere.", r => r.Regions, (r, v) => r with { Regions = v },
            Shared("Flat share", "Share of the world without mountains", 0, 0.9, 0.01, r => r.Plain, (r, v) => r with { Plain = v }),
            Shared("Region size", "Usual size of a region in metres", 1000, 8000, 100, r => r.RegionSize, (r, v) => r with { RegionSize = v })),
        Common("Main shape", "For all kinds. One map without details. Its high places are summits, its low places valleys. Off makes a region one single rise.", r => r.Shape, (r, v) => r with { Shape = v },
            Shared("Shape size", "Usual size of a mountain in metres. Small ones are steeper.", 300, 2500, 10, r => r.ShapeSize, (r, v) => r with { ShapeSize = v })),
        new("Shares", "How common each kind is compared with the others. Off gives all the same share.", d => ((MountainDesign)d).Mix.Shares, (d, v) => (MountainDesign)d with { Mix = ((MountainDesign)d).Mix with { Shares = v } },
        [
            Mixed("Area size", "Usual size of an area with one kind in metres", 3000, 20000, 500, m => m.Area, (m, v) => m with { Area = v }),
            Mixed("Alpine", "0 for none", 0, 5, 0.1, m => m.AlpineShare, (m, v) => m with { AlpineShare = v }),
            Mixed("Old", "0 for none", 0, 5, 0.1, m => m.OldShare, (m, v) => m with { OldShare = v }),
            Mixed("Tables", "0 for none", 0, 5, 0.1, m => m.TablesShare, (m, v) => m with { TablesShare = v }),
            Mixed("Towers", "0 for none", 0, 5, 0.1, m => m.TowersShare, (m, v) => m with { TowersShare = v }),
            Mixed("Domes", "0 for none", 0, 5, 0.1, m => m.DomesShare, (m, v) => m with { DomesShare = v }),
            Mixed("Volcanoes", "0 for none", 0, 5, 0.1, m => m.VolcanoesShare, (m, v) => m with { VolcanoesShare = v })
        ], d => !Single(d)),
        Step("Profile", "Turns the main shape into height, in the way of this kind. Off makes height grow evenly, except for volcanoes.", r => r.Profile, (r, v) => r with { Profile = v },
            Ground("Height", "Of the highest summits, in metres. It also counts when this step is off.", 50, 600, 5, r => r.Height, (r, v) => r with { Height = v }),
            Ground("Steepness", "Higher keeps more of the land low and makes summits more pointed", 1, 5, 0.1, r => r.Steepness, (r, v) => r with { Steepness = v }, MountainForm.Peak),
            Ground("Tower size", "Usual distance between towers in metres. Smaller ones are thinner.", 150, 800, 10, r => r.PillarSize, (r, v) => r with { PillarSize = v }, MountainForm.Tower),
            Ground("Cone slope", "Usual slope of a volcano in percent. Lower makes it wider.", 25, 100, 1, r => r.ConeSlope, (r, v) => r with { ConeSlope = v }, MountainForm.Cone)),
        Step("Spurs", "Crests that run down the slope of the main shape, with smaller ones on their sides.", r => r.Spurs, (r, v) => r with { Spurs = v },
            Ground("Spacing", "Usual distance between large spurs in metres", 100, 800, 10, r => r.SpurSize, (r, v) => r with { SpurSize = v }),
            Ground("Spur depth", "Share of the height that is missing between the spurs, less high up", 0, 0.95, 0.01, r => r.SpurDepth, (r, v) => r with { SpurDepth = v }),
            Ground("Next level", "Size of smaller spurs compared with those they branch off. None is smaller than 32 m.", 0.25, 0.8, 0.01, r => r.SpurShrink, (r, v) => r with { SpurShrink = v }),
            Ground("Branching", "0 lets smaller spurs run beside larger ones. Higher turns them to the side.", 0, 3, 0.05, r => r.SpurBranching, (r, v) => r with { SpurBranching = v }),
            Ground("Variation", "Bends spurs and makes some valleys less deep", 0, 1, 0.01, r => r.SpurVariation, (r, v) => r with { SpurVariation = v })),
        Step("Ridges", "The old way, off at first. Crests along lines of noise, which can close into rings.", r => r.Ridges, (r, v) => r with { Ridges = v },
            Ground("Ridge depth", "Share of the height that is missing between the crests", 0, 0.95, 0.01, r => r.RidgeDepth, (r, v) => r with { RidgeDepth = v }),
            Ground("Ridge size", "Usual distance between crests in metres", 100, 1000, 10, r => r.RidgeSize, (r, v) => r with { RidgeSize = v }),
            Ground("Sharpness", "Higher makes the crests narrower", 1, 6, 0.1, r => r.RidgeSharpness, (r, v) => r with { RidgeSharpness = v })),
        Step("Hills", "Round hills at the foot of the mountains. Land above their height stays as it is.", r => r.Bumps, (r, v) => r with { Bumps = v },
            Ground("Hill height", "How high hills reach above the plain, in metres. Only lower land gets them.", 0, 200, 1, r => r.BumpHeight, (r, v) => r with { BumpHeight = v }),
            Ground("Hill size", "Usual size of a hill in metres", 60, 500, 5, r => r.BumpSize, (r, v) => r with { BumpSize = v })),
        Step("Crags", "The old way, off at first. Small sharp crests along lines of noise.", r => r.Crags, (r, v) => r with { Crags = v },
            Ground("Crag height", "Metres, at the highest summits", 0, 150, 1, r => r.CragHeight, (r, v) => r with { CragHeight = v }),
            Ground("Crag size", "Usual distance between crags in metres", 40, 300, 5, r => r.CragSize, (r, v) => r with { CragSize = v })),
        Step("Giants", "Makes the highest mountains much higher, at the same places. The others stay as they are.", r => r.Giants, (r, v) => r with { Giants = v },
            Ground("Times higher", "How many times as high the highest summit gets. Raise the region size too for gentler slopes.", 1.5, 6, 0.1, r => r.GiantTimes, (r, v) => r with { GiantTimes = v }),
            Ground("Giant share", "Share of the world that rises higher, in the middle of the largest regions", 0.05, 1, 0.01, r => r.GiantShare, (r, v) => r with { GiantShare = v }),
            Ground("One body", "1 makes a giant one wide mountain. Lower splits it into separate summits, which are steeper.", 0, 1, 0.01, r => r.GiantBody, (r, v) => r with { GiantBody = v })),
        Step("Grooves", "The old way, off at first. Cut by noise, not along the slope.", r => r.Grooves, (r, v) => r with { Grooves = v },
            Ground("Groove depth", "Metres", 0, 80, 1, r => r.GrooveDepth, (r, v) => r with { GrooveDepth = v }),
            Ground("Groove size", "Distance between grooves in metres", 20, 150, 1, r => r.GrooveSize, (r, v) => r with { GrooveSize = v })),
        Step("Ledges", "Uneven steps in rock.", r => r.Ledges, (r, v) => r with { Ledges = v },
            Ground("Ledge height", "Metres between ledges. Raise it together with the size for large shapes.", 6, 150, 1, r => r.LedgeHeight, (r, v) => r with { LedgeHeight = v }),
            Ground("Ledge size", "Usual width of the shapes along the slope in metres. Large ones make long even ledges.", 20, 600, 5, r => r.LedgeSize, (r, v) => r with { LedgeSize = v }),
            Ground("Ledge strength", "0 for none, 1 for the flattest", 0, 1, 0.02, r => r.LedgeStrength, (r, v) => r with { LedgeStrength = v })),
        Step("Table land", "In some areas low mountains have a flat top and tall ones rise out of it.", r => r.Tables, (r, v) => r with { Tables = v },
            Ground("Table share", "Share of the land with mountains", 0, 1, 0.01, r => r.TableShare, (r, v) => r with { TableShare = v }),
            Ground("Table height", "Metres", 20, 200, 1, r => r.TableHeight, (r, v) => r with { TableHeight = v }),
            Ground("Table size", "Usual size of an area with flat tops in metres", 500, 5000, 100, r => r.TableSize, (r, v) => r with { TableSize = v })),
        Step("Growth", "Grass and trees climb the mountains up to a tree line. Off shows rock where the game has it, above 40 m.", r => r.Growth, (r, v) => r with { Growth = v },
            Ground("Tree line", "Height in metres where the last green ends on level land. It ends lower on steep land.", 50, 2000, 10, r => r.GrowthLine, (r, v) => r with { GrowthLine = v }),
            Ground("Green slope", "How steep land can be and still be green, in percent. 100 is 45 degrees. Less higher up.", 40, 200, 1, r => r.GrowthSlope, (r, v) => r with { GrowthSlope = v })),
        new("Gullies", "Carved down the slope, only for the picture. Off shows smooth rock.", d => ((MountainDesign)d).Gullies.Gullies, (d, v) => (MountainDesign)d with { Gullies = ((MountainDesign)d).Gullies with { Gullies = v } },
        [
            Gully("Large distance", "Metres between large gullies", 20, 120, 1, g => g.LargeSize, (g, v) => g with { LargeSize = v }),
            Gully("Large depth", "Metres", 0, 30, 0.5, g => g.LargeDepth, (g, v) => g with { LargeDepth = v }),
            Gully("Medium distance", "Metres between medium gullies", 10, 60, 1, g => g.MediumSize, (g, v) => g with { MediumSize = v }),
            Gully("Medium depth", "Metres", 0, 15, 0.5, g => g.MediumDepth, (g, v) => g with { MediumDepth = v }),
            Gully("Small distance", "Metres between small gullies", 5, 30, 0.5, g => g.SmallSize, (g, v) => g with { SmallSize = v }),
            Gully("Small depth", "Metres", 0, 8, 0.2, g => g.SmallDepth, (g, v) => g with { SmallDepth = v }),
            Gully("Wander", "How far gullies bend to the sides, in metres", 0, 12, 0.5, g => g.Wander, (g, v) => g with { Wander = v })
        ]),
        new("Paint", "Ink in the gullies and ash on the summits, only for the picture.", d => ((MountainDesign)d).Paint.Details, (d, v) => (MountainDesign)d with { Paint = ((MountainDesign)d).Paint with { Details = v } },
        [
            Rock("Ink width", "1 is that of the game", 0, 3, 0.05, p => p.InkWidth, (p, v) => p with { InkWidth = v }),
            Rock("Ink strength", "1 is that of the game", 0, 1.1, 0.05, p => p.InkStrength, (p, v) => p with { InkStrength = v }),
            Rock("Ash height", "Where ash begins. 1 is that of the game.", 0.2, 3, 0.05, p => p.Ash, (p, v) => p with { Ash = v }),
            Rock("Contrast", "Between light and shade. 1 is that of the game.", 0, 1.5, 0.05, p => p.Contrast, (p, v) => p with { Contrast = v })
        ])
    ];
}
