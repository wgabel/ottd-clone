# Track lab

A map with 32 ways to lay track for heavy traffic, side by side on flat, empty land. It shows crossings, junctions, roundabouts, merges and stations, with and without signals. Most layouts come from the wiki and forums of OpenTTD. The others are what they need here, because this game has no pre-signals and its trains never reverse.

![Plan of the track lab with its numbers](track-lab.png)

## Play it

Make the save and open it in the game:

```sh
dotnet run --project src/Transport.CLI -- --script examples/track-lab.rail
```

This writes `track-lab.rail.json` into the current folder. All 429 trains have a route and are parked in depots. Start a train with *Run route* in its window, or in the terminal with `train start N`. The table says which trains belong to which layout. The names of the routes begin with the number of their layout. Nothing on the map itself shows these numbers.

## Layouts

*Middle* is the position on the map in metres. *Result* comes from a run of each layout alone with all its trains, in windows of 6 minutes: how many trains stood at a signal on average, and how many stops at yards they made in a window. No train crashed or got lost. In 15 and 29 they block each other, and both are there to show it. The layouts have different sizes, numbers of trains and lengths of trips, so compare only those that are alike.

| | Layout | Middle | Trains | What it shows | Result |
| --- | --- | --- | --- | --- | --- |
| 1 | Crossing, no signals | 420 -420 | 1 to 4 | Two double lines cross on the level without any signal. All track is one block, so one train moves at a time and the others wait in their depots. | 3 stops. The other trains stay in their depots |
| 2 | Crossing, block signals | 2320 -680 | 5 to 20 | A block signal before the crossing lets a train in only when the whole crossing is empty. | 8.4 of 16 waiting, about 15 stops |
| 3 | Crossing, path signals | 4150 -680 | 21 to 36 | Path signals before the crossing. Both directions of one line can cross together. | 2.9 of 16 waiting, about 25 stops |
| 4 | Crossing, flyover | 5910 -680 | 37 to 52 | One line passes over the other on bridges. The two lines share no block and no train ever waits for the other line. | 0 of 16 waiting, about 36 stops |
| 5 | T junction, flat | 7510 -350 | 53 to 67 | Every turn on the level with path signals. A left turn blocks the opposite track. | 3.3 of 15 waiting, about 13 stops |
| 6 | T junction, half cloverleaf | 800 -2100 | 68 to 82 | Grade separated. Trains from the side line loop round by 270 degrees and join the main line. Only merges can hold a train. | 2.7 of 15 waiting, about 11 stops |
| 7 | T junction, half spaghetti | 2960 -2200 | 83 to 97 | Grade separated without a loop. Both left turns pass over the main line, and one passes over the other. | 3.9 of 15 waiting, about 8 stops |
| 8 | 4-way, no signals | 4510 -2020 | 98 to 101 | All twelve ways on the level without a signal. One train moves at a time. | 3 stops. The other trains stay in their depots |
| 9 | 4-way, block signals | 6230 -2280 | 102 to 117 | Block signals at the entrances. One train at a time in the junction, whatever its way. | 10.6 of 16 waiting, about 9 stops |
| 10 | 4-way, path signals | 7870 -2280 | 118 to 133 | Path signals at the entrances. Trains share the junction when their ways do not meet. When their way is taken, they make a detour through the turning loop of another arm. | 2.9 of 16 waiting, about 10 stops, later none |
| 11 | 4-way, cloverleaf | 870 -4070 | 134 to 149 | One line passes over the other. Left turns loop round by 270 degrees. Trains leaving a loop join before others leave for the next one. | 1.7 of 16 waiting, about 20 stops |
| 12 | 4-way, branch-merge pinwheel | 3270 -4480 | 150 to 165 | Every turn has its own track on bridges. All splits come before all merges, so nothing crosses and nothing weaves. | 1.2 of 16 waiting, about 15 stops |
| 13 | Roundabout, no signals | 5240 -3640 | 166 to 169 | A one-way ring without a signal. One train moves at a time. | 3 stops. The other trains stay in their depots |
| 14 | Roundabout, signals at the entrances | 7260 -3900 | 170 to 185 | Path signals only at the entrances. A train enters when its whole way through the ring is free, so the ring never locks. | 2.4 of 16 waiting, about 14 stops |
| 15 | Roundabout, block signals inside | 700 -6710 | 186 to 201 | BAD EXAMPLE. Block signals on the ring let trains stop inside it. When each waits for the next one, the ring locks. | Locked at once |
| 16 | Large roundabout, path signals inside | 3140 -6770 | 202 to 217 | Path signals on the ring let more trains in, but they can stop inside it. It can lock when each waits for the next one, though it did not in the test. | 1.8 of 16 waiting, about 16 stops |
| 17 | Flying roundabout | 6300 -7230 | 218 to 233 | Trains that go straight on use their own tracks. The ring passes over them on four bridges and serves only trains that turn. | 1 of 16 waiting, about 11 stops |
| 18 | Merge without priority | 560 -8980 | 234 to 253 | A side line joins a busy main line. Whoever asks first goes first, so trains on the main line have to stop. | 11.8 of 20 waiting, about 14 stops |
| 19 | Merge with priority for the main line | 2320 -8980 | 254 to 273 | Dead track beside the main line, which no train uses, joins its last blocks to the block signal of the side line. The side line waits for a real gap. | 10.7 of 20 waiting, about 14 stops, steadier than 18 |
| 20 | Yard with one track | 5070 -8740 | 274 to 283 | One track at the yard. Every other train queues on the main line. | 4.5 of 10 waiting, about 9 stops |
| 21 | Yard with three tracks | 6650 -8740 | 284 to 293 | Three tracks at the yard behind one path signal. Trains take the first free one. | 1.3 of 10 waiting, about 18 stops |
| 22 | Yard with one track and a waiting bay | 770 -9560 | 294 to 303 | Three waiting tracks before a yard with one track. The queue leaves the main line, but the yard is no faster. | 4 of 10 waiting, about 9 stops |
| 23 | Terminus with depots | 3230 -9560 | 304 to 313 | The line ends behind the yard. Trains turn round in the depots there and leave past the yard again. Arrivals and departures share the points. | 2.1 of 10 waiting, about 8 stops |
| 24 | Through yard with bypass | 5220 -9570 | 314 to 325 | Trains that stop leave the main line first. The others pass on the main track. | 1.2 of 12 waiting, about 27 stops |
| 25 | Single track, no signals | 7180 -9530 | 326 to 327 | A single line with a passing loop but no signals. The loop is of no use, because one train moves at a time. | 2 stops. The other trains stay in their depots |
| 26 | Single track, path signals | 1080 -9910 | 328 to 333 | The same line with a signal at the end of each track of the loop. Trains pass each other there. | 2.3 of 6 waiting, about 5 stops |
| 27 | Overtaking lane | 3390 -9910 | 334 to 345 | Each direction has a second track for a while. Trains with old engines are slower, and others can take the free track. | 1.2 of 12 waiting, about 17 stops |
| 28 | Two lines sharing the load | 5700 -9920 | 346 to 363 | Two parallel tracks for one direction with links between them. Half of the trains stop at a yard on the southern one. Path signals stand before every link, so the others can change tracks instead of waiting behind a stopped train. In the test they never had to, because the first split already spreads them. | 3.8 of 18 waiting, about 22 stops |
| 29 | Busy line across a single track, signals at the crossing | 680 -11030 | 364 to 379 | BAD EXAMPLE. Signals on the single track before the crossing let two trains enter it from both ends. They meet at the crossing for ever. | Locked at once |
| 30 | Busy line across a single track, path signals | 4550 -11030 | 380 to 395 | The same track without signals at the crossing. A train claims the whole single track at once, and the busy line can pass again as soon as its last wagon has left the crossing. | 7.3 of 16 waiting, about 17 stops |
| 31 | Yard with two entries | 7850 -10570 | 396 to 411 | Two lines reach one yard, each on its own track. Path signals let two trains enter at once. Each line can also reach the other tracks when its own is taken. | 4.7 of 16 waiting, about 15 stops |
| 32 | Spare track for a busy line | 1000 -12490 | 412 to 429 | A quiet line in the north and a busy one in the south each have a long stretch without signals, like a tunnel. When the southern one is taken, its trains use the northern one if that is free. The northern line has no priority, because that would need pre-signals. | 5.2 of 18 waiting, about 15 stops |

