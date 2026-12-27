using AsciiHero;
using System.Text.Json;

void Check(bool ok,string context)
{
    if(!ok) throw new Exception(context);
}
var defence=new Defence();
Check(!defence.TryBlock(false,true) && !defence.TryBlock(true,false) && defence.blocked==0,"miss");
Check(defence.TryBlock(true,true),"first");
defence.Tick(1,false);
defence.Tick(5,true);
Check(defence.remaining==1.5f && defence.blocked==1,"paused");
Check(defence.TryBlock(true,true) && defence.remaining==2.5f,"second restarts recovery");
Check(defence.TryBlock(true,true) && !defence.CanGuard && !defence.TryBlock(true,true),"third drops guard");
defence.flank=true;
defence.Tick(2.25f,false);
defence.flank=false;
Check(!defence.CanGuard,"switch cannot clear exhaustion");
defence.Tick(.25f,false);
Check(defence.CanGuard && defence.blocked==0,"recovered");
defence.flank=true;
Check(!defence.TryBlock(true,true),"exclusive");
defence.flank=false;
defence.TryBlock(true,true);
defence.Tick(2.5f,false);
Check(defence.blocked==0,"partial recovery");
foreach(int rate in new[]{10,30,60,90,120,144})
{
    var spin=new Defence{flank=true};
    float step=1f/rate;
    var shield=new Defence();
    for(int count=0;count<3;count++) Check(shield.TryBlock(true,true),"guard");
    for(int frame=1;frame<=rate*5/2;frame++)
    {
        shield.Tick(step,false);
        Check(shield.CanGuard==(frame==rate*5/2),"guard cooldown at "+rate);
    }
    int hits=0;
    bool last=false;
    for(int frame=1;frame<=rate*5;frame++)
    {
        spin.AdvanceFlank(step,true,true);
        Check(spin.Active==(frame<rate*5),"five seconds at "+rate+" / "+frame);
        bool contact=spin.Active && Defence.Contact(spin.elapsed);
        if(contact && !last) hits++;
        last=contact;
        Check(!spin.CanGuard,"normal guard unavailable");
    }
    Check(hits==6 && spin.cooldown==7,"six sweeps at "+rate);
    for(int frame=1;frame<=7*rate;frame++)
    {
        spin.AdvanceFlank(step,true,true);
        Check(!spin.Active && (spin.cooldown>0)==(frame<7*rate),"cooldown at "+rate+" / "+frame);
    }
    spin.AdvanceFlank(step,true,true);
    Check(!spin.Active,"must lift after timeout");
    spin.AdvanceFlank(step,false,true);
    spin.AdvanceFlank(step,true,true);
    Check(spin.Active,"restart");
    spin.AdvanceFlank(step,false,true);
    Check(!spin.Active && spin.cooldown==7,"early release");
    spin.flank=false;
    spin.AdvanceFlank(3,true,true);
    spin.flank=true;
    spin.AdvanceFlank(1,true,true);
    Check(!spin.Active && spin.cooldown==3,"switch preserves recovery");
}
Console.WriteLine("OK — guard limits, six sweeps, five-second hold, release and seven-second cooldown at 10–144 FPS");
var slots=new Dictionary<Spell,int>();
var gear=new ArmourBook();
foreach(var (spell,icon,title,time) in new[]{(Spell.Iron,4,"Железная чешуя",19),(Spell.Fire,5,"Пламя",12),(Spell.Wind,6,"Порыв",10)})
{
    var skill=ArmourBook.Skills[(int)spell];
    Check(ArmourBook.Icon(spell)==icon && skill.title==title && skill.cooldown==time,"dragon spell "+spell);
}
Check(ArmourBook.Sets.Length==10 && gear.OutfitCode()==0,"default");
for(int type=0;type<10;type++)
{
    var suit=ArmourBook.Sets[type];
    using var r=new BinaryReader(File.OpenRead(Path.Combine(AppContext.BaseDirectory,suit.key+".bytes")));
    Check(r.ReadUInt32()==0x314d5241,suit.key);
    int count=r.ReadInt32(),faces=r.ReadInt32();
    Check(count>0 && count<=65535 && faces>0,"counts");
    var dims=Enumerable.Range(0,6).Select(_=>r.ReadSingle()).ToArray();
    Check(dims.All(x=>x>0 && x<1) && dims[0]<dims[1] && dims[1]<dims[2] && dims[3]<dims[4],"rig");
    var jpeg=r.ReadBytes(r.ReadInt32());
    Check(jpeg[0]==255 && jpeg[1]==216 && jpeg[^2]==255 && jpeg[^1]==217,"colour map");
    var points=new ArmourPanels.Point[count];
    for(int i=0;i<count;i++) points[i]=new ArmourPanels.Point(r.ReadInt16(),r.ReadInt16(),r.ReadInt16());
    r.BaseStream.Position+=count*7;
    var lists=new int[6][];
    for(int i=0;i<6;i++)
    {
        int length=r.ReadInt32();
        Check(length>240 && length%3==0,suit.key+" slot "+i);
        lists[i]=new int[length];
        for(int j=0;j<length;j++) Check((lists[i][j]=r.ReadUInt16())<count,"triangle");
        faces-=length/3;
        var item=new Relic(type,i);
        Check(item.Valid && ArmourBook.Passive(item).Length>0,item.Title);
        if(i<3)
        {
            var skill=ArmourBook.Skills[(int)item.Magic];
            Check(skill.cooldown>0 && skill.description.Length>0 && slots.TryAdd(item.Magic,i),item.Title);
        }
        else Check(item.Magic==Spell.None,item.Title);
        var old=gear.worn[i];
        Check(!gear.Wear(item,true,50,false),"no phantom equip");
        gear.bag.Add(item);
        Check(gear.Wear(item,true,54,true) && gear.worn[i]==item && gear.bag.Contains(old) && old.condition==54 && old.broken,"swap");
        Check(ArmourBook.Decode(gear.OutfitCode()).worn.Select(x=>x.culture).SequenceEqual(gear.worn.Select(x=>x.culture)),"mixed LAN appearance");
    }
    var total=lists.Sum(f=>f.Length);
    var panels=ArmourPanels.Split(suit.key,points,lists);
    Check(lists.Sum(f=>f.Length)==total && lists.All(f=>f.Length>240),"panel ownership");
    Check(lists[3].Concat(lists[4]).All(i=>panels[i]==0),"fabric on greaves");
    Check(lists[5].Any(i=>panels[i]>=1 && panels[i]<=3),suit.key+" cloth missing");
    for(int slot=1;slot<=4;slot++)
    {
        var shape=(ArmourPanels.Point[])points.Clone();
        ArmourPanels.FitLimb(suit.key,slot,shape,lists[slot],dims[0],dims[3],dims[4]);
        bool arm=slot<=2;
        float Along(ArmourPanels.Point q)=>arm?(Math.Abs((int)q.x)/30000f-dims[3])/(dims[4]-dims[3]):1-q.y/(30000f*dims[0]);
        var ids=lists[slot].Distinct().ToArray();
        Check(ids.All(i=>Along(points[i])==Along(shape[i])),suit.key+" limb length");
        Check(ids.Where(i=>Along(points[i])<=.12f || Along(points[i])>=(arm?1.1f:.95f))
            .All(i=>points[i].Equals(shape[i])),suit.key+" seams");
        if(suit.key=="bone")
        {
            var band=ids.Where(i=>Math.Abs(Along(points[i])-(arm?.86f:.81f))<.055f).ToArray();
            int Width(ArmourPanels.Point[] mesh)=>band.Max(i=>arm?mesh[i].y:mesh[i].x)-band.Min(i=>arm?mesh[i].y:mesh[i].x);
            Check(Width(shape)>1.15f*Width(points),"thin cuff or ankle "+slot);
        }
    }
    bool winged=suit.key=="dragon" || suit.key=="other";
    for(int id=4;id<=6;id++)
    {
        bool expected=id==6?suit.key=="dragon":winged;
        int n=panels.Count(x=>x==id);
        Check(expected?n>=500:n==0,suit.key+" appendage "+id);
        Check(lists[5].Distinct().Count(i=>panels[i]==id)==n,suit.key+" torso ownership "+id);
    }
    if(suit.key=="primar") Check(panels.Count(x=>x==3)>800 && panels.Any(x=>x==1),"mantle and tabard");
    Console.WriteLine(suit.key+" drape/wing/tail vertices "+string.Join("/",Enumerable.Range(1,6).Select(k=>panels.Count(x=>x==k))));
    Check(faces==0 && r.BaseStream.Position==r.BaseStream.Length,"mesh size");
}
Check(slots.Count==30 && slots[Spell.Water]!=slots[Spell.Fire] && slots[Spell.Water]!=slots[Spell.Stone] && slots[Spell.Wind]!=slots[Spell.Fire],"element slots");
var restored=new Relic(3,1);
gear.bag.Add(restored);
Check(gear.Wear(restored,false,0,true) && gear.bag.Count==60,"lost limb");
var options=new JsonSerializerOptions{IncludeFields=true};
var loaded=ArmourBook.Read(JsonSerializer.Deserialize<ArmourBook>(JsonSerializer.Serialize(gear,options),options));
Check(loaded.worn[1].culture==3 && loaded.bag.Count==60 && loaded.bag[0].condition==54,"save DTO");
Check(!ArmourBook.Read(null).custom && !ArmourBook.Decode(-5).custom,"legacy");
Check(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Icons.bytes"))[1]==80,"icon atlas");
Console.WriteLine("OK — 10 sets / 60 parts, 30 unique actions, element slots, swaps, missing limb, save DTO and LAN encoding");

int cones=0,targets=0,rings=0,personal=0;
foreach(var s in slots.Keys)
{
    var a=SpellArea.For(s);
    Check(a.Hint.Length>0 && a.radius>0,s+" profile");
    if(a.shape==SpellShape.Self)
    {
        personal++;
        Check(!a.Covers(0,0,0,1) && a.damage==0 && a.stun==0,s+" self");
        continue;
    }
    Check(a.damage>0 || a.stun>0,s+" impact");
    Check(a.Covers(0,a.radius,0,1) && !a.Covers(0,a.radius+.01f,0,1),s+" radius");
    if(a.shape==SpellShape.Sector)
    {
        cones++;
        for(int angle=-180;angle<=180;angle++)
        {
            float x=(float)Math.Sin(angle*Math.PI/180),z=(float)Math.Cos(angle*Math.PI/180);
            bool inside=Math.Abs(angle)*2<=a.arc;
            Check(a.Covers(x,z,0,1)==inside && a.Covers(z,-x,1,0)==inside,s+" sector "+angle);
        }
    }
    else
    {
        Check(a.Covers(0,-a.radius,0,1),s+" rear edge");
        if(a.shape==SpellShape.Target) { targets++;Check(a.reach>0 && a.reach<=5,s+" reach"); }
        else rings++;
    }
}
Check(cones==6 && targets==7 && rings==5 && personal==12,"shape totals");
Check(SpellArea.For(Spell.Fire,SpellLink.Torrent).radius==5 && SpellArea.For(Spell.Water,SpellLink.Mud).shape==SpellShape.Target,"combo zone");
Check(SpellArea.For(Spell.Water,SpellLink.Steam).damage==4 && SpellArea.For(Spell.Fire,SpellLink.Ember).shape==SpellShape.Ring,"combo damage");
Console.WriteLine($"OK — {cones} sectors, {targets} aimed zones, {rings} rings, {personal} self casts and elemental links");

// Developer swaps use owned parts, preserve wear, and don't grow the bag
// every time a tester cycles through the same loadouts.
var tester=new ArmourBook();
var present=Enumerable.Repeat(true,5).ToArray();
var strength=Enumerable.Repeat(100,5).ToArray();
var damaged=new bool[5];
strength[1]=44;damaged[1]=true;
tester.cooldown[2]=6;
tester.DevSet(1,present,strength,damaged);
Check(tester.worn.All(x=>x.culture==1) && tester.bag.Count==6 && tester.cooldown.Sum()==0,"dev full swap");
Check(tester.bag.Any(x=>x.slot==1 && x.condition==44 && x.broken),"dev saves wear");
Array.Fill(strength,100); Array.Clear(damaged,0,5);
tester.DevSet(-1,present,strength,damaged);
Check(tester.OutfitCode()==0 && tester.worn[1].condition==44 && tester.worn[1].broken,"return to original");
for(int round=0;round<3;round++) for(int i=0;i<10;i++)
{
    tester.DevSet(i,present,strength,damaged);
    Check(tester.worn.All(x=>x.culture==i) && tester.custom && ArmourBook.Decode(tester.OutfitCode()).worn.All(x=>x.culture==i),"dev LAN set "+i);
}
Check(tester.bag.Count==54 && tester.bag.Concat(tester.worn).Distinct().Count()==60,"no duplicated kit");
present[2]=false;
tester.DevSet(4,present,strength,damaged);
Check(tester.bag.Count==53 && tester.worn[2].culture==4,"no phantom detached part");
Console.WriteLine("OK — dev outfits, bag, condition and all 10 LAN codes");

foreach(int fps in new[]{15,30,60,90,120,144})
{
    var status=new SpellAffliction();
    status.Apply(Spell.Fire,SpellLink.Single);
    int total=0;
    for(int i=1;i<=fps*4;i++)
    {
        total+=status.Tick(1f/fps);
        Check(total==Math.Min(i/fps,3)*2,"burn tick at "+i+" / "+fps);
    }
    Check(!status.Active,"burn ends");
}
var mark=new SpellAffliction();
mark.Apply(Spell.Fire,SpellLink.Single);
Check(mark.Tick(.8f)==0,"delay burn");
mark.Apply(Spell.Wind,SpellLink.Torrent);
Check(mark.Tick(.2f)==2 && mark.Held,"no tick starvation");
var copy=SpellAffliction.Decode(mark.Encode());
Check(copy.Held && Math.Abs(copy.burn-mark.burn)<.026f && copy.Tick(3)==4 && !copy.Active,"owner handoff");
mark.Apply(Spell.Water,SpellLink.Single);
Check(mark.Speed==0 && mark.burn==0 && mark.Tick(1)==0 && mark.Speed==.65f,"water extinguishes, stun expires");
Check(mark.Tick(2)==0 && !mark.Active,"chill ends");
mark.Apply(Spell.Fire,SpellLink.Ember);
Check(mark.Tick(2)==2,"ember duration");
mark.Apply(Spell.Snare,SpellLink.Single);
mark.Apply(Spell.Stone,SpellLink.Single);
Check(mark.kind==Restraint.Roots && mark.hold==3,"short stun cannot cut a hold");
mark.Tick(3);
mark.Apply(Spell.Gravity,SpellLink.Single,true);
Check(mark.kind==Restraint.Gravity && mark.hold==.75f,"boss hold resistance");
mark.Tick(2);
mark.Apply(Spell.Water,SpellLink.Single,true);
Check(mark.chill==1.5f,"boss slow resistance");
mark.Apply(Spell.Fire,SpellLink.Single);
Check(mark.chill==0 && mark.burn==3,"fire melts frost");
mark.Apply(Spell.Fire,SpellLink.Steam);
Check(mark.kind==Restraint.Steam && mark.burn==0,"steam clears fire");
mark.Apply(Spell.Water,SpellLink.Mud);
Check(mark.kind==Restraint.Mud && mark.hold==2,"mud holds");
foreach(var spell in slots.Keys)
{
    var status=new SpellAffliction();
    status.Apply(spell,SpellLink.Single);
    var a=SpellArea.For(spell);
    Check(status.hold==a.stun && (a.shape!=SpellShape.Self || !status.Active),"effect profile "+spell);
    var net=SpellAffliction.Decode(status.Encode());
    Check(net.kind==status.kind && net.Speed==status.Speed && net.burn==status.burn,"replicated mark "+spell);
    Check(net.Tick(5)==(spell==Spell.Fire?6:0) && !net.Active,"expiration "+spell);
}
Console.WriteLine("OK — 30 status profiles, refresh, control priority, element reactions and 15–144 FPS ticks");

var distribution=slots.Keys.GroupBy(HeroTiming.Style).OrderBy(x=>x.Key).Select(x=>x.Count());
Check(distribution.SequenceEqual(new[]{7,5,4,5,5,4}),"gesture coverage");
foreach(var fps in new[]{10,15,30,60,90,120,144})
{
    float dt=1f/fps;
    foreach(var spell in slots.Keys)
    {
        foreach(bool tap in new[]{false,true})
        {
            var c=new CastClock();
            c.Begin(spell);
            c.requested=tap;
            bool loop=false,release=false;
            int count=0;
            for(int frame=0;frame<fps*5;frame++)
            {
                if(frame==fps*2 && !tap)
                {
                    Check(c.stage==CastStage.Loop && !c.emitted,"held "+spell);
                    c.requested=true;
                }
                if(c.Tick(dt))
                {
                    Check(c.requested && HeroTiming.Active(c.Progress),"contact "+spell);
                    count++;
                }
                loop|=c.stage==CastStage.Loop;
                release|=c.stage==CastStage.Release;
            }
            Check((loop || dt>=c.hold) && release && count==1 && c.stage==CastStage.None,"cast "+spell+" at "+fps);
        }
        var interrupted=new CastClock();
        interrupted.Begin(spell); interrupted.requested=true;
        interrupted.Tick(dt);
        interrupted=default;
        Check(!interrupted.Tick(2),"interrupt "+spell);
    }
    for(int previous=1;previous<=4;previous++)
    for(int next=1;next<=4;next++)
    {
        float duration=previous==3?.74f:.76f;
        float contact=previous==3?.4f:.41f;
        var buffer=new CommandBuffer<int>();
        buffer.Push(next,1);
        float u=HeroTiming.Cancel-.18f/duration;
        int fired=0;
        for(int frame=0;frame<fps;frame++,u+=dt/duration)
        {
            if(buffer.Take(HeroTiming.Allows(u,1,1),dt,out var actual))
            {
                Check(u>=.65f && actual==next,"combo "+previous+" to "+next);
                fired++;
            }
        }
        Check(fired==1 && Math.Abs(HeroTiming.Capture(.25f,contact,contact+.15f,duration)-contact)<.0001f,"melee trigger");
    }
}
foreach(float duration in new[]{.15f,.18f,.20f,.21f,.35f})
{
    var b=new CommandBuffer<int>(); b.Push(3,2); b.Push(1,1);
    b.Take(false,duration,out _);
    Check(b.Take(true,0,out var item)==(duration<=.20f) && (duration>.2f || item==3),"input lifetime "+duration);
}
foreach(float u in new[]{0,.249f,.25f,.45f,.649f,.65f,.98f})
{
    Check(HeroTiming.Allows(u,2,3),"critical interrupt");
    Check(HeroTiming.Allows(u,1,2)==!HeroTiming.Active(u),"dodge window");
    Check(HeroTiming.Allows(u,2,1)==(u>=.65f),"cross action");
}
Console.WriteLine("OK — cast timing, holds, release markers, 16 melee pairs and action priorities at 10–144 FPS");

foreach(int fps in new[]{10,24,30,60,90,120,144})
foreach(float length in new[]{.58f,.9f,1.22f})
{
    var foot = new FootContact();
    float dt=1f/fps;
    for(int i=0;i<=fps/2;i++)
    {
        float x=.18f*i*dt*length, z=-.12f*i*dt*length;
        foot.Step(dt,i==0?1:.52f,0,length,ref x,ref z);
        Check(Math.Abs(x)+Math.Abs(z)<.004f*length,$"slip {fps} {x} {z}");
    }
    for(int i=0;i<fps;i++)
    {
        float x=.15f,z=0;
        foot.Step(dt,0,.2f,length,ref x,ref z);
        if(i==fps-1) Check(x==.15f && z==0 && foot.Weight==0,"swing restores authored pose");
    }
    float tx=0,tz=0;
    foot.Step(dt,1,0,length,ref tx,ref tz);
    tx=length; foot.Step(dt,1,0,length,ref tx,ref tz);
    tx=length; foot.Step(dt,1,0,length,ref tx,ref tz);
    Check(foot.Weight<1,"no second lock in overextended stride");
    foot.Reset();
    tx=100; tz=-100;
    foot.Step(dt,1,0,length,ref tx,ref tz);
    Check(tx==100 && tz==-100,"teleport");
    Check(FootContact.RequiredDrop(0,.92f*length,length)==0,"relaxed knee");
    Check(Math.Abs(FootContact.RequiredDrop(.04f*length*length,length,length)/length-.03246f)<.001f,"reach");
}
Console.WriteLine("OK — contact, release, overextension, teleport and reach across 3 leg lengths at 10–144 FPS");

if(Environment.GetEnvironmentVariable("ASCII_CONTACTS") is string input)
{
    var inv=System.Globalization.CultureInfo.InvariantCulture;
    double raw=0, previous=0, corrected=0;
    int pairs=0;
    foreach(var track in File.ReadLines(input).Select(line=>line.Split(' ')).GroupBy(row=>row[0]))
    {
        var foot=new FootContact();
        bool last=false, locked=false;
        float oldX=0,oldZ=0,anchorX=0,anchorZ=0,rel=0;
        float px=0,pz=0,cx=0,cz=0;
        foreach(var row in track)
        {
            float Read(int i)=>float.Parse(row[i],inv);
            float x=Read(5),z=Read(6),sx=x,sz=z;
            bool planted=Read(2)>0;
            // Replay 0.1.109's planar lock on the same ankle signal.
            if(planted && Read(3)<.085f)
            {
                if(!locked) { anchorX=x; anchorZ=z; locked=true; }
                rel=Math.Min(.82f,rel+Read(1)/.055f);
            }
            else { locked=false; rel=Math.Max(0,rel-Read(1)/.1f); }
            float dx=anchorX-x,dz=anchorZ-z,d=MathF.Sqrt(dx*dx+dz*dz);
            if(d>.16f) { locked=false; rel=0; }
            float factor=d>.052f ? .052f*rel/d : rel;
            float ax=x+dx*factor,az=z+dz*factor;
            foot.Step(Read(1),Read(2),Read(3),Read(4),ref sx,ref sz);
            if(last && planted)
            {
                raw+=Math.Sqrt((x-px)*(x-px)+(z-pz)*(z-pz));
                previous+=Math.Sqrt((ax-oldX)*(ax-oldX)+(az-oldZ)*(az-oldZ));
                corrected+=Math.Sqrt((sx-cx)*(sx-cx)+(sz-cz)*(sz-cz));
                pairs++;
            }
            last=planted; oldX=ax; oldZ=az; px=x; pz=z; cx=sx; cz=sz;
        }
    }
    Check(pairs>0 && corrected<raw && corrected<previous,"BVH contact drift");
    Console.WriteLine($"BVH horizontal drift across {pairs} contact pairs, mm/frame raw {1000*raw/pairs:F3}, old {1000*previous/pairs:F3} -> {1000*corrected/pairs:F3}");
}

{
    var bank=new MotionTracks(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Expression.bytes")));
    var poseSample=new float[MotionTracks.Width];
    var startSample=new float[MotionTracks.Width];
    int takes=0;
    foreach(Take id in Enum.GetValues(typeof(Take)))
    {
        if(id==Take.None) continue;
        takes++;
        bank.Sample(id,0,startSample);
        float leftPeak=0,rightPeak=0;
        for(int frameNo=0;frameNo<=256;frameNo++)
        {
            bank.Sample(id,frameNo/256f,poseSample);
            Check(poseSample.All(x=>float.IsFinite(x) && Math.Abs(x)<=2),id+" finite");
            Check(poseSample[3]>=0 && poseSample[3]<=1 && poseSample[7]>=0 && poseSample[7]<=1,id+" support");
            leftPeak=Math.Max(leftPeak,poseSample[3]);
            rightPeak=Math.Max(rightPeak,poseSample[7]);
            for(int j=12;j<36;j+=3)
            {
                float norm=poseSample[j]*poseSample[j]+poseSample[j+1]*poseSample[j+1]+poseSample[j+2]*poseSample[j+2];
                Check(norm>.25f && norm<1.6f,id+" limb direction");
            }
        }
        if((int)id<=(int)Take.TurnR)
        {
            Check(startSample.Zip(poseSample,(x,y)=>Math.Abs(x-y)).Max()<.0001f,id+" loop seam");
            Check(leftPeak>.6f && rightPeak>.6f,id+" both feet");
        }
    }
    foreach(int hz in new[]{10,24,30,60,90,120,144})
    {
        float effort=0;
        for(int j=0;j<hz*10;j++) effort=MotionTracks.Effort(effort,1f/hz,true,false,false);
        Check(Math.Abs(effort-.64f)<.001f,"fatigue");
        for(int j=0;j<hz*7;j++) effort=MotionTracks.Effort(effort,1f/hz,false,false,false);
        Check(effort==0,"rest");
    }
    Check(MotionTracks.Personality("Ребёнок эльфов","elf-child",false)==Take.Child,"child");
    Check(MotionTracks.Personality("Старый вождь орков","orc",false)==Take.Old,"elder");
    Check(MotionTracks.Personality("Пьяница",null,false)==Take.Swagger,"tavern");
    Console.WriteLine($"OK — {takes} captures, limb directions, loop seams, double-sided support and fatigue");
}

{
    float[] request={0,.01f,.02f,.26f,.04f,.05f,.06f};
    float[] fitted=MotionTracks.FitCorrection(request);
    Check(fitted[0]==request[0] && fitted[^1]==request[^1],"cut endpoints");
    Check(fitted[3]<request[3] && fitted[2]>request[2] && fitted[4]>request[4],"whole-clip correction");
    float[] linear={0,.1f,.2f,.3f,.4f};
    Check(MotionTracks.FitCorrection(linear).Zip(linear,(x,y)=>Math.Abs(x-y)).Max()<.00001f,"constant velocity");
    Check(MotionTracks.Ease(0)==0 && MotionTracks.Ease(1)==1,"transition bounds");
    Console.WriteLine("OK — endpoint constraints and preservation of constant velocity");
}

// Quest anchors have no mode. The same NPC can both offer and finish a quest.
Check(MotionTracks.QuestGesture(-1,3,null)==Take.Wave,"quest greeting");
Check(MotionTracks.QuestGesture(3,3,null)==Take.Bow,"quest hand-in");
Check(MotionTracks.QuestGesture(1,3,"choice")==Take.Call,"question");
Check(MotionTracks.QuestGesture(1,3,"talk")==Take.Reply,"conversation");
Check(MotionTracks.QuestGesture(1,3,"trade")==Take.Guide,"trade");
Check(MotionTracks.QuestGesture(1,3,"kill")==Take.None,"no gesture for combat");

foreach(int fps in new[]{10,24,30,60,90,120,144})
foreach(float duration in new[]{1.05f,2.5f,3f,3.6f,4.2f,8.5f,9.5f})
{
    float dt=1f/fps;
    foreach(float start in new[]{.06f,.5f})
    {
        var clock=new GestureClock(duration);
        clock.Advance(start);
        float previous=clock.Weight;
        for(int frame=1;frame<=fps;frame++)
        {
            clock.Interrupt();
            bool active=clock.Advance(dt);
            Check(clock.Weight<=previous+.00001f,"fade cannot restart");
            previous=clock.Weight;
            if(!active)
            {
                Check(clock.Weight==0 && frame*dt>=.18f && frame*dt<.18f+dt,"fade length");
                break;
            }
            Check(frame*dt<.18f && Math.Abs(clock.Phase-(start+frame*dt)/duration)<.00001f,"interrupted playback speed");
        }
    }
    var natural=new GestureClock(duration);
    natural.Advance(duration-.05f);
    natural.Interrupt();
    Check(!natural.Advance(.051f) && natural.Weight==0,"never extend natural end");
}
Console.WriteLine("OK — quest cues and interrupted gestures and dances at 10–144 FPS");
