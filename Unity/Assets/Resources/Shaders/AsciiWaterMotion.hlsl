#ifndef ASCII_WATER_MOTION_INCLUDED
#define ASCII_WATER_MOTION_INCLUDED

float4 _AsciiWind;    // direction, strength, distance travelled
float4 _AsciiWindOff; // horizontal gust offset and local reference position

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
    wind = dot(wind, wind) > 0.001 ? normalize(wind) : float2(1, 0);
    float2 crossWind = float2(-wind.y, wind.x);
    float gust = smoothstep(0.20, 0.85, WNoise((p - _AsciiWindOff.xy) * 0.26 + 5.3));
    float strength = saturate(_AsciiWind.z * 0.78);
    float amplitude = 0.009 + strength * lerp(0.027, 0.075, gust);
    float2 advected = p - current * t;
    float3 waves = WaterTrain(advected, wind, 2.4, amplitude * 0.55, t * 1.65 + _AsciiWind.w * 0.40);
    waves += WaterTrain(advected, normalize(wind + crossWind * 0.47), 4.6, amplitude * 0.30, t * 2.60 + _AsciiWind.w * 0.52);
    waves += WaterTrain(advected, normalize(wind - crossWind * 0.65), 7.1, amplitude * 0.15, t * 3.30 + _AsciiWind.w * 0.65);
    return waves + flow * saturate(speed);
}

float2 WaterReflectionOffset(float2 slope)
{
    float3 viewSlope = TransformWorldToViewDir(float3(slope.x, 0, slope.y));
    return clamp(viewSlope.xy * 0.052, -0.024, 0.024);
}

#endif
