using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.World;

// Knows the shape of the land in the picture. Everything that changes this shape comes from outside: the land of the rules, track, what stands
// on the land, and the gullies of the design in a workshop, which are null in a game.
internal sealed class ShownLand(Func<Relief> rules, Func<IEnumerable<BuiltTrack>> track, Func<Surroundings> standing, Func<GullyRecipe?> gullies)
{
    // The land of a workshop, which it shows in place of that of the rules.
    public Relief? Shaped { get; set; }
    public Relief Land => Shaped ?? rules();
    public GullyRecipe? Gullies => gullies();

    // How high the land is at a place, with the cuttings and banks around track.
    public float HeightAt(double x, double y) => (float)Worked(track().Where(t => t.Path.Within(x, y, Earthworks.Notice)),
        new((int)x, (int)y, (int)x + 1, (int)y + 1)).At(x, y).Height;

    // Where a line of sight meets the land. Plain is where it comes to the plain and lean how far it goes sideways for every metre that it
    // goes up. It begins at the height from.
    public Vector2 Meet(Vector2 plain, Vector2 lean, float from)
    {
        var start = plain + lean * from;
        // Craters lie below the plain. There the line goes on behind it.
        var line = new Rect2(plain, 0, 0).Expand(start).Expand(plain + lean * Land.Lowest).Grow((float)Earthworks.Notice);
        var near = track().Where(t => t.Path.Within(line.GetCenter().X, line.GetCenter().Y, line.Size.Length() / 2));
        var window = new Transport.World.Window((int)line.Position.X, (int)line.Position.Y, (int)line.End.X, (int)line.End.Y);
        var (x, y) = Worked(near, window).Hit(start.X, start.Y, from, -lean.X, -lean.Y);
        return new((float)x, (float)y);
    }

    private Earthworks Worked(IEnumerable<BuiltTrack> near, Transport.World.Window window) => new(Land, [.. near], Gullies, standing().Near(window));
}
