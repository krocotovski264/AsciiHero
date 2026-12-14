using System;

namespace AsciiHero
{
    internal enum Restraint { None, Stun, Dread, Gravity, Roots, Mud, Steam }

    // Lives on the victim, not on the caster. No references to the original
    // scene, player or equipment. Only the area owner advances the damage clock.
    [Serializable] internal struct SpellAffliction
    {
        public Restraint kind;
        public float hold, chill, burn, next;
        internal bool Held => hold>0;
        internal bool Active => Held || chill>0 || burn>0;
        internal float Speed => Held?0:chill>0?.65f:1;

        internal void Apply(Spell spell,SpellLink link,bool boss=false)
        {
            var area=SpellArea.For(spell,link);
            if(area.shape==SpellShape.Self) return;
            bool torrent=link==SpellLink.Torrent;
            bool single=link==SpellLink.Single;
            if(torrent || link==SpellLink.Ember || single && spell==Spell.Fire)
            {
                if(burn<=0) next=1;
                // Refresh the duration without postponing a pending tick.
                burn=Math.Max(burn,link==SpellLink.Ember?1.5f:3);
                chill=0;
            }
            else if(link==SpellLink.Steam || link==SpellLink.Mud || spell==Spell.Water)
            {
                burn=next=0;
                if(single || link==SpellLink.Wisp) chill=Math.Max(chill,boss?1.5f:3);
            }
            float duration=area.stun*(boss?.3f:1);
            if(duration<=0 || duration<hold) return;
            hold=duration;
            kind=link==SpellLink.Mud?Restraint.Mud:link==SpellLink.Steam?Restraint.Steam:
                single && spell==Spell.Dread?Restraint.Dread:
                single && spell==Spell.Gravity?Restraint.Gravity:
                single && (spell==Spell.Snare || spell==Spell.Vines)?Restraint.Roots:Restraint.Stun;
        }

        internal int Tick(float dt)
        {
            if(dt<=0) return 0;
            hold=hold<=dt+.0001f?0:hold-dt;
            if(hold==0) kind=Restraint.None;
            chill=chill<=dt+.0001f?0:chill-dt;
            if(burn<=0) return 0;
            next-=Math.Min(burn,dt);
            int damage=0;
            while(next<=.0001f) { next+=1;damage+=2; }
            burn=Math.Max(0,burn-dt);
            if(burn<.0001f) burn=next=0;
            return damage;
        }

        // A single positive JSON integer per story actor. 25 ms units retain
        // the phase of a pending tick when ownership of a room changes.
        static int Units(float t)=>t<=0?0:Math.Max(1,(int)Math.Round(t*40));
        internal int Encode()=>!Active?0:(int)kind | Units(hold)<<3 | Units(chill)<<10 |
            Units(burn)<<17 | Units(next)<<24;
        internal static SpellAffliction Decode(int bits)
        {
            if(bits<=0 || (bits&7)>(int)Restraint.Steam) return default;
            var a=new SpellAffliction { kind=(Restraint)(bits&7),hold=((bits>>3)&127)*.025f,
                chill=((bits>>10)&127)*.025f,burn=((bits>>17)&127)*.025f,next=((bits>>24)&63)*.025f };
            if(a.hold>3 || a.chill>3 || a.burn>3 || a.next>1 ||
                a.Held!=(a.kind!=Restraint.None) || (a.burn>0)!=(a.next>0)) return default;
            return a;
        }
    }
}
