// UV2 holds impact position and signed birth time, or signed drop height for runoff.
// A negative sign marks liquid water. Streak quads become spray and a ripple on impact.
// Snow uses the original wrapped box and one glyph per seed.
Shader "AsciiHero/Precip"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Precip"
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_AsciiAtlas); SAMPLER(sampler_AsciiAtlas);
            TEXTURE2D(_AsciiLitTex); TEXTURE2D(_AsciiNDTex); SAMPLER(sampler_AsciiNDTex);
            SAMPLER(ascii_point_clamp_sampler); float _AsciiDepthLit;
            float _AsciiRows, _AsciiTime; float4 _GlyphInk[224];
            float4 _AsciiPrecipW;       // x rain 0..1, y snow 0..1, z daylight 0..1
            float4 _PrecipBox;          // xyz = centre (ground under what the camera looks at), w = width
            float4 _AsciiWind;          // xy = direction (world xz), z = strength

            struct Attributes { float4 positionOS : POSITION; float2 corner : TEXCOORD0; float2 seed : TEXCOORD1; float4 target : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 local : TEXCOORD0; float3 col : TEXCOORD1; float2 glyph : TEXCOORD2; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float t = _AsciiTime, s = i.seed.x, trail = i.seed.y;
                float3 u = i.positionOS.xyz;
                float rainA = _AsciiPrecipW.x, snowA = _AsciiPrecipW.y;
                bool snow = snowA > rainA;
                float amount = max(rainA, snowA);
                float S = _PrecipBox.w, Hh = 11.0;
                float2 wd = _AsciiWind.xy * (0.4 + 1.6 * _AsciiWind.z);
                bool drain = trail >= 3;
                float3 p=0,vel=float3(0,-1,0);
                float row=1,gi=3,ring=0;
                bool streak=false;
                float bright=step(s,amount);
                if(drain || !snow)
                {
                    bool liquid=i.target.w<0;
                    p=i.target.xyz;
                    float age= t-(abs(i.target.w)-4.0)-1.10;
                    float gust=saturate(_AsciiPrecipW.w);
                    float part=trail;
                    if(drain)
                    {
                        // Fifteen segments accelerate from the lip, then three impact glyphs.
                        float height=abs(i.target.w);
                        float flow=saturate(rainA*1.35-s*.66);
                        float clock=t*(1.15+.42*s)+s*53.0;
                        if(snow || height<.05 || flow<.03) bright=0;
                        else bright=flow;
                        part=trail-18;
                        if(part<0)
                        {
                            float u=frac((trail-3+frac(clock*5.0))/15.0);
                            float down=u*(.32+.68*u);
                            p.y+=height*(1.0-down);
                            p.xz+=wd*.026*down+.012*sin(float2(21,27)*u+clock);
                            bright*= (.56+.34*sin(29*u-clock*6.28)) *
                                smoothstep(.0,.13,flow-.50*frac(u-clock*.33));
                            streak=true;
                        }
                        age=frac(clock*1.8)*.46;
                    }
                    else if(age<0)
                    {
                        // Solve back from contact. Wind affects the current flight only.
                        float speed=7.6+2.35*frac(s*17.3);
                        vel=float3(wd.x*(1.25+1.55*gust),-speed,wd.y*(1.25+1.55*gust));
                        p+=vel*(age-trail*.19/speed);
                        bright*=(1-.31*trail)*(.58+.42*frac(s*7.1))*smoothstep(-1.10,-.95,age);
                        streak=true;
                    }
                    if(!streak)
                    {
                        if(liquid && part>1.5)
                        {
                            // A world-horizontal expanding ring, centred on this exact impact.
                            float u=saturate(age/.50);
                            ring=.038+.30*u;
                            p.y+=.038;
                            bright*=.80*(1-u);
                        }
                        else
                        {
                            float life=(liquid?.29:.19)*(.84+.23*frac(s*23+part*.32));
                            float u=saturate(age/life);
                            float a=s*37.7+part*2.35;
                            p.xz+=float2(cos(a),sin(a))*u*(liquid?.19:.115);
                            p.y+=.022+4*u*(1-u)*(liquid?.14:.078);
                            bright*=(1-u*u)*(liquid?1.26:.88);
                            gi=part<1?4:3;
                        }
                    }
                }
                else
                {
                    float sp=.7+.5*frac(s*9.1);
                    float fy=frac(u.y-t*sp/Hh);
                    p=float3(u.x*S,fy*Hh,u.z*S);
                    p.xz-=wd*fy*Hh*.6;
                    p.xz+=float2(sin(t*(.8+frac(s*5.3))+s*40),cos(t*(.7+frac(s*3.7))+s*23))*.25;
                    float2 b0=_PrecipBox.xz-S*.5;
                    p.xz=b0+frac((p.xz-b0)/S)*S;
                    row=frac(s*11.3)>.55?9:1;
                    gi=row>5?2:1;
                    bright*=step(trail,.5)*(.65+.35*frac(s*5.9))*smoothstep(0,.25,p.y);
                }
                // fades out toward the box's sides (no edge where drops pop in)
                float2 e = abs(p.xz - _PrecipBox.xz) / (S * 0.5);
                bright *= saturate((1.0 - max(e.x, e.y)) * 5.0);
                float3 pVS = TransformWorldToView(p);
                if (streak)
                {   // the streak's character by its direction on the screen
                    float2 sd = TransformWorldToViewDir(normalize(vel)).xy; float ang = atan2(sd.y, sd.x);
                    float a8 = frac(ang / 3.14159 + 1.0);
                    row = 12.0; gi = a8 < 0.125 || a8 >= 0.875 ? 1.0 : a8 < 0.375 ? 2.0 : a8 < 0.625 ? 0.0 : 3.0;     // - / | \ (row 12)
                }
                float4 clip = TransformWViewToHClip(pVS);
                float4 spos = ComputeScreenPos(clip); float2 suv = spos.xy / spos.w;
                float dz = _AsciiDepthLit > 0.5 ? abs(SAMPLE_TEXTURE2D_LOD(_AsciiLitTex, ascii_point_clamp_sampler, suv, 0).a) : SAMPLE_TEXTURE2D_LOD(_AsciiNDTex, sampler_AsciiNDTex, suv, 0).b;
                float sceneZ = dz > 1e-4 ? dz * 12.0 : 1e5;
                bool vis = -pVS.z > 0.3 && -pVS.z <= sceneZ + 0.1 && all(suv >= 0.0) && all(suv <= 1.0) && bright > 0.01;
                float3 colr = snow ? float3(0.85, 0.89, 0.98) : float3(0.56, 0.64, 0.8);
                o.col = colr * bright * (0.75 + 0.35 * _AsciiPrecipW.z);
                o.glyph = float2(row, gi);
                if(ring>0)
                {
                    o.local=i.corner*2;
                    o.glyph=float2(-1,0);
                    o.positionCS=vis?TransformWorldToHClip(p+float3(i.corner.x,0,i.corner.y)*ring*2.4):float4(2,2,2,1);
                    return o;
                }
                float4 ink = _GlyphInk[(int)(row * 16.0 + gi + 0.5)];
                float2 lc = lerp(ink.xy, ink.zw, i.corner + 0.5);
                o.local = lc;
                float sz = snow ? .09 : streak ? (drain?.145:.12) : .103;
                pVS.xy += (lc - 0.5) * float2(sz, sz * 1.65);
                o.positionCS = vis ? TransformWViewToHClip(pVS) : float4(2, 2, 2, 1);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                if(i.glyph.x<0)
                {
                    float d=length(i.local);
                    float width=clamp(fwidth(d),.045,.22);
                    float ink=1-smoothstep(.02,width+.03,abs(d-.8));
                    return half4(i.col*ink,1);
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
