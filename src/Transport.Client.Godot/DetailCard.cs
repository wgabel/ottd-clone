using Godot;
using System;
using System.Collections.Generic;
using Transport.Presentation;
using Transport.World;

// Lets the graphics card work out how the land of the detail lab leans between its corners, with the program from DetailShader.cs. Each tile gets
// one picture, which stays on the card until the tile goes.
internal sealed class DetailCard
{
    // So many pictures in one frame at most, or that frame would take long.
    public const int Most = 16;
    // Smaller copies for places that are narrower than a pixel, with the first picture.
    private const int Copies = 4, Group = 8, Raw = DetailMesh.LeanRow + 2 * DetailShader.Around;
    private const string Begins = "detail begins ", Ends = "detail ends ";
    private readonly record struct Order(Texture2Drd Picture, byte[] Numbers, float Apart, float Top, bool Sharp, int Program);

    private readonly RenderingDevice device;
    // One for each land that it knows. Two more that all share come after them.
    private readonly List<(DetailSource Source, DetailShader Text)> lands;
    private readonly Rid[] programs, lines;
    private int Even => lands.Count;
    private int Halve => lands.Count + 1;
    // Numbers at single places, for as many tiles as one frame can have.
    private readonly Rid[] raw = new Rid[Most];
    private readonly List<Order> orders = [];
    // By the tiles that show them.
    private readonly Dictionary<Node, Texture2Drd> pictures = [];
    // How many pictures the last frames asked for, until the card tells how long they took.
    private readonly Dictionary<string, int> asked = [];
    private ulong batch;
    private double spent;
    private int finished;

    public int Waiting => orders.Count;
    // The time of the card for one picture in milliseconds, on average.
    public double Made => finished == 0 ? 0 : spent / finished;

    private DetailCard(RenderingDevice device, List<(DetailSource, DetailShader)> lands)
    {
        (this.device, this.lands) = (device, lands);
        programs = Array.ConvertAll([.. this.lands.ConvertAll(l => l.Text.Text), DetailShader.Even, DetailShader.Halve], Compile);
        lines = Array.ConvertAll(programs, p => p.IsValid ? device.ComputePipelineCreate(p) : default);
        for (int i = 0; i < raw.Length; i++) raw[i] = device.TextureCreate(Format(Raw, 1, RenderingDevice.DataFormat.R32G32B32A32Sfloat), new());
    }

