# Signal lab

Open `index.html` in a browser. It works from disk and needs no server. It loads its font from Google Fonts and uses another one without a connection.

The page shows how trains can use one track in both directions between two loops. It replays four versions of one railway:

1. No way back
2. Two-way signals on the shared track
3. Ordinary signals
4. Path signals

The rules of signals are in [the game design](../../GAME_DESIGN.md#path-signals).

## Recordings

The page only plays recordings and has no rules of its own. `run1.js` to `run4.js` each hold one hour that the headless engine recorded on 2026-12-30, from second 1,000 to 4,600 after the change. They come from a railway of the owner, seed 182586 and save format 33, with two brick trains of a steam engine and 8 wagons.

They do not follow later changes of the game, and neither do the tonnes on the page. The program that recorded them is not in the repository.
