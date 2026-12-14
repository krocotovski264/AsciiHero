using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        // Keep both sides of the strip continuous even where the tangent turns
        // through the viewing direction. U runs along the entire curved trail.
        struct FlowStrip
        {
            Vector3 p,n;
            Color previous;
            float u,w;
            internal void Add(SpellMesh batch,Vector3 q,float width,Color tint,float t,float seed)
            {
                if(t>0)
                {
                    var normal=Vector3.Cross(batch.view,q-p).normalized;
                    if(Vector3.Dot(n,normal)<0) normal=-normal;
                    if(n.sqrMagnitude==0) n=normal;
                    if(normal.sqrMagnitude==0) normal=n;
                    batch.Quad(p-n*w,q-normal*width,q+normal*width,p+n*w,
                        previous,tint,Brush.Stream,seed,u,t);
                    n=normal;
                }
                u=t;w=width;p=q;previous=tint;
            }
        }

        void EnergyOrb(Vector3 p,float radius,Color c,float phase,float a,bool orbit)
        {
            if(a<=.01f || radius<.005f) return;
            float d=2*radius;
            magicFx.Sprite(p,Opacity(c,.48f*a),d*2.7f,d*2.7f);
            magicFx.Sprite(p,Opacity(c,a),d,d,Brush.Orb,phase*.084f,phase*.69f);
            if(!orbit) return;
            // Tilt two ellipses across one another. Attenuate the far side.
            for(int j=0;j<2;j++)
            {
                var strip=new FlowStrip();
                float rot=phase*.6f+j*1.63f;
                var x=Radial(rot);
                var y=Radial(rot+1.57f)*.51f+Vector3.up*(j==0?.86f:-.86f);
                for(int i=0;i<=16;i++)
                {
                    float t=i/16f,b=phase*2.2f+t*4.85f+j*2.4f;
                    var off=x*Mathf.Cos(b)+y*Mathf.Sin(b);
                    var tip=p+off*(radius*(1.39f+.19f*t));
                    float side=Mathf.Clamp01(.74f-Vector3.Dot(off,magicFx.view)*.65f);
                    strip.Add(magicFx,tip,radius*(.045f+t*.25f),Opacity(c,a*side*t),t,j*.38f);
                    if(i==16) magicFx.Sprite(tip,Opacity(c,a),radius*.86f,radius*.86f);
                }
            }
        }

        // Project a small grid onto the terrain so the ring follows slopes.
        void GroundMark(Vector3 p,float radius,Color c,float strength,float angle,Brush brush)
        {
            if(strength<.012f || radius<.05f) return;
            var shade=Opacity(c,strength);
            int steps=radius>1.3f && setQuality!=0?4:2;
            var row=markRow;
            for(int i=0;i<=steps;i++)
            {
                float v=i/(float)steps;
                Vector3 prev=default,lower=default;
                for(int j=0;j<=steps;j++)
                {
                    float u=j/(float)steps;
                    var q=SpellGround(p+new Vector3(u*2-1,0,v*2-1)*radius);
                    if(i>0 && j>0) magicFx.Tile(lower,row[j],q,prev,shade,brush,angle,u,v,1f/steps);
                    lower=row[j];row[j]=q;prev=q;
                }
            }
        }
        readonly Vector3[] markRow=new Vector3[5];

        void Unleash(SpellCast s,float age,Color color)
        {
            var a=s.area;
            bool self=a.shape==SpellShape.Self, cone=a.shape==SpellShape.Sector;
            var source=s.release??(s.origin+Vector3.up*1.12f);
            float flash=1-Rise(age*3.85f);
            float seed=(int)s.magic*.137f;
            if(flash>.001f)
            {
                float scale=self?2.16f:1.55f;
                magicFx.Sprite(source,Opacity(color,flash),scale*1.74f,scale,Brush.Flare,seed,seed);
                if(!self) EnergyOrb(source,.22f+.16f*(1-flash),color,age*9,flash,false);
            }
            if(self)
            {
                float fade=Envelope(age/1.1f,.08f,.51f);
                GroundMark(s.centre,1.08f*Rise(age*5),color,fade*.86f,seed+age,Brush.Seal);
                if(s.magic==Spell.Prayer || s.magic==Spell.Life || s.magic==Spell.Focus || s.magic==Spell.Fury)
                    EnergyOrb(s.origin+Vector3.up*(.83f+Rise(age*.95f)*1.3f),.21f+.06f*fade,color,age*5,fade,true);
                return;
            }
            if(!cone)
            {
                bool holy=s.magic==Spell.Judgement || s.magic==Spell.Star;
                bool pull=s.magic==Spell.Gravity || s.magic==Spell.Harvest;
                bool mark=holy || pull || s.magic==Spell.Snare || s.magic==Spell.Bone;
                float age01=age/(mark?1.26f:.71f);
                float r=a.radius*(pull?1-.79f*age01:mark?.85f+.15f*Rise(age*6):Rise(age*2.38f));
                GroundMark(s.centre,r*(mark?1.04f:1.12f),color,
                    Envelope(age01,.065f,mark?.54f:.23f)*(mark?.79f:.57f),seed+age*(mark?.72f:.17f),mark?Brush.Seal:Brush.Rupture);
            }
            if(cone && age<.64f) Channel(s,age,color,source);
        }

        // Broad energy paths from the source to the front of a sector. Water
        // curls over itself, flame fans out, wind sweeps laterally.
        void Channel(SpellCast s,float age,Color c,Vector3 source)
        {
            if(s.magic==Spell.Shock || s.magic==Spell.Drain || s.magic==Spell.Wind && s.link==SpellLink.Single) return;
            bool fire=s.magic==Spell.Fire || s.link==SpellLink.Torrent;
            bool water=s.magic==Spell.Water;
            int paths=setQuality==0?3:5;
            if(s.link==SpellLink.Torrent) paths+=2;
            for(int j=0;j<paths;j++)
            {
                float f=(j+.5f)/paths,seed=Hh(j+.35f);
                float t=(age-.067f*seed)/.53f;
                if(t<0 || t>=1) continue;
                float alpha=Envelope(t,.08f,.35f);
                float lead=Rise(t*1.84f);
                float tail=Rise(Mathf.Max(0,t-.32f)*1.47f);
                var dir=Radial(RayAngle(s,f));
                var end=SpellGround(s.centre+dir*(s.area.radius*(.88f+.1f*seed)));
                var side=Vector3.Cross(Vector3.up,dir);
                var strip=new FlowStrip();
                var tip=source;
                for(int i=0;i<=12;i++)
                {
                    float u=i/12f,v=Mathf.Lerp(tail,lead,u);
                    float pulse=Mathf.Sin(v*Mathf.PI);
                    float curl=v*6.4f+seed*Cycle-t*5;
                    float h=water?.73f:fire?.26f:.38f;
                    var p=Vector3.Lerp(source,end,v)+Vector3.up*(v*.41f+h*pulse);
                    p+=(side*Mathf.Cos(curl)+Vector3.up*Mathf.Sin(curl))*(.36f*pulse);
                    float w=(.05f+.34f*Mathf.Sin(u*2.85f))*(fire?1.34f:.89f);
                    var tint=fire?Color.Lerp(new Color(1,.73f,.12f),c,v):c;
                    strip.Add(magicFx,p,w,Opacity(tint,alpha*u*1.22f),u,seed);
                    tip=p;
                }
                if(fire || water)
                {
                    float fade=alpha*(1-Rise(t-.26f));
                    magicFx.Sprite(tip,Opacity(c,fade),.35f+.33f*seed,.48f+.37f*seed,
                        fire?Brush.Flame:Brush.Spark,seed,seed-.5f);
                }
            }
        }

        // A second stage of the tide. Grow faceted ice in staggered groups
        // inside the original hit area, then pull it back under the surface.
        void IceCrest(SpellCast s,float age)
        {
            int groups=setQuality==0?6:9;
            for(int i=0;i<groups;i++)
            {
                float seed=Hh(i+2.17f),t=(age-.32f-seed*.21f)/.98f;
                if(t<=0 || t>=1) continue;
                float a=Envelope(t,.18f,.59f);
                float u=(i+.5f)/groups;
                var dir=Radial(RayAngle(s,u));
                var side=Vector3.Cross(Vector3.up,dir);
                var p=SpellGround(s.centre+dir*(s.area.radius*(.65f+.2f*seed)));
                float height=(.63f+Hh(i+4.18f)*1.26f)*a;
                var cyan=new Color(.084f,.78f,1);
                var white=new Color(.76f,.99f,1);
                for(int j=0;j<(setQuality==0?1:2);j++)
                {
                    var q=p+side*(j*.16f);
                    var lean=dir*(.17f+.29f*seed)+side*(j*.51f-.25f);
                    var point=q+(Vector3.up+lean)*height*(j==0?1:.53f);
                    var cap=Vector3.Lerp(q,point,.72f);
                    float r=(j==0?.225f:.13f)*a;
                    for(int k=0;k<4;k++)
                    {
                        var x=Radial(seed+k*Cycle/4)*r;
                        var y=Radial(seed+(k+1)*Cycle/4)*r;
                        var tint=Opacity(Color.Lerp(new Color(.008f,.075f,.32f),cyan,Hh(k+seed)*.72f),a*.89f);
                        magicFx.Quad(q+x,cap+x*.65f,cap+y*.65f,q+y,tint,Opacity(cyan*(.34f+.16f*k),a*.72f),Brush.Facet);
                        magicFx.Quad(cap+x*.65f,point,point,cap+y*.65f,tint,Opacity(white,a),Brush.Facet);
                        if(k%2==1) magicFx.Thread(q+x,point,Opacity(cyan,0),Opacity(white,a*.86f),.032f,.012f);
                    }
                    magicFx.Sprite(point,Opacity(white,a*.77f),.57f,.57f,Brush.Flare,seed,seed);
                }
                magicFx.Sprite(p+Vector3.up*.21f,Opacity(cyan,.52f*a),.93f,.73f,Brush.Smoke,seed,t);
            }
        }

        void Rift(Vector3 centre,float radius,float phase,Color c,float strength)
        {
            if(strength<.02f) return;
            var x=magicFx.right*radius;
            var y=(magicFx.up+Vector3.up*.22f).normalized*radius;
            magicFx.Quad(centre-x-y,centre+x-y,centre+x+y,centre-x+y,
                Opacity(c,strength),Opacity(c,strength),Brush.Portal,phase);
            for(int i=0;i<19;i++)
            {
                float seed=Hh(i+5.33f);
                float turn=phase*1.7f+seed*Cycle;
                float span=.89f+.42f*Mathf.Repeat(seed+phase*.35f,1);
                var spot=centre+(x*Mathf.Cos(turn)+y*Mathf.Sin(turn))*span;
                var tangent=y*Mathf.Cos(turn)-x*Mathf.Sin(turn);
                magicFx.Thread(spot-tangent*(.09f+seed*.26f),spot,Opacity(c,0),Opacity(c,strength),.007f,.028f);
                magicFx.Sprite(spot,Opacity(c,strength),.114f,.114f);
            }
        }

        // Metallic highlights and sparks climb the wearer through the duration
        // of a buff. Geometry is sampled in world space again every frame.
        void BuffAura(Vector3 p,float time,float remaining,Color c)
        {
            float strength=Mathf.Clamp01(remaining*2);
            for(int j=0;j<14;j++)
            {
                float seed=Hh(j+.37f);
                float u=Mathf.Repeat(time*(.59f+.31f*seed)+seed*4,1);
                var dir=Radial(j*2.39f+.55f*time);
                float a=strength*Mathf.Sin(Mathf.PI*u);
                var top=p+dir*(.41f+seed*.19f)+Vector3.up*(u*(1.44f+seed*.52f));
                magicFx.Thread(top-Vector3.up*(u*.67f),top,Opacity(c,0),Opacity(c,.62f*a),.007f,.024f);
                magicFx.Sprite(top,Opacity(c,.84f*a),.11f,.22f);
            }
            GroundMark(p,.81f,c,.39f*strength,time*.71f,Brush.Seal);
        }

        // Edges and faces share a rotating local frame. The same geometry
        // shrinks into fragments as the ground wave leaves the impact point.
        void SpellCube(Vector3 p,float size,float spin,float tilt,Color c,float strength)
        {
            if(strength<.01f || size<.01f) return;
            var x=Radial(spin)*size;
            var z=Radial(spin+Cycle*.25f)*size;
            var y=Vector3.up*size;
            var vertical=y*Mathf.Cos(tilt)+z*Mathf.Sin(tilt);
            var depth=z*Mathf.Cos(tilt)-y*Mathf.Sin(tilt);
            for(int i=0;i<4;i++)
            {
                var a=i<2?x:-x;
                var b=i==0 || i==3?depth:-depth;
                var corner=p+a+b;
                var next=i%2==0?p+a-b:p-a+b;
                var cap=corner+vertical;
                var foot=corner-vertical;
                float w=size*.047f+.014f;
                var edge=Opacity(Color.Lerp(c,Color.white,.31f),strength);
                var tint=Opacity(c,strength*(i%2==0?.21f:.085f));
                magicFx.Quad(foot,next-vertical,next+vertical,cap,tint,tint,Brush.Facet);
                magicFx.Thread(foot,cap,edge,edge,w,w);
                magicFx.Thread(foot,next-vertical,edge,edge,w,w);
                magicFx.Thread(cap,next+vertical,edge,edge,w,w);
                if(size>.38f)
                {
                    magicFx.Sprite(cap,edge,.19f,.24f,Brush.Glyph,2);
                    magicFx.Sprite(foot,edge,.14f,.18f,Brush.Glyph,4);
                }
            }
        }

        void Collapse(SpellCast s,float age,Color c)
        {
            var blue=new Color(.14f,.73f,1);
            var pink=new Color(1,.17f,.72f);
            var p=s.centre+Vector3.up*1.14f;
            float hit=age-.78f;
            if(age<.32f)
            {
                var from=s.release??(s.origin+Vector3.up*1.12f);
                float travel=Mathf.Clamp01(age/.23f);
                var head=Vector3.Lerp(from,p,travel)+Vector3.up*(.57f*Mathf.Sin(travel*Mathf.PI));
                EnergyOrb(head,.27f,c,travel*5,1-Rise((age-.23f)*10),false);
                for(int j=0;j<2;j++)
                {
                    var path=new FlowStrip();
                    for(int i=0;i<=12;i++)
                    {
                        float u=i/12f,v=Mathf.Clamp01(travel-(1-u)*.74f);
                        var q=Vector3.Lerp(from,p,v)+Vector3.up*(.57f*Mathf.Sin(v*Mathf.PI));
                        q+=Radial(v*13+j*Mathf.PI)*(.27f*Mathf.Sin(v*Mathf.PI));
                        path.Add(magicFx,q,.16f*u,Opacity(j==0?blue:pink,u*(1-Rise((age-.21f)*10))),u,j*.37f);
                    }
                }
            }
            if(age<.19f) return;
            float ramp=Mathf.Clamp01((age-.19f)/.59f);
            float flash=1-Rise((age-.19f)*4);
            magicFx.Sprite(p,Opacity(blue,flash),4.6f,2.4f,Brush.Flare);
            if(hit<0)
            {
                float a=Envelope(ramp,.1f,.77f);
                for(int j=0;j<4;j++)
                {
                    float spin=j*Cycle*.25f+ramp*(2+ramp*2);
                    var q=p+Radial(spin)*(2.06f*(1-ramp*ramp))+Vector3.up*(.44f*Mathf.Sin(j*3.1f+ramp*7));
                    SpellCube(q,.16f+.15f*ramp,spin,.5f,j%2==0?blue:pink,a);
                }
            }
            float main=Envelope((age-.47f)/.75f,.39f,.49f);
            float size=.88f*Rise((age-.47f)*3.25f)+.41f*Rise(hit*4);
            var core=p+Vector3.up*(.52f*Mathf.Sin(ramp*Mathf.PI)-.21f*Rise(hit*4));
            SpellCube(core,size,.46f+hit*.83f,.18f-hit*.75f,c,main);
            if(hit<0) return;
            float t=hit/.8f;
            float wave=Rise(t*1.36f);
            GroundMark(s.centre,s.area.radius*wave,pink,Envelope(t,.04f,.26f),t,Brush.Rupture);
            magicFx.Sprite(core,Opacity(pink,1-Rise(t*2.7f)),6.9f,3.8f,Brush.Flare);
            for(int i=0;i<(setQuality==0?14:32);i++)
            {
                float seed=Hh(i+6.84f);
                var dir=Radial(i*2.4f);
                var q=s.centre+dir*((.44f+.52f*seed)*wave*s.area.radius);
                q+=Vector3.up*Mathf.Max(.08f,.52f+t*(4+seed*3)-t*t*8);
                var tint=i%3==0?blue:pink;
                float a=Envelope(t,.043f,.35f);
                if(i%4==0) SpellCube(q,.064f+.114f*seed,i+t*4,t*6,tint,a);
                else
                {
                    magicFx.Thread(q-dir*.19f-Vector3.up*(.52f*(1-t)),q,Opacity(c,0),Opacity(tint,a),.004f,.042f);
                    magicFx.Sprite(q,Opacity(tint,a),.15f,.19f,Brush.Glyph,24+i%8);
                }
            }
        }

        void Sanctuary(Vector3 p,float age,Color c)
        {
            float t=age/1.26f,a=Envelope(t,.16f,.6f);
            if(a<.01f) return;
            float scale=Rise(t*3);
            // Counter-rotating bands trace a dome. Leave the face open.
            for(int j=0;j<4;j++)
            {
                var strip=new FlowStrip();
                for(int i=0;i<=28;i++)
                {
                    float u=i/28f;
                    float angle=j*1.57f+(t*6+u*5)*(j%2==0?1:-1);
                    float v=u*1.52f;
                    var q=p+(Radial(angle)*(1.09f*Mathf.Cos(v))+Vector3.up*(2.14f*Mathf.Sin(v)+.07f))*scale;
                    var tint=Opacity(c,a*(.44f+.32f*Mathf.Cos(angle)));
                    strip.Add(magicFx,q,.13f,tint,u,j*.25f);
                    if(i%4==1) magicFx.Sprite(q,Opacity(c,a),.14f,.18f,Brush.Glyph,j%2==0?2:7);
                }
            }
            GroundMark(p,1.22f*scale,c,a,-age,Brush.Rupture);
        }

        void Helix(SpellCast s,float age,Color c)
        {
            float t=age/1.38f;
            if(t>.999f) return;
            float lead=Rise(t*1.45f);
            var strip=new FlowStrip();
            for(int i=0;i<=50;i++)
            {
                float u=i/50f,v=u*lead;
                var q=SpellGround(s.centre+Radial(v*10+age)*s.area.radius*v);
                float a=Envelope(t-v*.27f,.16f,.39f)*(1-Rise((t-.8f)*5));
                strip.Add(magicFx,q,.18f,Opacity(c,a),u,.27f);
                if(i%2==0)
                {
                    var top=q+Vector3.up*(a*(.21f+.81f*Hh(i+.35f)));
                    magicFx.Thread(q,top,Opacity(c,a),Opacity(c,0),.059f,.012f);
                    magicFx.Sprite(top,Opacity(c,a),.12f,.16f,Brush.Glyph,2);
                }
            }
        }

        void Maelstrom(SpellCast s,float age,Color c)
        {
            bool pull=s.magic==Spell.Gravity;
            if(pull) Collapse(s,age,c);
            float t=pull?(age-.19f)/.76f:age/1.45f;
            float a=Envelope(t,.13f,.61f);
            if(a<.002f) return;
            var centre=s.centre+Vector3.up*(pull?1.06f:.12f);
            float wide=s.area.radius*a*(pull?1-t*.68f:1);
            if(pull)
            {
                Rift(centre,.81f*a,-t*3.1f,c,a*.68f);
                EnergyOrb(centre,.29f*a,c,-t*7,a,false);
            }
            int n=setQuality==0?3:5;
            for(int j=0;j<n;j++)
            {
                float phase=j*Cycle/n;
                var strip=new FlowStrip();
                for(int i=0;i<=28;i++)
                {
                    float u=i/28f;
                    float rot=phase+(pull?-1:1)*(t*12+u*(pull?4.7f:8.5f));
                    float r=pull?.14f+.86f*(1-u)*(1-u):.11f+.76f*u*u;
                    float h=pull?-.69f+u*.88f+Mathf.Sin(phase+u*5)*.51f:2.86f*u+.28f*Mathf.Sin(phase+u*4);
                    var p=centre+Radial(rot)*wide*r+Vector3.up*(h*a);
                    float bend=Mathf.Sin(Mathf.PI*u);
                    strip.Add(magicFx,p,(.12f+.51f*bend)*a,Opacity(c,a*bend*.86f),u,phase);
                }
            }
            for(int j=0;j<22;j++)
            {
                float u=Mathf.Repeat(j/22f+t*1.6f,1);
                var dir=Radial(2.4f*j+(pull?-1:1)*12*t);
                var p=centre+dir*wide*(pull?1-u:.22f+u*u*.73f)+Vector3.up*(pull?u-.52f:2.5f*u);
                var tint=Opacity(c,Mathf.Sin(Mathf.PI*u)*a);
                magicFx.Sprite(p,tint,.18f,.18f);
                if(j%2==0) magicFx.Sprite(p,Opacity(c,tint.a*.49f),1.16f,.74f,Brush.Smoke,j*.31f,t*5+j);
            }
        }
    }
}
