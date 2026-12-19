using System.Collections.Generic;
using UnityEngine;
namespace AsciiHero
{
    public partial class Game
    {
        struct GearHit { internal Rect rect;internal int from;internal Relic part; }
        readonly List<GearHit> gearHits=new List<GearHit>();
        static readonly string[] pages={"Герой","Инвентарь","Карта","Записки и книги","Навыки"};
        Rect nearPanel,pagePanel,heroDrop,bagPanel;
        GearHit dragHit;
        int gearFinger=int.MinValue;
        float lastGearTap=-3,groundScroll,bagScroll,journalScroll,inspectYaw;
        readonly List<string> readings=new List<string>();
        Vector2 gearStart,gearPoint,lastGearPoint;
        bool dragging,gearHold;
        Relic lastTapped;
        bool ViewingGear=>selectedGear!=null && gearOrigin!=Ground;
        void ClearGearDetail()
        {
            selectedGear=lastTapped=null;gearOrigin=0;lastGearTap=-3;inspectYaw=0;
            InspectModel(null);
        }
        void WardrobeOpen()
        {
            ClearGearDetail();RefreshNearby();
            pocketPage=0;pocketPageT=1;groundScroll=bagScroll=journalScroll=0;
            gearFinger=int.MinValue;dragging=gearHold=false;gearHits.Clear();
        }
        void TurnPage(int target)
        {
            target=Mathf.Clamp(target,0,pages.Length-1);
            if(target==pocketPage) return;
            if(ViewingGear) ClearGearDetail();
            pocketSlideFrom=target>pocketPage?1:-1;
            pocketPage=target;pocketPageT=0;
        }
        bool BeginGear(Pointer p)
        {
            if(!world || !invOpen || menuFromWorld || pocketBig!=0 || pocketExp>0 || pocketItem!=null) return false;
            if(gearFinger!=int.MinValue){p.owner="ignored";return true;}
            var hit=new GearHit();
            if(lastTapped!=null && p.t0-lastGearTap<.36f && (p.start-lastGearPoint).magnitude<24*k)
                hit=new GearHit{part=lastTapped,from=gearOrigin};
            else for(int i=gearHits.Count-1;i>=0;i--)
                if(gearHits[i].rect.Contains(p.start)) {hit=gearHits[i];break;}
            if(hit.part==null && !pagePanel.Contains(p.start) && !nearPanel.Contains(p.start)) return false;
            p.owner="wardrobe";gearFinger=p.id;gearStart=gearPoint=p.start;dragHit=hit;
            dragging=gearHold=false;
            return true;
        }
        void DragGear()
        {
            if(!InputHub.active.TryGetValue(gearFinger,out var p) || p.owner!="wardrobe") return;
            gearPoint=p.pos;
            var delta=gearPoint-gearStart;
            if(delta.magnitude<9*k && Time.unscaledTime-p.t0>.22f) gearHold=true;
            if(ViewingGear && pagePanel.Contains(gearStart)) { inspectYaw+=p.Delta.x/k*.85f;return; }
            if(dragHit.part!=null && dragHit.from!=BodySlot && delta.magnitude>10*k &&
                (gearHold || heroDrop.Contains(gearPoint) || (dragHit.from==Ground && delta.x>18*k))) dragging=true;
            if(dragging || Mathf.Abs(delta.x)>Mathf.Abs(delta.y)) return;
            if(nearPanel.Contains(gearStart)) groundScroll-=p.Delta.y;
            if(bagPanel.Contains(gearStart)) bagScroll-=p.Delta.y;
            if(pocketPage==3 && pagePanel.Contains(gearStart)) journalScroll-=p.Delta.y;
        }
        bool EndGear(Pointer p)
        {
            if(p.owner!="wardrobe") return false;
            if(gearFinger!=p.id) return true;
            gearFinger=int.MinValue;
            var delta=p.pos-gearStart;
            bool drop=dragHit.part!=null && dragHit.from!=BodySlot && heroDrop.width>0 && heroDrop.Contains(p.pos) &&
                !heroDrop.Contains(gearStart) && delta.magnitude>14*k;
            bool wasDrag=dragging;dragging=false;
            if(p.cancelled || !invOpen || menuFromWorld || pocketClose>=0) return true;
            if(drop) {TransferGear(dragHit.part,true);TurnPage(0);return true;}
            if(wasDrag) return true;
            if(!ViewingGear && pagePanel.Contains(p.start) && Mathf.Abs(delta.x)>46*k && Mathf.Abs(delta.x)>1.35f*Mathf.Abs(delta.y))
            {TurnPage(pocketPage+(delta.x<0?1:-1));return true;}
            if(delta.magnitude>12*k) return true;
            if(dragHit.part==null)
            {
                if(ViewingGear && pagePanel.Contains(p.pos) && p.pos.y>pagePanel.y+36*k) ClearGearDetail();
                else taps.Add(p.pos);
                return true;
            }
            if(lastTapped==dragHit.part && p.t0-lastGearTap<.36f && dragHit.from!=BodySlot)
            {TransferGear(dragHit.part,dragHit.from==Bag);return true;}
            selectedGear=lastTapped=dragHit.part;gearOrigin=dragHit.from;
            lastGearTap=Time.unscaledTime;lastGearPoint=p.pos;inspectYaw=-24;
            InspectModel(ViewingGear?selectedGear:null);
            return true;
        }
        void ItemLine(Rect r,Relic item,int source,bool active=true)
        {
            var accent=Mats.Hex(item.Set.tint);
            Fill(r,item==selectedGear?new Color(.45f,.32f,.17f,.46f):new Color(.42f,.37f,.54f,.12f));
            Fill(new Rect(r.x,r.y,2*k,r.height),active?accent:Rule);
            Rune(Centred(new Vector2(r.x+18*k,r.center.y),24*k),31+item.slot,active?accent:Ash);
            string label=active?item.Title:ArmourBook.Parts[item.slot]+" · утрачено";
            GearLabel(new Rect(r.x+34*k,r.y,r.width-60*k,r.height),label,11.5f,active?Paper:Ash,TextAnchor.MiddleLeft);
            if(active && item.Magic!=Spell.None)
                SkillIcon(Centred(new Vector2(r.xMax-14*k,r.center.y),21*k),item.Magic);
            if(active) gearHits.Add(new GearHit{part=item,from=source,rect=r});
        }
        void PieceDetails(Rect r,Relic part,bool full)
        {
            var co=Mats.Hex(part.Set.tint);
            float line=Mathf.Min((full?27:23)*k,r.height/(full?9.5f:5));
            float y=r.y;
            void Row(string s,Color c,float fs,float units)
            {
                GearLabel(new Rect(r.x,y,r.width,units*line),s,fs,c,TextAnchor.MiddleLeft);
                y+=line*units;
            }
            Row(part.Title+(full?"":"   ·   "+part.condition+"%"),co,14,1);
            if(full)
            {
                int hpNow=gearOrigin==BodySlot && part.slot<5?limbHp[part.slot]:part.condition;
                Row(part.Set.school+"  /  "+hpNow+"%",Paper,12,1);
                Row("ПАССИВНО",Brass,10,.72f);
            }
            Row(ArmourBook.Passive(part),Paper,11.5f,1.35f);
            if(part.Magic!=Spell.None)
            {
                var spell=ArmourBook.Skills[(int)part.Magic];
                Row(spell.title+"  ·  "+spell.cooldown+" с",Brass,12,1);
                Row(spell.description,Ash,11,full?1.4f:1.55f);
                if(full) Row(SpellArea.For(part.Magic).Hint,co,10,.88f);
            }
            else Row("Без активного навыка",Ash,11,1);
            if(full)
            {
                Row(gearOrigin==Bag?"Двойное касание — надеть":"Надето на героя",Brass,11,1);
                Row("Проведи по модели для поворота",Ash,10,1);
            }
        }
        void Projection(Rect area,float alpha,bool accept)
        {
            float h=Mathf.Min(area.height,area.width/.75f);
            var view=new Rect(area.center.x-h*.375f,area.center.y-h*.5f,h*.75f,h);
            if(accept) heroDrop=area;
            if(keyMat==null) {var sh=Shader.Find("Hidden/AsciiHero/Key");if(sh)keyMat=new Material(sh);}
            if(projAscii!=null && projAscii.final && keyMat)
            {
                keyMat.SetFloat("_KeyAlpha",alpha);
                Graphics.DrawTexture(view,projAscii.final,keyMat);
            }
            if(accept)
            {
                if(dragging) Frame(area,Brass,2*k);
                else
                {
                    PocketSkull(view,alpha);
                    if(pocketPage==0)
                    {
                        for(int i=0;i<6;i++) if(i==5 || limbs[i])
                        {
                            float y=i==0?.04f:i<3 || i==5?.24f:.56f;
                            float x=i==0?0:i==5?.33f:i<3?(i==1?.66f:0):(i==3?.5f:0);
                            float w=i==0?1:i<3||i==5?.34f:.5f;
                            gearHits.Add(new GearHit{rect=new Rect(view.x+x*view.width,view.y+y*h,w*view.width,
                                h*(i==0?.20f:i<3 || i==5?.32f:.4f)),part=kit.worn[i],from=BodySlot});
                        }
                    }
                }
            }
        }
        void ArmourList(Rect area)
        {
            if(nearby.Count==0)
            {
                GearLabel(new Rect(area.x,area.y,area.width,32*k),"ПАРАМЕТРЫ",13,Brass);
                string stats="Целостность    "+hp+"%\nЗащита    "+kit.worn[5].Set.armour+"%\nУстойчивость    +"+Stability+"%\nСила удара    +"+(Hands(false)+kit.worn[5].Set.force)+"%\nТемп атак    +"+Hands(true)+"%\nХодьба    +"+LegsBonus(0)+"%\nБег    +"+LegsBonus(1)+"%";
                GearLabel(new Rect(area.x+14*k,area.y+35*k,area.width-22*k,area.height*.54f),stats,14,Paper,TextAnchor.MiddleLeft);
                GearLabel(new Rect(area.x+10*k,area.yMax-87*k,area.width-20*k,74*k),"Сочетай навыки за 4 секунды.\nОгонь + воздух — поток\nВода + земля — грязь\nЖизнь + стихия — элементаль",11,Ash,TextAnchor.MiddleLeft);
                return;
            }
            GearLabel(new Rect(area.x,area.y,area.width,30*k),"РЯДОМ    /    "+nearby.Count,13,Brass);
            float step=36*k;
            bool detail=selectedGear!=null && gearOrigin==Ground;
            int rows=Mathf.Max(1,Mathf.FloorToInt((area.height-(detail?166:74)*k)/step));
            int first=Offset(ref groundScroll,nearby.Count,rows,step,area);
            for(int i=0;i<rows && i+first<nearby.Count;i++)
                ItemLine(new Rect(area.x+6*k,area.y+32*k+i*step,area.width-14*k,step-3*k),nearby[first+i],Ground);
            if(detail) PieceDetails(new Rect(area.x+9*k,area.yMax-130*k,area.width-18*k,111*k),selectedGear,false);
            GearLabel(new Rect(area.x,area.yMax-(detail?20:38)*k,area.width,(detail?19:36)*k),
                detail?"Дважды — в сумку":"Дважды — в сумку\nПеретащи на героя, чтобы надеть",10.5f,Ash);
        }
        int Offset(ref float scroll,int count,int rows,float step,Rect area)
        {
            if(InputHub.scroll!=0 && (nearby.Count==0 ? area==bagPanel : area==nearPanel)) scroll-=InputHub.scroll*step;
            scroll=Mathf.Clamp(scroll,0,Mathf.Max(0,count-rows)*step);
            if(rows<count)
            {
                float h=rows*step*rows/count;
                Fill(new Rect(area.xMax-3*k,area.y+32*k+scroll*rows/count,2*k,h),Brass);
            }
            return Mathf.RoundToInt(scroll/step);
        }
        void BagPage(Rect box,float alpha)
        {
            var items=BagItems();
            float left=box.width*.37f;
            Projection(new Rect(box.x,box.y,left-6*k,box.height-22*k),alpha,true);
            GearLabel(new Rect(box.x,box.yMax-22*k,left,22*k),"Надеть",11,Brass);
            var list=bagPanel=new Rect(box.x+left,box.y,box.width-left,box.height);
            int total=kit.bag.Count+items.Count;
            if(total==0) {GearLabel(list,"Сумка пуста",14,Ash);return;}
            int rows=Mathf.Max(1,Mathf.FloorToInt((list.height-34*k)/(36*k)));
            int first=Offset(ref bagScroll,total,rows,36*k,list);
            GearLabel(new Rect(list.x,list.y,list.width,25*k),"Броня и предметы   /   "+total,12,Brass);
            for(int j=0;j<rows && first+j<total;j++)
            {
                int i=first+j;
                var r=new Rect(list.x,list.y+32*k+j*36*k,list.width-6*k,33*k);
                if(i<kit.bag.Count) {ItemLine(r,kit.bag[i],Bag);continue;}
                string item=items[i-kit.bag.Count];
                Fill(r,new Color(.42f,.37f,.54f,.12f));DrawPocketIcon(new Rect(r.x,r.y,r.height,r.height),PocketIcon(item),alpha,.82f);
                GearLabel(new Rect(r.x+r.height,r.y,r.width-r.height,r.height),item,12,Paper,TextAnchor.MiddleLeft);
                if(Tapped(r)) SelectPocketItem(item);
            }
        }
        // Both clouds use the same bounds as the touch targets. The smoke pass
        // merges their edges and the four action buttons before text is drawn.
        void WardrobeSmoke(float w,float h)
        {
            float x=PocketBtn(Screen.width,Screen.height,0).xMax+16*k,y=safe.y+19*k;
            float usable=safe.xMax-x-24*k;
            nearPanel=new Rect(x,y,usable*.337f,safe.height-38*k);
            pagePanel=new Rect(nearPanel.xMax+14*k,y,usable-nearPanel.width-14*k,nearPanel.height);
            float merge=Mathf.SmoothStep(0,1,pocketExp);
            var big=PocketBigRect(w,h);
            float close=Mathf.Max(0,pocketClose);
            float bloom=Mathf.SmoothStep(0,1,pocketT/.35f)*(1+.25f*close);
            void Cloud(Rect panel)
            {
                var centre=Vector2.Lerp(panel.center,big.center,merge);
                var extent=Vector2.Lerp(panel.size,big.size,merge)+new Vector2(32,23)*k;
                extent*=Mathf.Max(.02f,bloom);
                AddPiece(new Rect(centre-extent*.5f,extent),Mathf.Min(46*k,extent.y*.22f),false,0,1-close);
            }
            Cloud(nearPanel);
            if(merge<1) Cloud(pagePanel);
        }
        void DefenceTree(Rect box,bool live)
        {
            float cx=box.center.x,top=box.y+box.height*.23f,branch=box.y+box.height*.31f;
            float offset=box.width*.25f;
            GearLabel(new Rect(box.x,box.y,box.width,top-box.y),"Защита",16,Brass);
            Fill(new Rect(cx-k,top,2*k,branch-top),Brass);
            for(int i=0;i<2;i++)
            {
                bool flank=i==1;
                float x=cx+(flank?offset:-offset);
                var card=new Rect(x-offset+4*k,box.y+box.height*.4f,2*offset-8*k,box.height*.58f);
                if(live && Tapped(card))
                {
                    kit.defence.StopFlank();
                    player.SetFlourish(0);
                    kit.defence.flank=flank;
                    player.guardHeld=false;
                }
                bool picked=kit.defence.flank==flank;
                Color tone=picked?Brass:Rule;
                Fill(new Rect(Mathf.Min(x,cx),branch,offset,2*k),tone);
                Fill(new Rect(x-k,branch,2*k,card.y-branch),tone);
                Fill(card,Ink);Frame(card,tone);
                float h=card.height;
                GearLabel(new Rect(card.x,card.y,card.width,h*.29f),flank?"Фланкировка":"Блок",14,picked?Brass:Paper);
                string help=flank?"Удерживай справа до 5 с. Удары и защита в движении. Откат 7 с.":
                    "Удерживай справа. До 3 ударов, затем 2,5 с без блока.";
                GearLabel(new Rect(card.x+6*k,card.y+h*.29f,card.width-12*k,h*.44f),help,11,Ash);
                var footer=new Rect(card.x,card.y+h*.75f,card.width,h*.25f);
                if(picked) Fill(footer,Brass);
                GearLabel(footer,picked?"Выбрано":"Выбрать",11,picked?Ink:Paper);
            }
        }

