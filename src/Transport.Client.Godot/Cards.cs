using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;

// One card. A band at its left has the color and the picture of its kind, so a card can be told by that part alone.
// The one without a kind says that the player still has to choose.
internal partial class CardView : Control
{
    public const int Wide = 180, Tall = 216, Band = 38;
    public CardKind? Kind { get; }
    private bool lit;
    // Outlined in gold.
    public bool Lit { get => lit; set { if (lit != value) { lit = value; QueueRedraw(); } } }

    public CardView(CardKind? kind)
    {
        (Kind, Theme, Size, CustomMinimumSize) = (kind, Ui.PaperTheme, new(Wide, Tall), new(Wide, Tall));
        PivotOffset = Size / 2;
        MouseFilter = MouseFilterEnum.Ignore;
        var card = kind is { } known ? Railway.CardOf(known) : null;
        var words = new VBoxContainer { Position = new(Band + 11, 10), Size = new(Wide - Band - 20, Tall - 20), MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 6);
        words.AddChild(Wrapped(Ui.Strong, card?.Title ?? "Choose a card"));
        words.AddChild(Ui.Rule());
        words.AddChild(Wrapped(Ui.Note, card?.Text ?? "The city has passed a checkpoint. Click to see three cards"));
        words.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        if (card != null) words.AddChild(Ui.Label($"Drop on {Goal(card.Target)}", 14, new Color(Ui.Ink, 0.7f)));
        AddChild(words);
    }

    public static string Goal(CardTarget target) => target switch { CardTarget.Place => "a place", CardTarget.Storage => "a storage", _ => "any train" };

    private static Label Wrapped(string kind, string text)
    {
        var label = Ui.Label(kind, text);
        (label.AutowrapMode, label.MouseFilter) = (TextServer.AutowrapMode.WordSmart, MouseFilterEnum.Ignore);
        return label;
    }

    public static Picture PictureOf(CardKind? kind) => kind switch
    {
        CardKind.DeeperShaft => Picture.DeeperShaft, CardKind.SecondGood => Picture.SecondGood, CardKind.BiggerStorage => Picture.BiggerStorage,
        CardKind.LongerReach => Picture.LongerReach, CardKind.BetterBoilers => Picture.BetterBoilers, CardKind.BiggerWagons => Picture.BiggerWagons, _ => Picture.Cards
    };

    public override void _Draw()
    {
        var picture = PictureOf(Kind);
        DrawRect(new(3, 4, Size), new(Ui.Dark, 0.35f));
        DrawRect(new(Vector2.Zero, Size), Ui.Paper);
        DrawRect(new(0, 0, Band, Size.Y), Pictures.Tint(picture));
        DrawRect(new(Vector2.Zero, Size), Lit || Kind == null ? Ui.Lit : Ui.Ink, false, Lit || Kind == null ? 3 : 1.5f, true);
        var middle = new Vector2(Band / 2f, 23);
        DrawCircle(middle, 16, Ui.Dark, true, -1, true);
        Pictures.Draw(this, picture, middle, 22, Ui.Dark);
    }
}

// Something on the map that a card can be dropped on, on the screen.
internal readonly record struct CardSpot(int Id, Vector2 At, float Radius);

// The cards of the player. They lie at the right edge with a fifth of each in view. The one below the pointer slides out, and the player
// drags it onto the map. Everything that it fits gets a ring.
internal partial class CardHand : Control
{
    private const float Shown = 0.2f, Tilt = 4, Usual = 48, Margin = 12, DragFrom = 6;
    private readonly List<CardView> cards = [];
    private ImmutableArray<CardKind> known = [];
    private bool asks;
    private CardView? over, held;
    private Vector2 pressed;
    private bool dragged;
    private float top, bottom;
    private CardSpot[] spots = [];
    private CardSpot? aimed;
    public event Action? ChoiceWanted;
    // Without a target when the card was let go somewhere else.
    public event Action<CardKind, int?>? Dropped;
    // Finds the targets of a card.
    public Func<CardKind, CardSpot[]> Find { get; set; } = _ => [];
    public bool Dragging => held != null && dragged;

