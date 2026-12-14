using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AsciiHero
{
    // One compressed surface per set, with six independent triangle lists.
    // Positions are in units of model height. Shoulder, wrist and leg landmarks
    // are measured per model, excluding horns, mantles and wings.
    internal sealed class ArmourArt
    {
        static readonly Dictionary<int,ArmourArt> cache=new Dictionary<int,ArmourArt>();
        internal readonly Material material;
        internal readonly byte[] panels;
        internal readonly Mesh[] parts=new Mesh[6];
        internal readonly float hip,shoulder,neck,halfWidth,wrist,leg;
        internal static ArmourArt For(Relic item,Mats mats)
        {
            if(!cache.TryGetValue(item.culture,out var art))
                cache[item.culture]=art=new ArmourArt(item.Set,mats);
            return art;
        }
        ArmourArt(Suit suit,Mats mats)
        {
            var data=Resources.Load<TextAsset>("Armour/"+suit.key);
            using(var r=new BinaryReader(new MemoryStream(data.bytes)))
            {
                if(r.ReadUInt32()!=0x314d5241) throw new InvalidDataException(suit.key);
                int count=r.ReadInt32(),remaining=3*r.ReadInt32();
                hip=r.ReadSingle();shoulder=r.ReadSingle();neck=r.ReadSingle();
                halfWidth=r.ReadSingle();wrist=r.ReadSingle();leg=r.ReadSingle();
                var map=new Texture2D(2,2,TextureFormat.RGB24,true);
                if(!map.LoadImage(r.ReadBytes(r.ReadInt32()),true)) throw new InvalidDataException(suit.key);
                material=new Material(mats["PLATE"]){name=suit.key,color=Color.white,mainTexture=map};
                var n=new Vector3[count];var uv=new Vector2[count];
                var raw=new ArmourPanels.Point[count];
                for(int i=0;i<count;i++)
                {
                    raw[i]=new ArmourPanels.Point(r.ReadInt16(),r.ReadInt16(),r.ReadInt16());
                }
                for(int i=0;i<count;i++) n[i]=new Vector3(r.ReadSByte(),r.ReadSByte(),r.ReadSByte()).normalized;
                for(int i=0;i<count;i++) uv[i]=new Vector2(r.ReadInt16(),r.ReadInt16())/10000;
                var faces=new int[6][];
                for(int j=0;j<6;j++)
                {
                    var list=faces[j]=new int[r.ReadInt32()];remaining-=list.Length;
                    for(int i=0;i<list.Length;i++) list[i]=r.ReadUInt16();
                }
                var mask=ArmourPanels.Split(suit.key,raw,faces);
                for(int j=0;j<6;j++)
                {
                    var indices=faces[j];
                    // Slots may share original vertices. Keep the seams of adjacent parts intact.
                    var shape=j>=1 && j<=4?(ArmourPanels.Point[])raw.Clone():raw;
                    ArmourPanels.FitLimb(suit.key,j,shape,indices,hip,halfWidth,wrist);
                    var remap=new Dictionary<int,int>();
                    var v=new List<Vector3>();var normals=new List<Vector3>();var tex=new List<Vector2>();
                    for(int i=0;i<indices.Length;i++)
                    {
                        int id=indices[i];
                        if(!remap.TryGetValue(id,out int local))
                        {
                            remap[id]=local=v.Count;
                            var q=shape[id];
                            v.Add(new Vector3(q.x,q.y,q.z)*(1.8f/30000));normals.Add(n[id]);tex.Add(uv[id]);
                        }
                        indices[i]=local;
                    }
                    if(j==5)
                    {
                        panels=new byte[v.Count];
                        foreach(var pair in remap) panels[pair.Value]=mask[pair.Key];
                    }
                    var mesh=parts[j]=new Mesh{name=suit.key+j};
                    mesh.SetVertices(v);mesh.SetNormals(normals);mesh.SetUVs(0,tex);
                    mesh.triangles=indices;mesh.RecalculateTangents();MeshGen.AddGlyphUV(mesh,false);
                }
                if(remaining!=0) throw new InvalidDataException(suit.key);
            }
            Resources.UnloadAsset(data);
        }
        internal static GameObject Display(Transform parent,Relic item,Mats mats,bool solo)
        {
            var art=For(item,mats);var mesh=art.parts[item.slot];
            var group=new GameObject(item.Title);
            group.transform.SetParent(parent,false);
            MeshGen.Obj(mesh,art.material,group.transform,solo?-mesh.bounds.center:.18f*Vector3.up,Quaternion.identity,false,mesh.name);
            if(solo)
            {
                Vector3 size=mesh.bounds.size;
                group.transform.localScale=Vector3.one*(1.12f/Mathf.Max(size.x,size.y,size.z));
            }
            return group;
        }
    }

    public partial class Character
    {
        internal readonly GameObject[] dressed=new GameObject[6];
        internal readonly Relic[] fitted=new Relic[6];
        internal List<Renderer> undressed;
        internal Garment garment;
        internal void BindPiece(Relic part)
        {
            var art=ArmourArt.For(part,mats);int slot=part.slot;
            var mesh=Object.Instantiate(art.parts[slot]);
            var vertices=mesh.vertices;var weights=new BoneWeight[vertices.Length];
            Vector3 Joint(string name)=>human.Head(name);
            float hip=Joint("upperleg01.L").y,neck=Joint("neck01").y;
            float tall=human.Tail("head").y;
            int BoneId(string name)=>HumanDB.BI[name];
            BoneWeight Blend(string a,string b,float t)
            {
                float w=Mathf.SmoothStep(0,1,t);
                return new BoneWeight{boneIndex0=BoneId(a),boneIndex1=BoneId(b),weight0=1-w,weight1=w};
            }
            string left=Joint("upperarm01.L").x<0?".L":".R";
            for(int i=0;i<vertices.Length;i++)
            {
                Vector3 v=vertices[i]/1.8f;
                float x=Mathf.Abs(v.x);
                string side=v.x<0?left:(left==".L"?".R":".L");
                Vector3 upper=Joint("upperarm01"+side),knee=Joint("lowerleg01"+side);
                Vector3 thigh=Joint("upperleg01"+side),foot=Joint("foot"+side);
                float y=v.y<art.hip?hip*v.y/art.hip:
                    v.y<art.neck?Mathf.Lerp(hip,neck,Mathf.InverseLerp(art.hip,art.neck,v.y)):
                    neck+(v.y-art.neck)*tall;
                var point=new Vector3(v.x*tall,y,v.z*tall);
                BoneWeight weight;
                if(slot==0) weight=Blend("neck01","head",Mathf.InverseLerp(art.neck-.03f,art.neck+.035f,v.y));
                else if(slot==1 || slot==2)
                {
                    var elbow=Joint("lowerarm01"+side);var hand=Joint("wrist"+side);
                    float t=(x-art.halfWidth)/(art.wrist-art.halfWidth);
                    var centre=t<.5f?Vector3.LerpUnclamped(upper,elbow,2*t):Vector3.LerpUnclamped(elbow,hand,2*t-1);
                    // Rotate the T-pose cross section into the bind pose. Leaving it
                    // vertical squeezes the arm when the rest pose slopes down.
                    var axis=Vector3.Lerp((elbow-upper).normalized,(hand-elbow).normalized,Mathf.SmoothStep(0,1,(t-.39f)/.22f));
                    var align=Quaternion.FromToRotation(Vector3.right*Mathf.Sign(v.x),axis);
                    var offset=align*new Vector3(0,(v.y-art.shoulder)*tall,v.z*tall);
                    point=Vector3.Lerp(point,centre+offset,Mathf.InverseLerp(-.04f,.18f,t));
                    weight=t<.75f?Blend("upperarm01"+side,"lowerarm01"+side,(t-.39f)/.22f):
                        Blend("lowerarm01"+side,"wrist"+side,(t-.89f)/.18f);
                }
                else if(slot==3 || slot==4)
                {
                    float t=1-v.y/art.hip;
                    var centre=t<.48f?Vector3.Lerp(thigh,knee,t/.48f):Vector3.Lerp(knee,foot,(t-.48f)/.45f);
                    var target=centre+new Vector3((x-art.leg)*Mathf.Sign(v.x)*tall,0,v.z*tall);
                    target.y=t>.93f?foot.y*(1-t)/.07f:centre.y;
                    point=Vector3.Lerp(point,target,Mathf.InverseLerp(.08f,.48f,t));
                    weight=t<.72f?Blend("upperleg01"+side,"lowerleg01"+side,(t-.37f)/.22f):
                        Blend("lowerleg01"+side,"foot"+side,(t-.82f)/.15f);
                }
                else weight=Blend("spine04","spine02",Mathf.InverseLerp(art.hip,art.shoulder,v.y));
                vertices[i]=point;weights[i]=weight;
            }
            mesh.vertices=vertices;mesh.boneWeights=weights;mesh.bindposes=human.bindposes;
            mesh.RecalculateBounds();mesh.RecalculateNormals();mesh.RecalculateTangents();MeshGen.AddGlyphUV(mesh,false);
            var root=dressed[slot]=new GameObject("Equipment"+slot);
            root.transform.SetParent(model,false);
            var skin=AddSkinned(mesh,"PLATE","Armour");
            skin.transform.SetParent(root.transform,false);skin.sharedMaterial=art.material;
            if(slot==5) garment=new Garment(this,root.transform,skin,art.panels,vertices,weights);
            GlyphLayer.Build(root,trackPairs:false);
            fitted[slot]=part;
        }
    }
}
