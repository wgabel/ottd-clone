# Freight railway prototype

A railway game whose simulation runs without graphics. Start with a village, one storage, an old steam engine and a little coal in a ruined land. Bring coal to keep trains running and food to let the village grow, and build a railway that keeps up with a city of thousands.

![The window of the village with its needs, below the bar with energy, goods and people](docs/game.jpg)

> **This is the fourth sprint, with a new economy.** It is a complete but barebones game. All its numbers are first guesses, and saves of older versions do not open.

See [the game design](docs/GAME_DESIGN.md#4-railway-traffic) for the approved rules.

## Play on the desktop

On Windows, install .NET 11 and Godot 4.8 .NET, then run `Play.cmd`. It asks for the Godot executable once and starts a [new game](#rebuild-the-land) on a random map. **New game** in the menu at the top right starts another one, and `Play.cmd --seed 12345` opens a certain map. While a map is prepared, a loading screen lists each step and how long it took.

Choose what the land is like with one option, for example `Play.cmd --hills many`. `--hills`, `--ravines`, `--lakes` and `--craters` take `none`, `few`, `medium` or `many`, and `--mountains` takes `flat`, `low`, `medium` or `tall`. `--land-height` takes a number in percent, 200 by default, that stretches all land except craters up and down, and `--slope-weight` how much of a slope trains feel, 33 by default. `Play.cmd --pine` opens a line in a forest, without a goal or cargo.

## Rebuild the land

Let the village grow. There is no other goal yet. It becomes a town at 1,000 people and an industrial town at 5,000, and stops at 20,000. On the way it passes twelve checkpoints, and each gives you a [card](#cards).

You start with a village in the middle of the land. About 300 m of old track pass it, with a storage at the village and a depot at each end. The storage holds 100 t of coal, and your old steam engine with three coal wagons stands in one of the depots.

1. The small map shows the city (T), coal mines (C), farms (F), sawmills (L), quarries (Q), brick kilns (B), iron mines (I) and steel mills (W). Thin lines divide the land into cells. Click it to look at a place.
2. Take the **track** tool in the bar at the bottom and lay track from the old line across the ground of the closest coal mine. Each kind of place has ground of its own color. The energy that the track uses in a day stands beside the pointer.
3. Click **Buildings** and take the **freight yard** tool. Yellow lines show how far the ground of each place reaches, and the white circle how far the city reaches. Point beside the track on the ground of the mine, on the side where the goods should lie, and click. The preview shows the tracks where trains will stop. Track and freight yards may stand on the outer buildings of a place, which make room for free, but not on its middle.
4. Take the **depot** tool from the same list and place a depot at the far end of the line. Trains turn round there.
5. Right click to put the tool down. Click your train and press **New route**. Then click the freight yards on the map in the order of the trip. **Cargo** shows what the train unloads and loads at a stop and lets you change that.
6. Press **Save for train 1**. The train follows the route at once. Click the play button to let time run. A new game starts paused, and a yellow sign says so.
7. Do the same with a farm. Click a depot to add a second train, buy its locomotive and give it food wagons.

### Energy

**Coal in your storages is your energy**, and it pays for everything. 1 t of coal is one energy. Lumber counts half, and it is used only when there is no coal.

| | Energy |
| --- | --- |
| A storage | 200 |
| A locomotive | [40 to 250](#locomotives-and-wagons) |
| A running train | 1.2 to 3 a day, also while it waits at a signal. None when it is stopped or parked |
| 1 km of track | 0.2 a day, and more [in hills](#build-in-hills-and-mountains). Laying it is free |

- The bolt in the bar at the top shows your energy and how much of it you use in a day. Point at it to see how much trains brought yesterday.
- Locomotives and storages give their full price back when you remove them.
- Without energy all trains crawl at a quarter of their speed until coal arrives.

### Storages

A [freight yard](#freight-yards) on the ground of a place loads and unloads there and is free. **Anywhere else it is a storage**, also on the ground of the city. A storage holds up to 1,000 t of every good. All of them together hold your energy, wherever they are.

### The city

The city takes what it needs from storages within 800 m of its middle. That grows to 1,000 m at 1,000 people and to 1,400 m at 5,000. Click it, or the round plate at the top of the screen, to see what it gets.

| People | It needs | Tonnes a day, all goods together |
| --- | --- | --- |
| From 200 | Food | 15 to 26 |
| From 450 | 80% food, 20% lumber | 26 to 50 |
| From 1,000 | 60% food, 20% lumber, 20% bricks | 50 to 200 |
| From 5,000 | 45% food, 15% lumber, 15% bricks, 25% steel | 200 to 500 |

- It grows by up to 5% a day if it gets more than 70% of everything together. With less it shrinks by up to 3% a day. What counts is about the last 5 days.
- It has twelve checkpoints, at 300, 450, 700, 1,000, 1,500, 2,200, 3,300, 5,000, 7,000, 10,000, 14,000 and 20,000 people. To pass one it must get at least 80% of every single good. Then it never falls below it again.

### Cards

Every checkpoint gives you one card. A window shows three, and time stands still until you choose. **Decide later** keeps the choice at the right edge of the screen.

Your cards lie at the right edge. Point at one to read it and drag it onto the map. Everything that it fits gets a gold ring. A used card is gone and its effect stays. Cards never expire, and the same card can be used several times.

| Card | Drop it on | Effect |
| --- | --- | --- |
| Deeper shaft | A mine, farm, sawmill or quarry | It can grow by 100 t a day more |
| Second good | A mine, farm, sawmill or quarry | Coal mines also make iron ore, iron mines and quarries coal, farms lumber and sawmills food |
| Bigger storage | A storage | It holds 1,000 t more of every good |
| Longer reach | A storage | The city takes goods from it 400 m farther away |
| Better boilers | Any train | All locomotives get 10% more power |
| Bigger wagons | Any train | All wagons hold 2 t more |

If you remove a storage, the cards that you used on it are lost.

### Places

| Place | Makes | From |
| --- | --- | --- |
| Coal mine | Coal | |
| Farm | Food | |
| Sawmill | Lumber | |
| Quarry | Clay | |
| Iron mine | Iron ore | |
| Brick kiln | 1 t of bricks | 2 t of clay |
| Steel mill | 1 t of steel | 1 t of coal and 1 t of iron ore |

- Goods are free to take. A place makes 40 t a day at first, and a day lasts one minute.
- **It grows while your trains take its goods away.** When it is full it stops, and slowly shrinks. Mines, farms, sawmills and quarries make at most 100 t a day, or more with [cards](#cards). Kilns and steel mills go on growing as long as they get enough.
- The label of a place shows what lies there and what it is waiting for. Click it for more, also for the reason why it stands there.

### Locomotives and wagons

| Locomotive | Price | From | Energy a day | Pulls well | Full | Empty | Full, 3% uphill |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Old steam engine | 40 | the start | 1.2 | 3 wagons | 31 km/h | 39 km/h | 20 km/h |
| Steam engine | 120 | 1,000 people | 1.8 | 5 wagons | 37 km/h | 49 km/h | 23 km/h |
| Heavy steam engine | 250 | 5,000 people | 3 | 8 wagons | 43 km/h | 55 km/h | 27 km/h |

- **Every good has a wagon of its own.** Wagons are free, hold 20 t and weigh 8 t when empty.
- There is no limit on wagons, but weight slows a train, above all uphill. One that is far too heavy barely moves.
- To change a train, send it to a depot and open it.

The window of a train shows it from the side, with the locomotive at the left. Under each wagon stand its goods, a bar and the tonnes. Click a vehicle to read more about it. A long train scrolls sideways.

### Routes

A train visits its stops one after another and then starts again at the first. It never reverses, so it needs a depot or a turning loop at each end of its line.

- A route is a list of stops that trains share. **Trains** in the bar at the bottom lists all routes with their trains below them.
- **New route** there or in the window of a train opens the stops. Click a freight yard on the map or choose it from the list to add it. Drag a stop to move it.
- Drag a train to another route in the list, or choose a route in the window of the train. If no way leads there, a message says so and nothing changes.
- **Unspecified** at the end of the list holds the trains without a route. A train that you drag there brakes to a stop, unless it is on its way to a depot. If you remove a route, all its trains go there.
- Click a route to open its window. It shows the length of a whole round, how far it climbs, how fast each full train gets up the steepest part, the slopes and the stops. **Rename** gives it a name of its own. **Edit stops** changes them for all its trains.
- In the graph the round runs from left to right and the line is the height of the track. Red goes uphill and green downhill, the stronger the steeper. Point at it to see a ring at that place on the map, and click to go there. It shows the shortest way. A train takes another one while that is blocked.
- Without other orders a train loads what a place makes, unloads what a place needs and unloads everything at a storage. What does not fit stays on the train.
- **When loaded**: the train takes what is there and goes on after a few seconds.
- **Full load**: it waits until every wagon for the goods it loads there is full. It can wait forever, and other trains cannot pass it. A new order sends it on.
- **Set time**: it goes on loading for 10 to 300 seconds and leaves with what it has.
- **The last order wins.** **Go to depot** puts the route on hold and the train parks when it arrives. **Resume route** or another route forgets the depot. The train keeps heading for the same yard if the new route has it, and otherwise starts from the first.

## Use the bars

![The bar at the bottom with the list of trains in an older version, which also had contracts](docs/toolbar.png)

The whole game can be played with the mouse. Point at a button to see what it does and which key does the same. Some buttons slide out a list of smaller ones. Click the button again, the land or `Esc` to close it.

| Buttons | What they do |
| --- | --- |
| Track | Takes the track tool. The list has [four ways to lay track](#lay-track), the switches for double track, [the grid and snapping](#grid-and-snapping), the tool that removes track and undo. |
| Signals | Takes the tool for signals. |
| Land | [Raise, lower and smooth land](#shape-the-land) with a brush. |
| Buildings | Freight yards and depots. |
| Trains | All your [routes](#routes) with their trains and what they do. Click one to open it, or drag a train to another route. |
| View | Rotate left and right, whole map and home. Hold a button to keep rotating. |

Click a tool again or right click the land to put it down. While you hold a tool, chevrons on the track show [where trains may go](#divide-track-into-blocks), in a color for each block.

| In the bar at the top | What it does |
| --- | --- |
| Goods | What all your storages hold together: goods from the land on the left, bricks and steel on the right. Click one to see where it lies. |
| Energy | The bolt on the right: your energy and what you use of it in a day. |
| City | The round plate in the middle says what the city is, for example a village, with its level as a number and in small circles. There are three levels so far. The half ring fills while the city grows to its next checkpoint, which gives you a [card](#cards). Point at it to see its people and click it to open the city. |
| Day and time | A day lasts one minute at normal speed. |
| Play or pause, speed | Control time. |
| Plan view | Shows the railway as a [simple drawing from straight above](#plan-view). |
| Menu | New game, open, save, report a problem, options and the linework tool. |

| In the lists | What it does |
| --- | --- |
| Undo | Removes the latest track, or the last piece of it that is left, with the signals on it. Remove a depot on it first. |
| New, open, save | A new game asks for a second click. The terminal uses the same files. |
| Report a problem | Writes a file with your game, why each train stands, your last 200 actions and errors of the program, and opens its folder. Nothing is sent. Folder names are left out. Send the file to whoever looks into the problem. |
| Linework tool | Opens the [drawing tool](#draw-linework) for lines and frames in your browser. The game goes on. |
| Options | How the picture looks. Turn off ambient occlusion first if the game runs slowly. **Look** switches between textures, which are the default, and the comic book with ink, brush marks, paper grain and drawn highlights. **Perspective** makes far things look smaller. It is on when the game starts and still a trial. |

| Mouse | Action |
| --- | --- |
| Left click with the track tool | Choose where track starts, then where it ends. The next piece continues from there. Green can be built and red shows why not. |
| Left click with signals | Place a two-way signal. Click it again to make it one-way, to turn it round and to remove it. With **Path** in the list above the tool, place a [path signal](#path-signals). Click it again to turn it, to make it one-way, to turn that round and to remove it. |
| Left click with the remove tool | Remove the part of track up to the nearest junction or end on each side. |
| Drag along track with the remove tool | Remove only that stretch. Right click while you hold the button to let go of it. |
| Left click with freight yards or depots | Place one, or remove the one that is there. |
| Right click | Cancel the piece, then put the tool down. It counts when you let go of the button. |
| Left click without a tool | Open a place, a freight yard, a depot or a train. |
| Right drag | Move the view, with or without a tool. Dragging with the left button does the same without a tool. |
| Middle drag | Sideways rotates the view. Up lowers the camera and down raises it, by at most 10° from the angle that belongs to the zoom. Home and whole map undo that. |
| Wheel | Zoom towards the pointer. The camera sinks as it gets closer, from 48° above the land in wide views to 30° in the closest. The scale at the lower left shows how long 10 m, 200 m or 1 km is at this zoom. It is exact from left to right. The view is tilted, so distances up and down the screen look a quarter shorter in wide views and half as long in the closest. |
| `Shift` + wheel | While laying track, raise or lower the end you are placing by 1 m, see [bridges](#bridges) |
| Click on the small map | Look at that part of the land. |

The keys are shortcuts and never needed.

| Key | Same as |
| --- | --- |
| `B`, `S`, `T`, `D`, `X`, `Z` | Track, signals, freight yards, depots, remove track, undo |
| `Esc` | Right click |
| `C` | The city |
| `Q`, `E`, `M`, `Home` | Rotate left, rotate right, whole map, home |
| `P` | Perspective |
| `V` | Plan view |
| `Space`, `1` to `4` | Play or pause, the speeds |
| `Ctrl+O`, `Ctrl+S` | Open, save |
| `F3`, `F4` | The grid, snapping |
| `F8` | Follow land |
| `F1` | The look: textures or comic book |
| `R`, `L`, `F2`, `F5` to `F7`, `F9`, `F12` | The other options from top to bottom, except when contour lines show. `L` steps through versions of their look |

The meter in the lower left corner shows frames per second, the time for one frame and the time the graphics card needs for it.

Each lamp on a signal hangs on the side of the block it describes. Green means free. The number above a train turns orange while it waits and red after a crash or when it has no way.

### Plan view

The camera moves straight above the land and the picture becomes a drawing. The game goes on as before, and nothing about the view is saved. Click the button again or press `V` to go back.

- Trains are bars of their true length in the color of the goods that most of their wagons are for. A dark dot marks the front. A locomotive without wagons is gray.
- A blue line is the track that a train has claimed ahead. `train list` in the terminal shows the same as `claimed_ahead`.
- Signals are triangles, and path signals are diamonds. They stand on the right for the trains that they let pass and point their way.
- Gray circles are places. Pale shapes are freight yards and depots, whose numbers begin with D.
- Nothing can be built on blue water and gray rock.

The view is only for looking. Nothing can be built or removed there, and the tools are switched off until you go back. You can still open places, freight yards, depots and trains and give trains their orders. The view has the same direction as the small map and does not turn. Region lines and perspective wait until you go back.

## Play from the terminal

From the repository root with .NET 11, run an example or open an interactive session.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run --project src/Transport.CLI -- --script examples/curves.rail
dotnet run --project src/Transport.CLI -- --script examples/double-track.rail
dotnet run --project src/Transport.CLI -- --script examples/track-lab.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

Type `help` for the full reference, `help signal` for a group or `help track build` for one command.

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Start again at tick zero or inspect the world. `--pine-crossing` starts with a railway through a forest. `--mountains` is `flat`, `low`, `medium` or `tall`, and `--hills`, `--ravines`, `--lakes` and `--craters` are `none`, `few`, `medium` or `many`. `--game` starts the [complete game](#rebuild-the-land), and `help world create` lists its options. |
| `world save FILE`, `world load FILE` | Write or restore the current state as versioned JSON. |
| `report write FILE`, `report show FILE` | Write a report about a problem or read one. `world load` opens the game inside a report. |
| `track build X Y X2 Y2 [--grid] [--follow]` | Lay track in whole metres, or between points of [the grid](#grid-and-snapping). With `--follow` it [goes up and down with the land](#follow-land). From a junction it can [mirror the tracks](#lay-track) that join there. |
| `track straight X Y X2 Y2` | Lay straight track in steps of 10 m. |
| `track curve X Y X2 Y2 X3 Y3` | Lay a bend of 90 degrees along two guiding lines, from the start to the corner and from there to the end. |
| `track beside X Y X2 Y2` | Lay track beside existing track, between two places next to it. |
| `track double straight\|curve ...` | Lay two tracks at once. The points are those of `track straight` and `track curve`. |
| `track loop X Y X2 Y2 [WIDTH]` | Lay an even turning loop between the open ends of two parallel tracks. Without a width it is as small as possible. |
| `track circle X Y X2 Y2` | Lay a circle through one place with its opposite side near the other. |
| `track mirrors X Y` | List the mirror images of connections within 50 m, with the reason if one that completes an X is not allowed. |
| `track crossings` | List the places where tracks cross. |
| `track preview [straight\|curve\|beside\|loop\|circle] X Y X2 Y2 [X3 Y3\|WIDTH]` | Check track without placing it. Shows its tightest and widest radius, how much it climbs, how fast a full train is there, how deep it lies in a cutting or how high on a bank, and the energy it uses in a day. For free track it also lists the mirror images that could start there. |
| `land show X Y` | Show the height of the land and its natural height, whether it was made level when the world was created, whether it is rock or water, how easy the natural land is to build on, and on whose ground it is. |
| `land higher\|lower\|smooth X Y [SIZE]` | [Shape the land](#shape-the-land) with one step of a round brush that is 30, 60 or 120 m wide. Without a size it is 60. |
| `land check higher\|lower\|smooth X Y [SIZE]` | Show how much earth that would move, the energy it uses in a day and why it cannot be done. |
| `track list`, `track undo` | List track or remove the latest piece. |
| `track remove X Y [X2 Y2]` | Remove the part of track at a place, or only the stretch between two places. |
| `track check X Y [X2 Y2]` | Show what would be removed, with the number of signals, and why it cannot be. |
| `signal add X Y [--towards X2 Y2]` | Place a two-way signal, or a one-way signal for trains heading to the side of X2 Y2. |
| `signal add X Y --path --towards X2 Y2 [--one-way]` | Place a [path signal](#path-signals) for trains heading to the side of X2 Y2. |
| `signal turn X Y` | Change the nearest signal from two-way to one-way, then to the other direction, then back. A path signal turns round, becomes one-way, turns round again and starts over. |
| `signal remove X Y`, `signal list` | Remove the nearest signal or list all of them with their lights. |
| `block list` | List the blocks, the trains that occupy them and the ways that are open on each part. |
| `depot add X Y`, `depot remove N`, `depot list` | Place a depot at an open end of track, remove an empty one or list all. |
| `depot ends` | List the open ends of track without a depot. |
| `yard add X Y`, `yard remove N` | Place a [freight yard](#freight-yards) beside track, with the goods on the side of the point, or remove one. |
| `yard check X Y` | Show what `yard add` would build and on which tracks trains could stop, without building it. |
| `yard list` | List all freight yards with the goods there and their tracks, and why trains cannot stop on some. |
| `road list` | List the [old roads](docs/GAME_DESIGN.md#old-roads) with their ends, length and condition. |
| `debug goods` | Only for testing: put 100 t of every resource into your first storage. The **Test** button in the bar at the top does the same. |
| `cell list` | Show all cells of the world with their corners. |
| `city fields` | List the land that the city takes as it grows, its districts and its parks. |
| `city roads` | List the main roads of the city. |
| `place list` | Show what every place makes and takes, what lies there and why it stands there. |
| `city show` | Show the people of the city, what it needs and gets, and what the next checkpoint waits for. |
| `card list` | Show the three cards to choose from, and the cards that you can use. |
| `card choose CARD` | Choose one of the three, for example `card choose betterboilers`. |
| `card use CARD [N]`, `card check CARD [N]` | Use a [card](#cards) on place or storage N, or only show whether that works. Cards for trains need no number. |
| `engine list` | Show the locomotives with their power, speed, price and the people they need. |
| `train create DEPOT` | Create an empty train in a depot. |
| `train engine N oldsteam\|steam\|heavysteam\|none` | Buy, replace or sell the locomotive of a train parked in a depot. |
| `train attach N GOODS [COUNT]`, `train detach N GOODS [COUNT]` | Add or take off wagons for a resource, for example `train attach 1 coal 3`. |
| `route create STOP STOP ...` | Create a route that trains visit again and again. `2-food+coal` unloads food and loads coal at yard 2, and `2` alone means the usual orders. `@full` at the end waits for a full load and `@30` for 30 seconds. |
| `route stops N STOP STOP ...`, `route name N [NAME]` | Change the stops for all trains on the route, or its name. |
| `route remove N` | Remove a route. Its trains become unspecified and stop. |
| `route list`, `route show N` | List routes with their trains, or show the slopes, stops and numbers of a whole round. |
| `train route N ROUTE\|none` | Put a train on a route or take it off. It starts at once. Refused if no way leads there. |
| `train send N DEPOT` | Send a train to a depot. Its route is on hold. |
| `train stop N`, `train start N` | Brake to a stop, or start and continue. A train that was sent to a depot goes back to its route. |
| `train remove N` | Take a train off the map. |
| `train list` | Show each train, its speed and blocks, and what it waits for. |
| `train show N` | Show each vehicle of a train: the locomotive and the goods in each wagon. |
| `route find X Y X2 Y2 [--towards X3 Y3]` | Show the shortest way for a train that only moves forward. |
| `simulation run TICKS` | Advance the clock. 20 ticks are one second. |
| `map render [X Y WIDTH]` | Draw the map. Old roads are drawn with `-`, also where they have faded. |
| `map buildable [X Y WIDTH]` | Draw [how easy the land is to build on](#see-where-you-can-build), from 0 for rock and water to 9 for level land. |

Use `--session FILE` before a command, shell or script to open a save and write changes on success. A failed script reports its line number, returns code 2 and leaves the session unchanged. Saves use format 39. Older formats are rejected while the game is in early development.

## Freight yards

Trains load and unload in freight yards. A yard is 80 m long and 45 m wide, and serves the place on whose ground its middle stands. Without a place it is a [storage](#storages). That ground reaches about 200 m on level land, less far uphill, and never across water or rock. It needs nearly level ground.

- Place it beside a track. The goods lie on the side where you point, and the other side has room for three tracks.
- Trains stop on every track that enters at one short end of the yard and leaves at the other. There may be no junctions inside. Lay these tracks like any other, before or after the yard.
- A pale loading floor and a striped board at each end show where trains stop. If they are missing, click the yard to read why.
- A route names the yard and not a track. The train takes the shortest free way to any track in it.
- Lines that never touch can use the same yard.
- A yard that serves a place costs nothing and a storage 200 energy. It can be removed when no route uses it, and a storage only when it is empty. The last storage stays.

## Lay track

Either end of new track can lie in open ground, at the end of other track or anywhere along it. Points within 4 m of track snap to it, and to its end first. Joining track in the middle makes a junction. The game bends the new track so that it meets existing track smoothly.

![A circle, a symmetrical junction and a bend with its guiding lines](docs/curves.jpg)

The row of pictures above the **Track** button chooses how the track tool works. Point at a picture to see its name and key:

| Way | Clicks | Result |
| --- | --- | --- |
| Straight | Start, end | A straight line |
| Curved | Start, corner, end | A bend of 90 degrees. The track leaves along the first dotted line and arrives along the second. |
| Free | Start, end | The shortest smooth shape between two places, without steps |
| Beside | Next to a track, then farther along it | Track that follows other track through every bend, 10 m away |
| Loop | The open ends of two parallel tracks, then how large | An even turning loop |
| Circle | A place on the circle, then its opposite side | A full circle |

**Double** is a switch for straight and curved track. It lays a second track 10 m to the left of the one you draw. Start at the end of a pair and both go on.

- Without [snapping](#grid-and-snapping), straight and curved track comes in steps of 10 m. In open ground it starts on a multiple of 10 m and leaves in steps of 15 degrees. On other track it follows that track and starts at an end, at a junction or every 10 m.
- Two lines of the same length give a perfect quarter circle. Four of them close a circle. Otherwise the bend is a quarter of an ellipse, sharpest beside the shorter line. Lines of 50 m and 80 m reach a radius of 31 m, which is almost the limit.
- The next piece goes on where the last one ended. Right click goes back one step.
- For a symmetrical junction of two bends, lay a bend from the line to the side and a short straight on from its end. Then lay the same bend from the other side to the same place.

Mirrored track, for example to connect three tracks beside each other:

- Lay the first connection with **Free**. Within 50 m of it, dotted lines show the tracks that join there, mirrored to the other side of the line, to its other direction and both. Rings mark where they start and end.
- Click within 4 m of one ring and then of the other. The new track gets exactly that shape. Anywhere else free track works as always.
- Between two parallel tracks a dotted line also runs exactly opposite the connection. It completes an **X**. If it is not allowed, the text at its ring says why. An X between tracks 10 m apart can be up to about 70 m long, because longer ones cross at too small an angle.
- A dotted line appears only where it ends on other track in the same direction and the new track is allowed.
- After each piece, right click and start at the junction again. With three tracks, four connections in one junction lead from every track to every other. See the [example](examples/three-tracks.rail).
- Such a junction is one block up to the nearest signals, so one train at a time can use it.

Loops and circles:

- **Loop** needs the open ends of two tracks that run beside each other in the same direction. After both clicks move away to make the loop larger, in steps of 10 m, and click again. Between tracks 10 m apart the smallest is 60 m wide and about 80 m long. If one track ends sooner, it goes on straight first.
- **Circle** comes in steps of 10 m, from 60 m to 1 km across. If it starts on a track, it touches that track and lies on the side where you point.
- For a roundabout connect each line to the circle with **Free**: one branch in, then its mirror image out. [One-way signals](#divide-track-into-blocks) set the direction.
- A circle consists of two halves, so undo takes two steps. See the [example](examples/crossing-loop-circle.rail).

Track beside other track:

- Beside works up to 20 m from a track, on the side where you click first. The new track is as high as its neighbour. It starts and ends at an end of the neighbour or every 10 m along it.
- To continue track that already runs beside other track, click its open end.
- The inner track of a bend needs a radius of 30 m too, so the outer one needs at least 40 m.
- Everything is placed or nothing.
- The result is ordinary track. Undo takes one track at a time, so a pair needs two.
- Trains use any free track. Place [one-way signals](#divide-track-into-blocks) so that they keep right.

These rules hold for all track:

- Curves need a radius of at least 30 m and track needs a length of at least 8 m.
- Track can [cross](docs/GAME_DESIGN.md#crossings) other track at 30 degrees or more and at the same height, but not in a freight yard, on a junction or at a signal. Trains cannot turn there. Both tracks are one block.
- Track keeps 6.25 m from other track that it does not cross. Joined tracks may run close together from their junction until they have separated. Then they keep apart. Track that never separates is refused.
- Junctions and ends divide track into parts, and a part can be removed on its own. Track in a freight yard can be removed like any other. The yard, its goods and the routes of trains stay.
- You can also remove only a stretch. It and what remains beside it, up to the next junction or end, must each be at least 8 m long.
- Signals on the removed track go with it, also those exactly at its ends. A depot protects the part or stretch it stands on. Remove it first.
- When a joined track is removed, its junction disappears and the parts beside it are one again.
- `track undo` removes the latest piece with its signals.
- You can build while trains run. Only track that a train has claimed cannot be changed, with the junctions and signals along it. That is the track under the train and ahead of it, in whole pieces between junctions, signals and ends of yards. The rest of its block is free to change. The game names the train that is in the way.
- New track may join the place where the claimed track of a train ends, so you can build on for a train at a dead end. Start it again with `train start`.
- A change cannot put two trains in the same block, for example when you remove the signal between them.
- A new signal can appear too close for a train to stop. The train then passes it at red.

The limits are options of `world create`.

### Grid and snapping

Two switches in the list above the **Track** button. Both are on at the start, and each works without the other.

**Grid** (`F3`) shows pale lines every 10 m and stronger ones every 100 m while you hold the track tool. Lines fade out in wide views.

**Snap** (`F4`) keeps new track on the points of the grid, so that pieces laid far apart fit together:

| Way | With snapping |
| --- | --- |
| Straight | Runs along the grid or diagonally and ends on a point of the grid |
| Curved | Starts, turns and ends on points of the grid |
| Free | Both ends jump to the nearest point |
| Circle | Starts on a point of the grid |
| Beside, Loop | No change, because they follow other track |

- Within 4 m of other track, new track joins it. The joint lies on that track and on the grid too: at a point of the grid if the track runs through one there, and otherwise where the track crosses the nearest line of the grid. Ends of track and junctions come first.
- Straight and curved track also reaches an end of track or a junction straight ahead of it.
- Straight and curved track that starts on track off the grid follows that track in steps of 10 m from there.
- Of two diagonal tracks laid with **Double**, only the one you draw lies on the grid.
- The rules for new track stay the same.

In the terminal, add `--grid` to the end of `track build`, `straight`, `curve`, `double`, `circle` or their `track preview`.

### Follow land

**Follow land** (`F8`) is another switch above the **Track** button and on at the start. Straight, curved, free and double track then goes up and down with the hills:

- Its slope changes gradually over about 40 m, so it has no corners. A new piece goes on with the slope of the track that it joins. It cuts into the land or lies on a bank only where the land is steeper than 20% or bends more sharply than that. Short pieces and long climbs close to 20% have less room for rounding.
- An end that joins other track keeps the height of that track. If you raise an end with `Shift` and the wheel, the track leaves the land only as far as it needs to get there.
- It saves the energy of [cuttings and banks](#build-in-hills-and-mountains), but trains go up and down more.
- Turn it off for one even slope from end to end: on a bridge over a ravine, because track that follows the land goes down into it, or for a gentle main line.
- Beside, Loop and Circle do not change. Track that already lies keeps its height.

In the terminal, add `--follow` to `track build`, `straight`, `curve`, `double` or their `track preview`. Without it track climbs evenly. [An example](examples/follow-land.rail) shows both.

## Build in hills and mountains

![Mountains in the comic look, with colors of older versions](docs/mountains.jpg)

The shape of the land is the puzzle of every line. **A short steep line is cheap but slow. A level one costs energy every day or a detour.**

Wide, gentle hills lie on the plain, and groups of small, steeper ones up to about 50 m high stand on them. The level land between the groups makes natural routes. Many small hills are too steep to climb straight, so go around them, cut into a saddle or bridge a gap. Choose how many a new world has with `world create --hills none`, `few`, `medium` or `many`. With medium about a third of the plain is nearly level, more with few and less with many. Without the option a new world has a medium amount. Lakes lie on the level land.

Mountains stand in long ranges with crooked crests, side ridges and single extinct volcanoes. Gaps and passes lead through them, and green foothills lie around them. About 40% of the land has neither. Choose the height with `world create --mountains flat`, `low`, `medium` or `tall`. The highest summits reach about 680, 1,220 or 1,940 m. Without the option a new world has medium mountains. Tall ones make track much harder. The plain rises gently from the lakes towards the mountains, by up to 100 m. A world without mountains and Pine Crossing have level plains.

![A ravine with rocks along its walls and trees on its floor](docs/ravine.jpg)

**Ravines** lead from the foot of the mountains out into the plain, up to 3.6 km long and about 90 m deep. Rocks stand side by side along their walls and trees fill the floor. The rocks are only a look, and they disappear near track and land that you shape. `Play.cmd --cliffs` opens the view at a ravine. **Track goes around their ends**, like around a lake. They never cut into a mountain, and lakes, craters and places keep clear of them. Choose how many a new world has with `world create --ravines none`, `few`, `medium` or `many`. Without the option a new world has a medium amount. Flat worlds have none.

You can see where you can build. **Grass can be built on and bare rock cannot.** Land turns to rock where it is too steep, and sooner the higher it is. Most slopes are green, so a line can climb them where they are gentle enough. Steep crests and high summits are bare.

![Contour lines on hills beside a railway](docs/contours.jpg)

**Contour lines** are gray and show the height of the land you can build on. A thin line stands for every 2 m and a bold one for every 10 m. The closer they are, the steeper the land. Where thin lines are less than about 10 m apart, the land is steeper than the 20% that track may climb, so cross it at an angle or let the track cut into it. Dashed lines lie below the plain, in craters and ravines. The plain, rock, cuttings and banks have none. Wide views show only the bold lines. They show while you hold a tool. The options keep them on or off. `L` steps through five versions of gray and width, and shows the lines if they are hidden. `land show X Y` tells the exact height of one place in the terminal.

**Region lines** are pale and divide the land into its regions, which the terminal calls cells. Each place has a region of its own, and others are empty. The sides are straight and the lines follow the hills. Switch the lines with `F12` or in the options. `cell list` tells the corners in the terminal.

![A train on a line over a hill, with cuttings and banks](docs/hills.jpg)

- Track climbs at most 20%, which is 20 m on 100 m. On a long slope like that full trains go 11 to 14 km/h. It [follows the land](#follow-land), or climbs evenly from one end of a piece to the other.
- An end in open ground lies on the land. An end that joins other track takes the height of that track.
- Between its ends, track may lie at most 12 m below or above the land. The cutting or bank appears by itself, and the land comes back when you remove the track. Higher track stands on a [bridge](#bridges).
- **Digging costs energy.** Every metre of depth or height adds 50% to the energy that the track uses every day, and the first metre is free. 100 m of track 3 m deep use as much as 200 m on level land.
- **Climbing slows trains**, and heavy trains with a weak locomotive most of all. It never drops below 1 m/s. Downhill a train is up to one and a half times as fast as on level land and needs longer to brake. The slope is measured from the front to the rear of the train, so a long train hardly notices a short bump. Trains feel only 15% of it.
- While you lay track, its color shows how steep it is, from yellow to deep orange at the limit. Green is level, and red cannot be built. A label beside the pointer tells the slope and how far the track climbs or falls.
- The text at the lower left shows the climb too, how fast a full train is there and how much track the earthworks count as. The panel of a train shows its speed and slope.
- A depot stands level and costs nothing.
- Track can cross other track at the same height, or pass at least 5 m above or below it. There are no tunnels yet.

`world create --land-height 100` makes all land except craters half as high as usual, and `--slope-weight 100` lets trains feel all of a slope. Both are percentages, 200 and 15 without the options.

Change the limits with `--max-slope`, `--max-digging`, `--headroom`, `--rock-height` and `--rock-slope`. The last two are the height above which mountains of medium height are bare and the steepest green slope at their foot.

### Bridges

Hold `Shift` and turn the wheel while you lay track. Each step raises the end you are placing by 1 m, and the height stands beside the pointer. Turn it the other way to go below the land, into a cutting. The wheel alone still zooms.

- Up to 12 m above the land track lies on a bank, and higher up it stands on a bridge with pillars. Track over other track is always a bridge.
- Track passes over other track if it is at least 5 m higher. The two share no junction and no block, so no train waits for the other line.
- Bridges climb at most 20% too. A climb of 5 m needs at least 25 m of track.
- Turn off [Follow land](#follow-land) first. A bridge crosses a ravine if its ends stand high enough to clear the rock at the rim, mostly 1 to 3 m.
- The two tracks cross at 30 degrees or more, but not in a freight yard. You can build a bridge over a line in use.
- Height costs the same energy as a bank. Bridges over lakes are not possible.

In the terminal, `--height M` raises the end and `--start-height M` the start, in metres above the land:

```sh
track straight 0 0 150 0 --height 8
track straight 150 0 300 0
track bridges
```

`track bridges` lists all bridges. The [track lab](docs/TRACK_LAB.md) shows them in 32 crossings, junctions and stations.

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

- No land gets more than 12 m higher or lower than nature made it. Track on shaped land keeps to the same limit.
- Rock, lakes and land at track and freight yards stay as they are. The rest below the brush still moves.
- **The whole ground of a place is protected**. Lines show its border while you hold a brush. A freight yard that serves a place has to stand on that ground, so find a level spot for it there.
- Shaping is free, but 20,000 m³ of moved earth use as much energy every day as 1 km of track.
- To undo a hill, lower it again. Land at its natural height uses nothing.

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

![Craters in the comic look, with colors of older versions](docs/craters.jpg)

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

### Try procedural detail

The detail lab is a development tool. **No game has this land yet.** It shows simple land that gets more vertices and finer noise as you zoom in, from 512 m between vertices down to 3 cm. Start it with `Play.cmd --detail-lab`, or on any system with `godot --path src/Transport.Client.Godot res://DetailLab.tscn`. Add `-- --seed 777` to the second command for other land.

- **Triangle size** is how wide a triangle may look on the screen in far views before it is divided. **Larger up close** lets it grow to 3 times that between views of 3,000 and 30 m, where textures carry the detail. **Coarser distance** gives fewer triangles to land behind the place you look at. **Finest** stops the division earlier. Far views never get as fine as that, so there it changes nothing below about 16 m. At 8 m it has the vertices of the land in games.
- **Strength** sets how high the land is, from 10 to 300%.
- **Fine noise** changes only the layers that are finer than 8 m.
- Every trick has a checkbox, so that you can see what it does. The first six are for close views, the next six for the shape of the land, then four for other land, three for snow and three for the light:

| Checkbox | What it adds | Best seen from |
| --- | --- | --- |
| Textures | The ground textures of the game. The next five need them | Anywhere |
| Fine textures | A small copy of every texture, 3.5 m wide, that fades in when the first one gets blurry | 10 to 40 m |
| Hide repeats | Every texture is taken from several shifted places, so that no pattern repeats | 100 to 600 m |
| Height blending | Where two textures meet, the higher spots win | 20 to 80 m |
| Side projection | Textures lie on cliffs from the side and do not stretch | 20 to 80 m |
| Real heights | The heights in the textures move the vertices. They replace noise finer than 0.5 m | 10 to 20 m |
| Bent land | Other noise moves the places where the noise is read, so that ridges wind | 1 to 8 km |
| Sharp ridges | Noise is folded and gets crests | 1 to 8 km |
| Worn slopes | Less detail where the land is steep already | 1 to 8 km |
| Gullies | Grooves run down the slopes into larger ones, from 500 to 16 m apart. They begin below the ridges and never cut one. **Gully depth** makes them deeper or flatter | 300 m to 5 km |
| Valley floors | The lowest places are filled and smooth | 1 to 5 km |
| Large mountains | A few great mountains with quiet land between them | 3 to 8 km |
| Ridges from the noise lab | Other land: the example **Ridges with detail at every zoom** of the [noise node lab](#try-noise-nodes), with cell noise from 1,605 to 1.5 m wide. The six shapes above change nothing in it | Anywhere |
| Folded ridges | **Folded ridges** of the noise node lab instead of those ridges: winding lines that branch 11 times, from 3,000 m down to about 3 m. Needs the first box. Starts switched off | 300 m to 8 km |
| Branching ridges | **Branching ridges** of the noise node lab with a **Main ridge drop** of 0.5, **Uneven branches** at 0.5 and **More drop per level** at 1.25, where every branch looks for the ridge that it grows from. A tile with fine shading takes a worker about 8 ms, because tiles close together share blocks of land. They take up to about 400 MB, and the graphics card does not help. Needs the first box and replaces folded ridges. Starts switched off | 300 m to 8 km |
| Colors by height | The gradient that is in the file of this land, from the lowest place of the map in the noise lab to the highest. The ground textures only make it lighter and darker. Without it, slopes decide the color | Anywhere |
| Snow | White on land that is high enough and not too steep. **Snow line** says where it begins and **Steepest snow** where it ends. **Soft edge** sets how slowly it thins out before that. The gradient keeps its last color before white, so that all white is snow | 300 m to 6 km |
| Snow in hollows | Gullies keep snow on land that is up to 20 degrees steeper, and crests lose it on land that is as much flatter. It looks a few pixels around every spot, so patches get finer as you come closer. Needs **Fine shading** | 300 m to 6 km |
| Dark rock | Above the snow line, land without snow is nearly black | 300 m to 6 km |
| Fine shading | Light follows folds up to 4 times finer than the triangles, and rock patterns fade from afar so that the folds show. Every tile takes about ten times as long, unless the graphics card does it | 100 m to 6 km |
| On the graphics card | The graphics card works out fine shading for the ridges from the noise lab and folded ridges. It needs Forward+. The processor does it for other land, for noises with nodes that the card does not know yet, and with OpenGL | Anywhere |
| Sharp folds | Light takes the exact slope at every spot instead of the mean over a short distance, so folds are crisper. Only on the graphics card | 100 m to 2 km |

New land opens at its highest mountain. The ridges from the noise lab lie as they do there with the first seed, and every further seed looks 20 km further. They are in `src/Transport.Client.Godot/noise/ridges.json` and the others in `folded.json` and `branching.json` beside it, files that the noise lab can open. The first **Gradient** node gives the colors. Far tiles leave out branches that they could not show.

- **Triangles** and **Color by level** show how the land is divided. **Slide** lets new vertices begin on the old surface. Switch it off to see them jump.
- **Freeze detail** keeps the present tiles, so that you can look at them from elsewhere.
- The last line says how far the picture lies above or below land with a corner every 8 m, which is what the rules of the game read.
- The wheel zooms, dragging moves the view and the middle or right button turns it.

![The detail lab from 3,000, 1,000, 300 and 10 m](docs/detail-lab.jpg)

`-- --pictures FOLDER` draws it from six heights into PNG files and stops. Add `--heights 40,10` for other heights and `--without lift,bent` to switch tricks off. Their names are in `DetailTricks.cs`. `--folded` and `--branching` start with those ridges. `--depth 1.5` sets the depth of gullies. `--same-size` and `--even-distance` switch off larger triangles up close and coarser ones far away.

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

### Try noise nodes

The noise node lab is a development tool for greyscale height maps. **The game never reads it.** Open `tools/noise-lab/index.html` in a browser, or https://wgabel.github.io/ottd-clone/, which has the version on `main` once GitHub Pages is switched on with **GitHub Actions** as its source. It keeps your work in that browser. **The button at the top left opens the menu** with all commands.

1. **Add node**, or double-click or right-click the empty canvas, and choose a noise: Perlin as in our land, simplex, value, cells, cell edges, cell corners, cell sides, branching ridges, folded ridges, a Julia fractal or today's land of the [detail lab](#try-procedural-detail). Its sliders are scale, octaves, persistence, lacunarity, seed and the **offset**, which says how many metres to the east and south the picture looks. **Drag its preview** to change the offset by hand.
   **Cell corners** are 0 on straight lines from every corner of a cell to its middle. **Cell sides** are the same with lines from the middle of every side, at a right angle to it. **Length** says how far they reach, and **Lowest** of them and **Cell edges** shows both. Both fit **Cells** and **Cell edges** with the same scale, seed and offset. **Fade** lets the lines fade towards the middle. With one octave, **Smooth step** from 0.1 to 0 turns them into white lines.
   **Branching ridges** are winding main lines that stay high, with branches that wind in the same way, get lower and branch again. **Branch levels** says how often they split, **Meander** how much they wind, **Drop** how fast branches lose height and **More drop per level** how much faster each smaller generation falls. **Side slope** is how steep the land falls beside a line, and **Roundness** makes main lines round. **Main ridge drop** lets main lines get lower on the way from their summit, so that ridges climb and meet there. They fall quickly at first and less further away. At 0 they stay level, and at 1 they have half the height after one **Scale**. It also leaves more flat land between mountains. **Uneven branches** lets chance change where branches grow and how they lean, fall and wind. At 0 slopes look like feathers. Inverted, they are valleys. This noise is slower than the others.
   **Folded ridges** have the same sliders except for **Main ridge drop** and **Uneven branches**, and a similar look. They are much faster for small parts of the map, as the game would need them, but slower for pictures of 2,048 pixels. They fold the map again and again instead of looking for the nearest line. Main ridges keep roughly one direction. Change the kind of a node to compare both.
   **Julia fractal** is a pure fractal with no chance in it: z = z² + c, repeated. The two sliders for **C** change its whole shape, from winding lines to spirals and islands. **Scale** is about the width of the figure. There is only one figure on the map. The [detail lab](#try-procedural-detail) shows folded and branching ridges in 3D. `NoiseGraph.cs` cannot read the Julia fractal yet.
2. Drag from a round dot to another one to connect two nodes, or click one and then the other. Drop the wire on the empty canvas to add a node there. Click a wire to remove it.
3. **Operations** change one noise: **Normalize**, which stretches it so that its lowest value is 0 and its highest 1, ABS, invert, multiply by a number, add a number, power, **Cut below**, which gives everything lower than one value another value, **Smooth step**, which rises softly from 0 to 1 between two values, or **Lowest share**, which makes the lowest part of the map level at 0, as lakes do. Square root, sine, cosine, tangent, arcsine, arctangent, exponential, dividing a number by the noise, rounding down to steps and remainder are there too.
4. **Combine** joins two: add, subtract, multiply, keep the higher or lower one, difference, mix, divide, power, remainder, length or angle. **Bend** reads the first noise at places that the second one moves. Its **Straight parts** keep lines straight for about so many metres, with a corner in between, and 0 bends them smoothly. The noise stays in its place as a whole. **Grow** makes the mountains of the first noise higher where the second one is high. **Strength** 1 makes the highest peak twice as high, **Peaks only** leaves the growth to ridges and peaks, and growth begins **From** one height of the second noise and is **Full at** another. Both noises are measured from their lowest place, 0, to their highest, 1.
5. **Shading** shows a noise as land lit from one of eight sides. It goes beside the final noise and shows the same noise until you connect another one. Its slider says how high 1 is, and **Invert heights** turns mountains into valleys in that picture only.
   **3D box** cuts a square out of the noise and shows it as a solid block with the same light. Set how wide it is and where it lies, and drag the picture to turn it. Pin it to zoom in with the wheel or two fingers: it then cuts out a smaller block with finer detail. The right mouse button or two fingers move that block. Shift and drag with the mouse on a pinned box changes its offset, which moves it over the map without zooming in. **Play** moves the box over the noise in the direction and at the speed you choose, and **Stop** keeps the place it has reached. While it plays, it uses up to 512 pixels. Zoom into the pinned box to follow a smaller block.
   The button with four corners above a pinned picture shows it in **full screen**. **Close**, Escape or the back button of a phone ends that.
   **Gradient** colors a noise by height, from its lowest place on the left to its highest on the right. Click the bar to add a color, up to 16. Drag a marker to move it, or far away from the bar to remove it. **New** keeps the colors as a preset in this browser. The heights pass through unchanged, and **Shading** or a **3D box** connected directly to it shows the same colors.
6. **Slider for several sliders** is a node that sets sliders of other nodes together. Connect it to the small dots at the left of any sliders. It starts with the value and the range of the first one, and the others follow. Click its dashed wire to set a slider by hand again.
7. What leads to **Final noise** is the result. Black is always its lowest and white its highest value.

- **Pin 1** and **pin 2** at the top right of a node show its output in the inspector at the right, whatever part of the canvas you look at. A pinned node has an outline in the color of its square. Click the pin again to take it away. **Hide pins** closes the inspector, which leaves more room on a phone, and pinning a node opens it again. **Zoom in on a pinned picture** with the wheel or two fingers, up to 64 times, and drag to move it. The lab works out the part you see again, so it stays sharp. No node changes, and black and white keep their values. On a computer, **drag the line at the left of the inspector** to make the pictures larger or smaller, and double-click it for the normal width.
- The list below a preview sets the **resolution** of that output, from 256 to 2,048 pixels a side. It holds for the node and for the inspector. While you drag a slider, pictures are coarse. Zoom in on a node to see its pixels.
- Drag the empty canvas to move it and use the wheel to zoom. **Show all** brings every node into view. `Ctrl+Z` and `Ctrl+Y` undo and redo, and `Delete` deletes the selected node. **Clear all** in the menu removes every node except the final noise, and undo brings them back.
- **Select nodes** in the menu picks several nodes at once. Tap nodes, or drag around them from an empty place. A tap on a picked node lets it go, and dragging one moves all of them. **Copy** and **Paste** in the bar at the top make new nodes with the same settings, on free space and already selected. **Done** or Escape ends it, and then you can connect them. Wires between the copied nodes are kept, those of sliders too, and all wires to other nodes are cut. Copied nodes stay until you reload the page, so you can also paste them after opening another noise or example. The final noise is never copied. On a computer, hold `Shift` to select at any time, and use `Ctrl+C` and `Ctrl+V`.
- **Examples** opens a list: lines of even width, terraces, contour lines, waves, lone peaks, sharp folds, the direction of slopes, winding lines with ponds, mountains with pointed summits, ridges with detail at every zoom, ridges with gullies and planes, ridges with valleys made from the same ridges upside down, branching ridges and valleys, and the land of the game rebuilt with nodes, where 1 is 1,000 m. Texts beside the nodes explain them. An example replaces what is on the canvas, and **Undo** brings that back. The rebuilt land has the same parts and similar heights as the game, but not the same map: volcanoes, old mountains, ravines of the plain, crater rims and ravines that follow the slope are missing.
- **Text** in the menu for new nodes adds a text to explain your own nodes. Drag it by its top. It is saved with the noise.
- Point at any picture to see the value of that place beside the pointer.
- **Save noise** writes a file with all nodes and wires, and **Open** brings it back. **As text** shows the same content to copy or paste. [Its format](tools/noise-lab/FORMAT.md) can be read by `NoiseGraph.cs` in Transport.World, which gives the value at any place. No game uses one yet.
- **Save PNG** saves the final noise in its resolution, but at least 1024 x 1024 pixels, with 16 bits of grey.

### Draw linework

The linework tool is a development tool for ornamental lines of the interface, such as art deco frames and dividers. It runs in a browser and the game never reads it. Choose **Linework tool** in the menu at the top right of the game, or open `tools/linework/index.html`. An exported game does not have it. It keeps one drawing in that browser until you click **New image** or clear its data. **Save drawing** writes a file that **Open** brings back with all its lines and layers.

1. Take **Straight line**. Click the empty grid where a line starts and click again for each further point. Points are hard turns until you bend them. **Right-click to end the line**, or click its last point again. Click its first point to close the shape. `Ctrl+Z` takes back the last point. Points snap to the grid and to points of other lines. The grid has the size you choose at 100% zoom. It gets finer as you zoom in and coarser as you zoom out, and the number beside it is its size now. Hold `Alt` to place freely and `Shift` for steps of 45°. While you draw a line, nothing can be selected.
   Or take **Circle**, press where its center is, drag to its edge and let go. The center and the size snap to the grid. A circle can start on top of a line that is not selected, and a click selects that line instead. A finished circle is a closed line with four points.
2. Click a line to select it. Drag it to move it and drag it with `Ctrl` to copy it. Drag a point of the selected line to move it. **Dragging a point of a line that is not selected draws a new line from it**, and clicking it selects the point with its line. Right-click first to draw from a point of the selected line. The round handles of a selected line bend it. Hold `Shift` to bend both sides of a point evenly.
3. Double-click a chosen line to add a point. A line with three or more points can be a **Closed shape**, and closed shapes can have a **Fill** with a color of its own.
4. To make one line of several, select them with `Shift` and a click, on the drawing or in the list of layers, and click **Join lines**. Their ends must meet. Lines that make a loop become a closed shape, which can have a fill. Red circles show where a gap or a fork is in the way. The joined line gets the style of the line that you selected first.
5. To take a line apart, select it, select one or more of its points with `Shift` and a click, and click **Cut out**. The points go away with the pieces beside them. What is left on each side becomes a line of its own, and a circle without one of its points is a half circle. **Delete point** instead connects the points beside it. A single point that would be left over disappears.
6. To select several lines, take **Select** and drag a box over them. It selects every line that it touches. With the other tools, hold `Shift` while you drag. Drag a corner of the frame around the selection to scale it up or down, or type a percentage at **Scale**. The opposite corner stays in place, except that what lies evenly around the axis of a mirror stays even. Lines keep their thickness unless **Thickness too** is on.
7. **Save PNG** saves everything that is visible with a transparent background, cut to the size of the drawing.

- **Menu** at the top left has files, **Save PNG**, undo, the mirrors, **Snap** and the size of the grid. The tools and the zoom are on the bar.
- `Ctrl+C` copies what is selected as text, in the format of the drawing files, and `Ctrl+X` also deletes it. `Ctrl+V` hangs a shape on the pointer until a click places it. The text can come from anywhere, for example from an agent that was asked for a shape, and words around it do not matter. **Paste data** in the menu has a field for it. While a mirror is on, a pasted shape gets its images too.
- **Mirror** draws every new line again on the other side of the axis through 0, 0. While it is on, changing the shape, place or style of a line also changes its image, which has a dashed outline, and deleting the line deletes both. Turn it off to change one line alone. An image is found by its points, so it is no longer linked once its points were moved without the mirror. A copy made with `Ctrl` and a drag has no image.
- Every line is a layer. New lines go into the current layer, which has a bar in the accent color at its left. Click the empty part of the list to draw at the top level. Drag a layer onto another one to put it inside, and double-click its name to rename it. Layers inside a line or layer move with it.
- Lines have a color or a gradient of two colors, a thickness, a border, a bevel, end dots and three kinds of ends and corners. A chosen empty layer passes style to all lines in it.
- [Its file format](tools/linework/FORMAT.md) is plain text, so designs can also be written by a script. `tools/linework/designs` has examples and the script that makes them. The game draws `src/Transport.Client.Godot/linework/city-indicator.json` itself. The script writes that one too, so running it again replaces what you changed there by hand. `node tools/linework/render.cjs my.json my.png 2` makes a picture without the window, at 2 pixels for each unit. It needs Playwright.
- **New image** starts with an empty drawing and keeps the style and the grid. Undo brings the old drawing back until you close or reload the page.
- Right-click to deselect. Drag with the right or middle button to move the view. The wheel zooms. `Ctrl+Z` and `Ctrl+Y` undo and redo, `V`, `L` and `C` take the tools, `X` cuts out the selected points, the arrow keys nudge and `Delete` deletes.

## Build around craters

Every new world has the craters of the workshop, close together on old battlefields. Large ones are real hollows with a raised rim. **Track can cross a shallow crater but not a deep one**, unless it stands on a [bridge](#bridges). Steep walls are rock. Small craters are only painted. The small map shows hollows dark and the terminal shows them as `,`.

Choose how many a new world has with `world create --craters none`, `few`, `medium` or `many`, or start with `Play.cmd --craters many`. Without the option a new world has a medium amount. Mountains, ravines and lakes have none.

## Build around lakes

![A lake with reeds and water lilies in the comic look, with colors of older versions](docs/lakes.jpg)

Lakes lie in gentle hollows of the plain, away from the mountains. **Nothing can be built on water.** Lay track around it, right up to the shore. Bridges cannot cross them. The small map shows lakes in blue and the terminal shows them as `~`. The water is clear near the shore, and waves roll to it. The wind option stops them. Reeds, irises and water lilies grow along some shores and disappear when you zoom out. All of this only changes the look.

Choose how much water a new world has with `world create --lakes none`, `few`, `medium` or `many`. That is about 0, 2, 5 or 10% of the plain. Without the option a new world has a medium amount. Pine Crossing has none.

Swamps are a kind of forest on low, wet land and often lie beside lakes. They have mud, reeds, dead trees and small brown puddles. They only change the look, so you can build there as anywhere else.

Sand is the opposite. Dune patches of 100 to 300 m lie on the driest land and cover about 8% of the plain. The same sand forms beaches along about a third of the shores, where the land around the lake is fairly dry. It only changes the look too.

![A dune patch between two lakes and a beach in the comic look, with colors of older versions](docs/sand.jpg)

## Divide track into blocks

A block is all connected track, including junctions, up to the nearest signals. A signal in the middle of a line makes two blocks. The game sets no minimum distance between signals. A signal cannot stand exactly on a junction or at an end of track.

![A passing loop with four signals. Each color is one block. The picture is older than the chevrons](docs/passing-loop.png)

While you hold a tool, chevrons in the color of the block show where one-way signals let trains go:

- All point one way: trains may go only that way.
- They point both ways in turn: trains may go both ways.
- A thin line without chevrons: no train can pass, because one-way signals are against each other.

A one-way signal counts for the whole line, up to a junction that gives trains another choice. A stretch too short for chevrons has a plain line until you zoom in.

A passing loop needs a signal at both ends of both tracks, as in the [example](examples/passing-loop.rail). Without them the junctions join both tracks into one block.

### Path signals

A path signal lets a train in as soon as a path through the block is free, even if other trains are in it. Use them in front of yards and between double tracks, where one block has several junctions. The [example](examples/path-signals.rail) has two trains in one block.

- The path leads to the next signal that faces the train, its stop or a depot. It must not share a piece of track, a junction or a crossing with the path of another train.
- A train waits where its path ends. Do not place a signal where a waiting train would stand across a junction.
- Trains from behind pass a path signal as if it were not there, unless it is one-way.
- Trains that enter by an ordinary signal or leave a depot need the whole block empty. Use path signals at all entrances of a block, also just outside a depot.
- A path signal is red until a train has a path through it. Its board is a square on its corner, and a one-way signal has two. On the map of blocks it is a diamond.

## Turn trains round

Trains only move forward. `route find` therefore never reverses. In the [turning loop example](examples/turning-loop.rail) a train heading right from x = 50 reaches x = 10 behind it after going round the loop.

## Run trains

![Two trains pass each other on a loop](docs/two-trains.png)

A train belongs to a depot, which stands at an open end of track. Give the train a locomotive and any number of wagons, then send it to another depot or give it a route between freight yards. The [example](examples/two-trains.rail) runs two trains past each other.

- How fast a train is follows from [its locomotive](#locomotives-and-wagons), its weight and the slope. In worlds without `--game` no train exceeds 36 km/h. Each vehicle takes up 13 m.
- A train asks for the block behind a signal at the last moment it can still brake. If the block is occupied, it stops at the signal.
- At a junction it takes the shortest way whose next block is free and occupies that block at once. If there is none, it waits before the junction.
- With a route, a train stops in each freight yard and then goes on to the next. It turns round in any depot on the way.
- A block is free once the last wagon has left it. When several trains want one block, the lowest number gets it.
- If the way to the destination is gone, the train stops and reports `lost`. Use `train start` once there is a way again.
- If a block is shorter than the braking distance, a train can pass a red signal. From 31 km/h it needs about 40 m, but an empty train that runs downhill can need 260 m. Trains that touch have crashed. They stay on the track until you remove them.
- Trains can block each other. Remove one to clear the way.

## Build without playing

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
```

On Linux, `tools/setup-linux.sh` installs what is needed. The project has no automated tests, by decision of the owner.

See [the direction of the game](docs/ECONOMY_PLAN.md), [the roadmap](docs/ROADMAP.md), [the visual style](docs/VISUAL_STYLE.md) and [architecture](AGENTS.md).
