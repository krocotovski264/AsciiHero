using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        float boostTime,protectionTime,powerTime,hasteTime,comboTime,elementTime,nextPulse;
        float boost,protection,haste;
        Spell previousSpell;
        Spell elementSpell;
        readonly Dictionary<string,float> remoteCast=new Dictionary<string,float>();
        int Hands(bool speed)
        {
            int sum=0;
            for(int i=1;i<=2;i++) if(limbs[i]) sum+=speed?kit.worn[i].Set.speed:kit.worn[i].Set.impact;
            return sum;
        }
        int LegsBonus(int stat)
        {
            int sum=0;
            for(int i=3;i<=4;i++) if(limbs[i])
            {
                var set=kit.worn[i].Set;
                sum+=stat==0?set.walk:stat==1?set.run:set.footing;
            }
            return sum;
        }
        int Stability=>kit.worn[5].Set.balance+LegsBonus(2);
        int StrongHit(int damage)=>Mathf.RoundToInt(damage*(1+.01f*(Hands(false)+kit.worn[5].Set.force)+(powerTime>0?.65f:0)));
        int Absorb(int damage)
        {
            if(OriginalTest) return damage;
            float shield=protectionTime>0?protection:0;
            return shield>=1?0:Mathf.Max(1,Mathf.RoundToInt(damage*(1-kit.worn[5].Set.armour*.01f)*(1-shield)));
        }
        void Repair(int amount)
        {
            if(amount<=0 || hp<=0) return;
            for(int i=0;i<5;i++) if(limbs[i]) limbHp[i]=Mathf.Min(100,limbHp[i]+amount);
            HpFromLimbs();
        }
        void KitTick(float dt)
        {
            for(int i=0;i<3;i++) kit.cooldown[i]=Mathf.Max(0,kit.cooldown[i]-dt);
            boostTime-=dt;protectionTime-=dt;powerTime-=dt;hasteTime-=dt;comboTime-=dt;
            player.gearAttack=1+Hands(true)*.01f+(boostTime>0?boost:0);
            player.gearWalk=1+LegsBonus(0)*.01f+(hasteTime>0?haste:0);
            player.gearRun=1+LegsBonus(1)*.01f+(hasteTime>0?haste:0);
            player.stability=Stability*.01f;
            if(elementTime>0 && hp>0)
            {
                elementTime-=dt;nextPulse-=dt;
                if(nextPulse<=0)
                {
                    nextPulse=1.5f;
                    var link=elementSpell==Spell.Fire?SpellLink.Ember:SpellLink.Wisp;
                    EmitCast(MakeCast(pos,elementSpell,link,Vector2.up));
                }
            }
        }
        struct SpellCast
        {
            internal Spell magic;
            internal SpellLink link;
            internal SpellArea area;
            internal Vector3 origin,centre;
            internal Vector3? release;
            internal Vector2 dir;
            internal bool valid;
        }
        SpellCast MakeCast(Vector3 from,Spell magic,SpellLink link,Vector2 offset)
        {
            var area=SpellArea.For(magic,link);
            var shot=new SpellCast { magic=magic,link=link,area=area,origin=from,centre=from,
                dir=offset.sqrMagnitude>.00001f?offset.normalized:Vector2.up,valid=true };
            if(area.shape==SpellShape.Target)
            {
                offset=Vector2.ClampMagnitude(offset,area.reach);
                shot.centre=Grounded(new Vector2(from.x,from.z)+offset);
                if(loc is StoryLocation room)
                    shot.valid=room.Walk(room.ToMap(shot.centre)) && room.SightW(from,shot.centre);
            }
            return shot;
        }

        int EmitCast(SpellCast shot)
        {
            PlayMagic(shot);
            if(lan!=null && LanRegion!=null)
            {
                var offset=shot.area.shape==SpellShape.Target
                    ? new Vector2(shot.centre.x-shot.origin.x,shot.centre.z-shot.origin.z) : shot.dir;
                var p=new LanTransport.Message {kind="pulse",region=LanRegion,id=lanId,
                    number=(int)shot.magic,activity=(int)shot.link,x=offset.x,z=offset.y};
                if(lanHost) LanSendToRoom(LanRegion,p); else lan.Send(1,p);
            }
            if(!LanSimulatesArea) return 0;
            int hits=ResolvePulse(shot);
            if(lan!=null && hits>0) LanFlushArea();
            return hits;
        }
        int ResolvePulse(SpellCast shot,bool preview=false)
        {
            if(!shot.valid || shot.area.shape==SpellShape.Self) return 0;
            int count=0,damage=shot.area.damage;
            float stun=shot.area.stun;
            var at=shot.centre;
            bool Inside(Vector3 target)
            {
                if(!shot.area.Covers(target.x-at.x,target.z-at.z,shot.dir.x,shot.dir.y)) return false;
                return !(loc is StoryLocation room) || room.SightW(at,target);
            }
            if(ratMaze!=null)
            {
                float now=ratMaze.state.clock;
                foreach(var h in ratMaze.state.hunters)
                {
                    if(h==null || !h.Live(now) || !Inside(ratMaze.area.ToWorld(h.at))) continue;
                    if(preview) { MarkSpellTarget(ratMaze.area.ToWorld(h.at),CastTint(shot));continue; }
                    ContactFlash(shot,ratMaze.area.ToWorld(h.at));
                    h.life=Mathf.Max(0,h.life-damage);
                    h.Interrupt(now);
                    if(h.life>0) h.effects.Apply(shot.magic,shot.link);
                    count++;
                }
                if(count>0) ratMaze.sendIn=0;
            }
            else if(story)
            {
                for(int i=foes.Count-1;i>=0;i--)
                {
                    var f=foes[i];
                    if(f.L!=loc || f.Dead || f.gone || f.grabber || f.leapT>.1f || !Inside(f.p)) continue;
                    if(preview) { MarkSpellTarget(f.p,CastTint(shot));continue; }
                    int before=f.hp;
                    if(damage>0) HitStoryFoe(f,shot.origin,damage);
                    if(damage>0 ? f.hp>=before : stun<=0) continue;
                    if(!f.Dead)
                    {
                        f.effects.Apply(shot.magic,shot.link,f.Boss);
                        if(f.effects.Held) InterruptFoe(f);
                    }
                    ContactFlash(shot,f.p);count++;
                }
            }
            else if(field!=null && loc==field)
            {
                foreach(var dummy in dummies)
                {
                    if(dummy.root==null || dummy.dead>0 || !Inside(dummy.p+field.origin)) continue;
                    if(preview) { MarkSpellTarget(dummy.p+field.origin,CastTint(shot));continue; }
                    ContactFlash(shot,dummy.p+field.origin);
                    if(damage>0) DummyDamage(dummy,damage);
                    if(dummy.dead<=0)
                    {
                        dummy.effects.Apply(shot.magic,shot.link);
                        if(dummy.effects.Held) dummy.swing=-1;
                    }
                    count++;
                }
            }
            return count;
        }

        // Clients send an ability and a relative aim, never a hit list, radius or damage.
        // Everyone can see the animation, only the room owner applies the effect.
        void RemotePulse(LanTransport.Message p,int sender=0)
        {
            if(string.IsNullOrEmpty(p.id) || p.id==lanId || !lanPoses.TryGetValue(p.id,out var actor) ||
                actor.region!=p.region || actor.number<=0 || p.number<1 || p.number>=ArmourBook.Skills.Length ||
                p.activity<0 || p.activity>(int)SpellLink.Wisp || !LanFinite(p.x) || !LanFinite(p.z) ||
                p.x*p.x+p.z*p.z>25.01f) return;
            // Elemental ticks can coincide with a button release.
            string channel=p.activity>=(int)SpellLink.Ember?p.id+"/tick":p.id+"/"+p.number;
            if(remoteCast.TryGetValue(channel,out float last) && Time.unscaledTime-last<.35f) return;
            remoteCast[channel]=Time.unscaledTime;
            if(lanHost) LanSendToRoom(p.region,p,sender);
            if(!world || p.region!=LanRegion || loadBusy) return;
            var shot=MakeCast(new Vector3(actor.x,actor.y,actor.z),(Spell)p.number,(SpellLink)p.activity,new Vector2(p.x,p.z));
            if(!shot.valid) return;
            PlayMagic(shot);
            if(!LanSimulatesArea) return;
            int hits=ResolvePulse(shot);
            if(hits==0) return;
            LanFlushArea();
            if(shot.area.drain==0) return;
            var reply=new LanTransport.Message {kind="reward",region=LanRegion,id=p.id,text="@drain",number=Mathf.Min(100,hits*shot.area.drain)};
            if(lanHost) LanForwardReward(reply);
            else lan.Send(1,new LanTransport.Message {kind="reward",region=LanRegion,text=JsonUtility.ToJson(reply)});
        }
        static bool Element(Spell s)=>s==Spell.Fire || s==Spell.Water || s==Spell.Stone || s==Spell.Wind ||
            s==Spell.Tempest || s==Spell.Star || s==Spell.Iron || s==Spell.Time;

        SpellLink CurrentLink(Spell magic)
        {
            if(comboTime<=0) return SpellLink.Single;
            bool Pair(Spell a,Spell b)=>magic==a && previousSpell==b || magic==b && previousSpell==a;
            if(Pair(Spell.Fire,Spell.Water)) return SpellLink.Steam;
            if(Pair(Spell.Fire,Spell.Wind) || Pair(Spell.Fire,Spell.Tempest)) return SpellLink.Torrent;
            if(Pair(Spell.Stone,Spell.Water)) return SpellLink.Mud;
            return SpellLink.Single;
        }
        void Cast(int slot,SpellCast shot)
        {
            var magic=shot.magic;
            var skill=ArmourBook.Skills[(int)magic];
            int heal=0;
            switch(magic)
            {
                case Spell.Focus: boost=.4f;boostTime=5;break;
                case Spell.Iron: protection=.55f;protectionTime=5;break;
                case Spell.Wind: haste=.45f;hasteTime=4;break;
                case Spell.Prayer: heal=22;break;
                case Spell.Judgement: powerTime=4;break;
                case Spell.Life: heal=15;break;
                case Spell.Water: heal=10;break;
                case Spell.Haste: haste=boost=.4f;hasteTime=boostTime=5;break;
                case Spell.Veil: protection=1;protectionTime=2;break;
                case Spell.Ambush: powerTime=4;break;
                case Spell.Fury: powerTime=6;break;
                case Spell.Hunt: haste=.45f;hasteTime=7;break;
                case Spell.Frenzy: boost=.55f;boostTime=5;break;
                case Spell.Ward: protection=.4f;protectionTime=8;break;
                case Spell.Thorns: protection=.4f;protectionTime=4;break;
                case Spell.Time: for(int i=1;i<3;i++) kit.cooldown[i]=Mathf.Max(0,kit.cooldown[i]-5);break;
                case Spell.Star: protection=.4f;protectionTime=3;break;
                case Spell.Tempest: haste=.45f;hasteTime=3;break;
            }
            string label=skill.title;
            if(shot.link==SpellLink.Steam) label="Пар · слабая связь";
            else if(shot.link==SpellLink.Torrent) label="Огненный поток";
            else if(shot.link==SpellLink.Mud) label="Грязь · удержание";
            else if(comboTime>0 && (magic==Spell.Life && Element(previousSpell) || previousSpell==Spell.Life && Element(magic)))
            {
                elementSpell=magic==Spell.Life?previousSpell:magic;
                label="Элементаль · "+ArmourBook.Skills[(int)elementSpell].title;
                elementTime=6;nextPulse=1.5f;
                if(elementSpell==Spell.Water) heal+=12;
                if(elementSpell==Spell.Stone || elementSpell==Spell.Star) {protection=.4f;protectionTime=5;}
            }
            previousSpell=magic;comboTime=4;
            kit.cooldown[slot]=skill.cooldown;
            var joint=hero.human?.Bone(auraBones[slot]);
            if(joint!=null) shot.release=joint.position+Vector3.up*(slot==0?.38f:.22f);
            int hits=EmitCast(shot);
            Repair(heal+hits*shot.area.drain);
            player.PokeIdle();
            MagicCaption(label+(hits>0?" · целей "+hits:""),CastTint(shot));
        }
    }
}
