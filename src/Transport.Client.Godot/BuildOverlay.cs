using Godot;
using Transport.Presentation;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;
using Transport.World;

// A screen-space guide remains visible over trees. Only the simulation approves placement.
public partial class BuildOverlay : Node2D
{
    // Free of the green and red that mark a proposal. Neighbouring blocks never share a color while one is left.
    private static readonly Color[] BlockColors =
        [new("ffda66"), new("5aa9ff"), new("ff7ad9"), new("ff9a3c"), new("b48cff"), new("f4f4f4"), new("46d6ee")];
    private static readonly Color Ink = new("112536"), Joined = new("ffce56"), Floor = new("f2ead8");

    private Camera3D camera = null!;
    private (RailPose Pose, double Height)? start;
    private ImmutableArray<BuiltTrack> paths = [];
    public int Proposed => paths.Length;
    private Vector2 cursor;
    // What the proposal takes or gives, shown beside the pointer in a line of its own.
    private ImmutableArray<(string Amount, bool Enough)> price = [];
    public string Price => string.Join(' ', price.Select(p => p.Amount));
    public bool Affordable => price.All(p => p.Enough);
    public void Tag(params (string Energy, bool Enough)[] lines) => price = [.. lines];
    private bool valid, snapped;
    // How far above the land the end at the pointer lies, beside the pointer.
    private string raised = "";
    public string Raised => raised;
    public void Raise(string text) => raised = text;

    // How steep new track is, in percent, and how far it climbs from its start or falls. Null hides it. Uneven means several
    // tracks one after another, of which the steepest counts.
    private (double Percent, long ClimbMm, bool Uneven)? slope;
    public void Slope(double percent, long climbMm, bool uneven = false) => slope = (percent, climbMm, uneven);
    // Track that climbs less than this many percent counts as level.
    public const double Level = 0.5;
    // From yellow to deep orange at the steepest climb that is allowed. Red stays for what cannot be built.
    private static readonly Color Gentle = new("ffe45c"), Steep = new("e8590c");
    private Color Steepness(double percent) => percent < Level ? Ui.Allowed :
        Gentle.Lerp(Steep, (float)Math.Clamp((percent - Level) / Math.Max(0.1, railway.Rules.MaxSlope - Level), 0, 1));

    // Lines of the current blocks in world space. Projected again whenever the view moves.
    private RailMap? map;
    private ImmutableArray<Vector3> marks = [];
    public int MarksShown => marks.Length;

    // Forgets everything that a tool showed. The lines of the ground and the range of the city are only hidden, because finding them takes long.
    public void Clear()
    {
        (marks, guides, floors, price, raised, slope, yard, brush) = ([], [], [], [], "", null, null, null);
        bordered = reaching = false;
    }

    // Places where the chosen tool can work.
    public void Mark(IEnumerable<(RailPose Pose, double Height)> places) => marks = [.. places.Select(p => Lift(p.Pose, p.Height))];
    // The borders of the ground of actors, in pairs of ends. A yard serves an actor if its middle stands inside, and nobody shapes
    // the land there. Only the height of the lines changes with the land.
    private (Industry Industry, long Actors, (double X, double Y)[] Ends)? flat;
    private (Relief Land, Vector3[] Ends)? borders;
    private bool bordered;
    public void Borders(Railway railway)
    {
        bordered = true;
        var industry = railway.Industry;
        long actors = industry.Actors.Sum(a => a.Id * 1_000_003L + a.X * 31L + a.Y);
        if (flat is not { } known || known.Industry != industry || known.Actors != actors)
        {
            flat = known = (industry, actors, [.. industry.Actors.SelectMany(a => industry.GroundOf(a).Border()).SelectMany(l => new[] { l.From, l.To })]);
            borders = null;
        }
        if (borders?.Land == railway.Land) return;
        Vector3 On((double X, double Y) p) => new((float)p.X, (float)railway.Land.At(p.X, p.Y).Height + 0.5f, (float)p.Y);
        borders = (railway.Land, [.. known.Ends.Select(On)]);
    }
    // The outline of a yard that is being placed or pointed at, and the tracks where trains could stop once it or new track is built.
    private (Vector3[] Corners, bool Allowed)? yard;
    private ImmutableArray<Vector3[]> floors = [];
    public int FloorsShown => floors.Length;
    public void Outline(Yard? shown, bool allowed = true) => yard = shown == null ? null : ([.. shown.Corners.Select(c => Lift(c, shown.HeightMm / 1000d))], allowed);
    public void Floors(RailMap map, IEnumerable<YardTrack> tracks) => floors = [.. tracks.Select(t => map.Along(t, 16).Select(p => Lift(p.Pose, p.HeightMm / 1000d)).ToArray())];
    // The brush that shapes land: its edge, and the ring where it still has half of its strength.
    private (Vector3[] Edge, Vector3[] Half, bool Allowed)? brush;
    public void Brush(Railway railway, BuildPoint middle, int size, bool allowed)
    {
        brush = (Ring(size / 2f), Ring(size / 2f * 0.54f), allowed);

        Vector3[] Ring(float radius) =>
            [.. Enumerable.Range(0, 65).Select(i => (middle.X, middle.Y) switch { var (x, y) => (X: x + radius * Math.Cos(i * Math.Tau / 64), Y: y + radius * Math.Sin(i * Math.Tau / 64)) })
                .Select(p => Lift(new(p.X, p.Y, 0), railway.Land.At(p.X, p.Y).Height))];
    }
    // How far from its middle the city takes goods out of storages.
    private Vector3[] reach = [];
    private bool reaching;
    private (Relief? Land, int Range) reached;
    public void Reach(Railway railway)
    {
        reaching = railway.Industry.CityPlace != null;
        if (railway.Industry.CityPlace is not { } city || reached == (railway.Land, railway.StorageRange)) return;
        reached = (railway.Land, railway.StorageRange);
        reach = [.. Enumerable.Range(0, 181).Select(i => (X: city.X + railway.StorageRange * Math.Cos(i * Math.Tau / 180), Y: city.Y + railway.StorageRange * Math.Sin(i * Math.Tau / 180)))
            .Select(p => Lift(new(p.X, p.Y, 0), railway.Land.At(p.X, p.Y).Height))];
    }

