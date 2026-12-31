using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;

// Finds what is under a point on the screen. Snap is how close to track a point has to be, in metres.
internal sealed class Pointing(WorldCamera camera, ShownLand land, Func<IEnumerable<BuiltTrack>> track, Func<double> snap)
{
    // A pointer that moved less than this many pixels while its button was down has clicked.
    public const float DragFrom = 6;

    // The land in the middle of the picture.
    public Vector2 Middle => OnLand(camera.Node.GetViewport().GetVisibleRect().GetCenter());

    // The place where the player builds.
    public BuildPoint At(Vector2 pixel)
    {
        var p = OnRails(pixel) ?? OnLand(pixel);
        return new(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y));
    }

    // Where the land is, with the cuttings and banks around track.
    public Vector2 OnLand(Vector2 pixel)
    {
        var ground = Ground(pixel);
        var plain = new Vector2(ground.X, ground.Z);
        int high = land.Land.Highest;
        if (high == 0 && land.Land.Lowest == 0) return plain;
        // It begins at the camera if land is higher than that.
        var sight = Sight(pixel);
        return land.Meet(plain, new Vector2(sight.X, sight.Z) / sight.Y, camera.Perspective ? Mathf.Min(high, camera.Node.Position.Y) : high);
    }

    // Where the line of sight comes to a height, which is that of the plain if none is given. Seen stops it where the haze is closed.
    public Vector3 Ground(Vector2 pixel, float height = 0, bool seen = false)
    {
        Vector3 origin = camera.Node.ProjectRayOrigin(pixel), ray = Sight(pixel);
        float far = (origin.Y - height) / -ray.Y;
        // Nothing is seen behind the camera.
        if (camera.Perspective) far = Mathf.Clamp(far, 0, seen ? camera.Reach * 1.2f : float.MaxValue);
        return origin + ray * far;
    }

    // The same for the four corners of the picture, as places on the map.
    public Vector2[] Corners(float height = 0, bool seen = false)
    {
        var size = camera.Node.GetViewport().GetVisibleRect().Size;
        Vector2[] pixels = [Vector2.Zero, new(size.X, 0), new(0, size.Y), size];
        return [.. pixels.Select(p => Ground(p, height, seen)).Select(p => new Vector2(p.X, p.Z))];
    }

    // The way of the line of sight. It always leads down, also for a pointer above the window.
    private Vector3 Sight(Vector2 pixel)
    {
        var ray = camera.Node.ProjectRayNormal(pixel);
        return ray with { Y = Mathf.Min(ray.Y, -0.02f) };
    }

    // The rails of a bridge, or null. They hide the land behind them. Track on the ground needs no search.
    private Vector2? OnRails(Vector2 pixel)
    {
        (Vector2 At, float Height)? best = null;
        foreach (var piece in track())
        {
            if (!piece.Bridge) continue;
            // The height of a sloping track depends on the place, and the place on the height.
            float height = (float)piece.Height(piece.Path.LengthMm / 2);
            for (int i = 0; i < 5; i++)
            {
                var p = Ground(pixel, height);
                var (mm, off) = piece.Path.Nearest(p.X, p.Z);
                height = (float)piece.Height(mm);
                if (i == 4 && off <= snap() && (best is not { } known || height > known.Height)) best = (new(p.X, p.Z), height);
            }
        }
        return best?.At;
    }
}
