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
