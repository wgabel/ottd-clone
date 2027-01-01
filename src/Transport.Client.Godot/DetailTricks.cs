using System;
using System.Collections.Generic;

// Everything in the detail lab that can be switched on and off to see what it does.
[Flags]
internal enum DetailTricks
{
    None = 0, Textures = 1, Fine = 2, Repeats = 4, Heights = 8, Sides = 16, Lift = 32, Bent = 64, Ridged = 128, Worn = 256,
    Large = 512, Floors = 1024, Gullies = 2048, Drawn = 4096, Shaded = 8192, Card = 16384, Sharp = 32768, Dyed = 65536, Snow = 131072,
    Hollows = 262144, Dark = 524288, All = 1048575,
    // Not in All, because they replace another land, one at a time.
    Folded = 1048576, Branching = 2097152, Instead = Folded | Branching
}

internal static class DetailTrick
{
    public static readonly (DetailTricks Trick, string Name, string Hint)[] Close =
    [
        (DetailTricks.Textures, "Textures", "The ground textures of the game. The five beside it need them"),
        (DetailTricks.Fine, "Fine textures", "A second, small copy of every texture that fades in when the first one gets blurry"),
        (DetailTricks.Repeats, "Hide repeats", "Take every texture from several shifted places, so that no pattern repeats"),
        (DetailTricks.Heights, "Height blending", "Where two textures meet, the higher spots win, so grass fills the gaps between stones"),
        (DetailTricks.Sides, "Side projection", "Lay textures on cliffs from the side, so that they do not stretch"),
        (DetailTricks.Lift, "Real heights", "The heights in the textures move the vertices. They replace noise finer than 0.5 m")
    ];

    public static readonly (DetailTricks Trick, string Name, string Hint)[] Shape =
    [
        (DetailTricks.Bent, "Bent land", "Read the noise at places that other noise has moved, so that ridges wind (domain warping)"),
        (DetailTricks.Ridged, "Sharp ridges", "Fold the noise, so that it has crests instead of round bumps (ridged noise)"),
        (DetailTricks.Worn, "Worn slopes", "Less detail where the land is steep already, which looks like erosion"),
        (DetailTricks.Gullies, "Gullies",
            "Grooves run down the slopes into larger ones, from 500 to 16 m apart. They begin below the ridges and never cut one"),
        (DetailTricks.Floors, "Valley floors", "The lowest places are filled and smooth"),
        (DetailTricks.Large, "Large mountains", "A few great mountains with quiet land between them")
    ];

    public static readonly (DetailTricks Trick, string Name, string Hint)[] Other =
    [
        (DetailTricks.Drawn, "Ridges from the noise lab",
            "Mountains made in the noise node lab, with cell noise from 1,605 to 1.5 m wide. They replace the land, so the shapes above change nothing"),
        (DetailTricks.Folded, "Folded ridges",
            "Show folded ridges of the noise node lab instead: winding lines that branch again and again. Needs the first box"),
        (DetailTricks.Branching, "Branching ridges",
            "Show branching ridges of the noise node lab instead: every branch looks for the ridge that it grows from. Slow. Needs the first box"),
        (DetailTricks.Dyed, "Colors by height",
            "The gradient that came with this land. The ground textures then only make it lighter and darker. Without it, slopes decide the color")
    ];

    public static readonly (DetailTricks Trick, string Name, string Hint)[] Weather =
    [
        (DetailTricks.Snow, "Snow",
            "Snow lies high up where the land is not too steep. The gradient keeps its last color before white, so that all white is snow"),
        (DetailTricks.Hollows, "Snow in hollows", "Gullies keep snow on steeper land, and crests lose it on flatter land. Needs fine shading"),
        (DetailTricks.Dark, "Dark rock", "Above the snow line, land without snow is nearly black")
    ];

    public static readonly (DetailTricks Trick, string Name, string Hint)[] Light =
    [
        (DetailTricks.Shaded, "Fine shading",
            "Light follows folds that are up to 4 times finer than the triangles (normal maps). Every tile takes longer"),
        (DetailTricks.Card, "On the graphics card",
            "The graphics card works out fine shading for the ridges from the noise lab. Without it, or with OpenGL, the processor does"),
        (DetailTricks.Sharp, "Sharp folds",
            "The exact slope at every spot, instead of the mean over a short distance. Only on the graphics card")
    ];

    // What tiles depend on. Other tricks only change the paint, so they show at once.
    public static DetailTricks OfTiles(this DetailTricks all)
    {
        all &= ~(DetailTricks.Dyed | DetailTricks.Snow | DetailTricks.Hollows | DetailTricks.Dark);
        const DetailTricks shapes = DetailTricks.Bent | DetailTricks.Ridged | DetailTricks.Worn |
            DetailTricks.Large | DetailTricks.Floors | DetailTricks.Gullies | DetailTricks.Drawn | DetailTricks.Instead;
        // Land from the noise lab has none of the other shapes.
        if (all.Has(DetailTricks.Drawn)) all &= ~(shapes & ~(DetailTricks.Drawn | DetailTricks.Instead));
        else all &= ~DetailTricks.Instead;
        const DetailTricks lifted = DetailTricks.Textures | DetailTricks.Lift;
        return all.Has(lifted) ? all : all & (shapes | DetailTricks.Shaded | DetailTricks.Card | DetailTricks.Sharp);
    }

    public static bool Has(this DetailTricks all, DetailTricks one) => (all & one) == one;

    // All but the named ones, such as "lift,bent".
    public static DetailTricks Without(string names)
    {
        var left = DetailTricks.All;
        foreach (string name in (IEnumerable<string>)names.Split(',')) left &= ~Enum.Parse<DetailTricks>(name, true);
        return left;
    }
}
