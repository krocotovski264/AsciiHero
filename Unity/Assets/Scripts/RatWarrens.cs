using UnityEngine;
using Packet=AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    internal sealed partial class RatMaze
    {
        internal const int Pack=14;
        [System.Serializable] internal sealed class Hunter
        {
            public Vector2 at;
            public float yaw,born=-10,attack=-10,hurt=-10;
            public int life=30;
            public bool right;
            internal bool Live(float now)=>life>0 && born>=0 && now-born>.65f;
            internal void Interrupt(float now)
            {
                hurt=now; attack=-10;
            }
        }
        internal sealed class Warren
        {
            internal RatGait rig;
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
                int room=RatMazePlan.Entry[z],len=plan.Route(z,room,plan.open);
                int middle=-1,best=99;
                for(int k=0;k<len-1;k++)
                {
                    int e=plan.path[k]%40;
                    room=room==RatMazePlan.A(e)?RatMazePlan.B(e):RatMazePlan.A(e);
                    int score=Mathf.Abs(2*(k+1)-len);
                    if(score<best && (room%5==0 || room%5==4 || room<5 || room>=20)) {middle=room;best=score;}
                }
                for(int slot=0;slot<2;slot++)
                {
                    int i=z*2+slot;
                    room=slot==0?(middle<0?2:middle):RatMazePlan.Exit[z];
                    Vector2 center=Room(z,room);
                    Vector2 face=room%5==0?Vector2.right:room%5==4?Vector2.left:room<5?Vector2.up:Vector2.down;
                    if(slot==1 && z<6 && Vector2.Dot(Node(z+1)-center,face)<0)
                        face=room<5?Vector2.up:Vector2.down;
                    var mouth=center-face*2.39f;
                    warrens[i]=new Warren{mouth=mouth,face=face,goal=center};
                    state.hunters[i]=new Hunter {at=mouth+face*.41f,yaw=Mathf.Atan2(-face.x,face.y)*Mathf.Rad2Deg};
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
    }

    public partial class Game
    {
        void HurtHunter(int i,Vector3 from,float reach,int damage)
        {
            var maze=ratMaze;
            if(maze==null || i<0 || i>=RatMaze.Pack) return;
            var h=maze.state.hunters[i];
            var m=maze.area.ToMap(from);
            float now=maze.state.clock;
            if(h==null || !h.Live(now) || (h.at-m).sqrMagnitude>reach*reach || !maze.area.Sight(m,h.at)) return;
            h.life=Mathf.Max(0,h.life-damage);
            h.Interrupt(now);
            maze.warrens[i].ready=now+.52f;
            maze.sendIn=0;
            RatSound(h.at,"hit_flesh",.78f,h.life==0?.64f:.92f);
        }

        void HunterTick(float dt,bool host)
        {
            var maze=ratMaze;
            var area=maze.area;
            float now=maze.state.clock;
            var me=area.ToMap(pos);
            for(int i=0;i<RatMaze.Pack;i++)
            {
                var h=maze.state.hunters[i];
                var w=maze.warrens[i];
                if(h==null || w==null) continue;
                if(h.Live(now) && player.Cutting && hp>0 && maze.drop<=0)
                {
                    var to=h.at-me;
                    var facing=new Vector2(-Mathf.Sin(player.heading),Mathf.Cos(player.heading));
                    if(to.magnitude<=player.Reach && (player.Around || Vector2.Dot(to.normalized,facing)>.3f)
                        && area.Sight(me,h.at) && player.atkHits.Add(6000+i))
                    {
                        if(host) HurtHunter(i,pos,player.Reach,cfg.weapon=="none"?6:10);
                        else lan.Send(1,new Packet{kind="ratHit",region=RatMaze.Id,number=i});
                    }
                }
                if(host && h.life>0) Hunt(maze,h,w,dt);
                bool visible=h.born>=0 && (h.at-me).sqrMagnitude<22*22 && (h.life>0 || now-h.hurt<2.5f)
                    && area.Sight(me,h.at);
                if(!visible)
                {
                    if(w.rig!=null) { maze.Recycle(w.rig); w.rig=null; }
                    continue;
                }
                float age=now-h.born;
                Vector3 p=area.ToWorld(h.at);
                if(w.rig==null) w.rig=maze.Acquire(mats,p,h.yaw);
                if(!host && age>1 && h.life>0 && area.Sight(area.ToMap(w.rig.root.position),h.at))
                    p=Vector3.Lerp(w.rig.root.position,p,1-Mathf.Exp(-16*dt));
                float emerge=Mathf.SmoothStep(0,1,age/1.05f);
                float death=h.life>0?0:Mathf.SmoothStep(0,1,(now-h.hurt)/.49f);
                p+=Vector3.down*(.26f*(1-emerge)+(h.life>0?0:Mathf.SmoothStep(0,1,(now-h.hurt-1.6f)/.88f)));
                w.rig.Pose(dt,p,Mathf.LerpAngle(w.rig.root.eulerAngles.y,h.yaw,age<.12f?1:dt*21),
                    now+i*.79f,emerge,(now-h.attack)/.83f,h.right,(now-h.hurt)/.38f,death);
            }
        }

        void Hunt(RatMaze maze,RatMaze.Hunter h,RatMaze.Warren w,float dt)
        {
            var area=maze.area;
            float now=maze.state.clock,range=h.born<0?7.4f:12;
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
            if(h.born<0)
            {
                if(!seen) return;
                h.born=now;maze.sendIn=0;
                RatSound(h.at,"step_gravel",.95f,.56f);
            }
            float age=now-h.born;
            if(age<1)
            {
                h.at=w.mouth+w.face*Mathf.Lerp(-.25f,1.48f,Mathf.SmoothStep(0,1,age));
                return;
            }
            if(now-h.hurt<.38f) { w.speed=0; return; }
            if(seen) { w.memory=now+3.1f;w.goal=target; }
            float swing=now-h.attack;
            var heading=new Vector2(-Mathf.Sin(h.yaw*Mathf.Deg2Rad),Mathf.Cos(h.yaw*Mathf.Deg2Rad));
            if(swing<.83f)
            {
                if(swing>=.35f && !w.connected)
                {
                    w.connected=true;
                    if(!seen || range>1.31f || Vector2.Dot(heading,(target-h.at).normalized)<.32f) return;
                    var toward=new Vector2(target.x-h.at.x,h.at.y-target.y).normalized;
                    if(remote!=null?remote.dash:dashT<DASH_T+.15f) return;
                    bool block=remote!=null?remote.guard && Vector2.Dot(toward,new Vector2(Mathf.Sin(remote.heading),Mathf.Cos(remote.heading)))>.25f
                        :player.guardHeld && player.CoversGuard(toward);
                    if(block)
                    {
                        RatSound(h.at,"block_clash",.65f,.85f);h.Interrupt(now);maze.sendIn=0;
                    }
                    else if(remote!=null) LanSendDamage(remote.id,RatMaze.Id,8,false);
                    else Damage(8);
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
            h.yaw=Mathf.MoveTowardsAngle(h.yaw,yaw,dt*480);
            float turn=Mathf.Abs(Mathf.DeltaAngle(h.yaw,yaw));
            if(seen && range<1.04f && turn<21 && now>w.ready)
            {
                h.attack=now;h.right=!h.right;w.connected=false;w.speed=0;
                w.ready=now+(h.right?1.06f:1.55f);
                maze.sendIn=0;
                RatSound(h.at,"swing",.6f,.87f);
                return;
            }
            float speed=turn>55?0:Mathf.Clamp((dir.magnitude-.82f)*3.6f,0,4.2f);
            if(!seen) speed=2.7f;
            w.speed=Mathf.MoveTowards(w.speed,speed,dt*14);
            var next=h.at+dir.normalized*Mathf.Min(dir.magnitude,w.speed*dt);
            foreach(var other in maze.state.hunters)
            {
                if(other==h || !other.Live(now)) continue;
                var d=next-other.at;
                if(d.sqrMagnitude<.42f) next+=d.normalized*(.65f-d.magnitude)*.5f;
            }
            var worldPoint=area.ToWorld(next);
            var safe=area.CollideW(new Vector2(worldPoint.x,worldPoint.z),.27f);
            h.at=area.ToMap(new Vector3(safe.x,0,safe.y));
        }
    }
}
