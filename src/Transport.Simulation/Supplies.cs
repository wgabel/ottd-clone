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
    public long TopSpeedUm => Math.Min(Rules.SpeedUm * (100 + (long)Industry.FasterPercent * Industry.Faster) / 100, (Rules.VehicleLength * 1_000_000L - 1) / 2);
    public int WagonLimit => Rules.WagonLimit is { } most ? (int)Math.Min(MaxWagons, (long)most + Industry.Longer) : MaxWagons;

    // The actor that trades at a yard. Deposits disappear, so this can change.
    public ActorState? ActorAt(Yard yard) => Industry.At(yard.X, yard.Y);
    private ActorState? OwnFarmAt(Yard yard) => ActorAt(yard) is { Kind: ActorKind.OwnFarm } farm ? farm : null;

    // The player's goods at a yard. What the player's own farm has made lies there too, and a yard on the
    // ground of the stockpile shows what the stockpile holds.
    public ImmutableArray<int> GoodsAt(Yard yard)
    {
        if (ActorAt(yard) is { } actor && Industry.RecipeOf(actor.Kind).Stores) return Industry.Stored;
        if (OwnFarmAt(yard) is not { } farm) return yard.Stock;
        int food = (int)Industry.RecipeOf(farm.Kind).Gives!;
        return yard.Stock.SetItem(food, yard.Stock[food] + Industry.Ready(farm));
    }

    // Everything is paid from the stockpile, wherever it is built. Goods at other yards and on trains do not count.
    public int SteelAtHand => Industry.Stored[(int)Resource.Steel];

    private static string TooDear(int steel, int have) => $"Needs {steel} t of steel. The stockpile has {have} t";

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

    // Whole tonnes go back to the stockpile. The rest becomes spare track.
    private void ReturnTrack(long worthMm)
    {
        if (!Rules.Industry) return;
        int steel = (int)(worthMm / TrackPerSteel);
        Industry.SpareTrackMm += worthMm - steel * TrackPerSteel;
        Industry.Store(Resource.Steel, steel);
    }

    // Vehicles --------------------------------------------------------------------------------------------------------

    // Spare vehicles are used first and the others cost steel. Changes nothing if there is too little.
    private string? PayVehicles(int locomotives, WagonKind kind, int wagons)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return null;
        int spareEngines = Math.Min(locomotives, Industry.SpareLocomotives), spareCars = Math.Min(wagons, Industry.SpareWagons[(int)kind]);
        int steel = (locomotives - spareEngines) * LocomotiveSteel + (wagons - spareCars) * WagonSteel;
        if (steel > SteelAtHand) return TooDear(steel, SteelAtHand) + ".";
        Industry.Store(Resource.Steel, -steel);
        Industry.SpareLocomotives -= spareEngines;
        Industry.SpareWagons = Industry.SpareWagons.SetItem((int)kind, Industry.SpareWagons[(int)kind] - spareCars);
        return null;
    }

    private void ReturnVehicles(int locomotives, int wagons)
    {
        if (Rules.Industry) Industry.Store(Resource.Steel, locomotives * LocomotiveSteel + wagons * WagonSteel);
    }

    // Start -----------------------------------------------------------------------------------------------------------

    // The places, the player's farm and stockpile among them, and a line between those two with a train.
    private void LayStart(uint seed)
    {
        // Runs until something fits or no layout is left, which is an error of its own.
        foreach (var places in Placement.Layouts(Rules, seed, Land))
            foreach (var stockpile in Placement.Stockpiles(Rules, Land, places))
            {
                Industry.Place([.. places, stockpile]);
                if (!FirstLine(places[0], stockpile, 75) && !FirstLine(places[0], stockpile, -75)) continue;
                var stock = new int[Industry.Resources.Length];
                (stock[(int)Resource.Food], stock[(int)Resource.Coal], stock[(int)Resource.Steel]) = (Rules.StartFood, Rules.StartCoal, Rules.StartSteel);
                Industry.Store([.. stock]);
                CreateTrain(1);
                trains[0].Locomotive = true;
                (trains[0].Cars[(int)WagonKind.Open], trains[0].Cars[(int)WagonKind.Covered]) = (2, 1);
                return;
            }
    }

    // A straight line that passes both places at the same distance, with a yard at each of them and a depot at each end, where
    // trains turn round. Changes nothing if the land does not allow it.
    private bool FirstLine(ActorState farm, ActorState stockpile, int side)
    {
        const int beyond = 100;
        double angle = Math.Atan2(stockpile.Y - farm.Y, stockpile.X - farm.X), far = double.Hypot(stockpile.X - farm.X, stockpile.Y - farm.Y);
        BuildPoint On(double along, int off) => new((int)Math.Round(farm.X + along * Math.Cos(angle) - off * Math.Sin(angle)), (int)Math.Round(farm.Y + along * Math.Sin(angle) + off * Math.Cos(angle)));
        var (from, to) = (On(-beyond, side), On(far + beyond, side));
        if (!Inside(from.X, from.Y) || !Inside(to.X, to.Y)) return false;
        var whole = RailCurve.Straight(from.X, from.Y, to.X, to.Y)!;
        // Three tracks, so that the slope between the places does not tilt the yards.
        long[] cuts = [0, 2000 * beyond, whole.LengthMm - 2000 * beyond, whole.LengthMm];
        long[] heights = [.. cuts.Select(mm => whole.PointAt(mm)).Select(p => Land.HeightMm(p.X, p.Y))];
        var tracks = new RailTrack[cuts.Length - 1];
        for (int i = 0; i < tracks.Length; i++)
            tracks[i] = new(whole.Part(cuts[i], cuts[i + 1]), i == 0 ? null : new(i - 1, cuts[i] - cuts[i - 1]), null, heights[i], heights[i + 1]);
        if (tracks.Any(t => Terrain(t, out _, out _) != null)) return false;
        Change([.. tracks], []);
        // The goods lie between the track and the place.
        int goods = side - Math.Sign(side) * 10;
        if (Serves(On(0, goods), farm) && Serves(On(far, goods), stockpile) && AddDepot(from) == null && AddDepot(to) == null) return true;
        (Yards, nextYard, Depots, nextDepot) = ([], 1, [], 1);
        Change([], []);
        return false;

        bool Serves(BuildPoint at, ActorState place) => PreviewYard(at) is { Error: null, Served.IsEmpty: false } plan && plan.Actor?.Id == place.Id && AddYard(at) == null;
    }
}