        void DrawWardrobe(float alpha,bool live)
        {
            gearHits.Clear();heroDrop=bagPanel=Rect.zero;
            if(gearFinger==int.MinValue) RefreshNearby();
            if(gearOrigin==Ground && !sourcePile.ContainsKey(selectedGear)) ClearGearDetail();
            if(!smokeReady) { Fill(nearPanel,Ink);Fill(pagePanel,Ink); }
            ArmourList(nearPanel);
            float tabWidth=(pagePanel.width-42*k)/pages.Length;
            for(int i=0;i<pages.Length;i++)
            {
                var r=new Rect(pagePanel.x+5*k+i*tabWidth,pagePanel.y,tabWidth,36*k);
                GearLabel(r,pages[i],Mathf.Min(11.5f,tabWidth/(7*k)),i==pocketPage?Brass:Ash);
                if(i==pocketPage) Fill(new Rect(r.x+4*k,r.yMax-2*k,r.width-8*k,2*k),Brass);
                if(live && Tapped(r)) { if(ViewingGear) ClearGearDetail();TurnPage(i); }
            }
            var close=new Rect(pagePanel.xMax-36*k,pagePanel.y,36*k,36*k);
            GearLabel(close,"×",21,Paper);if(Tapped(close)) ClosePocket();
            var box=new Rect(pagePanel.x+9*k,pagePanel.y+44*k,pagePanel.width-18*k,pagePanel.height-54*k);
            float slide=1-Mathf.SmoothStep(0,1,pocketPageT);
            box.x+=slide*pocketSlideFrom*26*k;
            float fade=alpha*(1-slide);
            uiAlpha=fade;GUI.color=new Color(1,1,1,fade);
            if(ViewingGear)
            {
                Projection(new Rect(box.x,box.y,box.width*.44f,box.height),fade,false);
                PieceDetails(new Rect(box.x+box.width*.47f,box.y,box.width*.53f,box.height),selectedGear,true);
            }
            else if(pocketItem!=null)
            {
                var icon=new Rect(box.x,box.y,box.width*.42f,box.height);
                DrawPocketIcon(PocketAnimatedRect(icon,Mathf.Lerp(.7f,1,pocketItemTime),0),pocketItem.icon,fade,.72f);
                PocketSkull(icon,fade);
                DrawPocketItem(new Rect(icon.xMax,box.y,box.width*.58f,box.height),live);
            }
            else if(pocketPage==0)
            {
                Projection(new Rect(box.x,box.y,box.width*.47f,box.height),fade,true);
                float row=(box.height-30*k)/6;
                for(int i=0;i<6;i++)
                {
                    int slot=i==1?5:i>1?i-1:0;
                    ItemLine(new Rect(box.x+box.width*.48f,box.y+row*i,box.width*.52f,row-3*k),kit.worn[slot],BodySlot,slot==5 || limbs[slot]);
                }
                var hint=new Rect(box.x+box.width*.48f,box.yMax-29*k,box.width*.52f,29*k);
                if(setDev && !OriginalTest && Tapped(hint)) Damage(10);
                GearLabel(hint,setDev && !OriginalTest?"Тест · получить урон":"Коснись части доспеха",10.5f,Ash);
            }
            else if(pocketPage==1) BagPage(box,fade);
            else if(pocketPage==2)
            {
                DrawMap(box,false,live);
                if(Tapped(box)) {pocketBig=1;mapFitPending=story;mapMpp=.09f;}
            }
            else if(pocketPage==3) DrawNoteList(box,live);
            else DefenceTree(box,live && slide<.15f);
            if(dragging && dragHit.part!=null)
            {
                Rune(Centred(gearPoint,58*k),38,Ink);
                Rune(Centred(gearPoint,43*k),31+dragHit.part.slot,Mats.Hex(dragHit.part.Set.tint));
            }
        }
    }
}
