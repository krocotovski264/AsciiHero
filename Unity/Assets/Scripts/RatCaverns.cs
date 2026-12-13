using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        // Only place permanent scenery within chambers. The field used by
        // WallDist was built with every gate open, so it only sees fixed rock.
        Vector2 ChamberSpot(float margin,bool solid)
        {
            var c=RatMaze.Room(rnd.Next(RatMazePlan.Count),rnd.Next(RatMazePlan.Rooms));
            float extent=2.46f-margin;
            if(!solid) return c+new Vector2(Rr(-extent,extent),Rr(-extent,extent));
            // Preserve a cross through each room between all four possible exits.
            float low=1.02f+margin;
            return c+new Vector2(Rr(low,extent)*(rnd.Next(2)==0?1:-1),Rr(low,extent)*(rnd.Next(2)==0?1:-1));
        }

        void ReserveBurrows(RatMaze maze)
        {
            rnd=new System.Random(maze.decorSeed);
            for(int i=0;i<=RatMazePlan.Count;i++) keepFree.Add(RatMaze.Node(i));
            for(int i=0;i<maze.plan.rooms.Length;i++) keepFree.Add(maze.CryptSite(i));
            for(int i=0;i<RatMaze.Rats;i+=RatMazePlan.Slots)
            {
                var den=maze.warrens[i];
                keepFree.Add(den.mouth+den.face*.57f);
            }
        }

        static float StreamBend(float u)=>.72f*Mathf.Sin(5*u+.7f);
        void CaveDrops(Pool pool,int count,List<Vector3> drops,List<Vector2> seeds)
        {
            var axis=new Vector2(Mathf.Cos(pool.ang),Mathf.Sin(pool.ang));
            for(int i=0;i<count;i++)
            {
                float a=Rr(0,6.28f),r=Rr(0,.6f);
                float u=pool.stream?-.8f+i*.53f:Mathf.Cos(a)*r;
                float v=pool.stream?StreamBend(u):Mathf.Sin(a)*r;
                var point=pool.c+axis*(pool.rx*u)+new Vector2(-axis.y,axis.x)*(pool.ry*v);
                float phase=Rr(0,1);
                drops.Add(L3(point,WATER_Y));
                seeds.Add(new Vector2(phase,Rr(0,1)));
                drips.Add(new Vector3(point.x,point.y,phase));
            }
        }

        void WetChambers(Mats mats,List<Vector3> drops,List<Vector2> seeds)
        {
            // Start the player beside a shallow, dripping pool. Keep the
            // central landing clear of solids and the existing idol and nest.
            var hall=new Pool {c=RatMaze.Node(0)+new Vector2(1.33f,-.79f),rx=.72f,ry=.54f,ang=-.4f,depth=.06f};
            pools.Add(hall);
            WaterMesh(root.transform,mats,hall);
            CaveDrops(hall,2,drops,seeds);
            for(int z=0;z<RatMazePlan.Count;z++)
            {
                int room=map.ratMaze.plan.wetRoom[z];
                var c=RatMaze.Room(z,room);
                Vector2 flow=room%5==0?Vector2.right:room%5==4?Vector2.left:room<5?Vector2.up:Vector2.down;
                float angle=Mathf.Atan2(flow.y,flow.x);
                var stream=new Pool {c=c-flow*.98f,rx=1.51f,ry=.32f,ang=angle,depth=.08f,stream=true};
                var basin=new Pool {c=c+flow*.98f,rx=1.19f,ry=.97f,ang=angle,depth=.22f};
                pools.Add(stream); pools.Add(basin);
                WaterMesh(root.transform,mats,stream);
                WaterMesh(root.transform,mats,basin);
                CaveDrops(stream,3,drops,seeds);
                CaveDrops(basin,4,drops,seeds);
                var side=new Vector2(-flow.y,flow.x);
                for(int k=0;k<8;k++)
                {
                    var p=c+flow*Rr(-2.2f,1.6f)+side*((k%2==0?1:-1)*Rr(.63f,1.48f));
                    if(WaterK(p)>1.05f) Moss(root.transform,mats,p,Rr(.26f,.54f),.01f);
                }
            }
        }

        internal bool VisibleBasin(Vector3 hero)
        {
            var at=ToMap(hero);
            foreach(var p in pools)
                if(p.depth>.1f && (p.c-at).sqrMagnitude<225 && Sight(at,p.c)) return true;
            return false;
        }
    }
}
