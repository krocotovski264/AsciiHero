// Run with dotnet run -c Release --project Unity/ci/RatMazeChecks
using System;
using System.Linq;
using AsciiHero;

int shortest=int.MaxValue, longest=0, sum=0, exchanges=0;
for(int seed=0;seed<10000;seed++)
{
    int party=1+seed%10;
    var p=new RatMazePlan(seed,party);
    if(p.level.Sum()!=Math.Min(35,28+party) || p.type.Distinct().Count()!=7 ||
       p.width.Any(w=>w<7 || w>10)) throw new Exception($"Bad budget or width at {seed}");
    int length=6;
    for(int z=0;z<7;z++)
    {
        int n=RatMazePlan.Entry[z];
        int distance=p.Route(z,n,p.open);
        if(distance<10 || !p.WindingBranch(z,p.open)) throw new Exception($"Bad layout {seed}/{z}");
        length+=distance;
        if(z>0)
        {
            int e=RatMazePlan.Exit[z-1];
            int dx=RatMazePlan.X(z,n)-RatMazePlan.X(z-1,e);
            int dz=RatMazePlan.Z(z,n)-RatMazePlan.Z(z-1,e);
            if(Math.Abs(dx)+Math.Abs(dz)!=9 || dx*dz!=0) throw new Exception("Broken bridge");
        }
        for(int j=0;j<p.level[z];j++)
            if(!p.path.Take(distance).Contains(p.traps[z*5+j])) throw new Exception("Unreachable trap");
    }
    shortest=Math.Min(shortest,length); longest=Math.Max(longest,length); sum+=length;

    int zone=seed%7,offset=zone*40;
    int steps=p.Route(zone,RatMazePlan.Entry[zone],p.open);
    bool changed=false;
    for(int j=0;j<steps+40 && !changed;j++)
    {
        int old=j<steps?p.path[j]:offset+j-steps;
        if(!p.open[old]) continue;
        for(int e=offset;e<offset+40;e++)
        {
            if(p.open[e] || !p.CanSwap(zone,e,old,p.open)) continue;
            p.open[e]=true;
            if(p.Route(zone,RatMazePlan.Entry[zone],p.open)<0) throw new Exception("Disconnected during opening");
            p.open[old]=false;
            if(p.Route(zone,RatMazePlan.Entry[zone],p.open)<10 || !p.WindingBranch(zone,p.open))
                throw new Exception("Invalid reroute");
            changed=true;
            exchanges++;
            break;
        }
    }
    if(!changed) throw new Exception($"No safe reroute for {seed}");
}
Console.WriteLine($"10,000 layouts, centre lines {shortest*9}–{longest*9} m, mean {sum*9/10000.0} m. Validated reroutes {exchanges}.");

// Straight sprint through the centre in either direction, including sub-frame
// trigger jitter. The runner must meet the first dangerous phase before leaving.
int runs=0;
foreach(int fps in new[]{20,30,60,120})
foreach(float speed in new[]{3f,3.37f,4.2f})
foreach(int direction in new[]{-1,1})
for(int sub=0;sub<8;sub++)
for(int level=1;level<=5;level++)
for(int variant=0;variant<5;variant++)
for(int kind=0;kind<7;kind++)
{
    float delay=RatMazePlan.Delay(level,variant);
    float trigger=RatMazePlan.Trigger(kind,delay,speed);
    if(delay<.35f || trigger>3.2f) throw new Exception("Invalid warning");
    bool caught=false;
    for(int frame=0;frame<fps;frame++)
    {
        float a=(float)frame/fps-delay;
        float z=direction*(speed*(frame+sub/8f)/fps-trigger);
        if(kind>=1 && kind<=3)
        {
            // Closest point of the relative sweep, not just its end position.
            float duration=RatMazePlan.Travel(kind);
            if(a<0 || a>duration) continue;
            float dx=5f/(duration*fps),dz=direction*speed/fps;
            float x=5*(a/duration-.5f);
            float u=Math.Clamp((x*dx+z*dz)/(dx*dx+dz*dz),0,1);
            caught|=(x-u*dx)*(x-u*dx)+(z-u*dz)*(z-u*dz)<.32f*.32f;
        }
        else if(kind==0) caught|=a>.17f && a<2.55f && Math.Abs(z)<.99f;
        else if(kind==4) caught|=a>.14f && a<1.84f && Math.Abs(z)<.93f;
        else if(kind==5) caught|=a-.036f>.12f && a-.036f<.69f && Math.Abs(z)<.55f;
        else caught|=a-.036f>.78f*.32f && a-.036f<.58f && Math.Abs(z+.21f)<.8f;
    }
    if(!caught) throw new Exception($"Miss at {fps} fps, {speed} m/s, kind {kind}, variant {variant}");
    runs++;
}
Console.WriteLine($"{runs} straight sprint timing checks passed.");

var grid=Enumerable.Repeat(true,16*16).ToArray();
for(int k=0;k<16;k++) grid[k*16+8]=false;
void CheckRay(float expected,float x,float y,float dx,float dy)
{
    float distance=RatMazePlan.Ray(grid,16,16,x,y,dx,dy,3);
    if(Math.Abs(distance-expected)>.0001f) throw new Exception($"Ray distance {distance}, expected {expected}");
}
CheckRay(1.5f,.5f,1,1,0);
CheckRay(.75f,3,1,-1,0);
CheckRay(1,.5f,1,0,-1);
CheckRay(0,2.1f,1,1,0);
grid[4*16+8]=true;
CheckRay(3,.5f,1.1f,1,0);
CheckRay(1.5f,.5f,.99f,1,0);
CheckRay(.25f*MathF.Sqrt(2),1.75f,.75f,.70710678f,.70710678f);
grid[4*16+8]=false;
CheckRay(1.5f,.5f,1.1f,1,0);
Console.WriteLine("Sight checks passed, including sealed, opening, resealed and corner cases.");
