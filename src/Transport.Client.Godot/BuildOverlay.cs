using Godot;
using Transport.Presentation;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;
using Transport.World;
using Resource = Transport.Simulation.Resource;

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
    // What the proposal takes or gives, shown beside the pointer with one line for each resource.
    private ImmutableArray<(Resource Kind, string Amount, bool Enough)> price = [];
    public string Price => string.Join(' ', price.Select(p => p.Amount));
    public bool Affordable => price.All(p => p.Enough);
    public void Tag(params (Resource Kind, string Amount, bool Enough)[] lines) => price = [.. lines];
    private bool valid, snapped;

    // Lines of the current blocks in world space. Projected again whenever the view moves.
    private RailMap? map;
    private ImmutableArray<Vector3> marks = [];
    public int MarksShown => marks.Length;

    // Places where the chosen tool can work.
    public void Mark(IEnumerable<(RailPose Pose, double Height)> places) => marks = [.. places.Select(p => Lift(p.Pose, p.Height))];
    // The borders of the ground of actors, in pairs of ends. A yard serves an actor if its middle stands inside, and nobody shapes
    // the land there. Only the height of the lines changes with the land.
    private (Industry Industry, long Actors, (double X, double Y)[] Ends)? flat;
    private (Relief Land, Vector3[] Ends)? borders;
    private bool bordered;
    public void Borders(Railway? railway)
    {
        bordered = railway != null;
        if (railway?.Industry is not { } industry) return;
        // The Wanderer takes its ground with it.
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
    public void Outline(Yard? shown = null, bool allowed = true) => yard = shown == null ? null : ([.. shown.Corners.Select(c => Lift(c, shown.HeightMm / 1000d))], allowed);
    public void Floors(RailMap map, IEnumerable<YardTrack> tracks) => floors = [.. tracks.Select(t => map.Along(t, 16).Select(p => Lift(p.Pose, p.HeightMm / 1000d)).ToArray())];
    // The brush that shapes land: its edge, and the ring where it still has half of its strength.
    private (Vector3[] Edge, Vector3[] Half, bool Allowed)? brush;
    public void Brush(Railway? railway, BuildPoint middle = default, int size = 0, bool allowed = true)
    {
        brush = railway == null ? null : (Ring(size / 2f), Ring(size / 2f * 0.54f), allowed);

        Vector3[] Ring(float radius) =>
            [.. Enumerable.Range(0, 65).Select(i => middle switch { var (x, y) => (X: x + radius * Math.Cos(i * Math.Tau / 64), Y: y + radius * Math.Sin(i * Math.Tau / 64)) })
                .Select(p => Lift(new(p.X, p.Y, 0), railway.Land.At(p.X, p.Y).Height))];
    }
    private Railway railway = null!;
    private ImmutableArray<(Vector3[] Line, int Color)> lines = [];
    private ImmutableArray<(Vector3 At, Vector3 Ahead, RailSignal Signal)> signals = [];
    public int ColorsShown => lines.Select(l => l.Color).Distinct().Count();

    // The guiding lines of straight and curved track, one place for every step.
    private ImmutableArray<Vector3[]> guides = [];
    public int StepsShown => guides.Sum(g => g.Length - 1);
    public void Guide(IEnumerable<IEnumerable<(RailPose Pose, double Height)>> along) => guides = [.. along.Select(l => l.Select(p => Lift(p.Pose, p.Height)).ToArray())];

    // Start is null when there is nothing to point at yet.
    public void ShowProposal(Camera3D view, Railway railway, (RailPose Pose, double Height)? from, BuiltTrack? candidate,
        Vector2 mouse, bool allowed, bool attached)
    {
        ShowTracks(view, railway, from, candidate is { } track ? [track] : [], mouse, allowed, attached);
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

    // Below and to the right of the pointer, where it hides neither the new track nor its end.
    private void DrawPrice()
    {
        if (price.IsEmpty) return;
        var font = ThemeDB.FallbackFont;
        const int row = 28, size = 20;
        float wide = 46 + price.Max(p => font.GetStringSize(p.Amount, HorizontalAlignment.Left, -1, size).X);
        var corner = cursor + new Vector2(22, 20);
        var box = Ui.Box(Ui.Panel, 0, 0);
        DrawStyleBox(box, new(corner, new(wide, row * price.Length + 8)));
        for (int i = 0; i < price.Length; i++)
        {
            var at = corner + new Vector2(20, 4 + row * (i + 0.5f));
            Pictures.Draw(this, Pictures.Of(price[i].Kind), at, 22, Ui.Panel);
            DrawString(font, at + new Vector2(17, 7), price[i].Amount, HorizontalAlignment.Left, -1, size, price[i].Enough ? Ui.Text : Ui.Refused);
        }
    }

    private static Vector3 Lift(RailPose p, double height) => new((float)p.X, (float)height + 0.55f, (float)p.Y);

    private void Trace(Railway railway)
    {
        map = railway.Map;
        int[] colors = Colors(railway);
        lines = [.. map.Pieces.Select(p => (Line(Scenery.Of(railway.Tracks[p.Track]), p.FromMm, p.ToMm), colors[p.Block]))];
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

    // Straights need only their ends, however long they are.
    private static Vector3[] Line(BuiltTrack track, long from, long to)
    {
        var points = new List<Vector3>();
        long before = 0;
        foreach (var span in track.Path.Spans)
        {
            long start = before;
            long first = Math.Max(from - before, 0), last = Math.Min(to - before, span.LengthMm);
            before += span.LengthMm;
            if (first >= last) continue;
            long steps = span.Curvature == 0 ? 1 : Math.Clamp((last - first) / 2000 + 1, 1, 4096);
            for (long i = points.Count == 0 ? 0 : 1; i <= steps; i++)
            {
                long at = first + (last - first) * i / steps;
                points.Add(Lift(span.At(at), track.Height(start + at)));
            }
        }
        return [.. points];
    }

    public override void _Draw()
    {
        if (camera == null) return;
        var drawn = lines.Select(l => (Points: l.Line.Select(p => camera.UnprojectPosition(p)).ToArray(), l.Color)).ToArray();
        // All outlines first, so that none covers the color of a joined track.
        foreach (var (points, _) in drawn) DrawPolyline(points, Ink, 7, true);
        foreach (var (points, color) in drawn) DrawPolyline(points, BlockColors[color], 4, true);
        foreach (var (at, ahead, signal) in signals)
        {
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
            DrawColoredPolygon([centre + along * 7, centre - along * 4 + across * 5, centre - along * 4 - across * 5], Light(signal, forward));
        }

        Color Light(RailSignal signal, bool forward) => railway.IsGreen(signal, forward) ? Ui.Allowed : Ui.Refused;

        if (bordered && borders is { Ends.Length: > 0 } around)
        {
            Vector2[] ends = [.. around.Ends.Select(p => camera.UnprojectPosition(p))];
            DrawMultiline(ends, Ink, 5, true);
            DrawMultiline(ends, Joined, 2, true);
        }
        foreach (var place in marks)
        {
            var centre = camera.UnprojectPosition(place);
            DrawArc(centre, 13, 0, Mathf.Tau, 32, Ink, 6, true);
            DrawArc(centre, 13, 0, Mathf.Tau, 32, Joined, 3, true);
        }
        if (yard is var (corners, allowed))
        {
            Vector2[] points = [.. corners.Append(corners[0]).Select(p => camera.UnprojectPosition(p))];
            DrawPolyline(points, Ink, 6, true);
            DrawPolyline(points, allowed ? Joined : Ui.Refused, 3, true);
        }
        if (brush is var (edge, half, fine))
        {
            var tint = fine ? Ui.Allowed : Ui.Refused;
            Vector2[] outer = [.. edge.Select(p => camera.UnprojectPosition(p))], inner = [.. half.Select(p => camera.UnprojectPosition(p))];
            DrawPolyline(inner, new(tint, 0.6f), 2, true);
            DrawPolyline(outer, Ink, 6, true);
            DrawPolyline(outer, tint, 3, true);
            DrawPrice();
        }
        // The loading floor with a bar where the front of a train stops at either end.
        foreach (var floor in floors)
        {
            Vector2[] points = [.. floor.Select(p => camera.UnprojectPosition(p))];
            DrawPolyline(points, Ink, 15, true);
            DrawPolyline(points, Floor, 11, true);
            foreach (var (tip, next) in new[] { (points[0], points[1]), (points[^1], points[^2]) })
            {
                var across = (tip - next).Normalized().Orthogonal() * 12;
                DrawLine(tip - across * 1.15f, tip + across * 1.15f, Ink, 9, true);
                DrawLine(tip - across, tip + across, Floor, 4, true);
            }
        }
        foreach (var guide in guides)
        {
            var points = guide.Select(p => camera.UnprojectPosition(p)).ToArray();
            // Steps too close to tell apart are left out.
            int every = Mathf.Max(1, Mathf.CeilToInt(9 * (points.Length - 1) / Mathf.Max(1, points[0].DistanceTo(points[^1]))));
            for (int i = 0; i < points.Length; i++)
            {
                if (i % every != 0 && i != points.Length - 1) continue;
                float size = i == points.Length - 1 ? 6 : 3;
                DrawCircle(points[i], size + 2, Ink, true, -1, true);
                DrawCircle(points[i], size, Joined, true, -1, true);
            }
        }
        if (start is not { } anchor) return;
        var line = valid ? Ui.Allowed : Ui.Refused;
        var origin = camera.UnprojectPosition(Lift(anchor.Pose, anchor.Height));
        var end = cursor;
        foreach (var candidate in paths)
        {
            var points = Line(candidate, 0, candidate.Path.LengthMm).Select(p => camera.UnprojectPosition(p)).ToArray();
            DrawPolyline(points, Ink, 9, true);
            DrawPolyline(points, line, 5, true);
            end = points[^1];
        }
        if (paths.IsEmpty && !valid) DrawDashedLine(origin, end, line, 3, 7);
        DrawCircle(origin, 9, Ink);
        DrawCircle(origin, 6, snapped ? Joined : line);
        if (snapped) DrawArc(origin, 12, 0, Mathf.Tau, 32, Ink, 2, true);
        if (!paths.IsEmpty || !valid)
        {
            DrawCircle(end, 8, Ink);
            DrawCircle(end, 5, line);
        }
        DrawPrice();
    }
}
