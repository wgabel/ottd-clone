using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Transport.World;

namespace Transport.Simulation;

// How many Rifts a new world has.
public enum RiftAmount { None, Few, Medium, Many }
public enum RiftKind { Swift, Changing, Leaden, Silent, Twin }
// Raw: nobody controls it. Controlled: its station has supplies. Empty: the station has none left, and it acts like a raw one.
public enum RiftStage { Raw, Controlled, Empty }

// A cell of the world where the laws of nature are broken. The spot for its station is chosen with the world. Twin names the
// other Rift of a pair and Station the actor that controls it. Both Rifts of a pair share one station.
public sealed record Rift(int Id, RiftKind Kind, int Cell, int StationX, int StationY, int? Twin, int? Station);

// The cells of the world and the Rifts among them.
public sealed record RiftState(ImmutableArray<Cell> Cells, ImmutableArray<Rift> Rifts);

// Chooses the cells of a new world and which of them are Rifts. Every loop has a limit, so a crowded world gets fewer.
internal static class RiftPlan
{
    // Metres. The least distance between two middles, how much farther chance can move them apart, and the cells around the region.
    private const int Least = 800, Spread = 700, Rim = 900, RimStep = 1000;
    private const int Tries = 6000;
    // How far a station stands inside its Rift, and from other places, so that two grounds never meet.
    // A wreck stands closer to the edge, because its yard has to be outside while the Rift lets no train in.
    private const int Inside = 60, WreckInside = 20, YardAway = 110, Apart = 2 * PlaceGround.Farthest;
    // The ends of a portal lie at least this far apart.
    private const int TwinApart = 2500;
    private static readonly RiftKind[] Kinds = [RiftKind.Swift, RiftKind.Leaden, RiftKind.Silent, RiftKind.Changing, RiftKind.Swift, RiftKind.Leaden, RiftKind.Changing, RiftKind.Silent];
    private static int Count(RiftAmount amount) => amount switch { RiftAmount.None => 0, RiftAmount.Few => 4, RiftAmount.Medium => 5, _ => 8 };

