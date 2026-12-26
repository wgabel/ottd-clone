using System.Text.Json.Nodes;
using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

// Actors, stations, routes, supplies, contracts and cards, and one complete game played by a simple bot.
internal static class IndustryTests
{
    private static void Check(bool ok, string name) { if (!ok) throw new Exception($"Failed: {name}"); Console.WriteLine($"PASS {name}"); }
    private static string? Try(Session game, string command)
    {
        try { game.Apply(command.Split(' ')); return null; }
        catch (InvalidDataException e) { return e.Message; }
    }
    private static void Do(Session game, string command) { if (Try(game, command) is { } error) throw new Exception($"{command}: {error}"); }

    internal static void Run()
    {
        Places();
        Building();
        Cutting();
        RandomCuts();
        Production();
        FirstDelivery();
        BrokenSaves();
        // The second game is saved and loaded all the time.
        var games = new (string Options, bool Reload)[] { ("--seed 12345", false), ("--seed 12345", true), ("--mountains flat --seed 7", false), ("--mountains flat --seed 3", false) }
            .AsParallel().AsOrdered().Select(g => PlayGame(g.Options, g.Reload)).ToArray();
        Check(games[0] == games[1], "a whole game with reloads ends exactly like one without");
        foreach (var game in games.Skip(1)) Console.WriteLine($"PASS a bot with one locomotive wins, {game.Summary}");
    }

