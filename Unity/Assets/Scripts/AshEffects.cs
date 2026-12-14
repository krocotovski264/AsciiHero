using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        void FilmEffects(Ashfall f,float t)
        {
            var gold=Mats.Hex(0xffb64c);var ice=Mats.Hex(0x67e7ff);
            Vector3 V(float x,float y,float z)=>ShotPoint(x,y,z);
            var d=f.dragon;
            f.breath.intensity=f.magic.intensity=0;
            void Release(Spell id,float age,float reach)
            {
                if(age<0 || age>=CastDuration) return;
                // Same surface, ground projection, ink frames and colour as in play.
                var area=SpellArea.For(id);
                CastSurface(new SpellCast{magic=id,area=area,valid=true,dir=Vector2.up,
                    origin=f.lead,centre=f.lead+Vector3.forward*reach,release=f.hand},age);
            }
            void Key(Vector3 at,Color tint,float power)
            {
                f.magic.transform.position=at;f.magic.color=tint;f.magic.intensity=power;
            }
            float stop=Window(t,41.19f,41.49f,43.04f,43.48f);
            float ashTime=EmberClock(t);
            Vector3 flare=V(-1,5,-12);
            float leak=0;
            if(f.set==0)
            {
                for(int i=0;i<111;i++)
                {
                    float x=Hash(2.33f*i),y=Hash(i*17.64f),s=Hash(i+.87f);
                    var p=V(x*12-3+.27f*t,.23f+2.6f*y+.21f*Mathf.Sin(2*t+i),s*13-9);
                    magicFx.Sprite(p,Opacity(gold,.49f*(1-Smooth(8,9,t))),.042f,.042f);
                }
                // A gold moth in the opening shot. Its path becomes a firebrand
                // in the match cut at the end of the underground sequence.
                float u=Smooth(0,4.76f,t);
                var moth=Bez(V(3.61f,1.08f,-5.15f),V(3.03f,1.22f,-6.8f),V(5.1f,1.92f,-8.6f),V(3.1f,2.7f,-11.2f),u);
                FilmMoth(moth,t,1-Smooth(4.39f,4.8f,t));
                flare=cineEye+V(-.26f,.19f,-1)*40;
                leak=.26f*(1-Smooth(7.85f,8.75f,t));
            }
            else if(f.set==1)
            {
                float windup=Window(t,20.72f,21.5f,21.57f,21.82f);
                float well=Window(t,21.44f,21.86f,24.03f,24.6f);
                float fire=Window(t,24.1f,24.72f,25.79f,27.28f);
                if(windup>0) EnergyOrb(f.hand,.11f*windup,ice,t*4,windup,true);
                Release(Spell.Gravity,(t-21.54f)*.71f,3.8f);
                Release(Spell.Fire,(t-24.75f)*.79f,0);
                if(well>0)
                {
                    var violet=SpellTint(Spell.Gravity);
                    var c=V(0,1.35f,3.8f);
                    for(int i=0;i<106;i++)
                    {
                        float a=i*2.39f+t*3.1f,r=1.05f+1.31f*Hash(i+8.41f);
                        Vector3 Point(float b)=>c+V(r*Mathf.Cos(b),.91f*Mathf.Sin(b*.97f+i),r*Mathf.Sin(b));
                        magicFx.Thread(Point(a-.24f),Point(a),Opacity(violet,0),Opacity(violet,well),.003f,.03f);
                    }
                    Key(c,violet,7*well);
                }
                else if(fire>0) Key(V(0,1.37f,1+2*Smooth(24.75f,25.71f,t)),gold,11*fire);
                else Key(f.hand,ice,windup*4);
                flare=V(0,1.25f,3.3f);leak=.25f*fire+.19f*well;
                float transition=Window(t,26.42f,27.24f,29.03f,29.6f);
                if(transition>0)
                {
                    var c=Vector3.Lerp(cineEye,cineAt,.54f);
                    for(int j=0;j<173;j++)
                    {
                        float a=j*2.39f+t*1.5f;
                        float r=Hash(j+.26f)*1.8f*(1-Smooth(27.15f,29.58f,t));
                        var p=c+V(r*Mathf.Cos(a),r*Mathf.Sin(a),.8f*Mathf.Cos(2*a));
                        magicFx.Thread(p-V(.035f,.09f,0),p,Opacity(gold,0),Opacity(gold,transition),.004f,.019f);
                    }
                    FilmMoth(c,t,transition);
                }
            }
            else
            {
                float land=t-34.4f;
                if(land>=0 && land<2.51f)
                {
                    for(int i=0;i<143;i++)
                    {
                        float a=i*2.39f;
                        float r=1.15f+(2.6f+Hash(i)*5)*Rise(land*.58f);
                        var p=V(0,.15f,13.4f)+Radial(a)*r;
                        p.y+=Mathf.Max(0,land*(1.9f+3*Hash(i*8.46f))-4.9f*land*land);
                        float q=1-Smooth(.69f,2.49f,land);
                        magicFx.Sprite(p,Opacity(Mats.Hex(0xa58a80),q*.34f),1.04f+land,.83f+land*.6f,Brush.Smoke,land*.31f,a);
                    }
                }
                float open=Window(t,37.29f,39.91f,43.5f,44.38f);
                float flame=Window(t,40,40.46f,43.36f,44.22f);
                var mouth=d.Mouth;
                var stopPoint=V(-.14f,1.54f,1.94f);
                var end=Vector3.Lerp(mouth,stopPoint,Smooth(40.04f,41.22f,t));
                if(open>0)
                {
                    f.breath.color=Mats.Hex(0xff531e);f.breath.intensity=13*open;
                    f.breath.transform.position=mouth+V(0,-.12f,-.21f);
                    EnergyOrb(mouth,.25f*open,gold,t*6,open,false);
                    for(int s=-1;s<=1;s+=2)
                        magicFx.Sprite(d.Eye(s),Opacity(gold,.91f*open),.28f,.17f,Brush.Flare);
                }
                if(flame>0) FilmBreath(mouth,end,ashTime,flame,stop);
                float shield=Window(t,40.84f,41.28f,43.48f,44.58f);
                if(shield>0)
                {
                    for(int ring=0;ring<3;ring++)
                    {
                        int n=ring==0?60:36;
                        float r=shield*(1.18f+.13f*ring);
                        Vector3 Point(float j)
                        {
                            float a=Cycle*j/n+t*(ring%2==0?.72f:-.59f);
                            return stopPoint+V(Mathf.Sin(a)*r,Mathf.Cos(a)*r,-.04f*ring);
                        }
                        for(int j=0;j<n;j++)
                        {
                            var p=Point(j);
                            var tint=Opacity(ice,shield*(ring==0?.94f:.71f));
                            magicFx.Thread(p,ring==1?Vector3.Lerp(stopPoint,p,.92f):Point(j+.93f),tint,tint,.011f,.021f);
                            if(ring==2 && j%3==0) magicFx.Sprite(p,tint,.122f,.122f,Brush.Facet,0,t);
                        }
                    }
                    EnergyOrb(f.hand,.128f,ice,t,shield,true);
                    Key(stopPoint-Vector3.forward*.43f,ice,shield*8);
                }
                Release(Spell.Time,(t-41.2f)*.88f,0);
                Release(Spell.Tempest,t-43.4f,3.3f);
                Release(Spell.Star,t-45.5f,4.9f);
                float storm=Window(t,43.43f,44.23f,46.42f,46.82f);
                if(storm>0)
                {
                    var p=f.hand;
                    var dest=Vector3.Lerp(p,mouth,Smooth(44.43f,45.68f,t));
                    if(t>44.43f)
                        for(int j=0;j<5;j++)
                        {
                            var last=p;
                            for(int i=1;i<=29;i++)
                            {
                                float v=i/29f,a=19*v+j*2.41f+8*t;
                                float r=Mathf.Sin(v*Mathf.PI)*(.29f+.32f*Hash(i+j+Mathf.Floor(t*23)));
                                var q=Vector3.Lerp(p,dest,v)+V(Mathf.Sin(a)*r,Mathf.Cos(a)*r,0);
                                var c=Opacity(j==0?Color.white:ice,storm*.82f);
                                magicFx.Thread(last,q,c,c,.024f,.036f);
                                last=q;
                            }
                        }
                    EnergyOrb(dest,.26f+storm*.31f,ice,t*3,storm,true);
                    Key(dest,ice,storm*18);
                }
                for(int j=0;j<136;j++)
                {
                    float t0=Mathf.Repeat(j*.09f+ashTime*.24f,1);
                    var p=V(14*Hash(j)-7+Mathf.Sin(j+ashTime),5*t0,14*Hash(j*4.3f)-2);
                    magicFx.Sprite(p,Opacity(gold,Mathf.Sin(t0*Mathf.PI)*.74f),.065f,.054f);
                }
                flare=mouth;leak=.33f*open+.59f*storm;
                if(t>47.11f) FilmMoth(V(-1.32f,1.39f+(t-47.11f)*.26f,-.16f),t,Window(t,47.11f,47.81f,48.69f,49.12f));
            }

            var uv=sceneCam.WorldToViewportPoint(flare);
            f.lens.SetVector("_LightLeak",new Vector4(uv.x,uv.y,uv.z>0?leak:0,stop));
            float flash=.23f*Beat(t,21.54f,9)+.34f*Beat(t,24.75f,7)+.42f*Window(t,29,29.59f,29.6f,30.09f)
                +.25f*Beat(t,41.2f,6)+.92f*Beat(t,46.43f,3.04f);
            float show=Smooth(0,1.43f,t)*(1-Window(t,11.44f,11.92f,12.07f,12.82f))*(1-Smooth(48.21f,50,t))*(1-f.skip);
            f.lens.SetVector("_Lens",new Vector4(show,f.set==1?1:stop,flash,.00036f+.0028f*flash));
            f.lens.SetFloat("_FilmTime",t);
        }

        void FilmMoth(Vector3 p,float t,float a)
        {
            if(a<=.001f) return;
            float flap=Mathf.Sin(t*34);
            var c=Opacity(Mats.Hex(0xffcb71),a);
            magicFx.Sprite(p,Opacity(c,a*.52f),.52f,.52f);
            for(int s=-1;s<=1;s+=2)
            {
                var outwards=magicFx.right*(s*(.037f+.074f*Mathf.Abs(flap)))+magicFx.up*(.069f*flap);
                magicFx.Thread(p,p+outwards,c,c,.016f,.054f);
                magicFx.Thread(p,p+outwards*.71f-magicFx.up*.074f,c,c,.014f,.029f);
            }
        }

        void FilmBreath(Vector3 mouth,Vector3 tip,float t,float power,float stop)
        {
            var orange=Mats.Hex(0xff5519);var gold=Mats.Hex(0xffcf65);
            var axis=(tip-mouth).normalized;
            var side=Vector3.Cross(axis,Vector3.up).normalized;
            var up=Vector3.Cross(side,axis);
            for(int i=0;i<235;i++)
            {
                float seed=Hash(4.37f*i);
                float u=Mathf.Repeat(i*.618034f+t*(.74f+.59f*seed),1);
                float a=i*2.39f+t*3.4f+5*u;
                var normal=side*Mathf.Cos(a)+up*Mathf.Sin(a);
                float r=(.04f+.72f*u)*seed;
                var p=Vector3.Lerp(mouth,tip,u)+normal*r;
                var c=Color.Lerp(gold,orange,seed);
                float w=.24f+u*.88f;
                if(i%3==0) magicFx.Thread(p-axis*w,p,Opacity(orange,0),Opacity(c,power),.041f,.086f);
                else magicFx.Sprite(p,Opacity(c,power*.76f),w,w*1.42f,Brush.Flame,u,a);
                if(i%2==0 && stop>0)
                {
                    var q=tip+normal*(.47f+seed*.96f)-axis*.57f*seed;
                    magicFx.Thread(q,q+normal*.125f,Opacity(gold,.95f*stop),Opacity(orange,0),.026f,.003f);
                }
            }
        }
    }
}
