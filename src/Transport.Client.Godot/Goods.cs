using System.Linq;
using Transport.Simulation;

internal static class Goods
{
    public static string Carries(WagonKind kind) => string.Join(", ", Industry.Resources.Where(r => Industry.WagonFor(r) == kind).Select(r => r.Name()));
}
