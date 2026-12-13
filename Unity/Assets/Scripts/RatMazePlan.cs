using System;

namespace AsciiHero
{
    // One fixed seed per session. No Unity RNG, including on joining clients.
    internal sealed class RatMazePlan
    {
        internal const int Count=7, Rooms=25, Edges=40, Step=9, Links=Count*Edges;
        internal readonly int[] type=new int[Count], level=new int[Count];
        internal readonly int total;
        internal readonly Random rng;
        internal readonly bool[] open=new bool[Links];
        internal readonly int[] width=new int[Links], traps=new int[35];
        internal static readonly int[] Entry={0,20,0,4,24,4,0}, Exit={24,4,24,20,0,20,4};
        static readonly int[] Col={0,1,2,2,1,0,0}, Row={0,0,0,1,1,1,2};
        internal static int X(int zone,int room)=>6+Step*(5*Col[zone]+room%5);
        internal static int Z(int zone,int room)=>6+Step*(5*Row[zone]+room/5);
        internal static int A(int edge)=>edge<20?edge+edge/4:edge-20;
        internal static int B(int edge)=>A(edge)+(edge<20?1:5);
        static readonly int[,] Adj=Adjacency();
        static int[,] Adjacency()
        {
            var a=new int[Rooms,4];
            for(int i=0;i<Edges;i++)
            {
                int dir=i<20?0:2;
                a[A(i),dir]=i+1; a[B(i),dir+1]=i+1;
            }
            return a;
        }
        static int Other(int e,int room)=>A(e)+B(e)-room;
        readonly int[] queue=new int[Rooms],dist=new int[Rooms],parent=new int[Rooms];
        internal readonly int[] path=new int[Rooms];
        // BFS from the exit. Removing an edge must never isolate even a dead-end room.
        internal int Route(int zone,int from,bool[] links,int add=-1,int remove=-1)
        {
            for(int i=0;i<Rooms;i++) dist[i]=-1;
            int end=Exit[zone], count=1;
            queue[0]=end; dist[end]=0;
            for(int k=0;k<count;k++)
            {
                int u=queue[k];
                for(int d=0;d<4;d++)
                {
                    int e=Adj[u,d]-1;
                    if(e<0 || e==remove || (e!=add && !links[zone*Edges+e])) continue;
                    int v=Other(e,u);
                    if(dist[v]>=0) continue;
                    dist[v]=dist[u]+1; parent[v]=e; queue[count++]=v;
                }
            }
            if(count<Rooms) return -1;
            int len=0;
            while(from!=end)
            {
                int e=parent[from]; path[len++]=zone*Edges+e;
                from=Other(e,from);
            }
            return len;
        }

        internal bool WindingBranch(int zone,bool[] links,int add=-1,int remove=-1)
        {
            for(int i=0;i<Rooms;i++)
            {
                int u=i, prev=-1,turns=0;
                if(u==Entry[zone] || u==Exit[zone]) continue;
                for(int n=0;n<Rooms;n++)
                {
                    int next=-1;
                    for(int d=0;d<4;d++)
                    {
                        int e=Adj[u,d]-1;
                        if(e<0 || e==prev || e==remove || (e!=add && !links[zone*Edges+e])) continue;
                        if(next>=0) { next=-1; break; }
                        next=e;
                    }
                    if(next<0) break;
                    if(prev>=0 && (next<20)!=(prev<20)) turns++;
                    if(n>=3 && turns>=2) return true;
                    u=Other(next,u); prev=next;
                    if(u==Entry[zone] || u==Exit[zone]) break;
                }
            }
            return false;
        }
        internal bool CanSwap(int zone,int add,int remove,bool[] links)
        {
            int offset=zone*Edges;
            // Route uses path as scratch. Keep the caller's list of candidate edges intact.
            Array.Copy(path,saved,Rooms);
            bool ok=Route(zone,Entry[zone],links,add-offset,remove-offset)>=10
                && WindingBranch(zone,links,add-offset,remove-offset);
            Array.Copy(saved,path,Rooms);
            return ok;
        }
        readonly int[] saved=new int[Rooms];
        void Generate(int z)
        {
            int offset=z*Edges;
            for(int trial=0;trial<512;trial++)
            {
                Array.Clear(open,offset,Edges);
                int u=Entry[z], visited=1<<u, depth=0;
                while(true)
                {
                    int choice=-1, n=0;
                    for(int d=0;d<4;d++)
                    {
                        int e=Adj[u,d]-1;
                        if(e>=0 && (visited&(1<<Other(e,u)))==0 && rng.Next(++n)==0) choice=e;
                    }
                    if(choice>=0)
                    {
                        open[offset+choice]=true;
                        queue[depth++]=u; u=Other(choice,u); visited|=1<<u;
                    }
                    else if(depth>0) u=queue[--depth]; else break;
                }
                // Braid two walls into loops while keeping long, bent false trails.
                for(int j=0;j<2;j++)
                {
                    int e;
                    do e=rng.Next(Edges); while(open[offset+e]);
                    open[offset+e]=true;
                }
                int length=Route(z,Entry[z],open);
                if(length>=10 && WindingBranch(z,open)) return;
            }
            // Validated, connected fallback for each entrance/exit orientation.
            string[] safe={
                "1011101011101011111111111100110000110100","1101001101111010111111101110001010100111",
                "1111010111000100101111001111100001111111","1001010101101011111111111100011110111000",
                "1101010110100111101111110011011001111100","1110101110111001011010001011011010111111",
                "1011001000011000110111001111111110111111"
            };
            for(int e=0;e<Edges;e++) open[offset+e]=safe[z][e]=='1';
        }

