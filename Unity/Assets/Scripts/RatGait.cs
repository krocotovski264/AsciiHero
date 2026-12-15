using UnityEngine;
using System.IO;

namespace AsciiHero
{
    // Rest-space segment frames. Each segment has an independent rotation so
    // the elbows, hocks, neck and tail can compensate for the spine pitching.
    internal sealed partial class RatGait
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
            // Asymmetric, torn ear rim and a dropped mandible in the rest mesh.
            // Keep the eye sockets fixed so the inset eyes track the head.
            var vertices=a.mesh.vertices;
            for(int i=0;i<vertices.Length;i++)
            {
                if(weights[i].boneIndex0!=3) continue;
                var v=vertices[i]-a.joints[3];
                float ear=Mathf.SmoothStep(0,1,(Mathf.Abs(v.x)-.115f)/.075f)*Mathf.Clamp01((.12f-v.z)*10);
                float notch=Mathf.Clamp01(1-Mathf.Abs(v.y-.159f)/.029f);
                v.x*=1-ear*(.15f+(v.x>0?.23f*notch:0));
                v.y-=ear*(v.x>0?.049f:.019f);
                float snout=Mathf.SmoothStep(0,1,(v.z-.15f)/.15f);
                v.y+=snout*Mathf.Lerp(-.046f,.008f,Mathf.Clamp01((v.y+.045f)/.03f));
                v.z+=snout*.018f;
                vertices[i]=a.joints[3]+v;
            }
            a.mesh.vertices=vertices;
            a.mesh.RecalculateBounds();
            MeshGen.AddGlyphUV(a.mesh,false);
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
        readonly Transform[] blades=new Transform[2];
        Transform heavy,hood,rag,jaw;
        static Mesh eye,fang,lip,wrap,crest;

