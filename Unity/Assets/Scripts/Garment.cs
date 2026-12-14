using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    // One instance per worn torso. Skin the material and its sampled ASCII
    // surface to the same proxy bones, keeping the authored folds and UVs.
    internal sealed class Garment
    {
        readonly Character wearer;
        readonly List<Sheet> sheets=new List<Sheet>();
        readonly Transform[] legs=new Transform[6];
        readonly Vector3[] joints=new Vector3[6];
        readonly Transform model;
        Vector3 last;
        float remainder;
        bool started;
        const float Step=1f/90;

        internal Garment(Character body,Transform holder,SkinnedMeshRenderer skin,byte[] mask,Vector3[] points,BoneWeight[] weights)
        {
            wearer=body;model=body.model;
            for(int i=0;i<6;i++) legs[i]=body.human.Bone(
                (i%3==0?"upperleg01":i%3==1?"lowerleg01":"foot")+(i<3?".L":".R"));
            var bones=new List<Transform>(body.human.bones);
            var poses=new List<Matrix4x4>(body.human.bindposes);
            for(byte id=1;id<=3;id++)
            {
                if(System.Array.IndexOf(mask,id)<0) continue;
                sheets.Add(new Sheet(id,holder,mask,points,weights,bones,poses));
            }
            var mesh=skin.sharedMesh;
            mesh.bindposes=poses.ToArray();
            mesh.boneWeights=weights;
            skin.bones=bones.ToArray();
            var bounds=mesh.bounds;bounds.Expand(1.6f);mesh.bounds=bounds;
        }

        internal void Tick(float dt,Vector3 wind,float previewTurn,bool[] present)
        {
            if(dt<=0) return;
            Vector3 at=model.position;
            bool reset=!started || (at-last).sqrMagnitude>2.25f || dt>.15f;
            Vector3 velocity=reset?Vector3.zero:Vector3.ClampMagnitude((at-last)/dt,8);
            for(int i=0;i<6;i++) joints[i]=legs[i].position;
            remainder=reset?Step:Mathf.Min(.1f,remainder+dt);
            int steps=Mathf.FloorToInt(remainder/Step);
            remainder-=Step*steps;
            Vector3 air=wind-velocity;
            Vector3 turn=model.right*Mathf.Clamp(previewTurn*.015f/dt,-3,3);
            int pelvis=HumanDB.BI["spine04"],chest=HumanDB.BI["spine02"];
            var h=wearer.human;
            var lower=h.bones[pelvis].localToWorldMatrix*h.bindposes[pelvis];
            var upper=h.bones[chest].localToWorldMatrix*h.bindposes[chest];
            foreach(var sheet in sheets)
                sheet.Advance(model,lower,upper,reset?Vector3.zero:at-last,air,turn,joints,present,steps,reset);
            last=at;started=true;
        }

        sealed class Sheet
        {
            readonly int cols,rows,side;
            readonly Vector3[] bind,rest,x,old;
            readonly Transform[] nodes;
            readonly float[] freedom;
            readonly float length;
            readonly bool cape;
            readonly List<Link> links=new List<Link>();
            struct Link {internal int a,b;internal float length,stiffness;}

            internal Sheet(byte id,Transform parent,byte[] mask,Vector3[] points,BoneWeight[] weights,
                List<Transform> bones,List<Matrix4x4> poses)
            {
                cape=id==3;
                side=id==1?1:-1;
                Vector3 lo=Vector3.one*100,hi=-lo;
                for(int i=0;i<points.Length;i++) if(mask[i]==id)
                {lo=Vector3.Min(lo,points[i]);hi=Vector3.Max(hi,points[i]);}
                length=hi.y-lo.y;
                cols=cape?8:hi.x-lo.x>.34f?6:4;
                rows=cape?11:Mathf.Clamp(Mathf.CeilToInt(length/.1f)+1,3,7);
                int n=rows*cols,first=bones.Count;
                nodes=new Transform[n];bind=new Vector3[n];rest=new Vector3[n];
                x=new Vector3[n];old=new Vector3[n];freedom=new float[n];
                // Fit the supporting sheet to this mesh, including asymmetric hems.
                for(int r=0;r<rows;r++) for(int c=0;c<cols;c++)
                {
                    float v=r/(rows-1f),u=c/(cols-1f);
                    int j=r*cols+c;
                    float px=Mathf.Lerp(lo.x,hi.x,u),py=Mathf.Lerp(hi.y,lo.y,v);
                    float sum=0,z=0;
                    for(int i=0;i<points.Length;i++) if(mask[i]==id)
                    {
                        float dx=points[i].x-px,dy=points[i].y-py;
                        float falloff=1/(.0025f+dx*dx+dy*dy);
                        float weight=falloff*falloff;
                        sum+=weight;z+=points[i].z*weight;
                    }
                    bind[j]=new Vector3(px,py,z/sum);
                    freedom[j]=v;
                    var node=nodes[j]=new GameObject("Drape"+id+"_"+j).transform;
                    node.SetParent(parent,false);
                    node.localPosition=bind[j];bones.Add(node);
                    poses.Add(Matrix4x4.Translate(-bind[j]));
                    if(c>0) LinkTo(j,j-1,.88f);
                    if(r>0) LinkTo(j,j-cols,1);
                    if(r>0 && c>0) {LinkTo(j,j-cols-1,.37f);LinkTo(j-1,j-cols,.37f);}
                    if(r>1) LinkTo(j,j-2*cols,.18f);
                    if(c>1) LinkTo(j,j-2,.10f);
                }
                for(int i=0;i<points.Length;i++) if(mask[i]==id)
                {
                    float u=Mathf.InverseLerp(lo.x,hi.x,points[i].x)*(cols-1);
                    float v=Mathf.InverseLerp(hi.y,lo.y,points[i].y)*(rows-1);
                    int c=Mathf.Min(cols-2,(int)u),r=Mathf.Min(rows-2,(int)v);
                    int a=first+r*cols+c;
                    u-=c;v-=r;
                    // Unity expects the largest influence first.
                    int dx=1,dy=cols;
                    if(u>.5f) {a++;dx=-1;u=1-u;}
                    if(v>.5f) {a+=cols;dy=-cols;v=1-v;}
                    if(v>u) {(dx,dy)=(dy,dx);(u,v)=(v,u);}
                    weights[i]=new BoneWeight {boneIndex0=a,boneIndex1=a+dx,boneIndex2=a+dy,boneIndex3=a+dx+dy,
                        weight0=(1-u)*(1-v),weight1=u*(1-v),weight2=(1-u)*v,weight3=u*v};
                }
            }
            void LinkTo(int a,int b,float stiffness)
            {
                links.Add(new Link{a=a,b=b,length=(bind[a]-bind[b]).magnitude,stiffness=stiffness});
            }
            static void Capsule(ref Vector3 q,Vector3 a,Vector3 b,float radius,Vector3 normal)
            {
                var ab=b-a;
                var closest=a+ab*Mathf.Clamp01(Vector3.Dot(q-a,ab)/Mathf.Max(.0001f,ab.sqrMagnitude));
                var d=q-closest;
                if(d.sqrMagnitude>=radius*radius) return;
                // When a fast stride crosses the panel, push toward the correct face.
                if(Vector3.Dot(d,normal)<0) d-=normal*Vector3.Dot(d,normal);
                q=closest+(d+normal*.012f).normalized*radius;
            }
            internal void Advance(Transform model,Matrix4x4 lower,Matrix4x4 upper,Vector3 move,Vector3 air,Vector3 turn,
                Vector3[] joints,bool[] present,int steps,bool reset)
            {
                float scale=model.lossyScale.y;
                var normal=model.forward*side;
                float floor=model.position.y+.025f;
                float now=Time.time;
                for(int i=0;i<x.Length;i++)
                {
                    float v=freedom[i];
                    var p=bind[i];
                    var anchor=lower.MultiplyPoint3x4(p);
                    if(cape) anchor=Vector3.Lerp(anchor,upper.MultiplyPoint3x4(p),Mathf.SmoothStep(0,1,1-v*3));
                    rest[i]=anchor;
                    if(reset || i<cols) x[i]=old[i]=anchor;
                    else
                    {
                        var carry=move*(1-.45f*v);
                        x[i]+=carry;old[i]+=carry;
                    }
                }
                for(int sub=0;sub<steps;sub++)
                {
                    for(int i=cols;i<x.Length;i++)
                    {
                        float v=freedom[i];
                        float flutter=Mathf.Sin(now*5.7f-v*4+(i%cols)*.7f);
                        var force=Vector3.down*7f+(air+turn*side)*(1.8f+v*2.7f)+normal*(.68f+flutter*1.35f);
                        force+=(rest[i]-x[i])*(cape?10:29);
                        var previous=x[i];
                        x[i]+=(x[i]-old[i])*.967f+force*(Step*Step);
                        old[i]=previous;
                    }
                    for(int pass=0;pass<4;pass++)
                    {
                        foreach(var link in links)
                        {
                            var d=x[link.b]-x[link.a];float distance=d.magnitude;
                            if(distance<.00001f) continue;
                            float err=distance-link.length*scale;
                            var change=d*(err*link.stiffness*(err<0?.35f:1)/distance);
                            if(link.b<cols) x[link.a]+=change;
                            else {x[link.a]+=change*.5f;x[link.b]-=change*.5f;}
                        }
                        for(int i=cols;i<x.Length;i++)
                        {
                            float v=freedom[i];
                            var q=x[i];
                            var top=x[i%cols];
                            float tether=(bind[i]-bind[i%cols]).magnitude*scale;
                            q=top+Vector3.ClampMagnitude(q-top,tether*1.035f);
                            float maxTravel=length*v*scale*(cape?.67f:.53f);
                            q=rest[i]+Vector3.ClampMagnitude(q-rest[i],maxTravel);
                            if(pass==3)
                            {
                                for(int l=0;l<2;l++) if(present[l+3])
                                {
                                    int b=3*l;
                                    Capsule(ref q,joints[b],joints[b+1],.112f*scale,normal);
                                    Capsule(ref q,joints[b+1],joints[b+2],.085f*scale,normal);
                                }
                                float inward=Vector3.Dot(q-rest[i],normal);
                                if(inward<-.028f*scale) q-=normal*(inward+.028f*scale);
                                q=rest[i]+Vector3.ClampMagnitude(q-rest[i],maxTravel);
                                q.y=Mathf.Max(q.y,floor);
                            }
                            x[i]=q;
                        }
                    }
                }
                for(int i=0;i<x.Length;i++)
                {
                    if(!((x[i]-rest[i]).sqrMagnitude<2.25f)) x[i]=old[i]=rest[i];
                    nodes[i].position=x[i];
                }
            }
        }
    }
}
