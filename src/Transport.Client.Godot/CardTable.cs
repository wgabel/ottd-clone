using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// The player's hand and the cards to choose from. A card is dragged from the hand onto its target. Holds no game state.
internal partial class CardTable : Control
{
    // Raised when a card is released, with its number in the hand and the place on the screen.
    public event Action<int, Vector2>? Dropped;
    public event Action<int>? Taken;
    private readonly HBoxContainer hand = new(), choice = new();
    private readonly PanelContainer offer = new();
    private readonly Label title = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private string built = "";
    private PanelContainer? ghost;
    // Number in the hand of the card that is being dragged.
    public int? Held { get; private set; }
    public int InHand => hand.GetChildCount();
    private readonly PanelContainer kinds = new() { Visible = false };
    private Action<WagonKind>? picked;
    // The player decides what kind of wagons a card brings when it is played.
    public void AskKind(Action<WagonKind> then) { picked = then; kinds.Show(); }
    public bool Asking => kinds.Visible;
    public void Pick(WagonKind kind) { kinds.Hide(); picked?.Invoke(kind); }
    public int OnOffer => offer.Visible ? choice.GetChildCount() : 0;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        hand.AddThemeConstantOverride("separation", 8);
        hand.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom, LayoutPresetMode.Minsize, 18);
        (hand.GrowHorizontal, hand.GrowVertical) = (GrowDirection.Both, GrowDirection.Begin);
        // Above the playback buttons, which end below.
        (hand.OffsetTop, hand.OffsetBottom) = (hand.OffsetTop - 62, hand.OffsetBottom - 62);
        AddChild(hand);
        offer.AddThemeStyleboxOverride("panel", GameBar.Panel("142638f4", 18, 14));
        offer.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 110);
        offer.GrowHorizontal = GrowDirection.Both;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        choice.AddThemeConstantOverride("separation", 12);
        choice.Alignment = BoxContainer.AlignmentMode.Center;
        column.AddChild(title);
        column.AddChild(choice);
        offer.AddChild(column);
        AddChild(offer);
        offer.Hide();
        kinds.AddThemeStyleboxOverride("panel", GameBar.Panel("142638f4", 18, 14));
        kinds.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        (kinds.GrowHorizontal, kinds.GrowVertical) = (GrowDirection.Both, GrowDirection.Both);
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 10);
        line.AddChild(new Label { Text = "Which wagons?" });
        foreach (var kind in Industry.WagonKinds) line.AddChild(GameBar.Button(kind.ToString(), $"For {Goods.Carries(kind)}", 80, () => Pick(kind)));
        line.AddChild(GameBar.Button("Cancel", "Keep the card", 60, kinds.Hide));
        kinds.AddChild(line);
        AddChild(kinds);
    }

    public void Display(Industry industry)
    {
        string wanted = $"{string.Join(',', industry.Hand)} {industry.OffersMade} {string.Join(',', industry.Offers.Select(o => string.Join('/', o.Cards)))}";
        if (built == wanted) return;
        built = wanted;
        kinds.Hide();
        Release();
        Clear(hand);
        Clear(choice);
        for (int i = 0; i < industry.Hand.Length; i++)
        {
            int number = i + 1;
            var card = Card(industry.Hand[i], 118, 76);
            card.TooltipText = Industry.GoesOnPlace(industry.Hand[i]) ? "Drag this card onto a place" : "Drag this card onto a depot";
            card.MouseDefaultCursorShape = CursorShape.PointingHand;
            card.GuiInput += input => { if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Lift(number, industry.Hand[number - 1]); };
            hand.AddChild(card);
        }
        offer.Visible = !industry.Offers.IsEmpty;
        if (!offer.Visible) return;
        int more = industry.Offers.Length - 1;
        title.Text = $"Contract completed. Choose a card.{(more > 0 ? $"   {more} more to choose after this" : "")}";
        for (int i = 0; i < industry.Offers[0].Cards.Length; i++)
        {
            int number = i + 1;
            var kind = industry.Offers[0].Cards[i];
            var card = Card(kind, 148, 104);
            card.MouseDefaultCursorShape = CursorShape.PointingHand;
            card.MouseEntered += () => card.AddThemeStyleboxOverride("panel", Face(kind, true));
            card.MouseExited += () => card.AddThemeStyleboxOverride("panel", Face(kind, false));
            card.GuiInput += input =>
            {
                if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                // The card disappears at once, so without this the click would go on to the map.
                GetViewport().SetInputAsHandled();
                Taken?.Invoke(number);
            };
            choice.AddChild(card);
        }
        // Containers measure their content on the next frame.
        Callable.From(offer.ResetSize).CallDeferred();

        static void Clear(Container box) { foreach (var child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); } }
    }

    // Each kind has a color of its own, away from the red and green of signals.
    private static StyleBoxFlat Face(CardKind kind, bool bright)
    {
        var box = GameBar.Panel(kind switch { CardKind.Track => "8d6f4f", CardKind.Locomotive => "4d7590", CardKind.Wagons => "a8713c", CardKind.People => "a8527a", CardKind.Equipment => "76609c", _ => "5a6a8c" }, 10, 8, 8);
        if (bright) box.BgColor = box.BgColor.Lightened(0.18f);
        box.BorderColor = new Color("f3e4c2");
        box.SetBorderWidthAll(2);
        return box;
    }

    private static PanelContainer Card(CardKind kind, int width, int height)
    {
        var card = new PanelContainer { CustomMinimumSize = new(width, height) };
        card.AddThemeStyleboxOverride("panel", Face(kind, false));
        var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        foreach (var (line, size) in new[] { (kind.Title(), 17), (kind.Effect(), 13) })
        {
            var label = new Label { Text = line, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new(width - 24, 0) };
            label.AddThemeFontSizeOverride("font_size", size);
            text.AddChild(label);
        }
        card.AddChild(text);
        return card;
    }

    private void Lift(int number, CardKind kind)
    {
        Release();
        Held = number;
        ghost = Card(kind, 118, 76);
        ghost.MouseFilter = MouseFilterEnum.Ignore;
        ghost.Modulate = new(1, 1, 1, 0.85f);
        AddChild(ghost);
        Follow(GetGlobalMousePosition());
        hand.GetChild<Control>(number - 1).Modulate = new(1, 1, 1, 0.3f);
    }

    // The card hangs above the pointer, so that it does not hide the target.
    private void Follow(Vector2 at) { if (ghost != null) ghost.Position = at - new Vector2(59, 96); }

    private void Release()
    {
        if (Held is { } held && held <= hand.GetChildCount()) hand.GetChild<Control>(held - 1).Modulate = Colors.White;
        Held = null;
        ghost?.QueueFree();
        ghost = null;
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
            GetViewport().SetInputAsHandled();
        }
    }

    // For checks. The same events as from the mouse.
    public void Take(int number) => Click(choice.GetChild<Control>(number - 1), true);
    public void Drag(int number, Vector2 to)
    {
        Click(hand.GetChild<Control>(number - 1), true);
        _Input(new InputEventMouseMotion { Position = to });
        _Input(new InputEventMouseButton { Pressed = false, ButtonIndex = MouseButton.Left, Position = to });
    }
    private static void Click(Control on, bool down) => on.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { Pressed = down, ButtonIndex = MouseButton.Left });
}