    // The lines of blocks lie in the picture of the world, because trains cover them. Everything else lies over it.
    private readonly ArrayMesh laid = new();
    public override void _Ready()
    {
        var under = global::Ink.Lines(laid);
        under.Visible = Visible;
        AddChild(under);
        VisibilityChanged += () => under.Visible = Visible;
    }

    private Railway railway = null!;
    private ImmutableArray<(Vector3[] Line, int Color, bool Forward, bool Backward)> lines = [];
    private ImmutableArray<(Vector3 At, Vector3 Ahead, RailSignal Signal)> signals = [];
    public int ColorsShown => lines.Select(l => l.Color).Distinct().Count();

    // The guiding lines of straight and curved track, one place for every step.
    private ImmutableArray<Vector3[]> guides = [];
    public int StepsShown => guides.Sum(g => g.Length - 1);
    public void Guide(IEnumerable<IEnumerable<(RailPose Pose, double Height)>> along) => guides = [.. along.Select(l => l.Select(p => Lift(p.Pose, p.Height)).ToArray())];

    // Start is null when there is nothing to point at yet.
    public void ShowProposal(Camera3D view, Railway railway, (RailPose Pose, double Height)? from, ImmutableArray<BuiltTrack>? candidate,
        Vector2 mouse, bool allowed, bool attached)
    {
        ShowTracks(view, railway, from, candidate ?? [], mouse, allowed, attached);
    }

    // The same with several tracks, for example those a stretch would be removed from. The pointer is at the end of the last one.
    public void ShowTracks(Camera3D view, Railway railway, (RailPose Pose, double Height)? from, ImmutableArray<BuiltTrack> candidates,
        Vector2 mouse, bool allowed, bool attached)
    {
        camera = view;
        this.railway = railway;
        (start, paths, cursor, valid, snapped) = (from, candidates, mouse, allowed, attached);
        if (!ReferenceEquals(map, railway.Map)) Trace(railway);
        Show();
        QueueRedraw();
    }

