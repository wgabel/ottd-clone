using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

internal static class CommandHelp
{
    internal const string Welcome = "Type help for all commands, help track for a group, or help track build for details.";
    private const string Seed = "SEED ranges from 0 to 4294967295. Default 12345.";
    private const string Points = "X Y is the start and X2 Y2 is the destination, in whole metres.";

    private static readonly RailScenario Defaults = new();
    private static readonly RailScenario Game = RailScenario.Complete;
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
                $"\n--game starts the complete game with a city, places that make goods, a storage and a train. Its options are\n--start-energy N ({Game.StartEnergy}) and --stop-time S ({Game.StopTime})." +
                "\n--pine-crossing starts with a railway through a forest. Default is an empty world." +
                "\n--mountains flat|low|medium|tall sets how high ranges of mountains rise. Default medium. They stand in long strips at the same places in every height, with foothills around them. About 40% of the land has neither. Pine Crossing is flat." +
                "\n--hills none|few|medium|many sets how much of the plain rises into hills: wide, gentle ones and groups of small, steep ones, each up to about 25 m high at a land height of 100%. With medium about a third of it stays nearly level, more with few and less with many. Default medium. Pine Crossing has none." +
                "\n--lakes none|few|medium|many sets how much of the plain is water, about 0, 2, 5 or 10%. Default medium. Nobody can build on water. Pine Crossing has none." +
                "\n--craters none|few|medium|many sets how many craters the land has outside mountains, ravines and lakes. Default medium. Few is half and many is one and a half times as many." +
                "\n--ravines none|few|medium|many sets how many ravines lead from the mountains into the plain. Default medium. They are about 45 m deep at a land height of 100%, so track goes around their ends. Flat worlds have none, because ravines begin at mountains." +
                $"\n--min-track M ({Defaults.MinTrack}), --min-radius M ({Defaults.MinRadius}), --snap M ({Defaults.Snap}), --clearance M ({Defaults.Clearance})." +
                $"\n--step M ({Defaults.Step}), --step-angle DEGREES ({Defaults.StepAngle}), the steps of straight and curved track. The angle divides 90." +
                $"\n--beside M ({Defaults.Beside}), the distance between tracks laid with track beside and track double. It is greater than the clearance." +
                $"\n--max-slope PERCENT ({Defaults.MaxSlope}), the steepest climb of track. --max-digging M ({Defaults.MaxDigging}), how far track may lie below the land. Higher than that above it track stands on a bridge. --headroom M ({Defaults.Headroom}), the least height between two tracks when one passes over the other." +
                $"\n--land-height PERCENT ({Defaults.LandHeight}) stretches all land up and down: mountains, hills, the plain and ravines, but not craters. 100 is the height that each was designed with." +
                $"\n--slope-weight PERCENT ({Defaults.SlopeWeight}), how much of a slope trains feel. At 100 slopes slow them as in nature, and at 0 not at all." +
                $"\n--rock-height M ({Defaults.RockHeight}), --rock-slope PERCENT ({Defaults.RockSlope}). Nobody can build on rock. Land turns to rock where it is too steep, and sooner the higher it is. On mountains of medium height that is this slope low down, and from this height on everything is rock. Low and tall mountains turn to rock lower down and higher up, by their height. The land height stretches this height too, but not the slope." +
                $"\n--vehicle-length M ({Defaults.VehicleLength}), --speed M/S ({Defaults.Speed}, with --game {Game.Speed}) that no train exceeds, --acceleration CM/S2 ({Defaults.Acceleration}), --braking CM/S2 ({Defaults.Braking})." +
                "\nPositive integers. Snap, slope and digging may be zero.", "world create --seed 12345"),
            new("world status", "", "Show seed, elapsed ticks, the number of tracks, signals, blocks, depots and trains and the active scenario rules.\nIn the complete game also the day, your energy, what trains and track use of it in a day, what trains brought on the last whole day, and the people of the city."),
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
                $"\nIn the complete game {Railway.EarthPerKilometre} m3 of moved earth use as much energy every day as 1 km of track. Land that gets back to its natural height uses nothing.", "land higher 0 0 120"),
            new("land lower", "X Y [SIZE]", "Lower the land by one step of the brush. The same rules hold as for land higher.", "land lower 0 0 120"),
            new("land smooth", "X Y [SIZE]", "Move bumps and hollows below the brush towards the height of the land around them, at most as fast as the other brushes. The same rules hold as for land higher.", "land smooth 0 0 120"),
            new("land check", "higher|lower|smooth X Y [SIZE]", "Show how much earth one step of the brush would move, how much more energy the land would use every day, and why it cannot be done. Changes nothing.", "land check higher 0 0 120"),
            new("road list", "", $"List the roads of the old world, which --game lays between the places. They are only a picture: they block nothing and nothing uses them yet.\nEach runs from a place or junction to the next. sections holds the condition in percent of every {Road.Section} m from its start. 0 cannot be seen, but the road is still there.")
        ]),
        ("Track", [
            new("track build", "X Y X2 Y2 [--grid] [--follow] [--start-height M] [--height M]", Points +
                $"\nEither end may be in open ground or within {railway.Rules.Snap} m of existing track, at its end or anywhere along it." +
                $"\nWith --grid each end in open ground moves to the nearest point of the grid, whose points are multiples of {railway.Rules.Step} m. On existing track it moves to where that track runs through such a point or else crosses the nearest line of the grid." +
                "\nJoining track makes a junction. The new track curves to meet it smoothly." +
                $"\nTrack that starts at a junction can repeat the shape of the tracks that join there, mirrored across or along the line. It does so if X2 Y2 is within {railway.Rules.Snap} m of where such a track would end on other track. track preview lists these places." +
                $"\nMinimum length {railway.Rules.MinTrack} m, radius {railway.Rules.MinRadius} m. Keep {railway.Rules.TrackSpacing} m from other track." +
                "\nJoined tracks may run close together from their junction until they have separated. Then they keep apart." +
                "\nTrack in open ground starts and ends on the land and joined track has the height of the other track. Between its ends it climbs evenly." +
                $"\nWith --follow it goes up and down with the land instead, and its slope changes gradually over about 40 m. It goes on with the slope of the track that it joins. It cuts or fills only where the land is steeper than track can climb or bends more sharply. Near an end that lies above or below the land it leaves the land no farther than it has to. Also for track straight, curve and double." +
                $"\nIt climbs at most {railway.Rules.MaxSlope}% and lies at most {railway.Rules.MaxDigging} m below the land. It can pass above rock but not through it, and it cannot cross water." +
                $"\n--start-height M and --height M put the start and the end M metres above the land, or below it with a negative number. Ends that join track keep its height. Also for track straight, curve and double." +
                $"\nMore than {railway.Rules.MaxDigging} m above the land it stands on a bridge. It passes over other track {railway.Rules.Headroom} m or more above it, and then the two have no block and no path in common." +
                $"\nIn the complete game laying track is free, but every kilometre uses {Railway.TrackTenths / 10m} energy a day. Track counts as 50% longer for every metre that it lies below or above the land, but the first metre is free.", "track build -180 200 180 200"),
            new("track straight", "X Y X2 Y2 [--grid] [--follow]", $"Lay straight track towards X2 Y2, in steps of {railway.Rules.Step} m." +
                $"\nIn open ground it starts on a multiple of {railway.Rules.Step} m and its direction is a multiple of {railway.Rules.StepAngle} degrees." +
                $"\nOn existing track it starts at an end, at a junction or every {railway.Rules.Step} m, and leaves in the direction of that track." +
                "\nWith --grid it runs along the grid or diagonally and ends on a point of the grid, or at an end of track or a junction straight ahead near X2 Y2. On existing track it starts where that track meets the grid, as in track build. If its line misses the points of the grid it keeps to the usual steps." +
                "\nIts end joins track that it meets in the same direction.", "track straight 0 0 200 0"),
            new("track curve", "X Y X2 Y2 X3 Y3 [--grid] [--follow]", "Lay a bend of 90 degrees. The first line runs from X Y to X2 Y2 with the steps of track straight." +
                "\nThe second line starts there at a right angle and reaches as far as X3 Y3, in the same steps. The track leaves along the first line and arrives along the second." +
                "\nWith --grid both lines end on points of the grid, as in track straight." +
                "\nEqual lines give a quarter circle. Otherwise the track is a quarter of an ellipse and bends most beside the shorter line.", "track curve 0 0 50 0 50 50"),
            new("track beside", "X Y X2 Y2", $"Lay track {railway.Rules.Beside} m beside existing track, from the place next to X Y to the place next to X2 Y2." +
                $"\nBoth points lie within {railway.BesideReach} m of the track to follow. The new track runs on the side of X Y and follows every bend, also across several tracks." +
                $"\nIts ends lie at an end of the followed track or every {railway.Rules.Step} m along it. A point within {railway.Rules.Snap} m of the open end of track that already runs beside it continues that track." +
                "\nIt has the height of the followed track. On slopes it becomes one track for each that it follows.", "track beside 0 10 200 10"),
            new("track double", "straight|curve X Y X2 Y2 [X3 Y3] [--grid] [--follow]", $"Lay two tracks {railway.Rules.Beside} m apart. The points work as in track straight and track curve and describe the first track." +
                "\nThe second runs on its left, seen in the direction of building. It runs on the right if only there it continues track, so that a pair goes on from either end." +
                "\nWith --grid only the first track keeps to the grid. The second stays beside it, so on diagonals it runs between the points." +
                "\nBoth are placed or none. Signals are yours to place. In a bend the inner track needs the minimum radius too.", "track double straight 0 0 200 0"),
            new("track preview", "[beside|loop|circle|[double] straight|curve] X Y X2 Y2 [X3 Y3|WIDTH] [--grid] [--follow]", "Check track from X Y to X2 Y2 without placing it. Shows how far it climbs, how fast a full train goes up, how deep it cuts into the land, how much energy it would use every day and its tightest and widest radius.\nWithout a word before the points it also lists the mirror images that track build could lay from X Y.", "track preview -180 200 180 200"),
            new("track loop", "X Y X2 Y2 [WIDTH]", $"Lay an even turning loop between the open ends of two parallel tracks. Both ends lie within {railway.Rules.Snap} m of the points." +
                $"\nThe width is in metres, in steps of {railway.Rules.Step}. Without it the loop is as small as possible.", "track loop 200 0 200 10"),
            new("track circle", "X Y X2 Y2 [--grid]", $"Lay a circle through X Y with its opposite side near X2 Y2, in steps of {railway.Rules.Step} m. The smallest is {2 * railway.Rules.MinRadius} m across." +
                "\nOn existing track it touches that track and lies on the side of X2 Y2. It consists of two halves, so track undo takes two steps." +
                "\nWith --grid a start on track lies where that track meets the grid, as in track build.", "track circle 0 0 0 100"),
            new("track mirrors", "X Y", $"List the mirror images of the connections within {Railway.MirrorReach} m of X Y, with their ends. track build between both ends lays one." +
                "\nThose that complete an X are listed even if they are not allowed, with the reason.", "track mirrors 100 5"),
            new("track crossings", "", $"List the places where tracks cross. They may cross at {Railway.CrossingDegrees} degrees or more and at the same height, but not in a freight yard. Trains cannot turn there. Tracks that pass over each other on a bridge are not in this list."),
            new("track bridges", "", $"List the bridges, which appear by themselves where track lies more than {railway.Rules.MaxDigging} m above the land or passes over other track."),
            new("track list", "", "List tracks with their ends, heights, length and the tracks they join."),
            new("track undo", "", "Remove the latest track, or the last piece of it that is left, with the signals on it. Remove a depot on it first."),
            new("track remove", "X Y [X2 Y2]", $"Remove the part of track within {railway.Rules.Snap} m of X Y, up to the nearest junction or end on each side." +
                $"\nWith X2 Y2, remove only the stretch between both points. It and what remains beside it are at least {railway.Rules.MinTrack} m long." +
                "\nTrack that joined it stays. Signals on the removed track go with it. No train may be using it. Remove a depot on it first.", "track remove 0 200 60 200"),
            new("track check", "X Y [X2 Y2]", "Show what track remove would take and why it cannot, without removing it.", "track check 0 200")
        ]),
        ("Signals, blocks and ways", [
            new("signal add", "X Y [--towards X2 Y2]", $"Place a signal on track within {railway.Rules.Snap} m of X Y. It divides the track into blocks." +
                "\nTrains may pass from both sides. With --towards they may pass only when heading to the side of X2 Y2.", "signal add 0 200 --towards 100 200"),
            new("signal add", "X Y --path --towards X2 Y2 [--one-way]", "Place a path signal for trains heading to the side of X2 Y2." +
                "\nIt lets a train in as soon as a path is free up to the next signal that faces it, its stop or a depot, even if other trains are in the block." +
                "\nTrains from the other side pass it as if it were not there. With --one-way they cannot.", "signal add 0 200 --path --towards 100 200"),
            new("signal turn", "X Y", $"Change the direction of the signal nearest to X Y, within {railway.Rules.Snap} m. It stays where it is." +
                "\nA two-way signal becomes one-way, then one-way for the other direction, then two-way again." +
                "\nA path signal faces the other way, then becomes one-way, then one-way for the other direction, then faces the first way again.", "signal turn 0 200"),
            new("signal remove", "X Y", $"Remove the signal nearest to X Y, within {railway.Rules.Snap} m.", "signal remove 0 200"),
            new("signal list", "", "List signals with their position, track and permitted direction and lights.\nA two-way signal shows the light along the track as it was built, then the one against it.\nA path signal is green only while a train has a path through it."),
            new("block list", "", "List blocks. A block is all connected track up to the nearest signals.\nNumbers can change when you build. Shows which trains occupy each block." +
                "\nEach part ends with the way that one-way signals leave open: both, forward or backward along the track, or none."),
            new("route find", "X Y X2 Y2 [--towards X3 Y3]", "Show the shortest way for a train that only moves forward." +
                "\nThe train may start to either side, or only to the side of X3 Y3 with --towards.", "route find -100 200 100 200")
        ]),
        ("City, places and energy", [
            new("city show", "", $"Show the level of the city, how many people it has, how far it is to the next checkpoint, what it needs, how much of that it gets and what the next checkpoint waits for.\nIt grows while it gets more than 70% of its needs and shrinks with less, but never below the last checkpoint. A checkpoint needs at least 80% of every single thing. There are {City.Checkpoints}, and each gives a card."),
            new("city fields", "", $"List the land that the city takes as it grows, in order. A field holds {City.InField} people and {CityFields.InDistrict} fields make a district, which has one main look.\nstate is city, filling for the last one that it has begun, checkpoint for those it takes before the next checkpoint, or later. No houses ever stand in a park. Track and yards can be built on all of them."),
            new("card list", "", $"List the {Railway.CardsOffered} cards to choose from when the city has passed a checkpoint, and the cards that you can use."),
            new("card choose", "CARD", $"Choose one of the offered cards. It waits until you use it. If several checkpoints wait, the oldest comes first.\nCARD is {string.Join(", ", Railway.CardKinds.Select(c => c.Word()))}.", "card choose betterboilers"),
            new("card use", "CARD [N]", $"Use a card. It is gone and what it does stays. Several of the same kind add up.{string.Concat(Railway.CardKinds.Select(c => $"\n{c.Word()}: {Railway.CardOf(c).Text}."))}" +
                "\nN is the number of a place for deepershaft and secondgood, and the number of a storage for biggerstorage and longerreach. Removing a storage loses its cards." +
                "\nThe second good is iron for a coal mine, coal for an iron mine or a quarry, lumber for a farm and food for a sawmill.", "card use longerreach 1"),
            new("card check", "CARD [N]", "Show whether a card could be used and why not, without using it.", "card check longerreach 1"),
            new("city roads", "", $"List the main roads that the city has besides the old ones of road list. It grows along both. They end {CityRoads.Far} m from its middle, block nothing and nothing uses them. points lists places about 100 m apart, as X:Y."),
            new("place list", "", $"List places with what they make and take, how much they can make in a day, what lies there and how much fits.\nA place grows while trains take away what it makes, one that lives from its land up to {Industry.MostRaw} t a day, or more with cards. A full place stops and slowly shrinks to {Industry.LeastRate} t.\nstands_on tells why a place is where it is, for example an iron vein at the foot of a hill."),
            new("cell list", "", "List all cells of the world with what stands in them. Each place has a cell of its own, and some cells are empty.\nuse is place, empty, wild for land where no place can stand, or rim for cells around the region of the places."),
            new("engine list", "", "List all locomotives with their price and the energy they use, the people from which they can be bought, and their speed with the usual number of wagons."),
            new("debug goods", "", $"For testing only. Put {Railway.TestGoods} t of every resource into your first storage. The final game will not have it.")
        ]),
        ("Freight yards, depots and trains", [
            new("yard add", "X Y", $"Place a freight yard beside track within {railway.YardReach} m of X Y. It is {Yard.Length} m long, {Yard.Width} m wide and needs nearly level ground. The goods lie on the side of X Y." +
                "\nIt serves every track that enters at one short end and leaves at the other, without junctions inside. Three fit beside each other. Lay and remove them like any other track." +
                $"\nTrains stop with their front at the far end and choose the shortest free way to any of these tracks.\nIf the middle of the yard stands on the ground of a place, trains load and unload there and the yard is free. The ground reaches about {PlaceGround.Usual} m on level land and less far uphill. land show tells whose ground it is." +
                $"\nAnywhere else, also on the ground of the city, it is a storage. In the complete game that costs {Railway.StoragePrice} energy. It holds up to {Railway.StorageHolds} t of every good, and the city takes what it needs from storages within {string.Join(", ", City.Stages.DistinctBy(s => s.Reach).Select(s => $"{s.Reach} m ({s.Title.ToLowerInvariant()})"))} of its middle. Coal and lumber in storages are your energy.", "yard add 100 210"),
            new("yard check", "X Y", "Show what yard add would build, on which tracks trains could stop and why not on others, without building it.", "yard check 100 210"),
            new("yard remove", "N", $"Remove a freight yard that no route uses and that holds no goods. No train may be using the track at its ends. A storage gives back its {Railway.StoragePrice} energy. The last one stays.", "yard remove 1"),
            new("yard list", "", "List freight yards with the places they serve, the goods there and their tracks, and why trains cannot stop on some. serves_city tells whether the city takes goods from a storage."),
            new("depot add", "X Y", $"Place a depot at the open end of track within {railway.Rules.Snap} m of X Y. Any number of trains fits inside.", "depot add -180 200"),
            new("depot remove", "N", "Remove an empty depot. No train may be using the track there.", "depot remove 1"),
            new("depot list", "", "List depots with their numbers and the trains inside."),
            new("depot ends", "", "List the open ends of track without a depot. A depot can stand at each of them."),
            new("train create", "DEPOT", "Create an empty train in a depot. Trains are numbered from 1.", "train create 1"),
            new("train engine", "N ENGINE|none", $"Buy a locomotive for a train parked in a depot, replace it or sell it. A train has one. A sold one gives back its full price." +
                $"\nENGINE and its price in energy: {string.Join(", ", Railway.EngineKinds.Select(k => $"{k.Word()} {Railway.EngineOf(k).Price}"))}. Better ones come when the city grows, see engine list. In worlds without --game they are free." +
                "\nIn the complete game a train uses energy while it is under way, also when it waits, and none when it is stopped or parked. Without energy trains crawl.", "train engine 1 oldsteam"),
            new("train attach", "N GOODS [COUNT]", $"Add wagons to a train parked in a depot. They are free. Every resource has wagons of its own, and each holds {Industry.WagonLoad} t. GOODS is {string.Join(", ", Industry.Resources.Select(r => r.Word()))}." +
                $"\nThere is no limit, but weight slows a train, above all uphill. An empty wagon weighs {Railway.WagonWeight} t. A train that is too heavy crawls at walking speed." +
                $"\nEach vehicle takes up {railway.Rules.VehicleLength} m. COUNT defaults to 1.", "train attach 1 coal 4"),
            new("train detach", "N GOODS [COUNT]", "Take wagons off a train parked in a depot. Cargo that no longer fits is lost.", "train detach 1 coal"),
            new("train send", "N DEPOT", "Send a train to a depot, where it parks. Its route is on hold until train start. A parked train leaves when the first block is free.", "train send 1 2"),
            new("route create", "STOP STOP ...", "Create a route, a list of yards that its trains visit again and again. Routes are numbered from 1." +
                "\nA STOP is the number of a yard with what to unload and load there, for example 2-food+coal." +
                "\nThe number alone unloads what the place takes and loads what it makes, or unloads everything at a storage. 2+ does neither." +
                "\nWhat has no room at the place or storage stays on the train." +
                $"\nThe train leaves when it is loaded. @full at the end lets it wait until its wagons for these goods are full, and @30 for 30 seconds, from {Stop.LeastSeconds} to {Stop.MostSeconds}." +
                "\nA waiting train goes on loading and unloading once a second. It blocks the track and can wait forever. A new order sends it on." +
                "\nA route is called after its first and last stop until it gets a name.", "route create 1 2+coal@full"),
            new("route stops", "N STOP STOP ...", "Change the stops of a route for all its trains. Each keeps heading for the same yard if the route still has it, and otherwise for the first.", "route stops 1 1 2+coal@30"),
            new("route name", "N [NAME]", $"Name a route, with up to {Railway.LongestName} characters. Without NAME it is called after its stops again.", "route name 1 \"Coal line\""),
            new("route remove", "N", "Remove a route. Its trains become unspecified: they have no stops and brake to a stop, unless they are on their way to a depot.", "route remove 1"),
            new("route list", "", "List routes with their stops and trains, and then the unspecified trains."),
            new("route show", "N", "Show a whole round of a route on the shortest way: its length, how far it climbs, its slopes, stops and the depots where trains turn round.\nslope_percent is negative on the way down. slowest_when_full_kmh is the speed of a train on its steepest climb with all wagons full.", "route show 1"),
            new("train route", "N ROUTE|none", "Put a train on a route. It starts at once, even if it was sent to a depot, and keeps heading for the same yard if the route has it." +
                "\nRefused if no way leads to that stop. It turns round in depots on its way. Without a locomotive it only remembers the route." +
                "\nnone makes it unspecified. Then it brakes to a stop, unless it is on its way to a depot.", "train route 1 1"),
            new("train stop", "N", "Brake to a stop. The train keeps the blocks it occupies and uses no energy.", "train stop 1"),
            new("train start", "N", "Start a train that was stopped or found no way. A train that was sent to a depot goes back to its route.", "train start 1"),
            new("train remove", "N", "Take a train off the map wherever it is. The price of its locomotive comes back.", "train remove 1"),
            new("train list", "", "List trains with their position, speed, blocks and what they wait for.\nclaimed_ahead is the track that a train has claimed in front of it, in metres along each track in the order of travel."),
            new("train show", "N", "Show each vehicle of a train from front to back: the locomotive and the goods in each wagon.\nWagons for the same goods fill from the front.", "train show 1")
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
