Shader "Hidden/AsciiHero/MeadowSky" {
Properties { _MainTex("Scene",2D)="black"{} }
SubShader { Cull Off ZWrite Off ZTest Always
Pass {
CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#pragma target 3.0
#include "UnityCG.cginc"
sampler2D _MainTex,_Body,_AsciiAtlas;
float _Hour,_TimeShot,_Zoom;
float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
float n(float2 p){
float2 f=frac(p); f=f*f*(3-2*f);float2 i=floor(p);
return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
float ink(float2 pix,float size,float col){
float2 f=frac(pix/float2(size,size*1.35));
return tex2Dlod(_AsciiAtlas,float4((floor(col)+f.x)/16,(11+f.y)/14,0,0)).r;}
float3 stars(float2 v,float spacing,float size,float density,float seed){
    float2 grid=v*720/spacing+seed;
    float2 id=floor(grid);
    float h=hash(id+seed);
    float2 offset=float2(hash(id+3.1),hash(id-5.8))-.5;
    float2 delta=(frac(grid)-.5-offset*.71)*spacing;
    float diameter=size*(.65+.55*hash(id-9));
    float2 cell=delta/diameter+.5;
    if(any(cell<0)||any(cell>1)||h>density)return 0;
    float star=tex2Dlod(_AsciiAtlas,float4((7+cell.x)/16,(11+cell.y)/14,0,0)).r;
    float3 tint=lerp(float3(.32,.58,1),float3(1,.95,.8),hash(id+59));
    if(hash(id-15)>.86)tint=float3(1,.60,.21);
    return star*tint*(.72+.28*sin(_TimeShot*(.65+hash(id+14)*1.3)+h*358))*(.44+hash(id+3));
}
float4 frag(v2f_img input):SV_Target{
float2 uv=input.uv;
float3 scene=tex2D(_MainTex,uv).rgb;
float4 body=tex2D(_Body,uv);
float2 pix=uv*float2(1280,720);
float day=saturate(1-abs(_Hour-1)),dawn=saturate(1-_Hour),eve=saturate(_Hour-1);

float2 view=(uv-.5)*float2(1.77778,1)/_Zoom;
float h=saturate((view.y+.044)*1.95);
float3 bottom=dawn*float3(1,.96,.85)+day*float3(.64,.83,1)+eve*float3(1,.16,.025);
float3 top=dawn*float3(.78,.89,1)+day*float3(.045,.23,.55)+eve*float3(.21,.006,.04);
float3 sky=lerp(bottom,top,h);
float2 pos=(floor(pix/float2(7,9))+0.5)*float2(7,9);
float2 q=(pos-float2(640,360))/720/_Zoom;
float2 cloudP=q*float2(3.9,14)+float2(8-_TimeShot*.068,4);
float f=.54*n(cloudP)+.26*n(cloudP*2.15)+.14*n(cloudP*4.25)+.06*n(cloudP*9);
float cloud=smoothstep(.55-.09*eve,.72-.08*eve,f)*smoothstep(.0,.08,q.y+.055);
float3 mist=day*float3(1,.97,.85)+dawn*float3(.42,.55,.72)+eve*lerp(float3(.29,.012,.042),float3(1,.48,.075),smoothstep(.58,.68,f));
float dots=ink(pix,7,3+floor(11*hash(floor(pos))));
sky=lerp(sky,mist,cloud*(.18+.82*dots));
sky*=.94+.06*ink(pix,5,4);
if(_Hour<1.5){
float2 sun=float2(.326,-.053+day*.295+dawn*(-.063+.012*_TimeShot)-eve*(.039+.007*_TimeShot));
float2 z=(view-sun)/.108;
float2 tile=float2(5,7);
float2 p=(((floor(pix/tile)+.5)*tile-float2(640,360))/720/_Zoom-sun)/.108;
float r=length(p);
float angle=atan2(p.y,p.x);
float a=angle*5-_TimeShot*.8;
float disk=abs(p.y-.118*p.x-.065*sin(p.x*1.3+_TimeShot)*.6);
float band=exp(-disk*12)*(1-smoothstep(.78,3.35,abs(p.x)));
float ring=exp(-abs(r-1)*8);
float curl=sin(r*55+a*1.8)*.5+.5;
float plasma=ring*(.92+.48*curl)+band*1.45;
float glyph=ink(pix,5,7+floor(hash(floor(pix/tile))*8));
float3 fire=day*float3(1,.54,.035)+dawn*float3(1,.022,.005)+eve*float3(1,.39,.02);
sky=lerp(sky,fire,saturate(exp(-abs(length(z)-1)*2.65)*.78+band*.56));
sky=lerp(sky,float3(.006,.003,.012),1-smoothstep(.84,.925,length(z)));
sky+=fire*glyph*plasma*2.3+float3(1,.88,.42)*glyph*max(0,plasma-.83)*1.1*(1-.82*dawn);
sky=lerp(sky,fire*float3(.5,.31,.16),smoothstep(.88,.96,r)*saturate(plasma)*.24*(1-glyph));
}
if(_Hour>2.5){
    float galaxy=exp(-abs(view.y-.24-.33*view.x)*14);
    float haze=.4*n(view*13)+.6*n(view*4);
    sky=lerp(float3(.014,.028,.084),float3(.0006,.001,.006),sqrt(h));
    sky+=galaxy*haze*float3(.018,.012,.05);
    float3 sparkle=stars(view,24,7,.40,.51)*.65+stars(view,55,13,.4,1.12)+stars(view,101,24,.25,2.1)*1.4;
    sky+=sparkle*(.85+galaxy)*smoothstep(-.032,.105,view.y);
}
float ridge=.46+.01*n(float2(q.x*13,1))+.006*n(float2(q.x*31,2));
sky*=smoothstep(ridge-.029,ridge+.001,uv.y);
float mask=1-smoothstep(.0001,.004,abs(body.a));
float lightness=max(scene.r,max(scene.g,scene.b));
mask*=1-smoothstep(.022,.14,lightness);
if(_Hour>2.5)scene*=float3(.36,.51,.76);
float3 result=scene+sky*mask;
return float4(result,1);
}
ENDCG
}
}
}
