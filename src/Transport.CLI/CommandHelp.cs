using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

internal static class CommandHelp
{
    internal const string Welcome = "Type help for all commands, help track for a group, or help track build for details.";
    private const string Seed = "SEED ranges from 0 to 4294967295. Default 12345.";
    private const string Points = "X Y is the start and X2 Y2 is the destination, in whole metres.";

    private static readonly RailScenario Defaults = new();
    private static readonly RailScenario Game = RailScenario.Reconstruction;
    private record Entry(string Name, string Usage, string Details, string? Example = null);
    private static (string Group, Entry[] Commands)[] Catalog(Railway railway) =>
    [
        ("Starting the CLI", [
            new("shell", "", "Open an interactive session. Time advances only on command.", "--session demo.rail.json shell"),
            new("--session", "FILE [COMMAND]", "Open a JSON session or create one. Put this option first.\nOmit COMMAND for the shell. Changes save on successful exit.", "--session demo.rail.json track list"),
            new("--script", "FILE", "Read one command per line. Use - for standard input and # for comments.\nOn error, stop and report the line number.", "--script examples/passing-loop.rail"),
            new("help", "[TOPIC]", "List commands or describe a group or command. Aliases are --help and -h.", "help track preview"),
            new("exit", "", "End the shell or script. Alias quit. Save first unless using --session.")
        ]),
        ("World and saves", [
            new("world create", "[--seed SEED] [OPTIONS]", "Reset the world and clock. " + Seed +
                "\n--width M, --height M set centered extents independently. Omit for open axes." +
                "\n--style autumn-steppe|cold-valley|violet-desert sets the colors of the map. Omit to let the seed choose. It never affects the game." +
                $"\n--game starts the complete game with places that trade, contracts, cards, a homestead of your own and a train. Its options are\n--people-goal N ({Game.PeopleGoal}), --start-food T ({Game.StartFood}), --start-coal T ({Game.StartCoal}), --start-steel T ({Game.StartSteel}), --start-scrap T ({Game.StartScrap}), --wagon-limit N ({Game.WagonLimit}), --stop-time S ({Game.StopTime}),\nand spare parts with --start-track M (0), --start-locomotives N (0) and --start-wagons N (0) of each kind." +
                "\n--pine-crossing starts with a railway through a forest. Default is an empty world." +
                "\n--mountains flat|low|medium|tall sets how high ranges of mountains rise. Default medium. They stand in long strips at the same places in every height, with foothills around them. About 40% of the land has neither. Pine Crossing is flat." +
                "\n--hills none|few|medium|many sets how much of the plain rises into gentle hills up to 30 m high. About 100, 65, 40 or 12% of it stays level. Default medium. Pine Crossing has none." +
                "\n--lakes none|few|medium|many sets how much of the plain is water, about 0, 2, 5 or 10%. Default medium. Nobody can build on water. Pine Crossing has none." +
                "\n--craters none|few|medium|many sets how many craters the land has outside mountains, ravines and lakes. Default medium. Few is half and many is one and a half times as many." +
                "\n--ravines none|few|medium|many sets how many ravines lead from the mountains into the plain. Default medium. They are about 45 m deep, so track goes around their ends. Flat worlds have none, because ravines begin at mountains." +
                "\n--rifts none|few|medium|many sets how many Rifts a world with --game has. Default medium. Few is six, medium seven and many ten, if the land has room. A goal above 10 needs them." +
                $"\n--min-track M ({Defaults.MinTrack}), --min-radius M ({Defaults.MinRadius}), --snap M ({Defaults.Snap}), --clearance M ({Defaults.Clearance})." +
                $"\n--step M ({Defaults.Step}), --step-angle DEGREES ({Defaults.StepAngle}), the steps of straight and curved track. The angle divides 90." +
                $"\n--beside M ({Defaults.Beside}), the distance between tracks laid with track beside and track double. It is greater than the clearance." +
                $"\n--max-slope PERCENT ({Defaults.MaxSlope}), the steepest climb of track. --max-digging M ({Defaults.MaxDigging}), how far track may lie below or above the land." +
                $"\n--rock-height M ({Defaults.RockHeight}), --rock-slope PERCENT ({Defaults.RockSlope}). Nobody can build on rock. Land turns to rock where it is too steep, and sooner the higher it is. On mountains of medium height that is this slope low down, and from this height on everything is rock. Low and tall mountains turn to rock lower down and higher up, by their height." +
                $"\n--vehicle-length M ({Defaults.VehicleLength}), --speed M/S ({Defaults.Speed}), --acceleration CM/S2 ({Defaults.Acceleration}), --braking CM/S2 ({Defaults.Braking})." +
                "\nPositive integers. Snap, slope and digging may be zero.", "world create --seed 12345"),
            new("world status", "", "Show seed, style, elapsed ticks, the number of tracks, signals, blocks, depots and trains and the active scenario rules."),
            new("world save", "FILE", "Write the session to a JSON path, replacing an existing file.", "world save \"my railway.json\""),
            new("world load", "FILE", "Replace the session with the saved world and clock from FILE. Also opens the game inside a report.", "world load \"my railway.json\"")
        ]),
        ("Reports", [
            new("report write", "FILE", $"Write a file for finding out what went wrong. It holds the saved game, why each train stands and the last {Session.ActionsKept} actions.\nThe desktop game writes the same file with the button Report a problem and adds what was on the screen.", "report write problem.json"),
            new("report show", "FILE", "Show a report in words. Use world load to open the game inside it.", "report show problem.json")
        ]),
        ("Land", [
            new("land show", "X Y", "Show how high the land is at a place, in metres above the plain, how high it is by nature, whether it was made level when the world was created, whether it is mountain rock or water, how easy the natural land is to build on, on whose ground it is, and in ground whether there is coal, iron, oil or fertile land.", "land show -7600 -8000"),
            new("land higher", "X Y [SIZE]", $"Raise the land by one step of a round brush with its middle at X Y. SIZE is how wide it is, {string.Join(", ", Railway.BrushSizes)} m. Default {Railway.UsualBrush}." +
                "\nThe land in the middle moves by 0.5 m and less and less towards the edge. Repeat the command to go on." +
                $"\nNo land gets more than {railway.Rules.MaxDigging} m higher or lower than its natural height, and the brush never makes a slope steeper than half a metre on every metre." +
                "\nRock, water, land at track and freight yards and the whole ground of places stay as they are. land show tells whose ground a place is. The rest below the brush still moves." +
                $"\nIn the complete game every {Railway.EarthPerSteel} m3 cost 1 t of steel from your homestead. All shaped land counts together, in whole tonnes and measured from its natural height. Land that gets closer to it gives steel back.", "land higher 0 0 120"),
            new("land lower", "X Y [SIZE]", "Lower the land by one step of the brush. The same rules hold as for land higher.", "land lower 0 0 120"),
            new("land smooth", "X Y [SIZE]", "Move bumps and hollows below the brush towards the height of the land around them, at most as fast as the other brushes. The same rules hold as for land higher.", "land smooth 0 0 120"),
            new("land check", "higher|lower|smooth X Y [SIZE]", "Show how much earth one step of the brush would move, the price, and why it cannot be done. Changes nothing. A negative price comes back.", "land check higher 0 0 120"),
            new("road list", "", $"List the roads of the old world, which --game lays between the places. They are only a picture: they block nothing and nothing uses them yet.\nEach runs from a place or junction to the next. sections holds the condition in percent of every {Road.Section} m from its start. 0 cannot be seen, but the road is still there.")
        ]),
        ("Track", [
            new("track build", "X Y X2 Y2", Points +
                $"\nEither end may be in open ground or within {railway.Rules.Snap} m of existing track, at its end or anywhere along it." +
                "\nJoining track makes a junction. The new track curves to meet it smoothly." +
                $"\nTrack that starts at a junction can repeat the shape of the tracks that join there, mirrored across or along the line. It does so if X2 Y2 is within {railway.Rules.Snap} m of where such a track would end on other track. track preview lists these places." +
                $"\nMinimum length {railway.Rules.MinTrack} m, radius {railway.Rules.MinRadius} m. Keep {railway.Rules.TrackSpacing} m from other track." +
                "\nJoined tracks may run close together from their junction until they have separated. Then they keep apart." +
                "\nTrack in open ground starts and ends on the land and joined track has the height of the other track. Between its ends it climbs evenly." +
                $"\nIt climbs at most {railway.Rules.MaxSlope}% and lies at most {railway.Rules.MaxDigging} m below or above the land. It cannot cross mountain rock or water." +
                $"\nIn the complete game every {Railway.TrackPerSteel / 1000} m cost 1 t of steel from your homestead, wherever you build. Every metre that track lies below or above the land adds 50% to its price there, but the first metre is free. What is left over is spare track and used first.", "track build -180 200 180 200"),
            new("track straight", "X Y X2 Y2", $"Lay straight track towards X2 Y2, in steps of {railway.Rules.Step} m." +
                $"\nIn open ground it starts on a multiple of {railway.Rules.Step} m and its direction is a multiple of {railway.Rules.StepAngle} degrees." +
                $"\nOn existing track it starts at an end, at a junction or every {railway.Rules.Step} m, and leaves in the direction of that track." +
                "\nIts end joins track that it meets in the same direction.", "track straight 0 0 200 0"),
            new("track curve", "X Y X2 Y2 X3 Y3", "Lay a bend of 90 degrees. The first line runs from X Y to X2 Y2 with the steps of track straight." +
                "\nThe second line starts there at a right angle and reaches as far as X3 Y3, in the same steps. The track leaves along the first line and arrives along the second." +
                "\nEqual lines give a quarter circle. Otherwise the track is a quarter of an ellipse and bends most beside the shorter line.", "track curve 0 0 50 0 50 50"),
            new("track beside", "X Y X2 Y2", $"Lay track {railway.Rules.Beside} m beside existing track, from the place next to X Y to the place next to X2 Y2." +
                $"\nBoth points lie within {railway.BesideReach} m of the track to follow. The new track runs on the side of X Y and follows every bend, also across several tracks." +
                $"\nIts ends lie at an end of the followed track or every {railway.Rules.Step} m along it. A point within {railway.Rules.Snap} m of the open end of track that already runs beside it continues that track." +
                "\nIt has the height of the followed track. On slopes it becomes one track for each that it follows.", "track beside 0 10 200 10"),
            new("track double", "straight|curve X Y X2 Y2 [X3 Y3]", $"Lay two tracks {railway.Rules.Beside} m apart. The points work as in track straight and track curve and describe the first track." +
                "\nThe second runs on its left, seen in the direction of building. It runs on the right if only there it continues track, so that a pair goes on from either end." +
                "\nBoth are placed or none. Signals are yours to place. In a bend the inner track needs the minimum radius too.", "track double straight 0 0 200 0"),
            new("track preview", "[beside|[double] straight|curve] X Y X2 Y2 [X3 Y3]", "Check track from X Y to X2 Y2 without placing it. Shows how far it climbs, how fast a full train goes up, how deep it cuts into the land, what the earthworks cost and its tightest and widest radius.\nWithout a word before the points it also lists the mirror images that track build could lay from X Y.", "track preview -180 200 180 200"),
            new("track list", "", "List tracks with their ends, heights, length and the tracks they join."),
            new("track undo", "", "Remove the latest track, or the last piece of it that is left. Remove the signals and depots on it first."),
            new("track remove", "X Y [X2 Y2]", $"Remove the part of track within {railway.Rules.Snap} m of X Y, up to the nearest junction or end on each side." +
                $"\nWith X2 Y2, remove only the stretch between both points. It and what remains beside it are at least {railway.Rules.MinTrack} m long." +
                "\nTrack that joined it stays. No train may be using it. Remove signals and depots on it first. In the complete game your homestead gets back what the track and its earthworks cost.", "track remove 0 200 60 200"),
            new("track check", "X Y [X2 Y2]", "Show what track remove would take and why it cannot, without removing it.", "track check 0 200")
        ]),
        ("Signals, blocks and ways", [
            new("signal add", "X Y [--towards X2 Y2]", $"Place a signal on track within {railway.Rules.Snap} m of X Y. It divides the track into blocks." +
                "\nTrains may pass from both sides. With --towards they may pass only when heading to the side of X2 Y2.", "signal add 0 200 --towards 100 200"),
            new("signal turn", "X Y", $"Change the direction of the signal nearest to X Y, within {railway.Rules.Snap} m. It stays where it is." +
                "\nA two-way signal becomes one-way, then one-way for the other direction, then two-way again.", "signal turn 0 200"),
            new("signal remove", "X Y", $"Remove the signal nearest to X Y, within {railway.Rules.Snap} m.", "signal remove 0 200"),
            new("signal list", "", "List signals with their position, track and permitted direction and lights.\nA two-way signal shows the light along the track as it was built, then the one against it."),
            new("block list", "", "List blocks. A block is all connected track up to the nearest signals.\nNumbers can change when you build. Shows which train occupies each block."),
            new("route find", "X Y X2 Y2 [--towards X3 Y3]", "Show the shortest way for a train that only moves forward." +
                "\nThe train may start to either side, or only to the side of X3 Y3 with --towards.", "route find -100 200 100 200")
        ]),
        ("Places, contracts and cards", [
            new("actor list", "", $"List places with what they take and give, what they make a day and their stock.\nA city grows each time everything that it needs has arrived, and each step makes one People card.\nneeds_t shows what has arrived for this step. next_step_adds shows what the city will need as well after it.\nThe homestead is yours. It makes a little food, and all that you build is paid with what lies there. A freight yard on its ground unloads into it and loads from it.\nstands_on tells why a place is where it is, for example an iron vein at the foot of a hill."),
            new("rift list", "", $"List the Rifts, cells of the world where the laws of nature are broken. effect tells what each does now and when_controlled what it could do." +
                $"\nstage is raw without a station, controlled while the station has supplies, and empty when they have run out. An empty Rift acts like a raw one." +
                $"\nstation_at is where a People card would build the station and supplies what it needs, {Industry.StationUse} t a day. A yard there can bring it. It holds {Industry.StationRoom} t." +
                "\nTrack that ends in the middle of a Twin Rift goes on in the middle of the other one of the pair." +
                $"\nThe Wanderer comes when the station of a Silent Rift gets its first supplies. It gives ichor for food and moves every {Industry.WandererDays} days. next is known {Industry.WandererSeen} days before. Bring it cold light and it stays {Industry.HoldDays} days longer."),
            new("cell list", "", "List all cells of the world with what stands in them. Each place has a cell of its own, and some cells are empty.\nspot is where its place stands or can be built. It is level, has room for a freight yard and can be reached from the homestead.\nuse is place, empty, wild for land where no place can stand, or rim for cells around the region of the places.\nbuild tells which places you can build in an empty one now, and reason why a farm is not possible.\nground tells what lies there. Mines need coal or iron and wells need oil. Farms and steelworks can stand on any ground."),
            new("place build", "KIND CELL", $"Build a place at the spot of an empty cell. It works like every other place of its kind. KIND and its price in steel: {string.Join(", ", Industry.Plans.Select(p => $"{p.Kind.ToString().ToLowerInvariant()} {p.Steel} t"))}. A mine needs coal or iron in the ground and an oil well needs oil, see cell list. An oil well also needs a world with Rifts.", "place build farm 20"),
            new("engine list", "", "List the better locomotives with what they cost and why the engine works cannot build them now. Bring it the goods first."),
            new("engine build", "skyiron|ichor", "Let the engine works turn goods that lie there into a locomotive. It joins your spare parts. Use train attach to give it to a train.", "engine build skyiron"),
            new("debug goods", "", $"For testing only. Put {Railway.TestGoods} t of every resource into your homestead. The final game will not have it."),
            new("contract list", "", "List contracts that are offered, taken and completed. A new one comes about every 10 minutes."),
            new("contract accept", "N", "Take contract N. Only what arrives from now on counts. The place pays as usual, and a completed contract lets you choose one of three cards.", "contract accept 1"),
            new("card list", "", "List the cards in your hand and the three to choose from."),
            new("card take", "N", "Take card N of the three on offer into your hand.", "card take 1"),
            new("card play", "N depot DEPOT [open|covered|flat|tank] | actor ACTOR | rift RIFT", "Play card N of your hand on a depot, a place or a Rift. Better equipment and People go on a place and all others on a depot. People can also go on a Rift, which gets a station.\nWith the card Wagons choose their kind.", "card play 1 depot 1")
        ]),
        ("Freight yards, depots and trains", [
            new("yard add", "X Y", $"Place a freight yard beside track within {railway.YardReach} m of X Y. It is {Yard.Length} m long, {Yard.Width} m wide and needs nearly level ground. Your goods lie on the side of X Y." +
                "\nIt serves every track that enters at one short end and leaves at the other, without junctions inside. Three fit beside each other. Lay and remove them like any other track." +
                $"\nTrains stop with their front at the far end and choose the shortest free way to any of these tracks.\nIf the middle of the yard stands on the ground of a place, trains trade with it. The ground reaches about {PlaceGround.Usual} m on level land and less far uphill. land show tells whose ground it is.", "yard add 100 210"),
            new("yard check", "X Y", "Show what yard add would build, on which tracks trains could stop and why not on others, without building it.", "yard check 100 210"),
            new("yard remove", "N", "Remove a freight yard that no route uses and that holds no goods. No train may be using the track at its ends.", "yard remove 1"),
            new("yard list", "", "List freight yards with the places they serve, your goods there and their tracks, and why trains cannot stop on some."),
            new("depot add", "X Y", $"Place a depot at the open end of track within {railway.Rules.Snap} m of X Y. Any number of trains fits inside.", "depot add -180 200"),
            new("depot remove", "N", "Remove an empty depot. No train may be using the track there.", "depot remove 1"),
            new("depot list", "", "List depots with their numbers and the trains inside."),
            new("train create", "DEPOT", "Create an empty train in a depot. Trains are numbered from 1.", "train create 1"),
            new("train attach", "N locomotive|skyiron|ichor|open|covered|flat|tank [COUNT]", $"Add a locomotive or wagons to a train parked in a depot. A train has at most one locomotive." +
                $"\nOpen wagons carry coal, iron, scrap, black glass, cold light and skyiron, covered ones food, flat ones steel and tank wagons oil and ichor. Skyiron and ichor are better locomotives from the engine works. Each wagon holds {Industry.WagonLoad} t." +
                $"\nIn the complete game a wagon costs {Railway.WagonSteel} t and a locomotive {Railway.LocomotiveSteel} t of steel from your homestead. Spare ones from cards are used first." +
                $"\nEach vehicle takes up {railway.Rules.VehicleLength} m. COUNT is for wagons and defaults to 1.", "train attach 1 open 4"),
            new("train detach", "N locomotive|open|covered|flat|tank [COUNT]", "Take a locomotive of any kind or wagons off a train parked in a depot. A skyiron or ichor engine goes to your spare parts. The steel goes to your homestead. Cargo that no longer fits is lost.", "train detach 1 open"),
            new("train send", "N DEPOT", "Send a train to a depot, where it parks. Its route is on hold until train start. A parked train leaves when the first block is free.", "train send 1 2"),
            new("train route", "N [STOP STOP ...]", "Give a train the yards that it visits again and again. Omit them to clear the route." +
                "\nA STOP is the number of a yard with what to unload and load there, for example 2-food+coal." +
                "\nThe number alone unloads what the place takes and loads what it gives, or unloads everything at a yard without a place. At your homestead it unloads everything and loads food. 2+ does neither." +
                "\nWhat the place gives lies at your yard, so goods without room on the train wait there. The locomotive takes coal from the yard." +
                $"\nThe train leaves when it is loaded. @full at the end lets it wait until its wagons for these goods are full, and @30 for 30 seconds, from {Stop.LeastSeconds} to {Stop.MostSeconds}." +
                "\nA waiting train goes on trading once a second. It blocks the track and can wait forever. A new order sends it on." +
                "\nThe last order wins. The train starts at once, even if it was sent to a depot, and keeps heading for the same yard if the new route has it." +
                "\nWithout a locomotive it only remembers the route. It turns round in depots on its way.", "train route 1 1+food 2-food+coal@full"),
            new("train stop", "N", "Brake to a stop. The train keeps the blocks it occupies.", "train stop 1"),
            new("train start", "N", "Start a train that was stopped or found no way. A train that was sent to a depot goes back to its route.", "train start 1"),
            new("train remove", "N", "Take a train off the map wherever it is.", "train remove 1"),
            new("train list", "", "List trains with their position, speed, blocks and what they wait for."),
            new("train show", "N", "Show each vehicle of a train from front to back: the coal of the locomotive and the goods in each wagon.\nWagons of one kind fill from the front, one resource after another.", "train show 1")
        ]),
        ("Time", [
            new("simulation run", "TICKS", $"Run the game for a nonnegative number of ticks. {GameTime.TicksPerSecond} ticks make one second.\nThe resulting tick must fit a signed 64-bit integer.", "simulation run 200")
        ]),
        ("Map", [
            new("map buildable", "[CENTER_X CENTER_Y WIDTH]", "Draw how easy the natural land is to build on, with one digit for each place.\n0 is rock or water, where nobody can build. 9 is level, and lower numbers are steeper. Track, yards and places are not on this map.\nThe three values work as in map render. land show gives the exact share of one place.", "map buildable 0 0 6000"),
            new("map render", "[CENTER_X CENTER_Y WIDTH]", "Draw the default view or supply all three values in metres.\nCENTER_X and CENTER_Y select the center. WIDTH must be positive. Above 4000 m trees are omitted.\nHills are land that rises more than 2 m. Old roads are drawn with -, also where they cannot be seen any more.\nDefault view is 0 0 1280.", "map render 0 210 420")
        ]),
        ("Standalone snapshots (outside the shell)", [
            new("SEED", "", "Print terrain before, during and after railway clearance. " + Seed, "12345")
        ])
    ];

