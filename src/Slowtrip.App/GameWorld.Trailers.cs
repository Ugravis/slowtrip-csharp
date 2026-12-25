using System.Numerics;
using Slowtrip.App.Input;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App;

/// <summary>Attaching and detaching trailers (G, or E next to one), and starting with one.</summary>
public sealed unsafe partial class GameWorld
{
    /// <summary>Detaches the trailer, or attaches the one in reach; nothing when neither can be done now.</summary>
    private void ToggleTrailer()
    {
        if (AtTheWheel)
        {
            _active.Fleet.ToggleTrailer();
        }
    }

    /// <summary>E at the wheel: what the prompt says. Fuel and repairs work while it is held (<see cref="MapSession.UseHeld"/>).</summary>
    private void RunSelectedAction()
    {
        if (_exchange.IsOpen || _active.SelectedAction == VehicleAction.LoadCargo)
        {
            ToggleCargo();
        }
        else if (_active.SelectedAction == VehicleAction.AttachTrailer)
        {
            ToggleTrailer();
        }
    }

    /// <summary>Dev option: in that vehicle, or the first that can tow the trailer; attached to it at once.</summary>
    private void StartWith(string? vehicleId, string? trailerId)
    {
        var fleet = _active.Fleet;
        var trailer = -1;
        for (var i = 0; i < fleet.Trailers.Length && trailerId != null; i++)
        {
            trailer = fleet.Trailers[i].Definition.Id == trailerId ? i : trailer;
        }

        var coupling = trailer >= 0 ? fleet.Trailers[trailer].Definition.Trailer : null;
        var vehicle = vehicleId != null ? fleet.IndexOf(vehicleId)
            : coupling != null ? Array.FindIndex(_catalog.Definitions, d => d.Hitches.Any(h => h.Kind.Accepts(coupling.Coupling)))
            : throw new ArgumentException($"No trailer '{trailerId}'.");
        if (vehicle < 0)
        {
            throw new ArgumentException($"No vehicle '{vehicleId}'.");
        }

        _active.EnterVehicle(vehicle);
        _player.OnVehicleChanged();
        if (coupling == null)
        {
            return;
        }

        var parked = fleet.Trailers[trailer].Body;
        var hitch = Array.Find(ActiveVehicle.Definition.Hitches, h => h.Kind.Accepts(coupling.Coupling))
            ?? throw new ArgumentException($"{ActiveVehicle.Definition.Id} cannot tow '{trailerId}'.");
        var at = parked.Position + Vector3.Transform(coupling.Coupler - hitch.PositionFor(coupling.Coupling), parked.Rotation);
        var heading = Vector3.Transform(-Vector3.UnitZ, parked.Rotation);
        fleet.Place(ActiveVehicle, new Vector2(at.X, at.Z), Vector2.Normalize(new Vector2(heading.X, heading.Z)));
        fleet.ToggleTrailer();
        for (var i = 0; i < 2.0 / SimStep && ActiveVehicle.Trailer == null; i++)
        {
            fleet.Tick((float)SimStep);
        }
    }
}