    public static RiftState Lay(RailScenario rules, uint seed, Relief land, ImmutableArray<ActorState> places, ImmutableArray<RailTrack> tracks)
    {
        var random = new Dice(seed, 0xCE11, 0);
        int cx = (places.Min(p => p.X) + places.Max(p => p.X)) / 2, cy = (places.Min(p => p.Y) + places.Max(p => p.Y)) / 2, half = Placement.Region / 2;
        var cells = places.Select(p => new Cell(p.X, p.Y, false)).ToList();
        for (int tries = 0; tries < Tries; tries++)
        {
            int x = cx + random.Below(Placement.Region / 10) * 10 - half, y = cy + random.Below(Placement.Region / 10) * 10 - half, apart = Least + random.Below(Spread + 1);
            // Level middles come first, because the player can only build a place there. Then any middle fills the gaps.
            if (cells.All(c => double.Hypot(c.X - x, c.Y - y) >= apart) && (tries >= Tries / 2 || Placement.Flat(land, x, y))) cells.Add(new(x, y, true));
        }
        // Cells outside the region, so that those at its edge end there.
        int rim = half + Rim;
        for (int at = -rim; at < rim; at += RimStep)
            foreach (var (x, y) in new[] { (at, -rim), (rim, at), (-at, rim), (-rim, -at) }) cells.Add(new(cx + x, cy + y, false));
        var all = new Cells([.. cells]);
        if (rules.Rifts == RiftAmount.None) return new(all.All, []);

        // The first trade never has to cross a Rift, and the old track lies in none.
        var first = new HashSet<int>();
        for (int i = 0; i + 1 < Placement.Chain; i++)
            for (double t = 0; t <= 1; t += 0.02) first.Add(all.At(places[i].X + (places[i + 1].X - places[i].X) * t, places[i].Y + (places[i + 1].Y - places[i].Y) * t));
        // Old battlefields have more of them.
        var free = Enumerable.Range(0, cells.Count).Where(i => cells[i].Empty && !first.Contains(i) && !tracks.Any(t => all.Within(i, t.Path).Any()))
            .Select(i => (Cell: i, Luck: random.Below(1000) - 600 * WorldMaps.Impacts.At(seed, cells[i].X, cells[i].Y))).OrderBy(c => c.Luck).ThenBy(c => c.Cell).Select(c => c.Cell).ToList();
        var taken = places.Select(p => (p.X, p.Y)).ToList();
        var rifts = ImmutableArray.CreateBuilder<Rift>();

        // The pair comes first, because it is the hardest to place.
        foreach (int a in free.ToArray())
        {
            if (rifts.Count > 0) break;
            if (!Placement.Flat(land, cells[a].X, cells[a].Y) || Spot(a) is not { } here) continue;
            foreach (int b in free.ToArray())
            {
                if (double.Hypot(cells[a].X - cells[b].X, cells[a].Y - cells[b].Y) < TwinApart || !Placement.Flat(land, cells[b].X, cells[b].Y) || Spot(b) is not { } there) continue;
                rifts.Add(new(1, RiftKind.Twin, a, here.X, here.Y, 2, null));
                rifts.Add(new(2, RiftKind.Twin, b, there.X, there.Y, 1, null));
                taken.AddRange([here, there]);
                free.RemoveAll(c => c == a || c == b);
                break;
            }
        }
        foreach (var kind in Kinds.Take(Count(rules.Rifts)))
            foreach (int cell in free)
            {
                if ((kind == RiftKind.Silent ? Spot(cell, WreckInside, true) : Spot(cell)) is not { } spot) continue;
                rifts.Add(new(rifts.Count + 1, kind, cell, spot.X, spot.Y, null, null));
                taken.Add(spot);
                free.Remove(cell);
                break;
            }
        return new(all.All, rifts.ToImmutable());

        // Level ground just inside the edge, on the side of the homestead if possible. With a yard there is level ground outside too.
        (int X, int Y)? Spot(int cell, int inside = Inside, bool yard = false)
        {
            var (mx, my, _) = cells[cell];
            double towards = Math.Atan2(places[0].Y - my, places[0].X - mx);
            for (int turn = 0; turn < 36; turn++)
            {
                var (sin, cos) = Math.SinCos(towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18);
                int far = 0;
                while (far < 4000 && all.Holds(cell, mx + far * cos, my + far * sin)) far += 10;
                far -= inside;
                var (x, y) = ((int)Math.Round(mx + far * cos), (int)Math.Round(my + far * sin));
                if (far <= 0 || !all.Holds(cell, x, y) || taken.Any(p => double.Hypot(p.X - x, p.Y - y) < Apart) ||
                    // The Wanderer can stand in any empty cell.
                    cells.Where((c, i) => c.Empty && i != cell).Any(c => double.Hypot(c.X - x, c.Y - y) < Apart) || !Placement.Flat(land, x, y) ||
                    yard && !Placement.Flat(land, (int)Math.Round(x + YardAway * cos), (int)Math.Round(y + YardAway * sin)) ||
                    rules.Width is { } w && Math.Abs(x) + PlaceGround.Usual > w / 2 || rules.Height is { } h && Math.Abs(y) + PlaceGround.Usual > h / 2) continue;
                return (x, y);
            }
            return null;
        }
    }
}

// What Rifts do to track and trains.
public sealed partial class Railway
{
    // Shares of the usual speed in percent.
    public const int SwiftRaw = 50, SwiftControlled = 200, LeadenRaw = 25;
    // Track ends in the mouth of a portal if it lies this close to the middle of the Rift, in metres.
    public const int MouthReach = 10;

    public Cells Cells { get; private set; } = Cells.None;
    public ImmutableArray<Rift> Rifts { get; private set; } = [];

    // A stretch of track inside a Rift, in millimetres.
    private readonly record struct Zone(int Rift, long From, long To);
    // By position in Tracks. Track keeps its path for as long as it is there, so nothing is worked out twice.
    private Zone[][] zones = [];
    private ConditionalWeakTable<RailPath, Zone[]> known = [];

