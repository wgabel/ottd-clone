using System.Text.Json;
using Transport.Simulation;

namespace Transport.Persistence;

// One order of the player, with the reason if the game refused it.
public sealed record PastAction(long Tick, string Command, string? Refused);

// What the desktop client shows. The terminal has no clock and no view, so its reports do without this.
public sealed record Screen(bool Paused, int Speed, string? Tool, string? Selected, string View, IReadOnlyList<string> Errors);

// A file for finding out what went wrong. Holds the saved game, so whoever gets it can continue from the same moment.
// World load opens it like a save. It says nothing about the computer or the player.
public static class Report
{
    private sealed record Content(int Report, Screen? Screen, IReadOnlyList<string> Trains, IReadOnlyList<PastAction> Actions, JsonElement Save);

    public static string Of(Session game, Screen? screen = null)
    {
        using var save = JsonDocument.Parse(game.ToJson());
        var railway = game.Railway;
        return JsonSerializer.Serialize(new Content(1, screen, [.. railway.Trains.Select(t => $"Train {t.Id}: {railway.Explain(t, screen?.Paused == true)}")],
            [.. game.Actions], save.RootElement), Session.Options);
    }

    public static void Write(Session game, string file, Screen? screen = null) => Session.WriteFile(file, Of(game, screen));

    // The report in words, without opening the game in it. Works for games of other builds too.
    public static IEnumerable<string> Read(string file)
    {
        Content report;
        try { report = JsonSerializer.Deserialize<Content>(File.ReadAllText(file), Session.Options)!; }
        catch (JsonException) { throw new InvalidDataException("This file is not a report."); }
        if (report is not { Trains: not null, Actions: not null, Save.ValueKind: JsonValueKind.Object }) throw new InvalidDataException("This file is not a report.");
        string Saved(string name) => report.Save.TryGetProperty(name, out var value) ? value.GetRawText() : "unknown";
        yield return $"format={Saved("Version")} seed={Saved("Seed")} tick={Saved("Tick")}";
        if (report.Screen is { } s)
        {
            yield return $"paused={s.Paused} speed={s.Speed} tool={s.Tool ?? "none"} selected=\"{s.Selected ?? "none"}\" view={s.View}";
            foreach (string error in s.Errors) yield return $"error=\"{error}\"";
        }
        foreach (string train in report.Trains) yield return train;
        foreach (var a in report.Actions) yield return $"tick={a.Tick} {a.Command}{(a.Refused == null ? "" : $"   refused: {a.Refused}")}";
    }

    // A report carries its game inside. Anything else is a save itself.
    internal static JsonElement GameIn(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Report", out _) && root.TryGetProperty("Save", out var save) ? save : root;
}
