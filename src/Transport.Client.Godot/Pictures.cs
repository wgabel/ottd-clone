using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

internal enum Picture
{
    // Tools and what they build.
    Track, Signal, Buildings, Yard, Depot, Remove, Undo, Straight, Curved, Free, Beside, Double, Land, Higher, Lower, Smooth, SmallBrush, MiddleBrush, LargeBrush,
    // Lists and views.
    Train, Contracts, View, Left, Right, Map, Home,
    // Time and the game.
    Pause, Play, Menu, New, Open, Save, Report, Options, Close, Test,
    // What is there and what is missing.
    Yes, No,
    // Six dots on what can be dragged.
    Grip,
    // Cards.
    Wagons, Equipment, Faster, Longer, People,
    // Goods.
    Coal, Iron, Steel, Food, Scrap, Oil, BlackGlass, ColdLight, Skyiron, Ichor,
    // Land where the laws of nature are broken.
    Rift
}

// How a picture is drawn. Tint is its main color, which also stands for the thing elsewhere, for example in bars. Paint
// works in a square of Side by Side.
internal sealed record Art(string Tint, Action<Pen> Paint, float Side = 28);

// All pictures of the interface. To add one, name it in Picture and draw it here. Then every button, menu, window and
// card can show it. Shapes differ, so that color is never needed to tell two apart.
internal static class Pictures
{
    private const string Cream = "f2ead8", Track = "a9d3a4", Salmon = "f0917c", Yellow = "f6cf62", Blue = "86cfe8", Lilac = "a9b4ec", Orange = "f0964a", Earth = "d9b27c";

