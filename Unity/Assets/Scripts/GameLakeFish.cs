using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        const int FishLinks=14;
        sealed class Swimmer
        {
            public readonly int species,grams;
            public readonly float length,pattern;
            public readonly Vector3[] spine=new Vector3[FishLinks+1];
            public Vector3 home,heading;
            public float beat,panic,age,turn;
            public Swimmer(int id,float size,float seed,Vector3 start,Vector3 direction)
            {
                species=id;
                grams=Mathf.RoundToInt(Mathf.Lerp(fishSpecies[id].min,fishSpecies[id].max,size));
                length=Mathf.Pow(grams*.001f,1f/3)*(id==3?.6f:id==5?.74f:.48f);
                pattern=seed; beat=seed; heading=direction; home=start;
                for(int i=0;i<=FishLinks;i++) spine[i]=start-direction*(length*i/FishLinks);
            }

            // Follow the head with fixed-length links. Limit local curvature so
            // reversing at the bank bends the spine instead of folding it in two.
            public void Move(Vector3 mouth,Vector3 forward,float dt,float cadence)
            {
                age+=dt;
                beat+=dt*cadence;
                heading=forward.normalized;
                spine[0]=mouth;
                var tangent=-heading;
                var lateral=Vector3.Cross(Vector3.up,heading);
                if(lateral.sqrMagnitude<.01f) lateral=Vector3.right;
                lateral.Normalize();
                for(int i=1;i<=FishLinks;i++)
                {
                    float u=(float)i/FishLinks;
                    var trail=spine[i]-spine[i-1];
                    var guide=-heading+lateral*(u*u*.90f*Mathf.Sin(beat-u*6.7f));
                    var follow=Vector3.Lerp(trail.normalized,guide.normalized,
                        1-Mathf.Exp(-dt*(30-19*u)));
                    tangent=Vector3.RotateTowards(tangent,follow.normalized,.29f,0).normalized;
                    spine[i]=spine[i-1]+tangent*(length/FishLinks);
                }
            }
        }

        // A small local population on either shore. The pier residents stay in
        // their feeding lanes, including between casts. Only caught fish retire.
        readonly Swimmer[] shoal=new Swimmer[24];
        readonly System.Random fishRandom=new System.Random(72133);
        Location lakeArea;
        Swimmer hooked;
        float swimClock,stockClock,approachBend;
        Vector3 approachStart,reelStart,reelGoal,landStart;
        float FishRand()=> (float)fishRandom.NextDouble();
        static Vector3 SwimDir(float a)=>new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        static Vector3 Flat(Vector3 v)=>new Vector3(v.x,0,v.z);
        static bool FishWater(Location area,Vector3 point)=>area.DepthW(point)>.075f;
        bool OpenLane(Vector3 start,Vector3 end)
        {
            int steps=Mathf.CeilToInt(FishDistance(start,end)/.2f);
            for(int j=1;j<=steps;j++)
                if(!FishWater(lakeArea,Vector3.Lerp(start,end,(float)j/steps))) return false;
            return true;
        }

        void StockFish(StoryLocation area,bool pier)
        {
            bool quest=pier && QuestFishingTarget(area);
            for(int i=0;i<shoal.Length;i++)
            {
                bool resident=i<15;
                if(resident && !pier || i==23 && !quest || loc is Forest && i>21)
                {
                    if(shoal[i]!=hooked) shoal[i]=null;
                    continue;
                }
                if(shoal[i]!=null) continue;
                int id=i==23?5:resident?i%5:i%4;
                for(int j=0;j<10;j++)
                {
                    var p=resident || id==5
                        ? area.FishingEdge+Vector3.back*(2.5f+2.6f*(i/5%3)+FishRand()*1.1f)
                            +Vector3.right*((i%2==0?1:-1)*(.95f+FishRand()*2.9f))
                        : pos+SwimDir(FishRand()*6.283f)*(1.5f+FishRand()*10);
                    p.y=loc.origin.y+loc.WaterY-.08f;
                    var dir=SwimDir(FishRand()*6.283f);
                    if(loc.DepthW(p)<.18f || !OpenLane(p,p-dir*1.1f)) continue;
                    shoal[i]=new Swimmer(id,FishRand(),FishRand()*6.283f,p,dir);
                    break;
                }
            }
        }
        void SwimLake(float dt)
        {
            var area=loc as StoryLocation;
            if(lakeArea!=loc)
            {
                System.Array.Clear(shoal,0,shoal.Length);
                lakeArea=loc; stockClock=0;
            }
            if(!(loc is Forest) && (area==null || area.region!="lake_east" && area.region!="lake_west")) return;
            bool pier=area!=null && area.FishingRack!=null && FishDistance(pos,area.FishingEdge)<20;
            swimClock+=dt; stockClock-=dt;
            if(stockClock<=0)
            {
                stockClock=.62f;
                StockFish(area,pier);
            }
            for(int i=0;i<shoal.Length;i++)
            {
                var fish=shoal[i];
                if(fish==null || fish==hooked) continue;
                var p=fish.spine[0];
                if(!FishWater(loc,p) || FishDistance(pos,p)>(i<15?28:15)) { shoal[i]=null;continue; }
                var home=Flat(fish.home-p);
                var away=Flat(p-pos);
                fish.panic=Mathf.Max(0,fish.panic-dt);
                float pace=.28f+.24f*fish.length+.13f*Mathf.Sin(swimClock*1.7f+fish.pattern);
                var goal=SwimDir(swimClock*.58f+fish.pattern);
                if(home.sqrMagnitude>1.8f) goal=home.normalized;
                if(away.sqrMagnitude<1.6f) fish.panic=.65f;
                if(fish.panic>0) { goal=away.sqrMagnitude<1.6f ? away.normalized : fish.heading; pace+=1.55f*fish.panic; }
                for(int n=0;n<shoal.Length;n++)
                {
                    if(i==n || shoal[n]==null) continue;
                    var separation=Flat(p-shoal[n].spine[0]);
                    if(separation.sqrMagnitude<.32f) goal+=2*separation.normalized;
                    else if(separation.sqrMagnitude<4 && shoal[n].species==fish.species && fish.panic<=0)
                        goal+=.42f*Flat(shoal[n].heading)-.17f*separation;
                }
                var forward=Flat(fish.heading).normalized;
                if(forward.sqrMagnitude<.5f) forward=SwimDir(fish.pattern);
                if(!FishWater(loc,p+forward*.42f))
                {
                    if(fish.turn==0) fish.turn=FishWater(loc,p+Vector3.Cross(Vector3.up,forward)*.36f)?1:-1;
                    goal=Vector3.Cross(Vector3.up,forward)*fish.turn;
                }
                else fish.turn=0;
                var dir=Vector3.RotateTowards(forward,goal.normalized,dt*(fish.turn==0?2.45f:6),0);
                var next=p+dir*(dt*pace);
                if(!FishWater(loc,next)) next=p;
                float depth=Mathf.Min(.6f*loc.DepthW(next),.14f+.065f*Mathf.Sin(swimClock+fish.pattern));
                next.y=loc.origin.y+loc.WaterY-depth;
                fish.Move(next,dir,dt,6+pace*6);
            }
        }

        void ReleaseFish(bool caught)
        {
            if(hooked==null) return;
            if(caught)
            {
                for(int i=0;i<shoal.Length;i++) if(shoal[i]==hooked) shoal[i]=null;
                stockClock=0;
            }
            else
            {
                hooked.heading=Flat(hooked.home-hooked.spine[0]).normalized;
                hooked.panic=1.35f;
            }
            hooked=null;
        }

        // Select among actual residents before the approach. A strong throw
        // favours larger individuals, without changing a fish's body or weight.
        bool LureFish()
        {
            StockFish(fishingLocation,true);
            int roll=Random.Range(0,100),kind=0;
            while(kind<fishSpecies.Length-1 && roll>=fishSpecies[kind].chance)
                roll-=fishSpecies[kind++].chance;
            bool quest=QuestFishingTarget(fishingLocation);
            if(quest) kind=fishSpecies.Length-1;
            float best=float.MaxValue;
            foreach(var fish in shoal)
            {
                if(fish==null || quest && fish.species!=kind || !quest && fish.species==5) continue;
                float distance=FishDistance(fish.spine[0],floatTarget);
                if(distance>11 || !quest && distance<.45f || !OpenLane(fish.spine[0],floatTarget)) continue;
                var type=fishSpecies[fish.species];
                float size=Mathf.InverseLerp(type.min,type.max,fish.grams);
                float cost=(fish.species==kind?0:30)+Mathf.Abs(distance-2.7f)
                    +(1-size)*castPower*2+FishRand()*.7f;
                if(cost>=best) continue;
                hooked=fish; best=cost;
            }
            if(hooked==null) return false;
            approachStart=hooked.spine[0];
            approachBend=.42f;
            for(int j=1;j<24;j++)
                if(!FishWater(loc,ApproachPoint(floatTarget,j/24f))) { approachBend=0; break; }
            reelTotal=2+fishSpecies[hooked.species].rarity+Mathf.Min(4,hooked.grams/850);
            reelDone=0;
            return true;
        }

        Vector3 ApproachPoint(Vector3 bite,float u)
        {
            var side=Vector3.Cross(Vector3.up,Flat(bite-approachStart)).normalized;
            return Vector3.Lerp(approachStart,bite,u)+side*(approachBend*Mathf.Sin(u*Mathf.PI));
        }
        void PullLine()
        {
            reelStart=floatTarget;
            var near=fishingLocation.FishingEdge+fishingLocation.FishingDirection*1.65f;
            near.y=floatTarget.y;
            var next=Vector3.Lerp(floatFrom,near,(float)reelDone/reelTotal);
            reelGoal=OpenLane(floatTarget,next)?next:floatTarget;
        }
        void FollowBait(float dt)
        {
            float t=FishingProgress;
            var fish=hooked;
            var bite=floatTarget-Vector3.up*.085f;
            Vector3 p=fish.spine[0],forward=fish.heading;
            float tempo=13;
            if(fishingPhase==FishingPhase.Waiting)
            {
                float u=Mathf.SmoothStep(0,1,t);
                p=ApproachPoint(bite,u);
                // Nose the bait twice before the float is pulled under.
                float nibble=Mathf.InverseLerp(.78f,1,t);
                p.y+=.043f*Mathf.Sin(4*Mathf.PI*nibble)*Mathf.Sin(Mathf.PI*nibble);
                forward=Flat(bite-p);
                if(forward.sqrMagnitude<.001f) forward=Flat(bite-approachStart);
                forward=Vector3.RotateTowards(fish.heading,forward.normalized,dt*5,0);
                tempo+=6*Mathf.Sin(t*Mathf.PI);
            }
            else if(fishingPhase==FishingPhase.Hook)
            {
                p=bite-Vector3.up*(.03f+.034f*Mathf.Sin(t*19));
                tempo=22;
            }
            else if(fishingPhase==FishingPhase.Result)
            {
                float u=Mathf.SmoothStep(0,1,Mathf.Clamp01(t*1.85f));
                var end=fishingRod.TransformPoint(0,0,1.84f)-Vector3.up*.65f;
                p=Vector3.Lerp(landStart,end,u)+Vector3.up*(1.85f*u*(1-u));
                forward=Vector3.Slerp((end-landStart).normalized,Vector3.up,u)
                    +Vector3.right*(.14f*Mathf.Sin(28*t));
                tempo=26-12*t;
            }
            else
            {
                if(fishingPhase==FishingPhase.ReelPause)
                    floatTarget=Vector3.Lerp(reelStart,reelGoal,Mathf.SmoothStep(0,1,t));
                var tug=Vector3.right*(.16f*Mathf.Sin(swimClock*7+fish.pattern));
                p=floatTarget-Vector3.up*(.07f+.048f*Mathf.Sin(swimClock*14));
                if(FishWater(loc,p+tug)) p+=tug;
                forward=Vector3.RotateTowards(fish.heading,(-fishingLocation.FishingDirection+tug*3).normalized,dt*7,0);
                tempo=24;
            }
            fish.Move(p,forward,dt,tempo);
        }

        // Water replaces the underwater colour buffer. Stamp the same atlas as
        // AHAscii after compositing, following the live spine even during landing.
        Material fishInk;
        readonly Vector2[] fishPixels=new Vector2[FishLinks+1];
        readonly float[] fishArc=new float[FishLinks+1];
        static readonly float[] fishProfile={.26f,.61f,.84f,.97f,1,.97f,.9f,.78f,.62f,.44f,.31f,.23f,.16f,.09f,.04f};
        static readonly Color[] fishSilver={
            new Color(.86f,.91f,.93f), new Color(.71f,.82f,.42f), new Color(.69f,.72f,.28f),
            new Color(.54f,.75f,.49f), new Color(1,.73f,.23f), new Color(.35f,1,.79f)
        };
        // Atlas coordinates from the top left. Keep letters upright as the fish turns.
        static void FishGlyph(Vector2 p,float cell,int row,int col,Color tint)
        {
            float x=cell*.52f,y=cell*.76f;
            GL.TexCoord2(col+.03f,row+.97f); MagicVertex(new Vector2(p.x-x,p.y-y),tint);
            GL.TexCoord2(col+.97f,row+.97f); MagicVertex(new Vector2(p.x+x,p.y-y),tint);
            GL.TexCoord2(col+.97f,row+.03f); MagicVertex(new Vector2(p.x+x,p.y+y),tint);
            GL.TexCoord2(col+.03f,row+.03f); MagicVertex(new Vector2(p.x-x,p.y+y),tint);
        }

        static void FishStroke(Vector2 point,Vector2 direction,float cell,Color tint)
        {
            float x=Mathf.Abs(direction.x),y=Mathf.Abs(direction.y);
            int col=x>2*y?1:y>2*x?0:direction.x*direction.y>0?2:3;
            FishGlyph(point,cell,12,col,tint);
        }

        void DrawLakeFish()
        {
            if(lakeArea==null || lakeArea!=loc || sceneCam==null ||
                !(loc is Forest || loc is StoryLocation lake && (lake.region=="lake_west" || lake.region=="lake_east"))) return;
            if(fishInk==null)
            {
                var shader=Resources.Load<Shader>("Shaders/AsciiFish");
                if(shader==null) return;
                fishInk=new Material(shader);
            }
            if(!fishInk.SetPass(0)) return;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0,Screen.width,0,Screen.height);
            GL.Begin(GL.QUADS);
            try
            {
                foreach(var fish in shoal) if(fish!=null && fish!=hooked) DrawSwimmer(fish,false);
                if(hooked!=null) DrawSwimmer(hooked,true);
            }
            finally { GL.End(); GL.PopMatrix(); }
        }

        void DrawSwimmer(Swimmer f,bool selected)
        {
            var head=f.spine[0];
            var view=sceneCam.WorldToViewportPoint(head);
            if(view.z<=.5f || view.x<-.09f || view.x>1.09f || view.y<-.12f || view.y>1.12f) return;
            bool landed=selected && fishingPhase==FishingPhase.Result;
            if(!landed && !FishWater(loc,head)) return;
            if(!selected && (!FishWater(loc,f.spine[8]) || !FishWater(loc,f.spine[14]))) return;
            if(!selected && FishDistance(head,pos)<.54f) return;
            float air=landed?Mathf.InverseLerp(0,.35f,head.y-loc.origin.y-loc.WaterY):0;
            float alpha=selected?.86f+.14f*air:Mathf.Lerp(.70f,.32f,
                Mathf.InverseLerp(.06f,.22f,loc.origin.y+loc.WaterY-head.y))*Mathf.Clamp01(f.age*2);
            int kind=f.species;
            var p=fishPixels;
            p[0]=ProjectSpell(head);
            for(int j=1;j<=FishLinks;j++)
            {
                p[j]=ProjectSpell(f.spine[j]);
                fishArc[j]=fishArc[j-1]+Vector2.Distance(p[j-1],p[j]);
            }
            float length=fishArc[FishLinks];
            if(length<1) return;
            // Keep a stable number of characters per fish. Resampling by projected
            // distance prevents bunching when a link points towards the camera.
            int steps=Mathf.Clamp(Mathf.RoundToInt(7+f.length*10),10,22);
            float cell=Mathf.Max(length/steps,Mathf.Max(4.5f,Screen.height*.0056f));
            float stretch=cell*steps/length;
            float radius=steps*(kind==3?.069f:kind==5?.081f:kind==4?.126f:.105f);
            var tint=Color.Lerp(new Color(.12f,.47f,.51f),fishSilver[kind],selected?.82f+.18f*air:.65f);
            var back=Opacity(tint*.73f,alpha);
            var flank=Opacity(tint,alpha);
            var light=Opacity(Color.Lerp(tint,Color.white,.46f),alpha);
            var fin=Opacity(kind<2?new Color(1,.54f,.25f):tint,alpha);
            int link=1;
            for(int i=0;i<=steps;i++)
            {
                float t=(float)i/steps;
                float distance=t*length;
                while(link<FishLinks && fishArc[link]<distance) link++;
                float u=Mathf.InverseLerp(fishArc[link-1],fishArc[link],distance);
                var center=p[0]+(Vector2.Lerp(p[link-1],p[link],u)-p[0])*stretch;
                var axis=(p[Mathf.Min(link+1,FishLinks)]-p[Mathf.Max(0,link-2)]).normalized;
                var side=new Vector2(-axis.y,axis.x);
                if(i==0)
                {
                    if(Mathf.Abs(axis.x)>.55f) FishGlyph(center,cell,12,axis.x>0?6:7,light);
                    else FishGlyph(center,cell,2,6,light);
                    continue;
                }
                if(kind!=5 && t>.78f)
                {
                    float fork=(t-.78f)/.22f;
                    if(fork<.4f) FishStroke(center,axis,cell,flank);
                    else for(int sign=-1;sign<=1;sign+=2)
                    {
                        var spread=side*sign*(1.15f+.22f*Mathf.Sin(f.beat));
                        FishStroke(center+spread*(fork*cell),axis+spread*.72f,cell,i==steps?light:fin);
                    }
                    continue;
                }
                // Row 2 contains the scale ramp . , : ; - = + * x X # % & @
                int scale=(i+(int)(f.pattern*4))%3;
                if(i==1) FishGlyph(center,cell,0,10,Opacity(Color.white,alpha));
                else FishGlyph(center,cell,2,t>.67f?6:kind==5?11:8+scale,light);
                float index=t*FishLinks;
                int j=(int)index;
                float width=radius*Mathf.Lerp(fishProfile[j],fishProfile[Mathf.Min(j+1,FishLinks)],index-j);
                bool paired=i==Mathf.RoundToInt(steps*.35f) || (kind==5 && i==Mathf.RoundToInt(steps*.64f));
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int rows=Mathf.RoundToInt(width);
                    for(int k=1;k<=rows;k++)
                    {
                        bool stripe=kind==1 && i%3==0;
                        int glyph=stripe?11:k<rows?9+scale:kind==3?7:5+scale;
                        FishGlyph(center+side*(sign*k*cell),cell,2,glyph,stripe?back:sign>0?flank:light);
                    }
                    if(paired)
                    {
                        var dir=side*sign;
                        float sweep=.36f*Mathf.Sin(f.beat*.7f+sign*.25f);
                        var tip=center+(dir*(rows+1)+axis*sweep)*cell;
                        FishStroke(tip,dir+axis*(.78f+sweep),cell,fin);
                        if(kind==5) FishGlyph(tip+axis*cell,cell,2,7,light);
                    }
                }
            }
        }
    }
}
