using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        Texture2D gearAtlas,skillAtlas;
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
        void SkillIcon(Rect rect,Spell spell,bool ready=true)
        {
            if(!skillAtlas) skillAtlas=Resources.Load<Texture2D>("Armour/SkillIcons");
            int i=(int)spell-1;
            if(!skillAtlas || i<0) { Rune(rect,ArmourBook.Icon(spell),SpellTint(spell));return; }
            var prev=GUI.color;
            if(!ready) GUI.color=prev*new Color(.47f,.45f,.55f,.5f);
            // Six columns in Spell order, top to bottom. Inset the UVs to avoid neighbour bleed.
            GUI.DrawTextureWithTexCoords(rect,skillAtlas,new Rect((i%6+.01f)/6,1-(i/6+.99f)/5,.98f/6,.98f/5));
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
            if(kit.defence.flank && kit.defence.cooldown>0)
            {
                var defence=kit.defence;
                var bar=new Rect(safe.center.x-84*k,safe.yMax-(magicBanner!=null && !OriginalTest?69:36)*k,168*k,26*k);
                float left=defence.Active?Defence.Duration-defence.elapsed:defence.cooldown;
                float fraction=defence.Active?left/Defence.Duration:1-left/Defence.Rest;
                Fill(bar,Ink);
                GearLabel(bar,(defence.Active?"Фланкировка  ":"Откат  ")+(Mathf.CeilToInt(left*10)*.1f).ToString("0.0").Replace('.',',')+" с",12,defence.Active?Brass:Paper);
                Fill(new Rect(bar.x,bar.yMax-2*k,bar.width*fraction,2*k),Brass);
            }
            else if(!kit.defence.flank && (player.guardHeld || kit.defence.blocked>0))
            {
                var defence=kit.defence;
                var bar=new Rect(safe.center.x-59*k,safe.yMax-(magicBanner!=null && !OriginalTest?69:36)*k,118*k,26*k);
                Fill(bar,Ink);
                string timer=defence.remaining>0 ? "   "+(Mathf.CeilToInt(defence.remaining*10)*.1f).ToString("0.0").Replace('.',',')+" с" : "";
                GearLabel(bar,"Блок  "+defence.blocked+"/"+Defence.Limit+timer,12,defence.blocked==Defence.Limit?new Color(1,.52f,.38f):Brass);
                if(defence.blocked>0) Fill(new Rect(bar.x,bar.yMax-2*k,bar.width*(1-defence.remaining/Defence.Recovery),2*k),Brass);
            }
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
                SkillIcon(Centred(rect.center,rect.width*.76f),item.Magic,ready);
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
        float AimRadius=>94*k;
        bool OutsideAim(Pointer p)=>(p.pos-p.start).sqrMagnitude>AimRadius*AimRadius;
        void CancelAim()
        {
            StopAim();
            MagicCaption("Отменено",CancelTint);
        }

        bool SkillReady(int slot) => ready && player!=null && !player.Staggered && world && loc!=null && hp>0 && !invOpen && !menuFromWorld &&
            RideSettled && !IsFishing && !perfRun && !OriginalTest && !StoryLock() && !QuestLocksControls && !HeroGrabbed &&
            !loadBusy && !LanHandoffBusy && !LanUpdateModal && !Cine && gfxDlg==null && !consoleOpen &&
            (ratMaze==null || ratMaze.drop<=0) && limbs[slot] && kit.cooldown[slot]<=0;
        bool CanAim(int slot) => SkillReady(slot) &&
            (aimPointer==null || aimRoom==loc && kit.worn[slot]==aimingItem);

        void StopAim()
        {
            sfx?.Charge(false);
            aimPointer=null;
            aimingItem=null;
            aimRoom=null;
        }
        void UpdateAim()
        {
            if(aimPointer==null) return;
            // Keep pointer ownership until release, even if the finger comes back inside.
            if(OutsideAim(aimPointer)) { CancelAim();return; }
            if(sfx==null) return;
            var spell=aimingItem.Magic;
            float pitch=spell==Spell.Gravity || spell==Spell.Stone || spell==Spell.Dread ? .78f :
                spell==Spell.Life || spell==Spell.Wind || spell==Spell.Shock ? 1.18f : 1;
            sfx.Charge(Charging(aimSlot) && Time.unscaledTime-aimPointer.t0>.10f,spell,pitch);
        }
        void OnApplicationFocus(bool focused) { if(!focused) ResetCommands(); }
        bool BeginSkill(Pointer p)
        {
            if(!world || invOpen || menuFromWorld || IsFishing || perfRun || OriginalTest ||
                StoryLock() || QuestLocksControls || consoleOpen || hp<=0) return false;
            for(int i=0;i<3;i++)
            {
                if(!InCircle(SkillKey(i),p.start)) continue;
                p.owner="magic";
                if(aimPointer==null && CanAim(i))
                {
                    player.PokeIdle();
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
            if(!p.cancelled && OutsideAim(p)) { CancelAim();return true; }
            if(!p.cancelled && CanAim(aimSlot))
            {
                var shot=AimedSpell();
                if(shot.valid) ReleaseSkill(shot);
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
            var p=aimPointer;
            bool warning=(p.pos-p.start).magnitude>AimRadius*.80f;
            Rune(Centred(p.start,92*k),37,Opacity(Color.white,.52f));
            Rune(Centred(p.pos,19*k),38,warning?CancelTint:Paper);
        }
    }
}
