// The story's weather in the game (Weather.cs holds the rules): it drives the sky, lays its state out for the shaders,
// keeps the trail trodden into the snow, and answers the feet - a splash and rings in a puddle, a kick of snow and
// sinking into a drift (slower in deep snow), sliding on ice.
using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        readonly Weather wxMain = new Weather(), wxMount = new Weather { mountain = true };
        /// the weather where the hero is: the snowy mountains of the test world have their own
        Weather wx => !story && loc is Mockup mk && mk.kind == "snow" ? wxMount : wxMain;
        // Cache the top envelope of the actual transformed roofs and outdoor props.
        // Generated scenery has game colliders for walking, not physics colliders.
        const float RainCell=.18f;
        readonly Dictionary<Vector2Int,float> canopy=new Dictionary<Vector2Int,float>();
        readonly List<Vector4> spouts=new List<Vector4>();
        readonly List<MeshFilter> catchments=new List<MeshFilter>();
        Location rainArea;
        int nextSurface;
        static Vector2Int CellAt(float x,float z) => new Vector2Int(Mathf.RoundToInt(x/RainCell),Mathf.RoundToInt(z/RainCell));
        void ReadSurface(MeshFilter filter)
        {
            var mesh=filter.sharedMesh;
            if(mesh==null || !mesh.isReadable) return;
            var v=mesh.vertices; var indices=mesh.triangles;
            var matrix=filter.transform.localToWorldMatrix;
            for(int i=0;i<v.Length;i++) v[i]=matrix.MultiplyPoint3x4(v[i]);
            for(int j=0;j<indices.Length;j+=3)
            {
                var a=v[indices[j]];var b=v[indices[j+1]];var c=v[indices[j+2]];
                var u=b-a;var w=c-a;
                float det=u.x*w.z-u.z*w.x;
                if(Mathf.Abs(det)<.00001f) continue;
                var min=Vector3.Min(a,Vector3.Min(b,c)); var max=Vector3.Max(a,Vector3.Max(b,c));
                var lo=CellAt(min.x,min.z);var hi=CellAt(max.x,max.z);
                for(int x=lo.x;x<=hi.x;x++)
                for(int z=lo.y;z<=hi.y;z++)
                {
                    float dx=x*RainCell-a.x,dz=z*RainCell-a.z;
                    float r=(dx*w.z-dz*w.x)/det,s=(dz*u.x-dx*u.z)/det;
                    if(r<0 || s<0 || r+s>1) continue;
                    float y=a.y+u.y*r+w.y*s;
                    var key=new Vector2Int(x,z);
                    if(!canopy.TryGetValue(key,out float old) || y>old) canopy[key]=y;
                }
            }
        }
        static readonly Vector2Int[] outwards={Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down};
        void CollectSpouts()
        {
            foreach(var pair in canopy)
            {
                var k=pair.Key;
                if(((k.x*31+k.y*17)&3)!=0) continue;
                foreach(var dir in outwards)
                {
                    // Follow a descending or flat edge, never the uphill end of a pitched roof.
                    if(!canopy.TryGetValue(k-dir,out float inner) || inner<pair.Value-.025f ||
                        canopy.ContainsKey(k+dir) || canopy.ContainsKey(k+dir*2)) continue;
                    var p=new Vector3((k.x+dir.x*.86f)*RainCell,0,(k.y+dir.y*.86f)*RainCell);
                    float floor=RainFloor(p,out bool water);
                    if(pair.Value-floor>.26f) spouts.Add(new Vector4(p.x,floor,p.z,(water?-1:1)*(pair.Value-floor)));
                    break;
                }
            }
        }
        float RainFloor(Vector3 p,out bool water)
        {
            water=loc.InWaterW(p);
            float y=water?loc.origin.y+loc.WaterY:GroundAt(p);
            if(canopy.TryGetValue(CellAt(p.x,p.z),out float top) && top>y) { water=false;return top; }
            if(water) return y;
            if(openSky && wx.puddle>0) water=wx.SurfaceAt(p,0,out _)==1;
            return y;
        }
        void IndexRain()
        {
            if(rainArea!=loc)
            {
                rainArea=loc;canopy.Clear();spouts.Clear();nextSurface=0;
                loc.root.GetComponentsInChildren<MeshFilter>(true,catchments);
                catchments.RemoveAll(f=>{
                    if(f.gameObject.layer==GlyphLayer.LAYER) return true;
                    string n=f.gameObject.name;
                    return !(n=="table" || n=="bar" || n=="bench_seat" || n=="Bridge railing" ||
                        n.EndsWith("_ROOF") || n.StartsWith("house3_") || n.StartsWith("house4_") ||
                        n.StartsWith("crate_") || n.StartsWith("barrel_") || n.StartsWith("bench_") ||
                        n.StartsWith("bridge_") || n.StartsWith("cart_") || n.StartsWith("watchtower_"));
                });
            }
            if(nextSurface>=catchments.Count) return;
            int end=Mathf.Min(nextSurface+4,catchments.Count);
            for(;nextSurface<end;nextSurface++) if(catchments[nextSurface]) ReadSurface(catchments[nextSurface]);
            if(nextSurface==catchments.Count)
            {
                CollectSpouts();
                catchments.Clear();
                nextSurface=0;
            }
        }

        // One dynamic UV channel for the entire shower. Each drop keeps its impact
        // point until the end of its splash, even if the camera turns or zooms.
        readonly System.Random rainRandom=new System.Random(257);
        readonly List<Vector4> rainTargets=new List<Vector4>();
        readonly float[] renewal=new float[GlyphLayer.RainCount];
        readonly List<Vector4> closeSpouts=new List<Vector4>();
        Mesh rainMesh;
        float nextUpload,nextSpouts;
        Vector3 lastRainCentre;
        bool openSky;
        void SetTarget(int start,int count,Vector4 point)
        {
            for(int j=start;j<start+count;j++) rainTargets[j]=point;
        }
        void Precipitation()
        {
            bool visible=skyS.Rain+skyS.Snow>.01f;
            if(visible && !precipGo)
            {
                precipGo=GlyphLayer.MakePrecip(GlyphLayer.RainCount);
                if(!precipGo) return;
                rainTargets.Clear();
                rainMesh=precipGo.GetComponent<MeshFilter>().sharedMesh;
                rainMesh.MarkDynamic();
                rainTargets.AddRange(new Vector4[rainMesh.vertexCount]);
            }
            if(!precipGo) return;
            if(precipGo.activeSelf!=visible) precipGo.SetActive(visible);
            if(!visible) return;
            Shader.SetGlobalVector("_AsciiPrecipW",new Vector4(skyS.Rain,skyS.Snow,skyS.DayK,wx.storm));
            if(skyS.Rain<skyS.Snow) return;
            float now=Time.time;
            bool reset=loc!=rainArea || (camTgt-lastRainCentre).sqrMagnitude>100 || now-nextUpload>1;
            if(!reset && now<nextUpload) return;
            nextUpload=now+.06f; lastRainCentre=camTgt;
            IndexRain();
            for(int i=0;i<renewal.Length;i++)
            {
                if(!reset && now<renewal[i]) continue;
                float birth=reset ? now-(float)rainRandom.NextDouble()*1.60f : now;
                renewal[i]=birth+1.6f;
                var p=camTgt+new Vector3((float)rainRandom.NextDouble()-.5f,0,(float)rainRandom.NextDouble()-.5f)*precipS;
                float y=RainFloor(p,out bool water);
                // Signed birth time (offset so it never crosses zero) distinguishes water.
                SetTarget(i*12,12,new Vector4(p.x,y,p.z,(birth+4)*(water?-1:1)));
            }
            if(reset || now>=nextSpouts)
            {
                nextSpouts=now+.45f; closeSpouts.Clear();
                foreach(var p in spouts)
                {
                    float dx=p.x-camTgt.x,dz=p.z-camTgt.z;
                    if(dx*dx+dz*dz<precipS*precipS*.32f) closeSpouts.Add(p);
                }
                for(int i=0;i<GlyphLayer.Drains;i++)
                {
                    int index=i*Mathf.Max(GlyphLayer.Drains,closeSpouts.Count)/GlyphLayer.Drains;
                    SetTarget(GlyphLayer.RainCount*12+i*GlyphLayer.StreamQuads*4,GlyphLayer.StreamQuads*4,
                        index<closeSpouts.Count?closeSpouts[index]:Vector4.zero);
                }
            }
            rainMesh.SetUVs(2,rainTargets);
        }
        float precipS = 24, lakeIce;

        /// each frame of the story (outside: under the sky; in a cave or an inn the weather goes on outside)
        void StoryWeather(float dt, bool outside) { WeatherFrame(dt, outside); }
        /// each frame in a world with a sky (the story's or the test world's)
        void WeatherFrame(float dt, bool outside)
        {
            var w = wx;
            bool exposed=outside && !(rainArea==loc && canopy.TryGetValue(CellAt(pos.x,pos.z),out float roof) && roof>pos.y+1.6f);
            wxMain.Update(dt, skyS.season, skyS.tod, exposed && w == wxMain);
            if (!story) wxMount.Update(dt, skyS.season, skyS.tod, exposed && w == wxMount);
            skyS.precip = w.Falling; skyS.level = Mathf.Max(0, w.level); skyS.fallSet = w.snowFalls ? 1 : 0;
            skyS.wetSet = w.wet; skyS.coverSet = Mathf.Clamp01(w.white * 0.9f);
            openSky=outside;
            skyS.thunderstorm=w.Thunderstorm;
            skyS.Update(dt);
            if(wxRoot && wxRoot.activeSelf!=outside) wxRoot.SetActive(outside);
            // the lakes: in winter the ice creeps in from the shores over three minutes, by spring it thaws
            bool winter = skyS.season == 3;
            lakeIce = Mathf.MoveTowards(lakeIce, winter ? 1 : 0, dt / (winter ? 180f : skyS.IsDay ? 240f : 1e9f));
            if (!story) foreach (var l in outdoor) l.iceK = l is Mockup m && m.kind == "snow" ? 1 : lakeIce;
            if (!outside)
            {
                Sky.Neutral();
                if(precipGo && precipGo.activeSelf) precipGo.SetActive(false);
                if (player != null) { player.slip = 0; player.speedK = 1; }
                return;
            }
            Shader.SetGlobalVector("_WxGround", new Vector4(Weather.Threshold(w.puddle), Weather.Threshold(w.ice), Weather.Threshold(w.snow), w.DriftH));
            Shader.SetGlobalVector("_WxState", new Vector4(w.wet, skyS.Rain, w.white, 0));
            Shader.SetGlobalVector("_WxActor", new Vector4(w.actorWet, w.actorSnow, 0, 0));
            Shader.SetGlobalVector("_WxIce", new Vector4(loc != null ? loc.iceK : 0, Mathf.Clamp01(w.white), 0, 0));
            Shader.SetGlobalVectorArray("_WaterRip", ripples);
            Trail(dt);
            // the hero's footing
            if (player != null)
            {
                float depth; int s = w.SurfaceAt(pos, TrailAt(pos), out depth);
                bool ice = (s == 2 || loc != null && loc.FrozenW(pos)) && w.snow < 0.15f;
                player.slip = Mathf.MoveTowards(player.slip, ice ? 1 : 0, dt * 3);
                player.speedK = depth > 0.25f ? 1 - 0.3f * Mathf.Clamp01((depth - 0.25f) / 0.65f) : 1;
            }
            // Widen the box on a run. The shader traces each streak upwind from its landing.
            if (sceneCam != null)
            {
                float camD = (sceneCam.transform.position - camTgt).magnitude, vh = 2 * camD * Mathf.Tan(sceneCam.fieldOfView * 0.5f * Mathf.Deg2Rad), vw = vh * sceneCam.aspect;
                bool fast = player != null && (player.Velocity.magnitude > 4.5f || dashT < DASH_T);
                float S = Mathf.Clamp(Mathf.Max(vw, vh) * (fast ? 1.45f : 1.2f), 12, 40);
                precipS += (S - precipS) * Mathf.Min(1, dt * 3);

                Vector2 c = new Vector2(camTgt.x, camTgt.z);
                Shader.SetGlobalVector("_PrecipBox", new Vector4(c.x, 0, c.y, precipS));
            }
            Precipitation();
            WxDrops(dt);
        }
        // Raise the background wind in precipitation without clipping the
        // difference between the breeze and the crest of a storm gust.
        float WeatherWind(float target)
        {
            var w = wx;
            float wetWind = w.Falling ? Mathf.Lerp(target, 1f, .23f + .10f * w.level) : target;
            return Mathf.Lerp(wetWind, .64f + .44f * target, w.storm);
        }
        void WeatherOff()
        {
            skyS.ResetStorm(); sfx?.StopThunder();openSky=false;
            if(precipGo) precipGo.SetActive(false);
            if(wxRoot) wxRoot.SetActive(false);
            rainArea=null;catchments.Clear();canopy.Clear();spouts.Clear();
            skyS.fallSet = -1; skyS.wetSet = -1; skyS.coverSet = -1; skyS.precip = false;
            Shader.SetGlobalVector("_WxGround", new Vector4(-1, -1, -1, 0)); Shader.SetGlobalVector("_WxState", Vector4.zero);
            Shader.SetGlobalVector("_WxActor", Vector4.zero); Shader.SetGlobalVector("_WxTrailRect", Vector4.zero); Shader.SetGlobalVector("_WxIce", Vector4.zero);
            if (player != null) { player.slip = 0; player.speedK = 1; }
        }
        /// the world is entered: the lakes as the season has them (frozen in winter)
        void WeatherEnter() { lakeIce = skyS.season == 3 ? 1 : 0; }
        /// a creature's footing (rats slide on the ice and wade through drifts too)
        void FoeFooting(MotionActor a, Vector3 p)
        {
            if (wx.ice <= 0 && wx.snow <= 0) { a.slip = 0; a.speedK = 1; return; }
            float depth; int s = wx.SurfaceAt(p, TrailAt(p), out depth);
            a.slip = s == 2 && wx.snow < 0.15f ? 1 : 0;
            a.speedK = depth > 0.25f ? 1 - 0.3f * Mathf.Clamp01((depth - 0.25f) / 0.65f) : 1;
        }

        // ---- the trail in the snow: a 32 m square of 0.25 m cells round the hero, pressed by the feet, filled again
        // by falling snow ----
        const int TR_N = 128; const float TR_C = 0.25f;
        Texture2D trTex; readonly byte[] trBuf = new byte[TR_N * TR_N]; Vector2 trO; bool trDirty; float trUpT, trFillT;
        float TrailAt(Vector3 p)
        {
            if (trTex == null) return 0;
            int x = Mathf.FloorToInt((p.x - trO.x) / TR_C), y = Mathf.FloorToInt((p.z - trO.y) / TR_C);
            return x < 0 || y < 0 || x >= TR_N || y >= TR_N ? 0 : trBuf[y * TR_N + x] / 255f;
        }
        void TrailStamp(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt((p.x - trO.x) / TR_C), cy = Mathf.FloorToInt((p.z - trO.y) / TR_C), rr = Mathf.CeilToInt(r / TR_C);
            for (int y = cy - rr; y <= cy + rr; y++)
                for (int x = cx - rr; x <= cx + rr; x++)
                {
                    if (x < 0 || y < 0 || x >= TR_N || y >= TR_N) continue;
                    float d = new Vector2(x + 0.5f - cx - 0.5f, y + 0.5f - cy - 0.5f).magnitude * TR_C / r; if (d > 1) continue;
                    byte v = (byte)(255 * Mathf.Clamp01(1.3f - d)); int i = y * TR_N + x;
                    if (trBuf[i] < v) { trBuf[i] = v; trDirty = true; }
                }
        }
        void Trail(float dt)
        {
            if (wx.snow <= 0.002f && wx.white <= 0.01f)
            {
                if (trTex != null && trDirty) { System.Array.Clear(trBuf, 0, trBuf.Length); trTex.SetPixelData(trBuf, 0); trTex.Apply(false); trDirty = false; }
                Shader.SetGlobalVector("_WxTrailRect", Vector4.zero); return;
            }
            if (trTex == null)
            {
                trTex = new Texture2D(TR_N, TR_N, TextureFormat.R8, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "SnowTrail" };
                trO = new Vector2(Mathf.Floor(pos.x / TR_C) * TR_C - TR_N * TR_C / 2, Mathf.Floor(pos.z / TR_C) * TR_C - TR_N * TR_C / 2); trDirty = true;
            }
            // the square follows the hero (moved by whole cells, the trail kept where it lies)
            Vector2 cen = trO + Vector2.one * (TR_N * TR_C / 2);
            if (Mathf.Abs(pos.x - cen.x) > 4 || Mathf.Abs(pos.z - cen.y) > 4)
            {
                var nO = new Vector2(Mathf.Floor(pos.x / TR_C) * TR_C - TR_N * TR_C / 2, Mathf.Floor(pos.z / TR_C) * TR_C - TR_N * TR_C / 2);
                int dx = Mathf.RoundToInt((nO.x - trO.x) / TR_C), dy = Mathf.RoundToInt((nO.y - trO.y) / TR_C);
                var old = (byte[])trBuf.Clone();
                for (int y = 0; y < TR_N; y++) for (int x = 0; x < TR_N; x++) { int ox = x + dx, oy = y + dy; trBuf[y * TR_N + x] = ox < 0 || oy < 0 || ox >= TR_N || oy >= TR_N ? (byte)0 : old[oy * TR_N + ox]; }
                trO = nO; trDirty = true;
            }
            // pressed by the hero's feet (as they touch the ground) and by the creatures walking about
            if (hero != null && player != null)
            {
                var hb = hero.human;
                for (int si = 0; si < 2; si++)
                {
                    var fb = hb.Bone(si == 0 ? "foot.L" : "foot.R");
                    if (fb != null && limbs[3 + si] && player.FootLift(si) < 0.07f) TrailStamp(fb.position, 0.2f);
                }
            }
            var L = loc as StoryLocation;
            foreach (var f in foes) if (f.L == L && !f.Dead && f.ch.go.activeSelf && f.act.Velocity.magnitude > 0.2f) TrailStamp(f.p, 0.26f);
            // falling snow fills it in again (in 2 minutes when light, in half a minute when heavy)
            trFillT -= dt;
            if (trFillT <= 0)
            {
                trFillT = 0.5f;
                if (wx.Snowing)
                {
                    int dec = Mathf.Max(1, Mathf.RoundToInt(255 * 0.5f / (wx.level == 2 ? 30f : wx.level == 1 ? 60f : 120f)));
                    for (int i = 0; i < trBuf.Length; i++) if (trBuf[i] > 0) { trBuf[i] = (byte)Mathf.Max(0, trBuf[i] - dec); trDirty = true; }
                }
            }
            trUpT -= dt;
            if (trDirty && trUpT <= 0) { trTex.SetPixelData(trBuf, 0); trTex.Apply(false); trDirty = false; trUpT = 0.08f; }
            Shader.SetGlobalTexture("_WxTrail", trTex);
            Shader.SetGlobalVector("_WxTrailRect", new Vector4(trO.x, trO.y, 1f / (TR_N * TR_C), 1));
        }

        // ---- splashes from the puddles, snow kicked up by a run ----
        readonly List<Drop> wxDrops = new List<Drop>(), wxFlakes = new List<Drop>(); int wxDi, wxFi; GameObject wxRoot;
        void WxSpray(bool snow, float sp)
        {
            if (wxRoot == null)
            {
                wxRoot = new GameObject("WeatherSpray");
                var wm = new Material(mats["WATER"]) { name = "PuddleSpray" }; wm.color = new Color(0.62f, 0.72f, 0.82f); wm.SetColor("_EmissionColor", new Color(0.16f, 0.2f, 0.26f));
                for (int i = 0; i < 32; i++)
                {
                    var go = MeshGen.Obj(MeshGen.Sphere(0.028f, 6, 4), wm, wxRoot.transform, Vector3.zero, Quaternion.identity, false, "Drop"); GlyphLayer.Build(go); go.SetActive(false); wxDrops.Add(new Drop { go = go });
                    var g2 = MeshGen.Obj(MeshGen.Sphere(0.035f, 6, 4), mats["SNOW"], wxRoot.transform, Vector3.zero, Quaternion.identity, false, "Flake"); GlyphLayer.Build(g2); g2.SetActive(false); wxFlakes.Add(new Drop { go = g2 });
                }
            }
            var hv = player.Velocity; Vector3 fw = hv.sqrMagnitude > 0.01f ? new Vector3(hv.x, 0, hv.z).normalized : new Vector3(Mathf.Sin(player.heading), 0, Mathf.Cos(player.heading)), side = new Vector3(fw.z, 0, -fw.x);
            var list = snow ? wxFlakes : wxDrops; int n = snow ? 5 : 4;
            for (int k = 0; k < n; k++)
            {
                var d = list[snow ? wxFi : wxDi]; if (snow) wxFi = (wxFi + 1) % list.Count; else wxDi = (wxDi + 1) % list.Count;
                float lr = Random.Range(-1f, 1f);
                d.go.transform.position = pos + side * lr * 0.15f + Vector3.up * 0.05f;
                // thrown back, away from the way he runs
                d.v = -fw * Random.Range(0.6f, 1.4f) * (0.5f + 0.15f * sp) + side * lr * Random.Range(0.3f, 0.9f) + Vector3.up * Random.Range(snow ? 1.0f : 1.4f, snow ? 2.0f : 2.6f);
                d.go.SetActive(true);
            }
            if (!snow) { ripples[rippleIx] = new Vector4(pos.x, pos.z, tNow, 1.2f); rippleIx = (rippleIx + 1) % ripples.Length; }
        }
        void WxDrops(float dt)
        {
            for(int i=0;i<2;i++)
            {
                var l=i==0?wxDrops:wxFlakes;
                foreach (var d in l)
                {
                    if (!d.go.activeSelf) continue;
                    d.v.y -= (l == wxFlakes ? 6f : 9.8f) * dt; var q = d.go.transform.position + d.v * dt; d.go.transform.position = q;
                    if (q.y < GroundAt(q)-.02f) d.go.SetActive(false);
                }
            }
        }
        /// what the feet step on out on the meadow
        string WeatherSurface()
        {
            float depth; var w = wx; int s = w.SurfaceAt(pos, TrailAt(pos), out depth);
            if (loc != null && loc.FrozenW(pos)) return w.snow > 0.15f ? "snow" : "stone";
            return s == 1 ? "puddle" : s == 2 ? "stone" : s == 3 ? "snow" : "grass";
        }

        // ---- the developer's sky buttons in the story: they move the clock, start and stop the weather ----
        void StorySetSeason(int i)
        {
            int s0 = (1 + GameDay / Sky.SEASON_DAYS) % 4; int ds = (i - s0 + 4) % 4;
            gameClock += ds * Sky.SEASON_DAYS * Sky.DAY_S;
        }
        void StorySetTod(int i)
        {
            float[] key = { 0.12f, 0.35f, 0.62f, 0.85f }; float lf = Sky.LIGHT_S / Sky.DAY_S, kp = key[Mathf.Clamp(i, 0, 3)];
            float ph = kp < 0.667f ? kp / 0.667f * lf : lf + (kp - 0.667f) / 0.333f * (1 - lf);
            float day = Mathf.Floor(gameClock / Sky.DAY_S); float t = (day + ph) * Sky.DAY_S; if (t < gameClock) t += Sky.DAY_S;
            gameClock = t;
        }
        void WeatherDevRow(float x1, ref float y, float bw, float bh, float gap)
        {
            bool winter=wx.mountain || skyS.season==3;
            if(Button(new Rect(x1-4*(bw+gap)+gap,y,bw,bh),winter?"Метель":"Гроза",wx.stormy))
                wx.Start(2,600,!wx.stormy);
            if (Button(new Rect(x1 - 3 * (bw + gap) + gap, y, bw, bh), "Накопить", false))
            {   // what lies after a long fall, at once (to look at it without waiting)
                if (wx.snowFalls || skyS.season == 3) { wx.snow = 0.4f; wx.white = 1; } else { wx.puddle = 0.4f; wx.wet = 1; }
            }
            if (Button(new Rect(x1 - 2 * (bw + gap) + gap, y, bw, bh), "Сухо", false)) { wx.ClearGround(); }
            if (Button(new Rect(x1 - 1 * (bw + gap) + gap, y, bw, bh), wx.auto ? "[x] Само" : "[ ] Само", wx.auto)) wx.auto = !wx.auto;
            y += bh + gap;
        }
    }
}