    public CardHand()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseForcePassScrollEvents = false;
    }

    // Choice tells whether the player still has to choose a card. The space ends between two heights.
    public void Display(ImmutableArray<CardKind> hand, bool choice, float from, float to)
    {
        (top, bottom) = (from, to);
        if (choice == asks && hand.SequenceEqual(known)) return;
        (asks, known, over) = (choice, hand, null);
        Cancel();
        // Cards that stay keep their place, so that they move and do not jump.
        var left = cards.ToList();
        cards.Clear();
        foreach (var kind in (choice ? new CardKind?[] { null } : []).Concat(hand.Select(k => (CardKind?)k)))
        {
            var card = left.Find(c => c.Kind == kind);
            if (card != null) left.Remove(card);
            else AddChild(card = new(kind) { Position = new(Size.X + 20, (from + to - CardView.Tall) / 2) });
            cards.Add(card);
        }
        foreach (var gone in left) { RemoveChild(gone); gone.QueueFree(); }
        Order();
    }

    // Later cards lie on top of earlier ones, and the one that is out on top of all.
    private void Order()
    {
        for (int i = 0; i < cards.Count; i++) MoveChild(cards[i], i);
        if ((held ?? over) is { } first) MoveChild(first, -1);
    }

    // Puts a card back that is on its way. Returns whether there was one.
    public bool Cancel()
    {
        if (held == null) return false;
        (held, dragged, spots, aimed) = (null, false, [], null);
        QueueRedraw();
        return true;
    }

    private Vector2 Rest(int index)
    {
        // Many cards in a low window also need the edge beside the small map.
        float end = top + CardView.Tall + Usual * (cards.Count - 1) > bottom ? Size.Y - Margin : bottom;
        float room = Math.Max(0, end - top - CardView.Tall), step = cards.Count < 2 ? 0 : Math.Min(Usual, room / (cards.Count - 1));
        return new(Size.X - CardView.Wide * Shown, top + (room - step * (cards.Count - 1)) / 2 + step * index);
    }

    private CardView? Below(Vector2 at)
    {
        // A card that is out covers the others.
        if (over is { } first && cards.IndexOf(first) is >= 0 and var o && new Rect2(Size.X - CardView.Wide - Margin, Rest(o).Y, CardView.Wide + Margin, CardView.Tall).HasPoint(at) && at.X < Size.X - CardView.Wide * Shown) return first;
        for (int i = cards.Count - 1; i >= 0; i--) if (new Rect2(Rest(i), CardView.Wide, CardView.Tall).HasPoint(at)) return cards[i];
        return null;
    }

    // Only the cards take the pointer. Everything else belongs to the map.
    public override bool _HasPoint(Vector2 point) => held != null || Below(point) != null;

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseMotion motion)
        {
            if (held is not { } card) { Over(Below(motion.Position)); return; }
            if (!motion.ButtonMask.HasFlag(MouseButtonMask.Left)) { Cancel(); return; }
            if (card.Kind != null && pressed.DistanceTo(motion.Position) >= DragFrom) dragged = true;
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button)
        {
            (held, pressed, dragged) = (Below(button.Position), button.Position, false);
            Order();
        }
        AcceptEvent();
    }

    // Godot does not always tell a control that the button went up somewhere else.
    public override void _Input(InputEvent input)
    {
        if (held is not { } card || input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } button) return;
        Aim(button.Position);
        var (moved, goal) = (dragged, aimed);
        Cancel();
        Over(Below(button.Position));
        if (card.Kind is not { } kind) ChoiceWanted?.Invoke();
        else if (moved) Dropped?.Invoke(kind, goal?.Id);
    }

    public override void _Notification(int what) { if (what == NotificationMouseExit && held == null) Over(null); }

    private void Over(CardView? card)
    {
        if (over == card) return;
        over = card;
        Order();
    }

    // The closest target below the pointer. They move with the map and with time.
    private void Aim(Vector2 pointer)
    {
        spots = dragged && held?.Kind is { } kind ? Find(kind) : [];
        aimed = spots.Where(s => s.At.DistanceTo(pointer) <= s.Radius).OrderBy(s => s.At.DistanceTo(pointer)).Select(s => (CardSpot?)s).FirstOrDefault();
    }

    public override void _Process(double delta)
    {
        var pointer = GetLocalMousePosition();
        float share = 1 - MathF.Exp(-14 * (float)delta);
        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            bool moving = card == held && dragged, first = card == held || held == null && card == over;
            var goal = Rest(i);
            if (first) goal.X = Size.X - CardView.Wide - Margin;
            card.Lit = first;
            float turn = first ? 0 : i % 2 == 0 ? -Tilt : Tilt;
            // On its way it is small and keeps beside the pointer, so that it does not hide its target.
            float size = moving ? 0.6f : 1;
            if (moving) goal = pointer + new Vector2(18, 18) - card.PivotOffset * (1 - size);
            card.Position = moving ? goal : card.Position.Lerp(goal, share);
            card.RotationDegrees = Mathf.Lerp(card.RotationDegrees, turn, share);
            card.Scale = card.Scale.Lerp(Vector2.One * size, share);
        }
        if (!Dragging) return;
        Aim(pointer);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var spot in spots)
        {
            bool chosen = spot.Id == aimed?.Id;
            DrawCircle(spot.At, spot.Radius, new(Ui.Lit, chosen ? 0.35f : 0.12f), true, -1, true);
            DrawArc(spot.At, spot.Radius, 0, Mathf.Tau, 48, Ui.Dark, chosen ? 7 : 5, true);
            DrawArc(spot.At, spot.Radius, 0, Mathf.Tau, 48, Ui.Lit, chosen ? 4 : 2.5f, true);
        }
    }
}

