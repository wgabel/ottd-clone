using Godot;
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.World;

// One plane that moves with the camera. It is painted from a sheet of numbers about the land around the view, which a
// worker prepares again when the camera leaves it. Can also show one map of the world in color.
internal partial class GroundSheet : MeshInstance3D
{
    // Points on a side of the sheet, and of its picture of old roads, which are narrow.
    private const int Side = 256, Fine = 1024;
    private sealed record Sheet(uint Seed, Relief Relief, LandShape Shape, WorldMap? Map, Surface Land, byte[] Shown, Remains? Remains, ImmutableArray<BuiltTrack> Built, byte[] Roads, float Range)
    {
        public Rect2 Area => new((float)Land.Left, (float)Land.Bottom, (float)(Side * Land.Pitch), (float)(Side * Land.Pitch));
    }

    private readonly ShaderMaterial paint = Ink.Ground();
    private Sheet? shown;
    private Task<Sheet>? work;
    private int chosen = -1;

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
    public string MapName => Map is not { } map ? "off" : map.Main is { } main ? $"{map.Name}, part of {main.Name}" : map.Name;
    public void NextMap() => chosen = chosen + 1 == WorldMaps.All.Count ? -1 : chosen + 1;

    private WorldMap? Map => chosen < 0 ? null : WorldMaps.All[chosen];

    public void Aim(uint seed, Relief land, LandShape shape, Rect2 view, bool wait, Remains? remains, ImmutableArray<BuiltTrack> built)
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
        bool right = shown != null && shown.Seed == seed && shown.Shape == shape && shown.Map == Map && shown.Remains == remains;
        // The workshop makes other land for the same world. The old sheet stays until the new one is ready.
        if (right && shown!.Relief == land && shown.Land.Pitch == pitch && shown.Area.Encloses(view.Grow(Splats.Reach)) && (remains == null || shown.Built == built)) return;
        // Another world or another map must not wait for a worker.
        wait |= !right;
        if (!wait && work != null) return;
        var map = Map;
        long left = (long)Math.Floor(centre.X / pitch) - Side / 2, bottom = (long)Math.Floor(centre.Y / pitch) - Side / 2;
        // After building only the roads change.
        var same = right && shown!.Relief == land && shown.Land.Pitch == pitch && shown.Area.Encloses(view.Grow(Splats.Reach)) ? shown : null;
        work = Task.Run(() => WithRoads(same ?? Prepare(seed, land, shape, map, left, bottom, pitch), remains, built));
        if (!wait) return;
        Show(work.Result);
        work = null;
    }

    private static Sheet Prepare(uint seed, Relief land, LandShape shape, WorldMap? map, long left, long bottom, double pitch)
    {
        var colors = new byte[Side * Side];
        if (map != null)
            for (int i = 0; i < colors.Length; i++)
                colors[i] = (byte)(map.At(seed, (left + i % Side + 0.5) * pitch, (bottom + i / Side + 0.5) * pitch) * 255);
        return new(seed, land, shape, map, new(seed, land, left, bottom, Side, pitch), colors, null, [], [], 1);
    }

    private static Sheet WithRoads(Sheet sheet, Remains? remains, ImmutableArray<BuiltTrack> built)
    {
        double size = Side * sheet.Land.Pitch, range = Math.Max(8, 2.5 * size / Fine);
        return sheet with { Remains = remains, Built = built, Range = (float)range, Roads = remains?.Picture(sheet.Land.Left, sheet.Land.Bottom, size, Fine, range, built) ?? [] };
    }

    private void Show(Sheet sheet)
    {
        shown = sheet;
        void Set(string name, Image.Format format, byte[] data) =>
            paint.SetShaderParameter(name, ImageTexture.CreateFromImage(Image.CreateFromData(Side, Side, false, format, data)));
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
        Set("shown", Image.Format.R8, sheet.Shown);
        if (sheet.Roads.Length > 0) paint.SetShaderParameter("roads", ImageTexture.CreateFromImage(Image.CreateFromData(Fine, Fine, false, Image.Format.Rg8, sheet.Roads)));
        paint.SetShaderParameter("road_range", sheet.Remains == null ? 0 : sheet.Range);
        paint.SetShaderParameter("corner", sheet.Area.Position);
        paint.SetShaderParameter("extent", sheet.Area.Size.X);
        // 0 without small craters.
        paint.SetShaderParameter("dents", unchecked((int)sheet.Relief.DentKey));
        paint.SetShaderParameter("shift", new Vector2(sheet.Land.Shift.X, sheet.Land.Shift.Y));
        paint.SetShaderParameter("show_map", sheet.Map != null);
    }
}
