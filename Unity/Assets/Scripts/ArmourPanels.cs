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

        static Dictionary<int,List<int>> Components(Point[] p,int[][] faces,Func<Point,bool> include)
        {
            int[] parent=new int[p.Length];
            var weld=new Dictionary<Point,int>();
            for(int i=0;i<p.Length;i++)
            {
                parent[i]=i;
                if(!include(p[i])) continue;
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
                if(include(p[a]) && include(p[b])) parent[Root(a)]=Root(b);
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
                if(!include(p[i])) continue;
                int id=Root(i);
                if(!components.TryGetValue(id,out var set)) components[id]=set=new List<int>();
                set.Add(i);
            }
            return components;
        }

        // Fit each cuff and greave around its own centreline. The source models
        // are not straight or symmetric, particularly around the elbow.
        internal static void FitLimb(string key,int slot,Point[] p,int[] faces,float hip,float shoulderX,float wrist)
        {
            bool arm=slot==1 || slot==2;
            if(!arm && slot!=3 && slot!=4) return;
            float gain;
            switch(key)
            {
                case "bone": gain=arm?.43f:.31f;break;
                case "primar": gain=arm?.23f:.12f;break;
                case "ogre": gain=arm?0:.18f;break;
                case "dragon": gain=arm?.17f:0;break;
                case "other": gain=arm?.14f:.21f;break;
                case "elf": case "human": gain=arm?.12f:.15f;break;
                default:return;
            }
            if(gain==0) return;
            var ids=new HashSet<int>(faces);
            float Along(Point q)=>arm?(Math.Abs((int)q.x)/30000f-shoulderX)/(wrist-shoulderX):1-q.y/(30000f*hip);
            float Across(Point q)=>arm?q.y:q.x;
            float Smooth(float x)
            {
                x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);
            }
            var lateral=new float[12];var depth=new float[12];
            for(int j=0;j<12;j++)
            {
                float sum=0;
                foreach(int i in ids)
                {
                    float w=Math.Max(0,1-Math.Abs(Along(p[i])*10-j)/1.45f);
                    lateral[j]+=w*Across(p[i]);depth[j]+=w*p[i].z;sum+=w;
                }
                if(sum>0) {lateral[j]/=sum;depth[j]/=sum;}
            }
            foreach(int i in ids)
            {
                var q=p[i];
                float t=Along(q);
                // Keep the attachment, fingertips and boot soles untouched.
                float amount=gain*Smooth((t-.12f)/.22f)*Smooth(arm?(1.1f-t)/.18f:(.95f-t)/.13f);
                if(amount<=0) continue;
                int a=(int)(t*10);
                float blend=Smooth(t*10-a);
                short Expand(float x,float[] axis)
                {
                    float centre=axis[a]+(axis[a+1]-axis[a])*blend;
                    return (short)Math.Round(x+amount*(x-centre));
                }
                var cross=Expand(Across(q),lateral);
                p[i]=new Point(arm?q.x:cross,arm?cross:q.y,Expand(q.z,depth));
            }
        }

        // 1 front flap, 2 rear panel, 3 long mantle, 4/5 wings, 6 tail.
        internal static byte[] Split(string key,Point[] p,int[][] faces)
        {
            int seam=Seam(key);
            var components=Components(p,faces,v=>v.y<seam);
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
            // Behind the back, the two wings and the curled tail become
            // separate islands. Ignore small trim, horns and cloak seams.
            if(key=="dragon" || key=="other")
            foreach(var set in Components(p,faces,v=>v.z < -2700).Values)
            {
                if(set.Count<500) continue;
                int far=0,tip=0;
                foreach(int i in set)
                {
                    far=Math.Min(far,p[i].z);
                    if(Math.Abs((int)p[i].x)>Math.Abs(tip)) tip=p[i].x;
                }
                byte id=(byte)(key=="dragon" && far < -12000?6:tip < -12000?4:tip>12000?5:0);
                if(id!=0) foreach(int i in set) panel[i]=id;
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
