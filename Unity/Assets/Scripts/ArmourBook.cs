using System;
using System.Collections.Generic;

namespace AsciiHero
{
    // Match BodyIntegrity and existing network loot indices. Torso is never severed.
    [Serializable] internal sealed class Relic
    {
        public int culture,slot,condition=100;
        public bool broken;
        public Relic() { }
        public Relic(int type,int part) { culture=type;slot=part; }
        internal bool Valid=>culture>=0 && culture<ArmourBook.Sets.Length && slot>=0 && slot<6 && condition>0 && condition<=100;
        internal Suit Set=>ArmourBook.Sets[culture];
        internal string Title=>ArmourBook.Parts[slot]+" · "+Set.name;
        internal Spell Magic=>slot<3?Set.actions[slot]:Spell.None;
    }

    internal enum Spell { None, Dread,Focus,Shock, Fire,Wind,Iron, Prayer,Gravity,Judgement,
        Life,Water,Haste,Veil,Snare,Ambush,Roar,Stone,Fury, Hunt,Frenzy,Bash, Ward,Vines,Thorns, Harvest,Drain,Bone,Time,Star,Tempest }
    internal readonly struct Invocation
    {
        internal readonly string title,description;
        internal readonly int cooldown;
        internal Invocation(string n,string d,int time) {title=n;description=d;cooldown=time;}
    }
    internal sealed class Suit
    {
        internal readonly string name,key,school,shortSchool;
        internal readonly uint tint;
        internal readonly int armour,force,balance,speed,impact,walk,run,footing;
        internal readonly Spell[] actions;
        internal Suit(string id,string label,string origin,uint color,int a,int f,int b,int s,int i,int w,int r,int t,params Spell[] spells)
        {
            key=id; name=label; school=origin; shortSchool=origin.Split('·')[0].Trim(); tint=color;
            armour=a;force=f;balance=b;speed=s;impact=i;walk=w;run=r;footing=t;
            actions=spells;
        }
    }
    [Serializable] internal struct Defence
    {
        internal const int Limit=3;
        internal const float Recovery=2.5f;
        public bool flank;
        internal const float Duration=5f, Rest=7f, Sweep=.8f;
        public float cooldown;
        // A save taken mid-flourish restores the cooldown, never a held input.
        [NonSerialized] internal float elapsed;
        [NonSerialized] bool releaseRequired;
        internal bool Active => elapsed>0;
        internal static bool Contact(float time)
        {
            float phase=time%Sweep;
            return phase>=.20f && phase<.52f;
        }
        internal void StopFlank()
        {
            if(!Active) return;
            elapsed=0;
            cooldown=Rest;
            releaseRequired=true;
        }
        internal void AdvanceFlank(float dt,bool held,bool ready)
        {
            if(Active && (!held || !ready || !flank))
            {
                StopFlank();
                releaseRequired=held;
                return;
            }
            if(!held) releaseRequired=false;
            if(!Active)
            {
                if(cooldown>0)
                {
                    cooldown=Math.Max(0,cooldown-dt);
                    if(cooldown<.0001f) cooldown=0;
                    if(held) releaseRequired=true;
                    return;
                }
                if(!flank || !held || releaseRequired || !ready || dt<=0) return;
                cooldown=Rest;
            }
            elapsed+=dt;
            if(elapsed>=Duration-.0001f) StopFlank();
        }
        public int blocked;
        public float remaining;
        internal bool CanGuard => !flank && blocked<Limit;

        internal bool TryBlock(bool held,bool covered)
        {
            if(!held || !covered || !CanGuard) return false;
            blocked++;
            remaining=Recovery;
            return true;
        }

        internal void Tick(float dt,bool held)
        {
            if(held || blocked==0) return;
            remaining=Math.Max(0,remaining-dt);
            if(remaining<.0001f) { remaining=0;blocked=0; }
        }
    }