    private static readonly Dictionary<Picture, Art> all = new()
    {
        [Picture.Track] = new(Track, Rails),
        [Picture.Remove] = new(Track, p =>
        {
            Rails(p);
            foreach (var (width, color) in new[] { (9f, p.Back), (4.5f, p.Color(Orange)) })
            {
                p.Line(color, width, 5, 6, 23, 23);
                p.Line(color, width, 23, 6, 5, 23);
            }
        }),
        // Only for the button that adds goods for testing.
        [Picture.Test] = new(Orange, p =>
        {
            p.Box(p.Ink, 11, 3, 6, 22);
            p.Box(p.Ink, 3, 11, 22, 6);
        }),
        [Picture.Signal] = new(Salmon, p =>
        {
            p.Box(p.Ink, 12.6f, 16, 2.8f, 10);
            p.Box(p.Ink, 8, 25, 12, 2.4f);
            p.Box(p.Ink, 8, 1, 12, 17);
            p.Disc(p.Color("d8261c"), 14, 5.6f, 3.1f);
            p.Disc(p.Color("1f9c33"), 14, 13.2f, 3.1f);
        }),
        // A hall with a round roof between two wings.
        [Picture.Buildings] = new(Yellow, p =>
        {
            p.Box(p.Ink, 13, 0, 2, 6);
            p.Disc(p.Ink, 14, 11, 6.5f);
            p.Box(p.Ink, 1, 13, 26, 11);
            foreach (float x in new[] { 4f, 11.5f, 19 }) p.Box(p.Back, x, 16, 5, 8);
            p.Box(p.Ink, 0, 25, 28, 2.4f);
        }),
        // A crane over a heap of goods, beside a rail.
        [Picture.Yard] = new(Yellow, p =>
        {
            p.Box(p.Ink, 1, 2, 26, 3.6f);
            p.Box(p.Ink, 3.4f, 5, 2.6f, 18);
            p.Box(p.Ink, 22, 5, 2.6f, 18);
            p.Box(p.Ink, 13.2f, 5, 1.6f, 5);
            p.Box(p.Color(Orange), 10.5f, 9, 7, 4);
            p.Fill(p.Ink, 8, 23, 11.5f, 16.5f, 16.5f, 16.5f, 20, 23);
            p.Box(p.Ink, 1, 25.4f, 26, 1.8f);
        }),
        // A shed with a locomotive looking out of its gate.
        [Picture.Depot] = new(Lilac, p =>
        {
            p.Fill(p.Ink, 14, 1, 27, 9, 27, 24, 1, 24, 1, 9);
            p.Box(p.Back, 6, 11, 16, 13);
            p.Box(p.Ink, 9, 13, 10, 9);
            p.Box(p.Back, 10.8f, 14.8f, 6.4f, 3);
            p.Box(p.Ink, 1, 25.4f, 26, 1.8f);
        }),
        // A hill with a spade in it.
        [Picture.Land] = new(Earth, p =>
        {
            p.Fill(p.Ink, 0, 25, 7, 16, 14, 13, 21, 16, 28, 25);
            p.Line(p.Back, 5, 14, 5, 14, 19);
            p.Line(p.Ink, 2.6f, 14, 3, 14, 13);
            p.Box(p.Ink, 10, 1, 8, 2.6f);
            p.Fill(p.Color(Orange), 10, 11, 18, 11, 18, 17, 14, 21, 10, 17);
        }),
        [Picture.Higher] = new(Earth, p =>
        {
            p.Box(p.Ink, 3, 22, 22, 4);
            p.Box(p.Ink, 12, 9, 4, 10);
            p.Fill(p.Ink, 14, 2, 21, 11, 7, 11);
        }),
        [Picture.Lower] = new(Earth, p =>
        {
            p.Box(p.Ink, 3, 2, 22, 4);
            p.Box(p.Ink, 12, 9, 4, 10);
            p.Fill(p.Ink, 14, 26, 7, 17, 21, 17);
        }),
        // A bumpy slope below a smooth line.
        [Picture.Smooth] = new(Earth, p =>
        {
            p.Fill(p.Ink, 1, 26, 1, 21, 6, 15, 10, 19, 15, 12, 19, 16, 27, 10, 27, 26);
            p.Line(p.Color(Orange), 3, 1, 15, 8, 10, 17, 7, 27, 3);
        }),
        [Picture.SmallBrush] = new(Earth, p => p.Disc(p.Ink, 14, 14, 4)),
        [Picture.MiddleBrush] = new(Earth, p => p.Disc(p.Ink, 14, 14, 8)),
        [Picture.LargeBrush] = new(Earth, p => p.Disc(p.Ink, 14, 14, 13)),
        [Picture.Grip] = new(Cream, p =>
        {
            foreach (float x in new[] { 9.5f, 18.5f }) foreach (float y in new[] { 5f, 14, 23 }) p.Disc(p.Ink, x, y, 2.8f);
        }),
        [Picture.Undo] = new(Cream, p =>
        {
            p.Arc(p.Ink, 3.4f, 15, 16, 8.5f, -0.5f, 0.75f);
            p.Box(p.Ink, 9, 5.8f, 6.2f, 3.4f);
            p.Fill(p.Ink, 2, 7.5f, 11, 0.5f, 11, 14.5f);
        }),
        // Track between the places where the player clicks.
        // New track with its places to click, along track that is there already.
        [Picture.Beside] = new(Track, p =>
        {
            p.Arc(p.Color("7f8f86"), 3, 29, 29, 26, 1, 1.5f);
            p.Arc(p.Ink, 4, 29, 29, 15, 1.05f, 1.45f);
            Ends(p, 14.2f, 26.7f, 26.7f, 14.2f);
        }),
        // Two tracks with the way that trains take on each.
        [Picture.Double] = new(Track, p =>
        {
            p.Line(p.Ink, 3.4f, 8, 26, 8, 10);
            p.Fill(p.Ink, 8, 2, 13, 11, 3, 11);
            p.Line(p.Ink, 3.4f, 20, 2, 20, 18);
            p.Fill(p.Ink, 20, 26, 15, 17, 25, 17);
        }),
        [Picture.Straight] = new(Track, p =>
        {
            p.Line(p.Ink, 4, 5, 23, 23, 5);
            Ends(p, 5, 23, 23, 5);
        }),
        [Picture.Curved] = new(Track, p =>
        {
            for (int i = 1; i < 4; i++)
            {
                p.Disc(p.Ink, 5, 23 - 4.5f * i, 1.3f);
                p.Disc(p.Ink, 5 + 4.5f * i, 5, 1.3f);
            }
            p.Arc(p.Ink, 4, 23, 23, 18, 1, 1.5f);
            Ends(p, 5, 23, 5, 5, 23, 5);
        }),
        [Picture.Free] = new(Track, p =>
        {
            p.Line(p.Ink, 4, [.. Enumerable.Range(0, 21).Select(i => i / 20f).SelectMany(t => new[] { 3.5f + 21 * t, 14 - 8.5f * MathF.Sin(Mathf.Tau * t) })]);
            Ends(p, 3.8f, 14, 24.2f, 14);
        }),
        // A locomotive from the side.
        [Picture.Train] = new(Salmon, p =>
        {
            p.Box(p.Ink, 1, 3, 11, 3);
            p.Box(p.Ink, 2.5f, 5, 8, 14);
            p.Box(p.Back, 4.8f, 7.5f, 3.6f, 4.5f);
            p.Box(p.Ink, 10, 10, 15, 9);
            p.Box(p.Ink, 19, 4, 3.6f, 7);
            p.Fill(p.Ink, 24, 19, 28, 23, 22, 23);
            foreach (float x in new[] { 6.5f, 14, 21 }) { p.Disc(p.Back, x, 21.5f, 4.4f); p.Disc(p.Ink, x, 21.5f, 3.3f); }
        }),
        // A sheet with a seal.
        [Picture.Contracts] = new(Cream, p =>
        {
            p.Fill(p.Ink, 4, 2, 24, 2, 24, 26, 4, 26);
            p.Box(p.Back, 7.5f, 6.5f, 13, 2.2f);
            p.Box(p.Back, 7.5f, 11.5f, 13, 2.2f);
            p.Disc(p.Back, 18.5f, 20.5f, 5.4f);
            p.Disc(p.Color(Orange), 18.5f, 20.5f, 4);
        }),
        // An eye.
        [Picture.View] = new(Blue, p =>
        {
            p.Fill(p.Ink, 1, 14, 6, 8.5f, 14, 6, 22, 8.5f, 27, 14, 22, 19.5f, 14, 22, 6, 19.5f);
            p.Disc(p.Back, 14, 14, 5.6f);
            p.Disc(p.Ink, 14, 14, 3);
        }),
        [Picture.Left] = new(Blue, p => Turn(p, x => 28 - x)),
        [Picture.Right] = new(Blue, p => Turn(p, x => x)),
        [Picture.Map] = new(Blue, p =>
        {
            p.Fill(p.Ink, 1, 5, 9, 2, 9, 23, 1, 26);
            p.Fill(p.Ink, 10.2f, 2, 17.8f, 5, 17.8f, 26, 10.2f, 23);
            p.Fill(p.Ink, 19, 5, 27, 2, 27, 23, 19, 26);
            p.Line(p.Back, 2, 4, 20, 9, 15, 14, 17, 19, 11, 24, 8);
        }),
        [Picture.Home] = new(Blue, p =>
        {
            p.Fill(p.Ink, 14, 2, 27, 14, 1, 14);
            p.Box(p.Ink, 19, 3, 3.6f, 8);
            p.Box(p.Ink, 5, 14, 18, 12);
            p.Box(p.Back, 11.5f, 17, 5, 9);
        }),
        [Picture.Pause] = new(Cream, p =>
        {
            p.Box(p.Ink, 6, 4, 5.5f, 20);
            p.Box(p.Ink, 16.5f, 4, 5.5f, 20);
        }),
        [Picture.Play] = new(Cream, p => p.Fill(p.Ink, 7, 3, 24, 14, 7, 25)),
        [Picture.Menu] = new(Cream, p => { foreach (float y in new[] { 5f, 12.5f, 20 }) p.Box(p.Ink, 3, y, 22, 3.2f); }),
        [Picture.New] = new(Cream, p =>
        {
            p.Fill(p.Ink, 4, 2, 15, 2, 21, 8, 21, 26, 4, 26);
            p.Fill(p.Back, 15, 2, 15, 8, 21, 8);
            p.Disc(p.Back, 20, 20, 7.6f);
            p.Line(p.Ink, 3.4f, 20, 14, 20, 26);
            p.Line(p.Ink, 3.4f, 14, 20, 26, 20);
        }),
        [Picture.Open] = new(Cream, p =>
        {
            p.Fill(p.Ink, 2, 5, 11, 5, 13.5f, 8, 23, 8, 23, 11.5f, 7, 11.5f, 2, 22);
            p.Fill(p.Ink, 8.3f, 13, 27, 13, 22, 24, 3, 24);
        }),
        [Picture.Save] = new(Cream, p =>
        {
            p.Fill(p.Ink, 3, 3, 21, 3, 25, 7, 25, 25, 3, 25);
            p.Box(p.Back, 8, 3, 11, 7);
            p.Box(p.Ink, 14.5f, 4.2f, 2.8f, 4.6f);
            p.Box(p.Back, 7, 14.5f, 14, 10.5f);
            p.Box(p.Ink, 9.5f, 17, 9, 1.8f);
            p.Box(p.Ink, 9.5f, 21, 9, 1.8f);
        }),
        // Somebody says that something is wrong.
        [Picture.Report] = new(Cream, p =>
        {
            p.Fill(p.Ink, 2, 3, 26, 3, 26, 20, 14, 20, 7, 27, 7, 20, 2, 20);
            p.Box(p.Back, 12.4f, 6, 3.2f, 7);
            p.Box(p.Back, 12.4f, 14.6f, 3.2f, 3);
        }),
        [Picture.Options] = new(Cream, p =>
        {
            for (int i = 0; i < 3; i++)
            {
                float y = 6 + 8 * i, knob = new[] { 19f, 9f, 16f }[i];
                p.Box(p.Ink, 2, y - 1.2f, 24, 2.4f);
                p.Disc(p.Back, knob, y, 4.6f);
                p.Disc(p.Ink, knob, y, 3.4f);
            }
        }),
        [Picture.Close] = new(Cream, p => { p.Line(p.Ink, 3.4f, 6, 6, 22, 22); p.Line(p.Ink, 3.4f, 22, 6, 6, 22); }),
        [Picture.Yes] = new(Track, p => p.Line(p.Ink, 4.4f, 4, 15, 11, 22, 24, 6)),
        [Picture.No] = new(Salmon, p => { p.Line(p.Ink, 4.4f, 6, 6, 22, 22); p.Line(p.Ink, 4.4f, 22, 6, 6, 22); }),
        [Picture.Wagons] = new(Orange, p =>
        {
            p.Fill(p.Ink, 1, 7, 27, 7, 24.5f, 19, 3.5f, 19);
            foreach (float x in new[] { 9f, 17 }) p.Box(p.Back, x, 9, 2, 8);
            foreach (float x in new[] { 8f, 20 }) { p.Disc(p.Back, x, 21, 4.6f); p.Disc(p.Ink, x, 21, 3.5f); }
        }),
        [Picture.Equipment] = new(Lilac, p =>
        {
            Teeth(p, p.Ink, 14, 5.5f, 8, 8, 13);
            p.Disc(p.Ink, 14, 14, 9);
            p.Disc(p.Back, 14, 14, 4);
        }),
        [Picture.Faster] = new(Cream, p => { foreach (float x in new[] { 3f, 14 }) p.Fill(p.Ink, x, 4, x + 11, 14, x, 24); }),
        // A train that reaches out to both sides.
        [Picture.Longer] = new(Blue, p =>
        {
            p.Box(p.Ink, 8, 5, 12, 8);
            p.Box(p.Ink, 6, 19, 16, 3);
            p.Fill(p.Ink, 0, 20.5f, 7, 15.5f, 7, 25.5f);
            p.Fill(p.Ink, 28, 20.5f, 21, 15.5f, 21, 25.5f);
        }),
        [Picture.People] = new("f2b8cf", p =>
        {
            foreach (var (x, y, r) in new[] { (6f, 10f, 3.2f), (22, 10, 3.2f), (14, 7, 4.2f) })
            {
                p.Disc(p.Back, x, y, r + 1.4f);
                p.Disc(p.Ink, x, y, r);
                p.Fill(p.Back, x - r * 1.9f, 26, x - r * 1.5f, y + r + 0.4f, x + r * 1.5f, y + r + 0.4f, x + r * 1.9f, 26);
                p.Fill(p.Ink, x - r * 1.5f, 26, x - r * 1.2f, y + r + 1.4f, x + r * 1.2f, y + r + 1.4f, x + r * 1.5f, 26);
            }
        }),
        [Picture.Coal] = new("86cfe8", p =>
        {
            p.Shape("4f8fae", 3, 17, 1, 11, 6, 7, 11, 10, 12, 17);
            p.Shape("6fb9d8", 9, 17, 8, 9, 12, 2, 18, 7, 19, 15, 15, 18);
            p.Line(p.Color("d5f0fb"), 1.5f, 11, 9, 13, 5, 16, 8);
        }, 20),
        [Picture.Iron] = new("d9794a", p =>
        {
            foreach (var (x, y) in new[] { (6f, 13f), (14, 13), (10, 6.5f) })
            {
                p.Disc(Ui.Dark, x, y, 5.8f);
                p.Disc(p.Ink, x, y, 5);
                p.Disc(p.Color("f4b48c"), x - 1.4f, y - 1.6f, 1.4f);
            }
        }, 20),
        [Picture.Steel] = new("a9d6d6", p =>
        {
            p.Shape("a9d6d6", 2, 3, 18, 3, 18, 7, 12.5f, 7, 12.5f, 13, 18, 13, 18, 17, 2, 17, 2, 13, 7.5f, 13, 7.5f, 7, 2, 7);
            p.Line(p.Color("e8f8f8"), 1.4f, 3.5f, 4.4f, 16.5f, 4.4f);
        }, 20),
        // An ear of wheat.
        [Picture.Food] = new(Yellow, p =>
        {
            p.Line(p.Color("d9a441"), 2, 10, 19, 10, 5);
            p.Shape(Yellow, 10, 0.5f, 12.5f, 4, 10, 7.5f, 7.5f, 4);
            foreach (float y in new[] { 5f, 9, 13 })
            {
                p.Shape(Yellow, 10, y + 4, 11.5f, y + 0.5f, 17, y - 1, 15.5f, y + 3.5f);
                p.Shape(Yellow, 10, y + 4, 8.5f, y + 0.5f, 3, y - 1, 4.5f, y + 3.5f);
            }
        }, 20),
        // A broken cog.
        [Picture.Scrap] = new("e58f7c", p =>
        {
            Teeth(p, p.Ink, 10, 4.2f, 6, 5, 9);
            p.Arc(p.Ink, 4, 10, 10, 5, 0, 1.72f);
        }, 20),
        // A drum.
        [Picture.Oil] = new("b08a6a", p =>
        {
            p.Shape("b08a6a", 4, 2, 16, 2, 16, 18, 4, 18);
            foreach (float y in new[] { 6f, 13 }) p.Line(p.Color("5a4032"), 1.8f, 4, y, 16, y);
        }, 20),
        // Two tall shards.
        [Picture.BlackGlass] = new("7f86c4", p =>
        {
            p.Shape("5a60a0", 2, 18, 5, 5, 10, 18);
            p.Shape("7f86c4", 8, 18, 12.5f, 1, 18, 18);
            p.Line(p.Color("d4d8f6"), 1.3f, 12.4f, 5, 11, 15);
        }, 20),
        // A lamp with rays.
        [Picture.ColdLight] = new("a8ecf0", p =>
        {
            p.Disc(p.Color("a8ecf0"), 10, 10, 4.4f);
            foreach (var (x, y) in new[] { (0f, 1f), (1, 0), (0.7f, 0.7f), (0.7f, -0.7f) })
                foreach (int side in new[] { -1, 1 }) p.Line(p.Color("a8ecf0"), 1.7f, 10 + side * x * 6.2f, 10 + side * y * 6.2f, 10 + side * x * 9.2f, 10 + side * y * 9.2f);
        }, 20),
        // A star above an ingot.
        [Picture.Skyiron] = new("b9a8ea", p =>
        {
            p.Shape("b9a8ea", 1, 18, 4, 11.5f, 16, 11.5f, 19, 18);
            p.Shape("e6dcff", 10, 0.5f, 11.6f, 4, 15, 5.4f, 11.6f, 6.8f, 10, 10, 8.4f, 6.8f, 5, 5.4f, 8.4f, 4);
        }, 20),
        // A heavy drop.
        [Picture.Ichor] = new("e8d47a", p =>
        {
            p.Fill(p.Color("e8d47a"), 10, 0.5f, 15.4f, 10.5f, 4.6f, 10.5f);
            p.Disc(p.Color("e8d47a"), 10, 12.8f, 6);
            p.Disc(p.Color("fff6cc"), 8, 12, 1.6f);
        }, 20),
        // Torn land.
        [Picture.Rift] = new(Lilac, p =>
        {
            p.Fill(p.Ink, 1, 6, 12, 2, 9, 11, 13, 15, 9, 26, 2, 23);
            p.Fill(p.Ink, 16, 2, 27, 5, 26, 22, 13, 26, 17, 15, 13, 10);
        })
    };

