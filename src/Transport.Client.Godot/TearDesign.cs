using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Transport.Presentation;
using Transport.World;

public enum TearPlace { Range, Craters }

// Everything that decides how chasms and ravines look, in long mountain ranges and around large craters. The workshop reads and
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
        new("Torn range", "A long mountain range with chasms and ravines", d => (TearDesign)d with { Shown = TearPlace.Range }, d => ((TearDesign)d).Shown == TearPlace.Range),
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

    // In the order in which the land is made. Limits keep every range within reach, see TornShapes.
    internal static readonly DesignStep[] Steps =
    [
        new("Range", "Peaks in a row, with crests that run down from each of them", _ => true, (d, _) => d,
        [
            Mountain("Length", "From the first peak to the last, in metres. Ranges differ by a quarter.", 2000, 10000, 100, r => r.Length, (r, v) => r with { Length = v }),
            Mountain("Height", "Of the highest peaks, in metres", 200, 1200, 10, r => r.Height, (r, v) => r with { Height = v }),
            Mountain("Peak distance", "Usual distance between two peaks in metres", 700, 3000, 50, r => r.PeakDistance, (r, v) => r with { PeakDistance = v }),
            Mountain("Slope", "Usual slope of the sides in percent. Lower makes the range wider.", 45, 100, 1, r => r.Slope, (r, v) => r with { Slope = v }),
            Mountain("Passes", "How far the main crest sinks between two peaks", 0, 0.7, 0.01, r => r.Passes, (r, v) => r with { Passes = v }),
            Mountain("Tree line", "Height in metres where the last trees end", 100, 900, 10, r => r.GrowthLine, (r, v) => r with { GrowthLine = v }),
            Mountain("Green slope", "Steeper land than this many percent is rock", 40, 130, 1, r => r.GrowthSlope, (r, v) => r with { GrowthSlope = v })
        ], d => ((TearDesign)d).Shown == TearPlace.Range),
        Torn("Warp", "Bends the whole range with its crests and tears at once. Off shows the straight lines below.", r => r.Warped, (r, v) => r with { Warped = v },
            Mountain("Bend", "How far the land moves to the side, in metres", 0, 2500, 50, r => r.Bend, (r, v) => r with { Bend = v }),
            Mountain("Bend size", "Usual size of a bend in metres. Small ones also limit how far the land moves.", 2000, 9000, 100, r => r.BendSize, (r, v) => r with { BendSize = v }),
            Mountain("Ragged", "Small bends on top of the large ones, in metres", 0, 200, 5, r => r.Ragged, (r, v) => r with { Ragged = v })),
        Torn("Roughness", "Uneven slopes. Off leaves them smooth.", r => r.Rough, (r, v) => r with { Rough = v },
            Mountain("Strength", "In metres", 0, 150, 5, r => r.Roughness, (r, v) => r with { Roughness = v })),
        Torn("Tears", "Cuts between the crests that aim at a peak and end on the way up", r => r.Tears, (r, v) => r with { Tears = v },
            Mountain("Amount", "The chance of a tear between two crests", 0, 1, 0.02, r => r.Amount, (r, v) => r with { Amount = v }),
            Mountain("Into", "How far up the mountain tears climb, 0.5 for half way", 0.1, 0.8, 0.02, r => r.Into, (r, v) => r with { Into = v }),
            Mountain("Beyond", "How far tears reach into the plain", 0, 0.5, 0.02, r => r.Beyond, (r, v) => r with { Beyond = v }),
            Mountain("Forks", "The chance that a tear splits", 0, 1, 0.02, r => r.Forks, (r, v) => r with { Forks = v }),
            Mountain("Edges", "How uneven the edges are, in metres", 0, 80, 2, r => r.Edges, (r, v) => r with { Edges = v })),
        Torn("Chasms", "Some tears have no visible bottom. Nothing can be built in them. Off makes all tears ravines.", r => r.Bottomless, (r, v) => r with { Bottomless = v },
            Mountain("Number", "At most so many in each range. The other tears are ravines.", 0, 12, 1, r => r.Chasms, (r, v) => r with { Chasms = (int)Math.Round(v) }),
            Mountain("Width", "Of the widest place in metres", 40, 600, 10, r => r.ChasmWidth, (r, v) => r with { ChasmWidth = v }),
            Mountain("Depth", "In metres. Shallow ones do not get dark.", 40, 500, 10, r => r.ChasmDepth, (r, v) => r with { ChasmDepth = v })),
        Torn("Ravines", "All other tears, full of trees. Off leaves only the chasms.", r => r.Ravines, (r, v) => r with { Ravines = v },
            Mountain("Depth", "In metres. Deeper ones are wider.", 4, 120, 1, r => r.RavineDepth, (r, v) => r with { RavineDepth = v }),
            Mountain("Floor", "Width of the floor in metres", 0, 250, 5, r => r.RavineFloor, (r, v) => r with { RavineFloor = v }),
            Mountain("Sides", "How many percent the sides rise on average. They are steepest at the top, and too steep land is rock without plants.", 25, 100, 1, r => r.RavineSides, (r, v) => r with { RavineSides = v }),
            Mountain("Growth", "How thick plants grow, 0 for no more than around it", 0, 1, 0.02, r => r.Growth, (r, v) => r with { Growth = v })),

        Crater("Craters", "The craters of the game. The crater workshop has all their numbers.", d => ((TearDesign)d).Craters.Impacts, (d, v) => (TearDesign)d with { Craters = ((TearDesign)d).Craters with { Impacts = v } },
            Bowl("Amount", "How many craters there are", 0, 0.5, 0.01, r => r.Amount, (r, v) => r with { Amount = v }),
            Bowl("Depth", "Share of the width. Large craters have less.", 0.05, 0.35, 0.01, r => r.Depth, (r, v) => r with { Depth = v }),
            Bowl("Usual age", "0 for fresh and 1 for very old. Fresh ones are deeper.", 0, 1, 0.02, r => r.Age, (r, v) => r with { Age = v })),
        Crater("Ravines", "Lead from the floor of a large crater up to the plain. Their floors never climb more than track can.", d => Of(d).Carved, (d, v) => With(d, r => r with { Carved = v }),
            Ravine("Smallest crater", "Only craters at least so many metres wide have ravines", 130, 400, 10, r => r.Smallest, (r, v) => r with { Smallest = v }),
            Ravine("Chance", "The share of these craters that have any", 0, 1, 0.02, r => r.Chance, (r, v) => r with { Chance = v }),
            Ravine("Fewest", "Ravines around one crater", 1, 8, 1, r => r.Fewest, (r, v) => r with { Fewest = (int)Math.Round(v) }),
            Ravine("Most", "Ravines around one crater", 1, 8, 1, r => r.Most, (r, v) => r with { Most = (int)Math.Round(v) }),
            Ravine("Length", "Usual length in metres. Deep ones get longer if they must.", 100, 2500, 20, r => r.Length, (r, v) => r with { Length = v }),
            Ravine("Forks", "The chance that a ravine splits", 0, 1, 0.02, r => r.Forks, (r, v) => r with { Forks = v })),
        Crater("Ravine shape", "Off makes them straight", d => Of(d) is { Bend: > 0 } or { Edges: > 0 }, (d, v) => With(d, r => r with { Bend = v ? new RavineRecipe().Bend : 0, Edges = v ? new RavineRecipe().Edges : 0 }),
            Ravine("Bend", "How far they bend to the sides, in metres", 0, 150, 5, r => r.Bend, (r, v) => r with { Bend = v }),
            Ravine("Edges", "How uneven the edges are, in metres", 0, 60, 1, r => r.Edges, (r, v) => r with { Edges = v }),
            Ravine("Floor", "Width of the floor in metres", 4, 200, 2, r => r.Floor, (r, v) => r with { Floor = v }),
            Ravine("Deeper", "How many metres deeper than its crater a ravine gets. This also makes it wider and longer.", 0, 30, 1, r => r.Deeper, (r, v) => r with { Deeper = v }),
            Ravine("Sides", "How many percent the sides rise on average. They are steepest at the top, and too steep land is rock without plants.", 25, 100, 1, r => r.Sides, (r, v) => r with { Sides = v })),
        Crater("Level places", "Some ravines have room for a freight yard, 80 by 45 m", d => Of(d).Clearings, (d, v) => With(d, r => r with { Clearings = v }),
            Ravine("Chance", "The share of ravines with a level place", 0, 1, 0.02, r => r.ClearingChance, (r, v) => r with { ClearingChance = v }),
            Ravine("Width", "In metres. It is 100 m long.", 45, 250, 5, r => r.ClearingWidth, (r, v) => r with { ClearingWidth = v })),
        Crater("Growth", "Thick trees and ferns in the ravines", d => Of(d).Growth > 0, (d, v) => With(d, r => r with { Growth = v ? 1 : 0 }),
            Ravine("Strength", "0 for no more than around them", 0, 1, 0.02, r => r.Growth, (r, v) => r with { Growth = v }))
    ];
}
