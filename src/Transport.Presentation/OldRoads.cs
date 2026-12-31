using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// A few metres of old road that can still be seen, with its condition at both ends from 0 to 1. Start is how many metres of the
// road lie before it, and Rest how many lie after it. Half is half of its
// width in metres. Narrower ones than a road are streets of the city without a line.
public readonly record struct RoadPiece(double X1, double Y1, double X2, double Y2, double From, double To, double Start, double Rest, double Half = Road.Width / 2d)
{
    // How much closer to the middle everything of a street is than of a road.
    public double Narrower => Road.Width / 2d - Half;
    // How far away a place is, the condition there and how far along the piece it lies, from 0 to 1.
    public (double Distance, double Condition, double Along) At(double x, double y)
    {
        double dx = X2 - X1, dy = Y2 - Y1, square = dx * dx + dy * dy, t = square == 0 ? 0 : Math.Clamp(((x - X1) * dx + (y - Y1) * dy) / square, 0, 1);
        return (double.Hypot(X1 + dx * t - x, Y1 + dy * t - y), From + (To - From) * t, t);
    }
}

// What is left of the roads of the old world, for pictures. Clients paint it on the ground. Trees and buildings keep off it, and
// where a road has faded they do not know about it.
public static class OldRoads
{
    // How far from the middle of a road trees and small plants stay away, in metres.
    public const double Trees = 6, Plants = 3.6;
    // How far from the middle a picture of roads tells the distance.
    public const double Reach = 8;
    // The same for the side of the road on which a place lies.
    public const double Beside = 4;
    // A dash of the line in the middle and the gap after it, in metres, and how far from a junction the line ends.
    public const double Dash = 9, Junction = 9;
    // Short enough to follow the tightest bend, and a whole part of a section.
    private const long Piece = Road.Section * 1000L / 4;

    // How good main roads of a city are, from 0 to 1.
    private const double Used = 0.85;

    // The city keeps the old roads around it in order, so they can be seen there, and has main roads of its own.
    public static ImmutableArray<RoadPiece> Pieces(IEnumerable<Road> roads, CityRoads? city = null)
    {
        double Kept(double x, double y) => city == null ? 0 : city.SeenAt(x, y) * Used;
        var pieces = ImmutableArray.CreateBuilder<RoadPiece>();
        foreach (var road in roads)
        {
            var from = road.Path.PointAt(0);
            for (long mm = 0; mm < road.Path.LengthMm; mm += Piece)
            {
                long end = Math.Min(mm + Piece, road.Path.LengthMm);
                var to = road.Path.PointAt(end);
                double first = Kept(from.X, from.Y), last = Kept(to.X, to.Y);
                bool left = road.Condition[(int)(mm / (Road.Section * 1000L))] > 0;
                if (left || first > 0) pieces.Add(new(from.X, from.Y, to.X, to.Y, Math.Max(first, left ? road.ConditionAt(mm) / 100 : 0), Math.Max(last, left ? road.ConditionAt(end) / 100 : 0), mm / 1000d, (road.Path.LengthMm - end) / 1000d));
                from = to;
            }
        }
        foreach (var line in city?.Lines ?? [])
        {
            double Long(int i) => double.Hypot(line[i + 1].X - line[i].X, line[i + 1].Y - line[i].Y);
            double start = 0, rest = Enumerable.Range(0, line.Length - 1).Sum(Long);
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var (a, b) = (line[i], line[i + 1]);
                rest -= Long(i);
                if (Kept(a.X, a.Y) > 0) pieces.Add(new(a.X, a.Y, b.X, b.Y, Kept(a.X, a.Y), Kept(b.X, b.Y), start, Math.Max(0, rest)));
                start += Long(i);
            }
        }
        return pieces.ToImmutable();
    }

    public static bool Cover(ImmutableArray<RoadPiece> roads, double x, double y, double radius)
    {
        foreach (var r in roads)
        {
            if (Math.Min(r.X1, r.X2) - radius > x || Math.Max(r.X1, r.X2) + radius < x || Math.Min(r.Y1, r.Y2) - radius > y || Math.Max(r.Y1, r.Y2) + radius < y) continue;
            if (r.At(x, y).Distance < radius - r.Narrower) return true;
        }
        return false;
    }

    // A square picture for the shader of the ground, with four bytes for each point: how close the middle of a road is, from 0 at
    // Reach to 1, the condition there, on which side the middle lies, and the line in the middle. The side goes from 0 at Beside to the
    // right to 1 at Beside to the left, so it can be blended across the middle, where the first number has a sharp peak. The line
    // rises to 1 in the middle of each dash and falls to 0 between two of them.
    public static byte[] Picture(ImmutableArray<RoadPiece> roads, double left, double bottom, int side, double pitch)
    {
        var data = new byte[side * side * 4];
        foreach (var r in roads)
        {
            int Point(double metres, double corner) => (int)Math.Clamp(Math.Floor((metres - corner) / pitch), -1, side);
            int i0 = Math.Max(0, Point(Math.Min(r.X1, r.X2) - Reach, left)), i1 = Math.Min(side - 1, Point(Math.Max(r.X1, r.X2) + Reach, left));
            int j0 = Math.Max(0, Point(Math.Min(r.Y1, r.Y2) - Reach, bottom)), j1 = Math.Min(side - 1, Point(Math.Max(r.Y1, r.Y2) + Reach, bottom));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    double over = left + (i + 0.5) * pitch, top = bottom + (j + 0.5) * pitch;
                    var (distance, condition, t) = r.At(over, top);
                    distance += r.Narrower;
                    int at = (j * side + i) * 4;
                    byte near = (byte)Math.Clamp((1 - distance / Reach) * 255 + 0.5, 0, 255);
                    if (near <= data[at]) continue;
                    double length = double.Hypot(r.X2 - r.X1, r.Y2 - r.Y1), along = r.Start + length * t, end = Math.Min(along, r.Rest + length * (1 - t));
                    double across = (r.X2 - r.X1) * (top - r.Y1) - (r.Y2 - r.Y1) * (over - r.X1) > 0 ? distance : -distance;
                    double line = r.Narrower > 0 ? 0 : Math.Clamp((end - Junction) / 4, 0, 1) * (1 - 2 * Math.Abs(along / Dash - Math.Round(along / Dash)));
                    (data[at], data[at + 1]) = (near, (byte)(condition * 255 + 0.5));
                    (data[at + 2], data[at + 3]) = ((byte)((Math.Clamp(across / Beside, -1, 1) + 1) * 127.5 + 0.5), (byte)(line * 255 + 0.5));
                }
        }
        return data;
    }
}
