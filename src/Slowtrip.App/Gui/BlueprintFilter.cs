using System.Numerics;
using System.Text;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>What a vehicle of the list is or has: one filter each.</summary>
[Flags]
internal enum BlueprintTraits : uint
{
    None = 0,
    Car = 1 << 0,
    OffRoad = 1 << 1,
    Truck = 1 << 2,
    Light = 1 << 3,
    Heavy = 1 << 4,
    TwoWheel = 1 << 5,
    FourWheel = 1 << 6,
    DiffLock = 1 << 7,
    LowRange = 1 << 8,
    Independent = 1 << 9,
    SolidAxle = 1 << 10,
    Bogie = 1 << 11,
    Longitudinal = 1 << 12,
    Transverse = 1 << 13,
    Mid = 1 << 14,
    Unibody = 1 << 15,
    Ladder = 1 << 16,
    TwoAxles = 1 << 17,
    ThreeAxles = 1 << 18,
    ManyAxles = 1 << 19,
    Winch = 1 << 20,
    RearSteer = 1 << 21,
    Van = 1 << 22,
    Tractor = 1 << 23,
    Trailer = 1 << 24,
    Hitch = 1 << 25,
    Furnished = 1 << 26,

    /// <summary>It carries vehicles.</summary>
    Carrier = 1 << 27,
    Cycle = 1 << 28,
    Tracked = 1 << 29,

    /// <summary>No suspension: on tracks only.</summary>
    Unsprung = 1 << 30,
}

/// <summary>Parts of the list, in order.</summary>
internal enum BlueprintSection
{
    Vehicles,
    Cycles,
    Trailers,
}

/// <summary>What the list is sorted by.</summary>
internal enum BlueprintSort
{
    Mass,
    Name,
    Length,
    Torque,
    Clearance,
    Cargo,
}

/// <summary>Which vehicles of the list show, and in what order: words of their name, their traits, a sort. Allocation-free after construction.</summary>
internal sealed class BlueprintFilter
{
    /// <summary>Traits by what they are about: any of those picked in a group, in every group.</summary>
    private static readonly BlueprintTraits[] Groups =
    [
        BlueprintTraits.Car | BlueprintTraits.OffRoad | BlueprintTraits.Van | BlueprintTraits.Truck | BlueprintTraits.Tractor | BlueprintTraits.Tracked | BlueprintTraits.Cycle | BlueprintTraits.Trailer,
        BlueprintTraits.Light | BlueprintTraits.Heavy,
        BlueprintTraits.TwoWheel | BlueprintTraits.FourWheel,
        BlueprintTraits.DiffLock,
        BlueprintTraits.LowRange,
        BlueprintTraits.Independent | BlueprintTraits.SolidAxle | BlueprintTraits.Bogie | BlueprintTraits.Unsprung,
        BlueprintTraits.Longitudinal | BlueprintTraits.Transverse | BlueprintTraits.Mid,
        BlueprintTraits.Unibody | BlueprintTraits.Ladder,
        BlueprintTraits.TwoAxles | BlueprintTraits.ThreeAxles | BlueprintTraits.ManyAxles,
        BlueprintTraits.Winch,
        BlueprintTraits.RearSteer,
        BlueprintTraits.Hitch,
        BlueprintTraits.Furnished,
        BlueprintTraits.Carrier,
    ];

    private readonly VehicleCatalog _catalog;
    private readonly BlueprintTraits[] _traits; // Per vehicle.
    private readonly float[] _clearances;
    private readonly int[] _order;
    private BlueprintSort _sort;
    private bool _descending;

    public BlueprintFilter(VehicleCatalog catalog)
    {
        _catalog = catalog;
        var count = catalog.All.Length;
        _traits = new BlueprintTraits[count];
        _clearances = new float[count];
        _order = new int[count];
        for (var i = 0; i < count; i++)
        {
            _traits[i] = TraitsOf(catalog.All[i]);
            _clearances[i] = new VehicleBlueprint(catalog.All[i]).Clearance;
            Present |= _traits[i];
        }

        SortList();
    }

    /// <summary>What was typed, UTF-8, null-terminated.</summary>
    public byte[] Text { get; } = new byte[48];

