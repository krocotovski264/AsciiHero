using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        SpellMesh magicFx;
        struct ArmourMote
        {
            internal Vector3 position,velocity;
            internal Color tint;
            internal float age,life,size,seed;
            internal Brush shape;
            internal bool droplet;
        }
        readonly ArmourMote[] spellMotes=new ArmourMote[160];
        int moteIndex,moteSerial;
        float nextEmission;
        Character moteSource;
        static readonly string[] auraBones={"head","wrist.L","wrist.R","foot.L","foot.R","spine02"};

        void ResetMotes()
        {
            System.Array.Clear(spellMotes,0,spellMotes.Length);
            nextEmission=0;moteIndex=0;
        }
        struct SpellContact
        {
            internal Location room;
            internal Vector3 p;
            internal Color tint;
            internal float born;
        }
        readonly SpellContact[] contacts=new SpellContact[16];
        int contactIndex;
        void ContactFlash(SpellCast s,Vector3 p)
        {
            contacts[contactIndex]=new SpellContact {room=loc,p=p+Vector3.up*.83f,tint=CastTint(s),born=Time.time};
            contactIndex=(contactIndex+1)%contacts.Length;
        }
        void Contacts(float time)
        {
            for(int i=0;i<contacts.Length;i++)
            {
                var hit=contacts[i];
                float t=(time-hit.born)/.39f;
                if(hit.room==null || hit.room!=loc || t<0 || t>=1 || (hit.p-pos).sqrMagnitude>225) continue;
                float a=1-Rise(t*1.61f);
                magicFx.Sprite(hit.p,Opacity(hit.tint,a),1.58f,.96f,Brush.Flare,0,i*1.6f);
                for(int j=0;j<6;j++)
                {
                    float seed=Hh(i*3+j+.93f);
                    var velocity=Radial(j*2.39f+seed)*(.39f+seed*.57f)+Vector3.up*(seed*1.4f-.35f);
                    var q=hit.p+velocity*Rise(t)-Vector3.up*t*t*.78f;
                    magicFx.Thread(q-velocity*.26f,q,Opacity(hit.tint,0),Opacity(hit.tint,1-t),.004f,.027f);
                }
            }
        }
        void Cinders(Character body,bool[] intact,ArmourBook outfit,bool emit,bool local)
        {
            if(!intact[1] && !intact[2]) return;
            if(body.glowTip<=.16f || body.weapon==null || !body.weapon.gameObject.activeInHierarchy) return;
            bool fire=intact[1] && outfit.worn[1].Magic==Spell.Fire;
            bool fury=intact[2] && outfit.worn[2].Magic==Spell.Fury;
            if(!fire && !fury) return;
            float strength=local && (powerTime>0 || aimPointer!=null && (fire && aimSlot==1 || fury && aimSlot==2))?1:.64f;
            var glow=SpellTint(fire?Spell.Fire:Spell.Fury);
            var from=body.weapon.TransformPoint(0,.15f,0);
            var tip=body.weapon.TransformPoint(0,body.glowTip,0);
            magicFx.Thread(from,tip,Opacity(glow,strength*.54f),Opacity(glow,strength),.074f,.029f);
            int n=local?7:4;
            for(int i=0;i<n;i++)
            {
                float u=(i+.5f)/n;
                var p=Vector3.Lerp(from,tip,u);
                float h=.18f+.13f*u+.059f*Mathf.Sin(13*Time.time+i*3.71f);
                magicFx.Sprite(p+Vector3.up*h*.26f,Opacity(glow,strength),.196f,h,Brush.Flame,u,Mathf.Sin(u*3+Time.time*4)*.24f);
                if(emit && local && i==(moteSerial%n))
                {
                    spellMotes[moteIndex]=new ArmourMote {position=p,velocity=Vector3.up*(.6f+u),
                        tint=glow,life=.35f+u*.36f,seed=u,size=.073f,shape=Brush.Spark};
                    moteIndex=(moteIndex+1)%spellMotes.Length;
                }
            }
        }

        void MagicWorld()
        {
            bool studio=world && invOpen;
            var target=studio?projHero:hero;
            if(target==null || loadBusy || perfRun || Cine || inMenu && !world || OriginalTest ||
                studio && (ViewingGear || projCam==null || projAscii==null || !projHero.go.activeInHierarchy))
            {
                magicFx?.Hide();return;
            }
            if(magicFx==null)
            {
                var shader=Resources.Load<Shader>("Shaders/SpellSurface");
                if(!shader) return;
                magicFx=new SpellMesh(shader);
            }
            if(moteSource!=target) {ResetMotes();moteSource=target;}
            var output=studio?projAscii:ascii;
            magicFx.Begin(studio?projCam:sceneCam,output.plain || !output.surfaceGlyphs,studio);
            bool playing=world && !studio;
            float time=Time.time;
            bool emit=time>=nextEmission;
            if(emit) {nextEmission=time+(setQuality==0?.130f:.076f);moteSerial++;}
            if((!world || hp>0) && (!playing || !dashShifted))
                Aura(target,kit,limbs,emit,true);
            if(playing && lan!=null)
                foreach(var avatar in lanAvatars.Values)
                    if(avatar.aura!=null && avatar.area==loc && (avatar.hero.go.transform.position-pos).sqrMagnitude<100)
                        Aura(avatar.hero,avatar.aura,avatar.motion.limbs,emit,false);
            Drift(Mathf.Min(Time.deltaTime,.06f),playing?windV:Vector3.zero);
            if(playing)
            {
                Contacts(time);
                if(hp>0) Enchantments(time);
                for(int i=1;i<=spellWaves.Length;i++)
                {
                    var wave=spellWaves[(waveIndex+spellWaves.Length-i)%spellWaves.Length];
                    float age=time-wave.born;
                    if(wave.room!=null && wave.room==loc && age>=0 && age<1.6f && (wave.cast.centre-pos).sqrMagnitude<225)
                        CastSurface(wave.cast,age);
                }
            }
            magicFx.Upload();
        }

        // Release particles at the animated joint, then let them travel in world
        // space. An accelerating wrist leaves a wake instead of carrying it.
        void Aura(Character body,ArmourBook outfit,bool[] intact,bool emit,bool local)
        {
            if(body.human==null || !body.go.activeInHierarchy) return;
            Cinders(body,intact,outfit,emit,local);
            for(int s=0;s<6;s++)
            {
                if(s<5 && !intact[s] || !local && s>=3) continue;
                bool charge=local && aimPointer!=null && aimSlot==s && !InCircle(CancelKey,aimPointer.pos);
                var bone=body.human.Bone(auraBones[s]);
                if(bone==null) continue;
                var item=outfit.worn[s];
                Spell magic=item.Magic;
                bool fire=magic==Spell.Fire || magic==Spell.Fury;
                bool leaf=magic==Spell.Vines || magic==Spell.Hunt || magic==Spell.Life || magic==Spell.Snare;
                bool mist=magic==Spell.Veil || magic==Spell.Harvest || magic==Spell.Dread;
                Color color=s<3?SpellTint(magic):Mats.Hex(item.Set.tint);
                Vector3 p=bone.position;
                if(s==0) p+=Vector3.up*.16f;
                if(s==5) p-=body.model.forward*.14f;
                float seed=Hh(17.3f*s+moteSerial);
                if(s==1 || s==2 || charge)
                {
                    float strength=charge?.93f:fire?.43f:.20f;
                    float size=charge?.59f:.29f;
                    magicFx.Sprite(p,Opacity(color,strength),size,size);
                    if(fire) magicFx.Sprite(p+Vector3.up*.105f,Opacity(color,.82f),.26f,.39f,Brush.Flame,.23f);
                    if(charge)
                    {
                        float gather=Rise((Time.unscaledTime-aimPointer.t0)*3.8f);
                        var core=p+Vector3.up*(.22f*gather);
                        EnergyOrb(core,.066f+.18f*gather,color,Time.time*3,1,true);
                        for(int j=0;j<9;j++)
                        {
                            float u=Mathf.Repeat(Time.time*1.8f+j/9f,1);
                            var fly=core+(Radial(j*2.4f+u*1.8f)+Vector3.up*Mathf.Sin(j*7.31f))*(.67f*(1-u));
                            magicFx.Sprite(fly,Opacity(color,Mathf.Sin(Mathf.PI*u)),.12f,.12f);
                        }
                    }
                    else if(local && s>0 && s<3 && !fire)
                        EnergyOrb(p,.076f+.012f*Mathf.Sin(Time.time*4+s),color,Time.time+s,.78f,false);
                }
                if(!emit || (!local && (s+moteSerial)%3!=0) || !charge && s>=3 && seed<.70f) continue;
                int count=charge?3:1;
                for(int j=0;j<count;j++)
                {
                    float f=Hh(seed+j*2.7f);
                    var radial=Radial(f*Mathf.PI*2);
                    var m=new ArmourMote { position=p+radial*(s==0?.12f:.065f),seed=f,tint=color,
                        velocity=radial*(.11f+.24f*seed)+Vector3.up*(fire?.86f:magic==Spell.Water?.97f:.37f),
                        droplet=magic==Spell.Water,life=.4f+seed*.5f,size=(charge?1.5f:1)*(mist?.26f:leaf?.078f:.071f),
                        shape=mist?Brush.Smoke:leaf?Brush.Leaf:Brush.Spark };
                    spellMotes[moteIndex]=m;moteIndex=(moteIndex+1)%spellMotes.Length;
                }
            }
        }
        void Drift(float dt,Vector3 wind)
        {
            for(int i=0;i<spellMotes.Length;i++)
            {
                ref var m=ref spellMotes[i];
                if(m.life<=0 || (m.age+=dt)>=m.life) continue;
                float u=m.age/m.life;
                var turbulence=Radial(m.seed*16+u*5);
                m.velocity+=((wind*.46f+turbulence*.83f)-m.velocity*.7f)*dt;
                if(m.droplet) m.velocity.y-=4.6f*dt;
                m.position+=m.velocity*dt;
                float w=m.size*(1-u*.36f);
                var color=Opacity(m.tint,Mathf.Sin(Mathf.PI*u)*.8f);
                if(m.shape==Brush.Smoke) {w*=1+u*1.35f;color.a*=.68f;}
                if(m.shape==Brush.Spark)
                    magicFx.Thread(m.position-m.velocity*.11f,m.position,Opacity(color,0),color,.001f,w*.24f);
                magicFx.Sprite(m.position,color,w,w*(m.shape==Brush.Leaf?1.7f:1),m.shape,m.seed,u*4+m.seed*12);
            }
        }

        void Enchantments(float time)
        {
            float active=Mathf.Max(Mathf.Max(protectionTime,hasteTime),Mathf.Max(boostTime,powerTime));
            if(active>0 && !dashShifted)
                BuffAura(pos,time,active,SpellTint(active==powerTime?Spell.Fury:active==hasteTime?Spell.Haste:
                    active==boostTime?Spell.Focus:protection>=1?Spell.Veil:Spell.Ward));
            if(protectionTime>0)
            {
                var c=SpellTint(protection>=1?Spell.Veil:Spell.Ward);
                float fade=Mathf.Min(1,protectionTime*2);
                for(int i=0;i<6;i++)
                {
                    var p=pos+Vector3.up*(.83f+.08f*Mathf.Sin(time*4+i));
                    var a=Radial(time*1.8f+i*Mathf.PI/3)*.65f;
                    var b=Radial(time*1.8f+i*Mathf.PI/3+.89f)*.65f;
                    var top=p+(a+b)*.55f+Vector3.up*.48f;
                    var bottom=p+(a+b)*.55f-Vector3.up*.46f;
                    var glass=Opacity(c,.095f*fade);
                    magicFx.Quad(p+a,top,p+b,bottom,glass,glass,Brush.Facet);
                    magicFx.Thread(p+a,top,Opacity(c,0),Opacity(c,.64f*fade),.004f,.024f);
                    magicFx.Thread(top,p+b,Opacity(c,.64f*fade),Opacity(c,0),.024f,.004f);
                }
            }
            if(hasteTime>0) Spiral(pos+Vector3.up*.06f,.55f,.34f,time*5,SpellTint(Spell.Haste),.7f,2);
            if(powerTime>0 || boostTime>0)
                for(int j=1;j<=2;j++) if(limbs[j])
                    magicFx.Sprite(hero.human.Bone(auraBones[j]).position,
                        Opacity(SpellTint(powerTime>0?Spell.Fury:Spell.Focus),.64f),.46f,.46f);
            if(elementTime>0)
            {
                var c=SpellTint(elementSpell);
                var p=pos+Vector3.up*1.32f+Radial(time*2.8f)*.85f;
                EnergyOrb(p,.195f,c,time*4,Mathf.Clamp01(elementTime*3),true);
                for(int j=1;j<=12;j++)
                {
                    float f=j/12f;
                    var q=pos+Vector3.up*(1.32f+.14f*Mathf.Sin(f*5))+Radial(time*2.8f-f*1.6f)*.85f;
                    magicFx.Thread(p,q,Opacity(c,1-f),Opacity(c,1-f),.13f*(1-f),.12f*(1-f));p=q;
                }
            }
        }
    }
}
