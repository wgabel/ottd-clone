using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Draws the railway as a simple picture over the plain land of the plan view. Reads the game and holds only lines. Names and
// clicks are the same as in the usual view, but nothing can be built.
internal partial class PlanView : Node2D
{
    private const int CurveStepMm = 8000, Letters = 19;
    // Metres between the points of a train.
    private const long TrainStepMm = 6000;
    private Camera3D camera = null!;
    private Railway railway = null!;
    private ImmutableArray<TrainView> trains = [];
    private TrainModels models = null!;
    private Inspector chosen = null!;
    private double fraction;
    private bool rails;

    // Made again only when the track or the trains have changed.
    private RailMap? map;
    private (Vector3[] Line, Rect2 Bounds)[] tracks = [];
    private readonly List<Vector3[]> claims = [];

    public void Display(Camera3D camera, Railway railway, ImmutableArray<TrainView> trains, double fraction, bool rails, TrainModels models, Inspector chosen)
    {
        if (!ReferenceEquals(map, railway.Map))
        {
            map = railway.Map;
            tracks = [.. railway.Tracks.Select(t => BuildOverlay.Line(Scenery.Of(t), 0, t.Path.LengthMm, CurveStepMm)).Where(l => l.Length > 1).Select(l => (l, Around(l)))];
            this.trains = [];
            claims.Clear();
        }
        if (this.trains != trains)
        {
            claims.Clear();
            foreach (var t in trains) if (Claim(railway, t.Id) is { Length: > 1 } line) claims.Add(line);
        }
        (this.camera, this.railway, this.trains, this.fraction, this.rails, this.models, this.chosen) = (camera, railway, trains, fraction, rails, models, chosen);
        QueueRedraw();
    }

    private static Rect2 Around(Vector3[] line)
    {
        var bounds = new Rect2(line[0].X, line[0].Z, 0, 0);
        foreach (var p in line) bounds = bounds.Expand(new(p.X, p.Z));
        return bounds;
    }

    // One line through all track that a train has claimed ahead.
    private static Vector3[] Claim(Railway railway, int id)
    {
        var points = new List<Vector3>();
        foreach (var leg in railway.ClaimedAhead(id))
        {
            var line = BuildOverlay.Line(Scenery.Of(railway.Tracks[leg.Track]), Math.Min(leg.FromMm, leg.ToMm), Math.Max(leg.FromMm, leg.ToMm), CurveStepMm);
            if (leg.FromMm > leg.ToMm) Array.Reverse(line);
            points.AddRange(points.Count == 0 ? line : line.Skip(1));
        }
        return [.. points];
    }

