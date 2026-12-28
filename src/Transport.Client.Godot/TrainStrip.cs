using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;

// A train as a picture in its window, seen from the side with the locomotive at the left. Under each vehicle stands what
// it holds, and a click on one tells more. It draws the models of the map in a small world of their own, and only the
// part of the train that is not scrolled away.
internal partial class TrainStrip : VBoxContainer
{
    // Pixels for one vehicle, the picture and everything together, and metres of a vehicle.
    private const int Step = 86, High = 60, Tall = 118;
    private const float Length = 13;
    // Shines on the side that the picture shows.
    private static readonly Vector3 Sun = new Vector3(0.35f, 0.75f, -0.75f).Normalized();
    private static readonly Vector3 Eye = new Vector3(0, 0.36f, -1).Normalized();
    // Twice as fine as the screen, so that thin ink stays smooth.
    private const int Fine = 2;

    private readonly SubViewport view = new() { OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Msaa4X };
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Size = High * Length / Step };
    private readonly Node3D models = new();
    private readonly ShaderMaterial paint = Ink.Posed(Sun);
    private readonly ScrollContainer scroll = new() { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly Row row;
    private readonly Label name = Ui.Label(Ui.Strong, ""), facts = new();
    private TrainView? train;
    private ImmutableArray<WagonView> wagons = [];
    private bool burnsCoal;
    // The vehicle that the player inspects.
    private int picked;
    private string drawn = "";
    public TrainModels? Models { get; set; }

    public TrainStrip()
    {
        row = new(this);
        AddThemeConstantOverride("separation", 0);
        scroll.AddChild(row);
        foreach (var part in new Node[] { view, scroll, name, facts }) AddChild(part);
        var lamp = new DirectionalLight3D();
        lamp.LookAtFromPosition(Sun, Vector3.Zero);
        foreach (var part in new Node[] { camera, lamp, models }) view.AddChild(part);
        camera.Current = true;
    }

    // For another train.
    public void Reset() => (picked, drawn, scroll.ScrollHorizontal) = (0, "", 0);

    private int Engines => train!.Locomotive ? 1 : 0;
    private int Count => Engines + wagons.Length;
    private WagonView? WagonAt(int index) => index < Engines ? null : wagons[index - Engines];

    public void Display(TrainView shown, bool game)
    {
        (train, wagons, burnsCoal) = (shown, shown.Contents, game);
        if (Count == 0) return;
        picked = Math.Min(picked, Count - 1);
        var size = new Vector2(Count * Step, Tall);
        if (row.CustomMinimumSize != size) row.CustomMinimumSize = size;
        (string title, string told) = Tell(picked);
        if (name.Text != title) name.Text = title;
        if (facts.Text != told) facts.Text = told;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || train == null || Models == null || Count == 0 || scroll.Size.X < 1) return;
        int left = scroll.ScrollHorizontal, wide = (int)scroll.Size.X;
        int first = left / Step, last = Math.Min(Count - 1, (left + wide) / Step);
        string wanted = $"{left} {wide} {train.Id} {picked} {train.Coal:F1} {string.Join(';', Enumerable.Range(first, last - first + 1).Select(i => WagonAt(i) is { } w ? $"{w.Kind} {string.Join(',', w.Goods)}" : "engine"))} {Ink.Outline} {string.Join(',', Ink.Layers.Select((_, i) => Ink.Shows(i)))} {Ink.Worn}";
        if (drawn == wanted) return;
        drawn = wanted;
        Pose(first, last);
        view.Size = new Vector2I(wide, High) * Fine;
        // The picture looks towards positive z, so positive x, where vehicles face, is at the left.
        var middle = new Vector3(-(left + wide / 2f) * Length / Step, 2.9f, 0);
        camera.LookAtFromPosition(middle + Eye * 40, middle);
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        row.QueueRedraw();
    }

    private void Pose(int first, int last)
    {
        foreach (var child in models.GetChildren()) child.Free();
        for (int i = first; i <= last; i++)
        {
            var at = new Transform3D(Basis.Identity, new(-(i + 0.5f) * Length, 0, 0));
            if (WagonAt(i) is not { } wagon) { Put(Models!.EngineOf(train!), at); continue; }
            Put(Models!.WagonOf(wagon.Kind), at);
            foreach (var (resource, pose) in TrainModels.Heaps(wagon, at)) Put(Models.LoadOf(resource), pose);
        }

        void Put(Mesh mesh, Transform3D at)
        {
            var part = new MeshInstance3D { Mesh = mesh, Transform = at };
            models.AddChild(part);
            // The first surface is the paint and the others are pen strokes.
            part.SetSurfaceOverrideMaterial(0, paint);
        }
    }

    private (string Title, string Facts) Tell(int index)
    {
        if (WagonAt(index) is not { } wagon)
        {
            string speed = train!.SpeedUm > 0 ? $"Runs {Goods.Speed(train)}" : "Stands still";
            return (train.Engine!.Value.Title(), !burnsCoal ? speed : train.Coal > 0 ? $"{train.Coal:0.0} t of coal, enough for {train.Coal * Railway.KilometresPerTonne:0} km. {speed}" : "No coal. It takes some at any stop that has it");
        }
        int number = Enumerable.Range(0, index - Engines + 1).Count(i => wagons[i].Kind == wagon.Kind);
        string goods = wagon.Goods.IsEmpty ? "Empty" : string.Join(", ", wagon.Goods.Select(g => $"{g.Tonnes} t of {g.Resource.Name()}"));
        return ($"{wagon.Kind} wagon {number}, for {Goods.Carries(wagon.Kind)}", $"{goods}, {(wagon.Room == 0 ? "full" : $"room for {wagon.Room} t")}");
    }

    // The picture and what stands under each vehicle.
    private partial class Row : Control
    {
        private readonly TrainStrip owner;
        public Row(TrainStrip owner)
        {
            this.owner = owner;
            (MouseFilter, MouseDefaultCursorShape) = (MouseFilterEnum.Pass, CursorShape.PointingHand);
        }

        private int At(Vector2 place) => (int)(place.X / Step) is var i && place.X >= 0 && i < owner.Count ? i : -1;

        public override void _GuiInput(InputEvent input)
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click || owner.train == null || At(click.Position) is not (>= 0 and var index)) return;
            owner.picked = index;
            AcceptEvent();
        }

        public override string _GetTooltip(Vector2 place)
        {
            if (owner.train == null || At(place) is not (>= 0 and var index)) return "";
            var (title, facts) = owner.Tell(index);
            return $"{title}\n{facts}";
        }

        public override void _Draw()
        {
            if (owner.train is not { } train || owner.Count == 0) return;
            float left = owner.scroll.ScrollHorizontal, wide = owner.scroll.Size.X;
            for (int i = (int)left / Step; i < owner.Count && i * Step < left + wide; i++)
            {
                float x = i * Step, middle = x + Step / 2f;
                if (i == owner.picked) DrawRect(new(x + 1, 0, Step - 2, Size.Y - 4), new(Ui.Lit, 0.55f));
                if (owner.WagonAt(i) is { } wagon)
                {
                    var goods = wagon.Goods;
                    for (int g = 0; g < goods.Length; g++) Icon(middle + (g - (goods.Length - 1) / 2f) * 25, Pictures.Of(goods[g].Resource));
                    Gauge(x, [.. goods.Select(g => (g.Resource, (float)g.Tonnes))], Industry.WagonLoad);
                    Word(x, $"{wagon.Tonnes}/{Industry.WagonLoad} t");
                }
                else if (owner.burnsCoal)
                {
                    Icon(middle, Picture.Coal);
                    Gauge(x, [(Transport.Simulation.Resource.Coal, (float)train.Coal)], Railway.TankTonnes);
                    Word(x, $"{train.Coal:0.0}/{Railway.TankTonnes} t");
                }
            }
            // The rail below the wheels.
            DrawLine(new(0, High - 4), new(owner.Count * Step, High - 4), Ui.Ink, 1.5f);
            DrawTextureRect(owner.view.GetTexture(), new(left, 0, wide, High), false);
        }

        private void Icon(float x, Picture picture)
        {
            var at = new Vector2(x, High + 13);
            DrawCircle(at, 11, Ui.Dark, true, -1, true);
            Pictures.Draw(this, picture, at, 15, Ui.Dark);
        }

        private void Gauge(float x, (Transport.Simulation.Resource Resource, float Tonnes)[] goods, float most)
        {
            var box = new Rect2(x + 10, High + 28, Step - 20, 8);
            DrawRect(box, Ui.Ink, false, 1);
            float from = box.Position.X + 1, full = box.Size.X - 2;
            foreach (var (resource, tonnes) in goods)
            {
                float part = full * Math.Min(1, tonnes / most);
                DrawRect(new(from, box.Position.Y + 1, part, box.Size.Y - 2), Pictures.Tint(Pictures.Of(resource)));
                from += part;
            }
        }

        private void Word(float x, string text) => DrawString(Ui.Narrow, new(x, High + 51), text, HorizontalAlignment.Center, Step, 15, Ui.Ink);
    }
}
