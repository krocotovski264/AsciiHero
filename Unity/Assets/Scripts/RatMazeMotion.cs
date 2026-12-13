using UnityEngine;
namespace AsciiHero
{
    internal sealed partial class RatMaze
    {
        readonly Gate[] gates=new Gate[RatMazePlan.Links];
        readonly bool[] applied=new bool[RatMazePlan.Links];
        bool built;
        int lastOpened=-1,lastClosed=-1,observed=-1,focusTurn;
        bool heardClose;
        static float Ease(float u)
        {
            u=Mathf.Clamp01(u);
            return u*u*u*(10+u*(-15+6*u));
        }

        sealed class Gate
        {
            readonly Transform slab, crown;
            readonly Transform[] chips=new Transform[6];
            readonly float width;
            float pose=-1;
            internal Gate(Transform root,float w,Mesh rock,Mesh grit,Material wall,Material ground)
            {
                width=w;
                slab=Group(root,Vector3.zero,"Fault");
                crown=Group(slab,Vector3.zero,"Loose crust");
                MeshGen.Obj(rock,wall,crown,Vector3.zero,Quaternion.identity,true,"Rock");
                for(int i=0;i<chips.Length;i++)
                    chips[i]=MeshGen.Obj(grit,i%2==0?wall:ground,slab,new Vector3(0,-1,0),Quaternion.identity,false,"Gravel").transform;
            }
            internal void Draw(float closed,float time,bool moving)
            {
                if(!moving && closed==pose) return;
                pose=moving?-1:closed;
                slab.gameObject.SetActive(moving || closed>0);
                if(!slab.gameObject.activeSelf) return;
                float pulse=moving?Mathf.Sin(Mathf.Clamp01(time/2.7f)*Mathf.PI):0;
                float y=-3.75f*(1-closed);
                slab.localPosition=new Vector3(.06f*pulse*Mathf.Sin(time*24),y+.045f*pulse*Mathf.Sin(time*31),0);
                crown.localRotation=Quaternion.Euler(0,0,4*pulse*Mathf.Sin(time*5));
                crown.localPosition=Vector3.up*(pulse*.23f);
                for(int i=0;i<chips.Length;i++)
                {
                    if(chips[i].gameObject.activeSelf!=moving) chips[i].gameObject.SetActive(moving);
                    if(!moving) continue;
                    float t=Mathf.Repeat(time*1.3f+i*.37f,1);
                    var part=chips[i];
                    part.localPosition=new Vector3(width*(i/5f-.5f),-y+(.24f+.75f*pulse)*4*t*(1-t)-.1f,(i%2==0?1:-1)*(1.76f+t*.68f));
                    part.localScale=Vector3.one*(.35f+i*.16f);
                }
            }
        }

        void ApplyLinks()
        {
            bool dirty=false;
            for(int e=0;e<gates.Length;e++)
            {
                bool open=state.links[e];
                if(!built || applied[e]!=open)
                {
                    applied[e]=open;
                    area.Passage(e,plan.width[e]*.5f,open);
                    dirty=true;
                }
                float t=state.clock-state.start;
                if(e==state.opening && state.pending>=0 && t<2.7f)
                    gates[e].Draw(1-Ease((t-.55f)/2.05f),t,true);
                else if(e==state.shutting && state.pending>=0 && !state.closing && t>2.45f)
                    gates[e].Draw(0,Mathf.Min(.5f,t-2.45f),true);
                else if(e==state.shutting && state.closing)
                {
                    float rise=state.clock-state.change;
                    gates[e].Draw(Ease((rise+.44f)/2.2f),rise+.44f,true);
                }
                else gates[e].Draw(open?0:1,0,false);
            }
            if(dirty)
            {
                foreach(var trap in traps) trap.SetOpen(state.links[trap.edge]);
                area.RefreshBurrow();
                mapDirty=true;
            }
            built=true;
        }

        bool Occupied(int edge,float margin)
        {
            var c=Mid(edge);
            float half=plan.width[edge]*.25f;
            foreach(var hunter in state.hunters)
            {
                if(hunter==null) continue;
                // Keep dropped armour accessible until its last piece is collected.
                bool dropped=hunter.id>=Rats && hunter.life==0 && warrens[hunter.id].loot.Count>0;
                if(!dropped && !hunter.Live(state.clock)) continue;
                var delta=hunter.at-c;
                if(Mathf.Abs(delta.x)<(edge%40<20?2:half)+.34f &&
                   Mathf.Abs(delta.y)<(edge%40<20?half:2)+.34f) return true;
            }
            foreach(var p in people)
            {
                var d=p-c;
                if(Mathf.Abs(d.x)<(edge%40<20?2:half)+margin &&
                   Mathf.Abs(d.y)<(edge%40<20?half:2)+margin) return true;
            }
            return false;
        }

