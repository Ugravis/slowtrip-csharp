using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// <see cref="Toast"/>s at the wheel: the points the last impact cost (that one only), a repair, and why a damaged
/// engine just stopped. Allocation-free.
/// </summary>
public sealed class DamageNotice
{
    private const float DamageTime = 2f; // s, after the impact.
    private const float RepairTime = 2.5f;
    private const float EngineTime = 5f; // Longer to read, and says what to do.
    internal const float Gap = 6f;
    internal const uint DamageU32 = 0xFF7A7AFFu; // Lighter than UiTheme.Danger: read at a glance on the dark panel.
    internal const uint DamageEdgeU32 = 0xFF4444EFu; // UiTheme.DangerHovered, ABGR.
    internal const uint StalledU32 = 0xFF4DC0FFu;
    internal const uint StalledEdgeU32 = 0xFF0B9EF5u; // UiTheme.Warning, ABGR.
    internal const uint RepairU32 = 0xFFFFFFFFu;
    internal const uint RepairEdgeU32 = 0xFF5EC522u;

    private Vehicle? _vehicle; // Whose damage it follows.
    private float _seen; // Of its TotalDamageTaken.
    private float _points;
    private int _repairs;
    private bool _stalled;
    private bool _broken;

    // Seconds each message has left.
    private float _damageLeft;
    private float _repairLeft;
    private float _stalledLeft;
    private float _brokenLeft;

    /// <param name="repairs">Repairs made so far: a new one shows its message.</param>
    /// <param name="top">Where the first message goes, screen pixels.</param>
    public void Draw(Vehicle vehicle, int repairs, float top)
    {
        Follow(vehicle, repairs, ImGui.GetIO().DeltaTime);
        var gap = UiTheme.Scaled(Gap);
        if (_damageLeft > 0f)
        {
            Span<byte> buf = stackalloc byte[64];
            Utf8.TryWrite(buf, $"+{_points:F0} ", out var n);
            var words = UiText.Text(TextId.NoticeDamage);
            var length = Math.Min(words.Length, buf.Length - n);
            words[..length].CopyTo(buf[n..]);
            top = gap + Toast.Draw(LucideIcons.TriangleAlert, buf[..(n + length)], DamageU32, DamageEdgeU32, top, _damageLeft, DamageTime);
        }

        if (_repairLeft > 0f)
        {
            top = gap + Toast.Draw(LucideIcons.Wrench, UiText.Text(TextId.NoticeRepaired), RepairU32, RepairEdgeU32, top, _repairLeft, RepairTime);
        }

        if (_brokenLeft > 0f)
        {
            Toast.Draw(LucideIcons.Engine, UiText.Text(TextId.NoticeEngineBroken), DamageU32, DamageEdgeU32, top, _brokenLeft, EngineTime);
        }
        else if (_stalledLeft > 0f)
        {
            Toast.Draw(LucideIcons.PowerOff, UiText.Text(TextId.NoticeStalled), StalledU32, StalledEdgeU32, top, _stalledLeft, EngineTime);
        }
    }

    /// <summary>Starts, runs down and cancels the messages.</summary>
    private void Follow(Vehicle vehicle, int repairs, float dt)
    {
        if (_vehicle != vehicle)
        {
            _vehicle = vehicle;
            _seen = vehicle.TotalDamageTaken;
            _repairs = repairs;
            _stalled = _broken = false; // Tells why the engine of the one just taken is off.
            _damageLeft = _repairLeft = 0f;
        }

        _damageLeft = MathF.Max(_damageLeft - dt, 0f);
        _repairLeft = MathF.Max(_repairLeft - dt, 0f);
        if (vehicle.TotalDamageTaken != _seen)
        {
            _seen = vehicle.TotalDamageTaken;
            if (vehicle.ImpactDamage >= 1f)
            {
                _points = vehicle.ImpactDamage;
                _damageLeft = DamageTime;
                _repairLeft = 0f;
            }
        }

        if (_repairs != repairs)
        {
            _repairs = repairs;
            _repairLeft = RepairTime;
            _damageLeft = 0f;
        }

        Track(vehicle.Stalled, ref _stalled, ref _stalledLeft, dt);
        Track(vehicle.EngineBroken, ref _broken, ref _brokenLeft, dt);
    }

    /// <summary>A state's message starts with it, and does not outlive it.</summary>
    private static void Track(bool on, ref bool was, ref float left, float dt)
    {
        left = !on ? 0f : was ? MathF.Max(left - dt, 0f) : EngineTime;
        was = on;
    }
}
