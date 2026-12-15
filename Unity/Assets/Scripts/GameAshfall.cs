using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    // Ashfall plays on a temporary stage in the menu. It never enters a world,
    // advances a quest or writes a save. Only the renderer and SFX mixer are shared.
    public partial class Game
    {
        const float FilmLength=54;
        sealed class Ashfall
        {
            internal Transform stage,field,ridge,sky;
            internal RatMaze.Passage maze;
            internal AshDragon dragon;
            internal Character knight;
            internal MotionActor motion;
            internal ICloth cloth;
            internal readonly List<Renderer> cape=new List<Renderer>();
            internal readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
            internal Light sun,edge,magic,breath;
            internal AudioSource score;
            internal Material clouds,lens;
            internal RenderTexture print;
            internal IEnumerator setup;
            internal Vector3 lead,hand;
            internal float t=-.01f,controls,skip,step,previous=-1;
            internal int set=-1,loaded,glyphCount;
            internal bool running,leaving;
            internal bool editorOn,heroOn,plain,glyph,weather,water;
            internal float fov,near,far,exposure,bloom,shadow;
            internal int lod;
            internal Vector3 camera;
            internal Quaternion rotation;
            internal Random.State seed;
        }
        Ashfall film;

        // ?cine=ashfall uses the same fixed-step WebGL frame bridge as the other
        // cinematics. Read after GUI for the graded image, matte and end title.
        IEnumerator CaptureAshfall()
        {
            int previous=Time.captureFramerate;
            Time.captureFramerate=Mathf.Clamp(Mathf.RoundToInt(CineFps()),15,60);
            cineFrame=0;
            StartFilm();
            var wait=new WaitForEndOfFrame();
            Texture2D buffer=null;
            try
            {
                while(film!=null)
                {
                    yield return wait;
                    if(film==null || !film.running || film.t<0) continue;
                    if(!buffer || buffer.width!=Screen.width || buffer.height!=Screen.height)
                    {
                        if(buffer) Destroy(buffer);
                        buffer=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
                    }
                    var rt=RenderTexture.active;
                    RenderTexture.active=null;
                    try {buffer.ReadPixels(new Rect(0,0,buffer.width,buffer.height),0,0,false);}
                    finally {RenderTexture.active=rt;}
                    var jpg=buffer.EncodeToJPG(94);
                    CineFrame(jpg,jpg.Length,cineFrame++);
                }
            }
            finally
            {
                if(buffer) Destroy(buffer);
                Time.captureFramerate=previous;
                if(film!=null) EndFilm();
                cineName=null;
            }
            CineDone(cineFrame);
        }

        void StartFilm()
        {
            if(film!=null || world || !inMenu || lan!=null || loadBusy) return;
            var f=film=new Ashfall{
                stage=new GameObject("Ashfall").transform,
                editorOn=editorRoot.activeSelf,heroOn=hero.go.activeSelf,
                plain=ascii.plain,glyph=ascii.surfaceGlyphs,weather=ascii.weather,water=ascii.waterOn,
                fov=sceneCam.fieldOfView,near=sceneCam.nearClipPlane,far=sceneCam.farClipPlane,
                camera=sceneCam.transform.position,rotation=sceneCam.transform.rotation,
                exposure=ascii.exposure,bloom=ascii.bloom,shadow=shadowBase,lod=GlyphLayer.actorLod,seed=Random.state,glyphCount=GlyphLayer.count
            };
            taps.Clear();
            f.setup=PrepareFilm(f);
        }

        IEnumerator PrepareFilm(Ashfall f)
        {
            yield return null;
            Random.InitState(14878);
            editorRoot.SetActive(false);hero.go.SetActive(false);
            ascii.SetEnabled(false);magicFx?.Hide();
            Sky.Neutral();
            Shader.SetGlobalFloat("_VisOn",0);
            Shader.SetGlobalFloat("_AsciiDayK",1);
            Shader.SetGlobalFloat("_AsciiLod",1);
            GlyphLayer.SetActorLod(0);
            f.score=f.stage.gameObject.AddComponent<AudioSource>();
            f.score.playOnAwake=false;f.score.spatialBlend=0;
            f.score.ignoreListenerVolume=true;f.score.volume=setMusic*.01f;
            f.score.clip=Resources.Load<AudioClip>("Ashfall");
            if(f.score.clip!=null) f.score.clip.LoadAudioData();
            f.lens=new Material(Resources.Load<Shader>("Shaders/AshLens"));
            f.clouds=new Material(Resources.Load<Shader>("Shaders/AshSky"));
            f.sky=MeshGen.Obj(MeshGen.Box(142,142,142),f.clouds,f.stage,Vector3.zero,Quaternion.identity,false,"Sky").transform;
            f.sky.gameObject.layer=GlyphLayer.LAYER;
            f.sun=DirLight("Amber",f.stage,Color.white,1,true);
            f.edge=DirLight("Edge",f.stage,Mats.Hex(0x86bdff),.47f,false);
            f.edge.transform.rotation=Quaternion.Euler(23,157,0);
            Light Glow(string name,float range)
            {
                var l=FilmChild(f.stage,name).gameObject.AddComponent<Light>();
                l.type=LightType.Point;l.range=range;l.intensity=0;return l;
            }
            f.magic=Glow("Glyph light",7);f.breath=Glow("Embers",11);
            f.loaded=1;yield return null;
            f.knight=Character.Build(new CharConfig{height=182,shadow=true},actorMats,"Wanderer");
            f.knight.go.transform.SetParent(f.stage,false);
            f.knight.glyphs=GlyphLayer.Build(f.knight.go,trackPairs:false,cacheScenery:false);
            f.motion=new MotionActor(f.knight){playerControlled=true,useMM=false};
            if(f.knight.skirt!=null)
            {
                f.cloth=f.knight.capeRest!=null?(ICloth)new CapeSim(f.knight):new Cloak(f.knight);
                f.cape.Add(f.knight.skirt.GetComponent<Renderer>());
                foreach(var r in f.knight.glyphs)
                    if(r.sharedMaterial.HasProperty("_GlyphCloth") && r.sharedMaterial.GetFloat("_GlyphCloth")==1) f.cape.Add(r);
            }
            f.loaded=2;yield return null;
            f.field=Field.Build(mats).root.transform;
            f.field.SetParent(f.stage,false);
            GlyphLayer.Build(f.field.gameObject,trackPairs:false,cacheScenery:false);
            f.loaded=3;yield return null;
            f.maze=new RatMaze.Passage(f.stage,mats);
            f.loaded=4;yield return null;
            f.ridge=FilmRidge(f.stage);
            f.loaded=5;yield return null;
            f.dragon=new AshDragon(f.stage,actorMats);
            f.loaded=6;yield return null;
            if(magicFx==null) magicFx=new SpellMesh(Resources.Load<Shader>("Shaders/SpellSurface"));
            ascii.surfaceGlyphs=true;ascii.plain=false;ascii.weather=false;ascii.waterOn=false;
            ascii.shiftX=0;ascii.bloom=.42f;
            sceneCam.farClipPlane=135;sceneCam.nearClipPlane=.044f;
            SetShadowDistance(26);
            ascii.SetEnabled(true);
            // Warm up glyph sampling, animation, lighting and shaders behind black.
            for(int i=0;i<8;i++) { StageFrame(f,0,1f/30);yield return null; }
            if(!Cine && f.score.clip!=null) f.score.Play();
            f.running=true;
        }

        void EndFilm()
        {
            var f=film;if(f==null) return;
            film=null;
            if(f.score) f.score.Stop();
            sfx?.Silence();sfx?.Charge(false);
            magicFx?.Hide();
            f.stage.gameObject.SetActive(false);Destroy(f.stage.gameObject);
            if(f.lens) Destroy(f.lens);
            if(f.clouds) Destroy(f.clouds);
            if(f.print) { f.print.Release();Destroy(f.print); }
            ascii.SetEnabled(false);ascii.surfaceGlyphs=f.glyph;ascii.plain=f.plain;
            ascii.weather=f.weather;ascii.waterOn=f.water;ascii.exposure=f.exposure;ascii.bloom=f.bloom;
            sceneCam.fieldOfView=f.fov;sceneCam.nearClipPlane=f.near;sceneCam.farClipPlane=f.far;
            sceneCam.transform.SetPositionAndRotation(f.camera,f.rotation);
            GlyphLayer.SetActorLod(f.lod);SetShadowDistance(f.shadow);
            editorRoot.SetActive(f.editorOn);hero.go.SetActive(f.heroOn);
            ApplyEditorAmbient();
            Shader.SetGlobalVector("_AsciiWind",Vector4.zero);
            Shader.SetGlobalVector("_AsciiWindOff",Vector4.zero);
            Shader.SetGlobalVector("_AsciiHeroVel",Vector4.zero);
            GlyphLayer.count=f.glyphCount;Random.state=f.seed;
            taps.Clear();foreach(var p in InputHub.active.Values) p.owner="ignored";
            StartCoroutine(UnloadFilm());
        }

        IEnumerator UnloadFilm()
        {
            yield return null;
            // Delayed Unity destruction has completed. Release the per-actor
            // LOD references as well as textures and meshes owned by this stage.
            GlyphLayer.SetActorLod(GlyphLayer.actorLod);
            yield return Resources.UnloadUnusedAssets();
        }

        Rect FilmSkip()=>new Rect(safe.xMax-125*k,safe.y+10*k,115*k,33*k);
        void FilmUpdate()
        {
            var f=film;
            try
            {
                float dt=Mathf.Min(.1f,Time.unscaledDeltaTime);
                if(InputHub.Key("Back")) f.leaving=true;
                foreach(var tap in InputHub.ended)
                {
                    if(Cine || tap.cancelled || tap.owner=="ignored") continue;
                    if(f.controls>0 && FilmSkip().Contains(tap.pos)) f.leaving=true;
                    f.controls=2.6f;
                }
                f.controls=Mathf.Max(0,f.controls-dt);
                if(f.leaving)
                {
                    f.skip+=dt/.34f;
                    if(!f.running || f.skip>=1) {EndFilm();return;}
                    f.score.volume=(1-f.skip)*setMusic*.01f;
                }
                if(!f.running) { f.setup.MoveNext();return; }
                float last=f.t;
                // Audio samples carry the edit through dropped frames. Keep the
                // clock independent of gameplay time scale and muted devices.
                float t=f.score.isPlaying && f.score.clip!=null?
                    (float)f.score.timeSamples/f.score.clip.frequency:last+dt;
                if(Cine) t=(float)cineFrame/Time.captureFramerate;
                t=Mathf.Max(last,t);
                if(t>=FilmLength) {EndFilm();return;}
                f.t=t;
                StageFrame(f,t,Cine?1f/Time.captureFramerate:Mathf.Clamp(t-last,.001f,.1f));
                if(!Cine) FilmSound(f,last,t,dt);
            }
            catch(System.Exception e) {Debug.LogException(e);EndFilm();}
        }

        void FilmSound(Ashfall f,float last,float t,float dt)
        {
            if(sfx==null) return;
            if(f.set==0)
            {
                sfx.Bed("amb_birds",.29f*(1-Smooth(7,8.7f,t)));
                sfx.Bed("amb_wind",.13f);
            }
            else if(f.set==1) sfx.Bed("amb_eerie",.24f);
            else { sfx.Bed("amb_wind",.23f);sfx.Bed("amb_fire",.36f*Smooth(39,40,t)*(1-Smooth(43,45,t))); }
            sfx.Update(dt);
            void Cue(float at,string sound,float vol,float pitch=1)
            { if(last<at && t>=at) sfx.Play(sound,vol,pitch,0); }
            Cue(5.1f,"cloth",.29f);Cue(8.81f,"plates",.53f);
            Cue(12.4f,"drip",.7f,.79f);Cue(13.45f,"thunder",.44f,.67f);
            Cue(16.27f,"plates",.34f);Cue(18.14f,"cloth",.36f);
            Cue(20.96f,"spellChargeArc",.33f);Cue(21.54f,"spellGravity",.87f);
            Cue(23.95f,"spellChargeFire",.43f);Cue(24.68f,"swing",.58f);Cue(24.75f,"spellFire",.93f);
            Cue(27.54f,"spellWind",.49f,.65f);Cue(30.57f,"cloth",.5f,.72f);
            Cue(34.4f,"thunder",.77f,.72f);Cue(37.34f,"plates",.37f,.74f);
            Cue(40.03f,"spellFire",.73f,.7f);Cue(41.2f,"spellTime",.87f);
            Cue(43.4f,"spellTempest",.86f);Cue(45.46f,"spellStar",.83f);Cue(46.43f,"thunder",.56f);
            if(t>48) sfx.Bed("amb_birds",.14f*(1-Smooth(50,53,t)));
            if(t<11 || t>=15.5f && t<18.5f)
            {
                f.step-=f.motion.Velocity.magnitude*dt;
                if(f.step<0) {f.step=f.set==0?.71f:1.04f;sfx.Play(f.set==0?"step_grass":"step_stone",.27f,1,.045f);}
            }
        }

        void FilmGUI(float w,float h)
        {
            var f=film;
            var full=new Rect(0,0,w,h);
            RenderTexture.active=null;
            Fill(full,Color.black);
            if(!f.running || !ascii.final)
            {
                GearLabel(new Rect(0,h*.5f-25*k,w,30*k),"П  Е  П  Е  Л",16,Brass);
                Fill(new Rect(w*.5f-76*k,h*.5f+22*k,152*k,1.1f*k),Rule);
                Fill(new Rect(w*.5f-76*k,h*.5f+22*k,152*k*f.loaded/6f,1.1f*k),Brass);
            }
            else
            {
                var frame=ascii.final;
                if(!f.print || f.print.width!=frame.width || f.print.height!=frame.height)
                {
                    if(f.print) {f.print.Release();Destroy(f.print);}
                    f.print=new RenderTexture(frame.width,frame.height,0,RenderTextureFormat.ARGB32);
                }
                Graphics.Blit(frame,f.print,f.lens);
                RenderTexture.active=null;
                GUI.DrawTexture(full,f.print,ScaleMode.StretchToFill,false);
                float bars=Mathf.Max(h*.025f,(h-w/2.29f)*.5f);
                Fill(new Rect(0,0,w,bars),Color.black);Fill(new Rect(0,h-bars,w,bars),Color.black);
                float t=f.t;
                if(t>48.3f)
                {
                    float a=Smooth(48.3f,49.6f,t)*(1-Smooth(52.55f,53.87f,t))*(1-f.skip);
                    float size=33+2.7f*Smooth(48,54,t);
                    GearLabel(new Rect(0,h*.47f-28*k,w,56*k),"A S C I I    H E R O",size,Opacity(Paper,a));
                    float line=96*k*Smooth(48.71f,50.43f,t);
                    Fill(new Rect(w*.5f-line,h*.47f+29*k,2*line,k),Opacity(Brass,a*.7f));
                    GearLabel(new Rect(0,h*.47f+38*k,w,28*k),"П  Е  П  Е  Л",13,Opacity(Brass,a*Smooth(49.18f,50.44f,t)));
                    GearLabel(new Rect(0,h*.78f,w,18*k),"Demon Dragon Full Texture  ·  endlessvoidmc  ·  Sketchfab  ·  CC BY 4.0",10,Opacity(Paper,.8f*a*Smooth(49.28f,50.32f,t)));
                    GearLabel(new Rect(0,h*.78f+17*k,w,16*k),"skfb.ly/oEsp8   ·   адаптация для ASCII Hero   ·   creativecommons.org/licenses/by/4.0",9,Opacity(Brass,a*Smooth(49.28f,50.32f,t)));
                }
            }
            if(f.controls>0 && !f.leaving)
            {
                var r=FilmSkip();Fill(r,Ink);Frame(r,Rule);GearLabel(r,"Пропустить  »",12,Paper);
            }
        }
    }
}
