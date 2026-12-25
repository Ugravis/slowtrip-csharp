using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Interiors;

/// <summary>What someone on foot does with an interior.</summary>
public enum InteriorUseKind
{
    None,
    Door,
    Furniture,

    /// <summary>Take the wheel.</summary>
    Wheel,
}

/// <summary>Whether a leaf placed there, in vehicle space, would meet something.</summary>
public delegate bool LeafTest(int door, int leaf, in ColliderBox box);

/// <param name="Index">Of the door or the piece of furniture, in the <see cref="InteriorDefinition"/>.</param>
public readonly record struct InteriorUse(InteriorUseKind Kind, int Index);

/// <summary>
/// State of an <see cref="InteriorDefinition"/>: its doors as they move, what is on, and the boxes that stop people on foot.
/// Costs next to nothing while nothing moves. Allocation-free once created.
/// </summary>
public sealed class VehicleInterior
{
    private const float Fastest = 1.5f; // Openings per second.
    private const float Push = 2.5f; // Openings per second squared.
    private const float Near = 5e-4f;
    private const float Search = 1f / 128f; // Of an opening: step of the search for room.
    private const float DrivingOff = 1.5f; // m/s: faster, the doors in the body's walls close by themselves.
    private const float PersonRadius = 0.285f; // No less than theirs, or the door would push them along.
    private const float PersonNear = 0.31f; // Before an inner door on the move touches them.
    private const float PushSpeed = 0.5f; // m/s.
    private const float PersonHeight = 1.8f;

    private readonly VehicleDefinition _vehicle;
    private readonly InteriorDefinition _room;
    private readonly float[] _open; // Per leaf, 0..1, more for one pushed back.
    private readonly float[] _previous;
    private readonly float[] _rate; // Per second.
    private readonly int[] _firstLeaf; // Per door.
    private readonly bool[] _wanted;
    private readonly bool[] _on; // Per piece of furniture.
    private readonly int[] _cell; // Per piece of furniture: the shower it is, or stands in; -1 for none.
    private readonly ColliderBox[] _boxes; // Walls and furniture, the goods, then the leaves of each door and the slope into it.
    private readonly int _goods;
    private readonly int[] _firstBox; // Per door.
    private readonly float[] _solid; // Per door, how open its leaves are to the physics.
    private bool _solidChanged;
    private readonly float[] _aside; // Per door: how far an inner one is held off its place by someone in its way, m.
    private readonly float[] _side; // On which side of it they are, -1 or 1.
    private bool _passing; // Any of them is on someone.
    private bool _ajar; // An outer door is open.
    private float _goodsShare = -1f;

    public VehicleInterior(VehicleDefinition vehicle)
    {
        _vehicle = vehicle;
        _room = vehicle.Interior ?? throw new ArgumentException($"{vehicle.Id} has no interior.", nameof(vehicle));
        var doors = _room.Doors;
        _firstLeaf = new int[doors.Length];
        var leaves = 0;
        for (var i = 0; i < doors.Length; i++)
        {
            _firstLeaf[i] = leaves;
            leaves += doors[i].LeafCount;
        }

        _open = new float[leaves];
        _previous = new float[leaves];
        _rate = new float[leaves];
        _wanted = new bool[doors.Length];
        _solid = new float[doors.Length];
        _aside = new float[doors.Length];
        _side = new float[doors.Length];
        _firstBox = new int[doors.Length];
        _on = new bool[_room.Furniture.Length];
        _cell = Array.ConvertAll(_room.Furniture, piece => ShowerAround(piece.Center));
        var walls = InteriorShell.Walls(vehicle);
        _goods = walls.Length;
        var count = _goods + 1;
        for (var i = 0; i < doors.Length; i++)
        {
            _firstBox[i] = count;
            count += doors[i].LeafCount + (doors[i].WalkUp ? 1 : 0);
        }

        _boxes = new ColliderBox[count];
        walls.CopyTo(_boxes, 0);
        HoldGoods(0f);
        for (var i = 0; i < doors.Length; i++)
        {
            PlaceDoor(i);
        }
    }