    /// <summary>Filters on.</summary>
    public BlueprintTraits Picked { get; private set; }

    /// <summary>Traits some vehicle has: the others are not worth offering.</summary>
    public BlueprintTraits Present { get; }

    /// <summary>Every vehicle, then every trailer, sorted, whether it shows or not.</summary>
    public ReadOnlySpan<int> Order => _order;

    public int PickedCount => BitOperations.PopCount((uint)Picked);

    public BlueprintSort Sort
    {
        get => _sort;
        set
        {
            _sort = value;
            SortList();
        }
    }

    public bool Descending
    {
        get => _descending;
        set
        {
            _descending = value;
            SortList();
        }
    }

    /// <summary>The order is not the first one.</summary>
    public bool Sorted => Sort != BlueprintSort.Mass || Descending;

    /// <summary>There is something to clear.</summary>
    public bool Active => Text[0] != 0 || Picked != 0 || Sorted;

    public void Toggle(BlueprintTraits trait) => Picked ^= trait;

    /// <summary>Picks <paramref name="trait"/> in place of any other of <paramref name="among"/>, or none of them when it was picked.</summary>
    public void PickOnly(BlueprintTraits trait, BlueprintTraits among) => Picked = (Picked & ~among) | (trait & ~Picked);

    /// <summary>Every vehicle again, in the first order.</summary>
    public void Clear()
    {
        Array.Clear(Text);
        Picked = 0;
        _descending = false;
        Sort = BlueprintSort.Mass;
    }

    public BlueprintSection SectionOf(int vehicle) =>
        _catalog.All[vehicle].Trailer != null ? BlueprintSection.Trailers : _catalog.All[vehicle].Cycle != null ? BlueprintSection.Cycles : BlueprintSection.Vehicles;

    public bool Accepts(int vehicle)
    {
        foreach (var group in Groups)
        {
            var wanted = Picked & group;
            if (wanted != 0 && (_traits[vehicle] & wanted) == 0)
            {
                return false;
            }
        }

        return Contains(NameOf(vehicle), Text.AsSpan(0, Math.Max(Array.IndexOf(Text, (byte)0), 0)));
    }

    internal static BlueprintTraits TraitsOf(VehicleDefinition d)
    {
        if (d.Cycle != null)
        {
            return BlueprintTraits.Cycle | BlueprintTraits.Light; // The rest is about motor vehicles.
        }

        var traits = d.Mass >= VehicleDefinition.HeavyMass ? BlueprintTraits.Heavy : BlueprintTraits.Light;
        traits |= d.Category switch
        {
            VehicleCategory.Pickup => BlueprintTraits.OffRoad,
            VehicleCategory.Van => BlueprintTraits.Van,
            VehicleCategory.Truck or VehicleCategory.Articulated => BlueprintTraits.Truck,
            VehicleCategory.Tractor => BlueprintTraits.Tractor,
            VehicleCategory.Trailer => BlueprintTraits.Trailer,
            VehicleCategory.Tracked => BlueprintTraits.Tracked,
            _ => BlueprintTraits.Car,
        };
        traits |= d.Hitches.Length > 0 ? BlueprintTraits.Hitch : 0;
        traits |= d.Interior != null ? BlueprintTraits.Furnished : 0;
        traits |= d.Trailer?.Deck != null ? BlueprintTraits.Carrier : 0;
        traits |= d.Winches.Length > 0 ? BlueprintTraits.Winch : 0;
        traits |= d.Tracks != null ? 0 : d.Axles.Length switch { 1 => 0, 2 => BlueprintTraits.TwoAxles, 3 => BlueprintTraits.ThreeAxles, _ => BlueprintTraits.ManyAxles };
        foreach (var axle in d.Axles)
        {
            traits |= axle.Suspension.Kind switch
            {
                SuspensionKind.Independent => BlueprintTraits.Independent,
                SuspensionKind.SolidAxle => BlueprintTraits.SolidAxle,
                SuspensionKind.Rigid or SuspensionKind.FixedAxle or SuspensionKind.OscillatingAxle => BlueprintTraits.Unsprung,
                _ => BlueprintTraits.Bogie,
            };
        }

        if (d.Trailer != null)
        {
            return traits;
        }

        traits |= d.Driveline.LowRangeRatio > 0f ? BlueprintTraits.LowRange : 0;
        if (d.Tracks != null)
        {
            return traits; // The rest is about wheels.
        }

        traits |= d.Chassis.LadderFrame ? BlueprintTraits.Ladder : BlueprintTraits.Unibody;
        traits |= d.Driveline.FourWheelDrive ? BlueprintTraits.FourWheel : BlueprintTraits.TwoWheel;
        traits |= d.Driveline.DiffLocks ? BlueprintTraits.DiffLock : 0;
        traits |= d.Driveline.RearSteer != null ? BlueprintTraits.RearSteer : 0;
        traits |= d.Engine.Layout switch
        {
            EngineLayout.Longitudinal or EngineLayout.Rear => BlueprintTraits.Longitudinal,
            EngineLayout.Transverse => BlueprintTraits.Transverse,
            _ => BlueprintTraits.Mid,
        };
        return traits;
    }