        // Pose-space additions on the Meshy skeleton. Rigid armour follows each
        // segment separately so the shoulder caps stay clear of flexing elbows.
        void Dress(Mats m)
        {
            if(!eye)
            {
                eye=MeshGen.Sphere(.023f,9,6);
                fang=MeshGen.Cylinder(.004f,.02f,.092f,7);
                lip=MeshGen.Sphere(.067f,10,7);
                wrap=MeshGen.Torus(.147f,.034f,15,6);
                crest=MeshGen.Cylinder(.046f,.002f,.139f,7);
            }
            var leather=m.Tint("LEATHER2",0x6d3926);
            var rust=m.Tint("PLATE",0x9b8064);
            var cloth=m.Tint("LINEN",0x9b3122);
            var dark=m.Tint("HAIR",0x342326);
            var head=bones[3];
            Transform Add(Mesh mesh,Material mat,Transform parent,Vector3 at,Vector3 angles,Vector3 size)
            {
                var t=MeshGen.Obj(mesh,mat,parent,at,Quaternion.Euler(angles),false,"Warren kit").transform;
                t.localScale=size;
                return t;
            }
            // Broken lower jaw, uneven incisors and heavy brows.
            jaw=Add(lip,dark,head,new Vector3(0,-.071f,.171f),new Vector3(12,0,0),new Vector3(1.16f,.6f,1.66f));
            Add(lip,leather,head,new Vector3(0,-.094f,.165f),new Vector3(15,0,-6),new Vector3(1.12f,.48f,1.62f));
            hood=Add(lip,leather,head,new Vector3(0,.1f,.024f),Vector3.zero,new Vector3(2.48f,1.77f,2.25f));
            heavy=Character.Salvage(m,"Helmet",head,new Vector3(0,.102f,.035f),new Vector3(.303f,.264f,.31f),Quaternion.Euler(-14,0,0),rust);
            Add(crest,rust,heavy,new Vector3(0,.172f,.037f),new Vector3(-19,0,-7),Vector3.one);
            Character.Salvage(m,"Cuirass",bones[1],new Vector3(0,.029f,0),new Vector3(.437f,.396f,.32f),Quaternion.identity,leather);
            rag=Add(wrap,cloth,bones[2],new Vector3(0,.015f,.024f),new Vector3(17,0,-9),new Vector3(1.1f,1.37f,1));
            Add(wrap,leather,bones[0],new Vector3(0,.051f,0),new Vector3(0,0,-12),new Vector3(1.24f,.83f,.96f));
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1:1;
                int a=4+7*side;
                Add(eye,m.Tint("EYE",0xfdb04e,0xb72d08),head,new Vector3(sign*.105f,.068f,.162f),Vector3.zero,new Vector3(1,1.1f,1.25f));
                Add(lip,dark,head,new Vector3(sign*.095f,.092f,.152f),new Vector3(0,sign*27,sign*18),new Vector3(.94f,.31f,.42f));
                Add(fang,m["BONE"],head,new Vector3(sign*.024f,-.049f,.286f),new Vector3(-12,0,sign*12),new Vector3(1,side==0?1.19f:.87f,1));
                Add(fang,m["BONE"],head,new Vector3(sign*.054f,-.065f,.216f),new Vector3(156,0,sign*15),Vector3.one*.73f);
                var cap=Character.Salvage(m,"Shoulder",bones[a],new Vector3(.027f*sign,0,0),
                    new Vector3(.218f,.21f,.226f),Quaternion.Euler(0,0,sign*90),side==0?rust:leather);
                Add(crest,rust,cap,new Vector3(0,.143f,.015f),new Vector3(9,0,0),Vector3.one*.83f);
                Character.Salvage(m,"Bracer",bones[a+1],new Vector3(.108f*sign,0,0),new Vector3(.115f,.174f,.112f),Quaternion.Euler(0,0,sign*90),rust);
                Add(wrap,cloth,bones[a+5],new Vector3(0,-.135f,.021f),new Vector3(-12,0,0),new Vector3(.36f,.61f,.39f));
                blades[side]=Character.Salvage(m,"KnightSword",bones[a+2],new Vector3(sign*.109f,0,0),Vector3.one,Quaternion.identity,m["STEEL"]);
            }
        }
        int look=-1;
        internal void Outfit(bool veteran,int id)
        {
            int key=(veteran?100:0)+id;
            if(look==key) return;
            look=key;
            heavy.gameObject.SetActive(veteran);
            hood.gameObject.SetActive(!veteran && id%2==0);
            rag.gameObject.SetActive(veteran || id%3!=0);
            root.localScale=Vector3.one*(veteran?1.04f:.86f+.033f*(id%4));
            blades[0].localScale=new Vector3(.6f,.37f,.64f);
            blades[1].localScale=veteran || id%2==0?new Vector3(.85f,.74f,.85f):new Vector3(.63f,.41f,.68f);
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
            Dress(mats);
            GlyphLayer.Build(root.gameObject,trackPairs:false);
        }
        internal void Reset(Vector3 p,float yaw)
        {
            stride=run=0; suspension=null;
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
            float t=Mathf.Repeat(stride+phase,1),swing=Mathf.Clamp01((t-.27f)/.73f);
            float z=t<.27f?.5f-t/.27f:Mathf.SmoothStep(-.5f,.5f,swing);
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
            stride=Mathf.Repeat(stride+dist/1.52f,1);
            float w=stride*Mathf.PI*2;
            float idle=Mathf.Repeat(now/2.933f,1);
            Vector3 Track(int i)=>Vector3.Slerp(Vector3.Slerp(Sample(0,idle,i),Sample(right?3:2,attack,i),strike),Sample(1,hurt,i),recoil);
            float twist=Mathf.Atan2(Track(2).z,-Track(2).x)*Mathf.Rad2Deg;
            // Rear pair drives off, brief suspension, front pair catches the body.
            // Offset contralateral feet slightly within each pair, unlike a trot.
            float flight=Mathf.Max(0,Mathf.Sin((stride-.216f)*Mathf.PI/.36f));
            float heave=run*(.118f*flight-.041f*Mathf.Cos(w*2-1.6f));
            var hips=new Vector3(.033f*Mathf.Sin(w)*run,.63f-.178f*low+heave+.009f*Mathf.Sin(now*4),-.19f*low);
            root.SetPositionAndRotation(p+Vector3.up*(.15f*death),Quaternion.Euler(0,yaw,0)*Quaternion.Euler(0,0,89*death));
            float pitch=Mathf.Lerp(37,78,low)-run*10*Mathf.Sin(w-.22f)-recoil*22;
            var waist=Quaternion.Euler(pitch*Mathf.Lerp(.72f,.96f,low),twist*.18f,run*4*Mathf.Sin(w));
            var spine=Quaternion.Euler(pitch+9+7*Track(0).z+run*13*Mathf.Cos(w+.8f),0,run*4*Mathf.Sin(w))*Quaternion.Euler(0,twist*.8f,0);
            Place(0,hips,waist); Place(1,Next(0),spine);
            Place(2,Next(1),Quaternion.Euler(10+low*8,twist*.24f,0));
            Place(3,Next(2),Quaternion.Euler(7+4*Mathf.Cos(w*2)*run-18*recoil+6*Track(1).z,6*Mathf.Sin(now*2.7f)+twist*.2f,3*Mathf.Cos(now*3)));
            for(int side=0;side<2;side++)
            {
                int i=4+side*7; float s=side==0?-1:1;
                var hip=hips+waist*(rest[i+3]-rest[0]);
                var ankle=new Vector3(.157f*s,.111f,.052f*s)+Step(.047f*side,-.19f,.41f,.22f)*low;
                var hock=ankle+Quaternion.Euler(-22*low,0,0)*(rest[i+5]-rest[i+6]);
                Bend(i+3,hip,hock,new Vector3(.49f*s,0,1),0,Vector3.down,Vector3.down);
                Place(i+5,Next(i+4),Quaternion.FromToRotation(rest[i+6]-rest[i+5],ankle-Next(i+4)));
                Place(i+6,Next(i+5),Quaternion.Euler(0,12*s,0));
                var shoulder=bones[2].localPosition+spine*(rest[i]-rest[2]);
                var wrist=new Vector3(.22f*s,.16f,0)+Step(.048f*side+.455f,.34f,.41f,.19f);
                int c=3+side*2;
                var guard=new Vector3(.28f*s,-.93f,.18f).normalized;
                float action=Mathf.Max(strike,recoil);
                var upper=Vector3.Slerp(guard,Track(c),.13f+.87f*action);
                var fore=Vector3.Slerp(new Vector3(-s*.23f,.23f,.94f),Track(c+1),.13f+.87f*action);
                Bend(i,shoulder,wrist,new Vector3(.55f*s,0,-1),1-low,upper,fore);
                var hand=Vector3.Slerp(fore,new Vector3(.06f*s,-.68f,.73f),low);
                Place(i+2,Next(i+1),Quaternion.FromToRotation(Vector3.right*s,hand));
                // Keep steel swept back outside the paws while bounding.
                float extend=right==(side==1)?strike:0;
                var dir=Vector3.Slerp(new Vector3(s*.54f,.55f-extend*.42f,.77f),
                    new Vector3(.42f*s,.25f,-.94f),low);
                blades[side].rotation=Quaternion.LookRotation(root.right*s,root.TransformDirection(dir));
            }
            jaw.localRotation=Quaternion.Euler(11+14*strike+4*Mathf.Sin(now*8),0,-5);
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