    // Below and to the right of the pointer, where it hides neither the new track nor its end. The slope comes first and the height above the land second.
    private void DrawPrice()
    {
        if (price.IsEmpty && slope == null && raised == "") return;
        var font = ThemeDB.FallbackFont;
        const int row = 28, size = 20;
        string climb = slope is not var (percent, mm, uneven) ? "" : percent < Level ? "Level" :
            uneven ? FormattableString.Invariant($"Up to {percent:F1}%, ends {Math.Abs(mm) / 1000.0:F1} m {(mm < 0 ? "lower" : "higher")}") :
            FormattableString.Invariant($"{percent:F1}% {(mm < 0 ? "down, falls" : "up, climbs")} {Math.Abs(mm) / 1000.0:F1} m");
        int height = slope == null ? 0 : 1, first = height + (raised == "" ? 0 : 1);
        float wide = 46 + price.Select(p => p.Amount).Append(climb).Append(raised).Max(t => font.GetStringSize(t, HorizontalAlignment.Left, -1, size).X);
        var corner = cursor + new Vector2(22, 20);
        var box = Ui.Box(Ui.Panel, 0, 0);
        DrawStyleBox(box, new(corner, new(wide, row * (price.Length + first) + 8)));
        if (slope is { } now)
        {
            var tint = now.Percent > railway.Rules.MaxSlope ? Ui.Refused : now.Percent < Level ? Ui.Text : Steepness(now.Percent);
            var at = corner + new Vector2(20, 4 + row * 0.5f);
            float lift = now.Percent < Level ? 0 : now.ClimbMm < 0 ? -5 : 5;
            DrawLine(at + new Vector2(-9, lift), at + new Vector2(9, -lift), tint, 4, true);
            DrawString(font, at + new Vector2(17, 7), climb, HorizontalAlignment.Left, -1, size, tint);
        }
        if (raised != "") DrawString(font, corner + new Vector2(37, 4 + row * (height + 0.5f) + 7), raised, HorizontalAlignment.Left, -1, size, Ui.Text);
        for (int i = 0; i < price.Length; i++)
        {
            var at = corner + new Vector2(20, 4 + row * (first + i + 0.5f));
            Pictures.Draw(this, Picture.Energy, at, 22, Ui.Panel);
            DrawString(font, at + new Vector2(17, 7), price[i].Amount, HorizontalAlignment.Left, -1, size, price[i].Enough ? Ui.Text : Ui.Refused);
        }
    }

    private static Vector3 Lift(RailPose p, double height) => new((float)p.X, (float)height + 0.55f, (float)p.Y);

    private void Trace(Railway railway)
    {
        map = railway.Map;
        int[] colors = Colors(railway);
        // Pieces of one track that look the same are one line, so that chevrons run on evenly.
        var runs = new List<(TrackPiece Piece, (bool Forward, bool Backward) Way)>();
        foreach (var (piece, way) in map.Pieces.Zip(map.Ways))
        {
            if (runs.Count > 0 && runs[^1] is var last && last.Piece.Track == piece.Track && last.Piece.Block == piece.Block && last.Way == way)
                runs[^1] = (last.Piece with { ToMm = piece.ToMm }, way);
            else runs.Add((piece, way));
        }
        lines = [.. runs.Select(r => (Line(railway.Tracks[r.Piece.Track], r.Piece.FromMm, r.Piece.ToMm), colors[r.Piece.Block], r.Way.Forward, r.Way.Backward))];
        signals = [.. railway.Signals.Select(s =>
        {
            var pose = railway.PoseAt(s.At);
            double height = railway.HeightMm(s.At) / 1000d;
            return (Lift(pose, height), Lift(new(pose.X + Math.Cos(pose.Angle), pose.Y + Math.Sin(pose.Angle), 0), height), s);
        })];
    }

    // Each block takes the color of its number, or the next one that no neighbour behind a signal uses.
    private static int[] Colors(Railway railway)
    {
        var map = railway.Map;
        var beside = Enumerable.Range(0, map.BlockCount).Select(_ => new HashSet<int>()).ToArray();
        var at = railway.Signals.Select(s => s.At).ToHashSet();
        var last = new Dictionary<TrackPoint, int>();
        foreach (var piece in map.Pieces)
            foreach (long mm in new[] { piece.FromMm, piece.ToMm })
            {
                var point = new TrackPoint(piece.Track, mm);
                if (!at.Contains(point)) continue;
                if (last.TryGetValue(point, out int other) && other != piece.Block)
                {
                    beside[other].Add(piece.Block);
                    beside[piece.Block].Add(other);
                }
                last[point] = piece.Block;
            }
        var colors = new int[map.BlockCount];
        for (int block = 0; block < colors.Length; block++)
        {
            var taken = beside[block].Where(b => b < block).Select(b => colors[b]).ToHashSet();
            colors[block] = Enumerable.Range(block, BlockColors.Length).Select(c => c % BlockColors.Length)
                .Where(c => !taken.Contains(c)).DefaultIfEmpty(block % BlockColors.Length).First();
        }
        return colors;
    }

    internal static Vector3[] Line(RailTrack track, long from, long to, int stepMm = 2000) =>
        Line(track.Path, at => track.HeightMm(at) / 1000d, [.. track.Bends.Select(b => b.AtMm)], from, to, stepMm);