        // DDA in the live quarter-metre maze grid. Stop at the first face,
        // including a corner shared by two opaque cells. Direction is unit length.
        internal static float Ray(bool[] floor,int width,int height,float x,float y,float dx,float dy,float limit)
        {
            int i=(int)Math.Floor(x*4),j=(int)Math.Floor(y*4);
            int sx=dx<0?-1:1,sy=dy<0?-1:1;
            float ax=Math.Abs(dx),ay=Math.Abs(dy);
            float strideX=ax<1e-7f?float.PositiveInfinity:.25f/ax;
            float strideY=ay<1e-7f?float.PositiveInfinity:.25f/ay;
            float tx=ax<1e-7f?float.PositiveInfinity:((i+(sx>0?1:0))*.25f-x)/dx;
            float ty=ay<1e-7f?float.PositiveInfinity:((j+(sy>0?1:0))*.25f-y)/dy;
            bool Open(int u,int v)=>u>=0 && v>=0 && u<width && v<height && floor[v*width+u];
            float t=0;
            while(t<limit && Open(i,j))
            {
                t=Math.Min(tx,ty);
                if(Math.Abs(tx-ty)<1e-6f)
                {
                    if(!Open(i+sx,j) || !Open(i,j+sy)) break;
                    i+=sx;j+=sy;tx+=strideX;ty+=strideY;
                }
                else if(tx<ty) { i+=sx;tx+=strideX; }
                else { j+=sy;ty+=strideY; }
            }
            return Math.Min(t,limit);
        }

        // Lead the centre of a running character by one anticipation + travel interval.
        // Entering slowly or stopping on the gravel leaves time to evade.
        internal static float Travel(int kind)=>kind==1?.36f:kind==2?.29f:.44f;
        internal static float Delay(int level,int variant)=>.42f+.025f*(5-level)+.009f*variant;
        internal static float Trigger(int kind,float delay,float speed)
        {
            float lead=kind>=1 && kind<=3?Travel(kind)*.5f:kind==6?.29f:.18f;
            return Math.Min(3.2f,speed*(delay+lead));
        }

        internal RatMazePlan(int seed, int players)
        {
            rng = new Random(seed);
            total = Math.Min(35,28 + Math.Max(1,players));
            var ways = new int[8,36];
            ways[0,0]=1;
            for(int n=1;n<=7;n++)
                for(int s=n;s<=5*n;s++)
                    for(int d=1;d<=5 && d<=s;d++) ways[n,s]+=ways[n-1,s-d];
            int left=total;
            for(int i=0;i<7;i++)
            {
                int ticket=rng.Next(ways[7-i,left]);
                for(int d=1;d<=5 && d<=left;d++)
                    if((ticket-=ways[6-i,left-d])<0) { level[i]=d; left-=d; break; }
            }
            int[] slots={0,1,2,3,4,5,6};
            int[][] pools={new[]{1,2,3,16}, new[]{11,14,18}, new[]{8,9,23}};
            for(int i=0;i<3;i++)
            {
                int j=rng.Next(i,7), slot=slots[j];
                slots[j]=slots[i]; slots[i]=slot;
                type[slot]=pools[i][rng.Next(pools[i].Length)];
            }
            for(int i=0;i<7;i++)
            {
                if(type[i]==0)
                {
                    int id;
                    do id=rng.Next(1,26); while(Array.IndexOf(type,id)>=0);
                    type[i]=id;
                }
                Generate(i);
                for(int e=0;e<Edges;e++) width[i*Edges+e]=rng.Next(7,11);
                int len=Route(i,Entry[i],open);
                for(int j=0;j<level[i];j++) traps[i*5+j]=path[(j+1)*len/(level[i]+1)];
            }
        }
    }
}
