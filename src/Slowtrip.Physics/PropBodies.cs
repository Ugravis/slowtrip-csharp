using System.Numerics;

namespace Slowtrip.Physics;

/// <summary>
/// A set of identical loose props (traffic cones, say) that vehicles knock over, each with a home
/// pose to go back to. Creating allocates; <see cref="ResetAll"/> and queries do not.
/// </summary>
public sealed class PropBodies
{
    private readonly PhysicsBody[] _bodies;
    private readonly Vector3[] _homes;

    /// <param name="homes">Body origin of each prop at rest, upright.</param>
    public PropBodies(PhysicsWorld world, in DynamicBodyDesc desc, ReadOnlySpan<Vector3> homes)
    {
        _homes = homes.ToArray();
        _bodies = new PhysicsBody[_homes.Length];
        for (var i = 0; i < _bodies.Length; i++)
        {
            _bodies[i] = world.CreateDynamicBody(desc, _homes[i], Quaternion.Identity, PhysicsLayers.Props);
        }
    }

    public ReadOnlySpan<PhysicsBody> Bodies => _bodies;

    /// <summary>True while any prop moves (is simulated, not asleep).</summary>
    public bool AnyActive
    {
        get
        {
            foreach (var body in _bodies)
            {
                if (body.IsActive)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Every prop back home, upright and still.</summary>
    public void ResetAll()
    {
        for (var i = 0; i < _bodies.Length; i++)
        {
            _bodies[i].Reset(_homes[i], Quaternion.Identity);
        }
    }
}
