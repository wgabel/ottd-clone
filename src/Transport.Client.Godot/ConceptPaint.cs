using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

// Colors of a concept, and the shapes that shine. A light source only looks bright. It lights nothing around it.
internal static class ConceptPaint
{
    public static readonly Color Clay = new("b9aa98");

    public static readonly (string Name, string Color)[] Swatches =
    [
        ("Concrete", "8f8c86"), ("Dark steel", "4a4f57"), ("Rust", "9a4f2c"), ("Brass", "b98f45"), ("Brick", "7d4438"), ("Dark glass", "1f2833"), ("Warm light", "ffd08a"), ("Molten orange", "ff7a26")
    ];

    // The color of every layer. Without one of its own it has that of its parent.
    public static Dictionary<int, Color> Colors(Concept concept)
    {
        var all = new Dictionary<int, Color>();
        Look(concept.Layers, Clay);
        return all;
        void Look(ImmutableArray<Layer> layers, Color from)
        {
            foreach (var layer in layers) Look(layer.Children, all[layer.Id] = layer.Color == null ? from : new Color(layer.Color));
        }
    }

    public static StandardMaterial3D Material(Color color, bool light, double strength, float alpha = 1)
    {
        var made = new StandardMaterial3D { AlbedoColor = new(color, alpha), Roughness = 1 };
        if (alpha < 1) made.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        if (!light) return made;
        // The shape itself hardly gets brighter than its color, or orange would turn yellow. The rest goes into the halo.
        (made.AlbedoColor, made.EmissionEnabled, made.Emission, made.EmissionEnergyMultiplier) = (new(0, 0, 0, alpha), true, color, 0.9f + (float)strength / 100 * 0.9f);
        return made;
    }

    // The halo around light sources. Almost everything that the sun lights stays below the threshold.
    public static void Halo(Godot.Environment to)
    {
        (to.GlowEnabled, to.GlowHdrThreshold, to.GlowBlendMode, to.GlowIntensity, to.GlowStrength) = (true, 1.05f, Godot.Environment.GlowBlendModeEnum.Screen, 0.8f, 1);
        // Together the levels are as bright as one. Otherwise a large light source would lose its color in its own halo.
        (to.GlowHdrScale, to.GlowNormalized) = (0.5f, true);
        for (int i = 0; i < 7; i++) to.SetGlowLevel(i, i is >= 1 and <= 4 ? 1 : 0);
    }

    // A closed shell around a layer that shows only its far side, which leaves a line around the outline. Corners share one direction,
    // so that the shell does not tear open at sharp edges.
    public static ArrayMesh Shell(LayerMesh mesh)
    {
        var ways = new Dictionary<Vector3I, Vector3>();
        static Vector3I Key(Vector3 p) => (Vector3I)(p * 500).Round();
        var points = mesh.Points;
        for (int i = 0; i < points.Count; i++)
        {
            var key = Key(points[i]);
            ways[key] = ways.GetValueOrDefault(key) + mesh.Normals[i];
        }
        var normals = new Vector3[points.Count];
        for (int i = 0; i < normals.Length; i++)
        {
            var way = ways[Key(points[i])];
            normals[i] = way.LengthSquared() < 1e-6f ? mesh.Normals[i] : way.Normalized();
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        (arrays[(int)Mesh.ArrayType.Vertex], arrays[(int)Mesh.ArrayType.Normal]) = (points.ToArray(), normals);
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return made;
    }
}