    /// <summary>In vehicle space. Always as many; those out of use are tiny, in the floor.</summary>
    public ReadOnlySpan<ColliderBox> Boxes => _boxes;

    /// <summary>A door is on its way: the look changes every frame.</summary>
    public bool Moving { get; private set; }

    /// <summary>Goes up whenever the look has changed.</summary>
    public uint Revision { get; private set; }

    /// <summary>Most targets <see cref="Targets"/> gives.</summary>
    public int MostTargets => (_room.Doors.Length * (DoorShape.MaxLeaves + 1)) + _room.Furniture.Length + 1;

    /// <summary>It is open, or on its way there.</summary>
    public bool IsOpen(int door) => _wanted[door];

    public bool IsOn(int furniture) => _on[furniture];

    /// <summary>How open a leaf is between the last two steps: 0 closed, 1 open, more when something has pushed it back.</summary>
    public float Open(int door, int leaf, float alpha) => float.Lerp(_previous[_firstLeaf[door] + leaf], _open[_firstLeaf[door] + leaf], alpha);

    /// <summary>All closed and off.</summary>
    public void Reset()
    {
        Array.Clear(_on);
        Array.Clear(_wanted);
        Array.Clear(_open);
        Array.Clear(_previous);
        Array.Clear(_rate);
        for (var i = 0; i < _wanted.Length; i++)
        {
            PlaceDoor(i);
        }

        Moving = false;
        _passing = false;
        Array.Clear(_aside);
        _solidChanged = true;
        Array.Clear(_solid);
        Revision++;
    }

    /// <summary>True once after the outer doors have come to rest elsewhere: the physics is to be told (<see cref="SolidLeaves"/>).</summary>
    public bool TakeSolidChange()
    {
        var changed = _solidChanged;
        _solidChanged = false;
        return changed;
    }

    /// <summary>Leaves of the sliding doors that stand open, for the physics: flat along the body, they are part of it. Hinged ones give way instead. Allocates.</summary>
    public ColliderBox[] SolidLeaves()
    {
        var leaves = new List<ColliderBox>();
        for (var i = 0; i < _solid.Length; i++)
        {
            if (_solid[i] > 0f)
            {
                leaves.Add(DoorShape.Leaf(_vehicle, _room.Doors[i], 0, _solid[i]));
            }
        }

        return [.. leaves];
    }

    /// <summary>Opens or closes a door, turns a piece of furniture on or off. False for what is not a switch.</summary>
    public bool Toggle(InteriorUse use)
    {
        switch (use.Kind)
        {
            case InteriorUseKind.Door:
                _wanted[use.Index] = !_wanted[use.Index];
                Moving = true;
                break;
            case InteriorUseKind.Furniture when _room.Furniture[use.Index].IsSwitched:
                _on[use.Index] = !_on[use.Index];
                break;
            default:
                return false;
        }

        Revision++;
        return true;
    }

    /// <summary>Where someone who climbs into a bed lands on it, near its open end, vehicle space; null when it is not one to climb into.</summary>
    public Vector3? ClimbTo(InteriorUse use)
    {
        const float FromEnd = 0.5f;
        if (use.Kind != InteriorUseKind.Furniture || _room.Furniture[use.Index] is not { } bed || !_room.IsRaisedBed(bed))
        {
            return null;
        }

        return new Vector3(bed.Offset, bed.Top, bed.Center.Z + bed.HalfExtents.Z - FromEnd);
    }

