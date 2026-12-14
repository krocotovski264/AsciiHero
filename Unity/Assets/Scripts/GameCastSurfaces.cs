using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        const float Cycle=2*Mathf.PI;
        const float CastDuration=2.1f;
        static float Rise(float t)=>1-Mathf.Pow(1-Mathf.Clamp01(t),3);
        static float Envelope(float t,float attack=.08f,float release=.5f)
            =>Mathf.SmoothStep(0,1,t/attack)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(release,1,t)));
        static float RayAngle(SpellCast s,float across)
            =>Mathf.Atan2(s.dir.x,s.dir.y)+(across-.5f)*s.area.arc*Mathf.Deg2Rad;
        Vector3 SpellGround(Vector3 p)=>(film==null?Grounded(new Vector2(p.x,p.z)):new Vector3(p.x,0,p.z))+Vector3.up*.067f;
        void CastSurface(SpellCast s,float age)
        {
            var c=CastTint(s);
            if(age<1.6f)
            {
                Unleash(s,age,c);
                MainSurface(s,age,c);
            }
            // The gravity well must occlude the rotating disc behind it.
            bool behind=s.magic==Spell.Gravity && s.link==SpellLink.Single;
            if(behind) SpellInk(s,age,c);
            Resonance(s,age,c);
            if(!behind) SpellInk(s,age,c);
        }

        void MainSurface(SpellCast s,float age,Color c)
        {
            var p=s.centre;
            float radius=s.area.radius;
            if(s.link==SpellLink.Steam) { Vapor(s,age,c);return; }
            if(s.link==SpellLink.Torrent || s.link==SpellLink.Ember) { Blaze(s,age,c);return; }
            if(s.link==SpellLink.Mud) { Fault(s,age,c);return; }
            if(s.link==SpellLink.Wisp) { Surge(s,age,c);return; }
            if(s.magic==Spell.Life || s.magic==Spell.Star) Helix(s,age,c);
            if(s.magic==Spell.Ward) return;
            switch(s.magic)
            {
                case Spell.Fire: Blaze(s,age,c);break;
                case Spell.Water: Surge(s,age,c);IceCrest(s,age);break;
                case Spell.Wind: case Spell.Roar: case Spell.Bash: Gust(s,age,c);break;
                case Spell.Tempest: case Spell.Gravity: Maelstrom(s,age,c);break;
                case Spell.Time: ClockFace(s,age,c);break;
                case Spell.Vines: case Spell.Thorns: case Spell.Snare: Briars(s,age,c);break;
                case Spell.Stone: case Spell.Bone: Fault(s,age,c);break;
                case Spell.Dread: case Spell.Drain: case Spell.Harvest: Spirits(s,age,c);break;
                case Spell.Shock: case Spell.Star: case Spell.Judgement: Strike(s,age,c);break;
                case Spell.Veil: Vapor(s,age,c);break;
                default:
                    float t=age/1.15f;
                    if(t>=1) break;
                    float a=Envelope(t,.1f,.32f);
                    if(s.magic==Spell.Prayer || s.magic==Spell.Life)
                    {
                        Pillars(p,t,c,s.magic==Spell.Life);
                        Spiral(p,radius*.74f,1.76f,age*4,c,a,2);
                    }
                    else if(s.magic==Spell.Iron)
                    {
                        Spiral(p,radius,1.82f,t*5,c,a,4);
                        magicFx.Sprite(p+Vector3.up,Opacity(c,a*.52f),1.35f,1.35f);
                    }
                    else if(s.magic==Spell.Hunt || s.magic==Spell.Haste)
                    {
                        Spiral(p,radius,.52f,t*10,c,a,3);
                        Pillars(p,t,c,s.magic==Spell.Hunt);
                    }
                    else
                    {
                        int n=s.magic==Spell.Focus?2:s.magic==Spell.Ambush?3:5;
                        for(int i=0;i<n;i++)
                        {
                            float u=i/(float)n;
                            var dir=Radial(u*Cycle+age);
                            var q=p+dir*(.36f+Rise(t*2)*.35f);
                            var tip=q+Vector3.up*Rise(t*3)*(1.3f+Hh(i+1)*.84f);
                            magicFx.Thread(q,tip,Opacity(c,a),Opacity(c,0),.12f,.018f);
                            if(s.magic==Spell.Fury) magicFx.Sprite(q+Vector3.up*.66f,Opacity(c,a),.52f,1.65f,Brush.Flame,u);
                        }
                        Spiral(p,.64f,1.27f,-t*8,c,a,2);
                    }
                    break;
            }
        }

        // Two separate fronts: incandescent gas first, then smoke travelling
        // with the wind. The sparks retain momentum as the flame cools.
        void Blaze(SpellCast s,float age,Color color)
        {
            bool ring=s.area.arc==360;
            if(!ring && age<.59f)
            {
                // A bright jet runs through the fanning fire. The two outer
                // ribbons wind in opposite directions, closing at the crest.
                float t=age/.59f, power=Envelope(t,.11f,.41f);
                var dir=Radial(RayAngle(s,.5f));
                var side=Vector3.Cross(Vector3.up,dir);
                var from=s.release??(s.origin+Vector3.up*1.12f);
                var aim=SpellGround(s.centre+dir*(s.area.radius*.88f))+Vector3.up*.68f;
                var end=Vector3.Lerp(from,aim,Rise(t*1.87f));
                var gold=new Color(1,.75f,.28f);
                magicFx.Thread(Vector3.Lerp(from,end,Rise((t-.36f)*1.48f)),end,
                    Opacity(gold,power*.46f),Opacity(gold,power),.091f,.18f);
                for(int j=0;j<2;j++)
                {
                    var path=new FlowStrip();
                    for(int i=0;i<=15;i++)
                    {
                        float u=i/15f, angle=u*8-t*9+j*Mathf.PI;
                        float bend=Mathf.Sin(u*Mathf.PI);
                        var q=Vector3.Lerp(from,end,u)+(Vector3.up*Mathf.Sin(angle)+side*Mathf.Cos(angle))*(.47f*bend);
                        path.Add(magicFx,q,.32f*bend,Opacity(j==0?gold:color,power*bend),u,j*.42f);
                    }
                }
                magicFx.Sprite(end,Opacity(gold,power),2.02f,1.3f,Brush.Flare);
            }
            int n=(setQuality==0?10:17)*(ring?2:1);
            for(int i=0;i<n;i++)
            {
                float f=(i+.5f)/n,seed=Hh(i+15.37f);
                var dir=Radial(RayAngle(s,f));
                float t=(age-.105f*seed)/1.16f;
                if(t<=0 || t>=1) continue;
                float r=s.area.radius*(.68f+.32f*seed)*Rise(t*1.95f);
                var p=SpellGround(s.centre+dir*r);
                float heat=Envelope(t,.12f,.37f);
                float h=(1.17f+seed*1.55f)*heat;
                float w=(ring?1.17f:.69f)*(.64f+.65f*seed);
                var lean=dir*.25f+windV*.19f;
                if(t>.31f)
                {
                    float u=(t-.31f)/.69f;
                    var smoke=p+Vector3.up*(.38f+1.12f*u)+lean*u;
                    magicFx.Sprite(smoke,Opacity(Mats.Hex(0x513237),Envelope(u)*.56f),w*1.7f,w*1.54f,Brush.Smoke,seed,u);
                }
                magicFx.Sprite(p+Vector3.up*(h*.4f)+lean*.28f,Opacity(color,heat),w*1.11f,h,InkChannel(Film.Torch),InkFrame(Film.Torch,Mathf.Repeat(seed+t*1.35f,1)),
                    -.26f*Vector3.Dot(dir,magicFx.right));
                magicFx.Sprite(p+Vector3.up*.17f,Opacity(color,.24f*heat),w*1.66f,w*.65f);
                for(int j=0;j<2;j++)
                {
                    float v=Hh(i*7.7f+j+2.7f);
                    var velocity=dir*(.48f+v)+Vector3.up*(2.5f+v*1.7f);
                    var spark=p+velocity*t-Vector3.up*(2.15f*t*t)+windV*t*t*.43f;
                    Color c=Opacity(Color.Lerp(new Color(1,.87f,.27f),color,t),Envelope(t,.14f,.5f));
                    magicFx.Thread(spark-velocity*.052f,spark,Opacity(c,0),c,.003f,.025f);
                    magicFx.Sprite(spark,c,.095f,.095f);
                }
            }
        }
        void Vapor(SpellCast s,float age,Color c)
        {
            bool veil=s.magic==Spell.Veil;
            for(int i=0;i<17;i++)
            {
                float u=Hh(i+5.23f),t=(age-u*.22f)/1.34f;
                if(t<=0 || t>=1) continue;
                var dir=Radial(RayAngle(s,(i+.5f)/17)+t*(veil?1:.2f));
                var p=s.centre+dir*(s.area.radius*Rise(t*2)*(.48f+u*.52f));
                p+=windV*(t*t*.65f)+Vector3.up*(.19f+t*(1.15f+u));
                float w=(.62f+t)*(veil?.95f:1.55f);
                magicFx.Sprite(p,Opacity(veil?c*.61f:c,Envelope(t)*.67f),w,w*1.33f,Brush.Smoke,u,u+t);
            }
        }
        void Surge(SpellCast s,float age,Color c)
        {
            for(int layer=0;layer<2;layer++)
            {
                float t=(age-layer*.19f)/.85f;
                if(t<0 || t>=1) continue;
                float alpha=Envelope(t,.08f,.52f)*(layer==0?1:.59f);
                float radius=s.area.radius*Rise(t*1.26f)*(1-.18f*layer);
                Vector3 prev=default,lip=default,edge=default;
                int count=s.area.arc==360?48:30;
                for(int j=0;j<=count;j++)
                {
                    float f=j/(float)count;
                    var dir=Radial(RayAngle(s,f));
                    float crest=1.01f+.154f*Mathf.Sin(f*21+t*8)+.11f*Mathf.Sin(f*43-t*7)+.09f*Hh(j+2);
                    float strength=s.area.arc==360?alpha:alpha*Mathf.Min(1,Mathf.Sin(f*Mathf.PI)*4);
                    var p=SpellGround(s.centre+dir*radius);
                    var top=p+(Vector3.up*crest+dir*.32f)*strength;
                    var fold=top+dir*(.23f*strength)-Vector3.up*(strength*(.12f+.21f*t));
                    if(j!=0)
                    {
                        var dye=Opacity(c,alpha);
                        magicFx.Quad(prev,p,top,lip,dye,dye,Brush.Foam,layer*.73f,f-1f/count,f);
                        var foam=Opacity(new Color(.38f,.9f,1),strength*.64f);
                        magicFx.Quad(lip,top,fold,edge,foam,foam,Brush.Stream,layer*.27f,f-1f/count,f);
                        if(Hh(j+2.35f)<.62f) magicFx.Thread(lip,top,foam,foam,.024f,.013f);
                    }
                    float k=Hh(j+7.13f),u=t-k*.53f;
                    if(u>0 && u<.63f)
                    {
                        var drop=fold+dir*((.44f+k*1.55f)*u)+Vector3.up*(u*(1.17f+Hh(j+.52f)*3.35f)-6.25f*u*u)
                            +Vector3.Cross(Vector3.up,dir)*(u*(Hh(j+.34f)-.5f)*1.6f);
                        if(drop.y>p.y)
                        {
                            var pearl=Opacity(new Color(.65f,.96f,1),strength);
                            float size=.031f+.085f*Hh(j+3.3f);
                            magicFx.Sprite(drop,pearl,size,size*1.6f,Brush.Orb,k,t);
                            magicFx.Sprite(drop+dir*.06f-Vector3.up*.15f,pearl,size*.61f,size*.89f);
                            magicFx.Thread(drop,drop-dir*.067f-Vector3.up*(.15f-.48f*u),pearl,Opacity(c,0),.035f,.002f);
                        }
                    }
                    prev=p;lip=top;edge=fold;
                }
            }
        }

        void Spiral(Vector3 p,float radius,float height,float angle,Color color,float alpha,int arms)
        {
            for(int i=0;i<arms;i++)
            {
                var prev=p;float last=0;
                for(int j=0;j<=20;j++)
                {
                    float u=j/20f;
                    var tip=p+Radial(angle+Cycle*i/arms-u*4.85f)*radius*(.75f+u*.25f)+Vector3.up*(u*height);
                    float edge=Mathf.Sin(Mathf.PI*u);
                    if(j>0) magicFx.Thread(prev,tip,Opacity(color,alpha*last),Opacity(color,alpha*edge),
                        radius*.074f*last,radius*.074f*edge);
                    last=edge;prev=tip;
                }
            }
        }
        void Gust(SpellCast s,float age,Color c)
        {
            bool roar=s.magic==Spell.Roar;
            bool gust=s.magic==Spell.Wind;
            if(gust && age<.52f)
            {
                float t=age/.52f;
                var forward=Radial(RayAngle(s,.5f));
                var side=Vector3.Cross(Vector3.up,forward);
                var centre=s.origin+forward*(s.area.radius*Rise(t)*.72f)+Vector3.up*.93f;
                for(int j=0;j<2;j++)
                {
                    var path=new FlowStrip();
                    var tint=j==0?c:new Color(.37f,.61f,1);
                    for(int i=0;i<=22;i++)
                    {
                        float u=i/22f, x=(2*u-1)*Rise(t*2);
                        float ease=Mathf.Sin(Mathf.PI*u);
                        var q=centre+side*(1.58f*x)+Vector3.up*(x*(j==0?.93f:-.93f))+forward*(.75f*ease);
                        path.Add(magicFx,q,.34f*ease,Opacity(tint,Envelope(t,.12f,.37f)*ease),u,j*.41f);
                    }
                }
                magicFx.Sprite(centre+forward*.74f,Opacity(c,Envelope(t,.15f,.23f)),2.9f,2.1f,Brush.Flare);
            }
            for(int i=0;i<(roar?3:gust?4:5);i++)
            {
                float t=(age-i*.061f)/.68f;
                if(t<0 || t>=1) continue;
                float a=Envelope(t,.05f,.38f);
                float r=s.area.radius*Rise(t);
                var strip=new FlowStrip();
                var last=s.centre;
                for(int j=0;j<=32;j++)
                {
                    float f=j/32f;
                    var dir=Radial(RayAngle(s,f));
                    float u=roar?1:Mathf.Sin(f*Mathf.PI);
                    var q=s.centre+dir*(r+Mathf.Sin(f*7+i)*u*.32f)
                        +Vector3.up*(.24f+i*.28f+Mathf.Sin(f*Cycle+t*7+i)*.25f+(gust?(f-.5f)*(i%2==0?1.3f:-1.3f):0));
                    if(gust)
                    {
                        float wind=Mathf.Max(0,u);
                        if(j>0) magicFx.Thread(last,q,Opacity(c,a*wind*.69f),Opacity(c,a*wind*.65f),.088f*wind,.088f*wind);
                        strip.Add(magicFx,q,.56f*wind,Opacity(c,a*wind*.33f),f,i*.36f);
                        last=q;
                    }
                    else strip.Add(magicFx,q,(roar?.29f:.49f)*u,Opacity(c,a*u*.69f),f,i*.36f);
                    if(gust && j%4==2)
                    {
                        float seed=Hh(i*37+j);
                        var leaf=q+Vector3.up*(seed*.81f-.13f)-dir*(seed*.82f);
                        magicFx.Sprite(leaf,Opacity(new Color(.54f,1,.29f),a*u),.14f,.32f,Brush.Leaf,f,t*9+i+j);
                    }
                }
            }
        }
        void ClockFace(SpellCast s,float age,Color c)
        {
            float t=age/1.37f;
            if(t>=1) return;
            float a=Envelope(t,.1f,.56f);
            var p=s.centre+Vector3.up*.13f;
            float r=s.area.radius*1.35f*Rise(t*5);
            for(int j=0;j<12;j++)
            {
                var dir=Radial(Cycle*j/12);
                magicFx.Sprite(p+dir*(r*1.41f),Opacity(c,a),.129f,.16f,Brush.Glyph,j%3==0?2:21);
                magicFx.Thread(p+dir*r,p+dir*r*1.22f,Opacity(c,a),Opacity(c,a),j%3==0?.071f:.023f,.015f);
            }
            for(int j=0;j<2;j++)
            {
                var tip=p+Radial(-Rise(t)*Cycle*(j==0?1:3))*r*(j==0?.64f:.92f);
                magicFx.Thread(p,tip,Opacity(c,a),Opacity(Color.white,a),.055f,.018f);
                magicFx.Sprite(tip,Opacity(c,a),.38f,.38f);
            }
            Spiral(p,r,1.35f,-t*8,c,a*.56f,2);
        }
        void Fault(SpellCast s,float age,Color color)
        {
            bool bone=s.magic==Spell.Bone;
            Color stone=bone?new Color(.83f,.77f,.62f):new Color(.33f,.21f,.14f);
            int n=bone?21:15;
            for(int i=0;i<n;i++)
            {
                float seed=Hh(i+.37f),t=(age-seed*.21f)/1.16f;
                if(t<=0 || t>=1) continue;
                float alpha=Envelope(t,.13f,.64f);
                var dir=Radial(i*Cycle/n);
                var right=Vector3.Cross(Vector3.up,dir);
                var p=SpellGround(s.centre+dir*s.area.radius*(bone?.88f:.19f+seed*.75f));
                float h=(bone?1.26f:.5f+seed*.78f)*alpha;
                float w=(bone?.103f:.17f+.1f*seed)*alpha;
                var tip=p+(Vector3.up+dir*.28f)*h;
                float fly=t*(1.37f+seed);
                var chip=p+dir*(fly*.57f)+right*(.32f*seed)+Vector3.up*fly*(3.25f-2.71f*fly);
                if(chip.y>p.y)
                {
                    float scale=(.078f+seed*.126f)*alpha;
                    var x=Radial(t*7+i)*scale;
                    var y=(Vector3.up+right*Mathf.Sin(7*t+i))*scale;
                    var z=Vector3.Cross(x,y).normalized*scale;
                    var side=Opacity(stone,alpha);
                    magicFx.Quad(chip-x,chip+y,chip+x,chip-y,side,side,Brush.Facet);
                    magicFx.Quad(chip-x,chip+z,chip+x,chip-y,side,Opacity(color,alpha),Brush.Facet);
                    magicFx.Thread(chip-x,chip+y,Opacity(color,alpha),side,.031f,.013f);
                }
                for(int face=0;face<5;face++)
                {
                    var q=p+Radial(face*Cycle/5)*w;
                    var r=p+Radial((face+1)*Cycle/5)*w;
                    var tint=stone*(.54f+Hh(face+i)*.69f);
                    magicFx.Quad(q,r,tip,tip,Opacity(tint,alpha),Opacity(tint,alpha),Brush.Facet);
                }
                var crack=p+right*(.18f+seed*.21f)+dir*.27f;
                var glow=Opacity(color,alpha);
                magicFx.Thread(p,crack,glow,glow,.052f,.028f);
                magicFx.Thread(crack,crack+dir*.58f,glow,Opacity(glow,0),.027f,.001f);
                var dust=p+Vector3.up*(t*.52f)+dir*(t*.57f);
                magicFx.Sprite(dust,Opacity(color,alpha*.67f),1.1f,1.1f,Brush.Smoke,seed,t);
            }
        }
        void Briars(SpellCast s,float age,Color c)
        {
            for(int j=0;j<13;j++)
            {
                float u=Hh(j+.9f),t=(age-.21f*u)/1.33f;
                if(t<=0 || t>=1) continue;
                float a=Envelope(t,.18f,.7f);
                float r=s.area.radius*(.45f+.49f*u);
                var d=Radial(j*Cycle/13);
                var p=SpellGround(s.centre+d*r);
                var prev=p;
                for(int k=1;k<=10;k++)
                {
                    float v=k*.1f;
                    var q=p+Vector3.up*(s.magic==Spell.Thorns?1.06f:1.55f)*v*a
                        +Radial(j+v*5)*(.21f*a)-d*(v*v*.46f*a);
                    float w=(1-v)*.078f;
                    var shade=Opacity(c*(.29f+v*.78f),a);
                    magicFx.Thread(prev,q,shade,shade,w+.009f,w);
                    if(k==4 || k==8) magicFx.Sprite(q,Opacity(c,a),.19f,.32f,Brush.Leaf,u,j+v*3);
                    prev=q;
                }
            }
        }
        void Spirits(SpellCast s,float age,Color c)
        {
            bool dread=s.magic==Spell.Dread;
            for(int i=0;i<11;i++)
            {
                float f=Hh(i+.65f),t=(age-.28f*f)/1.12f;
                if(t<=0 || t>=1) continue;
                float a=Envelope(t,.09f,.74f);
                var strip=new FlowStrip();
                for(int j=0;j<=12;j++)
                {
                    float u=j/12f,v=Mathf.Max(0,t-u*.32f);
                    float r=(dread?Rise(v):1-v*v)*s.area.radius;
                    float angle=RayAngle(s,(i+.5f)/11)+(s.area.arc==360?1.68f:.2f)*v;
                    var p=s.centre+Radial(angle)*r+Vector3.up*(.44f+.83f*v+.28f*Mathf.Sin(9*v+i));
                    var tint=Opacity(c,a*(1-u));
                    if(j==0)
                    {
                        EnergyOrb(p,.137f,c,f+age*3,a,false);
                        magicFx.Sprite(p,Opacity(c,a*.52f),.75f,.91f,Brush.Smoke,f);
                    }
                    strip.Add(magicFx,p,tint.a*.24f,tint,u,f);
                }
            }
        }
        void Strike(SpellCast s,float age,Color c)
        {
            bool shock=s.magic==Spell.Shock;
            float t=age/.79f;
            if(t>=1) return;
            for(int j=0;j<(shock?5:3);j++)
            {
                float u=t-.083f*j;
                if(u<=0 || u>.6f) continue;
                float a=Envelope(u/.6f,.06f,.32f);
                var dest=shock?s.origin+Radial(RayAngle(s,(j+.5f)/5))*s.area.radius*(.69f+.31f*Hh(j+4.32f)):
                    s.centre+Radial(j*2.35f)*j*.44f;
                dest=SpellGround(dest);
                var start=shock?(s.release??(s.origin+Vector3.up*1.19f)):dest+Vector3.up*4.65f;
                if(s.magic==Spell.Star)
                {
                    start+=new Vector3(-2.3f,.6f,.63f);
                    var head=Vector3.Lerp(start,dest,Mathf.Clamp01(u*5.7f));
                    EnergyOrb(head,.34f,c,u*5,a*(1-Rise((u-.16f)*5)),false);
                    magicFx.Thread(Vector3.Lerp(start,head,Rise((u-.14f)*4.6f)),head,Opacity(c,0),Opacity(c,a*.69f),.09f,.27f);
                    if(u<.176f) continue;
                    GroundMark(dest,1.76f*Rise((u-.176f)*3),c,a*.62f,j*.31f,Brush.Rupture);
                    magicFx.Sprite(dest+Vector3.up*.2f,Opacity(c,a*(1-Rise((u-.176f)*5))),3.7f,1.78f,Brush.Flare);
                    continue;
                }
                var prev=start;
                for(int i=1;i<=14;i++)
                {
                    float f=i/14f;
                    float seed=Hh(i+17*j+Mathf.Floor(u*16)*121);
                    var p=Vector3.Lerp(start,dest,f)+Radial(seed*Cycle)*Mathf.Sin(f*Mathf.PI)*
                        (s.magic==Spell.Judgement?.021f:.235f);
                    var tint=Opacity(c,a);
                    magicFx.Thread(prev,p,tint,tint,.075f,.072f);
                    magicFx.Thread(prev,p,Opacity(Color.white,a),Opacity(Color.white,a),.022f,.019f);
                    if(shock && i%4==0)
                    {
                        var fork=p+Radial(seed*Cycle)*.58f;
                        magicFx.Thread(p,fork,tint,Opacity(c,0),.042f,.001f);
                        magicFx.Sprite(p,tint,.136f,.174f,Brush.Glyph,2);
                        magicFx.Thread(fork,fork+Vector3.up*.41f,Opacity(c,a*.61f),Opacity(c,0),.022f,.003f);
                    }
                    prev=p;
                }
                magicFx.Sprite(dest+Vector3.up*.19f,Opacity(c,a*.64f),.63f,.63f);
                magicFx.Sprite(dest+Vector3.up*.19f,Opacity(c,a),1.59f,1.17f,Brush.Flare,0,j*.63f+u*2);
                for(int b=0;b<4;b++)
                {
                    float seed=Hh(j*7+b+.29f);
                    var v=Radial(seed*Cycle)*(.88f+seed)+Vector3.up*(1.6f+seed*2.24f);
                    var q=dest+v*u-Vector3.up*(4.7f*u*u);
                    magicFx.Thread(q-v*.086f,q,Opacity(c,0),Opacity(c,a),.007f,.028f);
                }
            }
            if(!shock) Pillars(s.centre,t,c,false);
        }
        void Pillars(Vector3 p,float t,Color c,bool leaves)
        {
            for(int i=0;i<16;i++)
            {
                float seed=Hh(i+.63f),u=(t-seed*.31f)*1.6f;
                if(u<=0 || u>=1) continue;
                var q=p+Radial(i*2.4f+u*1.52f)*(.38f+seed*.42f)+Vector3.up*(.07f+u*1.87f);
                var tint=Opacity(c,Envelope(u,.14f,.53f));
                magicFx.Sprite(q,tint,leaves?.17f:.19f,leaves?.29f:.56f,leaves?Brush.Leaf:Brush.Spark,seed,leaves?i+u*4:0);
                if(!leaves) magicFx.Thread(q-Vector3.up*u,q,Opacity(c,0),tint,.008f,.031f);
            }
        }
    }
}
