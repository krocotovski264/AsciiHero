Shader "AsciiHero/SpellSurface"
{
    Properties
    {
        _Flow ("Flow", 2D) = "gray" {}
        [HideInInspector] _StudioPreview ("Preview", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ DIRECT_SCENE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Flow); SAMPLER(sampler_Flow);
            TEXTURE2D(_AsciiLitTex); TEXTURE2D(_AsciiNDTex);
            TEXTURE2D(_VisTex); SAMPLER(sampler_VisTex);
            SAMPLER(ascii_point_clamp_sampler);
            float4 _VisRect;
            float _VisOn, _AsciiDepthLit, _AsciiNDPass, _StudioPreview;
            struct InputFX { float3 pos:POSITION; float4 data:TEXCOORD0; half4 col:COLOR; };
            struct OutputFX {
                float4 pos:SV_POSITION;
                float4 data:TEXCOORD0;
                half4 col:COLOR0;
                float4 screen:TEXCOORD1;
                float2 map:TEXCOORD2;
            };
            OutputFX vert(InputFX i)
            {
                OutputFX o;
                float3 w=TransformObjectToWorld(i.pos);
                o.pos=TransformWorldToHClip(w);
                o.screen=ComputeScreenPos(o.pos);
                o.map=(w.xz-_VisRect.xy)*_VisRect.zw;
                o.data=i.data;
                o.col=i.col;
                return o;
            }
            half4 frag(OutputFX i):SV_Target
            {
                half fade=i.col.a;
                #if !defined(DIRECT_SCENE)
                    float2 uv=i.screen.xy/i.screen.w;
                    float z=_AsciiDepthLit>.5 ? abs(SAMPLE_TEXTURE2D(_AsciiLitTex,ascii_point_clamp_sampler,uv).a)
                        : SAMPLE_TEXTURE2D(_AsciiNDTex,ascii_point_clamp_sampler,uv).b;
                    // Both scene targets store view-space metres divided by twelve.
                    if(z>.0001) fade*=saturate((12*z-i.screen.w+.045)*9);
                #else
                    if(_AsciiNDPass>.5) discard;
                #endif
                if(_VisOn>.5 && _StudioPreview<.5)
                {
                    bool inside=all(i.map>=0) && all(i.map<=1);
                    fade*=inside ? SAMPLE_TEXTURE2D_LOD(_VisTex,sampler_VisTex,i.map,0).r : (_VisOn>1.5 ? 0 : 1);
                }
                half3 col=i.col.rgb;
                float2 q=i.data.xy;
                float kind=i.data.z;
                float phase=i.data.w;
                float2 d=q*2-1;
                half r2=dot(d,d);
                half mask=1,opacity=.17;
                if(kind<.5) // hot core with a broad, faint corona
                {
                    mask=exp2(-6*r2)*.49+exp2(-25*r2);
                    col=lerp(col,half3(1,1,.97),exp2(-31*r2)*.84)*1.6;
                }
                else if(kind<2.5) // animated flame / drifting smoke
                {
                    half3 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,q*float2(.58,.65)+float2(phase,-_Time.y*.59)).rgb;
                    half m=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,q*.83+float2(-phase,-_Time.y*.23)+n.rg*.18).r;
                    if(kind<1.5)
                    {
                        float x=d.x+(n.g-.5)*(.35+q.y*1.35);
                        half heat=saturate(1.02-abs(x)*1.22-q.y*.93+(m-.5)*1.32+(n.r-.5)*.8);
                        mask=smoothstep(.04,.31,heat)*smoothstep(0,.14,q.y)*(1-smoothstep(.72,1,q.y))*(1-smoothstep(.64,1,abs(d.x)));
                        col=lerp(half3(.57,.033,.005),half3(1.65,.32,.017),smoothstep(.06,.48,heat));
                        col=lerp(col,half3(2.4,1.76,.52),smoothstep(.44,.91,heat));
                        opacity=.72;
                    }
                    else
                    {
                        mask=smoothstep(.12,.82,1-r2+(m+n.r-1)*.86)*saturate(1-r2);
                        col*=.36+.84*m;
                        opacity=.85;
                    }
                }
                else if(kind<3.5) // luminous strand, tapered by its geometry
                {
                    mask=exp2(-6*d.y*d.y);
                    col*=.64+1.23*exp2(-49*d.y*d.y);
                }
                else if(kind<4.5) // rolling water, crest and torn foam
                {
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,float2(q.x*3+phase,q.y*.43-_Time.y*.7)).rg;
                    half wave=q.y+(n.r-.5)*.38;
                    mask=smoothstep(0,.31,q.y)*(1-smoothstep(.68,1,q.y));
                    half foam=smoothstep(.57,.78,wave+n.g*.18);
                    col=lerp(col*half3(.18,.48,.78),half3(1.33,1.76,1.89),foam);
                    opacity=.56;
                }
                else if(kind<5.5) // opaque facets
                {
                    opacity=.96;
                }
                else // leaf silhouette and midrib
                {
                    mask=1-smoothstep(.73,1,abs(d.x)+d.y*d.y);
                    col*=.68+exp2(-abs(d.x)*14);
                    opacity=.8;
                }
                fade=saturate(fade*mask);
                return half4(col*fade,opacity*fade);
            }
            ENDHLSL
        }
    }
}