    /// <summary>One fixed step.</summary>
    /// <param name="speed">Of the vehicle, m/s: it does not drive about with its doors open.</param>
    /// <param name="person">
    /// Feet of someone on foot, vehicle space: an outer door that closes waits for them to be out of its way. An inner one has no
    /// room for that: it goes through them, and is solid again once they are clear of it.
    /// </param>
    /// <param name="meets">Whether a leaf of an outer door would meet something there; null for nothing. Doors stop on what they meet, and give way to it.</param>
    /// <param name="pull">What pulls on whatever hangs loose, vehicle space, m/s²: its own acceleration, the other way.</param>
    public void Step(float dt, float speed, Vector3? person, LeafTest? meets = null, Vector3 pull = default)
    {
        if (MathF.Abs(speed) > DrivingOff)
        {
            CloseUp();
        }

        if (!Moving && !_passing && !_ajar)
        {
            return;
        }

        var moved = Moving;
        Moving = false;
        _ajar = false;
        for (var i = 0; i < _wanted.Length; i++)
        {
            var door = _room.Doors[i];
            for (var leaf = 0; leaf < door.LeafCount; leaf++)
            {
                var k = _firstLeaf[i] + leaf;
                _previous[k] = _open[k];
                Swing(i, leaf, ref _open[k], ref _rate[k], dt, person, meets, pull);
                Moving |= _open[k] != _previous[k] || _rate[k] != 0f;
                _ajar |= door.IsExterior && (_open[k] != 0f || _wanted[i]); // Something may come and push it.
            }

            if (door.Kind == DoorKind.Sliding && _open[_firstLeaf[i]] == _previous[_firstLeaf[i]])
            {
                Settle(i);
            }

            PlaceDoor(i);
        }

        LetThrough(person, dt);
        if (moved && !Moving)
        {
            Revision++; // At rest where the last step left them.
        }
    }

    /// <summary>One leaf: driven to where it is wanted, shaken by the vehicle, held by what it meets.</summary>
    private void Swing(int index, int leaf, ref float open, ref float rate, float dt, Vector3? person, LeafTest? meets, Vector3 pull)
    {
        var door = _room.Doors[index];
        var target = _wanted[index] ? 1f : 0f;
        var before = open;
        if (door.Swings && open > 0f)
        {
            rate += DoorShape.SwingPull(door, leaf, open, pull) * dt;
        }

        if (open != target || rate != 0f)
        {
            SwingMotion.Drive(ref open, ref rate, target, Fastest, Push, Near, dt);
        }

        if (!door.IsExterior)
        {
            return;
        }

        if (open < before && person is { } feet && Catches(index, leaf, before, open, feet))
        {
            (open, rate) = (before, 0f); // Held where it is.
            return;
        }

        // Closed for good: in its wall, nothing to meet.
        if (meets == null || (open == 0f && before == 0f) || !meets(index, leaf, DoorShape.Leaf(_vehicle, door, leaf, open)))
        {
            return;
        }

        // Where it was if there is still room there, so that a leaf at a stop is still; else out of the way of what came.
        var stop = before != open && !meets(index, leaf, DoorShape.Leaf(_vehicle, door, leaf, before)) ? before : Room(index, leaf, open, meets);
        if (stop is { } free)
        {
            SwingMotion.Meet(ref open, ref rate, free, Math.Clamp((free - before) / dt, -Fastest, Fastest), MathF.Sign(free - open));
        }
        else
        {
            (open, rate) = (before, 0f);
        }
    }

    /// <summary>The nearest place where a leaf meets nothing, either way; null without any.</summary>
    private float? Room(int index, int leaf, float open, LeafTest meets)
    {
        var door = _room.Doors[index];
        var most = door.Swings ? DoorShape.Widest : 1f;
        var middle = (int)MathF.Round(open / Search);
        for (var k = 0; k <= (int)(DoorShape.Widest / Search) + 1; k++)
        {
            for (var way = -1; way <= 1; way += 2)
            {
                var at = (middle + (way * k)) * Search;
                if (at >= 0f && at <= most && (k > 0 || way > 0) && !meets(index, leaf, DoorShape.Leaf(_vehicle, door, leaf, at)))
                {
                    return at;
                }
            }
        }

        return null;
    }

    /// <summary>The goods on the floor of the cargo box, as high as their share of its volume.</summary>
    internal void HoldGoods(float share)
    {
        if (share == _goodsShare)
        {
            return;
        }

        _goodsShare = share;
        if (share > 0f)
        {
            var (center, half) = _vehicle.Cargo.Filled(share);
            _boxes[_goods] = new ColliderBox(center, half);
        }
        else
        {
            _boxes[_goods] = OutOfUse();
        }
    }

