using System;

namespace AsciiHero
{
    internal enum Gesture { Projectile_1H, Projectile_2H, Channel_Beam, AoE_Ground, Self_Buff, Summon_Ritual }
    internal enum CastStage { None, Start, Loop, Release }
    internal enum HeroInput { None, Attack, Cast, Dodge }

    // All times are seconds of simulation, including on the frame that crosses a marker.
    internal static class HeroTiming
    {
        internal const float Contact=.25f, Cancel=.65f, Buffer=.20f;
        internal static bool Active(float u) => u>=Contact && u<Cancel;
        internal static bool Allows(float u,int priority,int request) =>
            request==3 || u>=Cancel || u<Contact && (request>priority || request==2 && priority==2);
        internal static float Capture(float u,float start,float end,float duration) =>
            u<Contact ? start*u/Contact : u<Cancel ? start+(end-start)*(u-Contact)/(Cancel-Contact)
                : end+(duration-end)*(u-Cancel)/(1-Cancel);

        internal static Gesture Style(Spell magic)
        {
            switch(magic)
            {
                case Spell.Fire: case Spell.Shock: case Spell.Wind: case Spell.Ambush:
                case Spell.Focus: case Spell.Hunt: case Spell.Judgement: return Gesture.Projectile_1H;
                case Spell.Water: case Spell.Bash: case Spell.Roar: case Spell.Tempest:
                case Spell.Gravity: return Gesture.Projectile_2H;
                case Spell.Ward: case Spell.Harvest: case Spell.Drain: case Spell.Time: return Gesture.Channel_Beam;
                case Spell.Thorns: case Spell.Bone: case Spell.Stone: case Spell.Star:
                case Spell.Dread: return Gesture.AoE_Ground;
                case Spell.Life: case Spell.Iron: case Spell.Haste: case Spell.Fury:
                case Spell.Frenzy: return Gesture.Self_Buff;
                case Spell.Snare: case Spell.Vines: case Spell.Prayer: case Spell.Veil: return Gesture.Summon_Ritual;
                default: throw new ArgumentOutOfRangeException(nameof(magic));
            }
        }
        internal static int Priority(Gesture style) =>
            style==Gesture.Projectile_2H || style==Gesture.AoE_Ground ? 2 : 1;
    }

    internal struct CommandBuffer<T>
    {
        internal int priority;
        T value;
        internal T Value => value;
        float remaining;
        internal void Push(T input,int rank)
        {
            if(rank<priority) return;
            priority=rank; value=input; remaining=HeroTiming.Buffer;
        }
        internal bool Take(bool allowed,float dt,out T result)
        {
            result=default;
            if(priority==0) return false;
            // Check the previous tick's window before ageing the command again.
            if(allowed) { result=value; this=default; return true; }
            remaining-=dt;
            if(remaining<-.00001f) this=default;
            return false;
        }
    }

    internal struct CastClock
    {
        internal Gesture style;
        internal CastStage stage;
        internal float time, start, hold, release, loopExit;
        internal bool requested, emitted;
        internal float Progress => stage==CastStage.Release ? time/release : 0;
        internal bool Locked => HeroTiming.Priority(style)==2 && stage!=CastStage.None && Progress<HeroTiming.Cancel;

        internal void Begin(Spell spell)
        {
            this=default;
            style=HeroTiming.Style(spell);
            stage=CastStage.Start;
            bool heavy=HeroTiming.Priority(style)==2;
            float speed=spell==Spell.Shock || spell==Spell.Haste || spell==Spell.Frenzy ? 1.22f :
                spell==Spell.Stone || spell==Spell.Gravity || spell==Spell.Prayer ? .86f : 1f;
            start=(heavy?.28f:style==Gesture.Summon_Ritual?.32f:.17f)/speed;
            hold=(style==Gesture.Channel_Beam?.24f:style==Gesture.Summon_Ritual?.17f:.09f)/speed;
            release=(heavy?.61f:style==Gesture.Channel_Beam?.55f:.41f)/speed;
        }

        // A tap still plays the preparation. A held finger may stay in Loop indefinitely.
        internal bool Tick(float dt)
        {
            if(stage==CastStage.None) return false;
            time+=dt;
            if(stage==CastStage.Start && time>=start) { time-=start; stage=CastStage.Loop; }
            if(stage==CastStage.Loop && requested && time>=hold)
            {
                loopExit=Math.Max(hold,time-dt);
                time-=loopExit;
                stage=CastStage.Release;
            }
            if(stage!=CastStage.Release) return false;
            bool fire=!emitted && Progress>=HeroTiming.Contact;
            emitted|=fire;
            if(time>=release) stage=CastStage.None;
            return fire;
        }
    }
}