        void BeginShift()
        {
            // Favour a change within sight, on the current shortest route from a real player.
            Vector2 at=people[focusTurn++%people.Count];
            float nearest=float.MaxValue;
            int z=0,from=0;
            for(int i=0;i<7;i++) for(int j=0;j<25;j++)
            {
                float d=(Room(i,j)-at).sqrMagnitude;
                if(d<nearest) { nearest=d; z=i; from=j; }
            }
            int count=plan.Route(z,from,state.links);
            if(count<2) count=plan.Route(z,RatMazePlan.Entry[z],state.links);
            int bestOpen=-1,bestClose=-1;
            float best=float.MaxValue;
            // Prefer changing a direct route. A blocked player may be deep in a cul-de-sac.
            // Then reroute the entrance path, or exchange links at a nearby branch instead.
            for(int pass=0;pass<3 && bestOpen<0;pass++)
            {
                if(pass==1) count=plan.Route(z,RatMazePlan.Entry[z],state.links);
                int choices=pass==0?Mathf.Min(6,count):pass==1?count:40;
                for(int j=0;j<choices;j++)
                {
                    int shut=pass==2?z*40+j:plan.path[j];
                    if(!state.links[shut]) continue;
                    if(Occupied(shut,.95f)) continue;
                    for(int e=0;e<40;e++)
                    {
                        int add=z*40+e;
                        if(state.links[add] || !plan.CanSwap(z,add,shut,state.links)) continue;
                        float a=Vector2.Distance(at,Mid(add)),b=Vector2.Distance(at,Mid(shut));
                        float score=Mathf.Min(a,b)+.22f*(a+b)+(float)plan.rng.NextDouble()*3;
                        if(add==lastClosed || shut==lastOpened) score+=9;
                        if(score>=best) continue;
                        best=score;bestOpen=add;bestClose=shut;
                    }
                }
            }
            if(bestOpen<0) { state.change=state.clock+2; return; }
            state.pending=z; state.opening=bestOpen; state.shutting=bestClose;
            state.start=state.clock; state.change=state.start+3.6f; sendIn=0;
        }
        void AdvanceShift()
        {
            if(state.pending<0)
            {
                if(state.clock>=state.change) BeginShift();
                return;
            }
            if(!state.links[state.opening] && state.clock-state.start>=2.55f)
            {
                state.links[state.opening]=true; sendIn=0;
            }
            if(state.clock<state.change) return;
            if(!state.closing)
            {
                // Never crush a player. While waiting both paths stay open.
                if(Occupied(state.shutting,1.1f))
                {
                    if(state.clock-state.start>7)
                    {
                        // A stationary guest must not block all subsequent shifts.
                        for(int j=0;j<40;j++)
                        {
                            int candidate=state.pending*40+j;
                            if(candidate==state.opening || !state.links[candidate] || Occupied(candidate,1.1f)) continue;
                            if(!plan.CanSwap(state.pending,state.opening,candidate,state.links)) continue;
                            state.shutting=candidate;
                            state.change=state.clock+1.5f;sendIn=0;return;
                        }
                    }
                    state.change=state.clock+.35f; return;
                }
                state.links[state.shutting]=false;
                state.closing=true;
                state.change=state.clock; sendIn=0;
            }
            else if(state.clock-state.change>=2.26f)
            {
                lastOpened=state.opening; lastClosed=state.shutting;
                state.pending=-1; state.closing=false; sendIn=0;
                state.change=state.clock+plan.rng.Next(9,16);
            }
        }

        internal int Tick(float dt,bool authority,bool alive,System.Action<Vector2,string,float,float> sound)
        {
            sendIn-=dt; immune-=dt;
            if(!authority && !synced) return 0;
            state.clock+=dt;
            if(authority) AdvanceShift();
            ApplyLinks();
            Vector2 here=people[0];
            if(state.pending>=0 && (observed!=state.opening || heardClose!=state.closing))
            {
                observed=state.opening; heardClose=state.closing;
                Vector2 point=Mid(heardClose?state.shutting:observed);
                sound(point,"hit_stone",.96f,.48f);
                sound(point,"step_gravel",.8f,.56f);
            }
            var player=area.ToWorld(here);
            foreach(var den in dens) den.Animate(state.clock,player);
            if(alive && progress<7)
            {
                var d=here-Node(progress+1);
                if(Mathf.Abs(d.x)<2.53f && Mathf.Abs(d.y)<2.53f) progress++;
            }
            int hit=0;
            fall=false;
            foreach(var trap in traps)
            {
                if(!state.links[trap.edge]) { trap.Hide(); continue; }
                if(trap.Update(this,authority,here,last,sound) && alive && immune<=0)
                {
                    hit=6+plan.level[trap.edge/40]; fall=trap.pit; immune=1.85f;
                }
            }
            last=here;
            return hit;
        }
    }
}
