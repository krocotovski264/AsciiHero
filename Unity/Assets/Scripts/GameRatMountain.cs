using UnityEngine;
using System.Collections.Generic;
using Packet = AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    public partial class Game
    {
        bool devLocations;
        RatMaze ratMaze;
        void DevLocations(float x,float y,float width)
        {
            bodyFields.Clear();
            float h=Mathf.Min(42*k,(safe.yMax-y-44*k)/6);
            GUI.Label(new Rect(x,y,width,28*k),"ЛОКАЦИИ",sTitle);
            y+=32*k;
            string[] labels={"Мир 1 · Поле","Мир 2 · Тест брони","Крысиная гора","Сюжет","Назад к герою"};
            for(int i=0;i<labels.Length;i++)
            {
                if (!Button(new Rect(x,y+i*(h+6*k),width,h),labels[i],i==2,sSmallBtn())) continue;
                devLocations=false;
                if(i==0) EnterWorld(1);
                if(i==1) StartArmorTest();
                if(i==2) StartTest(new RatMaze(System.Guid.NewGuid().GetHashCode(),1));
                if(i==3) StartStory();
                return;
            }
        }

        void RatMazeGUI()
        {
            float x=safe.x+10*k,y=safe.y+8*k;
            var r=new Rect(x,y,326*k,54*k);
            Smoke(r);
            GUI.Label(new Rect(x,y,326*k,25*k),"  Крысиная гора   ·   "+ratMaze.progress+"/7   ·   "+hp+"%   ·   "+ratMaze.plan.total+"/35",sSmall);
            string hint=ratMaze.progress==7 ? "Выход открыт · рейд пройден" :
                ratMaze.state.pending>=0 ? "Осыпаются стены · ход "+(ratMaze.state.pending+1)+"…" :
                "Участок "+(ratMaze.progress+1)+"   ·   сложность "+ratMaze.plan.level[ratMaze.progress]+"/5";
            GUI.Label(new Rect(x,y+30*k,320*k,21*k),"  "+hint,sSmall);
            if(lan==null && Button(new Rect(safe.xMax-125*k,y,115*k,32*k),"К СПИСКУ",false,sSmallBtn()))
            {
                LeaveWorld(); devLocations=true; inMenu=false;
            }
        }

        void RatWarning() => sfx?.Play("hit_stone",.45f,.72f);

        void RatMazeTick(float dt)
        {
            var f=ratMaze;
            bool authority=lan==null || lanHost;
            f.people.Clear();
            f.people.Add(f.area.ToMap(pos));
            if(lanHost)
                foreach(var p in lanPoses.Values)
                    if(p.id!=lanId && p.region==RatMaze.Id) f.people.Add(f.area.ToMap(new Vector3(p.x,0,p.z)));
            int previous=f.progress;
            int hit=f.Tick(dt,authority,hp>0,RatWarning);
            if(previous!=f.progress) sfx?.Play("drip",.8f);
            if(hit>0)
            {
                Damage(hit);
                if(f.fall && hp>0)
                {
                    pos=f.Checkpoint(); player.ResetSim(); dashT=99;
                    hero.go.transform.position=pos;
                }
            }
            if(lanHost && f.sendIn<=0)
            {
                f.sendIn=.2f;
                LanSendToRoom(RatMaze.Id,new Packet { kind="ratMaze", region=RatMaze.Id, text=JsonUtility.ToJson(f.state) });
            }
        }
    }

    public partial class StoryLocation
    {
        internal void Fungi(Transform parent,Mats m,float x,float z)
        {
            for(int j=-1;j<=1;j++)
                Mushroom(parent,m,new Vector2(-x,z+j*.16f),j==0?1.58f:.94f,j==0,null);
        }
        internal void BurrowGrid(RatMazePlan p)
        {
            gx0=gy0=0; gw=640; gh=432;
            walk=new bool[gw*gh]; cellBiome=new string[walk.Length];
            void Paint(int x,int z,int w,int h)
            {
                for(int j=z;j<z+h;j++) for(int i=x;i<x+w;i++)
                {
                    walk[j*gw+i]=true;
                    cellBiome[j*gw+i]="cave";
                }
            }
            for(int i=0;i<8;i++)
            {
                int x=p.x[i]*4,z=p.z[i]*4;
                Paint(x-8,z-8,16,16);
                if(i==7) break;
                if(i>0)
                {
                    int spur=p.Spur(i)*4;
                    Paint(spur<0?x-8+spur:x+8,z-4,Mathf.Abs(spur),8);
                }
                int width=p.width[i],length=p.length[i]*4;
                if(p.dz[i]!=0) Paint(x-width/2,z+8,width,length);
                else Paint(Mathf.Min(x,p.x[i+1]*4)+8,z-width/2,length,width);
            }
            bounds=Rect.MinMaxRect(-160,0,0,108);
            BuildPathGrid();
        }
    }

    internal sealed class RatMaze
    {
        internal const string Id="dev_rat_mountain",Title="Крысиная гора";
        internal readonly RatMazePlan plan;
        internal StoryLocation area;
        internal int progress;
        internal float sendIn;
        internal bool fall;
        internal readonly List<Vector2> people=new List<Vector2>();
        [System.Serializable] internal sealed class State
        {
            public float clock,change;
            public int variants,pending=-1;
            public float[] fired=new float[35];
        }
        internal State state=new State();
        readonly List<Trap> traps=new List<Trap>();
        float immune;
        bool synced;
        Vector2 last;
        int previous=-1,previous2=-1;
        internal RatMaze(int seed,int players)
        {
            plan=new RatMazePlan(seed,players);
            state.variants=plan.initial;
            state.change=plan.rng.Next(25,46);
            for(int i=0;i<35;i++) state.fired[i]=-20;
            last=Node(0);
        }
        Vector2 Node(int i)=>new Vector2(plan.x[i],plan.z[i]);
        Vector2 Axis(int i)=>new Vector2(plan.dx[i],plan.dz[i]);
        Vector2 Center(int i)=>Node(i)+Axis(i)*(2+plan.length[i]*.5f)+
            (plan.width[i]%2)*.125f*new Vector2(plan.dz[i],Mathf.Abs(plan.dx[i]));
        internal Vector3 Checkpoint()=>area.ToWorld(Node(progress));
        internal StoryCampaign Campaign()
        {
            var c=new StoryCampaign();
            var map=new StoryMap { interior=true,floorOnly=true,ratMaze=this,tile=1 };
            c.areas.Add(new StoryCampaign.Area {id=Id,title=Title,kind="interior",map=map,spawn=Node(0)});
            return c;
        }
        internal void Receive(string json)
        {
            var snapshot=JsonUtility.FromJson<State>(json);
            if(snapshot==null || snapshot.fired==null || snapshot.fired.Length!=35) return;
            state=snapshot; synced=true;
        }

        // Local Z follows the passage. All moving parts are children of its culling root.
        static readonly Dictionary<Vector3,Mesh> boxes=new Dictionary<Vector3,Mesh>();
        static Mesh tooth;
        Material earth,bone,rock,moss,glow;
        static Transform Group(Transform parent,Vector3 position,string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false); t.localPosition=position;
            return t;
        }
        static Transform Box(Transform root,Material mat,float x,float y,float z,float w,float h,float d)
        {
            var key=new Vector3(w,h,d);
            if(!boxes.TryGetValue(key,out var mesh)) boxes[key]=mesh=MeshGen.Box(w,h,d);
            return MeshGen.Obj(mesh,mat,root,new Vector3(x,y,z),Quaternion.identity,false,"Burrow").transform;
        }
        // Meshy geometry is packed in Unity coordinates: counts, float3 vertices and ushort indices.
        static readonly Dictionary<string,Mesh> props=new Dictionary<string,Mesh>();
        static Transform Prop(string name,Transform parent,Material mat,Vector3 position,float scale,float yaw)
        {
            if(!props.TryGetValue(name,out Mesh mesh))
            {
                var asset=Resources.Load<TextAsset>("RatMountain/"+name);
                using(var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(asset.bytes)))
                {
                    var v=new Vector3[reader.ReadUInt16()];
                    var triangles=new int[reader.ReadUInt16()];
                    for(int i=0;i<v.Length;i++) v[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    for(int i=0;i<triangles.Length;i++) triangles[i]=reader.ReadUInt16();
                    mesh=new Mesh {name=name,vertices=v,triangles=triangles,uv=new Vector2[v.Length]};
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    MeshGen.AddGlyphUV(mesh,false);
                    props.Add(name,mesh);
                }
            }
            var t=MeshGen.Obj(mesh,mat,parent,position-Vector3.up*mesh.bounds.min.y*scale,Quaternion.Euler(0,yaw,0),false,name).transform;
            t.localScale=Vector3.one*scale;
            return t;
        }

        sealed class Den
        {
            internal Transform rat;
            internal Vector3 home;
            internal float phase;
            internal void Animate(float time,Vector3 player)
            {
                if(!rat.gameObject.activeInHierarchy) return;
                Vector3 p=rat.parent.InverseTransformPoint(player);
                float near=Mathf.Clamp01((3.1f-Vector3.Distance(home,p))/2.2f);
                float walk=Mathf.Sin(time*1.65f+phase);
                float forward=Mathf.Lerp(.95f+.56f*walk,-.12f,near);
                float angle=Mathf.Cos(time*1.65f+phase);
                rat.localPosition=home+new Vector3(.1f*Mathf.Sin(phase+time*2),.016f*Mathf.Abs(Mathf.Sin(time*14)),forward);
                rat.localRotation=Quaternion.Euler(3*Mathf.Sin(time*5+phase),90-90*Mathf.Clamp(angle*5,-1,1)+near*180,0);
                float size=.66f+.015f*Mathf.Sin(time*4+phase);
                rat.localScale=new Vector3(.66f,size,.66f);
            }
        }
        readonly List<Den> dens=new List<Den>();
        readonly Transform[] slides=new Transform[7];
        readonly int[] colliderIndex=new int[7];
        int activeMask=-1;
        void MoveRocks()
        {
            if(activeMask==state.variants) return;
            activeMask=state.variants;
            for(int i=0;i<7;i++)
            {
                var t=slides[i];
                if(t==null) continue;
                float sign=(activeMask&(1<<i))!=0?1:-1;
                float radius=(plan.width[i]-6)*.125f;
                t.localPosition=new Vector3(sign*(plan.width[i]*.125f+.03f),0,0);
                var center=area.root.transform.InverseTransformPoint(t.position);
                area.colliders[colliderIndex[i]]=Collider2.Circle(center.x,center.z,radius);
            }
        }

        System.Collections.IEnumerator BuildParts(Mats m)
        {
            earth=m.Big(m.Tint("CAVEFLOOR",0x836858));
            bone=m.Mid(m["BONE"]);
            rock=m.Big(m["WETROCK"]);
            moss=m.Big(m["MOSS"]);
            glow=m.Mid(m.Tint("GLOWSHROOM",0xbce57a,0x679140));
            var idol=CampaignModels.Load("earth-ratman-statue",m,CampaignModels.Form.Statue);
            var rib=Cave.CaveMesh("b_rib",Vector3.one);
            var skull=Cave.CaveMesh("skull",Vector3.one);
            var stone=Cave.CaveMesh("boulder_a",Vector3.one);
            var cap=MeshGen.Sphere(.18f,8,5);
            var fur=m.Tint("HAIR",0x916a51);
            var straw=m.Mid(m.Tint("WOOD",0xb58a52));
            var roots=m.Mid(m.Tint("ROCK",0x86593e));
            var hollow=MeshGen.Sphere(.25f,12,8);
            if(tooth==null) tooth=MeshGen.Cylinder(.095f,.008f,.72f,6);
            for(int i=0;i<8;i++)
            {
                var node=Group(area.root.transform,StoryLocation.L3(Node(i)),"Landing");
                Box(node,earth,0,-.12f,0,4,.24f,4);
                if(idol!=null && (i==0 || i==7))
                {
                    var stand=Group(node,new Vector3(1.37f,0,i==0?-1.35f:1.35f),"Rat King");
                    stand.localRotation=Quaternion.Euler(0,i==0?-40:210,0);
                    stand.localScale=Vector3.one*(2.15f/Mathf.Max(.1f,idol.height));
                    CampaignModels.Attach(idol,stand);
                    area.colliders.Add(Collider2.Circle(-plan.x[i]+1.37f,plan.z[i]+stand.localPosition.z,.35f));
                }
                for(int b=0;b<5;b++)
                    MeshGen.Obj(b==0?skull:rib,bone,node,new Vector3(-1.5f+.09f*b,.02f,1.35f+.16f*Mathf.Sin(7*b+i)),Quaternion.Euler(0,b*37,0),false,"Gnawed bones");
                area.Fungi(node,m,1.42f,-1.45f);
                // Face the open landing from its back wall, clear of the two portals.
                Vector2 face=i==7?Vector2.down:i==0?Vector2.up:plan.dz[i]!=0?Vector2.up:Vector2.down;
                Vector2 sideDir=new Vector2(face.y,0);
                if(i>0 && i<7) sideDir=new Vector2(plan.dz[i]!=0?-plan.dx[i-1]:plan.dx[i],0);
                var den=Group(node,StoryLocation.L3(-face*1.7f+sideDir*.72f),"Warren");
                den.localRotation=Quaternion.LookRotation(StoryLocation.L3(face));
                var burrow=Prop("Burrow",den,roots,Vector3.down*.06f,1.52f,0);
                burrow.localScale=new Vector3(1.52f,2.7f,1.24f);
                burrow.localPosition=Vector3.up*.39f;
                var opening=MeshGen.Obj(hollow,m["DARK"],den,new Vector3(0,.14f,.29f),Quaternion.identity,false,"Den entrance").transform;
                opening.localScale=new Vector3(1.24f,1.33f,.52f);
                Prop("Nest",den,straw,new Vector3(.64f,-.09f,.64f),.68f,31*i);
                Prop("Skull",den,bone,new Vector3(-.57f,.01f,.69f),i==7?.72f:.39f,33-11*i);
                var rat=Prop("Rat",den,fur,new Vector3(0,.01f,.38f),.66f,0);
                dens.Add(new Den{rat=rat,home=rat.localPosition,phase=i*2.7f});
                if(i==7) break;
                if(i>0)
                {
                    int spur=plan.Spur(i);
                    var hollowEnd=Group(node,new Vector3(-Mathf.Sign(spur)*2,0,0),"Side tunnel");
                    hollowEnd.localRotation=Quaternion.LookRotation(Vector3.left*Mathf.Sign(spur));
                    int len=Mathf.Abs(spur);
                    Box(hollowEnd,earth,0,-.1f,len*.5f,2,.2f,len);
                    Prop("Nest",hollowEnd,straw,new Vector3(.1f,-.08f,len-.7f),1.25f,i*41);
                    Prop("Skull",hollowEnd,bone,new Vector3(-.48f,0,len-1.42f),.54f,160);
                    area.Fungi(hollowEnd,m,.72f,len-1.74f);
                }
                float width=plan.width[i]*.25f,length=plan.length[i];
                var root=Group(area.root.transform,StoryLocation.L3(Center(i)),"Passage "+i);
                root.localRotation=Quaternion.LookRotation(StoryLocation.L3(Axis(i)));
                if(plan.width[i]>6)
                {
                    var slide=slides[i]=Group(root,Vector3.zero,"Shifting rubble");
                    var r=(plan.width[i]-6)*.125f;
                    var chunk=MeshGen.Obj(stone,rock,slide,Vector3.zero,Quaternion.identity,false,"Outcrop").transform;
                    chunk.localScale=new Vector3(2*r/stone.bounds.size.x,.78f/stone.bounds.size.y,1.1f/stone.bounds.size.z);
                    chunk.localPosition=Vector3.up*.34f-Vector3.Scale(stone.bounds.center,chunk.localScale);
                    colliderIndex[i]=area.colliders.Count;
                    area.colliders.Add(default(Collider2));
                }
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float side=sign*(width*.5f-.1f);
                    for(int j=1;j<length;j+=3)
                    {
                        float z=j-length*.5f;
                        if(((j/3)+i+sign)%3==0) area.Fungi(root,m,side,z);
                        else MeshGen.Obj((j+i)%2==0?rib:skull,bone,root,new Vector3(side,0,z),Quaternion.Euler(0,j*64,0),false,"Bones");
                    }
                }
                for(int j=0;j<plan.level[i];j++)
                {
                    float center=(j-(plan.level[i]-1)*.5f)*2.25f;
                    var trap=new Trap {section=i,index=j,id=i*5+j,offset=center,width=width};
                    traps.Add(trap);
                    trap.root=Group(root,Vector3.forward*center,"Panel");
                    trap.deck=Box(trap.root,earth,0,-.09f,0,width,.18f,1);
                    Box(trap.root,rock,0,-.95f,0,width,.15f,1);
                    trap.signal=Box(trap.root,glow,0,.015f,-.49f,width,.03f,.05f);
                    trap.signal.gameObject.SetActive(false);
                    trap.mover=Group(trap.root,Vector3.zero,"Motion");
                    trap.spikes=Group(trap.mover,Vector3.zero,"Teeth");
                    for(float a=-width*.5f+.15f;a<width*.5f;a+=.32f)
                        MeshGen.Obj(tooth,bone,trap.spikes,new Vector3(a,.36f,0),Quaternion.identity,false,"Tooth");
                    trap.boulder=MeshGen.Obj(stone,rock,trap.mover,Vector3.zero,Quaternion.identity,false,"Cave-in").transform;
                    var size=stone.bounds.size;
                    trap.boulder.localScale=new Vector3(width/size.x,1.05f/size.y,1f/size.z);
                    trap.boulder.localPosition=-Vector3.Scale(stone.bounds.center,trap.boulder.localScale);
                    trap.cloud=Group(trap.mover,Vector3.zero,"Cloud");
                    Box(trap.cloud,moss,0,.02f,0,width,.09f,.95f);
                    for(int b=0;b<5;b++)
                        MeshGen.Obj(cap,glow,trap.cloud,new Vector3(width*(b-2)*.18f,.14f+(b%2)*.18f,0),Quaternion.identity,false,"Poison spores");
                    if(j>0) Box(root,earth,0,-.1f,center-1.125f,width,.2f,1.25f);
                    trap.Render(plan.Kind(i,j,false),false,0,0,0);
                }
                float rest=(length-(plan.level[i]-1)*2.25f-1)*.5f;
                for(int sign=-1;sign<=1;sign+=2)
                    Box(root,earth,0,-.1f,sign*(length-rest)*.5f,width,.2f,rest);
                yield return null;
            }
        }
        internal System.Collections.IEnumerator Build(StoryLocation location,Mats mats)
        {
            area=location;
            yield return BuildParts(mats);
            MoveRocks();
        }
        sealed class Trap
        {
            internal Transform root,deck,signal,mover,spikes,boulder,cloud;
            internal int section,index,id;
            internal float offset,width;
            internal bool warning;
            int lastKind=-1;
            internal static bool Pit(int kind)=>kind==1 || kind==14;
            internal static bool Teeth(int kind)=>Pit(kind)||kind==2||kind==3||kind==15;
            internal static bool Spores(int kind)=>kind==7||kind==8||kind==9||kind==10||kind==11||kind==16||kind==17||kind==18||kind==21||kind==23;
            internal void Render(int kind,bool flip,float warn,float active,float clock)
            {
                bool hole=Pit(kind), spores=Spores(kind), sharp=Teeth(kind);
                if(lastKind!=kind)
                {
                    spikes.gameObject.SetActive(sharp && kind!=14);
                    boulder.gameObject.SetActive(!sharp && !spores);
                    cloud.gameObject.SetActive(spores || kind==14);
                    lastKind=kind;
                }
                signal.gameObject.SetActive(warn>0);
                signal.localScale=new Vector3(.3f+.7f*warn,1,1);
                float sign=flip?-1:1;
                float shake=warn*.035f*Mathf.Sin(35*clock);
                deck.localPosition=new Vector3(0,-.09f+shake-(hole?active*.78f:0),0);
                mover.localRotation=Quaternion.identity;
                mover.localScale=Vector3.one;
                float x=0,y=0;
                if(hole) y=-.82f;
                else if(spores)
                {
                    y=active>0?.03f:-1;
                    mover.localScale=new Vector3(1,.25f+active*(.9f+.21f*Mathf.Sin(clock*22+id)),1);
                    if(kind==7||kind==11||kind==18) mover.localScale=new Vector3(1,.08f,1);
                }
                else if(kind==3)
                {
                    mover.localRotation=Quaternion.Euler(0,0,90*sign);
                    mover.localScale=new Vector3(.45f,width/.72f,1);
                    x=sign*width*(1-active); y=.4f;
                }
                else if(sharp) y=-.75f+active*.78f;
                else if(kind==13||kind==24||kind==6||kind==5)
                {
                    x=sign*(width+.08f)*(1-active); y=.44f;
                    if(kind==5) mover.localRotation=Quaternion.Euler(0,0,sign*65*(1-active));
                }
                else if(kind==22 || kind==19 || kind==20)
                {
                    y=-.41f+active*.78f;
                    if(kind==22) mover.localRotation=Quaternion.Euler(0,clock*120,0);
                }
                else y=2.65f-active*2.12f+shake;
                if(!sharp && !spores) boulder.gameObject.SetActive(active>0 || warn>0);
                if(kind==3) spikes.gameObject.SetActive(active>0 || warn>0);
                mover.localPosition=new Vector3(x,y,0);
            }
        }

        bool Reserved(int i)
        {
            foreach(var p in people)
            {
                var d=p-Center(i);
                if(Mathf.Abs(Vector2.Dot(d,Axis(i)))<=plan.length[i]*.5f+6 &&
                   Mathf.Abs(d.x*plan.dz[i]-d.y*plan.dx[i])<6) return true;
            }
            return false;
        }
        void Shift()
        {
            if(state.pending<0 && state.clock>=state.change-3)
            {
                int count=0;
                for(int i=0;i<7;i++)
                    if(i!=previous && i!=previous2 && !Reserved(i) && plan.rng.Next(++count)==0)
                        state.pending=i;
                if(count==0) state.change=state.clock+8;
                sendIn=0;
            }
            int pick=state.pending;
            if(pick<0) return;
            if(Reserved(pick)) { state.pending=-1; state.change=state.clock+8; sendIn=0; return; }
            if(state.clock<state.change) return;
            state.variants^=1<<pick;
            for(int j=0;j<5;j++) state.fired[pick*5+j]=-20;
            previous2=previous; previous=pick;
            state.change=state.clock+plan.rng.Next(25,46);
            state.pending=-1; sendIn=0;
        }
        internal int Tick(float dt,bool authority,bool alive,System.Action rumble)
        {
            sendIn-=dt;
            immune-=dt;
            if(!authority && !synced) return 0;
            state.clock+=dt;
            if(authority) Shift();
            MoveRocks();
            Vector2 here=people[0];
            var player=area.ToWorld(here);
            foreach(var den in dens) den.Animate(state.clock,player);
            if(alive && progress<7)
            {
                Vector2 d=here-Node(progress+1);
                if(Mathf.Abs(d.x)<1.98f && Mathf.Abs(d.y)<1.98f) progress++;
            }
            int hit=0;
            fall=false;

            foreach(var t in traps)
            {
                int i=t.section;
                bool flip=(state.variants&(1<<i))!=0;
                int kind=plan.Kind(i,t.index,flip);
                Vector2 a=Axis(i),center=Center(i)+a*t.offset;
                float at=Vector2.Dot(here-center,a);
                bool inside=Mathf.Abs(at)<.68f && (here-center).sqrMagnitude<4;
                bool triggered=kind==1||kind==16;
                float warning=2-.15f*plan.level[i];
                float time=state.clock-state.fired[t.id];
                if(triggered)
                {
                    if(authority && time>=7)
                        foreach(var p in people)
                            if((p-center).sqrMagnitude<4 && Mathf.Abs(Vector2.Dot(p-center,a))<.55f)
                            {
                                state.fired[t.id]=state.clock; time=0; sendIn=0; break;
                            }
                }
                else time=(state.clock+(flip ? plan.level[i]-1-t.index : t.index)*1.6f+i*.65f)%6;
                float warn=time<warning ? .1f+.9f*time/warning : 0;
                float active=Mathf.Clamp01(Mathf.Min(time-warning,warning+1.65f-time)*5);
                if(!t.warning && warn>0 && (here-center).sqrMagnitude<10) rumble();
                t.warning=warn>0;
                t.Render(kind,flip,warn,active,state.clock);
                bool crossed=(last-here).sqrMagnitude<16 && (last-center).sqrMagnitude<16 &&
                    (here-center).sqrMagnitude<16 && Vector2.Dot(last-center,a)*at<0;
                if((inside||crossed) && alive && immune<=0 && active>.6f)
                {
                    hit=6+plan.level[i]; fall=Trap.Pit(kind);
                    immune=1.85f;
                }
            }
            last=here;
            return hit;
        }
    }
}