    /// <summary>Every word typed is somewhere in the name, whatever the case and the accents.</summary>
    internal static bool Contains(ReadOnlySpan<byte> name, ReadOnlySpan<byte> typed)
    {
        Span<char> folded = stackalloc char[96];
        Span<char> words = stackalloc char[48];
        ReadOnlySpan<char> text = folded[..Fold(name, folded)];
        ReadOnlySpan<char> wanted = words[..Fold(typed, words)];
        foreach (var word in wanted.Split(' '))
        {
            if (!text.Contains(wanted[word], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private ReadOnlySpan<byte> NameOf(int vehicle) => UiText.Text(_catalog.NameOf(_catalog.All[vehicle]));

    /// <summary>An insertion sort: a handful of vehicles, and those that are equal keep the catalog's order.</summary>
    private void SortList()
    {
        for (var i = 0; i < _order.Length; i++)
        {
            var at = i;
            for (; at > 0 && CompareInList(i, _order[at - 1]) < 0; at--)
            {
                _order[at] = _order[at - 1];
            }

            _order[at] = i;
        }
    }

    /// <summary>One <see cref="BlueprintSection"/> after the other, whichever way they are sorted.</summary>
    private int CompareInList(int a, int b)
    {
        var sections = SectionOf(a).CompareTo(SectionOf(b));
        return sections != 0 ? sections : Compare(a, b) * (_descending ? -1 : 1);
    }

    private int Compare(int a, int b)
    {
        if (_sort != BlueprintSort.Name)
        {
            return Value(a).CompareTo(Value(b));
        }

        Span<char> first = stackalloc char[96];
        Span<char> second = stackalloc char[96];
        return first[..Fold(NameOf(a), first)].SequenceCompareTo(second[..Fold(NameOf(b), second)]);
    }

    private float Value(int vehicle)
    {
        var d = _catalog.All[vehicle];
        return _sort switch
        {
            BlueprintSort.Length => d.Trailer?.OverallLength(d.Chassis) ?? d.Chassis.Length,
            BlueprintSort.Torque => d.Powertrain.MaxTorque,
            BlueprintSort.Clearance => _clearances[vehicle],
            BlueprintSort.Cargo => d.Trailer?.Deck?.MaxWeight ?? d.Cargo.MaxWeight,
            _ => d.Mass,
        };
    }

    private static int Fold(ReadOnlySpan<byte> text, Span<char> folded)
    {
        var count = 0;
        while (!text.IsEmpty && count < folded.Length)
        {
            Rune.DecodeFromUtf8(text, out var rune, out var read);
            text = text[read..];
            var lower = Rune.ToLowerInvariant(rune);
            folded[count++] = lower.Value switch
            {
                'à' or 'â' or 'ä' => 'a',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'î' or 'ï' => 'i',
                'ô' or 'ö' => 'o',
                'ù' or 'û' or 'ü' => 'u',
                'ç' => 'c',
                '×' => 'x', // "6x6" finds "6×6".
                < char.MaxValue => (char)lower.Value,
                _ => '?',
            };
        }

        return count;
    }
}
