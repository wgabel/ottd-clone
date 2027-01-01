using Godot;
using System;

// The sun and the air of the detail lab.
internal sealed partial class DetailLight : Node3D
{
    private const float Sun = 1.15f, Sky = 0.5f, Height = 38;
    private static readonly Color warm = new("fff0d8");

    // How much red, green and blue level land in the sun gets, where 1 shows a color as it is.
    public static Vector3 Level
    {
        get
        {
            var (direct, around) = (warm.SrgbToLinear() * Sun * Mathf.Sin(Mathf.DegToRad(Height)), new Color(Palette.Textured.Corner).SrgbToLinear() * Sky);
            return new(direct.R + around.R, direct.G + around.G, direct.B + around.B);
        }
    }

    private readonly DirectionalLight3D sun = new()
    {
        ShadowEnabled = true, LightEnergy = Sun, LightColor = warm, RotationDegrees = new(-Height, 40, 0)
    };
    private readonly Godot.Environment air = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(Palette.Textured.Haze),
        AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new(Palette.Textured.Corner), AmbientLightEnergy = Sky,
        FogEnabled = true, FogMode = Godot.Environment.FogModeEnum.Depth, FogLightColor = new(Palette.Textured.Haze), FogDensity = 1
    };

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = air });
        AddChild(sun);
    }

    // Shadows and haze fit a camera that is so far from what it looks at, and land up to the range.
    public void Reach(float away, float range)
    {
        sun.DirectionalShadowMaxDistance = away * 3;
        (air.FogDepthBegin, air.FogDepthEnd) = (Math.Max(range * 0.3f, away * 1.5f), range);
    }
}
