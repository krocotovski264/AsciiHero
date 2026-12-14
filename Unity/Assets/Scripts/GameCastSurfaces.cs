using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        const float Cycle=2*Mathf.PI;
        static float Rise(float t)=>1-Mathf.Pow(1-Mathf.Clamp01(t),3);
        static float Envelope(float t,float attack=.08f,float release=.5f)
            =>Mathf.SmoothStep(0,1,t/attack)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(release,1,t)));
        static float RayAngle(SpellCast s,float across)
            =>Mathf.Atan2(s.dir.x,s.dir.y)+(across-.5f)*s.area.arc*Mathf.Deg2Rad;
        Vector3 SpellGround(Vector3 p)=>Grounded(new Vector2(p.x,p.z))+Vector3.up*.067f;
        void CastSurface(SpellCast s,float age)
        {
            var c=CastTint(s);
            var p=s.centre;
            float radius=s.area.radius;
            if(s.link==SpellLink.Steam) { Vapor(s,age,c);return; }
            if(s.link==SpellLink.Torrent || s.link==SpellLink.Ember) { Blaze(s,age,c);return; }
            if(s.link==SpellLink.Mud) { Fault(s,age,c);return; }
            if(s.link==SpellLink.Wisp) { Surge(s,age,c);return; }
            switch(s.magic)
            {
                case Spell.Fire: Blaze(s,age,c);break;
                case Spell.Water: Surge(s,age,c);break;
                case Spell.Wind: case Spell.Roar: case Spell.Bash: Gust(s,age,c);break;
                case Spell.Tempest: case Spell.Gravity: case Spell.Time:
                    Vortex(s,age,c);break;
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
                    else if(s.magic==Spell.Iron || s.magic==Spell.Ward)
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
            int n=(setQuality==0?10:17)*(ring?2:1);
            for(int i=0;i<n;i++)
            {
                float f=(i+.5f)/n,seed=Hh(i+15.37f);
                var dir=Radial(RayAngle(s,f));
                float t=(age-.105f*seed)/1.16f;
                if(t<=0 || t>=1) continue;
                float r=s.area.radius*(.82f+.18f*seed)*Rise(t*1.95f);
                var p=SpellGround(s.centre+dir*r);
                float heat=Envelope(t,.12f,.37f);
                float h=(.96f+seed*1.27f)*heat;
                float w=(ring?1.32f:.76f)*(.64f+.65f*seed);
                var lean=dir*.25f+windV*.19f;
                if(t>.31f)
                {
                    float u=(t-.31f)/.69f;
                    var smoke=p+Vector3.up*(.38f+1.12f*u)+lean*u;
                    magicFx.Sprite(smoke,Opacity(Mats.Hex(0x513237),Envelope(u)*.56f),w*1.7f,w*1.54f,Brush.Smoke,seed,u);
                }
                magicFx.Sprite(p+Vector3.up*(h*.4f)+lean*.28f,Opacity(color,heat),w,h,Brush.Flame,seed,
                    -.26f*Vector3.Dot(dir,magicFx.right));
                magicFx.Sprite(p+Vector3.up*.17f,Opacity(color,.64f*heat),w*1.9f,w*.91f);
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
                Vector3 prev=default,lip=default;
                int count=s.area.arc==360?48:30;
                for(int j=0;j<=count;j++)
                {
                    float f=j/(float)count;
                    var dir=Radial(RayAngle(s,f));
                    float crest=.63f+.14f*Mathf.Sin(f*31+t*8)+.22f*Hh(j+2);
                    float strength=s.area.arc==360?alpha:alpha*Mathf.Min(1,Mathf.Sin(f*Mathf.PI)*4);
                    var p=SpellGround(s.centre+dir*radius);
                    var top=p+(Vector3.up*crest+dir*.32f)*strength;
                    if(j!=0)
                    {
                        var dye=Opacity(c,alpha);
                        magicFx.Quad(prev,p,top,lip,dye,dye,Brush.Foam,layer*.73f,f-1f/count,f);
                        magicFx.Thread(lip,top,Opacity(c,.72f*strength),Opacity(c,.8f*strength),.045f,.058f);
                    }
                    float k=Hh(j+7.13f),u=t-k*.33f;
                    if(u>0 && u<.63f)
                    {
                        var drop=top+dir*(.66f*u)+Vector3.up*(u*(2.2f+k)-5.25f*u*u);
                        if(drop.y>p.y) magicFx.Sprite(drop,Opacity(new Color(.65f,.96f,1),strength),.11f,.2f);
                    }
                    prev=p;lip=top;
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
            for(int i=0;i<(roar?3:5);i++)
            {
                float t=(age-i*.061f)/.68f;
                if(t<0 || t>=1) continue;
                float a=Envelope(t,.05f,.38f);
                float r=s.area.radius*Rise(t);
                Vector3 prev=default;
                for(int j=0;j<=32;j++)
                {
                    float f=j/32f;
                    var dir=Radial(RayAngle(s,f));
                    float u=roar?1:Mathf.Sin(f*Mathf.PI);
                    var q=s.centre+dir*(r+Mathf.Sin(f*12+i)*u*.10f)
                        +Vector3.up*(.24f+i*.21f+Mathf.Sin(f*Cycle+t*7+i)*.16f);
                    if(j>0) magicFx.Thread(prev,q,Opacity(c,a*u),Opacity(c,a*u),.075f*u,.085f*u);
                    prev=q;
                }
            }
        }
        void Vortex(SpellCast s,float age,Color c)
        {
            float t=age/1.37f;
            if(t>=1) return;
            bool pull=s.magic==Spell.Gravity;
            float r=s.area.radius*(pull?1-Rise(t*.85f):Rise(t*2.7f));
            float a=Envelope(t,.1f,.56f);
            var p=s.centre+Vector3.up*.13f;
            Spiral(p,r,s.magic==Spell.Tempest?1.86f:.65f,t*(pull?-12:14),c,a,3);
            if(s.magic==Spell.Time)
            {
                for(int j=0;j<12;j++)
                {
                    var dir=Radial(Cycle*j/12-t*3);
                    magicFx.Thread(p+dir*r,p+dir*r*1.22f,Opacity(c,a),Opacity(c,a),.023f,.015f);
                }
            }
            else for(int j=0;j<21;j++)
            {
                float u=Mathf.Repeat(j/21f+t,1);
                var q=p+Radial(j*2.4f+t*(pull?-7:8))*r*(.58f+u*.4f)+Vector3.up*u;
                magicFx.Sprite(q,Opacity(c,a*(1-u)*.55f),.49f,.65f,Brush.Smoke,j*.316f,t*4);
            }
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
                var prev=s.centre;
                for(int j=0;j<=12;j++)
                {
                    float u=j/12f,v=Mathf.Max(0,t-u*.32f);
                    float r=(dread?Rise(v):1-v*v)*s.area.radius;
                    float angle=RayAngle(s,(i+.5f)/11)+(s.area.arc==360?1.68f:.2f)*v;
                    var p=s.centre+Radial(angle)*r+Vector3.up*(.44f+.83f*v+.28f*Mathf.Sin(9*v+i));
                    var tint=Opacity(c,a*(1-u));
                    if(j==0)
                    {
                        magicFx.Sprite(p,tint,.31f,.42f);
                        magicFx.Sprite(p,Opacity(c,a*.52f),.75f,.91f,Brush.Smoke,f);
                    }
                    else magicFx.Thread(prev,p,tint,tint,.085f*(1-u),.075f*(1-u));
                    prev=p;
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
                var dest=shock?s.origin+Radial(RayAngle(s,(j+.5f)/5))*s.area.radius:
                    s.centre+Radial(j*2.35f)*j*.44f;
                dest=SpellGround(dest);
                var start=(shock?s.origin:dest)+Vector3.up*(shock?1.19f:4.65f);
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
                    if(shock && i%4==0) magicFx.Thread(p,p+Radial(seed*Cycle)*.58f,tint,Opacity(c,0),.042f,.001f);
                    prev=p;
                }
                magicFx.Sprite(dest+Vector3.up*.29f,Opacity(c,a),1.54f,1.54f);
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
