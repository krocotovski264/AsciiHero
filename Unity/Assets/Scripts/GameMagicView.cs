using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        // Only aiming controls are drawn in screen space.
        Material magicInk;
        struct Wave
        {
            internal SpellCast cast;
            internal float born;
            internal Location room;
        }
        readonly Wave[] spellWaves=new Wave[12];
        int waveIndex;
        string magicText;
        float magicUntil;
        Color magicColor;
        static readonly Color CancelTint=Mats.Hex(0xff6566);
        static readonly uint[] spellColors={
            0xffffff,0xbc96ff,0xffdb94,0x61beff,0xff5124,0x52f7cd,0xffc279,
            0xffe399,0x9b58ff,0xffcc67,0x93f396,0x26baff,0x75f5de,
            0xaba8ed,0xc8ee72,0xe3b664,0xffab5d,0xe5a46f,0xff5d42,
            0xc3eb72,0xff7764,0xff9a52,0x90f4c9,0x8be66f,0xc7ee76,
            0xae66ff,0xf3469c,0xe4ccff,0x70ffcf,0xffecb8,0x5495ff
        };
        static Color SpellTint(Spell s)=>Mats.Hex(spellColors[(int)s]);
        static Color CastTint(SpellCast s)=>s.link==SpellLink.Steam?Mats.Hex(0xd5e9ff):
            s.link==SpellLink.Torrent?SpellTint(Spell.Fire):s.link==SpellLink.Mud?Mats.Hex(0xe4bd7f):SpellTint(s.magic);
        static Color Opacity(Color c,float a) { c.a=Mathf.Clamp01(a);return c; }
        void MagicCaption(string message,Color tint)
        {
            magicText=message; magicColor=tint; magicUntil=tNow+1.55f;
        }
        void ResetMagicView()
        {
            StopAim();
            magicUntil=0;magicBanner=null;
            ResetMotes();
            System.Array.Clear(contacts,0,contacts.Length);
            System.Array.Clear(spellWaves,0,spellWaves.Length);
        }
        void PlayMagic(SpellCast shot)
        {
            // Emit once for the cast, even with multiple targets. LAN clients
            // receive the same cue from RemotePulse, attenuated from the caster.
            if(sfx!=null)
            {
                string key=shot.link==SpellLink.Single ? shot.magic.ToString() : shot.link.ToString();
                bool pulse=shot.link==SpellLink.Ember || shot.link==SpellLink.Wisp;
                sfx.Play("spell"+key,pulse?.39f:.86f,1,pulse?.056f:.014f,shot.origin);
            }
            spellWaves[waveIndex]=new Wave {cast=shot,room=loc,born=Time.time};
            waveIndex=(waveIndex+1)%spellWaves.Length;
        }

        // Coordinates in this pass have a bottom-left origin, like the camera.
        Vector2 ProjectSpell(Vector3 p)
        {
            var v=sceneCam.WorldToViewportPoint(p);
            return new Vector2(v.x*Screen.width,v.y*Screen.height);
        }
        static void MagicVertex(Vector2 p,Color color)
        {
            GL.Color(color);GL.Vertex3(p.x,p.y,0);
        }
        static void Ribbon(Vector2 a,Vector2 b,Color c,float width)
        {
            var u=(b-a).normalized*(width*.5f);
            var n=new Vector2(-u.y,u.x);
            MagicVertex(a-n,c);MagicVertex(a+n,c);MagicVertex(b+n,c);
            MagicVertex(a-n,c);MagicVertex(b+n,c);MagicVertex(b-n,c);
        }
        static void Flare(Vector2 p,Color tint,float r,float a,float stretch=1)
        {
            // Soft outer diamond, bright, narrow core.
            var x=Vector2.right*r; var y=Vector2.up*(r*stretch);
            for(int j=0;j<2;j++)
            {
                var centre=Opacity(j==0?tint:Color.Lerp(tint,Color.white,.8f),a*(j==0?.58f:1));
                var edge=Opacity(tint,j==0?0:.32f*a);
                MagicVertex(p,centre);MagicVertex(p+x,edge);MagicVertex(p+y,edge);
                MagicVertex(p,centre);MagicVertex(p+y,edge);MagicVertex(p-x,edge);
                MagicVertex(p,centre);MagicVertex(p-x,edge);MagicVertex(p-y,edge);
                MagicVertex(p,centre);MagicVertex(p-y,edge);MagicVertex(p+x,edge);
                x*=.26f; y*=.4f;
            }
        }
        static Vector3 Radial(float angle)=>new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
        void Contour(Vector3 centre,float radius,float heading,float arc,Color color,float fill,float width,bool dash=false,bool terrain=false)
        {
            float sweep=arc*Mathf.Deg2Rad;
            int steps=arc<200?24:56;
            var middle=ProjectSpell(centre);
            var prev=middle;
            for(int i=0;i<=steps;i++)
            {
                var w=centre+Radial(heading+sweep*((float)i/steps-.5f))*radius;
                if(terrain && loc is StoryLocation room) w=room.OnGround(w.x,w.z);
                var p=ProjectSpell(w);
                if(i>0)
                {
                    if(fill>0)
                    {
                        MagicVertex(middle,Opacity(color,fill*.28f));
                        MagicVertex(prev,Opacity(color,fill));
                        MagicVertex(p,Opacity(color,fill));
                    }
                    if(!dash || i%2==0) Ribbon(prev,p,color,width*k);
                }
                if(arc<360 && (i==0 || i==steps)) Ribbon(middle,p,color,width*k);
                prev=p;
            }
        }
        void DrawGuide(SpellCast shot,Color color)
        {
            var a=shot.area;
            float angle=Mathf.Atan2(shot.dir.x,shot.dir.y);
            var from=ProjectSpell(shot.origin);
            var target=ProjectSpell(shot.centre);
            if(a.shape==SpellShape.Target || a.shape==SpellShape.Sector)
            {
                Contour(shot.origin,a.reach>0?a.reach:a.radius,0,360,Opacity(color,.55f),0,1.15f,true,true);
                var end=target;
                if(a.shape==SpellShape.Sector)
                {
                    var q=shot.origin+Radial(angle)*a.radius;
                    end=ProjectSpell(Grounded(new Vector2(q.x,q.z)));
                }
                var f=(end-from).normalized; var n=new Vector2(-f.y,f.x);
                if((end-from).magnitude>22*k)
                {
                    Ribbon(from,end,Opacity(color,.86f),1.6f*k);
                    Ribbon(end,end-(f*10+n*6)*k,color,2*k);
                    Ribbon(end,end-(f*10-n*6)*k,color,2*k);
                }
            }
            Contour(shot.centre,a.radius,angle,a.arc,Opacity(color,.75f),.21f,2,false,true);
            if(a.shape==SpellShape.Target)
            {
                Contour(shot.centre,.28f,0,360,color,.19f,1.4f);
                Flare(target,color,k*9,1);
            }
        }
        void MarkSpellTarget(Vector3 target,Color tint)
        {
            Vector2 p=ProjectSpell(target+Vector3.up*1.9f);
            var v=Vector2.up*(5+1.4f*Mathf.Sin(7*tNow))*k;
            var u=Vector2.right*6*k;
            Ribbon(p+v-u,p,tint,2.4f*k);
            Ribbon(p+v+u,p,tint,2.4f*k);
        }
        void DrawMagicView()
        {
            if(loc==null || sceneCam==null || OriginalTest) return;
            bool aiming=aimPointer!=null && CanAim(aimSlot);
            var shot=aiming?AimedSpell():default;
            bool warning=aiming && (aimPointer.pos-aimPointer.start).magnitude>AimRadius*.80f;
            Color tint=aiming?(warning || !shot.valid?CancelTint:CastTint(shot)):magicColor;
            if(aiming && magicInk==null)
            {
                var sh=Resources.Load<Shader>("Shaders/ArmourMagic");
                if(sh!=null) magicInk=new Material(sh);
            }
            if(aiming && magicInk!=null && magicInk.SetPass(0))
            {
                GL.PushMatrix();
                GL.LoadPixelMatrix(0,Screen.width,0,Screen.height);
                GL.Begin(GL.TRIANGLES);
                try
                {
                    DrawGuide(shot,Color.white);
                    var centre=new Vector2(aimPointer.start.x,Screen.height-aimPointer.start.y);
                    var edge=Opacity(warning?CancelTint:Color.white,warning?.95f:.66f);
                    var prev=centre+Vector2.right*AimRadius;
                    for(int i=1;i<=80;i++)
                    {
                        float a=i*Mathf.PI/40;
                        var next=centre+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*AimRadius;
                        if(i%4!=0 || warning) Ribbon(prev,next,edge,(warning?2:1.35f)*k);
                        prev=next;
                    }
                    if(shot.valid) ResolvePulse(shot,true);
                }
                finally { GL.End(); GL.PopMatrix(); }
            }
            if(!aiming && tNow>=magicUntil) { magicBanner=null;return; }
            float alpha=aiming?1:Mathf.Clamp01((magicUntil-tNow)*3);
            string label=aiming?warning?"За кругом — отмена":!shot.valid?"Путь перекрыт":
                ArmourBook.Skills[(int)shot.magic].title+"   ·   "+shot.area.Hint:magicText;
            magicBanner=label;
            bannerTint=Opacity(Color.Lerp(tint,Color.white,.32f),alpha);
        }
        string magicBanner;
        Color bannerTint;
        void DrawMagicBanner()
        {
            if(magicBanner==null || OriginalTest) return;
            var textBox=new Rect(safe.center.x-141*k,safe.yMax-39*k,282*k,27*k);
            Smoke(textBox);
            GearLabel(textBox,magicBanner,12,bannerTint);
        }
    }
}
