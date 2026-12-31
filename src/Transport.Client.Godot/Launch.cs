using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

// Options for starting the client. Maps are random, so none of them expects anything at an exact place.
public partial class Main
{
    private void Look(int x, int z, float size, float turn = -0.24f)
    {
        (zoom, yaw) = (size, turn);
        Face(x, z);
        PositionCamera();
    }

    private async Task RunArguments(string[] args)
    {
        string? After(string name) => Array.IndexOf(args, name) is >= 0 and var at ? args[at + 1] : null;
        static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        uint? seed = After("--seed") is { } given ? uint.Parse(given) : null;
        // What new worlds are like: --mountains flat, low, medium or tall, and none, few, medium or many for the others.
        (mountains, hills, ravines, lakes, craters) = (After("--mountains") ?? mountains, After("--hills") ?? hills, After("--ravines") ?? ravines, After("--lakes") ?? lakes, After("--craters") ?? craters);
        // How high all land is and how much of a slope trains feel, both in percent.
        tuned = [.. new[] { "--land-height", "--slope-weight" }.Where(name => After(name) != null).SelectMany(name => new[] { name, After(name)! })];

        // For pictures of ravines: --cliffs and limestone, basalt, slate, oxide or plain. The view opens at one of them.
        if (After("--cliffs") is { } rocks) Cliffs.Texture = rocks;

        // Development tools: --mountain-workshop low, medium or tall, --crater-workshop and --tear-workshop. --design FILE starts from a saved design.
        string? shop = OS.IsDebugBuild() ? After("--mountain-workshop") : null;
        bool shells = OS.IsDebugBuild() && args.Contains("--crater-workshop");
        bool tears = OS.IsDebugBuild() && args.Contains("--tear-workshop");
        if (shop != null || shells || tears)
        {
            await Dress();
            OpenWorkshop(tears ? WorkshopKind.Tears : shells ? WorkshopKind.Craters : WorkshopKind.Mountains, shells || tears ? Mountains.Flat : Enum.Parse<Mountains>(shop!, true), seed ?? Seed);
            if (After("--design") is { } design) OpenDesign(design);
            if (args.Contains("--gray")) ToggleGray();
        }
        else if (After("--open") is { } file) await ReadGame(file);
        // The forest line as a world to play in.
        else if (args.Contains("--pine")) await Enter(await Create("--pine-crossing", "--seed", $"{seed ?? Seed}", "--craters", craters));
        else await MakeGame(seed ?? (uint)Random.Shared.Next(1, 1_000_000));

        if (args.Contains("--cliffs") && Cliffs.Find(railway.Land) is var (cliffX, cliffY)) Look(cliffX, cliffY, 300);

        // Nothing has colors yet if the file could not be opened.
        await Dress();
        // The game starts with perspective. Workshops do not.
        if (workshop == null) TogglePerspective();
        // For pictures of the old look: --look comic.
        if (After("--look") == "comic") { textured = false; Tint(); }
        if (args.Contains("--overview")) ShowAll();
        // For pictures of a later moment: --ticks N.
        if (After("--ticks") is { } later) Advance(int.Parse(later));
        // For pictures of the first actor of a kind, wherever it stands on this map: --actor KIND HEIGHT.
        int actor = Array.IndexOf(args, "--actor");
        if (actor >= 0)
        {
            var kind = Enum.Parse<ActorKind>(args[actor + 1], true);
            var place = railway.Industry.Actors.First(a => a.Kind == kind);
            Look(place.X, place.Y, Number(args[actor + 2]));
        }
        // For pictures of the window of a train: --train N.
        if (After("--train") is { } shown) inspector.Choose(int.Parse(shown), null);
        // For pictures of the window of a route and of the list of routes: --route N and --routes.
        if (After("--route") is { } line) inspector.Choose(new Inspector.Chosen(Route: int.Parse(line)));
        if (args.Contains("--routes")) { Refresh(); bar.ShowTrains(); }
        // For pictures of other windows: --window actor or yard and its number.
        int window = Array.IndexOf(args, "--window");
        if (window >= 0)
        {
            int number = int.Parse(args[window + 2]);
            if (args[window + 1] == "yard") inspector.Choose(null, null, null, number); else inspector.Choose(null, null, number);
        }
        // For pictures of the choice of a card: --cards.
        if (args.Contains("--cards")) { Refresh(); picker.Open(); }
        // For pictures of one place: --view X Z HEIGHT.
        int view = Array.IndexOf(args, "--view");
        if (view >= 0) Look(int.Parse(args[view + 1]), int.Parse(args[view + 2]), Number(args[view + 3]));
        // For pictures of a map of the land: --map NAME.
        if (After("--map") is { } map) scenery.Ground.ShowMap(map);
        // For pictures of the plan view: --plan.
        if (args.Contains("--plan")) { TogglePlan(); Swing(SwingSeconds); }
        // For pictures of a tool in the hand of the player: --tool NAME.
        if (After("--tool") is { } held) Take(Enum.Parse<Tool>(held, true));
    }
}
