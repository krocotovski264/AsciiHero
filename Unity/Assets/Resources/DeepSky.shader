Shader "Hidden/AsciiHero/DeepSky" {
 Properties { _MainTex("Scene",2D)="black"{} }
 SubShader { Cull Off ZWrite Off ZTest Always
 Pass {
 CGPROGRAM
 #pragma vertex vert_img
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 sampler2D _MainTex,_AsciiAtlas,_Body;
 float _T,_Flash,_Man;
 float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
 float3 stars(float2 uv,float stepSize,float diam,float rate,float layer){
 float2 p=(uv*float2(1920,1080)+float2(1.3,-.47)*_T*layer)/stepSize;
 float2 id=floor(p);
 float h=hash(id+layer*81.3);
 float2 cell=(frac(p)-.5-(float2(hash(id+9),hash(id-52))-.5)*.64)*stepSize/(diam*(.48+.65*hash(id-19)))+.5;
 if(any(cell<0)||any(cell>1)||h>rate)return 0;
 float ink=tex2Dlod(_AsciiAtlas,float4((7+cell.x)/16,(11+cell.y)/14,0,0)).r;
 float3 col=lerp(float3(.29,.64,1),float3(1,.95,.8),smoothstep(.15,.83,hash(id+41)));
 if(hash(id-15)>.86)col=float3(1,.52,.11);
 return col*ink*(.55+.45*sin(_T*(.44+hash(id+14)*1.8)+h*358))*(.4+hash(id+3));
 }
 float4 frag(v2f_img i):SV_Target{
 float2 uv=i.uv;
 float3 rgb=tex2D(_MainTex,uv).rgb;
 float4 b=tex2D(_Body,uv);
 float3 sky=stars(uv,26,6,.45,.51)*.52+stars(uv,51,11,.41,1.12)+stars(uv,97,24,.28,2.1)*1.4;
 float l=max(rgb.r,max(rgb.g,rgb.b));
 float3 gold=lerp(float3(.92,.24,.017),float3(1,.66,.11),smoothstep(.03,.56,l));
 gold=lerp(gold,float3(1,.91,.56),smoothstep(.65,1,l)*.54);
 float3 c=lerp(gold*pow(saturate((l-.007)*2.65),.74)*1.34,rgb*2.35,_Man);
 c+=sky*(1-saturate(dot(abs(b),float4(22,22,22,22))))*(1-saturate(l*8));
 return float4(lerp(c,float3(1,.99,.96),_Flash),1);
 }
 ENDCG
 }
 }
}
