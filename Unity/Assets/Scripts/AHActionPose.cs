using System;
using UnityEngine;

namespace AsciiHero
{
    public enum HeroMarker { Footstep_L, Footstep_R, Hitbox_Start, Hitbox_End, Spell_VFX_Charge, Spell_Release, CancelWindow_Open }

    public partial class MotionActor
    {
        public event Action<HeroMarker> AnimationEvent;
        internal void Signal(HeroMarker marker) => AnimationEvent?.Invoke(marker);
        internal Func<Vector3,float> floorHeight;
        internal bool heroActions;
        internal int actionEpoch;
        internal CastClock cast;
        internal Vector2 aimDirection;
        internal float AttackPhase => Attacking ? atkT/atkDur : 1;
        bool Timed => heroActions && Attacking;
        internal float WaitForRecovery(float dt)
        {
            // Only the fraction up to the boundary counts on a frame spanning the window.
            if(Timed && AttackPhase<HeroTiming.Cancel)
                return Mathf.Min(dt,(HeroTiming.Cancel*atkDur-atkT)/Mathf.Max(.01f,attackSpeed*gearAttack));
            if(cast.stage==CastStage.Release && cast.Progress<HeroTiming.Cancel)
                return Mathf.Min(dt,HeroTiming.Cancel*cast.release-cast.time);
            return dt;
        }
        float SampleTime(float seconds) => heroActions ?
            HeroTiming.Capture(Mathf.Clamp01(seconds/atkDur),Clip.cut0,Clip.cut1,atkDur) : seconds;
        float hitAge=10,airTime,landingAge=10,impact,brake,turnStep,prevSpeed;
        bool heavyHit,dead,falling;
        Vector3 pushDirection,dodgeLocal;
        Vector2 strideAxis=Vector2.up;
        float aimYaw;
        internal bool Casting => cast.stage!=CastStage.None;
        internal bool Staggered => dead || heavyHit && hitAge<.38f;
        internal bool Airborne => falling || leapT>=.08f && leapT<.33f;
        internal void PlantAt(Vector3 p)
        {
            S.x=p.x; S.z=p.z; S.ax=S.az=S.vx=S.vz=0;
        }
        internal void Recoil(Vector2 delta) { atkDrift+=delta; }
        internal void BreakAttack(float fade)
        {
            if(!Attacking) return;
            if(Cutting) Signal(HeroMarker.Hitbox_End);
            BlendAction(fade,wWalk<.4f);
            atkType=0; atkQueued=atkHeld=false; atkDrift=Vector2.zero; fromBase=-1;
            trail.Clear(); spinYaw=0;
        }

