Shader "Hidden/AsciiHero/AshLens"
{
    Properties { _MainTex ("Scene", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _MainTex;
            SamplerState sampler_MainTex;
            float4 _Lens, _LightLeak;
            float _FilmTime;
            half4 frag(v2f_img i):SV_Target
            {
                float2 uv=i.uv,q=uv*2.-1.;
                float edge=dot(q,q);
                float2 spread=q*edge*_Lens.w;
                float3 c=_MainTex.Sample(sampler_MainTex,uv).rgb;
                c.r=lerp(c.r,_MainTex.Sample(sampler_MainTex,uv+spread).r,.42);
                c.b=lerp(c.b,_MainTex.Sample(sampler_MainTex,uv-spread).b,.42);
                float y=dot(c,float3(.2126,.7152,.0722));
                c=lerp(y.xxx,c,1.08);
                float3 grade=lerp(float3(1.09,1.01,.92),float3(.83,1.02,1.15),_Lens.y);
                c=c*grade+float3(.004,.008,.013)*saturate(1.-y*4.);
                c*=1.-.39*smoothstep(.23,1.72,edge);
                float2 d=uv-_LightLeak.xy;
                float halo=exp(-19.*dot(d,d))+exp(-182.*abs(d.y)-3.4*abs(d.x))*.68;
                c+=lerp(float3(1,.44,.126),float3(.2,.72,1),_LightLeak.w)*_LightLeak.z*halo;
                float grain=frac(52.982*frac(dot(floor(i.pos.xy),float2(.06711,.005837))+floor(_FilmTime*24.)*.0109));
                c+=.015*(grain-.5)*sqrt(saturate(y));
                c=lerp(c,float3(.98,.95,.89),_Lens.z);
                return half4(max(c,0)*_Lens.x,1);
            }
            ENDHLSL
        }
    }
}
