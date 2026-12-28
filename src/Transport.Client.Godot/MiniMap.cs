using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Transport.Simulation;
using Transport.World;

// The whole country in a corner, for planning lines. A click moves the view there. Shown only in worlds with actors.
internal partial class MiniMap : Control
{
    private const int Side = 236, Pixels = 118;
    public event Action<Vector2>? Chosen;
    private Railway? railway;
    private Rect2 country;
    // Outlines of cells inside the picture.
    private (int Cell, Vector2[] Outline)[] cells = [];
    private Vector2[] view = [];
    private Vector2[] trains = [];
    private Relief? land;
    private Texture2D? picture;
    private Task<Image>? work;
    private Vector2[][] lines = [];
    private RailMap? drawn;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, 18);
        (OffsetLeft, OffsetTop) = (OffsetRight - Side, OffsetBottom - Side);
        TooltipText = "Click to go there";
        Hide();
    }

    // In a narrow window the toolbar reaches below the map, which then moves up.
    public void Avoid(Control bar)
    {
        float bottom = bar.GetGlobalRect().End.X > GetViewport().GetVisibleRect().Size.X - 18 - Side ? -18 - bar.Size.Y - 8 : -18;
        if (OffsetBottom != bottom) (OffsetTop, OffsetBottom) = (bottom - Side, bottom);
    }

    // Only the parts of the state that this map shows.
    public void Display(Railway game, IReadOnlyList<TrainView> all, Vector2[] corners)
    {
        railway = game;
        Visible = !game.Industry.Actors.IsEmpty;
        if (!Visible) return;
        if (!ReferenceEquals(land, game.Natural))
        {
            // Shaped land is too small to see here.
            land = game.Natural;
            var places = game.Industry.Actors.Select(a => new Vector2(a.X, a.Y)).ToArray();
            var box = new Rect2(places[0], Vector2.Zero);
            foreach (var place in places) box = box.Expand(place);
            float size = Math.Max(box.Size.X, box.Size.Y) + 900;
            country = new(box.GetCenter() - Vector2.One * size / 2, Vector2.One * size);
            Vector2[] frame = [Vector2.Zero, new(Side, 0), new(Side, Side), new(0, Side)];
            cells = [.. Enumerable.Range(0, game.Cells.All.Length).SelectMany(i =>
            {
                Vector2[] corners = [.. game.Cells.Outline(i).Select(c => On(new((float)c.X, (float)c.Y)))];
                return Geometry2D.IntersectPolygons(corners, frame).Where(p => p.Length > 2).Select(p => (i, p));
            })];
            var (relief, area) = (land, country);
            picture = null;
            work = Task.Run(() => Paint(relief, area));
        }
        if (work is { IsCompleted: true }) { picture = ImageTexture.CreateFromImage(work.Result); work = null; }
        if (!ReferenceEquals(drawn, game.Map))
        {
            drawn = game.Map;
            lines = [.. game.Tracks.Select(t => Enumerable.Range(0, t.Path.Spans.All(s => s.Curvature == 0) ? 2 : 9)
                .Select(i => t.Path.PointAt(t.Path.LengthMm * i / (t.Path.Spans.All(s => s.Curvature == 0) ? 1 : 8))).Select(p => new Vector2((float)p.X, (float)p.Y)).ToArray())];
        }
        view = corners;
        trains = [.. all.Select(t => game.PoseInTrain(t.Id, 0)).OfType<RailPose>().Select(p => new Vector2((float)p.X, (float)p.Y))];
        QueueRedraw();
    }

    // Nothing can be built on rock and water. The rest gets lighter with its height, and craters are dark.
    private static Image Paint(Relief land, Rect2 area)
    {
        var image = Image.CreateEmpty(Pixels, Pixels, false, Image.Format.Rgb8);
        for (int y = 0; y < Pixels; y++)
            for (int x = 0; x < Pixels; x++)
            {
                var p = area.Position + area.Size * new Vector2(x + 0.5f, y + 0.5f) / Pixels;
                var at = land.At(p.X, p.Y);
                image.SetPixel(x, y, at.Rock ? new Color("6d6468") : at.Water ? new Color("3f7f9f") : at.Height < -2 ? new Color("23343c") : new Color("2f4a4c").Lerp(new Color("8a8f6c"), Math.Max(0, (float)at.Height) / (Math.Max(0, (float)at.Height) + 30)));
            }
        return image;
    }

    private Vector2 On(Vector2 place) => (place - country.Position) / country.Size * Side;

    public override void _Draw()
    {
        if (railway == null) return;
        DrawRect(new(Vector2.Zero, Size), Ui.Dark);
        if (picture != null) DrawTextureRect(picture, new(Vector2.Zero, Size), false);
        // Rifts are filled, and a controlled one is paler.
        foreach (var (cell, outline) in cells)
        {
            if (railway.Rifts.FirstOrDefault(r => r.Cell == cell) is { } rift) DrawColoredPolygon(outline, new(new Color(Tint(rift.Kind)), railway.StageOf(rift) == RiftStage.Controlled ? 0.35f : 0.7f));
            DrawPolyline([.. outline, outline[0]], new(Ui.Text, 0.22f), 1, true);
        }
        foreach (var line in lines) DrawPolyline([.. line.Select(On)], new Color("fff4cd"), 2, true);
        foreach (var a in railway.Industry.Actors)
        {
            var at = On(new(a.X, a.Y));
            DrawCircle(at, 9, Ui.Dark);
            DrawCircle(at, 7.5f, new Color(Tint(a.Kind)));
            DrawString(Ui.Narrow, at + new Vector2(-8, 4.5f), Letter(a.Kind), HorizontalAlignment.Center, 16, 12, Ui.Dark);
        }
        // Where the Wanderer goes next.
        if (railway.Industry.WandererNext is var (nx, ny)) DrawArc(On(new(nx, ny)), 7, 0, Mathf.Tau, 20, new Color("f2b8cf"), 1.5f, true);
        foreach (var train in trains) { DrawCircle(On(train), 4.5f, Ui.Dark); DrawCircle(On(train), 3.2f, Ui.Lit); }
        if (view.Length == 4)
        {
            // Corners come in reading order. What lies outside the picture is cut at its edge.
            var frame = new[] { view[0], view[1], view[3], view[2], view[0] }.Select(v => On(v).Clamp(Vector2.Zero, Size)).ToArray();
            DrawPolyline(frame, Colors.White, 1.5f, true);
        }
        DrawRect(new(Vector2.Zero, Size), new(Ui.Line, 0.7f), false, 1);
    }

    private static string Letter(ActorKind kind) => kind switch { ActorKind.CoalMine => "C", ActorKind.IronMine => "I", ActorKind.Steelworks => "W", ActorKind.City => "T", ActorKind.Farm => "F", ActorKind.Homestead => "Y", ActorKind.ScrapPile => "P", ActorKind.OilWell => "O", ActorKind.EngineWorks => "E", ActorKind.SwiftStation => "S", ActorKind.ChangingStation => "X", ActorKind.LeadenStation => "L", ActorKind.TitanWreck => "U", ActorKind.PortalStation => "V", ActorKind.Wanderer => "Z", _ => "K" };
    private static string Tint(RiftKind kind) => kind switch { RiftKind.Swift => "7fc4d4", RiftKind.Changing => "c48ac0", RiftKind.Leaden => "5c5668", RiftKind.Silent => "d8d4e4", _ => "6f8fd8" };
    private static string Tint(ActorKind kind) => kind switch { ActorKind.CoalMine => "b9b3c0", ActorKind.IronMine => "e08a5a", ActorKind.Steelworks => "8fc0dc", ActorKind.City => "f4f0e4", ActorKind.Homestead => "ffda66", ActorKind.Farm => "c9b45a", ActorKind.OilWell => "b08a6a", ActorKind.EngineWorks => "b9a8ea", ActorKind.Wanderer => "f2b8cf", >= ActorKind.SwiftStation => "cfd4f2", _ => "a08a7c" };

    public override void _GuiInput(InputEvent input)
    {
        Vector2? at = input switch
        {
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click => click.Position,
            InputEventMouseMotion motion when motion.ButtonMask.HasFlag(MouseButtonMask.Left) => motion.Position,
            _ => null
        };
        if (at is not { } p) return;
        Chosen?.Invoke(country.Position + p / Side * country.Size);
        AcceptEvent();
    }
}
