using Godot;
using System;
using System.Linq;
using Transport.World;

// The camera of the detail lab. It looks at a place on the land from a distance that depends on how much it shows.
internal sealed partial class DetailCamera : Camera3D
{
    // Metres from the top to the bottom of the picture.
    private const float Closest = 10, Widest = 8000, First = 2500;
    private const float Shallow = 0.12f, Steep = 1.5f;
    // How quickly the camera follows the wheel and the land below it, as a share of the way in each second.
    private const float Follow = 9;
    private const float Angle = 35;
    // The camera looks at this place. Its height follows the land.
    private Vector3 focus;
    private float yaw = 0.5f, pitch = 0.65f, view = First, wanted = First;
    private DetailLand land = new(0);

    public DetailCamera() => Fov = Angle;

    // Metres from the top to the bottom of the picture.
    public float View => view;
    // Metres to the place it looks at.
    public float Away => view / 2 / Half;

    // Half of the picture's height for something that is 1 m away.
    private static readonly float Half = MathF.Tan(Mathf.DegToRad(Angle / 2));

    // New land is looked at from the right height at once.
    public void Visit(DetailLand land)
    {
        this.land = land;
        focus.Y = Ground(focus.X, focus.Z);
    }

    // Goes to the highest mountain of new land.
    public void Seek(DetailLand land)
    {
        const int step = 250, reach = 32;
        // All at once, because that is much faster for some noises.
        const int row = 2 * reach + 1;
        double[] x = new double[row * row], y = new double[x.Length];
        for (int k = 0; k < x.Length; k++) (x[k], y[k]) = ((k % row - reach) * step, (k / row - reach) * step);
        double[] heights = land.Heights(x, y, 1);
        int best = Array.IndexOf(heights, heights.Max());
        (focus.X, focus.Z) = ((float)x[best], (float)y[best]);
        Visit(land);
    }

    public void Jump(float height) => (view, wanted) = (height, height);

    // Corners 0.5 m apart. Finer layers would only shake the camera, and with coarser ones it would be below the ground in close views.
    private const int Smallest = 10;
    private float Ground(float x, float z) => (float)land.Height(x, z, Smallest);

    // Follows the wheel and the land, and tells what the camera sees.
    public DetailView Advance(float seconds)
    {
        float part = 1 - MathF.Exp(-Follow * seconds);
        view *= MathF.Pow(wanted / view, part);
        focus.Y += (Ground(focus.X, focus.Z) - focus.Y) * part;
        float range = Math.Max(20000, Away * 3);
        Place(range);
        return new(Position, [.. GetFrustum()], focus, range, GetViewport().GetVisibleRect().Size.Y / 2 / Half);
    }

    private void Place(float range)
    {
        var toward = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        var at = focus + toward * Away;
        at.Y = Math.Max(at.Y, Ground(at.X, at.Z) + Away * 0.05f + 1);
        LookAtFromPosition(at, focus);
        (Near, Far) = (Away * 0.05f, range + Away * 2);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            wanted = Math.Clamp(wanted * (wheel.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), Closest, Widest);
        else if (input is not InputEventMouseMotion motion) return;
        else if (motion.ButtonMask.HasFlag(MouseButtonMask.Left))
        {
            float metres = view / GetViewport().GetVisibleRect().Size.Y;
            var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
            var back = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
            focus -= (right * motion.Relative.X + back * motion.Relative.Y / Math.Max(0.35f, MathF.Sin(pitch))) * metres;
        }
        else if ((motion.ButtonMask & (MouseButtonMask.Right | MouseButtonMask.Middle)) != 0)
        {
            yaw -= motion.Relative.X * 0.006f;
            pitch = Math.Clamp(pitch + motion.Relative.Y * 0.006f, Shallow, Steep);
        }
    }
}
