using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

// The player's hand and the cards to choose from. The hand is a deck folded at the left edge. A click pulls a card out
// and another one folds it back. Any card can be dragged onto what receives it. Holds no game state.
internal partial class CardTable : Control
{
    // How much of a folded card shows, and how far a pulled one stands from the edge.
    public const int Strip = 38;
    private const int Out = 12, Step = 70;
    // Raised when a card is released, with its number in the hand and the place on the screen.
    public event Action<int, Vector2>? Dropped;
    public event Action<int>? Taken;
    // Whether what lies at a place on the screen accepts a card. Null if nothing there could.
    public Func<int, Vector2, bool?> Accepts = (_, _) => null;
    // Later cards lie on earlier ones.
    private readonly List<(CardFace Card, int Number)> deck = [];
    private readonly Control hand = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HBoxContainer choice = new();
    private readonly PopupWindow offer = new(closable: false), kinds = new("Which wagons?");
    private Action<WagonKind>? picked;
    private string built = "";
    private CardFace? ghost, source, pulled;
    // A card under the held button that has not moved yet.
    private (CardFace Card, int Number, Vector2 At)? pressing;
    // Number in the hand of the card that is being dragged.
    public int? Held { get; private set; }

    // The player decides what kind of wagons a card brings when it is played. Closing the window keeps the card.
    public void AskKind(Action<WagonKind> then) { picked = then; kinds.Open(); }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(hand);
        hand.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        hand.Resized += () => Arrange(false);

        choice.AddThemeConstantOverride("separation", 16);
        offer.Body.AddChild(choice);
        AddChild(offer);
        Ui.Pin(offer, LayoutPreset.Center);

        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 8);
        foreach (var kind in Industry.WagonKinds)
            line.AddChild(Ui.Button(kind.ToString(), $"For {Goods.Carries(kind)}", 80, () => { kinds.Close(); picked?.Invoke(kind); }));
        kinds.Body.AddChild(line);
        AddChild(kinds);
    }

    public void Display(Industry industry)
    {
        string wanted = $"{string.Join(',', industry.Hand)} {industry.OffersMade} {string.Join(',', industry.Offers.Select(o => string.Join('/', o.Cards)))}";
        if (built == wanted) return;
        built = wanted;
        kinds.Close();
        Release();
        (pulled, pressing) = (null, null);
        deck.Clear();
        Clear(hand);
        Clear(choice);
        // Equal cards lie on one another. The first of them is played.
        foreach (var same in industry.Hand.Select((kind, i) => (Kind: kind, Number: i + 1)).GroupBy(c => c.Kind).OrderBy(g => g.Key))
        {
            int number = same.First().Number;
            var card = new CardFace(same.Key, same.Count());
            card.Clicked += () => pressing = (card, number, GetGlobalMousePosition());
            card.MouseEntered += () => Arrange(true);
            card.MouseExited += () => Arrange(true);
            deck.Add((card, number));
            hand.AddChild(card);
        }
        Arrange(false);
        if (industry.Offers.IsEmpty) { offer.Close(); return; }
        int more = industry.Offers.Length - 1;
        (offer.Title, offer.Subtitle) = ("Choose a card", more > 0 ? $"Contract completed / {more} more after this" : "Contract completed");
        foreach (var (kind, i) in industry.Offers[0].Cards.Select((kind, i) => (kind, i)))
        {
            var card = new CardFace(kind);
            card.Clicked += () => Taken?.Invoke(i + 1);
            choice.AddChild(card);
        }
        offer.Open();

        static void Clear(Control box) { foreach (var child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); } }
    }

    // A large hand is folded tighter, so that it always fits between the bars.
    private void Arrange(bool smooth)
    {
        if (deck.Count == 0) return;
        float room = hand.Size.Y - TopBar.Tall - GameBar.Tall - CardFace.Area.Y - 20;
        float step = deck.Count == 1 ? 0 : Mathf.Min(Step, room / (deck.Count - 1)), top = (hand.Size.Y - step * (deck.Count - 1) - CardFace.Area.Y) / 2;
        for (int i = 0; i < deck.Count; i++)
        {
            var card = deck[i].Card;
            bool under = card.GetGlobalRect().HasPoint(GetGlobalMousePosition()) && GetViewport().GuiGetHoveredControl() == card;
            var to = new Vector2(card == pulled ? Out : Strip + (under ? 8 : 0) - CardFace.Area.X, top + i * step);
            card.Folded = card != pulled;
            if (smooth) card.Slide(to); else card.Position = to;
        }
    }

    // Null folds the deck.
    private void Pull(CardFace? card)
    {
        pulled = card;
        for (int i = 0; i < deck.Count; i++) hand.MoveChild(deck[i].Card, i);
        card?.MoveToFront();
        Arrange(true);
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
        ghost.Edge(Accepts(number, at) switch { true => Ui.Allowed, false => Ui.Refused, null => Ui.Line });
    }

    private void Release()
    {
        if (source != null) source.Modulate = Colors.White;
        ghost?.QueueFree();
        (Held, ghost, source) = (null, null, null);
    }

    public override void _Input(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                if (pressing is { } start && start.At.DistanceTo(motion.Position) > 6) { pressing = null; Lift(start.Number, start.Card); }
                Follow(motion.Position);
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } up:
                if (pressing is { } click) { pressing = null; Pull(pulled == click.Card ? null : click.Card); }
                else if (Held is { } number)
                {
                    // Back over the card the player changed their mind.
                    bool back = source!.GetGlobalRect().HasPoint(up.Position);
                    Release();
                    if (!back) Dropped?.Invoke(number, up.Position);
                    // The event goes on to the card, which else would keep the mouse.
                }
                break;
            // A click anywhere else folds the deck.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } down:
                if (pulled != null && !pulled.GetGlobalRect().HasPoint(down.Position)) Pull(null);
                break;
        }
    }
}

