using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        GameObject inspected;
        void InspectModel(Relic part)
        {
            if(inspected!=null)
            {
                inspected.SetActive(false);
                foreach(var filter in inspected.GetComponentsInChildren<MeshFilter>(true))
                    if(filter.name=="Glyphs") Destroy(filter.sharedMesh);
                Destroy(inspected);
                inspected=null;
            }
            if(projHero==null || studio==null) return;
            projHero.go.SetActive(part==null);
            if(part==null) return;
            inspected=ArmourArt.Display(studio.transform,part,actorMats,true);
            inspected.transform.localPosition=Vector3.up*(cfg.height*.005f);
            GlyphLayer.Build(inspected,trackPairs:false);
        }
        void FitOutfit(Character ch,ArmourBook wardrobe=null)
        {
            if(ch==null || ch.go==null) return;
            var book=wardrobe??kit;
            if(ch.undressed==null)
            {
                ch.undressed=new List<Renderer>();
                foreach(var r in ch.go.GetComponentsInChildren<Renderer>(true))
                {
                    bool On(Transform t)=>t!=null && r.transform.IsChildOf(t);
                    if(On(ch.weapon) || On(ch.weaponL) || On(ch.shield) || flyingKnight.Contains(r) || flightShadow.Contains(r)) continue;
                    ch.undressed.Add(r);
                }
            }
            foreach(var r in ch.undressed) if(r!=null) r.forceRenderingOff=book.custom;
            for(int i=0;i<6;i++)
            {
                if(ch.dressed[i]!=null)
                {
                    if(book.custom && ch.fitted[i].culture==book.worn[i].culture) continue;
                    if(i==5) ch.garment=null;
                    ch.dressed[i].SetActive(false);
                    foreach(var skin in ch.dressed[i].GetComponentsInChildren<SkinnedMeshRenderer>(true)) Destroy(skin.sharedMesh);
                    Destroy(ch.dressed[i]);ch.dressed[i]=null;
                }
                if(book.custom) ch.BindPiece(book.worn[i]);
            }
            if(wardrobe==null) mirFor=null;
        }
        void RefreshOutfit()
        {
            HideHeroBehindPocket(false);
            FitOutfit(hero);
            if(invOpen) FitOutfit(projHero);
            // The fitted mesh and its glyph renderer travel together. Reuse the
            // spring for each slot when a piece is changed during recovery.
            if(dashShifted)
                foreach(var pc in kit.custom?defaultPieces:equippedPieces)
                    SetShift(pc,Vector3.zero,new Vector4(0,1,0,0));
            for(int i=0;i<6;i++)
            {
                if(equippedPieces.Count<=i) equippedPieces.Add(new Piece{slot=i});
                var pc=equippedPieces[i];
                pc.rs.Clear();
                if(kit.custom && hero?.dressed[i]!=null)
                    pc.rs.AddRange(hero.dressed[i].GetComponentsInChildren<Renderer>(true));
            }
            showingFlight=null;
            ShowFlightArmour(world && dashShifted && dashT<dashSettle);
            OutfitVisibility();
        }
        void OutfitVisibility()
        {
            if(inspected!=null && invOpen) inspected.transform.localRotation=Quaternion.Euler(9,inspectYaw,0);
            if(!kit.custom || hero==null) return;
            for(int i=0;i<6;i++)
            {
                var part=hero.dressed[i];
                bool on=i==5 || limbs[i];
                if(part!=null && part.activeSelf!=on) part.SetActive(on);
            }
        }
    }
}
