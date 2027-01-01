using Godot;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

// Draws the detail lab from several heights into PNG files and stops it, each once as it is and once with triangles and colors by level.
internal static class DetailPictures
{
    public const string Usual = "6000,1200,300,80,20,10";

    public static async void Draw(DetailLab lab, string folder, string heights)
    {
        int result = 1;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (float height in heights.Split(',').Select(h => float.Parse(h, CultureInfo.InvariantCulture)))
                foreach (bool levels in lab.Whole ? new[] { false, true } : [false])
                    await Draw(lab, height, levels, Path.Combine(folder, $"{(levels ? "levels" : "land")}-{height:0000}.png"));
            result = 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PrintErr(e.Message); }
        lab.GetTree().Quit(result);
    }

    private static async Task Draw(DetailLab lab, float height, bool levels, string file)
    {
        var view = lab.GetViewport();
        // Nothing but the last frame needs drawing.
        view.Disable3D = true;
        DetailCount? count;
        while ((count = lab.At(height, levels)) == null) await lab.ToSignal(lab.GetTree(), SceneTree.SignalName.ProcessFrame);
        view.Disable3D = false;
        for (int i = 0; i < 2; i++) await lab.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        view.GetTexture().GetImage().SavePng(file);
        GD.Print($"{Path.GetFileName(file)}: {count}");
    }
}
