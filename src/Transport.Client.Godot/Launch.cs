using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Presentation;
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
        (mountains, hills, ravines, lakes, craters, riftAmount) = (After("--mountains") ?? mountains, After("--hills") ?? hills, After("--ravines") ?? ravines, After("--lakes") ?? lakes, After("--craters") ?? craters, After("--rifts") ?? riftAmount);

        // A trial: rocks along one ravine, with --cliffs and limestone, basalt, slate, oxide or plain.
        string? rocks = OS.IsDebugBuild() ? After("--cliffs") : null;
        CliffLand.On = rocks != null;

        // Development tools: --mountain-workshop low, medium or tall, --crater-workshop and --tear-workshop. --design FILE starts from a saved design.
        string? shop = OS.IsDebugBuild() ? After("--mountain-workshop") : null;
        bool shells = OS.IsDebugBuild() && args.Contains("--crater-workshop");
        bool tears = OS.IsDebugBuild() && args.Contains("--tear-workshop");
        if (shop != null || shells || tears)
        {
            await Dress(this.shown);
            OpenWorkshop(tears ? WorkshopKind.Tears : shells ? WorkshopKind.Craters : WorkshopKind.Mountains, shells || tears ? Mountains.Flat : Enum.Parse<Mountains>(shop!, true), seed ?? Seed);
            if (After("--design") is { } design) OpenDesign(design);
            if (args.Contains("--gray")) ToggleGray();
        }
        else if (After("--open") is { } file) await ReadGame(file);
        // The forest line as a world to play in.
        else if (args.Contains("--pine")) await Enter(await Create("--pine-crossing", "--seed", $"{seed ?? Seed}", "--craters", craters, "--style", "autumn-steppe"));
        else await MakeGame(seed ?? (uint)Random.Shared.Next(1, 1_000_000));

        if (rocks != null)
        {
            var cliffs = new Cliffs(railway.Land, rocks);
            AddChild(cliffs);
            if (cliffs.Middle is var (x, y)) Look(x, y, 300);
        }

        // Nothing has colors yet if the file could not be opened.
        await Dress(this.shown);
        // For pictures of the old look: --look comic.
        if (After("--look") == "comic") { textured = false; Tint(); }
        if (After("--style") is { } style) Wear(Enum.Parse<MapStyle>(style, true));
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
        // For pictures of other windows: --window actor, rift or cell and its number.
        int window = Array.IndexOf(args, "--window");
        if (window >= 0)
        {
            int number = int.Parse(args[window + 2]);
            if (args[window + 1] == "rift") inspector.Choose(null, null, rift: number);
            else if (args[window + 1] == "cell") inspector.Choose(null, null, cell: number - 1);
            else inspector.Choose(null, null, number);
        }
        // For pictures of one place: --view X Z HEIGHT.
        int view = Array.IndexOf(args, "--view");
        if (view >= 0) Look(int.Parse(args[view + 1]), int.Parse(args[view + 2]), Number(args[view + 3]));
        // For pictures of a map of the land: --map NAME.
        if (After("--map") is { } map) scenery.Ground.ShowMap(map);
        // For pictures of a tool in the hand of the player: --tool NAME.
        if (After("--tool") is { } held) Take(Enum.Parse<Tool>(held, true));
    }
}
