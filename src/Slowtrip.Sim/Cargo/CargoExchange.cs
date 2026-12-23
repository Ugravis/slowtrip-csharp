namespace Slowtrip.Sim.Cargo;

/// <summary>
/// Goods changing hands between a vehicle and a site, at once as their number on board is set, within what is there, fits
/// and is accepted. It can all be undone until it closes. Allocation-free once created: reused from site to site.
/// </summary>
public sealed class CargoExchange
{
    private readonly CargoStock _boardBefore = new(); // When it opened.
    private readonly CargoStock _siteBefore = new();
    private uint _seenOnBoard; // Bit per kind: there at some point since it opened.
    private uint _seenAtSite;
    private CargoHold? _hold;
    private CargoSite? _site;

    public bool IsOpen => _hold != null;

    public CargoHold Hold => _hold ?? throw new InvalidOperationException("No exchange under way.");

    public CargoSite Site => _site ?? throw new InvalidOperationException("No exchange under way.");

    /// <summary>The vehicle holds something the site wants.</summary>
    public bool HasDelivery
    {
        get
        {
            for (var i = 0; i < CargoCatalog.Count; i++)
            {
                if (Hold.Contents[(CargoKind)i] > 0 && Site.Wants((CargoKind)i))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public void Open(CargoHold hold, CargoSite site)
    {
        _hold = hold;
        _site = site;
        _boardBefore.CopyFrom(hold.Contents);
        _siteBefore.CopyFrom(site.Stock);
        _seenOnBoard = _seenAtSite = 0u;
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            See((CargoKind)i);
        }
    }

    /// <summary>The goods stay where they are.</summary>
    public void Close()
    {
        _hold = null;
        _site = null;
    }

    /// <summary>Puts every good back where it was when the exchange opened, and closes it.</summary>
    public void Cancel()
    {
        Hold.Contents.CopyFrom(_boardBefore);
        Site.Stock.CopyFrom(_siteBefore);
        Close();
    }

    /// <summary>On board now, or at some point since the exchange opened.</summary>
    public bool WasOnBoard(CargoKind kind) => (_seenOnBoard & (1u << (int)kind)) != 0u;

    /// <summary>Same, at the site: a list of them keeps its rows.</summary>
    public bool WasAtSite(CargoKind kind) => (_seenAtSite & (1u << (int)kind)) != 0u;

    /// <summary>Fewest units of a kind there can be on board: those the site refuses stay.</summary>
    public int Least(CargoKind kind) => Site.Accepts(kind) ? 0 : Hold.Contents[kind];

    /// <summary>Most units of a kind there can be on board, along with the other goods there.</summary>
    public int Most(CargoKind kind) => Hold.Contents[kind] + Math.Min(Site.Available(kind), Hold.Room(kind));

    /// <summary>Moves goods either way until there are so many units of a kind on board, or as near as possible.</summary>
    public void SetOnBoard(CargoKind kind, int units)
    {
        var change = Math.Clamp(units, Least(kind), Most(kind)) - Hold.Contents[kind];
        Site.Take(kind, change);
        Hold.Contents[kind] += change;
        See(kind);
    }

    /// <summary>Unloads everything the site takes.</summary>
    public void DropAll()
    {
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            SetOnBoard((CargoKind)i, 0);
        }
    }

    private void See(CargoKind kind)
    {
        var bit = 1u << (int)kind;
        _seenOnBoard |= Hold.Contents[kind] > 0 ? bit : 0u;
        _seenAtSite |= Site.Available(kind) > 0 ? bit : 0u;
    }
}
