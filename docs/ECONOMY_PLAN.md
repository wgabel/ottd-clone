# Direction of the game and the economy

Status: 2026-12-30. Read this before any work on goods, the city, energy, trains or Rifts. It says what the owner wants, what is built, what comes next and what is not decided. The exact rules of today are in [Energy, storages and the city](GAME_DESIGN.md#energy-storages-and-the-city) and win over this page.

Three words are used strictly here:

- **Decided** by the owner. Do not change it without asking.
- **Tried in the lab.** It worked in a simulation and is a good starting value. The owner has *not* approved it for the game.
- **Open.** Ask the owner. Never fill it in yourself.

## What the game is about

Decided by the owner on 2026-12-29:

1. **The fun is an elaborate network with many locomotives**, as in OpenTTD. Rules must reward a larger and better railway, never a small tidy one.
2. **A growing city is the reason to keep building.** It asks for more, and later it takes land.
3. **As few special rules as possible.** If a number can follow from another one, it does.
4. **No artificial limits.** A weak locomotive with too many wagons barely moves. Nothing forbids it.
5. **No money.** Resources pay for things, and energy is the one number to look at.
6. **A challenge and not a chore.** Every order the player gives should be a decision.
7. No rule of the older design is sacred. Other games that the owner named as examples: OpenTTD, Factorio, Mindustry, Anno 1800, Humankind and Age of Wonders: Planetfall.

The loop: deliver goods, the city grows, it needs more goods and more energy, build more railway.

Why the old economy went: steel paid for everything. It was too scarce at first and worthless later, and nothing asked for a larger railway.

## Steps

The owner approved this order on 2026-12-29. **Each step still needs its own approved description before any code**, see [Approval before implementation](../AGENTS.md#approval-before-implementation). Since 2026-12-31 each new feature also needs [a lab](../AGENTS.md#a-lab-before-the-game) before it goes into the game.

| Step | Content | State |
| --- | --- | --- |
| 1 | Energy, storages, a growing city, steam engines | In the game, see [sprint 4](ROADMAP.md#sprint-4) |
| 2 | Power plants, diesel and electric locomotives, supplies, more industry | Not described yet |
| 3 | Land of the city, districts | [Begun](GAME_DESIGN.md#land-of-the-city), only as a look. The rest is not described yet |
| 4 | [Rifts](GAME_DESIGN.md#rifts) again, with exotic fuel | Not described yet |

Cards returned on 2026-12-30 with [twelve checkpoints](GAME_DESIGN.md#checkpoints-and-cards) of the city.

**What to do now:** the owner has started to play step 1. Fix what they find before describing step 2.

## Step 1 as it is

The rules are in [the game design](GAME_DESIGN.md#energy-storages-and-the-city) and playing is explained in the [README](../README.md). The code:

| What | Where in `src/Transport.Simulation` |
| --- | --- |
| Energy, what storages hold, prices, use by track and trains | `Economy.cs` |
| The city, its needs, checkpoints and growth | `City.cs` |
| Cards that the city gives | `Cards.cs` |
| Places, their recipes and growth | `Industry.cs` |
| Locomotives and how fast a train is | `Engines.cs` |
| Freight yards and storages | `Yards.cs` |
| Where places stand in a new world | `Layout.cs`, `Siting.cs`, `Placement.cs` |

### What the owner reported

- **Stuck at the start, 2026-12-29.** The owner laid track to a coal mine and was then refused a freight yard, because it would have cost 200 energy. Most likely the yard stood outside the ground of the mine, where it counts as a storage. On the ground of the mine it is free, but the message does not say so. A change of the wording was proposed in pull request 108 and closed without merging, so the message is still the old one. Ask before trying again.
- **Missing energy, 2026-12-29.** The owner said that more than 110 energy was gone after laying that track. A game starts with 100 and the code takes nothing for laying track. **Not explained and not reproduced.** Ask for a report file from the menu if it happens again.

### Known weak points

- With 100 energy at the start, the first storage of 200 is far away. Whether that is right is for the owner to say after playing.
- An automatic player never got the city past 12,700 people. Steel is hard to supply, and a map makes only just enough coal and clay for 20,000. That was measured before there were cards. Four of the twelve checkpoints need 80% of steel, so steel can hold the city up more often.
- The city stops at 20,000 people, and there is no goal.
- A button adds 100 t of everything for testing. It must go before the final game.

## Step 2: power and industry

Decided by the owner:

- **A power plant powers the better trains. The city does not.**
- Fuel is stored at the plant, up to a maximum. It burns some each day. When it runs out, the plant gives no power.
- Trains that burn coal keep running on the coal in storages, so they can restart an empty plant.
- The player can turn trains off, to save power or energy.
- The city needs electricity too, at the latest in its last stage.
- Fuels differ in worth: **lumber < coal < oil < petrol < exotic**.
- Some goods are supplies that help places to make more.

Tried in the lab:

| Locomotive | Pulls well | Weight | Power | Pull | Energy a day | Price | People |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Diesel engine | 8 wagons | 80 t | 800 kW | 240 kN | 3.6 | 500 | 20,000 |
| Electric engine | 8 wagons | 85 t | 1,200 kW | 300 kN | 4 power | 600 | 20,000 |
| Heavy electric engine | 12 wagons | 120 t | 2,400 kW | 400 kN | 5.4 power | 1,000 | 100,000 |

| Fuel | Energy of 1 t |
| --- | ---: |
| Lumber | 0.5 |
| Coal | 1 |
| Raw oil | 2 |
| Petrol | 5 |

- **Power plant:** costs 500 energy, stores 2,000 t of fuel, burns at most 400 t a day and only what is needed, and gives twice the energy of the fuel. Power is not stored. Electric trains get it first and then the city. With too little of it electric trains slow down, to a quarter of their speed at worst.
- **Batteries** were left out. The fuel at the plant already is the store. They would make sense only with short peaks or with power that comes and goes.

| New place | Makes | From |
| --- | --- | --- |
| Lumber mill | 1 t of processed lumber | 2 t of lumber |
| Chemical plant | 1 t of petrol | 2 t of raw oil |
| Animal farm | 1 t of animals | 2 t of food |
| Oil well, water well | Raw oil, water | The land |

- **Supplies:** a place that takes from the land makes up to 100 t a day alone. Every 100 t beyond that take 10 t of supplies: lumber for coal and iron mines, water for farms, food for sawmills, quarries and oil wells. Nothing ever stops without supplies, so the economy cannot lock up. Water wells need none.
- **Return loads:** a train takes supplies to the mine and coal back.

| Checkpoint | People | Needs |
| --- | ---: | --- |
| City | 20,000 | 30% food, 10% lumber, 10% bricks, 20% steel, 15% processed lumber, 15% power |
| Metropolis | 100,000 | 25% food, 5% lumber, 10% bricks, 15% steel, 10% processed lumber, 10% petrol, 10% animals, 15% power |

- All needs together were 1,250 t a day for 100,000 people. In the lab the city needed 40 power a day at 1,000 people times (people / 1,000) to the power of 0.75.

## Step 3: land of the city

**Partly built on 2026-12-30** as the [land of the city](GAME_DESIGN.md#land-of-the-city): small fields, districts and parks, without any effect on goods or track. Their buildings, streets and villages followed on 2026-12-31 and nobody has seen them in the game yet. It replaces the numbers of the lab for fields.

Decided by the owner:

- The large cells of the map are divided into smaller ones. The city begins in one small cell and takes more as it grows.
- Laying track on land of the city costs what it has gained there. It can fall back to its last checkpoint and never below.
- Yards have a range. **When the city grows, it starts a new district with a centre of its own**, which needs yards in range. That is the challenge of building for a city.
- What the city makes and needs must be balanced to stay playable.

Tried in the lab:

- The map had 15 large cells and about 570 small ones. n small cells hold 300 × n² people, so a larger city is also denser. 100,000 people need 19 of them.
- The city takes the free cell closest to its middle, first in the large cells where it already lives. It never takes one with track or a place on it.
- It can pass one blocked cell but not two in a row. Without this, track fenced it in on most maps.
- Track laid through the city removes the cells below it with their share of the people.
- Every large cell with land of the city is a district. Its centre is fixed, and the next one shows before the city arrives. A district takes goods from storages within 800 m of its centre. One without a storage gets nothing, and the whole city grows more slowly.
- A train between two storages can carry **whatever is missing there**. Without it every district needs up to 8 lines, which was a chore.

## Step 4: Rifts

Decided: they come back later and give **exotic fuel**, the best one. The former version leaned on cards and barter, so it needs a new description. Its code is only in the history of the repository.

## Open questions

Ask the owner. None of these has an answer yet.

- Whether the city gives scrap that replaces iron ore, which would make steel easier. It was proposed and not decided.
- Checkpoints beyond 20,000 people. The proposal is to add new ones and keep the twelve.
- Whether the game has a goal, and what happens after 20,000 people until step 2 and 3 exist.
- How exotic fuel is found, carried and burned.
- Whether raw oil can be burned in trains, or only petrol.
- Whether the numbers from the lab hold. **The lab had no junctions, signals or queues**, so real trains deliver less.

## What the lab showed

The lab was a small simulation in the browser with straight lines instead of track. An automatic player tried 15 maps in it. A day is one minute at normal speed. Only the owner can open it, so what is needed from it is on this page.

| People, with steps 1 to 3 | Day | Trains |
| --- | ---: | ---: |
| 5,000 | 105 | 60 |
| 20,000 | 214 | 148 |
| 100,000 | 343 | 301 |

These are typical values. 14 of 15 maps reached 100,000. On the last one track had closed off all free land.

- **Energy must be goods in a storage with a limit.** As a plain counter it piled up on every map and became worthless, as steel had.
- **Track must cost something each day.** Otherwise a player reserves every corridor on the first day.
- **Without supplies no city passed 5,000 people**, and without storages for new districts only 1 of 15 passed 20,000.
- **Refining must pay.** When raw oil gave 3 energy, nobody needed petrol.
- Whole chains of needs at once are hard. The step to 1,000 people needed lumber and bricks together, and bricks need two lines. Since 2026-12-30 lumber comes first, at 450 people.

## Rejected or replaced

Do not bring these back without a request of the owner.

- Money, steel as payment, free coal from the city, and a special order that divides coal between the city and trains.
- A limited number of locomotives, and any other cap on trains or wagons.
- Wagons that cost energy, and one wagon for all resources. Each resource has its own.
- A fixed loss of speed for each percent of slope. [Speed](GAME_DESIGN.md#climbing) follows from power, pull and weight.
- Power for better trains that comes from the city.
- Trade, contracts, the homestead, People cards and places built by the player. They were removed on 2026-12-29.