// The window in the middle of the screen where the player chooses one of three cards. Nothing else can be clicked while it is open.
internal partial class CardPicker : ColorRect
{
    private readonly PopupWindow window = new("Choose a card", false);
    private readonly HBoxContainer row = new() { Alignment = BoxContainer.AlignmentMode.Center };
    private ImmutableArray<CardKind> offered = [];
    private int shown = -1;
    public event Action<CardKind>? Chosen;

    public CardPicker()
    {
        (Color, Visible, MouseForcePassScrollEvents) = (new(Ui.Dark, 0.35f), false, false);
        SetAnchorsPreset(LayoutPreset.FullRect);
        row.AddThemeConstantOverride("separation", 20);
        window.Body.AddChild(row);
        var last = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        last.AddChild(Ui.Button("Decide later", "The choice waits at the right edge (Esc)", 140, Hide));
        window.Body.AddChild(new Control { CustomMinimumSize = new(0, 4) });
        window.Body.AddChild(last);
        AddChild(window);
    }

    public void Open()
    {
        Show();
        window.Open();
        Ui.Pin(window, LayoutPreset.Center);
    }

    public new void Hide()
    {
        window.Close();
        base.Hide();
    }

    // Shows the next three cards when several checkpoints wait.
    public void Display(Railway railway)
    {
        if (!Visible) return;
        if (railway.Offer.IsEmpty) { Hide(); return; }
        int checkpoint = railway.Cards.Chosen + 1;
        if (checkpoint == shown && railway.Offer.SequenceEqual(offered)) return;
        (shown, offered) = (checkpoint, railway.Offer);
        window.Subtitle = $"{City.Stages[checkpoint].People:N0} people. Checkpoint {checkpoint} of {City.Checkpoints}";
        foreach (var child in row.GetChildren()) { row.RemoveChild(child); child.QueueFree(); }
        foreach (var kind in offered)
        {
            var card = new CardView(kind) { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            card.MouseEntered += () => card.Lit = true;
            card.MouseExited += () => card.Lit = false;
            card.GuiInput += input => { if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) Chosen?.Invoke(kind); };
            row.AddChild(card);
        }
    }
}
