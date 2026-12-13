using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        // Draw after the ASCII resolve so a small spark cannot disappear between
        // glyph cells. All projected ribbons, guides and motes share one pass.
        Material magicInk;
        struct Wave
        {
            internal SpellCast cast;
            internal float born;
            internal Location room;
        }
        readonly Wave[] spellWaves=new Wave[12];
        int waveIndex;
        string magicText;
        float magicUntil;
        Color magicColor;
        static readonly Color CancelTint=Mats.Hex(0xff6566);
        static readonly uint[] spellColors={
            0xffffff,0xbc96ff,0xffdb94,0x83d6ff,0xffc279,0xff753e,0x8bf6de,
            0xffe399,0xc0a1ff,0xffcc67,0x93f396,0x58c9ff,0x75f5de,
            0xaba8ed,0xc8ee72,0xe3b664,0xffab5d,0xe5a46f,0xff5d42,
            0xc3eb72,0xff7764,0xff9a52,0x90f4c9,0x8be66f,0xc7ee76,
            0xc993ff,0xfc73cc,0xe4ccff,0x70ffcf,0xffecb8,0x82c4ff
        };
        static Color SpellTint(Spell s)=>Mats.Hex(spellColors[(int)s]);
        static Color CastTint(SpellCast s)=>s.link==SpellLink.Steam?Mats.Hex(0xd5e9ff):
            s.link==SpellLink.Torrent?SpellTint(Spell.Fire):s.link==SpellLink.Mud?Mats.Hex(0xe4bd7f):SpellTint(s.magic);
        static Color Opacity(Color c,float a) { c.a=Mathf.Clamp01(a);return c; }
        void MagicCaption(string message,Color tint)
        {
            magicText=message; magicColor=tint; magicUntil=tNow+1.55f;
        }
        void ResetMagicView()
        {
            StopAim();
            magicUntil=0;magicBanner=null;
            System.Array.Clear(spellWaves,0,spellWaves.Length);
        }
        void PlayMagic(SpellCast shot)
        {
            spellWaves[waveIndex]=new Wave {cast=shot,room=loc,born=tNow};
            waveIndex=(waveIndex+1)%spellWaves.Length;
        }

        // Coordinates in this pass have a bottom-left origin, like the camera.
        Vector2 ProjectSpell(Vector3 p)
        {
            var v=sceneCam.WorldToViewportPoint(p);
            return new Vector2(v.x*Screen.width,v.y*Screen.height);
        }
        static void MagicVertex(Vector2 p,Color color)
        {
            GL.Color(color);GL.Vertex3(p.x,p.y,0);
        }
        static void Ribbon(Vector2 a,Vector2 b,Color c,float width)
        {
            var u=(b-a).normalized*(width*.5f);
            var n=new Vector2(-u.y,u.x);
            MagicVertex(a-n,c);MagicVertex(a+n,c);MagicVertex(b+n,c);
            MagicVertex(a-n,c);MagicVertex(b+n,c);MagicVertex(b-n,c);
        }
        static void Flare(Vector2 p,Color tint,float r,float a,float stretch=1)
        {
            // Soft outer diamond, bright, narrow core.
            var x=Vector2.right*r; var y=Vector2.up*(r*stretch);
            for(int j=0;j<2;j++)
            {
                var centre=Opacity(j==0?tint:Color.Lerp(tint,Color.white,.8f),a*(j==0?.58f:1));
                var edge=Opacity(tint,j==0?0:.32f*a);
                MagicVertex(p,centre);MagicVertex(p+x,edge);MagicVertex(p+y,edge);
                MagicVertex(p,centre);MagicVertex(p+y,edge);MagicVertex(p-x,edge);
                MagicVertex(p,centre);MagicVertex(p-x,edge);MagicVertex(p-y,edge);
                MagicVertex(p,centre);MagicVertex(p-y,edge);MagicVertex(p+x,edge);
                x*=.26f; y*=.4f;
            }
        }
        static Vector3 Radial(float angle)=>new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
        void Contour(Vector3 centre,float radius,float heading,float arc,Color color,float fill,float width,bool dash=false,bool terrain=false)
        {
            float sweep=arc*Mathf.Deg2Rad;
            int steps=arc<200?24:56;
            var middle=ProjectSpell(centre);
            var prev=middle;
            for(int i=0;i<=steps;i++)
            {
                var w=centre+Radial(heading+sweep*((float)i/steps-.5f))*radius;
                if(terrain && loc is StoryLocation room) w=room.OnGround(w.x,w.z);
                var p=ProjectSpell(w);
                if(i>0)
                {
                    if(fill>0)
                    {
                        MagicVertex(middle,Opacity(color,fill*.28f));
                        MagicVertex(prev,Opacity(color,fill));
                        MagicVertex(p,Opacity(color,fill));
                    }
                    if(!dash || i%2==0) Ribbon(prev,p,color,width*k);
                }
                if(arc<360 && (i==0 || i==steps)) Ribbon(middle,p,color,width*k);
                prev=p;
            }
        }
        void DrawGuide(SpellCast shot,Color color)
        {
            var a=shot.area;
            float angle=Mathf.Atan2(shot.dir.x,shot.dir.y);
            var from=ProjectSpell(shot.origin);
            var target=ProjectSpell(shot.centre);
            if(a.shape==SpellShape.Target || a.shape==SpellShape.Sector)
            {
                Contour(shot.origin,a.reach>0?a.reach:a.radius,0,360,Opacity(color,.55f),0,1.15f,true,true);
                var end=target;
                if(a.shape==SpellShape.Sector)
                {
                    var q=shot.origin+Radial(angle)*a.radius;
                    end=ProjectSpell(Grounded(new Vector2(q.x,q.z)));
                }
                var f=(end-from).normalized; var n=new Vector2(-f.y,f.x);
                if((end-from).magnitude>22*k)
                {
                    Ribbon(from,end,Opacity(color,.86f),1.6f*k);
                    Ribbon(end,end-(f*10+n*6)*k,color,2*k);
                    Ribbon(end,end-(f*10-n*6)*k,color,2*k);
                }
            }
            Contour(shot.centre,a.radius,angle,a.arc,Opacity(color,.92f),.24f,2,false,true);
            if(a.shape==SpellShape.Target)
            {
                Contour(shot.centre,.28f,0,360,color,.19f,1.4f);
                Flare(target,color,k*9,1);
            }
        }
        static readonly string[] auraBones={"head","wrist.L","wrist.R","foot.L","foot.R","spine02"};
        void ArmourMotes(Character body,ArmourBook outfit,bool[] intact,bool local)
        {
            if(body==null || body.human==null || !body.go.activeInHierarchy) return;
            for(int s=0;s<6;s++)
            {
                if(s<5 && !intact[s]) continue;
                var bone=body.human.Bone(auraBones[s]);
                if(bone==null) continue;
                var item=outfit.worn[s];
                bool charged=local && aimPointer!=null && aimSlot==s;
                Color c=s<3?SpellTint(item.Magic):Mats.Hex(item.Set.tint);
                int count=charged?10:s<3?4:2;
                float speed=item.Magic==Spell.Fire?1.9f:item.Magic==Spell.Water?.85f:1.28f;
                for(int i=0;i<count;i++)
                {
                    float seed=i*2.39996f+s*3.1f;
                    float u=Mathf.Repeat(tNow*speed+i/(float)count+s*.214f,1);
                    float radius=(s==5?.29f:s==0?.19f:.14f)*(charged?1.65f:1);
                    var v=bone.position+Radial(seed+u*2.6f)*radius+Vector3.up*(u*(charged?.54f:.33f));
                    float strength=Mathf.Sin(Mathf.PI*u);
                    Flare(ProjectSpell(v),c,(charged?8:4.7f)*k,strength*(charged?1:.87f),1.35f);
                }
            }
        }
        void DrawBuffs()
        {
            if(protectionTime>0)
            {
                var c=SpellTint(protection>=1?Spell.Veil:Spell.Ward);
                float fade=Mathf.Min(1,protectionTime*2);
                for(int i=0;i<3;i++)
                    Contour(pos+Vector3.up*(.2f+.62f*i),.72f,tNow*2+i*2,117,Opacity(c,.78f*fade),0,1.7f);
            }
            if(elementTime>0 || boostTime>0 || hasteTime>0 || powerTime>0)
            {
                for(int i=0;i<12;i++)
                {
                    var c=SpellTint(elementTime>0?elementSpell:powerTime>0?Spell.Fury:hasteTime>0?Spell.Haste:Spell.Focus);
                    float u=i/12f;
                    float angle=tNow*3-u*(elementTime>0?1.7f:6.2832f);
                    float h=elementTime>0?1.45f:hasteTime>0?.16f:.91f;
                    var p=pos+Vector3.up*(h+.12f*Mathf.Sin(3*angle))+Radial(angle)*.69f;
                    Flare(ProjectSpell(p),c,(elementTime>0?13*(1-u):5)*k,1-u*.77f);
                }
            }
        }
        void DrawWave(SpellCast shot,float age)
        {
            var a=shot.area;
            bool personal=a.shape==SpellShape.Self;
            bool pull=shot.magic==Spell.Drain || shot.magic==Spell.Harvest || shot.magic==Spell.Gravity;
            bool stone=shot.magic==Spell.Stone || shot.magic==Spell.Bone || shot.magic==Spell.Thorns;
            bool vines=shot.magic==Spell.Vines || shot.magic==Spell.Snare;
            bool storm=shot.magic==Spell.Wind || shot.magic==Spell.Tempest || shot.magic==Spell.Time;
            float angle=Mathf.Atan2(shot.dir.x,shot.dir.y);
            float t=age/.9f,fade=1-t;
            float front=1-Mathf.Pow(1-Mathf.Clamp01(t*1.72f),3);
            var c=CastTint(shot);
            var centre=shot.centre;
            float r=a.radius*(pull?1-front*.93f:front);
            Contour(centre,r,angle,a.arc,Opacity(c,fade),.21f*fade,3.8f*fade);
            if(t<.5f) Contour(centre,a.radius,angle,a.arc,Opacity(c,.62f-t),0,1.3f,true);
            if(a.shape==SpellShape.Target && t<.24f)
            {
                var point=ProjectSpell(centre);
                Ribbon(ProjectSpell(shot.origin+Vector3.up),point,Opacity(c,.72f-3*t),3*k);
                Flare(point,c,26*k,1-4*t,2);
            }
            int particles=personal?26:44;
            for(int i=0;i<particles;i++)
            {
                float seed=Hh(i+1.23f);
                float life=Mathf.Clamp01((t-.18f*seed)*1.24f);
                if(life<=0 || life>=1) continue;
                float phi=angle+(Mathf.Repeat(i*.618034f,1)-.5f)*a.arc*Mathf.Deg2Rad;
                if(storm || personal) phi+=(a.arc==360?3f:.29f)*life;
                float outwards=1-(1-life)*(1-life)*(1-life);
                float radius=a.radius*(.32f+.68f*seed)*(pull?1-outwards:outwards);
                if(vines || stone) radius=a.radius*(.2f+.8f*seed);
                var dir=Radial(phi);
                float arc=Mathf.Sin(life*Mathf.PI);
                float rise=personal?life*2:stone?arc*(.4f+seed):vines?arc*1.6f:
                    shot.magic==Spell.Fire?life*(.6f+seed):arc*(.26f+seed*.55f);
                var w=centre+dir*radius+Vector3.up*rise;
                var point=ProjectSpell(w);
                var hue=Color.Lerp(c,Color.white,.45f*(1-seed));
                if(vines || stone)
                {
                    var ground=ProjectSpell(centre+dir*radius);
                    Ribbon(ground,point,Opacity(c,.8f*arc),(stone?5:1.75f)*k*arc);
                }
                else
                {
                    var trail=personal?Vector3.up:storm?Radial(phi+1.57f):pull?-dir:dir;
                    Ribbon(point,ProjectSpell(w-trail*(.12f+.32f*seed)),Opacity(c,.7f*arc),1.35f*k);
                }
                Flare(point,hue,(6+7*seed)*k,arc,stone?1.7f:1.15f);
            }
        }
        void MarkSpellTarget(Vector3 target,Color tint)
        {
            Vector2 p=ProjectSpell(target+Vector3.up*1.9f);
            var v=Vector2.up*(5+1.4f*Mathf.Sin(7*tNow))*k;
            var u=Vector2.right*6*k;
            Ribbon(p+v-u,p,tint,2.4f*k);
            Ribbon(p+v+u,p,tint,2.4f*k);
        }
        void DrawMagicView()
        {
            if(loc==null || sceneCam==null || OriginalTest) return;
            bool aiming=aimPointer!=null && CanAim(aimSlot);
            var shot=aiming?AimedSpell():default;
            bool cancel=aiming && InCircle(CancelKey,aimPointer.pos);
            Color tint=aiming?(cancel || !shot.valid?CancelTint:CastTint(shot)):magicColor;
            if(magicInk==null)
            {
                var sh=Resources.Load<Shader>("Shaders/ArmourMagic");
                if(sh!=null) magicInk=new Material(sh);
            }
            if(magicInk!=null && magicInk.SetPass(0))
            {
                GL.PushMatrix();
                GL.LoadPixelMatrix(0,Screen.width,0,Screen.height);
                GL.Begin(GL.TRIANGLES);
                try
                {
                    if(aiming)
                    {
                        DrawGuide(shot,tint);
                        if(shot.valid && !cancel) ResolvePulse(shot,true);
                    }
                    if(hp>0 && !dashShifted)
                    {
                        ArmourMotes(hero,kit,limbs,true);
                        DrawBuffs();
                    }
                    if(lan!=null)
                        foreach(var avatar in lanAvatars.Values)
                            if(avatar.aura!=null && avatar.area==loc && (avatar.hero.go.transform.position-pos).sqrMagnitude<100)
                                ArmourMotes(avatar.hero,avatar.aura,avatar.motion.limbs,false);
                    foreach(var wave in spellWaves)
                    {
                        float age=tNow-wave.born;
                        if(wave.room==loc && age>=0 && age<.9f && (wave.cast.centre-pos).sqrMagnitude<225)
                            DrawWave(wave.cast,age);
                    }
                }
                finally { GL.End(); GL.PopMatrix(); }
            }
            if(!aiming && tNow>=magicUntil) { magicBanner=null;return; }
            float alpha=aiming?1:Mathf.Clamp01((magicUntil-tNow)*3);
            string label=aiming?cancel?"Отпустите для отмены":!shot.valid?"Путь перекрыт":
                ArmourBook.Skills[(int)shot.magic].title+"   ·   "+shot.area.Hint:magicText;
            magicBanner=label;
            bannerTint=Opacity(Color.Lerp(tint,Color.white,.32f),alpha);
        }
        string magicBanner;
        Color bannerTint;
        void DrawMagicBanner()
        {
            if(magicBanner==null || OriginalTest) return;
            var textBox=new Rect(safe.center.x-141*k,safe.yMax-39*k,282*k,27*k);
            Smoke(textBox);
            GearLabel(textBox,magicBanner,12,bannerTint);
        }
    }
}
