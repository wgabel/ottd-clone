# Coding standards

These standards are about how the code is written. [The agent guide](../AGENTS.md) holds the architecture and takes precedence, and [the game design](GAME_DESIGN.md) holds the rules of the game.

They apply to new and changed code. Leave code that you do not touch as it is, unless the task is to refactor it.

## Separation of concerns

1. **Dependencies point one way.** World knows nothing about the others. Simulation knows World, and Persistence knows Simulation. Presentation knows only World. The CLI and the Godot client may know all of them, and nothing knows a client.
2. **The engine stays headless.** World, Simulation and Persistence never use graphics, input or the time of the computer. Only Persistence reads and writes files.
3. **One way in.** Every change to the game goes through `Session.Apply`. A client never calls a method of `Railway` that changes something.
4. **Rules live in the engine.** If a client has to work out what is allowed, the engine is missing a query. Add it there and use it in the CLI too.
5. **One responsibility for each class.** You can say what a class does in one sentence without "and". Splitting a class into partial files does not separate anything, because every file still reaches all its private data.
   The owner decided on 2026-12-31 that the land controls only the land. Actors such as the city are systems of their own. What the land needs from them comes in from outside.
6. **Reading, deciding and drawing are separate steps.** A drawing method gets values that are ready to draw.
7. **Clients read, they do not hold.** Give clients immutable values. Never expose a collection that can change.

## Code

8. **Small methods.** Split a method when its parts have names of their own, not to reach a number.
9. **Say things once.** Two copies of a rule or of the same parsing become one. Code that only looks alike may stay apart.
10. **The same input gives the same result.** Follow [the rules for time and order](../AGENTS.md#time-events-and-parallel-work). Never let the language of the computer, the order of a dictionary or the number of threads decide anything.
11. **Errors are specific.** An order that breaks a rule returns the reason as text that helps the player, and `Session` throws it as `InvalidDataException`. Catch only errors that you can handle. Use `async void` only where Godot or an event needs it, and handle errors inside.
12. **Names say what things are in the game.** Types, methods and properties use PascalCase, and private fields camelCase without an underscore. Put a unit into the name of a number, as in `HeightMm`.
13. **Lines have at most 160 characters.** Comments say why, not what.
14. **No unused code.** Remove it instead of commenting it out. The history keeps it.

## Review of responsibilities

The owner approved this on 2026-12-31. The build cannot see whether a class has two jobs, so whoever writes the code reviews it before every pull request that adds a class or gives one a new job. A plan is reviewed the same way before the owner sees it.

1. Say in one sentence without "and" what the class does.
2. List everything that it knows about.
3. If something there belongs to another system, move it before you push.
4. Ask whether a known pattern, such as a factory, an observer or a strategy, solves a problem that the code really has. Name the pattern with its reason, or say that none is needed. Never add one only because it exists, because it costs code. In the hot loops of the simulation many small objects also cost time.
5. Put the class, its job, what it knows about and its pattern into a table in the pull request, so that the owner can judge it without reading code.

## Refactoring

- A refactoring never changes how the game behaves. Changes of behavior need [approval](../AGENTS.md#approval-before-implementation) and a pull request of their own.
- Do one step at a time and build after each.
- The project has no automated tests, so a successful build does not show that the behavior is the same. Suggest a comparison to the owner, such as running the same commands before and after and comparing the saves. [Ask before running it](../AGENTS.md#tests-need-approval).
- [The skill index](AGENT_SKILLS.md) names the skills for this work and their limits here.

## Warnings of the build

`.editorconfig` chooses the warnings and `CodeMetricsConfig.txt` holds their limits. They never stop a build. A warning is a reason to look, not proof that something is wrong.

| Warning | Means | Limit |
| --- | --- | ---: |
| CA1502 | A method has too many branches | 20 |
| CA1505 | Code is hard to maintain, from 0 (worst) to 100 | below 10 |
| CA1506 | A class uses too many other types | 50 |
| CA1506 | A method uses too many other types | 30 |
| CA1310 | Comparing text depends on the language of the computer | |
| IDE0051, IDE0052 | A private member is never used or never read | |

Do not add new warnings, and never hide one to get a clean build. Unchanged projects are not built again and then show no warnings, so use `--no-incremental` to see all of them:

```sh
dotnet build -c Release --no-incremental
dotnet build src/Transport.Client.Godot --no-incremental
```

On 2026-12-31 the code had 103 different warnings: 48 of CA1502, 51 of CA1506, 2 of CA1310, 1 of CA1505 and 1 of IDE0051. Update these numbers when a refactoring lowers them.

## Where the code falls short

Found in a review on 2026-12-31 that read the main classes, not every file. The order is a proposal. The owner approved the first point, and [its plan](superpowers/plans/2026-12-31-split-main.md) says how far it is. The rest is not approved yet.

1. `Main` in the Godot client had 1,558 lines and handled the camera, input, building tools, previews, files, time and windows. The six steps of the plan moved these into classes of their own. [A second plan](superpowers/plans/2026-12-31-split-workshops.md) did the same for the workshops. `Main.cs` has 876 lines now and joins the parts, but it still holds cards, options and loading, and uses 200 other types.
2. `Session` holds the clock, the options of new worlds, the reading of commands and saving. `CommandLine.cs` repeats some of the reading.
3. `Railway` is one class in 15 files. Track, trains, energy, routes and cards share their private data.
4. `Railway.Restore` checks a whole save in one method with 141 branches.
5. `TownPlan.Build`, `BuildOverlay._Draw` and `ActorModels.Draw` decide and draw in the same method.

Smaller gaps: clients hold the live `Railway` instead of immutable values. The CLI cannot check a signal or a depot before it is placed. The Godot client and the CLI have no namespaces. About 1,000 lines are longer than 160 characters. Track is shaped with sines and cosines, and nobody has compared the results on different operating systems.
