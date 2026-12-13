using System;

namespace AsciiHero
{
    // One fixed seed per session. No Unity RNG, including on joining clients.
    internal sealed class RatMazePlan
    {
        internal const int Count = 7;
        internal readonly int[] type = new int[Count], level = new int[Count], width = new int[Count],
            length = new int[Count], dx = new int[Count], dz = new int[Count], x = new int[8], z = new int[8];
        internal readonly int total, initial;
        internal readonly Random rng;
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
            x[0]=80; z[0]=4;
            initial=rng.Next(128);
            for(int i=0;i<7;i++)
            {
                if(type[i]==0)
                {
                    int id;
                    do id=rng.Next(1,26); while(Array.IndexOf(type,id)>=0);
                    type[i]=id;
                }
                width[i]=rng.Next(6,13);
                length[i]=12+4*rng.Next(3);
                // Alternating axes, advancing north after each lateral run prevents crossings.
                if(i%2==0) dz[i]=1; else dx[i]=rng.Next(2)*2-1;
                x[i+1]=x[i]+dx[i]*(length[i]+4);
                z[i+1]=z[i]+dz[i]*(length[i]+4);
            }
        }
        // One blind side passage opposite the horizontal route at each bend.
        internal int Spur(int node) => (node%2==1 ? -dx[node] : dx[node-1])*(4+(type[node]%3));

        static readonly int[] FamilyA={1,8,12,3,14}, FamilyB={3,10,14,2,8};
        internal int Kind(int i,int slot,bool reverse)
        {
            int order=reverse ? level[i]-1-slot : slot;
            int id=type[i];
            if(id==25) return (reverse ? FamilyB : FamilyA)[order];
            if(order==0 || order==2 || level[i]<4) return id;
            return 1+(id+order*5+(reverse?2:0))%24;
        }
    }
}
