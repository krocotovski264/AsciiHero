// Flat ASCII grass. The bottom of the ink stays at the terrain sample.
// Wind and contacts move the tip in the view plane and lower it under load.
Shader "AsciiHero/Grass"
{
    Properties
    {
        _GrassA ("colour A", Color) = (0.16, 0.50, 0.24, 1)
        _GrassB ("colour B", Color) = (0.50, 0.78, 0.36, 1)
        _GrassH ("height", Float) = 1
        _GrassWidth ("width", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Grass"
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_GrassStrokes); SAMPLER(sampler_GrassStrokes);
            TEXTURE2D(_AsciiLitTex); SAMPLER(sampler_AsciiLitTex);
            TEXTURE2D(_AsciiNDTex); SAMPLER(sampler_AsciiNDTex);
            SAMPLER(ascii_point_clamp_sampler); float _AsciiDepthLit;
            float _AsciiExposure, _AsciiLinear, _AsciiDepthRef;
            float4 _GrassA, _GrassB; float _GrassH, _GrassWidth;
            float4 _AsciiPush[4];
            float4 _GrassActors[20]; // xyz = ground position, w = contact radius
            float _GrassActorCount, _AsciiGrassThin;
            #include "AsciiWind.hlsl"
            float4 _AsciiSeason;

            #define NEAR_FAR      float2(4.0, 20.0)     // depth colour: where the near colour ends and the far begins
            #define TERRAIN_K     0.3                  // how much of the ground's colour the blade takes
            #define SHADOW_COL    float3(0.42, 0.52, 0.85)
            #define SWAY_K        0.30                  // the sway's bend
            #define WAVE_K        0.88                  // how far a wave bends the blade over
            #define WAVE_LIGHT    float3(0.20, 0.22, 0.12)

            float3 SeasonGreen(float3 g, float s)
            {
                float l = dot(g, float3(0.3, 0.5, 0.2));
                float3 aut = lerp(float3(0.85, 0.40, 0.10), float3(0.80, 0.62, 0.14), frac(s * 5.3)) * (l * 2.0 + 0.08);
                if (frac(s * 2.7) > 0.8) aut = float3(0.62, 0.18, 0.08) * (l * 2.0 + 0.08);
                g = lerp(g, aut, _AsciiSeason.x);
                float3 win = lerp(float3(0.42, 0.40, 0.36) * (l * 1.6 + 0.06), float3(0.86, 0.9, 0.98) * (l * 1.2 + 0.22), _AsciiSeason.w * step(0.45, frac(s * 4.1)));
                g = lerp(g, win, _AsciiSeason.y);
                float3 spr = frac(s * 9.7) > 0.86 ? float3(0.95, 0.62, 0.78) * (l * 2.0 + 0.12) : g * 1.12 + float3(0.02, 0.05, 0.0);
                return lerp(g, spr, _AsciiSeason.z);
            }

            float _PortalDetail;
            struct Attributes { float4 positionOS : POSITION; float2 corner : TEXCOORD0; float2 seed : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float3 col : TEXCOORD1; };

            // Distances are relative to the plant, so a footprint also works on hills.
            // A continuous radial falloff parts the grass and lets it spring back as the foot leaves.
            void Press(float3 root, float h, float4 body, inout float2 lean, inout float push)
            {
                float2 d = root.xz - body.xz;
                float r2 = dot(d, d);
                if (r2 >= body.w * body.w) return;
                float above = body.y - root.y;
                float reach = saturate(1.0 - (above - h) / 0.35) * smoothstep(-0.65, -0.15, above);
                float force = (1.0 - smoothstep(body.w * 0.2, body.w, sqrt(r2))) * reach;
                lean += d * rsqrt(r2 + 0.0081) * (force * 1.2);
                push = max(push, force);
            }

            Varyings vert (Attributes i)
            {
                Varyings o = (Varyings)0;
                o.positionCS = float4(2, 2, 2, 1);
                float s = i.seed.x;
                if (frac(i.seed.y * 7.31) < _AsciiGrassThin || frac(i.seed.y * 5.17) < _AsciiSeason.w * 0.7) return o;

                float3 a = TransformObjectToWorld(i.positionOS.xyz);
                float3 rVS = TransformWorldToView(a);
                float myZ = -rVS.z;
                if (myZ <= 0.0) return o;
                float4 sp = ComputeScreenPos(TransformWViewToHClip(rVS));
                float2 suv = sp.xy / sp.w;
                if (any(suv < 0.0) || any(suv > 1.0)) return o;
                float dz = _AsciiDepthLit > 0.5 ? abs(SAMPLE_TEXTURE2D_LOD(_AsciiLitTex, ascii_point_clamp_sampler, suv, 0).a)
                    : SAMPLE_TEXTURE2D_LOD(_AsciiNDTex, sampler_AsciiNDTex, suv, 0).b;
                if (dz > 1e-4 && myZ > dz * 12.0 + 0.3) return o;

                float h = (0.18 + 0.25 * s) * _GrassH * (_PortalDetail > 1.5 ? 1.25 : 1.0);
                // the air: both noises live in the wind's own frame and run downwind with it
                float2 wd = _AsciiWind.xy, wp = float2(-wd.y, wd.x); float ws = _AsciiWind.z;
                // (in the world's own axes, carried by the air; the old frame turned with the wind about the world's origin
                // 4 km away, so a slow drift of the direction swept the noise over the field at tens of metres a second)
                float2 q = WindCoordinates(a.xz);
                // Broad gusts travel with the canopy. Smaller eddies swing
                // across the wind, visible even when looking straight upwind.
                float strength = saturate(ws);
                float wave = WindGust(a.xz) * strength;
                float2 sw = float2(WindNoise(q * 0.5 + 21.3), WindNoise(q * 0.5 + 7.7)) - 0.5;
                float stiff = 0.75 + 0.5 * frac(s * 7.77);
                float sway = SWAY_K * (0.32 + 0.68 * strength);
                float along = 0.18 * strength + WAVE_K * wave + sw.x * (2.0 * sway);
                float across = sw.y * (3.6 * sway);
                float2 lean = (wd * along + wp * across) / stiff;
                float push = 0.0;
                [unroll] for (int k = 0; k < 4; k++)
                    Press(a, h, _AsciiPush[k], lean, push);
                [loop] for (int j = 0; j < (int)_GrassActorCount; j++)
                    Press(a, h, _GrassActors[j], lean, push);
                lean *= min(1.0, 1.1 * rsqrt(max(dot(lean, lean), 0.0001)));

                // Signed lateral tilt in the current camera frame. Smooth the
                // two intervals independently so the five poses meet continuously.
                float lateral = mul((float3x3)UNITY_MATRIX_V, float3(lean.x, 0, lean.y)).x;
                float bend = abs(lateral);
                float pose = 2.0 + sign(lateral) * (smoothstep(0.035, 0.34, bend)
                                                   + smoothstep(0.39, 0.94, bend));
                // Pivot about the root. A foot directly above the blade can
                // press it down even when there is no lateral force.
                float glyphSize = 0.116 + 0.053 * s;
                float width = _GrassWidth * glyphSize;
                float lengthVS = 0.80 * _GrassH * glyphSize;
                float tilt = 0.76 + 0.12 * push;
                float rise = sqrt(saturate(1.0 - tilt * tilt * dot(lean, lean)));
                float2 tip = lengthVS * float2(lateral * tilt, rise * (1.0 - 0.68 * push));
                float3 pVS = rVS;
                pVS.x += (i.corner.x - 0.5) * width;
                pVS.xy += tip * i.corner.y;
                float curve = clamp(0.38 * tip.x / max(width, 0.0001), -0.58, 0.58);
                o.uv = float4(i.corner, (pose + 0.5) / 5.0, curve);

                // ---- colour ----
                float3 lit = SAMPLE_TEXTURE2D_LOD(_AsciiLitTex, sampler_AsciiLitTex, suv, 0).rgb;     // the ground under the root
                lit = _AsciiLinear > 0.5 ? pow(max(lit, 0.0), 1.0 / 2.2) : max(lit, 0.0);
                float lum = saturate(dot(lit, float3(0.299, 0.587, 0.114)) * 2.6 * _AsciiExposure);
                float3 baseC = SeasonGreen(lerp(_GrassA.rgb, _GrassB.rgb, frac(s * 13.7)), s);
                // depth colour (near / far)
                float nf = smoothstep(NEAR_FAR.x, NEAR_FAR.y, myZ);
                float3 nearC = baseC * float3(1.15, 1.08, 0.75) + float3(0.04, 0.035, 0.0);
                float3 farC = baseC * float3(0.80, 0.93, 1.12);
                float3 topC = lerp(nearC, farC, nf);
                // terrain colour, then the shadow over it
                float3 ground = lit / max(lum, 0.08) * 0.5;            // the ground's hue, without its brightness
                float3 terr = lerp(topC, ground * 0.6 + topC * 0.4, TERRAIN_K);
                float shadowAtt = saturate(lum * 1.8);
                terr = lerp(terr * SHADOW_COL, terr, shadowAtt);
                // One tint per printed character, including the moving wave of light.
                float3 c = terr * (0.54 + 1.13 * lum);
                c += WAVE_LIGHT * wave * (0.35 + lum);
                float depthK = clamp(1.0 - (myZ - _AsciiDepthRef) * 0.09, 0.5, 1.2);
                c *= depthK * (1.0 - 0.3 * push);
                float l0 = dot(c, float3(0.3, 0.5, 0.2)); c = max(0.0, lerp(l0.xxx, c, 1.18));        // a little more colour
                o.col = c;
                o.positionCS = TransformWViewToHClip(pVS);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                // Remove the font's own foot-to-tip slope: the quad already
                // supplies that tilt. Retain the stroke contour and curve the
                // stem progressively, with zero displacement at the ground.
                float t = i.uv.y;
                float4 stroke = SAMPLE_TEXTURE2D_LOD(_GrassStrokes, sampler_GrassStrokes,
                    float2(i.uv.z, (0.5 + 63.0 * t) / 64.0), 0);
                float mid = (stroke.r + stroke.g) * 0.5;
                float centre = mid - lerp(stroke.b, stroke.a, t);
                float rootBlend = smoothstep(0.0, 0.20, t);
                float halfWidth = lerp(1.0 / 12.0, (stroke.g - stroke.r) * 0.5, rootBlend);
                float x = i.uv.x - 0.5 - centre * rootBlend + i.uv.w * t * (1.0 - t);
                float pixel = max(fwidth(x), 0.0001);
                float2 coverage = saturate((x + float2(halfWidth, -halfWidth)) / pixel + 0.5);
                float mk = coverage.x - coverage.y;
                return half4(i.col * mk, 1);
            }
            ENDHLSL
        }
    }
}
