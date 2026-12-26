using System.Numerics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Interactables;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App;

/// <summary>Loading and unloading the driven vehicle, or its trailer, at a cargo site (E): the panel, and the cursor it needs.</summary>
public sealed unsafe partial class GameWorld
{
    private const float LoadingSpeed = 1f; // m/s. Goods change hands only in a vehicle about stopped.

    private readonly CargoExchange _exchange = new();
    private CargoTab _cargoTab;
    private Vehicle? _cargoVehicle; // The panel is about this one, at that place: closed otherwise.
    private Vehicle? _cargoTrailer;
    private int _cargoPlace;
    private bool _cargoFreedCursor; // The panel took the cursor from the camera: given back when it closes.

    private bool _cargoStarts; // Dev option: the panel opens at the first frame.

    private bool SlowEnoughToLoad => MathF.Abs(ActiveVehicle.ForwardSpeed) < LoadingSpeed;

    /// <summary>E at the wheel: opens the panel of the site in range, or closes it. False when there is nothing to do.</summary>
    private bool ToggleCargo()
    {
        if (CloseCargo())
        {
            return true;
        }

        var place = AtTheWheel ? _active.InteractableFor(VehicleAction.LoadCargo) : -1;
        if (place < 0 || _active.CargoSiteOf(place) is not { } site || !SlowEnoughToLoad)
        {
            return false;
        }

        var trailer = ActiveVehicle.Trailer;
        _exchange.Open(ActiveVehicle.TakesGoods ? ActiveVehicle.Cargo : null, trailer is { TakesGoods: true } ? trailer.Cargo : null, site);
        CargoPanel.Reset();
        _cargoTab = _exchange.HasDelivery ? CargoTab.Vehicle : CargoTab.Site;
        _cargoVehicle = ActiveVehicle;
        _cargoTrailer = trailer;
        _cargoPlace = place;
        _cargoFreedCursor = _player.Captured;
        _player.ReleaseCursor();
        return true;
    }

    /// <summary>Closes the cargo panel; what was loaded or unloaded stays so. False when it was not open.</summary>
    public bool CloseCargo()
    {
        if (!_exchange.IsOpen)
        {
            return false;
        }

        _exchange.Close();
        LeaveCargo();
        return true;
    }

    private void LeaveCargo()
    {
        _cargoVehicle = _cargoTrailer = null;
        if (_cargoFreedCursor && _cameraMode == CameraMode.Player)
        {
            _player.Capture();
        }

        _cargoFreedCursor = false;
    }

    /// <summary>The panel does not outlive what it is about: the vehicle, its trailer, the place, the driver at the wheel, the free cursor.</summary>
    private void SyncCargo()
    {
        if (_exchange.IsOpen && (!AtTheWheel || ActiveVehicle != _cargoVehicle || ActiveVehicle.Trailer != _cargoTrailer || _active.Fleet.AttachingTrailer || _player.Captured || !_active.IsUsable(_cargoPlace)))
        {
            CloseCargo();
        }
    }

    private void DrawCargoPanel()
    {
        if (_cargoStarts)
        {
            _cargoStarts = false;
            ToggleCargo();
        }

        SyncCargo();
        if (!_exchange.IsOpen)
        {
            return;
        }

        switch (CargoPanel.Draw(_exchange, CargoPlaceName(_active.Interactables[_cargoPlace].Kind), ref _cargoTab))
        {
            case CargoPanelResult.Confirmed:
                CloseCargo();
                break;
            case CargoPanelResult.Cancelled:
                _exchange.Cancel();
                LeaveCargo();
                break;
        }
    }

    private static TextId CargoPlaceName(InteractableKind kind) => kind == InteractableKind.BaseCamp ? TextId.BaseCamp : TextId.SupplyDepot;

    /// <summary>Dev option: at the depot, stopped in its bay with the panel open.</summary>
    private void StartAtCargo()
    {
        for (var i = 0; i < _active.Interactables.Length; i++)
        {
            var site = _active.Interactables[i];
            if (site.Kind == InteractableKind.SupplyDepot)
            {
                var bay = site.ToWorld(new Vector3(0f, 0f, -CargoBay.Middle));
                _active.Fleet.Place(ActiveVehicle, new Vector2(bay.X, bay.Z), new Vector2(-site.Heading.Y, site.Heading.X));
                ActiveVehicle.Cargo.FillTo(ActiveVehicle.TakesGoods ? 0.5f : 0f);
                _player.OnVehicleChanged();
                _cargoStarts = true;
                return;
            }
        }
    }
}
