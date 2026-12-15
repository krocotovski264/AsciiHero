using UnityEngine;

namespace AsciiHero
{
    internal sealed partial class RatGait
    {
        // Only the three performers in Ashfall allocate a hanging rig.
        // Stepping the film again builds a new Passage and resets the pack.
        Suspension suspension;
        const float Seize=21.54f;

        internal void FilmPose(float t,float dt,int slot)
        {
            if(suspension==null)
            {
                float now=Mathf.Min(t,Seize);
                float z=Mathf.Max(2.1f+slot*.53f,13.55f-(now-18.36f-slot*.18f)*3.94f);
                float x=(slot==0?0:slot==1?-1:1)*(.51f+.49f*Mathf.SmoothStep(0,1,(6-z)*.5f));
                Pose(dt,new Vector3(x,0,z),180,now,1,Mathf.Clamp01((now-21.28f)/.81f),slot==1,0,0);
                if(t<Seize) return;
                suspension=new Suspension(this,slot);
                run=0;
            }
            // No locomotion, attack tracking or stride integration while carried.
            suspension.Draw(t);
        }

        // World space Verlet chains on the same flat 25-joint skeleton as
        // RatGait. The spell pulls the sternum; the free links conserve inertia.
        sealed class Suspension
        {
            const float StepTime=1f/120;
            readonly RatGait actor;
            readonly int slot;
            readonly float scale,release;
            readonly Vector3[] now=new Vector3[Count],old=new Vector3[Count];
            readonly Quaternion[] rot=new Quaternion[Count];
            readonly float[] lengths=new float[Count];
            readonly Vector3 start,launch,landing;
            readonly Quaternion startSpine;
            int ticks;

            internal Suspension(RatGait rat,int id)
            {
                actor=rat;slot=id;scale=rat.root.localScale.x;
                release=24.93f+id*.043f;
                for(int i=0;i<Count;i++)
                {
                    now[i]=old[i]=rat.bones[i].position;
                    rot[i]=rat.bones[i].rotation;
                    if(i>0) lengths[i]=(rat.rest[i]-rat.rest[i-1]).magnitude*scale;
                }
                start=now[1];startSpine=rot[1];
                lengths[18]=(rat.rest[18]-rat.rest[0]).magnitude*scale;
                launch=Orbit(release);
                float side=id==0 ? 0 : id==1 ? -1 : 1;
                landing=new Vector3(side*1.14f,.293f,6.42f+.66f*id);
            }

            static float Ramp(float t,float a,float b)=>Mathf.SmoothStep(0,1,(t-a)/(b-a));
            float Angle(float t)=>2.39f*(t-Seize)+slot*2.0943951f;
            Vector3 Orbit(float t)
            {
                float a=Angle(t);
                float radius=1.38f-.44f*Ramp(t,24.26f,release);
                return new Vector3(radius*Mathf.Sin(a),1.69f+.37f*Mathf.Sin(a+1.3f),
                    3.54f+radius*.79f*Mathf.Cos(a));
            }

            Vector3 Pin(float t)
            {
                if(t<=release) return Vector3.Lerp(start,Orbit(t),Ramp(t,Seize,Seize+.67f));
                float u=Mathf.Clamp01((t-release)/.66f);
                var p=Vector3.Lerp(launch,landing,u);
                p.y+=4*u*(1-u)*1.12f;
                float bounce=Mathf.Clamp01((t-release-.66f)/.24f);
                p.y+=.36f*bounce*(1-bounce);
                p.z+=.21f*bounce;
                return p;
            }

            void Predict(int i,Vector3 bias,float damping=.975f)
            {
                var p=now[i];
                var v=Vector3.ClampMagnitude((p-old[i])*damping,.106f);
                old[i]=p;
                now[i]=p+v+(bias+Vector3.down*11.7f)*(StepTime*StepTime);
            }

            // Couple the links in both directions. Forward projection alone
            // pumps energy into the tail tip on a fast change of direction.
            void Constrain(int from,int to,bool fixedParent,float floor)
            {
                float len=to==0 ? lengths[1] : lengths[to];
                Vector3 delta=now[to]-now[from];
                if(delta.sqrMagnitude<1e-10f) delta=Vector3.down*.0001f;
                Vector3 correction=delta-delta.normalized*len;
                float share=fixedParent?0:.46f;
                now[from]+=correction*share;
                now[to]-=correction*(1-share);
                if(now[to].y<floor)
                {
                    now[to].y=floor;
                    old[to]=Vector3.Lerp(old[to],now[to],.44f);
                }
            }

