using System.Numerics;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Falling after a recovery: until a wheel touches the ground, the driving keys shift the vehicle instead of driving it.</summary>
public sealed partial class Vehicle
{
    private const float DropSpeed = 3f; // m/s it shifts at, at most: about a metre over the fall.
    private const float DropAcceleration = 15f; // m/s².
    private const float DropTime = 2f; // s after which it drives again anyway, hung on something.

    private VehicleControls _controls; // As given, also while dropping.
    private float _dropLeft; // s, 0 when not dropping.

    /// <summary>Put in the air by a recovery, and no wheel has touched the ground since.</summary>
    public bool Dropping => _dropLeft > 0f;

    /// <summary>Puts the vehicle at rest at a pose above the ground: the driver can shift it a little while it falls.</summary>
    public void Drop(Vector3 position, Quaternion rotation)
    {
        Teleport(position, rotation);
        _dropLeft = DropTime;
    }

    /// <summary>Shifts the falling vehicle along the ground, as the driver asks; it lands without that speed.</summary>
    private void SteerDrop(int contacts, Vector3 forward, Vector3 right, float dt)
    {
        if (!Dropping)
        {
            return;
        }

        var velocity = Body.LinearVelocity;
        if (contacts > 0 || TowedBy is { Dropping: false })
        {
            _dropLeft = 0f;
            Body.AddForce((velocity with { Y = 0f }) * (-Mass / dt));
            return;
        }

        _dropLeft = MathF.Max(_dropLeft - dt, 0f);
        ref readonly var controls = ref (TowedBy ?? this)._controls; // A trailer goes along.
        var wanted = ((forward * controls.Drive) + (right * controls.Steer)) with { Y = 0f };
        wanted *= DropSpeed / MathF.Max(wanted.Length(), 1f); // No faster on the diagonal.
        var change = wanted - (velocity with { Y = 0f });
        var most = DropAcceleration * dt;
        Body.AddForce(change * (MathF.Min(1f, most / MathF.Max(change.Length(), 1e-6f)) * Mass / dt));
    }
}