    public static Picture Of(Resource kind) => kind switch
    {
        Resource.Coal => Picture.Coal, Resource.Iron => Picture.Iron, Resource.Steel => Picture.Steel, Resource.Food => Picture.Food, Resource.Scrap => Picture.Scrap,
        Resource.Oil => Picture.Oil, Resource.BlackGlass => Picture.BlackGlass, Resource.ColdLight => Picture.ColdLight, Resource.Skyiron => Picture.Skyiron, Resource.Ichor => Picture.Ichor,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static Picture Of(CardKind kind) => kind switch
    {
        CardKind.Track => Picture.Track, CardKind.Locomotive => Picture.Train, CardKind.Wagons => Picture.Wagons, CardKind.Equipment => Picture.Equipment,
        CardKind.Faster => Picture.Faster, CardKind.Longer => Picture.Longer, CardKind.People => Picture.People, _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static Color Tint(Picture picture) => new(all[picture].Tint);

    // Fills a square with this side around the middle. Back is what lies behind, for the gaps in a picture. A picture in
    // one flat color stands for something that cannot be used.
    public static void Draw(CanvasItem on, Picture picture, Vector2 middle, float side, Color back, Color? flat = null)
    {
        var art = all[picture];
        art.Paint(new(on, middle, side / art.Side, art.Side / 2, new(art.Tint), back, flat));
    }

    private static void Rails(Pen p)
    {
        foreach (var (y, half) in new[] { (4.5f, 7f), (10.5f, 9f), (17f, 11.5f), (24f, 14f) }) p.Line(p.Ink, 3, 14 - half, y, 14 + half, y);
        p.Line(p.Ink, 2.4f, 11, 0, 7, 28);
        p.Line(p.Ink, 2.4f, 17, 0, 21, 28);
    }

    private static void Ends(Pen p, params float[] at)
    {
        foreach (float[] end in at.Chunk(2))
        {
            p.Disc(p.Back, end[0], end[1], 5.2f);
            p.Disc(p.Color(Orange), end[0], end[1], 3.6f);
        }
    }

    // A tile of land and the way it turns.
    private static void Turn(Pen p, Func<float, float> x)
    {
        p.Fill(p.Ink, 14, 3, 24, 9, 14, 15, 4, 9);
        p.Line(p.Ink, 3, [.. Enumerable.Range(0, 17).Select(i => Mathf.Pi - i * Mathf.Pi * 0.72f / 16).SelectMany(a => new[] { x(14 + 11.5f * MathF.Cos(a)), 14 + 9.5f * MathF.Sin(a) })]);
        p.Fill(p.Ink, x(27.5f), 12, x(27), 23, x(17.5f), 17.5f);
    }

    // The first teeth of a cog with eight.
    private static void Teeth(Pen p, Color color, float middle, float width, int count, float from, float to)
    {
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.Tau / 8 + 0.3f, c = MathF.Cos(a), s = MathF.Sin(a);
            p.Line(color, width, middle + c * from, middle + s * from, middle + c * to, middle + s * to);
        }
    }
}

// Draws the shapes of one picture at the right place and size. Positions come in pairs of x and y.
internal sealed class Pen(CanvasItem on, Vector2 middle, float unit, float half, Color ink, Color back, Color? flat)
{
    public Color Ink { get; } = flat ?? ink;
    public Color Back { get; } = back;
    public Color Color(string color) => flat ?? new Color(color);

