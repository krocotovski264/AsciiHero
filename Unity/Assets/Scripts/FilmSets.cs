using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    internal sealed partial class RatMaze
    {
        // A short, repeatable fork of Rat Mountain. The actual burrow gate and
        // stalker rigs run against the shot clock, independent of raid AI/saves.
        internal sealed class Passage
        {
            internal readonly Transform root;
            readonly Gate gate;
            readonly RatGait[] pack=new RatGait[3];
            internal readonly Light[] lanterns=new Light[4];
            internal Passage(Transform parent,Mats m)
            {
                root=Group(parent,Vector3.zero,"Rat Mountain");
                var rock=m.Big(m["WETROCK"]);var dirt=m["CAVEFLOOR"];
                var shale=CaveProp("boulder_b");var granite=CaveProp("boulder_a");
                var amber=m.Mid(m.Tint("GLOWSHROOM",0x6ccaa3,0x317d6b));
                var bone=m.Mid(m["BONE"]);var cap=MeshGen.Sphere(.11f,7,5);
                var rng=new System.Random(580);
                float Roll()=>(float)rng.NextDouble();
                Box(root,dirt,0,-.12f,4,16,.24f,29);
                Box(root,rock,0,4.52f,4,16,.46f,29);
                Box(root,rock,0,2,17,16,5,1);
                Box(root,rock,0,2,-9,16,5,1);
                for(int s=-1;s<=1;s+=2)
                {
                    Box(root,rock,s*7.7f,2,4,1,5,29);
                    for(int i=-4;i<=8;i++)
                    {
                        // Cross tunnels leave the narrow run on alternate sides.
                        if(i==(s<0?4:6) || i==(s<0?-2:1)) continue;
                        float x=(i>=3 || i<=-2?1.57f:3.64f);
                        float z=i*2;
                        Box(root,rock,s*(x+1.53f),2,z,2.52f,4.5f,2.03f);
                        for(int j=0;j<4;j++)
                        {
                            var stone=Roll()>.45f?shale:granite;
                            var q=MeshGen.Obj(stone,rock,root,Vector3.zero,Quaternion.identity,true,"Outcrop").transform;
                            var size=stone.bounds.size;
                            q.localScale=new Vector3((1.1f+.48f*Roll())/size.x,1.8f/size.y,2.65f/size.z);
                            q.localRotation=Quaternion.Euler(12*Roll(),24*Roll()-12,16*Roll()-8);
                            q.localPosition=new Vector3(s*(x+.47f),j*1.25f+.18f,z)-q.localRotation*Vector3.Scale(q.localScale,stone.bounds.center);
                        }
                        if(i%3==0) Prop("Skull",root,bone,new Vector3(s*(x-.77f),.018f,z),.39f,90*s);
                        if(i%4==0) Prop("Nest",root,m.Mid(m["WOOD"]),new Vector3(s*(x-.36f),0,z+.55f),.62f,i*33);
                        for(int j=0;j<6;j++)
                        {
                            float r=.42f+Roll();
                            var q=MeshGen.Obj(cap,amber,root,new Vector3(s*(x-.36f-.44f*Roll()),.09f*r,z+Roll()-.6f),
                                Quaternion.Euler(0,0,s*22),false,"Glowcap").transform;
                            q.localScale=new Vector3(r,r*.85f,r);
                        }
                    }
                }
                // Use a single fused rock mesh so the gate and its glyphs move together.
                var pieces=new List<CombineInstance>();
                for(int i=-1;i<=1;i++) for(int j=0;j<=2;j++)
                {
                    var b=granite.bounds;
                    var scale=new Vector3(1.82f/b.size.x,1.87f/b.size.y,2.86f/b.size.z);
                    var rot=Quaternion.Euler(0,Roll()*14-7,Roll()*19-9);
                    var t=new Vector3(i*1.09f,j*1.09f+.51f,0)-rot*Vector3.Scale(b.center,scale);
                    pieces.Add(new CombineInstance{mesh=granite,transform=Matrix4x4.TRS(t,rot,scale)});
                }
                var slab=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
                slab.CombineMeshes(pieces.ToArray());MeshGen.AddGlyphUV(slab,false);
                var seam=Group(root,new Vector3(0,0,7),"Seam");
                gate=new Gate(seam,3.2f,slab,MeshGen.Sphere(.067f,5,4),rock,dirt);
                for(int i=0;i<4;i++)
                {
                    var p=new Vector3(i%2==0?1.91f:-.93f,1.58f,-3.3f+i*5.36f);
                    if(i==1)p.x=-2.85f;
                    if(i==2)p.x=.98f;
                    var l=lanterns[i]=Group(root,p,"Sconce").gameObject.AddComponent<Light>();
                    l.type=LightType.Point;l.range=5.8f;l.color=Mats.Hex(0xff9546);
                    GlyphLayer.MakeFire(root,p,.095f,.07f,.42f,.039f,58);
                    Box(root,m["DARK"],p.x,p.y-.26f,p.z,.115f,.55f,.115f);
                }
                GlyphLayer.Build(root.gameObject,trackPairs:false,cacheScenery:false);
                for(int i=0;i<pack.Length;i++)
                {
                    pack[i]=new RatGait(root,m,Vector3.zero);
                    pack[i].Outfit(i==0,i);
                    pack[i].Reset(new Vector3(0,0,13),180);
                }
            }

            internal void Run(float t,float dt)
            {
                float move=t-12.72f;
                gate.Draw(1-Ease((move-.31f)/2.05f),move,move>=0 && move<2.7f);
                for(int i=0;i<lanterns.Length;i++) lanterns[i].intensity=2.2f+.31f*Mathf.Sin(19*t+i)+.27f*Mathf.Sin(13*t+i);
                for(int i=0;i<pack.Length;i++)
                {
                    float d=t-18.36f-i*.18f;
                    var rat=pack[i];
                    rat.root.gameObject.SetActive(d>=0 && t<27.4f);
                    if(!rat.root.gameObject.activeSelf) continue;
                    float pull=Ease((t-21.58f)/.77f);
                    float hit=Ease((t-24.93f-i*.043f)/.64f);
                    float z=Mathf.Max(2.1f+i*.53f,13.55f-d*3.94f);
                    float x=(i==0?0:i==1?-1:1)*(.51f+.49f*Ease((6-z)*.5f));
                    var at=new Vector3(x,0,z);
                    float a=3.1f*(t-21.6f)+i*2.0944f;
                    var suspended=new Vector3(1.45f*Mathf.Sin(a),.83f+.56f*Mathf.Sin(a+1.3f),3.7f+1.17f*Mathf.Cos(a));
                    at=Vector3.Lerp(at,suspended,pull*(1-Ease((t-24.25f)/.63f)));
                    at+=new Vector3(x*1.2f*hit,1.57f*4*hit*(1-hit),3.6f*hit);
                    rat.Pose(dt,at,180+Mathf.Sin(a)*pull*27,t,1,Mathf.Clamp01((t-21.28f)/.81f),i==1,
                        Mathf.Clamp01((t-21.56f)/.63f),hit);
                }
            }
        }
    }

    public partial class Game
    {
        static Transform FilmChild(Transform parent,string name)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);return node;
        }
        // Open ridge with a clear axis for the charge and two broken rings of
        // standing stones. Individual pinnacles give the tracking shots parallax.
        Transform FilmRidge(Transform parent)
        {
            var root=FilmChild(parent,"Ash ridge");
            var floorMesh=MeshGen.Box(44,.3f,56);
            MeshGen.Obj(floorMesh,mats.Big(mats["GROUND"]),root,new Vector3(0,-.15f,7),Quaternion.identity,false);
            var road=mats.Big(mats["ROAD"]);
            Forest.PathStrip(root,road,new[]{new Vector2(0,-19),new Vector2(0,8),new Vector2(1,28)},2.3f,.013f,"Causeway");
            var rock=Cave.CaveMesh("boulder_a",Vector3.one);
            var basalt=mats.Big(mats["ROCK"]);
            for(int i=0;i<65;i++)
            {
                float k=i*.381966f;
                var v=new Vector3(Mathf.Sin(k),0,Mathf.Cos(k));
                var p=new Vector3(0,0,7)+v*(i<49?26+Hash(k)*9:15);
                float height=i<49?5+13*Hash(i+8):1.4f+5.9f*Hash(i);
                // Keep the descent and the horizon visible over the far ridge.
                if(v.z>.73f) height*=.23f;
                float width=i<49?10:1.55f;
                var q=MeshGen.Obj(rock,basalt,root,p,Quaternion.Euler(0,i*31,12*Hash(i)),true).transform;
                var b=rock.bounds;
                q.localScale=new Vector3(width/b.size.x,height/b.size.y,width/b.size.z);
                q.localPosition+=Vector3.up*height*.3f-q.localRotation*Vector3.Scale(b.center,q.localScale);
            }
            for(int i=0;i<21;i++)
            {
                float a=i*2.39f;
                var p=new Vector3(Mathf.Cos(a)*(5+7*Hash(i)),0,9+Mathf.Sin(a)*10);
                if(Mathf.Abs(p.x)<4 || p.x>0 && p.z<12) continue;
                NatureLib.Place("birch3",mats,root,p,i*37,.85f+Hash(a));
            }
            GlyphLayer.Build(root.gameObject,trackPairs:false,cacheScenery:false);
            return root;
        }
    }
}
