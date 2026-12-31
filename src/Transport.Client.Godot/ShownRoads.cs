using System;
using System.Collections.Immutable;
using Transport.Persistence;
using Transport.Presentation;

// Holds the pieces of old and main roads that can be seen. They never change, so they are cut once for each game.
internal sealed class ShownRoads(Func<Session> game)
{
    internal sealed record RoadPlan(Session Game, ImmutableArray<RoadPiece> Pieces);

    private RoadPlan? plan;
    // Made behind a loading screen, because it takes a moment.
    public RoadPlan? Prepared { private get; set; }

    // Pure work that a worker can do.
    public static RoadPlan Plan(Session of) => new(of, OldRoads.Pieces(of.Roads, of.CityFields?.Roads));

    public ImmutableArray<RoadPiece> Now()
    {
        if (!ReferenceEquals(plan?.Game, game())) (plan, Prepared) = (ReferenceEquals(Prepared?.Game, game()) ? Prepared! : Plan(game()), null);
        return plan!.Pieces;
    }
}
