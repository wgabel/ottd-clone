using Godot;
using System;

// Places the camera over the land. Bounds gives the highest and the lowest land around the view, and widest the largest view in metres.
internal sealed class WorldCamera(ShownLand land, Func<(float Top, float Low)> bounds, Func<float> widest)
{
    // The camera looks down steeply at wide views and sinks towards the land in close ones. Angles are in radians and views in metres.
    private const float Closest = 24, SteepFrom = 400;
    private static readonly float Steep = MathF.Atan2(140, 124), Shallow = Mathf.DegToRad(30), MostLean = Mathf.DegToRad(10);
    // How the camera is turned at the start.
    public const float UsualYaw = -0.57f;
    private const float FieldOfView = 30;
    // How many metres away the camera stands with perspective for every metre that the view is high in its middle.
    private static readonly float Apart = 0.5f / MathF.Tan(Mathf.DegToRad(FieldOfView / 2));

    public Camera3D Node { get; } = new() { Projection = Camera3D.ProjectionType.Orthogonal };
    // How many metres the view is high.
    public float Zoom { get; private set; } = 65;
    // The point on the plain that the camera looks at.
    public Vector3 Focus { get; private set; }
    // A trial. With perspective far things look smaller. The angle from the top to the bottom of the picture is 30 degrees, so its top
    // still looks down in the lowest view.
    public bool Perspective { get; private set; }
    // How far away the land in the middle of the picture is, and how far one can see.
    public float Distance { get; private set; }
    public float Reach { get; private set; }
    // How the plain is drawn behind land that lies below it, see Ink.MovePlain.
    public (float Metres, float Times, float Middle) Plain { get; private set; }

    private float yaw = UsualYaw;
    // How far the player raised the camera above the angle that belongs to the zoom, or lowered it, in radians.
    private float lean;
    // From 0 in the usual view to 1 straight above the land with north at the top.
    private float raised;
    // How high the land in the middle of the picture is. It only matters with perspective.
    private float level;
    // The land around the view when the camera was placed last.
    private (float Top, float Low) known;

    // The view was moved, turned or zoomed. It comes before the camera is placed, because what is drawn depends on the zoom.
    public event Action? Moved;
    // The camera stands in its place.
    public event Action? Placed;
    // Another place is in the middle of the picture now.
    public event Action? Centred;
    public event Action? PerspectiveChanged;

    private float Pitch => Mathf.Lerp(Usual, Mathf.Pi / 2, raised);
    private float Usual => Mathf.Lerp(Shallow, Steep, Mathf.Clamp(MathF.Log(Zoom / Closest) / MathF.Log(SteepFrom / Closest), 0, 1)) + lean;
    private float Heading => Mathf.LerpAngle(yaw, 0, raised);
    // The direction from the middle of the picture to the camera, and how far that is sideways for every metre of height.
    private Vector3 Away => new Vector3(0, MathF.Sin(Pitch), MathF.Cos(Pitch)).Rotated(Vector3.Up, Heading);
    public Vector2 Toward => new Vector2(Away.X, Away.Z) / Away.Y;

    // Puts a place on the land into the middle of the picture. What is not given stays as it is.
    public void Show(double x, double y, float? zoom = null, float? turned = null, float? leaning = null)
    {
        (Zoom, yaw, lean) = (zoom ?? Zoom, turned ?? yaw, leaning ?? lean);
        level = HeightAt(new((float)x, (float)y));
        Centre(x, y);
        Position();
    }

    // Turns and raises the camera around a place, which stays in the middle of the picture.
    public void Turn(float turn, float raise, Vector2 at)
    {
        yaw += turn;
        lean = Mathf.Clamp(lean + raise, -MostLean, MostLean);
        Centre(at.X, at.Y);
        Position();
    }

    // Lifts the camera towards straight above, from 0 to 1. The place stays in the middle of the picture.
    public void Raise(float share, Vector2 at)
    {
        raised = share;
        Centre(at.X, at.Y);
        Position();
    }