    // Null if the card cannot do it: with OpenGL, or if no land has only nodes that the program knows. Workers do it then.
    public static DetailCard? Open()
    {
        var lands = new List<(DetailSource, DetailShader)>();
        foreach (var source in DetailSource.All) if (DetailShader.Of(source.Graph) is { } text) lands.Add((source, text));
        DetailCard? card = null;
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            if (RenderingServer.GetRenderingDevice() is { } device) card = new(device, lands);
        }));
        RenderingServer.ForceSync();
        return card != null && Array.TrueForAll(card.lines, l => l.IsValid) ? card : null;
    }

    private Rid Compile(string text)
    {
        var code = device.ShaderCompileSpirVFromSource(new RDShaderSource { SourceCompute = text });
        if (code.CompileErrorCompute == "") return device.ShaderCreateFromSpirV(code);
        GD.PushError(code.CompileErrorCompute);
        return default;
    }

    public bool Knows(DetailRecipe recipe) => Program(recipe) >= 0;

    private int Program(DetailRecipe recipe) => lands.FindIndex(l => l.Source == DetailSource.Of(recipe.Tricks));

    // The picture is empty until Run. With sharp light, folds are not softened as a worker does.
    public void Ask(Node tile, DetailLand land, DetailRecipe recipe, int level, int x, int y)
    {
        var picture = new Texture2Drd();
        int program = Program(recipe);
        orders.Add(new(picture, lands[program].Text.Numbers(land, level, x, y), (float)DetailLand.Spacing(level) / DetailMesh.Finer, (float)land.Top,
            recipe.Tricks.Has(DetailTricks.Sharp), program));
        pictures[tile] = picture;
    }

    public Texture2D? Of(Node tile) => pictures.GetValueOrDefault(tile);

    public void Close()
    {
        foreach (var tile in new List<Node>(pictures.Keys)) Free(tile);
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            foreach (var used in (Rid[])[.. raw, .. lines, .. programs]) if (used.IsValid) device.FreeRid(used);
        }));
    }

    // Times of other land say nothing about this one.
    public void Restart() => (spent, finished) = (0, 0);

    public void Free(Node tile)
    {
        if (!pictures.Remove(tile, out var picture)) return;
        orders.RemoveAll(o => o.Picture == picture);
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            var texture = picture.TextureRdRid;
            picture.TextureRdRid = default;
            if (texture.IsValid) device.FreeRid(texture);
        }));
    }

    // Works out everything that was asked for, before the next picture of the screen.
    public void Run()
    {
        var all = orders.ToArray();
        orders.Clear();
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            Time();
            if (all.Length > 0) Draw(all);
        }));
    }

    private void Draw(Order[] all)
    {
        string name = (++batch).ToString(System.Globalization.CultureInfo.InvariantCulture);
        asked[name] = all.Length;
        // What only this frame needs, in the order in which it may go.
        List<Rid> sets = [], rest = [];
        var copies = Array.ConvertAll(all, order => Textures(order, rest));
        device.CaptureTimestamp(Begins + name);
        long list = device.ComputeListBegin();
        for (int i = 0; i < all.Length; i++)
        {
            var numbers = device.StorageBufferCreate((uint)all[i].Numbers.Length, all[i].Numbers);
            rest.Add(numbers);
            device.ComputeListBindComputePipeline(list, lines[all[i].Program]);
            Bind(list, programs[all[i].Program], sets, raw[i], numbers, RenderingDevice.UniformType.StorageBuffer);
            Tell(list, all[i]);
            Dispatch(list, Raw);
        }
        device.ComputeListAddBarrier(list);
        device.ComputeListBindComputePipeline(list, lines[Even]);
        for (int i = 0; i < all.Length; i++)
        {
            Bind(list, programs[Even], sets, raw[i], copies[i][0], RenderingDevice.UniformType.Image);
            Tell(list, all[i]);
            Dispatch(list, DetailMesh.LeanRow);
        }
        device.ComputeListBindComputePipeline(list, lines[Halve]);
        for (int copy = 1; copy < Copies; copy++)
        {
            device.ComputeListAddBarrier(list);
            foreach (var textures in copies)
            {
                Bind(list, programs[Halve], sets, textures[copy - 1], textures[copy], RenderingDevice.UniformType.Image);
                Dispatch(list, DetailMesh.LeanRow >> copy);
            }
        }
        device.ComputeListEnd();
        device.CaptureTimestamp(Ends + name);
        foreach (var used in sets) device.FreeRid(used);
        foreach (var used in rest) device.FreeRid(used);
    }

    private void Tell(long list, Order order)
    {
        byte[] tile = new byte[16];
        BitConverter.TryWriteBytes(tile, order.Apart);
        BitConverter.TryWriteBytes(tile.AsSpan(4), order.Top);
        BitConverter.TryWriteBytes(tile.AsSpan(8), order.Sharp ? 1u : 0u);
        device.ComputeListSetPushConstant(list, tile, (uint)tile.Length);
    }

    private void Dispatch(long list, int side)
    {
        uint groups = (uint)((side + Group - 1) / Group);
        device.ComputeListDispatch(list, groups, groups, 1);
    }

    private void Bind(long list, Rid shader, List<Rid> sets, Rid first, Rid second, RenderingDevice.UniformType kind)
    {
        var one = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 0 };
        var two = new RDUniform { UniformType = kind, Binding = 1 };
        one.AddId(first);
        two.AddId(second);
        var set = device.UniformSetCreate([one, two], shader, 0);
        sets.Add(set);
        device.ComputeListBindUniformSet(list, set, 0);
    }

    private static RDTextureFormat Format(int side, int copies, RenderingDevice.DataFormat kind) => new()
    {
        Width = (uint)side, Height = (uint)side, Mipmaps = (uint)copies, Format = kind,
        UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit
    };

    // Makes the picture and returns each of its copies by itself.
    private Rid[] Textures(Order order, List<Rid> rest)
    {
        var texture = device.TextureCreate(Format(DetailMesh.LeanRow, Copies, RenderingDevice.DataFormat.R16G16B16A16Sfloat), new());
        order.Picture.TextureRdRid = texture;
        var copies = new Rid[Copies];
        for (uint i = 0; i < Copies; i++) rest.Add(copies[i] = device.TextureCreateSharedFromSlice(new(), texture, 0, i));
        return copies;
    }

    // The card tells about a frame some frames later.
    private void Time()
    {
        var begun = new Dictionary<string, ulong>();
        for (uint i = 0; i < device.GetCapturedTimestampsCount(); i++)
        {
            string name = device.GetCapturedTimestampName(i);
            if (name.StartsWith(Begins, StringComparison.Ordinal)) begun[name[Begins.Length..]] = device.GetCapturedTimestampGpuTime(i);
            else if (name.StartsWith(Ends, StringComparison.Ordinal) && name[Ends.Length..] is var of && begun.TryGetValue(of, out ulong start)
                && asked.Remove(of, out int count))
                (spent, finished) = (spent + (device.GetCapturedTimestampGpuTime(i) - start) / 1e6, finished + count);
        }
    }
}
