#ifndef ASCII_WIND_INCLUDED
#define ASCII_WIND_INCLUDED

float4 _AsciiWind;
float4 _AsciiWindOff; // advected offset, then the active location's world-space centre

// Periodic lattice. The 2560 m CPU wrap is exactly one period at both scales.
float WindHash(float2 cell)
{
    cell = frac(cell / 256.0) * 256.0;
    cell = frac(cell * float2(0.1031, 0.11369));
    cell += dot(cell, cell + 19.19);
    return frac(cell.x * cell.y);
}

float WindNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(WindHash(cell), WindHash(cell + float2(1, 0)), f.x),
                lerp(WindHash(cell + float2(0, 1)), WindHash(cell + 1), f.x), f.y);
}

float2 WindCoordinates(float2 world)
{
    return world - _AsciiWindOff.zw - _AsciiWindOff.xy;
}

float WindGust(float2 world)
{
    return smoothstep(0.33, 0.78, WindNoise(WindCoordinates(world) * 0.1 + 3.1));
}

float3 FoliageMotion(float3 world, float height, float phase, float t)
{
    float strength = saturate(_AsciiWind.z);
    float gust = WindGust(world.xz);
    float2 forward = _AsciiWind.xy;
    float2 side = float2(-forward.y, forward.x);
    float load = strength * (0.025 + 0.14 * gust) * height;
    float flutter = sin(t * 1.65 + phase) * load * 0.23;
    float2 bend = forward * load + side * flutter;
    return float3(bend.x, -load * height * 0.17, bend.y);
}

#endif
