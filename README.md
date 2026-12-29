# Freight railway prototype

A railway game whose simulation runs without graphics. Start with a scrap yard, a few fields, one train and some steel in a ruined land. Swap food for coal and coal for steel, and use the steel for more track and trains. Help a city grow to bring people back.

![The window of a coal mine, with the two bars and the folded cards of the player](docs/game.jpg)

> **This is the third sprint.** It is a complete but barebones game. All its numbers are first guesses.

See [the game design](docs/GAME_DESIGN.md#4-railway-traffic) for the approved rules.

## Play on the desktop

On Windows, install .NET 11 and Godot 4.8 .NET, then run `Play.cmd`. It asks for the Godot executable once and starts a [new game](#rebuild-the-land) on a random map. **New game** in the menu at the top right starts another one, and `Play.cmd --seed 12345` opens a certain map. While a map is prepared, a loading screen lists each step and how long it took.

Choose what the land is like with one option, for example `Play.cmd --hills many`. `--hills`, `--ravines`, `--lakes`, `--craters` and `--rifts` take `none`, `few`, `medium` or `many`, and `--mountains` takes `flat`, `low`, `medium` or `tall`. `Play.cmd --pine` opens a line in a forest, without a goal or cargo.

## Rebuild the land

Settle ten People cards. A [city](#the-city) makes one each time it grows. The game shows how long you took, and you can go on afterwards.

You are a scrapper who lives beside an old railway. You repaired a locomotive and built a few wagons for it. Your homestead has a shack full of inventions, a scrap yard and a few plots with food. It holds 60 t of food, 40 t of coal, 40 t of steel and 30 t of scrap. About 300 m of old track pass it, with a freight yard at the homestead and a depot at each end. Your train stands in one of them.

**Everything you build is paid from your homestead**, anywhere on the map. Goods in freight yards or on trains do not count until a train unloads them at your homestead.

1. The small map shows your homestead (Y), coal mines (C), iron mines (I), steelworks (W), farms (F), the city (T), scrap piles (P), a wreck (K), an oil well (O) and the engine works (E). Thin lines divide the land into cells, and filled ones are [Rifts](#control-rifts). Click it to look at a place.
2. Take the **track** tool in the bar at the bottom and lay track from the old line across the ground of a coal mine and a steelworks. Each kind of place has ground of its own color. The price stands beside the pointer.
3. Click **Buildings** and take the **freight yard** tool. Yellow lines show how far the ground of each place reaches. Point beside the track inside such a line, on the side where the goods should lie, and click. The preview shows the tracks where trains will stop. Track and freight yards may stand on the outer buildings of a place, which make room for free, but not on its middle.
4. Take the **depot** tool from the same list and place a depot at the far end of the line. Trains turn round there.
5. Right click to put the tool down. Click your train and press **Create route**. Then click the freight yards on the map in the order of the trip. **Cargo** shows what the train unloads and loads at a stop and lets you change that.
6. Press **Save and run**. Click the play button to let time run. A new game starts paused, and a yellow sign says so.

### What a train carries

The window of a train shows it from the side, with the locomotive at the left. Under each wagon stand its goods, a bar and the tonnes, also for covered wagons. Under the locomotive stands its coal. Click a vehicle to read more about it. A long train scrolls sideways.

Wagons of one kind fill from the front, one resource after another, so one wagon can hold the end of the coal and the start of the iron.

### Routes

A train visits its stops one after another and then starts again at the first. It never reverses, so it needs a depot or a turning loop at each end of its line.

- **Edit route** opens the stops. Click a freight yard on the map or choose it from the list to add it. Drag a stop to move it.
- **When loaded**: the train takes what is there and goes on after a few seconds.
- **Full load**: it waits until every wagon for the goods it loads there is full. It can wait forever, and other trains cannot pass it. A new order sends it on.
- **Set time**: it goes on loading for 10 to 300 seconds and leaves with what it has.
- A waiting train repeats its trade once a second, so a mine takes the food as soon as it has coal to pay with.
- **The last order wins.** **Go to depot** puts the route on hold and the train parks when it arrives. **Resume route** or a new route forgets the depot. The train keeps heading for the same yard if the new route has it, and otherwise starts from the first.

### Trade

Nothing is free, but nobody uses money. When a train unloads what a place takes, the place pays at once with what it makes.

| You bring | You get | From |
| --- | --- | --- |
| 1 t of food | 2 t of coal, iron or scrap | Coal mine, iron mine, scrap pile or wreck |
| 3 t of coal, iron or scrap | 1 t of steel | Steelworks |
| 1 t of steel | 4 t of food | Farm |
| All that the city needs for a step | A People card | [City](#the-city) |

- The payment lies at your freight yard. If the train has no wagon for it, it waits there for one that has.
- A place keeps what it takes and [works better with it](#supplies). It takes only what it can pay for. The rest stays on the train.
- Every freight yard also stores your goods. Build one anywhere on the track to keep goods between two lines. To build with them, take them to your homestead.
- The plots of your homestead add 4 t of food a day for nothing. Equipment and People cards make it more. If you lose everything else, you can start again with it. A day lasts one minute.
- Scrap piles and wrecks run out and disappear.

### Supplies

Mines, farms and steelworks work alone, and make more while they have supplies. What you trade with them is their supply. They store up to 200 t of what they make and any amount of supplies.

| Place | Alone | With supplies | Uses in a day |
| --- | --- | --- | --- |
| Coal mine or iron mine | 20 t | 40 t | 20 t of food |
| Farm | 20 t | 40 t | 10 t of steel |
| Steelworks | 4 t | 24 t | 20 t of coal and 20 t of iron or scrap |

- While a place has all of its supplies it is boosted, and its panel says so in green. The panel shows what the place makes and uses in a day, how many days of boost its supplies are enough for, and what the boost needs. Hold the mouse over a supply to see what you get for it. In closer views the name on the map shows the supplies too.
- Without supplies a place goes back to what it makes alone. While its storage is full it stops and uses nothing.
- Equipment and People cards make a place produce more and use more supplies in the same measure.
- In the terminal, `actors` shows `boosted`, the tonnes a day that a place makes and uses now in `makes_now_t` and `uses_now_t`, the amounts in `stock_t`, whether each supply is `used`, `missing`, `waiting` for another one or left alone because the storage is `full`, and in `supplies_last_s` the seconds it lasts at work.

### The city

The city grows in steps. When everything for a step has arrived it grows, gives you a People card and starts on the next step. Later steps need more kinds of goods.

| Step | Food | Coal | Steel |
| --- | --- | --- | --- |
| 1 to 3 | 60 t | | |
| 4 to 6 | 60 t | 60 t | |
| 7 and later | 60 t | 60 t | 20 t |

From step 11 on it also needs 20 t of black glass and from step 14 on 20 t of cold light. They come from [Rifts](#control-rifts).

- Its panel shows a bar for each need and what the next step adds. Each step brings another house and more lit windows, and later more smoke.
- The city does not trade goods that it does not need yet. They stay in your freight yard beside it. More than a step needs counts for the next one.
- The city never shrinks. It keeps growing after you have reached the goal.
- When a need is new, add it to the stop of a train. The orders of a stop do not change by themselves.

### Trains and steel

| Wagon | Carries |
| --- | --- |
| Open | Coal, iron, scrap, black glass, cold light and skyiron |
| Covered | Food |
| Flat | Steel |
| Tank | Raw oil and ichor |

- A wagon holds 20 t. A train has at most 8 wagons.
- 100 m of track cost 1 t of steel, and more where it [cuts into a hill or lies on a bank](#build-in-hills-and-mountains). A wagon costs 5 t and a locomotive 20 t. To get another train, click a depot, add a train and give it a locomotive and wagons. The steel comes from your homestead. Whatever you remove gives it back.
- The locomotive burns 1 t of coal every 3 km and has room for 5 t. It fills up at every stop where you have coal. Without coal it crawls at a quarter of its speed.
- A train stays for 5 seconds at a stop and does not wait for a full load.

### Contracts and cards

About every ten minutes a place offers a contract, for example 80 t of food for a mine. A message tells you. Accept it in the panel of the place or in the list of contracts. Only what arrives afterwards counts, and the place still pays as usual. There is no time limit.

A completed contract lets you choose one of three cards. Click a card at the left edge to pull it out, then drag it onto its target. People cards come only from cities.

| Card | Drag it onto | Effect |
| --- | --- | --- |
| People | A place or a Rift | A place works 50% better for good. In a city, all deliveries count 50% more. A Rift gets a [station](#control-rifts). |
| Track | A depot | 1 km of track without steel |
| Wagons | A depot | Two wagons of a kind you choose |
| Locomotive | A depot | One locomotive without steel |
| Better equipment | A place | It works 30% better for good |
| Faster trains | A depot | All trains are 15% faster |
| Longer trains | A depot | Every train can have one more wagon |

## Control Rifts

> Rifts are new and **nobody has played with them yet**. All numbers are first guesses.

A Rift is a piece of land where the laws of nature are broken. Its ground is torn at the edges and it has weather of its own. While nobody controls it, it only does harm.

| Rift | While nobody controls it | While you control it | Supplies |
| --- | --- | --- | --- |
| Swift | Trains go at half speed | Trains go at double speed | Coal |
| Changing | Coal and iron on trains become scrap | Coal becomes black glass, iron becomes skyiron, and black glass with oil on the same train becomes cold light | Food |
| Leaden | Loaded trains go at a quarter of their speed | Hills do not slow trains | Skyiron |
| Silent | Nothing can enter | Track can be built, and its wreck gives ichor | Black glass |
| Twin | The way through is closed | Track that ends in the middle goes on in the middle of the other Twin Rift | Ichor |

1. Drag a People card onto a Rift. A station appears at the marked place, just inside the edge.
2. Place a freight yard on its ground and bring supplies. It uses 5 t a day and holds 100 t. For a Silent Rift the yard has to be **outside** the edge, because no train gets in without supplies.
3. When the supplies run out, the Rift does harm again until more arrive. Trains wait in front of a closed Silent or Twin Rift and go on by themselves.

- Goods change once on each trip through a Changing Rift. One trip too many turns cold light and skyiron into scrap. Black glass without enough oil becomes scrap too.
- The **engine works** turns steel, skyiron and ichor into better locomotives. Bring the goods, click it and press **Build**. Then add the new locomotive to a train in a depot.
- The **Wanderer** comes when a Silent Rift gets its first supplies. It gives ichor for food and moves on every 60 days. Cold light holds it for longer.
- `F11` hides the weather or the ground of Rifts. The game stays the same.

### Read the land

Places stand where the land suits them. Mines and wells stand on coal, iron and oil, and farms on fertile land. Cities prefer lakes and ruins, and scrap lies on old battlefields. Click a place to read why it is there, or an empty cell to read what its ground holds. The ground itself does not show it yet. In the terminal, `actor list` shows it in `stands_on`.

### Build your own places

Some cells are empty. Look for the words **Empty cell** and click there to build a farm, a mine, an oil well or a steelworks with steel from your homestead. The ground is level, has room for a freight yard, and track from your homestead can reach it. A mine needs coal or iron in the ground and an oil well needs oil. The panel shows what is there. In the terminal, `cell list` and `land show` tell it in `ground`. It works like any other place of its kind. A few cells in high mountains are too wild for a place and have no sign.

## Use the bars

![The bar at the bottom with the list of trains](docs/toolbar.png)

The whole game can be played with the mouse. Point at a button to see what it does and which key does the same. Some buttons slide out a list of smaller ones. Click the button again, the land or `Esc` to close it.

| Buttons | What they do |
| --- | --- |
| Track | Takes the track tool. The list has [four ways to lay track](#lay-track), the switch for double track, the tool that removes track and undo. |
| Signals | Takes the tool for signals. |
| Land | [Raise, lower and smooth land](#shape-the-land) with a brush. |
| Buildings | Freight yards and depots. |
| Trains | All your trains and what they do. Click one to go there and open it. |
| Contracts | All contracts. The number says how many wait for your answer. |
| View | Rotate left and right, whole map and home. Hold a button to keep rotating. |

Click a tool again or right click the land to put it down. Each block has its own color while you hold a tool.

| In the bar at the top | What it does |
| --- | --- |
| Goods | What your homestead holds. Click one to see what lies in your freight yards. The list of steel also has your spare parts. |
| People | Settled People cards and the goal. |
| Day and time | A day lasts one minute at normal speed. |
| Play or pause, speed | Control time. |
| Menu | New game, open, save, report a problem and options. |

| In the lists | What it does |
| --- | --- |
| Undo | Removes the latest track, or the last piece of it that is left. Remove the signals and depots on it first. |
| New, open, save | A new game asks for a second click. The terminal uses the same files. |
| Report a problem | Writes a file with your game, why each train stands, your last 200 actions and errors of the program, and opens its folder. Nothing is sent. Folder names are left out. Send the file to whoever looks into the problem. |
| Options | How the picture looks. Turn off ambient occlusion first if the game runs slowly. A map style is only a preview. **Perspective** is a trial that makes far things look smaller. |

| Mouse | Action |
| --- | --- |
| Left click with the track tool | Choose where track starts, then where it ends. The next piece continues from there. Green can be built and red shows why not. |
| Left click with signals | Place a two-way signal. Click it again to make it one-way, to turn it round and to remove it. |
| Left click with the remove tool | Remove the part of track up to the nearest junction or end on each side. |
| Drag along track with the remove tool | Remove only that stretch. Right click while you hold the button to let go of it. |
| Left click with freight yards or depots | Place one, or remove the one that is there. |
| Right click | Cancel the piece, then put the tool down. It counts when you let go of the button. |
| Left click without a tool | Open a place, a freight yard, a depot or a train. |
| Right drag | Move the view, with or without a tool. Dragging with the left button does the same without a tool. |
| Middle drag | Sideways rotates the view. Up lowers the camera and down raises it, by at most 10° from the angle that belongs to the zoom. Home and whole map undo that. |
| Wheel | Zoom towards the pointer. The camera sinks as it gets closer, from 48° above the land in wide views to 30° in the closest. The scale at the lower left shows how long 10 m, 200 m or 1 km is at this zoom. It is exact from left to right. The view is tilted, so distances up and down the screen look a quarter shorter in wide views and half as long in the closest. |
| Click a card at the left edge | Pull it out of the deck to read it. A click elsewhere folds it back. |
| Drag a card | Play it on what lies under it. Its edge turns green over something that accepts it and red over something that does not. Equal cards lie on one another with their number. |
| Click on the small map | Look at that part of the land. |

The keys are shortcuts and never needed.

| Key | Same as |
| --- | --- |
| `B`, `S`, `T`, `D`, `X`, `Z` | Track, signals, freight yards, depots, remove track, undo |
| `Esc` | Right click |
| `C` | Contracts |
| `Q`, `E`, `M`, `Home` | Rotate left, rotate right, whole map, home |
| `P` | Perspective |
| `Space`, `1` to `4` | Play or pause, the speeds |
| `Ctrl+O`, `Ctrl+S` | Open, save |
| `R`, `L`, `F1` to `F12`, `V` | The options from top to bottom, except when contour lines show. `L` steps through versions of their look. `V` switches between textured land and the comic book |

The meter in the lower left corner shows frames per second, the time for one frame and the time the graphics card needs for it.

Each lamp on a signal hangs on the side of the block it describes. Green means free. The number above a train turns orange while it waits and red after a crash or when it has no way.

## Map styles

![The same place in Autumn steppe, Cold valley and Violet desert](docs/map-styles.jpg)

Every map has one of three styles: `autumn-steppe`, `cold-valley` or `violet-desert`. The seed picks it, and the same seed always gives the same style. Choose one yourself with `world create --style cold-valley`. `world status` shows it. A style changes only colors, never the game. See the [color principles](docs/COLORS.md).

## Play from the terminal

From the repository root with .NET 11, run an example or open an interactive session.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run --project src/Transport.CLI -- --script examples/curves.rail
dotnet run --project src/Transport.CLI -- --script examples/double-track.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

Type `help` for the full reference, `help signal` for a group or `help track build` for one command.

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Start again at tick zero or inspect the world. `--pine-crossing` starts with a railway through a forest. `--style` chooses the look of the map, otherwise the seed does. `--mountains` is `flat`, `low`, `medium` or `tall`, and `--hills`, `--ravines`, `--lakes`, `--craters` and `--rifts` are `none`, `few`, `medium` or `many`. `--game` starts the [complete game](#rebuild-the-land), and `help world create` lists its options. |
| `world save FILE`, `world load FILE` | Write or restore the current state as versioned JSON. |
| `report write FILE`, `report show FILE` | Write a report about a problem or read one. `world load` opens the game inside a report. |
| `track build X Y X2 Y2` | Lay track in whole metres. From a junction it can [mirror the tracks](#lay-track) that join there. |
| `track straight X Y X2 Y2` | Lay straight track in steps of 10 m. |
| `track curve X Y X2 Y2 X3 Y3` | Lay a bend of 90 degrees along two guiding lines, from the start to the corner and from there to the end. |
| `track beside X Y X2 Y2` | Lay track beside existing track, between two places next to it. |
| `track double straight\|curve ...` | Lay two tracks at once. The points are those of `track straight` and `track curve`. |
| `track preview [straight\|curve] X Y X2 Y2 [X3 Y3]` | Check track without placing it. Shows its tightest and widest radius, how much it climbs, how fast a full train is there, how deep it lies in a cutting or how high on a bank, and the price. For free track it also lists the mirror images that could start there. |
| `land show X Y` | Show the height of the land and its natural height, whether it was made level when the world was created, whether it is rock or water, how easy the natural land is to build on, and on whose ground it is. |
| `land higher\|lower\|smooth X Y [SIZE]` | [Shape the land](#shape-the-land) with one step of a round brush that is 30, 60 or 120 m wide. Without a size it is 60. |
| `land check higher\|lower\|smooth X Y [SIZE]` | Show how much earth that would move, the price and why it cannot be done. |
| `track list`, `track undo` | List track or remove the latest piece. |
| `track remove X Y [X2 Y2]` | Remove the part of track at a place, or only the stretch between two places. |
| `track check X Y [X2 Y2]` | Show what would be removed and why it cannot be. |
| `signal add X Y [--towards X2 Y2]` | Place a two-way signal, or a one-way signal for trains heading to the side of X2 Y2. |
| `signal turn X Y` | Change the nearest signal from two-way to one-way, then to the other direction, then back. |
| `signal remove X Y`, `signal list` | Remove the nearest signal or list all of them with their lights. |
| `block list` | List the blocks and the trains that occupy them. |
| `depot add X Y`, `depot remove N`, `depot list` | Place a depot at an open end of track, remove an empty one or list all. |
| `yard add X Y`, `yard remove N` | Place a [freight yard](#freight-yards) beside track, with the goods on the side of the point, or remove one. |
| `yard check X Y` | Show what `yard add` would build and on which tracks trains could stop, without building it. |
| `yard list` | List all freight yards with the goods there and their tracks, and why trains cannot stop on some. |
| `road list` | List the [old roads](docs/GAME_DESIGN.md#old-roads) with their ends, length and condition. |
| `debug goods` | Only for testing: put 100 t of every resource into your homestead. The **Test** button in the bar at the top does the same. |
| `rift list`, `cell list` | Show the [Rifts](#control-rifts) with what they do and need, or all cells of the world. |
| `place build KIND CELL` | [Build a place](#build-your-own-places) in an empty cell. |
| `engine list`, `engine build skyiron\|ichor` | Show what the engine works can build, or order it. |
| `actor list` | Show what every place takes, gives, makes and stores. |
| `contract list`, `contract accept N` | Show the contracts or take one. |
| `card list`, `card take N` | Show the cards or choose one of the three on offer. |
| `card play N depot D [open\|covered\|flat\|tank]`, `card play N actor A`, `card play N rift R` | Play a card on its target. The card Wagons needs their kind. |
| `train create DEPOT` | Create an empty train in a depot. |
| `train attach N locomotive\|skyiron\|ichor\|open\|covered\|flat\|tank [COUNT]`, `train detach ...` | Change a train parked in a depot. |
| `train route N [STOP STOP ...]` | Give a train the stops it visits again and again. `2-food+coal` unloads food and loads coal at yard 2, and `2` alone means its usual orders. `@full` at the end waits for a full load and `@30` for 30 seconds. The train starts at once. Without stops the route is deleted. |
| `train send N DEPOT` | Send a train to a depot. Its route is on hold. |
| `train stop N`, `train start N` | Brake to a stop, or start and continue. A train that was sent to a depot goes back to its route. |
| `train remove N` | Take a train off the map. |
| `train list` | Show each train, its speed and blocks, and what it waits for. |
| `train show N` | Show each vehicle of a train: the coal of the locomotive and the goods in each wagon. |
| `route find X Y X2 Y2 [--towards X3 Y3]` | Show the shortest way for a train that only moves forward. |
| `simulation run TICKS` | Advance the clock. 20 ticks are one second. |
| `map render [X Y WIDTH]` | Draw the map. Old roads are drawn with `-`, also where they have faded. |
| `map buildable [X Y WIDTH]` | Draw [how easy the land is to build on](#see-where-you-can-build), from 0 for rock and water to 9 for level land. |

Use `--session FILE` before a command, shell or script to open a save and write changes on success. A failed script reports its line number, returns code 2 and leaves the session unchanged. Saves use format 27. Older formats are rejected while the game is in early development.

## Freight yards

Trains load and unload in freight yards. A yard is 80 m long and 45 m wide, holds your goods and trades with the place on whose ground its middle stands. That ground reaches about 200 m on level land, less far uphill, and never across water or rock. It needs nearly level ground.

- Place it beside a track. The goods lie on the side where you point, and the other side has room for three tracks.
- Trains stop on every track that enters at one short end of the yard and leaves at the other. There may be no junctions inside. Lay these tracks like any other, before or after the yard.
- A pale loading floor and a striped board at each end show where trains stop. If they are missing, click the yard to read why.
- A route names the yard and not a track. The train takes the shortest free way to any track in it.
- Lines that never touch can use the same yard and share its goods.
- A yard costs nothing. It can be removed once it is empty and no route uses it.

## Lay track

Either end of new track can lie in open ground, at the end of other track or anywhere along it. Points within 4 m of track snap to it, and to its end first. Joining track in the middle makes a junction. The game bends the new track so that it meets existing track smoothly.

![A circle, a symmetrical junction and a bend with its guiding lines](docs/curves.jpg)

The list above the **Track** button chooses how the track tool works:

| Way | Clicks | Result |
| --- | --- | --- |
| Straight | Start, end | A straight line |
| Curved | Start, corner, end | A bend of 90 degrees. The track leaves along the first dotted line and arrives along the second. |
| Free | Start, end | The shortest smooth shape between two places, without steps |
| Beside | Next to a track, then farther along it | Track that follows other track through every bend, 10 m away |

**Double** is a switch for straight and curved track. It lays a second track 10 m to the left of the one you draw. Start at the end of a pair and both go on.

- Straight and curved track comes in steps of 10 m. In open ground it starts on a multiple of 10 m and leaves in steps of 15 degrees. On other track it follows that track and starts at an end, at a junction or every 10 m.
- Two lines of the same length give a perfect quarter circle. Four of them close a circle. Otherwise the bend is a quarter of an ellipse, sharpest beside the shorter line. Lines of 50 m and 80 m reach a radius of 31 m, which is almost the limit.
- The next piece goes on where the last one ended. Right click goes back one step.
- For a symmetrical junction of two bends, lay a bend from the line to the side and a short straight on from its end. Then lay the same bend from the other side to the same place.

Mirrored track, for example to connect three tracks beside each other:

- Lay the first connection with **Free**. Then start the next one at the same junction. Dotted lines show the tracks that join there, mirrored to the other side of the line, to its other direction and both.
- Point within 4 m of the end of a dotted line. The new track gets exactly that shape. Anywhere else free track works as always.
- A dotted line appears only where it ends on other track in the same direction and the new track is allowed.
- After each piece, right click and start at the junction again. With three tracks, four connections in one junction lead from every track to every other. See the [example](examples/three-tracks.rail).
- Such a junction is one block up to the nearest signals, so one train at a time can use it.

Track beside other track:

- Beside works up to 20 m from a track, on the side where you click first. The new track is as high as its neighbour. It starts and ends at an end of the neighbour or every 10 m along it.
- To continue track that already runs beside other track, click its open end.
- The inner track of a bend needs a radius of 30 m too, so the outer one needs at least 40 m.
- Everything is placed or nothing.
- The result is ordinary track. Undo takes one track at a time, so a pair needs two.
- Trains use any free track. Place [one-way signals](#divide-track-into-blocks) so that they keep right.

These rules hold for all track:

- Curves need a radius of at least 30 m and track needs a length of at least 8 m.
- Track keeps 6.25 m from other track. Joined tracks may run close together from their junction until they have separated. Then they keep apart. Track that never separates is refused.
- Junctions and ends divide track into parts, and a part can be removed on its own. Track in a freight yard can be removed like any other. The yard, its goods and the routes of trains stay.
- You can also remove only a stretch. It and what remains beside it, up to the next junction or end, must each be at least 8 m long.
- Signals and depots protect the part or stretch they stand on. Remove them first.
- When a joined track is removed, its junction disappears and the parts beside it are one again.
- `track undo` removes the latest piece.
- You can build while trains run. Only track that a train has claimed cannot be changed, with the junctions and signals along it. That is the track under the train and ahead of it, in whole pieces between junctions, signals and ends of yards. The rest of its block is free to change. The game names the train that is in the way.
- New track may join the place where the claimed track of a train ends, so you can build on for a train at a dead end. Start it again with `train start`.
- A change cannot put two trains in the same block, for example when you remove the signal between them.
- A new signal can appear too close for a train to stop. The train then passes it at red.

The limits are options of `world create`.

## Build in hills and mountains

![Mountains in Autumn steppe, Cold valley and Violet desert](docs/mountains.jpg)

The shape of the land is the puzzle of every line. **A short steep line is cheap but slow. A level one costs steel or a detour.**

Gentle hills up to 30 m high lie on the plain, and the level land between them makes natural routes. Choose how many a new world has with `world create --hills none`, `few`, `medium` or `many`. About 100, 65, 40 or 12% of the plain stays level. Without the option a new world has a medium amount. Lakes lie on the level land.

Mountains stand in long ranges with crooked crests, side ridges and single extinct volcanoes. Gaps and passes lead through them, and green foothills lie around them. About 40% of the land has neither. Choose the height with `world create --mountains flat`, `low`, `medium` or `tall`. The highest summits reach about 340, 610 or 970 m. Without the option a new world has medium mountains. Tall ones make track much harder. The plain rises gently from the lakes towards the mountains, by up to 50 m. A world without mountains and Pine Crossing have level plains.

![A ravine with rocks along its walls and trees on its floor](docs/ravine.jpg)

**Ravines** lead from the foot of the mountains out into the plain, up to 3.6 km long and about 45 m deep. Rocks stand side by side along their walls and trees fill the floor. The rocks are only a look, and they disappear near track and land that you shape. `Play.cmd --cliffs` opens the view at a ravine. **Track goes around their ends**, like around a lake. They never cut into a mountain, and lakes, craters and places keep clear of them. Choose how many a new world has with `world create --ravines none`, `few`, `medium` or `many`. Without the option a new world has a medium amount. Flat worlds have none.

You can see where you can build. **Grass can be built on and bare rock cannot.** Land turns to rock where it is too steep, and sooner the higher it is. Most slopes are green, so a line can climb them where they are gentle enough. Steep crests and high summits are bare.

![Contour lines on hills beside a railway](docs/contours.jpg)

**Contour lines** are gray and show the height of the land you can build on. A thin line stands for every 2 m and a bold one for every 10 m. The closer they are, the steeper the land. Where thin lines are less than about 29 m apart, the land is steeper than the 7% that track may climb, so cross it at an angle or let the track cut into it. Dashed lines lie below the plain, in craters and ravines. The plain, rock, cuttings and banks have none. Wide views show only the bold lines. They show while you hold a tool. The options keep them on or off. `L` steps through five versions of gray and width, and shows the lines if they are hidden. `land show X Y` tells the exact height of one place in the terminal.

**Region lines** are pale and divide the land into its regions, which the terminal calls cells. Each place has a region of its own, and others are empty or a Rift. The sides are straight and the lines follow the hills. A Rift has a dark crack instead. Switch the lines with `F12` or in the options. `cell list` tells the corners in the terminal.

![A train on a line over a hill, with cuttings and banks](docs/hills.jpg)

- Track climbs at most 7%, which is 7 m on 100 m. It climbs evenly from one end of a piece to the other.
- An end in open ground lies on the land. An end that joins other track takes the height of that track.
- Between its ends, track may lie at most 6 m below or above the land. The cutting or bank appears by itself, and the land comes back when you remove the track.
- Short pieces follow the land more closely than one long piece.
- **Digging costs steel.** Every metre of depth or height adds 50% to the price of the track, and the first metre is free. 100 m of track 3 m deep cost 2 t. Removing the track gives everything back.
- **Climbing slows trains.** A full train loses 10% of its top speed for each 1% of slope and an empty one 5%. It never drops below 10%. Downhill it keeps its normal speed. The slope is measured from the front to the rear of the train, so a long train hardly notices a short bump.
- While you build, the text at the lower left shows the climb, how fast a full train is there and the steel for earthworks. The panel of a train shows its speed and slope.
- A depot stands level and costs nothing.
- Track cannot cross other track, also not at another height. There are no tunnels or bridges yet.

Change the limits with `--max-slope`, `--max-digging`, `--rock-height` and `--rock-slope`. The last two are the height above which mountains of medium height are bare and the steepest green slope at their foot.

### See where you can build

![The same land as usual and as the map of buildable land](docs/buildable.jpg)

Press `F9` once, or choose **Map of the land** in the options, for the map of buildable land. Black is rock or water, where nobody can build. White is level, and the darker the gray, the steeper the land. The map shows only the natural land, so [shaped land](#shape-the-land), track, yards and places do not change it. Press `F9` again for the other maps. In the terminal, `map buildable` draws the same map with digits.

### Shape the land

Make room for track and for freight yards between places with the brushes in the **Land** list. A freight yard needs 80 by 45 m of nearly level land.

| Brush | Key | |
| --- | --- | --- |
| Higher | `G` | Raises the land |
| Lower | `H` | Lowers the land |
| Smooth | `J` | Takes out bumps and hollows |

Hold the left button over the land. It changes at once and then every half second until you let go, also while you move the pointer and while the game is paused. The circle shows the brush. It works most in the middle and fades towards the edge. Choose a size of 30, 60 or 120 m in the list or with `Page up` and `Page down`.

For example, hold **Higher** over the low side of a slope for a few seconds. Then go over the whole area with **Smooth** until it is level enough.

- No land gets more than 6 m higher or lower than nature made it. Track on shaped land keeps to the same limit.
- Rock, lakes and land at track and freight yards stay as they are. The rest below the brush still moves.
- **The whole ground of a place is protected**, also that of your homestead. Lines show its border while you hold a brush. A freight yard that serves a place has to stand on that ground, so find a level spot for it there.
- Every 2,000 m³ of earth cost 1 t of steel. Your homestead pays, and the brush stops when it has no steel left.
- To undo a hill, lower it again. Land that gets closer to its natural height gives the steel back.

In the terminal each `land higher`, `land lower` or `land smooth` is one step, and `land check` shows what it would do. See `examples/shaped-land.rail`.

### Try other mountains

The mountain workshop is a development tool, not a part of the finished game. Start it with `Play.cmd --mountain-workshop`, followed by `low` or `tall` for another height than medium. It opens an empty world with **New ranges**, the mountains of the game. The other choices at the top are the older kinds that games had before 2026-12-29. One main shape decides where every mountain of theirs, its summit and the valleys around it are. Spurs run down its slopes from the main crest, with smaller ones on their sides. All other steps add detail in proportion to it.

- **New ranges** stand in long strips with crooked crests, side ridges, passes, foothills and single volcanoes. They are made only from layered noise. Their own steps are **Ranges**, **Foothills**, **Ravines**, **Volcanoes** and **Green**. Lower **Height** or raise **Distance** or **Gaps** for more room to build, and **Knots** to bunch mountains up.
- `G` or **Gray relief** shows only light and shade on gray land, to judge its shape. Trees keep their color, so it is clearest above 1.6 km.
- Choose one of five older kinds of mountains at the top, or all of them mixed. Kinds differ in how the main shape becomes height, in their numbers and in the color of their rock. The sliders change only the chosen kind, except for **Regions** and **Main shape**, which all have in common.

  | Kind | Shape |
  | --- | --- |
  | Alpine | Sharp peaks with spurs, and the design in older files |
  | Old | Low, wide and green |
  | Tables | Groups of small tables with flat green tops above striped cliffs. **Table size** divides them more or less |
  | Towers | Groups of steep pillars |
  | Volcanoes | Cones with a crater on high places of the main shape. They are extinct |

- With all kinds mixed, **Shares** sets how common each one is and how large its areas are.
- Switch a step off to see what it adds. Click its name to open its sliders. A star marks a changed step.
- **Giants** makes the highest parts of the mountains several times as high, in the middle of the largest regions. Their summits and valleys stay at the same places and the mountains around them do not change. `N` goes to a giant while it is on. Raise **Region size** for wider and gentler ones. Ash begins higher up, because it follows the highest land. Lower **Ash height** if the other mountains should keep theirs.
- **Growth** lets grass and trees climb the mountains up to a **Tree line**. Trees get smaller and rarer towards it, and steep land stays bare. What is green can be built on in the game. Without this step everything above 40 m is bare.
- Land is made again when you release a slider, first where you look. Paint changes at once.
- The view goes up to 8 km from top to bottom, five times wider than in the game. `M` shows all of it. Above 1.6 km there are no trees and less detail.
- `C` compares your design with the mountains of the game. `N` goes to other mountains and `Shift+N` to another world.
- `Ctrl+S` saves the design as a small text file and `Ctrl+O` opens one. Steps in older files that no longer exist are skipped.

### Try craters

![Craters in Autumn steppe, Cold valley and Violet desert](docs/craters.jpg)

The crater workshop is another development tool. Games use the same craters, see [Build around craters](#build-around-craters). Start it with `Play.cmd --crater-workshop`. It opens an empty flat world with the craters of an old war, 65 to 400 m wide. They lie close together on battlefields and are rare elsewhere. Newer ones cut into older ones. Rims are broken and bent, and earth slid down the walls. Older ones are shallow and full of grass and ferns. Only the steepest places are rock, by the same rule as in the mountains. Many small craters of 4 to 36 m lie between them. They are only painted on the ground.

- Switches, sliders, `N`, `Shift+N`, `Ctrl+S` and `Ctrl+O` work as in the mountain workshop. There is nothing to compare with.
- The view goes up to 3.6 km from top to bottom.

### Try chasms and ravines

The tear workshop is a development tool too. **No game has this land yet.** Start it with `Play.cmd --tear-workshop`. It opens an empty world and shows one of two ideas, which you pick at the top.

| Idea | What it shows |
| --- | --- |
| Torn range | A long mountain range. Peaks stand in a row, crests run down from each peak, and tears between them aim at the same peak and end on the way up. Two tears of a range are chasms without a visible bottom, and the others are overgrown ravines |
| Crater ravines | Ravines full of trees that lead from the floor of a large crater up to the plain |

- Switch **Warp** off to see the straight lines behind a range. **Bend** and **Bend size** decide how crooked it is.
- **Into** says how far tears climb the mountain, **Amount** how many there are and **Number** how many of them are chasms.
- Nothing can be built in a chasm. Ravines follow the rules of hills: green land yes, rock no. Raise **Sides** above about 58% and their sides turn to rock.
- The floor of a crater ravine never climbs more than 5.5%, so track could follow it. **Level places** gives some of them room for a freight yard.
- The other controls work as in the mountain workshop. `N` goes to another range or crater. There is nothing to compare with.
- The view goes up to 8 km from top to bottom. Trees appear below 1.6 km.

### Design a model

The models concept tool is a development tool for finding the form of a model quickly. Its models are concepts to be finished in Blender. Games never read them. Start it with `Play.cmd --models-concept-tool`, or on any system with `godot --path src/Transport.Client.Godot res://ModelsConceptTool.tscn`. It opens without a world.

1. Set up a shape with the sliders on the right. It is see-through until you click **Add**.
2. Shapes that were added together are one **layer**. Click any of them, or its name on the left, to choose the whole layer and change it.
3. Choose **Same level** or **Child** and click **New shape** again. A child is glued to every shape of the chosen layer and moves with it. It is not stretched with it.

| Sliders | What they do |
| --- | --- |
| Start from | **Cube**, **Round plane**, which is a thin round plate, **Flowing** for domes, mushroom hats and other soft shapes, **Pitched roof** or **Arch** |
| Color | Swatches, or any color from the picker. All copies of a layer share it. A layer without a color has that of its parent, and the x takes its color away. **Light source** makes a shape shine in its color with a halo of a chosen **Strength**. It lights nothing around it, and the layers glued to it do not shine |
| Size | X, Y and Z from 0.1 to 300 percent of the initial cube. 100 is in the middle. The cube is 10 m wide on the first level, and 40% of the longest side of its parent below it |
| Form | **Roundness** goes from a cube to a sphere, or to a cylinder with **Upright edges**. **Facets** is how many flat faces a rounded edge has, and 1 makes a bevel. **Taper** makes the top narrower, and slants both ends of a pitched roof. An arch has an **Opening**, where 0 is solid for windows and doors, and can be **Pointed** |
| Flow | Only for flowing shapes. Drag the points of the outline, which is spun around the middle. Dome, Mushroom, Onion, Bell and Tent are places to start. **Lobes** are waves around the edge with a **Lobe depth** and a **Droop** between them. **Twist**, **Bend** and **Unevenness** make the shape less regular |
| Offset | From the middle of the parent, where 100 is its surface. A first layer stands on the ground |
| Rotation | Turns every copy around its own middle. A slanted beam sinks a little into its parent and leaves no gap |
| Symmetry | None, a line, a circle, a mirror or scatter. **Scatter** puts copies in random places inside a **Radius** that keep **Room** between them. A **mirror** reflects a shape with everything glued to it to the other side of its parent, left and right, front and back, or both. Lines and circles have a **Count**. **Spacing** in X, Y and Z is how far each copy is from the one before. Several directions at once make steps and overhangs, and Y makes a circle climb like a spiral. **Radius** is the size of a circle. Copies in a circle turn with it. Around the sides of a parent a circle follows its outline |
| Deviation | How far copies stray from the symmetry |

- **Random shape** adds a layer with random options. **Vary** changes the chosen layer or its whole level, starting from what it is now. **How different** sets how much. **6 versions** shows six changes side by side, and a click takes one. A locked layer is never varied.
- The chosen layer has a yellow line around it. **Vary** and random models never change colors or light sources.
- **Copy** takes the chosen layer with everything glued to it. **Paste sibling** puts it on the same level as the chosen layer and **Paste child** glues it to every shape of that layer. A copy keeps its size, and moves aside if it would lie exactly on another layer.
- **Clear** removes everything. Undo brings it back.
- Give a layer a name at the top of its sliders. The list on the left shows about how many triangles each layer has with all its copies.
- **Show levels** hides the details below a level.
- Drag turns the view, the right button moves it and the wheel zooms. `F` shows everything.
- `Enter` adds, `Esc` cancels, `Delete` deletes a layer with its children. `Ctrl+Z` and `Ctrl+Y` undo and redo. `Ctrl+C` copies, `Ctrl+V` pastes a sibling and `Ctrl+Shift+V` a child. `Ctrl+S` and `Ctrl+O` save and open a small text file. `Ctrl+E` shows the export.
- A model has at most 150,000 triangles. The tool refuses more, because every slider changes the model while you drag it.

#### Export a model to Blender

Click **Export** or press `Ctrl+E`, choose the two settings and click **Save as .glb**. In Blender, open the file with **File > Import > glTF 2.0**.

| Setting | What it does |
| --- | --- |
| Smoothing | Details smaller than this disappear, from 0 to 100 cm. It starts at 2 cm |
| Leave out the underside | Removes faces that lie on the ground, because nobody sees them. It is on at the start |

- The whole concept becomes one model at its real size in metres, with the middle of the ground as its origin. Shapes that cross are joined into one skin and nothing is left inside.
- Every color becomes a material with its name. Light sources become glowing materials.
- Joining cuts faces along the lines where shapes meet. A building with many small parts on its walls can therefore get more triangles than before, until you raise **Smoothing**. The tool tells both numbers. Buildings often need about 10 to 20 cm, and large rocks 45 cm.
- The concept stays as it is. The tool cannot open a .glb file, so save the concept too. A shape that has not been added yet is left out.
- Without the window: `godot --headless --path src/Transport.Client.Godot res://ModelsConceptTool.tscn -- --design my.concept.json --export my.glb`. Use full paths. `--smoothing 0.1` sets the smoothing in metres and `--underside` keeps the underside.

#### Random places

The tab **Random** on the left makes a whole place out of five ingredients. The result is made of normal layers with names, so everything can be changed by hand.

| Ingredient | What it is |
| --- | --- |
| Core | What is seen from far away |
| Motif | A small form that comes back in several sizes |
| Layout | A ring, wings, rows, scattered groups, a crowd or a small city |
| History | What was added later, and what broke |
| Details | Small things on the walls and roofs |

- **Founded in** and **Extended in** choose from Industrial, Organic, Gothic, Byzantine, Art Deco and Brutalist. **Extended** is how much was added later, from nothing to a place that is mostly the second style.
- **Order** goes from wild to strictly symmetrical, **Damage** from intact to ruined and **Detail** from plain to rich. A place never has more than **Most shapes**, and the least visible ones are left out first. It always fits into the ring of 41 m.
- Moving these sliders changes the place on screen. Once you have edited it by hand they leave it alone until you make a new one.
- **Roll one part again** changes one ingredient and keeps the choices of the others. Changes made by hand are lost, and Undo brings them back.
- The style **Free** has no rules and makes a random collection of shapes. Its check marks choose which shapes it, **Random shape** and **Vary** may use. One always stays on.

`ActorStyles.cs` holds the shapes of each style. A new style needs a core, a motif, an annex and a few details there.

#### Pictures of a concept

To look at a concept without opening the tool, draw it from six sides into one PNG file. This also prints its layers with their triangles. It needs a screen, on a machine without one a virtual screen as in [the build guide](docs/AGENT_SKILLS.md#build-and-look).

```sh
godot --path src/Transport.Client.Godot res://ModelsConceptTool.tscn -- --design my.concept.json --pictures my.png
```

Use full paths for both files. Agents build whole models this way with [the skill for the models concept tool](.agents/skills/transport-models-concept-tool/SKILL.md). Numbers have the names and ranges of the sliders in `Concept.cs`, everything left out has its usual value, and `Unit` is the side of the initial cube in metres. Each layer needs its own `Id`.

## Build around craters

Every new world has the craters of the workshop, close together on old battlefields. Large ones are real hollows with a raised rim. **Track can cross a shallow crater but not a deep one**, because it may lie at most 6 m above the land. Steep walls are rock. Small craters are only painted. The small map shows hollows dark and the terminal shows them as `,`.

Choose how many a new world has with `world create --craters none`, `few`, `medium` or `many`, or start with `Play.cmd --craters many`. Without the option a new world has a medium amount. Mountains, ravines and lakes have none.

## Build around lakes

![A lake with reeds and water lilies in Autumn steppe, Cold valley and Violet desert](docs/lakes.jpg)

Lakes lie in gentle hollows of the plain, away from the mountains. **Nothing can be built on water.** Lay track around it, right up to the shore. There are no bridges yet. The small map shows lakes in blue and the terminal shows them as `~`. The water is clear near the shore, and waves roll to it. The wind option stops them. Reeds, irises and water lilies grow along some shores and disappear when you zoom out. All of this only changes the look.

Choose how much water a new world has with `world create --lakes none`, `few`, `medium` or `many`. That is about 0, 2, 5 or 10% of the plain. Without the option a new world has a medium amount. Pine Crossing has none.

Swamps are a kind of forest on low, wet land and often lie beside lakes. They have mud, reeds, dead trees and small brown puddles. They only change the look, so you can build there as anywhere else.

Sand is the opposite. Dune patches of 100 to 300 m lie on the driest land and cover about 8% of the plain. The same sand forms beaches along about a third of the shores, where the land around the lake is fairly dry. It only changes the look too.

![A dune patch between two lakes and a beach, in Autumn steppe, Cold valley and Violet desert](docs/sand.jpg)

## Divide track into blocks

A block is all connected track, including junctions, up to the nearest signals. A signal in the middle of a line makes two blocks. The game sets no minimum distance between signals. A signal cannot stand exactly on a junction or at an end of track.

![A passing loop with four signals. Each color is one block](docs/passing-loop.png)

A passing loop needs a signal at both ends of both tracks, as in the [example](examples/passing-loop.rail). Without them the junctions join both tracks into one block.

## Turn trains round

Trains only move forward. `route find` therefore never reverses. In the [turning loop example](examples/turning-loop.rail) a train heading right from x = 50 reaches x = 10 behind it after going round the loop.

## Run trains

![Two trains pass each other on a loop](docs/two-trains.png)

A train belongs to a depot, which stands at an open end of track. Give the train a locomotive and any number of wagons, then send it to another depot or give it a route between freight yards. The [example](examples/two-trains.rail) runs two trains past each other.

- The locomotive reaches 36 km/h in 20 seconds and stops within 50 m. In the complete game its top speed is 72 km/h. Each vehicle takes up 13 m.
- A train asks for the block behind a signal at the last moment it can still brake. If the block is occupied, it stops at the signal.
- At a junction it takes the shortest way whose next block is free and occupies that block at once. If there is none, it waits before the junction.
- With a route, a train stops in each freight yard and then goes on to the next. It turns round in any depot on the way.
- A block is free once the last wagon has left it. When several trains want one block, the lowest number gets it.
- If the way to the destination is gone, the train stops and reports `lost`. Use `train start` once there is a way again.
- If a block is shorter than the braking distance, a train can pass a red signal. Trains that touch have crashed. They stay on the track until you remove them.
- Trains can block each other. Remove one to clear the way.

## Build without playing

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
```

On Linux, `tools/setup-linux.sh` installs what is needed. The project has no automated tests, by decision of the owner.

See [the roadmap](docs/ROADMAP.md), [the visual style](docs/VISUAL_STYLE.md) and [architecture](AGENTS.md).
