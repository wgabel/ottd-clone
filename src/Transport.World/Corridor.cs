namespace Transport.World;

// All distances are integer metres. Bounds include the lower edge only.
public readonly record struct Window(int Left, int Bottom, int Right, int Top);

public enum Structure { Surface, Bridge, Tunnel }

public readonly record struct Corridor(int X1, int Y1, int X2, int Y2,
    int HalfWidth, Structure Kind, int Clearance = 0)
{
    // A capsule around the segment. Width includes the vegetation setback.
    public bool Contains(int pointX, int pointY)
    {
        // Compare squared distances exactly. Rounding a projection can lose boundary trees.
        Int128 dx = (long)X2 - X1, dy = (long)Y2 - Y1;
        Int128 x = (long)pointX - X1, y = (long)pointY - Y1;
        Int128 width2 = (Int128)HalfWidth * HalfWidth;
        Int128 along = x * dx + y * dy;
        if (along <= 0) return x * x + y * y <= width2;
        Int128 length2 = dx * dx + dy * dy;
        if (along >= length2)
            return (x - dx) * (x - dx) + (y - dy) * (y - dy) <= width2;

        // Twice the triangle area fits in 64 unsigned bits for any three int32 points.
        UInt128 cross = (UInt128)Int128.Abs(x * dy - y * dx);
        return cross * cross <= (UInt128)width2 * (UInt128)length2;
    }
}
