using System;
using System.Collections.Generic;

namespace AsciiHero
{
    // ARM1 has UV seams and six ownership lists, but no material IDs for cloth.
    // Weld equal rest positions for connectivity only. Cut at the sewn edge,
    // where the hanging surfaces separate from the rest of each particular suit.
    internal static class ArmourPanels
    {
        internal readonly struct Point : IEquatable<Point>
        {
            internal readonly short x,y,z;
            internal Point(short x,short y,short z) {this.x=x;this.y=y;this.z=z;}
            public bool Equals(Point p)=>x==p.x && y==p.y && z==p.z;
            public override bool Equals(object obj)=>obj is Point p && Equals(p);
            public override int GetHashCode()=>unchecked((x*397^y)*397^z);
        }
        static int Seam(string key)
        {
            switch(key)
            {
                case "primar":return 20400;
                case "elf":return 15900;
                case "dragon":return 14700;
                case "orc":return 13200;
                case "ogre":return 11100;
                case "goblin":return 10650;
                case "troll":return 9600;
                case "bone":return 16200;
                case "other":return 15900;
                default:return 13800;
            }
        }

        // 1 front flap, 2 rear panel, 3 long mantle. Components that run to
        // the feet, wings, buckles and the dragon's tail stay on the original rig.
        internal static byte[] Split(string key,Point[] p,int[][] faces)
        {
            int seam=Seam(key);
            int[] parent=new int[p.Length];
            var weld=new Dictionary<Point,int>();
            for(int i=0;i<p.Length;i++)
            {
                parent[i]=i;
                if(p[i].y>=seam) continue;
                if(weld.TryGetValue(p[i],out int other)) parent[i]=other;
                else weld[p[i]]=i;
            }
            int Root(int a)
            {
                while(a!=parent[a]) {parent[a]=parent[parent[a]];a=parent[a];}
                return a;
            }
            void Join(int a,int b)
            {
                if(p[a].y<seam && p[b].y<seam) parent[Root(a)]=Root(b);
            }
            foreach(var list in faces)
                for(int j=0;j<list.Length;j+=3)
                {
                    int a=list[j],b=list[j+1],c=list[j+2];
                    Join(a,b);Join(b,c);Join(c,a);
                }
            var components=new Dictionary<int,List<int>>();
            for(int i=0;i<p.Length;i++)
            {
                if(p[i].y>=seam) continue;
                int id=Root(i);
                if(!components.TryGetValue(id,out var set)) components[id]=set=new List<int>();
                set.Add(i);
            }
            var panel=new byte[p.Length];
            foreach(var set in components.Values)
            {
                if(set.Count<25) continue;
                int low=30000,high=0,wide=0,depth=0;
                foreach(int i in set)
                {
                    low=Math.Min(low,p[i].y); high=Math.Max(high,p[i].y);
                    wide=Math.Max(wide,Math.Abs((int)p[i].x)); depth+=p[i].z;
                }
                if(low<2000 || low>9600 || high<seam-1800 && key!="primar" ||
                    high-low<1100 || wide>6800) continue;
                if(key=="other" && wide>2000 || key=="bone" && high<12500) continue;
                byte type=(byte)(key=="primar" && low<3000?3:depth>0?1:2);
                foreach(int i in set) panel[i]=type;
            }
            // Move complete faces, preserving their winding and texture seams.
            // A change of boots must never remove half a cloak.
            var body=new List<int>(faces[5]);
            for(int slot=3;slot<=4;slot++)
            {
                var legs=new List<int>();
                var src=faces[slot];
                for(int j=0;j<src.Length;j+=3)
                {
                    int a=src[j],b=src[j+1],c=src[j+2];
                    var target=(panel[a]|panel[b]|panel[c])!=0?body:legs;
                    target.Add(a);target.Add(b);target.Add(c);
                }
                faces[slot]=legs.ToArray();
            }
            faces[5]=body.ToArray();
            return panel;
        }
    }
}
