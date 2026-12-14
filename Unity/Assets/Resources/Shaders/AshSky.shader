Shader "Hidden/AsciiHero/AshSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_AsciiLitTex); TEXTURE2D(_AsciiNDTex); TEXTURE2D(_AsciiAtlas);
            SAMPLER(ascii_point_clamp_sampler); SAMPLER(ascii_linear_clamp_sampler);
            float _AsciiDepthLit, _FilmTime, _Storm;
            struct V { float4 pos:SV_POSITION; float4 screen:TEXCOORD0; float3 ray:TEXCOORD1; };
            V vert(float3 p:POSITION)
            {
                V o;
                o.ray=TransformObjectToWorld(p)-_WorldSpaceCameraPos;
                o.pos=TransformObjectToHClip(p);
                o.screen=ComputeScreenPos(o.pos);
                return o;
            }
            float hash21(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.103,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise2(float2 p)
            {
                float2 i=floor(p),u=frac(p);
                u=u*u*(3-2*u);
                return lerp(lerp(hash21(i),hash21(i+float2(1,0)),u.x),
                            lerp(hash21(i+float2(0,1)),hash21(i+1),u.x),u.y);
            }
            half4 frag(V i):SV_Target
            {
                float2 uv=i.screen.xy/i.screen.w;
                float z=_AsciiDepthLit>.5?abs(SAMPLE_TEXTURE2D(_AsciiLitTex,ascii_point_clamp_sampler,uv).a)
                                         :SAMPLE_TEXTURE2D(_AsciiNDTex,ascii_point_clamp_sampler,uv).b;
                float2 cell=float2(6,10)*max(1.,_ScaledScreenParams.y/900.);
                float2 xy=i.pos.xy/cell;
                float2 ink=frac(xy);
                float2 shift=(.5-ink)*cell;
                float3 d=normalize(i.ray+ddx(i.ray)*shift.x+ddy(i.ray)*shift.y);
                if(z>.0001) discard;
                float elevation=saturate(d.y*1.35);
                float2 p=d.xz*float2(2.4,4.1)/max(.11,d.y+.13)+float2(.055*_FilmTime,0);
                float cloud=noise2(p)*.54+noise2(p*2.15)*.27+noise2(p*4.8)*.13+noise2(p*11)*.06;
                float band=smoothstep(.43-.095*_Storm,.63,cloud);
                float3 sun=normalize(float3(-.26,.19,lerp(-1.,1.,_Storm)));
                float k=saturate(dot(d,sun));
                float glow=pow(k,22.)*.69+pow(k,320.)*.77+smoothstep(.9982,.9988,k)*2.1;
                float3 top=lerp(float3(.046,.2,.39),float3(.017,.018,.063),_Storm);
                float3 low=lerp(float3(.98,.56,.27),float3(.89,.16,.049),_Storm);
                float3 c=lerp(low,top,sqrt(elevation));
                c+=float3(1,.63,.24)*glow;
                c=lerp(c,top*.62+low*.21+low*1.4*saturate(1.-abs(cloud-.485)*15.),band*.88);
                float horizon=d.y+.021;
                float ridge=noise2(d.xz*11.)*.104+noise2(d.zx*26.)*.058;
                c=lerp(c,lerp(top*.36,low*.27,smoothstep(.0,.125,horizon)),1-smoothstep(ridge-.006,ridge,horizon));
                float glyph=floor(clamp(3.+cloud*9.+glow*4.,1.,15.));
                #if UNITY_UV_STARTS_AT_TOP
                ink.y=1.-ink.y;
                #endif
                float mask=SAMPLE_TEXTURE2D_LOD(_AsciiAtlas,ascii_linear_clamp_sampler,(float2(glyph,11)+ink)/float2(16,14),0).r;
                return half4(c*(.14+.93*mask),1);
            }
            ENDHLSL
        }
    }
}
