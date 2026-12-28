using Godot;
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.World;

// One plane that moves with the camera. It is painted from a sheet of numbers about the land around the view, which a
// worker prepares again when the camera leaves it. Can also show one map of the world, in color or in gray.
internal partial class GroundSheet : MeshInstance3D
{
    private const int Side = 256;
    // Points of the picture of old roads for each sample. Coarse sheets need more of them, or roads would look like beads.
    private const int Finer = 4, Finest = 8;
    private sealed record Sheet(uint Seed, Relief Relief, LandShape Shape, ImmutableArray<RoadPiece> Roads, Chart? Map, Surface Land, byte[] Shown, int Points, byte[] Drawn)
    {
        public Rect2 Area => new((float)Land.Left, (float)Land.Bottom, (float)(Side * Land.Pitch), (float)(Side * Land.Pitch));
    }

    // A map to look at. The first two come from the finished land and all others from the seed alone.
    private sealed record Chart(string Name, Func<uint, Relief, double, double, double> At, bool Gray = false, bool Fine = false);
    private static readonly Chart[] charts =
    [
        new("buildable land", (_, land, x, y) => land.Buildable(x, y), true),
        // Dark gray on the plain, white on the highest peaks and black in ravines and other low land.
        new("height of the land", (_, land, x, y) => Gray(land, x, y), true, true),
        .. WorldMaps.All.Select(map => new Chart(map.Main is { } main ? $"{map.Name}, part of {main.Name}" : map.Name, (seed, _, x, y) => map.At(seed, x, y)))
    ];
    private static double Gray(Relief land, double x, double y)
    {
        double h = land.At(x, y).Height, tone = h < 0 ? 0.3 * (1 - h / Math.Min(land.Lowest, -1)) : 0.3 + 0.7 * Math.Min(1, h / Math.Max(land.Highest, 1));
        return tone * (1 - 0.85 * Math.Max(land.Wild(x, y), land.Silt(x, y)));
    }

    private readonly ShaderMaterial paint = Ink.Ground();
    private Sheet? shown;
    private Task<Sheet>? work;
    private int chosen = -1;
    // Behind the loading screen even another world waits for a worker, so that the game never stops.
    public bool Patient { get; set; }
    // Whether the sheet for the last view is painted.
    public bool Painted { get; private set; }

    public GroundSheet()
    {
        // The same material paints raised land, and -1 tells it which one this is. The plane has no slope, no rock and no earthworks.
        const float far = 16000;
        var plane = Sketch.Arrays();
        plane[(int)Godot.Mesh.ArrayType.Vertex] = new Vector3[] { new(-far, 0, -far), new(far, 0, -far), new(far, 0, far), new(-far, 0, far) };
        plane[(int)Godot.Mesh.ArrayType.Normal] = Enumerable.Repeat(Vector3.Up, 4).ToArray();
        plane[(int)Godot.Mesh.ArrayType.TexUV] = new Vector2[4];
        plane[(int)Godot.Mesh.ArrayType.TexUV2] = Enumerable.Repeat(new Vector2(-1, 0), 4).ToArray();
        plane[(int)Godot.Mesh.ArrayType.Index] = new int[] { 0, 1, 2, 0, 2, 3 };
        Mesh = Sketch.Surface(new(), plane, paint, 0);
        CastShadow = ShadowCastingSetting.Off;
        var splats = Image.CreateFromData(Splats.Size, Splats.Size, false, Image.Format.Rgba8, Splats.Data);
        splats.GenerateMipmaps();
        paint.SetShaderParameter("splats", ImageTexture.CreateFromImage(splats));
    }

    // Steps through all maps and ends with none.
    public string MapName => Map?.Name ?? "off";
    public void NextMap() => chosen = chosen + 1 == charts.Length ? -1 : chosen + 1;

