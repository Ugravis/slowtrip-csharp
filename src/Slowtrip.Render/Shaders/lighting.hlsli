// Dynamic lights shared by the terrain and prop fragment shaders: fragment uniform buffer slot 1.
// Layout must match SceneLights (Lighting/SceneLights.cs).
#define MAX_SPOTS 8

[[vk::binding(1, 3)]]
cbuffer Lights : register(b1, space3)
{
    float4 LightInfo; // x: spot count.
    // Per spot, three entries: position, w: 1 / range². Direction (unit), w: cos(outer angle).
    // Color times intensity, w: 1 / (cos(inner angle) - cos(outer angle)).
    float4 Spots[MAX_SPOTS * 3];
};

// Light reaching a surface from every spot, to multiply by its albedo. No shadows.
float3 SpotLighting(float3 world, float3 n)
{
    float3 sum = float3(0.0, 0.0, 0.0);
    int count = (int)LightInfo.x;
    for (int i = 0; i < count; i++)
    {
        float4 p = Spots[i * 3];
        float4 d = Spots[i * 3 + 1];
        float4 c = Spots[i * 3 + 2];
        float3 toLight = p.xyz - world;
        float dist2 = dot(toLight, toLight);
        float3 l = toLight * rsqrt(max(dist2, 1e-4));
        float range = saturate(1.0 - dist2 * p.w);
        float cone = saturate((dot(-l, d.xyz) - d.w) * c.w);
        sum += c.rgb * (saturate(dot(n, l)) * range * range * cone * cone);
    }

    return sum;
}
