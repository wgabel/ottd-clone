using System.Text.Json.Nodes;
using Transport.Persistence;
using Transport.Simulation;

// Checks for depots and trains. Small cases compare against distances and ticks worked out by hand. Random railways
// compare the occupied blocks with the ground under each train, and one long run with many short ones and reloads.
internal static class TrainTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    private static Session Game(string options, params string[] commands)
    {
        var game = Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none", .. options.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);
        foreach (string command in commands) game.Apply(command.Split(' '));
        return game;
    }
    private static string? Try(Session game, string command)
    {
        try { game.Apply(command.Split(' ')); return null; }
        catch (InvalidDataException e) { return e.Message; }
    }
    private static TrainView Train(Session game, int id) => game.Railway.Trains.Single(t => t.Id == id);
    // Front of a train on a straight along the x axis in millimetres, or -1 inside a depot.
    private static long X(Session game, int id) => game.Railway.PoseInTrain(id, 0) is { } p ? (long)Math.Round(p.X * 1000) : -1;
    private static string[] NewTrain(int id, int depot, int wagons) =>
        [$"train create {depot}", $"train attach {id} locomotive", .. wagons > 0 ? new[] { $"train attach {id} open {wagons}" } : []];

    internal static void Run()
    {
        Journeys();
        SignalsAndJunctions();
        Accidents();
        Editing();
        Saves();
        PassedSignal();
        RandomTraffic();
    }

    private static void Journeys()
    {
        var game = Game("", ["track build 0 0 600 0", "depot add 0 0", "depot add 599 1", .. NewTrain(1, 1, 4)]);
        Check(Try(game, "train send 1 1") != null && Try(game, "train start 1") != null && Try(game, "train create 3") != null &&
            Try(game, "train attach 1 locomotive") != null && Try(game, "train detach 1 open 5") != null, "depot orders explain themselves");
        game.Apply(["train", "detach", "1", "locomotive"]);
        Check(Try(game, "train send 1 2")!.Contains("locomotive") && Train(game, 1) is { Locomotive: false, Wagons: 4, LengthMm: 52000 }, "no locomotive, no departure");
        game.Apply(["train", "attach", "1", "locomotive"]);
        game.Run(1000);
        Check(Train(game, 1) is { Depot: 1, Mode: TrainMode.Idle } && game.Railway.IsFree(0) && game.Tick == 1000, "a parked train waits for orders and occupies nothing");

        // Speed grows by 1.25 mm per tick each tick, so 400 ticks cover 1.25 * (1 + ... + 400) = 100,250 mm. Then 500 mm each.
        game.Apply(["train", "send", "1", "2"]);
        game.Run(1);
        Check(Train(game, 1) is { Depot: null, SpeedUm: 1250 } && !game.Railway.IsFree(0), "departure occupies the first block");
        game.Run(399);
        Check(X(game, 1) == 100250 && Train(game, 1).SpeedUm == 500000 && game.Railway.PoseInTrain(1, 65000)!.Value.X == 35.25 &&
            game.Railway.PoseInTrain(1, 101000) == null, "20 seconds to full speed");
        // The front needs 564.75 m more until the last wagon is inside, which is 1129.5 ticks.
        game.Run(1129);
        Check(Train(game, 1) is { Depot: null } && game.Railway.PoseInTrain(1, 0) == null && !game.Railway.IsFree(0), "the last wagon still occupies the block");
        game.Run(1);
        Check(Train(game, 1) is { Depot: 2, Destination: null, Mode: TrainMode.Idle, SpeedUm: 0 } && game.Railway.IsFree(0), "arrival frees the block");
        game.Apply(["train", "send", "1", "1"]);
        game.Run(1530);
        Check(Train(game, 1).Depot == 1, "the way back leaves front first and takes the same time");

        // Braking from full speed takes 199 ticks and 2.5 * (199 + ... + 1) = 49,750 mm.
        game.Apply(["train", "send", "1", "2"]);
        game.Run(500);
        long before = X(game, 1);
        game.Apply(["train", "stop", "1"]);
        game.Run(199);
        bool rolling = Train(game, 1).SpeedUm == 2500;
        game.Run(1000);
        Check(rolling && X(game, 1) - before == 49750 && Train(game, 1) is { Mode: TrainMode.Idle, SpeedUm: 0 } && !game.Railway.IsFree(0),
            "stopping takes 50 m and keeps the block");
        game.Apply(["train", "start", "1"]);
        game.Run(2000);
        Check(Train(game, 1).Depot == 2 && Try(game, "train start 1") != null, "a stopped train continues to its destination");

        var fast = Game("--speed 40 --acceleration 100 --braking 200 --vehicle-length 20",
            ["track build 0 0 5000 0", "depot add 0 0", "depot add 5000 0", .. NewTrain(1, 1, 0), "train send 1 2"]);
        fast.Run(800);
        Check(Train(fast, 1).SpeedUm == 2000000 && X(fast, 1) == 801000 && Train(fast, 1).LengthMm == 20000, "other train settings");
        // The way starts at the signal once the tail has passed it. Track behind that goes on straight, but not out of a depot.
        var signal = Game("", ["track build 0 0 900 0", "signal add 300 0", "depot add 0 0", "depot add 900 0", .. NewTrain(1, 1, 1), "train send 1 2"]);
        while (X(signal, 1) < 326000) signal.Run(1);
        Check(Math.Abs(signal.Railway.PoseInTrain(1, 30000)!.Value.X - (X(signal, 1) / 1000.0 - 30)) < 0.002 &&
            signal.Railway.OpenEnds.Count() == 2 && signal.Railway.DepotNear(new(898, 1))?.Id == 2 && signal.Railway.DepotNear(new(890, 0)) == null,
            "places behind a train and near a depot");
        new RailScenario { Speed = 129 }.Validate();
        try { new RailScenario { Speed = 130 }.Validate(); throw new Exception("too fast"); } catch (ArgumentException) { }
        Console.WriteLine("PASS trains are too slow to pass through each other");
    }

    // A straight from 0 to 600 with a second track, joined at x = 150 and 450, and signals at both ends of both tracks.
    private static readonly string[] Loop = ["track build 0 0 600 0", "track build 150 0 190 14", "track build 190 14 230 28",
        "track build 230 28 370 28", "track build 370 28 450 0", "signal add 200 0", "signal add 400 0", "signal add 235 28",
        "signal add 365 28", "depot add 0 0", "depot add 600 0"];

    private static void SignalsAndJunctions()
    {
        // A parked block holder: train 1 stops behind the signal at x = 300.
        var line = Game("", ["track build 0 0 900 0", "signal add 300 0", "signal add 700 0", "depot add 0 0", "depot add 900 0",
            .. NewTrain(1, 1, 1), .. NewTrain(2, 1, 1), "train send 1 2", "train send 2 2"]);
        line.Run(100);
        Check(Train(line, 1).Depot == null && Train(line, 2) is { Depot: 1, WaitingBlock: 0 } waits && waits.WaitTicks == 99, "the lower number leaves first and the other waits inside");
        while (X(line, 1) < 350000) line.Run(1);
        line.Apply(["train", "stop", "1"]);
        // Train 1 left block 1 with its last wagon at x = 326, before it was stopped.
        line.Run(100);
        Check(line.Railway.Trains[1].Depot == null, "a block is free once the last wagon has left");
        long full = 0;
        while (Train(line, 2).SpeedUm > 0 || Train(line, 2).Depot != null)
        {
            if (Train(line, 2).SpeedUm == 500000) full = X(line, 2);
            line.Run(1);
        }
        Check(X(line, 2) == 300000 && Train(line, 2).WaitingBlock == 1 && Train(line, 2).Blocks.SequenceEqual([0]) && full is > 249000 and <= 250250,
            "a train brakes at the last moment and stops exactly at a red signal");
        Check(!line.Railway.IsGreen(line.Railway.Signals[0], true) && !line.Railway.IsGreen(line.Railway.Signals[0], false) &&
            line.Railway.IsGreen(line.Railway.Signals[1], true) && !line.Railway.IsGreen(line.Railway.Signals[1], false), "lights show the block behind the signal");
        line.Apply(["train", "start", "1"]);
        line.Run(5000);
        Check(line.Railway.Trains.All(t => t.Depot == 2), "a waiting train continues when the block is free");

        // 26 vehicles of 13 m cover 338 m.
        var longer = Game("", ["track build 0 0 900 0", "signal add 300 0", "signal add 400 0", "signal add 500 0", "depot add 0 0", "depot add 900 0",
            .. NewTrain(1, 1, 25), "train send 1 2"]);
        while (X(longer, 1) < 600000) longer.Run(1);
        Check(Train(longer, 1).Blocks.SequenceEqual([0, 1, 2, 3]), "a long train occupies several blocks");
        while (X(longer, 1) < 638000) longer.Run(1);
        Check(Train(longer, 1).Blocks.SequenceEqual([1, 2, 3]), "blocks become free one by one from the rear");

        foreach (int wagons in new[] { 0, 4, 9 })
        {
            var loop = Game("", [.. Loop, .. NewTrain(1, 1, wagons), .. NewTrain(2, 2, wagons), "train send 1 2", "train send 2 1"]);
            bool detour = false;
            for (int i = 0; i < 4000; i++)
            {
                loop.Run(1);
                detour |= loop.Railway.PoseInTrain(2, 0) is { Y: > 27.9 };
                if (loop.Railway.PoseInTrain(1, 0) is { Y: not 0 }) throw new Exception("Train 1 left the straight track");
            }
            Check(detour && Train(loop, 1).Depot == 2 && Train(loop, 2).Depot == 1, $"trains with {wagons} wagons meet at a passing loop at the same time");
        }

        // Both tracks of the loop are taken, so a third train waits in front of the junction at x = 150.
        var third = Game("", [.. Loop, .. NewTrain(1, 1, 4), .. NewTrain(2, 1, 4), .. NewTrain(3, 1, 4), "train send 1 2"]);
        while (X(third, 1) < 300000) third.Run(1);
        third.Apply(["train", "stop", "1"]);
        third.Apply(["train", "send", "2", "2"]);
        while (third.Railway.PoseInTrain(2, 0) is not { Y: > 27.9, X: > 310 }) third.Run(1);
        third.Apply(["train", "stop", "2"]);
        third.Run(300);
        third.Apply(["train", "send", "3", "2"]);
        third.Run(3000);
        Check(X(third, 3) == 150000 && Train(third, 3) is { WaitingBlock: 1, SpeedUm: 0 }, "no free way, so the train waits before the junction");
        third.Apply(["train", "start", "2"]);
        third.Run(4000);
        Check(Train(third, 2).Depot == 2 && Train(third, 3).Depot == 2 && Train(third, 1).Depot == null, "the longer way serves while the shorter is taken");

        // A turning loop brings a train back to where it came from, facing the other way.
        var turn = Game("", ["track build 0 0 200 0", "track build 200 0 260 60", "track build 260 60 200 120", "track build 200 120 120 0",
            "track build 60 0 20 20", "depot add 0 0", "depot add 20 20", .. NewTrain(1, 1, 2), "train send 1 2"]);
        turn.Run(5000);
        Check(Train(turn, 1).Depot == 2, "a turning loop turns a train round");
    }

    private static void Accidents()
    {
        // The second block is 20 m long. The train may ask about the last one only once it is inside, too late to brake.
        string[] track = ["track build 0 0 900 0", "signal add 300 0", "signal add 320 0", "depot add 0 0", "depot add 900 0"];
        var game = Game("", [.. track, .. NewTrain(1, 1, 1), .. NewTrain(2, 1, 1), "train send 1 2"]);
        while (X(game, 1) < 347000) game.Run(1);
        game.Apply(["train", "stop", "1"]);
        game.Run(400);
        long rear = X(game, 1) - 26000;
        game.Apply(["train", "send", "2", "2"]);
        bool shared = false;
        while (Train(game, 2).Mode == TrainMode.Running)
        {
            game.Run(1);
            shared |= Train(game, 2).Mode == TrainMode.Running && Train(game, 2).Blocks.Contains(2);
        }
        Check(shared && Train(game, 1).Mode == TrainMode.Crashed && Train(game, 2) is { Mode: TrainMode.Crashed, SpeedUm: 0 } &&
            X(game, 2) - rear is >= 0 and < 500, "a train that cannot brake passes a red signal and hits the one behind it");
        long place = X(game, 2);
        Check(Try(game, "train start 2")!.Contains("crashed") && Try(game, "train stop 1") != null, "crashed trains obey no orders");
        game.Run(100000);
        Check(X(game, 2) == place && !game.Railway.IsFree(2), "crashed trains keep the track");
        game.Apply(["train", "remove", "1"]);
        game.Apply(["train", "remove", "2"]);
        Check(Enumerable.Range(0, 3).All(game.Railway.IsFree) && game.Railway.TrainCount == 0 && Try(game, "train create 1") == null &&
            game.Railway.Trains[0].Id == 3, "removing trains frees the track and numbers are not used again");

        // Without the short block nothing happens in the same situation.
        var safe = Game("", [track[0], track[1], track[3], track[4], .. NewTrain(1, 1, 1), .. NewTrain(2, 1, 1), "train send 1 2"]);
        while (X(safe, 1) < 347000) safe.Run(1);
        safe.Apply(["train", "stop", "1"]);
        safe.Run(400);
        safe.Apply(["train", "send", "2", "2"]);
        safe.Run(5000);
        Check(X(safe, 2) == 300000 && safe.Railway.Trains.All(t => t.Mode != TrainMode.Crashed), "a long block prevents the same collision");

        // 45 vehicles cover 585 m, more than the way round the loop.
        string[] balloon = ["track build -500 0 200 0", "track build 200 0 260 60", "track build 260 60 200 120", "track build 200 120 120 0",
            "track build 60 0 20 20", "depot add -500 0", "depot add 20 20"];
        var snake = Game("", [.. balloon, .. NewTrain(1, 1, 44), "train send 1 2"]);
        snake.Run(8000);
        Check(Train(snake, 1).Mode == TrainMode.Crashed, "a train longer than its loop runs into itself");
    }

    private static void Editing()
    {
        var game = Game("", ["track build 0 0 900 0", "signal add 300 0", "signal add 600 0", "depot add 0 0", "depot add 900 0", .. NewTrain(1, 1, 2), "train send 1 2"]);
        while (X(game, 1) < 100000) game.Run(1);
        string before = game.ToJson();
        foreach (string command in new[] { "signal add 100 0", "signal remove 300 0", "signal turn 300 0", "track build 200 0 240 20", "track undo",
            "depot remove 1", "track build 900 0 940 0" })
            if (Try(game, command) == null || game.ToJson() != before) throw new Exception($"Changed occupied track: {command}");
        Check(true, "occupied track cannot be changed");
        // New signals in free track change the number of every later block and piece. Track elsewhere is always fine.
        foreach (string command in new[] { "signal add 700 0", "signal turn 600 0", "track build 0 100 200 100", "track build 500 0 540 20" }) game.Apply(command.Split(' '));
        Check(Train(game, 1).Blocks.SequenceEqual([0]) && Session.FromJson(game.ToJson()).ToJson() == game.ToJson(), "free track can be changed under way");
        // The signal at 600 now lets trains pass this way only. Turn it against them.
        game.Apply(["signal", "turn", "600", "0"]);
        game.Run(3000);
        Check(X(game, 1) == 300000 && Train(game, 1) is { Mode: TrainMode.Lost, SpeedUm: 0 }, "a train without a way stops at the next signal");
        game.Apply(["signal", "turn", "600", "0"]);
        game.Run(1000);
        Check(X(game, 1) == 300000, "it does not continue by itself");
        game.Apply(["train", "start", "1"]);
        game.Run(3000);
        Check(Train(game, 1).Depot == 2, "the player starts it again");

        game.Apply(["train", "send", "1", "1"]);
        game.Apply(["depot", "remove", "1"]);
        game.Run(10);
        Check(Train(game, 1) is { Mode: TrainMode.Lost, Depot: 2 } && Try(game, "depot remove 2") != null, "a train stays inside if its destination is gone");
        Check(Try(game, "track undo") == null && Try(game, "track undo") == null && Try(game, "track undo")!.Contains("signal"), "undo skips nothing");
        game = Game("", "track build 0 0 100 0", "depot add 0 0");
        Check(Try(game, "track undo")!.Contains("depot") && Try(game, "track build 0 0 -40 0")!.Contains("depot") && Try(game, "depot add 50 0") != null &&
            Try(game, "depot add 0 0") != null && Try(game, "depot remove 1") == null && Try(game, "track undo") == null, "depots need an open end and protect it");
    }

    private static void Saves()
    {
        var game = Game("", [.. Loop, .. NewTrain(1, 1, 4), .. NewTrain(2, 2, 9), .. NewTrain(3, 1, 0), "train send 1 2", "train send 2 1", "train send 3 2"]);
        for (int i = 0; i < 60; i++)
        {
            game.Run(37);
            string json = game.ToJson();
            var copy = Session.FromJson(json);
            if (copy.ToJson() != json || !copy.Railway.Trains.Select(Text).SequenceEqual(game.Railway.Trains.Select(Text))) throw new Exception($"Reload differs at {game.Tick}");
            copy.Run(500);
            var on = Session.FromJson(json);
            for (int t = 0; t < 500; t++) on.Run(1);
            if (copy.ToJson() != on.ToJson()) throw new Exception($"Continuation differs from {game.Tick}");
        }
        game.Run(4000);
        Check(game.Railway.Trains.All(t => t.Mode == TrainMode.Idle && t.Depot != null), "60 saves on the way continue exactly, in one run or tick by tick");

        game = Game("", [.. Loop, .. NewTrain(1, 1, 4), .. NewTrain(2, 2, 4), "train send 1 2"]);
        game.Run(500);
        string text = game.ToJson();
        int kinds = 0;
        void Damaged(string name, Action<JsonNode> change)
        {
            var node = JsonNode.Parse(text)!;
            change(node["Railway"]!);
            kinds++;
            try { Session.FromJson(node.ToJsonString()); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Accepted a save with {name}");
        }
        Damaged("no depots", n => n["Depots"] = null);
        Damaged("a depot on a junction", n => n["Depots"]![0]!["At"]!["AtMm"] = 150000);
        Damaged("two depots in one place", n => n["Depots"]![1]!["At"]!["AtMm"] = 0);
        Damaged("a depot on no track", n => n["Depots"]![1]!["At"]!["Track"] = 9);
        Damaged("a used depot number", n => n["NextDepot"] = 2);
        Damaged("a used train number", n => n["NextTrain"] = 2);
        Damaged("repeated train numbers", n => n["Trains"]![1]!["Id"] = 1);
        Damaged("a missing train", n => n["Trains"]![0] = null);
        Damaged("no locomotive", n => n["Trains"]![0]!["Locomotive"] = false);
        Damaged("negative wagons", n => n["Trains"]![1]!["Cars"]![0] = -1);
        Damaged("excessive speed", n => n["Trains"]![0]!["SpeedUm"] = 500001);
        Damaged("a front beyond the way", n => n["Trains"]![0]!["FrontUm"] = 900000000);
        Damaged("a train outside its way", n => n["Trains"]![0]!["FrontUm"] = -1);
        Damaged("a train on no track", n => n["Trains"]![0]!["Way"] = new JsonArray());
        Damaged("a broken way", n => n["Trains"]![0]!["Way"]!.AsArray().RemoveAt(1));
        Damaged("part of a piece", n => n["Trains"]![0]!["Way"]![0]!["ToMm"] = 100000);
        Damaged("a train inside and outside", n => n["Trains"]![0]!["Depot"] = 1);
        Damaged("an unknown depot", n => n["Trains"]![1]!["Depot"] = 7);
        Damaged("no destination", n => n["Trains"]![0]!["Destination"] = null);
        Damaged("a wait in the future", n => n["Trains"]![0]!["WaitSince"] = 501);
        Damaged("an unknown mode", n => n["Trains"]![0]!["Mode"] = "Flying");
        Console.WriteLine($"PASS reject {kinds} kinds of damaged trains and depots");
    }

    private static string Text(TrainView t) => $"{t with { Blocks = [] }} {string.Join(',', t.Blocks)}";

    private static readonly string[] Steel = ["--game", "--start-track", "20000", "--start-locomotives", "10", "--start-wagons", "80", "--wagon-limit", "20"];

    // Signals so close together that a train passes a red one. It must ask about the next one, just like after loading.
    private static void PassedSignal()
    {
        var game = Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]);
        foreach (string command in new[] { "track build 0 0 1000 0", "track build 430 0 530 60", "signal add 400 0", "signal add 410 0", "signal add 460 0",
            "depot add 0 0", "depot add 1000 0", "depot add 530 60", "train create 3", "train attach 1 locomotive", "train attach 1 open 1", "train send 1 1" })
            if (Try(game, command) is { } error) throw new Exception($"{command}: {error}");
        game.Run(100);
        foreach (string command in new[] { "train stop 1", "train create 1", "train attach 2 locomotive", "train attach 2 open 8", "train send 2 2" })
            if (Try(game, command) is { } error) throw new Exception($"{command}: {error}");
        var again = Session.FromJson(game.ToJson());
        long slowest = long.MaxValue;
        for (int tick = 0; tick < 1500; tick++)
        {
            game.Run(1);
            again = Session.FromJson(again.ToJson());
            again.Run(1);
            if (game.ToJson() != again.ToJson()) throw new Exception($"A reloaded game differs at {game.Tick}");
            if (tick > 100) slowest = Math.Min(slowest, game.Railway.Trains[1].SpeedUm);
        }
        Check(slowest > 0, "a train that passed a red signal goes on at the next free one");
    }

    private static void RandomTraffic()
    {
        int arrivals = 0, crashes = 0, waits = 0, moves = 0, lost = 0;
        Parallel.For(0, 120, seed =>
        {
            int arrived = 0, crashed = 0, waited = 0, moved = 0, stranded = 0;
            var rng = new Random(seed);
            // Some worlds have actors. Their railways lie around a steelworks.
            bool steel = seed % 5 == 0;
            var game = Session.Create(["--seed", $"{seed}", "--mountains", "flat", "--lakes", "none", "--craters", "none", .. steel ? Steel : []]);
            var railway = game.Railway;
            var (cx, cy) = steel && railway.Industry.Actors[2] is var works ? (works.X, works.Y) : (0, 0);
            BuildPoint Any()
            {
                if (railway.Tracks.IsEmpty || rng.Next(6) == 0) return new(cx + rng.Next(-300, 301), cy + rng.Next(-300, 301));
                var path = railway.Tracks[rng.Next(railway.Tracks.Length)].Path;
                var p = path.PointAt(rng.Next(3) switch { 0 => 0, 1 => path.LengthMm, _ => rng.NextInt64(path.LengthMm + 1) });
                return new((int)Math.Round(p.X), (int)Math.Round(p.Y));
            }
            string Command()
            {
                var (a, b) = (Any(), Any());
                int train = rng.Next(1, 12), depot = rng.Next(1, 9);
                return rng.Next(steel ? 40 : 32) switch
                {
                    < 8 => $"track build {a.X} {a.Y} {b.X} {b.Y}", < 11 => $"signal add {a.X} {a.Y}", 11 => $"signal add {a.X} {a.Y} --towards {b.X} {b.Y}",
                    12 => $"signal remove {a.X} {a.Y}", 13 => $"signal turn {a.X} {a.Y}", 14 => "track undo", < 18 => $"depot add {a.X} {a.Y}",
                    18 => $"depot remove {depot}", 19 => $"train stop {train}", < 22 => $"train start {train}", 22 => $"train remove {train}",
                    < 30 => $"train send {train} {depot}", 30 => $"track remove {a.X} {a.Y}", 31 => $"track remove {a.X} {a.Y} {b.X} {b.Y}", < 34 => $"station add {a.X} {a.Y}", 34 => $"station remove {depot}",
                    < 38 => $"train route {train} {Stop()} {Stop()}", 38 => $"contract accept {rng.Next(1, 4)}",
                    _ => $"track build {a.X} {a.Y} {a.X + rng.Next(-60, 61)} {a.Y + rng.Next(-60, 61)}"
                };
            }
            // Half of the stops have the usual orders and the others some of their own.
            string Stop() => rng.Next(1, 7) + (rng.Next(2) == 0 ? "" : (rng.Next(3) == 0 ? "-food-iron" : "-scrap-coal") + (rng.Next(3) == 0 ? "+steel+food" : "+scrap+iron"));
            // Most railways start with a passing loop, and all get a depot at every open end.
            if (seed % 4 != 0 && !steel) foreach (string command in Loop) game.Apply(command.Split(' '));
            for (int i = 0; i < 60; i++) if (Command() is var command && !command.StartsWith("track undo") && !command.StartsWith("track remove")) Try(game, command);
            foreach (var track in railway.Tracks)
                foreach (long mm in new[] { 0, track.Path.LengthMm })
                    if (track.Path.PointAt(mm) is var p) Try(game, $"depot add {Math.Round(p.X)} {Math.Round(p.Y)}");
            int[] depots = [.. railway.Depots.Select(d => d.Id)];
            // Worlds with actors begin with a first train.
            int first = steel ? 2 : 1;
            for (int id = first; id < first + 10 && depots.Length > 0; id++)
            {
                int depot = depots[rng.Next(depots.Length)];
                foreach (string command in NewTrain(id, depot, rng.Next(0, 9))) game.Apply(command.Split(' '));
                if (steel) foreach (string kind in new[] { "covered", "flat" }) game.Apply(["train", "attach", $"{id}", kind, $"{rng.Next(1, 4)}"]);
            }
            if (steel)
            {
                // Goods at every station and little coal in every second train.
                var node = System.Text.Json.Nodes.JsonNode.Parse(game.ToJson())!;
                foreach (var station in node["Railway"]!["Stations"]!.AsArray()) for (int r = 0; r < 5; r++) station!["Stock"]![r] = rng.Next(0, 60);
                foreach (var train in node["Railway"]!["Trains"]!.AsArray()) if (rng.Next(2) == 0) train!["RangeUm"] = rng.Next(0, 300) * 1_000_000L;
                game = Session.FromJson(node.ToJsonString());
                railway = game.Railway;
            }
            string start = game.ToJson();
            var log = new List<(string? Command, int Ticks)>();
            for (int i = 0; i < 60; i++)
            {
                // The player keeps parked trains busy.
                foreach (var idle in railway.Trains.Where(t => t is { Mode: TrainMode.Idle, Depot: not null }))
                    if ($"train send {idle.Id} {depots[rng.Next(depots.Length)]}" is var send && Try(game, send) == null) log.Add((send, 0));
                string command = Command(), before = game.ToJson();
                if (Try(game, command) == null) log.Add((command, 0));
                else if (game.ToJson() != before) throw new Exception($"Seed {seed}: refused {command} changed the game");
                int ticks = rng.Next(1, 200);
                log.Add((null, ticks));
                for (int t = 0; t < ticks; t++)
                {
                    var old = railway.Trains;
                    game.Run(1);
                    var trains = railway.Trains;
                    if (t % 5 == 0) CheckOccupancy(game, seed);
                    foreach (var (was, now) in old.Zip(trains))
                    {
                        if (now.SpeedUm - was.SpeedUm > railway.Rules.AccelerationUm || now is { Mode: TrainMode.Running, Depot: null } &&
                            was.SpeedUm - now.SpeedUm > railway.Rules.BrakingUm) throw new Exception($"Seed {seed}: train {now.Id} jumps");
                        if (now.SpeedUm > 0) moved++;
                        if (now.WaitingBlock is { } block) { waited++; if (railway.IsFree(block)) throw new Exception($"Seed {seed}: waits for a free block"); }
                        if (was.Depot == null && now.Depot != null) arrived++;
                        if (was.Mode != TrainMode.Crashed && now.Mode == TrainMode.Crashed) crashed++;
                        if (was.Mode != TrainMode.Lost && now.Mode == TrainMode.Lost) stranded++;
                    }
                }
                string json = game.ToJson();
                if (Session.FromJson(json).ToJson() != json) throw new Exception($"Seed {seed}: reload differs at {game.Tick}");
            }
            // The same commands in long runs, with a reload in the middle.
            var again = Session.FromJson(start);
            for (int i = 0; i < log.Count; i++)
            {
                if (i == log.Count / 2) again = Session.FromJson(again.ToJson());
                if (log[i].Command is { } command) again.Apply(command.Split(' ')); else again.Run(log[i].Ticks);
            }
            if (again.ToJson() != game.ToJson()) throw new Exception($"Seed {seed}: long runs differ");
            Interlocked.Add(ref arrivals, arrived);
            Interlocked.Add(ref crashes, crashed);
            Interlocked.Add(ref waits, waited);
            Interlocked.Add(ref moves, moved);
            Interlocked.Add(ref lost, stranded);
        });
        Check(arrivals > 100 && crashes > 5 && waits > 1000 && moves > 10000 && lost > 5,
            $"random traffic, {arrivals} arrivals, {crashes} crashed trains, {lost} lost, {moves} moves, {waits} ticks of waiting");
    }

    // The ground under a train must belong to its blocks, and no two trains that still run may share a place.
    private static void CheckOccupancy(Session game, int seed)
    {
        var railway = game.Railway;
        var trains = railway.Trains;
        for (int block = 0; block < railway.Map.BlockCount; block++)
            if (railway.IsFree(block) == trains.Any(t => t.Blocks.Contains(block))) throw new Exception($"Seed {seed}: block {block} has wrong occupancy");
        foreach (var train in trains.Where(t => t.Depot == null))
            for (long behind = 0; behind <= train.LengthMm; behind += 6500)
            {
                if (railway.PoseInTrain(train.Id, behind) is not { } p) continue;
                bool inside = railway.Map.Pieces.Any(piece => train.Blocks.Contains(piece.Block) &&
                    railway.Tracks[piece.Track].Path.Nearest(p.X, p.Y) is var (mm, off) && off < 0.02 && mm >= piece.FromMm - 5 && mm <= piece.ToMm + 5);
                if (!inside) throw new Exception($"Seed {seed}: train {train.Id} stands outside its blocks at {game.Tick}");
            }
    }
}