    private static Session Flat(string options = "", params string[] commands)
    {
        var game = Session.Create(["--steel", "--mountains", "flat", .. options.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);
        foreach (string command in commands) Do(game, command);
        return game;
    }

    private static void Places()
    {
        foreach (string mountains in new[] { "flat", "low", "medium", "tall" })
            Parallel.For(0, 40, seed =>
            {
                string[] options = ["--steel", "--seed", $"{seed}", "--mountains", mountains];
                var (game, again) = (Session.Create(options), Session.Create(options));
                var actors = game.Railway.Industry.Actors;
                bool ok = game.ToJson() == again.ToJson() && actors.Length == 9 && actors.Select(a => a.Kind).Distinct().Count() == 4;
                foreach (var a in actors)
                {
                    ok &= game.Railway.Land.At(a.X, a.Y) is { Rock: false, Height: <= 10 };
                    ok &= actors.All(b => a.Id == b.Id || double.Hypot(a.X - b.X, a.Y - b.Y) > 2 * Industry.Reach);
                }
                if (!ok) throw new Exception($"Bad places of actors: seed {seed}, {mountains}");
            });
        Check(Session.Create(["--mountains", "flat"]).Railway.Industry.Actors.IsEmpty && Session.Create(["--steel", "--width", "8000", "--height", "8000"]).Railway.Industry.Actors.All(a => Math.Abs(a.X) <= 4000 && Math.Abs(a.Y) <= 4000),
            "actors of 160 worlds stand apart on low ground and the same seed repeats them");
        bool refused = false;
        try { Session.Create(["--steel", "--width", "500"]); } catch (ArgumentException) { refused = true; }
        Check(refused, "a map without room for the actors is refused");
    }

    private static void Building()
    {
        var game = Flat("--start-track 100");
        Check(Try(game, "track build 9000 0 9101 0")!.Contains("100 m are left") && Try(game, "track build 9000 0 9100 0") == null && game.Railway.TrackLeftMm == 0 &&
            Try(game, "track build 9100 0 9140 0")!.Contains("Needs 40 m"), "track is limited by the supply to the metre");
        Check(Try(game, "track remove 9050 0") == null && game.Railway.TrackLeftMm == 100_000 && Try(game, "track remove 9050 0")!.Contains("No track"), "removed track returns to the supply");
        Check(Session.Create(["--mountains", "flat"]).Railway is { TrackLeftMm: null, LocomotivesLeft: null, WagonsLeft: null }, "worlds without the game have no limits");

        // A line of five with branches at its joints. The middle goes and the rest stays joined.
        game = Flat("--start-track 9000", "track build 9000 0 9100 0", "track build 9100 0 9200 0", "track build 9200 0 9300 0", "track build 9200 0 9240 14",
            "track build 9100 0 9140 -14", "signal add 9250 0", "depot add 9300 0", "depot add 9000 0");
        Check(Try(game, "track remove 9250 0")!.Contains("signals") && Try(game, "track remove 9010 0")!.Contains("depot"), "signals and depots protect the track below them");
        Do(game, "track remove 9150 0");
        var railway = game.Railway;
        Check(railway.Tracks.Length == 4 && railway.Tracks[2].Start == new TrackPoint(1, 0) && railway.Tracks[3].Start == new TrackPoint(0, 100000) &&
            railway.PoseAt(railway.Signals[0].At).X == 9250 && railway.PoseAt(railway.Depots[0].At).X == 9300 && Session.FromJson(game.ToJson()).ToJson() == game.ToJson(),
            "what met at a removed track still meets");
        Do(game, "track build 9100 0 9200 0");
        Check(railway.Tracks[4] is { Start: not null, End: not null } && railway.FindRoute(new(9000, 0), new(9300, 0)).Route != null, "the gap can be closed again");
        game = Flat("--start-track 9000 --start-locomotives 1 --start-wagons 2", "track build 9000 0 9300 0", "track build 9000 200 9300 200", "depot add 9000 200", "depot add 9300 200",
            "train create 1", "train attach 1 locomotive", "train attach 1 wagon", "train create 1");
        Check(Try(game, "train attach 2 locomotive")!.Contains("no locomotive left") && Try(game, "train attach 2 wagon 2")!.Contains("1 wagons left") && Try(game, "train attach 2 wagon") == null &&
            Try(game, "train remove 2") == null && game.Railway is { WagonsLeft: 1, LocomotivesLeft: 0 }, "locomotives and wagons are limited and return");
        Do(game, "train send 1 2");
        game.Run(100);
        Check(Try(game, "track remove 9100 200")!.Contains("depot") && Try(game, "track remove 9100 0") == null && Session.FromJson(game.ToJson()).ToJson() == game.ToJson(), "track elsewhere can go under way");
        game.Run(2000);
        Check(game.Railway.Trains[0].Depot == 2, "and the train still arrives");

        game = Flat();
        var mine = game.Railway.Industry.Actors[3];
        (int x, int y) = (mine.X, mine.Y);
        Check(Try(game, $"track build {x - 200} {y - Industry.Footprint} {x + 200} {y - Industry.Footprint}")!.Contains($"Coal mine {mine.Id} is in the way") &&
            Try(game, $"track build {x - 300} {y - Industry.Footprint - 1} {x + 300} {y - Industry.Footprint - 1}") == null, "track keeps clear of actors to the metre");
        Do(game, $"track build {x - 300} {y - Industry.Reach} {x + 300} {y - Industry.Reach}");
        Do(game, $"track build {x - 300} {y - Industry.Reach - 10} {x + 300} {y - Industry.Reach - 10}");
        Check(Try(game, $"station add {x + 1} {y - Industry.Reach - 10}")!.Contains("No actor") && Try(game, $"station add {x} {y - Industry.Reach}") == null &&
            Try(game, $"station add {x} {y - Industry.Reach}")!.Contains("already") && Try(game, $"signal add {x} {y - Industry.Reach}")!.Contains("station") &&
            Try(game, $"track remove {x} {y - Industry.Reach}")!.Contains("station") && Try(game, "station remove 9") != null, "a station needs an actor in reach");
        Check(Try(game, "station remove 1") == null && Try(game, $"track remove {x} {y - Industry.Reach}") == null, "an unused station can go");
    }

    // A long line with a station in the middle can be changed on both sides of it.
    private static void Cutting()
    {
        var game = Flat("--start-track 9000");
        var mine = game.Railway.Industry.Actors[3];
        (int x, int y) = (mine.X, mine.Y - 100);
        string At(int along, int side = 0) => $"{x + along} {y - side}";
        void Lay(params string[] commands) { foreach (string c in commands) Do(game, c); }
        Lay($"track build {At(-400)} {At(400)}", $"station add {At(0)}");
        Check(Try(game, $"track remove {At(300)}")!.Contains("station"), "a line without junctions is one part");
        Lay($"track build {At(-100)} {At(-160, 40)}", $"track build {At(100)} {At(160, 40)}");
        string joined = game.ToJson();
        var railway = game.Railway;
        long left = railway.TrackLeftMm!.Value;
        Check(railway.PreviewRemoval(new(x + 300, y)) is { Error: null, LengthMm: 300_000 } && Try(game, $"track remove {At(0)}")!.Contains("station"), "junctions divide a line and the station protects only its part");
        Lay($"track remove {At(300)}", $"track remove {At(-300)}");
        Check(railway.TrackLeftMm == left + 600_000 && railway.PoseAt(railway.Stations[0].At) is var p && Math.Abs(p.X - x) < 0.001 && Math.Abs(p.Y - y) < 0.001 &&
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
        game = Flat("--start-track 9000", $"track build {At(-400)} {At(200)}", $"track build {At(200)} {At(400)}", $"station add {At(0)}", $"signal add {At(-200)}",
            $"depot add {At(-400)}", $"depot add {At(400)}", "train create 1", "train attach 1 locomotive", "train create 2");
        railway = game.Railway;
        string before = game.ToJson();
        foreach (var (command, reason) in new[] { ($"{At(-50)} {At(50)}", "station"), ($"{At(-250)} {At(-100)}", "signals"), ($"{At(300)} {At(400)}", "depot"), ($"{At(100)} {At(105)}", "at least 8 m"),
            ($"{At(100)} {At(193)}", "must remain"), ($"{At(100)} {At(100)}", "two places"), ($"{At(100)} {At(100, 50)}", "No track") })
            Check(Try(game, $"track remove {command}") is { } error && error.Contains(reason, StringComparison.OrdinalIgnoreCase) && game.ToJson() == before, $"a stretch is refused for {reason}");
        Do(game, "train send 1 2");
        game.Run(40);
        var train = railway.PoseInTrain(1, 0)!.Value;
        Check(Try(game, $"track remove {At(-390)} {At(-300)}")!.Contains("occupies") && Try(game, $"track remove {At(10)} {At(300)}") == null, "a stretch goes behind the signal of a moving train");
        Check(railway.Tracks.Length == 2 && railway.TrackLeftMm == 9000_000 - 800_000 + 290_000 && railway.PoseInTrain(1, 0) == train && Session.FromJson(game.ToJson()).ToJson() == game.ToJson() &&
            Try(game, "train send 1 1") != null, "two tracks lose one stretch and the train stands where it was");
        Do(game, $"track build {At(10)} {At(300)}");
        game.Run(2000);
        Check(railway.Trains[0].Depot == 2, "the train crosses the closed gap");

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
        var (one, many) = (Flat(), Flat());
        one.Run(30_000);
        for (int i = 0; i < 300; i++) many.Run(i % 2 == 0 ? 1 : 199);
        var mine = one.Railway.Industry.Actors[3];
        Check(one.ToJson() == many.ToJson() && mine.Stock[0] == Industry.Storage * Industry.Tonne, "a mine stops when its storage is full, however time is split");
        one = Flat();
        one.Run(Industry.TicksPerDay / 2);
        Check(one.Railway.Industry.Actors[3].Stock[0] == (Industry.StartStock + 10) * Industry.Tonne && one.Railway.Industry.Actors[1].Stock.All(s => s == 0), "half a day makes 10 t of coal and no steel out of nothing");
        one.Run(long.MaxValue / 2);
        Check(one.Railway.Industry.Actors[3].Stock[0] == Industry.Storage * Industry.Tonne, "a very long time overflows nothing");
    }

    private static void FirstDelivery()
    {
        var game = Session.Create(["--steel", "--seed", "12345", "--steel-goal", "60", "--stop-time", "7"]);
        var plan = Design(game)!;
        var (railway, industry) = (game.Railway, game.Railway.Industry);
        foreach (string c in plan.Pieces[0]) Do(game, c);
        Ends(game);
        Place(game, plan.Actors[0]);
        Place(game, plan.Actors[1]);
        foreach (string c in new[] { "train create 1", "train attach 1 locomotive", "train attach 1 wagon 2" }) Do(game, c);
        Check(Try(game, "train route 1 1") != null && Try(game, "train route 1 1 1") != null && Try(game, "train route 1 1 2 1") != null && Try(game, "train route 1 1 5")!.Contains("no station 5") &&
            Try(game, "train start 1")!.Contains("route") && Try(game, "card take 1") != null && Try(game, "card play 1 depot 1") != null, "refused routes and cards");
        Do(game, "train route 1 1 2");
        Do(game, "train start 1");
        Check(Try(game, "station remove 1")!.Contains("Train 1 stops here"), "a station on a route stays");
        while (!railway.Trains[0].AtStation) game.Run(1);
        long came = game.Tick;
        Check(railway.Trains[0] is { SpeedUm: 0, NextStation: 1, Capacity: 40 } t && t.Cargo.Sum() == 40, "the train stops with its front at the station and loads");
        while (railway.Trains[0].AtStation) game.Run(1);
        Check(game.Tick - came == 140, "it stands for the time in the rules");
        while (industry.Offers.IsEmpty) game.Run(1);
        var works = industry.Find(plan.Actors[1])!;
        Check(works.Contracts.Any(c => c is { Completed: 1, Delivered: 0, Amount: 60 }) && railway.Trains[0].Cargo.Sum() == 0 && industry.Offers[0].Cards.Distinct().Count() == 3,
            "40 t complete the first contract, the next asks for 60 t and three cards differ");
        // Turns round in both depots and keeps going without the player.
        for (int visits = 0; visits < 4;) { bool stood = railway.Trains[0].AtStation; game.Run(1); if (!stood && railway.Trains[0].AtStation) visits++; }
        Check(railway.Trains[0].Mode == TrainMode.Running, "the route repeats by itself");

        var copy = Session.FromJson(game.ToJson());
        Check(copy.Railway.Industry.Offers[0].Cards.SequenceEqual(industry.Offers[0].Cards), "loading does not change the cards");
        foreach (var kind in Enum.GetValues<CardKind>())
        {
            var node = JsonNode.Parse(game.ToJson())!;
            node["Railway"]!["Industry"]!["Hand"] = new JsonArray(kind.ToString());
            var hand = Session.FromJson(node.ToJsonString());
            var (r, i) = (hand.Railway, hand.Railway.Industry);
            var (track, engines, cars, rate) = (r.TrackLeftMm, r.LocomotivesLeft, r.WagonsLeft, Industry.PartsPerTick(i.Find(plan.Actors[0])!));
            bool actor = kind == CardKind.Equipment;
            string right = actor ? $"card play 1 actor {plan.Actors[0]}" : "card play 1 depot 1", wrong = actor ? "card play 1 depot 1" : $"card play 1 actor {plan.Actors[0]}";
            string before = hand.ToJson();
            bool ok = Try(hand, wrong)!.Contains("Drop this card") && Try(hand, "card play 2 depot 1") != null && Try(hand, "card play 1 depot 7") != null && Try(hand, "card play 1 actor 99") != null &&
                (!actor || Try(hand, "card play 1 actor 1")!.Contains("makes nothing")) && hand.ToJson() == before && Try(hand, right) == null && i.Hand.IsEmpty;
            ok &= r.TrackLeftMm - track == (kind == CardKind.Track ? 2_000_000 : 0) && r.LocomotivesLeft - engines == (kind == CardKind.Locomotive ? 1 : 0) &&
                r.WagonsLeft - cars == (kind == CardKind.Wagons ? 2 : 0) && Industry.PartsPerTick(i.Find(plan.Actors[0])!) * 10 == rate * (actor ? 13 : 10);
            Check(ok, $"the card {kind.Title()} works on its target only");
        }
        int offers = industry.Offers.Length;
        Do(game, "card take 2");
        Check(industry.Hand.Length == 1 && industry.Offers.Length == offers - 1 && Try(game, "card take 4") != null, "taking one card ends the choice");
    }

    private static void BrokenSaves()
    {
        string text = Flat().ToJson();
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
        Damaged("no industry", n => n["Industry"] = null);
        Damaged("no stations", n => n["Stations"] = null);
        Damaged("a station on no track", n => n["Stations"] = JsonNode.Parse("""[{"Id":1,"At":{"Track":0,"AtMm":5},"Actor":1}]"""));
        Damaged("negative stock", n => n["Industry"]!["Actors"]![3]!["Stock"]![0] = -1);
        Damaged("coal in the city", n => n["Industry"]!["Actors"]![0]!["Stock"]![0] = 5);
        Damaged("too much stock", n => n["Industry"]!["Actors"]![3]!["Stock"]![0] = long.MaxValue);
        Damaged("an upgraded city", n => n["Industry"]!["Actors"]![0]!["Upgrades"] = 1);
        Damaged("a lost contract", n => n["Industry"]!["Actors"]![0]!["Contracts"] = new JsonArray());
        Damaged("an overdue contract", n => n["Industry"]!["Actors"]![0]!["Contracts"]![0]!["Delivered"] = 40);
        Damaged("an unknown card", n => n["Industry"]!["Hand"] = new JsonArray("Joker"));
        Damaged("a short offer", n => n["Industry"]!["Offers"] = JsonNode.Parse("""[{"Cards":["Track"]}]"""));
        Damaged("negative track", n => n["Industry"]!["TrackMetres"] = -1);
        Damaged("a false finish", n => n["Industry"]!["FinishedAt"] = 0);
        Damaged("repeated actors", n => n["Industry"]!["Actors"]![1]!["Id"] = 1);
        Console.WriteLine($"PASS reject {kinds} kinds of damaged actors, stations and cards");
    }

    private static void Ends(Session game)
    {
        var tracks = game.Railway.Tracks;
        foreach (var p in new[] { tracks[0].Path.PointAt(0), tracks[^1].Path.PointAt(tracks[^1].Path.LengthMm) }) Do(game, $"depot add {Math.Round(p.X)} {Math.Round(p.Y)}");
    }

    // Track from one point through others, in pieces that turn a little at a time. Trains need gentle curves.
    private static List<string> Line(params (double X, double Y)[] stops)
    {
        var commands = new List<string>();
        var (x, y) = stops[0];
        double angle = Math.Atan2(stops[1].Y - y, stops[1].X - x);
        for (int i = 1; i < stops.Length; i++)
            while (commands.Count < 200)
            {
                double left = double.Hypot(stops[i].X - x, stops[i].Y - y), want = Math.Atan2(stops[i].Y - y, stops[i].X - x);
                double turn = Math.IEEERemainder(want - angle, 2 * Math.PI);
                bool straight = Math.Abs(turn) < 0.02 || left < 60;
                double step = straight ? left : 50, by = straight ? 0 : Math.Clamp(turn, -0.35, 0.35);
                double nx = straight ? stops[i].X : x + step * Math.Cos(angle + by / 2), ny = straight ? stops[i].Y : y + step * Math.Sin(angle + by / 2);
                commands.Add(FormattableString.Invariant($"track build {x:0} {y:0} {nx:0} {ny:0}"));
                angle = straight ? want : angle + by;
                (x, y) = (Math.Round(nx), Math.Round(ny));
                if (straight) break;
            }
        return commands;
    }

    // Four actors on one line, each with the piece of track that leads to it. The shortest that can be built.
    private sealed record Plan(int[] Actors, List<string>[] Pieces, double[] Lengths);

    private static Plan? Design(Session game)
    {
        var actors = game.Railway.Industry.Actors;
        ActorState[] Of(ActorKind kind) => [.. actors.Where(a => a.Kind == kind)];
        var city = Of(ActorKind.City)[0];
        var orders = from works in Of(ActorKind.Steelworks) from coal in Of(ActorKind.CoalMine) from iron in Of(ActorKind.IronMine)
                     from chain in new ActorState[][] { [coal, works, iron, city], [iron, works, coal, city] }
                     orderby chain.Zip(chain.Skip(1)).Sum(p => double.Hypot(p.First.X - p.Second.X, p.First.Y - p.Second.Y))
                     select chain;
        foreach (var order in orders.Take(12))
            for (int sides = 0; sides < 16; sides++)
            {
                // Beside each actor the line runs straight for 120 m, across the bend it makes there.
                var stops = new List<(double X, double Y)>();
                for (int i = 0; i < 4; i++)
                {
                    var (from, to, at) = (order[Math.Max(i - 1, 0)], order[Math.Min(i + 1, 3)], order[i]);
                    double angle = Math.Atan2(to.Y - from.Y, to.X - from.X), side = (sides >> i & 1) == 0 ? 75 : -75;
                    foreach (int along in new[] { -100, 100 })
                        stops.Add((Math.Round(at.X + along * Math.Cos(angle) - side * Math.Sin(angle)), Math.Round(at.Y + along * Math.Sin(angle) + side * Math.Cos(angle))));
                }
                var trial = Session.FromJson(game.ToJson().Replace("\"TrackMetres\": 5000", "\"TrackMetres\": 50000"));
                var pieces = new List<string>[3];
                var lengths = new double[3];
                bool ok = true;
                for (int k = 0; k < 3 && ok; k++)
                {
                    pieces[k] = Line([.. stops.Take(k * 2 + 4)]);
                    pieces[k].RemoveRange(0, pieces.Take(k).Sum(p => p.Count));
                    foreach (string c in pieces[k]) if (ok && Try(trial, c) != null) ok = false;
                    lengths[k] = trial.Railway.Tracks.Sum(t => t.Path.LengthMm) / 1000.0;
                    // Stations are placed after each piece, as in the game.
                    ok = ok && (k > 0 || Place(trial, order[0].Id)) && Place(trial, order[k + 1].Id);
                }
                if (!ok) continue;
                return new([.. order.Select(o => o.Id)], pieces, lengths);
            }
        return null;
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
            if (Try(game, $"station add {Math.Round(p.X)} {Math.Round(p.Y)}") == null) return true;
        }
        return false;
    }

    private sealed record Result(long Tick, string End, string Summary);

    // Plays with the same commands as a player. One train, which goes home to get more wagons and longer track.
    private static Result PlayGame(string options, bool reload)
    {
        var game = Session.Create(["--steel", .. options.Split(' ')]);
        var plan = Design(game) ?? throw new Exception($"No line found for {options}");
        var (railway, industry) = (game.Railway, game.Railway.Industry);
        int built = 0;
        double first = 0;
        void End(int number) { var end = railway.Tracks[^1].Path.PointAt(railway.Tracks[^1].Path.LengthMm); Do(game, $"depot add {Math.Round(end.X)} {Math.Round(end.Y)}"); }
        void Build()
        {
            while (built < 3 && (built == 0 ? plan.Lengths[0] : plan.Lengths[built] - plan.Lengths[built - 1]) * 1000 + 5000 < railway.TrackLeftMm)
            {
                if (built > 0) Do(game, $"depot remove {railway.Depots[^1].Id}");
                foreach (string c in plan.Pieces[built]) Do(game, c);
                if (built == 0) { var s = railway.Tracks[0].Path.PointAt(0); Do(game, $"depot add {Math.Round(s.X)} {Math.Round(s.Y)}"); Place(game, plan.Actors[0]); }
                Place(game, plan.Actors[++built]);
                End(built);
            }
        }
        void Route() => Do(game, $"train route 1 {(built switch { 1 => "1 2", 2 => "1 2 3 2", _ => "1 2 4 3 2" })}");
        Build();
        foreach (string c in new[] { "train create 1", "train attach 1 locomotive", "train attach 1 wagon 3" }) Do(game, c);
        Route();
        Do(game, "train start 1");
        while (industry.FinishedAt == null && game.Tick < 20 * 3600 * 3)
        {
            game.Run(20);
            if (reload && game.Tick % 4460 == 0)
            {
                game = Session.FromJson(game.ToJson());
                (railway, industry) = (game.Railway, game.Railway.Industry);
            }
            while (industry.Offers is [var offer, ..])
            {
                if (first == 0) first = game.Tick / 1200.0;
                CardKind[] order = built == 3 ? [CardKind.Wagons, CardKind.Equipment, CardKind.Locomotive, CardKind.Track] : [CardKind.Track, CardKind.Wagons, CardKind.Equipment, CardKind.Locomotive];
                var best = order.First(offer.Cards.Contains);
                Do(game, $"card take {offer.Cards.IndexOf(best) + 1}");
                var made = plan.Actors[..3].Select(id => industry.Find(id)!).MinBy(a => a.Upgrades)!;
                Do(game, best == CardKind.Equipment ? $"card play 1 actor {made.Id}" : $"card play 1 depot {railway.Depots[0].Id}");
            }
            bool longer = built < 3 && (plan.Lengths[built] - plan.Lengths[built - 1]) * 1000 + 5000 < railway.TrackLeftMm;
            if (railway.Trains[0] is not { AtStation: true, NextStation: 1 } || railway.WagonsLeft == 0 && !longer) continue;
            // Track in use cannot be changed, so the train goes home first.
            Do(game, $"train send 1 {railway.Depots[0].Id}");
            while (railway.Trains[0].Mode != TrainMode.Idle) game.Run(20);
            if (railway.WagonsLeft > 0) Do(game, $"train attach 1 wagon {railway.WagonsLeft}");
            int before = built;
            Build();
            if (built > before) Route();
            Do(game, "train start 1");
        }
        if (industry.FinishedAt == null) throw new Exception($"No victory with {options}: {industry.Delivered} t");
        return new(game.Tick, game.ToJson(), $"{options}: {plan.Lengths[2]:0} m of line, first card after {first:0.0} min, 500 t after {game.Tick / 1200.0:0.0} min");
    }
}
