using Slowtrip.Input;
using Slowtrip.Render;

namespace Slowtrip.App.Input;

/// <summary>Camera poses of one map, kept while another map is shown.</summary>
public readonly record struct CameraViews(Camera Fly, Camera Map, MapCameraPose MapOrbit);
