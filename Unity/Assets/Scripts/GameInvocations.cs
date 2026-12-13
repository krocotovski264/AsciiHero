using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        float boostTime,protectionTime,powerTime,hasteTime,comboTime,elementTime,nextPulse;
        float boost,protection,haste;
        Spell previousSpell;
        int elementDamage;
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
                    Pulse(elementDamage,4,0);
                    var centre=pos+new Vector3(Mathf.Cos(elementTime)*.58f,1.35f,Mathf.Sin(elementTime)*.58f);
                    for(int i=0;i<6;i++) SpawnPuff(centre,.03f,new Vector3(Mathf.Sin(i),.55f,Mathf.Cos(i))*.31f,.8f);
                }
            }
        }
        // Surface effects use the same local owner as physical hits. Every
        // target is checked against the current walls, including moving gates.
        int Pulse(int damage,float radius,float stun,int drain=0)
        {
            if(lan!=null && !LanSimulatesArea)
            {
                LanSendAction("pulse",Mathf.RoundToInt(radius*10)+":"+Mathf.RoundToInt(stun*10)+":"+drain,damage);
                return 0;
            }
            return ResolvePulse(pos,damage,radius,stun);
        }
        int ResolvePulse(Vector3 at,int damage,float radius,float stun)
        {
            int count=0;
            if(ratMaze!=null)
            {
                var start=ratMaze.area.ToMap(at);
                float now=ratMaze.state.clock;
                foreach(var h in ratMaze.state.hunters)
                {
                    if(h==null || !h.Live(now) || (start-h.at).sqrMagnitude>radius*radius || !ratMaze.area.Sight(start,h.at)) continue;
                    h.life=Mathf.Max(0,h.life-damage);
                    h.Interrupt(now);
                    var pack=ratMaze.warrens[h.id];
                    if(pack!=null) pack.heldUntil=Mathf.Max(pack.heldUntil,now+stun);
                    count++;
                }
                ratMaze.sendIn=0;
            }
            else if(story)
            {
                for(int i=foes.Count-1;i>=0;i--)
                {
                    var f=foes[i];
                    if(f.L!=loc || f.Dead || f.grabber || (at-f.p).sqrMagnitude>radius*radius || !f.L.SightW(at,f.p)) continue;
                    if(damage>0) HitStoryFoe(f,at,damage);
                    f.stagger=Mathf.Max(f.stagger,stun*(f.Boss?.3f:1));
                    count++;
                }
            }
            else if(field!=null && loc==field)
            {
                foreach(var dummy in dummies)
                {
                    if(dummy.root==null || dummy.dead>0 || (dummy.p+field.origin-at).sqrMagnitude>radius*radius) continue;
                    if(damage>0) DummyDamage(dummy,damage);
                    dummy.cd=Mathf.Max(dummy.cd,stun);count++;
                }
            }
            return count;
        }
        void RemotePulse(string actor,string args,int damage,Vector3 at)
        {
            var v=args.Split(':');
            if(v.Length!=3 || !int.TryParse(v[2],out int drain) || drain!=0 && !(drain==7 && damage==10 || drain==5 && damage==13) || !int.TryParse(v[0],out int radius) || !int.TryParse(v[1],out int stun) ||
                radius<1 || radius>50 || stun<0 || stun>30 || damage<0 || damage>20) return;
            if(remoteCast.TryGetValue(actor,out float last) && Time.unscaledTime-last<.15f) return;
            remoteCast[actor]=Time.unscaledTime;
            int hit=ResolvePulse(at,damage,radius*.1f,stun*.1f);
            if(hit>0)
            {
                LanFlushArea();
                if(drain>0)
                {
                    var reply=new LanTransport.Message {kind="reward",region=LanRegion,id=actor,text="@drain",number=Mathf.Min(100,hit*drain)};
                    if(lanHost) LanForwardReward(reply);
                    else lan.Send(1,new LanTransport.Message {kind="reward",region=LanRegion,text=JsonUtility.ToJson(reply)});
                }
            }
        }
        static bool Element(Spell s)=>s==Spell.Fire || s==Spell.Water || s==Spell.Stone || s==Spell.Wind ||
            s==Spell.Tempest || s==Spell.Star || s==Spell.Iron || s==Spell.Time;
        void Cast(int slot)
        {
            if(hp<=0 || slot<0 || slot>=3 || !limbs[slot] || kit.cooldown[slot]>0 || invOpen ||
                IsFishing || StoryLock() || menuFromWorld || OriginalTest || HeroGrabbed || ratMaze!=null && ratMaze.drop>0) return;
            var magic=kit.worn[slot].Magic;
            var skill=ArmourBook.Skills[(int)magic];
            int damage=0,heal=0;float stun=0,radius=4;
            switch(magic)
            {
                case Spell.Dread: stun=2;break;
                case Spell.Focus: boost=.4f;boostTime=5;break;
                case Spell.Shock: damage=12;stun=1;break;
                case Spell.Iron: protection=.55f;protectionTime=5;break;
                case Spell.Fire: damage=18;break;
                case Spell.Wind: damage=8;haste=.45f;hasteTime=4;break;
                case Spell.Prayer: heal=22;break;
                case Spell.Gravity: stun=2.5f;radius=5;break;
                case Spell.Judgement: damage=15;powerTime=4;break;
                case Spell.Life: heal=15;break;
                case Spell.Water: damage=9;heal=10;break;
                case Spell.Haste: haste=boost=.4f;hasteTime=boostTime=5;break;
                case Spell.Veil: protection=1;protectionTime=2;break;
                case Spell.Snare: stun=3;radius=3;break;
                case Spell.Ambush: powerTime=4;break;
                case Spell.Roar: damage=6;radius=5;stun=2;break;
                case Spell.Stone: damage=16;radius=3;stun=1;break;
                case Spell.Fury: powerTime=6;break;
                case Spell.Hunt: haste=.45f;hasteTime=7;break;
                case Spell.Frenzy: boost=.55f;boostTime=5;break;
                case Spell.Bash: damage=20;radius=2.5f;break;
                case Spell.Ward: protection=.4f;protectionTime=8;break;
                case Spell.Vines: damage=8;stun=2;break;
                case Spell.Thorns: damage=14;protection=.4f;protectionTime=4;break;
                case Spell.Harvest: damage=10;break;
                case Spell.Drain: damage=13;break;
                case Spell.Bone: damage=12;radius=5;stun=1;break;
                case Spell.Time: for(int i=1;i<3;i++) kit.cooldown[i]=Mathf.Max(0,kit.cooldown[i]-5);break;
                case Spell.Star: damage=16;protection=.4f;protectionTime=3;break;
                case Spell.Tempest: damage=10;radius=5;haste=.45f;hasteTime=3;break;
                default:return;
            }
            bool Pair(Spell a,Spell b)=>comboTime>0 && (magic==a && previousSpell==b || magic==b && previousSpell==a);
            string label=skill.title;
            if(Pair(Spell.Fire,Spell.Water)) {label="Пар · слабая связь";damage/=2;stun=.6f;}
            else if(Pair(Spell.Fire,Spell.Wind) || Pair(Spell.Fire,Spell.Tempest)) {label="Огненный поток";damage=20;radius=5;stun=1;}
            else if(Pair(Spell.Stone,Spell.Water)) {label="Грязь · удержание";stun=2;damage=8;}
            else if(comboTime>0 && (magic==Spell.Life && Element(previousSpell) || previousSpell==Spell.Life && Element(magic)))
            {
                var element=magic==Spell.Life?previousSpell:magic;
                label="Элементаль · "+ArmourBook.Skills[(int)element].title;
                elementTime=6;nextPulse=1.5f;elementDamage=element==Spell.Fire?8:5;
                if(element==Spell.Water) heal+=12;
                if(element==Spell.Stone || element==Spell.Star) {protection=.4f;protectionTime=5;}
            }
            previousSpell=magic;comboTime=4;
            kit.cooldown[slot]=skill.cooldown;
            int drain=magic==Spell.Harvest?7:magic==Spell.Drain?5:0;
            int hits=(damage>0 || stun>0)?Pulse(damage,radius,stun,drain):0;
            Repair(heal+hits*drain);
            player.PokeIdle();
            for(int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8;
                var dir=new Vector3(Mathf.Sin(a),.18f,Mathf.Cos(a));
                SpawnPuff(pos+Vector3.up*.45f+dir*.32f,.03f,dir*(damage>0?2.2f:.73f),.42f);
            }
            ShowToast(label+(hits>0?" · целей "+hits:""));
        }
    }
}