    private void Mark(ImmutableArray<RailTrack> tracks) => zones = Rifts.IsEmpty ? [] : [.. tracks.Select(t => known.GetValue(t.Path, ZonesOf))];
    private Zone[] ZonesOf(RailPath path) => [.. Rifts.SelectMany(r => Cells.Within(r.Cell, path).Select(s => new Zone(r.Id, s.From, s.To)))];

    private void SetRifts(RiftState state)
    {
        (Cells, Rifts, known) = (new(state.Cells), state.Rifts, []);
        Industry.Haunts = [.. state.Cells.Where((c, i) => c.Empty && Rifts.All(r => r.Cell != i))];
        Mark(Tracks);
    }

    public Rift? RiftWith(int? id) => Rifts.FirstOrDefault(r => r.Id == id);
    public Rift? RiftAt(double x, double y) => Cells.At(x, y) is var cell && cell < 0 ? null : Rifts.FirstOrDefault(r => r.Cell == cell);
    public Cell MiddleOf(Rift rift) => Cells.All[rift.Cell];
    private static string NoRift(int id) => $"There is no Rift {id}.";

    // Supplies follow from time, so that a long step gives the same as single ticks.
    public RiftStage StageOf(Rift rift) => rift.Station is not { } station ? RiftStage.Raw : Industry.Supplied(station, now) ? RiftStage.Controlled : RiftStage.Empty;
    private bool Controlled(Rift rift) => StageOf(rift) == RiftStage.Controlled;
    // A Rift that never had a station and lets no track in.
    private static bool Sealed(Rift rift) => rift is { Station: null, Kind: RiftKind.Silent or RiftKind.Twin };

    private static string LetsNothingIn(Rift rift) => $"{rift.Kind.Title()} {rift.Id} lets nothing in. Drop a People card on it to build a station first";

    // Why new track cannot run here, or null. Checks Rifts and the mouths of the portal.
    private string? Strange(RailPath path, TrackPoint? start, TrackPoint? end)
    {
        if (Rifts.IsEmpty) return null;
        foreach (var rift in Rifts) if (Sealed(rift) && Cells.Within(rift.Cell, path).Any()) return LetsNothingIn(rift);
        foreach (var (joint, at) in new[] { (start, 0L), (end, path.LengthMm) })
        {
            if (joint != null || Mouth(path.PointAt(at)) is not { } mouth) continue;
            if (EndIn(mouth, Tracks) != null) return "Other track already leads into this Rift";
            // The new end meets the track at the other mouth.
            if (EndIn(RiftWith(mouth.Twin)!, Tracks) is { } far && Meet([.. BlocksJoined(start, end), .. Map.BlocksAt(far)]) is { } error) return error;
        }
        return null;
    }

    // Portal ---------------------------------------------------------------------------------------------------------

    // The Rift in whose mouth a place lies.
    private Rift? Mouth(RailPose p) => Rifts.FirstOrDefault(r => r.Kind == RiftKind.Twin && MiddleOf(r) is var m && double.Hypot(m.X - p.X, m.Y - p.Y) <= MouthReach);

    // The open end of track in a mouth. The first of several counts.
    private TrackPoint? EndIn(Rift rift, ImmutableArray<RailTrack> tracks)
    {
        var middle = MiddleOf(rift);
        HashSet<TrackPoint>? joints = null;
        for (int i = 0; i < tracks.Length; i++)
        {
            var (path, start, end, _, _) = tracks[i];
            foreach (var (joint, at) in new[] { (start, new TrackPoint(i, 0)), (end, new(i, path.LengthMm)) })
            {
                if (joint != null || path.PointAt(at.AtMm) is var p && double.Hypot(p.X - middle.X, p.Y - middle.Y) > MouthReach) continue;
                joints ??= tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().ToHashSet();
                if (!joints.Contains(at)) return at;
            }
        }
        return null;
    }

    // The two ends of track that the portal joins. They stay joined while it is closed, because it only stops trains.
    private (TrackPoint A, TrackPoint B)? PortalOf(ImmutableArray<RailTrack> tracks) =>
        Rifts.FirstOrDefault(r => r.Kind == RiftKind.Twin) is { Twin: { } other } rift && EndIn(rift, tracks) is { } a && EndIn(RiftWith(other)!, tracks) is { } b ? (a, b) : null;

