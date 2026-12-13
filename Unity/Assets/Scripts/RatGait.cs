using UnityEngine;
using System.IO;

namespace AsciiHero
{
    // Rest-space segment frames. Each segment has an independent rotation so
    // the elbows, hocks, neck and tail can compensate for the spine pitching.
    internal sealed class RatGait
    {
        const int Count=25;
        static Vector3[] gestures;
        readonly Vector3[] rest;
        readonly Transform[] bones;
        internal readonly Transform root;
        float stride,run;
        Vector3 last;
        internal static void Bind(CampaignModels.Asset a,BinaryReader reader)
        {
            a.joints=new Vector3[Count];
            a.parents=new int[Count];
            var bind=new Matrix4x4[Count];
            for(int i=0;i<Count;i++)
            {
                a.parents[i]=-1;
                a.joints[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                bind[i]=Matrix4x4.Translate(-a.joints[i]);
            }
            var weights=new BoneWeight[a.mesh.vertexCount];
            for(int i=0;i<weights.Length;i++)
            {
                var w=new BoneWeight { boneIndex0=reader.ReadByte(),boneIndex1=reader.ReadByte(),boneIndex2=reader.ReadByte(),boneIndex3=reader.ReadByte() };
                float a0=reader.ReadByte(),a1=reader.ReadByte(),a2=reader.ReadByte(),a3=reader.ReadByte();
                float sum=a0+a1+a2+a3;
                w.weight0=a0/sum; w.weight1=a1/sum; w.weight2=a2/sum; w.weight3=a3/sum;
                weights[i]=w;
            }
            a.mesh.bindposes=bind; a.mesh.boneWeights=weights;
            // 41 samples of seven unit directions, after forward kinematics.
            // Universal Animation Library: Crouch_Idle_Loop, Hit_Chest.
            // RPG Animations GLB FREE: UnarmedAttackL1, UnarmedAttackR1.
            using(var r=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("RatMountain/Gestures").bytes)))
            {
                gestures=new Vector3[4*41*7];
                for(int i=0;i<gestures.Length;i++) gestures[i]=new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16()).normalized;
            }
        }
        internal RatGait(Transform parent,Mats mats,Vector3 position)
        {
            root=new GameObject("Warren stalker").transform;
            root.SetParent(parent,false);
            root.position=last=position;
            var model=CampaignModels.Load("Stalker",mats,CampaignModels.Form.Stalker);
            rest=model.joints;
            var skin=new GameObject("Warren skin").transform;
            skin.SetParent(root,false);
            bones=CampaignModels.Attach(model,skin);
            GlyphLayer.Build(root.gameObject,trackPairs:false);
        }
        internal void Reset(Vector3 p,float yaw)
        {
            stride=run=0;
            last=p;
            root.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));
            root.gameObject.SetActive(true);
        }
        static Vector3 Sample(int clip,float t,int channel)
        {
            float frame=Mathf.Clamp01(t)*40;
            int k=Mathf.Min(39,(int)frame);
            int i=(41*clip+k)*7+channel;
            return Vector3.Lerp(gestures[i],gestures[i+7],frame-k).normalized;
        }
        void Place(int i,Vector3 p,Quaternion q)
        {
            bones[i].localPosition=p;
            bones[i].localRotation=q;
        }
        Vector3 Next(int i)=>bones[i].localPosition+bones[i].localRotation*(rest[i+1]-rest[i]);
        // Two rigid links, with the pole choosing the anatomical side of the joint.
        void Bend(int i,Vector3 start,Vector3 end,Vector3 pole,float blend,Vector3 upper,Vector3 lower)
        {
            var a=rest[i+1]-rest[i];var b=rest[i+2]-rest[i+1];
            float l=a.magnitude,r=b.magnitude;
            var n=(end-start).normalized;
            float d=Mathf.Clamp((end-start).magnitude,Mathf.Abs(l-r)+.001f,l+r-.001f);
            float u=(l*l+d*d-r*r)/(2*d);
            var elbow=n*u+Vector3.ProjectOnPlane(pole,n).normalized*Mathf.Sqrt(Mathf.Max(0,l*l-u*u));
            var v1=Vector3.Slerp(elbow.normalized,upper,blend);
            var v2=Vector3.Slerp((n*d-elbow).normalized,lower,blend);
            Place(i,start,Quaternion.FromToRotation(a,v1));
            Place(i+1,Next(i),Quaternion.FromToRotation(b,v2));
        }
        // Keep each paw fixed relative to the ground during the support phase.
        Vector3 Step(float phase,float baseZ,float reach,float lift)
        {
            float t=Mathf.Repeat(stride+phase,1),swing=Mathf.Clamp01((t-.36f)/.64f);
            float z=t<.36f?.5f-t/.36f:Mathf.SmoothStep(-.5f,.5f,swing);
            return new Vector3(0,lift*Mathf.Sin(swing*Mathf.PI),baseZ+z*reach);
        }
        internal void Pose(float dt,Vector3 p,float yaw,float now,float emerge,float attack,bool right,float hurt,float death)
        {
            float dist=Mathf.Min(.4f,(p-last).magnitude);last=p;
            float speed=dist/Mathf.Max(.001f,dt);
            float strike=Mathf.SmoothStep(0,1,Mathf.Min(attack,1-attack)*6);
            float recoil=Mathf.SmoothStep(0,1,Mathf.Min(hurt,1-hurt)*6);
            run=Mathf.MoveTowards(run,Mathf.Clamp01(speed/1.8f)*(1-strike)*(1-recoil),dt*6.5f);
            float low=Mathf.Max(run,1-emerge);
            stride=Mathf.Repeat(stride+dist/1.28f,1);
            float w=stride*Mathf.PI*2;
            float idle=Mathf.Repeat(now/2.933f,1);
            Vector3 Track(int i)=>Vector3.Slerp(Vector3.Slerp(Sample(0,idle,i),Sample(right?3:2,attack,i),strike),Sample(1,hurt,i),recoil);
            float twist=Mathf.Atan2(Track(2).z,-Track(2).x)*Mathf.Rad2Deg;
            float heave=run*(.052f*Mathf.Sin(2*w-.45f)+.024f*Mathf.Cos(w));
            var hips=new Vector3(.033f*Mathf.Sin(w)*run,.69f-.225f*low+heave+.009f*Mathf.Sin(now*4),-.19f*low);
            root.SetPositionAndRotation(p+Vector3.up*(.15f*death),Quaternion.Euler(0,yaw,0)*Quaternion.Euler(0,0,89*death));
            float pitch=Mathf.Lerp(23,78,low)+run*6*Mathf.Cos(w*2)-recoil*22;
            var waist=Quaternion.Euler(pitch*Mathf.Lerp(.72f,.96f,low),twist*.18f,run*4*Mathf.Sin(w));
            var spine=Quaternion.Euler(pitch+9+7*Track(0).z,0,run*5*Mathf.Sin(w))*Quaternion.Euler(0,twist*.8f,0);
            Place(0,hips,waist); Place(1,Next(0),spine);
            Place(2,Next(1),Quaternion.Euler(10+low*8,twist*.24f,0));
            Place(3,Next(2),Quaternion.Euler(7+4*Mathf.Cos(w*2)*run-18*recoil+6*Track(1).z,6*Mathf.Sin(now*2.7f)+twist*.2f,3*Mathf.Cos(now*3)));
            for(int side=0;side<2;side++)
            {
                int i=4+side*7; float s=side==0?-1:1;
                var hip=hips+waist*(rest[i+3]-rest[0]);
                var ankle=new Vector3(.157f*s,.111f,.052f*s)+Step(side*.5f,-.19f,.46f,.19f)*low;
                var hock=ankle+Quaternion.Euler(-22*low,0,0)*(rest[i+5]-rest[i+6]);
                Bend(i+3,hip,hock,new Vector3(.49f*s,0,1),0,Vector3.down,Vector3.down);
                Place(i+5,Next(i+4),Quaternion.FromToRotation(rest[i+6]-rest[i+5],ankle-Next(i+4)));
                Place(i+6,Next(i+5),Quaternion.Euler(0,12*s,0));
                var shoulder=bones[2].localPosition+spine*(rest[i]-rest[2]);
                var wrist=new Vector3(.22f*s,.16f,0)+Step(.5f*side+.43f,.34f,.46f,.18f);
                int c=3+side*2;
                var guard=new Vector3(.28f*s,-.93f,.18f).normalized;
                float action=Mathf.Max(strike,recoil);
                var upper=Vector3.Slerp(guard,Track(c),.13f+.87f*action);
                var fore=Vector3.Slerp(new Vector3(-s*.23f,.23f,.94f),Track(c+1),.13f+.87f*action);
                Bend(i,shoulder,wrist,new Vector3(.55f*s,0,-1),1-low,upper,fore);
                var hand=Vector3.Slerp(fore,new Vector3(.06f*s,-.68f,.73f),low);
                Place(i+2,Next(i+1),Quaternion.FromToRotation(Vector3.right*s,hand));
            }
            var tail=hips+Quaternion.Euler(16,0,0)*(rest[18]-rest[0]);
            for(int i=18;i<Count;i++)
            {
                float f=(i-18)/6f;
                Vector3 axis=i==24?new Vector3(-.035f,-.03f,-.03f):rest[i+1]-rest[i];
                float sway=.31f*Mathf.Sin(now*3-5*f)+.24f*run*Mathf.Sin(w-4*f);
                var dir=new Vector3(sway,Mathf.Max(-.87f+f*.42f,(.064f-tail.y)/axis.magnitude)+.09f*Mathf.Sin(now*4-7*f),-1);
                Place(i,tail,Quaternion.FromToRotation(axis,dir));
                if(i<24) tail=Next(i);
            }
        }
    }
}
