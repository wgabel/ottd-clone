using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Shows how the piece of track that the player is laying would lie. Each way of laying draws it and returns words for the player.
internal sealed class TrackPreview(BegunTrack piece, Func<Railway> current, BuildOverlay overlay, Camera3D camera)
{
    private Railway Railway => current();
    private bool Full => Railway.Rules.Industry;

    public string Show(BuildPoint point, Vector2 pixel)
    {
        if (!piece.Raises) return ShowWay(point, pixel);
        if (piece.Up != 0) overlay.Raise($"{(piece.Up > 0 ? "+" : "\u2212")}{Math.Abs(piece.Up)} m");
        return $"{ShowWay(piece.Raised(point), pixel)}   /   Shift and wheel change the height";
    }

    private string ShowWay(BuildPoint point, Vector2 pixel) => piece.Way switch
    {
        Laying.Free => ShowFree(point, pixel), Laying.Beside => ShowBeside(point, pixel),
        Laying.Loop => ShowLoop(point, pixel), Laying.Circle => ShowCircle(point, pixel), _ => ShowGuided(point, pixel)
    };

    private string ShowGuided(BuildPoint point, Vector2 pixel)
    {
        bool curved = piece.Way == Laying.Curved;
        var guide = Railway.Aim(piece.From ?? point, piece.Corner ?? point, curved && piece.Corner != null ? point : null, piece.Snapping);
        var start = guide.At is { } place ? On(place) : (guide.Start, HeightAt(guide.Start) + guide.StartUp);
        bool joins = guide.At != null;
        if (piece.From is not { } from)
        {
            ShowStart(start, pixel, joins);
            return joins ? "Click to join this track" : "Click to start";
        }
        var first = Line(guide.Start, guide.Corner, guide.First);
        if (guide.Second == 0) overlay.Guide([first]); else overlay.Guide([first, Line(guide.Corner, guide.End, guide.Second)]);
        if (curved && piece.Corner == null)
        {
            ShowStart(start, pixel, joins);
            return $"{guide.First:0.#} m   /   Click to fix the first line. The track leaves along it";
        }
        string lines = curved ? $"{guide.First:0.#} m, then {guide.Second:0.#} m" : $"{guide.First:0.#} m";
        return $"{lines}{(piece.Twice ? ShowPair(from, point, start, pixel, joins) : ShowSingle(from, point, start, pixel, joins))}";
    }

    private string ShowPair(BuildPoint from, BuildPoint to, (RailPose, double) start, Vector2 pixel, bool joins)
    {
        var pair = piece.Way == Laying.Straight ? Railway.PlanDoubleStraight(from, to, piece.Snapping, piece.Following)
            : Railway.PlanDoubleCurve(from, piece.Corner!.Value, to, piece.Snapping, piece.Following);
        ShowPlan(pair, start, pixel, joins);
        if (pair.Error is { } wrong) return $"   /   {wrong}";
        return $"   /   Two tracks{Climb(pair)}{InYards([.. pair.Parts])}{Joining(pair.Parts.Any(p => p.End != null))}   /   Click to place";
    }

    private string ShowSingle(BuildPoint from, BuildPoint to, (RailPose, double) start, Vector2 pixel, bool joins)
    {
        var plan = piece.Guided(Railway, from, to);
        ShowProposal(plan, start, pixel, joins);
        if (plan.Error is { } error) return $"   /   {error}";
        string radius = plan.Radii is not { } r ? ""
            : r.Most - r.Least < 0.5 ? $"   /   Circle of {r.Least:F0} m" : $"   /   Radius {r.Least:F0} to {r.Most:F0} m";
        return $"{radius}{Climb(plan)}{InYards(plan)}{Joining(plan.End != null)}   /   Click to place";
    }

    private string ShowBeside(BuildPoint point, Vector2 pixel)
    {
        var place = Railway.PreviewBeside(piece.From ?? point);
        (RailPose, double)? start = place is { } p ? (p.Pose, p.HeightMm / 1000d) : null;
        if (piece.From is not { } from || from == point)
        {
            ShowStart(start, pixel, false);
            return start == null ? "Point next to track" : piece.From == null ? "Click to start beside this track" : "Move along the track";
        }
        var plan = Railway.PlanBeside(from, point);
        ShowPlan(plan, start, pixel, plan.Parts.Length > 0 && plan.Parts[0].Start != null);
        return plan.Error ??
            $"{plan.LengthMm / 1000.0:F1} m{Climb(plan)}{InYards([.. plan.Parts])}{Joining(plan.Parts[^1].End != null)}   /   Click to place";
    }

