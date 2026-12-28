using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Transport.Presentation;
using Transport.World;

public enum TearPlace { Range, Craters }

// Everything that decides how ravines look, in long mountain ranges and around large craters. The workshop reads and
// writes it as a file.
public sealed record TearDesign(TornRecipe Range, CraterRecipe Craters) : IDesign
{
    public TearPlace Shown { get; init; }
    public static readonly TearDesign Usual = new(new TornRecipe(), CraterRecipe.Usual with { Ravines = new() });
    IDesign IDesign.First => Usual with { Shown = Shown };
    IEnumerable<IDesign> IDesign.Views => Choices.Select(c => c.Pick(this));
    [JsonIgnore] public LandRecipe Land => Shown == TearPlace.Range ? Range : Craters;
    [JsonIgnore] public GullyRecipe Gullies => GullyRecipe.Game;
    [JsonIgnore] public RockPaint Paint => RockPaint.Game;
    // Battlefields have most craters. The land itself tells where the closest range or crater with ravines is.
    public double Region(uint seed, double x, double y) => Shown == TearPlace.Range ? 0 : WorldMaps.Impacts.At(seed, x, y);
    [JsonIgnore] public float View => Shown == TearPlace.Range ? 7000 : 1500;

    internal static readonly Choice[] Choices =
    [
        new("Torn range", "A long mountain range with ravines", d => (TearDesign)d with { Shown = TearPlace.Range }, d => ((TearDesign)d).Shown == TearPlace.Range),
        new("Crater ravines", "Overgrown ravines that lead out of large craters", d => (TearDesign)d with { Shown = TearPlace.Craters }, d => ((TearDesign)d).Shown == TearPlace.Craters)
    ];

    private static Knob Mountain(string name, string hint, double from, double to, double by, Func<TornRecipe, double> get, Func<TornRecipe, double, TornRecipe> set) =>
        new(name, hint, from, to, by, d => get(((TearDesign)d).Range), (d, v) => (TearDesign)d with { Range = set(((TearDesign)d).Range, v) });
    private static DesignStep Torn(string name, string hint, Func<TornRecipe, bool> get, Func<TornRecipe, bool, TornRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(((TearDesign)d).Range), (d, v) => (TearDesign)d with { Range = set(((TearDesign)d).Range, v) }, knobs, d => ((TearDesign)d).Shown == TearPlace.Range);
    private static TearDesign With(IDesign d, Func<RavineRecipe, RavineRecipe> change)
    {
        var design = (TearDesign)d;
        return design with { Craters = design.Craters with { Ravines = change(Of(d)) } };
    }
    private static RavineRecipe Of(IDesign d) => ((TearDesign)d).Craters.Ravines ?? new();
    private static Knob Ravine(string name, string hint, double from, double to, double by, Func<RavineRecipe, double> get, Func<RavineRecipe, double, RavineRecipe> set) =>
        new(name, hint, from, to, by, d => get(Of(d)), (d, v) => With(d, r => set(r, v)));
    private static DesignStep Crater(string name, string hint, Func<IDesign, bool> get, Func<IDesign, bool, IDesign> set, params Knob[] knobs) =>
        new(name, hint, get, set, knobs, d => ((TearDesign)d).Shown == TearPlace.Craters);
    private static Knob Bowl(string name, string hint, double from, double to, double by, Func<CraterRecipe, double> get, Func<CraterRecipe, double, CraterRecipe> set) =>
        new(name, hint, from, to, by, d => get(((TearDesign)d).Craters), (d, v) => (TearDesign)d with { Craters = set(((TearDesign)d).Craters, v) });

