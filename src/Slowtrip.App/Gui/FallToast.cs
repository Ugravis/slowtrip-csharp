using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary><see cref="Toast"/> that says why the player is on the ground: their two-wheeler hit something, or fell. Allocation-free.</summary>
public sealed class FallToast
{
    private const float Time = 3.5f; // s

    private float _left;

    public void Show() => _left = Time;

    /// <param name="top">Top of the toast, screen pixels.</param>
    public void Draw(float top)
    {
        _left = MathF.Max(_left - ImGui.GetIO().DeltaTime, 0f);
        if (_left > 0f)
        {
            Toast.Draw(LucideIcons.TriangleAlert, UiText.Text(TextId.NoticeThrown), DamageNotice.DamageU32, DamageNotice.DamageEdgeU32, top, _left, Time);
        }
    }
}
