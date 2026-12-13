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
        readonly CryptMotion motion;
        readonly bool zombie;
        float phase,walk;
        Vector3 last;
        bool started;
        static Transform Joint(Transform parent,string name,Vector3 local)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);t.localPosition=local;
            return t;
        }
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
        internal CryptGuard(Character character,Game.BoneArm arm,bool isZombie)
        {
            zombie=isZombie;
            root=character.go.transform;
            motion=new CryptMotion(character,arm,zombie);
        }
        internal void Pose(Vector3 p,RatMaze.Hunter h,float now,float dt)
        {
            if(!root.gameObject.activeSelf)
            {
                started=false;
                walk=0;
                phase=Mathf.Repeat(h.id*.37f,1);
                root.gameObject.SetActive(true);
            }
            if(started && (p-last).sqrMagnitude<1) p=Vector3.Lerp(last,p,1-Mathf.Exp(-16*dt));
            float distance=started?Mathf.Min(.18f,(p-last).magnitude):0;
            phase=Mathf.Repeat(phase+distance/(zombie?1.06f:1.47f),1);
            walk=Mathf.MoveTowards(walk,Mathf.Clamp01(distance/Mathf.Max(.001f,dt)),dt*6);
            float yaw=started?Mathf.LerpAngle(root.eulerAngles.y,h.yaw,dt*13):h.yaw;
            last=p;started=true;
            float sink=h.life>0?0:Mathf.SmoothStep(0,1,(now-h.hurt-.89f)/.65f);
            root.SetPositionAndRotation(p+Vector3.down*sink,Quaternion.Euler(0,yaw,0));
            motion.Apply(h,now,phase,walk);
        }
    }

    internal sealed partial class RatMaze
    {
        internal const float GuardSwing=1.12f,GuardImpact=.48f;
        internal readonly Stack<CryptGuard>[] guards={new Stack<CryptGuard>(),new Stack<CryptGuard>()};
        internal Vector2 CryptSite(int i)=>Room(i/5,plan.rooms[i])+new Vector2((i%2==0?1:-1)*.92f,.51f*Mathf.Sin(i*2));
    }

    public partial class Game
    {
        CryptGuard CreateGuard(StoryLocation area,bool zombie)
        {
            // Share the campaign visuals, without registering a second AI in the story.
            var foe=MakeFoe("crypt","Crypt guard","zombie",area,area.ToWorld(RatMaze.Node(0)),0,
                zombie?"zombie-knight":null);
            return new CryptGuard(foe.ch,foe.bones,zombie);
        }

        // Bake one plate set in the campaign death pose. Clones share meshes,
        // but the five loot groups are independent objects in each chamber.
        ArmourPile FallenKnight(StoryLocation area,GameObject template,Vector3 position,float yaw,int mask)
        {
            var copy=Instantiate(template,area.root.transform,false);
            var pile=new ArmourPile {root=copy,pos=position};
            copy.transform.localPosition=position;
            copy.transform.localRotation=Quaternion.Euler(0,yaw,0);
            for(int slot=0;slot<5;slot++)
            {
                var group=copy.transform.Find("Limb"+slot).gameObject;
                if((mask&(1<<slot))!=0) pile.items[slot]=group;
                else group.SetActive(false);
            }
            return pile;
        }

        System.Collections.IEnumerator StageCrypt(RatMaze maze)
        {
            var area=maze.area;
            for(int j=1;j<RatMazePlan.Slots;j++)
            {
                maze.PrepareHunters(mats);
                yield return null;
            }
            for(int j=0;j<2;j++)
            {
                var guard=CreateGuard(area,j!=0);
                guard.root.gameObject.SetActive(false);
                maze.guards[j].Push(guard);
                yield return null;
            }
            var template=DeadKnight(area,area.origin,0,new[]{0,1,2,3,4}).root;
            template.SetActive(false);
            yield return null;
            for(int i=0;i<maze.plan.rooms.Length;i++)
            {
                int z=i/5,n=i%5,mask=maze.plan.gear[i];
                var p=maze.CryptSite(i);
                ArmourPile pile;
                if(n<2)
                {
                    int index=RatMaze.Rats+z*2+n;
                    maze.state.hunters[index]=new RatMaze.Hunter { id=index,at=p,life=n==0?20:30,born=0,yaw=i*37 };
                    pile=CryptGuard.Drop(area.root.transform,mats,StoryLocation.L3(p),mask);
                    maze.warrens[index]=new RatMaze.Warren{loot=pile,goal=p};
                }
                else pile=FallenKnight(area,template,StoryLocation.L3(p),i*137.5f,mask);
                area.piles.Add(pile);
                yield return null;
            }
            Destroy(template);
        }
    }
}
