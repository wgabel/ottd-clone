using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.World;

// Tells the ground where the sides of regions are, which the rules call cells. The shader draws the lines, see bordered in
// ground.gdshader. It works out the sides from the middles exactly as Cells.cs does, and looks up which cells are close.
internal static class RegionLines
{
    // Metres. Lines are never this wide on the ground in any view of a game.
    private const float Reach = 12;
    private const int Pitch = 40, MostTiles = 512;
    private static ImmutableArray<Cell> known;

    public static void Display(Cells cells)
    {
        var all = cells.All;
        if (all.IsEmpty)
        {
            known = all;
            Ink.RegionFrame(Vector3.Zero);
            return;
        }
        if (known == all) return;
        known = all;
        // Lines between two cells outside the region of the places mean nothing, so the shader leaves them out as well.
        var middles = all.SelectMany(c => new[] { c.X, c.Y, c.Use == CellUse.Rim ? 1f : 0f, 0f }).ToArray();
        Ink.RegionCells(Texture(all.Length, 1, middles));

        var (tiles, frame) = Tiles([.. all.Select(c => new Vector2(c.X, c.Y))], Pitch);
        Ink.RegionTiles(tiles);
        Ink.RegionFrame(frame);
    }

    // Which cells are close to each place on the land: a picture with the numbers of up to four in every tile, and its corner and pitch.
    public static (ImageTexture Tiles, Vector3 Frame) Tiles(Vector2[] all, int least)
    {
        float left = all.Min(c => c.X), bottom = all.Min(c => c.Y), size = Math.Max(all.Max(c => c.X) - left, all.Max(c => c.Y) - bottom);
        float pitch = Math.Max(least, size / MostTiles);
        int side = (int)MathF.Ceiling(size / pitch) + 1;
        // Two distances change by at most twice the way from the middle of a tile.
        double slack = 2 * (pitch * Math.Sqrt(0.5) + Reach);
        var tiles = new float[side * side * 4];
        Array.Fill(tiles, -1f);
        var away = new double[all.Length];
        for (int t = 0; t < side * side; t++)
        {
            double x = left + (t % side + 0.5) * pitch, y = bottom + (t / side + 0.5) * pitch, closest = double.PositiveInfinity;
            for (int i = 0; i < all.Length; i++)
            {
                double dx = all[i].X - x, dy = all[i].Y - y;
                closest = Math.Min(closest, away[i] = Math.Sqrt(dx * dx + dy * dy));
            }
            // The closest four. More never meet in one tile, because middles are far apart.
            for (int n = 0; n < 4; n++)
            {
                int next = 0;
                for (int i = 1; i < all.Length; i++) if (away[i] < away[next]) next = i;
                if (away[next] > closest + slack) break;
                tiles[t * 4 + n] = next;
                away[next] = double.PositiveInfinity;
            }
        }
        return (Texture(side, side, tiles), new(left, bottom, pitch));
    }

    public static ImageTexture Texture(int width, int height, float[] values)
    {
        var bytes = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        return ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgbaf, bytes));
    }
}
