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
            float h=Mathf.Min(42*k,(safe.yMax-y-44*k)/7);
            GUI.Label(new Rect(x,y,width,28*k),"ЛОКАЦИИ",sTitle);
            y+=32*k;
            string[] labels={"Мир 1 · Поле","Мир 2 · Тест брони","Крысиная гора","Чертог доспехов","Сюжет","Назад к герою"};
            for(int i=0;i<labels.Length;i++)
            {
                if (!Button(new Rect(x,y+i*(h+6*k),width,h),labels[i],i==2,sSmallBtn())) continue;
                devLocations=false;
                if(i==0) EnterWorld(1);
                if(i==1) StartArmorTest();
                if(i==2) StartTest(new RatMaze(System.Guid.NewGuid().GetHashCode(),1));
                if(i==3) StartTest(null,true);
                if(i==4) StartStory();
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
                ratMaze.state.pending>=0 ? (ratMaze.state.closing ? "Ход закрывается" : "Скалы расходятся")+" · "+(ratMaze.state.pending+1)+"/7" :
                "Участок "+(ratMaze.progress+1)+"   ·   сложность "+ratMaze.plan.level[ratMaze.progress]+"/5";
            GUI.Label(new Rect(x,y+30*k,320*k,21*k),"  "+hint,sSmall);
            if(lan==null && Button(new Rect(safe.xMax-125*k,y,115*k,32*k),"К СПИСКУ",false,sSmallBtn()))
            {
                LeaveWorld(); devLocations=true; inMenu=false;
            }
        }

        void RatSound(Vector2 point,string sound,float volume,float pitch)
        {
            if(sfx!=null && ratMaze!=null)
                sfx.Play(sound,volume,pitch,at:ratMaze.area.ToWorld(point,.55f));
        }

        void RatMazeTick(float dt)
        {
            var f=ratMaze;
            bool authority=lan==null || lanHost;
            f.sprint=player.maxSpeed;
            f.people.Clear();
            f.people.Add(f.area.ToMap(pos));
            if(lanHost)
                foreach(var p in lanPoses.Values)
                    if(p.id!=lanId && p.region==RatMaze.Id) f.people.Add(f.area.ToMap(new Vector3(p.x,0,p.z)));
            int previous=f.progress;
            int hit=f.Tick(dt,authority,hp>0,RatSound);
            HunterTick(dt,authority);
            for(int i=0;i<loc.piles.Count;i++) if(i%5>=2)
            {
                var pile=loc.piles[i];
                bool near=(pos-loc.origin-pile.pos).sqrMagnitude<400;
                if(pile.root.activeSelf!=near) pile.root.SetActive(near);
            }
            if(f.drop<=0 && !f.fall) PickUpArmourPiles();
            if(f.mapDirty)
            {
                visT=0;
                // A delayed LAN pose can put a guest just inside a newly closed corridor.
                if(!authority && !f.area.Walk(f.area.ToMap(pos)))
                {
                    Vector2 at=f.area.ToMap(pos), safePoint=RatMaze.Node(f.progress);
                    float nearest=float.MaxValue;
                    for(int z=0;z<7;z++) for(int j=0;j<25;j++)
                    {
                        var c=RatMaze.Room(z,j);
                        float d=(c-at).sqrMagnitude;
                        if(d<nearest) { safePoint=c; nearest=d; }
                    }
                    pos=f.area.ToWorld(safePoint); dashT=99; player.ResetSim();
                    hero.go.transform.position=pos;
                }
                if(mapFor==loc) { if(mapTex!=null) Destroy(mapTex); mapTex=null; mapFor=null; }
                f.mapDirty=false;
            }
            if(previous!=f.progress) sfx?.Play("drip",.8f);
            if(hit>0)
            {
                Damage(hit);
                if(f.fall && hp>0)
                {
                    ResetCommands(); f.drop=.61f; f.dropOrigin=pos;
                    player.ResetSim(); dashT=99;
                    hero.go.transform.position=pos;
                }
            }
            if(f.drop>0)
            {
                f.drop=Mathf.Max(0,f.drop-dt);
                float t=1-f.drop/.61f;
                pos=f.drop>0?f.dropOrigin:f.Checkpoint();
                hero.go.transform.position=pos-Vector3.up*(f.drop>0?2.45f*t*t:0);
                hero.go.transform.rotation*=Quaternion.Euler(14*Mathf.Sin(t*Mathf.PI),0,16*Mathf.Sin(t*Mathf.PI));
                if(f.drop>0) player.Fall(.61f*t);
                if(f.drop<=0) { player.ResetSim(); player.Land(4.9f/.61f); camTgt=pos+Vector3.up*.6f; }
            }
            if(lanHost && f.sendIn<=0)
            {
                f.sendIn=.12f;
                LanSendToRoom(RatMaze.Id,new Packet { kind="ratMaze", region=RatMaze.Id, text=f.Snapshot() });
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
            gx0=gy0=0; gw=gh=560;
            walk=new bool[gw*gh]; cellBiome=new string[walk.Length];
            for(int z=0;z<7;z++)
            {
                for(int j=0;j<25;j++) PaintBurrow(RatMaze.Room(z,j),5,5,true);
                if(z>0)
                {
                    RatMaze.Bridge(z,out var mid,out bool alongX);
                    PaintBurrow(mid,4,4,true);
                }
            }
            // Rock skin encloses every possible corridor. Sliding stone fills the closed links.
            for(int e=0;e<RatMazePlan.Links;e++) Passage(e,p.width[e]*.5f,true);
            bounds=Rect.MinMaxRect(-140,0,0,140);
        }
        void PaintBurrow(Vector2 c,float w,float d,bool open)
        {
            int x=Mathf.RoundToInt((c.x-w*.5f)*4), y=Mathf.RoundToInt((c.y-d*.5f)*4);
            int xmax=x+Mathf.RoundToInt(w*4), ymax=y+Mathf.RoundToInt(d*4);
            for(int j=y;j<ymax;j++) for(int i=x;i<xmax;i++)
            {
                walk[j*gw+i]=open;
                cellBiome[j*gw+i]=open?"cave":null;
            }
        }
        internal void Passage(int e,float width,bool open)
        {
            bool x=e%40<20;
            PaintBurrow(RatMaze.Mid(e),x?4:width,x?width:4,open);
        }
        internal void RefreshBurrow() => BuildPathGrid();
    }

    internal sealed partial class RatMaze
    {
        internal const string Id="dev_rat_mountain",Title="Крысиная гора";
        internal readonly RatMazePlan plan;
        internal readonly int decorSeed;
        internal StoryLocation area;
        internal int progress;
        internal float sendIn,drop,sprint;
        internal Vector3 dropOrigin;
        internal bool fall,mapDirty;
        internal readonly List<Vector2> people=new List<Vector2>();
        [System.Serializable] internal sealed class State
        {
            public float clock,change,start;
            public bool[] links;
            public int pending=-1,opening=-1,shutting=-1;
            public bool closing;
            [System.NonSerialized] public Hunter[] hunters=new Hunter[Pack];
            public Hunter[] actors;
            public float[] fired=new float[35];
        }
        internal State state=new State();
        readonly List<Trap> traps=new List<Trap>();
        float immune;
        bool synced;
        Vector2 last;
        internal RatMaze(int seed,int players)
        {
            plan=new RatMazePlan(seed,players);
            decorSeed=seed^0x6d5f73;
            state.links=(bool[])plan.open.Clone();
            state.change=5;
            for(int i=0;i<35;i++) state.fired[i]=-20;
            last=Node(0);
        }
        internal static Vector2 Room(int z,int r)=>new Vector2(RatMazePlan.X(z,r),RatMazePlan.Z(z,r));
        internal static Vector2 Mid(int e)=>(Room(e/40,RatMazePlan.A(e%40))+Room(e/40,RatMazePlan.B(e%40)))*.5f;
        internal static void Bridge(int z,out Vector2 mid,out bool horizontal)
        {
            Vector2 a=Room(z-1,RatMazePlan.Exit[z-1]), b=Room(z,RatMazePlan.Entry[z]);
            mid=(a+b)*.5f; horizontal=a.x!=b.x;
        }
        internal static Vector2 Node(int i)=>i==7?Room(6,RatMazePlan.Exit[6]):Room(i,RatMazePlan.Entry[i]);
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
            if(snapshot==null || snapshot.fired==null || snapshot.fired.Length!=35 || snapshot.links==null || snapshot.links.Length!=RatMazePlan.Links) return;
            if(snapshot.actors==null || snapshot.actors.Length>Pack || warrens[Pack-1]==null) return;
            snapshot.hunters=new Hunter[Pack];
            foreach(var h in snapshot.actors)
            {
                if(h==null || h.id<0 || h.id>=Pack || snapshot.hunters[h.id]!=null) return;
                snapshot.hunters[h.id]=h;
            }
            for(int i=Rats;i<Pack;i++) if(snapshot.hunters[i]==null) return;
            state=snapshot; synced=true;
        }

        // Local Z follows the passage. All moving parts are children of its culling root.
        static readonly Dictionary<Vector3,Mesh> boxes=new Dictionary<Vector3,Mesh>();
        static Mesh tooth;
        static Mesh CaveProp(string name)
        {
            if(!props.TryGetValue(name,out Mesh mesh)) props[name]=mesh=Cave.CaveMesh(name,Vector3.one);
            return mesh;
        }
        Material earth,bone,glow;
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
        System.Collections.IEnumerator BuildParts(Mats m)
        {
            bone=m.Mid(m["BONE"]);
            glow=m.Mid(m.Tint("GLOWSHROOM",0xbce57a,0x679140));
            var idol=CampaignModels.Load("earth-ratman-statue",m,CampaignModels.Form.Statue);
            var rib=CaveProp("b_rib");
            var skull=CaveProp("skull");
            var stone=CaveProp("boulder_a");
            var cap=MeshGen.Sphere(.18f,8,5);
            var fur=m.Tint("HAIR",0x916a51);
            var straw=m.Mid(m.Tint("WOOD",0xb58a52));
            var roots=m.Mid(m.Tint("ROCK",0x86593e));
            var hollow=MeshGen.Sphere(.25f,12,8);
            if(tooth==null) tooth=MeshGen.Cylinder(.095f,.008f,.72f,6);
            var walls=area.faultRock;
            var shale=CaveProp("boulder_b");
            var dust=MeshGen.Sphere(.085f,6,4);
            earth=m["CAVEFLOOR"];
            for(int z=0;z<7;z++)
            {
                for(int r=0;r<25;r++)
                {
                    var floor=Group(area.root.transform,StoryLocation.L3(Room(z,r)),"Chamber");
                    Box(floor,earth,0,-.1f,0,5,.2f,5);
                    int hash=plan.type[z]*7+r*53;
                    float sx=(hash%2==0?1:-1)*2.03f, sz=(hash%5<3?1:-1)*2;
                    if(hash%3!=0)
                    {
                        var ledge=MeshGen.Obj(hash%2==1?shale:stone,m.Big(m["WETROCK"]),floor,Vector3.zero,Quaternion.identity,false,"Scree").transform;
                        var b=ledge.GetComponent<MeshFilter>().sharedMesh.bounds;
                        ledge.localScale=new Vector3(.66f/b.size.x,(.14f+.065f*(hash%7))/b.size.y,.73f/b.size.z);
                        ledge.localRotation=Quaternion.Euler(0,hash,0);
                        ledge.localPosition=new Vector3(-sx,.04f,-sz)-ledge.localRotation*Vector3.Scale(b.center,ledge.localScale);
                    }
                    if(hash%4==0) area.Fungi(floor,m,sx,sz);
                    if(hash%3==0) Prop("Nest",floor,straw,new Vector3(sx,-.07f,sz),.8f,hash);
                    if(hash%5==1) Prop("Skull",floor,bone,new Vector3(-sx,.01f,sz),.52f,hash);
                    if(hash%7==3) MeshGen.Obj(rib,bone,floor,new Vector3(sx,.01f,-sz),Quaternion.Euler(0,hash,0),false,"Remains");
                }
                if(z>0)
                {
                    Bridge(z,out var mid,out bool alongX);
                    var threshold=Group(area.root.transform,StoryLocation.L3(mid),"Threshold");
                    if(alongX) threshold.localRotation=Quaternion.Euler(0,90,0);
                    Box(threshold,earth,0,-.1f,0,4,.2f,4);
                    for(int s=-1;s<=1;s+=2)
                    {
                        area.Fungi(threshold,m,1.7f*s,0);
                        Prop("Skull",threshold,bone,new Vector3(1.68f*s,0,.65f),.55f,90*s);
                    }
                }
                for(int j=0;j<40;j++)
                {
                    int e=z*40+j;
                    float w=plan.width[e]*.5f;
                    var root=Group(area.root.transform,StoryLocation.L3(Mid(e)),"Tunnel");
                    if(j<20) root.localRotation=Quaternion.Euler(0,-90,0);
                    gates[e]=new Gate(root,w,area.faults[plan.width[e]-7+4*((e+plan.type[z])%3)],dust,walls,earth);
                    int slot=System.Array.IndexOf(plan.traps,e,z*5,plan.level[z]);
                    if(slot<0) Box(root,earth,0,-.1f,0,w,.2f,4);
                    else traps.Add(new Trap(root,w,e,slot,plan,m,earth,bone,glow,cap));
                }
                yield return null;
            }
            PlaceWarrens(m,roots,hollow);
            for(int i=0;i<8;i++)
            {
                var node=Group(area.root.transform,StoryLocation.L3(Node(i)),"Landing");

                if(idol!=null && (i==0 || i==7))
                {
                    var stand=Group(node,new Vector3(1.37f,0,i==0?-1.35f:1.35f),"Rat King");
                    stand.localRotation=Quaternion.Euler(0,i==0?-40:210,0);
                    stand.localScale=Vector3.one*(2.15f/Mathf.Max(.1f,idol.height));
                    CampaignModels.Attach(idol,stand);
                    area.colliders.Add(Collider2.Circle(-Node(i).x+1.37f,Node(i).y+stand.localPosition.z,.35f));
                }
                for(int b=0;b<5;b++)
                    MeshGen.Obj(b==0?skull:rib,bone,node,new Vector3(-1.5f+.09f*b,.02f,1.35f+.16f*Mathf.Sin(7*b+i)),Quaternion.Euler(0,b*37,0),false,"Gnawed bones");
                area.Fungi(node,m,1.42f,-1.45f);
                // Face the open landing from its back wall, clear of the two portals.
                Vector2 face=new Vector2(Node(i).x%45<20?1:-1,Node(i).y%45<20?1:-1).normalized;
                var den=Group(node,StoryLocation.L3(-face*2.72f),"Warren");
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
            }
        }
        internal System.Collections.IEnumerator Build(StoryLocation location,Mats mats)
        {
            area=location;
            yield return BuildParts(mats);
            ApplyLinks();
        }
    }
}
