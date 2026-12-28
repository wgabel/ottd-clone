using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// What building costs and where the steel comes from, coal for locomotives and what the player starts with.
public sealed partial class Railway
{
    // One tonne of steel makes this much track.
    public const long TrackPerSteel = 100_000;
    // Track may lie this far from the land for nothing. Every further metre adds so many percent to its price.
    private const long FreeDiggingMm = 1000;
    private const int DiggingPercent = 50;
    public const int WagonSteel = 5, LocomotiveSteel = 20;
    // How far a locomotive runs on a tonne of coal and with a full tank, in micrometres.
    private const long TonneRange = KilometresPerTonne * 1_000_000_000L;
    public const int TankTonnes = 5, KilometresPerTonne = 3;
    private const long FullTank = TankTonnes * TonneRange;

    // Two trains must not pass through each other within one tick, however many cards make them faster.
    public long TopSpeedUm => Math.Min(Rules.SpeedUm * (100 + (long)Industry.FasterPercent * Industry.Faster) / 100, FastestUm);
    // No engine and no Rift makes a train faster than this.
    private long FastestUm => (Rules.VehicleLength * 1_000_000L - 1) / 2;
    public int WagonLimit => Rules.WagonLimit is { } most ? (int)Math.Min(MaxWagons, (long)most + Industry.Longer) : MaxWagons;

    // The actor that trades at a yard. Deposits disappear, so this can change.
    public ActorState? ActorAt(Yard yard) => Industry.At(yard.X, yard.Y);

    // The player's goods at a yard. One on the ground of the homestead shows what the homestead holds.
    public ImmutableArray<int> GoodsAt(Yard yard) => ActorAt(yard) is { } actor && Industry.RecipeOf(actor.Kind).Stores ? Industry.Stored : yard.Stock;

    // Everything is paid from the homestead, wherever it is built. Goods at other yards and on trains do not count.
    public int SteelAtHand => Industry.Stored[(int)Resource.Steel];

    private static string TooDear(int steel, int have) => $"Needs {steel} t of steel. Your homestead has {have} t";

    // Track -----------------------------------------------------------------------------------------------------------

