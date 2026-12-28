using Godot;
using System;

// How long a distance on the land is on the screen. The line gets longer and shorter with the zoom and stands for a round number of
// metres. It is exact from left to right. The camera looks down at an angle, so distances away from the viewer look shorter.
internal partial class ScaleBar : Control
{
    // The line is never longer than this, and never shorter than two fifths of it.
    private const float Longest = 200, Line = 20;
    private float length;
    private string text = "";

    public ScaleBar() => (CustomMinimumSize, MouseFilter) = (new(300, 28), MouseFilterEnum.Ignore);

    // How many metres one unit of the interface is.
    public void Display(float metres)
    {
        double most = metres * Longest, round = Math.Pow(10, Math.Floor(Math.Log10(most)));
        round *= most >= 5 * round ? 5 : most >= 2 * round ? 2 : 1;
        float wanted = (float)(round / metres);
        if (Math.Abs(wanted - length) < 0.01f) return;
        length = wanted;
        text = round >= 1000 ? $"{round / 1000:0} km" : $"{round:0} m";
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Dark below light, so that it stays readable on any land.
        foreach (var (color, wide) in new[] { (Ui.Dark, 5f), (Ui.Text, 2f) })
        {
            float more = (wide - 2) / 2;
            DrawLine(new(2 - more, Line), new(2 + length + more, Line), color, wide);
            foreach (var (at, tall) in new[] { (0f, 10f), (0.5f, 5f), (1f, 10f) })
                DrawLine(new(2 + length * at, Line + more), new(2 + length * at, Line - tall - more), color, wide);
        }
        DrawString(Ui.Narrow, new(length + 14, Line + 2), text, HorizontalAlignment.Left, -1, 18, Ui.Text);
    }
}
