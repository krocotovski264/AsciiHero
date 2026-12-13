using AsciiHero;
using System.Text.Json;

void Check(bool ok,string context)
{
    if(!ok) throw new Exception(context);
}
var slots=new Dictionary<Spell,int>();
var gear=new ArmourBook();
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
    r.BaseStream.Position+=count*13;
    for(int i=0;i<6;i++)
    {
        int length=r.ReadInt32();
        Check(length>240 && length%3==0,suit.key+" slot "+i);
        for(int j=0;j<length;j++) Check(r.ReadUInt16()<count,"triangle");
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