## What the runs show

- **Bridges help most.** At the crossing, a flyover more than doubled the stops of block signals, and no train waited.
- **Path signals beat block signals** wherever trains can share a block.
- **Never put signals on a single track where trains cannot pass each other.** In 29 two trains meet at the crossing for ever. Without those signals a train claims the whole single track.
- **Never let trains stop inside a small roundabout.** Signals belong only at its entrances.
- **A waiting bay does not make a yard faster.** It keeps the queue off the main line. More tracks at the yard double the stops.
- **Trains make detours at flat junctions.** At a path signal a train takes the shortest free way, however long it is. If its way is taken for a moment, it may go through the turning loop of another arm. In the flat 4-way junction that ended with trains going in circles.

## What pre-signals would add

28 to 32 follow the [advanced signalling examples](https://wiki.openttd.org/en/Community/Junctionary/Advanced%20signalling%20examples) of OpenTTD, which use entry, exit and combined signals. This game has none.

| Example | Here |
| --- | --- |
| Two lines share the load | Works with path signals. The first split is enough, and the links behind it made no difference in the test. |
| Busy line across a single track | Works with path signals and without signals at the crossing |
| Trains wait at the entrance until a platform is free | Works with one path signal, see 21 |
| Large station with groups of platforms | Not possible, because a yard has at most three tracks and a stop names one yard |
| Station with two entries | Works with path signals |
| Spare track, but its own trains go first | Only without the priority. The link gave about 5% more stops. |
