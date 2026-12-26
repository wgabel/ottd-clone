using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Transport.Persistence;
using Transport.Simulation;

// Actors, trade, supplies, contracts and cards. A simple player plays whole games with the commands of the CLI.
internal static class IndustryTests
{
    internal static void Run()
    {
        Places();
        Building();
        Cutting();
        RandomCuts();
        Production();
        Trade();
        Fuel();
        People();
        Growth();
        Contracts();
        Cards();
        BrokenSaves();
        string[] games = ["--seed 1", "--seed 12345 --lakes none", "--seed 12 --mountains flat"];
        // One train and up to three, each with and without reloading.
        var results = new Result[games.Length * 6];
        Parallel.For(0, results.Length, i => results[i] = PlayGame(games[i / 6], i % 2 == 1, i / 2 % 3 + 1));
        for (int i = 0; i < results.Length; i += 2) Check(results[i].End == results[i + 1].End, results[i].Summary + ", the same with reloads");
    }

    internal static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    private static string? Try(Session game, string command)
    {
        try { game.Apply(command.Split(' ')); return null; }
        catch (InvalidDataException e) { return e.Message; }
    }
    private static void Do(Session game, params string[] commands)
    {
        foreach (string command in commands) if (Try(game, command) is { } error) throw new Exception($"{command}: {error}");
    }
    // A flat world whose places are always the same. The start stands near (2000, 1000), so tests build far away.
    private static Session Flat(string options = "", params string[] commands)
    {
        var game = Session.Create(["--game", "--mountains", "flat", "--lakes", "none", "--craters", "none", "--seed", "3", .. options.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);
        Do(game, commands);
        return game;
    }
    private static ActorState The(Session game, ActorKind kind) => game.Railway.Industry.Actors.First(a => a.Kind == kind);
    private static bool Reloads(Session game) => Session.FromJson(game.ToJson()).ToJson() == game.ToJson();
    private static Session Changed(Session game, Action<JsonNode> change)
    {
        var node = JsonNode.Parse(game.ToJson())!;
        change(node["Railway"]!);
        return Session.FromJson(node.ToJsonString());
    }
    private static int Goods(Session game, int station, Resource r) => game.Railway.GoodsAt(game.Railway.Stations.Single(s => s.Id == station))[(int)r];
    private static int Steel(Session game) => game.Railway.Stations.Sum(s => s.Stock[(int)Resource.Steel]);

    // Spare track and all steel, as track.
    private static long Worth(Session game) => game.Railway.Industry.SpareTrackMm + Steel(game) * Railway.TrackPerSteel;

    private static void Places()
    {
        foreach (string mountains in new[] { "flat", "low", "medium", "tall" })
            Parallel.For(0, 40, seed =>
            {
                string[] options = ["--game", "--seed", $"{seed}", "--mountains", mountains];
                var (game, again) = (Session.Create(options), Session.Create(options));
                var actors = game.Railway.Industry.Actors;
                bool ok = game.ToJson() == again.ToJson() && Reloads(game) && actors.Length == 13 && Enum.GetValues<ActorKind>().All(k => actors.Any(a => a.Kind == k));
                foreach (var a in actors)
                {
                    ok &= game.Railway.Land.At(a.X, a.Y) is { Rock: false, Height: <= 10 };
                    ok &= actors.All(b => a.Id == b.Id || double.Hypot(a.X - b.X, a.Y - b.Y) > 2 * Industry.Reach);
                }
                ok &= game.Railway is { Tracks.Length: 1, Depots.Length: 1, Stations.Length: 1, Trains: [{ Locomotive: true, Wagons: 3, Depot: 1 }] } r && r.ActorAt(r.Stations[0])?.Kind == ActorKind.OwnFarm;
                if (!ok) throw new Exception($"Bad places of actors: seed {seed}, {mountains}");
            });
        Check(Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]).Railway.Industry.Actors.IsEmpty && Session.Create(["--game", "--width", "9000", "--height", "9000"]).Railway.Industry.Actors.All(a => Math.Abs(a.X) <= 4500 && Math.Abs(a.Y) <= 4500),
            "places of 160 worlds stand apart on low ground, with a first line, and the same seed repeats them");
        bool refused = false;
        try { Session.Create(["--game", "--width", "500"]); } catch (ArgumentException) { refused = true; }
        Check(refused, "a map without room for the actors is refused");
    }

    private static void Building()
    {
        var game = Flat("--start-track 100");
        var railway = game.Railway;
        Check(Try(game, "track build 9000 0 9101 0")!.Contains("Needs 1 t of steel. Connected stations have 0 t") && Try(game, "track build 9000 0 9100 0") == null && railway.Industry.SpareTrackMm == 0 &&
            Try(game, "track build 9100 0 9140 0")!.Contains("Needs 1 t"), "without steel only spare track can be laid, to the metre");
        Check(railway.PreviewRemoval(new(9050, 0)).Steel == 0 && Try(game, "track remove 9050 0") == null && railway.Industry.SpareTrackMm == 100_000 && Try(game, "track remove 9050 0")!.Contains("No track"), "removed track without a station becomes spare track");
        Check(Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]) is var free && Try(free, "track build 0 0 9000 0") == null && free.Railway.Preview(new(0, 50), new(500, 50)).Steel == 0, "worlds without places have no prices");

        // The first line lies at a station with steel. Longer track costs one tonne for each 100 m and the rest stays spare.
        game = Flat("--start-steel 9");
        railway = game.Railway;
        var end = railway.Tracks[0].Path.PointAt(railway.Tracks[0].Path.LengthMm);
        string Ahead(double along) => $"{Math.Round(end.X + along * Math.Cos(end.Angle))} {Math.Round(end.Y + along * Math.Sin(end.Angle))}";
        var plan = railway.Preview(new((int)Math.Round(end.X), (int)Math.Round(end.Y)), new((int)Math.Round(end.X + 250 * Math.Cos(end.Angle)), (int)Math.Round(end.Y + 250 * Math.Sin(end.Angle))));
        Do(game, $"track build {Ahead(0)} {Ahead(250)}");
        long spare = 300_000 - railway.Tracks[1].Path.LengthMm;
        Check(plan is { Steel: 3, SteelAtHand: 9, Valid: true } && Steel(game) == 6 && railway.Industry.SpareTrackMm == spare && spare is > 0 and < 100_000, "250 m of track cost 3 t of steel and the rest is spare");
        string before = game.ToJson();
        Check(railway.Preview(new((int)end.X, (int)end.Y), new(0, 0)) is var _ && Try(game, $"track build {Ahead(250)} {Ahead(1000)}")!.Contains("have 6 t") && game.ToJson() == before, "track that is too dear changes nothing");
        Check(railway.PreviewRemoval(new((int)Math.Round(end.X + 100 * Math.Cos(end.Angle)), (int)Math.Round(end.Y + 100 * Math.Sin(end.Angle)))).Steel == 2 && Try(game, "track undo") == null && Steel(game) == 8 && railway.Industry.SpareTrackMm == 100_000, "undone track gives its steel back to the metre");
        Check(Try(game, "train attach 1 flat 2")!.Contains("Needs 10 t") && Try(game, "train attach 1 flat") == null && Steel(game) == 3 && Try(game, "train attach 1 locomotive")!.Contains("can have one") &&
            Try(game, "train detach 1 open 3")!.Contains("so many") && Try(game, "train detach 1 open 2") == null && Steel(game) == 13 && railway.Trains[0].Cars.SequenceEqual([0, 1, 1]), "a wagon costs 5 t of steel and gives them back");
        Check(Try(game, "train attach 1 boiler")!.Contains("Unknown vehicle") && Try(game, "train attach 1 open 7")!.Contains("at most 8 wagons") && Try(game, "train detach 1 locomotive") == null && Steel(game) == 33 && railway.Industry.SpareLocomotives == 0 &&
            Try(game, "train attach 1 locomotive") == null && Steel(game) == 13 && Try(game, "train remove 1") == null && Steel(game) == 43 && Reloads(game), "a train has at most eight wagons and a removed train gives everything back");
        game = Flat("--start-steel 19", "train create 1");
        before = game.ToJson();
        Check(Try(game, "train attach 2 locomotive")!.Contains("Needs 20 t of steel. Connected stations have 19 t") && game.ToJson() == before, "a locomotive that is too dear changes nothing");
        game = Flat("--start-steel 20 --start-locomotives 1", "train create 1", "train attach 2 locomotive", "train create 1");
        Check(Steel(game) == 20 && game.Railway.Industry.SpareLocomotives == 0 && Try(game, "train attach 3 locomotive") == null && Steel(game) == 0 && Reloads(game), "a spare locomotive is used first and the next one costs 20 t of steel");

        // A line of five with branches at its joints. The middle goes and the rest stays joined.
        game = Flat("--start-track 9000", "track build 9000 0 9100 0", "track build 9100 0 9200 0", "track build 9200 0 9300 0", "track build 9200 0 9240 14",
            "track build 9100 0 9140 -14", "signal add 9250 0", "depot add 9300 0", "depot add 9000 0");
        Check(Try(game, "track remove 9250 0")!.Contains("signals") && Try(game, "track remove 9010 0")!.Contains("depot"), "signals and depots protect the track below them");
        Do(game, "track remove 9150 0");
        railway = game.Railway;
        Check(railway.Tracks.Length == 5 && railway.Tracks[3].Start == new TrackPoint(2, 0) && railway.Tracks[4].Start == new TrackPoint(1, 100000) &&
            railway.PoseAt(railway.Signals[0].At).X == 9250 && railway.PoseAt(railway.Depots[1].At).X == 9300 && Reloads(game), "what met at a removed track still meets");
        Do(game, "track build 9100 0 9200 0");
        Check(railway.Tracks[5] is { Start: not null, End: not null } && railway.FindRoute(new(9000, 0), new(9300, 0)).Route != null, "the gap can be closed again");
        game = Flat("--start-track 9000 --start-locomotives 1 --start-wagons 2", "track build 9000 0 9300 0", "track build 9000 200 9300 200", "depot add 9000 200", "depot add 9300 200",
            "train create 2", "train attach 2 locomotive", "train attach 2 open", "train create 2");
        Check(Try(game, "train attach 3 locomotive")!.Contains("Needs 20 t of steel") && Try(game, "train attach 3 open 2")!.Contains("Needs 5 t") && Try(game, "train attach 3 open") == null &&
            Try(game, "train remove 3") == null && game.Railway.Industry.SpareWagons.SequenceEqual([1, 2, 2]), "spare wagons keep their kind and return where no station is");
        Do(game, "train send 2 3");
        game.Run(100);
        Check(Try(game, "track remove 9100 200")!.Contains("depot") && Try(game, "track remove 9100 0") == null && Reloads(game), "track elsewhere can go under way");
        game.Run(2000);
        Check(game.Railway.Trains[1].Depot == 3, "and the train still arrives");

        game = Flat("--start-track 9000");
        var mine = game.Railway.Industry.Actors[7];
        (int x, int y) = (mine.X, mine.Y);
        Check(Try(game, $"track build {x - 200} {y - Industry.Footprint} {x + 200} {y - Industry.Footprint}")!.Contains($"Coal mine {mine.Id} is in the way") &&
            Try(game, $"track build {x - 300} {y - Industry.Footprint - 1} {x + 300} {y - Industry.Footprint - 1}") == null, "track keeps clear of actors to the metre");
        Do(game, $"track build {x - 300} {y - Industry.Reach} {x + 300} {y - Industry.Reach}", $"track build {x - 300} {y - Industry.Reach - 10} {x + 300} {y - Industry.Reach - 10}",
            $"station add {x + 1} {y - Industry.Reach - 10}", $"station add {x} {y - Industry.Reach}");
        railway = game.Railway;
        Check(railway.ActorAt(railway.Stations[1]) == null && railway.ActorAt(railway.Stations[2])!.Id == mine.Id, "a station trades within reach, and farther away it is a stockpile");
        Check(Try(game, $"station add {x} {y - Industry.Reach}")!.Contains("already") && Try(game, $"signal add {x} {y - Industry.Reach}")!.Contains("station") &&
            Try(game, $"track remove {x} {y - Industry.Reach}")!.Contains("station") && Try(game, "station remove 9") != null && Try(game, "station remove 1")!.Contains("goods lie here"), "stations protect their track and their goods");
        Check(Try(game, "station remove 3") == null && Try(game, $"track remove {x} {y - Industry.Reach}") == null, "an empty station can go");
    }

    // A long line with a station in the middle can be changed on both sides of it.
    private static void Cutting()
    {
        var game = Flat("--start-track 9000");
        var mine = game.Railway.Industry.Actors[7];
        (int x, int y) = (mine.X, mine.Y - 100);
        string At(int along, int side = 0) => $"{x + along} {y - side}";
        void Lay(params string[] commands) { foreach (string c in commands) Do(game, c); }
        Lay($"track build {At(-400)} {At(400)}", $"station add {At(0)}");
        Check(Try(game, $"track remove {At(300)}")!.Contains("station"), "a line without junctions is one part");
        Lay($"track build {At(-100)} {At(-160, 40)}", $"track build {At(100)} {At(160, 40)}");
        string joined = game.ToJson();
        var railway = game.Railway;
        long left = Worth(game);
        Check(railway.PreviewRemoval(new(x + 300, y)) is { Error: null, LengthMm: 300_000 } && Try(game, $"track remove {At(0)}")!.Contains("station"), "junctions divide a line and the station protects only its part");
        Lay($"track remove {At(300)}", $"track remove {At(-300)}");
        Check(Worth(game) == left + 600_000 && railway.PoseAt(railway.Stations[1].At) is var p && Math.Abs(p.X - x) < 0.001 && Math.Abs(p.Y - y) < 0.001 &&
            railway.FindRoute(new(x - 160, y - 40), new(x + 160, y - 40)).Route != null && railway.PreviewRemoval(new(x + 300, y)).Error!.Contains("No track") && railway.FindRoute(new(x - 100, y), new(x + 100, y)).Route?.LengthMm == 200_000 &&
            Session.FromJson(game.ToJson()).ToJson() == game.ToJson(), "both sides go and the station stays where it is");
        Lay($"track build {At(100)} {At(400)}", $"track remove {At(160, 40)}");
        Check(railway.FindRoute(new(x - 100, y), new(x + 400, y)).Route?.LengthMm == 500_000, "new track closes the gap and the helper can go");

        // A report holds the game and its latest orders, also refused ones.
        for (int i = 0; i < Session.ActionsKept + 5; i++) Try(game, "track remove 0 0");
        string report = Report.Of(game, new(true, 2, null, "train 1", "0 0 65", []));
        Check(Session.FromJson(report).ToJson() == game.ToJson() && game.Actions.Count == Session.ActionsKept && game.Actions.Last().Refused!.Contains("No track"), "a report opens as the same game");

        // Without its junction a line is one part again.
        game = Session.FromJson(joined);
        railway = game.Railway;
        Lay($"track remove {At(160, 40)}", $"track remove {At(-160, 40)}");
        Check(railway.PreviewRemoval(new(x + 300, y)).LengthMm == 800_000, "a removed junction joins the parts again");

        // Dragging takes only a stretch, also over the ends of several tracks.
        long all = Worth(Flat("--start-track 9000"));
        game = Flat("--start-track 9000 --start-locomotives 1", $"track build {At(-400)} {At(200)}", $"track build {At(200)} {At(400)}", $"station add {At(0)}", $"signal add {At(-200)}",
            $"depot add {At(-400)}", $"depot add {At(400)}", "train create 2", "train attach 2 locomotive", "train create 3");
        railway = game.Railway;
        string before = game.ToJson();
        foreach (var (command, reason) in new[] { ($"{At(-50)} {At(50)}", "station"), ($"{At(-250)} {At(-100)}", "signals"), ($"{At(300)} {At(400)}", "depot"), ($"{At(100)} {At(105)}", "at least 8 m"),
            ($"{At(100)} {At(193)}", "must remain"), ($"{At(100)} {At(100)}", "two places"), ($"{At(100)} {At(100, 50)}", "No track") })
            Check(Try(game, $"track remove {command}") is { } error && error.Contains(reason, StringComparison.OrdinalIgnoreCase) && game.ToJson() == before, $"a stretch is refused for {reason}");
        Do(game, "train send 2 3");
        game.Run(40);
        var train = railway.PoseInTrain(2, 0)!.Value;
        Check(Try(game, $"track remove {At(-390)} {At(-300)}")!.Contains("occupies") && Try(game, $"track remove {At(10)} {At(300)}") == null, "a stretch goes behind the signal of a moving train");
        Check(railway.Tracks.Length == 3 && Worth(game) == all - 800_000 + 290_000 && railway.PoseInTrain(2, 0) == train && Session.FromJson(game.ToJson()).ToJson() == game.ToJson() &&
            Try(game, "train send 2 2") != null, "two tracks lose one stretch and the train stands where it was");
        Do(game, $"track build {At(10)} {At(300)}");
        game.Run(2000);
        Check(railway.Trains[1].Depot == 3, "the train crosses the closed gap");

        // A cut close to a junction would end on the other track.
        game = Flat("--start-track 9000", "track build 9000 0 9400 0", "track build 9200 0 9260 40");
        Check(Try(game, "track remove 9210 0 9350 0")!.Contains("farther") && Try(game, "track remove 9200 0 9350 0") == null && Session.FromJson(game.ToJson()).ToJson() == game.ToJson(), "a cut keeps off other track but may begin at the junction");
    }

    // Whatever is cut, everything else stays in its place and the save can be opened.
    private static void RandomCuts()
    {
        int cuts = 0;
        Parallel.For(0, 80, seed =>
        {
            var rng = new Random(seed);
            var game = Session.Create(["--seed", $"{seed}", "--mountains", seed % 2 == 0 ? "tall" : "low", "--max-digging", "100", "--max-slope", "30"]);
            var railway = game.Railway;
            string Any()
            {
                if (railway.Tracks.IsEmpty || rng.Next(3) == 0) return $"{rng.Next(-300, 301)} {rng.Next(-300, 301)}";
                var path = railway.Tracks[rng.Next(railway.Tracks.Length)].Path;
                var p = path.PointAt(rng.NextInt64(path.LengthMm + 1));
                return $"{Math.Round(p.X)} {Math.Round(p.Y)}";
            }
            for (int i = 0; i < 150; i++)
            {
                int kind = rng.Next(10);
                string command = kind < 6 ? $"track build {Any()} {Any()}" : kind == 6 ? $"signal add {Any()}" : kind == 7 ? $"depot add {Any()}" : kind == 8 ? $"track remove {Any()}" : $"track remove {Any()} {Any()}";
                (double, double, long)[] Fixed() => [.. railway.Signals.Select(s => s.At).Concat(railway.Depots.Select(d => d.At)).Select(at => (railway.PoseAt(at).X, railway.PoseAt(at).Y, railway.HeightMm(at)))];
                var (stood, length) = (Fixed(), railway.Tracks.Sum(t => t.Path.LengthMm));
                int[] at = [.. command.Split(' ').Skip(2).Select(int.Parse)];
                long gone = kind < 8 ? 0 : railway.PreviewRemoval(new(at[0], at[1]), at.Length == 4 ? new(at[2], at[3]) : null).LengthMm;
                if (Try(game, command) != null || kind < 8) continue;
                Interlocked.Increment(ref cuts);
                if (railway.Tracks.Sum(t => t.Path.LengthMm) != length - gone) throw new Exception($"Seed {seed}: {command} removed another length");
                if (stood.Zip(Fixed()).Any(p => Math.Abs(p.First.Item1 - p.Second.Item1) > 0.001 || Math.Abs(p.First.Item2 - p.Second.Item2) > 0.001 || Math.Abs(p.First.Item3 - p.Second.Item3) > 5))
                    throw new Exception($"Seed {seed}: {command} moved something");
                if (Session.FromJson(game.ToJson()).ToJson() != game.ToJson()) throw new Exception($"Seed {seed}: reload differs after {command}");
            }
        });
        Check(cuts > 300, $"{cuts} random cuts in hills leave everything else in place");
    }

    private static void Production()
    {
        // The steelworks has iron and scrap for different times and a storage that fills up on the way.
        Session Ready() => Changed(Flat(), n =>
        {
            var stock = n["Industry"]!["Actors"]![2]!["Stock"]!;
            (stock[0], stock[1], stock[4]) = (90 * Industry.Tonne + 77, 31 * Industry.Tonne + 5, 200 * Industry.Tonne);
            n["Industry"]!["Actors"]![2]!["Equipment"] = 1;
        });
        var (one, many, ticks) = (Ready(), Ready(), Ready());
        one.Run(30_000);
        for (int i = 0; i < 300; i++) many.Run(i % 2 == 0 ? 1 : 199);
        for (int i = 0; i < 30_000; i++) ticks.Run(1);
        var works = one.Railway.Industry.Actors[2];
        Check(one.ToJson() == many.ToJson() && one.ToJson() == ticks.ToJson() && The(one, ActorKind.CoalMine).Stock[0] == Industry.Storage * Industry.Tonne, "production is the same however time is split, and stops when the storage is full");
        Check(works.Stock[2] == Industry.Storage * Industry.Tonne && works.Stock[1] == 0 && 90 * Industry.Tonne + 77 - works.Stock[0] == 31 * Industry.Tonne + 5 + 200 * Industry.Tonne - works.Stock[4],
            "steel takes as much coal as iron and scrap, and iron first");
        one = Flat();
        one.Run(Industry.TicksPerDay / 2);
        Check(The(one, ActorKind.CoalMine).Stock[0] == 110 * Industry.Tonne && The(one, ActorKind.Steelworks).Stock[2] == 42 * Industry.Tonne && The(one, ActorKind.OwnFarm).Stock[3] == 2 * Industry.Tonne &&
            The(one, ActorKind.Wreck).Stock[4] == 400 * Industry.Tonne && Goods(one, 1, Resource.Food) == 62, "half a day makes 10 t of coal, 2 t of steel without supplies and 2 t of the player's food");
        one.Run(long.MaxValue / 2);
        Check(The(one, ActorKind.CoalMine).Stock[0] == Industry.Storage * Industry.Tonne && Reloads(one), "a very long time overflows nothing");
    }

    // A line beside one place with a station of the player, far from everything else.
    private static (Session Game, int Actor) Beside(ActorKind kind, string options = "")
    {
        var game = Flat("--start-track 9000 --start-locomotives 3 --start-wagons 20 --wagon-limit 20 " + options);
        var a = The(game, kind);
        int y = a.Y - 80;
        Do(game, $"track build {a.X - 500} {y} {a.X + 350} {y}", $"depot add {a.X - 500} {y}", $"depot add {a.X + 350} {y}", $"station add {a.X} {y}", $"station add {a.X - 300} {y}");
        return (game, a.Id);
    }

    private static void Give(JsonNode railway, int station, Resource r, int tonnes) => railway["Stations"]![station - 1]!["Stock"]![(int)r] = tonnes;
    private static void Until(Session game, Func<bool> done, int most = 200_000) { for (int i = 0; !done(); i++) { if (i == most) throw new Exception("Nothing happens"); game.Run(1); } }
    private static TrainView Second(Session game) => game.Railway.Trains[1];
    // Waits until the train has served a station.
    private static void Visit(Session game, int station)
    {
        Until(game, () => !Second(game).AtStation);
        Until(game, () => Second(game) is { AtStation: true, NextStation: var at } && at == station);
    }

    private static void Trade()
    {
        var (game, mine) = Beside(ActorKind.CoalMine);
        game = Changed(game, n => { Give(n, 3, Resource.Food, 70); Give(n, 3, Resource.Steel, 30); });
        Do(game, "train create 2", "train attach 2 locomotive", "train attach 2 covered 4", "train attach 2 open 2");
        Check(Try(game, "train start 2")!.Contains("route") && Try(game, "train route 2 2") != null && Try(game, "train route 2 2 2+coal") != null && Try(game, "train route 2 2 3 2") != null && Try(game, "train route 2 2 9")!.Contains("no station 9") &&
            Try(game, "train route 2 2+wood 3")!.Contains("Unknown goods") && Try(game, "train route 2 2+coal+coal 3")!.Contains("twice"), "refused routes");
        Do(game, "train route 2 3+steel+food 2", "train start 2");
        Check(Second(game).Route.Select(Session.TextOf).SequenceEqual(["3+steel+food", "2-food+coal"]) && Try(game, "station remove 2")!.Contains("Train 2 stops here"), "a number alone means the usual orders");
        Visit(game, 3);
        long came = game.Tick;
        Check(Second(game).Cargo.SequenceEqual([0, 0, 0, 70, 0]) && Goods(game, 3, Resource.Steel) == 30, "covered wagons take food and leave steel behind");
        while (Second(game).AtStation) game.Run(1);
        Check(game.Tick - came == 100, "it stands for the time in the rules");
        Visit(game, 2);
        int paid = 70 - Second(game).Cargo[3];
        Check(paid is >= 60 and < 70 && Second(game).Cargo[0] == 40 && Goods(game, 2, Resource.Coal) == 2 * paid - 40 && Industry.Ready(game.Railway.Industry.Find(mine)!) < 2,
            $"a mine pays {2 * paid} t of coal for {paid} t of food. What it cannot pay for stays on the train and what does not fit waits at the station");
        Check(Reloads(game), "a trading game reloads");

        // What a place does not take is only stored.
        var (other, _) = Beside(ActorKind.Wreck);
        other = Changed(other, n => { Give(n, 3, Resource.Food, 200); Give(n, 3, Resource.Iron, 20); });
        var wreck = The(other, ActorKind.Wreck);
        Do(other, "train create 2", "train attach 2 locomotive", "train attach 2 covered 10", "train attach 2 open 1", "train route 2 3+food+iron 2-iron-food+scrap", "train start 2");
        int tracks = other.Railway.Industry.Actors.Length;
        Visit(other, 2);
        Check(Goods(other, 2, Resource.Iron) == 20 && Goods(other, 2, Resource.Scrap) == 380 && Second(other).Cargo.SequenceEqual([0, 0, 0, 0, 20]) && other.Railway.Industry.Actors.Length == tracks - 1 &&
            other.Railway.Industry.Find(wreck.Id) == null && other.Railway.ActorAt(other.Railway.Stations[1]) == null && Reloads(other), "an empty wreck disappears and its station stays as a stockpile");
        Do(other, "train stop 2");
        Check(Try(other, $"track build {wreck.X - 60} {wreck.Y} {wreck.X + 60} {wreck.Y}") == null, "track can be laid where it was");

        var (works, _) = Beside(ActorKind.Steelworks);
        works = Changed(works, n => Give(n, 3, Resource.Scrap, 20));
        Do(works, "train create 2", "train attach 2 locomotive", "train attach 2 open 1", "train route 2 3+scrap 2-scrap+steel", "train start 2");
        Visit(works, 2);
        Check(Goods(works, 2, Resource.Steel) == 6 && Second(works).Cargo.SequenceEqual([0, 0, 0, 0, 2]), "20 t of scrap buy 6 t of steel and 2 t are left");

        // Food of the player's own farm needs no payment.
        var home = Flat("--start-food 5");
        var start = home.Railway.Stations[0];
        home.Run(Industry.TicksPerDay * 5);
        Check(Goods(home, 1, Resource.Food) == 25 && home.Railway.UsualStop(1).Load.SequenceEqual([Resource.Food]) && start.Stock[3] == 5, "the food of the own farm lies at its station");
    }

    private static void Fuel()
    {
        var (game, _) = Beside(ActorKind.CoalMine);
        Do(game, "train create 2", "train attach 2 locomotive", "train route 2 3+ 2+", "train start 2");
        game = Changed(game, n => n["Trains"]![1]!["RangeUm"] = 150_000_000);
        long fastest = 0;
        Until(game, () => { fastest = Math.Max(fastest, Second(game).SpeedUm); return Second(game).Coal == 0; });
        Until(game, () => Second(game).SpeedUm == game.Railway.TopSpeedUm / 4);
        Check(fastest > game.Railway.TopSpeedUm / 4 && game.Railway.Explain(Second(game)).StartsWith("crawls") && Reloads(game), "without coal a train slows down and crawls at a quarter of its speed");
        game = Changed(game, n => Give(n, 3, Resource.Coal, 3));
        Visit(game, 3);
        Check(Second(game).Coal == 3 && Goods(game, 3, Resource.Coal) == 0, "it takes coal at any stop that has some");
        game = Changed(game, n => Give(n, 2, Resource.Coal, 30));
        Visit(game, 2);
        Check(Second(game).Coal is > 4 and <= 5 && Goods(game, 2, Resource.Coal) is 28 or 27, "and no more than fits");
        var free = Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]);
        Do(free, "track build 0 0 30000 0", "depot add 0 0", "depot add 30000 0", "train create 1", "train attach 1 locomotive", "train send 1 2");
        free.Run(70_000);
        Check(free.Railway.Trains[0].Depot == 2 && free.Railway.Trains[0].Coal == 5, "worlds without places need no coal");
    }

    private static void People()
    {
        var (game, city) = Beside(ActorKind.City, "--people-goal 2");
        game = Changed(game, n => Give(n, 3, Resource.Food, 300));
        Do(game, "train create 2", "train attach 2 locomotive", "train attach 2 covered 5", "train route 2 3+food 2", "train start 2");
        Visit(game, 2);
        var industry = game.Railway.Industry;
        Check(industry.Hand.SequenceEqual([CardKind.People]) && industry.Find(city) is { Size: 1 } first && first.Fed[(int)Resource.Food] == 4000 && Second(game).Cargo.Sum() == 0, "100 t of food make one People card and 40 t count towards the next");
        Do(game, $"card play 1 actor {city}");
        Visit(game, 2);
        Check(industry.Hand.SequenceEqual([CardKind.People, CardKind.People]) && industry.Find(city) is { Size: 3 } third && third.Fed[(int)Resource.Food] == 7000 && industry.PeopleSettled == 1 && industry.FinishedAt == null, "people in a city make every tonne count for half as much again");
        var mine = The(game, ActorKind.CoalMine);
        Do(game, $"card play 2 actor {mine.Id}");
        Check(Industry.WorkPercent(The(game, ActorKind.CoalMine)) == 150 && industry.FinishedAt == game.Tick && Reloads(game), "people move into a mine, which reaches the goal");
        long at = game.Tick;
        game.Run(5000);
        Do(game, $"card play 1 actor {mine.Id}");
        Check(Industry.WorkPercent(The(game, ActorKind.CoalMine)) == 200 && industry.FinishedAt == at, "the game goes on, cards add up and the time stays");
    }

    // A city that has grown before, so that it needs more than food.
    private static void Growth()
    {
        (Session Game, int City) Grown(int size, int food, int coal, int steel)
        {
            var (game, city) = Beside(ActorKind.City);
            game = Changed(game, n =>
            {
                n["Industry"]!["Actors"]![city - 1]!["Size"] = size;
                (int Resource, int Tonnes)[] all = [((int)Resource.Food, food), ((int)Resource.Coal, coal), ((int)Resource.Steel, steel)];
                foreach (var (r, t) in all) Give(n, 3, (Resource)r, t);
            });
            Do(game, "train create 2", "train attach 2 locomotive", "train attach 2 covered 10", "train attach 2 open 8", "train attach 2 flat 2", "train route 2 3+food+coal+steel 2-food-coal-steel", "train start 2");
            Visit(game, 2);
            return (game, city);
        }
        static bool Has(Session game, int city, int size, int food, int coal, int steel) => game.Railway.Industry.Find(city) is { } a && a.Size == size &&
            a.Fed.SequenceEqual([coal * 100, 0, steel * 100, food * 100, 0]) && game.Railway.Industry.Hand.Length == 0 && Reloads(game);

        var (game, city) = Grown(0, 0, 70, 20);
        Check(Has(game, city, 0, 0, 0, 0) && game.Railway.UsualStop(2).Unload.SequenceEqual([Resource.Food]) && Goods(game, 2, Resource.Steel) == 20 && Goods(game, 2, Resource.Coal) >= 65,
            "a small city takes only food, and other goods wait at the player's station");
        (game, city) = Grown(3, 0, 50, 20);
        int brought = (int)(game.Railway.Industry.Find(city)!.Fed[(int)Resource.Coal] / 100);
        Check(brought is >= 45 and <= 50 && Has(game, city, 3, 0, brought, 0) && game.Railway.UsualStop(2).Unload.SequenceEqual([Resource.Food, Resource.Coal]), "after three steps it takes coal too, and half of what it needs is no step");
        (game, city) = Grown(6, 130, 0, 0);
        Check(Has(game, city, 6, 130, 0, 0), "food alone does not let a larger city grow");
        (game, city) = Grown(6, 130, 140, 30);
        var a = game.Railway.Industry.Find(city)!;
        Check(a.Size == 7 && a.Fed[(int)Resource.Food] == 7000 && a.Fed[(int)Resource.Steel] == 1000 && a.Fed[(int)Resource.Coal] is >= 7000 and <= 8000 &&
            game.Railway.Industry.Hand.SequenceEqual([CardKind.People]) && Reloads(game), "with food, coal and steel it grows once and the rest counts for the next step");
        (game, city) = Grown(2, 130, 0, 0);
        Check(game.Railway.Industry.Find(city) is { Size: 3 } b && b.Fed[(int)Resource.Food] == 7000 && game.Railway.Industry.Hand.Length == 1, "a new need stops the next step until it has arrived");
        Check(Enumerable.Range(0, 10).All(size => string.Join(' ', Industry.NextNeedsOf(a with { Size = size }).Select(n => n.Resource)) == (size == 2 ? "Coal" : size == 5 ? "Steel" : "")), "a city tells one step ahead what it will need");
    }

    private static void Contracts()
    {
        var (one, many) = (Flat(), Flat());
        one.Run(200_000);
        for (int i = 0; i < 2000; i++) many.Run(i % 2 == 0 ? 7 : 193);
        var offered = one.Railway.Industry.Contracts;
        Check(one.ToJson() == many.ToJson() && offered.Length == Industry.MostOffered && offered[0].At is >= 3 * 1200 and <= 7 * 1200 && offered.Zip(offered.Skip(1)).All(p => p.Second.At - p.First.At is >= 6 * 1200 and <= 14 * 1200),
            "contracts come about every 10 minutes, wherever time is split, until three wait");
        Check(offered.All(c => c.Resource != Resource.Scrap && one.Railway.Industry.Find(c.Actor)!.Kind is not (ActorKind.OwnFarm or ActorKind.ScrapPile or ActorKind.Wreck)), "they ask only for what never runs out");
        Check(Try(one, "contract accept 9")!.Contains("no contract 9") && Try(one, "contract accept 2") == null && Try(one, "contract accept 2")!.Contains("already"), "a contract is taken once");
        one.Run(20_000);
        Check(one.Railway.Industry.Contracts.Length == 4 && one.Railway.Industry.Contracts[3].At > 200_000 && Reloads(one), "then the next one comes");
        many.Run(long.MaxValue / 2);
        Check(many.Railway.Industry.Contracts.Length == 3 && Reloads(many), "and none in a very long time without an answer");

        var (game, mine) = Beside(ActorKind.CoalMine);
        game.Run(1);
        game = Changed(game, n =>
        {
            Give(n, 3, Resource.Food, 60);
            n["Industry"]!["Contracts"] = JsonNode.Parse($$"""[{"Id":1,"Actor":{{mine}},"Resource":"Food","Amount":30,"Delivered":0,"Stage":"Offered","At":1},{"Id":2,"Actor":{{mine}},"Resource":"Food","Amount":40,"Delivered":0,"Stage":"Offered","At":1}]""");
            n["Industry"]!["NextContract"] = 2;
        });
        Do(game, "train create 2", "train attach 2 locomotive", "train attach 2 covered 1", "train route 2 3+food 2-food", "train start 2");
        var industry = game.Railway.Industry;
        Visit(game, 2);
        Check(industry.Contracts.All(c => c.Delivered == 0) && Goods(game, 2, Resource.Coal) == 40, "what arrives before a contract is taken does not count");
        Do(game, "contract accept 1", "contract accept 2");
        Visit(game, 2);
        Check(industry.Contracts[0].Delivered == 20 && industry.Offers.IsEmpty && Goods(game, 2, Resource.Coal) >= 75, "a contract counts deliveries and the mine pays as usual");
        Visit(game, 2);
        var cards = industry.Offers.Single().Cards;
        Check(industry.Contracts is [{ Stage: ContractStage.Completed, Delivered: 30 }, { Stage: ContractStage.Taken, Delivered: 10 }, ..] && cards.Distinct().Count() == 3 && !cards.Contains(CardKind.People) && Reloads(game),
            "a completed contract offers three different cards and the rest counts for the next one");
        Check(Try(game, "card take 4") != null && Try(game, "card take 2") == null && industry.Hand.SequenceEqual([cards[1]]) && industry.Offers.IsEmpty && Try(game, "card take 1")!.Contains("no cards"), "taking one card ends the choice");
    }

    private static void Cards()
    {
        var start = Flat();
        int mine = The(start, ActorKind.CoalMine).Id, wreck = The(start, ActorKind.Wreck).Id;
        foreach (var kind in Enum.GetValues<CardKind>())
        {
            var game = Changed(start, n => n["Industry"]!["Hand"] = new JsonArray(kind.ToString()));
            var (r, i) = (game.Railway, game.Railway.Industry);
            bool place = kind is CardKind.Equipment or CardKind.People;
            string wagons = kind == CardKind.Wagons ? " flat" : "";
            string right = place ? $"card play 1 actor {mine}" : "card play 1 depot 1" + wagons, wrong = place ? "card play 1 depot 1" : $"card play 1 actor {mine}";
            string before = game.ToJson();
            bool ok = Try(game, wrong)!.Contains("Drop this card") && Try(game, "card play 2 depot 1") != null && Try(game, "card play 1 depot 7") != null && Try(game, "card play 1 actor 99") != null &&
                (!place || Try(game, $"card play 1 actor {wreck}")!.Contains("makes nothing")) && (place || Try(game, kind == CardKind.Wagons ? "card play 1 depot 1" : "card play 1 depot 1 open") != null) &&
                game.ToJson() == before && Try(game, right) == null && i.Hand.IsEmpty && Reloads(game);
            ok &= i.SpareTrackMm == (kind == CardKind.Track ? 1_000_000 : 0) && i.SpareLocomotives == (kind == CardKind.Locomotive ? 1 : 0) && i.SpareWagons.SequenceEqual([0, 0, kind == CardKind.Wagons ? 2 : 0]) &&
                Industry.WorkPercent(i.Find(mine)!) == (kind == CardKind.Equipment ? 130 : kind == CardKind.People ? 150 : 100) && r.TopSpeedUm * 100 == r.Rules.SpeedUm * (kind == CardKind.Faster ? 115 : 100) && r.WagonLimit == (kind == CardKind.Longer ? 9 : 8);
            Check(ok, $"the card {kind.Title()} works on its target only");
        }
        var many = Changed(start, n => n["Industry"]!["Faster"] = 999);
        Check(2 * many.Railway.TopSpeedUm < 13_000_000, "no number of cards lets trains jump through each other");
    }

    private static void BrokenSaves()
    {
        var game = Flat();
        game.Run(10_000);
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
        // The city is the fifth place and the wreck the last one.
        Damaged("no industry", n => n["Industry"] = null);
        Damaged("no stations", n => n["Stations"] = null);
        Damaged("a station on no track", n => n["Stations"]![0]!["At"]!["Track"] = 5);
        Damaged("negative goods", n => n["Stations"]![0]!["Stock"]![0] = -1);
        Damaged("missing goods", n => n["Stations"]![0]!["Stock"] = new JsonArray(1, 2));
        Damaged("negative stock", n => n["Industry"]!["Actors"]![1]!["Stock"]![0] = -1);
        Damaged("coal in the city", n => n["Industry"]!["Actors"]![4]!["Stock"]![0] = 5);
        Damaged("too much stock", n => n["Industry"]!["Actors"]![1]!["Stock"]![0] = long.MaxValue);
        Damaged("an overfed city", n => n["Industry"]!["Actors"]![4]!["Fed"]![3] = 6000);
        Damaged("coal that a small city does not need", n => n["Industry"]!["Actors"]![4]!["Fed"]![0] = 1);
        Damaged("a city without needs", n => n["Industry"]!["Actors"]![4]!["Fed"] = new JsonArray(0, 0));
        Damaged("a city of negative size", n => n["Industry"]!["Actors"]![4]!["Size"] = -1);
        Damaged("a mine that grows", n => n["Industry"]!["Actors"]![1]!["Size"] = 1);
        Damaged("a fed mine", n => n["Industry"]!["Actors"]![1]!["Fed"]![3] = 1);
        Damaged("people in a wreck", n => n["Industry"]!["Actors"]![12]!["People"] = 1);
        Damaged("an empty wreck", n => n["Industry"]!["Actors"]![12]!["Stock"]![4] = 0);
        Damaged("a contract with nobody", n => n["Industry"]!["Contracts"]![0]!["Actor"] = 77);
        Damaged("a contract for the wrong goods", n => (n["Industry"]!["Contracts"]![0]!["Actor"], n["Industry"]!["Contracts"]![0]!["Resource"]) = (5, "Coal"));
        Damaged("a contract that began too early", n => n["Industry"]!["Contracts"]![0]!["Delivered"] = 4);
        Damaged("a contract from the future", n => n["Industry"]!["Contracts"]![0]!["At"] = 99_999);
        Damaged("a repeated contract", n => n["Industry"]!["NextContract"] = 0);
        Damaged("an unknown card", n => n["Industry"]!["Hand"] = new JsonArray("Joker"));
        Damaged("a short offer", n => n["Industry"]!["Offers"] = JsonNode.Parse("""[{"Cards":["Track"]}]"""));
        Damaged("negative track", n => n["Industry"]!["SpareTrackMm"] = -1);
        Damaged("two kinds of wagons", n => n["Industry"]!["SpareWagons"] = new JsonArray(0, 0));
        Damaged("a false finish", n => n["Industry"]!["FinishedAt"] = 0);
        Damaged("repeated actors", n => n["Industry"]!["Actors"]![1]!["Id"] = 1);
        Damaged("too much coal in a locomotive", n => n["Trains"]![0]!["RangeUm"] = 15_000_000_001);
        Damaged("cargo without wagons", n => n["Trains"]![0]!["Cargo"]![2] = 1);
        Damaged("an unknown stop", n => n["Trains"]![0]!["Route"] = JsonNode.Parse("""[{"Station":1,"Unload":[],"Load":[]},{"Station":2,"Unload":[],"Load":[]}]"""));
        Console.WriteLine($"PASS reject {kinds} kinds of damaged actors, stations, contracts and cards");
    }

    // Track that goes on in a direction through other points, in pieces that turn a little at a time. Trains need gentle curves.
    private static List<string> Line(double x, double y, double angle, IEnumerable<(double X, double Y)> stops)
    {
        var commands = new List<string>();
        foreach (var stop in stops)
            while (commands.Count < 400)
            {
                double left = double.Hypot(stop.X - x, stop.Y - y), want = Math.Atan2(stop.Y - y, stop.X - x);
                double turn = Math.IEEERemainder(want - angle, 2 * Math.PI);
                bool straight = Math.Abs(turn) < 0.02 || left < 35;
                double step = straight ? left : 30, by = straight ? 0 : Math.Clamp(turn, -0.35, 0.35);
                double nx = straight ? stop.X : x + step * Math.Cos(angle + by / 2), ny = straight ? stop.Y : y + step * Math.Sin(angle + by / 2);
                commands.Add(FormattableString.Invariant($"track build {x:0} {y:0} {nx:0} {ny:0}"));
                angle = straight ? want : angle + by;
                (x, y) = (Math.Round(nx), Math.Round(ny));
                if (straight) break;
            }
        return commands;
    }

    // The first five places on one line that goes on from the start, each with the piece of track that leads to it.
    private sealed record Plan(int[] Actors, List<string>[] Pieces, double[] Lengths);

    private static Plan? Design(Session game)
    {
        var order = game.Railway.Industry.Actors[1..5];
        var end = game.Railway.Tracks[0].Path.PointAt(game.Railway.Tracks[0].Path.LengthMm);
        Plan? best = null;
        for (int sides = 0; sides < 16; sides++)
        {
            // Each place lies on one side of the line, which bends there.
            var stops = new List<(double X, double Y)>();
            for (int i = 0; i < 4; i++)
            {
                var (from, to, at) = (i == 0 ? (end.X, end.Y) : (order[i - 1].X, order[i - 1].Y), order[Math.Min(i + 1, 3)], order[i]);
                double angle = Math.Atan2(to.Y - from.Y, to.X - from.X), side = (sides >> i & 1) == 0 ? 75 : -75;
                stops.Add((Math.Round(at.X - side * Math.Sin(angle)), Math.Round(at.Y + side * Math.Cos(angle))));
            }
            var trial = Changed(game, n => n["Industry"]!["SpareTrackMm"] = 50_000_000);
            var pieces = new List<string>[4];
            var lengths = new double[4];
            bool ok = true;
            for (int k = 0; k < 4 && ok; k++)
            {
                pieces[k] = Line(Math.Round(end.X), Math.Round(end.Y), end.Angle, stops.Take(k + 1));
                pieces[k].RemoveRange(0, pieces.Take(k).Sum(p => p.Count));
                foreach (string c in pieces[k]) if (ok && Try(trial, c) != null) ok = false;
                lengths[k] = trial.Railway.Tracks.Skip(1).Sum(t => t.Path.LengthMm) / 1000.0 - lengths.Take(k).Sum();
                ok = ok && Place(trial, order[k].Id);
            }
            if (ok && (best == null || lengths.Sum() < best.Lengths.Sum())) best = new([.. order.Select(o => o.Id)], pieces, lengths);
        }
        return best;
    }

    // A station where the line passes closest to an actor.
    private static bool Place(Session game, int id)
    {
        var a = game.Railway.Industry.Find(id)!;
        var path = game.Railway.Tracks.Select(t => t.Path).MinBy(p => p.Nearest(a.X, a.Y).Distance)!;
        long at = path.Nearest(a.X, a.Y).Mm;
        foreach (int off in new[] { 0, 10, -10, 25, -25, 50, -50 })
        {
            var p = path.PointAt(Math.Clamp(at + off * 1000, 0, path.LengthMm));
            var point = new BuildPoint((int)Math.Round(p.X), (int)Math.Round(p.Y));
            if (game.Railway.PreviewStation(point) is { Error: null, Actor: { } near } && near.Id == id) return Try(game, $"station add {point.X} {point.Y}") == null;
        }
        return false;
    }

    // A second track beside the middle of a straight. Each direction has its own track, so three trains never block each other.
    private static bool AddLoop(ref Session game, string straight)
    {
        double[] p = [.. straight.Split(' ').Skip(2).Select(double.Parse)];
        double length = double.Hypot(p[2] - p[0], p[3] - p[1]), dx = (p[2] - p[0]) / length, dy = (p[3] - p[1]) / length;
        if (length < 640) return false;
        foreach (int side in new[] { 28, -28 })
        {
            string At(double along, double off) => FormattableString.Invariant($"{(p[0] + p[2]) / 2 + along * dx - off * dy:0} {(p[1] + p[3]) / 2 + along * dy + off * dx:0}");
            var trial = Session.FromJson(game.ToJson());
            // Trains need 200 m to brake, and more with cards.
            string[] commands =
            [
                $"track build {At(-280, 0)} {At(-235, side / 2)}", $"track build {At(-235, side / 2)} {At(-190, side)}", $"track build {At(-190, side)} {At(190, side)}",
                $"track build {At(190, side)} {At(235, side / 2)}", $"track build {At(235, side / 2)} {At(280, 0)}",
                $"signal add {At(-230, 0)} --towards {At(0, 0)}", $"signal add {At(230, 0)} --towards {At(300, 0)}",
                $"signal add {At(185, side)} --towards {At(0, side)}", $"signal add {At(-185, side)} --towards {At(-235, side / 2)}"
            ];
            if (commands.Any(c => Try(trial, c) != null)) continue;
            game = trial;
            return true;
        }
        return false;
    }

    private sealed record Result(string End, string Summary, double Minutes);

    // Plays with the same commands as a player, with trains on one line that has passing loops if there are several.
    private static Result PlayGame(string options, bool reload, int fleet)
    {
        var game = Session.Create(["--game", .. options.Split(' ')]);
        var plan = Design(game) ?? throw new Exception($"No line found for {options}");
        var (railway, industry) = (game.Railway, game.Railway.Industry);
        var line = railway.Tracks[0].Path.PointAt(railway.Tracks[0].Path.LengthMm);
        int built = 0, contracts = 0, loops = 0;
        bool widened = fleet == 1;
        var log = new List<string>();
        // What each train brings to the city on its present trip besides food.
        var brings = new Dictionary<int, Resource[]>();
        string Minutes() => $"{game.Tick / 1200.0:0}";
        void Use(Session next) => (game, railway, industry) = (next, next.Railway, next.Railway.Industry);
        TrainView Train(int id) => railway.Trains.Single(t => t.Id == id);
        bool Affordable() => built < 4 && plan.Lengths[built] / 100 + 4 < Steel(game) + industry.SpareTrackMm / 100_000;
        void Build()
        {
            if (built > 0) Do(game, $"depot remove {railway.Depots[^1].Id}");
            var old = line;
            Do(game, [.. plan.Pieces[built]]);
            var last = railway.Tracks[^1].Path;
            // A short spur with a depot, so that the train can turn round here.
            if (built > 0)
                foreach (double turn in new[] { 0.35, -0.35, 0.5, -0.5 })
                {
                    double x = Math.Round(old.X + 60 * Math.Cos(old.Angle + turn / 2)), y = Math.Round(old.Y + 60 * Math.Sin(old.Angle + turn / 2));
                    string[] spur = [FormattableString.Invariant($"track build {old.X:0} {old.Y:0} {x} {y}"), $"depot add {x} {y}"];
                    // The land or the line itself can be in the way.
                    var trial = Session.FromJson(game.ToJson());
                    if (spur.Any(c => Try(trial, c) != null)) continue;
                    Do(game, spur);
                    break;
                }
            if (!Place(game, plan.Actors[built])) throw new Exception("No place for a station");
            built++;
            var end = line = last.PointAt(last.LengthMm);
            Do(game, $"depot add {Math.Round(end.X)} {Math.Round(end.Y)}");
            log.Add($"place {built} at {Minutes()} min");
        }
        // Two flat wagons, because steel goes to the farm and to the city, and as many open as covered ones.
        WagonKind Wanted(TrainView t) => t.Cars[2] < (t.Wagons < 5 ? 1 : 2) ? WagonKind.Flat : t.Cars[0] <= t.Cars[1] ? WagonKind.Open : WagonKind.Covered;
        // What the city still lacks for this step and the next one, without what is on the way.
        bool Lacks(Resource r, int train)
        {
            var city = industry.Find(plan.Actors[3])!;
            long coming = railway.Trains.Where(t => t.Id != train && brings.GetValueOrDefault(t.Id, []).Contains(r)).Sum(t => t.Cars[(int)Industry.WagonFor(r)] * 20L) * Industry.WorkPercent(city);
            return Industry.NeedsOf(city).FirstOrDefault(n => n.Resource == r) is { } need && city.Fed[(int)r] + coming < need.Tonnes * Math.Min(2, railway.Rules.PeopleGoal - city.Size) * 100;
        }
        // From the mine to the city and back, or only to the steelworks if the city lacks nothing. Until every train is there and long, steel is saved.
        void Trip(int id)
        {
            bool saving = railway.Trains.Length < fleet || railway.Trains.Any(t => t.Wagons < railway.WagonLimit - industry.Longer);
            brings[id] = saving ? [] : [.. new[] { Resource.Food, Resource.Coal, Resource.Steel }.Where(r => Lacks(r, id))];
            // Steel buys food only while little lies at the farm.
            string works = brings[id].Contains(Resource.Coal) ? "3+steel" : "3", farm = Goods(game, 4, Resource.Food) < 100 ? "4" : "4+food";
            Do(game, $"train route {id} " + (brings[id].Length > 0 ? $"{works} {(brings[id].Contains(Resource.Steel) ? "4+food" : farm)} 5 4+food 3-steel 2-food+coal" :
                Goods(game, 2, Resource.Coal) >= 60 ? "3-coal 2-food+coal" : $"3 {farm} 3-steel 2-food+coal"));
        }
        Build();
        if (Affordable()) Build();
        // First food for coal and coal for steel, until there is enough for the next place.
        string Grow() => built == 1 ? "train route 1 1-coal+food 2" : "train route 1 1+food 2 3 2";
        Do(game, Grow(), "train start 1");
        string complete = "no";
        while (industry.FinishedAt == null && game.Tick < 20 * 3600 * 9)
        {
            game.Run(20);
            if (reload && game.Tick % 4460 == 0) Use(Session.FromJson(game.ToJson()));
            foreach (var c in industry.Contracts.Where(c => c.Stage == ContractStage.Offered)) Do(game, $"contract accept {c.Id}");
            while (industry.Offers is [var offer, ..])
            {
                contracts++;
                CardKind[] order = [CardKind.Faster, CardKind.Longer, CardKind.Wagons, CardKind.Equipment, CardKind.Track, CardKind.Locomotive];
                Do(game, $"card take {offer.Cards.IndexOf(order.First(offer.Cards.Contains)) + 1}");
            }
            while (!industry.Hand.IsEmpty)
                Do(game, Industry.GoesOnPlace(industry.Hand[0]) ? $"card play 1 actor {plan.Actors[..3].Select(id => industry.Find(id)!).MinBy(Industry.WorkPercent)!.Id}" :
                    $"card play 1 depot 1{(industry.Hand[0] == CardKind.Wagons ? " " + Wanted(railway.Trains[0]).ToString().ToLowerInvariant() : "")}");
            // Another train starts small and grows like the first one.
            if (built == 4 && widened && railway.Trains.Length < fleet && Steel(game) >= Railway.LocomotiveSteel + 3 * Railway.WagonSteel)
            {
                Do(game, "train create 1");
                int id = railway.Trains[^1].Id;
                Do(game, $"train attach {id} locomotive", $"train attach {id} covered", $"train attach {id} open 2", $"train route {id} 1+food 2", $"train start {id}");
                log.Add($"train {railway.Trains.Length} at {Minutes()} min");
            }
            if (complete == "no" && railway.Trains.Length == fleet && railway.Trains.All(t => t.Wagons >= railway.WagonLimit - industry.Longer)) complete = Minutes();
            foreach (int id in railway.Trains.Select(t => t.Id))
            {
                var train = Train(id);
                bool more = built == 4 && train.Wagons < railway.WagonLimit && (Steel(game) >= 2 * Railway.WagonSteel || industry.SpareWagons[(int)Wanted(train)] > 0);
                bool widen = built == 4 && !widened && Steel(game) >= 10;
                if (built == 4 && train is { AtStation: true, NextStation: 2 })
                {
                    // Home for a wagon, for longer track or because the mine has no coal without food.
                    bool home = more || widen || Goods(game, 2, Resource.Coal) + train.Cargo[(int)Resource.Coal] < 20;
                    if (home && train.Route.Length > 2) { brings[id] = []; Do(game, $"train route {id} 1+food 2"); }
                    else Trip(id);
                }
                if (train is not { AtStation: true, NextStation: 1 } || !more && !widen && !Affordable()) continue;
                // Track in use cannot be changed, so the train goes home first.
                Do(game, $"train send {id} 1");
                for (int i = 0; Train(id).Mode != TrainMode.Idle; i++) { if (i == 5000) throw new Exception($"Train {id} cannot get home with {options}: {railway.Explain(Train(id))}"); game.Run(20); }
                if (widen)
                {
                    foreach (var piece in plan.Pieces) if (Steel(game) >= 5 && AddLoop(ref game, piece[^1])) loops++;
                    Use(game);
                    if (loops == 0) throw new Exception($"No room for a passing loop with {options}");
                    widened = true;
                    log.Add($"{loops} loops at {Minutes()} min");
                }
                while (more && Train(id).Wagons < railway.WagonLimit && Try(game, $"train attach {id} {Wanted(Train(id)).ToString().ToLowerInvariant()}") == null) { }
                if (Affordable()) Build();
                Do(game, built == 4 ? $"train route {id} 1+food 2" : Grow(), $"train start {id}");
            }
        }
        string cars = string.Join(" and ", railway.Trains.Select(t => string.Join('/', t.Cars)));
        log.Add($"long trains at {complete} min");
        string summary = $"{options}: {plan.Lengths.Sum():0} m of line, {string.Join(", ", log)}, {contracts} contracts, wagons {cars}, stocks {string.Join(' ', plan.Actors.Select(a => Industry.Ready(industry.Find(a)!)))}";
        if (industry.FinishedAt is not { } at) throw new Exception($"No victory with {summary}: {industry.PeopleSettled} people, steel {Steel(game)}, {string.Join(", ", railway.Trains.Select(t => railway.Explain(t)))}");
        return new(game.ToJson(), $"{summary}, 10 people after {Minutes()} min", at / 1200.0);
    }
}
