using System;
using System.Linq;
using Transport.Persistence;

// Finds the next place that is worth seeing in a workshop. For each world they come in the same order.
internal sealed class PlaceSearch(Draft draft, Func<Session> world, ShownLand shown)
{
    private int next;
    // What the tear workshop showed at the last search.
    private TearPlace? tear;

    // Whether the design shows something else now, which has places of its own.
    public bool Outdated => draft.Design is TearDesign design && design.Shown != tear;

    public void Restart() => next = 0;

    // Goes deep into another region of mountains or craters. The best of some random places always is in one. Giants are rare, so
    // finding a summit takes more of them.
    public (int X, int Y, float Size) Next()
    {
        if (Outdated) Restart();
        var design = draft.Design;
        tear = (design as TearDesign)?.Shown;
        uint seed = world().Seed;
        var random = new Random(next++);
        var (x, y) = Enumerable.Range(0, design.View > 850 ? 400 : 40).Select(_ => (X: random.Next(-20000, 20000), Y: random.Next(-20000, 20000)))
            .MaxBy(p => design.Region(seed, p.X, p.Y));
        // Some land knows better where there is something to see.
        if (shown.Land.Sight(x, y) is { } sight) (x, y) = ((int)sight.X, (int)sight.Y);
        return (x, y, design.View);
    }
}