    private Vector2 At(float x, float y) => middle + new Vector2(x - half, y - half) * unit;
    private Vector2[] Points(float[] at) => [.. at.Chunk(2).Select(p => At(p[0], p[1]))];

    public void Line(Color color, float width, params float[] at) => on.DrawPolyline(Points(at), color, width * unit, true);
    public void Fill(Color color, params float[] at) => on.DrawColoredPolygon(Points(at), color);
    public void Box(Color color, float x, float y, float wide, float high) => on.DrawRect(new(At(x, y), new Vector2(wide, high) * unit), color);
    public void Disc(Color color, float x, float y, float radius) => on.DrawCircle(At(x, y), radius * unit, color, true, -1, true);
    // From and to are in half turns.
    public void Arc(Color color, float width, float x, float y, float radius, float from, float to) =>
        on.DrawArc(At(x, y), radius * unit, from * Mathf.Pi, to * Mathf.Pi, 24, color, width * unit, true);
    // With a dark edge.
    public void Shape(string color, params float[] at)
    {
        var points = Points(at);
        on.DrawColoredPolygon(points, Color(color));
        on.DrawPolyline([.. points, points[0]], Ui.Dark, 1.4f * unit, true);
    }
}

// Shows a picture. It does nothing when it is clicked.
internal partial class PictureView : Control
{
    private readonly Picture picture;
    private readonly float side;
    private readonly Color back;
    private readonly Color? flat;

    public PictureView(Picture picture, string hint = "", float side = 20, Color? back = null, Color? flat = null)
    {
        (this.picture, this.side, this.back, this.flat) = (picture, side, back ?? new(Ui.Panel, 1), flat);
        (CustomMinimumSize, SizeFlagsVertical, TooltipText) = (new(side + 4, side + 4), SizeFlags.ShrinkCenter, hint);
        if (hint == "") MouseFilter = MouseFilterEnum.Ignore;
    }

    public PictureView(Resource kind) : this(Pictures.Of(kind), kind.ToString()) { }

    public override void _Draw()
    {
        var disc = GetThemeColor("disc", nameof(PictureView));
        if (disc.A == 0) { Pictures.Draw(this, picture, Size / 2, side, back, flat); return; }
        DrawCircle(Size / 2, side / 2 + 2, disc, true, -1, true);
        Pictures.Draw(this, picture, Size / 2, side * 0.72f, disc, flat);
    }
}