    // In the order in which the land is made. Limits keep every ravine within reach, see TornShapes.
    internal static readonly DesignStep[] Steps =
    [
        new("Ranges", "A very large noise says where mountains stand", _ => true, (d, _) => d,
        [
            Mountain("Spacing", "Size of the map of ranges in metres. Larger sets them further apart.", 6000, 20000, 250, r => r.Spacing, (r, v) => r with { Spacing = v }),
            Mountain("Share", "How much of the world's lines of mountains are really there", 0.1, 1, 0.02, r => r.Share, (r, v) => r with { Share = v }),
            Mountain("Width", "From the crest to the foot, in metres", 1200, 5000, 50, r => r.Width, (r, v) => r with { Width = v }),
            Mountain("Height", "Of the highest peaks, in metres", 200, 1200, 10, r => r.Height, (r, v) => r with { Height = v }),
            Mountain("Tree line", "Height in metres where the last trees end", 100, 900, 10, r => r.GrowthLine, (r, v) => r with { GrowthLine = v }),
            Mountain("Green slope", "Steeper land than this many percent is rock", 40, 130, 1, r => r.GrowthSlope, (r, v) => r with { GrowthSlope = v })
        ], d => ((TearDesign)d).Shown == TearPlace.Range),
        Torn("Ridges", "Lines that run down the slopes. Off leaves smooth mountains.", r => r.Ridged, (r, v) => r with { Ridged = v },
            Mountain("Size", "Usual distance between two large ridges in metres", 1200, 4000, 50, r => r.RidgeSize, (r, v) => r with { RidgeSize = v }),
            Mountain("Strength", "How far they stand out", 0, 1.6, 0.05, r => r.Ridges, (r, v) => r with { Ridges = v }),
            Mountain("Branches", "Smaller ridges that branch off the large ones", 0, 2, 0.05, r => r.Branches, (r, v) => r with { Branches = v })),
        Torn("Warp", "Bends ranges, ridges and ravines at once. Off shows the map before it.", r => r.Warped, (r, v) => r with { Warped = v },
            Mountain("Bend", "How far the land moves to the side, in metres", 0, 2500, 50, r => r.Bend, (r, v) => r with { Bend = v }),
            Mountain("Bend size", "Usual size of a bend in metres. Small ones also limit how far the land moves.", 2500, 9000, 100, r => r.BendSize, (r, v) => r with { BendSize = v }),
            Mountain("Folds", "Bends every ridge and ravine to the side, in metres", 0, 600, 10, r => r.Folds, (r, v) => r with { Folds = v }),
            Mountain("Fold size", "Usual size of these bends in metres. Small ones also limit how far they go.", 700, 3000, 50, r => r.FoldSize, (r, v) => r with { FoldSize = v }),
            Mountain("Ragged", "Small bends on top of the large ones, in metres", 0, 170, 5, r => r.Ragged, (r, v) => r with { Ragged = v })),
        Torn("Roughness", "Uneven slopes. Off leaves them smooth.", r => r.Rough, (r, v) => r with { Rough = v },
            Mountain("Strength", "In metres", 0, 150, 5, r => r.Roughness, (r, v) => r with { Roughness = v })),
        new("Ravines", "What both kinds of ravine share. Parts of the world have one kind or the other. Switch one off to have only the other.", _ => true, (d, _) => d,
        [
            Mountain("Distance", "Usual distance between two ravines in metres", 900, 4000, 50, r => r.Between, (r, v) => r with { Between = v }),
            Mountain("Region", "Size of the parts of the world with one kind, in metres", 3000, 20000, 250, r => r.Region, (r, v) => r with { Region = v }),
            Mountain("Winding", "How much they turn on their way", 0, 1, 0.02, r => r.Winding, (r, v) => r with { Winding = v }),
            Mountain("Edges", "How uneven the edges are, in metres", 0, 40, 1, r => r.Edges, (r, v) => r with { Edges = v }),
            Mountain("Growth", "How thick plants grow in them, 0 for no more than around them", 0, 1, 0.02, r => r.Growth, (r, v) => r with { Growth = v })
        ], d => ((TearDesign)d).Shown == TearPlace.Range),
        Torn("Water ravines", "Cut by water. Sharp and narrow high up, wider downwards, with a dry delta on the plain.", r => r.Watered, (r, v) => r with { Watered = v },
            Mountain("Climb", "How far up the mountain they begin, 1 for the crest", 0.2, 0.9, 0.02, r => r.Climb, (r, v) => r with { Climb = v }),
            Mountain("Depth", "Below the slope beside them, in metres", 10, 120, 1, r => r.WaterDepth, (r, v) => r with { WaterDepth = v }),
            Mountain("Floor", "Width of the floor where they leave the mountain, in metres", 10, 200, 5, r => r.WaterFloor, (r, v) => r with { WaterFloor = v }),
            Mountain("Sides", "How many percent the sides rise on average. Too steep land is rock without plants.", 50, 150, 1, r => r.WaterSides, (r, v) => r with { WaterSides = v }),
            Mountain("Side ravines", "Usual number of ravines that run into a large one", 0, 6, 0.5, r => r.SideRavines, (r, v) => r with { SideRavines = v }),
            Mountain("Delta", "How far its channels reach into the plain, in metres. 0 for none.", 0, 1500, 20, r => r.Delta, (r, v) => r with { Delta = v })),
        Torn("Cracks", "Long cuts through the plain that reach into the foot of a mountain, with edges like craters", r => r.Cracked, (r, v) => r with { Cracked = v },
            Mountain("Length", "Usual length in metres", 1000, 3600, 50, r => r.CrackLength, (r, v) => r with { CrackLength = v }),
            Mountain("Depth", "Below the plain, in metres", 8, 100, 1, r => r.CrackDepth, (r, v) => r with { CrackDepth = v }),
            Mountain("Floor", "Width of the floor in metres", 10, 200, 5, r => r.CrackFloor, (r, v) => r with { CrackFloor = v }),
            Mountain("Sides", "How many percent the sides rise on average. They are steepest at the top, and too steep land is rock without plants.", 50, 150, 1, r => r.CrackSides, (r, v) => r with { CrackSides = v }),
            Mountain("Forks", "The chance that a crack splits", 0, 1, 0.02, r => r.Forks, (r, v) => r with { Forks = v })),

        Crater("Craters", "The craters of the game. The crater workshop has all their numbers.", d => ((TearDesign)d).Craters.Impacts, (d, v) => (TearDesign)d with { Craters = ((TearDesign)d).Craters with { Impacts = v } },
            Bowl("Amount", "How many craters there are", 0, 0.5, 0.01, r => r.Amount, (r, v) => r with { Amount = v }),
            Bowl("Depth", "Share of the width. Large craters have less.", 0.05, 0.35, 0.01, r => r.Depth, (r, v) => r with { Depth = v }),
            Bowl("Usual age", "0 for fresh and 1 for very old. Fresh ones are deeper.", 0, 1, 0.02, r => r.Age, (r, v) => r with { Age = v })),
        Crater("Ravines", "Lead from the floor of a large crater up to the plain. Their floors never climb more than track can.", d => Of(d).Carved, (d, v) => With(d, r => r with { Carved = v }),
            Ravine("Smallest crater", "Only craters at least so many metres wide have ravines", 130, 400, 10, r => r.Smallest, (r, v) => r with { Smallest = v }),
            Ravine("Chance", "The share of these craters that have any", 0, 1, 0.02, r => r.Chance, (r, v) => r with { Chance = v }),
            Ravine("Fewest", "Ravines around one crater", 1, 8, 1, r => r.Fewest, (r, v) => r with { Fewest = (int)Math.Round(v) }),
            Ravine("Most", "Ravines around one crater", 1, 8, 1, r => r.Most, (r, v) => r with { Most = (int)Math.Round(v) }),
            Ravine("Length", "Usual length compared with the width of the crater. Deep ones get longer if they must.", 0.5, 4, 0.05, r => r.LengthShare, (r, v) => r with { LengthShare = v }),
            Ravine("Forks", "The chance that a ravine splits", 0, 1, 0.02, r => r.Forks, (r, v) => r with { Forks = v })),
        Crater("Ravine shape", "Off makes them straight", d => Of(d) is { Bend: > 0 } or { Edges: > 0 }, (d, v) => With(d, r => r with { Bend = v ? new RavineRecipe().Bend : 0, Edges = v ? new RavineRecipe().Edges : 0 }),
            Ravine("Bend", "How far they bend to the sides, in metres", 0, 150, 5, r => r.Bend, (r, v) => r with { Bend = v }),
            Ravine("Edges", "How uneven the edges are, in metres", 0, 60, 1, r => r.Edges, (r, v) => r with { Edges = v }),
            Ravine("Floor", "Width of the floor compared with that of the crater", 0.02, 0.4, 0.01, r => r.FloorShare, (r, v) => r with { FloorShare = v }),
            Ravine("Sides", "How many percent the sides rise on average. They are steepest at the top, and too steep land is rock without plants.", 25, 130, 1, r => r.Sides, (r, v) => r with { Sides = v })),
        Crater("Level places", "Some ravines have room for a freight yard, 80 by 45 m", d => Of(d).Clearings, (d, v) => With(d, r => r with { Clearings = v }),
            Ravine("Chance", "The share of ravines with a level place", 0, 1, 0.02, r => r.ClearingChance, (r, v) => r with { ClearingChance = v }),
            Ravine("Width", "In metres. It is 100 m long.", 45, 250, 5, r => r.ClearingWidth, (r, v) => r with { ClearingWidth = v })),
        Crater("Growth", "Thick trees and ferns in the ravines", d => Of(d).Growth > 0, (d, v) => With(d, r => r with { Growth = v ? 1 : 0 }),
            Ravine("Strength", "0 for no more than around them", 0, 1, 0.02, r => r.Growth, (r, v) => r with { Growth = v }))
    ];
}
