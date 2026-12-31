using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

internal enum Picture
{
    // Tools and what they build.
    Track, Signal, BlockSignal, PathSignal, Buildings, Yard, Depot, Remove, Undo, Straight, Curved, Free, Beside, Loop, Circle, Double, Grid, Snap, Follow, Land, Higher, Lower, Smooth, SmallBrush, MiddleBrush, LargeBrush,
    // Lists and views.
    Train, View, Left, Right, Map, Home, Plan,
    // Time and the game.
    Pause, Play, Menu, New, Open, Save, Report, Options, Linework, Close, Test,
    // What is there and what is missing.
    Yes, No,
    // Six dots on what can be dragged.
    Grip,
    Faster, People,
    // A choice that waits, and the cards of the city.
    Cards, DeeperShaft, SecondGood, BiggerStorage, LongerReach, BetterBoilers, BiggerWagons,
    // What pays for everything.
    Energy,
    // Goods.
    Food, Lumber, Clay, Coal, Iron, Bricks, Steel
}

// How a picture is drawn. Tint is its main color, which also stands for the thing elsewhere, for example in bars. Paint
// works in a square of 28 by 28.
internal sealed record Art(string Tint, Action<Pen> Paint);

// All pictures of the interface. To add one, name it in Picture and draw it here, or load it as Good does. Then every button, menu and
// window can show it. Shapes differ, so that color is never needed to tell two apart.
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
        [Picture.Cards] = new(Yellow, p =>
        {
            p.Fill(p.Color(Orange), 2, 7, 14, 3, 20, 21, 8, 25);
            p.Fill(p.Back, 9, 3, 24, 5, 21, 27, 6, 25);
            p.Fill(p.Ink, 11, 5, 24, 7, 21.5f, 25, 8.5f, 23);
        }),
        // A shaft below a winding tower.
        [Picture.DeeperShaft] = new(Earth, p =>
        {
            p.Line(p.Ink, 2.4f, 6, 14, 14, 2, 22, 14);
            p.Disc(p.Color(Orange), 14, 5, 3.4f);
            p.Box(p.Ink, 1, 13, 9, 2.6f);
            p.Box(p.Ink, 18, 13, 9, 2.6f);
            p.Box(p.Ink, 12.6f, 11, 2.8f, 9);
            p.Fill(p.Ink, 14, 27, 7.5f, 19, 20.5f, 19);
        }),
        // Two heaps and a plus.
        [Picture.SecondGood] = new(Track, p =>
        {
            p.Fill(p.Ink, 0, 26, 6, 14, 10, 14, 16, 26);
            p.Fill(p.Back, 11, 28, 17.5f, 12, 21, 12, 28, 28);
            p.Fill(p.Color(Orange), 13.5f, 26, 18.5f, 15, 21.5f, 15, 27, 26);
            p.Box(p.Ink, 11.8f, 1, 3, 11);
            p.Box(p.Ink, 7.8f, 5, 11, 3);
        }),
        // A crate that grows to all sides.
        [Picture.BiggerStorage] = new(Orange, p =>
        {
            p.Box(p.Ink, 8, 9, 12, 11);
            p.Line(p.Back, 1.6f, 8, 9, 20, 20);
            p.Line(p.Back, 1.6f, 20, 9, 8, 20);
            foreach (float x in new[] { 1f, 27 })
                foreach (float y in new[] { 2f, 27 }) p.Line(p.Ink, 2.6f, x, y + (y < 14 ? 7 : -7), x, y, x + (x < 14 ? 7 : -7), y);
        }),
        // Rings around a store.
        [Picture.LongerReach] = new(Blue, p =>
        {
            p.Box(p.Color(Orange), 10, 18, 8, 7);
            p.Arc(p.Ink, 2.6f, 14, 22, 8.5f, 1, 2);
            p.Arc(p.Ink, 2.6f, 14, 22, 13.5f, 1, 2);
            p.Arc(p.Ink, 2.2f, 14, 22, 19, 1.2f, 1.8f);
        }),
        // A boiler above its fire.
        [Picture.BetterBoilers] = new(Salmon, p =>
        {
            p.Box(p.Ink, 1, 8, 23, 10);
            p.Disc(p.Ink, 23, 13, 5);
            p.Box(p.Ink, 17, 1, 5, 8);
            foreach (float x in new[] { 6f, 12 }) p.Box(p.Back, x, 8, 1.6f, 10);
            foreach (float x in new[] { 3f, 10, 17 }) p.Fill(p.Color(Yellow), x, 27, x + 3, 19.5f, x + 6, 27);
        }),
        // A wagon with a heap that is higher than its sides.
        [Picture.BiggerWagons] = new(Lilac, p =>
        {
            p.Fill(p.Color(Orange), 4, 13, 10, 4, 18, 3, 24, 13);
            p.Fill(p.Ink, 1, 12, 27, 12, 24, 22, 4, 22);
            foreach (float x in new[] { 8f, 20 }) p.Disc(p.Ink, x, 24, 3.4f);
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
        // One train between two posts.
        [Picture.BlockSignal] = new(Salmon, p =>
        {
            p.Box(p.Ink, 2, 4, 3, 20);
            p.Box(p.Ink, 23, 4, 3, 20);
            p.Box(p.Color(Salmon), 8, 10, 12, 8);
        }),
        // Two paths beside each other behind one post.
        [Picture.PathSignal] = new(Salmon, p =>
        {
            p.Box(p.Ink, 2, 4, 3, 20);
            p.Line(p.Color(Salmon), 4, 8, 14, 15, 6, 26, 6);
            p.Line(p.Ink, 4, 8, 22, 26, 22);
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
        [Picture.Loop] = new(Track, p =>
        {
            p.Arc(p.Ink, 4, 14, 10, 7.5f, 0.75f, 2.25f);
            p.Line(p.Ink, 4, 8.7f, 15.3f, 11, 19, 11, 26);
            p.Line(p.Ink, 4, 19.3f, 15.3f, 17, 19, 17, 26);
        }),
        [Picture.Circle] = new(Track, p =>
        {
            p.Arc(p.Ink, 4, 14, 14, 10, 0, 2);
            Ends(p, 14, 24, 14, 4);
        }),
        // Two tracks with the way that trains take on each.
        [Picture.Double] = new(Track, p =>
        {
            p.Line(p.Ink, 3.4f, 8, 26, 8, 10);
            p.Fill(p.Ink, 8, 2, 13, 11, 3, 11);
            p.Line(p.Ink, 3.4f, 20, 2, 20, 18);
            p.Fill(p.Ink, 20, 26, 15, 17, 25, 17);
        }),
        [Picture.Grid] = new(Track, p =>
        {
            foreach (float at in new[] { 5f, 14, 23 })
            {
                p.Box(p.Ink, at - 1.1f, 1, 2.2f, 26);
                p.Box(p.Ink, 1, at - 1.1f, 26, 2.2f);
            }
        }),
        // Track over a hill.
        [Picture.Follow] = new(Track, p =>
        {
            p.Fill(p.Color(Orange), 2, 26, 6, 23, 10, 16, 14, 13, 18, 16, 22, 23, 26, 26);
            p.Line(p.Ink, 4, 2, 19, 5, 17, 9, 9.5f, 14, 6, 19, 9.5f, 23, 17, 26, 19);
        }),
        // A magnet with orange tips.
        [Picture.Snap] = new(Track, p =>
        {
            p.Arc(p.Ink, 5.5f, 14, 17, 8, 0, 1);
            foreach (float x in new[] { 3.25f, 19.25f })
            {
                p.Box(p.Ink, x, 8, 5.5f, 9.2f);
                p.Box(p.Color(Orange), x, 2, 5.5f, 5);
            }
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
        // Two stops on one line, seen from above, with a signal between them.
        [Picture.Plan] = new(Blue, p =>
        {
            p.Line(p.Ink, 3, 5, 22, 11, 22, 17, 6, 23, 6);
            p.Disc(p.Ink, 5, 22, 4.6f);
            p.Disc(p.Ink, 23, 6, 4.6f);
            p.Fill(p.Color(Orange), 20, 13, 25, 18, 20, 23, 15, 18);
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
        [Picture.Linework] = new(Cream, p =>
        {
            p.Line(p.Ink, 2.6f, 4, 22, 14, 6, 24, 22);
            foreach (var (x, y) in new[] { (4f, 22f), (14f, 6f), (24f, 22f) }) { p.Disc(p.Back, x, y, 5); p.Disc(p.Ink, x, y, 3.6f); }
        }),
        [Picture.Close] = new(Cream, p => { p.Line(p.Ink, 3.4f, 6, 6, 22, 22); p.Line(p.Ink, 3.4f, 22, 6, 6, 22); }),
        [Picture.Yes] = new(Track, p => p.Line(p.Ink, 4.4f, 4, 15, 11, 22, 24, 6)),
        [Picture.No] = new(Salmon, p => { p.Line(p.Ink, 4.4f, 6, 6, 22, 22); p.Line(p.Ink, 4.4f, 22, 6, 6, 22); }),
        [Picture.Faster] = new(Cream, p => { foreach (float x in new[] { 3f, 14 }) p.Fill(p.Ink, x, 4, x + 11, 14, x, 24); }),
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
        [Picture.Coal] = Good("86cfe8", "coal"),
        [Picture.Iron] = Good("d9794a", "iron"),
        [Picture.Steel] = Good("a9d6d6", "steel"),
        [Picture.Food] = Good(Yellow, "food"),
        [Picture.Lumber] = new("c9965a", p =>
        {
            // Three logs from their ends.
            foreach (var (x, y) in new[] { (7.5f, 20f), (20.5f, 20), (14, 9) }) { p.Disc(p.Ink, x, y, 6.2f); p.Disc(p.Back, x, y, 4); p.Disc(p.Ink, x, y, 2.2f); }
        }),
        [Picture.Clay] = new("d8a06a", p =>
        {
            // A soft lump with cuts of a spade.
            p.Fill(p.Ink, 2, 24, 4, 14, 10, 6, 18, 4, 24, 11, 26, 24);
            p.Line(p.Back, 2, 8, 13, 14, 19);
            p.Line(p.Back, 2, 14, 9, 21, 16);
        }),
        [Picture.Bricks] = new("e07a5c", p =>
        {
            foreach (var (x, y, wide) in new[] { (1f, 19f, 12f), (15, 19, 12), (1, 11, 5), (8, 11, 12), (22, 11, 5), (1, 3, 12), (15, 3, 12) }) p.Box(p.Ink, x, y, wide, 6);
        }),
        // A bolt.
        [Picture.Energy] = new(Yellow, p => p.Fill(p.Ink, 17, 1, 5, 16, 12.5f, 16, 10, 27, 23, 11, 15, 11))
    };

    public static Picture Of(Resource kind) => kind switch
    {
        Resource.Coal => Picture.Coal, Resource.Iron => Picture.Iron, Resource.Steel => Picture.Steel, Resource.Food => Picture.Food,
        Resource.Lumber => Picture.Lumber, Resource.Clay => Picture.Clay, Resource.Bricks => Picture.Bricks, _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static Color Tint(Picture picture) => new(all[picture].Tint);

    // Fills a square with this side around the middle. Back is what lies behind, for the gaps in a picture. A picture in
    // one flat color stands for something that cannot be used.
    public static void Draw(CanvasItem on, Picture picture, Vector2 middle, float side, Color back, Color? flat = null)
    {
        var art = all[picture];
        art.Paint(new(on, middle, side / 28, 14, new(art.Tint), back, flat));
    }

    // Goods are white pictures in files, which take on the tint.
    private static Art Good(string tint, string name)
    {
        var image = Ui.Image($"goods-{name}", small: true);
        return new(tint, p => p.Image(image));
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
    // Fills the whole square. White becomes the main color.
    public void Image(Texture2D image) => on.DrawTextureRect(image, new(middle - Vector2.One * half * unit, Vector2.One * 2 * half * unit), false, Ink);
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