// One card: a washed out picture with a light edge, its name and its effect. The number counts equal ones.
internal partial class CardFace : PanelContainer
{
    public static readonly Vector2 Area = new(136, 190);
    private static readonly Dictionary<CardKind, Texture2D> images = [];
    public CardKind Kind { get; }
    // Raised as soon as the button goes down.
    public event Action? Clicked;
    private readonly StyleBoxFlat box = Ui.Box(Ui.Dark, 3, 3, 7, Ui.Line, 3);
    private readonly PanelContainer shade;
    private Tween? slide;
    // A folded card shows no words, because they would be cut.
    public bool Folded { set => shade.Visible = !value; }

    public CardFace(CardKind kind, int count = 0)
    {
        Kind = kind;
        (CustomMinimumSize, MouseDefaultCursorShape, SelfModulate) = (Area, CursorShape.PointingHand, Colors.White);
        AddThemeStyleboxOverride("panel", box);
        if (!images.TryGetValue(kind, out var image)) images[kind] = image = Ui.Image($"card-{kind.ToString().ToLowerInvariant()}");
        var picture = new TextureRect
        {
            Texture = image, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore, ClipContents = true
        };
        AddChild(picture);

        shade = new() { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkEnd, Theme = Ui.Theme };
        shade.AddThemeStyleboxOverride("panel", Ui.Box(new(Ui.Dark, 0.78f), 8, 5));
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        var name = Ui.Label(kind.Title().ToUpperInvariant(), 16);
        var effect = Ui.Label(Ui.Note, kind.Effect());
        effect.AddThemeFontSizeOverride("font_size", 14);
        foreach (var label in new[] { name, effect })
        {
            (label.AutowrapMode, label.MouseFilter, label.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, MouseFilterEnum.Ignore, new(110, 0));
            words.AddChild(label);
        }
        shade.AddChild(words);
        AddChild(shade);

        // The corner that still shows when the card is folded.
        var corner = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkEnd, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        var badge = Ui.Badge();
        Ui.Count(badge, count);
        badge.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        corner.AddChild(badge);
        corner.AddChild(new PictureView(Pictures.Of(kind), "", 20, Ui.Dark, Ui.Text));
        AddChild(corner);
    }

    public void Edge(Color color) { if (box.BorderColor != color) box.BorderColor = color; }

    public void Slide(Vector2 to)
    {
        if (!IsInsideTree()) return;
        slide?.Kill();
        slide = CreateTween();
        slide.TweenProperty(this, "position", to, 0.16).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        // The card can disappear at once, so without this the click would go on to the map.
        AcceptEvent();
        GetViewport().SetInputAsHandled();
        Clicked?.Invoke();
    }
}
