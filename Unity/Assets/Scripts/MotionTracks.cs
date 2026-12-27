using System;
using System.IO;
using System.Collections.Generic;

namespace AsciiHero
{
    internal enum Take
    {
        None, Tired, Heavy, Old, Child, Proud, Giant, Light, Alert, Angry, Shy, Swagger,
        Joy, Exhausted, Winded, TurnL, TurnR, Bow, Guide, Reply, Wave, Call, DanceA,
        DanceB, Slash, Sweep, Punch, Dash, RaiseR, RaiseL, RaiseBoth, WaveBoth
    }

    // A new line brings the fade forward without seeking in the source clip.
    internal struct GestureClock
    {
        const float FadeOut=.18f;
        readonly float duration;
        float elapsed,end;

        internal GestureClock(float seconds)
        {
            duration=end=seconds;
            elapsed=0;
        }

        internal void Interrupt() => end=Math.Min(end,elapsed+FadeOut);
        internal float Phase => elapsed/duration;
        internal float Weight
        {
            get
            {
                // If interrupted during fade-in, never increase the weight again.
                float attack=end<duration ? Math.Min(elapsed,end-FadeOut) : elapsed;
                return MotionTracks.Ease(attack/.22f)*MotionTracks.Ease((end-elapsed)/FadeOut);
            }
        }

        internal bool Advance(float dt)
        {
            elapsed+=dt;
            return elapsed<end;
        }
    }

    // Shared by the MakeHuman controller and the crypt's independent 16-joint rig.
    internal sealed class MotionTracks
    {
        internal const int Width=38;
        readonly Dictionary<Take,float[]> tracks=new Dictionary<Take,float[]>();
        internal MotionTracks(byte[] data)
        {
            using var r=new BinaryReader(new MemoryStream(data));
            if(r.ReadUInt32()!=0x31505845) throw new InvalidDataException("Expression version");
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                Take id=(Take)Enum.Parse(typeof(Take),r.ReadString());
                int n=r.ReadUInt16();
                if(n<2 || ((int)id<=(int)Take.TurnR && n!=32)) throw new InvalidDataException(id.ToString());
                var v=new float[n*Width];
                for(int i=0;i<v.Length;i++) v[i]=r.ReadInt16()/16000f;
                tracks.Add(id,v);
            }
            foreach(Take id in Enum.GetValues(typeof(Take)))
                if(id!=Take.None && !tracks.ContainsKey(id)) throw new InvalidDataException(id.ToString());
        }

        // 0..7 foot targets/contact, 8..11 torso, 12..23 arm directions,
        // 24..35 leg directions, 36..37 pelvis height and sway.
        internal void Sample(Take id,float u,float[] dst,float weight=1)
        {
            if(weight<=0 || id==Take.None) return;
            var data=tracks[id];
            int n=data.Length/Width;
            float f=(int)id<=(int)Take.TurnR ? (u-(float)Math.Floor(u))*n : Math.Clamp(u,0,1)*(n-1);
            int i=(int)f;
            float t=f-i;
            int a=(i%n)*Width, b=((i+1)%n)*Width;
            for(int k=0;k<Width;k++)
            {
                float v=data[a+k]+(data[b+k]-data[a+k])*t;
                dst[k]+=weight*(v-dst[k]);
            }
        }

        // Minimize |x-request|² + .6 |D²x|² for a whole authored clip.
        // End poses are hard constraints. Only the retargeting delta is fitted,
        // never the original signal. Symmetric sweeps on a five-diagonal system.
        internal static float[] FitCorrection(float[] request)
        {
            var x=(float[])request.Clone();
            int n=x.Length;
            for(int pass=0;pass<16;pass++)
            {
                bool forward=(pass&1)==0;
                for(int j=1;j<n-1;j++)
                {
                    int i=forward?j:n-1-j;
                    float rhs=2*(x[i-1]+x[i+1]), diagonal=4;
                    if(i>=2) {rhs+=2*x[i-1]-x[i-2]; diagonal++;}
                    if(i+2<n) {rhs+=2*x[i+1]-x[i+2]; diagonal++;}
                    x[i]=(request[i]+.6f*rhs)/(1+.6f*diagonal);
                }
            }
            return x;
        }

        internal static float Ease(float t)
        {
            t=Math.Clamp(t,0,1);
            return t*t*t*(10+t*(-15+6*t));
        }

        internal static float Effort(float prior,float dt,bool running,bool fighting,bool mounted)
        {
            float rate=mounted ? -.16f : running ? .064f : fighting ? .036f : -.105f;
            return Math.Clamp(prior+dt*rate,0,1);
        }

        internal static Take QuestGesture(int stage,int stepCount,string mode)
        {
            if(stage<0) return Take.Wave;
            if(stage==stepCount) return Take.Bow;
            switch(mode)
            {
                case "choice": case "rap": return Take.Call;
                case "trade": case "mounted": case "forge": return Take.Guide;
                case "talk": case "duel": case "rps": case "ttt": return Take.Reply;
                default: return Take.None;
            }
        }

        internal static Take Personality(string name,string model,bool female)
        {
            string key=(name+" "+model).ToLowerInvariant();
            if(key.Contains("ребён") || key.Contains("child") || key.Contains("малыш")) return Take.Child;
            if(key.Contains("стар") || key.Contains("elder") || key.Contains("old")) return Take.Old;
            if(key.Contains("пьяниц")) return Take.Swagger;
            if(key.Contains("охранник") || key.Contains("воин")) return Take.Angry;
            if(key.Contains("орк") || key.Contains("orc") || key.Contains("кузнец")) return Take.Giant;
            if(key.Contains("купец") || key.Contains("вождь") || key.Contains("хозяин")) return Take.Proud;
            if(key.Contains("хозяйк") || key.Contains("дриад")) return Take.Joy;
            if(key.Contains("батрак") || key.Contains("рыбак")) return Take.Tired;
            if(key.Contains("конюх") || key.Contains("дозор")) return Take.Alert;
            if(key.Contains("некромант") || key.Contains("шаман")) return Take.Shy;
            if(female || key.Contains("woman") || key.Contains("эльф")) return Take.Light;
            return Take.Heavy;
        }
    }
}
