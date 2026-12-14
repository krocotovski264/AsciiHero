using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        bool devArmourOpen;
        bool DevCanDress => setDev && world && !invOpen && !menuFromWorld && !loadBusy && !perfRun &&
            hp>0 && loc!=null && !QuestLocksControls && !StoryLock() && !IsFishing && !HeroGrabbed &&
            !LanHandoffBusy && !LanUpdateModal && !Cine && (ratMaze==null || ratMaze.drop<=0);

        void OpenDevArmour()
        {
            if(!DevCanDress) return;
            StopAim();
            skyOpen=consoleOpen=false;
            devArmourOpen=true;
            ResetStick();
            foreach(var p in InputHub.active.Values) p.owner="ignored";
            taps.Clear();
        }
        void DevArmourKey()
        {
            if(!DevCanDress || consoleOpen) return;
            // Keep the right-hand slot free for sky controls or leaving a test.
            var button=new Rect(safe.xMax-227*k,safe.y+8*k,94*k,29*k);
            uiRects.Add(button);
            Smoke(button);
            GearLabel(button,"Броня",14,Brass);
            if(Tapped(button)) OpenDevArmour();
        }
        void DevDress(int index)
        {
            if(!DevCanDress) return;
            devArmourOpen=false;
            StopAim();
            kit.DevSet(index,limbs,limbHp,limbBroken);
            // Remove stale detached parts, then transfer each item's actual wear.
            RestoreBody();
            for(int i=0;i<5;i++)
            {
                limbHp[i]=kit.worn[i].condition;
                limbBroken[i]=kit.worn[i].broken;
            }
            HpFromLimbs();
            ClearGearDetail();
            ResetMotes();
            boostTime=protectionTime=powerTime=hasteTime=comboTime=elementTime=0;
            RefreshOutfit();
            MagicCaption("Броня · "+(index<0?"Исходная":ArmourBook.Sets[index].name),Brass);
        }
        void DevArmourPanel()
        {
            uiRects.Add(safe);
            Fill(new Rect(0,0,Screen.width,Screen.height),new Color(.01f,.009f,.023f,.72f));
            float u=Mathf.Min(k,Mathf.Min(safe.width/558,safe.height/351));
            const int columns=2;
            var panel=new Rect(safe.center.x-271*u,safe.center.y-168*u,542*u,336*u);
            Fill(panel,Ink);Frame(panel,Rule);
            GearLabel(new Rect(panel.x+16*u,panel.y+6*u,246*u,31*u),"БРОНЯ   /   РАЗРАБОТЧИК",13,Brass,TextAnchor.MiddleLeft);
            var restore=new Rect(panel.xMax-183*u,panel.y+5*u,128*u,32*u);
            var close=new Rect(panel.xMax-46*u,panel.y+4*u,40*u,34*u);
            Frame(restore,kit.custom?Rule:Brass);
            GearLabel(restore,"Исходная",12,Paper);
            GearLabel(close,"×",22,Paper);
            if(Tapped(close)) { devArmourOpen=false;return; }
            if(Tapped(restore)) { DevDress(-1);return; }
            for(int i=0;i<ArmourBook.Sets.Length;i++)
            {
                var suit=ArmourBook.Sets[i];
                var tint=Mats.Hex(suit.tint);
                bool on=kit.custom;
                for(int s=0;s<6 && on;s++) on=kit.worn[s].culture==i && (s==5 || limbs[s]);
                var row=new Rect(panel.x+(12+i%columns*262)*u,panel.y+(45+i/columns*51)*u,256*u,46*u);
                Fill(row,new Color(tint.r,tint.g,tint.b,on?.23f:.07f));
                Frame(row,on?Brass:Rule);
                Fill(new Rect(row.x,row.y,3*u,row.height),tint);
                GearLabel(new Rect(row.x+11*u,row.y+1*u,126*u,23*u),suit.name,14,on?Brass:Paper,TextAnchor.MiddleLeft);
                GearLabel(new Rect(row.x+11*u,row.y+23*u,146*u,20*u),suit.shortSchool,10.5f,tint,TextAnchor.MiddleLeft);
                for(int j=0;j<3;j++)
                {
                    var spell=suit.actions[j];
                    Rune(new Rect(row.x+(143+j*37)*u,row.y+7*u,32*u,32*u),ArmourBook.Icon(spell),SpellTint(spell));
                }
                if(Tapped(row)) { DevDress(i);return; }
            }
            GearLabel(new Rect(panel.x,panel.yMax-35*u,panel.width,30*u),
                "Касание меняет весь комплект. Снятые детали остаются в сумке.",11,Ash);
            if(!Tapped(panel) && Tapped(safe)) devArmourOpen=false;
        }
    }
}
