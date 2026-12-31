using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Opens worlds behind the loading screen. Pure work runs on a worker. What needs the engine runs here in small parts with a
// picture between them. The order of steps and their times never change the world.
public partial class Main
{
    private readonly LoadingScreen loading = new();
    // Files of a movie must show the finished world from the first picture on, so then nothing waits for pictures.
    private static readonly bool filmed = Godot.Engine.GetWriteMoviePath() != "";
    // Nothing has colors before the first world.
    private bool bare = true;

    // Waits until the screen was drawn once more.
    private async Task Frame() { if (!filmed) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    private async Task<T> Work<T>(Func<T> work)
    {
        if (filmed) return work();
        var task = Task.Run(work);
        while (!task.IsCompleted) await Frame();
        return await task;
    }

    // Runs all parts and lets the screen be drawn about 30 times a second.
    private async Task Spread(IEnumerable<object?> parts)
    {
        ulong since = Time.GetTicksMsec();
        foreach (var _ in parts)
        {
            if (Time.GetTicksMsec() - since < 30) continue;
            await Frame();
            since = Time.GetTicksMsec();
        }
    }

    // Everything else stands still meanwhile, also the game and the keys. If entering fails, the current game goes on.
    private async Task Load(string title, Func<Task> enter)
    {
        ProcessMode = ProcessModeEnum.Disabled;
        // Nobody sees the world behind the screen, and drawing it would hold up the lines and the work.
        GetViewport().Disable3D = true;
        loading.Open(title);
        // The first of these pictures is only the one that was already on its way.
        await Frame();
        await Frame();
        string? told = null;
        try
        {
            try { await enter(); }
            catch (Exception e)
            {
                GD.PushError(e.ToString());
                Tell($"Could not load this world. {e.Message}");
            }
            // The message is shown from the end of loading on, however long that takes.
            told = notices.Text;
            await Dress();
            await FinishScenery();
            loading.Begin("Drawing the first picture");
            await Frame();
            await Frame();
            GetViewport().Disable3D = false;
            Refresh();
            await Frame();
            await Frame();
        }
        finally
        {
            GetViewport().Disable3D = false;
            loading.Close();
            ProcessMode = ProcessModeEnum.Inherit;
            playback.Elapsed();
            if (told != null) Tell(told);
        }
    }

    private void Began(WorldStep step) => loading.Begin(step switch
    {
        WorldStep.Land => "Shaping the land",
        WorldStep.Places => "Placing cities and industries",
        _ => "Laying old roads"
    });

    // The session belongs to the worker until it is finished.
    private Task<Session> Create(params string[] options) => Work(() => Session.Create(options, Began));

    // Draws what the new world needs and then changes to it.
    private async Task Enter(Session next)
    {
        await Dress();
        if (!next.Railway.Industry.Actors.IsEmpty)
        {
            loading.Begin("Building cities and industries");
            // Lays main roads, looks for land for the whole city and plans its buildings.
            (roads.Prepared, cityLook.Prepared) = await Work(() =>
            {
                var laid = ShownRoads.Plan(next);
                return (laid, CityLook.Plan(next, laid.Pieces));
            });
            await Spread(places.Prepare(next.Railway));
        }
        Start(next);
    }

    private async Task Dress()
    {
        if (!bare) return;
        loading.Begin("Drawing plants and colors");
        await Spread(Coloring());
    }

    // Waits for the ground and all trees in view without stopping the screen.
    private async Task FinishScenery()
    {
        if (filmed) { ShowScenery(true); return; }
        loading.Begin("Painting the ground");
        scenery.Ground.Patient = true;
        try
        {
            while (true)
            {
                AimScenery(false);
                if (scenery.Ground.Painted) break;
                await Frame();
            }
        }
        finally { scenery.Ground.Patient = false; }
        loading.Begin("Growing forests");
        while (true)
        {
            scenery.Advance(12);
            var (ready, all) = scenery.Progress;
            loading.Say($"Growing forests, {ready} of {all}");
            if (ready == all) break;
            await Frame();
        }
        if (top != scenery.Top || low != scenery.Low) PlaceCamera();
    }

    // The paint and the models that every world needs. Only once, when the client starts.
    private async Task Prepare()
    {
        loading.Begin("Preparing models and paint");
        await Work(() => { Parallel.Invoke(ActorGround.Prepare, Ink.Prepare, Terrain.Prepare); return Splats.Data; });
        var palette = Palette.Comic;
        posts = new();
        scenery = new();
        await Frame();
        models = new(palette);
        await Frame();
        places = new(palette);
        await Frame();
    }
}
