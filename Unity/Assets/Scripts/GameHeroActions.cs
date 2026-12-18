using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        struct Intent
        {
            internal HeroInput kind;
            internal AttackDirection direction;
            internal Vector3 dodge;
            internal int slot;
            internal Relic item;
            internal SpellCast shot;
            internal Location room;
            internal MotionActor actor;
            internal int epoch;
        }
        CommandBuffer<Intent> commands;
        Intent casting;
        bool emitAfterPose;

        void Queue(Intent input,int priority)
        {
            if(!world || player==null || hp<=0 || player.Staggered) return;
            input.room=loc; input.actor=player; input.epoch=player.actionEpoch;
            commands.Push(input,priority);
        }
        void ReleaseSkill(SpellCast shot)
        {
            var intent=new Intent { kind=HeroInput.Cast,slot=aimSlot,item=aimingItem,shot=shot };
            if(Preparing && casting.item==aimingItem && casting.slot==aimSlot)
            {
                casting.shot=shot;
                player.cast.requested=true;
            }
            else Queue(intent,HeroTiming.Priority(HeroTiming.Style(shot.magic)));
        }

        bool Preparing => player!=null && player.cast.stage!=CastStage.None && !player.cast.requested;
        bool Charging(int slot) => player!=null && player.cast.stage!=CastStage.None &&
            !player.cast.emitted && casting.slot==slot;
        bool SameHero(Intent i) => i.actor==player && i.room==loc && i.epoch==player.actionEpoch;
        bool ValidCast(Intent i) => SameHero(i) && SkillReady(i.slot) && kit.worn[i.slot]==i.item &&
            i.item.Magic==i.shot.magic;

        void CancelCast(float fade=.18f)
        {
            emitAfterPose=false;
            if(player!=null && player.cast.stage!=CastStage.None)
            {
                player.BlendAction(fade,player.cast.Locked);
                player.cast=default;
            }
            casting=default;
        }
        void ResetCommands()
        {
            commands=default;
            StopAim();
            CancelCast();
        }
        bool CanChain(int rank,bool dodge=false)
        {
            if(player.Staggered || dashT<.22f || player.IdleBusy && campaignMount==null) return false;
            if(player.Attacking && !HeroTiming.Allows(player.AttackPhase,1,rank)) return false;
            var c=player.cast;
            return c.stage==CastStage.None || c.Progress>=HeroTiming.Cancel ||
                c.Progress<HeroTiming.Contact && (dodge || rank>HeroTiming.Priority(c.style));
        }
        void Prepare(Intent i,bool tap)
        {
            player.BreakAttack(.10f);
            player.PokeIdle();
            casting=i;
            player.cast.Begin(i.shot.magic);
            if(player.cast.Locked) player.BlendAction(.10f,true);
            player.cast.requested=tap;
            player.Signal(HeroMarker.Spell_VFX_Charge);
        }
        void Dispatch(Intent i)
        {
            if(!SameHero(i)) return;
            switch(i.kind)
            {
                case HeroInput.Attack:
                    if(!RideSettled) return;
                    CancelCast(.12f);
                    if(player.StartAttack(i.direction)) StoryFight();
                    break;
                case HeroInput.Cast:
                    if(!ValidCast(i)) return;
                    CancelCast(.10f);
                    Prepare(i,true);
                    break;
                case HeroInput.Dodge:
                    if(dashCd>0 || campaignMount!=null || !(limbs[3] || limbs[4])) return;
                    StopAim();
                    CancelCast(.08f);
                    player.BreakAttack(.08f);
                    BeginDash(i.dodge);
                    break;
            }
        }

        void AdvanceActions(float dt,ref Vector2? dir,ref float magnitude,ref Vector2? face)
        {
            bool unavailable=hp<=0 || IsFishing || StoryLock() || HeroGrabbed || ratMaze!=null && ratMaze.drop>0;
            if(unavailable || invOpen || menuFromWorld || QuestLocksControls || player.Staggered)
                ResetCommands();
            else
            {
                if(player.cast.stage!=CastStage.None && (!SameHero(casting) ||
                    !player.cast.emitted && (!ValidCast(casting) || Preparing && aimPointer==null))) CancelCast();
                if(commands.priority>0 && commands.Take(CanChain(commands.priority,commands.Value.kind==HeroInput.Dodge),player.WaitForRecovery(dt),out var input))
                    Dispatch(input);
                else if(aimPointer!=null && CanAim(aimSlot))
                {
                    var shot=AimedSpell();
                    if(Preparing) casting.shot=shot;
                    else if(commands.priority==0 && CanChain(HeroTiming.Priority(HeroTiming.Style(shot.magic))))
                    {
                        CancelCast(.10f);
                        Prepare(new Intent {slot=aimSlot,item=aimingItem,shot=shot,actor=player,
                            epoch=player.actionEpoch,room=loc},false);
                    }
                }
                else if(commands.priority==0 && InputHub.Key("AttackHeld") && CanChain(1) && RideSettled)
                    DoAttack();
            }
            ref var cast=ref player.cast;
            if(cast.stage!=CastStage.None)
            {
                player.PokeIdle();
                float before=cast.Progress;
                emitAfterPose=cast.Tick(dt);
                if(before<HeroTiming.Cancel && cast.Progress>=HeroTiming.Cancel) player.Signal(HeroMarker.CancelWindow_Open);
                var shot=casting.shot;
                if((shot.area.shape==SpellShape.Sector || shot.area.shape==SpellShape.Target) && cast.Progress<HeroTiming.Cancel)
                {
                    var aim=shot.area.shape==SpellShape.Target ? new Vector2(shot.centre.x-pos.x,shot.centre.z-pos.z) : shot.dir;
                    if(aim.sqrMagnitude>.0001f)
                    {
                        player.aimDirection=aim.normalized;
                        face=new Vector2(pos.x,pos.z)+player.aimDirection*3;
                    }
                }
                else if(cast.stage!=CastStage.Release) player.aimDirection=Vector2.zero;
                if(cast.style==Gesture.Channel_Beam && cast.Progress<HeroTiming.Cancel)
                {
                    magnitude=Mathf.Min(magnitude,.82f);
                    player.speedCap=Mathf.Min(player.speedCap,.9f);
                }
                if(cast.stage==CastStage.Release && cast.style==Gesture.Projectile_2H && campaignMount==null)
                {
                    float Kick(float t)=>Mathf.SmoothStep(0,.19f,Mathf.InverseLerp(.25f,.62f,t));
                    var axis=player.aimDirection;
                    if(axis==Vector2.zero) axis=new Vector2(Mathf.Sin(player.heading),Mathf.Cos(player.heading));
                    player.Recoil(axis*(Kick(before)-Kick(cast.Progress)));
                }
            }
            if(cast.stage!=CastStage.None || unavailable || player.Staggered || dashT<.22f) player.guardHeld=false;
            if(cast.Locked || player.Staggered || hp<=0)
            {
                dir=null; magnitude=0; player.PlantAt(pos);
                if(hp<=0 || player.Staggered) face=null;
            }
        }

        // Run after arm IK and the rider layer. Combat earlier this frame can still interrupt the release.
        void ReleaseAfterPose()
        {
            if(!emitAfterPose) return;
            emitAfterPose=false;
            if(!world || player==null || player.Staggered || player.cast.stage!=CastStage.Release || !ValidCast(casting))
            { CancelCast(); return; }
            var original=casting.shot;
            var offset=original.dir;
            if(original.area.shape==SpellShape.Target)
            {
                offset=new Vector2(original.centre.x-pos.x,original.centre.z-pos.z);
                if(offset.magnitude>original.area.reach+.025f) { MagicCaption("Цель вне досягаемости",Ash); return; }
            }
            var shot=MakeCast(pos,original.magic,original.link,offset);
            if(!shot.valid) { MagicCaption("Путь перекрыт",Ash); return; }
            shot.release=player.Palm();
            player.Signal(HeroMarker.Spell_Release);
            Cast(casting.slot,shot);
        }

        float GroundAt(Vector3 point) => world && loc!=null ? Grounded(new Vector2(point.x,point.z)).y : 0;
    }
}