    /// <summary>
    /// What someone can point at, in vehicle space. From outside, the doors in the walls. From the room, everything, but not what a
    /// closed door hides. From inside a shower, that shower, what stands in it and its door only. Returns how many.
    /// </summary>
    /// <param name="eye">Of someone inside, vehicle space; null for someone outside.</param>
    /// <param name="owners">What each box is for, to give <see cref="UseOf"/>. Several may be for one door.</param>
    /// <param name="background">First of those that only count when nothing before them is pointed at: open doorways one sees through.</param>
    public int Targets(Vector3? eye, Span<ColliderBox> boxes, Span<int> owners, out int background)
    {
        var count = 0;
        var cell = eye is { } from ? ShowerAround(from) : -1;
        var wheel = _room.Doors.Length + _room.Furniture.Length;
        var showerOpen = true;
        for (var i = 0; i < _room.Doors.Length; i++)
        {
            var door = _room.Doors[i];
            if (door.IsExterior ? cell >= 0 : eye == null)
            {
                continue;
            }

            if (door.IsExterior || cell >= 0)
            {
                Add(DoorShape.Opening(_vehicle, door), i, boxes, owners);
            }

            if (door.IsExterior ? eye == null : cell < 0) // From inside, the leaves of an open outer door are behind the walls.
            {
                for (var leaf = 0; leaf < door.LeafCount; leaf++)
                {
                    Add(DoorShape.Leaf(_vehicle, door, leaf, _open[_firstLeaf[i] + leaf]), i, boxes, owners);
                }
            }

            showerOpen &= door.IsExterior || _wanted[i];
        }

        for (var i = 0; eye != null && i < _room.Furniture.Length; i++)
        {
            var piece = _room.Furniture[i];
            var shown = cell >= 0 ? _cell[i] == cell : _cell[i] < 0 || showerOpen;
            var climbed = eye is { } at && _room.IsRaisedBed(piece) && !_room.IsInAlcove(at);
            if ((piece.IsSwitched && shown) || (climbed && cell < 0))
            {
                var (center, half) = FurnitureShape.Fittings(piece);
                Add(new ColliderBox(center, half), _room.Doors.Length + i, boxes, owners);
            }
        }

        if (eye != null && cell < 0 && _vehicle.Trailer == null)
        {
            Add(InteriorShell.SeatBox(_vehicle), wheel, boxes, owners);
        }

        background = count;
        for (var i = 0; eye != null && cell < 0 && i < _room.Doors.Length; i++)
        {
            if (!_room.Doors[i].IsExterior && _wanted[i])
            {
                Add(DoorShape.Opening(_vehicle, _room.Doors[i]), i, boxes, owners);
            }
        }

        return count;

        void Add(in ColliderBox box, int owner, Span<ColliderBox> to, Span<int> of)
        {
            to[count] = box;
            of[count++] = owner;
        }
    }