    // Straights need only their ends and the places where the slope changes, however long they are.
    private static Vector3[] Line(RailPath path, Func<long, double> height, long[] bends, long from, long to, int stepMm = 2000)
    {
        var points = new List<Vector3>();
        long before = 0;
        foreach (var span in path.Spans)
        {
            long start = before;
            long first = Math.Max(from - before, 0), last = Math.Min(to - before, span.LengthMm);
            before += span.LengthMm;
            if (first >= last) continue;
            long steps = span.Curvature == 0 ? 1 : Math.Clamp((last - first) / stepMm + 1, 1, 4096);
            var places = Enumerable.Range(0, (int)steps + 1).Select(i => first + (last - first) * i / steps);
            if (bends.Length > 0) places = places.Concat(bends.Select(b => b - start).Where(b => b > first && b < last)).Distinct().Order();
            foreach (long at in places.Skip(points.Count == 0 ? 0 : 1)) points.Add(Lift(span.At(at), height(start + at)));
        }
        return [.. points];
    }

    // A line as it is on the screen. With perspective the part behind the camera is cut off, and nothing may be left.
    private Vector2[] Flat(IReadOnlyList<Vector3> line)
    {
        if (camera.Projection == Camera3D.ProjectionType.Orthogonal) return [.. line.Select(p => camera.UnprojectPosition(p))];
        var (at, way, close) = (camera.GlobalPosition, -camera.GlobalBasis.Z, camera.Near * 1.01f);
        float Depth(Vector3 p) => (p - at).Dot(way) - close;
        var points = new List<Vector2>();
        for (int i = 0; i < line.Count; i++)
        {
            float here = Depth(line[i]), before = i == 0 ? here : Depth(line[i - 1]);
            if (here < 0 != before < 0) points.Add(camera.UnprojectPosition(line[i - 1].Lerp(line[i], before / (before - here))));
            if (here >= 0) points.Add(camera.UnprojectPosition(line[i]));
        }
        return points.Count < 2 ? [] : [.. points];
    }

    private bool Behind(Vector3 place) => camera.Projection != Camera3D.ProjectionType.Orthogonal && camera.IsPositionBehind(place);

