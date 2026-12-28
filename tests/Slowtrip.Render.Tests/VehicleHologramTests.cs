using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Render.Tests;

/// <summary>Holograms of the vehicles as shipped: on the CPU only, no window.</summary>
public class VehicleHologramTests
{
    public static TheoryData<string> Models
    {
        get
        {
            var models = new TheoryData<string>();
            foreach (var folder in (string[])["Vehicles", "Trailers", "Cycles"])
            {
                foreach (var path in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, folder), "*.json"))
                {
                    models.Add(Path.GetRelativePath(AppContext.BaseDirectory, path));
                }
            }

            return models;
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void EveryModel_IsBuilt(string path)
    {
        var blueprint = new VehicleBlueprint(VehicleDefinitionLoader.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
        var mesh = new HologramMesh();
        new VehicleHologram().Build(blueprint, mesh);
        Assert.False(mesh.Faces.IsEmpty);
    }
}