    /// <summary>The shower a point is in, seen from above, -1 for none.</summary>
    private int ShowerAround(Vector3 point)
    {
        for (var i = 0; i < _room.Furniture.Length; i++)
        {
            var piece = _room.Furniture[i];
            var from = Vector3.Abs(point - piece.Center);
            if (piece.Kind == FurnitureKind.Shower && from.X < piece.HalfExtents.X && from.Z < piece.HalfExtents.Z)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>What an owner given by <see cref="Targets"/> stands for; nothing for a negative one.</summary>
    public InteriorUse UseOf(int owner)
    {
        var doors = _room.Doors.Length;
        return owner < 0 ? default
            : owner < doors ? new InteriorUse(InteriorUseKind.Door, owner)
            : owner < doors + _room.Furniture.Length ? new InteriorUse(InteriorUseKind.Furniture, owner - doors)
            : new InteriorUse(InteriorUseKind.Wheel, 0);
    }

    /// <summary>Where to show the prompt of a use, vehicle space.</summary>
    public Vector3 AnchorOf(InteriorUse use) => use.Kind switch
    {
        InteriorUseKind.Door => DoorShape.Opening(_vehicle, _room.Doors[use.Index]).Center,
        InteriorUseKind.Furniture => FurnitureShape.Fittings(_room.Furniture[use.Index]).Center,
        _ => InteriorShell.SeatBox(_vehicle).Center,
    };

    /// <summary>A sliding door that stopped is solid where it stands.</summary>
    private void Settle(int door)
    {
        if (_solid[door] != _open[_firstLeaf[door]])
        {
            _solid[door] = _open[_firstLeaf[door]];
            _solidChanged = true;
        }
    }

    /// <summary>Inner doors go through whoever is in their way, then push them out of it.</summary>
    private void LetThrough(Vector3? person, float dt)
    {
        _passing = false;
        for (var i = 0; i < _wanted.Length; i++)
        {
            var door = _room.Doors[i];
            if (door.IsExterior)
            {
                continue;
            }

            var leaf = DoorShape.Leaf(_vehicle, door, 0, _open[_firstLeaf[i]]);
            if (_open[_firstLeaf[i]] != (_wanted[i] ? 1f : 0f))
            {
                // On the move it goes through them; what it still has to push them by is known once it stops.
                var passes = person is { } near && Distance(leaf, near) < PersonNear;
                _aside[i] = passes ? float.MaxValue : 0f;
                _boxes[_firstBox[i]] = passes ? OutOfUse() : leaf;
                _passing = true;
                continue;
            }

            if (_aside[i] <= 0f || person is not { } feet)
            {
                _aside[i] = 0f;
                _boxes[_firstBox[i]] = leaf;
                continue;
            }

            // At rest, solid again: from just short of them to its place, it eases them out of its way.
            var normal = Vector3.Transform(Vector3.UnitX, leaf.Rotation);
            _side[i] = _aside[i] == float.MaxValue ? MathF.Sign(Vector3.Dot(feet - leaf.Center, normal)) : _side[i];
            _aside[i] = MathF.Min(_aside[i], PersonNear - Distance(leaf, feet)) - (PushSpeed * dt);
            _boxes[_firstBox[i]] = leaf with { Center = leaf.Center - (normal * _side[i] * MathF.Max(_aside[i], 0f)) };
            _passing = true;
        }
    }

    private ColliderBox OutOfUse() => new(new Vector3(0f, _room.Floor - 0.1f, -_vehicle.Chassis.BodyForward), new Vector3(0.01f));

    private void CloseUp()
    {
        for (var i = 0; i < _wanted.Length; i++)
        {
            if (_wanted[i] && _room.Doors[i].IsExterior)
            {
                _wanted[i] = false;
                Moving = true;
            }
        }
    }

    private void PlaceDoor(int index)
    {
        var door = _room.Doors[index];
        var box = _firstBox[index];
        for (var leaf = 0; leaf < door.LeafCount; leaf++)
        {
            _boxes[box++] = DoorShape.Leaf(_vehicle, door, leaf, _open[_firstLeaf[index] + leaf]);
        }

        if (door.WalkUp)
        {
            _boxes[box] = DoorShape.Slope(_vehicle, door, _open[_firstLeaf[index]]);
        }
    }

    /// <summary>A leaf on its way to <paramref name="next"/> would come onto someone, and closer than it is.</summary>
    private bool Catches(int index, int leaf, float now, float next, Vector3 feet)
    {
        var door = _room.Doors[index];
        var distance = Distance(DoorShape.Leaf(_vehicle, door, leaf, next), feet);
        return distance < PersonRadius && distance < Distance(DoorShape.Leaf(_vehicle, door, leaf, now), feet);
    }

    /// <summary>From an upright leaf to the axis of someone standing.</summary>
    private static float Distance(in ColliderBox leaf, Vector3 feet)
    {
        var y = Math.Clamp(leaf.Center.Y, feet.Y, feet.Y + PersonHeight);
        var local = Vector3.Transform(feet with { Y = y } - leaf.Center, Quaternion.Conjugate(leaf.Rotation));
        return Vector3.Distance(local, Vector3.Clamp(local, -leaf.HalfExtents, leaf.HalfExtents));
    }
}
