using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        void VictimEffects(float time)
        {
            if(ratMaze!=null)
            {
                foreach(var h in ratMaze.state.hunters)
                {
                    if(h==null || h.life<=0 || !h.effects.Active) continue;
                    var w=ratMaze.warrens[h.id];
                    var body=w?.rig?.root ?? w?.guard?.root;
                    if(body!=null && body.gameObject.activeInHierarchy)
                        VictimMark(body.position,h.id<RatMaze.Rats?.61f:1.75f,h.effects,time);
                }
            }
            else if(story)
            {
                foreach(var f in foes)
                    if(f.L==loc && !f.Dead && !f.gone && f.effects.Active && f.ch.go.activeInHierarchy)
                        VictimMark(f.ch.go.transform.position,f.Boss?1.86f:f.kind=="zombie"?1.76f:1.55f,f.effects,time);
            }
            else if(field!=null && loc==field)
                foreach(var d in dummies)
                    if(d.root!=null && d.dead<=0 && d.effects.Active)
                        VictimMark(d.root.transform.position,1.77f,d.effects,time);
        }

        // All strokes share the spell mesh and depth/visibility test. Attach to
        // the rendered actor, including its interpolated pose on guest devices.
        void VictimMark(Vector3 foot,float h,SpellAffliction effect,float time)
        {
            if(magicFx.Full || (foot-pos).sqrMagnitude>225) return;
            Vector3 up=Vector3.up;
            float size=h<1?.61f:1;
            var centre=foot+up*(h*.51f);
            int count=setQuality==0?3:5;
            if(effect.burn>0)
            {
                var orange=new Color(1,.32f,.048f);
                float fade=Mathf.Clamp01(effect.burn*5);
                float beat=Rise(Mathf.Clamp01((effect.next-.75f)*4));
                for(int j=0;j<count;j++)
                {
                    float t=Mathf.Repeat(time*1.67f+j*.38197f,1);
                    var p=foot+Radial(j*2.4f+time*.87f)*(.29f*size)+up*(h*(.34f+.14f*Mathf.Sin(3.71f*j)));
                    magicFx.Sprite(p,Opacity(orange,fade*(.68f+.3f*beat)),size*.39f,size*(.58f+.23f*beat),
                        InkChannel(Film.Torch),InkFrame(Film.Torch,t));
                    magicFx.Sprite(p+up*(.28f+t*.84f)*size+windV*(t*t*.22f),
                        Opacity(orange,fade*(1-t)),size*.13f,size*.18f,Brush.Glyph,8);
                }
                magicFx.Sprite(centre,Opacity(orange,fade*beat*.61f),size*1.5f,h);
            }
            if(effect.chill>0)
            {
                var ice=new Color(.32f,.84f,1);
                float fade=Mathf.Clamp01(effect.chill*4);
                for(int j=0;j<count;j++)
                {
                    float t=Mathf.Repeat(time*.69f+j*.41f,1);
                    var p=foot+Radial(j*2.4f+time)*(.44f*size)+up*(size*(.15f+.79f*(1-t)));
                    magicFx.Sprite(p,Opacity(ice,fade*Mathf.Sin(t*Mathf.PI)),.21f*size,.24f*size,Brush.Glyph,0,t);
                }
                magicFx.Sprite(foot+up*.17f,Opacity(ice,fade*.79f),size*1.37f,size*.42f,Brush.Seal,time*.7f);
            }
            if(!effect.Held) return;
            float a=Mathf.Clamp01(effect.hold*5);
            if(effect.kind==Restraint.Roots || effect.kind==Restraint.Mud)
            {
                bool roots=effect.kind==Restraint.Roots;
                var c=roots?Mats.Hex(0x9de168):Mats.Hex(0xc28850);
                var film=roots?Film.Roots:Film.Rubble;
                var q=foot+up*(size*.39f);
                magicFx.Sprite(q,Opacity(c,a),1.53f*size,.96f*size,InkChannel(film),
                    InkFrame(film,.63f+.24f*Mathf.Sin(3*time)));
                for(int j=0;j<3;j++)
                {
                    var v=Radial(j*Cycle/3)*(.43f*size);
                    magicFx.Thread(foot+v,q-v*.52f,Opacity(c,a),Opacity(c,a*.61f),.085f,.029f);
                }
                return;
            }
            if(effect.kind==Restraint.Gravity)
            {
                var violet=Mats.Hex(0xb684ff);
                for(int j=0;j<3;j++)
                {
                    float t=Mathf.Repeat(time*1.26f+j/3f,1);
                    magicFx.Sprite(foot+up*((1-t)*h),Opacity(violet,a*Mathf.Sin(t*Mathf.PI)),
                        1.41f*size,.49f*size,Brush.Seal,-time*2);
                }
                return;
            }
            bool dread=effect.kind==Restraint.Dread, steam=effect.kind==Restraint.Steam;
            Color tint=dread?Mats.Hex(0xde82ff):steam?Mats.Hex(0xc6f3ff):Mats.Hex(0xffda73);
            var head=foot+up*(h+.2f);
            for(int j=0;j<3;j++)
            {
                var p=head+Radial(j*Cycle/3+time*(dread?-2:4.7f))*(size*.35f);
                magicFx.Sprite(p,Opacity(tint,a),.19f,.26f,Brush.Glyph,dread?6:steam?16:0);
                if(steam) magicFx.Sprite(p-up*.35f,Opacity(tint,a*.49f),.75f,.91f,Brush.Smoke,j*.31f);
            }
        }
    }
}