    internal static void Print(string[] words, Railway railway)
    {
        string topic = string.Join(' ', words) switch
        {
            "quit" => "exit",
            "-h" or "--help" => "help",
            "--seed" => "world create",
            var name => name
        };
        bool all = topic.Length == 0;
        if (all)
        {
            Console.WriteLine("Transport.CLI [--session FILE] shell | --script FILE | COMMAND");
            Console.WriteLine(Welcome);
            Console.WriteLine("Uppercase words are parameters. Brackets mean optional. Double-quote paths with spaces.");
        }
        bool found = false;
        foreach (var (group, commands) in Catalog(railway))
        {
            bool heading = true;
            foreach (var entry in commands)
            {
                if (!all && !entry.Name.Equals(topic, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Name.StartsWith(topic + " ", StringComparison.OrdinalIgnoreCase)) continue;
                if (heading)
                {
                    if (all) Console.WriteLine($"\n{group}");
                    if (group is "Land" or "Track" or "Map")
                        Console.WriteLine("  Whole metres. Use world status for active construction bounds. Map views are independent.");
                    heading = false;
                }
                found = true;
                Console.WriteLine("  " + (entry.Name + " " + entry.Usage).TrimEnd());
                foreach (var line in entry.Details.Split('\n')) Console.WriteLine("    " + line);
                if (entry.Example != null) Console.WriteLine("    Example  " + entry.Example);
            }
        }
        if (!found) throw new InvalidDataException($"Unknown help topic '{topic}'. Type help to see all commands.");
    }
}
