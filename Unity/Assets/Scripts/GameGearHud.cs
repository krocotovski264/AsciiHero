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
                var item=kit.worn[i];var tint=SpellTint(item.Magic);
                uiRects.Add(rect);
                float left=kit.cooldown[i];
                bool ready=limbs[i] && left<=0;
                Rune(rect,38,Ink);
                Rune(rect,37,ready?tint:Rule);
                Rune(Centred(rect.center,rect.width*.64f),ArmourBook.Icon(item.Magic),ready?tint:new Color(.46f,.43f,.55f,.5f));
                if(!ready) GearLabel(rect,limbs[i]?Mathf.CeilToInt(left).ToString():"×",18,Paper);
                else if(comboTime>0 && (CurrentLink(item.Magic)!=SpellLink.Single ||
                    item.Magic==Spell.Life && Element(previousSpell) || previousSpell==Spell.Life && Element(item.Magic)))
                    Rune(Centred(rect.center,rect.width*(1.06f+.04f*Mathf.Sin(Time.time*6))),37,Brass);
            }
            AimControls();
            var menu=new Rect(safe.xMax-44*k,safe.y+52*k,38*k,38*k);
            uiRects.Add(menu);Rune(menu,38,Ink);Rune(Centred(menu.center,25*k),36,Paper);
            if(Tapped(menu)) { OpenBackpack();return; }
            if(aimPointer==null && tNow>=magicUntil && !gallery && !OriginalTest && loc!=null)
                foreach(var pile in loc.piles)
                {
                    if(!CanReach(pile) || pile.Count==0) continue;
                    var r=new Rect(safe.center.x-80*k,safe.yMax-46*k,160*k,34*k);
                    uiRects.Add(r);Fill(r,Ink);Frame(r,Rule);GearLabel(r,"Осмотреть броню",13,Brass);
                    if(Tapped(r)) OpenBackpack();
                    break;
                }
        }
        Pointer aimPointer;
        int aimSlot;
        Relic aimingItem;
        Location aimRoom;
        Rect CancelKey => Centred(new Vector2(safe.xMax-84*k,safe.yMax-208*k),71*k);

        bool CanAim(int slot) => ready && world && loc!=null && hp>0 && !invOpen && !menuFromWorld &&
            !IsFishing && !perfRun && !OriginalTest && !StoryLock() && !QuestLocksControls && !HeroGrabbed &&
            !loadBusy && !LanHandoffBusy && !LanUpdateModal && !Cine && gfxDlg==null && !consoleOpen &&
            (ratMaze==null || ratMaze.drop<=0) && limbs[slot] && kit.cooldown[slot]<=0 &&
            (aimPointer==null || aimRoom==loc && kit.worn[slot]==aimingItem);

        void StopAim()
        {
            sfx?.Charge(false);
            aimPointer=null;
            aimingItem=null;
            aimRoom=null;
        }
        void ChargeSound()
        {
            if(sfx==null || aimPointer==null) return;
            var spell=aimingItem.Magic;
            float pitch=spell==Spell.Gravity || spell==Spell.Stone || spell==Spell.Dread ? .78f :
                spell==Spell.Life || spell==Spell.Wind || spell==Spell.Shock ? 1.18f : 1;
            sfx.Charge(Time.unscaledTime-aimPointer.t0>.10f && !InCircle(CancelKey,aimPointer.pos),spell,pitch);
        }
        void OnApplicationFocus(bool focused) { if(!focused) StopAim(); }
        bool BeginSkill(Pointer p)
        {
            if(!world || invOpen || menuFromWorld || IsFishing || perfRun || OriginalTest ||
                StoryLock() || QuestLocksControls || consoleOpen || hp<=0) return false;
            if(aimPointer!=null && InCircle(CancelKey,p.start))
            {
                p.owner="ignored"; StopAim(); return true;
            }
            for(int i=0;i<3;i++)
            {
                if(!InCircle(SkillKey(i),p.start)) continue;
                p.owner="magic";
                if(aimPointer==null && CanAim(i))
                {
                    aimPointer=p;aimSlot=i;aimingItem=kit.worn[i];aimRoom=loc;
                }
                return true;
            }
            return false;
        }
        bool EndSkill(Pointer p)
        {
            if(p.owner!="magic") return false;
            if(p!=aimPointer) return true;
            if(!p.cancelled && !InCircle(CancelKey,p.pos) && CanAim(aimSlot))
            {
                var shot=AimedSpell();
                if(shot.valid) Cast(aimSlot,shot);
                else MagicCaption("Путь перекрыт",Ash);
            }
            StopAim();
            return true;
        }

        // A tap uses the nearest visible enemy. A deliberate drag overrides it,
        // even while the left thumb is moving the hero.
        Vector2 QuickAim(float distance)
        {
            var result=new Vector2(Mathf.Sin(player.heading),Mathf.Cos(player.heading))*distance;
            float best=distance*distance;
            void Consider(Vector3 at)
            {
                var offset=new Vector2(at.x-pos.x,at.z-pos.z);
                float sq=offset.sqrMagnitude;
                if(sq<.0001f || sq>best || loc is StoryLocation area && !area.SightW(pos,at)) return;
                best=sq; result=offset;
            }
            if(ratMaze!=null)
            {
                foreach(var h in ratMaze.state.hunters)
                    if(h!=null && h.Live(ratMaze.state.clock)) Consider(ratMaze.area.ToWorld(h.at));
            }
            else if(story)
            {
                foreach(var f in foes)
                    if(f.L==loc && !f.Dead && !f.grabber && f.kind!="drunk") Consider(f.p);
            }
            else if(field!=null && loc==field)
                foreach(var d in dummies)
                    if(d.root!=null && d.dead<=0) Consider(d.p+field.origin);
            return result;
        }
        SpellCast AimedSpell()
        {
            var magic=aimingItem.Magic;
            var link=CurrentLink(magic);
            var area=SpellArea.For(magic,link);
            var diff=aimPointer.pos-aimPointer.start;
            float pull=diff.magnitude/Mathf.Max(k,.01f);
            var offset=Vector2.up;
            if(area.shape==SpellShape.Sector || area.shape==SpellShape.Target)
            {
                float reach=area.reach>0?area.reach:area.radius;
                offset=pull<6 ? QuickAim(reach) : ScreenToWorldDir(diff)*reach*Mathf.InverseLerp(6,46,pull);
                if(pull>=6 && area.shape==SpellShape.Sector) offset=ScreenToWorldDir(diff);
            }
            return MakeCast(pos,magic,link,offset);
        }
        void AimControls()
        {
            if(aimPointer==null || !CanAim(aimSlot)) return;
            var key=SkillKey(aimSlot);
            var cancel=CancelKey;
            bool over=InCircle(cancel,aimPointer.pos);
            Color tint=over?CancelTint:SpellTint(aimingItem.Magic);
            uiRects.Add(cancel);
            Rune(cancel,38,over?CancelTint:Ink);
            Rune(cancel,37,over?Paper:CancelTint);
            GearLabel(new Rect(cancel.x,cancel.y+6*k,cancel.width,31*k),"×",25,Paper);
            GearLabel(new Rect(cancel.x,cancel.y+35*k,cancel.width,19*k),"Отмена",11,Paper);
            Rune(Centred(key.center,94*k),37,new Color(tint.r,tint.g,tint.b,.7f));
            var delta=Vector2.ClampMagnitude(aimPointer.pos-aimPointer.start,43*k);
            Rune(Centred(key.center+delta,21*k),38,tint);
        }
    }
}
