using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        Texture2D gearAtlas;
        readonly Dictionary<int,GUIStyle> gearFonts=new Dictionary<int,GUIStyle>();
        static readonly Color Brass=new Color(.94f,.77f,.51f), Paper=new Color(.91f,.89f,.91f),
            Ash=new Color(.67f,.66f,.74f), Ink=new Color(.035f,.032f,.06f,.93f),
            Rule=new Color(.58f,.52f,.68f,.36f);
        void GearLabel(Rect rect,string text,float size,Color color,TextAnchor anchor=TextAnchor.MiddleCenter)
        {
            int pixels=Mathf.Max(8,Mathf.RoundToInt(k*size));
            if(!gearFonts.TryGetValue(pixels,out var style))
                gearFonts[pixels]=style=new GUIStyle(sSmall){fontSize=pixels,wordWrap=true,clipping=TextClipping.Clip};
            style.alignment=anchor;style.normal.textColor=color;
            GUI.Label(rect,text,style);
        }
        static Rect Centred(Vector2 p,float d)=>new Rect(p.x-d*.5f,p.y-d*.5f,d,d);
        void Rune(Rect rect,int icon,Color tint)
        {
            if(!gearAtlas)
            {
                gearAtlas=new Texture2D(2,2,TextureFormat.RGBA32,false);
                gearAtlas.LoadImage(Resources.Load<TextAsset>("Armour/Icons").bytes,true);
                gearAtlas.wrapMode=TextureWrapMode.Clamp;
            }
            var prev=GUI.color;GUI.color=prev*tint;
            GUI.DrawTextureWithTexCoords(rect,gearAtlas,new Rect(icon%8/8f,1-(1+icon/8)/5f,1/8f,1/5f));
            GUI.color=prev;
        }
        Rect SkillKey(int i)
        {
            float x=safe.xMax-57*k,y=safe.yMax-53*k;
            return Centred(new Vector2(x-(i==0?60:i==1?108:0)*k,y-(i==0?55:0)*k),55*k);
        }
        void GearHud()
        {
            if(hp<=0 || StoryLock()) return;
            var centre=StickOrigin;
            Rune(Centred(centre,StickRadius*2),38,new Color(.045f,.035f,.064f,.42f));
            Rune(Centred(centre,StickRadius*2),37,new Color(.87f,.82f,.91f,.56f));
            Rune(Centred(centre+stick*StickRadius*.78f,StickRadius*.73f),38,new Color(.94f,.91f,.98f,.54f));
            if(!OriginalTest)
            for(int i=0;i<3;i++)
            {
                var rect=SkillKey(i);
                var item=kit.worn[i];var tint=Mats.Hex(item.Set.tint);
                uiRects.Add(rect);
                float left=kit.cooldown[i];
                bool ready=limbs[i] && left<=0;
                Rune(rect,38,Ink);
                Rune(rect,37,ready?tint:Rule);
                Rune(Centred(rect.center,rect.width*.64f),(int)item.Magic,ready?tint:new Color(.46f,.43f,.55f,.5f));
                if(!ready) GearLabel(rect,limbs[i]?Mathf.CeilToInt(left).ToString():"×",18,Paper);
                else if(comboTime>0 && (Element(item.Magic) || item.Magic==Spell.Life))
                    Rune(Centred(rect.center,rect.width*(1.06f+.04f*Mathf.Sin(Time.time*6))),37,Brass);
            }
            var menu=new Rect(safe.xMax-44*k,safe.y+52*k,38*k,38*k);
            uiRects.Add(menu);Rune(menu,38,Ink);Rune(Centred(menu.center,25*k),36,Paper);
            if(Tapped(menu)) { OpenBackpack();return; }
            if(!gallery && !OriginalTest && loc!=null)
                foreach(var pile in loc.piles)
                {
                    if(!CanReach(pile) || pile.Count==0) continue;
                    var r=new Rect(safe.center.x-80*k,safe.yMax-46*k,160*k,34*k);
                    uiRects.Add(r);Fill(r,Ink);Frame(r,Rule);GearLabel(r,"Осмотреть броню",13,Brass);
                    if(Tapped(r)) OpenBackpack();
                    break;
                }
        }
        bool BeginSkill(Pointer p)
        {
            if(!world || invOpen || menuFromWorld || IsFishing || perfRun || OriginalTest || StoryLock()) return false;
            for(int i=0;i<3;i++) if(InCircle(SkillKey(i),p.start)) {p.owner="magic"+i;return true;}
            return false;
        }
        bool EndSkill(Pointer p)
        {
            if(p.owner==null || !p.owner.StartsWith("magic",System.StringComparison.Ordinal)) return false;
            int index=p.owner[5]-'0';
            if(!p.cancelled && world && InCircle(SkillKey(index),p.pos)) Cast(index);
            return true;
        }
    }
}
