using UnityEngine;
using Packet=AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    internal sealed partial class RatMaze
    {
        internal const int Rats=RatMazePlan.Rats,Pack=Rats+RatMazePlan.Guards;
        readonly int[] wave=new int[RatMazePlan.Dens];
        readonly float[] nextWave=new float[RatMazePlan.Dens];
        [System.Serializable] internal sealed class Hunter
        {
            public Vector2 at;
            public SpellAffliction effects;
            public float yaw,born=-10,attack=-10,hurt=-10;
            public int life,id;
            [System.NonSerialized] internal string pendingDefender;
            public bool veteran;
            public bool right;
            internal bool Live(float now)=>life>0 && born>=0 && now-born>.39f;
            internal void Interrupt(float now)
            {
                hurt=now; attack=-10;
            }
        }
        internal sealed class Warren
        {
            internal RatGait rig;
            internal CryptGuard guard;
            internal ArmourPile loot;
            internal Vector2 mouth,face,goal,step;
            internal float speed,repath,memory,ready;
            internal bool connected;
        }
        internal readonly Warren[] warrens=new Warren[Pack];
        readonly System.Collections.Generic.Stack<RatGait> idle=new System.Collections.Generic.Stack<RatGait>();
        internal void Recycle(RatGait gait)
        {
            gait.root.gameObject.SetActive(false);
            idle.Push(gait);
        }
        internal RatGait Acquire(Mats mats,Vector3 position,float yaw)
        {
            var gait=idle.Count>0?idle.Pop():new RatGait(area.root.transform,mats,position);
            gait.Reset(position,yaw);
            return gait;
        }
        // Called once after static culling and glyph generation have finished.
        internal void PrepareHunters(Mats mats)
        {
            Recycle(new RatGait(area.root.transform,mats,area.ToWorld(Node(0))));
        }

        internal void PlaceWarrens(Mats m,Material roots,Mesh hollow)
        {
            // Fixed perimeter walls only. No den can turn into an open passage.
            for(int z=0;z<7;z++)
            {
                for(int slot=0;slot<2;slot++)
                {
                    int i=z*2+slot;
                    int room=slot==0?plan.denRoom[z]:RatMazePlan.Exit[z];
                    Vector2 center=Room(z,room);
                    Vector2 face=room%5==0?Vector2.right:room%5==4?Vector2.left:room<5?Vector2.up:Vector2.down;
                    if(slot==1 && z<6 && Vector2.Dot(Node(z+1)-center,face)<0)
                        face=room<5?Vector2.up:Vector2.down;
                    var mouth=center-face*2.39f;
                    for(int n=0;n<RatMazePlan.Slots;n++)
                    {
                        int index=i*RatMazePlan.Slots+n;
                        warrens[index]=new Warren{mouth=mouth,face=face,goal=center};
                        state.hunters[index]=new Hunter {id=index,at=mouth+face*.41f};
                    }
                    var den=Group(area.root.transform,StoryLocation.L3(mouth),"Stalker tunnel");
                    den.localRotation=Quaternion.LookRotation(StoryLocation.L3(face));
                    var rim=Prop("Burrow",den,roots,Vector3.down*.12f,1.9f,0);
                    rim.localScale=new Vector3(1.95f,3.8f,1.32f);
                    rim.localPosition=Vector3.up*.62f;
                    var dark=MeshGen.Obj(hollow,m["DARK"],den,new Vector3(0,.41f,.25f),Quaternion.identity,false,"Tunnel").transform;
                    dark.localScale=new Vector3(2.45f,2.38f,1.16f);
                    Prop("Skull",den,bone,new Vector3(.84f,0,.43f),.34f,45);
                }
            }
        }

        internal void Broods()
        {
            float now=state.clock;
            for(int d=0;d<wave.Length;d++)
            {
                if(wave[d]>=plan.broods[d] || now<nextWave[d]) continue;
                int first=d*RatMazePlan.Slots;
                var den=warrens[first];
                var watch=den.mouth+den.face*.57f;
                bool clear=true;
                for(int j=0;j<RatMazePlan.Slots;j++)
                {
                    var prior=state.hunters[first+j];
                    if(prior.life>0 || now-prior.hurt<1.6f) { clear=false;break; }
                }
                if(!clear) continue;
                foreach(var p in people)
                {
                    if((p-watch).sqrMagnitude>81 || !area.Sight(watch,p)) continue;
                    int group=first+wave[d]++;
                    for(int n=0;n<RatMazePlan.Slots;n++)
                    {
                        int id=first+n;
                        var w=warrens[id];
                        w.memory=w.speed=w.ready=w.repath=0;
                        w.connected=false;
                        bool tough=plan.veteran[group*RatMazePlan.Slots+n];
                        state.hunters[id]=new Hunter { id=id,at=watch,born=n<plan.sizes[group]?now+.225f*n:-10,
                            veteran=tough,life=n>=plan.sizes[group]?0:RatMazePlan.RatHealth(tough),
                            yaw=Mathf.Atan2(-den.face.x,den.face.y)*Mathf.Rad2Deg };
                    }
                    nextWave[d]=now+4.4f;
                    sendIn=0;
                    break;
                }
            }
        }
        // Keep stable IDs across snapshots and omit the empty and spent rat slots.
        readonly System.Collections.Generic.List<Hunter> active=new System.Collections.Generic.List<Hunter>(Pack);
        internal string Snapshot()
        {
            active.Clear();
            foreach(var h in state.hunters)
                if(h.id>=Rats || h.born>=0 && (h.life>0 || state.clock-h.hurt<2.6f)) active.Add(h);
            state.actors=active.ToArray();
            return JsonUtility.ToJson(state);
        }
    }

    public partial class Game
    {
        // A single swing can strike the whole cluster. Both local and LAN hits
        // use the first contact as the centre and test both lines of sight.
        bool SweepWarren(Vector3 from,float heading,float reach,bool around,bool guest,int remotePower=0)
        {
            var maze=ratMaze;
            if(maze==null || maze.area==null || maze.warrens[0]==null) return false;
            var me=maze.area.ToMap(from);
            var facing=new Vector2(-Mathf.Sin(heading),Mathf.Cos(heading));
            float now=maze.state.clock,best=float.MaxValue;
            int first=-1;
            foreach(var h in maze.state.hunters)
            {
                if(h==null || !h.Live(now)) continue;
                var d=h.at-me;
                float alignment=Vector2.Dot(d.normalized,facing);
                if(d.sqrMagnitude>reach*reach || (!around && alignment<.22f) || !maze.area.Sight(me,h.at)) continue;
                float score=d.magnitude-.38f*alignment;
                if(score<best) { best=score;first=h.id; }
            }
            if(first<0) return false;
            if(guest)
            {
                lan.Send(1,new Packet{kind="ratHit",region=RatMaze.Id,heading=heading,pace=reach,flag=around,number=StrongHit(10)});
                return true;
            }
            var impact=maze.state.hunters[first].at;
            int hits=0;
            foreach(var h in maze.state.hunters)
            {
                if(h==null || !h.Live(now)) continue;
                var d=h.at-me;
                float dot=Vector2.Dot(facing,d.normalized);
                bool direct=d.magnitude<=reach && (around || dot>=.22f);
                if(d.sqrMagnitude>(reach+.65f)*(reach+.65f)) continue;
                int damage=RatMazePlan.SweepDamage(direct,around,dot,d.magnitude,reach,(h.at-impact).sqrMagnitude,
                    maze.area.Sight(me,h.at),direct || maze.area.Sight(impact,h.at));
                if(damage==0) continue;
                damage=remotePower>0?Mathf.RoundToInt(damage*remotePower*.1f):StrongHit(damage);
                if (h.id < RatMaze.Rats && damage > 0 && Random.value < RatPainChance)
                    RatVoice("ratPain", maze.area.ToWorld(h.at, .55f));
                h.life=Mathf.Max(0,h.life-damage);
                h.Interrupt(now);
                maze.warrens[h.id].ready=now+.52f;
                hits++;
            }
            maze.sendIn=0;
            RatSound(impact,"hit_flesh",.8f,hits>1?.69f:.91f);
            return true;
        }

        void HunterTick(float dt,bool host)
        {
            var maze=ratMaze;
            var area=maze.area;
            float now=maze.state.clock;
            var me=area.ToMap(pos);
            if(host && (hp>0 || maze.people.Count>1)) maze.Broods();
            if(player.Cutting && hp>0 && maze.drop<=0 && !player.atkHits.Contains(6000)
                && SweepWarren(pos,player.heading,player.Reach,player.Around,!host)) player.atkHits.Add(6000);
            for(int i=0;i<RatMaze.Pack;i++)
            {
                var h=maze.state.hunters[i];
                var w=maze.warrens[i];
                if(w==null) continue;
                bool present=h!=null && h.born>=0 && now>=h.born;
                bool guard=i>=RatMaze.Rats;
                if(host && present && h.life>0)
                {
                    int tick=h.effects.Tick(dt);
                    if(tick>0)
                    {
                        h.life=Mathf.Max(0,h.life-tick);
                        if(h.life==0) h.Interrupt(now);
                        maze.sendIn=0;
                    }
                    if(h.life>0) Hunt(maze,h,w,dt);
                }
                if(guard && present && h.life<=0 && now-h.hurt>.55f && w.loot.locked)
                {
                    w.loot.pos=StoryLocation.L3(h.at);
                    w.loot.root.transform.localPosition=w.loot.pos;
                    w.loot.locked=false;
                }
                if(guard)
                {
                    bool show=!w.loot.locked && w.loot.Count>0 && (h.at-me).sqrMagnitude<400;
                    if(w.loot.root.activeSelf!=show) w.loot.root.SetActive(show);
                }
                bool visible=present && (h.at-me).sqrMagnitude<22*22 && (h.life>0 || now-h.hurt<1.55f)
                    && area.Sight(me,h.at);
                if(!visible)
                {
                    if(w.rig!=null) { maze.Recycle(w.rig); w.rig=null; }
                    if(w.guard!=null)
                    {
                        w.guard.root.gameObject.SetActive(false);
                        maze.guards[i&1].Push(w.guard);
                        w.guard=null;
                    }
                    continue;
                }
                float age=now-h.born;
                Vector3 p=area.ToWorld(h.at);
                if(guard)
                {
                    if(w.guard==null)
                    {
                        var pool=maze.guards[i&1];
                        w.guard=pool.Count>0?pool.Pop():CreateGuard(area,(i&1)!=0);
                    }
                    w.guard.Pose(p,h,now,dt);
                    continue;
                }
                if(w.rig==null) w.rig=maze.Acquire(mats,p,h.yaw);
                w.rig.Outfit(h.veteran,i);
                if(!host && age>1 && h.life>0 && area.Sight(area.ToMap(w.rig.root.position),h.at))
                    p=Vector3.Lerp(w.rig.root.position,p,1-Mathf.Exp(-16*dt));
                float emerge=Mathf.SmoothStep(0,1,age/.7f);
                float death=h.life>0?0:Mathf.SmoothStep(0,1,(now-h.hurt)/.49f);
                p+=Vector3.down*(.26f*(1-emerge)+(h.life>0?0:Mathf.SmoothStep(0,1,(now-h.hurt-.89f)/.65f)));
                w.rig.Pose(dt,p,Mathf.LerpAngle(w.rig.root.eulerAngles.y,h.yaw,age<.12f?1:dt*21),
                    now+i*.79f,emerge,(now-h.attack)/.63f,h.right,(now-h.hurt)/.38f,death);
            }
        }

        void Hunt(RatMaze maze,RatMaze.Hunter h,RatMaze.Warren w,float dt)
        {
            var area=maze.area;
            bool guard=h.id>=RatMaze.Rats;
            float now=maze.state.clock,range=guard?8.5f:12;
            Vector2 target=h.at;
            Packet remote=null;
            bool seen=false;
            void Observe(Vector3 world,Packet peer)
            {
                var at=area.ToMap(world);
                float d=(at-h.at).magnitude;
                if(d>range || !area.Sight(h.at,at)) return;
                range=d;target=at;remote=peer;seen=true;
            }
            if(hp>0 && respawnT<=0 && maze.drop<=0) Observe(pos,null);
            if(lanHost) foreach(var p in lanPoses.Values)
                if(p.id!=lanId && p.region==RatMaze.Id && p.number>0) Observe(new Vector3(p.x,0,p.z),p);
            if (!guard && seen && now >= w.memory)
                RatVoice("ratAlert", maze.area.ToWorld(h.at, .55f));
            float age=now-h.born;
            if(!guard && age<.68f && h.hurt<0)
            {
                float t=Mathf.SmoothStep(0,1,age/.68f);
                var side=new Vector2(-w.face.y,w.face.x);
                h.at=w.mouth+w.face*Mathf.Lerp(-.22f,1.8f,t)+side*((h.id%4-1.5f)*.65f*t*t);
                if(age<dt) RatSound(h.at,"step_gravel",.53f,.7f+.07f*(h.id%4));
                if(seen) { w.goal=target;w.memory=now+3; }
                return;
            }
            if(h.effects.Held || now-h.hurt<.38f) { w.speed=0; return; }
            if(seen) { w.memory=now+3.1f;w.goal=target; }
            float swing=now-h.attack;
            var heading=new Vector2(-Mathf.Sin(h.yaw*Mathf.Deg2Rad),Mathf.Cos(h.yaw*Mathf.Deg2Rad));
            if(swing<(guard?RatMaze.GuardSwing:.63f))
            {
                if(swing>=(guard?RatMaze.GuardImpact:.27f) && !w.connected)
                {
                    w.connected=true;
                    if(!seen || range>1.31f || Vector2.Dot(heading,(target-h.at).normalized)<.32f) return;
                    var toward=new Vector2(target.x-h.at.x,h.at.y-target.y).normalized;
                    if(remote!=null?remote.dash:dashT<DASH_T+.15f) return;
                    h.pendingDefender=remote?.id;
                    if(remote!=null)
                    {
                        LanSendDamage(remote.id,RatMaze.Id,guard?7:2,false,toward,h.id+1,h.attack);
                        return;
                    }
                    bool block=BlockHit(toward);
                    if(block)
                    {
                        RatSound(h.at,"block_clash",.65f,.85f);h.Interrupt(now);maze.sendIn=0;
                    }
                    else Damage(guard?7:2);
                }
                return;
            }
            if(!seen && (now>w.memory || (w.goal-h.at).sqrMagnitude<.16f)) { w.speed=0;return; }
            Vector2 dir=w.goal-h.at;
            if(!seen && !area.Sight(h.at,w.goal))
            {
                if(now>=w.repath || maze.mapDirty || (h.at-w.step).sqrMagnitude<.09f)
                { w.step=area.NextStep(h.at,w.goal); w.repath=now+.45f; }
                dir=w.step-h.at;
            }
            float yaw=Mathf.Atan2(-dir.x,dir.y)*Mathf.Rad2Deg;
            h.yaw=Mathf.MoveTowardsAngle(h.yaw,yaw,dt*(guard?230:690));
            float turn=Mathf.Abs(Mathf.DeltaAngle(h.yaw,yaw));
            if(seen && range<1.04f && turn<21 && now>w.ready)
            {
                h.attack=now;h.right=!h.right;w.connected=false;w.speed=0;
                w.ready=now+(guard?1.83f:1.12f+.09f*(h.id%4));
                maze.sendIn=0;
                RatSound(h.at,"swing",.6f,.87f);
                return;
            }
            float speed=turn>55?0:Mathf.Clamp((dir.magnitude-.79f)*5,0,guard?1.25f:4.85f);
            if(!seen) speed=guard?1.15f:3.4f;
            if(!guard && seen && range>1.3f && range<4.4f)
                dir+=new Vector2(-dir.y,dir.x)*((h.id%4-1.5f)*.24f);
            w.speed=Mathf.MoveTowards(w.speed,speed*h.effects.Speed,dt*14);
            var next=h.at+dir.normalized*Mathf.Min(dir.magnitude,w.speed*dt);
            foreach(var other in maze.state.hunters)
            {
                if(other==null || other==h || !other.Live(now)) continue;
                var d=next-other.at;
                if(d.sqrMagnitude<.42f) next+=d.normalized*(.65f-d.magnitude)*.5f;
            }
            var worldPoint=area.ToWorld(next);
            var safe=area.CollideW(new Vector2(worldPoint.x,worldPoint.z),.27f);
            h.at=area.ToMap(new Vector3(safe.x,0,safe.y));
        }
    }
}
