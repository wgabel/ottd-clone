# Reconstruction — game design

Status: living design specification, 2026-12-24. Describes intended gameplay, not implemented features. This document consolidates the design discussion; illustrative numbers and explicitly open decisions are not engine restrictions. See [architecture contracts](../AGENTS.md) and [implementation roadmap](ROADMAP.md). Where older economy examples assume money, the target game uses barter and physical compensation instead.

## 1. Identity and design pillars

A railway logistics and civilization reconstruction game in a grimdark post-collapse industrial world. The player reconnects isolated communities, restores industry and gradually expands the accessible world. The visual contrast between ruined infrastructure and renewed activity is a central reward.

- Transportation: build, operate and optimize railways.
- Reconstruction: enable settlements and industries to recover through material deliveries and investment.
- Discovery: uncover geography, survivors, lost infrastructure and knowledge.
- Autonomy: the world evolves independently of player actions.
- Emergent progression: productive capacity, access and knowledge replace XP and arbitrary unlocks.
- Risk: disruptions, scarcity and hostile actors make logistics consequential.

Short feedback loops include loading, deliveries and visible production; medium loops include repairs, trade and new routes; long loops include regional recovery and industrial specialization. These are design hypotheses to playtest, not claims about measured dopamine. Avoid daily rewards, compulsory mission chains and unnecessary micromanagement.

## 2. Scenarios and world

A scenario configures a common simulation, not a separate rules implementation. It defines seed, geography parameters, actor instances, initial inventories, equipment, infrastructure, knowledge, access, policies, threats, authored discoveries and milestone objectives.

The introductory reconstruction scenario starts with one known inhabited city, a small visible area, an old locomotive, wagons and basic player-owned resources sufficient for a viable opening. Nearby known opportunities might be a coal mine and a ruined settlement. The player inspects the city's actual condition, production and needs, chooses a first connection and gradually improves the region. Other scenarios can begin with different cities, multiple settlements, existing networks or severe shortages. No city is inherently the starting city in engine rules.

Procedural geography is combined with authored discoveries (e.g. a ruined dam, locomotive works or sealed depot). Generation must validate viable initial supply paths, accessible opportunities and solvable barriers. Unseen actors continue evolving; discovery must not reset or create their economic history. Sparse deterministic generation and scheduled aggregate simulation are preferred; any future coarse simulation must preserve defined outcomes independently of camera and discovery order.

Discovery, survey knowledge, territorial permission, physical accessibility, security and railway connectivity are independent. Radio restoration, surveys, recovered maps, contacts and contracts may reveal regions or grant rights. Bridges, tunnels and engineering capabilities can constrain actual access. Campaign milestones describe meaningful world changes within an open-ended sandbox, not mandatory levels.

## 3. Map actors and ownership

A Map Actor is a persistent world entity with identity, spatial location or extent, and composable state/behavior. Examples: municipality, mine, farm, factory, salvage site, depot, mobile raider band. A map actor may own inventories, facilities, assets, production processes, needs, projects, agreements, relationships and contract offers. Not every actor has every capability. A location can contain multiple actors or facilities; ownership is distinct from location. Avoid a rigid type hierarchy.

The player controls a railway organization, its infrastructure, vehicles and resources, and may invest in municipal or independent actors. Investment does not automatically transfer ownership. Municipalities autonomously allocate resources, maintain services, assess needs, initiate projects and trade. Industrial actors operate and expand according to their own state. Aggregate rule-based decisions are sufficient initially.

Use the same validated actions for player and autonomous organizations. Competing railway AI is optional future scope, not required for a living world. No tactical RTS or individual citizen simulation is required.

## 4. Railway traffic