    private RailMap MapOf(ImmutableArray<RailTrack> tracks, ImmutableArray<RailSignal> signals, IReadOnlyList<Yard> yards) => new(tracks, signals, yards, PortalOf(tracks));

    // Trains ---------------------------------------------------------------------------------------------------------

    // Stretches of one Rift with less than this between them are one, because rounding can part them where two tracks meet.
    private const long Gap = 1_000_000;

    // Where the way of a train runs through Rifts, in micrometres from its start.
    private IReadOnlyList<(Rift Rift, long From, long To)> RiftsOn(Train t)
    {
        // Nearly every train is far from any Rift.
        bool any = false;
        if (zones.Length > 0) foreach (var leg in t.Way) any |= zones[leg.Part.Track].Length > 0;
        if (!any) return [];
        var found = new List<(Rift Rift, long From, long To)>();
        long start = 0;
        foreach (var leg in t.Way)
        {
            var (track, from, to) = leg.Part;
            var here = zones[track];
            for (int i = 0; i < here.Length; i++)
            {
                var zone = here[from < to ? i : here.Length - 1 - i];
                long low = Math.Max(zone.From, Math.Min(from, to)), high = Math.Min(zone.To, Math.Max(from, to));
                if (low >= high) continue;
                var (a, b) = from < to ? (start + (low - from) * Um, start + (high - from) * Um) : (start + (from - high) * Um, start + (from - low) * Um);
                int last = found.FindLastIndex(f => f.Rift.Id == zone.Rift);
                if (last >= 0 && a - found[last].To < Gap) found[last] = found[last] with { To = b };
                else found.Add((RiftWith(zone.Rift)!, a, b));
            }
            start += leg.Length;
        }
        return found;
    }

    // Where a train on its way must stand, because a Rift ahead has no supplies. Silent Rifts stop trains at their edge
    // and the portal in front of its mouth. Trains that have passed this place go on.
    private (long At, int Rift)? EdgeAhead(Train t)
    {
        (long At, int Rift)? edge = null;
        foreach (var (rift, from, _) in RiftsOn(t))
            if (rift.Kind == RiftKind.Silent && from > 0 && from >= t.Front && !Controlled(rift) && !(edge?.At <= from)) edge = (from, rift.Id);
        if (Map.Portal is var (a, b) && Rifts.First(r => r.Kind == RiftKind.Twin) is var twin && !Controlled(twin))
        {
            long start = 0;
            for (int i = 1; i < t.Way.Count; i++)
            {
                start += t.Way[i - 1].Length;
                if (start < t.Front || edge?.At <= start) continue;
                var (left, entered) = (Place(t.Way[i - 1].Part.Track, t.Way[i - 1].Part.ToMm), Place(t.Way[i].Part.Track, t.Way[i].Part.FromMm));
                if (left == a && entered == b || left == b && entered == a) edge = (start, twin.Id);
            }
        }
        return edge;
    }

    // Rifts that hold any part of a train.
    private IEnumerable<Rift> RiftsAround(Train t)
    {
        long front = t.Front, tail = t.Front - LengthOf(t);
        var on = RiftsOn(t);
        return on.Count == 0 ? [] : on.Where(r => r.From < front && r.To > tail).Select(r => r.Rift).Distinct();
    }

    // Goods change once on each trip, when the front of the train leaves the Rift.
    private void Transform(Train t, long before)
    {
        foreach (var (rift, _, to) in RiftsOn(t))
        {
            if (rift.Kind != RiftKind.Changing || to < before || to >= t.Front) continue;
            ref int Of(Resource r) => ref t.Cargo[(int)r];
            if (!Controlled(rift))
            {
                Of(Resource.Scrap) += Of(Resource.Coal) + Of(Resource.Iron);
                Of(Resource.Coal) = Of(Resource.Iron) = 0;
                continue;
            }
            int cold = Math.Min(Of(Resource.BlackGlass), Of(Resource.Oil));
            Of(Resource.Scrap) += Of(Resource.BlackGlass) - cold + Of(Resource.ColdLight) + Of(Resource.Skyiron);
            Of(Resource.Oil) -= cold;
            (Of(Resource.BlackGlass), Of(Resource.ColdLight), Of(Resource.Skyiron)) = (Of(Resource.Coal), cold, Of(Resource.Iron));
            Of(Resource.Coal) = Of(Resource.Iron) = 0;
        }
    }

