namespace Transport.World;

// A noise as a plain list, for whoever works it out in another way than NoiseGraph does, such as on a graphics card. Every step gives one number
// for a place, and later steps name earlier ones by their index. Places are numbered too: 0 is the place that is asked for, and each NoiseMoved
// makes the next one.
public abstract record NoiseStep;

// Octaves of the difference between the two nearest points of cells, read at a place that lies so many metres aside.
public sealed record NoiseEdges(int Place, double AsideX, double AsideY, double Scale, double Persistence, double Lacunarity, double Mean,
    IReadOnlyList<uint> Keys) : NoiseStep;

// Ridges whose lines branch again and again, read at a place that lies so many metres aside.
public sealed record NoiseFolded(int Place, double AsideX, double AsideY, FoldedRidges Ridges) : NoiseStep;

// How is as in tools/noise-lab/FORMAT.md, also below.
public sealed record NoiseChanged(int From, string How, double By, double To) : NoiseStep;

public sealed record NoiseJoined(int A, int B, string How, double Amount) : NoiseStep;

// Gives no number but a place: another one, moved by two steps.
public sealed record NoiseMoved(int Place, int Right, int Up, double Far) : NoiseStep;
