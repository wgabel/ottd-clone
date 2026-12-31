using System;
using Transport.Persistence;

// Puts the land of the design into the picture, in place of that of the empty world.
internal sealed class DesignedLand(Draft draft, Func<Session> world, ShownLand shown, WorldCamera camera)
{
    // Whether the land is a gray relief.
    public bool Gray { get; private set; }

    // The camera stays where it is.
    public void Show()
    {
        if (shown.Shaped == null || shown.Shaped.Recipe != draft.Land) shown.Shaped = new(world().Seed, world().Railway.Rules.Land, draft.Land);
        // The camera must see down to the lowest land.
        camera.Place();
        Ink.Rock(draft.Rock, shown.Land);
        Paint();
    }

    // The same design in another world.
    public void Renew()
    {
        shown.Shaped = null;
        Show();
    }

    public void ToggleGray()
    {
        Gray = !Gray;
        Paint();
    }

    public void Remove()
    {
        shown.Shaped = null;
        Ink.Relief(null);
    }

    private void Paint() => Ink.Relief(Gray ? shown.Land : null);
}
