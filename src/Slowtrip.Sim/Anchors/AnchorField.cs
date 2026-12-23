using System.Numerics;

namespace Slowtrip.Sim.Anchors;

/// <summary>Chooses the anchors of a map once, when it is built: they are the same wherever a winch looks from.</summary>
public static class AnchorField
{
    /// <summary>Least distance between two anchors offered, m.</summary>
    public const float Spacing = 5f;

    /// <summary>One anchor per neighbourhood: bollards first, then the biggest props. The others stay, marked not offered.</summary>
    public static AnchorPoint[] Thin(IEnumerable<AnchorPoint> anchors)
    {
        AnchorPoint[] all = [.. anchors.OrderByDescending(a => a.IsBuilt).ThenByDescending(a => a.Radius)];
        for (var i = 0; i < all.Length; i++)
        {
            var offered = true;
            for (var j = 0; j < i && offered; j++)
            {
                offered = !all[j].Offered || Vector3.DistanceSquared(all[i].Position, all[j].Position) >= Spacing * Spacing;
            }

            all[i] = all[i] with { Offered = offered };
        }

        return all;
    }
}
