using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Character
    {
        // Reuse the game's textured knight kit. Bake at actor scale before ASCII sampling.
        static readonly Dictionary<(string,Vector3),Mesh> scavenged=new Dictionary<(string,Vector3),Mesh>();
        internal static Transform Salvage(Mats m,string name,Transform parent,Vector3 offset,Vector3 size,Quaternion rotation,Material tint=null)
        {
            var part=new Character { mats=m }.ReadKnight(name)[0];
            if(!scavenged.TryGetValue((name,size),out var mesh))
            {
                mesh=FitPlate(part,Matrix4x4.Scale(size));
                scavenged.Add((name,size),mesh);
            }
            return MeshGen.Obj(mesh,tint??part.material,parent,offset,rotation,false,name).transform;
        }
    }

    internal sealed class CryptGuard
    {
        internal readonly Transform root;
        readonly Transform[] bones;
        readonly bool zombie;
        float phase,walk;
        Vector3 last;
        bool started;
        static Mesh skull,rib,spine;
        static readonly Dictionary<float,Mesh> shafts=new Dictionary<float,Mesh>();
        static Transform Joint(Transform parent,string name,Vector3 local)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);t.localPosition=local;
            return t;
        }
        static void Skeleton(Transform[] b,Mats mats)
        {
            var ivory=mats.Tint("BONE",0xb5aa8b);
            if(!skull)
            {
                skull=Cave.CaveMesh("skull",Vector3.one);
                rib=MeshGen.Torus(.135f,.012f,14,5);
                spine=MeshGen.Sphere(.052f,7,5);
            }
            var head=MeshGen.Obj(skull,ivory,b[2],Vector3.zero,Quaternion.identity,false,"Skull").transform;
            head.localScale=Vector3.one*(.235f/skull.bounds.size.y);
            head.localPosition=Vector3.up*.085f-skull.bounds.center*head.localScale.x;
            for(int i=0;i<5;i++)
            {
                var t=MeshGen.Obj(rib,ivory,b[1],new Vector3(0,-.126f+.048f*i,.01f),Quaternion.Euler(-9,0,0),false,"Rib").transform;
                t.localScale=new Vector3(1.04f+.23f*Mathf.Sin(i*.8f),1,.8f);
            }
            for(int i=1;i<b.Length;i++)
            {
                var v=b[i].localPosition;
                if(!shafts.TryGetValue(v.magnitude,out var mesh))
                {
                    mesh=MeshGen.Cylinder(.024f,.018f,v.magnitude,7);
                    shafts.Add(v.magnitude,mesh);
                }
                MeshGen.Obj(mesh,ivory,b[i].parent,v*.5f,Quaternion.FromToRotation(Vector3.up,v),false,"Bone");
                MeshGen.Obj(spine,ivory,b[i],Vector3.zero,Quaternion.identity,false,"Joint");
            }
        }
        // Each armour group is attached to one moving joint. Taking a group
        // leaves the skeleton beneath it and removes exactly that limb's gear.
        static Transform Gear(Mats m,Transform joint,int slot,Vector3 axis)
        {
            var t=Joint(joint,"Salvage "+slot,Vector3.zero);
            if(slot==0) Character.Salvage(m,"Helmet",t,new Vector3(0,.122f,-.015f),new Vector3(.26f,.278f,.278f),Quaternion.identity);
            else
            {
                var q=axis.sqrMagnitude<1e-6f?Quaternion.identity:Quaternion.FromToRotation(Vector3.down,axis.normalized);
                bool arm=slot<3;
                Character.Salvage(m,arm?"Shoulder":"Greave",t,axis*(arm?.24f:.5f),
                    arm?new Vector3(.24f,.235f,.24f):new Vector3(.15f,.34f,.18f),q);
            }
            return t;
        }
        internal static ArmourPile Drop(Transform parent,Mats mats,Vector3 position,int mask)
        {
            var t=Joint(parent,"Fallen gear",position);
            var pile=new ArmourPile {root=t.gameObject,pos=position,locked=true};
            for(int slot=0;slot<5;slot++)
            {
                if((mask&(1<<slot))==0) continue;
                var group=Gear(mats,t,slot,Vector3.zero);
                float angle=slot*2.4f;
                group.localPosition=new Vector3(.26f*Mathf.Cos(angle),slot==0?.02f:.105f,.26f*Mathf.Sin(angle));
                group.localRotation=Quaternion.Euler(slot==0?8:90,slot*137,7);
                pile.items[slot]=group.gameObject;
            }
            GlyphLayer.Build(t.gameObject,trackPairs:false);
            t.gameObject.SetActive(false);
            return pile;
        }
        internal CryptGuard(Transform parent,Mats m,bool isZombie,int mask=31,ArmourPile remains=null)
        {
            zombie=isZombie;
            root=Joint(parent,remains!=null?"Fallen knight":zombie?"Plague knight":"Ossuary guard",Vector3.zero);
            var model=CampaignModels.Load("zombie-knight",m,CampaignModels.Form.Person);
            if(zombie) bones=CampaignModels.Attach(model,Joint(root,"Crypt skin",Vector3.zero));
            else
            {
                bones=new Transform[15];
                for(int i=0;i<15;i++)
                {
                    int par=model.parents[i];
                    bones[i]=Joint(par<0?root:bones[par],"Bone "+i,model.joints[i]-(par<0?Vector3.zero:model.joints[par]));
                }
                Skeleton(bones,m);
                Character.Salvage(m,"Cuirass",bones[1],new Vector3(0,-.11f,0),new Vector3(.42f,.49f,.273f),Quaternion.identity,m.Tint("PLATE",0x695447));
            }
            for(int l=0;l<5;l++)
            {
                if((mask&(1<<l))==0) continue;
                int index=l==0?2:l==1?6:l==2?3:l==3?13:10;
                var group=Gear(m,bones[index],l,l==0?Vector3.up:bones[index+1].localPosition);
                if(remains!=null) remains.items[l]=group.gameObject;
            }
            if(remains!=null)
            {
                remains.root=root.gameObject;
                bones[0].localRotation=Quaternion.Euler(-88,0,0);
                bones[0].localPosition=new Vector3(0,.16f,0);
                bones[2].localRotation=Quaternion.Euler(0,42,0);
                bones[3].localRotation=Quaternion.Euler(0,0,-58);
                bones[6].localRotation=Quaternion.Euler(0,0,37);
                bones[4].localRotation=Quaternion.Euler(0,-22,-9);
                bones[9].localRotation=Quaternion.Euler(-21,0,15);
                bones[10].localRotation=Quaternion.Euler(34,0,0);
                bones[12].localRotation=Quaternion.Euler(-6,0,-11);
            }
            else Character.Salvage(m,"KnightSword",bones[5],Vector3.zero,Vector3.one*.76f,Quaternion.Euler(76,0,0));
            GlyphLayer.Build(root.gameObject,trackPairs:false);
        }
        internal void Pose(Vector3 p,RatMaze.Hunter h,float now,float dt)
        {
            if(!root.gameObject.activeSelf) {root.gameObject.SetActive(true);started=false;}
            if(started && (p-last).sqrMagnitude<1) p=Vector3.Lerp(last,p,1-Mathf.Exp(-16*dt));
            float distance=started?Mathf.Min(.18f,(p-last).magnitude):0;
            phase+=distance*(zombie?5.4f:4.7f);
            walk=Mathf.MoveTowards(walk,Mathf.Clamp01(distance/Mathf.Max(.001f,dt)),dt*6);
            float age=now-h.hurt;
            float death=h.life>0?0:Mathf.SmoothStep(0,1,age/.59f);
            float yaw=started?Mathf.LerpAngle(root.eulerAngles.y,h.yaw,dt*13):h.yaw;
            last=p;started=true;
            root.SetPositionAndRotation(p+Vector3.up*(.15f*death-(h.life>0?0:Mathf.SmoothStep(0,1,(age-.81f)/.72f))),Quaternion.Euler(0,yaw,0));
            float step=Mathf.Sin(phase)*walk;
            float hit=Mathf.Sin(Mathf.Clamp01(age/.38f)*Mathf.PI);
            float t=(now-h.attack)/1.12f;
            float cut=Mathf.SmoothStep(0,1,t/.42f)-Mathf.SmoothStep(0,1,(t-.48f)/.48f);
            float lift=Mathf.SmoothStep(0,1,t/.25f)-Mathf.SmoothStep(0,1,(t-.25f)/.18f);
            bones[0].localRotation=Quaternion.Euler(-87*death,step*7,4*step);
            bones[0].localPosition=Vector3.up*(.966f+.038f*Mathf.Abs(step))*(1-death);
            bones[1].localRotation=Quaternion.Euler((zombie?21:8)-16*hit+cut*11,26*cut-22*lift-step*6,3*Mathf.Sin(now*2));
            bones[2].localRotation=Quaternion.Euler(-9+6*hit,Mathf.Sin(now*2.7f)*9,0);
            for(int side=0;side<2;side++)
            {
                float s=side==0?1:-1;
                int a=3+side*3,l=9+side*3;
                float arm=side==0?lift*95+cut*57:zombie?43:13;
                bones[a].localRotation=Quaternion.Euler(-arm-step*s*19,0,-s*74);
                bones[a+1].localRotation=Quaternion.Euler(0,-s*(22+arm*.45f),0);
                bones[l].localRotation=Quaternion.Euler(29*s*step,0,3*s);
                bones[l+1].localRotation=Quaternion.Euler(6+30*Mathf.Max(0,s*Mathf.Cos(phase))*walk,0,0);
            }
        }
    }

    public partial class Game
    {
        System.Collections.IEnumerator StageCrypt(RatMaze maze)
        {
            var area=maze.area;
            for(int j=1;j<RatMazePlan.Slots;j++)
            {
                maze.PrepareHunters(mats);
                yield return null;
            }
            for(int i=0;i<maze.plan.rooms.Length;i++)
            {
                int z=i/5,n=i%5,mask=maze.plan.gear[i];
                var center=RatMaze.Room(z,maze.plan.rooms[i]);
                var p=center+new Vector2((i%2==0?1:-1)*.92f,.51f*Mathf.Sin(i*2));
                ArmourPile pile;
                if(n<2)
                {
                    int index=RatMaze.Rats+z*2+n;
                    maze.state.hunters[index]=new RatMaze.Hunter { id=index,at=p,life=n==0?20:30,born=0,yaw=i*37 };
                    pile=CryptGuard.Drop(area.root.transform,mats,StoryLocation.L3(p),mask);
                    maze.warrens[index]=new RatMaze.Warren{loot=pile,goal=p};
                }
                else
                {
                    pile=new ArmourPile {pos=StoryLocation.L3(p)};
                    var fallen=new CryptGuard(area.root.transform,mats,false,mask,pile);
                    fallen.root.localPosition=pile.pos;
                    fallen.root.localRotation=Quaternion.Euler(0,i*137.5f,0);
                    pile.root.SetActive(false);
                }
                area.piles.Add(pile);
                yield return null;
            }
        }
    }
}
