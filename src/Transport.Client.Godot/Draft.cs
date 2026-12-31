using System;
using Transport.Presentation;
using Transport.World;

// Remembers the design that is being worked on in a workshop.
internal sealed class Draft(WorkshopKind kind)
{
    public event Action? Changed;

    public WorkshopKind Kind => kind;
    // The design of the player. The picture shows it or the old one that it is compared with.
    public IDesign Design { get; private set; } = kind.Usual;
    public bool Comparing { get; private set; }
    private IDesign Seen => Comparing ? kind.Old! : Design;
    public LandRecipe Land => Seen.Land;
    public GullyRecipe Gullies => Seen.Gullies;
    public RockPaint Rock => Seen.Paint;

    // Changing something always shows the own design again.
    public void Use(IDesign design)
    {
        (Design, Comparing) = (design, false);
        Changed?.Invoke();
    }

    public void Compare()
    {
        if (kind.Old == null) return;
        Comparing = !Comparing;
        Changed?.Invoke();
    }
}
