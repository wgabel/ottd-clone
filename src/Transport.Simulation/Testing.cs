using Transport.World;

namespace Transport.Simulation;

// Help for trying the game out. TODO: remove before the final game, together with "debug goods" in Session.cs and
// CommandHelp.cs and the button in TopBar.cs.
public sealed partial class Railway
{
    public const int TestGoods = 100;

    // Puts so many tonnes of every resource into the homestead.
    public string? AddTestGoods()
    {
        if (!Rules.Industry) return "Only the complete game has a homestead. Create a world with --game.";
        if (Industry.Stored.Any(t => t > 1_000_000)) return "Your homestead holds more than enough.";
        Industry.Store([.. Industry.Stored.Select(t => t + TestGoods)]);
        return null;
    }
}
