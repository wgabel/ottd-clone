using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Gathers what stands on the land: places with their buildings, the city and roads. Land is the one in the picture.
internal sealed class ShownPlaces(Func<Session> game, Func<Relief> land, ShownRoads roads, CityLook city)
{
    // Changes only when the land, a place or the look of the city does.
    private (Session? Game, Relief? Land, Place[] Places, Town? Town, Surroundings Result) latest = (null, null, [], null, Surroundings.None);
    // Buildings that were found before, because looking for land for them takes long.
    private readonly Dictionary<Place, Plot[]> plots = [];

    public Surroundings Now()
    {
        var (session, ground) = (game(), land());
        var industry = session.Railway.Industry;
        Place[] places = [.. industry.Actors.Select(a => new Place(a.Kind.ToString(), a.Id, a.X, a.Y, industry.SizeOf(a), industry.GroundOf(a)))];
        var town = city.Now();
        bool known = ReferenceEquals(latest.Game, session);
        if (known && ReferenceEquals(latest.Land, ground) && ReferenceEquals(latest.Town, town) && latest.Places.SequenceEqual(places)) return latest.Result;
        if (!known || latest.Land?.Natural != ground.Natural || plots.Count > 1000) plots.Clear();
        latest = (session, ground, places, town, Surroundings.Of(session.Seed, ground, places, Industry.Footprint, roads.Now(), plots, town));
        return latest.Result;
    }
}