    public void ShowMap(string name)
    {
        int found = Array.FindIndex(charts, c => c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        chosen = found >= 0 ? found : throw new ArgumentException($"There is no map called {name}.");
    }

    private Chart? Map => chosen < 0 ? null : charts[chosen];

    public void Aim(uint seed, Relief land, LandShape shape, ImmutableArray<RoadPiece> roads, Rect2 view, bool wait)
    {
        var centre = view.GetCenter();
        Position = new(centre.X, 0, centre.Y);
        // Objects ask for the finest samples. They are hidden from high above, where a coarser sheet is enough.
        double pitch = Surface.Step;
        while (Side * pitch < Math.Max(view.Size.X, view.Size.Y) * 1.3 + 100) pitch *= 2;
        if (work is { IsCompleted: true } done)
        {
            work = null;
            Show(done.Result);
        }
        // Leaves room for splats whose middle is outside the view.
        bool right = shown != null && shown.Seed == seed && shown.Shape == shape && shown.Roads == roads && shown.Map == Map;
        // The workshop makes other land for the same world. The old sheet stays until the new one is ready.
        Painted = right && shown!.Relief == land && shown.Land.Pitch == pitch && shown.Area.Encloses(view.Grow(Splats.Reach));
        if (Painted) return;
        // Another world or another map must not wait for a worker.
        wait |= !right && !Patient;
        if (!wait && work != null) return;
        var map = Map;
        long left = (long)Math.Floor(centre.X / pitch) - Side / 2, bottom = (long)Math.Floor(centre.Y / pitch) - Side / 2;
        work = Task.Run(() => Prepare(seed, land, shape, roads, map, left, bottom, pitch));
        if (!wait) return;
        Show(work.Result);
        (work, Painted) = (null, true);
    }

    private static Sheet Prepare(uint seed, Relief land, LandShape shape, ImmutableArray<RoadPiece> roads, Chart? map, long left, long bottom, double pitch)
    {
        var colors = new byte[Side * Side];
        if (map != null)
            for (int i = 0; i < colors.Length; i++)
            {
                double x = (left + i % Side + 0.5) * pitch, y = (bottom + i / Side + 0.5) * pitch, q = pitch / 4;
                // Ravines are narrower than the samples of a wide view and would fall apart into beads.
                colors[i] = (byte)(255 * (map.Fine && pitch > Surface.Step
                    ? (map.At(seed, land, x - q, y - q) + map.At(seed, land, x + q, y - q) + map.At(seed, land, x - q, y + q) + map.At(seed, land, x + q, y + q)) / 4
                    : map.At(seed, land, x, y)));
            }
        int finer = pitch > Surface.Step ? Finest : Finer;
        return new(seed, land, shape, roads, map, new(seed, land, left, bottom, Side, pitch), colors, Side * finer, OldRoads.Picture(roads, left * pitch, bottom * pitch, Side * finer, pitch / finer));
    }

    private void Show(Sheet sheet)
    {
        shown = sheet;
        void Set(string name, Image.Format format, byte[] data, int side = Side) =>
            paint.SetShaderParameter(name, ImageTexture.CreateFromImage(Image.CreateFromData(side, side, false, format, data)));
        Set("soil", Image.Format.Rgba8, sheet.Land.Soil);
        Set("flowers", Image.Format.Rg8, sheet.Land.Flowers);
        static byte[] Bytes(float[] from)
        {
            var bytes = new byte[from.Length * sizeof(float)];
            Buffer.BlockCopy(from, 0, bytes, 0, bytes.Length);
            return bytes;
        }
        Set("shores", Image.Format.Rgf, Bytes(sheet.Land.Wet));
        Set("dryness", Image.Format.Rgf, Bytes(sheet.Land.Dryness));
        Set("riches", Image.Format.Rgba8, sheet.Land.Riches);
        Set("shown", Image.Format.R8, sheet.Shown);
        Set("roads", Image.Format.Rgba8, sheet.Drawn, sheet.Points);
        paint.SetShaderParameter("corner", sheet.Area.Position);
        paint.SetShaderParameter("extent", sheet.Area.Size.X);
        // 0 without small craters.
        paint.SetShaderParameter("dents", unchecked((int)sheet.Relief.DentKey));
        paint.SetShaderParameter("shift", new Vector2(sheet.Land.Shift.X, sheet.Land.Shift.Y));
        paint.SetShaderParameter("show_map", sheet.Map is not { } map ? 0 : map.Gray ? 2 : 1);
    }
}