Approved by the project owner on 2026-12-24. Track, signals, blocks and finding a way are [implemented](ROADMAP.md#traffic-model). Trains, depots, stations, orders and the game log are not. The block and signal principles follow OpenTTD.

### Trains and depots

- A depot is already on the map as an actor, or the player builds it.
- The player creates a train in a depot as an abstract object, then adds or removes locomotives and wagons. Trains can be changed and upgraded only in a depot.
- A train without a locomotive still exists but cannot leave the depot.
- Locomotives differ in statistics such as speed, acceleration and power. A more powerful one can pull more tonnes of cargo.
- A train inside a depot occupies no track. It leaves when the first block is free. It always leaves front first, so a depot at the end of a line also lets trains turn round.

### Track, blocks and signals

- **Track** is a map of connections between junctions, stations and depots. It changes only through construction. There is no stored list of every possible route, because the number of routes doubles with each passing loop in a row.
- A **block** is all connected track, including junctions, up to the nearest signals. It is either free or occupied. Track without signals is one block. A signal in the middle of a line divides it into two.
- A **signal** is a boundary between blocks. It is green when the block behind it is free and red otherwise. It makes no decisions.
- A **one-way signal** is the same signal, but trains cannot pass it from the other side.
- Track and signals can be changed only in a free block.
- Track and signals are the only building tools. Passing loops, turning loops and larger layouts are not separate objects. The player makes them from track and signals.

### Train movement

A train knows its destination and the blocks it occupies. It knows nothing about other trains.

1. It asks whether the block behind the next signal is free. If so, it occupies the block and continues. Otherwise it brakes to stop before the signal.
2. At a junction it takes the shortest free way that leads to its destination, however long. If no way is free, it waits before the junction.
3. It frees a block once its last wagon has left. A long train can occupy several blocks.
4. It only moves forward and never reverses. Track must be laid so that trains can turn round. The simplest way is a turning loop at the end of the line.

Trains are processed one after another in order of their number. If two ask for the same block on the same tick, the first occupies it and the second finds it occupied. There is no priority for waiting longer, so a train can wait a long time in heavy traffic.

Trains accelerate and brake gradually. If blocks are too short for a train to stop in time, it passes the red signal and can collide with another train. That is the result of the player's track layout. The game does not prevent it.

A collision destroys the trains and their cargo and leaves wreckage. The player has to clear it with the tool for removing objects and gets nothing in return, so a collision is always a loss.

The player can stop a train at any moment and start it again with a button. A waiting train shows which block it is waiting for and for how long.

### Orders

- A train has a list of orders and can visit many stations. The player clicks a train to see and change its orders.
- An order says how much to load and how long to wait. The train can wait for a full load or for a set time.
- Loading time is a variable that depends on the cargo type, the actor and global upgrades.
- The player can order a train to return to a depot. It tries to get there.
- If no track leads to the destination, because the track was changed or the destination was demolished, the train logs this, goes to the nearest station and stops there. The same rule applies to a station and to a depot.
- If it cannot reach any station either, it stops and logs an error.
- A train stopped for lack of a way does not resume by itself, even if a way exists again. The player starts it with the button.
- A train ignores stations where it has no order to stop and passes through them.

### Stations and areas of effect

- A station can stand by any map actor that is next to track.
- Every actor has an area of effect and can act within it. A sawmill with trees in its area can produce wood. A station built by the player within reach of that sawmill can accept its wood for loading.

### Game log

The game keeps a list of messages for the player, each with a level: info, warning or error. All systems report through it.

### Passing loops and blocked trains

A passing loop is an ordinary layout of track and signals. It needs signals at both ends of both tracks. Otherwise the junctions join the two tracks into one block and only one train can enter.

Trains can block each other. This follows from the track layout and is for the player to solve. The game does not detect, predict or prevent it, does not warn about it and does not limit the number of trains.

As a temporary solution, the player can remove a train from the map together with its cargo. This is to be replaced by something better. See the idea of slow reversing below.

### Not decided

Ask the project owner before implementing any of these.

- What replaces removing a train that is blocked head-on. The leading idea is that trains can reverse very slowly, back to the previous station, so the player can build a way around. This would change the forward-only rule.
- Whether wreckage keeps its blocks occupied until it is cleared, and whether a collision damages the track.
- What happens when a train is too heavy for its locomotive, and whether a train can have more than one.
- Whether a station stores cargo itself or loads directly from actors in reach.
- How trees that a sawmill uses are represented and whether they run out. Forests are decoration today.

Ideas for later:

- Track placed close to other track can snap beside it, so that layouts look tidy.
- An order that waits for another train to unload before loading. Waiting until the station has the cargo would give a similar result without trains knowing about each other.

## 5. Resources, inventories and storage

No global teleporting inventory. Every stockable resource quantity has a type, unit, owner, physical container/location and optional reservation. Ownership and custody are independent: a train may carry municipal cargo and player-owned cargo simultaneously. An aggregate inventory overview is a query, not a storage location.

Inventories have finite, configurable capacity. Stockpiles can be upgraded through construction projects. Capacity may be shared or resource-specific, with compatibility rules and explicit units. Begin with simple capacity and compatibility; specialized tanks, covered storage, spoilage and loading equipment can follow when useful.

Containers include producer input/output yards, municipal warehouses, player-built material drop-off sites, freight depots, wagons, construction stockpiles and fuel depots. Player yards can develop into hubs by adding storage, sidings, transfer, maintenance and security facilities. No mandatory hub level ladder.

Inventory operations: load, unload, transfer, reserve, release, consume, produce, exchange ownership, lose/damage cargo. Transfers require physical access, available stock, destination capacity and authorization. Reservations cannot exceed usable stock; distinguish internal reserves, accepted commitments and free stock. Incoming promised goods are not current inventory. A full destination blocks or limits unloading; cargo remains on the vehicle until another valid action occurs. Production stops or throttles when output cannot fit; never silently discard overflow. Capacity reductions must explicitly resolve existing excess rather than delete goods.

Example: a player acquires 100 t coal, delivers 80 t against a procurement contract and retains 20 t. The remainder can stay aboard, be unloaded into an authorized player yard, be traded to another city or used as fuel. If the 100 t belongs to a customer under a transport-only agreement, the player cannot redirect it as their own. Third-party storage requires permission and preserves ownership.

Physical stock, available stock, reserved stock, capacity, current and potential production/consumption rates, forecast depletion and trade availability must be inspectable.

## 6. Unified operational supply and production

Use one data-driven operational process model rather than separate production engines for raw materials, workforce, energy or industrial support. A process defines input requirements, output quantities/rates, capacity, condition, operating modes, availability and time. Requirements can be consumed, retained/allocated while operating, or supplied as a local flow; these are properties of the same model, not distinct production subsystems.

A process may have zero inputs, one or multiple inputs and one or multiple outputs. Baseline and enhanced operating modes can coexist with explicit shared capacity and allocation rules. Actual output depends on available operational supplies, output storage, equipment condition and other configured constraints. Do not assume every missing supply causes complete shutdown: the process definition specifies fallback rates or stopping behavior.

Examples (numbers illustrative):

| Process | Operational supplies | Output |
| --- | --- | --- |
| Basic coal extraction | Existing local capability | 1 t coal/day |
| Enhanced coal extraction | Food consumed over time | Up to 10 t total coal/day |
| Steelworks | Ore and other configured supplies consumed | Steel |
| Salvage operation | Allocated people, food consumed over time, finite recoverable material | Scrap |
| Coal power plant | Coal consumed over time | Electricity supplied locally |
| Workshop | Scrap, electricity and configured supplies | Machine parts |

Food enables enhanced extraction and is gradually depleted. The mine falls back toward its baseline when food runs out. The response curve (immediate or gradual) is configurable and subject to balancing. Electricity production continues only while required coal and other operating conditions are available. Electricity is an operational supply represented by generation and allocation rates, not a stockpile of freight unless a storage technology explicitly exists.

People can be transferred from a city to a salvage site along with food to enable work. Model this as aggregate workforce allocation/relocation, not a consumable material or individual passenger simulation. The origin loses the allocated population/workforce and the destination gains it; food is consumed and the people remain until relocated, lost or otherwise changed by explicit simulation effects. Work stops or falls back when workforce or food is unavailable, or salvage is exhausted. The transport mechanism for workforce transfers remains open; no passenger demand/routing system is introduced. If physical train carriage of people is desired, explicitly revise the current freight-only architecture contract first.

A process cannot consume nonexistent supplies, double-allocate workforce or energy, or exceed storage. Resource extraction draws down finite deposits where configured; salvage is finite by default. Transformation recipes account for consumed inputs and produced outputs; conservation applies to transfers and explicit source/sink accounting, not equality of masses for arbitrary recipes. Specify how competing processes allocate scarce supplies and how partial batches are handled.

Production/consumption should be calculated over simulation time with explicit units and rounding. Settle elapsed activity before changing rates or inventories; preserve fractional remainders. Schedule depletion, capacity, delivery and other relevant boundaries instead of polling every actor each frame. A query must not mutate authoritative state.

## 7. Needs, autonomy and settlement development

Actors derive needs from operating processes, population, reserves, projects and opportunities. Desired stock is distinct from actual stock and consumption. An actor can have several needs and products simultaneously. Expose both current shortages and potential gains from supplying a need.

Settlements use the same actor/process/inventory model as other sites, with aggregate population, housing and municipal services. They independently choose priorities and initiate projects. Essential shortages affect living conditions over time; developmental shortages limit growth; advanced shortages restrict capabilities. Sustained deprivation can reduce population, condition and production. Recovery takes time and should generally be possible. No mandatory survival countdown.

Player investment supplies resources, equipment or services to another actor, potentially in exchange for future output or access. Natural consequences (e.g. coal enables electricity, electricity enables workshop output) are not scripted rewards.

## 8. Barter and trade

No universal currency or disguised global trade credits. Actors exchange physical resources, equipment, services, access or information. Local valuation depends on their own stock, desired reserves, production needs and opportunities. Exact valuation/negotiation algorithm is open; start with understandable configured offers before introducing dynamic negotiation. Respect diminishing utility and capacity.

Trade offers advertise willingness to exchange. Accepted trade agreements establish quantities, parties, timing, ownership transfer and delivery conditions. Support direct barter, recurring exchanges, deferred payment where allowed, investment for future output, salvage rights and voluntary assistance. Initial player assets and contract rewards provide bootstrap resources; scenarios must not rely on free coal or a circular impossible exchange.

Persistent agreements and standing freight instructions avoid negotiation per wagon. Ordinary trade, voluntary deliveries, storage, construction and investment remain available without public contracts.

## 9. Contracts

A contract is an optional offered commitment to achieve an outcome in exchange for specified compensation or world changes. Contracts are not the economy and must not be required for ordinary economic activity. The economy must operate when contract generation is disabled.

Separate trade offers, accepted exchange agreements, contracts, transportation orders and train routes. A contract describes what is required; a transportation order specifies cargo movement; a route specifies vehicle movement. Multiple sources, orders, trains and partial deliveries can satisfy one contract. A route may carry cargo for several contracts and independent trades.

### Procurement responsibility

- Procurement: a city requests 80 t coal. The player chooses suppliers, acquires coal under their terms, pays in resources/services and delivers it. The city need not know or prescribe the source unless the objective explicitly requires it.
- Transport-only: the city purchases or owns the coal and commissions the player to move it. The contract specifies the pickup or authorized supplier and compensation. The player does not buy or own the customer's cargo.
- Sponsored procurement: the issuer supplies some acquisition resources or equipment to the player under explicit ownership and spending terms.

These are configurable terms of the same contract model, not hardcoded scenario exceptions. A player with no coal may acquire it from a mine by barter, use salvage, combine suppliers or draw from their own depot. A mine may request food to increase production and offer coal in exchange. The player may do this even if no contract exists.

### Contract definition and lifecycle

A contract has issuer, eligible parties, objectives, procurement terms, compensation, optional deadline, acceptance/expiry conditions, progress, failure/cancellation policy and completion effects. Objectives are composable: deliver a quantity, sustain a supply, transport equipment, construct/restore infrastructure, survey territory, achieve a production threshold or resolve a threat. Define whether all/any conditions are required and whether a condition must remain true for a duration.

Offered -> accepted -> active -> completed, failed or cancelled. Unaccepted offers may expire or be updated; accepted terms cannot silently change. Track cumulative eligible deliveries, not merely current destination stock (consumption must not erase completed delivery progress). Count each transfer once; do not credit the same quantity to unrelated obligations. Reserve physical compensation on acceptance where feasible, or explicitly define deferred compensation. Settlement and completion must be idempotent under replay. Partial compensation and deadlines are configurable. Failure should not automatically destroy the player's economy.

### Generation and rewards

System-generated contracts arise from actor needs, projected shortages, surplus, projects and available compensation. Avoid duplicate requests for already committed incoming goods. Authored contracts use the same lifecycle/objective/effect framework for unique discoveries and narratives.

Rewards may include physical resources, locomotive parts, vehicles, workshop access, favorable future trade, knowledge, maps, regional visibility, territorial permission or explicit world changes. Material rewards must have an identified source and physical destination with capacity; no magical global inventory. Authored scenario grants may explicitly create assets as accounted sources.

Example: a governor requests delivery of security equipment to an outpost. Delivery can restore its capability and cause raiders to retreat through normal threat behavior. An authored outcome may instead explicitly defeat/remove a designated threat or danger zone if the narrative warrants it. The governor grants access to a new region and reveals survey information. These are separate effects from the physical delivery.

## 10. Projects and capabilities

Construction, restoration, expansion and modernization require materials and simulation time. Projects specify location, owner, reserved supplies, required capabilities, work capacity, stages and completion effects. Deliver materials to local stockpiles; consume them according to defined stages. Construction may pause for shortages. Cancelled projects release unused reservations and account for consumed materials.

Rail construction can advance from reachable supply points using an aggregate local construction service; exact reach and transport rules remain open. No individual construction workers/trucks required initially. Storage upgrades are ordinary projects.

Capabilities arise from operational infrastructure, knowledge, installed equipment and access. Distinguish knowing how to perform an activity, having the capacity to perform it and having current supplies. Capabilities may be local or network-scoped and can be lost when supporting infrastructure fails.

## 11. Events and decisions

A shared event framework supports systemic, narrative and physical occurrences. Authored definitions specify eligibility, context, evaluation interval or trigger, state-dependent probability, severity, cooldown, choices, effects and follow-ups. Scheduled random events use simulation time and reproducible random streams; physical encounters may be triggered by spatial conditions instead.

Example: refugees arrive at a city suffering labor shortages. The responsible actor can accept, assist or refuse them; effects change actual population, food, housing and relationships. Player choices apply only where the player has authority or a meaningful investment decision; other actors resolve events autonomously. Events must persist through saves and have defined behavior if unanswered, including pause/deadline policy (open). Avoid popup spam and arbitrary disasters. Events and contracts may create one another but remain separate systems.

## 12. Threats, damage and defense

Roaming raider bands and other threat sources are persistent map actors with position, mobility, awareness, strength, objectives and behavior. Encounters become eligible through proximity and other configured conditions, not arbitrary spawning beside trains. Threats can move, retreat, be defeated or change regional risk. Floods, landslides and accidents can use the same event/effect framework where appropriate.

Train condition is generic: wear and discrete damage can affect locomotive performance, wagon capacity, cargo, availability or immobilization. Damage, repair and recovery use the economy; parts and suitable facilities are required. Damage cannot release occupied track or silently delete cargo. Cargo loss is an explicit inventory transaction. Keep train movement analytical and retain occupancy until physical clearance.

Defense options include armor, security wagons, escorts, safer routes, local security facilities and negotiated passage. Protection costs resources, capacity, weight or time. Resolve encounters abstractly using configured capabilities and seeded outcomes; no tactical combat or individual soldiers initially. Detailed damage, detection, combat resolution and recovery rules remain open.

## 13. Player experience and progression

The map is the main interface. Regional views show actors, trade, shortages, threats and opportunities; local views show stockpiles, facilities, freight and visible reconstruction; entity inspection explains rates, bottlenecks, reservations, contract terms and available actions. Show why a train waits, a factory stops or a contract cannot progress. Avoid requiring a spreadsheet to understand the world.

A player may follow contracts or independently identify opportunities, trade, construct, distribute resources and observe consequences. Both are valid. Progress naturally moves from salvage to sustainable production, regional integration and advanced reconstruction, with different regions at different stages. Campaign milestones may include first connection, restored services, new territory, second settlement, sustainable manufacturing and a major infrastructure restoration. They are illustrative, not mandatory gates. Late-game constraints arise from finite production, storage, transport capacity and competing investments rather than artificial scaling.

## 14. Implementation boundaries and approach

The selected approach is a shared autonomous simulation with optional contracts layered over it. A mission-only economy would undermine sandbox freedom; a global inventory/currency would undermine physical logistics; separate bespoke production systems would increase solo-development cost. Use composable data-driven processes and actor policies, without committing to a particular class hierarchy or ECS.

Keep the existing deterministic C# headless engine, CLI-first workflow, immutable views, command validation, integer simulation time, sparse world and analytical rail movement. Do not introduce rendering dependencies or camera-driven simulation. Player and AI actions use the same validation. Persist actor state, inventory ownership/reservations, process remainders, agreements, contract progress, projects, events, random streams, threats and access rights. Define stable ordering and atomic transfers. No hardcoded demo coordinates, production rates, storage capacities or scenario restrictions in generic engine rules.

The existing roadmap remains an engineering sequence, not evidence that these gameplay systems exist. Its paid-delivery milestone should use physical compensation for the target design; legacy money examples are experiments, not a target currency system. Before implementation, update affected architecture/roadmap details explicitly.

## 15. Incremental validation scope

1. Generic actors and finite inventories: transfers, ownership, reservations, capacity upgrades, conservation.
2. Unified processes: baseline/enhanced mine, food depletion, steel transformation, finite salvage and local energy; aggregate workforce allocation.
3. Barter and transport: player yard, multiple suppliers, customer-owned cargo, partial loading/unloading.
4. Contracts: procurement and transport-only, partial delivery, physical reward, access reward; run identical economy with contracts disabled.
5. Autonomous settlement needs, projects and gradual decline/recovery.
6. Discovery, authored objectives, event choices and persistent consequences.
7. Mobile threats, abstract encounters, damage, repair and defense.
8. Optional competitor AI only after core gameplay is proven.

Each gameplay increment must expose configurable CLI commands and read-only queries before Godot integration. Test invalid inputs, alternate scenarios, nonzero-tick save/load, split advances, deterministic replay and headless execution. Required cases include full output storage, exhausted food, competing supply allocations, workforce conservation, multiple-source 80 t procurement, transport-only ownership, reward exactly once, no-contract play, unseen actor evolution, and damage without premature block release. Use the repository verification commands when implementing code.

## 16. Open decisions and scope limits

Confirmed direction: grimdark reconstruction; autonomous scenario-independent world; hybrid railway ownership/municipal investment; barter without universal currency; gradual decline; procedural world plus authored discoveries; material/time construction; sandbox milestones; optional contracts; unified operational supply; capped upgradeable stockpiles; basic starting resources; events and roaming threats with damage/defense.

Proposed details to validate: actor-specific barter utility, storage compatibility, reservation policy, construction service reach, exact contract cancellation/reward settlement, workforce transfer mechanism, energy allocation, production response curves, offscreen simulation optimization, event pause policy, threat resolution and difficulty tuning. All example names, quantities and milestones are illustrative. Competing railway AI, individual citizens, passenger demand/routing, tactical combat and advanced politics are deferred or excluded from initial scope.

This is a design document only. No gameplay implementation or performance claims are made.
