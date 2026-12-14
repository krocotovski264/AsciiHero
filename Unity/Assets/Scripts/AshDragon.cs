using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    // Geometry is in metres. Bake the rigid surfaces once per joint so the ASCII
    // samples follow the skeleton, including both halves of each wing.
    internal sealed class AshDragon
    {
        internal readonly Transform root,head;
        readonly Transform chest,neck,jaw;
        readonly Transform[] wing=new Transform[2],fan=new Transform[2],tail=new Transform[10],legs=new Transform[4];
        readonly Material hide,belly,keratin,web,eye,coal;
        readonly Dictionary<Material,Surface> batches=new Dictionary<Material,Surface>();
        internal Vector3 Mouth=>head.TransformPoint(0,-.22f,1.53f);
        internal Vector3 Eye(int side)=>head.TransformPoint(.52f*side,.21f,.54f);
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);

        sealed class Surface
        {
            internal readonly List<Vector3> v=new List<Vector3>();
            internal readonly List<int> tri=new List<int>();
            internal void Strip(int a,int b,int c,int d)
            {tri.Add(a);tri.Add(b);tri.Add(c);tri.Add(c);tri.Add(d);tri.Add(a);}
        }
        Surface SurfaceOf(Material mat)
        {
            if(!batches.TryGetValue(mat,out var s)) batches.Add(mat,s=new Surface());
            return s;
        }
        // Tapered cross sections around a long axis. End caps are narrow rings
        // inset into the next segment, rather than holes at the joints.
        void Spar(Material mat,Vector3 a,Vector3 b,float ra,float rb,float aspect=1,float swell=0)
        {
            var s=SurfaceOf(mat);
            var axis=(b-a).normalized;
            var u=Vector3.Cross(Mathf.Abs(axis.y)>.96f?Vector3.forward:Vector3.up,axis).normalized;
            var v=Vector3.Cross(axis,u)*aspect;
            int n=ra+rb>.6f?14:8;
            for(int j=0;j<=6;j++)
            {
                float t=Mathf.Clamp01((j-1)*.25f);
                float r=j==0||j==6?.0005f:Mathf.Lerp(ra,rb,t)+swell*Mathf.Sin(t*Mathf.PI);
                int start=s.v.Count;
                for(int i=0;i<n;i++)
                {
                    float angle=i*2*Mathf.PI/n;
                    s.v.Add(Vector3.Lerp(a,b,t)+(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))*r);
                    if(j>0)
                    {
                        int p=start+i,q=start+(i+1)%n;
                        s.Strip(p-n,q-n,q,p);
                    }
                }
            }
        }
        void Bake(Transform anchor)
        {
            foreach(var pair in batches)
            {
                var m=new Mesh {name="Azhur "+anchor.name};
                m.SetVertices(pair.Value.v);m.SetTriangles(pair.Value.tri,0);
                m.uv=new Vector2[m.vertexCount];
                m.RecalculateNormals();MeshGen.AddGlyphUV(m,false);
                MeshGen.Obj(m,pair.Key,anchor,Vector3.zero,Quaternion.identity,true,"Scales");
            }
            batches.Clear();
        }
        static Transform Joint(Transform parent,string name,Vector3 p)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);t.localPosition=p;
            return t;
        }
        // Scalloped trailing edge. The spars share their endpoints with the
        // membrane. Camber peaks halfway between the articulated fingers.
        void Sail(Vector3 origin,Vector3 a,Vector3 b,float tuck)
        {
            var s=SurfaceOf(web);
            const int n=9;
            for(int j=0;j<=n;j++)
                for(int i=0;i<=n;i++)
                {
                    float t=(float)i/n,d=(float)j/n,curve=Mathf.Sin(t*Mathf.PI);
                    var p=Vector3.Lerp(origin,Vector3.Lerp(a,b,t),d*(1-curve*tuck*d));
                    p.y+=curve*(.32f*Mathf.Sin(d*Mathf.PI)+d*.08f);
                    int k=s.v.Count;s.v.Add(p);
                    if(i*j>0) s.Strip(k-n-2,k-n-1,k,k-1);
                }
        }
        internal AshDragon(Transform parent,Mats mats)
        {
            Material Skin(string key,uint c,uint glow,float cell)
            {
                var m=new Material(mats[key]);
                m.SetColor("_Color",Mats.Hex(c));m.SetColor("_EmissionColor",Mats.Hex(glow));
                m.SetFloat("_Cull",0);m.SetVector("_GlyphCell",new Vector4(cell,1.55f*cell,0,0));
                return m;
            }
            hide=Skin("PLATE",0x514254,0x080107,.061f);
            belly=Skin("LEATHER2",0x9e4f37,0x230500,.052f);
            keratin=Skin("BONE",0xe2be87,0x1d0c02,.035f);
            web=Skin("LEATHER2",0x982e30,0x280303,.094f);
            eye=Skin("BONE",0xffd865,0xff7907,.0135f);
            coal=Skin("HAIR",0x130d18,0,.026f);
            root=Joint(parent,"Azhur",Vector3.zero);
            chest=Joint(root,"Sternum",P(0,2.38f,0));
            Spar(hide,P(0,0,-2.36f),P(0,.15f,1.55f),.51f,.69f,1.07f,.54f);
            Spar(belly,P(0,-.42f,-1.7f),P(0,-.17f,1.68f),.42f,.6f,.87f,.37f);
            for(int i=0;i<11;i++)
            {
                float z=-2.2f+.32f*i,h=.55f+.54f*Mathf.Sin(.29f*i);
                Spar(hide,P(0,h-.19f,z),P(0,h+.5f,z-.48f),.22f,.002f);
                for(int s=-1;s<=1;s+=2)
                    Spar(belly,P(.4f*s,h-.24f,z),P((.86f+.36f*Mathf.Sin(.29f*i))*s,.11f,z-.21f),.071f,.01f);
            }
            Bake(chest);
            neck=Joint(chest,"Throat",P(0,.09f,1.08f));
            Spar(hide,P(0,0,0),P(0,1.38f,1.26f),.89f,.52f);
            Spar(hide,P(0,1.29f,1.14f),P(0,1.82f,2.23f),.56f,.44f);
            Spar(belly,P(0,-.26f,.39f),P(0,1.52f,2.38f),.58f,.33f);
            for(int i=0;i<6;i++) for(int s=-1;s<=1;s+=2)
            {
                float y=.29f*i,z=.29f*i;
                Spar(hide,P(.26f*s,y+.26f,z),P(.76f*s,y+.94f,z-.59f),.19f,.001f);
                Spar(keratin,P(.49f*s,y+.14f,z+.14f),P(.62f*s,y+.24f,z-.32f),.064f,.001f);
            }
            Bake(neck);
            head=Joint(neck,"Crown",P(0,1.74f,2.06f));
            Spar(hide,P(0,.03f,-.5f),P(0,.02f,.75f),.42f,.51f,.86f,.22f);
            Spar(hide,P(0,.04f,.47f),P(0,.0f,1.64f),.47f,.31f,.65f,-.05f);
            Spar(belly,P(0,-.14f,.38f),P(0,-.16f,1.6f),.44f,.31f,.25f);
            for(int s=-1;s<=1;s+=2)
            {
                Spar(keratin,P(.32f*s,.25f,.04f),P(.73f*s,.6f,-.86f),.23f,.136f);
                Spar(keratin,P(.73f*s,.6f,-.86f),P(.82f*s,1.29f,-1.59f),.14f,.001f);
                Spar(hide,P(.37f*s,.33f,.92f),P(.78f*s,.46f,-.14f),.067f,.165f);
                Spar(eye,P(.55f*s,.21f,.31f),P(.485f*s,.15f,.79f),.097f,.027f,1.14f);
                Spar(coal,P(.61f*s,.09f,.48f),P(.61f*s,.295f,.48f),.032f,.018f);
                Spar(coal,P(.25f*s,.12f,1.36f),P(.24f*s,.1f,1.65f),.068f,.048f);
                // Overlapping cheek plates protect the hinge and break up the jawline.
                for(int j=0;j<5;j++)
                {
                    float z=.62f+j*.172f;
                    Spar(hide,P(s*(.49f-.036f*j),.025f,z),P(s*(.43f-.036f*j),.15f,z+.26f),.086f,.021f);
                }
                for(int i=0;i<4;i++)
                    Spar(hide,P(.42f*s,.17f-i*.11f,.32f),P(s*(1.07f-i*.063f),.39f-.28f*i,-.88f+.12f*i),.145f,.002f);
                for(int i=0;i<10;i++)
                {
                    float z=.48f+.12f*i,x=s*(.4f-.011f*i);
                    Spar(keratin,P(x,-.13f,z),P(x*.93f,i==8?-.52f:-.34f,z-.06f),.065f,.001f);
                }
            }
            Spar(keratin,P(0,.2f,1.22f),P(0,.68f,1.63f),.138f,.002f);
            Bake(head);
            jaw=Joint(head,"Mandible",P(0,-.27f,.32f));
            Spar(hide,P(0,-.02f,-.24f),P(0,-.08f,1.24f),.47f,.297f,.44f);
            Spar(belly,P(0,.064f,0),P(0,-.025f,1.17f),.378f,.29f,.22f);
            for(int s=-1;s<=1;s+=2)
                for(int j=0;j<7;j++)
                    Spar(keratin,P(s*(.313f-j*.012f),0,.46f+j*.124f),P(s*(.312f-j*.012f),j==6?.22f:.11f,.41f+j*.124f),.043f,.001f);
            Bake(jaw);
            for(int i=0;i<2;i++)
            {
                int s=i==0?-1:1;
                wing[i]=Joint(chest,"Wing",P(.68f*s,.55f,.34f));
                var elbow=P(1.63f*s,1.61f,-.82f);var wrist=P(3.35f*s,2.28f,1.19f);
                Spar(hide,Vector3.zero,elbow,.37f,.219f);Spar(hide,elbow,wrist,.235f,.16f);
                Spar(keratin,wrist,wrist+P(.17f*s,.62f,.34f),.155f,.001f);
                Sail(elbow,Vector3.zero,wrist,0);
                Sail(Vector3.zero,wrist,P(.21f*s,-.17f,-2.3f),.11f);
                Bake(wing[i]);
                fan[i]=Joint(wing[i],"Pinions",wrist);
                Vector3[] tips={P(6.7f*s,-1.52f,-.69f),P(5.58f*s,-2.72f,-3.85f),
                    P(3.86f*s,-3.31f,-5.7f),P(1.35f*s,-3.54f,-6.02f),P(-1.11f*s,-3.02f,-5.33f),P(-3.14f*s,-2.45f,-3.49f)};
                for(int j=0;j<tips.Length;j++)
                {
                    var q=tips[j];Spar(hide,Vector3.zero,q,j==0?.18f:.104f,.011f);
                    Spar(keratin,q*.95f,q*1.05f,.043f,.001f);
                    if(j>0) Sail(Vector3.zero,tips[j-1],q,.19f);
                }
                Bake(fan[i]);
                for(int j=0;j<2;j++)
                {
                    var hip=P(.76f*s,2.36f,j==0?1.06f:-1.35f);
                    var knee=P(.55f*s,-1.03f,j==0?-.44f:.57f);
                    var ankle=P(.65f*s,-2.09f,j==0?.16f:-.29f);
                    legs[i+2*j]=Joint(root,"Haunch",hip);
                    Spar(hide,P(0,0,0),knee,j==0?.47f:.62f,.32f,1,.083f);
                    Spar(hide,knee,ankle,.32f,.21f);
                    Spar(hide,ankle,ankle+P(.02f*s,-.108f,.49f),.278f,.32f,.49f);
                    for(int toe=-1;toe<=1;toe++)
                        Spar(keratin,ankle+P(toe*.19f,-.14f,.36f),ankle+P(toe*.34f,-.26f,.97f-.15f*Mathf.Abs(toe)),.134f,.002f);
                    Bake(legs[i+2*j]);
                }
            }
            for(int i=0;i<tail.Length;i++)
            {
                tail[i]=Joint(i==0?chest:tail[i-1],"Spine",i==0?P(0,0,-2.07f):P(0,0,-.7f));
                float r=.61f-.055f*i;
                Spar(hide,P(0,0,.08f),P(0,0,-.78f),r,r-.055f);
                Spar(belly,P(0,r*.7f,-.25f),P(0,r*1.72f,-.72f),r*.3f,.001f);
                Bake(tail[i]);
            }
            GlyphLayer.Build(root.gameObject,trackPairs:false);
        }
        internal void Pose(float time,float flight,float crush,float inhale,float attack,float recoil,float beat)
        {
            float pulse=Mathf.Sin(time*2.7f);
            chest.localPosition=P(0,2.38f+.075f*pulse-.52f*crush+.18f*inhale,0);
            chest.localRotation=Quaternion.Euler(7*flight-5*recoil,0,0);
            neck.localRotation=Quaternion.Euler(9+flight*18-19*inhale+attack*15-recoil*21,4*pulse-16*recoil,3*pulse);
            head.localRotation=Quaternion.Euler(4+inhale*7-flight*25-attack*9,3*Mathf.Cos(time*2),3*pulse+recoil*15);
            jaw.localRotation=Quaternion.Euler(2+2*pulse+20*inhale+30*attack+13*recoil,0,0);
            for(int i=0;i<2;i++)
            {
                float s=i==0?-1:1;
                wing[i].localRotation=Quaternion.Euler(0,s*(32*(1-flight)-25*inhale),s*(flight*24*Mathf.Sin(beat)+7*inhale-8*crush+3*pulse));
                fan[i].localRotation=Quaternion.Euler(0,s*(17*(1-flight)-14*inhale),s*(flight*17*Mathf.Sin(beat-.91f)+4*inhale+3*Mathf.Sin(time*2.7f-.65f)));
                legs[i].localRotation=Quaternion.Euler(49*flight,0,0);
                legs[2+i].localRotation=Quaternion.Euler(67*flight,0,0);
            }
            for(int i=0;i<tail.Length;i++)
                tail[i].localRotation=Quaternion.Euler((i==0?-18:2)*(1-flight)+2*Mathf.Sin(time*2.2f-.49f*i),5*Mathf.Sin(time*1.85f-.41f*i)+3,0);
        }
    }
}
