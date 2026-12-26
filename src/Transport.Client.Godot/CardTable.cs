using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

// The player's hand at the left edge and the cards to choose from. A card slides out under the pointer and is dragged
// onto what receives it. Holds no game state.
internal partial class CardTable : Control
{
    // Raised when a card is released, with its number in the hand and the place on the screen.
    public event Action<int, Vector2>? Dropped;
    public event Action<int>? Taken;
    // Whether what lies at a place on the screen accepts a card. Null if nothing there could.
    public Func<int, Vector2, bool?> Accepts = (_, _) => null;
    private readonly VBoxContainer hand = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HBoxContainer choice = new();
    private readonly PopupWindow offer = new(closable: false), kinds = new("Which wagons?");
    private Action<WagonKind>? picked;
    private string built = "";
    private CardFace? ghost, source;
    // Number in the hand of the card that is being dragged.
    public int? Held { get; private set; }

    // The player decides what kind of wagons a card brings when it is played. Closing the window keeps the card.
    public void AskKind(Action<WagonKind> then) { picked = then; kinds.Open(); }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        hand.AddThemeConstantOverride("separation", 6);
        AddChild(hand);
        Ui.Pin(hand, LayoutPreset.CenterLeft, 0);

        choice.AddThemeConstantOverride("separation", 12);
        offer.Body.AddChild(choice);
        AddChild(offer);
        Ui.Pin(offer, LayoutPreset.CenterTop, 110);

        var line = new HBoxContainer();
        foreach (var kind in Industry.WagonKinds)
            line.AddChild(Ui.Button(kind.ToString(), $"For {Goods.Carries(kind)}", 80, () => { kinds.Close(); picked?.Invoke(kind); }));
        kinds.Body.AddChild(line);
        AddChild(kinds);
        Ui.Pin(kinds, LayoutPreset.Center);
    }

    public void Display(Industry industry)
    {
        string wanted = $"{string.Join(',', industry.Hand)} {industry.OffersMade} {string.Join(',', industry.Offers.Select(o => string.Join('/', o.Cards)))}";
        if (built == wanted) return;
        built = wanted;
        kinds.Close();
        Release();
        Clear(hand);
        Clear(choice);
        // Equal cards lie on one another. The first of them is played.
        foreach (var same in industry.Hand.Select((kind, i) => (Kind: kind, Number: i + 1)).GroupBy(c => c.Kind).OrderBy(g => g.Key))
        {
            int number = same.First().Number;
            var card = new CardFace(same.Key, same.Count()) { TooltipText = Industry.GoesOnPlace(same.Key) ? "Drag this card onto a place" : "Drag this card onto a depot" };
            card.Clicked += () => Lift(number, card);
            hand.AddChild(new Pocket(card));
        }
        if (industry.Offers.IsEmpty) { offer.Close(); return; }
        int more = industry.Offers.Length - 1;
        offer.Title = $"Contract completed. Choose a card{(more > 0 ? $"   {more} more to choose after this" : "")}";
        foreach (var (kind, i) in industry.Offers[0].Cards.Select((kind, i) => (kind, i)))
        {
            var card = new CardFace(kind);
            card.Clicked += () => Taken?.Invoke(i + 1);
            choice.AddChild(card);
        }
        offer.Open();

        static void Clear(Container box) { foreach (var child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); } }
    }

    private void Lift(int number, CardFace card)
    {
        Release();
        (Held, source) = (number, card);
        ghost = new(card.Kind) { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(ghost);
        Follow(GetGlobalMousePosition());
        card.Modulate = new(1, 1, 1, 0.4f);
    }

    // The card hangs above the pointer, so that it does not hide the target. Its edge says whether it can be played there.
    private void Follow(Vector2 at)
    {
        if (ghost == null || Held is not { } number) return;
        ghost.Position = at - new Vector2(CardFace.Area.X / 2, CardFace.Area.Y + 20);
        ghost.Edge(Accepts(number, at) switch { true => Ui.Allowed, false => Ui.Refused, null => Ui.Text });
    }

    private void Release()
    {
        if (source != null) source.Modulate = Colors.White;
        ghost?.QueueFree();
        (Held, ghost, source) = (null, null, null);
    }

    public override void _Input(InputEvent input)
    {
        if (Held is not { } number) return;
        if (input is InputEventMouseMotion motion) Follow(motion.Position);
        else if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } up)
        {
            Release();
            // Back over the hand the player changed their mind.
            if (!hand.GetGlobalRect().HasPoint(up.Position)) Dropped?.Invoke(number, up.Position);
            // The event goes on to the card, which else would keep the mouse.
        }
    }
}

// Holds a card at the edge of the screen, so that only its picture shows until the pointer is over it.
internal partial class Pocket : Control
{
    public const int Shown = 62;
    private readonly CardFace card;
    private Tween? slide;

    public Pocket(CardFace card)
    {
        this.card = card;
        (CustomMinimumSize, MouseFilter) = (new(Shown, CardFace.Area.Y), MouseFilterEnum.Ignore);
        card.Position = new(Shown - CardFace.Area.X, 0);
        AddChild(card);
        // Overlaps the edge of the screen a little, so that there is no gap to the left.
        card.MouseEntered += () => Slide(-8);
        card.MouseExited += () => Slide(Shown - CardFace.Area.X);
    }

    private void Slide(float to)
    {
        if (!IsInsideTree()) return;
        slide?.Kill();
        slide = CreateTween();
        slide.TweenProperty(card, "position:x", to, 0.14).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }
}

// One card with its name, its effect and its picture at the right. The number counts equal ones.
internal partial class CardFace : PanelContainer
{
    public static readonly Vector2 Area = new(214, 66);
    public CardKind Kind { get; }
    public event Action? Clicked;
    private readonly StyleBoxFlat box = Ui.Box(new(Ui.Fill, 1), 14, 6, 8, Ui.Text, 2);

    public CardFace(CardKind kind, int count = 1)
    {
        Kind = kind;
        (CustomMinimumSize, MouseDefaultCursorShape) = (Area, CursorShape.PointingHand);
        AddThemeStyleboxOverride("panel", box);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("separation", 0);
        foreach (var label in new[] { Ui.Label(kind.Title(), 15), Ui.Label(kind.Effect(), Ui.SmallSize, Ui.Quiet) })
        {
            (label.AutowrapMode, label.MouseFilter, label.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, MouseFilterEnum.Ignore, new(138, 0));
            words.AddChild(label);
        }
        line.AddChild(words);
        line.AddChild(new PictureView(Pictures.Of(kind), "", 34, Ui.Fill));
        AddChild(line);
        var badge = Ui.Badge();
        Ui.Count(badge, count, 2);
        (badge.SizeFlagsHorizontal, badge.SizeFlagsVertical) = (SizeFlags.ShrinkEnd, SizeFlags.ShrinkBegin);
        AddChild(badge);
        MouseEntered += () => box.BgColor = Ui.Hover;
        MouseExited += () => box.BgColor = Ui.Fill;
    }

    public void Edge(Color color) { if (box.BorderColor != color) box.BorderColor = color; }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        // The card can disappear at once, so without this the click would go on to the map.
        AcceptEvent();
        GetViewport().SetInputAsHandled();
        Clicked?.Invoke();
    }
}