    private string ShowLoop(BuildPoint point, Vector2 pixel)
    {
        overlay.Mark(Railway.FreeEnds.Select(On));
        var place = Railway.Locate(piece.From ?? point);
        (RailPose, double)? start = place is { } p ? On(p) : null;
        if (piece.From is not { } from || piece.Corner == null && from == point)
        {
            ShowStart(start, pixel, place != null);
            return "Click the open end of a track";
        }
        var second = piece.Corner ?? point;
        int width = piece.Corner == null ? 0 : Railway.LoopWidth(from, second, point);
        var plan = piece.Corner == null ? Railway.PreviewLoop(from, second) : Railway.PreviewLoop(from, second, width);
        ShowProposal(plan, start, pixel, true);
        if (plan.Error is { } error) return error;
        if (piece.Corner == null) return "Click to choose this end";
        return $"Loop {width} m wide{Climb(plan)}{InYards(plan)}   /   Move away to make it larger   /   Click to place";
    }

    private string ShowCircle(BuildPoint point, Vector2 pixel)
    {
        var guide = Railway.AimCircle(piece.From ?? point, point, piece.Snapping);
        var start = guide.At is { } place ? On(place) : (guide.Start, HeightAt(guide.Start));
        if (piece.From is not { } from || from == point)
        {
            ShowStart(start, pixel, guide.At != null);
            return piece.From != null ? "Move to the opposite side" : guide.At != null ? "Click to touch this track" : "Click to start";
        }
        var plan = Railway.PlanCircle(from, point, piece.Snapping);
        ShowPlan(plan, start, pixel, guide.At != null);
        return plan.Error ??
            $"Circle {2 * plan.Parts[0].Radii!.Value.Most:F0} m across{Climb(plan)}{InYards([.. plan.Parts])}   /   Click to place";
    }

    private string ShowFree(BuildPoint point, Vector2 pixel)
    {
        if (piece.Snapping) point = Railway.OnGrid(point);
        var from = piece.From ?? point;
        // Mirror images of the connections nearby. Once a piece has begun, only those that start there.
        var mirrors = Railway.MirrorsNear(from, piece.Following)
            .Where(p => p.Path != null && (piece.From == null || Ends(p).Any(e => Off(from, e) <= Railway.Rules.Snap))).ToArray();
        ShowMirrors([.. mirrors.Where(p => p.Valid)]);
        return piece.From != null && from != point ? ShowFreePiece(from, point, pixel) : ShowFreeStart(from, mirrors, pixel);
    }

    private string ShowFreePiece(BuildPoint from, BuildPoint to, Vector2 pixel)
    {
        var proposal = Railway.Preview(from, to, piece.Snapping, piece.Following);
        ShowProposal(proposal, StartAt(proposal.Start, from), pixel, proposal.Start != null);
        string joins = proposal.CompletesX ? "   /   Completes the X" : proposal.Mirrored ? "   /   Mirrors the other track" : Joining(proposal.End != null);
        return proposal.Error ?? $"{proposal.Path!.LengthMm / 1000.0:F1} m{Climb(proposal)}{InYards(proposal)}{joins}   /   Click to place";
    }

    private string ShowFreeStart(BuildPoint from, Proposal[] mirrors, Vector2 pixel)
    {
        // The image whose ring is at the pointer.
        double Nearest(Proposal p) => Ends(p).Min(e => Off(from, e));
        var here = mirrors.Where(p => Nearest(p) <= Railway.Rules.Snap).OrderBy(p => p.Valid ? 0 : 1).ThenBy(Nearest)
            .Select(p => (Proposal?)p).FirstOrDefault();
        // A ring stays where it is, also off the grid.
        var place = Railway.Join(from, piece.Snapping && here == null);
        ShowStart(StartAt(place, from), pixel, place != null);
        if (here is { Valid: false, Error: { } reason }) return $"No X can start here   /   {reason}";
        if (here is { } image) return piece.From != null ? "Move to the other ring" : image.CompletesX
            ? "Click here, then at the other ring, to complete the X" : "Click here, then at the other ring, to mirror this track";
        if (piece.From != null) return "Move to extend";
        string start = place != null ? "Click to join this track" : "Click to start";
        return mirrors.Any(p => p.Valid) ? $"{start}   /   Dotted lines mirror the connection here. Start at a ring to repeat it" : start;
    }

    // Dotted every 2 m with a ring at both ends.
    private void ShowMirrors(Proposal[] mirrors)
    {
        overlay.Mark(mirrors.SelectMany(p => new[] { p.Start, p.End }).OfType<TrackPoint>().Distinct().Select(On));
        overlay.Guide(mirrors.Select(p =>
        {
            var track = p.Laid;
            long steps = Math.Clamp(track.Path.LengthMm / 2000, 1, 400);
            return Enumerable.Range(0, (int)steps + 1).Select(i => track.Path.LengthMm * i / steps)
                .Select(mm => (track.Path.PointAt(mm), track.HeightMm(mm) / 1000d));
        }));
    }

