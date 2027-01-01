using Godot;
using System;
using Transport.World;

// Land of the detail lab that comes from the noise node lab, with the file that the lab saved.
internal sealed class DetailSource
{
    // How many metres high 1 is in that noise.
    public const double Top = 1000;
    private static readonly Lazy<DetailSource> ridges = new(() => new("ridges")), folded = new(() => new("folded"));

    public string Text { get; }
    public NoiseGraph Graph { get; }

    private DetailSource(string name)
    {
        Text = FileAccess.GetFileAsString($"res://noise/{name}.json");
        Graph = NoiseGraph.Read(Text);
    }

    public static DetailSource Of(DetailTricks tricks) => tricks.Has(DetailTricks.Folded) ? folded.Value : ridges.Value;

    public static DetailSource[] All => [ridges.Value, folded.Value];
}
