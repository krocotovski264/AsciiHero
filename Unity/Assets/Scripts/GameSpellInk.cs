using UnityEngine;
using Brush=AsciiHero.SpellMesh.Brush;

namespace AsciiHero
{
    public partial class Game
    {
        // Ordering mirrors ci/spell_atlas.py. Film time is always relative to
        // a single cast, so simultaneous and replicated casts run independently.
        enum Film
        {
            Torch, Burst, Cinders, Dust, Ripple, Bubbles, Fountain, Lift,
            Nova, Stars, Bolt, Slash, Crosscut, Comet, Arc, Plume,
            Sun, Horns, Corona, Dial, Vortex, Gleam, Cross, Orbit,
            Fault, Cracks, Rubble, Roots, Bloom, Seed, Furnace, Halo
        }

        static Brush InkChannel(Film film)=>(int)film<16?Brush.InkRed:Brush.InkGreen;
        // A half-open interval prevents the last sample from crossing rows.
        static float InkFrame(Film film,float t)=>((int)film%16)*16+14.999f*Mathf.Clamp01(t);
        void InkSprite(Film film,Vector3 centre,Color c,float t,float w,float h,float power=1,float turn=0)
        {
            if(t<0 || t>=1) return;
            float a=Envelope(t,.064f,.68f)*power;
            magicFx.Sprite(centre,Opacity(c,a),w,h,InkChannel(film),InkFrame(film,t),turn);
        }
        void InkFloor(Film film,Vector3 centre,Color c,float t,float radius,float power=1)
        {
            if(t<0 || t>=1) return;
            GroundMark(centre,radius,c,Envelope(t,.055f,.65f)*power,InkFrame(film,t),InkChannel(film));
        }
        void SpellInk(SpellCast s,float age,Color c)
        {
            Vector3 p=s.centre, up=Vector3.up, focus=p+up*1.12f;
            float r=s.area.radius;
            bool low=setQuality==0;
            var forward=new Vector3(s.dir.x,0,s.dir.y);
            var gold=new Color(1,.57f,.105f);
            var foam=new Color(.27f,.82f,1);
            var ruby=new Color(1,.067f,.27f);
            switch(s.link)
            {
                case SpellLink.Ember:
                    InkFloor(Film.Cinders,p,gold,(age-.05f)/1.77f,r*1.07f);
                    InkSprite(Film.Furnace,focus,c,(age-.09f)/1.12f,2.1f,2.9f);
                    return;
                case SpellLink.Wisp:
                    InkFloor(Film.Ripple,p,c,age/1.53f,r*1.08f);
                    InkSprite(Film.Orbit,focus,c,age/1.29f,2.68f,2.68f,.9f,age*3);
                    return;
                case SpellLink.Steam:
                    for(int i=-1;i<=1;i++)
                    {
                        float t=(age-.17f-.16f*Mathf.Abs(i))/1.54f;
                        var q=p+Radial(RayAngle(s,.5f+.31f*i))*r*.74f;
                        InkSprite(Film.Plume,SpellGround(q)+up*(1.12f+t)+windV*t,c,t,2.04f,3.35f,.58f,-i*.17f);
                    }
                    return;
                case SpellLink.Torrent:
                    InkSprite(Film.Corona,p+forward*(r*.69f)+up*1.51f,gold,(age-.24f)/1.62f,4.42f,4.42f,.83f,age*4);
                    InkSprite(Film.Sun,p+forward*(r*.73f)+up*1.26f,gold,(age-.34f)/.77f,5.51f,2.3f);
                    return;
                case SpellLink.Mud:
                    InkFloor(Film.Dust,p,c,age/1.94f,r*1.15f,.46f);
                    InkSprite(Film.Rubble,p+up*.87f,c,(age-.17f)/1.57f,5.6f,2.31f);
                    return;
            }
            switch(s.magic)
            {
                case Spell.Gravity:
                    float pull=(age-.04f)/.77f;
                    InkSprite(Film.Vortex,focus,new Color(.47f,.19f,1),pull,4.83f,4.83f,.91f,-age*4.4f);
                    InkFloor(Film.Nova,p,c,(age-.765f)/1.19f,3.51f);
                    break;
                case Spell.Fire:
                    InkSprite(Film.Sun,p+forward*2.7f+up*1.02f,gold,(age-.125f)/.71f,4.29f,2.16f);
                    InkSprite(Film.Furnace,p+forward*3.47f+up*1.41f,gold,(age-.32f)/1.29f,2.72f,3.32f,.88f);
                    break;
                case Spell.Water:
                    for(int i=-1;i<=1;i++)
                    {
                        float t=(age-.42f-.15f*Mathf.Abs(i))/1.37f;
                        var q=SpellGround(p+Radial(RayAngle(s,.5f+i*.32f))*r*.81f);
                        InkSprite(Film.Bubbles,q+up*(.9f+t*.71f),foam,t,1.93f,2.66f,1,-i*.32f);
                        InkSprite(Film.Nova,q+up*.94f,c,(age-.91f-.061f*i)/.77f,2.49f,1.63f,.83f);
                    }
                    break;
                case Spell.Wind: case Spell.Bash:
                    bool bash=s.magic==Spell.Bash;
                    for(int i=-1;i<=1;i++)
                    {
                        float t=(age-.015f-.11f*(i+1))/.88f;
                        var q=p+Radial(RayAngle(s,.5f+.29f*i))*r*(.34f+.58f*Rise(t*1.53f));
                        InkSprite(bash?Film.Crosscut:Film.Slash,SpellGround(q)+up*.97f,c,t,bash?1.95f:3.26f,1.74f,1,-.53f+i*.51f);
                    }
                    break;
                case Spell.Tempest:
                    InkFloor(Film.Vortex,p,c,age/1.89f,r*1.13f,.8f);
                    for(int i=0;i<(low?2:4);i++)
                    {
                        var q=SpellGround(p+Radial(i*2.4f)*(.52f+.48f*i));
                        InkSprite(Film.Bolt,q+up*2.46f,foam,(age-.62f-.125f*i)/.65f,2.25f,5.65f);
                    }
                    break;
                case Spell.Star: case Spell.Judgement:
                    bool star=s.magic==Spell.Star;
                    InkFloor(star?Film.Orbit:Film.Sun,p,c,age/1.78f,r*1.11f);
                    InkSprite(star?Film.Gleam:Film.Cross,focus+up*.34f,c,(age-.06f)/1.18f,4.28f,4.28f,1,star?age*2:0);
                    InkSprite(Film.Bolt,p+up*2.1f,c,(age-.37f)/.96f,3.15f,4.79f);
                    break;
                case Spell.Shock:
                    for(int i=-1;i<=1;i++)
                    {
                        float t=(age-.28f-.085f*(i+1))/.93f;
                        var q=SpellGround(p+Radial(RayAngle(s,.5f+.3f*i))*r*.75f);
                        InkSprite(Film.Arc,q+up*1.14f,c,t,2.07f,2.56f,1,i*1.24f);
                    }
                    break;
                case Spell.Stone: case Spell.Bone:
                    InkFloor(s.magic==Spell.Stone?Film.Fault:Film.Cracks,p,c,(age-.07f)/1.91f,r*1.06f);
                    for(int i=0;i<(low?3:6);i++)
                    {
                        var q=SpellGround(p+Radial(i*2.4f)*r*.69f);
                        float t=(age-.16f-.055f*i)/1.28f;
                        InkSprite(Film.Rubble,q+up*(.49f+.65f*Mathf.Sin(t*Mathf.PI)),c,t,2.21f,2.63f,.97f);
                    }
                    break;
                case Spell.Ward:
                    InkFloor(Film.Halo,p,foam,age/1.93f,1.98f,.7f);
                    InkSprite(Film.Dial,focus,c,(age-.19f)/1.69f,2.71f,2.71f,.64f,age*.51f);
                    break;
                case Spell.Harvest: case Spell.Dread:
                    bool dread=s.magic==Spell.Dread;
                    InkFloor(dread?Film.Cracks:Film.Cinders,p,c,age/1.87f,r);
                    InkSprite(dread?Film.Horns:Film.Crosscut,focus+up*.71f,dread?c:ruby,(age-.11f)/1.57f,5.2f,4.6f);
                    break;
                case Spell.Drain:
                    for(int i=-1;i<=1;i++)
                    {
                        float t=(age-.12f*(i+1))/1.09f;
                        var q=Vector3.Lerp(p+Radial(RayAngle(s,.5f+i*.28f))*r*.91f,p,t);
                        InkSprite(Film.Comet,q+up*(.82f+.56f*Mathf.Sin(t*3)),ruby,t,1.53f,1.32f,1,3.1f-i*.61f);
                    }
                    break;
                case Spell.Vines: case Spell.Snare: case Spell.Thorns:
                    bool trap=s.magic==Spell.Snare;
                    InkFloor(trap?Film.Dial:Film.Roots,p,c,age/1.93f,r*1.06f);
                    for(int i=0;i<(low?3:5);i++)
                    {
                        float t=(age-.067f*i)/1.62f;
                        var q=SpellGround(p+Radial(i*2.4f)*r*.61f);
                        InkSprite(trap?Film.Roots:Film.Seed,q+up*1.17f,c,t,trap?2.16f:1.28f,2.68f);
                    }
                    break;
                case Spell.Roar:
                    InkFloor(Film.Dust,p,gold,age/1.81f,r*1.17f,.71f);
                    InkSprite(Film.Nova,focus,c,(age-.09f)/1.07f,7.61f,4.77f);
                    break;
                case Spell.Life:
                    InkSprite(Film.Bloom,focus,c,(age-.016f)/1.81f,3.41f,3.04f);
                    InkSprite(Film.Lift,focus+up*.63f,c,(age-.22f)/1.77f,2.15f,3.85f);
                    break;
                case Spell.Time:
                    InkSprite(Film.Dial,focus,c,age/1.94f,3.51f,3.51f,1,age<.93f?age*.71f:1.32f-age*.71f);
                    break;
                case Spell.Iron:
                    InkFloor(Film.Fault,p,gold,age/1.53f,1.79f);
                    InkSprite(Film.Sun,focus,c,(age-.11f)/1.11f,2.84f,1.47f);
                    break;
                case Spell.Focus:
                    InkSprite(Film.Orbit,focus,c,age/1.67f,2.61f,2.61f,1,-age*2.82f);
                    break;
                case Spell.Haste: case Spell.Hunt:
                    InkFloor(s.magic==Spell.Hunt?Film.Roots:Film.Ripple,p,c,age/1.29f,1.79f);
                    InkSprite(s.magic==Spell.Hunt?Film.Seed:Film.Fountain,focus,c,age/1.56f,1.93f,2.91f);
                    break;
                case Spell.Fury: case Spell.Frenzy:
                    InkSprite(s.magic==Spell.Fury?Film.Corona:Film.Horns,focus,c,age/1.49f,3.1f,3.1f,1,s.magic==Spell.Fury?-age*4:0);
                    break;
                case Spell.Prayer:
                    InkSprite(Film.Cross,focus+up*.48f,c,age/1.83f,2.74f,2.74f);
                    InkSprite(Film.Stars,focus,c,(age-.19f)/1.61f,3.63f,3.63f,.51f,age*.34f);
                    break;
                case Spell.Veil: case Spell.Ambush:
                    bool mist=s.magic==Spell.Veil;
                    InkSprite(mist?Film.Plume:Film.Crosscut,focus+windV*(age*.51f),c,age/1.54f,3.17f,3.09f,mist?.47f:1);
                    InkFloor(mist?Film.Ripple:Film.Vortex,p,c,(age-.16f)/1.51f,1.57f);
                    break;
            }
        }
    }
}
