using System.Numerics;

namespace Slowtrip.Input;

/// <summary>Where a seated driver's head is, in vehicle space (X right, Y up, -Z forward).</summary>
/// <param name="Neck">Point the head turns about.</param>
/// <param name="Eye">Between the eyes, looking ahead.</param>
/// <param name="WindowX">The window on the driver's side, on the left: its X.</param>
public readonly record struct HeadMount(Vector3 Neck, Vector3 Eye, float WindowX);