    // Stations -------------------------------------------------------------------------------------------------------

    public static ActorKind StationOf(RiftKind kind) => kind switch
    {
        RiftKind.Swift => ActorKind.SwiftStation, RiftKind.Changing => ActorKind.ChangingStation, RiftKind.Leaden => ActorKind.LeadenStation,
        RiftKind.Silent => ActorKind.TitanWreck, _ => ActorKind.PortalStation
    };

    // Why a card cannot be played on a Rift, or null.
    public string? WhyNotOnRift(int card, int id)
    {
        if (Industry.Holds(card) is { } error) return error;
        if (RiftWith(id) is not { } rift) return NoRift(id);
        if (Industry.Hand[card - 1] != CardKind.People) return "Only a People card can control a Rift.";
        if (rift.Station != null) return "This Rift has a station already.";
        for (int i = 0; i < Tracks.Length; i++)
            if (Tracks[i].Path.Within(rift.StationX, rift.StationY, Industry.Footprint)) return $"Track {i + 1} lies where the station would stand, at {rift.StationX},{rift.StationY}.";
        return Yards.FirstOrDefault(y => y.From(rift.StationX, rift.StationY) < Industry.Footprint) is { } yard ? $"Freight yard {yard.Id} lies where the station would stand." : null;
    }

    public string? PlayCardOnRift(int card, int id)
    {
        if (WhyNotOnRift(card, id) is { } error) return error;
        var rift = RiftWith(id)!;
        int station = Industry.Found(card, StationOf(rift.Kind), rift.StationX, rift.StationY);
        // One station opens both ends of a pair.
        Rifts = [.. Rifts.Select(r => r.Id == id || r.Twin == id ? r with { Station = station } : r)];
        return null;
    }

    // Places of the player ----------------------------------------------------------------------------------------------

    // Why a place cannot be built in the middle of a cell, or null. Cells are numbered from 0 here.
    public string? WhyNotPlace(ActorKind kind, int cell)
    {
        if (Industry.Plans.FirstOrDefault(p => p.Kind == kind) is not { Steel: > 0 and var steel }) return "Choose farm, coalmine, ironmine, oilwell or steelworks.";
        if (cell < 0 || cell >= Cells.All.Length) return "There is no such cell.";
        var (x, y, empty) = Cells.All[cell];
        if (Rifts.Any(r => r.Cell == cell)) return "Nobody can work in a Rift.";
        if (!empty) return "Only an empty cell has room for a place.";
        if (Industry.Actors.FirstOrDefault(a => (a.X, a.Y) == (x, y)) is { } actor) return $"{actor.Kind.Title()} {actor.Id} stands in this cell.";
        if (Industry.Wanderer is { } w && (w.NextX, w.NextY) == (x, y)) return "The Wanderer is on its way to this cell.";
        if (kind == ActorKind.OilWell && Rifts.IsEmpty) return "Without Rifts nobody needs oil.";
        if (!Inside(x, y) || !Industry.LevelAt(x, y)) return "The land in the middle of this cell is not level enough.";
        for (int i = 0; i < Tracks.Length; i++)
            if (Tracks[i].Path.Within(x, y, Industry.Footprint)) return $"Track {i + 1} is in the way.";
        if (Yards.FirstOrDefault(s => s.From(x, y) < Industry.Footprint) is { } yard) return $"Freight yard {yard.Id} is in the way.";
        return SteelAtHand < steel ? $"This costs {steel} t of steel and your homestead has {SteelAtHand} t." : null;
    }

    public string? BuildPlace(ActorKind kind, int cell)
    {
        if (WhyNotPlace(kind, cell) is { } error) return error;
        Industry.Build(kind, Cells.All[cell].X, Cells.All[cell].Y, Industry.Plans.First(p => p.Kind == kind).Steel);
        return null;
    }

    // Engine works ---------------------------------------------------------------------------------------------------

    public string? BuildEngine(EngineKind kind) => Industry.BuildEngine(kind);
}
