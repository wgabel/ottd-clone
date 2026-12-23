using Transport.World;

namespace Transport.Presentation;

public static class VehiclePlacement
{
    // A rigid body spans its two bogie pivots. Reversing travel never flips the body.
    public static RailPose At(RailPath line, long carMm)
    {
        const int halfWheelbaseMm = 4000;
        var rear = line.PointAt(carMm - halfWheelbaseMm);
        var front = line.PointAt(carMm + halfWheelbaseMm);
        return new((rear.X + front.X) / 2, (rear.Y + front.Y) / 2,
            Math.Atan2(front.Y - rear.Y, front.X - rear.X));
    }
}