        // Snapshot the actual solved pose, including wrists. Inertial() runs before weapon IK.
        Quaternion[] previousPose;
        Vector3 previousRoot;
        float fadeLeft,fadeDuration;
        bool fadeLegs;
        internal void BlendAction(float duration,bool full)
        {
            BoneFlags();
            if(previousPose==null) previousPose=new Quaternion[map.Length];
            for(int k=0;k<map.Length;k++)
                if(map[k]>=0) previousPose[k]=H.bones[map[k]].localRotation;
            previousRoot=H.root.localPosition;
            fadeLeft=fadeDuration=duration;
            fadeLegs=full;
        }
        void BlendSolved(float dt)
        {
            if(fadeLeft<=0) return;
            fadeLeft=Mathf.Max(0,fadeLeft-dt);
            float w=Sm(fadeLeft/fadeDuration);
            for(int k=0;k<map.Length;k++)
            {
                if(map[k]<0 || !fadeLegs && boneLower[k]) continue;
                var b=H.bones[map[k]];
                b.localRotation=Quaternion.Slerp(b.localRotation,previousPose[k],w);
            }
            if(fadeLegs) H.root.localPosition=Vector3.Lerp(H.root.localPosition,previousRoot,w);
        }
        void ResetActions()
        {
            if(Cutting) Signal(HeroMarker.Hitbox_End);
            ++actionEpoch; cast=default; aimDirection=Vector2.zero;
            hitAge=landingAge=10; leapT=-1;
            dead=falling=heavyHit=guardHeld=atkHeld=false;
            strideAxis=Vector2.up; aimYaw=0;
            guard=airTime=impact=fadeLeft=prevSpeed=brake=turnStep=spinYaw=0;
            trail.Clear();
            foreach(var f in feet) { f.locked=false; f.rel=f.floor=0; f.normal=Vector3.up; }
        }
        internal void React(Vector3 away,bool heavy,bool killed)
        {
            if(dead || Staggered && !heavy && !killed) return;
            away.y=0;
            pushDirection=ch.go.transform.InverseTransformDirection(away.normalized);
            if(pushDirection.sqrMagnitude<.01f) pushDirection=Vector3.back;
            hitAge=0; heavyHit=heavy || killed; dead=killed;
            if(!heavyHit) return;
            BreakAttack(.065f);
            BlendAction(.065f,true);
            cast=default; leapT=-1; guardHeld=atkHeld=false; guard=0;
            atkDrift=Mounted || killed ? Vector2.zero : new Vector2(away.x,away.z).normalized*.115f;
            idleA=null; idleW=0; PokeIdle();
        }
        internal void Fall(float elapsed) { falling=true; airTime=elapsed; }
        internal void Land(float velocity)
        {
            falling=false; landingAge=0; impact=Mathf.InverseLerp(1.5f,8,velocity);
        }
        internal void StartLeap(Vector3 dir)
        {
            BlendAction(.08f,true);
            dodgeLocal=ch.go.transform.InverseTransformDirection(dir);
            leapT=0;
        }
        internal Vector3? Palm()
        {
            Vector3 Socket(string side)
            {
                var wrist=H.Bone("wrist."+side);
                return wrist.position+(wrist.position-H.Bone("lowerarm01."+side).position).normalized*.075f;
            }
            if(!limbs[1] && !limbs[2]) return null;
            if(!limbs[2]) return Socket("L");
            if(!limbs[1] || cast.style==Gesture.Projectile_1H) return Socket("R");
            return (Socket("R")+Socket("L"))*.5f;
        }

        void MagicPose(Transform root,float dt)
        {
            var p=GesturePose.Sample(cast);
            float w=p.weight;
            bool mirror=!limbs[2] && limbs[1];
            float yaw=aimDirection.sqrMagnitude<.001f ? 0 : Wrap(Mathf.Atan2(aimDirection.x,aimDirection.y)-heading);
            aimYaw=Mathf.Lerp(aimYaw,Mathf.Clamp(yaw,-1.24f,1.24f),1-Mathf.Exp(-dt/.08f));
            yaw=aimYaw;
            float twist=mirror?-p.twist:p.twist;
            Rot("spine05",Vector3.up,(twist+yaw*.62f)*.44f*w);
            Rot("spine03",Vector3.up,(twist+yaw*.62f)*.56f*w);
            Rot("head",Vector3.up,(yaw*.38f-twist*.85f)*w);
            Rot("spine05",root.right,p.pitch*.46f*w);
            Rot("spine03",root.right,p.pitch*.54f*w);
            Rot("neck01",root.right,-p.pitch*.74f*w);
            if(!Mounted) H.root.position-=Vector3.up*(p.sink*w);
            var centre=H.Bone("spine01").position;
            var l=H.Bone("upperarm01.L"); var r=H.Bone("upperarm01.R");
            if(limbs[1] && limbs[2]) centre=(l.position+r.position)*.5f;
            else if(limbs[1]) centre=l.position+root.right*.18f;
            else if(limbs[2]) centre=r.position-root.right*.18f;
            var orient=Quaternion.AngleAxis(yaw*Mathf.Rad2Deg,Vector3.up)*root.rotation;
            float scale=H.height*ch.model.lossyScale.y/1.8f;
            if(limbs[2]) ArmIK("R",centre+orient*p.right*scale,w,true);
            if(limbs[1])
            {
                var left=mirror ? V(-p.right.x,p.right.y,p.right.z) : p.left;
                ArmIK("L",centre+orient*left*scale,w,true);
            }
            if(UsesSword && HasAttackHand)
                BladeW(orient*V(SwordInLeft?-.62f:.62f,-.24f,.75f),w);
        }

