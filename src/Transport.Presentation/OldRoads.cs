using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// A few metres of old road that can still be seen, with its condition at both ends from 0 to 1.
public readonly record struct RoadPiece(double X1, double Y1, double X2, double Y2, double From, double To)
{
    // How far away a place is and the condition there.
    public (double Distance, double Condition) At(double x, double y)
    {
        double dx = X2 - X1, dy = Y2 - Y1, square = dx * dx + dy * dy, t = square == 0 ? 0 : Math.Clamp(((x - X1) * dx + (y - Y1) * dy) / square, 0, 1);
        return (double.Hypot(X1 + dx * t - x, Y1 + dy * t - y), From + (To - From) * t);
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
    // Short enough to follow the tightest bend, and a whole part of a section.
    private const long Piece = Road.Section * 1000L / 4;

    public static ImmutableArray<RoadPiece> Pieces(IEnumerable<Road> roads)
    {
        var pieces = ImmutableArray.CreateBuilder<RoadPiece>();
        foreach (var road in roads)
        {
            var from = road.Path.PointAt(0);
            for (long mm = 0; mm < road.Path.LengthMm; mm += Piece)
            {
                long end = Math.Min(mm + Piece, road.Path.LengthMm);
                var to = road.Path.PointAt(end);
                if (road.Condition[(int)(mm / (Road.Section * 1000L))] > 0) pieces.Add(new(from.X, from.Y, to.X, to.Y, road.ConditionAt(mm) / 100, road.ConditionAt(end) / 100));
                from = to;
            }
        }
        return pieces.ToImmutable();
    }

    public static bool Cover(ImmutableArray<RoadPiece> roads, double x, double y, double radius)
    {
        foreach (var r in roads)
        {
            if (Math.Min(r.X1, r.X2) - radius > x || Math.Max(r.X1, r.X2) + radius < x || Math.Min(r.Y1, r.Y2) - radius > y || Math.Max(r.Y1, r.Y2) + radius < y) continue;
            if (r.At(x, y).Distance < radius) return true;
        }
        return false;
    }

    // A square picture for the shader of the ground, with two bytes for each point: how close the middle of a road is, from 0 at
    // Reach to 1, and the condition there.
    public static byte[] Picture(ImmutableArray<RoadPiece> roads, double left, double bottom, int side, double pitch)
    {
        var data = new byte[side * side * 2];
        foreach (var r in roads)
        {
            int Point(double metres, double corner) => (int)Math.Clamp(Math.Floor((metres - corner) / pitch), -1, side);
            int i0 = Math.Max(0, Point(Math.Min(r.X1, r.X2) - Reach, left)), i1 = Math.Min(side - 1, Point(Math.Max(r.X1, r.X2) + Reach, left));
            int j0 = Math.Max(0, Point(Math.Min(r.Y1, r.Y2) - Reach, bottom)), j1 = Math.Min(side - 1, Point(Math.Max(r.Y1, r.Y2) + Reach, bottom));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var (distance, condition) = r.At(left + (i + 0.5) * pitch, bottom + (j + 0.5) * pitch);
                    int at = (j * side + i) * 2;
                    byte near = (byte)Math.Clamp((1 - distance / Reach) * 255 + 0.5, 0, 255);
                    if (near > data[at]) (data[at], data[at + 1]) = (near, (byte)(condition * 255 + 0.5));
                }
        }
        return data;
    }
}
