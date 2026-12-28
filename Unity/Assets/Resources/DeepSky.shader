Shader "Hidden/AsciiHero/DeepSky" {
 Properties { _MainTex("Scene",2D)="black"{} }
 SubShader { Cull Off ZWrite Off ZTest Always
 Pass {
 CGPROGRAM
 #pragma vertex vert_img
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 sampler2D _MainTex;
 float _T,_Pulse;
 float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
 float4 frag(v2f_img i):SV_Target{
    float2 uv=i.uv;
    float3 rgb=tex2D(_MainTex,uv).rgb;
    float l=max(rgb.r,max(rgb.g,rgb.b));
    float2 q=(uv-float2(.5,.546))*float2(1.77778,1);
    float2 shape=q*float2(1.53+.25*smoothstep(.04,.18,-q.y),1);
    float radius=length(shape);
    float fleck=step(.832,hash(floor(uv*float2(388,133))));
    float3 gold=lerp(float3(1,.29,.008),float3(1,.69,.067),smoothstep(.02,.71,l));
    float3 silver=lerp(float3(.93,.95,1),float3(1,.57,.035),fleck);
    float ink=pow(saturate((l-.007)*2.65),.74);
    float3 c=lerp(gold,silver,smoothstep(.214,.231,radius))*ink*1.34;
    float a=atan2(shape.y,shape.x+.00001);
    float rays=.79+.11*sin(21*a+_T)+.06*sin(47*a-_T*2)+.04*sin(73*a);
    float d=abs(radius-.209);
    float fog=exp(-19*d)*smoothstep(.115,.21,radius)*(.64+.36*rays);
    float3 tint=lerp(float3(1,.012,.003),float3(.012,1,.25),smoothstep(-.075,.075,q.x+.035*sin(2*a+_T)));
    c+=tint*fog*(.18+.032*sin(2.4*_T)+.065*_Pulse)*(1-.9*ink);
    return float4(c,1);
 }
 ENDCG
 }
 }
}
