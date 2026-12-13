using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        const string GalleryId="dev_armour_gallery";
        ArmourBook kit=new ArmourBook(),beforeTestKit;
        bool gallery;
        readonly HashSet<string> takenArmour=new HashSet<string>();
        static string ArmourKey(StoryLocation room,int index,int slot)=>room.region+"/"+index+"/"+slot;
        readonly List<Relic> nearby=new List<Relic>();
        readonly Dictionary<Relic,ArmourPile> sourcePile=new Dictionary<Relic,ArmourPile>();
        readonly List<ArmourPile> racks=new List<ArmourPile>();
        readonly List<Vector3> rackSpots=new List<Vector3>();
        Relic selectedGear;
        int gearOrigin;
        const int Ground=1,Bag=2,BodySlot=3;
        bool OriginalTest=>armorTest!=null && !gallery && ratMaze==null;

        static StoryCampaign GalleryCampaign()
        {
            var c=new StoryCampaign();
            var map=new StoryMap {tile=16,interior=true,floorOnly=true};
            map.tiles.Add(new StoryMap.Tile {i=0,j=0,b="room",s="F"});
            c.areas.Add(new StoryCampaign.Area{id=GalleryId,title="Чертог доспехов",kind="interior",map=map,spawn=new Vector2(8,4)});
            return c;
        }
        System.Collections.IEnumerator StageGallery(StoryLocation area)
        {
            racks.Clear();rackSpots.Clear();
            for(int i=0;i<ArmourBook.Sets.Length;i++)
            {
                float a=i*Mathf.PI*2/ArmourBook.Sets.Length;
                var at=StoryLocation.L3(new Vector2(8+5.25f*Mathf.Sin(a),8-5.25f*Mathf.Cos(a)));
                var stand=new GameObject("Stand "+ArmourBook.Sets[i].name).transform;
                stand.SetParent(area.root.transform,false);stand.localPosition=at;
                stand.localRotation=Quaternion.LookRotation(StoryLocation.L3(new Vector2(8,8))-at);
                MeshGen.Obj(MeshGen.Cylinder(.75f,.67f,.18f,12),mats["ROCK"],stand,Vector3.up*.09f,Quaternion.identity,false,"Plinth");
                MeshGen.Obj(MeshGen.Cylinder(.05f,.05f,1.56f,8),mats["WOOD"],stand,Vector3.up*.86f,Quaternion.identity,false,"Post");
                var lamp=new GameObject("Exhibit light").AddComponent<Light>();
                lamp.transform.SetParent(stand,false);lamp.transform.localPosition=new Vector3(0,2.4f,1.1f);
                lamp.color=Color.Lerp(Color.white,Mats.Hex(ArmourBook.Sets[i].tint),.4f);
                lamp.range=3.4f;lamp.intensity=1.65f;
                var rack=new ArmourPile {root=stand.gameObject,pos=at,items=new GameObject[6],culture=i};
                for(int s=0;s<6;s++)
                    rack.items[s]=ArmourArt.Display(stand,new Relic(i,s),mats,false);
                racks.Add(rack);rackSpots.Add(at);
                area.colliders.Add(Collider2.Circle(at.x,at.z,.74f));
                GlyphLayer.Build(stand.gameObject,trackPairs:false);
                yield return null;
            }
        }
        void GalleryHud()
        {
            GUI.Label(new Rect(safe.x+12*k,safe.y+7*k,350*k,27*k),"ЧЕРТОГ ДОСПЕХОВ    /    10 СТЕНДОВ",sSmall);
            if(Button(new Rect(safe.xMax-125*k,safe.y+8*k,112*k,34*k),"К СПИСКУ",false,sSmallBtn()))
            {LeaveWorld();devLocations=true;inMenu=false;return;}
            for(int i=0;i<racks.Count;i++)
            {
                var point=loc.origin+rackSpots[i];
                if((point-pos).sqrMagnitude>25) continue;
                var screen=sceneCam.WorldToScreenPoint(point+Vector3.up*2.35f);
                if(screen.z<=0) continue;
                var rect=new Rect(screen.x-62*k,Screen.height-screen.y-14*k,124*k,28*k);
                if(CanReach(racks[i]))
                {
                    uiRects.Add(rect);Fill(rect,Ink);GearLabel(rect,ArmourBook.Sets[i].name+"  ▾",12,Brass);
                    if(Tapped(rect)) OpenBackpack();
                }
                else GearLabel(rect,ArmourBook.Sets[i].name,12,Mats.Hex(ArmourBook.Sets[i].tint));
            }
        }
        bool CanReach(ArmourPile pile)
        {
            if(pile==null || pile.root==null || pile.locked || hp<=0 || loc==null) return false;
            var at=loc.origin+pile.pos;
            return new Vector2(pos.x-at.x,pos.z-at.z).sqrMagnitude<=2.56f &&
                (!(loc is StoryLocation area) || area.SightW(pos,at));
        }
        void RefreshNearby()
        {
            nearby.Clear();sourcePile.Clear();
            if(loc==null || OriginalTest) return;
            foreach(var pile in gallery?racks:loc.piles)
            {
                if(!CanReach(pile)) continue;
                for(int slot=0;slot<pile.items.Length;slot++)
                {
                    if(pile.items[slot]==null) continue;
                    var piece=pile.gear[slot]??(pile.gear[slot]=new Relic(pile.culture,slot));
                    nearby.Add(piece);sourcePile[piece]=pile;
                }
            }
        }
        void TransferGear(Relic part,bool wear)
        {
            if(kit.bag.Contains(part)) { EquipGear(part);return; }
            if(!sourcePile.TryGetValue(part,out var pile) || !CanReach(pile) || pile.items[part.slot]==null)
            {ClearGearDetail();RefreshNearby();return;}
            if(!LanSimulatesArea)
            {
                int index=loc.piles.IndexOf(pile);
                if(index<0 || lanConfirmedRegion!=LanRegion) return;
                string key="@pile:"+index+":"+part.slot;
                if(lanPendingLoot.TryGetValue(key,out var last) && Time.unscaledTime-last<.7f) return;
                lanPendingLoot[key]=Time.unscaledTime;
                LanSendAction("pile",index+(wear?":wear":":bag"),part.slot);
                ClearGearDetail();return;
            }
            if(!pile.Take(part.slot)) return;
            if(armorTest==null && lan==null && loc is StoryLocation room)
                takenArmour.Add(ArmourKey(room,room.piles.IndexOf(pile),part.slot));
            ReceiveGear(part,wear);
            if(lan!=null) LanFlushArea();
        }
        void ReceiveGear(Relic item,bool wear)
        {
            kit.bag.Add(item);
            if(wear) EquipGear(item);
            else { ClearGearDetail(); ShowToast("В сумке · "+item.Title); }
            RefreshNearby();
        }
        void EquipGear(Relic item)
        {
            int s=item.slot;
            if(!kit.Wear(item,s==5 || limbs[s],s==5?100:limbHp[s],s<5 && limbBroken[s])) return;
            if(s<5)
            {
                if(keptDrop.TryGetValue(s,out var parts))
                {
                    foreach(var piece in parts) if(piece.go!=null) {debris.Remove(piece);Destroy(piece.go);}
                    keptDrop.Remove(s);
                }
                integrity.RestorePiece(s,true);
                limbHp[s]=item.condition;limbBroken[s]=item.broken;
                player.SetLimbs(limbs);
                projActor?.SetLimbs(limbs);
                HpFromLimbs();
            }
            ClearGearDetail();
            RefreshOutfit();
            ShowToast("Надето · "+item.Title);
        }
        void ResetKit(ArmourBook next)
        {
            ResetMagicView();
            kit=ArmourBook.Read(next);
            ClearGearDetail();nearby.Clear();sourcePile.Clear();
            boostTime=protectionTime=powerTime=hasteTime=comboTime=elementTime=0;
            RefreshOutfit();
        }
    }
}
