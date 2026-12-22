// Small moving characters that are not surfaces: one camera-facing quad per point.
//  _MoteMode 0 - dust in a beam of light: the points fill the beam (local space: a unit column along +y, radius 1;
//                seed.x = distance from the axis 0..1), drift slowly and glint; they fade towards the beam's edge
//  _MoteMode 1 - fireflies: each wanders around its point and blinks now and then
//  _MoteMode 2 - drops falling from the ceiling: each falls from _MoteParams.y to its point and is gone; one drop per
//                _MoteParams.z seconds per point, the phase from seed.x (the game makes the ring on the water at the
//                same moment)
//  _MoteMode 4 - falling leaves: each drifts down from the top of its column (local y 0..1) swaying side to side,
//                turning (, ` ' ~), and starts again from the top
//  _MoteMode 3 - the shaft of a beam: faint streaks along the beam (/ | \ - by its direction on the screen), brightest
//                on its axis, shimmering slowly as if dust drifted through it
//  _MoteMode 5 - cave dust, inside a tapered shaft with gravity in world space.
Shader "AsciiHero/Motes"
{
    Properties
    {
        _MoteMode ("mode", Float) = 0
        _MoteColor ("colour", Color) = (1, 0.95, 0.8, 1)
        _MoteParams ("glyph size, drop height, drop period, wander", Vector) = (0.05, 2.8, 2.0, 0.6)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Motes"
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _MoteMode; float4 _MoteColor; float4 _MoteParams;
            CBUFFER_END

            // the story's sight: what is behind a wall from the hero is not drawn (Game: StoryVis, a top-down mask)
            TEXTURE2D(_VisTex); SAMPLER(sampler_VisTex); float4 _VisRect; float _VisOn;
            float VisK(float3 p) { if (_VisOn < 0.5) return 1.0; float2 uv = (p.xz - _VisRect.xy) * _VisRect.zw; if (uv.x < 0.0 || uv.y < 0.0 || uv.x > 1.0 || uv.y > 1.0) return _VisOn > 1.5 ? 0.0 : 1.0; return SAMPLE_TEXTURE2D_LOD(_VisTex, sampler_VisTex, uv, 0).r; }
            TEXTURE2D(_AsciiAtlas); SAMPLER(sampler_AsciiAtlas);
            TEXTURE2D(_AsciiLitTex); TEXTURE2D(_AsciiNDTex); SAMPLER(sampler_AsciiNDTex);
            SAMPLER(ascii_point_clamp_sampler); float _AsciiDepthLit;
            float _AsciiRows, _AsciiTime; float4 _GlyphInk[224];

            struct Attributes { float4 positionOS : POSITION; float2 corner : TEXCOORD0; float2 seed : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 local : TEXCOORD0; float3 col : TEXCOORD1; float2 glyph : TEXCOORD2; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float t = _AsciiTime, s = i.seed.y, k = i.seed.x;
                float3 lp = i.positionOS.xyz; float bright = 1.0; float row = 9.0, gi = 1.0;
                bool dust = _MoteMode > 4.5;
                float grain = 0;
                if (dust)
                {
                    // Same taper as the illuminated mesh. Fade out before recycling a grain.
                    grain = frac(s * 37.73 + k * 11.31);
                    float age = frac(s * 17.7 + t * lerp(.055, .105, frac(k * 29.7)));
                    float life = smoothstep(0, .13, age) * (1 - smoothstep(.83, 1, age));
                    float eddy = t * (.37 + .31 * grain) + 4.1 * lp.y + s * 6.28;
                    lp.xz *= lerp(1.08, .50, lp.y) * .94;
                    lp.xz += float2(sin(eddy), cos(.79 * eddy + k * 8)) * .105;
                    // Inverse scale compensates for the long, narrow beam, including horizontal shafts.
                    float fall = (.5 - age) * lerp(.26, .52, grain) + .038 * sin(eddy * 1.3);
                    lp += TransformWorldToObjectDir(float3(0, 1, 0), false) * fall;
                    float radius = lerp(1.08, .50, saturate(lp.y));
                    float radial = length(lp.xz) / radius;
                    float lit = (1 - smoothstep(.50, 1, radial)) * smoothstep(0, .08, lp.y)
                              * (1 - smoothstep(.87, 1, lp.y));
                    float turn = .5 + .5 * sin(eddy * 1.7 + s * 27);
                    bright = life * lit * (.59 + .38 * grain + .45 * turn * turn);
                }
                else if (_MoteMode < 0.5)
                {   // dust in a beam
                    lp.y = frac(lp.y + t * (0.01 + 0.02 * frac(s * 7.3)) * (frac(s * 3.1) > 0.5 ? 1.0 : -1.0));
                    lp.x += sin(t * 0.4 + s * 31.0) * 0.08; lp.z += cos(t * 0.33 + s * 17.0) * 0.08;
                    float glint = 0.55 + 0.45 * sin(t * (1.0 + 2.0 * frac(s * 5.7)) + s * 40.0);
                    bright = (1.0 - k * k) * glint * smoothstep(0.0, 0.12, lp.y) * smoothstep(1.0, 0.85, lp.y);
                    row = 1.0; gi = frac(s * 9.1) > 0.7 ? 3.0 : (frac(s * 9.1) > 0.35 ? 2.0 : 1.0);    // . ` '
                }
                else if (_MoteMode < 1.5)
                {   // fireflies
                    float w = _MoteParams.w;
                    lp += float3(sin(t * 0.37 + s * 11.0) + 0.5 * sin(t * 0.91 + s * 3.0), 0.5 * sin(t * 0.53 + s * 7.0), cos(t * 0.29 + s * 13.0) + 0.5 * cos(t * 0.77 + s * 5.0)) * w;
                    float ph = frac(t / (2.2 + 2.0 * frac(s * 4.3)) + s * 9.7);
                    bright = pow(saturate(sin(ph * 3.14159)), 6.0) * 0.9 + 0.08;
                    row = 9.0; gi = bright > 0.5 ? 2.0 : 1.0;          // * .
                }
                else if (_MoteMode > 3.5)
                {   // a falling leaf
                    float P = 7.0 + 6.0 * frac(s * 3.7), ph = frac(t / P + k);
                    lp.y = 1.0 - ph;
                    float sw = sin(t * (1.1 + frac(s * 5.3)) + s * 17.0);
                    lp.x += sw * 0.35 + ph * 0.6 * (frac(s * 2.9) - 0.5); lp.z += cos(t * 0.9 + s * 9.0) * 0.25;
                    bright = smoothstep(0.0, 0.08, ph) * smoothstep(1.0, 0.92, ph) * (0.6 + 0.4 * frac(s * 7.7));
                    row = 1.0; gi = sw > 0.5 ? 4.0 : sw > -0.2 ? 3.0 : sw > -0.7 ? 2.0 : 6.0;      // , ' ` ~
                }
                else if (_MoteMode > 2.5)
                {   // the shaft of a beam
                    float3 ax = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                    float2 sd = TransformWorldToViewDir(ax).xy; float ang = atan2(sd.y, sd.x);            // the beam on the screen
                    float a8 = frac(ang / 3.14159 + 1.0);                                                  // 0..1 over half a turn
                    gi = a8 < 0.125 || a8 >= 0.875 ? 1.0 : a8 < 0.375 ? 2.0 : a8 < 0.625 ? 0.0 : 3.0;     // - / | \ (row 12)
                    row = 12.0;
                    float shimmer = 0.75 + 0.25 * sin(t * (0.6 + frac(s * 3.3)) + s * 23.0 + lp.y * 9.0);
                    bright = pow(saturate(1.0 - k), 1.6) * shimmer * smoothstep(0.0, 0.18, lp.y) * smoothstep(1.0, 0.7, lp.y) * (0.55 + 0.45 * lp.y);
                }
                else
                {   // a falling drop: one every 2-5 s, in a random order (drop m starts at (m - k) * P + jitter; the same sum
                    // on the CPU puts the ring where and when it lands)
                    float P = max(_MoteParams.z, 0.3), fall = 0.55, top = _MoteParams.y;
                    float m0 = floor(t / P + k), local = -1.0;
                    [unroll] for (int q = -1; q <= 1; q++)
                    {
                        float m = m0 + q, h = frac(m * 0.1031 + k * 0.6180); h *= h + 33.33; h *= h + h; h = frac(h);
                        float st = (m - k) * P + (h - 0.5) * 1.5 * P / 3.5;
                        float lt = t - st; if (lt >= 0.0 && lt < fall) local = lt;
                    }
                    float u = saturate(local / fall);
                    lp.y = lerp(top, 0.0, u * u);
                    bright = local >= 0.0 ? 1.0 : 0.0;
                    row = 1.0; gi = 10.0;                                // |
                }
                float3 p = TransformObjectToWorld(lp);
                float3 pVS = TransformWorldToView(p);
                float4 clip = TransformWViewToHClip(pVS);
                float4 sp = ComputeScreenPos(clip); float2 suv = sp.xy / sp.w;
                float dz = _AsciiDepthLit > 0.5 ? abs(SAMPLE_TEXTURE2D_LOD(_AsciiLitTex, ascii_point_clamp_sampler, suv, 0).a) : SAMPLE_TEXTURE2D_LOD(_AsciiNDTex, sampler_AsciiNDTex, suv, 0).b;
                float sceneZ = dz > 1e-4 ? dz * 12.0 : 1e5;
                bool vis = -pVS.z <= sceneZ + 0.05 && all(suv >= 0.0) && all(suv <= 1.0) && bright > 0.01 && VisK(p) > 0.5;
                o.col = _MoteColor.rgb * bright;
                if (dust)
                {
                    // Pixel limits keep the core legible at running zoom without huge near-camera flakes.
                    float pixel = 2 * abs(clip.w) / max(1, _ScaledScreenParams.y * abs(UNITY_MATRIX_P._m11));
                    float size = clamp(_MoteParams.x * (.65 + grain * grain), 2.8 * pixel, 7 * pixel);
                    o.local = i.corner * 2;
                    o.glyph = float2(-1, grain);
                    o.col *= smoothstep(.32, 1.10, -pVS.z) * smoothstep(0, .13, sceneZ + .015 + pVS.z);
                    pVS.xy += i.corner * size;
                    o.positionCS = vis ? TransformWViewToHClip(pVS) : float4(2, 2, 2, 1);
                    return o;
                }
                o.glyph = float2(row, gi);
                float4 ink = _GlyphInk[(int)(row * 16.0 + gi + 0.5)];
                float2 lc = lerp(ink.xy, ink.zw, i.corner + 0.5);
                o.local = lc;
                float sz = _MoteParams.x;
                pVS.xy += (lc - 0.5) * float2(sz, sz * 1.65);
                o.positionCS = vis ? TransformWViewToHClip(pVS) : float4(2, 2, 2, 1);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                if (i.glyph.x < 0)
                {
                    float d2 = dot(i.local, i.local);
                    float core = 1 - smoothstep(.018, .32 + .15 * i.glyph.y, d2);
                    float halo = .22 * saturate(1 - d2);
                    return half4(i.col * (core + halo), 1);
                }
                float2 l = clamp(i.local, 0.03, 0.97);
                float rows = max(_AsciiRows, 1.0);
                float mk = SAMPLE_TEXTURE2D_BIAS(_AsciiAtlas, sampler_AsciiAtlas, float2((i.glyph.y + l.x) / 16.0, 1.0 - (i.glyph.x + 1.0) / rows + l.y / rows), -0.6).r;
                mk = saturate((mk - 0.22) * 1.9);
                return half4(i.col * mk, 1);
            }
            ENDHLSL
        }
    }
}
