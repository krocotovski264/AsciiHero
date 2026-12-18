using UnityEngine;

namespace AsciiHero
{
    // Wrist targets relative to the midpoint of the shoulders in metres on the 1.8 m rig.
    // Use continuous tracks so that a loop can exit at any angle, even mid-ritual.
    internal struct GesturePose
    {
        internal Vector3 right,left;
        internal float twist,pitch,sink,weight;
        internal GesturePose(Vector3 r,Vector3 l,float yaw,float bend,float dip=0)
        { right=r; left=l; twist=yaw; pitch=bend; sink=dip; weight=1; }

        static GesturePose Mix(GesturePose a,GesturePose b,float t) =>
            new GesturePose(Vector3.Lerp(a.right,b.right,t),Vector3.Lerp(a.left,b.left,t),
                Mathf.Lerp(a.twist,b.twist,t),Mathf.Lerp(a.pitch,b.pitch,t),Mathf.Lerp(a.sink,b.sink,t));
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static GesturePose Pair(float x,float y,float z,float pitch,float sink=0) =>
            new GesturePose(V(x,y,z),V(-x,y,z),0,pitch,sink);
        static float Ease(float t)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(t));

        internal static GesturePose Sample(CastClock c)
        {
            float u=c.Progress;
            float t=c.stage==CastStage.Loop?c.time:c.stage==CastStage.Release?c.loopExit:0;
            float cycle=t*(2*Mathf.PI);
            float wave=Mathf.Sin(cycle), sway=Mathf.Cos(cycle);
            GesturePose gather,hold,push,settle;
            switch(c.style)
            {
                case Gesture.Projectile_1H:
                    gather=new GesturePose(V(.33f,-.35f,.10f),V(-.18f,-.34f,.30f),.14f,.05f);
                    hold=new GesturePose(V(.34f,.016f*wave,.19f),V(-.26f,-.14f,.38f),.42f,-.09f);
                    push=new GesturePose(V(.055f,.025f,.65f),V(-.36f,-.26f,.08f),-.37f,.19f);
                    settle=new GesturePose(V(.19f,-.12f,.39f),V(-.3f,-.31f,.17f),-.12f,-.05f);
                    break;
                case Gesture.Projectile_2H:
                    gather=Pair(.44f,-.29f,.19f,.09f,.04f);
                    hold=Pair(.088f+.012f*wave,-.12f,.26f,-.13f,.115f);
                    push=Pair(.157f,-.01f,.65f,.24f,.07f);
                    settle=Pair(.29f,.035f,.39f,-.18f,.14f);
                    break;
                case Gesture.Channel_Beam:
                    gather=Pair(.15f,-.24f,.24f,.04f);
                    hold=Pair(.115f+.009f*wave,.006f*Mathf.Sin(9*cycle),.50f+.01f*sway,.10f+.012f*Mathf.Sin(6*cycle));
                    push=Pair(.08f,.03f,.61f,.185f);
                    settle=Pair(.22f,-.07f,.47f,.07f);
                    break;
                case Gesture.AoE_Ground:
                    gather=Pair(.47f,-.09f,.26f,.13f,.12f);
                    hold=Pair(.145f,.52f+.018f*wave,.18f,-.21f,.02f);
                    push=Pair(.33f,-.46f,.36f,.58f,.245f);
                    settle=Pair(.56f,-.33f,.14f,.30f,.15f);
                    break;
                case Gesture.Self_Buff:
                    gather=Pair(.30f,-.34f,.25f,.10f);
                    hold=new GesturePose(V(-.026f,-.12f+.01f*wave,.185f),V(-.12f,-.23f,.21f),.12f,.16f);
                    push=Pair(.49f,.19f,.225f,-.24f);
                    settle=Pair(.44f,-.06f,.23f,-.12f);
                    break;
                default:
                    gather=Pair(.26f,-.36f,.19f,.12f);
                    hold=new GesturePose(V(.19f+.17f*sway,.21f*wave,.41f),V(-.19f-.17f*sway,-.21f*wave,.41f),
                        -.19f*wave,-.06f+.065f*sway);
                    push=new GesturePose(V(.04f,.26f,.49f),V(-.09f,-.20f,.54f),-.20f,.19f);
                    settle=Pair(.32f,-.20f,.34f,.12f);
                    break;
            }
            if(c.stage==CastStage.Start)
            {
                var pose=Mix(gather,hold,Ease(c.time/c.start));
                pose.weight=Ease(c.time/.10f);
                return pose;
            }
            if(c.stage==CastStage.Loop) return hold;
            var reach=Mix(hold,push,Ease(c.time/.095f));
            var recovery=Mix(reach,settle,Ease((u-.34f)/.36f));
            recovery.weight=Ease((1-u)*c.release/.185f);
            return recovery;
        }
    }
}