        void ActionPose(float dt)
        {
            if(!heroActions) return;
            var root=ch.go.transform;
            hitAge+=dt; landingAge+=dt;
            if(Casting) MagicPose(root,dt);
            else aimYaw=0;
            // Preserve stride phase while aiming. Rotate the swing around each hip,
            // leaving the support foot at its own side of the pelvis.
            Vector3 velocity=root.InverseTransformDirection(Velocity);
            Vector2 travel=loopMode && velocity.sqrMagnitude>.01f ?
                new Vector2(velocity.x,velocity.z).normalized : Vector2.up;
            strideAxis=Vector2.Lerp(strideAxis,travel,1-Mathf.Exp(-dt/.095f));
            if(!Mounted && !dead && Legs==2 && cutW<.01f)
            {
                float speedNow=Velocity.magnitude;
                if(prevSpeed>1.45f && prevSpeed-speedNow>dt*4) brake=1;
                prevSpeed=speedNow; brake=Mathf.MoveTowards(brake,0,dt/.32f);
                float yaw=Mathf.Clamp(S.w*.14f,-1,1);
                if(!loopMode)
                {
                    Rot("spine03",root.forward,-yaw*.15f*wRun);
                    Rot("spine05",root.right,.013f*Mathf.Sin(Time.time*1.7f)*(1-wWalk)*(1-ovW));
                }
                turnStep=Mathf.Lerp(turnStep,yaw*(1-wWalk),1-Mathf.Exp(-dt/.09f));
                float load=brake*(1-ovW);
                Rot("spine05",root.right,-.13f*load);
                H.root.position-=Vector3.up*(.045f*load);
                if(leapT>=0)
                {
                    float w=Sm(leapT/.08f)*Sm((.45f-leapT)/.17f);
                    Rot("spine05",root.forward,-dodgeLocal.x*.45f*w);
                    Rot("spine03",root.right,dodgeLocal.z*.29f*w);
                    Rot("spine03",Vector3.up,dodgeLocal.x*.30f*w);
                }
                if(falling)
                {
                    float w=Sm(airTime/.1f);
                    Rot("upperarm01.R",root.forward,.88f*w);
                    Rot("upperarm01.L",root.forward,-.88f*w);
                    Rot("upperleg01.R",root.right,-.45f*w);
                    Rot("lowerleg01.R",root.right,.66f*w);
                    Rot("spine03",root.right,(.22f+.06f*Mathf.Sin(airTime*11))*w);
                }
                float compression=Sm(landingAge/.085f)*Sm(1-(landingAge-.085f)/(.16f+.24f*impact));
                H.root.position-=Vector3.up*((.045f+.17f*impact)*compression);
                Rot("spine05",root.right,(.09f+.39f*impact)*compression);
            }
            float length=heavyHit?.54f:.24f;
            if(dead || hitAge<length)
            {
                float w=Sm(hitAge/.065f)*Sm((length-hitAge)/(length-.075f));
                float force=(heavyHit?.48f:.18f)*w;
                Rot("spine05",root.right,force*pushDirection.z);
                Rot("spine03",root.forward,-force*pushDirection.x);
                Rot("head",root.right,-force*.58f*pushDirection.z);
                if(heavyHit && !Mounted) H.root.position-=Vector3.up*.105f*w;
                if(dead)
                {
                    float fall=Sm((hitAge-.07f)/.64f);
                    H.root.position-=Vector3.up*(.78f*fall);
                    H.root.rotation=Quaternion.AngleAxis(fall*82,root.right*pushDirection.z-root.forward*pushDirection.x)*H.root.rotation;
                    Rot("spine03",root.right,.31f*fall);
                }
            }
            BlendSolved(dt);
        }
    }
}
