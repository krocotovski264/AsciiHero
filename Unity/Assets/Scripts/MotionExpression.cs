using UnityEngine;

namespace AsciiHero
{
    internal static class Captures
    {
        static MotionTracks bank;
        static bool tried;
        internal static MotionTracks Bank
        {
            get
            {
                if(!tried)
                {
                    tried=true;
                    var asset=Resources.Load<TextAsset>("Expression");
                    if(asset!=null) bank=new MotionTracks(asset.bytes);
                }
                return bank;
            }
        }
        internal static Vector3 Direction(float[] data,int i) =>
            new Vector3(data[i],data[i+1],data[i+2]).normalized;

        internal static void Aim(Transform a,Transform b,Vector3 direction,float w)
        {
            var v=b.position-a.position;
            if(w<=0 || v.sqrMagnitude<1e-8f || direction.sqrMagnitude<.01f) return;
            a.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(v,direction),w)*a.rotation;
        }
    }

    public partial class MotionActor
    {
        internal Take personality;
        internal bool undead, tavernDancer;
        internal float healthFraction=1;
        float fatigue,injury,turnBlend,expressionWeight,showTime,showLength,showWeight,restTime=2;
        Take show,queuedShow;
        float queuedDuration;
        bool alternateDance;
        readonly float[] expression=new float[MotionTracks.Width], gestureTrack=new float[MotionTracks.Width];
        bool Expressive => personality!=Take.None;
        bool Dancing => show==Take.DanceA || show==Take.DanceB;

        void ClearExpression()
        {
            fatigue=injury=turnBlend=expressionWeight=showWeight=showTime=0;
            show=queuedShow=Take.None;
            restTime=2;
        }

        internal void Speak(Take action,float seconds)
        {
            if(!Expressive || undead) return;
            queuedShow=action;
            queuedDuration=Mathf.Clamp(seconds,1.05f,4.2f);
            if(show!=Take.None) showLength=Mathf.Min(showLength,showTime+.18f);
            restTime=4;
        }

        void AdvanceShow(float dt)
        {
            restTime-=dt;
            if(Dancing && !tavernDancer) showLength=Mathf.Min(showLength,showTime+.18f);
            if(show==Take.None)
            {
                if(queuedShow!=Take.None)
                {
                    show=queuedShow; queuedShow=Take.None; showLength=queuedDuration;
                }
                else if(tavernDancer && restTime<=0 && wWalk<.1f)
                {
                    show=alternateDance?Take.DanceB:Take.DanceA;
                    alternateDance=!alternateDance;
                    showLength=show==Take.DanceA?8.5f:9.5f;
                    restTime=showLength+5;
                }
                else return;
                showTime=0;
            }
            showTime+=dt;
            if(showTime>=showLength) { show=Take.None; showWeight=0; return; }
            showWeight=MotionTracks.Ease(showTime/.22f)*MotionTracks.Ease((showLength-showTime)/.18f);
            Captures.Bank.Sample(show,showTime/showLength,gestureTrack);
        }

        // Blend on the same left-foot phase as the base locomotion. A change of
        // clothing or health never restarts the stride or changes capsule speed.
        void SampleExpression(float dt)
        {
            expressionWeight=0;
            if(!(heroActions || Expressive) || Captures.Bank==null) return;
            var bank=Captures.Bank;
            if(Expressive) AdvanceShow(dt);
            if(dead || falling || Mounted || Legs!=2 || leapT>=0 || Staggered || InCut) return;
            float neutral=1-Mathf.Clamp01(Mathf.Max(guard,atkW,cutW,flourishWeight,sitW));
            if(heroActions)
            {
                fatigue=MotionTracks.Effort(fatigue,dt,wRun>.55f,Attacking || guardHeld || Flourishing,false);
                injury=Mathf.MoveTowards(injury,Mathf.InverseLerp(.75f,.15f,healthFraction),dt*2);
                bank.Sample(Take.Heavy,phase,expression);
                bank.Sample(Take.Tired,phase,expression,Mathf.Max(fatigue,injury));
                bank.Sample(Take.Exhausted,phase,expression,injury*.52f);
                bank.Sample(Take.Winded,phase,expression,wRun*Mathf.Max(fatigue,injury));
                float burden=ch.cfg.armor=="plate"?.28f:.07f;
                if(ch.cfg.weapon!="none") burden+=.07f;
                burden=Mathf.Clamp(burden+stability*1.6f-(gearWalk-1)*1.3f,.06f,.65f);
                expressionWeight=Mathf.Lerp(burden*(1-wRun),.86f,Mathf.Max(fatigue,injury));
            }
            else
            {
                bank.Sample(personality,phase,expression);
                expressionWeight=undead?.94f:.78f;
            }
            turnBlend=Mathf.Lerp(turnBlend,Mathf.Clamp(S.w*.32f,-1,1),1-Mathf.Exp(-dt/.09f));
            float turn=Mathf.Abs(turnBlend)*(undead?.24f:.8f);
            bank.Sample(turnBlend<0?Take.TurnL:Take.TurnR,phase,expression,turn);
            expressionWeight=Mathf.Max(expressionWeight,turn)*neutral*(1-Mathf.Clamp01(wadeDepth*2));
            if(gaitWeight>0)
            {
                float weight=expressionWeight*Mathf.Max(0,strideAxis.y);
                for(int k=0;k<9;k++) gaitPose[k]=Mathf.Lerp(gaitPose[k],expression[k],weight);
            }
        }

        void CaptureArms(float[] sample,float w)
        {
            if(w<=.001f) return;
            var q=ch.go.transform.rotation;
            for(int side=0;side<2;side++)
            {
                if(!limbs[side+1]) continue;
                float mix=ch.weapon!=null && (side==0)==ch.weaponInLeft ? w*.26f:w;
                int j=12+side*6;
                string tag=SIDES[side];
                AimW("upperarm01."+tag,"lowerarm01."+tag,q*Captures.Direction(sample,j),mix);
                AimW("lowerarm01."+tag,"wrist."+tag,q*Captures.Direction(sample,j+3),mix);
            }
        }

        void ExpressionPose()
        {
            if(expressionWeight<=0 || Casting || IdleBusy) return;
            var g=ch.go.transform;
            float w=expressionWeight*(1-showWeight);
            float still=undead?.78f:Expressive?.4f:fatigue*.46f;
            float posture=w*Mathf.Lerp(still,1,wWalk);
            Rot("spine05",g.right,Mathf.Clamp(expression[9],-.18f,.34f)*posture);
            Rot("spine03",g.forward,Mathf.Clamp(expression[10],-.18f,.18f)*posture);
            Rot("neck01",g.right,Mathf.Clamp(expression[11],-.25f,.48f)*posture*.7f);
            CaptureArms(expression,w*wWalk*.76f);
            if(showWeight<=0) return;
            float blend=showWeight*expressionWeight;
            TwistRight(Mathf.Clamp(gestureTrack[8],-.7f,.7f)*blend);
            Rot("spine05",g.right,Mathf.Clamp(gestureTrack[9],-.55f,1.1f)*blend);
            Rot("spine03",g.forward,Mathf.Clamp(gestureTrack[10],-.5f,.5f)*blend);
            Rot("neck01",g.right,Mathf.Clamp(gestureTrack[11]-gestureTrack[9],-.45f,.45f)*blend);
            CaptureArms(gestureTrack,showWeight);
            if(Dancing)
                H.root.position+=(g.right*Mathf.Clamp(gestureTrack[37],-.14f,.14f)+
                    Vector3.up*Mathf.Clamp(gestureTrack[36],-.19f,.1f))*blend;
        }

        void DanceStep(int si,float length,float ground,Vector3 hip,ref Vector3 target)
        {
            if(!Dancing || showWeight<=0 || wWalk>.2f) return;
            var g=ch.go.transform;
            int i=si*4;
            Vector3 point=hip+length*(g.right*Mathf.Clamp(gestureTrack[i],-.4f,.4f)+
                g.forward*Mathf.Clamp(gestureTrack[i+1],-.5f,.5f));
            point.y=ground+length*Mathf.Clamp(gestureTrack[i+2],0,.55f);
            target=Vector3.Lerp(target,point,showWeight*.94f);
        }
        readonly float[] actionSample=new float[MotionTracks.Width];
        float turnPhase;

        // Weapon contacts still belong to DirectionalSwordPose / BladeW. The
        // capture supplies preparation, supporting arm, torso and recovery.
        void StrikeCapture(float weight)
        {
            if(!(heroActions || undead) || Mounted || InCut || Captures.Bank==null) return;
            bool bare=ch.cfg.weapon=="none";
            bool vertical=attackDirection==AttackDirection.Downward || attackDirection==AttackDirection.Upward;
            float u=Mathf.Clamp01(AttackPhase);
            float peak=bare?.4f:vertical?.45f:.43f;
            float at=heroActions ? (HeroTiming.Contact+HeroTiming.Cancel)*.5f :
                Mathf.Clamp01((Clip.cut0+Clip.cut1)*.5f/atkDur);
            float frame=u<at ? peak*u/Mathf.Max(.001f,at) :
                Mathf.Lerp(peak,1,(u-at)/Mathf.Max(.001f,1-at));
            if(attackDirection==AttackDirection.Upward) frame=1-frame;
            Captures.Bank.Sample(bare?Take.Punch:vertical?Take.Slash:Take.Sweep,frame,actionSample);
            float mirror=(attackDirection==AttackDirection.LeftToRight ^ SwordInLeft)?-1:1;
            float mix=weight*(bare?.7f:UsesSword?.37f:.18f);
            TwistRight(Mathf.Clamp(actionSample[8],-.7f,.7f)*mix*mirror);
            Rot("spine05",ch.go.transform.right,Mathf.Clamp(actionSample[9],-.3f,.45f)*mix);
            if(!Clip.grip2 && !Clip.dual) CaptureArms(actionSample,mix);
        }

        // Preserve the spell's release socket and aiming direction. The capture
        // becomes a pole for the elbow while charging, yielding at contact.
        Vector3? CastPole(bool left,Quaternion orient,float amount)
        {
            if(amount<=0) return null;
            int index=left?12:18;
            Vector3 pole=Captures.Direction(actionSample,index);
            Vector3 rest=V(left?-.56f:.56f,-1,-.65f);
            return orient*Vector3.Lerp(rest,pole,amount);
        }

        float CastCapture(ref GesturePose p)
        {
            if(Captures.Bank==null) return 0;
            Take take=cast.style==Gesture.Projectile_1H ? Take.RaiseR :
                cast.style==Gesture.AoE_Ground ? Take.RaiseL :
                cast.style==Gesture.Summon_Ritual ? Take.WaveBoth : Take.RaiseBoth;
            float u=cast.stage==CastStage.Start ? Mathf.Clamp01(cast.time/cast.start):1;
            float hold=cast.stage==CastStage.Loop ? cast.time : cast.stage==CastStage.Release ? cast.loopExit:0;
            float sample=take==Take.WaveBoth ? .12f*u+.16f*(1-Mathf.Cos(hold*3f)) : u;
            Captures.Bank.Sample(take,sample,actionSample);
            float k=MotionTracks.Ease(u)*(1-MotionTracks.Ease(cast.Progress/HeroTiming.Contact));
            float blend=k*(cast.style==Gesture.Self_Buff?.18f:cast.style==Gesture.Channel_Beam?.14f:.29f);
            for(int side=0;side<2;side++)
            {
                if(take==Take.RaiseR && side==0 || take==Take.RaiseL && side==1) continue;
                int j=12+6*side;
                Vector3 target=V(side==0?-.18f:.18f,0,0)+Captures.Direction(actionSample,j)*.29f+
                    Captures.Direction(actionSample,j+3)*.255f;
                if(side==0) p.left=Vector3.Lerp(p.left,target,blend);
                else p.right=Vector3.Lerp(p.right,target,blend);
            }
            return k*.62f;
        }
    }
}
