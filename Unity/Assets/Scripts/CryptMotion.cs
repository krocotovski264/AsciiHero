using System.IO;
using UnityEngine;

namespace AsciiHero
{
    // Actor-space rotations relative to the source bind pose. No imported root
    // motion may move the capsule, change a hit distance or cross a closed gate.
    internal sealed class CryptMotion
    {
        const int Frames=49, Joints=16;
        sealed class Clip
        {
            internal readonly float length,contact;
            internal readonly Vector3[] offset=new Vector3[Frames];
            internal readonly Quaternion[] pose=new Quaternion[Frames*Joints];
            internal Clip(BinaryReader reader)
            {
                length=reader.ReadSingle();
                contact=reader.ReadSingle();
                for(int f=0;f<Frames;f++)
                {
                    offset[f]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    for(int i=0;i<Joints;i++)
                        pose[f*Joints+i]=new Quaternion(reader.ReadInt16()/32767f,reader.ReadInt16()/32767f,
                            reader.ReadInt16()/32767f,reader.ReadInt16()/32767f).normalized;
                }
            }
        }
        static Clip[] clips;
        static void Load()
        {
            if(clips!=null) return;
            var data=Resources.Load<TextAsset>("RatMountain/GuardMotion");
            using(var reader=new BinaryReader(new MemoryStream(data.bytes)))
            {
                if(reader.ReadUInt32()!=0x31304743) throw new InvalidDataException("Guard motion version");
                var bank=new Clip[11];
                for(int i=0;i<bank.Length;i++) bank[i]=new Clip(reader);
                clips=bank;
            }
        }

        readonly Transform[] bones=new Transform[Joints];
        readonly Quaternion[] bind=new Quaternion[Joints], pose=new Quaternion[Joints];
        readonly Vector3 rest;
        readonly int first;
        readonly Transform actor,jaw;
        readonly Game.BoneArm bareArm;
        readonly float ankleHeight;
        readonly bool mirrorX;
        Vector3 offset;

        internal CryptMotion(Character ch,Game.BoneArm arm,bool zombie)
        {
            Load();
            first=zombie?5:0;
            actor=ch.go.transform;
            var human=ch.human;
            bareArm=arm;
            bones[0]=human.root;
            rest=bones[0].localPosition;
            bones[1]=human.Bone("spine03");
            bones[2]=human.Bone("neck01");
            bones[3]=human.Bone("head");
            jaw=bones[2].Find("Skull/Jaw");
            // Preserve handedness: the game attaches the sword to wrist.R,
            // even on rigs where the right shoulder is on negative X.
            mirrorX=human.Head("upperarm01.L").x>0;
            for(int i=0;i<4;i++) bind[i]=Quaternion.identity;
            for(int s=0;s<2;s++)
            {
                bool left=s==0;
                string tag=left?".L":".R";
                int a=4+s*3,l=10+s*3;
                bones[a]=human.Bone("upperarm01"+tag);
                bones[a+1]=human.Bone("lowerarm01"+tag);
                bones[a+2]=human.Bone("wrist"+tag);
                bones[l]=human.Bone("upperleg01"+tag);
                bones[l+1]=human.Bone("lowerleg01"+tag);
                bones[l+2]=human.Bone("foot"+tag);
                for(int k=0;k<2;k++)
                {
                    bind[a+k]=Quaternion.FromToRotation(human.Head((k==0?"lowerarm01":"wrist")+tag)-
                        human.Head((k==0?"upperarm01":"lowerarm01")+tag),left!=mirrorX?Vector3.left:Vector3.right);
                    bind[l+k]=Quaternion.FromToRotation(human.Head((k==0?"lowerleg01":"foot")+tag)-
                        human.Head((k==0?"upperleg01":"lowerleg01")+tag),Vector3.down);
                }
                bind[a+2]=bind[a+1]*bones[a+2].localRotation;
                bind[l+2]=Quaternion.identity;
            }
            ankleHeight=Mathf.Min(bones[12].position.y,bones[15].position.y)-actor.position.y;
        }

        void Layer(int id,float phase,float weight)
        {
            if(weight<=0) return;
            var c=clips[id];
            float f=Mathf.Clamp01(phase)*(Frames-1);
            int k=Mathf.Min(Frames-2,(int)f);
            float mix=f-k;
            var delta=Vector3.Lerp(c.offset[k],c.offset[k+1],mix);
            if(mirrorX) delta.x=-delta.x;
            offset=weight>=1?delta:Vector3.Lerp(offset,delta,weight);
            for(int i=0;i<Joints;i++)
            {
                int j=k*Joints+i;
                var q=Quaternion.Slerp(c.pose[j],c.pose[j+Joints],mix);
                if(mirrorX) { q.y=-q.y; q.z=-q.z; }
                pose[i]=weight>=1?q:Quaternion.Slerp(pose[i],q,weight);
            }
        }
        readonly float[] tired=new float[MotionTracks.Width];

