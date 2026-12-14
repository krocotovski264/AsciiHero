Shader "AsciiHero/SpellSurface"
{
    Properties
    {
        _Letters ("Spell letters", 2D) = "black" {}
        _SpellInk ("Spell frames", 2D) = "black" {}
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
            TEXTURE2D(_Letters); SAMPLER(sampler_Letters);
            TEXTURE2D(_SpellInk); SAMPLER(sampler_SpellInk);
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
                // Lock all overlapping layers to a common screen-space grid.
                // Keep sub-cell filaments continuous enough to read their direction.
                float2 pixel=i.pos.xy;
                #if UNITY_UV_STARTS_AT_TOP
                    pixel.y=-pixel.y;
                #endif
                half3 col=i.col.rgb;
                float2 q=i.data.xy;
                float kind=i.data.z;
                float phase=i.data.w;
                float scale=max(1.0,floor(_ScaledScreenParams.y/720.0+.5));
                float2 pitch=float2(7,9)*scale;
                float2 cell=floor(pixel/pitch);
                float2 local=frac(pixel/pitch);
                float2 delta=(.5-local)*pitch;
                #if UNITY_UV_STARTS_AT_TOP
                    delta.y=-delta.y;
                #endif
                float2 snap=ddx(q)*delta.x+ddy(q)*delta.y;
                // Don't snap across the width of a narrow ribbon.
                q+=clamp(snap,-.061,.061)*.82;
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
                        mask=smoothstep(.04,.31,heat)*smoothstep(0,.29,q.y+(n.g-.5)*.24)*(1-smoothstep(.72,1,q.y))*(1-smoothstep(.64,1,abs(d.x)));
                        col=lerp(half3(.57,.033,.005),half3(1.26,.158,.005),smoothstep(.06,.48,heat));
                        col=lerp(col,half3(1.63,.88,.17),smoothstep(.53,1,heat));
                        opacity=.89;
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
                    mask=smoothstep(0,.47,q.y)*(1-smoothstep(.78,1,q.y))*(.44+.56*n.r);
                    half foam=smoothstep(.69,.94,wave+n.g*.18);
                    half spray=exp2(-37*abs(wave+.24*n.g-.59));
                    mask*=.61+.56*n.g;
                    col=lerp(col*half3(.11,.38,.72),half3(.86,1.31,1.48),foam)+spray*.56;
                    opacity=.56;
                }
                else if(kind<5.5) // opaque facets
                {
                    opacity=.96;
                }
                else if(kind<6.5) // leaf silhouette and midrib
                {
                    mask=1-smoothstep(.73,1,abs(d.x)+d.y*d.y);
                    col*=.68+exp2(-abs(d.x)*14);
                    opacity=.8;
                }
                else if(kind<7.5) // curved, scrolling shell with a hot filament and a dark interior
                {
                    float z=sqrt(saturate(1-r2));
                    float2 sphere=d/(1+z);
                    float2 drift=float2(phase+_Time.y*.26,-_Time.y*.18);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,sphere*.73+drift).rg;
                    half m=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,sphere*.54-drift+(n-.5)*.49).g;
                    float arc=abs(m-.51+.32*(n.r-.5));
                    half plasma=exp2(-86*arc)+.38*exp2(-16*arc);
                    half rim=exp2(-29*abs(r2-.86+(n.g-.5)*.14));
                    half spark=exp2(-15*r2);
                    half body=1-smoothstep(.86,1,r2);
                    mask=body;
                    col=col*(.08+plasma*1.07+rim*1.83+spark*.8)+half3(1,.96,.89)*(plasma*plasma*.22+spark*1.38+rim*.24);
                    opacity=.91;
                }
                else if(kind<8.5) // flow along an unwrapped curved strip
                {
                    float2 st=float2(q.x*1.37-_Time.y*1.41+phase,q.y*.36+phase);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st).rg;
                    half k=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st*float2(.54,1.21)+n*.18+_Time.y*.35).g;
                    float offset=d.y+.58*(n.r-.5)+.37*(k-.5);
                    half filament=exp2(-41*abs(offset));
                    half side=exp2(-33*abs(offset-.39+.32*(k-.5)));
                    half veil=exp2(-4*abs(offset))*smoothstep(.56,1.28,n.g+k);
                    mask=(filament+side*.52+veil*1.34)*(1-smoothstep(.61,1,abs(d.y)));
                    col=col*(1.12+filament*1.41)+half3(.85,.89,1)*filament*.85;
                    opacity=.44;
                }
                else if(kind<9.5) // rotating engraved circles on the floor
                {
                    float radius=length(d);
                    float angle=atan2(d.y,d.x+.00001)+phase;
                    float teeth=abs(frac(angle*3.81971863)-.5);
                    float cut=abs(frac(angle*.95492966)-.5);
                    half rim=exp2(-135*abs(radius-.91));
                    half ticks=(1-smoothstep(.016,.043,teeth))*smoothstep(.72,.76,radius)*(1-smoothstep(.82,.85,radius));
                    half mark=exp2(-111*abs(abs(radius-.79)+cut*.72-.091));
                    half band=exp2(-117*abs(radius-.66))*(1-smoothstep(.35,.47,cut));
                    half petals=exp2(-91*abs(radius-.55+.24*abs(sin(angle*3.0))));
                    half halo=exp2(-147*abs(radius-.942));
                    mask=rim+ticks*.79+mark+band+.25*exp2(-8*abs(radius-.79))+petals*.7+halo*.55;
                    mask*=1-smoothstep(.93,.99,radius);
                    col*=1.1+rim*.57;
                }
                else if(kind<10.5) // short diffraction spikes only at peak energy
                {
                    float2 a=abs(d);
                    mask=(exp2(-72*a.y-4*a.x)+exp2(-84*a.x-6*a.y)+.41*exp2(-8*r2))*saturate(1-r2);
                    col=lerp(col,half3(1,1,.95),exp2(-32*r2))*1.93;
                }
                else if(kind<11.5) // turbulent outward front, broken aftershock and fading embers
                {
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,q*1.36+phase).rg;
                    float radial=length(d);
                    float edge=radial-.83+(n.r-.5)*.16+(n.g-.5)*.066;
                    half rim=exp2(-63*abs(edge));
                    half wake=exp2(-8*abs(edge+.096))*smoothstep(.35,.79,n.g);
                    mask=(rim+wake*.86+exp2(-108*abs(edge+.15))*n.r)*(1-smoothstep(.87,1,radial));
                    col=col*1.3+half3(.81,.8,.67)*rim*.74;
                    opacity=.41;
                }
                else if(kind<12.5) // vortex mouth. Swirl the UVs faster near the centre.
                {
                    float radius=length(d);
                    float spin=phase*1.53-5.8*radius;
                    float2 pos=float2(dot(d,float2(cos(spin),sin(spin))),dot(d,float2(-sin(spin),cos(spin))));
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,pos*.62+phase*.16).rg;
                    half band=abs(radius-.79+(n.r-.5)*.24);
                    half fire=exp2(-14*band)*(.49+n.g)+exp2(-65*abs(band-.091))*.64;
                    half edge=exp2(-81*abs(radius-.73));
                    col=col*(.033+n.r*.17+fire*1.72+edge)+half3(1,.69,.97)*edge*.77;
                    mask=1-smoothstep(.82,1,radius);
                    opacity=.99;
                }
                else if(kind>13.5 && kind<14.5) // streamed caustics over a latitude mesh
                {
                    float2 st=float2(q.x*3.0+phase*.18,q.y*.56-phase*.13);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st).rg;
                    half m=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st*.83-n*.24+phase*.07).g;
                    float veinDist=abs(m-.47+.43*(n.r-.5));
                    half lightline=exp2(-62*veinDist)+.37*exp2(-16*veinDist);
                    float wave=q.y-.22-.71*frac(phase*.47)+(n.g-.5)*.12;
                    half band=exp2(-46*abs(wave))*(1-smoothstep(.72,1.0,q.y));
                    half lip=exp2(-57*q.y);
                    mask=(.052+n.r*.11+lightline*.88+band+lip)*(.58+.42*(1-q.y));
                    col=col*(1.02+lightline+.64*band)+half3(.34,.58,.58)*lip;
                    opacity=.34;
                }
                else if(kind>14.5 && kind<15.5) // black pupil and bent light around the horizon
                {
                    float r=length(d);
                    float a=atan2(d.y,d.x+.00001)+r*7.0-phase;
                    float2 st=float2(cos(a),sin(a))*(r*.69);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st+phase*.053).rg;
                    half corona=exp2(-8*abs(r-.52))*(.36+n.g);
                    half rim=exp2(-85*abs(r-.51+.049*(n.r-.5)));
                    half arms=exp2(-9*abs(sin(a*3.0+4.0*n.g)))*smoothstep(.48,.73,r);
                    mask=1-smoothstep(.69,1,r);
                    col=(col*(.97*corona+1.79*rim+arms)+half3(1,.76,.53)*rim)*smoothstep(.45,.515,r);
                    opacity=.87;
                }
                else if(kind>15.5 && kind<16.5) // broken incandescent shell expanding into soot
                {
                    float r=length(d);
                    float2 st=d*(.87-phase*.46)-float2(0,phase*.36);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st).rg;
                    half k=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,st*1.48+n*.36).g;
                    float heat=1.0-r+(n.r-.5)*.93+(k-.5)*.66-phase*.94;
                    mask=smoothstep(-.19,.07,heat)*(1-smoothstep(.71,1,r));
                    col=lerp(half3(.17,.023,.013),col*1.39,smoothstep(-.01,.26,heat));
                    col=lerp(col,half3(1.48,1.06,.36),smoothstep(.29,.64,heat));
                    opacity=.72;
                }
                else if(kind>16.5 && kind<17.5) // branching fissures between the broken plates
                {
                    float r=length(d);
                    half2 n=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,q*1.37+phase).rg;
                    half2 k=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,q*2.7+n*.18).rg;
                    float cut=abs(n.r-.5+.38*(k.g-.5));
                    half vein=exp2(-97*cut)+.27*exp2(-24*cut);
                    half fork=exp2(-119*abs(n.g-.48+.12*k.r))*(1-smoothstep(.02,.14,cut));
                    mask=(vein+fork)*(1-smoothstep(.54,.98,r));
                    col*=1.43;
                    opacity=.39;
                }
                else if(kind>17.5)
                {
                    // R and G each hold 16 strips. Filter within two adjacent
                    // frames at a fixed LOD, never across strips or channels.
                    float row=floor(phase*.0625);
                    float frame=phase-16.0*row;
                    float2 at=(float2(floor(frame),15.0-row)+clamp(q,.009,.991))*.0625;
                    float2 next=at+float2(.0625,0.0);
                    half2 a0=SAMPLE_TEXTURE2D_LOD(_SpellInk,sampler_SpellInk,at,0).rg;
                    half2 a1=SAMPLE_TEXTURE2D_LOD(_SpellInk,sampler_SpellInk,next,0).rg;
                    half2 pair=lerp(a0,a1,frac(frame));
                    half inkPower=kind<18.5 ? pair.r : pair.g;
                    mask=smoothstep(.036,.96,inkPower);
                    // The cropped sheets sometimes touch the frame boundary.
                    float2 border=min(q,1.0-q);
                    mask*=smoothstep(.025,.123,min(border.x,border.y));
                    half hot=smoothstep(.49,.97,inkPower);
                    if(kind<18.5 && row<1.5)
                    {
                        col=lerp(half3(.59,.026,.004),half3(1.38,.22,.008),smoothstep(.21,.6,inkPower));
                        col=lerp(col,half3(1.69,1.08,.32),hot);
                    }
                    else col=col*(.69+inkPower*.94)+half3(.81,.93,1.0)*hot*.49;
                    opacity=.78;
                }
                // Stable hash keeps intersections legible as the energy moves.
                float2 h=frac(cell*float2(.1031,.11369));
                float key=frac((h.x+.27)*(h.y+.74)*73.31);
                key=frac(key+floor(_Time.y*1.6+key*17.0)*.397);
                float family=i.col.r>i.col.b*1.23 ? 1.0 :
                    (i.col.b>i.col.g*1.38 && i.col.r>i.col.g ? 3.0 : (i.col.g>i.col.r ? 2.0 : 0.0));
                float symbol=floor(key*8.0);
                if(kind>17.5)
                {
                    // Lighter punctuation on the fringe, packed strokes inside.
                    symbol=mask<.24 ? 2.0 : (mask>.75 ? (key<.45 ? 1.0 : 6.0) : symbol);
                }
                // Use wider marks for the hottest cells, leaving the fringe sparse.
                if(mask*fade>.63 && key>.48) symbol=family<1.5 ? 1.0 : 6.0;
                if(kind>12.5 && kind<13.5)
                {
                    family=floor(phase*.125);
                    symbol=phase-8.0*family;
                    local=i.data.xy;
                    col*=1.68;
                    opacity=.65;
                }
                float2 glyphUV=(float2(symbol,family)+local)*float2(.125,.25);
                half ink=SAMPLE_TEXTURE2D_LOD(_Letters,sampler_Letters,glyphUV,0).r;
                fade=saturate(fade*mask);
                half light=smoothstep(.03,.94,ink);
                half glow=kind>17.5 ? .103 : kind>12.5 && kind<13.5 ? 0.0 :
                    (kind>2.5 && kind<3.5 ? .28 : (kind>7.5 && kind<12.5 ? .159 : .104));
                // Only the pupil occludes the scene between symbols.
                half cover=kind>14.5 && kind<15.5 ? 1.0-smoothstep(.39,.54,length(d)) : 0.0;
                return half4(col*fade*(glow+light*1.95),fade*max(cover,opacity*(.22+.78*light)));
            }
            ENDHLSL
        }
    }
}