    [Serializable] internal sealed class ArmourBook
    {
        public Defence defence;
        internal static readonly string[] Parts={"Шлем","Левая рука","Правая рука","Левая нога","Правая нога","Кираса"};
        internal static readonly Suit[] Sets={
            new Suit("human","Легион","Мысль",0xbba993,9,4,4,4,4,3,3,3,Spell.Dread,Spell.Focus,Spell.Shock),
            new Suit("dragon","Дракон","Стихии",0xd97550,16,9,6,2,8,1,1,5,Spell.Iron,Spell.Fire,Spell.Wind),
            new Suit("primar","Примар","Церковь",0xe8c884,15,6,7,3,5,2,2,5,Spell.Prayer,Spell.Gravity,Spell.Judgement),
            new Suit("elf","Эльф","Жизнь",0x9bdeda,6,2,2,9,2,8,9,2,Spell.Life,Spell.Haste,Spell.Water),
            new Suit("goblin","Гоблин","Охота",0xb8cc78,7,2,3,10,1,6,8,2,Spell.Veil,Spell.Snare,Spell.Ambush),
            new Suit("ogre","Огр","Тотемы",0xc79a72,8,10,8,1,10,1,2,6,Spell.Roar,Spell.Stone,Spell.Fury),
            new Suit("orc","Орк","Охота",0xd48a68,11,7,5,5,7,3,5,4,Spell.Hunt,Spell.Frenzy,Spell.Bash),
            new Suit("troll","Тролль","Тотемы",0x8bc49b,10,5,5,6,5,5,4,4,Spell.Ward,Spell.Vines,Spell.Thorns),
            new Suit("bone","Некро","Некромантия · крайне редкая",0xcfabef,12,8,3,6,6,4,4,3,Spell.Harvest,Spell.Drain,Spell.Bone),
            new Suit("other","Иномирье","Стихии · время",0x6adfba,13,5,5,7,4,5,6,3,Spell.Time,Spell.Star,Spell.Tempest)
        };
        // Preserve the spell IDs used by LAN. The icon atlas is in equipment
        // order (head, left, right), unlike the dragon's spell IDs.
        internal static int Icon(Spell s)=>s==Spell.Iron?4:s==Spell.Fire?5:s==Spell.Wind?6:(int)s;
        internal static readonly Invocation[] Skills={
            new Invocation("","",0),
            new Invocation("Ужас","Оцепенение врагов в радиусе 4 м на 2 с.",16),
            new Invocation("Концентрация","Скорость атак +40% на 5 с.",13),
            new Invocation("Разрыв мысли","12 урона в секторе и ошеломление на 1 с.",10),
            new Invocation("Пламя","18 урона в секторе. Горение −2 HP/с на 3 с.",12),
            new Invocation("Порыв","8 урона в секторе и скорость движения +45% на 4 с.",10),
            new Invocation("Железная чешуя","Входящий урон −55% на 5 с.",19),
            new Invocation("Молитва","Восстанавливает по 22 ед. прочности.",21),
            new Invocation("Гравитация","Удерживает врагов в выбранной зоне на 2,5 с.",17),
            new Invocation("Суд","15 урона в зоне и усиление атак на 4 с.",15),
            new Invocation("Искра жизни","Лечит на 15. Со стихией призывает элементаля.",18),
            new Invocation("Прилив","9 урона, +10 прочности. Гасит огонь, замедляет на 35% на 3 с.",12),
            new Invocation("Ускорение","Скорость движения и атак +40% на 5 с.",16),
            new Invocation("Дымка","Уклонение от входящего урона на 2 с.",18),
            new Invocation("Силки","Удерживает врагов в выбранной зоне на 3 с.",15),
            new Invocation("Засада","Сила удара +65% на 4 с.",14),
            new Invocation("Рёв","6 урона в радиусе 5 м и оглушение на 2 с.",18),
            new Invocation("Землетрясение","16 урона в радиусе 3 м и оглушение на 1 с.",13),
            new Invocation("Ярость","Сила удара +65% на 6 с.",18),
            new Invocation("Охота","Скорость движения +45% на 7 с.",15),
            new Invocation("Бешенство","Скорость атак +55% на 5 с.",14),
            new Invocation("Натиск","20 урона в секторе перед героем.",10),
            new Invocation("Тотем защиты","Входящий урон −40% на 8 с.",21),
            new Invocation("Корни","8 урона в зоне и удержание на 2 с.",12),
            new Invocation("Шипы","14 урона вокруг и защита на 4 с.",14),
            new Invocation("Жатва","10 урона. Восстановление 7 прочности за цель.",17),
            new Invocation("Иссушение","13 урона в секторе. Восстановление 5 прочности за цель.",14),
            new Invocation("Костяной круг","12 урона в радиусе 5 м и оглушение на 1 с.",13),
            new Invocation("Сдвиг времени","−5 с до готовности способностей рук.",22),
            new Invocation("Звёздное железо","16 урона в зоне и защита на 3 с.",14),
            new Invocation("Вихрь","10 урона в зоне и скорость +45% на 3 с.",12)
        };
        public Relic[] worn=new Relic[6];
        public List<Relic> bag=new List<Relic>();
        public bool custom;
        public float[] cooldown=new float[3];
        public ArmourBook(){for(int i=0;i<6;i++) worn[i]=new Relic(0,i);}
        // Zero represents the original character. Six decimal digits identify
        // worn cultures without disclosing inventory contents over LAN.
        internal int OutfitCode()
        {
            if(!custom) return 0;
            int value=0;
            foreach(var item in worn) value=value*10+item.culture;
            return value+1;
        }
        internal static ArmourBook Decode(int value)
        {
            var book=new ArmourBook();
            if(value<1 || value>1000000) return book;
            book.custom=true;value--;
            for(int i=5;i>=0;i--) {book.worn[i].culture=value%10;value/=10;}
            return book;
        }
        internal static int CultureAt(int seed)
        {
            uint x=unchecked((uint)seed*2654435761u);
            x^=x>>16;
            if(x%100==0) return 8;
            int index=(int)(x%9);
            return index==8?9:index;
        }
        internal static ArmourBook Read(ArmourBook data)
        {
            if(data?.worn==null || data.worn.Length!=6) return new ArmourBook();
            for(int i=0;i<6;i++) if(data.worn[i]==null || !data.worn[i].Valid || data.worn[i].slot!=i) data.worn[i]=new Relic(0,i);
            if(data.bag==null) data.bag=new List<Relic>();
            data.bag.RemoveAll(x=>x==null || !x.Valid);
            if(data.cooldown==null || data.cooldown.Length!=3) data.cooldown=new float[3];
            return data;
        }
        internal bool Wear(Relic next,bool present,int health,bool broken)
        {
            int index=bag.IndexOf(next);
            if(index<0 || !next.Valid) return false;
            var old=worn[next.slot];
            if(present)
            {
                old.condition=Math.Max(1,Math.Min(100,health));old.broken=broken;
                bag[index]=old;
            }
            else bag.RemoveAt(index);
            worn[next.slot]=next;
            custom=true;
            return true;
        }
        // Developer-only outfit switch. Reuse an owned part before issuing a
        // missing one. Never put a severed piece back into the inventory.
        internal void DevSet(int index,bool[] present,int[] health,bool[] broken)
        {
            if(index< -1 || index>=Sets.Length) throw new ArgumentOutOfRangeException(nameof(index));
            int culture=Math.Max(0,index);
            for(int slot=0;slot<worn.Length;slot++)
            {
                bool attached=slot==5 || present[slot];
                var old=worn[slot];
                if(attached)
                {
                    old.condition=slot==5?100:Math.Max(1,Math.Min(100,health[slot]));
                    old.broken=slot<5 && broken[slot];
                    if(old.culture==culture) continue;
                }
                var item=bag.Find(r=>r.slot==slot && r.culture==culture);
                if(item==null) { item=new Relic(culture,slot);bag.Add(item); }
                Wear(item,attached,old.condition,old.broken);
            }
            custom=index>=0;
            Array.Clear(cooldown,0,cooldown.Length);
        }
        internal static string Passive(Relic part)
        {
            var set=part.Set;
            if(part.slot==0) return "Источник магии · "+set.school;
            if(part.slot<=2) return $"Темп +{set.speed}%   Сила +{set.impact}%";
            if(part.slot<5) return $"Шаг +{set.walk}%   Бег +{set.run}%   Уст. +{set.footing}%";
            return $"Защита +{set.armour}%   Сила +{set.force}%   Уст. +{set.balance}%";
        }
    }
}
