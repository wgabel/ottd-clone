namespace Transport.World;

// Endpoints use the world's integer metres. Chainage is measured in millimetres.
public readonly record struct RailLine(int X1, int Y1, int X2, int Y2)
{
    public long LengthMm => (long)Math.Round(1000 * double.Hypot((double)X2 - X1, (double)Y2 - Y1));

    public (double X, double Y) PointAt(long distanceMm)
    {
        long length = LengthMm;
        if (length == 0) throw new InvalidOperationException("A rail line requires distinct endpoints.");
        if (distanceMm < 0 || distanceMm > length) throw new ArgumentOutOfRangeException(nameof(distanceMm));
        double t = (double)distanceMm / length;
        return (X1 + ((double)X2 - X1) * t, Y1 + ((double)Y2 - Y1) * t);
    }
}

public static class PineCrossing
{
    public static readonly RailLine Line = new(-144, 0, 144, 0);
}
