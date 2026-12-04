#ifndef ASCII_WATER_MOTION_INCLUDED
#define ASCII_WATER_MOTION_INCLUDED

#include "AsciiWind.hlsl"

float4 _AsciiSkySun, _AsciiSkySunColor;

float WHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float WNoise(float2 p)
{
    float2 i = floor(p), f = frac(p), u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(WHash(i), WHash(i + float2(1, 0)), u.x),
                lerp(WHash(i + float2(0, 1)), WHash(i + float2(1, 1)), u.x), u.y);
}

// Height in metres and the two horizontal derivatives of the same wave train.
float3 WaterTrain(float2 p, float2 direction, float waveNumber, float amplitude, float phase)
{
    float a = dot(p, direction) * waveNumber - phase;
    return amplitude * float3(sin(a), waveNumber * cos(a) * direction);
}

float3 WaterWaves(float2 world, float t, float3 mode)
{
    float2 p = world - _AsciiWindOff.zw;
    float2 current = mode.yz;
    float speed = length(current);
    float2 along = speed > 0.001 ? current / max(0.001, speed) : float2(1, 0);
    float3 flow = WaterTrain(p, along, 3.8, 0.004 + 0.017 * saturate(speed), t * (1.0 + speed * 3.8));
    if (mode.x > 0.5) return flow;

    float2 wind = _AsciiWind.xy;
    float gust = WindGust(world);
    float strength = saturate(_AsciiWind.z);
    float amplitude = 0.006 + strength * lerp(0.012, 0.034, gust);
    float2 advected = p - current * t;
    // Keep wave axes fixed. Turning the wind changes their weights, never the
    // phase across the entire river or lake.
    const float2 a = float2(1, 0), b = float2(0, 1), c = float2(0.6, 0.8);
    float3 waves = WaterTrain(advected, a, 2.2, amplitude * (0.24 + 0.26 * abs(wind.x)), t * 1.32);
    waves += WaterTrain(advected, b, 3.6, amplitude * (0.17 + 0.23 * abs(wind.y)), t * 1.88);
    waves += WaterTrain(advected, c, 5.2, amplitude * (0.10 + 0.10 * abs(dot(wind,c))), t * 2.35);
    return waves + flow * saturate(speed);
}

float2 WaterReflectionOffset(float2 slope)
{
    float3 viewSlope = TransformWorldToViewDir(float3(slope.x, 0, slope.y));
    return clamp(viewSlope.xy * 0.032, -0.008, 0.008);
}

float WaterCloudCover(float3 ray, float t)
{
    float overcast = _AsciiSkySun.w;
    float2 cloud = ray.xz / (0.30 + saturate(ray.y));
    cloud = cloud * float2(3.2, 4.1) - _AsciiWind.xy * 0.12;
    cloud -= float2(0.019, 0.011) * t;
    float field = 0.65 * WNoise(cloud) + 0.26 * WNoise(cloud * 2.1 + 9.7)
                + 0.09 * WNoise(cloud * 4.3 + 1.4);
    return smoothstep(0.44 - 0.14 * overcast, 0.65 - 0.14 * overcast, field);
}

float3 DayWaterSky(float3 ray, float cover)
{
    float overcast = _AsciiSkySun.w;
    float3 blue = lerp(float3(0.46, 0.60, 0.73), float3(0.16, 0.37, 0.67), saturate(ray.y));
    float3 clouds = lerp(float3(0.68, 0.77, 0.88), float3(0.96, 0.97, 1.0), cover);
    float sun = saturate(dot(ray, _AsciiSkySun.xyz));
    float glow = pow(sun, 36.0) * 0.44 + smoothstep(0.996, 0.999, sun) * 0.88;
    float3 colour = lerp(blue, clouds, cover * 0.89);
    colour = lerp(colour, colour * float3(0.57, 0.63, 0.69), overcast * 0.72);
    return colour + _AsciiSkySunColor.rgb * glow * (1.0 - cover * 0.75) * (1.0 - overcast * 0.85);
}

#endif
