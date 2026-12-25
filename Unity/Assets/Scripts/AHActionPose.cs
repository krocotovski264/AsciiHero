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
            float w=MotionTracks.Ease(fadeLeft/fadeDuration);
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
            flourishTime=flourishWeight=flourishSample=flourishRoll=pivotYaw=pivotStep=0;
            ++actionEpoch; cast=default; aimDirection=Vector2.zero;
            hitAge=landingAge=10; leapT=-1;
            dead=falling=heavyHit=guardHeld=atkHeld=false;
            strideAxis=Vector2.up; aimYaw=0;
            guard=airTime=impact=fadeLeft=prevSpeed=brake=turnStep=spinYaw=0;
            trail.Clear();
            ResetSupport();
            ClearExpression(); turnPhase=0;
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
            float pole=CastCapture(ref p);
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
            if(limbs[2]) ArmIK("R",centre+orient*p.right*scale,w,true,CastPole(false,orient,pole));
            if(limbs[1])
            {
                var left=mirror ? V(-p.right.x,p.right.y,p.right.z) : p.left;
                ArmIK("L",centre+orient*left*scale,w,true,CastPole(true,orient,mirror?0:pole));
            }
            if(UsesSword && HasAttackHand)
                BladeW(orient*V(SwordInLeft?-.62f:.62f,-.24f,.75f),w);
        }

        internal float flourishTime;
        float flourishWeight, flourishSample, flourishRoll;
        internal bool Flourishing => flourishTime>0;
        internal bool CanFlourish => HasAttackHand && ch.weapon!=null && !falling && !dead;

        internal void SetFlourish(float time)
        {
            bool before=Flourishing && Defence.Contact(flourishTime);
            bool after=time>0 && Defence.Contact(time);
            if(after && !before) atkHits.Clear();
            if(heroActions && before!=after) Signal(after?HeroMarker.Hitbox_Start:HeroMarker.Hitbox_End);
            if(time>0)
            {
                if(!Flourishing) flourishRoll=nextWhirlTrail=0;
                flourishSample=time;
            }
            flourishTime=time;
        }

        // Meshy Swift 01a29b5d-a7e0-759b-9ca6-69bb65547b2e, shoulder space.
        // Retime the active portion over 5 s, without the planted feet or root drift.
        // Each 100 ms key holds torso (yaw, bank, pitch in mrad), sword wrist,
        // elbow and off-hand offsets (mm). Interpolate without wrapping the take.
        static readonly Vector3[] sabreTake={
            V(78,-18,-9), V(-178,-133,275), V(-11,-201,99), V(-42,-401,148),
            V(32,-41,-2), V(-208,-76,278), V(-41,-186,120), V(-37,-387,168),
            V(-32,-68,4), V(-228,-29,279), V(-67,-169,135), V(-29,-372,188),
            V(-117,-93,5), V(-236,4,280), V(-87,-154,143), V(-17,-356,207),
            V(-219,-112,2), V(-231,24,285), V(-98,-146,145), V(1,-337,227),
            V(-351,-114,-5), V(-208,24,296), V(-94,-150,144), V(31,-310,247),
            V(-493,-91,-10), V(-166,2,310), V(-74,-165,138), V(72,-274,257),
            V(-592,-60,-7), V(-121,-19,323), V(-54,-177,133), V(109,-243,251),
            V(-639,-40,0), V(-96,-19,332), V(-49,-177,134), V(132,-228,236),
            V(-652,-30,8), V(-92,-9,336), V(-55,-171,139), V(145,-223,223),
            V(-654,-27,16), V(-99,2,339), V(-65,-163,143), V(154,-221,215),
            V(-650,-26,22), V(-110,11,339), V(-75,-156,146), V(160,-221,209),
            V(-645,-27,29), V(-122,19,339), V(-85,-150,147), V(165,-221,205),
            V(-635,-31,34), V(-137,25,337), V(-95,-144,147), V(168,-221,204),
            V(-624,-36,40), V(-153,32,334), V(-104,-139,147), V(170,-221,204),
            V(-607,-43,46), V(-171,37,329), V(-113,-134,146), V(171,-220,205),
            V(-585,-53,49), V(-186,41,322), V(-118,-132,144), V(169,-217,209),
            V(-559,-61,46), V(-185,41,317), V(-115,-135,143), V(164,-207,215),
            V(-539,-62,33), V(-155,35,317), V(-101,-146,143), V(154,-190,223),
            V(-540,-53,14), V(-101,21,318), V(-81,-161,139), V(141,-168,232),
            V(-566,-44,2), V(-63,9,316), V(-72,-171,133), V(128,-156,246),
            V(-596,-42,1), V(-73,9,321), V(-81,-167,133), V(123,-163,259),
            V(-612,-41,10), V(-119,19,332), V(-96,-151,141), V(133,-173,256),
            V(-613,-32,18), V(-163,29,337), V(-100,-137,152), V(149,-174,243),
            V(-602,-14,15), V(-171,26,344), V(-85,-135,162), V(158,-169,236),
            V(-584,1,2), V(-138,8,354), V(-62,-146,163), V(152,-165,240),
            V(-562,5,-14), V(-89,-20,359), V(-44,-163,152), V(133,-166,251),
            V(-540,-5,-25), V(-55,-48,355), V(-42,-179,134), V(112,-170,265),
            V(-520,-30,-27), V(-60,-59,348), V(-60,-182,122), V(99,-175,274),
            V(-503,-61,-18), V(-107,-40,343), V(-89,-169,122), V(99,-183,268),
            V(-490,-82,3), V(-173,1,334), V(-115,-144,132), V(108,-190,247),
            V(-483,-85,28), V(-222,33,319), V(-126,-126,142), V(118,-193,223),
            V(-479,-74,46), V(-234,43,309), V(-117,-124,151), V(126,-191,206),
            V(-493,-57,51), V(-204,30,318), V(-96,-136,155), V(130,-189,197),
            V(-537,-45,49), V(-141,2,336), V(-76,-156,147), V(130,-190,192),
            V(-596,-42,47), V(-80,-33,347), V(-70,-172,133), V(121,-191,190),
            V(-640,-41,47), V(-55,-51,349), V(-73,-177,125), V(110,-189,194),
            V(-657,-28,44), V(-64,-46,354), V(-77,-172,129), V(107,-182,202),
            V(-657,-5,37), V(-89,-32,360), V(-83,-162,138), V(114,-176,212),
            V(-648,14,32), V(-132,-12,356), V(-94,-151,143), V(126,-171,222),
            V(-631,27,29), V(-180,3,343), V(-100,-143,147), V(134,-165,229),
            V(-607,32,20), V(-184,0,339), V(-87,-147,151), V(128,-162,234),
            V(-585,27,8), V(-115,-21,349), V(-58,-164,146), V(107,-154,251),
            V(-557,15,-7), V(-22,-60,347), V(-31,-187,125), V(69,-143,284),
            V(-506,-2,-23), V(15,-98,328), V(-30,-204,97), V(37,-142,307),
            V(-439,-14,-30), V(-29,-109,326), V(-43,-205,90), V(33,-162,306),
            V(-387,-20,-24), V(-133,-76,329), V(-53,-187,118), V(52,-182,282),
            V(-389,-25,-8), V(-223,-21,309), V(-65,-152,157), V(79,-180,247),
            V(-431,-26,3), V(-238,8,307), V(-67,-132,174), V(98,-171,217),
            V(-472,-21,-4), V(-172,-6,336), V(-50,-150,163), V(100,-161,207),
            V(-507,0,-15), V(-72,-57,338), V(-15,-189,124), V(94,-140,230),
        };
        static Vector3 SabreTrack(float time,int channel)
        {
            int end=sabreTake.Length-4;
            float sample=Mathf.Clamp(time*10,0,end/4);
            int key=(int)sample*4;
            return .001f*CR(sabreTake[Mathf.Max(0,key-4)+channel],sabreTake[key+channel],
                sabreTake[Mathf.Min(end,key+4)+channel],sabreTake[Mathf.Min(end,key+8)+channel],
                sample-(int)sample);
        }

        // Three times the original cadence, independent of damage and locomotion.
        // Two crossed eights followed by a travelling pivot, six passes per 1.6 s.
        float pivotYaw, pivotStep, nextWhirlTrail;
        void FlourishPose(float dt)
        {
            pivotYaw=pivotStep=0;
            if(!Flourishing && flourishWeight<=0) return;
            if(!CanFlourish || Casting || Mounted || Attacking || Staggered) { flourishWeight=0;return; }
            flourishWeight=Mathf.MoveTowards(flourishWeight,Flourishing?1:0,dt/(Flourishing?.085f:.17f));
            float w=Sm(flourishWeight);
            float beat=flourishSample*(3f/Defence.Sweep);
            float pass=beat%6;
            float turn=Legs==2 ? Sm((pass-4)*.5f) : 0;
            float arc=turn*2*Mathf.PI;
            float phase=(Legs==2 ? Mathf.Min(pass,4) : beat)*Mathf.PI;
            float across=Mathf.Cos(phase), sweep=Mathf.Sin(phase);
            float crossHeight=Mathf.Sin(2*phase);
            float second=Mathf.Sin(phase*.5f);
            float side=SwordInLeft?-1:1;
            var root=ch.go.transform;
            var trunk=SabreTrack(flourishSample,0);
            var hand=SabreTrack(flourishSample,1);
            var elbow=SabreTrack(flourishSample,2);
            var support=SabreTrack(flourishSample,3);
            // Rotate the rig, never the navigation transform or camera. Fade from
            // the nearest equivalent angle on release, even halfway through a turn.
            pivotYaw=Mathf.DeltaAngle(0,side*360*turn)*w;
            pivotStep=side*Mathf.Sin(arc)*w;
            float load=.5f-.5f*Mathf.Cos(arc);
            float scale=H.height*ch.model.lossyScale.y/1.8f;
            var pivot=Quaternion.AngleAxis(pivotYaw,Vector3.up);
            var facing=pivot*root.rotation;
            if(Legs==2)
            {
                H.root.rotation=pivot*H.root.rotation;
                H.root.position+=facing*Vector3.right*(.072f*pivotStep*scale);
                H.root.position-=Vector3.up*((.038f+.048f*load+.024f*sweep*sweep)*scale*w);
            }
            float twist=side*(.28f*(trunk.x+.48f)-.15f+.56f*across-.13f*sweep+.19f*Mathf.Sin(arc));
            TwistRight(twist*w);
            Rot("head",Vector3.up,(-twist*.38f+side*.31f*Mathf.Sin(arc))*w);
            Rot("spine03",facing*Vector3.forward,side*(trunk.y+.095f*sweep-.09f*load)*w);
            Rot("spine05",facing*Vector3.right,(trunk.z+.064f+.12f*load-.043f*second)*w);

            // Cross the sternum with the hilt. The tip traces both lobes, rising
            // out of the low cut and dropping through the opposite high guard.
            var grip=V(-.075f+.245f*across,
                -.105f+.106f*crossHeight+.085f*second-.12f*load,
                .395f-.132f*across*across+.04f*sweep+.07f*load);
            grip+=Vector3.Scale(hand-V(-.13f,0,.33f),V(.19f,.32f,.22f));
            grip=Vector3.ClampMagnitude(grip,.48f);
            var blade=V(.74f*across+.09f*sweep,
                .58f*crossHeight+.17f*second-.27f*Mathf.Sin(arc),
                .98f-.55f*across*across+.15f*load);
            grip.x*=side; blade.x*=side;
            var basis=Quaternion.AngleAxis(twist*w*Mathf.Rad2Deg,Vector3.up)*facing;
            var shoulder=H.Bone("upperarm01."+SwordSide);
            // Keep the sword elbow outside and lead the return with the shoulder.
            var pole=V(side*(.86f+elbow.x*2),elbow.y*4-.32f,-.58f);
            ArmIK(SwordSide,shoulder.position+basis*grip*scale,w,true,basis*pole);
            // Turn the forearm with the grip before applying the final wrist alignment.
            var forearm=H.Bone("lowerarm01."+SwordSide);
            var wrist=H.Bone("wrist."+SwordSide);
            var axis=(wrist.position-forearm.position).normalized;
            var desired=basis*blade.normalized;
            float roll=Vector3.SignedAngle(Vector3.ProjectOnPlane(ch.weapon.up,axis),
                Vector3.ProjectOnPlane(desired,axis),axis);
            // Avoid changing pronation by 140 degrees when SignedAngle wraps at 180.
            float targetRoll=70f*Mathf.Sin(roll*Mathf.Deg2Rad);
            flourishRoll=Mathf.MoveTowards(flourishRoll,targetRoll,dt*920);
            forearm.rotation=Quaternion.AngleAxis(flourishRoll*w,axis)*forearm.rotation;
            BladeW(desired,w);
            if(limbs[SwordInLeft?2:1])
            {
                string free=SwordInLeft?"R":"L";
                var other=H.Bone("upperarm01."+free);
                support.x=side*(Mathf.Clamp(support.x,-.06f,.11f)-.18f*load);
                support.z=Mathf.Clamp(support.z,.15f,.23f)-.105f*(1-across)*.5f-.27f*load;
                support.y-=.08f*(1-across)+.055f*sweep;
                ArmIK(free,other.position+basis*support*scale,w,true,basis*V(-side*.6f,-1,-.45f));
            }
            if(playerControlled && Flourishing && w>.5f && flourishSample>=nextWhirlTrail)
            {
                nextWhirlTrail=flourishSample+1f/60f;
                float tip=ch.cfg.weapon=="axe"?.42f:ch.cfg.weapon=="spear"?1.05f:.8f;
                trail.Add(ch.weapon.TransformPoint(0,tip,0));
            }
        }

        void ActionPose(float dt)
        {
            FlourishPose(dt);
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
                turnPhase=Mathf.Repeat(turnPhase+dt*(6+9*Mathf.Abs(turnStep)),Mathf.PI*2);
                float load=brake*(1-ovW);
                Rot("spine05",root.right,-.13f*load);
                H.root.position-=Vector3.up*(.045f*load);
                if(leapT>=0)
                {
                    float w=Sm(leapT/.08f)*Sm((.45f-leapT)/.17f);
                    if(Captures.Bank!=null)
                    {
                        Captures.Bank.Sample(Take.Dash,leapT/.45f,actionSample);
                        CaptureArms(actionSample,.48f*w);
                        Rot("spine05",root.right,.24f*w*actionSample[9]);
                    }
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
                float compression=MotionTracks.Ease(landingAge/.085f)*MotionTracks.Ease(1-(landingAge-.085f)/(.16f+.24f*impact));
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
