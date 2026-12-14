using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        // Cosmetic phases are evaluated from the original release time. Nothing
        // here advances simulation, queues hits or starts a second LAN pulse.
        void GatherSpell(Vector3 p,Spell spell,Color c,float time,float power)
        {
            bool dark=spell==Spell.Harvest || spell==Spell.Dread || spell==Spell.Gravity || spell==Spell.Drain;
            bool fire=spell==Spell.Fire || spell==Spell.Fury || spell==Spell.Frenzy;
            float radius=.066f+.18f*power;
            EnergyOrb(p,radius,c,time*3,1,true);
            if(dark) magicFx.Sprite(p,Opacity(c,power),radius*3,radius*3,Brush.Horizon,-time*3);
            int n=setQuality==0?7:13;
            for(int j=0;j<n;j++)
            {
                float v=Hh(j+.94f);
                float t=Mathf.Repeat(time*(1.17f+v*.63f)+v*3,1);
                float angle=j*2.4f+t*(dark?-3:2);
                var dir=Radial(angle)+Vector3.up*(fire?-1f:Mathf.Sin(j*7.31f));
                var q=p+dir*(.8f-.72f*t);
                float a=Mathf.Sin(Mathf.PI*t)*power;
                var tint=Opacity(c,a);
                magicFx.Thread(q+dir*.17f,q,Opacity(c,0),tint,.003f,.023f);
                magicFx.Sprite(q,tint,.082f,.11f,Brush.Glyph,fire?8:dark?24+j%8:16+j%8,angle);
            }
        }

        void Resonance(SpellCast s,float age,Color c)
        {
            switch(s.link)
            {
                case SpellLink.Torrent: case SpellLink.Ember: Firefront(s,age,c);return;
                case SpellLink.Steam: VapourJets(s,age,c);return;
                case SpellLink.Mud: Fracture(s,age,c);return;
                case SpellLink.Wisp: TidalOrbit(s,age,c);return;
            }
            switch(s.magic)
            {
                case Spell.Gravity: Eclipse(s,age,c);break;
                case Spell.Fire: Firefront(s,age,c);break;
                case Spell.Water: BreakIce(s,age,c);break;
                case Spell.Ward: TideShell(s.centre,age,c);break;
                case Spell.Wind: case Spell.Roar: case Spell.Bash: AirCuts(s,age,c);break;
                case Spell.Tempest: Thunderhead(s,age,c);break;
                case Spell.Shock: case Spell.Star: case Spell.Judgement: Skyfall(s,age,c);break;
                case Spell.Bone: case Spell.Stone: Fracture(s,age,c);break;
                case Spell.Thorns: case Spell.Snare: case Spell.Vines: Canopy(s,age,c);break;
                case Spell.Harvest: case Spell.Dread: case Spell.Drain: Requiem(s,age,c);break;
                default: Insignia(s,age,c);break;
            }
        }

        // Orbiting script. Brightness travels around the ring in three lobes.
        void Inscription(Vector3 p,float r,float turn,Color c,float fade,int family)
        {
            if(fade<.01f || r<.18f) return;
            int n=r>2?48:24;
            if(setQuality==0) n/=2;
            float size=Mathf.Min(.29f,r*.143f);
            for(int i=0;i<n;i++)
            {
                float a=turn+Cycle*i/n;
                var d=Radial(a);
                float lit=.77f+.23f*Mathf.Sin(3*a+turn*4);
                var q=p+d*r;
                magicFx.Sprite(q,Opacity(c,fade*lit),size,size*1.29f,Brush.Glyph,family*8+(i*5+i/3)%8,-a);
            }
        }

        void Eclipse(SpellCast s,float age,Color c)
        {
            var p=s.centre+Vector3.up*1.1f;
            float t=(age-.16f)/.62f;
            if(t<0) return;
            if(t<1)
            {
                float open=Envelope(t,.29f,.77f);
                float r=2.62f*open;
                magicFx.Sprite(p,Opacity(c,open),r,r,Brush.Horizon,t*7);
                for(int j=0;j<3;j++)
                {
                    var path=new FlowStrip();
                    var tint=j==0?new Color(1,.38f,.17f):j==1?new Color(.44f,.14f,1):c;
                    for(int i=0;i<=24;i++)
                    {
                        float u=i/24f,angle=j*Cycle/3+u*5-t*t*9;
                        var q=p+(magicFx.right*Mathf.Cos(angle)+magicFx.up*Mathf.Sin(angle)*.59f)*
                            (open*(.41f+1.92f*(1-u)*(1-u)));
                        q+=Vector3.up*(.39f*Mathf.Sin(angle+u*3));
                        path.Add(magicFx,q,.21f*u,Opacity(tint,u*open),u,j*.13f);
                    }
                }
                return;
            }
            float hit=age-.78f;
            var magenta=new Color(1,.17f,.59f);
            float a=Envelope(hit/1.26f,.021f,.37f);
            if(a<=.001f) return;
            float spread=Rise(hit*2.48f);
            magicFx.Sprite(p,Opacity(magenta,1-Rise(hit*3)),7.2f,1.34f,Brush.Flare);
            GroundMark(s.centre,3.05f*spread,c,a*.98f,.54f,Brush.Fissure);
            for(int j=0;j<2;j++)
            {
                var prev=p;
                for(int i=0;i<=36;i++)
                {
                    float v=i*Cycle/36;
                    var q=p+(Radial(v)*.94f+Vector3.up*Mathf.Sin(v+j*3.14f)*.49f)*(3.07f*spread);
                    if(i>0) magicFx.Thread(prev,q,Opacity(j==0?c:magenta,a),Opacity(c,a),.032f,.037f);
                    prev=q;
                }
            }
            Inscription(s.centre+Vector3.up*.23f,2.38f*spread,-hit*.68f,c,a,3);
        }

        void Firefront(SpellCast s,float age,Color c)
        {
            bool pulse=s.link==SpellLink.Ember,torrent=s.link==SpellLink.Torrent;
            var gold=new Color(1,.42f,.042f);
            int n=pulse?10:torrent?7:5;
            for(int i=0;i<n;i++)
            {
                float f=(i+.5f)/n,seed=Hh(i+5.73f);
                var dir=Radial(RayAngle(s,f));
                float delay=pulse?.16f:torrent?.18f+.53f*f:.29f+Mathf.Abs(f-.5f)*.19f;
                float t=(age-delay)/(pulse?1.14f:1.28f);
                if(t<0 || t>=1) continue;
                float r=s.area.radius*(.56f+.21f*seed+.13f*Rise(t*3));
                var p=SpellGround(s.centre+dir*r);
                float a=Envelope(t,.047f,.23f);
                float d=(1.61f+.64f*seed)*Rise(t*6);
                var head=p+Vector3.up*(.39f+t*1.34f)+windV*t*.39f;
                magicFx.Sprite(head,Opacity(c,a),d,d,Brush.Combustion,t,seed*6);
                magicFx.Sprite(head,Opacity(gold,1-Rise(t*3)),d*1.64f,d*.68f,Brush.Flare);
                magicFx.Sprite(p+Vector3.up*.09f,Opacity(gold,a*.61f),d*1.38f,.38f);
                if(torrent || i%2==0)
                {
                    var strip=new FlowStrip();
                    for(int k=0;k<=18;k++)
                    {
                        float u=k/18f;
                        float ang=u*7.9f-t*7+seed*3;
                        var q=p+Radial(ang)*(.68f*(1-u*.63f))+Vector3.up*(u*Rise(t*4)*(torrent?2.45f:1.66f));
                        q+=dir*(.44f*u*u);
                        strip.Add(magicFx,q,.22f*(1-u*.68f),Opacity(gold,a*(1-u*u)),u,seed);
                    }
                }
            }
            int count=setQuality==0?23:61;
            for(int j=0;j<count;j++)
            {
                float seed=Hh(j+.17f),u=(age-.24f-.47f*seed)/1.34f;
                if(u<=0 || u>=1) continue;
                var dir=Radial(RayAngle(s,(j+.5f)/count));
                var q=s.centre+dir*(s.area.radius*(.44f+.52f*Hh(j+7.82f)))+windV*(u*u*.73f);
                q+=Vector3.up*(.43f+u*(1.8f+1.27f*seed)-u*u*1.3f)+Radial(j+7*u)*.21f;
                var tint=Opacity(Color.Lerp(gold,c,u),Envelope(u,.04f,.42f));
                magicFx.Sprite(q,tint,.105f,.145f,Brush.Glyph,8+j%8,u*5);
            }
        }

        void BreakIce(SpellCast s,float age,Color c)
        {
            var white=new Color(.69f,1,1);
            if(age<.17f || age>2.08f) return;
            int groups=setQuality==0?6:9;
            for(int i=0;i<groups;i++)
            {
                float seed=Hh(i+2.17f);
                var dir=Radial(RayAngle(s,(i+.5f)/groups));
                var side=Vector3.Cross(Vector3.up,dir);
                var p=SpellGround(s.centre+dir*(s.area.radius*(.65f+.2f*seed)));
                float t=age-.958f-.11f*seed;
                if(t<0)
                {
                    float a=Envelope((age-.17f)/.84f,.22f,.64f);
                    if(a<=.01f) continue;
                    var strip=new FlowStrip();
                    for(int k=0;k<=12;k++)
                    {
                        float u=k/12f,v=Cycle*u-age*8;
                        var q=p+Radial(v)*(.34f+.34f*u)+Vector3.up*(.26f+u*1.43f)*a;
                        strip.Add(magicFx,q,.131f,Opacity(white,a*u),u,seed);
                    }
                    continue;
                }
                float h=.92f+Hh(i+4.18f)*1.54f;
                var cap=p+(Vector3.up+dir*(.17f+.29f*seed)-side*.25f)*h*.73f;
                magicFx.Sprite(cap,Opacity(white,1-Rise(t*3)),2.11f,1.41f,Brush.Flare);
                for(int j=0;j<(setQuality==0?4:9);j++)
                {
                    float k=Hh(i*11+j+3.1f);
                    var v=side*(k-.5f)*3.29f+dir*(1.27f-2.46f*seed)+Vector3.up*(.36f+2.97f*Hh(i*13+j+.28f));
                    var q=cap+v*t-Vector3.up*(6.8f*t*t);
                    float a=1-Rise((t-.58f)*2.4f);
                    float y=q.y-p.y;
                    if(y<0)
                    {
                        if(y>-.77f) magicFx.Sprite(q-Vector3.up*y,Opacity(c,a*(1+y/.77f)),.53f,.21f);
                        continue;
                    }
                    var x=Radial(j+t*8)*(.045f+.064f*k);
                    var tip=(Vector3.up*Mathf.Cos(j+t*8)+dir*Mathf.Sin(j+t*8))*(.11f+.181f*k);
                    magicFx.Quad(q-x,q+tip,q+x,q-tip,Opacity(c,a),Opacity(white,a),Brush.Facet);
                    magicFx.Thread(q-x,q+tip,Opacity(c,a),Opacity(white,a),.021f,.008f);
                    magicFx.Sprite(q,Opacity(white,a),.113f,.157f,Brush.Glyph,j%2==0?20:22);
                }
            }
        }

        void TideShell(Vector3 p,float age,Color c)
        {
            float a=Envelope(age/1.94f,.16f,.74f);
            if(a<.01f) return;
            float radius=1.36f*Rise(age*4)*(1+.056f*Mathf.Sin(age*9));
            float climb=Rise((age-.092f)*2.32f);
            float height=2.32f*climb*(1-.82f*Rise((age-1.42f)*2.04f));
            var crest=new Color(.46f,1,.97f);
            int n=setQuality==0?16:28,m=setQuality==0?5:9;
            // Each quad uses continuous longitude and latitude, including the seam.
            for(int j=0;j<=m;j++)
            {
                float v=j/(float)m,theta=v*1.57f;
                float r=radius*Mathf.Cos(theta);
                Vector3 prev=default,lower=default;
                for(int i=0;i<=n;i++)
                {
                    float u=i/(float)n;
                    var d=Radial(u*Cycle);
                    var q=p+d*r+Vector3.up*(.081f+height*Mathf.Sin(theta));
                    if(j>0 && i>0)
                        magicFx.Panel(lower,shellRow[i],q,prev,Opacity(c,a),age,u,v,1f/n,1f/m);
                    lower=shellRow[i];shellRow[i]=q;prev=q;
                }
            }
            for(int j=0;j<3;j++)
            {
                var strip=new FlowStrip();
                for(int i=0;i<=32;i++)
                {
                    float u=i/32f,angle=age*4.6f+u*5+j*Cycle/3;
                    float v=(.07f+u*.88f+.055f*Mathf.Sin(age*9+angle*2))*1.54f;
                    var q=p+Radial(angle)*(radius*Mathf.Cos(v))+Vector3.up*(.08f+height*Mathf.Sin(v));
                    strip.Add(magicFx,q,.172f,Opacity(crest,a*Mathf.Sin(u*3.14f)),u,j*.32f);
                }
            }
            GroundMark(p,radius*1.22f,c,a,-age,Brush.Rupture);
            Inscription(p+Vector3.up*.095f,radius,age*.63f,c,a,2);
            magicFx.Sprite(p+Vector3.up*height,Opacity(crest,a*(1-Rise((age-.31f)*3))),2.61f,.99f,Brush.Flare);
        }
        readonly Vector3[] shellRow=new Vector3[29];

        // A storm is built from a moving cap of shaded vapour. Two different
        // contact points and a short fork follow the two thunder transients.
        void Thunderhead(SpellCast s,float age,Color c)
        {
            float a=Envelope(age/1.94f,.19f,.6f);
            if(a<.01f) return;
            var p=s.centre;
            float flash=Mathf.Max(age<.647f?0:1-Rise((age-.647f)*3),age<.90f?0:1-Rise((age-.90f)*3));
            for(int j=0;j<14;j++)
            {
                float seed=Hh(j+.42f);
                var q=p+Radial(j*2.4f-age*2.3f)*(.26f+1.23f*seed)+Vector3.up*(3.24f+.59f*seed);
                var cloud=Color.Lerp(new Color(.059f,.086f,.19f),c,.076f+flash*.23f);
                magicFx.Sprite(q,Opacity(cloud,a*.88f),2.52f,1.35f,Brush.Smoke,seed,age);
            }
            for(int j=0;j<2;j++)
            {
                float t=age-(j==0?.647f:.90f);
                if(t<0 || t>.35f) continue;
                float bolt=1-Rise(t*3);
                var q=p+Radial(2.7f*j+1.97f)*(1.31f+j*.49f);
                var from=q+Vector3.up*3.31f;
                for(int i=1;i<=16;i++)
                {
                    float u=i/16f,k=Hh(i+j*19+Mathf.Floor(t*23)*39);
                    var next=q+Vector3.up*(3.31f*(1-u))+Radial(k*Cycle)*(.53f*Mathf.Sin(u*Mathf.PI));
                    magicFx.Thread(from,next,Opacity(c,bolt),Opacity(c,bolt),.118f,.11f);
                    magicFx.Thread(from,next,Opacity(Color.white,bolt),Opacity(Color.white,bolt),.042f,.017f);
                    if(i%4==1)
                    {
                        var fork=next+Radial(k*Cycle)*.51f-Vector3.up*.29f;
                        magicFx.Thread(next,fork,Opacity(c,bolt),Opacity(c,bolt),.041f,.022f);
                        magicFx.Thread(fork,fork-Vector3.up*.61f,Opacity(c,bolt),Opacity(c,0),.02f,.001f);
                    }
                    from=next;
                }
                magicFx.Sprite(q,Opacity(c,bolt),4.4f,2.1f,Brush.Flare);
                GroundMark(q,1.42f*Rise(t*4),c,bolt,j,Brush.Fissure);
            }
            for(int j=0;j<(setQuality==0?18:49);j++)
            {
                float u=Mathf.Repeat(Hh(j+7.86f)+age*2.1f,1);
                var q=p+Radial(j*2.4f)*(.4f+Hh(j+.27f)*1.84f)+Vector3.up*(3.12f*(1-u))+windV*u*.73f;
                magicFx.Thread(q+Vector3.up*.36f-windV*.08f,q,Opacity(c,0),Opacity(c,a*.73f),.006f,.022f);
            }
        }

        void AirCuts(SpellCast s,float age,Color c)
        {
            bool roar=s.magic==Spell.Roar,wind=s.magic==Spell.Wind;
            int n=roar?3:wind?2:1;
            for(int j=0;j<n;j++)
            {
                float t=(age-.04f-j*(roar?.19f:.23f))/(roar?1.13f:.96f);
                if(t<=0 || t>=1) continue;
                float a=Envelope(t,.08f,.48f);
                var path=new FlowStrip();
                var tint=j%2==0?c:Color.Lerp(c,Color.white,.68f);
                for(int i=0;i<=40;i++)
                {
                    float u=i/40f,b=roar?1:Mathf.Sin(Mathf.PI*u);
                    var dir=Radial(RayAngle(s,j==1?1-u:u));
                    float r=Rise(t*1.39f)*s.area.radius;
                    float h=roar?.4f+j*.49f:wind?.23f+u*1.62f:.32f+b*.62f;
                    var q=s.centre+dir*r+Vector3.up*h;
                    path.Add(magicFx,q,(roar?.36f:wind?.51f:.76f)*b,Opacity(tint,a*b),u,j*.37f);
                    if(i%2==0)
                    {
                        var speck=q+Vector3.up*(Hh(j*41+i+.7f)*.96f*t);
                        magicFx.Thread(speck-dir*t*.98f,speck,Opacity(c,0),Opacity(c,a*b),.004f,.035f);
                        magicFx.Sprite(speck,Opacity(tint,a*b),.13f,.19f,Brush.Glyph,wind?16:roar?12:10,i*1.8f);
                    }
                }
            }
            if(!wind && !roar)
            {
                var point=SpellGround(s.centre+Radial(RayAngle(s,.5f))*1.81f);
                GroundMark(point,.94f,c,Envelope((age-.24f)/1.07f),.42f,Brush.Fissure);
                magicFx.Sprite(point+Vector3.up*.55f,Opacity(c,Envelope((age-.24f)/.51f)),3.66f,1.94f,Brush.Flare);
            }
        }

        void Skyfall(SpellCast s,float age,Color c)
        {
            bool shock=s.magic==Spell.Shock,star=s.magic==Spell.Star;
            float t=age-(shock?.48f:star?.138f:.09f);
            if(t<0 || t>1.82f) return;
            float a=Envelope(t/1.82f,.04f,.41f);
            if(!shock)
            {
                float r=s.area.radius*Rise(t*3.1f);
                Inscription(s.centre+Vector3.up*.12f,r*.93f,-t*.47f,c,a,star?3:0);
                if(star)
                {
                    float orb=Envelope(t/.72f,.45f,.68f);
                    var q=s.centre+Vector3.up*(1.9f-Rise((t-.36f)*3)*1.76f);
                    magicFx.Sprite(q,Opacity(c,orb),1.84f,1.84f,Brush.Horizon,t*7);
                    magicFx.Sprite(q,Opacity(c,Envelope((t-.61f)/.48f)),5.4f,1.73f,Brush.Flare);
                }
                else
                {
                    for(int j=0;j<8;j++)
                    {
                        var q=s.centre+Radial(j*Cycle/8)*r*.69f;
                        var top=q+Vector3.up*(3.79f*(1-t*.46f));
                        magicFx.Thread(q,top,Opacity(c,a),Opacity(c,0),.22f,.054f);
                        magicFx.Sprite(q+Vector3.up*(t*1.53f),Opacity(c,a),.19f,.23f,Brush.Glyph,2);
                    }
                }
            }
            var prev=s.origin;
            for(int j=0;j<32;j++)
            {
                float seed=Hh(j+.21f);
                var dir=Radial(RayAngle(s,(j+.5f)/32));
                var q=s.centre+dir*s.area.radius*(shock?.56f+.33f*seed:.18f+Rise(t*.78f)*seed*.79f);
                q+=Vector3.up*(.11f+seed*(shock?.41f:2.08f)*Rise(t*1.2f));
                if(shock && j>0 && t<.51f)
                {
                    var elbow=Vector3.Lerp(prev,q,.43f)+Vector3.up*Hh(j+Mathf.Floor(t*20))*.42f;
                    var lit=Opacity(c,1-Rise(t*1.98f));
                    magicFx.Thread(prev,elbow,lit,lit,.051f,.042f);
                    magicFx.Thread(elbow,q,lit,lit,.042f,.04f);
                }
                magicFx.Sprite(q,Opacity(c,a),.13f,.17f,Brush.Glyph,j%2==0?0:2,t*1.31f);
                if(j%6==0) magicFx.Sprite(q,Opacity(c,a*.65f),1.06f,1.41f,Brush.Flare,0,t);
                prev=q;
            }
        }

        void Fracture(SpellCast s,float age,Color c)
        {
            bool bone=s.magic==Spell.Bone,mud=s.link==SpellLink.Mud;
            var p=s.centre;
            float a=Envelope(age/2.06f,.13f,.57f);
            if(a<.003f) return;
            float r=s.area.radius*Rise(age*2.8f);
            var tint=mud?new Color(.72f,.42f,.17f):bone?new Color(.83f,.32f,1):new Color(1,.34f,.061f);
            GroundMark(p,r,tint,a,.139f,Brush.Fissure);
            if(bone) Inscription(p+Vector3.up*.17f,.78f*r,age*.32f,c,a,3);
            int n=setQuality==0?10:21;
            for(int j=0;j<n;j++)
            {
                float seed=Hh(j+.17f),t=(age-.21f-.32f*seed)/1.39f;
                if(t<0 || t>=1) continue;
                var dir=Radial(j*Cycle/n);
                var side=Vector3.Cross(Vector3.up,dir);
                var root=SpellGround(p+dir*(r*(bone?.74f:.23f+.58f*seed)));
                float b=Envelope(t,.09f,.47f);
                float y=mud?.51f:bone?1.68f:1.04f;
                var top=root+Vector3.up*(b*y*(.5f+seed))+dir*.34f;
                float width=bone?.09f:.17f+.13f*seed;
                if(mud)
                {
                    magicFx.Sprite(top,Opacity(tint,b),.62f,.72f,Brush.Orb,seed,t);
                    magicFx.Sprite(root,Opacity(c,b),1.43f,.65f,Brush.Smoke,seed);
                }
                else
                {
                    var edge=side*width;
                    var bevel=dir*width;
                    var face=Opacity(Color.Lerp(tint,c,.46f),b*.68f);
                    magicFx.Quad(root-edge,root+bevel,top+bevel*.46f,top-edge*.57f,face,face,Brush.Facet);
                    magicFx.Quad(root+bevel,root+edge,top+edge*.72f,top+bevel*.46f,face,Opacity(c,.33f*b),Brush.Facet);
                    magicFx.Thread(root+bevel,top+bevel*.46f,Opacity(tint,b),Opacity(c,b),.046f,.024f);
                }
                var plume=root+dir*t*.61f+Vector3.up*t*.51f;
                magicFx.Sprite(plume,Opacity(c,b*.64f),1.71f,1.04f,Brush.Smoke,seed,t);
            }
        }

        void Canopy(SpellCast s,float age,Color c)
        {
            bool trap=s.magic==Spell.Snare,thorns=s.magic==Spell.Thorns;
            float a=Envelope(age/2.04f,.12f,.62f);
            if(a<.01f) return;
            if(thorns)
            {
                GroundMark(s.centre,s.area.radius*Rise(age*2.7f),c,a*.69f,.7f,Brush.Fissure);
                Inscription(s.centre+Vector3.up*.27f,s.area.radius*.69f,age*.47f,c,a,2);
            }
            int n=thorns?14:8;
            for(int j=0;j<n;j++)
            {
                float seed=Hh(j+.62f);
                float t=Rise((age-seed*.18f)*1.91f);
                float close=trap?Rise((age-.46f)*4.37f):0;
                var strip=new FlowStrip();
                for(int i=0;i<=14;i++)
                {
                    float u=i/14f,v=u*t;
                    var dir=Radial(j*Cycle/n+v*(thorns?.14f:1.17f));
                    float r=s.area.radius*(.88f-(trap?close*.83f:thorns?.21f:.49f)*v*v);
                    var q=s.centre+dir*r+Vector3.up*(v*(thorns?1.17f:1.94f)+.41f*Mathf.Sin(v*3.14f));
                    strip.Add(magicFx,q,.169f*(1-v*.7f),Opacity(c,a*t),u,seed);
                    if(i%3==2)
                    {
                        var tip=q+dir*(thorns?.46f:.18f)+Vector3.up*.31f;
                        magicFx.Thread(q,tip,Opacity(c,a*t),Opacity(Color.white,a*t),.072f,.005f);
                        if(!thorns) magicFx.Sprite(tip,Opacity(c,a*t),.23f,.31f,Brush.Leaf,seed,j+age);
                    }
                }
            }
            if(trap) magicFx.Sprite(s.centre+Vector3.up*1.84f,Opacity(c,Envelope((age-.56f)/.51f)),2.9f,1.04f,Brush.Flare);
        }

        void Requiem(SpellCast s,float age,Color c)
        {
            bool harvest=s.magic==Spell.Harvest,drain=s.magic==Spell.Drain;
            var ruby=new Color(1,.095f,.18f);
            var p=s.centre;
            float f=Envelope(age/1.98f,.15f,.63f);
            if(age>2.02f) return;
            if(!drain)
            {
                float r=Rise(age*2.92f)*s.area.radius;
                Inscription(p+Vector3.up*.18f,r*.93f,-age*.42f,harvest?ruby:c,f,3);
                GroundMark(p,r*.76f,ruby,f*.81f,age*.21f,Brush.Seal);
            }
            int n=drain?5:9;
            for(int j=0;j<n;j++)
            {
                float t=(age-.073f*Hh(j+.8f))/1.08f;
                if(t<0 || t>=1.52f) continue;
                float a=Envelope(t/1.52f,.16f,.6f);
                float u=harvest || drain?1-Rise((t-.42f)*1.83f):Rise(t*1.62f);
                float angle=RayAngle(s,(j+.5f)/n)+(drain?0:t*.61f);
                var dir=Radial(angle);
                var q=p+dir*(s.area.radius*(.11f+.66f*u))+Vector3.up*(1.09f+t*.76f+.17f*Mathf.Sin(j+t*8));
                var right=Vector3.Cross(Vector3.up,dir);
                float span=.39f+.19f*Mathf.Sin(t*14+j);
                for(int side=-1;side<=1;side+=2)
                {
                    var elbow=q+right*(side*span*.54f)+Vector3.up*.22f;
                    var tip=q+right*(side*span)-dir*.29f+Vector3.up*(.42f*Mathf.Sin(j+t*14));
                    magicFx.Thread(q,elbow,Opacity(ruby,a),Opacity(c,a),.091f,.081f);
                    magicFx.Thread(elbow,tip,Opacity(c,a),Opacity(c,a),.088f,.004f);
                }
                magicFx.Sprite(q,Opacity(c,a),.17f,.22f,Brush.Glyph,30);
                magicFx.Sprite(q-dir*.13f,Opacity(c*.51f,a),.76f,.89f,Brush.Smoke,j*.316f,t);
            }
            if(drain || harvest)
            {
                float b=Envelope((age-.78f)/1.24f,.19f,.39f);
                var q=p+Vector3.up*1.62f;
                magicFx.Sprite(q,Opacity(c,b),2.21f*b,2.21f*b,Brush.Horizon,age*4.9f);
                magicFx.Sprite(q,Opacity(ruby,Envelope((age-1)/.56f)),3.64f,.82f,Brush.Flare);
            }
        }

        void VapourJets(SpellCast s,float age,Color c)
        {
            for(int j=0;j<7;j++)
            {
                float t=(age-.04f*j)/1.62f,a=Envelope(t,.13f,.39f);
                if(a<.01f) continue;
                var dir=Radial(RayAngle(s,(j+.5f)/7));
                var p=s.centre+dir*(s.area.radius*.68f*Rise(t*3));
                var strip=new FlowStrip();
                for(int i=0;i<=12;i++)
                {
                    float u=i/12f;
                    var q=p+Vector3.up*(.1f+u*1.82f)+Radial(j+u*7-age*4)*(.16f+.28f*u)+windV*u*u;
                    strip.Add(magicFx,q,.43f*u,Opacity(c,a*(1-u*u)),u,j*.139f);
                    if(i%3==0) magicFx.Sprite(q,Opacity(new Color(.35f,.86f,1),a),.16f,.19f,Brush.Glyph,16);
                }
            }
        }

        void TidalOrbit(SpellCast s,float age,Color c)
        {
            float t=age/1.53f,a=Envelope(t,.07f,.42f);
            if(a<.01f) return;
            for(int j=0;j<4;j++)
            {
                var path=new FlowStrip();
                for(int i=0;i<=21;i++)
                {
                    float u=i/21f;
                    var dir=Radial(j*1.57f+u*2.9f+t*6);
                    var p=s.centre+dir*(.41f+u*3.44f*Rise(t*2.1f))+Vector3.up*(.76f+.49f*Mathf.Sin(6*u+t*4));
                    path.Add(magicFx,p,u*.26f,Opacity(c,a*u),u,j*.21f);
                    if(i==21) EnergyOrb(p,.22f,c,j+age*4,a,false);
                }
            }
        }

        // Buffs have distinct silhouettes around the wearer to keep the
        // centre readable when a player is standing inside a larger cast.
        void Insignia(SpellCast s,float age,Color c)
        {
            float a=Envelope(age/1.88f,.12f,.61f);
            if(a<.01f) return;
            var p=s.centre;
            float grow=Rise(age*3.54f);
            if(s.magic==Spell.Time)
            {
                float hand=Rise(age*1.05f);
                Inscription(p+Vector3.up*.29f,1.43f*grow,hand*Cycle,c,a,3);
                for(int j=0;j<12;j++)
                {
                    var q=p+Radial(j*Cycle/12)*(1.02f*grow)+Vector3.up*(.29f+hand*1.04f);
                    magicFx.Sprite(q,Opacity(c,a),.18f,.25f,Brush.Glyph,28+j%2);
                }
                magicFx.Sprite(p+Vector3.up,Opacity(c,Envelope((age-.93f)/.42f)),3.45f,1.27f,Brush.Flare);
            }
            else if(s.magic==Spell.Iron)
            {
                for(int j=0;j<12;j++)
                {
                    float u=Rise((age-.031f*j)*5);
                    float b=Envelope((age-.031f*j)/1.47f);
                    var dir=Radial(j*Cycle/12);
                    var side=Vector3.Cross(Vector3.up,dir)*.224f;
                    var q=p+dir*(1.41f-.62f*u)+Vector3.up*(.92f*u);
                    var tip=q+Vector3.up*.81f;
                    var foot=q-Vector3.up*.68f;
                    magicFx.Quad(foot,q+side,tip,q-side,Opacity(c*.32f,b),Opacity(c,b),Brush.Facet);
                    magicFx.Thread(q-side,tip,Opacity(c,b),Opacity(Color.white,b),.031f,.019f);
                    magicFx.Thread(q+side,tip,Opacity(c,b),Opacity(Color.white,b),.031f,.019f);
                    magicFx.Sprite(tip,Opacity(c,b),.17f,.21f,Brush.Glyph,8);
                }
            }
            else if(s.magic==Spell.Focus || s.magic==Spell.Prayer || s.magic==Spell.Life)
            {
                bool wings=s.magic==Spell.Prayer,flower=s.magic==Spell.Life;
                int n=wings?10:flower?7:4;
                for(int j=0;j<n;j++)
                {
                    float turn=j*Cycle/n+age*(flower?.48f:-1.17f);
                    var dir=wings?magicFx.right*(j%2==0?1:-1):Radial(turn);
                    var path=new FlowStrip();
                    for(int i=0;i<=16;i++)
                    {
                        float u=i/16f,b=Mathf.Sin(Mathf.PI*u);
                        float h=wings?.69f+u*(1.87f-.174f*j):flower?.06f+u*1.64f:.49f+1.57f*u;
                        var q=p+Vector3.up*h+dir*grow*(wings?u*(1.37f-.055f*j)+b*.18f:flower?b*1.23f:b*.74f);
                        if(!wings) q+=Vector3.Cross(Vector3.up,dir)*(.2f*Mathf.Sin(u*Cycle));
                        path.Add(magicFx,q,(wings?.27f:.16f)*b,Opacity(c,a*b),u,j*.174f);
                        if(wings && i==14)
                            magicFx.Thread(p+Vector3.up*.74f,q,Opacity(c,.18f*a),Opacity(c,a),.031f,.076f);
                        if(i==12) magicFx.Sprite(q,Opacity(c,a),.14f,.18f,Brush.Glyph,flower?0:2);
                    }
                }
                if(!wings && !flower) magicFx.Sprite(p+Vector3.up*1.39f,Opacity(c,a),1.72f,1.72f,Brush.Portal,-age);
            }
            else if(s.magic==Spell.Fury || s.magic==Spell.Frenzy)
            {
                int n=s.magic==Spell.Fury?3:6;
                for(int j=0;j<n;j++)
                {
                    float t=(age-j*.071f)/1.44f,b=Envelope(t,.18f,.52f);
                    if(b<.01f) continue;
                    var q=p+Radial(j*Cycle/n+t*5)*.81f+Vector3.up*(.56f+t*.94f);
                    if(n==3) magicFx.Sprite(q,Opacity(c,b),1.38f,1.69f,Brush.Combustion,t);
                    else
                    {
                        var tip=q+Radial(j*Cycle/n+t*5)*.51f+Vector3.up*.73f;
                        magicFx.Thread(q-Vector3.up*.71f,tip,Opacity(c,0),Opacity(c,b),.03f,.14f);
                        magicFx.Sprite(tip,Opacity(c,b),.21f,.31f,Brush.Glyph,12);
                    }
                }
            }
            else if(s.magic==Spell.Veil || s.magic==Spell.Ambush)
            {
                bool veil=s.magic==Spell.Veil;
                for(int j=0;j<5;j++)
                {
                    float t=Mathf.Clamp01((age-j*.076f)/1.38f);
                    var q=p+Radial(j*2.51f+t*4)*(.96f*(1-Rise(t)))+Vector3.up*(.3f+t*1.84f);
                    if(veil) magicFx.Sprite(q,Opacity(c,Envelope(t)),1.57f,1.74f,Brush.Smoke,j*.42f,-t);
                    else magicFx.Sprite(q,Opacity(c,Envelope(t)),1.53f,.39f,Brush.Flare,0,j*.63f-age);
                }
                if(!veil) magicFx.Sprite(p+Vector3.up*1.13f,Opacity(c,a),1.46f,1.46f,Brush.Horizon,age*4);
            }
            else if(s.magic==Spell.Hunt || s.magic==Spell.Haste)
            {
                bool hunt=s.magic==Spell.Hunt;
                for(int j=0;j<8;j++)
                {
                    var dir=Radial(j*Cycle/8+(hunt?0:age*3));
                    var side=Vector3.Cross(Vector3.up,dir);
                    float h=Mathf.Repeat(j*.25f+age*1.16f,1);
                    var q=p+dir*grow*(hunt?1.12f:.73f)+Vector3.up*(hunt?.13f:h*1.32f);
                    var tip=q+(hunt?-dir:Vector3.up)*.42f;
                    var tint=Opacity(c,hunt?a:a*Mathf.Sin(h*Mathf.PI));
                    magicFx.Thread(q-side*.23f,tip,tint,tint,.018f,.062f);
                    magicFx.Thread(q+side*.23f,tip,tint,tint,.018f,.062f);
                    if(hunt) magicFx.Sprite(q,tint,.19f,.32f,Brush.Leaf,j,age);
                }
            }
        }
    }
}
