using UnityEngine;

namespace AsciiHero
{
    // Adapted from Bandai Namco Research Motiondataset 1 & 2 (CC BY-NC 4.0).
    // See ci/ArmourChecks/bake_gait.py for the source, transformation and takes.
    public partial class MotionActor
    {
        const int GaitFrames=32, GaitChannels=9;
        static float[] gaitData;
        static bool checkedGait;
        readonly float[] gaitPose=new float[GaitChannels];
        float gaitWeight;

        static bool HaveGait()
        {
            if(checkedGait) return gaitData!=null;
            checkedGait=true;
            var asset=Resources.Load<TextAsset>("ResearchGait");
            if(asset==null) return false;
            var data=asset.bytes;
            const int count=5*GaitFrames*GaitChannels;
            if(data.Length!=4+count*2 || data[0]!='B' || data[1]!='N' || data[2]!='G' || data[3]!='1') return false;
            gaitData=new float[count];
            for(int i=0;i<count;i++)
                gaitData[i]=unchecked((short)(data[4+i*2] | data[5+i*2]<<8))/16000f;
            return true;
        }

        void AddGait(int clip,float weight)
        {
            if(weight<=0) return;
            float sample=phase*GaitFrames;
            int frame=(int)sample;
            int a=(clip*GaitFrames+frame%GaitFrames)*GaitChannels;
            int b=(clip*GaitFrames+(frame+1)%GaitFrames)*GaitChannels;
            for(int i=0;i<GaitChannels;i++)
                gaitPose[i]+=weight*Mathf.Lerp(gaitData[a+i],gaitData[b+i],sample-frame);
        }

        void SampleGait()
        {
            gaitWeight=0;
            if(!(heroActions || Expressive) || !loopMode || driver!=null || Mounted || Legs!=2 || dead || falling ||
               Staggered || leapT>=0 || wWalk<.01f || !HaveGait()) return;
            // Phase zero is left touchdown in both the base pose and these tracks.
            // Use the previous smoothed travel axis shared with the aim layer.
            float side=Mathf.Abs(strideAxis.x), forward=Mathf.Abs(strideAxis.y);
            float total=side+forward;
            if(total<.001f) return;
            System.Array.Clear(gaitPose,0,GaitChannels);
            if(strideAxis.y>=0)
            {
                AddGait(0,(1-wRun)*forward/total);
                AddGait(1,wRun*forward/total);
            }
            else AddGait(2,forward/total);
            AddGait(strideAxis.x<0 ? 3 : 4,side/total);
            gaitWeight=wWalk*Mathf.Clamp01(total)*(1-Mathf.Clamp01(Mathf.Max(ovW,cutW)))*
                (1-Mathf.Clamp01(wadeDepth*2))*(1-Mathf.Clamp01(Mathf.Abs(pivotStep)*5));
        }

        void ApplyGait(int si,Vector3 hip,float length,float ground,ref Vector3 target,ref float contact)
        {
            if(gaitWeight<=0 || plantW>.01f || sitW>.01f || footLift>.01f || Attacking) return;
            var g=ch.go.transform;
            int i=si*4;
            float sign=si==0?-1:1;
            float lateral=Vector3.Dot(hip-g.position,g.right)+length*gaitPose[i];
            lateral=sign*Mathf.Max(.065f*length,sign*lateral);
            float along=Vector3.Dot(hip-g.position,g.forward)+length*gaitPose[i+1];
            var point=g.position+g.right*lateral+g.forward*along;
            point.y=ground+length*Mathf.Clamp(gaitPose[i+2],0,.55f);
            // Preserve a portion of the base pose, especially during braking.
            target=Vector3.Lerp(target,point,.76f*gaitWeight);
            contact=Mathf.Lerp(contact,gaitPose[i+3],.85f*gaitWeight);
        }
    }
}