    private static double Off(BuildPoint at, RailPose p) => double.Hypot(p.X - at.X, p.Y - at.Y);
    private static RailPose[] Ends(Proposal p) => [p.Path!.PointAt(0), p.Path.PointAt(p.Path.LengthMm)];

    private (RailPose, double) On(TrackPoint at) => Scenery.On(Railway, at);
    private double HeightAt(RailPose p) => Railway.Land.At(p.X, p.Y).Height;
    private (RailPose, double) StartAt(TrackPoint? at, BuildPoint open) =>
        at is { } p ? On(p) : (new(open.X, open.Y, 0), Railway.Land.At(open.X, open.Y).Height + open.Up);

    // A guiding line on the land.
    private (RailPose, double)[] Line(RailPose a, RailPose b, double length)
    {
        // More steps than the screen can show would only cost time.
        int steps = (int)Math.Clamp(length / Railway.Rules.Step, 1, 400);
        return [.. Enumerable.Range(0, steps + 1).Select(i => new RailPose(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps, a.Angle))
            .Select(p => (p, HeightAt(p)))];
    }

    // Only where the piece starts.
    private void ShowStart((RailPose, double)? start, Vector2 pixel, bool joins) => overlay.ShowProposal(camera, Railway, start, null, pixel, true, joins);

    // Only an icon and an amount beside the pointer, and the slope.
    private void ShowProposal(Proposal p, (RailPose, double)? start, Vector2 pixel, bool joins)
    {
        if (p.Path != null)
        {
            if (Full) ShowUse(p.WorthMm);
            overlay.Slope(p.Slope, p.EndHeightMm - p.StartHeightMm, !p.Bends.IsEmpty);
        }
        ImmutableArray<BuiltTrack>? track = p.Path == null ? null : [Scenery.Of(p.Laid)];
        overlay.ShowProposal(camera, Railway, start, track, pixel, p.Valid, joins);
    }

    // Tracks that are laid together, with their common price.
    private void ShowPlan(Plan plan, (RailPose, double)? start, Vector2 pixel, bool joins)
    {
        if (!plan.Parts.IsEmpty)
        {
            if (Full) ShowUse(plan.WorthMm);
            overlay.Slope(plan.Slope, plan.ClimbMm, plan.Parts.Length > (plan.Paired ? 2 : 1) || plan.Parts.Any(p => !p.Bends.IsEmpty));
        }
        // The track that the player draws comes last, because the pointer is at its end.
        IEnumerable<Proposal> parts = plan.Paired ? plan.Parts.Reverse() : plan.Parts;
        overlay.ShowTracks(camera, Railway, start, [.. parts.Select(p => Scenery.Of(p.Laid))], pixel, plan.Valid, joins);
    }

    // Track is free to lay and uses energy every day.
    private void ShowUse(long worthMm) => overlay.Tag(($"{Railway.TrackUseOf(worthMm):0.00} a day", true));

    private static string Joining(bool joins) => joins ? "   /   Joins track" : "";

    // Marks the tracks in freight yards where trains could stop once this is built, or says why they could not.
    private string InYards(params ReadOnlySpan<Proposal> plan)
    {
        var (served, hint, map) = Railway.PreviewYards(plan);
        overlay.Floors(map, served);
        return hint != null ? $"   /   {hint}" : served.IsEmpty ? "" : "   /   Trains can stop here";
    }

    // What the slope and the earthworks of new track mean. Both directions count, because trains come back.
    private string Climb(Proposal p) =>
        Climb(p.EndHeightMm - p.StartHeightMm, p.Slope, Railway.FullTrainUm(p), p.CutMm, p.FillMm, p.EarthworksMm);
    private string Climb(Plan p) => Climb(p.ClimbMm, p.Slope, Railway.FullTrainUm(p), p.CutMm, p.FillMm, p.EarthworksMm);
    private string Climb(long climb, double slope, long speed, long cut, long fill, long earthworks) =>
        (climb == 0 && slope < BuildOverlay.Level ? ""
            : $"   /   {(climb >= 0 ? "Climbs" : "Falls")} {Math.Abs(climb) / 1000.0:F1} m, up to {slope:F1}%") +
        (slope == 0 ? "" : $"   /   Full train up {speed * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0} km/h") +
        (cut > 500 ? $"   /   Cuts {cut / 1000.0:F1} m deep" : "") +
        (fill > Railway.Rules.MaxDigging * 1000L ? $"   /   Bridge {fill / 1000.0:F1} m high"
            : fill > 500 ? $"   /   Bank {fill / 1000.0:F1} m high" : "") +
        (earthworks == 0 ? "" : $"   /   Earthworks count as {earthworks / 1000.0:F0} m of track");
}
