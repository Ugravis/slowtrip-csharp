namespace Slowtrip.Sim.Cargo;

/// <summary>
/// Goods changing hands between a site and a vehicle or its trailer, at once as their number on board is set, within what is
/// there, fits and is accepted. The two are separate containers: goods go to and from the one selected (<see cref="Select"/>).
/// It can all be undone until it closes. Allocation-free once created: reused from site to site.
/// </summary>
public sealed class CargoExchange
{
    private readonly CargoStock[] _boardBefore = [new(), new()]; // Per container, when it opened.
    private readonly CargoStock _siteBefore = new();
    private readonly CargoHold?[] _holds = new CargoHold?[2]; // The vehicle's, then its trailer's.
    private uint _seenOnBoard; // Bit per kind: there at some point since it opened, in either container.
    private uint _seenAtSite;
    private CargoSite? _site;

    public bool IsOpen => _site != null;

    /// <summary>The container selected.</summary>
    public CargoHold Hold => _holds[Selected] ?? throw new InvalidOperationException("No exchange under way.");

    /// <summary>Index of the container goods go to and from: 0 the vehicle, 1 its trailer.</summary>
    public int Selected { get; private set; }

    /// <summary>There are two containers to choose from.</summary>
    public bool HasChoice => _holds[0] != null && _holds[1] != null;

    public CargoSite Site => _site ?? throw new InvalidOperationException("No exchange under way.");

    /// <summary>The container selected holds something the site wants.</summary>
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

    public void Open(CargoHold hold, CargoSite site) => Open(hold, null, site);

    /// <summary>Opens on the container with something to deliver, the vehicle's own first.</summary>
    /// <param name="vehicle">Null when it carries nothing.</param>
    /// <param name="trailer">Null without one, or when it carries nothing.</param>
    public void Open(CargoHold? vehicle, CargoHold? trailer, CargoSite site)
    {
        if (vehicle == null && trailer == null)
        {
            throw new ArgumentException("Nothing to load.");
        }

        _holds[0] = vehicle;
        _holds[1] = trailer;
        _site = site;
        _siteBefore.CopyFrom(site.Stock);
        _seenOnBoard = _seenAtSite = 0u;
        for (var h = _holds.Length - 1; h >= 0; h--) // Ends on the first.
        {
            if (_holds[h] is not { } hold)
            {
                continue;
            }

            Selected = h;
            _boardBefore[h].CopyFrom(hold.Contents);
            for (var i = 0; i < CargoCatalog.Count; i++)
            {
                See((CargoKind)i);
            }
        }

        if (HasChoice && !HasDelivery)
        {
            Selected = 1;
            Selected = HasDelivery ? 1 : 0;
        }
    }

    /// <summary>Changes container. What was moved to or from the other stays so.</summary>
    public void Select(int container) => Selected = _holds[container] != null ? container : Selected;

    /// <summary>The goods stay where they are.</summary>
    public void Close()
    {
        Array.Clear(_holds);
        _site = null;
        Selected = 0;
    }

    /// <summary>Puts every good back where it was when the exchange opened, in both containers, and closes it.</summary>
    public void Cancel()
    {
        for (var h = 0; h < _holds.Length; h++)
        {
            _holds[h]?.Contents.CopyFrom(_boardBefore[h]);
        }

        Site.Stock.CopyFrom(_siteBefore);
        Close();
    }

    /// <summary>In either container now, or at some point since the exchange opened.</summary>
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
