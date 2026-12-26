using System;
using Transport.Presentation;
using Transport.World;

// Everything that decides how craters look. The workshop reads and writes it as a file.
public sealed record CraterDesign(CraterRecipe Craters) : IDesign
{
    public static readonly CraterDesign Usual = new(CraterRecipe.Usual);
    [System.Text.Json.Serialization.JsonIgnore] public LandRecipe Land => Craters;
    // Gullies are made for mountains and would tear the low walls of a crater apart.
    private static readonly GullyRecipe smooth = GullyRecipe.Game with { Gullies = false };
    [System.Text.Json.Serialization.JsonIgnore] public GullyRecipe Gullies => smooth;
    [System.Text.Json.Serialization.JsonIgnore] public RockPaint Paint => RockPaint.Game;
    public double Region(uint seed, double x, double y) => WorldMaps.Impacts.At(seed, x, y);

    private static Knob Number(string name, string hint, double from, double to, double by, Func<CraterRecipe, double> get, Func<CraterRecipe, double, CraterRecipe> set) =>
        new(name, hint, from, to, by, d => get(((CraterDesign)d).Craters), (d, v) => new CraterDesign(set(((CraterDesign)d).Craters, v)));
    private static DesignStep Step(string name, string hint, Func<CraterRecipe, bool> get, Func<CraterRecipe, bool, CraterRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(((CraterDesign)d).Craters), (d, v) => new CraterDesign(set(((CraterDesign)d).Craters, v)), knobs);

    // In the order in which the land is made.
    internal static readonly DesignStep[] Steps =
    [
        Step("Craters", "Bowls in the plain. Newer ones cut into older ones. Off leaves the plain flat.", r => r.Impacts, (r, v) => r with { Impacts = v },
            Number("Amount", "How many craters there are", 0, 0.5, 0.01, r => r.Amount, (r, v) => r with { Amount = v }),
            Number("Smallest", "Width of the smallest craters in metres. The land has a corner every 8 m, so smaller ones would look jagged.", 40, 100, 5, r => r.Smallest, (r, v) => r with { Smallest = v }),
            Number("Largest", "Width of the largest craters in metres. They are rare.", 100, 400, 10, r => r.Largest, (r, v) => r with { Largest = v }),
            Number("Depth", "Share of the width. Large craters have less.", 0.05, 0.35, 0.01, r => r.Depth, (r, v) => r with { Depth = v })),
        Step("Battlefields", "Craters lie close together where the heavy fighting was. Off spreads them evenly.", r => r.Battlefields, (r, v) => r with { Battlefields = v },
            Number("Clustering", "Higher brings them closer together and leaves fewer elsewhere", 1, 8, 1, r => r.Clustering, (r, v) => r with { Clustering = (int)Math.Round(v) })),
        Step("Flat floors", "Large craters have a level floor. Off makes all of them round bowls.", r => r.Floors, (r, v) => r with { Floors = v },
            Number("Floor size", "Share of the way to the rim, for the largest craters", 0, 0.8, 0.02, r => r.FloorSize, (r, v) => r with { FloorSize = v })),
        Step("Rims", "A raised edge around each crater, broken in some places.", r => r.Rims, (r, v) => r with { Rims = v },
            Number("Rim height", "Share of the width", 0, 0.1, 0.005, r => r.RimHeight, (r, v) => r with { RimHeight = v })),
        Step("Thrown-out earth", "A thin uneven layer around the rim.", r => r.Thrown, (r, v) => r with { Thrown = v },
            Number("Spread", "How far it reaches from the middle, 1 for the rim", 1.4, 3, 0.05, r => r.Spread, (r, v) => r with { Spread = v })),
        Step("Unevenness", "Bends and breaks the rims, and earth slid down the walls. Off makes perfect circles.", r => r.Uneven, (r, v) => r with { Uneven = v },
            Number("Strength", "0 for none", 0, 1, 0.02, r => r.Unevenness, (r, v) => r with { Unevenness = v })),
        Step("Age", "Old craters are shallow, with low round rims and grass. Off makes all of them fresh.", r => r.Ages, (r, v) => r with { Ages = v },
            Number("Usual age", "0 for fresh and 1 for very old. Between them craters have different ages.", 0, 1, 0.02, r => r.Age, (r, v) => r with { Age = v })),
        Step("Small craters", "Many craters of 4 to 36 m, painted flat on the ground. They cost no extra land.", r => r.Dents, (r, v) => r with { Dents = v },
            Number("Amount", "How many there are. They lie on the same battlefields.", 0, 1, 0.02, r => r.DentAmount, (r, v) => r with { DentAmount = v })),
        Step("Overgrowth", "Trees, ferns and grass in craters that are no longer fresh.", r => r.Overgrown, (r, v) => r with { Overgrown = v },
            Number("Strength", "0 for no more than around them", 0, 1, 0.02, r => r.Growth, (r, v) => r with { Growth = v })),
        Step("Scorching", "Burnt earth without plants in and around fresh craters.", r => r.Burnt, (r, v) => r with { Burnt = v },
            Number("Strength", "0 for none", 0, 1, 0.02, r => r.Scorch, (r, v) => r with { Scorch = v }))
    ];
}