        void TiredWalk(float stride,float walk,float free)
        {
            if(free<=0 || Captures.Bank==null) return;
            Captures.Bank.Sample(Take.Tired,stride,tired);
            float weight=walk*free;
            bones[1].rotation=Quaternion.AngleAxis(tired[9]*42*free,actor.right)*bones[1].rotation;
            bones[2].rotation=Quaternion.AngleAxis(Mathf.Clamp(tired[11]*23,0,15)*free,actor.right)*bones[2].rotation;
            for(int side=0;side<2;side++)
            {
                int a=4+3*side,l=10+3*side,k=6*side;
                Quaternion foot=bones[l+2].rotation;
                for(int j=0;j<2;j++)
                {
                    Vector3 arm=Captures.Direction(tired,12+k+j*3);
                    Vector3 leg=Captures.Direction(tired,24+k+j*3);
                    if(mirrorX) { arm.x=-arm.x; leg.x=-leg.x; }
                    Captures.Aim(bones[a+j],bones[a+j+1],actor.rotation*arm,weight*(first==0 && side==1?.32f:.84f));
                    Captures.Aim(bones[l+j],bones[l+j+1],actor.rotation*leg,weight*.93f);
                }
                bones[l+2].rotation=foot;
            }
        }

        internal void Apply(RatMaze.Hunter h,float now,float stride,float walk)
        {
            // UAL Sword_Idle / Walk_Loop / Sword_Attack / Hit_Chest / Death01.
            // RPG Unarmed injured idle + walk, attacks R1/R2, GetHitF1 and Death1.
            float t=now+h.id*.713f,age=now-h.hurt;
            Layer(first,Mathf.Repeat(t/clips[first].length,1),1);
            Layer(first+1,Mathf.Repeat(stride,1),walk);
            float swing=now-h.attack;
            float effort=0;
            if(swing>=0 && swing<RatMaze.GuardSwing)
            {
                int id=first==5 && !h.right?10:first+2;
                float hit=clips[id].contact;
                float u=swing<RatMaze.GuardImpact?hit*swing/RatMaze.GuardImpact:
                    Mathf.Lerp(hit,1,(swing-RatMaze.GuardImpact)/(RatMaze.GuardSwing-RatMaze.GuardImpact));
                effort=Mathf.SmoothStep(0,1,swing/.16f)*Mathf.SmoothStep(0,1,(RatMaze.GuardSwing-swing)/.2f);
                Layer(id,u,effort);
            }
            float dead=h.life>0?0:Mathf.SmoothStep(0,1,age/.14f);
            if(age>=0 && age<.38f)
                Layer(first+3,age/.38f,Mathf.SmoothStep(0,1,age/.055f)*Mathf.SmoothStep(0,1,(.38f-age)/.16f));
            Layer(first+4,age/.82f,dead);
            bones[0].localPosition=rest+offset*rest.y;
            for(int i=0;i<Joints;i++) bones[i].rotation=actor.rotation*pose[i]*bind[i];
            float reaction=age>=0 && age<.38f ? Mathf.SmoothStep(0,1,age/.055f)*Mathf.SmoothStep(0,1,(.38f-age)/.16f) : 0;
            TiredWalk(stride,walk,(1-effort)*(1-reaction)*(1-dead));
            // Match the captured jab to the existing guard hit, without
            // replacing the weapon motion or moving the gameplay capsule.
            if(first==5 && effort>0 && dead==0 && reaction==0 && Captures.Bank!=null)
            {
                float contact=RatMaze.GuardImpact;
                float phase=swing<contact ? .4f*swing/contact :
                    Mathf.Lerp(.4f,1,(swing-contact)/(RatMaze.GuardSwing-contact));
                Captures.Bank.Sample(Take.Punch,phase,tired);
                int a=h.right?7:4;
                for(int j=0;j<2;j++)
                {
                    Vector3 v=Captures.Direction(tired,12+j*3);
                    if(h.right ^ mirrorX) v.x=-v.x;
                    Captures.Aim(bones[a+j],bones[a+j+1],actor.rotation*v,effort*.48f);
                }
            }
            // Correct for leg length differences at the supporting foot, not during the fall.
            float gap=actor.position.y+ankleHeight-Mathf.Min(bones[12].position.y,bones[15].position.y);
            bones[0].position+=Vector3.up*(Mathf.Clamp(gap,-.14f,.14f)*(1-dead));
            if(jaw!=null) jaw.localRotation=Quaternion.Euler(12+4*Mathf.Sin(t*3)+17*effort+9*dead,0,0);
            bareArm?.Follow();
        }
    }
}