    public override void _Draw()
    {
        if (camera == null) return;
        var size = GetViewportRect().Size;
        // Pixels for every metre. The camera has no perspective here, so one rule places everything.
        float metre = size.Y / camera.Size;
        Vector3 right = camera.Basis.X, up = camera.Basis.Y, eye = camera.Position;
        Vector2 On(Vector3 p) => size / 2 + new Vector2((p - eye).Dot(right), -(p - eye).Dot(up)) * metre;
        Vector2[] Flat(IReadOnlyList<Vector3> line)
        {
            var flat = new Vector2[line.Count];
            for (int i = 0; i < flat.Length; i++) flat[i] = On(line[i]);
            return flat;
        }
        var screen = new Rect2(Vector2.Zero, size).Grow(80);
        bool Seen(Vector2 p) => screen.HasPoint(p);
        bool close = camera.Size < Places.Narrow;
        // Words lie over everything else, so that no track runs through them. Where two would overlap, only the first shows: places come
        // before yards and yards before depots.
        float body = Math.Max(6, 5.5f * metre);
        var words = new List<(int Order, Vector2 Top, string Text, float Strength)>();

        if (rails) DrawYards();
        if (rails)
        {
            // The part of the world in the picture, with room for land above and below the plain while the camera swings.
            float half = (size.X + size.Y) / metre, far = eye.Y / camera.Basis.Z.Y, x = eye.X - camera.Basis.Z.X * far, y = eye.Z - camera.Basis.Z.Z * far, wide = Math.Clamp(2.2f * metre, 1.5f, 4);
            var window = new Rect2(x - half, y - half, 2 * half, 2 * half);
            foreach (var (line, bounds) in tracks) if (window.Intersects(bounds, true)) DrawPolyline(Flat(line), PlanColors.Rail, wide, true);
        }
        DrawPlaces();
        if (rails) DrawRailway();
        var written = new List<Rect2>();
        foreach (var (_, top, text, strength) in words.OrderBy(w => w.Order)) Write(top, text, strength);

        void DrawRailway()
        {
            foreach (var line in claims) DrawPolyline(Flat(line), new(PlanColors.Claim, 0.75f), Math.Max(3.5f, 5 * metre), true);
            DrawDepots();
            DrawSignals();
            DrawTrains();
        }

        // A shape with smooth edges.
        void Fill(Vector2[] corners, Color color)
        {
            DrawColoredPolygon(corners, color);
            DrawPolyline([.. corners, corners[0]], color, 1, true);
        }

        void DrawYards()
        {
            foreach (var yard in railway.Yards)
            {
                Vector2[] corners = [.. yard.Corners.Select(c => On(new((float)c.X, yard.HeightMm / 1000f, (float)c.Y)))];
                if (!corners.Any(Seen)) continue;
                float faded = chosen.PicksDepot ? 0.3f : 1;
                Fill(corners, new(PlanColors.Floor, faded));
                if (Edge(chosen.PicksYards, yard.Id == chosen.Yard) is { } edge) DrawPolyline([.. corners, corners[0]], edge, 2.5f, true);
                words.Add((1, new(corners.Average(c => c.X), corners.Max(c => c.Y) + 4), Places.NameOf(railway, yard, close), faded));
            }
        }

        void DrawPlaces()
        {
            foreach (var a in railway.Industry.Actors)
            {
                var at = On(new(a.X, (float)railway.Natural.At(a.X, a.Y).Height, a.Y));
                float radius = Math.Max(7, 26 * metre);
                if (!screen.Grow(radius).HasPoint(at)) continue;
                bool open = a.Id == chosen.Actor;
                DrawCircle(at, radius, new(PlanColors.Soft, 0.35f), true, -1, true);
                if (open) DrawArc(at, radius, 0, Mathf.Tau, 48, PlanColors.Ink, 2.5f, true);
                words.Add((0, at + new Vector2(0, radius + 2), Places.NameOf(railway, a, close || open), 1));
            }
        }

        void DrawDepots()
        {
            foreach (var (id, middle, along) in models.Depots)
            {
                var at = On(middle);
                if (!Seen(at)) continue;
                var way = On(middle + along) - at;
                if (way.Length() < 7) way = way.Normalized() * 7;
                var side = way.Orthogonal().Normalized() * Math.Max(5, 4 * metre);
                Vector2[] corners = [at + way + side, at + way - side, at - way - side, at - way + side];
                float faded = chosen.PicksYards ? 0.3f : 1;
                Fill(corners, new(PlanColors.Floor, faded));
                DrawPolyline([.. corners, corners[0]], Edge(chosen.PicksDepot, id == chosen.Depot) ?? new(PlanColors.Rail, faded), 2, true);
                words.Add((2, new(at.X, corners.Max(c => c.Y) + 2), $"D{id}", faded));
            }
        }

        // What the player can choose now has a blue edge, and what is open a dark one.
        static Color? Edge(bool wanted, bool open) => wanted ? PlanColors.Claim : open ? PlanColors.Ink : null;

        void DrawSignals()
        {
            // Beside a train on the same track, never below it.
            float r = Math.Clamp(7 * metre, 4, 9), aside = Math.Max(r * 1.9f, body / 2 + r * 1.4f + 2);
            foreach (var signal in railway.Signals)
            {
                var pose = railway.PoseAt(signal.At);
                float height = railway.HeightMm(signal.At) / 1000f;
                var at = On(new((float)pose.X, height, (float)pose.Y));
                if (!Seen(at)) continue;
                var ahead = (On(new((float)(pose.X + Math.Cos(pose.Angle)), height, (float)(pose.Y + Math.Sin(pose.Angle)))) - at).Normalized();
                if (signal.Way != SignalWay.Backward) Board(ahead, railway.IsGreen(signal, true));
                if (signal.Way != SignalWay.Forward) Board(-ahead, railway.IsGreen(signal, false));

                // On the right of the track for trains that it lets pass, pointing their way.
                void Board(Vector2 way, bool go)
                {
                    var side = new Vector2(-way.Y, way.X);
                    var middle = at + side * aside;
                    DrawLine(at, middle, PlanColors.Ink, 1.5f, true);
                    Vector2[] shape = signal.IsPath ? [middle + way * r * 1.35f, middle + side * r * 1.35f, middle - way * r * 1.35f, middle - side * r * 1.35f] :
                        [middle + way * r * 1.2f, middle + way.Rotated(2.4f) * r * 1.2f, middle + way.Rotated(-2.4f) * r * 1.2f];
                    DrawColoredPolygon(shape, go ? PlanColors.Go : PlanColors.Stop);
                    DrawPolyline([.. shape, shape[0]], PlanColors.Ink, 1.2f, true);
                }
            }
        }

        void DrawTrains()
        {
            float wide = body;
            var names = new List<(Vector2 At, string Text, Color Color, bool Open)>();
            foreach (var t in trains)
            {
                if (t.Depot != null) continue;
                // As in the usual view, trains are drawn on their way to where the last tick put them.
                long behind = (long)(t.SpeedUm * (1 - fraction) / 1000);
                Vector2? Place(long mm) => railway.PlaceInTrain(t.Id, behind + mm) is var (pose, height) ? On(new((float)pose.X, height / 1000f, (float)pose.Y)) : null;
                var front = Place(0);
                if (front is { } tip && !screen.Grow(t.LengthMm / 1000f * metre).HasPoint(tip)) continue;
                var points = new List<Vector2>();
                // What is inside a depot is out of sight.
                for (long mm = 0; mm < t.LengthMm; mm += TrainStepMm) if (Place(mm) is { } p) points.Add(p);
                if (Place(t.LengthMm) is { } end) points.Add(end);
                if (points.Count < 2) continue;
                var color = Goods(t);
                bool open = t.Id == chosen.Train;
                Vector2[] line = [.. points];
                DrawPolyline(line, PlanColors.Ink, wide + (open ? 7 : 3), true);
                DrawPolyline(line, color, wide, true);
                if (front != null) DrawCircle(line[0], wide * 0.8f, PlanColors.Ink, true, -1, true);
                string trouble = t.Mode switch { TrainMode.Crashed => " crashed", TrainMode.Lost => " no way", _ => "" };
                names.Add((line[0] + new Vector2(wide + 5, -wide - 3), $"{t.Id}{trouble}", color, open));
            }
            // Numbers lie over all trains.
            foreach (var (at, text, color, open) in names)
            {
                int letters = open ? Letters + 7 : Letters + 2;
                DrawStringOutline(Ui.Narrow, at, text, HorizontalAlignment.Left, -1, letters, 8, PlanColors.Ground);
                DrawString(Ui.Narrow, at, text, HorizontalAlignment.Left, -1, letters, color);
            }
        }

        // Lines of words below a point.
        void Write(Vector2 top, string text, float strength)
        {
            string[] lines = text.Split('\n');
            float widest = lines.Max(l => Ui.Narrow.GetStringSize(l, HorizontalAlignment.Left, -1, Letters).X), row = top.Y + Letters * 0.8f;
            var box = new Rect2(top.X - widest / 2, top.Y, widest, Letters * lines.Length);
            if (written.Any(w => w.Intersects(box))) return;
            written.Add(box);
            foreach (string line in lines)
            {
                var at = new Vector2(top.X - Ui.Narrow.GetStringSize(line, HorizontalAlignment.Left, -1, Letters).X / 2, row);
                DrawStringOutline(Ui.Narrow, at, line, HorizontalAlignment.Left, -1, Letters, 6, new(PlanColors.Ground, strength));
                DrawString(Ui.Narrow, at, line, HorizontalAlignment.Left, -1, Letters, new(PlanColors.Ink, strength));
                row += Letters;
            }
        }
    }

    // The color of the goods that most wagons are for. The first in the order of goods wins a tie.
    private static Color Goods(TrainView t)
    {
        if (t.Wagons == 0) return PlanColors.Empty;
        int most = t.Cars.Max();
        return PlanColors.Of((Transport.Simulation.Resource)t.Cars.IndexOf(most));
    }
}