    public override void _Draw()
    {
        if (camera == null) return;
        // Chevrons point where trains may go. Track that no train can pass has a thin line, and one without room for chevrons a wider one.
        var chevrons = new Chevrons();
        var view = GetViewportRect();
        foreach (var (track, color, forward, backward) in lines)
        {
            var points = Flat(track);
            if (points.Length < 2) continue;
            bool passable = forward || backward;
            if (!passable || !chevrons.Add(points, forward, backward, view, Ink, BlockColors[color])) chevrons.Plain(points, passable ? 4 : 2, view, Ink, BlockColors[color]);
        }
        chevrons.Fill(laid, view.Size);
        foreach (var (at, ahead, signal) in signals)
        {
            if (Behind(at) || Behind(ahead)) continue;
            var centre = camera.UnprojectPosition(at);
            DrawCircle(centre, 9, Ink);
            var along = (camera.UnprojectPosition(ahead) - centre).Normalized();
            if (signal.Way == SignalWay.Both)
            {
                // Each half shows the light for trains that head that way.
                DrawArc(centre, 3.5f, along.Angle() - Mathf.Pi / 2, along.Angle() + Mathf.Pi / 2, 12, Light(signal, true), 6);
                DrawArc(centre, 3.5f, along.Angle() + Mathf.Pi / 2, along.Angle() + Mathf.Pi * 3 / 2, 12, Light(signal, false), 6);
                continue;
            }
            bool forward = signal.Way == SignalWay.Forward;
            if (!forward) along = -along;
            var across = along.Orthogonal();
            // A path signal is a diamond with a bar on the side that it faces. One-way ones have a second bar.
            if (signal.IsPath)
            {
                var light = Light(signal, forward);
                DrawColoredPolygon([centre + along * 7, centre + across * 4.5f, centre - along * 4, centre - across * 4.5f], light);
                DrawLine(centre - along * 7 - across * 5, centre - along * 7 + across * 5, light, 2.5f);
                if (signal.Kind == SignalKind.OneWayPath) DrawLine(centre - along * 11 - across * 5, centre - along * 11 + across * 5, light, 2.5f);
                continue;
            }
            DrawColoredPolygon([centre + along * 7, centre - along * 4 + across * 5, centre - along * 4 - across * 5], Light(signal, forward));
        }

        Color Light(RailSignal signal, bool forward) => railway.IsGreen(signal, forward) ? Ui.Allowed : Ui.Refused;

        if (bordered && borders is { Ends.Length: > 0 } around)
        {
            Vector2[] ends = [.. around.Ends.Chunk(2).SelectMany(Flat)];
            if (ends.Length > 0)
            {
                DrawMultiline(ends, Ink, 5, true);
                DrawMultiline(ends, Joined, 2, true);
            }
        }
        if (reaching && Flat(reach) is { Length: > 1 } ring)
        {
            DrawPolyline(ring, Ink, 6, true);
            DrawPolyline(ring, Floor, 3, true);
        }
        foreach (var place in marks)
        {
            if (Behind(place)) continue;
            var centre = camera.UnprojectPosition(place);
            DrawArc(centre, 13, 0, Mathf.Tau, 32, Ink, 6, true);
            DrawArc(centre, 13, 0, Mathf.Tau, 32, Joined, 3, true);
        }
        if (yard is var (corners, allowed) && Flat([.. corners, corners[0]]) is { Length: > 1 } fence)
        {
            DrawPolyline(fence, Ink, 6, true);
            DrawPolyline(fence, allowed ? Joined : Ui.Refused, 3, true);
        }
        if (brush is var (edge, half, fine))
        {
            var tint = fine ? Ui.Allowed : Ui.Refused;
            Vector2[] outer = Flat(edge), inner = Flat(half);
            if (inner.Length > 1) DrawPolyline(inner, new(tint, 0.6f), 2, true);
            if (outer.Length > 1)
            {
                DrawPolyline(outer, Ink, 6, true);
                DrawPolyline(outer, tint, 3, true);
            }
            DrawPrice();
        }
        // The loading floor with a bar where the front of a train stops at either end.
        foreach (var floor in floors)
        {
            var along = Flat(floor);
            if (along.Length < 2) continue;
            DrawPolyline(along, Ink, 15, true);
            DrawPolyline(along, Floor, 11, true);
            foreach (var (tip, next) in new[] { (along[0], along[1]), (along[^1], along[^2]) })
            {
                var across = (tip - next).Normalized().Orthogonal() * 12;
                DrawLine(tip - across * 1.15f, tip + across * 1.15f, Ink, 9, true);
                DrawLine(tip - across, tip + across, Floor, 4, true);
            }
        }
        foreach (var guide in guides)
        {
            var steps = Flat(guide);
            if (steps.Length < 2) continue;
            // Steps too close to tell apart are left out.
            int every = Mathf.Max(1, Mathf.CeilToInt(9 * (steps.Length - 1) / Mathf.Max(1, steps[0].DistanceTo(steps[^1]))));
            for (int i = 0; i < steps.Length; i++)
            {
                if (i % every != 0 && i != steps.Length - 1) continue;
                float size = i == steps.Length - 1 ? 6 : 3;
                DrawCircle(steps[i], size + 2, Ink, true, -1, true);
                DrawCircle(steps[i], size, Joined, true, -1, true);
            }
        }
        if (start is not { } anchor) return;
        var line = valid ? Ui.Allowed : Ui.Refused;
        bool gone = Behind(Lift(anchor.Pose, anchor.Height));
        var origin = camera.UnprojectPosition(Lift(anchor.Pose, anchor.Height));
        var end = cursor;
        foreach (var candidate in paths)
        {
            long[] bends = [.. candidate.Bends.Select(b => b.AtMm)];
            var laid = Flat(Line(candidate.Path, candidate.Height, bends, 0, candidate.Path.LengthMm));
            if (laid.Length < 2) continue;
            DrawPolyline(laid, Ink, 9, true);
            if (!valid || bends.Length == 0) DrawPolyline(laid, valid ? Steepness(Math.Abs(candidate.SlopeAt(0)) * 100) : line, 5, true);
            else foreach (var (from, to) in bends.Prepend(0).Zip(bends.Append(candidate.Path.LengthMm)))
            {
                // Every slope has its own color.
                var part = Flat(Line(candidate.Path, candidate.Height, [], from, to));
                if (part.Length > 1) DrawPolyline(part, Steepness(Math.Abs(candidate.SlopeAt((from + to) / 2)) * 100), 5, true);
            }
            end = laid[^1];
        }
        if (paths.IsEmpty && !valid && !gone) DrawDashedLine(origin, end, line, 3, 7);
        if (!gone)
        {
            DrawCircle(origin, 9, Ink);
            DrawCircle(origin, 6, snapped ? Joined : line);
        }
        if (snapped && !gone) DrawArc(origin, 12, 0, Mathf.Tau, 32, Ink, 2, true);
        if (!paths.IsEmpty || !valid)
        {
            DrawCircle(end, 8, Ink);
            DrawCircle(end, 5, line);
        }
        DrawPrice();
    }
}
