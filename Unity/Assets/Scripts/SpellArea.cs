using System;

namespace AsciiHero
{
    internal enum SpellShape { Self, Ring, Sector, Target }
    internal enum SpellLink { Single, Steam, Torrent, Mud, Ember, Wisp }

    // One profile for the aiming guide, hit test, effects and LAN simulation.
    // The target offset is measured in world X/Z metres from the caster.
    internal readonly struct SpellArea
    {
        internal readonly SpellShape shape;
        internal readonly float radius, reach, arc, stun;
        internal readonly int damage, drain;
        readonly float threshold;
        SpellArea(SpellShape shape,float radius,int damage=0,float stun=0,float reach=0,float arc=360,int drain=0)
        {
            this.shape=shape;this.radius=radius;this.damage=damage;this.stun=stun;
            this.reach=reach;this.arc=arc;this.drain=drain;
            threshold=(float)Math.Cos(arc*Math.PI/360);
        }

        internal string Hint => shape==SpellShape.Self ? "На себя" :
            shape==SpellShape.Target ? $"Дальность {reach} м · радиус {radius} м" :
            shape==SpellShape.Sector ? $"Сектор {arc}° · {radius} м" : $"Вокруг героя · {radius} м";

        // dx,dz are relative to the centre. ux,uz are a unit direction.
        internal bool Covers(float dx,float dz,float ux,float uz)
        {
            float d2=dx*dx+dz*dz;
            if(shape==SpellShape.Self || d2>radius*radius) return false;
            return shape!=SpellShape.Sector || dx*ux+dz*uz+1e-5f>=threshold*Math.Sqrt(d2);
        }

        internal static SpellArea For(Spell s,SpellLink link=SpellLink.Single)
        {
            const SpellShape cone=SpellShape.Sector, ground=SpellShape.Target, ring=SpellShape.Ring;
            if(link==SpellLink.Torrent && (s==Spell.Fire || s==Spell.Wind || s==Spell.Tempest))
                return new SpellArea(cone,5,20,1,arc:90);
            if(link==SpellLink.Steam && (s==Spell.Fire || s==Spell.Water))
                return new SpellArea(cone,4,s==Spell.Fire?9:4,.6f,arc:120);
            if(link==SpellLink.Mud && (s==Spell.Stone || s==Spell.Water))
                return new SpellArea(ground,3,8,2,4);
            if(link==SpellLink.Ember || link==SpellLink.Wisp)
                return new SpellArea(ring,4,link==SpellLink.Ember?8:5);
            switch(s)
            {
                case Spell.Dread: return new SpellArea(ring,4,0,2);
                case Spell.Shock: return new SpellArea(cone,4,12,1,arc:100);
                case Spell.Fire: return new SpellArea(cone,4,18,arc:90);
                case Spell.Wind: return new SpellArea(cone,4,8,arc:75);
                case Spell.Gravity: return new SpellArea(ground,3,0,2.5f,5);
                case Spell.Judgement: return new SpellArea(ground,2.5f,15,0,4);
                case Spell.Water: return new SpellArea(cone,4,9,arc:120);
                case Spell.Snare: return new SpellArea(ground,2,0,3,5);
                case Spell.Roar: return new SpellArea(ring,5,6,2);
                case Spell.Stone: return new SpellArea(ground,3,16,1,4);
                case Spell.Bash: return new SpellArea(cone,2.5f,20,arc:110);
                case Spell.Vines: return new SpellArea(ground,2,8,2,4);
                case Spell.Thorns: return new SpellArea(ring,4,14);
                case Spell.Harvest: return new SpellArea(ring,4,10,drain:7);
                case Spell.Drain: return new SpellArea(cone,4,13,arc:65,drain:5);
                case Spell.Bone: return new SpellArea(ring,5,12,1);
                case Spell.Star: return new SpellArea(ground,2.5f,16,0,5);
                case Spell.Tempest: return new SpellArea(ground,3,10,0,5);
                default: return new SpellArea(SpellShape.Self,.8f);
            }
        }
    }
}