    // Adds the price to a proposal and refuses it if steel is missing. Spare track is used first.
    private Proposal Price(Proposal p)
    {
        if (!Rules.Industry || p.Path is null) return p;
        p = p with { EarthworksMm = p.Error == null ? Digging(p) : 0 };
        var (steel, have) = Cost(p.Path.LengthMm + p.EarthworksMm);
        return p with { Steel = steel, SteelAtHand = have, Error = p.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    // Refused track shows the price of its length alone.
    private long Digging(Proposal p) => EarthworksMm(new(p.Path!, p.Start, p.End, p.StartHeightMm, p.EndHeightMm));

    // The same for tracks that are bought together.
    private Plan Price(Plan plan)
    {
        if (!Rules.Industry || plan.Parts.IsEmpty) return plan;
        if (plan.Error == null) plan = plan with { Parts = [.. plan.Parts.Select(p => p with { EarthworksMm = Digging(p) })] };
        var (steel, have) = Cost(plan.LengthMm + plan.EarthworksMm);
        return plan with { Steel = steel, SteelAtHand = have, Error = plan.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    private (int Steel, int AtHand) Cost(long worthMm)
    {
        long missing = Math.Max(0, worthMm - Industry.SpareTrackMm);
        return ((int)Math.Min(int.MaxValue, (missing + TrackPerSteel - 1) / TrackPerSteel), SteelAtHand);
    }

    // Steel becomes track in whole tonnes. What is left over is spare track for the next piece, so nothing is ever lost.
    private void PayTrack(int steel, long worthMm)
    {
        if (!Rules.Industry) return;
        Industry.Store(Resource.Steel, -steel);
        Industry.SpareTrackMm += steel * TrackPerSteel - worthMm;
    }

    // Whole tonnes go back to the homestead. The rest becomes spare track.
    private void ReturnTrack(long worthMm)
    {
        if (!Rules.Industry) return;
        int steel = (int)(worthMm / TrackPerSteel);
        Industry.SpareTrackMm += worthMm - steel * TrackPerSteel;
        Industry.Store(Resource.Steel, steel);
    }

    // Vehicles --------------------------------------------------------------------------------------------------------

    // The usual locomotive costs steel. The better ones come from the engine works and return to the spare parts.
    public const int SkyironWagons = 4, IchorPercent = 150;
    public int WagonLimitOf(EngineKind? engine) => (int)Math.Min(MaxWagons, (long)WagonLimit + (engine == EngineKind.Skyiron ? SkyironWagons : 0));
    // Speed of an engine on level land outside Rifts.
    public long TopSpeedOf(EngineKind? engine) => engine == EngineKind.Ichor ? Math.Min(TopSpeedUm * IchorPercent / 100, FastestUm) : TopSpeedUm;

    // Spare vehicles are used first and the others cost steel. Changes nothing if there is too little.
    private string? PayVehicles(int locomotives, WagonKind kind, int wagons, EngineKind engine)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return null;
        int spareEngines = Math.Min(locomotives, Industry.SpareEngines[(int)engine]), spareCars = Math.Min(wagons, Industry.SpareWagons[(int)kind]);
        if (engine != EngineKind.Coal && spareEngines < locomotives) return $"You have no {engine.Title().ToLowerInvariant()}. Order one at the engine works first.";
        int steel = (locomotives - spareEngines) * LocomotiveSteel + (wagons - spareCars) * WagonSteel;
        if (steel > SteelAtHand) return TooDear(steel, SteelAtHand) + ".";
        Industry.Store(Resource.Steel, -steel);
        Industry.SpareEngines = Industry.SpareEngines.SetItem((int)engine, Industry.SpareEngines[(int)engine] - spareEngines);
        Industry.SpareWagons = Industry.SpareWagons.SetItem((int)kind, Industry.SpareWagons[(int)kind] - spareCars);
        return null;
    }

    private void ReturnVehicles(EngineKind? engine, int wagons)
    {
        if (!Rules.Industry) return;
        Industry.Store(Resource.Steel, (engine == EngineKind.Coal ? LocomotiveSteel : 0) + wagons * WagonSteel);
        if (engine is { } kind && kind != EngineKind.Coal) Industry.SpareEngines = Industry.SpareEngines.SetItem((int)kind, Industry.SpareEngines[(int)kind] + 1);
    }

    // Start -----------------------------------------------------------------------------------------------------------

    // Metres of the old track before and after the homestead, and how far beside its middle the track runs.
    private const int TrackBefore = 100, TrackAfter = 200, TrackBeside = 75;

    // The places, the player's homestead first, and the old track that passes it with a train.
    private void LayStart(uint seed)
    {
        // Runs until something fits or no layout is left, which is an error of its own.
        foreach (var layout in Layout.All(Rules, seed, Land))
        {
            Land = layout.Land;
            Industry.Place(layout.First, Land);
            var (home, next) = (layout.First[0], layout.First[1]);
            // The track leads to the first mine. If the land does not allow that, directions close to it come first.
            double towards = Math.Atan2(next.Y - home.Y, next.X - home.X);
            for (int turn = 0; turn < 36; turn++)
            {
                double angle = towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18;
                if (!OldTrack(home, angle, TrackBeside) && !OldTrack(home, angle, -TrackBeside)) continue;
                if (layout.Finish(Tracks) is not var (cells, places, access, yard))
                {
                    Forget();
                    break;
                }
                var rifts = RiftPlan.Lay(Rules, seed, layout.Land, cells, places, Tracks, access, yard);
                // The ground below stations is ready too, so that nobody has to move earth later.
                Land = layout.Land.Worked([.. layout.Land.Works, .. rifts.Select(r => Layout.LevelAt(layout.Land, r.StationX, r.StationY)).OfType<Groundwork>()]);
                Industry.Place(places, Land);
                var stock = new int[Industry.Resources.Length];
                (stock[(int)Resource.Food], stock[(int)Resource.Coal], stock[(int)Resource.Steel], stock[(int)Resource.Scrap]) = (Rules.StartFood, Rules.StartCoal, Rules.StartSteel, Rules.StartScrap);
                Industry.Store([.. stock]);
                CreateTrain(1);
                trains[0].Engine = EngineKind.Coal;
                (trains[0].Cars[(int)WagonKind.Open], trains[0].Cars[(int)WagonKind.Covered]) = (2, 1);
                SetRifts(new(cells.All, rifts));
                return;
            }
        }
    }

    private void Forget()
    {
        (Yards, nextYard, Depots, nextDepot) = ([], 1, [], 1);
        Change([], []);
    }

    // A straight line past the homestead with a yard there and a depot at each end, where trains turn round. Changes nothing if
    // the land does not allow it.
    private bool OldTrack(ActorState home, double angle, int side)
    {
        BuildPoint On(double along, int off) => new((int)Math.Round(home.X + along * Math.Cos(angle) - off * Math.Sin(angle)), (int)Math.Round(home.Y + along * Math.Sin(angle) + off * Math.Cos(angle)));
        var (from, to) = (On(-TrackBefore, side), On(TrackAfter, side));
        if (!Inside(from.X, from.Y) || !Inside(to.X, to.Y)) return false;
        var whole = RailCurve.Straight(from.X, from.Y, to.X, to.Y)!;
        // Two tracks, so that the slope after the homestead does not tilt the yard.
        long[] cuts = [0, 2000 * TrackBefore, whole.LengthMm];
        long[] heights = [.. cuts.Select(mm => whole.PointAt(mm)).Select(p => Land.HeightMm(p.X, p.Y))];
        var tracks = new RailTrack[cuts.Length - 1];
        for (int i = 0; i < tracks.Length; i++)
            tracks[i] = new(whole.Part(cuts[i], cuts[i + 1]), i == 0 ? null : new(i - 1, cuts[i] - cuts[i - 1]), null, heights[i], heights[i + 1]);
        if (tracks.Any(t => Terrain(t, out _, out _) != null)) return false;
        Change([.. tracks], []);
        // The goods lie between the track and the homestead.
        int goods = side - Math.Sign(side) * 10;
        if (Serves(On(0, goods)) && AddDepot(from) == null && AddDepot(to) == null) return true;
        Forget();
        return false;

        bool Serves(BuildPoint at) => PreviewYard(at) is { Error: null, Served.IsEmpty: false } plan && plan.Actor?.Id == home.Id && AddYard(at) == null;
    }
}