    // The place in the middle of the picture stays there and keeps its size.
    public void TogglePerspective(Vector2 at)
    {
        if (Perspective) Zoom = Allowed(Node.Position.DistanceTo(new(at.X, land.HeightAt(at.X, at.Y), at.Y)) / Apart);
        Perspective = !Perspective;
        PerspectiveChanged?.Invoke();
        Show(at.X, at.Y);
    }

    public float Allowed(float zoom) => Mathf.Clamp(zoom, Closest, widest());

    public void ZoomTo(float zoom)
    {
        Zoom = zoom;
        Position();
    }

    // With perspective the camera comes closer to the height of the land in the middle, step by step.
    public void Approach(Vector2 middle) => level = Mathf.Lerp(level, HeightAt(middle), 0.3f);

    public void Shift(Vector3 way)
    {
        Focus += way;
        Position();
    }

    // Places the camera again if other land came into view.
    public void Refit()
    {
        if (known != bounds()) Place();
    }

    public void Position()
    {
        Node.Size = Zoom;
        Moved?.Invoke();
        Place();
    }

    public void Place()
    {
        known = bounds();
        if (Perspective) PlaceNear(); else PlaceFar();
        Placed?.Invoke();
    }

    private float HeightAt(Vector2 at) => Mathf.Max(0, land.HeightAt(at.X, at.Y));

    // The focus lies on the plain below the place. How far away the camera is does not change, so nothing jumps while it turns.
    private void Centre(double x, double y)
    {
        var down = Toward * land.HeightAt(x, y);
        Focus = new((float)x - down.X, 0, (float)y - down.Y);
        Centred?.Invoke();
    }

    private void PlaceFar()
    {
        Node.Projection = Camera3D.ProjectionType.Orthogonal;
        // Back away at wide orthographic zoom so the near plane stays above the ground and the mountains.
        // The lower the camera, the farther away it has to stand. Things up to 30 m high fit below the near plane.
        float half = Zoom * 0.51f / MathF.Tan(Pitch), rise = known.Top / Away.Y, things = 30 / Away.Y;
        Node.Position = Focus + Away * Mathf.Max(187, half + rise + things + 20);
        // Also works from straight above, where a point to look at does not tell which way is up.
        var right = Vector3.Right.Rotated(Vector3.Up, Heading);
        Node.Basis = new(right, Away.Cross(right), Away);
        // Both planes stay close to the tallest things and the ground in the picture, because shadows need that. See Sunlight.
        Distance = Node.Position.DistanceTo(Focus);
        Reach = Distance + half + 10 - known.Low / Away.Y;
        Node.Near = Mathf.Max(0.05f, Distance - half - rise - things);
        // Nothing else is as far away as the plain is moved.
        Node.Far = known.Low < 0 ? Reach * 2 : Reach;
        Plain = (known.Low < 0 ? Reach : 0, 1, 0);
    }

    // With perspective the camera stands close to the land in the middle of the picture, and never inside a mountain.
    private void PlaceNear()
    {
        const float clear = 8;
        var middle = Focus + new Vector3(Toward.X, 1, Toward.Y) * level;
        var at = middle + Away * (Zoom * Apart);
        for (int i = 0; i < 40 && (float)land.Land.At(at.X, at.Z).Height + clear - at.Y is > 0 and var missing; i++)
            at += Away * (missing / Away.Y + 0.01f);
        (Node.Projection, Node.Fov, Node.Position) = (Camera3D.ProjectionType.Perspective, FieldOfView, at);
        Node.LookAt(at - Away);
        Distance = at.DistanceTo(middle);
        Reach = Mathf.Max(900, 3 * Distance);
        Node.Near = Zoom * Apart * 0.08f;
        // The plain moves behind everything else here too, but by a factor, so that it looks the same. Its closest part must get out of reach.
        float half = Mathf.DegToRad(FieldOfView / 2), closest = at.Y / MathF.Sin(Pitch + half) * MathF.Cos(half);
        float times = known.Low < 0 ? Mathf.Max(1, 1.1f * Reach / closest) : 1;
        Node.Far = Reach * times;
        Plain = (Reach, times, Distance);
    }
}