            void Solve(int pin,int first,int end,float floor)
            {
                int iterations=end==first?0:9;
                for(int pass=0;pass<iterations;pass++)
                {
                    for(int i=end;i>first;i--) Constrain(i-1,i,false,floor);
                    Constrain(pin,first,true,floor);
                    for(int i=first+1;i<=end;i++) Constrain(i-1,i,false,floor);
                }
                for(int i=first;i<=end;i++)
                {
                    int prev=i==first?pin:i-1;
                    Constrain(prev,i,true,floor);
                    // Keep the length exact at glancing floor contacts.
                    if(now[i].y<=floor)
                    {
                        float len=i==0?lengths[1]:lengths[i];
                        float h=Mathf.Clamp(floor-now[prev].y,-len,len);
                        Vector3 flat=now[i]-now[prev];flat.y=0;
                        if(flat.sqrMagnitude<1e-9f) flat=Vector3.forward;
                        now[i]=now[prev]+flat.normalized*Mathf.Sqrt(Mathf.Max(0,len*len-h*h))+Vector3.up*h;
                    }
                }
            }

            // Transport each joint's previous basis with its segment to avoid
            // the sudden 180 degree twists of a fresh look rotation every tick.
            void Align(int i,int next)
            {
                Vector3 axis=rot[i]*(actor.rest[next]-actor.rest[i]);
                rot[i]=Quaternion.FromToRotation(axis,now[next]-now[i])*rot[i];
            }

            void Integrate(float time)
            {
                float a=Angle(time);
                float drift=Ramp(time,Seize,Seize+.35f);
                float fall=Ramp(time,release,release+.63f);
                float sign=slot==1?-1:1;
                now[1]=Pin(time);
                var tilt=Quaternion.Euler(39+11*Mathf.Sin(a+.35f)-fall*17,
                    180+31*Mathf.Sin(a-.52f)+sign*fall*63,
                    24*Mathf.Cos(a)+sign*fall*83);
                rot[1]=Quaternion.Slerp(startSpine,tilt,drift);
                Predict(0,rot[1]*Vector3.down*6); Solve(1,0,0,.16f);
                rot[0]=Quaternion.FromToRotation(rot[1]*Vector3.up,now[1]-now[0])*rot[1];
                now[2]=now[1]+rot[1]*(actor.rest[2]-actor.rest[1])*scale;
                Predict(3,rot[1]*Vector3.forward*15); Solve(2,3,3,.15f);
                Align(2,3);
                // Let the muzzle drop with the neck and lag behind the torso.
                Vector3 down=(now[3]-now[2]).normalized+Vector3.down*.68f+rot[1]*Vector3.forward*.74f;
                Quaternion nod=Quaternion.FromToRotation(rot[1]*Vector3.forward,down);
                rot[3]=Quaternion.Slerp(rot[3],Quaternion.Slerp(Quaternion.identity,nod,.63f)*rot[1],.072f);
                for(int side=0;side<2;side++)
                {
                    int arm=4+7*side,leg=arm+3;
                    var outward=rot[1]*Vector3.right*(side==0?-1:1);
                    now[arm]=now[2]+rot[1]*(actor.rest[arm]-actor.rest[2])*scale;
                    now[leg]=now[0]+rot[0]*(actor.rest[leg]-actor.rest[0])*scale;
                    Predict(arm+1,outward*5-rot[1]*Vector3.forward*2);
                    Predict(arm+2,outward*2+rot[1]*Vector3.forward*3);
                    Solve(arm,arm+1,arm+2,.077f);
                    Align(arm,arm+1);Align(arm+1,arm+2);
                    rot[arm+2]=rot[arm+1];
                    Predict(leg+1,outward*4+rot[0]*Vector3.forward*6);
                    Predict(leg+2,-(rot[0]*Vector3.forward)*7);
                    Predict(leg+3,rot[0]*Vector3.forward*2);
                    Solve(leg,leg+1,leg+3,.084f);
                    for(int i=leg;i<leg+3;i++) Align(i,i+1);
                    rot[leg+3]=Quaternion.Slerp(rot[leg+3],rot[leg+2],.067f);
                }
                Predict(18,-(rot[0]*Vector3.forward)*18);
                for(int i=19;i<Count;i++) Predict(i,-(rot[0]*Vector3.forward)*(24-i));
                Solve(0,18,24,.045f);
                for(int i=18;i<24;i++) Align(i,i+1);
                rot[24]=rot[23];
            }

            internal void Draw(float time)
            {
                int target=Mathf.FloorToInt((time-Seize)/StepTime+.0001f);
                while(ticks<target) Integrate(Seize+(++ticks)*StepTime);
                actor.root.SetPositionAndRotation(now[1],Quaternion.identity);
                for(int i=0;i<Count;i++) actor.Place(i,(now[i]-now[1])/scale,rot[i]);
                actor.jaw.localRotation=Quaternion.Euler(12+16*Ramp(time,Seize,Seize+.4f),0,-5);
            }
        }
    }
}
