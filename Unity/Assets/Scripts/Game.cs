// Game bootstrap: character editor + tavern, cameras, lights, IMGUI interface, touch controls.
// Nothing has to be set up in the scene: the game creates itself after any scene loads.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AsciiHero
{
    public partial class Game : MonoBehaviour
    {
        public const string VERSION = "0.1.120";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            LogHub.Install();
            if (FindAny<Game>() != null) return;
            // the default scene's camera and light are not used
            foreach (var c in FindAll<Camera>()) c.gameObject.SetActive(false);
            foreach (var l in FindAll<Light>()) l.gameObject.SetActive(false);
            new GameObject("AsciiHero").AddComponent<Game>();
        }
        static T FindAny<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindAnyObjectByType<T>();
#else
            return Object.FindObjectOfType<T>();
#endif
        }
        static T[] FindAll<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<T>();
#endif
        }

        // ---------- state ----------
        CharConfig cfg = new CharConfig { sex = 'm', height = 180, build = 1, armor = "plate", weapon = "sword" };
        Camera display, sceneCam; AsciiRenderer ascii;
        Mats mats, actorMats;
        Character hero; MotionActor player;
        bool world; Tavern tavern; Field field; Cave cave; Forest forest; Location loc; readonly List<Location> outdoor = new List<Location>(); readonly List<Mockup> mockups = new List<Mockup>(); Rect lastView = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); Location waterSeen; readonly Plane[] mirPlanes = new Plane[6];
        float roofFade, roofFadeSet = -1; List<Renderer> roofRs; MaterialPropertyBlock roofMpb; float doorCd; Light moonLight; Character bartenderChar; MotionActor bartender;
        // integrity instead of a health bar: five limbs (head, armL, armR, legL, legR), each worth 20 %
        readonly Vector4[] pushPts = new Vector4[4]; static readonly Vector4 FAR = new Vector4(9999, 0, 9999, 0);
        readonly BodyIntegrity integrity = new BodyIntegrity();
        int hp => integrity.Health;
        bool[] limbs => integrity.Present;
        int[] limbHp => integrity.Strength;
        bool[] limbBroken => integrity.Broken;
        float respawnT; Vector3 heroTrail;
        void HpFromLimbs() => integrity.Recalculate();
        int LimbCount() => integrity.Count();
        GameObject editorRoot, worldLightsRoot; Light key, rim, fill, heroLight;
        GameObject floor;
        bool rebuildPending; GUIStyle sLimb;
        /// what lies in the backpack (Yorick is not a thing: he has his own cloud)
        readonly List<string> bagTmp = new List<string>();
        List<string> BagItems() { bagTmp.Clear(); foreach (var x in inventory) if (!string.IsNullOrEmpty(x) && x != "Череп Ёрика") bagTmp.Add(x); return bagTmp; }
        // body customisation UI
        Rect bodyList; readonly List<Rect> bodyTracks = new List<Rect>(); readonly List<int> bodyTrackIx = new List<int>(); Rect bodyTrackHit;
        float bodyScroll, bodyScrollMax, bodyBuiltAt; bool bodyDirty, setDev, presetOpen; int presetIx = 2; readonly string[] devText = new string[64]; readonly string[] devShown = new string[64];
        readonly List<Rect> bodyFields = new List<Rect>(); TouchScreenKeyboard kb; int kbIx = -1;
        bool InField(Vector2 p) { foreach (var r in bodyFields) if (r.Contains(p)) return true; return false; }
        void OpenKeyboard(int ix)
        {
            if (!TouchScreenKeyboard.isSupported) { ShowToast("Ввод чисел работает на телефоне (экранная клавиатура)"); return; }
            float raw = ix == 0 ? cfg.height : cfg.body[ix];
            kb = TouchScreenKeyboard.Open(raw.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), TouchScreenKeyboardType.NumbersAndPunctuation, false, false, false, false, Body.ALL[ix].label);
            kbIx = ix;
        }
        void KeyboardUpdate()
        {
            if (kb == null) return;
            if (kb.status == TouchScreenKeyboard.Status.Done)
            {
                float fv;
                if (kbIx >= 0 && float.TryParse((kb.text ?? "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fv))
                    SetBodyValue(kbIx, Mathf.Clamp(fv, Body.DevMin(kbIx), Body.DevMax(kbIx)));
                kb = null;
            }
            else if (kb.status == TouchScreenKeyboard.Status.Canceled || kb.status == TouchScreenKeyboard.Status.LostFocus) kb = null;
        }
        void SetBodyValue(int ix, float val)
        {
            if (ix == 0) { SetHeight(val); return; }
            if (cfg.body == null) ResetBody();
            if (cfg.body[ix] == val) return;
            cfg.body[ix] = val; bodyDirty = true; presetIx = -1;
        }
        /// the number shown next to a slider: the size it stands for (cm on the built body) or the value itself
        string BodyText(int ix, out float shown)
        {
            var bp = Body.ALL[ix]; float v = ix == 0 ? cfg.height : cfg.body[ix];
            if (bp.factor && hero != null && hero.meas != null && hero.built != null && hero.built[ix] != 0)
            {
                float s = cfg.height / 100f / Mathf.Max(0.5f, hero.baseHeight), sc = bp.girth ? 1 + (s - 1) * 0.45f : s;
                shown = hero.meas[ix] * (v / hero.built[ix]) * sc * 100f;
                return shown.ToString("0.#") + " см";
            }
            shown = v; return (bp.unit == "°" && v > 0 ? "+" : "") + v.ToString("0.#") + " " + bp.unit;
        }
        bool useAnimator; RuntimeAnimatorController locoCtrl;
        int animMode;   // 0 = phase-matched loops (default), 1 = motion matching, 2 = Animator Controller
        static readonly string[] ANIM_NAME = { "АНИМ: ПЛАВНАЯ", "АНИМ: MM", "АНИМ: ANIMATOR" };   // Animator Controller mode (Tools -> Patch Project Locomotion)
        float tNow;

        // editor camera (web coordinates; mirrored on X when applied)
        struct OrbitCam { public float yaw, pitch, dist, ty; }
        static readonly OrbitCam CAM0 = new OrbitCam { yaw = 0.5f, pitch = 0.1f, dist = 3.7f, ty = 0.95f };
        OrbitCam cam = CAM0;
        bool autoRotate = true, interacting; float vel, lastInteract, lastTap = -1;
        float pinchD0, pinchDist0, pinchMy0, pinchTy0; bool pinching;
        readonly List<Pointer> camPtrs = new List<Pointer>();

        // The game camera holds its height above the terrain. Motion changes only the lens.
        const float GLYPH_FAR = 14f;      // (m from the camera: farther scenery gets fewer, larger characters - see AsciiGlyph)
        const float ISO_LOD = 2.5f / 1.5f;
        const float WorldViewDistance = 7.6f * ISO_LOD;
        const float WorldZoomResponse = 1.5f;
        const float IdleViewAngle = 30f, WalkViewAngle = 35f, RunViewAngle = 40f;
        static readonly Vector3 WorldViewOffset = new Vector3(0,Mathf.Sin(.96f),Mathf.Cos(.96f))*WorldViewDistance;
        float worldViewAngle = IdleViewAngle;
        Vector3 pos, camTgt; bool lockOn; float labelT; string animLabel = "idle";
        // Touch controls use a fixed movement stick and a separate combat area.
        const float AIM_R = 5f, GuardHoldTime = .23f, DoubleTapTime = .38f, SwipeDistanceCm = .53f;
        float lastLeftTapT = -9;
        bool stickDashArmed;
        bool invOpen, menuFromWorld; int saveMode;          // saves page: 0 both, 1 save, 2 load
        readonly List<string> inventory = new List<string>();
        readonly string[] saveInfo = new string[SAVE_SLOTS]; readonly bool[] saveHas = new bool[SAVE_SLOTS]; bool saveInfoDirty = true; const int SAVE_SLOTS = 3;
        // the lake: rings from the hero's steps (x, z, birth time, strength)
        readonly Vector4[] ripples = new Vector4[8]; int rippleIx; float rippleT;
        GUIStyle sDoll;
        float invT, heroSink;
        // the shadow pocket (the hero's menu): time since it opened, how far it has blown apart closing (-1 = open), the
        // window shown (0 the hero's state, 1 the backpack); the interface's opacity while it appears
        float pocketT, pocketClose = -1; float uiAlpha = 1;      // time the backpack has been open; how deep the hero stands in the lake
        // the backpack shows a projection of the hero: a still copy of him in a "studio" far outside the world, filmed by
        // its own camera through its own ASCII renderer
        static readonly Vector3 STUDIO = new Vector3(600, 0, 600);
        GameObject studio; Camera projCam; AsciiRenderer projAscii; Character projHero; MotionActor projActor; string projSig; float projDist = 4;

        // UI
        float k = 1; Rect safe; int tab; string toast; float toastT;
        readonly List<Rect> uiRects = new List<Rect>(); List<Rect> uiRectsPrev = new List<Rect>();
        readonly List<Vector2> taps = new List<Vector2>(), consoleTaps = new List<Vector2>(); Rect consoleRect;
        Rect sliderRect; Vector2 stick; int stickId = int.MinValue;
        Texture2D texWhite, texDisc, texRing; GUIStyle sBig, sRight, sRightSmall, sTitle, sSmall, sBtn, sBtnOn, sMono, sName, sDesc, sBadge, sToast;
        Font mono; float fpsAcc; int fpsN; string fpsText = "";

        static readonly string[] SEX = { "m", "f" }; static readonly string[] SEXNAME = { "Мужчина", "Женщина" };
        static readonly Dictionary<string, string> ICON = new Dictionary<string, string> {
            { "cloth", " _ _ \n/| |\\\n |_| \n | | " }, { "leather", " ___ \n/|#|\\\n |=| \n | | " },
            { "chain", " ooo \n/o8o\\\n o8o \n | | " }, { "plate", " [=] \n/[#]\\\n [#] \n || " },
            { "robe", "  ^  \n /o\\ \n/   \\\n/___\\" },
            { "none", "     \n  o  \n /|\\ \n  ^  " }, { "sword", "  |  \n  |  \n -+- \n  o  " },
            { "shield", " /-\\ \n |+|-\n \\_/|\n    o" }, { "axe", " <|  \n  |  \n  |  \n  |  " },
            { "spear", "  ^  \n  |  \n  |  \n  |  " }, { "staff", "  @  \n  Y  \n  |  \n  |  " } };

        // ---------- setup ----------
        // ---------- loading (one step per frame, so the loading screen and the log stay visible) ----------
        bool ready, failed; string stage = "Запуск"; int stageIndex, stageCount = 8; float loadT0;
        bool consoleOpen; int seenErrors; Vector2 consoleScroll;

        bool Step(string name, System.Action a)
        {
            stage = name; stageIndex++;
            float t0 = Time.realtimeSinceStartup;
            try { a(); }
            catch (System.Exception e)
            {
                failed = true; stage = name;
                Debug.LogError("Загрузка остановилась на шаге «" + name + "»: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
                return false;
            }
            Debug.Log("✓ " + name + " (" + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("0") + " мс)");
            return true;
        }

        System.Collections.IEnumerator Start()
        {
            loadT0 = Time.realtimeSinceStartup;
            LoadSettings(); Application.targetFrameRate = FPS[Mathf.Clamp(setFps, 0, FPS.Length - 1)];
            QualitySettings.skinWeights = SkinWeights.FourBones;   // mobile quality levels default to 2 bones, which breaks this 163-bone rig
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.autorotateToPortrait = false; Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true; Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.AutoRotation;
            display = new GameObject("DisplayCamera").AddComponent<Camera>();
            display.cullingMask = 0; display.clearFlags = CameraClearFlags.SolidColor; display.backgroundColor = Color.black; display.depth = 0;
            { var dd = display.GetUniversalAdditionalCameraData(); dd.renderShadows = false; dd.renderPostProcessing = false; }
            cineName = CineArg();
            if (!Cine) yield return StartCoroutine(PlayIntro());       // (after Unity's splash: the helmet's intro, whole; not before a cinematic)
            if (!Step("Интерфейс", MakeUiAssets)) yield break;
            yield return null;
            if (!Step("Камеры и ASCII-рендер", () =>
            {
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                Debug.Log("Render pipeline: " + (urp != null ? urp.name : "нет (Built-in)"));
                if (urp != null) { urp.maxAdditionalLightsCount = 8; urp.shadowCascadeCount = 1; }
                SetShadowDistance(14);
                sceneCam = new GameObject("SceneCamera").AddComponent<Camera>();
                sceneCam.nearClipPlane = 0.05f; sceneCam.farClipPlane = 40; sceneCam.fieldOfView = 36; sceneCam.allowMSAA = false; sceneCam.allowHDR = false;
                ascii = new AsciiRenderer(sceneCam); ascii.reflections = true; ascii.weather = true;
                sceneCam.gameObject.AddComponent<AudioListener>();
                try { sfx = new Sfx(); } catch (System.Exception e) { Debug.LogWarning("Звуки не загрузились: " + e.Message); }
                ascii.surfaceGlyphs = PlayerPrefs.GetInt("ascii_glyph_mode", 1) == 1;
                ApplySettings(false);
            })) yield break;
            yield return null;
            if (!Step("Свет и окружение", () => { SetupEnvironment(); ApplyEditorAmbient(); })) yield break;
            yield return null;
            if (!Step("Материалы", () => { mats = new Mats(false); actorMats = new Mats(true); })) yield break;
            yield return null;
            if (!Step("Сцена редактора", () =>
            {
                SetupEditorScene();
                LoadCfg();
                animMode = 0; useAnimator = false;   // phase-matched motion, with motion matching fallback for lock-on
                if (useAnimator) { locoCtrl = Resources.Load<RuntimeAnimatorController>("Locomotion"); if (locoCtrl == null) { useAnimator = false; animMode = 0; } }
            })) yield break;
            yield return null;
            if (!Step("Тело MakeHuman", HumanDB.Load)) yield break;
            yield return null;
            if (!Step("База движений (mocap)", MotionDB.Load)) yield break;
            yield return null;
            if (!Step("Герой и символы", () => { Rebuild(); Debug.Log("Символов на сцене: " + GlyphLayer.count); })) yield break;
            loadTarget = 1; while (loadShown < 0.999f && !Cine) yield return null;       // (the bar fills smoothly before the game shows)
            AutoPreset();
            ready = true;
            if (Cine) StartCoroutine(CineRun());
            Debug.Log("Загрузка завершена за " + (Time.realtimeSinceStartup - loadT0).ToString("0.0") + " с");
        }

        void SetupEnvironment()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            // reflection probe substitute: small procedural cubemap (dark blue room with a warm and a cold soft box)
            int S = 32; var cube = new Cubemap(S, TextureFormat.RGBA32, false);
            Vector3 kl = new Vector3(-4, 6, 5).normalized, bl = new Vector3(6, 3, -4).normalized;
            Color baseC = Mats.Hex(0x223040), warm = Mats.Hex(0xfff2dd), cold = Mats.Hex(0x88aaff);
            for (int f = 0; f < 6; f++)
            {
                var px = new Color[S * S];
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2 - 1, v = (y + 0.5f) / S * 2 - 1; Vector3 d;
                    switch (f)
                    {
                        case 0: d = new Vector3(1, -v, -u); break;
                        case 1: d = new Vector3(-1, -v, u); break;
                        case 2: d = new Vector3(u, 1, v); break;
                        case 3: d = new Vector3(u, -1, -v); break;
                        case 4: d = new Vector3(u, -v, 1); break;
                        default: d = new Vector3(-u, -v, -1); break;
                    }
                    d.Normalize();
                    float a = Mathf.Pow(Mathf.Max(0, Vector3.Dot(d, kl)), 18), b = Mathf.Pow(Mathf.Max(0, Vector3.Dot(d, bl)), 10);
                    px[y * S + x] = baseC * (0.6f + 0.4f * Mathf.Max(0, d.y)) + warm * a * 1.6f + cold * b * 0.9f;
                }
                cube.SetPixels(px, (CubemapFace)f);
            }
            cube.Apply();
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
#if UNITY_2022_1_OR_NEWER
            RenderSettings.customReflectionTexture = cube;
#else
            RenderSettings.customReflection = cube;
#endif
            RenderSettings.reflectionIntensity = 0.9f;
        }

        Light DirLight(string name, Transform parent, Color c, float intensity, bool shadows)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.color = c; l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None; l.shadowBias = 0.03f; l.shadowNormalBias = 0.2f;
            return l;
        }

        void SetupEditorScene()
        {
            editorRoot = new GameObject("Editor");
            key = DirLight("Key", editorRoot.transform, Mats.Hex(0xfff0dc), 0.95f, true);
            rim = DirLight("Rim", editorRoot.transform, Mats.Hex(0x9ab8ff), 0.7f, false);
            fill = DirLight("Fill", editorRoot.transform, Mats.Hex(0xffd0a0), 0.16f, false);
            // stone floor disc
            var c = new Canvas2D(512, 512, Color.black); float cx = 256, R = 256, rp = R * 0.36f;
            Color g0 = Canvas2D.RGB(0x5a, 0x54, 0x4a), g1 = Canvas2D.RGB(0x3a, 0x35, 0x2e), line = Canvas2D.RGB(0x2a, 0x26, 0x20);
            c.Disc(cx, cx, rp, t => Color.Lerp(g0, g1, t));
            foreach (float rr in new[] { 0.33f, 0.2f }) c.Ring(cx, cx, R * rr, 3, line);
            for (int a = 0; a < 12; a++) { float t = a / 12f * Mathf.PI * 2; c.Line(cx + Mathf.Cos(t) * R * 0.2f, cx + Mathf.Sin(t) * R * 0.2f, cx + Mathf.Cos(t) * R * 0.33f, cx + Mathf.Sin(t) * R * 0.33f, 3, line); }
            for (int a = 0; a < 6; a++) { float t = a / 6f * Mathf.PI * 2 + 0.3f; c.Line(cx, cx, cx + Mathf.Cos(t) * R * 0.2f, cx + Mathf.Sin(t) * R * 0.2f, 3, line); }
            c.Ring(cx, cx, rp - 3, 5, Canvas2D.RGB(0x8a, 0x7c, 0x60));
            var fm = mats.WithTexture("STONE", c.Texture(false), Vector2.one); fm.SetFloat("_AsciiFlat", 1);
            floor = MeshGen.Obj(DiscMesh(2.6f, 64), fm, editorRoot.transform, Vector3.zero, Quaternion.identity, false, "Floor");
            GlyphLayer.Build(floor);
        }
        static Mesh DiscMesh(float r, int seg)
        {
            var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) }; var t = new List<int>();
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); uv.Add(new Vector2(0.5f - Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f)); }
            for (int i = 1; i <= seg; i++) { t.Add(0); t.Add(i + 1); t.Add(i); }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            if (m.normals[0].y < 0) { for (int i = 0; i < t.Count; i += 3) { int s = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = s; } m.SetTriangles(t, 0); m.RecalculateNormals(); }
            MeshGen.AddGlyphUV(m, false);
            return m;
        }

        void Damage(int pct,Vector3? source=null,bool heavy=false)
        {
            if (hp <= 0 || !ready) return;
            pct=Absorb(pct); if(pct<=0) return;
            if (player != null) player.PokeIdle();
            if (sfx != null) { sfx.Play("hit_armor", 0.7f); sfx.Play("clash", 0.35f); }
            // the blow falls on one piece (of those still on), it takes four times the old share of the whole
            int hit = integrity.SelectHit();
            if (hit < 0) return;
            bool second = limbBroken[hit];
            string lost = "";
            if (integrity.ApplyDamage(hit, pct))
            {
                lost = Character.LIMB_NAME[hit];
                if (ratMaze == null) SpawnDebris(hit, !second);
                integrity.MarkBroken(hit);
                if (ratMaze == null) StoryLimbLost(hit, second);
            }
            player.SetLimbs(limbs);
            HpFromLimbs();
            heavy |= pct>=10 || lost.Length>0 || hp<=0;
            if(heavy) { ResetCommands(); dashT=99; }
            player.React(source.HasValue?pos-source.Value:-hero.go.transform.forward,heavy,hp<=0);
            if (hp <= 0) { ShowToast("Доспех разрушен — тень рассеялась"); respawnT = 1.8f; }
            else ShowToast(Character.LIMB_NAME[hit] + ": −" + (pct * 4) + "% · осталось " + limbHp[hit] + "%" + (lost.Length > 0 ? "\n" + (limbBroken[hit] && limbHp[hit] <= 0 && !keptDrop.ContainsKey(hit) ? "Разбито: " : "Отвалилось: ") + lost : ""));
            if (ratMaze == null) StoryHurt();
        }
        // a torn-off limb flies off, tumbles, lies for a moment and burns away
        readonly List<Debris> debris = new List<Debris>();
        // a torn-off limb bursts out of the body in a cloud of smoke and comes apart at the joints: every piece flies
        // its own way, tumbles, bounces, lies for a moment and burns away
        class Debris { public GameObject go; public Vector3 v, w; public float r, t, trail = 0.12f, life = 5f; public bool rest, spark, keep; public List<Renderer> glyphs = new List<Renderer>(); public MaterialPropertyBlock mpb = new MaterialPropertyBlock(); }
        class Puff { public GameObject go; public Vector3 v; public float t, life; public List<Renderer> glyphs = new List<Renderer>(); public MaterialPropertyBlock mpb = new MaterialPropertyBlock(); }
        readonly List<Puff> puffs = new List<Puff>();
        readonly Dictionary<float, GameObject> puffTemplates = new Dictionary<float, GameObject>();
        struct Seg { public string a, b; public float r; public int kind; public Seg(string a, string b, float r, int kind) { this.a = a; this.b = b; this.r = r; this.kind = kind; } }
        static Seg[] ArmSegs(string s) { return new[] { new Seg("upperarm01." + s, "lowerarm01." + s, 0.05f, 0), new Seg("lowerarm01." + s, "wrist." + s, 0.042f, 0), new Seg("wrist." + s, null, 0.03f, 2) }; }
        static Seg[] LegSegs(string s) { return new[] { new Seg("upperleg01." + s, "lowerleg01." + s, 0.078f, 0), new Seg("lowerleg01." + s, "foot." + s, 0.058f, 0), new Seg("foot." + s, null, 0.04f, 3) }; }
        static readonly Seg[][] DEBRIS_SEGS = { new[] { new Seg("head", null, 0.13f, 1) }, ArmSegs("L"), ArmSegs("R"), LegSegs("L"), LegSegs("R") };
        static void GlyphsOf(GameObject go, List<Renderer> into) { foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (r.gameObject.layer == GlyphLayer.LAYER) into.Add(r); }
        // ---- splashes: running through shallow water throws up drops (a small pool of them, made once) ----
        class Drop { public GameObject go; public Vector3 v; }
        readonly List<Drop> drops = new List<Drop>(); GameObject dropRoot; float splashT; int dropIx;
        void UpdateSplash(float dt, float sp)
        {
            if (dropRoot == null)
            {
                dropRoot = new GameObject("Splashes");
                var m = new Material(mats["WATER"]) { name = "Spray" }; m.color = new Color(0.62f, 0.72f, 0.82f); m.SetColor("_EmissionColor", new Color(0.16f, 0.2f, 0.26f));
                for (int i = 0; i < 48; i++)
                {
                    var go = MeshGen.Obj(MeshGen.Sphere(0.03f, 6, 4), m, dropRoot.transform, Vector3.zero, Quaternion.identity, false, "Drop");
                    GlyphLayer.Build(go); go.SetActive(false); drops.Add(new Drop { go = go });
                }
            }
            var hv = player.Velocity;
            if (loc.InWaterW(pos) && sp > 1.8f && heroSink < 0.5f)
            {
                splashT -= dt;
                if (splashT <= 0)
                {
                    splashT = 0.09f;
                    Vector3 fw = new Vector3(hv.x, 0, hv.z).normalized, side = new Vector3(fw.z, 0, -fw.x);
                    for (int k = 0; k < 4; k++)
                    {
                        var d = drops[dropIx]; dropIx = (dropIx + 1) % drops.Count;
                        float lr = Random.Range(-1f, 1f);
                        d.go.transform.position = pos + fw * Random.Range(-0.05f, 0.25f) + side * lr * 0.18f + Vector3.up * 0.04f;
                        d.v = new Vector3(hv.x, 0, hv.z) * Random.Range(0.25f, 0.55f) + side * lr * Random.Range(0.4f, 1.1f) + Vector3.up * Random.Range(1.4f, 2.7f);
                        d.go.SetActive(true);
                    }
                }
            }
            foreach (var d in drops)
            {
                if (!d.go.activeSelf) continue;
                d.v.y -= 9.8f * dt; var q = d.go.transform.position + d.v * dt; d.go.transform.position = q;
                if (q.y < -0.02f) d.go.SetActive(false);
            }
        }
        void SpawnPuff(Vector3 p, float size, Vector3 v, float life = 0)
        {
            if (puffs.Count > 90) return;
            if (!puffTemplates.TryGetValue(size, out var template))
            {
                template = MeshGen.Obj(MeshGen.Sphere(size, 10, 7), actorMats["SHADOW"], transform,
                    Vector3.zero, Quaternion.identity, false, "PuffTemplate");
                GlyphLayer.Build(template);
                template.SetActive(false);
                puffTemplates.Add(size, template);
            }
            var go = Instantiate(template, p, Quaternion.identity);
            go.SetActive(true);
            var f = new Puff { go = go, v = v, life = life > 0 ? life : 0.9f + size * 4 }; GlyphsOf(go, f.glyphs);
            f.mpb.SetFloat("_GlyphPuff", 0.001f); foreach (var r in f.glyphs) if (r != null) r.SetPropertyBlock(f.mpb);
            puffs.Add(f);
        }
        void SpawnDebris(int l) { SpawnDebris(l, false); }
        void SpawnDebris(int l, bool keep)
        {
            if (keep) { List<Debris> old; if (keptDrop.TryGetValue(l, out old)) foreach (var d0 in old) if (d0.go != null) { debris.Remove(d0); Destroy(d0.go); } keptDrop[l] = new List<Debris>(); }
            if (hero == null || !world) return;
            var segs = DEBRIS_SEGS[l];
            var b0 = hero.human.Bone(segs[0].a); if (b0 == null) return;
            Vector3 p0 = b0.position, hv = player != null ? player.Velocity : Vector3.zero;
            // outwards from the body
            Vector3 o = new Vector3(p0.x - pos.x, 0, p0.z - pos.z); if (o.sqrMagnitude < 4e-3f) o = new Vector3(Random.value - 0.5f, 0, Random.value - 0.5f + 0.01f); o.Normalize();
            SpawnPuff(p0, l == 0 ? 0.11f : l <= 2 ? 0.085f : 0.11f, hv * 0.5f + new Vector3(o.x * 0.5f, 0.5f, o.z * 0.5f));
            foreach (var sg in segs)
            {
                var ba = hero.human.Bone(sg.a); if (ba == null) continue;
                var bb = sg.b != null ? hero.human.Bone(sg.b) : null;
                Vector3 c = ba.position; Quaternion q = Quaternion.identity; Mesh m;
                if (bb != null)
                {
                    Vector3 dv = bb.position - ba.position; float len = Mathf.Max(0.08f, dv.magnitude);
                    m = MeshGen.Cylinder(sg.r * 0.82f, sg.r, len, 8); c += dv * 0.5f;
                    if (dv.sqrMagnitude > 1e-8f) q = Quaternion.FromToRotation(Vector3.down, dv.normalized);
                }
                else if (sg.kind == 1) m = MeshGen.Sphere(0.13f, 10, 8);
                else if (sg.kind == 2) { m = MeshGen.Box(0.085f, 0.16f, 0.04f); c.y -= 0.07f; }
                else { m = MeshGen.Box(0.095f, 0.075f, 0.25f); c.y -= 0.04f; }
                var go = MeshGen.Obj(m, actorMats["PLATE"], null, c, q, true, "Debris");
                GlyphLayer.Build(go);
                var d = new Debris { go = go, r = sg.r, life = 5f + Random.value * 0.8f, keep = keep }; GlyphsOf(go, d.glyphs);
                if (keep) { keptDrop[l].Add(d); if (loc != null && loc.root != null) go.transform.SetParent(loc.root.transform, true); }
                // each piece gets its own direction (a wide fan around "outwards"), speed and spin
                float ang = (Random.value - 0.5f) * 2.2f, cs = Mathf.Cos(ang), sn = Mathf.Sin(ang), sp = 1.2f + Random.value * 2.2f;
                d.v = new Vector3((o.x * cs - o.z * sn) * sp, 2.2f + Random.value * 2.6f + (sg.kind == 1 ? 1.2f : 0f), (o.x * sn + o.z * cs) * sp) + hv * 0.6f;
                d.w = Random.onUnitSphere * (5f + Random.value * 11f);        // rad/s around a random axis
                debris.Add(d);
            }
        }
        void UpdateDebris(float dt)
        {
            for (int i = debris.Count - 1; i >= 0; i--)
            {
                var d = debris[i]; d.t += dt; var tr = d.go.transform;
                if (!d.rest)
                {
                    d.v.y -= 9.8f * dt; d.v *= 1 - 0.25f * dt; tr.position += d.v * dt;
                    float wl = d.w.magnitude; if (wl > 1e-3f) tr.rotation = Quaternion.AngleAxis(wl * dt * Mathf.Rad2Deg, d.w / wl) * tr.rotation;
                    if (tr.position.y < d.r)
                    {
                        var q = tr.position; q.y = d.r; tr.position = q;
                        if (d.v.y < 0) d.v.y *= -0.38f; d.v.x *= 0.62f; d.v.z *= 0.62f;
                        // on the ground the spin follows the roll and dies out
                        float rr = Mathf.Max(d.r, 0.04f); d.w = new Vector3(d.v.z / rr, d.w.y * 0.4f, -d.v.x / rr) * 0.5f;
                        if (Mathf.Abs(d.v.y) < 0.5f && new Vector2(d.v.x, d.v.z).magnitude < 0.25f) { d.rest = true; d.v = Vector3.zero; }
                    }
                    // smoke keeps pouring out of the piece while it flies
                    d.trail -= dt; if (d.trail <= 0 && d.t < 0.75f) { d.trail = 0.22f; SpawnPuff(tr.position, 0.05f, d.v * 0.25f); }
                }
                if (d.keep) { if (d.rest && d.t > 3) { debris.RemoveAt(i); } continue; }      // (his own piece: it stays where it lies)
                d.mpb.SetFloat("_GlyphBurn", d.spark ? 0.3f + 0.7f * d.t / d.life : Mathf.Clamp01((d.t - 1.6f) / (d.life - 2f)));     // lies for a moment, then burns for about three seconds
                foreach (var r in d.glyphs) if (r != null) r.SetPropertyBlock(d.mpb);
                if (d.t > d.life) { Destroy(d.go); debris.RemoveAt(i); }
            }
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var f = puffs[i]; f.t += dt; f.v *= Mathf.Max(0f, 1 - 2.5f * dt); f.go.transform.position += f.v * dt;
                float u = f.t / f.life;
                f.mpb.SetFloat("_GlyphPuff", Mathf.Max(0.001f, 1 - (1 - u) * (1 - u)));          // fast at first, then hanging in the air
                foreach (var r in f.glyphs) if (r != null) r.SetPropertyBlock(f.mpb);
                if (u >= 1) { Destroy(f.go); puffs.RemoveAt(i); }
            }
        }
        // sparks: a handful of glowing bits thrown off where a blow lands on the guard
        void SpawnSparks(Vector3 p, Vector3 away)
        {
            for (int i = 0; i < 12; i++)
            {
                var go = MeshGen.Obj(MeshGen.Box(0.05f, 0.05f, 0.05f), actorMats["GOLD"], null, p, Random.rotation, false, "Spark");
                GlyphLayer.Build(go);
                var d = new Debris { go = go, r = 0.02f, life = 0.35f + Random.value * 0.25f, spark = true, trail = 9 }; GlyphsOf(go, d.glyphs);
                d.v = new Vector3(Random.value - 0.5f, Random.value * 0.9f + 0.1f, Random.value - 0.5f).normalized * (2f + Random.value * 3.5f) + away * 1.5f;
                d.w = Random.onUnitSphere * 12f;
                d.mpb.SetFloat("_GlyphBurn", 0.3f); foreach (var r in d.glyphs) if (r != null) r.SetPropertyBlock(d.mpb);
                debris.Add(d);
            }
        }

        // ---------- training dummies ----------
        // A post with a straw body, a crossbar for arms, a head under an old helmet. Pieces break off as it loses hit
        // points (helmet and a shoulder at 75, shield and the other shoulder at 50, the head at 25); at 0 it falls apart
        // and is rebuilt three seconds later. The second dummy turns to the hero and swings a wooden sword for 5 points.
        const int DUMMY_HIT = 20, DUMMY_DMG = 5;
        class DummyPart { public GameObject go; public int stage; }
        class Dummy { public SpellAffliction effects; public Vector3 p; public bool attacker, blocker; public GameObject root; public Transform top; public List<DummyPart> parts = new List<DummyPart>();
            public int hp = 100; public float wob, dead, swing = -1, cd = 1, yaw; public bool struck; }
        readonly List<Dummy> dummies = new List<Dummy>();
        void BuildDummy(Dummy d)
        {
            d.root = new GameObject(d.blocker ? "Blocking dummy" : "Dummy"); d.root.transform.SetParent(field.root.transform, false); d.root.transform.localPosition = d.p;
            d.top = new GameObject("Top").transform; d.top.SetParent(d.root.transform, false);
            d.effects=default;d.parts.Clear(); d.hp = 100; d.wob = 0; d.dead = 0; d.swing = -1; d.cd = 1; d.struck = false;
            void P(Transform parent, Mesh m, string mat, float x, float y, float z, int stage, float rx = 0, float rz = 0)
            { d.parts.Add(new DummyPart { go = MeshGen.Obj(m, actorMats[mat], parent, new Vector3(x, y, z), Quaternion.Euler(rx, 0, rz), true, "DummyPart"), stage = stage }); }
            Transform g = d.root.transform, top = d.top;
            P(g, MeshGen.Cylinder(0.08f, 0.06f, 1.0f, 8), "WOOD", 0, 0.5f, 0, 0);
            P(g, MeshGen.Cylinder(0.26f, 0.22f, 0.08f, 10), "WOOD", 0, 0.04f, 0, 0);
            P(top, MeshGen.Cylinder(0.17f, 0.21f, 0.62f, 10), "LINEN", 0, 1.16f, 0, 0);
            P(top, MeshGen.Cylinder(0.2f, 0.2f, 0.07f, 10), "LEATHER2", 0, 1.0f, 0, 0);
            P(top, MeshGen.Cylinder(0.035f, 0.035f, 0.96f, 8), "WOOD", 0, 1.36f, 0, 0, 0, 90);
            P(top, MeshGen.Sphere(0.15f, 10, 8), "LINEN", 0, 1.63f, 0, 25);
            P(top, MeshGen.Sphere(0.17f, 10, 6, Mathf.PI / 2), "PLATE", 0, 1.66f, 0, 75);
            P(top, MeshGen.Sphere(0.11f, 8, 6), "PLATE", 0.25f, 1.43f, 0, 75);
            P(top, MeshGen.Sphere(0.11f, 8, 6), "PLATE", -0.25f, 1.43f, 0, 50);
            P(top, MeshGen.Cylinder(0.24f, 0.24f, 0.035f, 12), "WOOD", 0.5f, 1.3f, 0.08f, 50, 90);
            if (d.blocker)
            {
                P(top,MeshGen.Box(.98f,.09f,.045f),"STEEL",0,1.46f,.40f,0,0,25);
                P(top,MeshGen.Box(.06f,.29f,.08f),"GOLD",-.35f,1.30f,.40f,0,0,25);
            }
            else if (d.attacker) P(top, MeshGen.Box(0.05f, 0.035f, 0.95f), "WOOD", -0.5f, 1.36f, 0.45f, 0);
            else P(top, MeshGen.Sphere(0.1f, 8, 6), "LINEN", -0.5f, 1.36f, 0, 50);
            top.localRotation = Quaternion.Euler(0, d.yaw * Mathf.Rad2Deg, 0);
            GlyphLayer.Build(d.root);
        }
        void DummyBreak(Dummy d, DummyPart part, float power)
        {
            var go = part.go; part.go = null; go.transform.SetParent(null, true);
            var b = new Debris { go = go, r = 0.07f, life = 4f + Random.value, trail = 9 }; GlyphsOf(go, b.glyphs);
            Vector3 q = go.transform.position, o = new Vector3(q.x - pos.x, 0, q.z - pos.z); if (o.sqrMagnitude < 1e-4f) o = Vector3.forward; o.Normalize();
            float ang = (Random.value - 0.5f) * 1.6f, cs = Mathf.Cos(ang), sn = Mathf.Sin(ang), sp = power * (0.8f + Random.value);
            b.v = new Vector3((o.x * cs - o.z * sn) * sp, 1.5f + Random.value * 2.5f, (o.x * sn + o.z * cs) * sp);
            b.w = Random.onUnitSphere * (4f + Random.value * 9f);
            debris.Add(b);
        }
        void DummyDamage(Dummy d, int dmg,bool periodic=false)
        {
            if (d.dead > 0) return;
            d.hp = Mathf.Max(0, d.hp - dmg); d.wob = 1;
            if(!periodic) { Sound("hit_flesh", 0.6f, d.p); Sound("hit_armor", 0.25f, d.p); }
            SpawnPuff(d.p + Vector3.up * 1.2f, 0.05f, new Vector3(0, 0.4f, 0), 0.4f);
            foreach (var part in d.parts) if (part.go != null && (d.hp <= 0 || (part.stage > 0 && d.hp <= part.stage))) DummyBreak(d, part, d.hp <= 0 ? 2.2f : 1.6f);
            if (d.hp <= 0) { d.dead = 3; Destroy(d.root); d.root = null; }
        }
        void UpdateDummies(float dt, float t)
        {
            if (loc != field || field == null) return;
            if (dummies.Count == 0) for (int i = 0; i < Field.DUMMY_SPOTS.Length; i++) dummies.Add(new Dummy { p = Field.DUMMY_SPOTS[i], attacker = i == 1, blocker = i == 2 });
            for (int i = 0; i < dummies.Count; i++)
            {
                var d = dummies[i];
                if (d.dead > 0) { d.dead -= dt; if (d.dead <= 0) BuildDummy(d); continue; }
                if (d.root == null) BuildDummy(d);
                int tick=d.effects.Tick(dt);
                if(tick>0) { DummyDamage(d,tick,true); if(d.dead>0) continue; }
                float dx = pos.x - d.p.x, dz = pos.z - d.p.z, dist = Mathf.Sqrt(dx * dx + dz * dz), inv = 1f / Mathf.Max(dist, 1e-3f);
                float fx = Mathf.Sin(player.heading), fz = Mathf.Cos(player.heading), facing = (-dx * fx - dz * fz) * inv;
                // the hero's cut lands once, while the edge is travelling, on a dummy in reach and in front of him
                if (player.Cutting && !player.atkHits.Contains(i) && dist < player.Reach && (player.Around || facing > 0.3f))
                {
                    player.atkHits.Add(i);
                    if (d.blocker)
                    {
                        d.wob = .65f;
                        var contact = field.origin+d.p+new Vector3(dx*inv*.34f,1.42f,dz*inv*.34f);
                        Sound("block_clash",.8f,contact);
                        SpawnSparks(contact,new Vector3(dx*inv,0,dz*inv));
                    }
                    else { DummyDamage(d,StrongHit(DUMMY_HIT)); if (d.dead > 0) continue; }
                }
                // the worse its state, the more it leans; a hit makes it shudder and rock for a moment
                d.wob *= Mathf.Exp(-dt * 6);
                float lean = (1 - d.hp / 100f) * 0.22f, swing = 0;
                d.root.transform.localPosition = d.p + new Vector3(d.wob * 0.012f * Mathf.Sin(t * 61), 0, d.wob * 0.012f * Mathf.Sin(t * 53));
                if ((d.attacker || d.blocker) && dist < 4.5f && d.swing < 0)
                {
                    float e = Mathf.DeltaAngle(d.yaw*Mathf.Rad2Deg,Mathf.Atan2(dx,dz)*Mathf.Rad2Deg)*Mathf.Deg2Rad;
                    d.yaw += Mathf.Clamp(e,-3*dt,3*dt);
                }
                if (d.attacker && !d.effects.Held)
                {
                    d.cd -= dt; if (d.swing < 0 && d.cd <= 0 && dist < 2.0f && hp > 0) { d.swing = 0; d.struck = false; }
                    if (d.swing >= 0)
                    {
                        d.swing += dt; float u = d.swing;
                        swing = u < 0.5f ? -0.9f * (u / 0.5f) * (2 - u / 0.5f) : u < 0.64f ? -0.9f + 2.2f * (u - 0.5f) / 0.14f : 1.3f * Mathf.Max(0, 1 - (u - 0.64f) / 0.4f);
                        if (!d.struck && u >= 0.58f)
                        {
                            d.struck = true;
                            if (dist < 2.15f)
                            {
                                // blocked if the guard is up and the hero faces the dummy
                                player.combatT = MotionActor.COMBAT_HOLD;
                                if ((Flanking || player.Guard > .5f) && BlockHit(new Vector2(-dx*inv,-dz*inv)))
                                {
                                    var contact = pos+new Vector3(-dx*inv*.45f,1.15f,-dz*inv*.45f);
                                    Sound("block_clash",.7f,contact);
                                    SpawnSparks(contact,new Vector3(dx*inv,0,dz*inv));
                                }
                                else Damage(DUMMY_DMG,d.p+field.origin);
                            }
                        }
                        if (u > 1.04f) { d.swing = -1; d.cd = 1.3f; }
                    }
                }
                // the sword sticks out on its right side, so the arm sweeps from there across the front (Unity: mirrored)
                float yawDeg = d.attacker ? (d.yaw + 0.35f - swing) * Mathf.Rad2Deg : d.yaw * Mathf.Rad2Deg;
                d.top.localRotation = Quaternion.Euler(d.wob * 0.2f * Mathf.Sin(t * 27) * Mathf.Rad2Deg, yawDeg, (lean + d.wob * 0.13f * Mathf.Sin(t * 33 + 1)) * Mathf.Rad2Deg);
            }
        }
        // low integrity: a red glow creeps in from the edges of the screen; when it is critical the view pulses like a heartbeat
        float heart; Texture2D texVig;
        float DangerK() { return world ? Mathf.Clamp01((50 - hp) / 50f) : 0; }
        void UpdateDanger(float t)
        {
            float ph = (t % 0.9f) / 0.9f, a = (ph - 0.08f) / 0.05f, b = (ph - 0.32f) / 0.055f;
            heart = world && hp <= 20 && hp > 0 ? Mathf.Exp(-a * a) + 0.6f * Mathf.Exp(-b * b) : 0;
        }
        void DrawDanger(float W, float H)
        {
            float kd = DangerK(); if (kd <= 0) return;
            if (texVig == null)
            {
                const int S = 64; texVig = new Texture2D(S, S, TextureFormat.RGBA32, false); texVig.wrapMode = TextureWrapMode.Clamp; var px = new Color[S * S];
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float ex = Mathf.Min(x, S - 1 - x) / (S * 0.5f), ey = Mathf.Min(y, S - 1 - y) / (S * 0.5f);     // 0 at the edge .. 1 in the middle
                    float e = Mathf.Clamp01(1 - Mathf.Min(ex / 0.42f, ey / 0.55f)); px[y * S + x] = new Color(1, 1, 1, e * e);
                }
                texVig.SetPixels(px); texVig.Apply();
            }
            var old = GUI.color; GUI.color = new Color(0.85f, 0.06f, 0.06f, Mathf.Clamp01(kd * (0.35f + 0.45f * kd) + heart * 0.14f * kd));
            GUI.DrawTexture(new Rect(0, 0, W, H), texVig, ScaleMode.StretchToFill, true); GUI.color = old;
        }
        void RestoreBody()
        {
            integrity.Reset();
            foreach (var kv in keptDrop) foreach (var d in kv.Value) if (d.go != null) { debris.Remove(d); Destroy(d.go); }
            keptDrop.Clear();
            if (player != null) player.SetLimbs(limbs);
        }
        /// a fallen piece lying where it fell (for its limb): picked up, the limb is whole again
        readonly Dictionary<int, List<Debris>> keptDrop = new Dictionary<int, List<Debris>>();
        void Pickups()
        {
            if (loc == null || hp <= 0) return;
            // his own pieces, fallen off: whole again when picked up (but broken once already)
            foreach (var kv in keptDrop)
            {
                int l = kv.Key; if (limbs[l]) continue; bool near = false;
                foreach (var d in kv.Value) if (d.go != null && d.rest && (new Vector2(d.go.transform.position.x - pos.x, d.go.transform.position.z - pos.z)).magnitude < 0.9f) near = true;
                if (!near) continue;
                foreach (var d in kv.Value) if (d.go != null) { debris.Remove(d); Destroy(d.go); }
                keptDrop.Remove(l); integrity.RestorePiece(l, false); player.SetLimbs(limbs); HpFromLimbs();
                ShowToast("Подобрано: " + Character.LIMB_NAME[l] + " (цела, но уже разбивалась)\nЦелостность " + hp + "%"); Sound("cloth", 0.5f, pos);
                break;
            }
            PickUpArmourPiles();
        }

        void PickUpArmourPiles()
        {
            if (!OriginalTest || loc == null || hp <= 0) return;
            for (int pileIndex=0;pileIndex<loc.piles.Count;pileIndex++)
            {
                var p=loc.piles[pileIndex];
                if ((new Vector2(pos.x - p.pos.x - loc.origin.x, pos.z - p.pos.z - loc.origin.z)).magnitude > 0.95f) continue;
                if(p.locked || p.Count==0 || (ratMaze!=null && !ratMaze.area.SightW(pos,p.pos+loc.origin))) continue;
                if (!LanSimulatesArea)
                {
                    if (lanConfirmedRegion!=LanRegion) continue;
                    for (int i=0;i<5;i++)
                    {
                        if (limbs[i] || p.items[i]==null) continue;
                        string key="@pile:"+pileIndex+":"+i;
                        if (lanPendingLoot.TryGetValue(key,out var last) && Time.unscaledTime-last<.7f) continue;
                        lanPendingLoot[key]=Time.unscaledTime;
                        LanSendAction("pile",pileIndex.ToString(),i);
                    }
                    continue;
                }
                string got = "";
                for (int l = 0; l < 5; l++)
                    if (!limbs[l] && p.Take(l)) { integrity.RestorePiece(l, true); got += (got.Length > 0 ? ", " : "") + Character.LIMB_NAME[l]; }      // (a new piece: whole, never broken)
                if (got.Length == 0) continue;
                player.SetLimbs(limbs);
                HpFromLimbs();
                ShowToast("Подобрано: " + got + "\nЦелостность " + hp + "%");
                LanFlushArea();
            }
        }

        void SetupWorldLights()
        {
            worldLightsRoot = new GameObject("WorldLights");
            var hl = new GameObject("HeroLight"); hl.transform.SetParent(worldLightsRoot.transform, false);
            heroLight = hl.AddComponent<Light>(); heroLight.type = LightType.Point; heroLight.color = Mats.Hex(0xffe6c8); heroLight.intensity = 1.6f; heroLight.range = 4.2f; heroLight.renderMode = LightRenderMode.ForcePixel;
            var moon = DirLight("Moon", worldLightsRoot.transform, Mats.Hex(0x8aa6ff), 0.3f, true); moonLight = moon;
            // the moon stands 52 degrees up, a little beyond the field (seen from the camera): high enough to show in the
            // lake below the camera's view; its light comes from the same place
            Vector3 md = new Vector3(-0.12f, 0.788f, -0.604f).normalized;
            moon.transform.rotation = Quaternion.LookRotation(-md);
            Shader.SetGlobalVector("_MoonDir", md);
            Shader.SetGlobalVectorArray("_WaterRip", ripples);
            Shader.SetGlobalVectorArray("_WaterBody", waterBody); Shader.SetGlobalFloat("_WaterBodyN", 0);
            Shader.SetGlobalVectorArray("_WaterTrees", waterTrees); Shader.SetGlobalFloat("_WaterTreeN", 0);
            // the night sky the lake mirrors (see pipeline/sky/make_sky.py): azimuth across, elevation up
            try
            {
                var ta = Resources.Load<TextAsset>("skymap");
                var sky = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
                if (ta != null && sky.LoadImage(ta.bytes, false)) { sky.wrapModeU = TextureWrapMode.Repeat; sky.wrapModeV = TextureWrapMode.Clamp; sky.filterMode = FilterMode.Trilinear; sky.Apply(true, true); Shader.SetGlobalTexture("_AsciiSkyMap", sky); }
                else Debug.LogWarning("Карта неба не загрузилась");
            }
            catch (System.Exception e) { Debug.LogException(e); }
        }
        // what the lake mirrors besides the sky: the hero (spheres along his bones) and the trees
        readonly Vector4[] waterBody = new Vector4[16], waterTrees = new Vector4[8];
        static readonly string[] WB_BONES = { "head", "spine03", "spine05", "root", "lowerarm01.L", "lowerarm01.R", "wrist.L", "wrist.R",
                                              "lowerleg01.L", "lowerleg01.R", "foot.L", "foot.R", "upperarm01.L", "upperarm01.R", "upperleg01.L", "upperleg01.R" };
        static readonly float[] WB_R = { 0.12f, 0.19f, 0.17f, 0.17f, 0.07f, 0.07f, 0.06f, 0.06f, 0.09f, 0.09f, 0.08f, 0.08f, 0.08f, 0.08f, 0.11f, 0.11f };
        static readonly int[] WB_LIMB = { 0, -1, -1, -1, 1, 2, 1, 2, 3, 4, 3, 4, 1, 2, 3, 4 };
        void UpdateWaterMirror()
        {
            int nb = 0, nt = 0;
            if (loc != null && loc.HasWater && hero != null)
            {
                var hb = hero.human; float s = cfg.height / 180f;
                for (int i = 0; i < WB_BONES.Length; i++)
                {
                    var b = hb.Bone(WB_BONES[i]); int l = WB_LIMB[i];
                    if (b == null || (l >= 0 && !limbs[l])) { waterBody[i] = Vector4.zero; continue; }
                    Vector3 c = b.position;
                    // the upper arm and thigh spheres sit half way down the bone
                    if (i >= 12) { var ch = b.childCount > 0 ? b.GetChild(0) : null; if (ch != null) c = (c + ch.position) * 0.5f; }
                    waterBody[i] = new Vector4(c.x, c.y, c.z, WB_R[i] * s);
                }
                nb = WB_BONES.Length;
            }
            Shader.SetGlobalVectorArray("_WaterBody", waterBody); Shader.SetGlobalFloat("_WaterBodyN", nb);
            Shader.SetGlobalVectorArray("_WaterTrees", waterTrees); Shader.SetGlobalFloat("_WaterTreeN", nt);
        }
        // ---- the open world: field (at the origin), forest west of it, cave north of the forest; all built at once, the
        // ones the hero is near are switched on, crossing a seam changes the current location and blends its light ----
        static readonly Vector3 FOREST_O = new Vector3(-20, 0, 0), CAVE_O = new Vector3(-20, 0, -18);
        float worldBuildMs = -1;
        void SetupOutdoor()
        {
            long tB = System.Diagnostics.Stopwatch.GetTimestamp(); bool fresh = field == null || mockups.Count == 0;
            worldBuilt = true;
            try { SetupOutdoorInner(); } finally { if (fresh) { worldBuildMs = (float)Ms(tB); System.GC.Collect(); Debug.Log("Мир построен за " + (worldBuildMs / 1000f).ToString("0.0") + " с"); } }      // (the building's scraps cleared at once, not over the next frames)
        }
        void SetupOutdoorInner()
        {
            if (worldLightsRoot == null) SetupWorldLights();
            if (field == null) { field = Field.Build(mats); GlyphLayer.Build(field.root); }
            if (forest == null) { forest = Forest.Build(mats, 20261116); GlyphLayer.Build(forest.root); forest.PlaceAt(FOREST_O); }
            if (cave == null)
            {
                cave = Cave.Build(mats); GlyphLayer.Build(cave.root); cave.PlaceAt(CAVE_O);
                cave.addRipple = (x, z, a) => AddRipple(x + CAVE_O.x, z + CAVE_O.z, a);
                cave.onDrip = (x, z) => Sound("drip", 0.55f, new Vector3(x + CAVE_O.x, 0, z + CAVE_O.z));
            }
            outdoor.Clear(); outdoor.Add(field); outdoor.Add(forest); outdoor.Add(cave);
            if (mockups.Count == 0)
            {
                // the other biomes, south of the meadow and the forest (see AHBiomes): kind, place, open sides N S W E, neighbours
                void Mk(string kind, float x, float z, bool n, bool s2, bool w, bool e, string nN, string nS, string nW, string nE)
                {
                    var o = new Vector3(x, 0, z);
                    var m = Mockup.Build(mats, kind, kind.GetHashCode() ^ 0x5eed, o, n, s2, w, e, new[] { nN, nS, nW, nE });
                    GlyphLayer.Build(m.root); m.PlaceAt(o); mockups.Add(m);
                }
                Mk("swamp", -20, 20, true, true, true, false, "forest", "autumn", "toxic", null);
                Mk("toxic", -40, 20, false, false, false, true, null, null, null, "swamp");
                Mk("bright", 0, 20, true, true, false, false, "field", "grim", null, null);
                Mk("autumn", -20, 40, true, false, true, false, "swamp", null, "snow", null);
                Mk("snow", -40, 40, false, false, false, true, null, null, null, "autumn");
                Mk("grim", 0, 40, true, false, false, true, "bright", null, null, "wastes");
                Mk("wastes", 20, 40, false, true, true, false, null, "crystal", "grim", null);
                Mk("crystal", 20, 60, true, false, false, false, "wastes", null, null, null);
                foreach (var m in mockups) m.SetActive(false);
                Debug.Log("Макеты биомов построены: " + mockups.Count + ", символов на сцене: " + GlyphLayer.count);
            }
            foreach (var m in mockups) outdoor.Add(m);
            if (!outdoorGlows) { outdoorGlows = true; foreach (var l in outdoor) CollectGlows(l.root); }
            Debug.Log("Мир построен (поляна, лес, пещера), символов на сцене: " + GlyphLayer.count);
        }
        void SetupField() { SetupOutdoor(); }
        void SetupCave() { SetupOutdoor(); }
        /// each outdoor location's own ground in world coordinates (without the strips shared with its neighbours)
        Rect Core(Location l)
        {
            if (l == field) return Rect.MinMaxRect(-10, -10, 11.5f, 10);
            if (l == forest) return Rect.MinMaxRect(FOREST_O.x - 10, FOREST_O.z - 10, FOREST_O.x + 10, FOREST_O.z + 10);
            if (l == cave) return Rect.MinMaxRect(CAVE_O.x - 10, CAVE_O.z - 8, CAVE_O.x + 10, CAVE_O.z + 8);
            if (l is Mockup) return Rect.MinMaxRect(l.origin.x - 10, l.origin.z - 10, l.origin.x + 10, l.origin.z + 10);
            return l.WorldRect;
        }
        static float RectDist(Rect r, Vector2 p) { float dx = Mathf.Max(r.xMin - p.x, 0, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.y, 0, p.y - r.yMax); return Mathf.Sqrt(dx * dx + dz * dz); }
        /// collide with the current location, and with the trees and rocks of a neighbour near the seam
        Vector2 WCollide(Vector2 p, float r)
        {
            var q = loc.CollideW(p, r);
            if (outdoor.Contains(loc))
                foreach (var n in outdoor)
                    if (n != loc && n.Active && RectDist(Core(n), q) < 2.5f) q = n.CollideNoClampW(q, r);
            return q;
        }
        // ---- glowing things (lamps, torches, fires, glowing mushrooms, warm windows): their light and their flames are
        // only on while they are on the screen or within 2 m past its edge; further out nothing of them is drawn or lit ----
        struct Glow { public Light l; public Renderer r; public Transform t; }
        readonly List<Glow> glows = new List<Glow>(); readonly Plane[] frustum = new Plane[6]; int glowsOn; bool outdoorGlows;
        void CollectGlows(GameObject root)
        {
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                if (l.type == LightType.Point && l != heroLight) glows.Add(new Glow { l = l, t = l.transform });
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial; if (m == null || m.shader == null) continue;
                if (m.shader.name == "AsciiHero/Fire") glows.Add(new Glow { r = r, t = r.transform });
            }
        }
        void UpdateGlows()
        {
            if (glows.Count == 0 || sceneCam == null) return;
            GeometryUtility.CalculateFrustumPlanes(sceneCam, frustum); glowsOn = 0;
            foreach (var g in glows)
            {
                if (g.t == null) continue;
                Vector3 p = g.r != null ? g.r.bounds.center : g.t.position; bool on = true;
                for (int i = 0; i < 4; i++) if (frustum[i].GetDistanceToPoint(p) < -2f) { on = false; break; }     // (the four side planes, 2 m slack)
                if (g.l != null) { if (g.l.enabled != on) g.l.enabled = on; } else if (g.r.enabled != on) g.r.enabled = on;
                if (on) glowsOn++;
            }
        }
        /// the water deeper than the waist cannot be waded into: the step slides along that line or stops
        Vector2 NoDeeper(Vector2 q)
        {
            if (loc == null) return q;
            float d0 = loc.DepthW(pos);
            bool Bad(Vector2 v) { float d = loc.DepthW(new Vector3(v.x, 0, v.y)); return d > WaterDepth.WAIST && d > d0 + 1e-4f; }
            if (!Bad(q)) return q;
            var a = new Vector2(q.x, pos.z); if (!Bad(a)) return a;
            var b = new Vector2(pos.x, q.y); if (!Bad(b)) return b;
            return new Vector2(pos.x, pos.z);
        }
        /// which location the hero is in, which ones are on, how the light blends across a seam
        void UpdateOutdoor(bool force = false)
        {
            if (!outdoor.Contains(loc))
            {
                if(!story && loc!=null && loc==tavern) WeatherFrame(Time.deltaTime,false);
                return;
            }
            var p2 = new Vector2(pos.x, pos.z);
            if (!Core(loc).Contains(p2))
                foreach (var n in outdoor)
                    if (n != loc && Core(n).Contains(p2))
                    {
                        loc = n; force = true;
                        ShowToast(n == field ? "Поляна" : n == forest ? "Лес" : n is Mockup ? ((Mockup)n).title : "Пещера");
                        break;
                    }
            // the ground the camera sees (its four corner rays meeting y = 0), 3 m wider all round
            Rect viewRect = new Rect(p2.x - 14, p2.y - 14, 28, 28);
            if (sceneCam != null)
            {
                float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                foreach (var c in new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(0, 1), new Vector3(1, 1) })
                {
                    var ray = sceneCam.ViewportPointToRay(c); float t = ray.direction.y < -0.01f ? -ray.origin.y / ray.direction.y : 40f;
                    var g = ray.origin + ray.direction * Mathf.Min(t, 40f);
                    x0 = Mathf.Min(x0, g.x); x1 = Mathf.Max(x1, g.x); z0 = Mathf.Min(z0, g.z); z1 = Mathf.Max(z1, g.z);
                }
                viewRect = Rect.MinMaxRect(x0 - 3, z0 - 3, x1 + 3, z1 + 3);
            }
            lastView = viewRect;
            // the cave's roof hides its inside from outside; inside the hero sees it open
            if (cave != null && cave.roof != null)
            {   // (it dissolves over 0.7 s as he goes in, and comes back the same way)
                roofFade = Mathf.MoveTowards(roofFade, loc != cave ? 0f : 1f, Time.deltaTime / 0.7f);
                bool on = roofFade < 0.999f; if (cave.roof.activeSelf != on) cave.roof.SetActive(on);
                if (on && Mathf.Abs(roofFade - roofFadeSet) > 1e-3f)
                {
                    roofFadeSet = roofFade;
                    if (roofRs == null) roofRs = new List<Renderer>(cave.roof.GetComponentsInChildren<Renderer>(true));
                    if (roofMpb == null) roofMpb = new MaterialPropertyBlock();
                    foreach (var r in roofRs)
                    {
                        if (r == null) continue;
                        var sm = r.sharedMaterial; if (sm != null && sm.shader != null && sm.shader.name == "AsciiHero/Leaves") { r.enabled = roofFade < 0.5f; continue; }
                        r.GetPropertyBlock(roofMpb); roofMpb.SetFloat("_Fade", roofFade); roofMpb.SetFloat("_GlyphFade", roofFade); r.SetPropertyBlock(roofMpb);
                    }
                }
            }
            // the mirror: only for a lake in the camera's view (puddles and swamp murk keep their own sheen without it)
            waterSeen = null;
            if (sceneCam != null) GeometryUtility.CalculateFrustumPlanes(sceneCam, mirPlanes);
            foreach (var n in outdoor)
            {
                if (!(n == loc || Core(n).Overlaps(viewRect)) || !n.HasWater) continue;
                var mw = n.MirrorWater(); bool seen = false;
                if (mw == null) seen = n.WaterIn(viewRect);
                else foreach (var b in mw) if (sceneCam == null || GeometryUtility.TestPlanesAABB(mirPlanes, b)) { seen = true; break; }
                if (seen) { waterSeen = n; if (n == loc) break; }
            }
            foreach (var n in outdoor)
            {
                bool on = n == loc || Core(n).Overlaps(viewRect);          // (only what can come into view: each location switched on costs its shadows and its characters)
                if (n.Active != on) n.SetActive(on);
            }
            // the light: each location weighs by how deep the hero is in it (a 4 m blend across each seam)
            float wsum = 0; Color sky = Color.black, eq = Color.black, gnd = Color.black; float moon = 0, hl = 0, ex = 0;
            foreach (var n in outdoor)
            {
                float d = RectDist(Core(n), p2), inside = Core(n).Contains(p2) ? Mathf.Min(Mathf.Min(p2.x - Core(n).xMin, Core(n).xMax - p2.x), Mathf.Min(p2.y - Core(n).yMin, Core(n).yMax - p2.y)) : -d;
                float w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-2f, 2f, inside));
                if (w <= 0) continue;
                wsum += w; sky += n.ambSky * w; eq += n.ambEq * w; gnd += n.ambGround * w; moon += n.moonK * w; hl += n.heroLightK * w; ex += n.exposure * w;
            }
            if (wsum > 0)
            {
                sky /= wsum; eq /= wsum; gnd /= wsum; moon /= wsum; hl /= wsum; ex /= wsum;
                // the time of day, the season and the weather over it (night, summer and a clear sky leave it as it was)
                bool open=loc!=cave && !(loc is Mockup mu && mu.Underground);
                WeatherFrame(Time.deltaTime,open);
                if(!open)
                {
                    SetAmbient(sky,eq,gnd);
                    if(moonLight!=null) moonLight.enabled=false;
                    heroLight.intensity=hl; ascii.exposure=ex;
                    return;
                }
                Color atn = skyS.ambTint * skyS.ambK;
                SetAmbient(sky * atn, eq * atn, gnd * atn);
                if (moonLight != null)
                {
                    moonLight.intensity = skyS.sunK * moon; moonLight.enabled = moon > 0.02f && moonLight.intensity > 0.01f;
                    moonLight.color = skyS.sunCol; moonLight.transform.rotation = Quaternion.LookRotation(-skyS.sunDir);
                }
                heroLight.intensity = hl * skyS.heroK; ascii.exposure = ex * skyS.expK;

            }
        }
        /// all the armour lies in new places every time the hero comes into the world (the places themselves stay)
        void RespawnPiles()
        {
            var R = new System.Random(System.Environment.TickCount);
            foreach (var l in outdoor)
            {
                var L = l;
                NatureLib.RespawnPiles(L, mats, 4f, (x, z, r) =>
                {
                    foreach (var c in L.colliders)
                        if (c.circle ? (new Vector2(x - c.x, z - c.z)).magnitude < c.r + r + 0.3f : (x > c.minx - r && x < c.maxx + r && z > c.minz - r && z < c.maxz + r)) return false;
                    if (L.InWater(x, z) || L.SpeedK(x, z) < 0.9f) return false;
                    var w = new Vector2(x + L.origin.x, z + L.origin.z);
                    return Core(L).Contains(w) && RectDist(new Rect(Core(L).xMin + 1, Core(L).yMin + 1, Core(L).width - 2, Core(L).height - 2), w) <= 0;
                }, R);
            }
        }
        /// through the inn's door: the picture is "retyped" from the door outwards, the other place comes in behind it
        void Reprint(System.Action go)
        {
            Vector2 uv = new Vector2(0.5f, 0.5f);
            if (sceneCam != null) { var v = sceneCam.WorldToViewportPoint(pos + Vector3.up * 0.9f); uv = new Vector2(v.x, v.y); }
            if (ascii != null) ascii.StartReprint(uv);
            go();
        }
        void Doors(float dt)
        {
            if (doorCd > 0) { doorCd -= dt; return; }
            if (loc == field && pos.x > Field.DOOR_X - 0.1f && Mathf.Abs(pos.z) < 1.1f)
            { doorCd = 1.5f; Reprint(() => { EnterWorld(0, new Vector3(0, 0, Tavern.ExitPoint.y - 1.3f)); player.heading = Mathf.PI; ShowToast("Трактир «Пьяный дракон»"); }); }
            else if (loc == tavern && (new Vector2(pos.x, pos.z) - Tavern.ExitPoint).magnitude < 0.75f)
            { doorCd = 1.5f; Reprint(() => { EnterWorld(1, new Vector3(Field.DOOR_X - 1.4f, 0, 0)); player.heading = -Mathf.PI / 2; ShowToast("Поляна"); }); }
        }
        void SetupWorld()
        {
            tavern = Tavern.Build(mats);
            GlyphLayer.Build(tavern.root);
            if (worldLightsRoot == null) SetupWorldLights();
            bartenderChar = Character.Build(new CharConfig { sex = 'm', build = 3, height = 178, armor = "cloth", weapon = "none" }, actorMats, "Bartender");
            bartenderChar.go.transform.position = tavern.bartender;
            GlyphLayer.Build(bartenderChar.go);
            bartender = new MotionActor(bartenderChar);
            tavern.colliders.Add(Collider2.Circle(tavern.bartender.x, tavern.bartender.z, 0.3f));
            CollectGlows(tavern.root);
        }

        // ---------- config ----------
        void LoadCfg()
        {
            var s = PlayerPrefs.GetString("ascii_hero3d", "");
            var p = s.Split('|');
            if (p.Length == 5)
            {
                cfg.sex = p[0] == "f" ? 'f' : 'm'; int b; if (int.TryParse(p[1], out b)) cfg.build = Mathf.Clamp(b, 0, 3);
                float h; if (float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out h)) cfg.height = Mathf.Clamp(h, 150, 200);
                foreach (var a in Character.ARMORS) if (a[0] == p[3]) cfg.armor = p[3];
                foreach (var w in Character.WEAPONS) if (w[0] == p[4]) cfg.weapon = p[4];
            }
            // body customisation: "sex;v0;v1;..." (dropped if it was saved for the other sex or another parameter set)
            cfg.body = null;
            var bs = PlayerPrefs.GetString("ascii_hero_body", "").Split(';');
            if (bs.Length == Body.N + 1 && bs[0] == cfg.sex.ToString())
            {
                var b = new float[Body.N]; bool ok = true;
                for (int i = 0; i < Body.N; i++) ok &= float.TryParse(bs[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out b[i]);
                if (ok) cfg.body = b;
            }
            if (cfg.body == null) ResetBody();
            cfg.body[Body.Ix("height")] = cfg.height;
        }
        void ResetBody()
        {
            cfg.body = Body.Defaults(cfg.sex); cfg.body[Body.Ix("height")] = cfg.height;
            cfg.body[Body.Ix("weight")] = Mathf.Round(Body.DefaultWeight(cfg.sex, cfg.height));
        }
        void SaveCfg()
        {
            if (lan!=null) return;
            PlayerPrefs.SetString("ascii_hero3d", cfg.sex + "|" + cfg.build + "|" + cfg.height.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + cfg.armor + "|" + cfg.weapon);
            if (cfg.body != null)
            {
                var sb = new System.Text.StringBuilder(cfg.sex.ToString());
                foreach (var x in cfg.body) sb.Append(';').Append(x.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                PlayerPrefs.SetString("ascii_hero_body", sb.ToString());
            }
            PlayerPrefs.Save();
        }
        void SetSex(char s) { if (cfg.sex != s) { cfg.sex = s; cfg.height = s == 'f' ? 167 : 180; ResetBody(); presetIx = 2; rebuildPending = true; SaveCfg(); } }
        void SetBuild(int b) { if (cfg.build != b) { cfg.build = b; rebuildPending = true; SaveCfg(); } }
        void SetArmor(string a) { if (cfg.armor != a) { cfg.armor = a; rebuildPending = true; SaveCfg(); } }
        void SetWeapon(string w) { if (cfg.weapon != w) { cfg.weapon = w; rebuildPending = true; SaveCfg(); } }
        void SetHeight(float h)
        {
            h = setDev ? Mathf.Clamp(Mathf.Round(h), Body.DevMin(0), Body.DevMax(0)) : Mathf.Clamp(Mathf.Round(h), Body.ALL[0].min, Body.ALL[0].max);
            if (h == cfg.height) return;
            cfg.height = h; if (cfg.body != null) cfg.body[0] = h;
            if (hero != null) { hero.cfg.height = h; hero.ApplyHeight(); }
            bodyDirty = true;      // (the weight maps to the build relative to the height)
        }
        void Randomize()
        {
            cfg.sex = Random.value < 0.5f ? 'm' : 'f';
            cfg.height = Mathf.Round((cfg.sex == 'f' ? 155 : 168) + Random.value * 28);
            cfg.build = Random.Range(0, 4);
            ResetBody();
            for (int i = 1; i < Body.N; i++)
            {   // a plausible person: around the defaults, now and then further out
                var bp = Body.ALL[i]; float d = Body.Def(i, cfg.sex), g = (Random.value + Random.value + Random.value - 1.5f) / 1.5f;
                cfg.body[i] = Mathf.Clamp(d + g * (g > 0 ? bp.max - d : d - bp.min) * 0.6f, bp.min, bp.max);
            }
            cfg.body[Body.Ix("weight")] = Mathf.Round(Body.DefaultWeight(cfg.sex, cfg.height) * (0.8f + 0.5f * Random.value)); presetIx = -1;
            cfg.armor = Character.ARMORS[Random.Range(0, Character.ARMORS.Length)][0];
            cfg.weapon = Character.WEAPONS[Random.Range(0, Character.WEAPONS.Length)][0];
            rebuildPending = true; SaveCfg();
        }

        void Rebuild()
        {
            if (hero != null) { ResetCommands(); Destroy(hero.go); }
            var hc = cfg.Clone(); hc.shadow = true;       // the hero is a shadow wearing armour
            hero = Character.Build(hc, actorMats, "Hero");
            var worn = new HashSet<Renderer>();
            if (hc.armor == "plate")
            {
                foreach (var r in hero.go.GetComponentsInChildren<Renderer>())
                {
                    if (r.transform == hero.skirt || r.sharedMaterial == actorMats["SHADOW"] || r.sharedMaterial == actorMats["EYE"]) continue;
                    if (hero.weapon != null && r.transform.IsChildOf(hero.weapon)) continue;
                    if (hero.weaponL != null && r.transform.IsChildOf(hero.weaponL)) continue;
                    if (hero.shield != null && r.transform.IsChildOf(hero.shield)) continue;
                    worn.Add(r);
                }
            }
            var flying = hc.armor == "plate" ? hero.BuildFlightArmour() : new List<Renderer>();
            var shadow = hc.armor == "plate" ? hero.BuildDashShadow() : null;
            hero.glyphs = GlyphLayer.Build(hero.go, Character.LimbOfBone());
            wornKnight.Clear(); flyingKnight.Clear(); flightShadow.Clear();
            void AddPair(Renderer r, List<Renderer> list)
            {
                list.Add(r);
                if (GlyphLayer.pairs.TryGetValue(r, out var glyph) && glyph != null) list.Add(glyph);
            }
            foreach (var r in worn) AddPair(r, wornKnight);
            foreach (var r in flying) AddPair(r, flyingKnight);
            knightShadow = shadow;
            if (shadow != null) AddPair(shadow, flightShadow);
            showingFlight = null;
            ShowFlightArmour(world && dashShifted && dashT < dashSettle);
            // armour pieces (every shell, the weapon, the shield...) can be offset on their own: the dash sends the shadow ahead and the armour after it
            defaultPieces.Clear();
            knightCape.Clear(); knightWeapon.Clear(); knightWeaponL.Clear(); knightShield.Clear();
            {
                var byKey = new Dictionary<Object, Piece>();
                foreach (var kv in GlyphLayer.pairs)
                {
                    var r = kv.Key; var sm = r.sharedMaterial;
                    if (worn.Contains(r)) continue;
                    if (hc.armor == "plate")
                    {
                        List<Renderer> companion = r.transform == hero.skirt ? knightCape
                            : hero.weapon != null && r.transform.IsChildOf(hero.weapon) ? knightWeapon
                            : hero.weaponL != null && r.transform.IsChildOf(hero.weaponL) ? knightWeaponL
                            : hero.shield != null && r.transform.IsChildOf(hero.shield) ? knightShield : null;
                        if (companion != null) { AddPair(r, companion); continue; }
                    }
                    if (sm == actorMats["SHADOW"] || sm == actorMats["EYE"]) continue;
                    Object key = r is SkinnedMeshRenderer ? (Object)r : r.transform.parent;
                    string kind = sm == actorMats["CHAIN"] ? "chain" : (cfg.armor == "robe" && (sm == actorMats["ROBE"] || sm == actorMats["ROBED"])) || r.transform == hero.skirt || sm == actorMats["CAPE"] ? "robe" : "";
                    Piece pc; if (!byKey.TryGetValue(key, out pc)) { pc = new Piece { kind = kind }; byKey[key] = pc; defaultPieces.Add(pc); }
                    pc.rs.Add(r); if (kv.Value != null) pc.rs.Add(kv.Value);
                }
            }
            foreach (var r in flying)
                if (!GlyphLayer.pairs.ContainsKey(r)) { var piece = new Piece(); piece.rs.Add(r); defaultPieces.Add(piece); }
            // the robe's skirt is simulated cloth
            cloak = null; cloakRs.Clear();
            previewClothActive = false;
            if (hero.skirt != null)
            {
                cloak = hero.capeRest != null ? (ICloth)new CapeSim(hero) : new Cloak(hero);
                var sr = hero.skirt.GetComponent<Renderer>(); Renderer gr;
                if (sr != null) { cloakRs.Add(sr); if (GlyphLayer.pairs.TryGetValue(sr, out gr) && gr != null) cloakRs.Add(gr); }
            }
            player = new MotionActor(hero) { playerControlled = true, floorHeight=GroundAt, heroActions=true };
            player.useMM = animMode == 1;
            player.SetLimbs(limbs);
            if (useAnimator && locoCtrl != null)
            {
                player.driver = AnimatorDriver.Attach(hero.go, locoCtrl);
                player.maxSpeed = Mathf.Max(3.0f, player.driver.sprintSpeed);
            }
            if (world) { hero.go.transform.position = pos; hero.go.transform.rotation = Quaternion.Euler(0, player.heading * Mathf.Rad2Deg, 0); }
            RefreshOutfit();
        }

        // ---------- modes ----------
        void EnterWorld(bool toField = false) { EnterWorld(toField ? 1 : 0); }
        /// 0 the tavern, 1 the test field, 2 the cave
        /// where: 0 tavern, 1 field, 2 cave, 3 forest; at: where the hero appears (world), else the location's spawn
        void EnterWorld(int where) { EnterWorld(where, null); }
        void EnterWorld(int where, Vector3? at)
        {
            SaveCfg(); StoryHide();
            try
            {
                if (where == 0) { if (tavern == null) SetupWorld(); }
                else SetupOutdoor();
            }
            catch (System.Exception e) { Debug.LogException(e); return; }
            bool wasOut = world && outdoor.Contains(loc);
            world = true; loc = where == 1 ? (Location)field : where == 2 ? (Location)cave : where == 3 ? (Location)forest : tavern;
            if (tavern != null) { tavern.SetActive(where == 0); bartenderChar.go.SetActive(where == 0); }
            foreach (var l in outdoor) l.SetActive(false);
            if (where != 0 && !wasOut) RespawnPiles();
            worldLightsRoot.SetActive(true); editorRoot.SetActive(false);
            pos = at ?? loc.SpawnW; heroTrail = pos; player.heading = Mathf.PI; player.ResetSim(); player.noLock = false; WeatherEnter();
            hero.go.transform.position = pos; hero.go.transform.rotation = Quaternion.Euler(0, 180, 0);
            camTgt = new Vector3(pos.x, 0.6f, pos.z);
            worldViewAngle = IdleViewAngle; sceneCam.fieldOfView = worldViewAngle; ascii.exposure = 1.3f; ascii.actorBoost = 1; Shader.SetGlobalFloat("_AsciiLod", ISO_LOD); Shader.SetGlobalFloat("_GlyphFarRef", GlyphFar);
            SetShadowDistance(26);      // (the view reaches about 21 m from the camera; a shorter range keeps the shadow map sharp at half its old size)
            if (where == 0)
            {
                if (moonLight != null) { moonLight.enabled = true; moonLight.intensity = 0.3f; }
                heroLight.intensity = 1.6f; Sky.Neutral(); if (precipGo != null) precipGo.SetActive(false);
                if (moonLight != null) { moonLight.color = Mats.Hex(0x8aa6ff); moonLight.transform.rotation = Quaternion.LookRotation(-new Vector3(-0.12f, 0.788f, -0.604f).normalized); }
                SetAmbient(Mats.Hex(0x50465a) * 0.45f, Mats.Hex(0x342b32) * 0.45f, Mats.Hex(0x18100a) * 0.45f);
                if (at == null) ShowToast("Трактир «Пьяный дракон»");
            }
            else
            {
                UpdateOutdoor(true);
                if (at == null) ShowToast(where == 1 ? "Поляна\nНа востоке трактир, на западе лес" : where == 2 ? "Пещеры\nВыход на юг, в лес" : "Лес\nНа севере вход в пещеру, на востоке поляна");
            }
        }
        void AddRipple(float x, float z, float a) { ripples[rippleIx] = new Vector4(x, z, tNow, a); rippleIx = (rippleIx + 1) % ripples.Length; }
        void LeaveWorld()
        {
            devArmourOpen=false;
            ResetMagicView();
            StoryHide();
            world = false;
            if (tavern != null) { tavern.SetActive(false); bartenderChar.go.SetActive(false); }
            foreach (var l in outdoor) l.SetActive(false);
            worldLightsRoot.SetActive(false); editorRoot.SetActive(true);
            Shader.SetGlobalVector("_AsciiHeroA", new Vector4(0, -99, 0, 0)); Shader.SetGlobalVector("_AsciiHeroB", new Vector4(0, -99, 0, 0)); Shader.SetGlobalVector("_AsciiHeroVel", Vector4.zero);
            Shader.SetGlobalFloat("_GrassActorCount", 0);
            for (int i = 0; i < 4; i++) pushPts[i] = FAR; Shader.SetGlobalVectorArray("_AsciiPush", pushPts);
            hero.go.transform.position = Vector3.zero; hero.go.transform.rotation = Quaternion.identity;
            player.speed = 0; player.heading = 0; player.ResetSim(); lockOn = false;
            sceneCam.fieldOfView = 36; ascii.exposure = 1; ascii.actorBoost = 0; Shader.SetGlobalFloat("_AsciiLod", 1); Shader.SetGlobalFloat("_GlyphFarRef", 0);
            ApplyEditorAmbient();
            SetShadowDistance(14);
            EndArmorTest();
        }
        void ApplyEditorAmbient() { WeatherOff(); Sky.Neutral(); SetAmbient(Mats.Hex(0xc8d4ff) * 0.3f, Mats.Hex(0x7c7c8c) * 0.3f, Mats.Hex(0x302418) * 0.3f); }
        static void SetAmbient(Color sky, Color equator, Color ground)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = equator; RenderSettings.ambientGroundColor = ground;
            // URP reads the ambient probe; build it from the three colours (linear values)
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(((sky + equator + ground) / 3f).linear);
            sh.AddDirectionalLight(Vector3.up, ((sky - ground) * 0.5f).linear, 1f);
            RenderSettings.ambientProbe = sh;
        }
        static float shadowBase = 14, shadowScale = 1;
        static void SetShadowDistance(float d)
        {
            shadowBase = d; d *= shadowScale;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null) urp.shadowDistance = d; else QualitySettings.shadowDistance = d;
        }

        // ---------- main menu and settings ----------
        bool inMenu = true, confirmNew; int menuPage;   // 0 main, 1 settings, 2 developers
        int setQuality, setGrass, setRes, setFps, setMusic, setSound; bool setBloom, setShowFps, setOutline = true;
        static readonly string[] QUALITY = { "Низкое", "Среднее", "Высокое" };
        static readonly int[] GRASS = { 0, 25, 50, 75, 100 }, RES = { 50, 67, 75, 85, 100 }, FPS = { 30, 60, 90, 120 };
        bool showMagicCredits;
        static readonly string[] MagicCredits = {
            "Звуки заклинаний обработаны и сведены для AsciiHero",
            "",
            "Fantasy SFX Pack Vol 1 — JC Sounds",
            "opengameart.org/content/jc-sounds-fantasy-sfx-pack-vol-1",
            "Free Cinematic Sound Effects — Gregor Quendel",
            "opengameart.org/content/free-cinematic-sound-effects",
            "CC BY 4.0  ·  creativecommons.org/licenses/by/4.0/",
            "",
            "Magic — SpritePilot",
            "spritepilot.com/free-game-assets/sound-effects/magic",
            "6 Short water splashes — ezwa, монтаж qubodup",
            "opengameart.org/content/6-short-water-splashes",
            "CC0  ·  creativecommons.org/publicdomain/zero/1.0/"
        };
        static readonly string[] DEVELOPERS = { "Программисты: OBLOGO и kotovski264", "", "Анимация ходьбы и передвижения в бою: набор 100STYLE —", "I. Mason, S. Starke, T. Komura (CC BY 4.0)", "", "Скелеты в пещере: BodyParts3D, DBCLS —", "© The Database Center for Life Science (CC BY 4.0)", "",
            "Движения · адаптация Motiondataset 1 и 2 © 2022 Bandai Namco Research Inc.",
            "github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset",
            "CC BY-NC 4.0 · creativecommons.org/licenses/by-nc/4.0/",
            "Звуки: Kenney (CC0); freesound: felix.blume, inchadney, sengjinn, BlueDelta, straget (CC0);",
            "mystiscool, Corsica_S, D W, inchadney, gregswinford, Benboncan (CC BY);", "шаги по воде: Citadel Station 13 (CC BY-SA 3.0)", "",
            "Голова крысолюда: модель rat из набора 3moji (CC BY-SA 4.0), изменена", "Анимации сцен и падения: CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu)",
            "Капюшоны и шлем крысолюдов, плащ: KayKit, Kay Lousberg (CC0)",
            "Существа по мотивам D&D 5e (SRD, OGL 1.0a / CC BY 4.0), ратфолк — Tome of Beasts",
            "Иконки вещей: game-icons.net — Lorc, Delapouite, Sbed (CC BY 3.0), перерисованы символами", "Озвучка: Voicebox (jamiepine/voicebox, MIT)" };
        void LoadSettings()
        {
            bool phone = Application.isMobilePlatform;
            setQuality = PlayerPrefs.GetInt("set_quality", phone ? 1 : 2); setGrass = PlayerPrefs.GetInt("set_grass", 4); setRes = PlayerPrefs.GetInt("set_res", 3);
            if (PlayerPrefs.GetInt("set_res_v072", 0) == 0) { PlayerPrefs.SetInt("set_res_v072", 1); if (setRes == 4) { setRes = 3; PlayerPrefs.SetInt("set_res", 3); } PlayerPrefs.Save(); }      // 0.72: 85 % by default (the load test: 100 % costs ~2-2.5 ms of GPU on a 2340-wide phone, hardly seen)
            setFps = PlayerPrefs.GetInt("set_fps", 1); setBloom = PlayerPrefs.GetInt("set_bloom", 1) == 1; setShowFps = PlayerPrefs.GetInt("set_showfps", 0) == 1;
            setMusic = PlayerPrefs.GetInt("set_music", 70); setSound = PlayerPrefs.GetInt("set_sound", 80); setDev = PlayerPrefs.GetInt("set_dev", 0) == 1; setOutline = PlayerPrefs.GetInt("set_outline", 1) == 1;
        }
        void ApplySettings(bool save = true)
        {
            setQuality = Mathf.Clamp(setQuality, 0, 2); setGrass = Mathf.Clamp(setGrass, 0, GRASS.Length - 1); setRes = Mathf.Clamp(setRes, 0, RES.Length - 1);
            setFps = Mathf.Clamp(setFps, 0, FPS.Length - 1); setMusic = Mathf.Clamp(setMusic, 0, 100); setSound = Mathf.Clamp(setSound, 0, 100);
            if (save)
            {
                PlayerPrefs.SetInt("set_quality", setQuality); PlayerPrefs.SetInt("set_grass", setGrass); PlayerPrefs.SetInt("set_res", setRes); PlayerPrefs.SetInt("set_fps", setFps);
                PlayerPrefs.SetInt("set_bloom", setBloom ? 1 : 0); PlayerPrefs.SetInt("set_showfps", setShowFps ? 1 : 0);
                PlayerPrefs.SetInt("set_music", setMusic); PlayerPrefs.SetInt("set_sound", setSound); PlayerPrefs.SetInt("set_dev", setDev ? 1 : 0); PlayerPrefs.SetInt("set_outline", setOutline ? 1 : 0); PlayerPrefs.Save();
            }
            Application.targetFrameRate = FPS[setFps];
            Shader.SetGlobalFloat("_AsciiGrassThin", 1 - GRASS[setGrass] / 100f);
            if (ascii != null && !setDev) ascii.plain = false;
            if (ascii != null) { ascii.bloom = setBloom ? 0.32f : 0f; ascii.fullLit = false; ascii.litDiv = setQuality == 0 ? 3 : 2; ascii.outline = setOutline; }
            shadowScale = setQuality == 0 ? 0f : setQuality == 1 ? 0.85f : 1f; SetShadowDistance(shadowBase);
            AudioListener.volume = setSound / 100f;
            // rendering resolution: a share of the display's own resolution (100 % = the most the device can show)
            int sw = Display.main.systemWidth, sh = Display.main.systemHeight; if (sw <= 0 || sh <= 0) { sw = Screen.currentResolution.width; sh = Screen.currentResolution.height; }
            bool land = Screen.width >= Screen.height; int big = Mathf.Max(sw, sh), small = Mathf.Min(sw, sh);
            float f = RES[setRes] / 100f; int tw = Mathf.RoundToInt((land ? big : small) * f), th = Mathf.RoundToInt((land ? small : big) * f);
            if (!Cine && (Mathf.Abs(Screen.width - tw) > 2 || Mathf.Abs(Screen.height - th) > 2)) Screen.SetResolution(tw, th, FullScreenMode.FullScreenWindow);
            ApplyGlyphQuality();
        }
        Material landMat;
        /// the main menu's background: a night landscape in characters (Hidden/AsciiHero/Landscape), alive
        void MenuLandscape(float W, float H)
        {
            if (landMat == null) { var sh = Shader.Find("Hidden/AsciiHero/Landscape"); if (sh != null) landMat = new Material(sh); }
            if (landMat == null) { Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.01f, 0.02f, 1)); return; }
            float cw = Mathf.Max(5, 7.5f * k), ch = cw * 1.65f;
            landMat.SetVector("_LScreen", new Vector4(W, H, cw, ch)); landMat.SetFloat("_LT", Time.unscaledTime);
            Graphics.DrawTexture(new Rect(0, 0, W, H), texWhite, landMat);
        }
        void MenuUI(float W, float H)
        {
            // (in the world the settings lie on their cloud of smoke over the game, no square behind them)
            float cx = W / 2, top = safe.y + 30 * k, bottom = safe.yMax - 10 * k;
            if (menuPage != 0)
            {   // the pages lie on a cloud of smoke, their buttons part of it; 'back' is a puff of its own, left of the cloud
                Smoke(new Rect(cx - 300 * k, top + 30 * k, 600 * k, bottom - top - 30 * k), false, 0, 0.95f);
                if (Button(new Rect(cx - 300 * k - 120 * k, top + 46 * k, 104 * k, 30 * k), "< НАЗАД")) { if (menuPage==LanMenu) { if (LanHandOffAndLeave()) return; LanClose(false); } menuPage = 0; menuFromWorld = false; return; }
                smokeFlat = true;
            }
            GUI.Label(new Rect(cx - 250 * k, top, 500 * k, 50 * k), "ASCII HERO", sBig);
            if (menuPage==LanMenu) { LanMenuUI(cx,top,bottom); return; }
            if (menuPage == 0)
            {
                float bw = 230 * k, bh = 40 * k, y = top + 80 * k;
                if (saveInfoDirty) RefreshSaveInfo();
                bool any = autoHas; foreach (var hs in saveHas) any |= hs;
                if (confirmNew) { NewGameConfirm(cx, y, bw, bh); return; }
                if (any)
                {   // a game is going: go on with the newest save, or start again (asked first)
                    float hw = (bw - 8 * k) / 2;
                    if (Button(new Rect(cx - bw / 2, y, hw, bh), "ПРОДОЛЖИТЬ")) { int ns = NewestSave(); if (ns != -2) LoadGame(ns); }
                    if (Button(new Rect(cx - bw / 2 + hw + 8 * k, y, hw, bh), "НОВАЯ ИГРА")) confirmNew = true;
                }
                else if (Button(new Rect(cx - bw / 2, y, bw, bh), "ИГРАТЬ")) NewGame();
                if (setDev && Button(new Rect(cx + bw / 2 + 10 * k, y, 120 * k, bh), "ТЕСТ. МИР", false, sSmallBtn())) inMenu = false;
                if (Button(new Rect(cx - bw / 2, y + bh + 12 * k, bw, bh), "ИГРАТЬ ПО СЕТИ")) { menuPage=LanMenu; lanStatus=""; }
                if (Button(new Rect(cx + bw / 2 + 12*k, y + bh + 12*k, bw*.72f, bh), "СОХРАНЕНИЯ",false,sSmallBtn())) { menuPage = 3; saveMode = 0; saveInfoDirty = true; }
                if (Button(new Rect(cx - bw / 2, y + 2 * (bh + 12 * k), bw, bh), "НАСТРОЙКИ")) menuPage = 1;
                if (Button(new Rect(cx + bw / 2 + 12*k, y + 2 * (bh + 12*k), bw*.72f, bh), "ТЕСТ БРОНИ",false,sSmallBtn())) StartArmorTest();
                if (Button(new Rect(cx - bw / 2, y + 3 * (bh + 12 * k), bw, bh), "БЕСТИАРИЙ")) { menuPage = 4; bestScroll = 0; }
                if (Button(new Rect(cx + bw / 2 + 12*k, y + 3 * (bh + 12*k), bw*.72f, bh), "СИНЕМАТИК",false,sSmallBtn())) StartFilm();
                if (Button(new Rect(cx - bw / 2, y + 4 * (bh + 12 * k), bw, bh), "ВЫХОД")) Application.Quit();
                if (Button(new Rect(safe.xMax - 124 * k, bottom - 26 * k, 114 * k, 24 * k), "Разработчики")) {showMagicCredits=false; menuPage=2;}
                GUI.Label(new Rect(safe.x + 10 * k, bottom - 22 * k, 200 * k, 22 * k), VERSION, sSmall);
                return;
            }
            float pw = 460 * k, x0 = cx - pw / 2, y0 = top + 56 * k;
            if (menuPage == 3) { SavesUI(cx, top, bottom); return; }
            if (menuPage == 4) { BestiaryUI(x0, y0, pw, bottom); return; }
            if (menuPage == 2)
            {
                GUI.Label(new Rect(x0, y0, pw, 22 * k), showMagicCredits ? "ЗВУКИ МАГИИ" : "РАЗРАБОТЧИКИ", sTitle);
                if (Button(new Rect(x0 + pw - 132*k, y0, 132*k, 24*k), showMagicCredits ? "Команда" : "Звуки магии"))
                    showMagicCredits=!showMagicCredits;
                var credits=showMagicCredits ? MagicCredits : DEVELOPERS;
                float spacing=Mathf.Min(24*k,(bottom-y0-28*k)/credits.Length);
                for (int i=0; i<credits.Length; ++i)
                    GUI.Label(new Rect(cx-285*k, y0+28*k+spacing*i, 570*k, spacing), credits[i], sBadge);
                return;
            }
            y0 = top + 46 * k;
            GUI.Label(new Rect(x0, y0, pw, 22 * k), "НАСТРОЙКИ", sTitle);

            float rh = Mathf.Min(25 * k, (bottom - 34 * k - (y0 + 26 * k)) / 11f), y1 = y0 + 26 * k; int row = 0; bool changed = false;
            void Row(string name, string value, System.Action dec, System.Action inc)
            {
                float yy = y1 + row * rh; row++;
                GUI.Label(new Rect(x0, yy + 2 * k, 210 * k, rh), name, sBadge);
                if (Button(new Rect(x0 + 220 * k, yy, 34 * k, rh - 3 * k), "<")) { dec(); changed = true; }
                GUI.Label(new Rect(x0 + 258 * k, yy, 160 * k, rh - 3 * k), value, sBtn);
                if (Button(new Rect(x0 + 422 * k, yy, 34 * k, rh - 3 * k), ">")) { inc(); changed = true; }
            }
            void Preset(int p) { p = Mathf.Clamp(p, 0, 2); if (p == setQuality) return; ApplyPreset(p); if (worldBuilt) ShowToast("Плотность символов на пейзаже изменится после перезапуска игры"); }
            Row("Качество изображения", QUALITY[setQuality], () => Preset(setQuality - 1), () => Preset(setQuality + 1));      // (a preset: grass, resolution, glow, outlines and the frame limit with it)
            Row("Растительность", GRASS[setGrass] + " %", () => setGrass--, () => setGrass++);
            Row("Разрешение", RES[setRes] + " %" + (setRes == RES.Length - 1 ? " (макс.)" : ""), () => setRes--, () => setRes++);
            Row("Свечение", setBloom ? "вкл" : "выкл", () => setBloom = !setBloom, () => setBloom = !setBloom);
            Row("Обводка предметов", setOutline ? "вкл" : "выкл", () => setOutline = !setOutline, () => setOutline = !setOutline);
            Row("Ограничение кадров", FPS[setFps] + " к/с", () => setFps--, () => setFps++);
            Row("Показывать FPS и время кадра", setShowFps ? "да" : "нет", () => setShowFps = !setShowFps, () => setShowFps = !setShowFps);
            Row("Громкость музыки", setMusic + " %", () => setMusic -= 10, () => setMusic += 10);
            Row("Громкость звуков", setSound + " %", () => setSound -= 10, () => setSound += 10);
            Row("Режим разработчика", setDev ? "вкл" : "выкл", () => setDev = !setDev, () => setDev = !setDev);
            if (changed) ApplySettings();
            if (Button(new Rect(x0, y1 + row * rh + 4 * k, pw, 26 * k), "ТЕСТ НАГРУЗКИ: БИОМЫ И ПОГОДА (около 3 мин, результат — в логе)")) StartPerfTest();
        }

        // ---------- the load test ----------
        // Runs on the device in two parts.
        //   1. Every biome in turn (the meadow, the forest, the cave, the tavern and the eight others): the hero is put
        //      at its spawn and walks a small circle (the camera, the animation, the grass and the water all move)
        //      with everything on; for each: mean and worst frame, the share of frames over 1/60 s, CPU and GPU times,
        //      the characters in the scene and how many locations are switched on round it.
        //   2. In the heaviest biome: everything on, then one part off at a time - what each part of the frame costs.
        //   3. In the same biome: the sky - the times of day, rain and snow at each strength, a downpour by day - what
        //      the weather costs against a clear night. (Parts 1 and 2 run under a clear summer night, as the game was
        //      measured before the sky; the player's sky is put back at the end.)
        // At the end a table: every biome with its result and whether it holds 60 and 30 frames a second.
        static readonly string[] PERF = { "всё включено", "без травы", "без символов (только 3D-сцена)", "без героя", "без анимации и ткани", "без теней", "без свечения",
            "без интерфейса", "без обводки", "с отдельной камерой глубины (как до 0.35)", "герой: все символы (как в 0.34)", "разрешение 67 %", "герой без слоя символов", "без деревьев, камней и брони (только земля и трава)", "символы вдали без прореживания (как до 0.72)" };
        // part 3: name, time of day, season, precipitation, its strength
        static readonly (string n, int tod, int season, bool pr, int lvl)[] PERF_SKY = {
            ("ночь, лето, ясно (база)", 3, 1, false, 1), ("утро, ясно", 0, 1, false, 1), ("день, ясно", 1, 1, false, 1), ("вечер, ясно", 2, 1, false, 1),
            ("ночь, дождь лёгкий", 3, 1, true, 0), ("ночь, дождь средний", 3, 1, true, 1), ("ночь, ливень с молниями", 3, 1, true, 2), ("день, ливень", 1, 1, true, 2),
            ("осень, дождь средний", 3, 2, true, 1), ("зима, без осадков (снег на земле)", 3, 3, false, 1),
            ("зима, снег лёгкий", 3, 3, true, 0), ("зима, снег средний", 3, 3, true, 1), ("зима, снег сильный", 3, 3, true, 2), ("день, зима, снег сильный", 1, 3, true, 2) };
        (int tod, int season, bool pr, int lvl) perfSkySaved; float perfSkyBase, perfSkyMs; Location perfSkyLoc;
        /// (the weather is the weather system's: the test sets it there, not on the sky, which the system overrides each frame)
        void PerfSky(int tod, int season, bool pr, int lvl)
        {
            skyS.tod = tod; skyS.season = season;
            foreach (var w in new[] { wxMain, wxMount }) { w.auto = false; if (pr) w.Start(lvl, 1e6f); else w.Stop(); }
            WeatherFrame(0.01f, true); skyS.Update(30f);     // (30 s at once: the sky settles before the measurement)
        }
        bool perfRun, perfNoAnim, perfNoGui, perfFullActors, perfWalk; int perfIx; float perfT, perfBase, pWorst; int pN, pFt, savedVsync;
        double pSum, pMain, pRender, pGpu, accU, accA, accG; readonly FrameTiming[] ftBuf = new FrameTiming[1];
        double fMain, fGpu; int fFt;
        static double Ms(long t0) { return (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
        // part 1: the biomes; part 2: the stages in the heaviest
        readonly List<Location> perfLocs = new List<Location>(); int perfPhase, perfLocIx; Location perfHeavy; float perfHeavyMs;
        class PerfRow { public string name; public float ms, worst, miss, gpu, main; public int glyphs, active; }
        readonly List<PerfRow> perfRows = new List<PerfRow>();
        string LocTitle(Location l)
        {
            if (l == tavern) return "Трактир"; if (l == field) return "Поляна"; if (l == forest) return "Лес"; if (l == cave) return "Пещера";
            var m = l as Mockup; return m != null ? m.title : "?";
        }
        /// put the hero in a location (at its spawn), switch on what is round it
        void PerfGo(Location l)
        {
            if (l == tavern) { EnterWorld(0); return; }
            if (!world || loc == tavern || !outdoor.Contains(loc)) EnterWorld(1);
            pos = l.SpawnW; heroTrail = pos; player.ResetSim();
            hero.go.transform.position = pos; camTgt = new Vector3(pos.x, 0.6f, pos.z);
            loc = l; UpdateOutdoor(true);
        }
        void StartPerfTest()
        {
            if (perfRun) return;
            inMenu = false; invOpen = false; menuFromWorld = false;
            // everything is built first (the world, the tavern): the building must not fall into a measurement
            try { SetupOutdoor(); if (tavern == null) SetupWorld(); } catch (System.Exception e) { Debug.LogException(e); }
            if (!world || loc != field) EnterWorld(true);
            if (!world) return;
            worldViewAngle = RunViewAngle; perfRun = true; perfIx = 0; PerfReset();
            perfSkySaved = (skyS.tod, skyS.season, wx.Falling, Mathf.Max(0, wx.level)); PerfSky(3, 1, false, 1);
            savedVsync = QualitySettings.vSyncCount; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 240;
            Debug.Log("ТЕСТ НАГРУЗКИ · " + VERSION + " · " + SystemInfo.deviceModel + " · " + SystemInfo.graphicsDeviceName + " · экран " + Screen.width + "×" + Screen.height +
                      " @" + Screen.currentResolution.refreshRateRatio.value.ToString("0") + " Гц · качество " + QUALITY[setQuality] + ", трава " + GRASS[setGrass] + " %, разрешение " + RES[setRes] + " %, ограничение в игре " + FPS[setFps] + " к/с (тест идёт без ограничения)");
            if (worldBuildMs > 0) Debug.Log("ТЕСТ · мир (все биомы) строился " + (worldBuildMs / 1000f).ToString("0.0") + " с · память: " + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576) + " МБ занято, " + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1048576) + " МБ взято у системы, графика " + (UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576) + " МБ");
            perfLocs.Clear(); perfRows.Clear();
            foreach (var l in outdoor) perfLocs.Add(l);
            perfLocs.Add(null);         // (null: the tavern, built when it is reached)
            // part 0: a quick round of every place first, not measured - the first time anything is shown the device
            // prepares its shaders and uploads its meshes (that cost 0.2 s a frame in the first place measured)
            perfPhase = 0; perfLocIx = 0; perfWalk = true; perfHeavy = null; perfHeavyMs = 0; perfSkyLoc = null; perfSkyMs = 0;
            PerfGo(perfLocs[0]);
        }
        int pMiss, pHitch; float perfBaseGpu;
        const float PERF_T1 = 5.5f, PERF_T2 = 4.2f;      // seconds per biome, per stage (the first 1.5 s settle and are not counted)
        void PerfReset() { pMiss = 0; pHitch = 0; perfT = 0; pSum = pMain = pRender = pGpu = accU = accA = accG = 0; pN = pFt = 0; pWorst = 0; }
        void PerfSet(int ix, bool on)
        {
            switch (ix)
            {
                case 1: Shader.SetGlobalFloat("_AsciiGrassThin", on ? 1f : 1 - GRASS[setGrass] / 100f); break;
                case 2: ascii.dbgNoGlyphs = on; break;
                case 3: if (hero != null) hero.go.SetActive(!on); break;
                case 4: perfNoAnim = on; break;
                case 5: if (on) { shadowScale = 0; SetShadowDistance(shadowBase); } else ApplySettings(false); break;
                case 6: ascii.dbgNoBloom = on; break;
                case 7: perfNoGui = on; break;
                case 8: ascii.outline = on ? false : setOutline; break;
                case 9: ascii.dbgForceND = on; break;
                case 10: perfFullActors = on; break;
                case 11: if (on) { int old = setRes; setRes = 1; ApplySettings(false); setRes = old; } else ApplySettings(false); break;
                case 12: if (hero != null) foreach (var r in hero.glyphs) if (r != null) r.enabled = !on; break;
                case 14: Shader.SetGlobalFloat("_GlyphFarRef", on ? 0f : GlyphFar); break;
                case 13: if (loc != null && loc.root != null) foreach (Transform c in loc.root.transform) if (c.name != "Ground" && c.name != "Grass" && c.name != "Path") c.gameObject.SetActive(!on); break;
            }
            if (perfRun) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 240; }
        }
        void PerfUpdate()
        {
            if (!perfRun) return;
            float udt = Time.unscaledDeltaTime; perfT += udt;
            if (perfT > 1.5f && udt > 0.5f) pHitch++;      // (a hitch of half a second or more: a switch or a load, not the scene's cost)
            else if (perfT > 1.5f)
            {
                pSum += udt * 1000.0; pN++; pWorst = Mathf.Max(pWorst, udt * 1000f); if (udt > 0.0185f) pMiss++;
                if (fFtFrame) { pMain += ftBuf[0].cpuMainThreadFrameTime; pRender += ftBuf[0].cpuRenderThreadFrameTime; pGpu += ftBuf[0].gpuFrameTime; pFt++; }
            }
            else { accU = accA = accG = 0; }
            if (perfPhase == 0)
            {   // the warm-up round: 0.8 s in each place
                if (perfT < 0.8f) return;
                perfLocIx++;
                if (perfLocIx < perfLocs.Count) { var nx = perfLocs[perfLocIx] ?? tavern; PerfGo(nx); PerfReset(); return; }
                System.GC.Collect();
                Debug.Log("ТЕСТ · прогрев: все места показаны по разу (шейдеры и сетки подготовлены), замеры начинаются");
                perfPhase = 1; perfLocIx = 0; PerfGo(perfLocs[0]); PerfReset(); return;
            }
            if (perfT < (perfPhase == 1 ? PERF_T1 : PERF_T2) || pN == 0) return;
            float ms = (float)(pSum / pN), miss = 100f * pMiss / pN;
            if (perfPhase == 1)
            {
                // ---- part 1: one biome done ----
                GlyphLayer.Recount();
                int act = 0; foreach (var l in outdoor) if (l.Active) act++;
                var row = new PerfRow { name = LocTitle(loc), ms = ms, worst = pWorst, miss = miss, gpu = pFt > 0 ? (float)(pGpu / pFt) : -1, main = pFt > 0 ? (float)(pMain / pFt) : -1, glyphs = GlyphLayer.count, active = loc == tavern ? 1 : act };
                perfRows.Add(row);
                string line = "ТЕСТ · " + row.name + ": " + ms.ToString("0.0") + " мс (" + (1000f / ms).ToString("0") + " к/с), худший кадр " + pWorst.ToString("0") + " мс, кадров дольше 1/60 с: " + miss.ToString("0") + " %";
                if (pFt > 0) line += " · главный поток " + (pMain / pFt).ToString("0.0") + ", поток отрисовки " + (pRender / pFt).ToString("0.0") + ", GPU " + (pGpu / pFt).ToString("0.0") + " мс";
                line += " · символов " + row.glyphs + " · включено локаций " + row.active + " · зеркало воды " + (ascii.waterOn ? "да" : "нет") + " · скрипты " + (accU / pN).ToString("0.00") + " мс";
                if (pHitch > 0) line += " · рывков от 0,5 с (не в счёт): " + pHitch;
                Debug.Log(line);
                if (ms > perfHeavyMs && loc != tavern) { perfHeavyMs = ms; perfHeavy = loc; }
                if (ms > perfSkyMs && loc != tavern && loc != cave) { perfSkyMs = ms; perfSkyLoc = loc; }      // (the weather: under the open sky)
                perfLocIx++;
                if (perfLocIx < perfLocs.Count)
                {
                    var next = perfLocs[perfLocIx];
                    if (next == null) { if (tavern == null) SetupWorld(); next = tavern; }
                    PerfGo(next); PerfReset(); return;
                }
                // part 2: the parts of the frame, in the heaviest biome
                Debug.Log("ТЕСТ · самый тяжёлый биом — " + LocTitle(perfHeavy) + ": по частям кадра");
                perfPhase = 2; perfIx = 0; PerfGo(perfHeavy); PerfReset(); return;
            }
            if (perfPhase == 3)
            {
                // ---- part 3: one sky done ----
                var sk = PERF_SKY[perfIx];
                if (perfIx == 0) perfSkyBase = ms;
                string lw = "ТЕСТ · погода · " + LocTitle(perfSkyLoc) + " · " + sk.n + ": " + ms.ToString("0.0") + " мс (" + (1000f / ms).ToString("0") + " к/с), худший кадр " + pWorst.ToString("0") + " мс, кадров дольше 1/60 с: " + miss.ToString("0") + " %";
                if (perfIx > 0) lw += ", к ясной ночи " + (ms - perfSkyBase).ToString("+0.0;-0.0") + " мс";
                if (pFt > 0) lw += " · главный поток " + (pMain / pFt).ToString("0.0") + ", GPU " + (pGpu / pFt).ToString("0.0") + " мс";
                lw += " · осадков в кадре " + (precipGo != null && precipGo.activeInHierarchy ? "да" : "нет");
                Debug.Log(lw);
                perfRows.Add(new PerfRow { name = "погода: " + sk.n, ms = ms, worst = pWorst, miss = miss, gpu = pFt > 0 ? (float)(pGpu / pFt) : -1, glyphs = GlyphLayer.count });
                perfIx++;
                if (perfIx < PERF_SKY.Length) { var nx = PERF_SKY[perfIx]; PerfSky(nx.tod, nx.season, nx.pr, nx.lvl); PerfGo(perfSkyLoc); PerfReset(); return; }
                PerfSky(perfSkySaved.tod, perfSkySaved.season, perfSkySaved.pr, perfSkySaved.lvl); wxMain.auto = wxMount.auto = true;
                foreach (var w in new[] { wxMain, wxMount }) if (w.Falling) w.Start(w.level, 240);      // (the player's weather goes on, for a while)
                PerfFinish(); return;
            }
            // ---- part 2: one stage done ----
            if (perfIx == 0) perfBase = ms;
            string ln = "ТЕСТ · " + LocTitle(perfHeavy) + " · " + PERF[perfIx] + ": " + ms.ToString("0.0") + " мс (" + (1000f / ms).ToString("0") + " к/с), худший кадр " + pWorst.ToString("0") + " мс";
            ln += ", кадров дольше 1/60 с: " + miss.ToString("0") + " %";
            if (perfIx > 0) ln += ", к базе " + (ms - perfBase).ToString("+0.0;-0.0") + " мс";
            if (pFt > 0) { float g = (float)(pGpu / pFt); if (perfIx == 0) perfBaseGpu = g; else ln += " (GPU " + (g - perfBaseGpu).ToString("+0.0;-0.0") + ")"; }
            if (pFt > 0) ln += " · главный поток " + (pMain / pFt).ToString("0.0") + ", поток отрисовки " + (pRender / pFt).ToString("0.0") + ", GPU " + (pGpu / pFt).ToString("0.0") + " мс";
            ln += " · скрипты: Update " + (accU / pN).ToString("0.00") + " (анимация и ткань " + (accA / pN).ToString("0.00") + "), интерфейс " + (accG / pN).ToString("0.00") + " мс";
            Debug.Log(ln);
            PerfSet(perfIx, false); perfIx++;
            if (perfIx < PERF.Length) { PerfGo(perfHeavy); PerfSet(perfIx, true); PerfReset(); return; }      // (back to the same spot for every stage)
            // part 3: the weather, in the same biome
            if (perfSkyLoc == null) perfSkyLoc = field;
            Debug.Log("ТЕСТ · погода и осадки в самом тяжёлом биоме под открытым небом — " + LocTitle(perfSkyLoc) + " (время суток, дождь и снег по силе)");
            perfPhase = 3; perfIx = 0; { var s0 = PERF_SKY[0]; PerfSky(s0.tod, s0.season, s0.pr, s0.lvl); } PerfGo(perfSkyLoc); PerfReset();
        }
        void PerfFinish()
        {
            // ---- the end: the table ----
            perfRun = false; perfWalk = false; QualitySettings.vSyncCount = savedVsync; ApplySettings(false);
            var sb = new System.Text.StringBuilder("ТЕСТ · ИТОГ по биомам и погоде (60 к/с = кадр до 16,7 мс; 30 к/с = до 33,3 мс):");
            int ok60 = 0, ok30 = 0;
            foreach (var r in perfRows)
            {
                bool a60 = r.ms <= 17.6f && r.miss < 12, a30 = r.ms <= 33.5f;      // (60: 57 frames a second or more, few frames over 1/60 s - a hair under 60 is not "30")
                if (a60) ok60++; if (a30) ok30++;
                sb.Append("\n  ").Append(a60 ? "[60] " : a30 ? "[30] " : "[<30] ").Append(r.name).Append(": ").Append(r.ms.ToString("0.0")).Append(" мс, ").Append((1000f / r.ms).ToString("0")).Append(" к/с, худший ").Append(r.worst.ToString("0"))
                  .Append(" мс, >1/60: ").Append(r.miss.ToString("0")).Append(" %").Append(r.gpu >= 0 ? ", GPU " + r.gpu.ToString("0.0") + " мс" : "").Append(", символов ").Append(r.glyphs);
            }
            sb.Append("\n  держат 60 к/с: ").Append(ok60).Append(" из ").Append(perfRows.Count).Append(", 30 к/с: ").Append(ok30).Append(" из ").Append(perfRows.Count);
            Debug.Log(sb.ToString());
            Debug.Log("ТЕСТ ЗАВЕРШЁН · «к базе» со знаком минус — сколько миллисекунд кадра стоит выключенная часть");
            EnterWorld(1);
            consoleOpen = true; PerfRecommend();
        }
        bool fFtFrame;
        void FrameTimes()
        {   // CPU / GPU frame times from the engine (when the device reports them)
            fFtFrame = false;
            if (!perfRun && !setShowFps) return;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ftBuf) > 0 && ftBuf[0].cpuFrameTime > 0) { fFtFrame = true; fMain += ftBuf[0].cpuMainThreadFrameTime; fGpu += ftBuf[0].gpuFrameTime; fFt++; }
        }
        void OnApplicationQuit() { if (lan!=null) LanClose(false); }
        void OnDestroy()
        {
            if (opening != null) CloseOpening(false);
            if (PortalActive) CancelPortal();
            LanResetUpdate();
            lan?.Dispose();
            if (ascii != null) ascii.Dispose();
            skullAscii?.Dispose();
            ratAscii?.Dispose();
            if (mapTex != null) Destroy(mapTex);
            if (mapMat != null) Destroy(mapMat);
            if (magicInk != null) Destroy(magicInk);
            if (fishInk != null) Destroy(fishInk);
            magicFx?.Dispose();
        }
        void ShowToast(string t) { toast = t; toastT = 2.6f; }

        // ---------- per frame ----------
        void Update()
        {
            long tU = System.Diagnostics.Stopwatch.GetTimestamp();
            InputHub.Poll();
            LogHub.Pump();
            if (film!=null) { FilmUpdate(); return; }
            if (!ready) { HandlePointers(0); return; }
            float dt = Mathf.Min(0.1f, Time.deltaTime); tNow = Time.time;
            LanUpdateTick();
            LanGameTick(dt);
            if (loadBusy || LanHandoffBusy) { ResetCommands(); ResetMagicView(); return; }
            if (opening != null)
            {
                foreach (var touch in InputHub.ended)
                    if (!touch.cancelled && (touch.pos-touch.start).magnitude < 40*k) taps.Add(touch.pos);
                if (InputHub.Key("Back")) openingSkip = true;
                return;
            }
            if (PortalActive)
            {
                foreach (var touch in InputHub.ended)
                    if (!touch.cancelled && (touch.pos-touch.start).magnitude < 40*k) taps.Add(touch.pos);
                if (InputHub.Key("Back")) SkipPortal();
                else TickPortal(dt);
                return;
            }
            if (armorTest != null) ArmorTestTick();
            KeyboardUpdate(); FrameTimes(); PerfUpdate();
            pocketItemTime = Mathf.MoveTowards(pocketItemTime, pocketItemOpen ? 1f : 0f, Time.unscaledDeltaTime / .26f);
            if (!pocketItemOpen && pocketItemTime <= 0) pocketItem = null;
            if (rebuildPending) { EndFishing(); rebuildPending = false; Rebuild(); }
            if(devArmourOpen && !DevCanDress) devArmourOpen=false;
            bool cancelAim = aimPointer != null && InputHub.Key("Back");
            if (cancelAim || aimPointer != null && !CanAim(aimSlot)) StopAim();
            HandlePointers(dt);
            UpdateAim();
            if (aimPointer != null && (!InputHub.active.TryGetValue(aimPointer.id, out var finger) || finger != aimPointer)) StopAim();
            DragGear();
            if (!cancelAim && InputHub.Key("Back"))
            {
                if (!world && devLocations) devLocations = false;
                else if (world)
                {
                    if (devArmourOpen) devArmourOpen=false;
                    else if (IsFishing) EndFishing();
                    else if (QuestModal) QuestClose();
                    else if (menuFromWorld) menuFromWorld = false;
                    else if (invOpen)
                    {
                        if (selectedGear!=null) ClearGearDetail();
                        else if (pocketItemOpen) pocketItemOpen = false;
                        else if (pocketBig > 0) pocketBig = 0;
                        else ClosePocket();
                    }
                    else OpenBackpack();
                }
                else if (lan!=null || menuPage==LanMenu)
                {
                    if (LanHandOffAndLeave()) return;
                    LanClose(true); inMenu=true; menuPage=0;
                }
                else Application.Quit();
            }

            if (world) WorldUpdate(dt);
            else
            {
                if (sfx != null) sfx.Update(dt);          // (the beds fade out)
                if (!interacting)
                {
                    if (Mathf.Abs(vel) > 1e-4f) { cam.yaw += vel; vel *= Mathf.Pow(0.04f, dt); }
                    else if (autoRotate && Time.time - lastInteract > 1.5f) cam.yaw += dt * 0.4f;
                }
                ResetCommands();
                player.HoldInPlace(dt);
            }
            if (world && invOpen)
            {
                invT += dt; pocketT += dt;
                if (pocketClose >= 0) { pocketClose += dt / 0.35f; if (pocketClose >= 1) { invOpen = false; pocketClose = -1; } }
            }
            player.healthFraction=world?Mathf.Clamp01(hp*.01f):1;
            if (player.driver == null && !perfNoAnim) { long tA = System.Diagnostics.Stopwatch.GetTimestamp(); player.Animate(tNow, dt); accA += Ms(tA); }   // Animator mode: after the Animator, in LateUpdate
            if (toastT > 0) toastT -= dt;
            fpsAcc += Time.unscaledDeltaTime; fpsN++;
            if (fpsAcc > 1)
            {
                if (setShowFps && ascii.surfaceGlyphs) GlyphLayer.Recount();
                fpsText = Mathf.RoundToInt(fpsN / fpsAcc) + " fps · " + (ascii.surfaceGlyphs ? GlyphLayer.count + " симв." : ascii.cols + "×" + ascii.rows);
                if (fFt > 0) fpsText += " · CPU " + (fMain / fFt).ToString("0.0") + " · GPU " + (fGpu / fFt).ToString("0.0") + " мс";
                fpsAcc = 0; fpsN = 0; fMain = fGpu = 0; fFt = 0;
            }
            accU += Ms(tU);
        }

        static bool InCircle(Rect r, Vector2 p) { return r.width > 0 && (p - r.center).magnitude <= r.width * 0.56f; }
        bool InUi(Vector2 p) { foreach (var r in uiRectsPrev) if (r.Contains(p)) return true; return false; }

        void HandlePointers(float dt)
        {
            foreach (var p in InputHub.ended)
            {
                if (EndSkill(p) || EndGear(p)) continue;
                if (FishingPointerEnd(p) || IsFishing) continue;
                if (p.cancelled)
                {
                    if (p.id == stickId) ResetStick();
                    continue;
                }
                if (p.owner == "ui" && world && invOpen && !menuFromWorld && pocketItem != null)
                {
                    if ((p.pos-p.start).magnitude < 13*k) pocketItemOpen = false;
                    continue;
                }
                if (p.owner == "ui" && world && invOpen && !menuFromWorld)
                {   // a sideways swipe in the pocket turns the page (left: on to the next)
                    var dd = p.pos - p.start;
                    if (Mathf.Abs(dd.x) > 60 * k && Mathf.Abs(dd.x) > 1.6f * Mathf.Abs(dd.y) && pagePanel.Contains(p.start)) { pocketSwipe = dd.x < 0 ? 1 : -1; continue; }
                }
                if (p.owner == "ui" && (p.pos - p.start).magnitude < 40 * k)
                {
                    if (world && invOpen && !menuFromWorld && !InPocket(p.pos)) ClosePocket();      // a tap outside the smoke closes the pocket
                    else taps.Add(p.pos);
                }
                if (world && !invOpen && !menuFromWorld)
                {
                    var drag = p.pos-p.start;
                    float elapsed = Time.unscaledTime-p.t0;
                    bool tap = elapsed < GuardHoldTime && drag.magnitude < .35f*StickCm();
                    if (p.owner == "stick" && p.id == stickId)
                    {
                        TryStickDash(p);
                        if (tap && p.owner == "stick" && !stickDashArmed) lastLeftTapT = Time.unscaledTime;
                    }
                    else if ((p.owner == "rt:swipe" || p.owner == "rt" && elapsed < GuardHoldTime) &&
                        drag.magnitude >= SwipeDistanceCm*StickCm()) SwipeAttack(drag);
                    else if (tap && (p.owner == "rt" || p.owner == "hero") && OnHero(p.start)) OpenBackpack();
                    else if (tap && p.owner == "rt") DoAttack();
                }
                if (p.id == stickId) ResetStick();
            }
            foreach (var p in InputHub.active.Values)
            {
                if (!p.began) continue;
                if(devArmourOpen) { p.owner="ui";continue; }
                if(FishingPointerStart(p)) continue;
                if (BeginSkill(p) || BeginGear(p)) continue;
                if (world && (invOpen || menuFromWorld || perfRun || InUi(p.pos))) p.owner = "ui";
                else if (world && p.pos.x < Screen.width*.5f)
                {
                    if (stickId == int.MinValue && (p.pos-StickOrigin).sqrMagnitude <= StickRadius*StickRadius*1.44f)
                    {
                        p.owner = "stick";
                        stickId = p.id;
                        stickDashArmed = p.t0-lastLeftTapT < DoubleTapTime;
                        lastLeftTapT = -9;
                    }
                    else p.owner = OnHero(p.start) ? "hero" : "ignored";
                }
                else if (world) p.owner = "rt";
                else if (!world && !inMenu && tab == 0 && setDev && InField(p.pos)) p.owner = "ui";      // a number box: a tap opens the keyboard
                else if (!world && !inMenu && tab == 0 && bodyList.Contains(p.pos))
                {   // body sliders: a finger on a track drags its value, anywhere else in the list scrolls it
                    p.owner = "blist";
                    for (int i = 0; i < bodyTracks.Count; i++) if (bodyTracks[i].Contains(p.pos)) { p.owner = "bs:" + bodyTrackIx[i]; bodyTrackHit = bodyTracks[i]; break; }
                }
                else if (!world && sliderRect.Contains(p.pos)) p.owner = "slider";
                else if (InUi(p.pos)) p.owner = "ui";
                else
                {
                    p.owner = "cam";
                    if (!world)
                    {
                        interacting = true; vel = 0;
                        if (Time.time - lastTap < 0.3f) cam = CAM0;
                        lastTap = Time.time;
                    }
                }
            }
            if (world)
                foreach (var p in InputHub.active.Values)
                {
                    if (p.owner != "rt") continue;
                    float elapsed = Time.unscaledTime-p.t0;
                    if (elapsed < GuardHoldTime && (p.pos-p.start).magnitude >= SwipeDistanceCm*StickCm())
                        p.owner = "rt:swipe";
                    else if (elapsed >= GuardHoldTime) p.owner = "rt:hold";
                }
            // slider
            bool dragging = false;
            foreach (var p in InputHub.active.Values)
            {
                if (p.owner == "blist") bodyScroll = Mathf.Clamp(bodyScroll - p.Delta.y, 0, bodyScrollMax);
                if (p.owner != null && p.owner.StartsWith("bs:"))
                {
                    int ix = int.Parse(p.owner.Substring(3)); var bp = Body.ALL[ix]; dragging = true;
                    var tr = bodyTrackHit; float u = Mathf.Clamp01((p.pos.x - tr.x) / Mathf.Max(1, tr.width));
                    float val = bp.min + (bp.max - bp.min) * u;
                    val = bp.factor ? Mathf.Round(val * 100) / 100 : Mathf.Round(val);
                    SetBodyValue(ix, val);
                }
            }
            // the body is rebuilt while a slider is dragged (a few times a second) and once more when it is let go
            if (bodyDirty && (!dragging || Time.time - bodyBuiltAt > 0.35f)) { bodyDirty = false; bodyBuiltAt = Time.time; rebuildPending = true; SaveCfg(); }
            if (stickId != int.MinValue && InputHub.active.TryGetValue(stickId,out var sp))
            {
                stick = Vector2.ClampMagnitude((sp.pos-StickOrigin)/StickRadius,1);
                TryStickDash(sp);
            }
            // Character editor orbit and pinch.
            if (!world)
            {
                camPtrs.Clear();
                foreach (var p in InputHub.active.Values) if (p.owner == "cam") camPtrs.Add(p);
                float H = Screen.height;
                float vw = ViewRect().width;
                if (camPtrs.Count == 1)
                {
                    pinching = false;
                    var d = camPtrs[0].Delta; float kk = 6.0f / Mathf.Max(vw, 320);
                    cam.yaw -= d.x * kk; vel = -d.x * kk; cam.pitch = Mathf.Clamp(cam.pitch + d.y * kk * 0.6f, -0.2f, 0.75f);
                    lastInteract = Time.time;
                }
                else if (camPtrs.Count >= 2)
                {
                    Vector2 a = camPtrs[0].pos, b = camPtrs[1].pos; float d = (a - b).magnitude, my = (a.y + b.y) / 2;
                    if (!pinching) { pinching = true; pinchD0 = d; pinchDist0 = cam.dist; pinchMy0 = my; pinchTy0 = cam.ty; }
                    cam.dist = Mathf.Clamp(pinchDist0 * pinchD0 / Mathf.Max(20, d), 0.9f, 6);
                    cam.ty = Mathf.Clamp(pinchTy0 + (my - pinchMy0) / H * cam.dist * 0.8f, 0.2f, 1.9f);
                    lastInteract = Time.time; vel = 0;
                }
                else { pinching = false; if (interacting) { interacting = false; lastInteract = Time.time; } }
                if (InputHub.scroll != 0) cam.dist = Mathf.Clamp(cam.dist * (1 - InputHub.scroll * 0.1f), 0.9f, 6);
            }
        }

        float StickCm() { return Screen.dpi > 0 ? Screen.dpi / 2.54f : 63f * k; }
        float StickRadius => Mathf.Max(20f,62f*k);
        Vector2 StickOrigin => new Vector2(safe.xMin+StickRadius*1.52f,safe.yMax-StickRadius*1.75f);

        void ResetStick()
        {
            stickId = int.MinValue;
            stick = Vector2.zero;
            stickDashArmed = false;
        }

        void TryStickDash(Pointer p)
        {
            if (!stickDashArmed || Time.unscaledTime-p.t0 > .45f) return;
            var drag = p.pos-p.start;
            if (drag.magnitude < .47f*StickRadius) return;
            stickDashArmed = false;
            p.owner = "stick:dash";
            DoDash(drag);
        }

        int ScreenSideToHero(float side)
        {
            var right = new Vector3(Mathf.Cos(player.heading),0,-Mathf.Sin(player.heading));
            return (side < 0 ? -1 : 1) * (Vector3.Dot(right,sceneCam.transform.right) < 0 ? -1 : 1);
        }

        void SwipeAttack(Vector2 drag)
        {
            if (player == null) return;
            if (Mathf.Abs(drag.x) >= Mathf.Abs(drag.y))
                DoAttack(ScreenSideToHero(drag.x) > 0 ? AttackDirection.LeftToRight : AttackDirection.RightToLeft);
            else DoAttack(drag.y > 0 ? AttackDirection.Downward : AttackDirection.Upward);
        }

        static Vector3 Mirror(Vector3 v) { return new Vector3(-v.x, v.y, v.z); }

        // ---------- actions: attack, guard, dash ----------
        float previewClothYaw;
        bool previewClothActive;
        ICloth cloak; readonly List<Renderer> cloakRs = new List<Renderer>(); MaterialPropertyBlock clothMpb;
        readonly Sky skyS = new Sky(); bool skyOpen; GameObject precipGo;
        Vector3 windV; Vector2 windOff; float windA = 0.7f, windStr = 0.3f, windTarget = 0.4f, windPhaseT; bool windGust;
        readonly System.Random windRandom = new System.Random(1878);
        class Piece { public int slot = -1; public string kind = ""; public List<Renderer> rs = new List<Renderer>(); public float delay, om = 11, zeta = 0.45f, lift = 0.3f, wob, turns = 1, side; public Vector3 axis = Vector3.up; }
        readonly List<Piece> defaultPieces = new List<Piece>(), equippedPieces = new List<Piece>();
        List<Piece> pieces => kit.custom ? equippedPieces : defaultPieces;
        MaterialPropertyBlock shiftMpb;
        const float DASH_DIST = 2.0f, DASH_T = 0.1f; float dashAnim = 0.4f, dashSettle = 0;
        float dashT = 9, dashCd, dashMist, dashLen = 2; readonly Vector4[] dashObst = new Vector4[8], dashBox = new Vector4[4]; Vector3 dashFrom, dashDir; Vector2? moveDir; bool dashShifted;
        Rect atkRect, defRect, dashRect;
        void DoAttack(AttackDirection direction = AttackDirection.Auto)
        {
            if (Flanking) return;
            if (!IsFishing && (ratMaze == null || ratMaze.drop<=0) && world && player != null && dashT >= DASH_T && !StoryLock() && RideSettled)
            {
                if (campaignMount != null && direction == AttackDirection.Auto) direction = MountedAttackDirection();
                player.PokeIdle();
                Queue(new Intent {kind=HeroInput.Attack,direction=direction},1);
            }
        }
        void DoDash(Vector2? swipe = null)
        {
            if (IsFishing || campaignMount != null || StoryLock() || HeroGrabbed || ratMaze != null && ratMaze.drop>0) return;
            if (!world || player == null || dashCd > 0 || !(limbs[3] || limbs[4])) return;
            if (player.IdleBusy) { player.PokeIdle(); return; }      // sitting: he gets up first
            // moving: where the stick points; standing: where the hero looks
            Vector3 d = moveDir.HasValue ? new Vector3(moveDir.Value.x, 0, moveDir.Value.y) : new Vector3(Mathf.Sin(player.heading), 0, Mathf.Cos(player.heading));
            if (swipe.HasValue && swipe.Value.sqrMagnitude > 1e-4f) { var w = ScreenToWorldDir(swipe.Value); d = new Vector3(w.x, 0, w.y); }      // a swipe: where the finger went
            Queue(new Intent {kind=HeroInput.Dodge,dodge=d},2);
        }
        void BeginDash(Vector3 d)
        {
            ShowFlightArmour(true);
            dashDir = d.normalized; dashT = 0; dashFrom = pos; dashMist = 0; player.StartLeap(dashDir); player.PokeIdle(); if (sfx != null) { sfx.Play("swing", 0.45f, 0.6f); sfx.Play("cloth", 0.3f); }
            // the shadow passes straight through trees, rocks and furniture; it only has to come out on free ground:
            // if the end of the dash is inside something it goes on until it is clear (or, failing that, stops short)
            dashLen = DASH_DIST;
            // the obstacles near the path, for the chain-mail links (they are moved in the glyph shader)
            {
                int nc = 0, nbx = 0; Vector2 a0 = new Vector2(pos.x, pos.z), a1 = a0 + new Vector2(dashDir.x, dashDir.z) * (DASH_DIST + 1.5f);
                foreach (var c in loc.colliders)
                {
                    Vector2 cc = (c.circle ? new Vector2(c.x, c.z) : new Vector2((c.minx + c.maxx) / 2, (c.minz + c.maxz) / 2)) + new Vector2(loc.origin.x, loc.origin.z);
                    float rr = c.circle ? c.r : 0.5f * new Vector2(c.maxx - c.minx, c.maxz - c.minz).magnitude;
                    Vector2 ab = a1 - a0; float tt = Mathf.Clamp01(Vector2.Dot(cc - a0, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    if ((a0 + ab * tt - cc).magnitude > rr + 1.6f) continue;
                    if (c.circle && nc < 8) dashObst[nc++] = new Vector4(c.x, c.z, c.r, 0);
                    else if (!c.circle && nbx < 4) dashBox[nbx++] = new Vector4(c.minx, c.minz, c.maxx, c.maxz);
                }
                Shader.SetGlobalVectorArray("_DashObst", dashObst); Shader.SetGlobalVectorArray("_DashBox", dashBox);
                Shader.SetGlobalFloat("_DashObstN", nc); Shader.SetGlobalFloat("_DashBoxN", nbx);
            }
            System.Func<float, bool> free = l => { var q = new Vector2(pos.x + dashDir.x * l, pos.z + dashDir.z * l); return (WCollide(q, 0.27f) - q).sqrMagnitude < 1e-6f; };
            if (ratMaze != null)
            {
                for (float distance = .08f; distance < dashLen; distance += .08f)
                    if (!free(distance)) { dashLen = Mathf.Max(0, distance - .08f); break; }
                while (dashLen > 0 && !free(dashLen)) dashLen = Mathf.Max(0, dashLen - .05f);
            }
            else if (!free(dashLen)) { float l = dashLen; while (l < DASH_DIST + 1.5f && !free(l)) l += 0.1f; if (free(l)) dashLen = l; else { l = DASH_DIST; while (l > 0 && !free(l)) l -= 0.1f; dashLen = Mathf.Max(0, l); } }
            // the armour follows piece by piece, one after another, like a suit assembling itself. Every piece is pulled in
            // by its own spring: it accelerates gently, overshoots its place, swings back and only then settles; it tumbles
            // on the way. Order, timing, stiffness, path and spin are drawn anew for every dash.
            var order = new List<Piece>(pieces);
            for (int i = order.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); var tmp = order[i]; order[i] = order[j]; order[j] = tmp; }
            float gap = Mathf.Min(0.05f, 0.5f / Mathf.Max(1, order.Count)), at = DASH_T * 0.7f;
            foreach (var pc in order)
            {
                pc.delay = at; at += gap * (0.5f + Random.value);
                pc.om = 9f + Random.value * 5f; pc.zeta = 0.34f + Random.value * 0.22f;
                pc.axis = Random.onUnitSphere; pc.turns = (Random.value < 0.5f ? -1 : 1) * (Random.value < 0.65f ? 1 : 2);
                pc.side = (Random.value - 0.5f) * 0.9f; pc.lift = 0.12f + Random.value * 0.4f; pc.wob = (Random.value - 0.5f) * 1.6f;
            }
            // a robe is not thrown about: it flies after the shadow in one piece, like a cloak with a will of its own - a slow
            // sweep up and over, no tumbling. Chain mail leaves at once and comes apart into its links (see the glyph shader).
            foreach (var pc in pieces)
            {
                if (pc.kind == "robe") { pc.delay = DASH_T * 0.9f; pc.om = 6.5f; pc.zeta = 0.62f; pc.turns = 0; pc.wob = 0; pc.side = 0.25f; pc.lift = 0.55f; }
                if (pc.slot == 5 || pc.rs.Count > 0 && pc.rs[0] != null && pc.rs[0].name == Character.FlightChest)
                {
                    pc.delay = DASH_T;
                    pc.turns = 0;
                    pc.wob = 0;
                    pc.lift = .18f;
                    pc.side = .12f;
                }
                if (pc.kind == "chain") pc.delay = DASH_T * 0.5f;
            }
            dashAnim = at + 0.3f; dashSettle = at + 1.3f; dashCd = dashAnim + 0.5f;
            player.Teleport(0, 0, Mathf.Atan2(dashDir.x, dashDir.z));
        }
        // a flying piece of armour does not go into a tree or a rock: it slides round it
        Vector3 Around(Piece pc, Vector3 sh)
        {
            if (pc.rs.Count == 0 || pc.rs[0] == null) return sh;
            Vector3 c = pc.rs[0].bounds.center + sh; var q = new Vector2(c.x, c.z); var q2 = WCollide(q, 0.16f);
            return sh + new Vector3(q2.x - q.x, 0, q2.y - q.y);
        }
        // the shadow's own body (the smoke-material glyphs of the hero) during the dash, see AsciiGlyph
        void SetSmoke(Vector3 back, float t)
        {
            if (shiftMpb == null) shiftMpb = new MaterialPropertyBlock();
            foreach (var r in hero.glyphs)
            {
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_GlyphSmoke") || r.sharedMaterial.GetFloat("_GlyphSmoke") < 0.5f) continue;
                r.GetPropertyBlock(shiftMpb); shiftMpb.SetVector("_DashSmoke", new Vector4(back.x, back.y, back.z, t)); r.SetPropertyBlock(shiftMpb);
            }
        }
        void SetShift(Piece pc, Vector3 v, Vector4 spin, float cloth = 0)
        {
            var part = pc.rs.Count > 0 ? pc.rs[0] : null;
            Vector3 pivot = part != null ? part.bounds.center : pos;
            ShiftRenderers(pc.rs, v, spin, pivot, cloth);
            if (part == null) return;
            switch (pc.slot == 1 ? Character.FlightLeftHand : pc.slot == 2 ? Character.FlightRightHand : part.name)
            {
                case Character.FlightChest:
                    ShiftRenderers(knightCape, v, spin, pivot, cloth);
                    break;
                case Character.FlightRightHand:
                    if (!hero.weaponInLeft) ShiftRenderers(knightWeapon, v, spin, pivot, cloth);
                    break;
                case Character.FlightLeftHand:
                    if (hero.weaponInLeft) ShiftRenderers(knightWeapon, v, spin, pivot, cloth);
                    ShiftRenderers(knightWeaponL, v, spin, pivot, cloth);
                    ShiftRenderers(knightShield, v, spin, pivot, cloth);
                    break;
            }
        }

        void ShiftRenderers(List<Renderer> renderers, Vector3 offset, Vector4 spin, Vector3 pivot, float cloth)
        {
            if (shiftMpb == null) shiftMpb = new MaterialPropertyBlock();
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(shiftMpb);
                shiftMpb.SetVector("_DashShift", offset);
                shiftMpb.SetVector("_DashSpin", spin);
                shiftMpb.SetVector("_DashPivot", pivot);
                shiftMpb.SetVector("_DashScatter", Vector4.zero);
                shiftMpb.SetFloat("_ClothDash", cloth);
                renderer.SetPropertyBlock(shiftMpb);
            }
        }

        readonly List<Renderer> knightCape = new List<Renderer>(), knightWeapon = new List<Renderer>(),
            knightWeaponL = new List<Renderer>(), knightShield = new List<Renderer>();
        Renderer knightShadow;
        readonly List<Renderer> wornKnight = new List<Renderer>(), flyingKnight = new List<Renderer>(), flightShadow = new List<Renderer>();
        bool? showingFlight;
        void ShowFlightArmour(bool flying)
        {
            if (showingFlight == flying) return;
            showingFlight = flying;
            foreach (var r in wornKnight) if (r != null) r.forceRenderingOff = flying || kit.custom;
            foreach (var r in flyingKnight) if (r != null) r.forceRenderingOff = !flying || kit.custom;
            foreach (var r in flightShadow) if (r != null) r.forceRenderingOff = !flying;
        }

        Vector3 Grounded(Vector2 point) => loc is StoryLocation L
            ? L.OnGround(point.x, point.y) : new Vector3(point.x, 0, point.y);

        void UpdateDash(float dt)
        {
            dashCd = Mathf.Max(0, dashCd - dt);
            if (dashT > dashSettle)
            {
                if (dashShifted) { ShowFlightArmour(false); foreach (var pc in pieces) SetShift(pc, Vector3.zero, new Vector4(0, 1, 0, 0)); SetSmoke(Vector3.zero, 0); dashShifted = false; }
                return;
            }
            if (dashT < DASH_T)
            {   // the shadow itself crosses the distance in a tenth of a second
                float kk = Mathf.Min(dt, DASH_T - dashT) / DASH_T;
                var dp = new Vector2(pos.x + dashDir.x * dashLen * kk, pos.z + dashDir.z * dashLen * kk);      // no collision on the way
                player.Teleport(dp.x - pos.x, dp.y - pos.z, player.heading);
                pos = Grounded(dp);
            }
            dashT += dt;
            Vector3 back = dashFrom - pos; dashShifted = true;
            SetSmoke(back, dashT < 0.8f ? Mathf.Max(dashT, 1e-4f) : 0);        // the shadow's body flows over as smoke
            Vector3 sideV = new Vector3(-dashDir.z, 0, dashDir.x);
            bool last = dashT >= dashSettle;
            foreach (var pc in pieces)
            {
                float tau = Mathf.Max(0, dashT - pc.delay), wd = pc.om * Mathf.Sqrt(1 - pc.zeta * pc.zeta), T1 = Mathf.PI / wd;
                // spring response: 0 -> past 1 -> back -> 1
                float p = last ? 1 : 1 - Mathf.Exp(-pc.zeta * pc.om * tau) * (Mathf.Cos(wd * tau) + pc.zeta * pc.om / wd * Mathf.Sin(wd * tau));
                float u = Mathf.Min(1, tau / T1), sm = last ? 1 : u * u * u * (u * (u * 6 - 15) + 10), arc = Mathf.Sin(Mathf.PI * sm);
                if (pc.kind == "chain")
                {
                    bool on = tau > 0 && tau < 0.86f && !last;
                    if (shiftMpb == null) shiftMpb = new MaterialPropertyBlock();
                    foreach (var r in pc.rs)
                    {
                        if (r == null) continue; bool gl = r.gameObject.layer == GlyphLayer.LAYER; r.GetPropertyBlock(shiftMpb);
                        // while the links fly, the solid mail is taken away (it only feeds the glyphs their light)
                        shiftMpb.SetVector("_DashShift", on ? (gl ? Vector3.zero : new Vector3(0, -60, 0)) : tau > 0 ? Vector3.zero : back);
                        shiftMpb.SetVector("_DashScatter", on && gl ? new Vector4(back.x, back.y, back.z, Mathf.Max(tau, 1e-4f)) : Vector4.zero);
                        shiftMpb.SetVector("_DashSpin", new Vector4(0, 1, 0, 0)); r.SetPropertyBlock(shiftMpb);
                    }
                    continue;
                }
                if (pc.kind == "robe") { SetShift(pc, Vector3.zero, new Vector4(0, 1, 0, 0)); continue; }     // the robe stays on the body: the cloth simulation streams the skirt out behind
                Vector3 sh = last ? Vector3.zero
                    : Around(pc, back * (1 - p) + sideV * (pc.side * arc) + Vector3.up * (pc.lift * arc));
                SetShift(pc, sh, new Vector4(pc.axis.x, pc.axis.y, pc.axis.z, tau > 0 && !last ? pc.turns * Mathf.PI * 2 * (1 - sm) + pc.wob * (sm - p) * 3 : 0));
            }
            // The solid shadow is visible in transit. The remaining trail uses the smoke glyphs.
            if (knightShadow != null && dashT >= DASH_T + .09f) knightShadow.forceRenderingOff = true;
            if (last) ShowFlightArmour(false);
            // mist hangs along the path
            dashMist -= dt;
            if (dashMist <= 0 && dashT < dashAnim)
            {
                bool plate = knightShadow != null;
                dashMist = plate ? .075f : .035f;
                float rr = Random.value;
                SpawnPuff(new Vector3(pos.x + back.x*rr, .35f + Random.value*1.1f, pos.z + back.z*rr),
                    plate ? .038f : .07f, new Vector3(0, .15f, 0), plate ? .32f : 0);
            }
        }

        bool Flanking => kit.defence.Active && player.Flourishing && hp>0 && !player.Staggered;
        void UpdateFlank(float dt,bool held)
        {
            ref var defence=ref kit.defence;
            bool available=held && defence.flank && campaignMount==null && hp>0 && !StoryLock() && !HeroGrabbed &&
                !player.Staggered && !player.Casting && !player.Attacking && !player.IdleBusy &&
                aimPointer==null && dashT>.25f && player.CanFlourish && (ratMaze==null || ratMaze.drop<=0);
            bool wasActive=defence.Active;
            defence.AdvanceFlank(dt,held,available);
            player.SetFlourish(defence.elapsed);
            if(!defence.Active) return;
            if(!wasActive) StoryFight();
            player.speedCap=Mathf.Min(player.speedCap,1.35f);
            player.combatT=MotionActor.COMBAT_HOLD;
        }

        bool BlockHit(Vector2 toward)
        {
            if(Flanking) return true;
            if(!kit.defence.TryBlock(player.guardHeld,player.CoversGuard(toward))) return false;
            if(!kit.defence.CanGuard) player.guardHeld=false;
            return true;
        }

        // Keep the four animated hero contacts shared with foliage. Grass also
        // samples nearby actors in the current area, including LAN replicas.
        readonly Vector4[] grassActors = new Vector4[20]; // matches AsciiGrass.shader

        void UpdateGrassActors()
        {
            int count = 0;
            void Add(Vector3 at, float radius)
            {
                if (count >= grassActors.Length || (at - pos).sqrMagnitude > 24f * 24f) return;
                grassActors[count++] = new Vector4(at.x, at.y, at.z, radius);
            }

            if (setGrass > 0 && loc is StoryLocation area && area.outdoor)
            {
                if (campaignMount != null) Add(pos, .62f);
                foreach (var resident in folk)
                    if (resident.L == area && resident.ch.go.activeInHierarchy)
                        Add(resident.ch.go.transform.position, .43f);
                foreach (var foe in foes)
                    if (foe.L == area && !foe.Dead && !foe.gone && foe.ch.go.activeInHierarchy)
                        Add(foe.ch.go.transform.position, .46f);
                foreach (var remote in lanAvatars.Values)
                    if (remote.area == area && remote.hero.go.activeInHierarchy)
                        Add(remote.mount != null ? remote.mount.rig.root.position : remote.hero.go.transform.position,
                            remote.mount != null ? .62f : .43f);
            }
            if (count > 0) Shader.SetGlobalVectorArray("_GrassActors", grassActors);
            Shader.SetGlobalFloat("_GrassActorCount", count);
        }

        void WorldUpdate(float dt)
        {
            if (campaignMount != null && (hp <= 0 || HeroGrabbed || mountedLocation != loc)) ReleaseCampaignMount();
            KitTick(dt);
            SwimLake(dt);
            FishingTick();
            if (!IsFishing && InputHub.Key("Mount")) ToggleCampaignMount();
            var keys = new Vector2((InputHub.Key("D") ? 1 : 0)-(InputHub.Key("A") ? 1 : 0),
                (InputHub.Key("S") ? 1 : 0)-(InputHub.Key("W") ? 1 : 0));
            bool analogMove = stickId != int.MinValue && keys == Vector2.zero;
            Vector2 input = analogMove ? stick : keys;
            if (perfRun && perfWalk)
            {
                float a = perfT*Mathf.PI*2/(perfPhase <= 1 ? PERF_T1 : PERF_T2);
                input = new Vector2(Mathf.Cos(a),Mathf.Sin(a))*.62f;
            }
            if (StoryLock() || ratMaze != null && ratMaze.drop>0) input = Vector2.zero;
            float mag = analogMove ? Mathf.InverseLerp(.12f,1f,input.magnitude)*2f :
                Mathf.Min(1f,input.magnitude/.8f);
            if (!analogMove && mag > .85f && InputHub.Key("Run")) mag = 2f;
            { float sk = loc.SpeedKW(pos); if (sk != 1 && mag > sk) mag = sk; }
            mag = StoryCapMag(mag);        // sticky mud: a slow wade
            {   // water: the deeper, the slower - down to the walk (WaterDepth.WadeK); the walk itself is not slowed
                float wd = loc.DepthW(pos); player.wadeDepth = wd;
                player.speedCap = wd <= 0.05f ? 99f : Mathf.Max(1.05f, WaterDepth.WadeK(wd) * (player.maxSpeed + 0.5f));
            }
            Vector2? dir = null;
            if (mag > 0) dir = ScreenToWorldDir(input);
            ApproachYorick(ref dir, ref mag);
            // aim: in a fight (a cut, a block or a blow in the last few seconds) the hero faces the nearest creature
            // within 5 m; out of the fight or out of reach he moves freely
            Vector2? lockPos = null;
            bool inCombat = player.combatT > 0 || player.Attacking || player.guardHeld;
            moveDir = dir;
            bool guardPtr = false;
            int guardSide = 0;
            foreach (var ap in InputHub.active.Values)
            {
                if (ap.owner != "rt:hold" || kit.defence.flank && ap.pos.x<Screen.width*.5f) continue;
                guardPtr = true;
                float pull = ap.pos.x-ap.start.x;
                if (Mathf.Abs(pull) >= .4f*StickCm()) guardSide = ScreenSideToHero(pull);
                break;
            }
            player.guardSide = guardSide;
            bool defending = !invOpen && !menuFromWorld && !QuestLocksControls && !IsFishing && RideSettled && (guardPtr || InputHub.Key("Guard"));
            player.guardHeld = kit.defence.CanGuard && defending && (cfg.weapon != "sword" || limbs[1] || limbs[2]);
            if ((inCombat || player.guardHeld) && !(cfg.weapon == "sword" && player.guardHeld && !player.Attacking && !dir.HasValue))
                lockPos = NearestEntity(AIM_R);
            if (dir.HasValue || guardPtr || InputHub.Key("Attack") || InputHub.Key("Guard") || InputHub.Key("Dash")) player.PokeIdle();
            if (player.IdleBusy && campaignMount == null) { dir = null; mag = 0; }          // getting up from the ground first
            if (IsFishing) FishingSteer(ref dir, ref mag, ref lockPos, ref analogMove);
            if (InputHub.Key("Attack")) DoAttack();
            if (InputHub.Key("Dash")) DoDash();
            AdvanceActions(dt,ref dir,ref mag,ref lockPos);
            kit.defence.Tick(dt,player.guardHeld);
            UpdateFlank(dt,defending);
            if(Flanking)
            {
                mag=Mathf.Min(mag,1f);
                lockPos=null;
            }
            float travelRadius = campaignMount == null ? .27f : campaignMount.radius;
            var from = new Vector2(pos.x, pos.z);
            Vector2 dd;
            if (campaignMount == null)
                dd = player.Locomotion(dt, dir, mag, lockPos, from, p => NoDeeper(WCollide(p, travelRadius)), analogMove);
            else
            {
                player.Locomotion(dt, null, 0, null, from, null);
                dd = MountedTravel(dt, dir, mag);
            }
            if(player.cast.Locked || player.Staggered || hp<=0) dd=Vector2.zero;
            float moveSpeed = dt > 0 ? Mathf.Min(player.Velocity.magnitude, dd.magnitude / dt) : 0;
            var np = NoDeeper(WCollide(new Vector2(pos.x+dd.x,pos.z+dd.y),
                campaignMount == null ? .27f : travelRadius));
            if (campaignMount != null && loc.DepthW(new Vector3(np.x,pos.y,np.y)) > .12f)
                np = new Vector2(pos.x, pos.z);
            if (campaignMount != null)
                mountedSpeed = new Vector2(np.x-pos.x,np.y-pos.z).magnitude / Mathf.Max(.0001f,dt);
            var attackStep = player.TakeAttackDrift(false);
            if (campaignMount == null && attackStep.sqrMagnitude > 0)
            {
                var stepped = NoDeeper(WCollide(np+attackStep,.27f));
                player.SyncAttackStep(stepped-np);
                np = stepped;
            }
            pos = Grounded(np);
            UpdateDash(dt);
            if (player.trail.Count > 0) { foreach (var q in player.trail) SpawnPuff(q, 0.03f, Vector3.zero, player.Flourishing?.105f:.3f); player.trail.Clear(); }
            // in the lake the hero sinks a little (up to 18 cm in the middle; the feet and shins are under the surface)
            {
                float want = loc.WaterSinkW(pos);
                heroSink += (want - heroSink) * Mathf.Min(1, dt * 6);
            }
            hero.go.transform.position = pos + Vector3.down * heroSink;
            UpdateOutdoor(); Doors(dt); UpdateGlows(); UpdateSound(dt);
            float idleYaw = 0;
            if (player.idleYawW > 0) idleYaw = Mathf.DeltaAngle(player.heading*Mathf.Rad2Deg,0)*Mathf.Deg2Rad*player.idleYawW;   // waving: turned to the camera
            if (campaignMount != null) mountedLocation.Ride(campaignMount, pos, player.heading, mountedSpeed, dt, tNow, mountedLean, mountedPivot);
            float facing = campaignMount == null ? player.heading - player.spinYaw + idleYaw : player.heading;
            hero.go.transform.rotation = Quaternion.Euler(0, facing * Mathf.Rad2Deg, 0);      // the full-turn sweep spins the whole figure
            loc.Update(tNow);
            if (armorTest == null) { Pickups(); UpdateDummies(dt, tNow); UpdateDebris(dt); UpdateDanger(tNow); }
            else if (ratMaze != null) RatMazeTick(dt);
            else if (ArmorTestCanPickUp) PickUpArmourPiles();
            StoryUpdate(dt);
            if (loadBusy) return;
            // the lake: every step in the water sends out a ring (standing still, now and then a small one)
            if (loc.HasWater)
            {
                float sp = player.Velocity.magnitude; rippleT -= dt;
                if (loc.InWaterW(pos) && rippleT <= 0)
                {
                    ripples[rippleIx] = new Vector4(pos.x, pos.z, tNow, sp > 0.3f ? 1.15f + 0.15f * Mathf.Min(sp, 4f) : 0.7f); rippleIx = (rippleIx + 1) % ripples.Length;
                    rippleT = sp > 0.3f ? Mathf.Lerp(0.42f, 0.24f, Mathf.Clamp01(sp / 4f)) : 1.1f + Random.value;
                }
                Shader.SetGlobalVectorArray("_WaterRip", ripples);
                UpdateSplash(dt, sp);
                UpdateWaterMirror();
            }
            if (respawnT > 0 && (respawnT -= dt) <= 0)
            {
                if (ratMaze != null) { integrity.Reset(); player.SetLimbs(limbs); pos = ratMaze.Checkpoint(); }
                else { RestoreBody(); pos = loc.SpawnW; }
                player.ResetSim();
            }
            // Track the hero in world coordinates.
            heroTrail = Vector3.Lerp(heroTrail, pos, Mathf.Min(1, dt * 2.2f));
            Shader.SetGlobalVector("_AsciiHeroVel", player != null ? (Vector4)player.Velocity : Vector4.zero);
            AdvanceWind(dt);
            // grass is pressed down by the body itself - the feet, the pelvis over it, a weapon swept low - not by a collision circle
            {
                var hb = hero.human; Transform fL = hb.Bone("foot.L"), fR = hb.Bone("foot.R"), rt = hb.Bone("root");
                pushPts[0] = fL != null && limbs[3] ? new Vector4(fL.position.x, fL.position.y, fL.position.z, 0.24f) : FAR;
                pushPts[1] = fR != null && limbs[4] ? new Vector4(fR.position.x, fR.position.y, fR.position.z, 0.24f) : FAR;
                pushPts[2] = rt != null ? new Vector4(rt.position.x, rt.position.y - 0.55f, rt.position.z, 0.3f) : FAR;
                Vector3 tip = hero.weapon != null ? hero.weapon.TransformPoint(0, 0.7f, 0) : Vector3.down * 99;
                pushPts[3] = tip.y < pos.y + 0.5f ? new Vector4(tip.x, tip.y, tip.z, 0.16f) : FAR;
                Shader.SetGlobalVectorArray("_AsciiPush", pushPts);
                UpdateGrassActors();
            }
            labelT -= dt; if (labelT <= 0) { labelT = 0.25f; animLabel = player.label; }
            if (loc == tavern)
            {
                var bp = bartenderChar.go.transform.position;
                bartender.Locomotion(dt, null, 0, null, new Vector2(bp.x, bp.z), null); bartender.heading = 0; bartender.noLock = true;
                bartender.Animate(tNow, dt);
            }
            // Widen the view as the hero speeds up while keeping the camera at the same height.
            float walk = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.65f,moveSpeed));
            float run = mag > 1f ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.25f,player.maxSpeed*.8f,moveSpeed)) : 0;
            float targetAngle = perfRun ? RunViewAngle : Mathf.Lerp(Mathf.Lerp(IdleViewAngle,WalkViewAngle,walk),RunViewAngle,run);
            if (ratMaze != null) targetAngle = Mathf.Lerp(38f,45f,run);
            bool aiming = aimPointer != null && Time.unscaledTime-aimPointer.t0 > .10f;
            if (aiming)
            {
                var area = SpellArea.For(aimingItem.Magic, CurrentLink(aimingItem.Magic));
                if (area.shape != SpellShape.Self)
                    targetAngle = Mathf.Max(targetAngle, area.reach > 0 ? 57f : 45f);
            }
            worldViewAngle = Mathf.Lerp(worldViewAngle,targetAngle,1-Mathf.Exp(-dt*(aiming ? 9f : WorldZoomResponse)));
            Shader.SetGlobalFloat("_AsciiLod",1f);
            Vector3 off = WorldViewOffset;
            { var d = new Vector3(off.x, 0, off.z).normalized; heroLight.transform.position = new Vector3(pos.x + d.x * 1.3f - d.z * 0.5f, pos.y + 2.3f, pos.z + d.z * 1.3f + d.x * 0.5f); }
            loc.focus = pos - loc.origin; loc.Cutaway(off);
            // Keep the approach and the player in view, then follow the line back.
            var focusPoint=pos;
            if(fishingFloat!=null && fishingPhase!=FishingPhase.Result && IsFishing)
                focusPoint+=Vector3.ClampMagnitude(Flat(floatTarget-pos)*.48f,3.8f);
            camTgt = Vector3.Lerp(camTgt, focusPoint, Mathf.Min(1, dt * 5));
            camTgt.y = pos.y + .6f;
            sceneCam.transform.position = camTgt + off; sceneCam.transform.LookAt(camTgt);
            sceneCam.fieldOfView = worldViewAngle * (1 - .014f * heart);
        }

        /// a direction on the screen (x right, y down) as a direction on the ground (web direction, mirrored on X)
        Vector2 ScreenToWorldDir(Vector2 v)
        {
            float l = v.magnitude; if (l < 1e-5f) return Vector2.zero;
            return new Vector2(-v.x,v.y)/l;
        }
        /// the nearest creature (training dummies, the bartender) within r metres, or null
        Vector2? NearestEntity(float r)
        {
            Vector2? best = null; float bd = r;
            if (loc == field)
                foreach (var d in dummies)
                {
                    if (d.root == null || d.dead > 0) continue;
                    float dd = new Vector2(d.p.x - pos.x, d.p.z - pos.z).magnitude; if (dd < bd) { bd = dd; best = new Vector2(d.p.x, d.p.z); }
                }
            if (loc == tavern && bartenderChar != null)
            {
                var bp = bartenderChar.go.transform.position; float dd = new Vector2(bp.x - pos.x, bp.z - pos.z).magnitude;
                if (dd < bd) { bd = dd; best = new Vector2(bp.x, bp.z); }
            }
            best = StoryNearest(best, ref bd);
            return best;
        }
        /// is this point of the screen (GUI coordinates) on the hero?
        bool OnHero(Vector2 g)
        {
            if (!world || hero == null || sceneCam == null) return false;
            float W = Screen.width, H = Screen.height;
            Vector3 a = sceneCam.WorldToViewportPoint(pos), b = sceneCam.WorldToViewportPoint(pos + Vector3.up * (cfg.height / 100f));
            if (a.z <= 0 || b.z <= 0) return false;
            Vector2 fa = new Vector2(a.x * W, (1 - a.y) * H), fb = new Vector2(b.x * W, (1 - b.y) * H);
            float hgt = Mathf.Abs(fa.y - fb.y), half = Mathf.Max(hgt * 0.32f, 0.45f * StickCm()), m = 0.3f * StickCm();
            return g.x > fa.x - half && g.x < fa.x + half && g.y > Mathf.Min(fa.y, fb.y) - m && g.y < Mathf.Max(fa.y, fb.y) + m;
        }
        void AdvanceWind(float dt)
        {
            // Shorter intervals in rain and snow. Keep this stream independent
            // from gameplay rolls when the frequency of gusts changes.
            {
                float weather = wx.Falling ? .6f + .2f * wx.level : 0f;
                windPhaseT -= dt * (1f + .8f * weather);
                if (windPhaseT <= 0)
                {
                    windGust = !windGust;
                    float strength = (float)windRandom.NextDouble();
                    float duration = (float)windRandom.NextDouble();
                    if (windGust)
                    {
                        windTarget = .60f + .19f * strength;
                        windPhaseT += 1.8f + 1.6f * duration;
                    }
                    else
                    {
                        windTarget = .16f + .22f * strength;
                        windPhaseT += 2.1f + 2.5f * duration;
                    }
                }
                float wT = WeatherWind(windTarget);
                float response = (wT > windStr ? .65f : 1.15f) / (1f + .5f * weather);
                windStr += (wT - windStr) * (1f - Mathf.Exp(-dt / response));
                windA += dt * (.018f * Mathf.Sin(tNow * .031f) + .10f * windStr * Mathf.Sin(tNow * .93f));
                if (cineWindOn) { windStr = cineWindStr; windA = cineWindA; }          // (a cinematic sets its own wind)
                float windSp = 1.25f + 2.35f * windStr;
                Vector2 wd = new Vector2(Mathf.Cos(windA), Mathf.Sin(windA));
                Shader.SetGlobalVector("_AsciiWind", new Vector4(wd.x, wd.y, windStr, 0));
                // the gusts are carried along the wind as a plain shift in world axes, measured from the place's own origin:
                // the pattern used to be laid out in a frame turned with the wind about the world's origin (the story's
                // places are 4 km from it), so the slow wander of the direction swept it over the grass at 80..360 m/s
                windOff += wd * (dt * windSp);
                const float windPeriod = 2560f; // AsciiWind.hlsl
                windOff.x = Mathf.Repeat(windOff.x + windPeriod * .5f, windPeriod) - windPeriod * .5f;
                windOff.y = Mathf.Repeat(windOff.y + windPeriod * .5f, windPeriod) - windPeriod * .5f;
                Vector2 reference = loc != null ? loc.WorldRect.center : Vector2.zero;
                Shader.SetGlobalVector("_AsciiWindOff", new Vector4(windOff.x, windOff.y, reference.x, reference.y));
                windV = new Vector3(wd.x, 0, wd.y) * (windStr * 2.4f);
            }
        }
        void MakeProjection()
        {
            var sb = new System.Text.StringBuilder(); sb.Append(cfg.sex).Append(cfg.build).Append(cfg.height).Append(cfg.armor).Append(cfg.weapon);
            if (cfg.body != null) foreach (var x in cfg.body) sb.Append(',').Append(x.ToString("0.###"));
            string sig = sb.ToString();
            if (studio == null)
            {
                studio = new GameObject("Studio"); studio.transform.position = STUDIO;
                var lg = new GameObject("StudioKey"); lg.transform.SetParent(studio.transform, false); lg.transform.localPosition = new Vector3(0.8f, 2.4f, 2.2f);
                var key = lg.AddComponent<Light>(); key.type = LightType.Point; key.color = Mats.Hex(0xffe6c8); key.intensity = 2.2f; key.range = 7f; key.renderMode = LightRenderMode.ForcePixel;
                var lg2 = new GameObject("StudioRim"); lg2.transform.SetParent(studio.transform, false); lg2.transform.localPosition = new Vector3(-1.2f, 2.0f, -1.6f);
                var rimL = lg2.AddComponent<Light>(); rimL.type = LightType.Point; rimL.color = Mats.Hex(0x8aa6ff); rimL.intensity = 1.4f; rimL.range = 6f;
                projCam = new GameObject("ProjectionCamera").AddComponent<Camera>(); projCam.transform.SetParent(studio.transform, false);
                projCam.nearClipPlane = 0.05f; projCam.farClipPlane = 20; projCam.fieldOfView = 30; projCam.allowMSAA = false; projCam.allowHDR = false;
                projAscii = new AsciiRenderer(projCam); projAscii.surfaceGlyphs = true; projAscii.actorBoost = 1;
            }
            studio.SetActive(true);
            if (projHero == null || projSig != sig)
            {
                if (projHero != null) Destroy(projHero.go);
                var hc = cfg.Clone(); hc.shadow = true;
                projHero = Character.Build(hc, actorMats, "Projection");
                projHero.glyphs = GlyphLayer.Build(projHero.go, Character.LimbOfBone());
                projHero.go.transform.SetParent(studio.transform, false);
                projActor = new MotionActor(projHero); projSig = sig;
            }
            projHero.go.transform.localPosition = Vector3.zero; projHero.go.transform.localRotation = Quaternion.identity;
            projActor.SetLimbs(limbs);
            // it stands at ease (the first seconds of the idle loop), then stays like that: a model on a stand
            projActor.ResetSim(); projActor.heading = 0;
            for (int i = 0; i < 45; i++) { projActor.Locomotion(1 / 30f, null, 0, null, new Vector2(STUDIO.x, STUDIO.z), null); projActor.Animate(i / 30f, 1 / 30f); }
            float hm = cfg.height / 100f; projDist = hm / (0.8f * 2 * Mathf.Tan(15f * Mathf.Deg2Rad));
            projCam.transform.localPosition = new Vector3(0, hm * 0.56f, projDist);
            projCam.transform.LookAt(STUDIO + Vector3.up * hm * 0.5f);
            FitOutfit(projHero);
        }
        // while the pocket is open the hero in the world is not drawn (nothing of him shows round the smoke)
        readonly List<Renderer> heroRs = new List<Renderer>(); bool heroHidden; Character heroRsFor;
        void HideHeroBehindPocket(bool hide)
        {
            if (hero == null || hide == heroHidden) return;
            if (heroRsFor != hero) { heroRsFor = hero; heroRs.Clear(); }
            if (hide) { heroRs.Clear(); foreach (var r in hero.go.GetComponentsInChildren<Renderer>(false)) if (r.enabled) { r.enabled = false; heroRs.Add(r); } }
            else { foreach (var r in heroRs) if (r != null) r.enabled = true; heroRs.Clear(); }
            heroHidden = hide;
        }
        void ClosePocket() { if (invOpen && pocketClose < 0) pocketClose = 0; }
        // the projection in the pocket is the hero himself, live: every bone of the copy takes the pose of the hero's,
        // every part shown or hidden as his (so it stands, walks, fights and is missing what he is missing)
        Transform[] mirSrc, mirDst; Character mirFor; int mirLimbs = -1;
        void MirrorPose()
        {
            if (projHero == null || hero == null) return;
            int ls0 = 0; for (int l = 0; l < 5; l++) if (limbs[l]) ls0 |= 1 << l;
            if (ls0 != mirLimbs && projActor != null) { mirLimbs = ls0; projActor.SetLimbs(limbs); }
            if (mirFor != projHero || mirSrc == null)
            {
                mirFor = projHero; var map = new Dictionary<string, Transform>();
                string Path(Transform t, Transform root) { var sb = new System.Text.StringBuilder(); for (var x = t; x != null && x != root; x = x.parent) sb.Insert(0, "/" + x.name); return sb.ToString(); }
                foreach (var t in projHero.go.GetComponentsInChildren<Transform>(true)) if (t != projHero.go.transform) map[Path(t, projHero.go.transform)] = t;
                var ls = new List<Transform>(); var ld = new List<Transform>();
                foreach (var t in hero.go.GetComponentsInChildren<Transform>(true))
                {
                    if (t == hero.go.transform) continue; Transform d;
                    if (map.TryGetValue(Path(t, hero.go.transform), out d)) { ls.Add(t); ld.Add(d); }
                }
                mirSrc = ls.ToArray(); mirDst = ld.ToArray();
            }
            for (int i = 0; i < mirSrc.Length; i++)
            {
                var a = mirSrc[i]; var b = mirDst[i]; if (a == null || b == null) continue;
                b.localPosition = a.localPosition; b.localRotation = a.localRotation; b.localScale = a.localScale;
                if (b.gameObject.activeSelf != a.gameObject.activeSelf) b.gameObject.SetActive(a.gameObject.activeSelf);
            }
        }
        void OpenBackpack()
        {
            if (!world || perfRun || IsFishing) return;
            StopAim();
            if (invOpen && pocketClose >= 0) { pocketClose = -1; return; }      // (tapped again while it was closing: it stays)
            pocketItem = null; pocketItemOpen = false; pocketItemTime = 0;
            invOpen = true; menuFromWorld = false; invT = 0; pocketT = 0; pocketClose = -1; pocketBig = 0; pocketBigShown = 0; pocketExp = 0;
            WardrobeOpen();
            try { MakeProjection(); } catch (System.Exception e) { Debug.LogException(e); }
            ResetStick();
            lastLeftTapT = -9;
            foreach (var q in InputHub.active.Values) q.owner = "ui";
        }

        void ActionButton(Rect r, string text, bool on)
        {
            var old = GUI.color;
            GUI.color = new Color(0.72f, 0.52f, 1.0f, on ? 0.45f : 0.16f); GUI.DrawTexture(r, texDisc);
            GUI.color = new Color(0.72f, 0.52f, 1.0f, 0.85f); GUI.DrawTexture(r, texRing);
            GUI.color = old; GUI.Label(r, text, sBtn);
        }

        Rect ViewRect()
        {
            float W = Screen.width, H = Screen.height;
            if (world) return new Rect(0, 0, W, H);
            float pw = Mathf.Min(W * 0.48f, 330 * k + (W - safe.xMax));
            return new Rect(0, 0, W - pw, H);
        }

        void LateUpdate()
        {
            if(film!=null) return;
            if (!ready || ascii == null) { if (texWhite != null) SmokeLayerPrepare(); return; }      // (the loading bar's smoke)
            k = Mathf.Max(0.5f, Mathf.Min(Screen.height / 390f, Screen.width / 844f));
            safe = Screen.safeArea; safe.y = Screen.height - safe.yMax;   // to GUI coordinates
            if (opening != null && !loadBusy)
            {
                OpeningFrame();
                if (opening != null) return;
            }
            var vr = ViewRect(); float W0 = Screen.width;
            float dp = Screen.dpi > 0 ? Mathf.Clamp(Screen.dpi / 160f, 1f, 4f) : Mathf.Max(1f, k);
            float wcss = vr.width / dp;
            float cell = Mathf.Max(4f / dp, world ? Mathf.Min(1.7f, wcss / 540f) : Mathf.Min(2.0f, wcss / 310f));
            float viewDist = world ? WorldViewDistance : cam.dist;
            ascii.depthRef = viewDist;
            // characters: how many of their glyphs are drawn follows their size on the screen (pixels per glyph cell)
            {
                float pxCell = vr.height / (2 * viewDist * Mathf.Tan(sceneCam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * 0.0135f;
                int lv = GlyphLayer.actorLod;
                if (perfFullActors || (world && invOpen)) lv = 0;
                else if (lv == 0) { if (pxCell < 3.3f) lv = pxCell < 1.7f ? 2 : 1; }
                else if (lv == 1) { if (pxCell > 3.9f) lv = 0; else if (pxCell < 1.6f) lv = 2; }
                else if (pxCell > 1.9f) lv = pxCell > 3.9f ? 0 : 1;
                GlyphLayer.SetActorLod(lv);
            }
            ascii.SelfCheck();
            {   // the mirror only with water in sight (it draws the scene a second time)
                var wl = loc != null && outdoor.Contains(loc) ? waterSeen ?? loc : loc;
                ascii.waterOn = world && wl != null && wl.HasWater;
                if (wl is StoryLocation storyWater && storyWater.outdoor)
                    ascii.waterOn = ascii.waterOn && storyWater.WaterIn(new Rect(pos.x-26f,pos.z-26f,52f,52f));
                if (ascii.waterOn && wl is StoryLocation cave && cave.map?.ratMaze!=null)
                    ascii.waterOn=cave.VisibleBasin(pos);
                if (wl != null) ascii.waterY = wl.origin.y + wl.WaterY;
            }
            // (the editor: the picture fills the whole screen, shifted so the hero stands in the middle of the part left of the panel)
            ascii.shiftX = world ? 0 : (W0 - vr.width) / W0;
            var rr0 = world ? vr : new Rect(0, 0, W0, vr.height);
            bool eyeDetail = runningToEye;
            if (chiefScene != null || meadowShot) ascii.surfaceGlyphs = true;
            ascii.SetSize(Mathf.RoundToInt(rr0.width), Mathf.RoundToInt(rr0.height), eyeDetail ? Mathf.Max(3f, rr0.height / 180f) : cell * dp);
            ascii.SetEnabled((!loadBusy || loadFade < 1f) && (!(inMenu && !world) || perfRun));         // (behind the main menu the landscape is drawn instead: the scene is not rendered at all)
            // the backpack's projection of the hero: its own small ASCII render of the figure in the studio
            if (projAscii != null)
            {
                bool on = world && invOpen && projHero != null;
                projAscii.SetEnabled(on);
                if (!on && studio != null && studio.activeSelf) studio.SetActive(false);
                if (on)
                {
                    Rect lp = PocketProjRect(Screen.width, Screen.height);
                    int pw = Mathf.Max(16, Mathf.RoundToInt(lp.width)), ph = Mathf.Max(16, Mathf.RoundToInt(lp.height));
                    projCam.aspect = (float)pw / ph;
                    projAscii.exposure = ascii.exposure; projAscii.bloom = ascii.bloom; projAscii.outline = ascii.outline; projAscii.litDiv = ascii.litDiv;
                    projAscii.depthRef = projDist;
                    projAscii.SetSize(pw, ph, cell * dp);
                    projAscii.SelfCheck();
                }
            }
            SkullCam(world && invOpen && projHero != null, cell * dp);
            if (!world)
            {
                float cp = Mathf.Cos(cam.pitch), spch = Mathf.Sin(cam.pitch);
                var cpos = new Vector3(Mathf.Sin(cam.yaw) * cp * cam.dist, cam.ty + spch * cam.dist, Mathf.Cos(cam.yaw) * cp * cam.dist);
                sceneCam.transform.position = Mirror(cpos); sceneCam.transform.LookAt(new Vector3(0, cam.ty, 0));
                float yaw = cam.yaw;
                System.Func<float, float, float, Vector3> rot = (x, y, z) => Mirror(new Vector3(x * Mathf.Cos(yaw) + z * Mathf.Sin(yaw), y, -x * Mathf.Sin(yaw) + z * Mathf.Cos(yaw)));
                key.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0.9f, 0) - rot(2.2f, 4.0f, 2.6f));
                rim.transform.rotation = Quaternion.LookRotation(-rot(-2.5f, 2.2f, -3.0f));
                fill.transform.rotation = Quaternion.LookRotation(-rot(-2.5f, 0.8f, 2.0f));
            }
            if (player != null && player.driver != null) player.Animate(tNow, Mathf.Min(0.1f, Time.deltaTime));
            if (world) { PoseCampaignRider(); PoseFishing(); ReleaseAfterPose(); }
            bool previewCloth = !world && !inMenu && !perfNoAnim;
            float previewTurn = previewCloth && previewClothActive
                ? Mathf.DeltaAngle(previewClothYaw, cam.yaw*Mathf.Rad2Deg) : 0;
            previewClothYaw = cam.yaw*Mathf.Rad2Deg;
            previewClothActive = previewCloth;
            if (hero!=null && hero.garment!=null && !perfNoAnim && (world || !inMenu))
            {
                hero.garment.Tick(Time.deltaTime,world?windV:new Vector3(.35f,0,.15f),previewTurn,limbs);
            }
            else if (cloak != null && !perfNoAnim && (world || !inMenu))
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                float clothDt = Mathf.Min(.1f, Time.deltaTime);
                var studioBreeze = new Vector3(.35f, 0, .15f);
                if (previewCloth && cloak is CapeSim mantle) mantle.UpdatePreview(clothDt, studioBreeze, previewTurn);
                else cloak.Update(clothDt, world ? windV : studioBreeze);
                if (clothMpb == null) clothMpb = new MaterialPropertyBlock();
                cloak.Apply(clothMpb, cloakRs);
                accA += Ms(start);
            }
            ShowFlightArmour(world && dashShifted && dashT < dashSettle);
            OutfitVisibility();
            if (world && invOpen && !ViewingGear) MirrorPose();
            if (world && lan!=null && !perfNoAnim)
                foreach(var avatar in lanAvatars.Values)
                    if(avatar.hero.garment!=null && avatar.hero.go.activeInHierarchy &&
                        (avatar.hero.go.transform.position-pos).sqrMagnitude<225)
                        avatar.hero.garment.Tick(Time.deltaTime,windV,0,avatar.motion.limbs);
            SmokeLayerPrepare();
            HideHeroBehindPocket(world && invOpen && pocketT > 0.3f && pocketClose < 0.3f);
            CineCamera();
            if (PortalActive) PortalCamera();
            if (PortalActive) { magicFx?.Hide(); ResetMotes(); }
            else MagicWorld();
            ascii.UpdateReflection();
        }

        void ToggleGlyphMode()
        {
            ascii.surfaceGlyphs = !ascii.surfaceGlyphs;
            PlayerPrefs.SetInt("ascii_glyph_mode", ascii.surfaceGlyphs ? 1 : 0); PlayerPrefs.Save();
            ShowToast(ascii.surfaceGlyphs ? "Символы на моделях" : "Символы сеткой экрана (beta 0.8)");
        }

        void ToggleAnimMode()
        {
            int next = (animMode + 1) % 3;
            if (next == 2)
            {
                locoCtrl = Resources.Load<RuntimeAnimatorController>("Locomotion");
                if (locoCtrl == null) next = 0;
            }
            animMode = next; useAnimator = animMode == 2;
            PlayerPrefs.SetInt("ascii_anim_mode2", animMode); PlayerPrefs.Save();
            float h = player != null ? player.heading : 0;
            Rebuild();
            if (world) { player.heading = h; player.ResetSim(); player.noLock = false; }
            ShowToast(animMode == 0 ? "Анимация: плавная\n(циклы шага и бега, смешанные по скорости)" : animMode == 1 ? "Анимация: Motion Matching" : "Анимация: Animator Controller");
        }

        // ---------- UI ----------
        static Texture2D Solid(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }
        static Texture2D Circle(int S, bool ring)
        {
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false); var px = new Color[S * S]; float r = S / 2f;
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                float a = ring ? Mathf.Clamp01(1 - Mathf.Abs(d - (r - 3)) / 1.6f) + Mathf.Clamp01((r - 3 - d) / r) * 0.18f : Mathf.Clamp01(r - d);
                px[y * S + x] = new Color(1, 1, 1, a);
            }
            t.SetPixels(px); t.Apply(); return t;
        }
        void MakeUiAssets()
        {
            texWhite = Solid(Color.white); texDisc = Circle(128, false); texRing = Circle(256, true);
            mono = Font.CreateDynamicFontFromOSFont(new[] { "Droid Sans Mono", "Roboto Mono", "Noto Sans Mono", "DejaVu Sans Mono", "Consolas", "Courier New", "monospace" }, 14);
        }
        void Styles()
        {
            var gold = new Color(0.72f, 0.52f, 1.0f); var ink = new Color(0.84f, 0.82f, 0.92f);
            int fs(float s) { return Mathf.Max(8, Mathf.RoundToInt(s * k)); }
            sTitle = new GUIStyle(GUI.skin.label) { fontSize = fs(15), fontStyle = FontStyle.Bold, richText = true }; sTitle.normal.textColor = gold;
            sSmall = new GUIStyle(GUI.skin.label) { fontSize = fs(10), richText = true, wordWrap = true }; sSmall.normal.textColor = new Color(0.6f, 0.6f, 0.65f);
            sBadge = new GUIStyle(GUI.skin.label) { fontSize = fs(11), richText = true, wordWrap = false }; sBadge.normal.textColor = ink;
            sBtn = new GUIStyle(GUI.skin.label) { fontSize = fs(12), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true }; sBtn.normal.textColor = ink;
            sBtnOn = new GUIStyle(sBtn); sBtnOn.normal.textColor = new Color(0.8f, 0.58f, 1f);        // (the active tab: violet)
            sMono = new GUIStyle(GUI.skin.label) { fontSize = fs(8.5f), alignment = TextAnchor.MiddleCenter, wordWrap = false }; sMono.normal.textColor = gold; if (mono != null) sMono.font = mono;
            sName = new GUIStyle(GUI.skin.label) { fontSize = fs(12), fontStyle = FontStyle.Bold }; sName.normal.textColor = ink;
            sDesc = new GUIStyle(GUI.skin.label) { fontSize = fs(9.5f), wordWrap = true }; sDesc.normal.textColor = new Color(0.6f, 0.58f, 0.68f);
            sToast = new GUIStyle(GUI.skin.label) { fontSize = fs(12), alignment = TextAnchor.MiddleCenter, wordWrap = true }; sToast.normal.textColor = Color.white;
            sBig = new GUIStyle(GUI.skin.label) { fontSize = fs(34), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter }; sBig.normal.textColor = gold;
            sRight = new GUIStyle(sSmall) { alignment = TextAnchor.LowerRight, wordWrap = false };
            sRightSmall = new GUIStyle(sSmall) { alignment = TextAnchor.UpperRight, wordWrap = false }; sRightSmall.normal.textColor = new Color(0.72f, 0.52f, 1.0f);
        }
        void Fill(Rect r, Color c) { var old = GUI.color; c.a *= uiAlpha; GUI.color = c; GUI.DrawTexture(r, texWhite); GUI.color = old; }
        void Frame(Rect r, Color c, float w = 1)
        {
            Fill(new Rect(r.x, r.y, r.width, w), c); Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            Fill(new Rect(r.x, r.y, w, r.height), c); Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }
        bool Tapped(Rect r)
        {
            for (int i = 0; i < taps.Count; i++) if (r.Contains(taps[i])) { taps.RemoveAt(i); return true; }
            return false;
        }
        // ---- the interface in the hero's shadow-smoke (Hidden/AsciiHero/SmokeBox) ----
        // The smoke is one layer for the whole interface: every piece drawn this frame (a button, a panel, the pocket's
        // clouds) is listed; next frame they are all drawn together - pass 1 (a quarter of the screen) works out the
        // distance to the edge of all of them at once, so pieces that touch run into one another; pass 2 draws the smoke
        // from it under the interface's text.
        struct SPiece { public Vector4 a, b; }
        readonly List<SPiece> spCur = new List<SPiece>(), spDraw = new List<SPiece>();
        RenderTexture smokeRT; Material sdfMat, compMat; bool smokeReady;
        readonly Vector4[] ssA = new Vector4[48], ssB = new Vector4[48], sbl = new Vector4[224], sfl = new Vector4[128];
        /// a piece of smoke: r its body, rad its corners, on lit violet, burst 0..1 just pressed, alpha its opacity
        void AddPiece(Rect r, float rad, bool on, float burst, float alpha)
        {
            if (alpha <= 0.01f || spCur.Count >= 48) return;
            spCur.Add(new SPiece { a = new Vector4(r.center.x, r.center.y, r.width * 0.5f, r.height * 0.5f), b = new Vector4(rad, on ? 1 : 0, burst, alpha) });
        }
        bool smokeFlat;       // the buttons lie on a panel of smoke: no smoke of their own (only the burst of a press)
        void Smoke(Rect r, bool on = false, float burst = 0, float fill = 0.93f)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            float a = GUI.color.a * uiAlpha;
            if (smokeFlat) { if (burst <= 0.01f) return; a *= burst; }
            float pad = 5 * k; var R = new Rect(r.x - pad, r.y - pad, r.width + 2 * pad, r.height + 2 * pad);
            float rad = Mathf.Max(R.width, R.height) > 300 * k && Mathf.Min(R.width, R.height) > 120 * k ? 40 * k : 1e6f;       // (a big panel: rounded corners, straight sides)
            AddPiece(R, rad, on, burst, a);
        }
        /// (LateUpdate) the pieces listed last frame: their billows and breaking-off puffs, and pass 1
        void SmokeLayerPrepare()
        {
            smokeReady = false;
            if (spDraw.Count == 0) return;
            if (sdfMat == null) { var sh = Shader.Find("Hidden/AsciiHero/SmokeSDF"); if (sh != null) sdfMat = new Material(sh); }
            if (compMat == null) { var sh = Shader.Find("Hidden/AsciiHero/SmokeComp"); if (sh != null) compMat = new Material(sh); }
            if (sdfMat == null || compMat == null) return;
            int W = Screen.width, H = Screen.height, w4 = Mathf.Max(8, W / 4), h4 = Mathf.Max(8, H / 4);
            if (smokeRT == null || smokeRT.width != w4 || smokeRT.height != h4)
            {
                if (smokeRT != null) smokeRT.Release();
                smokeRT = new RenderTexture(w4, h4, 0, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat) { filterMode = FilterMode.Bilinear, name = "SmokeSDF" };
                smokeRT.Create();
            }
            float t = Time.unscaledTime, SZ = 28 * k; int nb = 0, nf = 0;
            for (int i = 0; i < spDraw.Count; i++)
            {
                var P = spDraw[i]; ssA[i] = P.a; ssB[i] = P.b;
                float hx = P.a.z, hy = P.a.w, sz = Mathf.Min(hy, SZ + hy * 0.06f), seed = Hh(P.a.x * 0.013f + P.a.y * 0.029f) * 100f, burst = P.b.z;
                float perim = 2 * Mathf.PI * Mathf.Sqrt((hx * hx + hy * hy) * 0.5f);
                int n = Mathf.Clamp(Mathf.RoundToInt(perim / (sz * 2.2f)), 4, 26);
                for (int j = 0; j < n && nb < sbl.Length; j++)
                {
                    float h1 = Hh(seed + j * 1.7f), h2 = Hh(seed * 1.3f + j * 3.1f);
                    float an = (j + 0.35f * h1) / n * Mathf.PI * 2 + t * 0.05f * (h2 - 0.5f);
                    float ph = Mathf.Repeat(t / (1.6f + 1.4f * h2) + h1, 1f), sw = Mathf.Sin(ph * Mathf.PI);
                    sbl[nb++] = new Vector4(P.a.x + Mathf.Cos(an) * hx * 1.02f, P.a.y + Mathf.Sin(an) * hy * 1.02f, sz * (0.22f + 0.25f * sw), 0);
                }
                int nBase = Mathf.Clamp(Mathf.RoundToInt(perim / (sz * 7f)), 2, 8), nAll = nBase + (burst > 0.01f ? 8 : 0);
                for (int q = 0; q < nAll && nf < sfl.Length; q++)
                {
                    bool extra = q >= nBase;
                    float h1 = Hh(seed + 50 + q * 2.9f), h2 = Hh(seed * 0.7f + q * 7.1f), L = extra ? 0.45f + 0.3f * h2 : 1.6f + 1.2f * h2;
                    float ph = Mathf.Repeat(t / L + h1, 1f), an = h2 * Mathf.PI * 2 + 0.3f * ph;
                    var dir = new Vector2(Mathf.Cos(an), Mathf.Sin(an));
                    float reach = sz * (extra ? 1.6f + 1.6f * h1 : 0.4f + 0.5f * h1) * (1 + 1.5f * burst);
                    float rr = sz * (extra ? 0.3f : 0.2f + 0.12f * h2) * (1 - ph) * (extra ? burst : 1);
                    if (rr < 0.5f) continue;
                    sfl[nf++] = new Vector4(P.a.x + dir.x * (hx + sz * 0.2f + reach * ph), P.a.y + dir.y * (hy + sz * 0.2f + reach * ph), rr, ph);
                }
            }
            sdfMat.SetVectorArray("_SSA", ssA); sdfMat.SetVectorArray("_SSB", ssB); sdfMat.SetVectorArray("_SBL", sbl); sdfMat.SetVectorArray("_SFL", sfl);
            sdfMat.SetFloat("_SSN", spDraw.Count); sdfMat.SetFloat("_SBN", nb); sdfMat.SetFloat("_SFN", nf);
            sdfMat.SetFloat("_SST", t); sdfMat.SetFloat("_SSMerge", 16 * k); sdfMat.SetFloat("_SSSz", SZ);
            sdfMat.SetVector("_SSScreen", new Vector4(W, H, 0, 0));
            var prev = RenderTexture.active; Graphics.Blit(null, smokeRT, sdfMat); RenderTexture.active = prev;
            smokeReady = true;
        }
        /// (OnGUI, before the interface's text) pass 2
        void SmokeLayerDraw()
        {
            if (!smokeReady || smokeRT == null || compMat == null) return;
            float W = Screen.width, H = Screen.height;
            float cw = ascii != null && ascii.cols > 0 ? W / ascii.cols : 6 * k, ch = ascii != null && ascii.rows > 0 ? H / ascii.rows : 10 * k;
            compMat.SetVector("_SCScreen", new Vector4(W, H, cw, ch)); compMat.SetFloat("_SCT", Time.unscaledTime);
            compMat.SetFloat("_SCLine", Mathf.Max(0.6f, 0.5f * k)); compMat.SetFloat("_SCSz", 28 * k);
            Graphics.DrawTexture(new Rect(0, 0, W, H), smokeRT, compMat);
        }
        // a tapped button first bursts its smoke, and only then does what it does (0.3 s later)
        Rect btnPending; float btnPendingT = -9; const float BTN_DELAY = 0.45f;
        static bool SameRect(Rect a, Rect b) { return Mathf.Abs(a.x - b.x) < 2 && Mathf.Abs(a.y - b.y) < 2 && Mathf.Abs(a.width - b.width) < 2; }
        bool Button(Rect r, string text, bool on = false, GUIStyle st = null)
        {
            uiRects.Add(r);
            float since = Time.unscaledTime - btnPendingT; bool mine = since < 1.2f && SameRect(btnPending, r);
            Smoke(r, on, mine ? Mathf.Clamp01(1 - since / 0.5f) : 0);
            GUI.Label(r, text, st ?? (on ? sBtnOn : sBtn));
            if (Tapped(r)) { btnPending = r; btnPendingT = Time.unscaledTime; return false; }
            if (mine && since >= BTN_DELAY && since < 1.2f) { btnPendingT = -9; return true; }
            return false;
        }
        bool Option(Rect r, string id, string name, string desc, bool on)
        {
            uiRects.Add(r);
            var gold = new Color(0.72f, 0.52f, 1.0f);
            Smoke(r, on);
            float iw = 46 * k;
            string ico; ICON.TryGetValue(id, out ico);
            GUI.Label(new Rect(r.x + 2 * k, r.y, iw, r.height), ico ?? "", sMono);
            GUI.Label(new Rect(r.x + iw + 6 * k, r.y + 3 * k, r.width - iw - 10 * k, 18 * k), name, sName);
            GUI.Label(new Rect(r.x + iw + 6 * k, r.y + 19 * k, r.width - iw - 10 * k, r.height - 20 * k), desc, sDesc);
            return Tapped(r);
        }

        void OnGUI()
        {
            smokeFlat = false;
            if (Event.current.type != EventType.Repaint) return;
            long tG = System.Diagnostics.Stopwatch.GetTimestamp();
            // the open log lies over everything: a tap on it is the log's alone (nothing under it is pressed)
            consoleTaps.Clear();
            if (consoleOpen && consoleRect.width > 0)
                for (int i = taps.Count - 1; i >= 0; i--) if (consoleRect.Contains(taps[i])) { consoleTaps.Add(taps[i]); taps.RemoveAt(i); }
            LogHub.Pump();
            k = Mathf.Max(0.5f, Mathf.Min(Screen.height / 390f, Screen.width / 844f));
            safe = Screen.safeArea; safe.y = Screen.height - safe.yMax;
            if (texWhite == null) MakeUiAssets();
            if (sTitle == null || Mathf.Abs(sTitle.fontSize - Mathf.Max(8, Mathf.RoundToInt(15 * k))) > 0) Styles();
            uiRects.Clear();
            float W = Screen.width, H = Screen.height;
            if (LogHub.errors > seenErrors) { seenErrors = LogHub.errors; if (setDev) consoleOpen = true; }
            if (opening != null && !loadBusy) { OpeningGui(W,H); FinishGui(); return; }
            if (film!=null) { FilmGUI(W,H); FinishGui(); return; }
            if (introOn || introPending) { IntroGUI(W, H); FinishGui(); return; }      // (right after Unity's splash: black, then the intro)
            if (!ready || ascii == null) { if (Cine) { FinishGui(); return; } LoadingScreen(W, H); ConsoleUI(W, H, true); FinishGui(); return; }
            if (Cine) { if (ascii.final != null) GUI.DrawTexture(new Rect(0, 0, W, H), ascii.final, ScaleMode.StretchToFill, false); FinishGui(); return; }      // (a cinematic: the picture alone)
            var vr = ViewRect();
            if (!ascii.plain)
            {
                RenderTexture.active = null;   // the interface always goes to the screen
                if (ascii.final != null) GUI.DrawTexture(world ? vr : new Rect(0, 0, W, vr.height), ascii.final, ScaleMode.StretchToFill, false);
                else GUI.Label(new Rect(vr.x + 20 * k, vr.center.y, vr.width - 40 * k, 30 * k), "Кадр ASCII ещё не готов", sSmall);
            }
            if (PortalActive)
            {
                PortalGui(W, H);
                FinishGui();
                return;
            }
            if (inMenu && !world) MenuLandscape(W, H);
            if (world && !loadBusy && !menuFromWorld && !LanHandoffBusy && !perfRun)
            {
                if (invOpen)
                {
                    float veil = Mathf.SmoothStep(0, 1, pocketT / .3f) * (1 - Mathf.Max(0, pocketClose));
                    Fill(new Rect(0, 0, W, H), new Color(.014f,.012f,.026f,.43f*veil));
                }
                else { DrawLakeFish(); DrawMagicView(); }
            }
            SmokeLayerDraw();           // (all the interface's smoke at once, under its text)
            float L = safe.x + 12 * k, T = safe.y + 8 * k;
            if (perfRun)
            {   // the test: only the picture and a line of progress
                if (!perfNoGui) GUI.Label(new Rect(L, T, 600 * k, 22 * k), (perfPhase == 0 ? "Тест нагрузки: прогрев " + (perfLocIx + 1) + " из " + perfLocs.Count : perfPhase == 1 ? "Тест нагрузки: биом " + (perfLocIx + 1) + " из " + perfLocs.Count + " · " + LocTitle(loc) : "Тест нагрузки: " + LocTitle(loc) + " · " + (perfIx + 1) + " из " + PERF.Length + " · " + PERF[perfIx]), sTitle);
                FinishGui(); accG += Ms(tG); return;
            }
            if (loadBusy) { LoadingOverlayGUI(W, H); FinishGui(); accG += Ms(tG); return; }      // (a loading over everything)
            if (gfxDlg != null) { GfxDialogUI(W, H); ConsoleUI(W, H, false); FinishGui(); accG += Ms(tG); return; }      // (over everything: a word about the graphics)
            if (world) DrawDanger(W, H);
            if (LanHandoffBusy)
            {
                Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, .4f));
                GUI.Label(new Rect(W*.5f-210*k, H*.5f-15*k, 420*k, 30*k), lanStatus, sTitle);
                FinishGui(); return;
            }
            if (LanUpdateModal) { LanUpdateUI(W, H); FinishGui(); return; }
            if (inMenu && !world) { MenuUI(W, H); LanUpdateUI(W, H); ConsoleUI(W, H, false); FinishGui(); return; }
            if (world && menuFromWorld) { MenuUI(W, H); LanUpdateUI(W, H); ConsoleUI(W, H, false); FinishGui(); accG += Ms(tG); return; }
            if (!world) EditorUI(W, H, vr, L, T); else WorldUI(W, H, L, T);
            if (toastT > 0 && !string.IsNullOrEmpty(toast) && (!world || invOpen))
            {
                float a = Mathf.Clamp01(toastT / 0.4f); var r = new Rect(vr.center.x - 150 * k, H * 0.18f, 300 * k, 46 * k);
                var old = GUI.color; GUI.color = new Color(1, 1, 1, a); Smoke(r); GUI.Label(r, toast, sToast); GUI.color = old;
            }
            LanUpdateUI(W, H);
            if (setShowFps) GUI.Label(new Rect(vr.xMax - 330 * k, H - 18 * k - (H - safe.yMax), 320 * k, 16 * k), fpsText, sRight);
            ConsoleUI(W, H, false);
            FinishGui(); accG += Ms(tG);
        }
        void FinishGui() { taps.Clear(); uiRectsPrev.Clear(); uiRectsPrev.AddRange(uiRects); spDraw.Clear(); spDraw.AddRange(spCur); spCur.Clear(); }

        // ---------- loading screen and on-screen log ----------
        void LoadingScreen(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.01f, 0.02f, 1));
            float x = safe.x + 24 * k, y = safe.y + 20 * k, w = Mathf.Min(520 * k, W - 48 * k);
            GUI.Label(new Rect(x, y, w, 18 * k), Game.VERSION, sSmall);
            if (failed)
            {
                var stStyle = new GUIStyle(sBadge); stStyle.normal.textColor = new Color(1f, 0.45f, 0.4f);
                GUI.Label(new Rect(x, y + 24 * k, w, 22 * k), "Ошибка на шаге: " + stage, stStyle);
                consoleOpen = true;
            }
            // the bar at the bottom, in the middle: it runs after the steps done
            loadTarget = Mathf.Max(loadTarget, Mathf.Clamp01(stageIndex / (float)Mathf.Max(1, stageCount)));
            if (Event.current.type == EventType.Repaint) LoadStep(Time.unscaledDeltaTime);
            SmokeLayerDraw();
            LoadBar(W, H, failed ? "Ошибка" : "Загрузка", loadShown);
        }

        void ConsoleUI(float W, float H, bool loading)
        {
            float top = safe.y + (loading ? 140 : 40) * k;
            if (devArmourOpen && !loading) return;
            if (!setDev && !loading) { consoleOpen = false; consoleRect = Rect.zero; return; }      // (the log is the developer's)
            if (!consoleOpen)
            {
                consoleRect = Rect.zero;
                string tag = LogHub.errors > 0 ? "LOG · " + LogHub.errors + " ош." : "LOG";
                if (Button(new Rect(safe.x + 8 * k, H - (H - safe.yMax) - 30 * k, 96 * k, 24 * k), tag, LogHub.errors > 0)) consoleOpen = true;
                return;
            }
            var panel = new Rect(safe.x + 8 * k, top, safe.width - 16 * k, H - (H - safe.yMax) - top - 8 * k);
            consoleRect = panel;
            // (its own taps: the ones that fell on it, taken away from everything drawn before)
            taps.AddRange(consoleTaps); consoleTaps.Clear();
            Fill(panel, new Color(0, 0, 0, 0.96f)); Frame(panel, new Color(0.4f, 0.36f, 0.26f), Mathf.Max(1, k));
            uiRects.Add(panel);
            float bx = panel.xMax - 8 * k, by = panel.y + 6 * k, bh = 26 * k;
            if (Button(new Rect(bx - 90 * k, by, 90 * k, bh), "Скрыть")) consoleOpen = false;
            if (Button(new Rect(bx - 200 * k, by, 104 * k, bh), "Копировать")) { GUIUtility.systemCopyBuffer = LogHub.AllText(); ShowToast("Лог скопирован"); }
            if (ready && ascii != null && Button(new Rect(bx - 330 * k, by, 124 * k, bh), ascii.plain ? "Вернуть ASCII" : "Без ASCII", ascii.plain)) ascii.plain = !ascii.plain;
            if (ready && world && Button(new Rect(bx - 440 * k, by, 104 * k, bh), "Урон −10%")) Damage(10);
            if (ready && Button(new Rect(bx - 540 * k, by, 94 * k, bh), "Починить")) RestoreBody();
            bool dress=ready && DevCanDress && !loading;
            if(dress && Button(new Rect(bx-638*k,by,92*k,bh),"Броня")) OpenDevArmour();
            GUI.Label(new Rect(panel.x + 8 * k, by + 2 * k, panel.width - (dress?658:560) * k, bh), "Лог · ошибок: " + LogHub.errors + " · " + LogHub.FilePath, sSmall);
            var st = new GUIStyle(sSmall) { wordWrap = true, richText = false, fontSize = Mathf.Max(8, Mathf.RoundToInt(9.5f * k)) };
            if (mono != null) st.font = mono;
            float lineH = st.lineHeight + 1, y = panel.yMax - 6 * k, x = panel.x + 8 * k, w = panel.width - 16 * k;
            for (int i = LogHub.lines.Count - 1; i >= 0 && y > by + bh + 6 * k; i--)
            {
                var l = LogHub.lines[i];
                string text = (l.count > 1 ? "(×" + l.count + ") " : "") + (l.text.Length > 900 ? l.text.Substring(0, 900) + "…" : l.text);
                float h = st.CalcHeight(new GUIContent(text), w);
                y -= h + 2 * k; if (y < by + bh + 6 * k) break;
                bool err = l.type == LogType.Error || l.type == LogType.Exception || l.type == LogType.Assert;
                st.normal.textColor = err ? new Color(1f, 0.5f, 0.45f) : l.type == LogType.Warning ? new Color(0.95f, 0.8f, 0.4f) : new Color(0.8f, 0.8f, 0.78f);
                GUI.Label(new Rect(x, y, w, h), text, st);
            }
        }

        void EditorUI(float W, float H, Rect vr, float L, float T)
        {
            GUI.Label(new Rect(L, T, 320 * k, 22 * k), "СОЗДАНИЕ ГЕРОЯ", sTitle);
            GUI.Label(new Rect(L, T + 20 * k, 320 * k, 14 * k), VERSION + " · свайп — вращать, щипок — зум", sSmall);
            int si = cfg.sex == 'f' ? 1 : 0;
            string an = "", wn = "";
            foreach (var a in Character.ARMORS) if (a[0] == cfg.armor) an = a[1];
            foreach (var w in Character.WEAPONS) if (w[0] == cfg.weapon) wn = w[1];
            GUI.Label(new Rect(L, H - (H - safe.yMax) - 52 * k, 320 * k, 50 * k), "<b>" + SEXNAME[si] + "</b> · " + cfg.height + " см · " + (cfg.body != null ? Mathf.Round(cfg.body[1]) + " кг" : Character.BUILDS[cfg.build]) + "\n" + an + "\n" + wn, sBadge);
            // view buttons
            if (Button(new Rect(vr.xMax - 196 * k, T, 62 * k, 24 * k), "МЕНЮ")) { inMenu = true; menuPage = 0; }
            if (Button(new Rect(vr.xMax - 128 * k, T, 58 * k, 24 * k), "АВТО", autoRotate)) autoRotate = !autoRotate;
            if (Button(new Rect(vr.xMax - 66 * k, T, 58 * k, 24 * k), "СБРОС")) cam = CAM0;
            if (Button(new Rect(vr.xMax - 128 * k, T + 28 * k, 120 * k, 24 * k), ascii.plain ? "Aa: БЕЗ ASCII" : ascii.surfaceGlyphs ? "Aa: НА МОДЕЛЯХ" : "Aa: СЕТКОЙ", ascii.surfaceGlyphs && !ascii.plain))
            {
                if (ascii.plain) { ascii.plain = false; if (!ascii.surfaceGlyphs) ToggleGlyphMode(); else ShowToast("Символы на моделях"); }
                else if (setDev && !ascii.surfaceGlyphs) { ascii.plain = true; ShowToast("Обычный 3D-рендеринг"); }
                else ToggleGlyphMode();
            }

            // panel
            float px = vr.xMax, pw = W - px, right = safe.xMax;
            var panel = new Rect(px, 0, pw, H);           // (no panel of its own: each button and the list of sliders are their own smoke, running together where they meet)
            uiRects.Add(panel);
            float x0 = px + 10 * k, cw = right - x0 - 10 * k, y = safe.y + 8 * k;
            if (devLocations && setDev && !lanCreatingHero)
            {
                bodyList = sliderRect = Rect.zero;
                bodyTracks.Clear(); bodyTrackIx.Clear();
                DevLocations(x0,y,cw);
                return;
            }
            devLocations = false;
            string[] tabs = { "ТЕЛО", "БРОНЯ", "ОРУЖИЕ" };
            float tw = (cw - 8 * k) / 3;
            for (int i = 0; i < 3; i++) if (Button(new Rect(x0 + i * (tw + 4 * k), y, tw, 28 * k), tabs[i], tab == i)) tab = i;
            y += 36 * k;
            float bottom = H - (H - safe.yMax) - 8 * k - 34 * k;
            sliderRect = Rect.zero;
            bodyList = Rect.zero; bodyTracks.Clear(); bodyTrackIx.Clear(); bodyFields.Clear();
            if (tab == 0)
            {
                float hw = (cw - 6 * k) / 2;
                if (Button(new Rect(x0, y, hw, 28 * k), SEXNAME[0], si == 0)) SetSex('m');
                if (Button(new Rect(x0 + hw + 6 * k, y, hw, 28 * k), SEXNAME[1], si == 1)) SetSex('f');
                y += 34 * k;
                // presets for the sex: a drop-down list
                string pn = presetIx >= 0 ? Body.PRESETS[presetIx] : "свой";
                if (Button(new Rect(x0, y, cw, 26 * k), "ТЕЛОСЛОЖЕНИЕ: " + pn.ToUpper() + (presetOpen ? "  ▴" : "  ▾"), presetOpen)) presetOpen = !presetOpen;
                y += 30 * k;
                if (presetOpen)
                {
                    for (int pi = 0; pi < Body.PRESETS.Length; pi++)
                        if (Button(new Rect(x0 + 8 * k, y + pi * 30 * k, cw - 16 * k, 26 * k), Body.PRESETS[pi], presetIx == pi))
                        {
                            cfg.body = Body.Preset(pi, cfg.sex, cfg.height); presetIx = pi; presetOpen = false; bodyDirty = true;
                        }
                    y += Body.PRESETS.Length * 30 * k + 4 * k;
                }
                if (cfg.body == null) ResetBody();
                // the list of sliders, scrolled by dragging
                bodyList = new Rect(x0, y, cw, bottom - 6 * k - y); uiRects.Add(bodyList);
                Smoke(new Rect(bodyList.x - 6 * k, bodyList.y - 4 * k, bodyList.width + 18 * k, bodyList.height + 8 * k));        // (the sliders lie in a cloud of their own, with room round them)
                float rowH = 40 * k, headH = 22 * k, yy = 0; int grp = -1;
                GUI.BeginGroup(bodyList);
                for (int ix = 0; ix < Body.N; ix++)
                {
                    var bp = Body.ALL[ix];
                    if (bp.group != grp) { grp = bp.group; float hy = yy - bodyScroll; if (hy > -headH && hy < bodyList.height) GUI.Label(new Rect(0, hy + 4 * k, cw, 16 * k), Body.GROUPS[grp], sTitle); yy += headH; }
                    float ry = yy - bodyScroll; yy += rowH;
                    if (ry < -rowH || ry > bodyList.height) continue;
                    float shown; string txt = BodyText(ix, out shown);
                    GUI.Label(new Rect(0, ry, cw * 0.62f, 16 * k), bp.label, sSmall);
                    if (setDev)
                    {   // developer: tap the number to type any value, up to fifty times past the slider's range
                        float raw = ix == 0 ? cfg.height : cfg.body[ix];
                        var tf = new Rect(cw * 0.72f, ry - 1 * k, cw * 0.28f, 19 * k);
                        Fill(tf, new Color(0.12f, 0.12f, 0.15f, 0.95f)); Frame(tf, new Color(0.72f, 0.52f, 1.0f, 0.8f), Mathf.Max(1, k));
                        GUI.Label(new Rect(tf.x, tf.y + 2 * k, tf.width - 4 * k, tf.height), raw.ToString("0.###"), sRightSmall);
                        if (bp.factor) GUI.Label(new Rect(cw * 0.4f, ry, cw * 0.3f, 16 * k), txt, sRightSmall);
                        var absF = new Rect(bodyList.x + tf.x, bodyList.y + tf.y, tf.width, tf.height);
                        if (absF.yMax > bodyList.y && absF.y < bodyList.yMax) { bodyFields.Add(absF); if (Tapped(absF)) OpenKeyboard(ix); }
                    }
                    else GUI.Label(new Rect(cw * 0.62f, ry, cw * 0.38f, 16 * k), txt, sRightSmall);
                    // slider
                    float v = ix == 0 ? cfg.height : cfg.body[ix], u = Mathf.Clamp01((v - bp.min) / (bp.max - bp.min));
                    var track = new Rect(8 * k, ry + 25 * k, cw - 16 * k, 4 * k);
                    Fill(track, new Color(0.25f, 0.24f, 0.22f)); Fill(new Rect(track.x, track.y, track.width * u, track.height), new Color(0.72f, 0.52f, 1.0f));
                    float d0 = Body.Def(ix, cfg.sex); if (ix == 1) d0 = Body.DefaultWeight(cfg.sex, cfg.height); if (ix == 0) d0 = cfg.sex == 'f' ? 167 : 180;
                    Fill(new Rect(track.x + track.width * Mathf.Clamp01((d0 - bp.min) / (bp.max - bp.min)) - k, track.y - 3 * k, 2 * k, 10 * k), new Color(0.6f, 0.58f, 0.5f));   // the default
                    bool outside = v < bp.min || v > bp.max;
                    GUI.color = outside ? new Color(1f, 0.45f, 0.35f) : Color.white;
                    GUI.DrawTexture(new Rect(track.x + track.width * u - 8 * k, track.y - 7 * k, 16 * k, 16 * k), texDisc); GUI.color = Color.white;
                    var abs = new Rect(bodyList.x + track.x - 8 * k, bodyList.y + ry + 14 * k, track.width + 16 * k, 24 * k);
                    if (abs.yMax > bodyList.y && abs.y < bodyList.yMax) { bodyTracks.Add(abs); bodyTrackIx.Add(ix); }
                }
                GUI.EndGroup();
                bodyScrollMax = Mathf.Max(0, yy - bodyList.height); bodyScroll = Mathf.Clamp(bodyScroll, 0, bodyScrollMax);
                if (bodyScrollMax > 0)
                {   // scroll bar
                    float bh = bodyList.height * bodyList.height / (bodyList.height + bodyScrollMax);
                    Fill(new Rect(bodyList.xMax + 3 * k, bodyList.y + (bodyList.height - bh) * bodyScroll / bodyScrollMax, 3 * k, bh), new Color(0.72f, 0.52f, 1.0f, 0.6f));
                }
            }
            else
            {
                var list = tab == 1 ? Character.ARMORS : Character.WEAPONS;
                float oh = Mathf.Min(48 * k, (bottom - 6 * k - y) / list.Length - 4 * k);
                for (int i = 0; i < list.Length; i++)
                {
                    var r = new Rect(x0, y + i * (oh + 4 * k), cw, oh);
                    bool on = tab == 1 ? cfg.armor == list[i][0] : cfg.weapon == list[i][0];
                    if (Option(r, list[i][0], list[i][1], list[i][2], on)) { if (tab == 1) SetArmor(list[i][0]); else SetWeapon(list[i][0]); }
                }
            }
            bool showWorlds = setDev && !lanCreatingHero;
            float bw = showWorlds ? (cw - 18 * k) / 4 : (cw - 24 * k) / 5;
            if (Button(new Rect(x0, bottom, bw, 32 * k), "СЛУЧ.")) Randomize();
            float xPlay = x0 + bw + 6 * k;
            if (!showWorlds)
            {
                if (Button(new Rect(xPlay, bottom, cw - bw - 6 * k, 32 * k), "В ПУТЬ ▶", true))
                {
                    if (lan == null) { PlayerPrefs.SetInt("char_made", 1); PlayerPrefs.Save(); }
                    StartStory();
                }
                return;
            }
            if (Button(new Rect(xPlay, bottom, cw - bw - 6*k, 32*k), "ВЫБРАТЬ ЛОКАЦИЮ  ▾", true))
                devLocations = true;
        }

        // A tap on the hero still opens the backpack alongside the visible controls.
        void WorldUI(float W, float H, float L, float T)
        {
            if (invOpen) { PocketUI(W, H); return; }
            if(devArmourOpen && DevCanDress) { DevArmourPanel();return; }
            DevArmourKey();
            if(!IsFishing && !QuestLocksControls && !perfRun)
            {
                GearHud();
                DrawMagicBanner();
            }
            if(gallery) { GalleryHud();return; }
            if (ratMaze != null) { RatMazeGUI(); return; }
            if (armorTest != null) { ArmorTestGUI(); return; }
            if (QuestLocksControls) { QuestGUI(W, H); return; }
            if (!IsFishing)
            {
                StoryGUI(W, H);
                if (story) QuestGUI(W, H);
                if (setDev && loc != null && loc != tavern) SkyUI();
            }
            FishingGui(W, H);
        }

        // ---------- sounds ----------
        Sfx sfx; readonly float[] footUp = { 1, 1 }, footPrevY = { 0, 0 }, footPrevDy = { 0, 0 }, footT = { 0, 0 }; float stepDist;
        void Step(float sp)
        {
            string sf = Surface(); float v = Mathf.Lerp(0.3f, 0.6f, Mathf.Clamp01(sp / 4.5f));
            if (sf == "water") { sfx.Play(loc.DepthW(pos) > 0.3f ? "splash" : "step_water", v * 0.9f); return; }
            if (sf == "puddle") { sfx.Play("step_water", v * 0.9f, 1, 0.09f); WxSpray(false, sp); return; }      // a puddle on the meadow: a splash, rings
            if (sf == "snow" && sp > 2.6f) WxSpray(true, sp);                                                  // snow kicked up on a run
            if (sf == "snow") v *= 1.2f; if (sf == "mud") v *= 0.9f;
            sfx.Play("step_" + sf, v, 1, 0.09f, null, 0, true);
            if (openSky && skyS.Rain > 0.3f && sf != "stone" && sf != "wood") sfx.Play("step_water", v * 0.35f * skyS.Rain, 1.2f);      // wet ground
            plateT -= 1; if (sp > 3 && plateT <= 0) { sfx.Play("plates", 0.12f); plateT = 2 + Random.Range(0, 3); }      // the plates of the armour on a run
        } bool wasCut; float waterNearT, waterNear = 99, plateT;
        string Surface()
        {
            if (loc == tavern) return "wood";
            float wd = loc.DepthW(pos);
            if (wd > 0.04f) return "water";
            if (loc is StoryLocation) { var b = ((StoryLocation)loc).BiomeAtW(pos); return b == "tavern" ? "wood" : b == "meadow" ? (story ? WeatherSurface() : skyS.SnowCover > 0.45f ? "snow" : "grass") : "stone"; }
            if (loc != cave && !(loc is Mockup mw && mw.Underground)) { var ws = WeatherSurface(); if (ws != "grass") return ws; }      // puddles, ice, snow
            if (loc == cave) return "stone";
            if (loc == field || loc == forest) return "grass";
            var m = loc as Mockup;
            if (m != null)
                switch (m.kind)
                {
                    case "swamp": case "toxic": return "mud";
                    case "bright": case "crystal": return "stone";
                    case "snow": return "snow";
                    case "wastes": return "gravel";
                    case "grim": return "dirt";
                }
            return "grass";
        }
        int phaseFoot;
        void UpdateSound(float dt)
        {
            if (sfx == null) return;
            sfx.ear = pos; if (sceneCam != null) sfx.earRight = sceneCam.transform.right;
            // steps: a foot that comes down - the lowest point of its fall (on a run the feet hardly touch the height
            // they stand at, so a fixed height missed steps); and if the feet say nothing while he moves on, the distance
            // walked keeps the beat
            if (player != null && !invOpen && !player.Airborne && hp>0)
            {
                float sp = player.Velocity.magnitude;
                bool stepped = false; int stepFoot=phaseFoot;
                for (int si = 0; si < 2; si++)
                {
                    float y = player.FootLift(si); if (y > 8) continue;
                    footT[si] -= dt;
                    if (footPrevDy[si] < -0.0005f && y - footPrevY[si] >= 0 && footPrevY[si] < 0.09f && footT[si] <= 0 && footUp[si] > 0) { stepped = true; stepFoot=si; footT[si] = 0.16f; footUp[si] = 0; }
                    if (y > footPrevY[si] + 0.001f && y > 0.03f) footUp[si] = 1;
                    footPrevDy[si] = y - footPrevY[si]; footPrevY[si] = y;
                }
                if (sp > 0.25f || player.Attacking)
                {
                    stepDist += sp * dt;
                    float stride = Mathf.Lerp(0.62f, 1.1f, Mathf.Clamp01((sp - 1.4f) / 3.5f));
                    if (!stepped && stepDist > stride * 1.35f) stepped = true;
                    if (stepped) { stepDist = 0; phaseFoot=1-stepFoot; player.Signal(stepFoot==0?HeroMarker.Footstep_L:HeroMarker.Footstep_R); Step(sp); }
                }
                else stepDist = 0;
                // a cut: the blade's whoosh as the edge starts to travel
                bool cut = player.Cutting;
                if (cut && !wasCut) { sfx.Play("swing", 0.5f, 1, 0.1f); sfx.Play("blade", 0.22f, 1.1f); }
                wasCut = cut;
            }
            // the beds of the place, the time and the weather
            bool inside = loc == tavern || loc is StoryLocation innRoom && innRoom.inn!=null;
            bool cav = !inside && (loc==cave || loc is Mockup underground && underground.Underground ||
                loc is StoryLocation room && !room.outdoor);
            float shelter=inside?.25f:cav?.08f:1;
            if(skyS.TakeThunder(out float metres,out float pan)) sfx.Thunder(metres,pan,shelter);
            sfx.Shelter(shelter,dt);
            var mk = loc as Mockup; string kind = mk != null ? mk.kind : loc == field ? "field" : loc == forest ? "forest" : "";
            if (inside) { sfx.Bed("amb_fire", 0.32f); if (skyS.Rain > 0.1f) sfx.Bed("amb_rain", skyS.Rain * 0.15f); }
            else
            {
                float day = skyS.DayK, rain = skyS.Rain, dry = 1 - Mathf.Clamp01(rain * 2 + skyS.Snow * 1.5f);
                sfx.Bed("amb_wind", (cav ? 0.05f : 0.1f + 0.28f * windStr) * (1 + 0.6f * skyS.Snow + 0.5f * Mathf.Max(0, rain - 0.6f)));
                float muff = cav ? 0.05f : 1;
                sfx.Bed("amb_rain", Mathf.Min(rain, 0.6f) / 0.6f * 0.45f * (1 - Mathf.Clamp01((rain - 0.7f) / 0.3f) * 0.5f) * muff);
                sfx.Bed("amb_rain_heavy", Mathf.Clamp01((rain - 0.6f) / 0.4f) * 0.6f * muff);
                bool green = kind == "field" || kind == "forest" || kind == "bright" || kind == "autumn" || kind == "swamp";
                if (!cav && green) sfx.Bed("amb_birds", day * dry * (1 - skyS.Winter) * 0.3f);
                if (story && loc is StoryLocation meadow && meadow.HasMeadowInsects && MeadowNight)
                    sfx.Bed("amb_crickets", Mathf.Lerp(.13f,.24f,dry));
                else if (!cav && (green || kind == "grim"))
                    sfx.Bed("amb_crickets", (1 - day) * dry * (1 - skyS.Winter) * 0.22f);
                if (cav || kind == "grim" || kind == "toxic" || kind == "swamp" || kind == "wastes") sfx.Bed("amb_eerie", cav ? 0.12f : 0.22f * (1 - 0.5f * day));
                // running water nearby: how far the nearest deep water is (looked around the hero now and then)
                waterNearT -= dt;
                if (waterNearT <= 0)
                {
                    waterNearT = 0.4f; waterNear = 99;
                    if (loc.HasWater)
                        for (int r = 1; r <= 4 && waterNear > 90; r++)
                            for (int a = 0; a < 8; a++)
                            {
                                float rr = r * 2f, an = a * Mathf.PI / 4;
                                if (loc.DepthW(pos + new Vector3(Mathf.Cos(an) * rr, 0, Mathf.Sin(an) * rr)) > 0.12f) { waterNear = rr; break; }
                            }
                    if (loc.DepthW(pos) > 0.12f) waterNear = 0;
                }
                if (waterNear < 90) sfx.Bed("amb_stream", 0.4f * Mathf.Clamp01(1 - waterNear / 9f) * (kind == "swamp" || kind == "toxic" ? 0.5f : 1));

            }
            sfx.Update(dt);
        }
        void Sound(string g, float vol, Vector3 at) { if (sfx != null) sfx.Play(g, vol, 1, 0.08f, at); }

        // ---------- the sky by hand (developer mode) ----------
        void SkyUI()
        {
            float bw = 74 * k, bh = 24 * k, gap = 4 * k, x1 = safe.xMax - 8 * k, y = safe.y + 8 * k;
            if (Button(new Rect(x1 - 96 * k, y, 96 * k, bh), skyOpen ? "НЕБО ▴" : "НЕБО ▾", skyOpen)) skyOpen = !skyOpen;
            if (!skyOpen) return;
            y += bh + gap;
            void RowB(string[] names, int cur, System.Action<int> set)
            {
                for (int i = 0; i < names.Length; i++)
                    if (Button(new Rect(x1 - (names.Length - i) * (bw + gap) + gap, y, bw, bh), names[i], cur == i)) set(i);
                y += bh + gap;
            }
            RowB(Sky.TOD, skyS.tod, i => { if (story) StorySetTod(i); else skyS.tod = i; });
            RowB(Sky.SEASON, skyS.season, i => { if (story) StorySetSeason(i); else skyS.season = i; });
            // precipitation: on/off, then how strong (snow in winter, rain otherwise)
            if (Button(new Rect(x1 - 4 * (bw + gap) + gap, y, bw, bh), (skyS.precip ? "[x] " : "[ ] ") + "Осадки", skyS.precip))
            {
                if (wx.Falling) wx.Stop(); else wx.Start(1, 600);
            }
            for (int i = 0; i < 3; i++)
                if (Button(new Rect(x1 - (3 - i) * (bw + gap) + gap, y, bw, bh), Sky.LEVEL[i], skyS.precip && skyS.level == i && !wx.stormy)) wx.Start(i, 600,false);
            y += bh + gap;
            WeatherDevRow(x1, ref y, bw, bh, gap);
        }

        // ---------- backpack ----------
        // After the classic paper doll of RPGs: the hero himself in the left window (the camera turns to him, he stands
        // still); what is missing of him is outlined in red dots on the model; the weapon slots beside his hands. On the
        // right the backpack, drawn in characters, with its grid of cells.
        Rect BackpackLayout(float W, float H, out Rect btn, out Rect rp)
        {
            float bw = 150 * k, bx = safe.x + 14 * k, R = safe.xMax - 12 * k, T = safe.y + 46 * k;
            btn = new Rect(bx, 0, bw, H);
            float px0 = bx + bw + 16 * k, pw = R - px0, ph = safe.yMax - 10 * k - T, lw = pw * 0.5f;
            rp = new Rect(px0 + lw + 10 * k, T, pw - lw - 10 * k, ph);
            return new Rect(px0, T, lw, ph);
        }
        string ArmorName() { foreach (var x in Character.ARMORS) if (x[0] == cfg.armor) return x[1]; return "—"; }
        string WeaponName() { foreach (var x in Character.WEAPONS) if (x[0] == cfg.weapon) return x[1]; return "—"; }
        static readonly string[] SHIELD_ICON = { " /-\\ ", " |+| ", " \\_/ ", "     " };
        string[] SlotArt(string id)
        {
            string[] art = null;
            if (id == "shieldonly") art = SHIELD_ICON;
            else if (id != null) { string ic; if (ICON.TryGetValue(id, out ic)) art = ic.Split('\n'); }
            var o = new string[6]; o[0] = ".-------."; o[5] = "'-------'";
            for (int i = 0; i < 4; i++) { string l = art != null && i < art.Length ? art[i] : ""; l = (l + "     ").Substring(0, 5); o[i + 1] = "| " + l + " |"; }
            return o;
        }
        // ---------- the shadow pocket ----------
        // A tap on the hero tears a pocket of his shadow open in the middle of the screen: ASCII smoke gathers into an
        // oval a third of the screen in size (0.35 s), puffs break off its rim and drift away, and the windows come up on
        // its dark hollow (0.65 s). The game goes on around it; a tap outside the smoke closes it (the smoke blows apart).
        // Two windows: the hero's state (a live projection of him - as he stands, moves, with the limbs he has - and his
        // integrity, limbs, armour, weapons) and the backpack.
        // the two clouds: a smaller one on the left (the hero), a larger one on the right (the backpack, the map, the
        // notes), together about 60 % of the screen. Opening the map or a note runs them together into one wide cloud
        // (pocketExp 0..1). Each cloud: centre x, y, radius, how much wider than tall.
        void PocketClouds(float W, float H, out Vector4 c1, out Vector4 c2)
        {
            float col = PocketBtnR(H) * 2 + 22 * k;           // (the column of the game's buttons on the left)
            float r2 = Mathf.Min(H * 0.47f, Mathf.Sqrt(0.6f * W * H / (Mathf.PI * (1 + 0.62f * 0.62f)))), r1 = r2 * 0.62f;
            float overlap = r1 * 0.45f, total = 2 * r1 + 2 * r2 - overlap, avail = W * 0.96f - col;
            if (total > avail) { float f = avail / total; r1 *= f; r2 *= f; overlap *= f; total *= f; }
            float x0 = col + (W - col) / 2 - total / 2, cy = H / 2;
            var a = new Vector4(x0 + r1, cy + r2 * 0.12f, r1, 1); var b = new Vector4(x0 + 2 * r1 - overlap + r2, cy, r2, 1);
            float e = Mathf.SmoothStep(0, 1, pocketExp);
            if (e > 0)
            {
                float rm = H * 0.46f, st = Mathf.Min(2.0f, (W - col) * 0.46f / rm);
                var m = new Vector4(col + (W - col) / 2, H / 2, rm, st);
                a = Vector4.Lerp(a, m, e); b = Vector4.Lerp(b, m, e);
            }
            c1 = a; c2 = b;
        }
        static bool InCloud(Vector2 p, Vector4 c, float k2) { var d = p - new Vector2(c.x, c.y); d.x /= Mathf.Max(0.01f, c.w); return d.magnitude < c.z * k2; }
        bool InPocket(Vector2 p)
        {
            if(nearPanel.Contains(p)||pagePanel.Contains(p)) return true;
            Vector4 a, b; PocketClouds(Screen.width, Screen.height, out a, out b);
            if (InCloud(p, a, 1.05f) || InCloud(p, b, 1.05f)) return true;
            for (int i = 0; i < 4; i++) { var r = PocketBtn(Screen.width, Screen.height, i); if ((p - r.center).magnitude < r.width * 0.6f) return true; }
            return false;
        }
        Rect PocketProjRect(float W, float H)
        {
            Vector4 a, b; PocketClouds(W, H, out a, out b);
            float h = a.z * 1.55f, w = h * 0.75f; return new Rect(a.x - w / 2, a.y - h / 2, w, h);
        }
        /// the right cloud's working area (the cells, the small map, the list of notes)
        Rect PocketGrid(float W, float H, out float cell)
        {
            float save = pocketExp; pocketExp = 0;
            Vector4 a, b; PocketClouds(W, H, out a, out b); pocketExp = save;
            // 5 x 5 in sight (of 5 x 10), as big as fits in the cloud with the buttons under it
            float side = b.z * 1.3f; cell = Mathf.Floor(Mathf.Min(side / 5f, (side - 30 * k) / 5f));
            float gw = cell * 5, gh = cell * 5; return new Rect(b.x - gw / 2, b.y - gh / 2 - 12 * k, gw, gh);
        }
        /// the one wide cloud's working area (the opened map or note)
        Rect PocketBigRect(float W, float H)
        {
            float col = PocketBtnR(H) * 2 + 22 * k;
            float rm = H * 0.46f, st = Mathf.Min(2.0f, (W - col) * 0.46f / rm), cx = col + (W - col) / 2;
            float w = 2 * rm * st * 0.72f, h = 2 * rm * 0.74f; return new Rect(cx - w / 2, H / 2 - h / 2, w, h);
        }
        Material keyMat; int pocketSlideFrom = 1;
        float PocketBtnR(float H) { return Mathf.Min(H * 0.085f, 64 * k); }
        /// the game's buttons: spheres of smoke in a column on the left of the pocket
        Rect PocketBtn(float W, float H, int i)
        {
            float r = PocketBtnR(H), gap = Mathf.Min(16 * k, (H - 8 * r) / 5), y0 = H / 2 - (4 * 2 * r + 3 * gap) / 2;
            float g = Mathf.SmoothStep(0, 1, pocketT / 0.35f) * (pocketClose >= 0 ? 1 - pocketClose : 1), rr = r * Mathf.Max(0.05f, g);
            float cx = safe.x + 12 * k + r, cy = y0 + r + i * (2 * r + gap);
            return new Rect(cx - rr, cy - rr, 2 * rr, 2 * rr);
        }
        // The right page cycles through equipment, inventory, map and journal.
        int pocketPage, pocketBig, pocketBigShown; float pocketExp, pocketPageT = 1; int pocketSwipe;
        readonly Vector4[] pRim = new Vector4[44], pFly = new Vector4[16];
        static float Hh(float n) { float x = Mathf.Sin(n * 127.1f) * 43758.5453f; return x - Mathf.Floor(x); }
        /// the puffs of the pocket's smoke, on the CPU: the billows that make up the rims (more on the larger cloud, by its
        /// length of edge) and the puffs that break off - slowly, not far - and shrink away
        void PocketPuffs(Vector4 c1, Vector4 c2)
        {
            float t = pocketT, cl = pocketClose < 0 ? 0 : pocketClose;
            float g = Mathf.SmoothStep(0, 1, t / 0.35f) * (1 + 0.06f * Mathf.Sin(Mathf.Clamp01(t / 0.7f) * Mathf.PI)), s = Mathf.Max(g, 0.02f) * (1 + 0.3f * cl);
            float rr = Mathf.Min(c1.z, c2.z), share1 = c1.z * c1.w / (c1.z * c1.w + c2.z * c2.w);
            for (int k = 0; k < pRim.Length; k++)
            {
                bool left = k < Mathf.RoundToInt(pRim.Length * share1); var C = left ? c1 : c2;
                int n = left ? Mathf.RoundToInt(pRim.Length * share1) : pRim.Length - Mathf.RoundToInt(pRim.Length * share1), ix = left ? k : k - (pRim.Length - n);
                float h1 = Hh(k + 0.7f), h2 = Hh(k * 5.3f + 2.1f);
                float a = (ix + 0.35f * h1) / Mathf.Max(1, n) * Mathf.PI * 2 + t * 0.05f * (h2 - 0.5f);
                float ph = Mathf.Repeat(t / (1.8f + 1.4f * h2) + h1, 1f), sw = Mathf.Sin(ph * Mathf.PI);
                float rad = rr * s * (0.07f + 0.07f * sw + 0.04f * h2);
                float ro = C.z * s * (0.93f + 0.05f * sw);
                pRim[k] = new Vector4(C.x + Mathf.Cos(a) * ro * C.w, C.y + Mathf.Sin(a) * ro, rad, 0);
            }
            for (int q = 0; q < pFly.Length; q++)
            {
                float h1 = Hh(q * 2.9f + 11.3f), h2 = Hh(q * 7.1f + 4.4f), L = 1.6f + 1.2f * h2;
                float ph = Mathf.Repeat(t / L + h1, 1f); var C = h1 < share1 ? c1 : c2;
                float a = h2 * Mathf.PI * 2 + 0.2f * ph;
                float dist = C.z * s * (0.95f + (0.1f + 0.18f * h1) * ph);          // (slow and not far)
                float rad = rr * s * (0.08f + 0.07f * h2) * (1 - ph) * Mathf.Clamp01(t / 0.25f);
                pFly[q] = new Vector4(C.x + Mathf.Cos(a) * dist * C.w, C.y + Mathf.Sin(a) * dist, rad, ph);
            }
        }

        // ---- the notes: what the hero finds to read (lore). The first is his own, though he does not remember writing it ----
        class Note { public string title, text; }
        static readonly Note[] NOTES = {
            new Note { title = "Записи без подписи", text =
"<i>Почерк мой. Я не помню, как писал это.</i>\n\n" +
"<b>3-й день Жатвы, 412 г. от Ухода Братьев.</b>\nНас шестеро, все из рыцарей Церкви Примара. Приказ отца Ильвара: спуститься в старые катакомбы под Вельдской пустошью, найти, откуда идёт голос, и запечатать. Пастухи говорят, по ночам земля там шепчет на языке, которого никто не знает.\n\n" +
"<b>5-й день Жатвы.</b>\nВход нашли у леса, за каменной осыпью. Внизу сыро, со сводов капает. Факелы горят хуже, чем должны. Бран говорит, что воздух здесь «старый».\n\n" +
"<b>7-й день Жатвы.</b>\nНашли кости, вросшие в стену. Это не захоронение, кости будто растут из камня. Отец Ильвар велел не смотреть на них долго. Шёпот слышат уже все.\n\n" +
"<b>9-й день Жатвы.</b>\nПотеряли Эдрика и Бриса. Тени отделились от стен и забрали их, а доспехи остались лежать пустые, будто внутри никого никогда не было. Мы идём дальше: приказ есть приказ.\n\n" +
"<b>10-й день Жатвы.</b>\nОтец Ильвар понял, чей это голос. Он побелел и сказал, что Церковь знала, куда нас посылает. Голос зовёт меня по имени. Я забываю имя, когда пытаюсь его записать.\n\n" +
"<b>?? день.</b>\nТемно. Руки не мои. Если кто-то найдёт это: не снимай шлем с мёртвых. Они" },
        };

        // ---- the map: the world rasterised once (3 points a metre) into a texture of colours and classes, drawn in
        // characters by Hidden/AsciiHero/Map; it can be dragged and pinched (zoomed); the hero is an arrow ----
        Texture2D mapTex; Rect mapWorld; const float MAP_PPM = 4f; Material mapMat;
        Vector2 mapCenter; float mapMpp = -1; bool mapFollow = true, mapFitPending;
        static Color32 C32(uint c) { return new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255); }
        static string KindOf(Location l) { var m = l as Mockup; return m != null ? m.kind : l.id; }
        static uint GroundCol(string id)
        {
            switch (id)
            {
                case "field": return 0x3a6a2c; case "forest": return 0x2a5428; case "cave": return 0x4a4850; case "swamp": return 0x4a5628; case "toxic": return 0x3a3428;
                case "bright": return 0xa8a090; case "grim": return 0x5a544e; case "wastes": return 0xb89a68; case "crystal": return 0x3a3448; case "autumn": return 0x8a5a24; case "snow": return 0xe8eef4;
                default: return 0x404040;
            }
        }
        static uint WaterCol(string id) { return id == "swamp" ? 0x5a6a2au : id == "toxic" ? 0x7aff3au : id == "crystal" ? 0x8a6ad0u : id == "grim" ? 0x6a6078u : 0x4a7ad0u; }
        void BuildMapTex()
        {
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
            foreach (var l in outdoor) { var r = Core(l); x0 = Mathf.Min(x0, r.xMin); x1 = Mathf.Max(x1, r.xMax); z0 = Mathf.Min(z0, r.yMin); z1 = Mathf.Max(z1, r.yMax); }
            x1 = Mathf.Max(x1, Field.INN.x + 4); x0 -= 2; z0 -= 2; x1 += 2; z1 += 2;
            mapWorld = Rect.MinMaxRect(x0, z0, x1, z1);
            int W = Mathf.CeilToInt(mapWorld.width * MAP_PPM), H = Mathf.CeilToInt(mapWorld.height * MAP_PPM);
            var px = new Color32[W * H];
            void Set(int i, int j, uint col, int cls) { if (i < 0 || j < 0 || i >= W || j >= H) return; var c = C32(col); c.a = (byte)Mathf.Clamp(cls * 16, 0, 255); px[j * W + i] = c; }
            int PX(float x) { return Mathf.FloorToInt((x - x0) * MAP_PPM); } int PZ(float z) { return Mathf.FloorToInt((z - z0) * MAP_PPM); }
            void Disc(float x, float z, float r, uint col, int cls) { int i0 = PX(x - r), i1 = PX(x + r), j0 = PZ(z - r), j1 = PZ(z + r); for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { float wx = x0 + (i + 0.5f) / MAP_PPM - x, wz = z0 + (j + 0.5f) / MAP_PPM - z; if (wx * wx + wz * wz <= r * r) Set(i, j, col, cls); } }
            void Box(float ax, float az, float bx, float bz, uint col, int cls) { for (int j = PZ(az); j <= PZ(bz); j++) for (int i = PX(ax); i <= PX(bx); i++) Set(i, j, col, cls); }
            // ground, grass and water, place by place
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    float x = x0 + (i + 0.5f) / MAP_PPM, z = z0 + (j + 0.5f) / MAP_PPM; var p2 = new Vector2(x, z);
                    Location at = null; foreach (var l in outdoor) if (Core(l).Contains(p2)) { at = l; break; }
                    if (at == null) { if (x > Field.INN.x - 4 && x < Field.INN.x + 4 && Mathf.Abs(z) < 4) Set(i, j, GroundCol("field"), 1); continue; }
                    string id = KindOf(at);
                    if (at.HasWater && at.InWater(x - at.origin.x, z - at.origin.z)) { Set(i, j, WaterCol(id), 3); continue; }
                    bool grassy = id == "field" || id == "forest" || id == "swamp" || id == "autumn" || id == "toxic";
                    float n = Mathf.PerlinNoise(x * 0.7f, z * 0.7f);
                    Set(i, j, GroundCol(id), grassy && n > 0.42f ? 2 : 1);
                }
            // what stands on it: paths, trees, bushes, rocks, buildings, cliffs, crystals (by the names of the pieces)
            foreach (var l in outdoor)
            {
                string id = KindOf(l);
                foreach (var c in l.colliders)
                {   // what blocks the way: rock, unless a thing below says what it is
                    if (c.circle) Disc(c.x + l.origin.x, c.z + l.origin.z, Mathf.Max(0.3f, c.r), id == "snow" ? 0x9aa4b0u : 0x6a6670u, 9);
                    else Box(c.minx + l.origin.x, c.minz + l.origin.z, c.maxx + l.origin.x, c.maxz + l.origin.z, 0x6a6670, 9);
                }
                foreach (Transform ch in l.root.transform)
                {
                    string nm = ch.name;
                    if (nm == "Ground" || nm == "Grass" || nm == "Motes" || nm == "Mist" || nm == "Lamp" || nm == "Pool" || nm == "Lake" || nm == "Roof" || nm == "Rock" || nm.StartsWith("Glyph")) continue;
                    // the piece's footprint: its meshes' bounds in the world (works while the location is switched off)
                    Bounds b = new Bounds(); bool any = false;
                    foreach (var mf in ch.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null || mf.gameObject.layer == GlyphLayer.LAYER) continue;
                        var mb = mf.sharedMesh.bounds; var M = mf.transform.localToWorldMatrix;
                        for (int q = 0; q < 8; q++) { var cpt = M.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((q & 1) == 0 ? -1 : 1, (q & 2) == 0 ? -1 : 1, (q & 4) == 0 ? -1 : 1))); if (!any) { b = new Bounds(cpt, Vector3.zero); any = true; } else b.Encapsulate(cpt); }
                    }
                    if (!any) continue;
                    float cx = b.center.x, cz = b.center.z, rr = Mathf.Min(b.extents.x, b.extents.z);
                    string lo = nm.ToLowerInvariant();
                    if (nm == "Path" || nm == "Road" || nm == "Rut" || nm == "Ditch" || nm == "Board")
                    {   // paths: their triangles, filled
                        var mf = ch.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                        var v = mf.sharedMesh.vertices; var t = mf.sharedMesh.triangles; var M = ch.localToWorldMatrix;
                        uint pc = id == "bright" ? 0xc8c0b0u : id == "grim" ? 0x4a4440u : id == "snow" ? 0xa8b2bcu : id == "wastes" ? 0x8a7050u : nm == "Board" ? 0x8a6a40u : 0x8a6a48u;
                        for (int q = 0; q + 2 < t.Length; q += 3)
                        {
                            Vector3 A = M.MultiplyPoint3x4(v[t[q]]), B = M.MultiplyPoint3x4(v[t[q + 1]]), C = M.MultiplyPoint3x4(v[t[q + 2]]);
                            int i0 = PX(Mathf.Min(A.x, Mathf.Min(B.x, C.x))), i1 = PX(Mathf.Max(A.x, Mathf.Max(B.x, C.x))), j0 = PZ(Mathf.Min(A.z, Mathf.Min(B.z, C.z))), j1 = PZ(Mathf.Max(A.z, Mathf.Max(B.z, C.z)));
                            for (int jj = j0; jj <= j1; jj++)
                                for (int ii = i0; ii <= i1; ii++)
                                {
                                    float x = x0 + (ii + 0.5f) / MAP_PPM, z = z0 + (jj + 0.5f) / MAP_PPM;
                                    float d1 = (x - B.x) * (A.z - B.z) - (A.x - B.x) * (z - B.z), d2 = (x - C.x) * (B.z - C.z) - (B.x - C.x) * (z - C.z), d3 = (x - A.x) * (C.z - A.z) - (C.x - A.x) * (z - A.z);
                                    if (!((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0))) Set(ii, jj, pc, 4);
                                }
                        }
                        continue;
                    }
                    bool tree = lo.StartsWith("oak") || lo.StartsWith("pine") || lo.StartsWith("birch") || lo.StartsWith("willow") || lo.StartsWith("dead") || lo.StartsWith("aoak") || lo.StartsWith("abirch") || lo.StartsWith("apine") || lo.StartsWith("awillow") || lo.StartsWith("soak") || lo.StartsWith("spine") || lo.StartsWith("sbirch") || lo == "apple";
                    if (tree)
                    {
                        uint tc = lo.StartsWith("a") && lo != "apple" ? 0xd0702au : lo.StartsWith("s") ? 0xb8d0c8u : lo.Contains("dead") ? 0x7a5a3cu : lo.Contains("pine") ? 0x2a6a3au : lo.Contains("birch") ? 0x7ab04au : 0x3a8a3cu;
                        Disc(cx, cz, Mathf.Clamp(rr, 0.6f, 2.2f), tc, 5); continue;
                    }
                    if (lo.StartsWith("bush") || lo == "sbush" || lo.StartsWith("fern") || lo == "reed" || lo.StartsWith("cactus") || lo.StartsWith("pumpkin")) { Disc(cx, cz, Mathf.Clamp(rr, 0.25f, 0.8f), lo.StartsWith("pumpkin") ? 0xe0802au : lo.StartsWith("cactus") ? 0x6aa040u : 0x4a8a34u, 6); continue; }
                    if (lo.Contains("rock") || nm == "Boulder" || nm == "SharpRock" || nm == "Stalagmite" || nm == "Cairn" || lo.StartsWith("stump") || lo.StartsWith("log") || lo.StartsWith("slog") || lo.StartsWith("sstump")) { Disc(cx, cz, Mathf.Clamp(rr, 0.2f, 1.2f), lo.StartsWith("srock") ? 0xd0d8e0u : lo.Contains("log") || lo.Contains("stump") ? 0x7a5a3cu : 0x9a98a0u, 7); continue; }
                    if (nm == "Crystal" || nm == "Shard") { Disc(cx, cz, 0.35f, 0xc08aff, 10); continue; }
                    if (lo == "inn") { Box(b.min.x, b.min.z, b.max.x, b.max.z, 0xe8b443, 11); continue; }
                    if (lo.StartsWith("house") || lo == "mill" || lo == "smithy" || lo == "stable" || lo == "belltower" || lo.StartsWith("wall") || lo.Contains("tower") || lo.StartsWith("market") || lo == "well" || nm.StartsWith("Fountain") || nm == "Bed" || lo == "pedestal" || nm == "Altar" || lo == "cart" || lo == "hay")
                    { Box(b.min.x, b.min.z, b.max.x, b.max.z, id == "bright" ? 0xe8e0d0u : id == "grim" ? 0x8a7a70u : 0xb08860u, 8); continue; }
                    if (nm == "Cliff" || nm == "Wall" || nm == "Slope" || nm == "Jamb" || nm == "IceFall" || nm == "Dune") { Disc(cx, cz, Mathf.Clamp(rr, 0.5f, 1.6f), nm == "Dune" ? 0xc8a878u : id == "snow" ? 0xc0c8d4u : 0x7a7480u, nm == "Dune" ? 1 : 9); continue; }
                }
            }
            mapTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "WorldMap" };
            mapTex.SetPixels32(px); mapTex.Apply(false, true);
            Debug.Log("Карта мира: " + W + "×" + H + " точек (" + MAP_PPM + " на метр)");
        }
        void DrawMap(Rect r, bool big, bool live)
        {
            StoryMapCheck();
            if (mapTex == null) { try { BuildMapTex(); } catch (System.Exception e) { Debug.LogException(e); return; } }
            if (mapMat == null) { var sh = Shader.Find("Hidden/AsciiHero/Map"); if (sh != null) mapMat = new Material(sh); if (mapMat == null) return; }
            if (mapMpp < 0) mapMpp = 0.07f;
            if (big && mapFitPending)
            {
                if (pocketExp >= 1f) mapFitPending = false;
                mapCenter = mapWorld.center;
                mapMpp = Mathf.Max(mapWorld.width/r.width,mapWorld.height/r.height)*1.04f;
                mapFollow = false;
            }
            // drag to move it, pinch to zoom; it follows the hero until it is moved
            int nIn = 0; Pointer pa = null, pb = null;
            foreach (var pt in InputHub.active.Values) if (pt.owner == "ui" && r.Contains(pt.start)) { nIn++; if (pa == null) pa = pt; else if (pb == null) pb = pt; }
            if (!big) nIn = 0;          // (the small map takes no gestures: a tap opens it)
            if (live && nIn == 1 && pa.Delta.sqrMagnitude > 0) { mapFollow = false; mapCenter += new Vector2(pa.Delta.x, -pa.Delta.y) * mapMpp; }       // (screen right = west: x falls; screen down = south... the drag moves the map with the finger)
            if (live && nIn >= 2)
            {
                float d1 = (pa.pos - pb.pos).magnitude, d0 = ((pa.pos - pa.Delta) - (pb.pos - pb.Delta)).magnitude;
                if (d0 > 10 && d1 > 10) mapMpp = Mathf.Clamp(mapMpp * d0 / d1, 0.025f, 0.35f);
            }
            var heroCenter = new Vector2(pos.x,pos.z);
            if (mapFollow) mapCenter = heroCenter;
            mapCenter.x = Mathf.Clamp(mapCenter.x, mapWorld.xMin, mapWorld.xMax); mapCenter.y = Mathf.Clamp(mapCenter.y, mapWorld.yMin, mapWorld.yMax);
            Vector2 viewCenter = !big && mapFor != null ? heroCenter : mapCenter;
            float viewMpp = !big && mapFor != null ? .07f : mapMpp;
            float cw = Mathf.Max(3, (mapFor != null ? 4.2f : 5.2f) * k), ch = cw * 1.6f;
            mapMat.SetVector("_MRect", new Vector4(r.width, r.height, cw, ch));
            mapMat.SetVector("_MView", new Vector4(viewCenter.x, viewCenter.y, viewMpp, GUI.color.a * uiAlpha));
            mapMat.SetVector("_MWorld", new Vector4(mapWorld.x, mapWorld.y, mapWorld.width, mapWorld.height));
            mapMat.SetFloat("_MRound", big ? 0 : 1); mapMat.SetFloat("_MTime", Time.unscaledTime);
            Graphics.DrawTexture(r, mapTex, mapMat);
            DrawStoryMapMarkers(r,big,viewCenter,viewMpp);
            // the hero: an arrow the way he looks (in the tavern: at the inn's door)
            Vector3 hp = loc == tavern ? new Vector3(Field.INN.x, 0, 0) : pos;
            var sp = new Vector2(r.center.x - (hp.x - viewCenter.x) / viewMpp, r.center.y + (hp.z - viewCenter.y) / viewMpp);
            if (r.Contains(sp))
            {
                float hd = player != null ? player.heading : 0; var sv = new Vector2(-Mathf.Sin(hd), Mathf.Cos(hd));
                float ang = Mathf.Atan2(sv.y, sv.x) * Mathf.Rad2Deg; var m0 = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, sp);
                var st = MapStyle(Mathf.RoundToInt(cw * 3.2f)); var old = GUI.color;
                GUI.color = new Color(1, 1, 1, uiAlpha * (Time.unscaledTime % 0.9f < 0.6f ? 1f : 0.55f));
                GUI.Label(new Rect(sp.x - cw * 2, sp.y - ch, cw * 4, ch * 2), "<color=#ffffff>></color>", st);
                GUI.color = old; GUI.matrix = m0;
            }
            if (big)
            {   // the key, under the map
                string key = "<color=#3a8a3c>&</color> деревья  <color=#4a8a34>*</color> кусты  <color=#9a98a0>o</color> камни  <color=#6a6670>M</color> скалы  <color=#b08860>#</color> дома  <color=#e8b443>H</color> трактир  <color=#4a7ad0>~</color> вода  <color=#8a6a48>:</color> тропы  <color=#c08aff>*</color> кристаллы  <color=#ffffff>></color> ты" +
                             "   ·   двигай пальцем, разводи двумя";
                if (mapFor != null)
                    key = "<color=#54854a>&</color> лес  <color=#b99967>:</color> дороги  <color=#d6a168>#</color> постройки  <color=#5c9aab>~</color> вода  <color=#f2c36b>+</color> переходы  <color=#e7a76d>o</color> предметы  <color=#cc777a>x</color> враги  <color=#ffffff>></color> ты   ·   двигай пальцем, разводи двумя";
                var ks = sRich(); var old2 = ks.alignment; ks.alignment = TextAnchor.UpperCenter; ks.wordWrap = true;
                GUI.Label(new Rect(r.x, r.yMax + 2 * k, r.width, 34 * k), key, ks); ks.alignment = old2; ks.wordWrap = false;
            }
        }
        GUIStyle sMapS, sNoteT, sRichS;
        GUIStyle sRich() { if (sRichS == null || sRichS.fontSize != sSmall.fontSize) sRichS = new GUIStyle(sSmall) { richText = true }; return sRichS; }
        GUIStyle MapStyle(int fs) { if (sMapS == null || sMapS.fontSize != fs) { sMapS = new GUIStyle(sMono) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = fs, wordWrap = false }; sMapS.normal.textColor = Color.white; } return sMapS; }
        void DrawNoteList(Rect r, bool live)
        {
            readings.Clear();
            foreach(var item in inventory)
            {
                if(string.IsNullOrEmpty(item) || readings.Contains(item)) continue;
                if(PocketIcon(item)<=2 || item.StartsWith("Книг") || item.StartsWith("Дневник") ||
                    item.StartsWith("Свиток") || item.StartsWith("Том ")) readings.Add(item);
            }
            float step=36*k;
            int rows=Mathf.Max(1,Mathf.FloorToInt(r.height/step));
            int total=NOTES.Length+readings.Count;
            int first=Offset(ref journalScroll,total,rows,step,r);
            for(int j=0;j<rows && first+j<total;j++)
            {
                int i=first+j;
                string title=i<NOTES.Length?NOTES[i].title:readings[i-NOTES.Length];
                var rr=new Rect(r.x,r.y+j*step,r.width-5*k,step-4*k);
                Fill(rr,Ink);Frame(rr,Rule,k);
                DrawPocketIcon(new Rect(rr.x,rr.y,rr.height,rr.height),PocketIcon(title),uiAlpha,.77f);
                GUI.Label(new Rect(rr.x+rr.height,rr.y,rr.width-rr.height,rr.height),title,NoteTitleStyle());
                if(live && Tapped(rr)) SelectPocketItem(title,i<NOTES.Length?NOTES[i].text:null);
            }
        }
        GUIStyle NoteTitleStyle() { int fs = Mathf.Max(8, Mathf.RoundToInt(12 * k)); if (sNoteT == null || sNoteT.fontSize != fs) { sNoteT = new GUIStyle(sSmall) { richText = true, fontSize = fs, alignment = TextAnchor.MiddleLeft, wordWrap = false }; sNoteT.normal.textColor = new Color(0.84f, 0.8f, 0.92f); } return sNoteT; }
        void PocketUI(float W, float H)
        {
            // the clouds run together while the map or a note is open, and part again
            float dt = Time.unscaledDeltaTime;
            pocketExp = Mathf.MoveTowards(pocketExp, pocketBig > 0 ? 1 : 0, dt / 0.35f);
            if (pocketBig > 0) pocketBigShown = pocketBig; else if (pocketExp <= 0) pocketBigShown = 0;
            // a swipe turns the right cloud's page: the backpack - the map - the notes
            if (pocketSwipe != 0 && pocketBig == 0 && pocketExp <= 0)
            {   // (swiped to the left - the new page comes in from the left; to the right - from the right)
                TurnPage(pocketPage+pocketSwipe);
            }
            pocketSwipe = 0; pocketPageT = Mathf.Min(1, pocketPageT + dt / 0.25f);
            WardrobeSmoke(W, H);
            // what lies on it fades in after the smoke has gathered, and goes first when it closes
            float ua = Mathf.SmoothStep(0, 1, (pocketT - .10f) / .26f);
            if (pocketClose >= 0) ua *= 1 - Mathf.SmoothStep(0, 1, pocketClose / 0.45f);
            if (ua <= 0.01f) return;
            var oldC = GUI.color;
            bool live = ua > 0.6f;
            if (!live) taps.Clear();
            float small = ua * Mathf.Clamp01(1 - pocketExp * 2.5f), big = ua * Mathf.Clamp01((pocketExp - 0.6f) / 0.4f);
            try
            {
                if (small > 0.01f)
                {
                    uiAlpha = small; GUI.color = new Color(1, 1, 1, small);
                    DrawWardrobe(small,live);
                }
                // the game's own buttons: spheres of smoke in a column on the left (a press bursts the smoke first)
                {
                    uiAlpha = ua; GUI.color = new Color(1, 1, 1, ua);
                    string[] BT = { "сохра-\nнить", "загру-\nзить", "наст-\nройки", "выйти" };
                    for (int b2 = 0; b2 < 4; b2++)
                    {
                        if (!Button(PocketBtn(W, H, b2), BT[b2], false, sSmallBtn()) || !live) continue;
                        if (armorTest != null && b2 < 2) { ShowToast("Тестовый мир не сохраняется"); continue; }
                        if (lan!=null && b2==0) { SaveGame(AUTO); ShowToast(lanHost ? "Сетевой мир сохранён" : "Хосту отправлен прогресс"); }
                        else if (lan!=null && b2==1) ShowToast("Сетевой мир загружает хост в лобби");
                        else if (b2 == 0) { saveMode = 1; menuPage = 3; menuFromWorld = true; saveInfoDirty = true; }
                        else if (b2 == 1) { saveMode = 2; menuPage = 3; menuFromWorld = true; saveInfoDirty = true; }
                        else if (b2 == 2) { menuPage = 1; menuFromWorld = true; }
                        else if (lan!=null) { LanEndGame(); return; }
                        else { lastAuto = -99; AutoSave(); invOpen = false; pocketClose = -1; LeaveWorld(); inMenu = true; menuPage = 0; saveInfoDirty = true; return; }
                    }
                }
                if (big > 0.01f && pocketBigShown > 0)
                {
                    uiAlpha = big; GUI.color = new Color(1, 1, 1, big);
                    var br = PocketBigRect(W, H); uiRects.Add(br);
                    var mr = new Rect(br.x, br.y, br.width, br.height - 38 * k);
                    DrawMap(mr, true, live);
                    // a short tap on it folds it back
                    if (pocketBig > 0 && pocketExp >= 1 && Tapped(br) && live) pocketBig = 0;
                }
            }
            finally { GUI.color = oldC; uiAlpha = 1; }
        }
        GUIStyle sSmallBtnS;
        GUIStyle sSmallBtn()
        {
            int fs = Mathf.Max(7, Mathf.RoundToInt(10 * k));
            if (sSmallBtnS == null || sSmallBtnS.fontSize != fs) { sSmallBtnS = new GUIStyle(sBtn) { fontSize = fs }; }
            return sSmallBtnS;
        }
        /// what the hero is missing: its outline in red dots where it should be on the projection
        void MissingLimbDots(Rect lp)
        {
            if (projHero == null || projCam == null) return;
            int fs = Mathf.Max(7, Mathf.RoundToInt(11 * k));
            if (sDoll == null || sDoll.fontSize != fs) { sDoll = new GUIStyle(sMono) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = fs, wordWrap = false }; sDoll.normal.textColor = Color.white; }
            float cw = fs * 0.62f, lh = fs * 1.18f;
            Vector2 Scr(Vector3 w) { var v = projCam.WorldToViewportPoint(w); return new Vector2(lp.x + v.x * lp.width, lp.y + (1 - v.y) * lp.height); }
            var red = new Color(0.9f, 0.25f, 0.22f, 0.95f * uiAlpha);
            void Dot(Vector3 w) { var q = Scr(w); var old = GUI.color; GUI.color = red; GUI.Label(new Rect(q.x - cw * 0.5f, q.y - lh * 0.55f, cw * 2, lh), ":", sDoll); GUI.color = old; }
            var hb = projHero.human; Transform root = projHero.go.transform; float hm = cfg.height / 100f; Vector3 side = root.right;
            for (int l = 0; l < 5; l++)
            {
                if (limbs[l]) continue;
                var b = hb.Bone(Character.LIMB_BONE[l]); if (b == null) continue; Vector3 o = b.position;
                if (l == 0) { Vector3 cc = o + Vector3.up * (0.11f * hm / 1.8f); float r = 0.11f * hm / 1.8f; for (int a = 0; a < 14; a++) { float t = a / 14f * Mathf.PI * 2; Dot(cc + side * (Mathf.Cos(t) * r) + Vector3.up * (Mathf.Sin(t) * r * 1.2f)); } }
                else
                {
                    bool arm = l <= 2; float len = (arm ? 0.6f : 0.86f) * hm / 1.8f, wdt = (arm ? 0.05f : 0.075f) * hm / 1.8f;
                    Vector3 dirD = (Vector3.down * 0.97f + side * (arm ? (l == 1 ? -1 : 1) * 0.06f * hm / 1.8f : 0)).normalized;
                    for (int a = 0; a <= 9; a++) { Vector3 p0 = o + dirD * (len * a / 9f); Dot(p0 + side * wdt); Dot(p0 - side * wdt); }
                }
            }
        }

        // ---------- saves ----------
        [System.Serializable] class SaveData
        {
            public ArmourBook gear;
            public string version, date, loc, sex, armor, weapon; public float x, z, heading, height; public int hp, build;
            public bool[] limbs; public float[] body; public string[] items; public float clock; public int[] limbHp; public bool[] limbBroken;
            public string[] storyDone, storyFlags, deadFoes, openChests, takenArmour; public bool skull; public int yorickIdle, storyLayout;
        }
        const int AUTO = -1;
        static string SavePath(int i) { return System.IO.Path.Combine(Application.persistentDataPath, i == AUTO ? "autosave.json" : "save" + (i + 1) + ".json"); }
        static string SlotName(int i) { return i == AUTO ? "автосохранение" : "ячейка " + (i + 1); }
        string autoInfo = "пусто"; bool autoHas;
        void RefreshSaveInfo()
        {
            saveInfoDirty = false;
            autoHas = false; autoInfo = "пусто";
            try { if (System.IO.File.Exists(SavePath(AUTO))) { var d = JsonUtility.FromJson<SaveData>(System.IO.File.ReadAllText(SavePath(AUTO))); if (d != null) { autoHas = true; autoInfo = d.date + " · " + LocName(d.loc) + " · целостность " + d.hp + " %"; } } }
            catch (System.Exception) { autoInfo = "не читается"; }
            for (int i = 0; i < SAVE_SLOTS; i++)
            {
                saveHas[i] = false; saveInfo[i] = "пусто";
                try
                {
                    if (!System.IO.File.Exists(SavePath(i))) continue;
                    var d = JsonUtility.FromJson<SaveData>(System.IO.File.ReadAllText(SavePath(i)));
                    if (d == null) continue;
                    saveHas[i] = true;
                    saveInfo[i] = d.date + " · " + LocName(d.loc) + " · " + (d.sex == "f" ? "женщина" : "мужчина") + ", " + d.height.ToString("0") + " см · целостность " + d.hp + " %";
                }
                catch (System.Exception e) { saveInfo[i] = "не читается (" + e.GetType().Name + ")"; }
            }
        }
        static string LocName(string id)
        {
            switch (id)
            {
                case "tavern": return "трактир"; case "cave": return "пещера"; case "forest": return "лес"; case "swamp": return "болото"; case "toxic": return "ядовитое болото";
                case "bright": return "светлый город"; case "grim": return "трущобы"; case "wastes": return "пустоши"; case "crystal": return "кристальные копи";
                case "autumn": return "осенний лес"; case "snow": return "высокогорье"; default: return "поляна";
            }
        }
        SaveData CaptureSave()
        {
            bool tav = loc != null && loc == tavern, cv = loc != null && loc == cave, fo = loc != null && loc == forest;
            var d = new SaveData
            {
                version = VERSION, date = System.DateTime.Now.ToString("dd.MM.yyyy HH:mm"), loc = loc is StoryLocation ? "story:" + ((StoryLocation)loc).region : tav ? "tavern" : cv ? "cave" : fo ? "forest" : loc is Mockup ? ((Mockup)loc).kind : "field",
                x = loc != null ? pos.x : 0, z = loc != null ? pos.z : 1.5f, heading = player != null ? player.heading : Mathf.PI, hp = hp,
                limbs = (bool[])limbs.Clone(), sex = cfg.sex.ToString(), build = cfg.build, height = cfg.height, armor = cfg.armor, weapon = cfg.weapon,
                body = cfg.body != null ? (float[])cfg.body.Clone() : null, items = inventory.ToArray(), gear=kit, clock = gameClock, limbHp = (int[])limbHp.Clone(), limbBroken = (bool[])limbBroken.Clone()
            };
            StorySaveInto(d);
            return d;
        }

        void SaveGame(int i)
        {
            if (armorTest != null) return;
            if (lan!=null)
            {
                if (lanHost) { LanFlushArea(); LanSave(); }
                else LanSaveGuest();
                return;
            }
            var d=CaptureSave();
            try { System.IO.File.WriteAllText(SavePath(i), JsonUtility.ToJson(d)); if (i != AUTO) ShowToast("Сохранено: " + SlotName(i)); Debug.Log("Игра сохранена: " + SavePath(i)); }
            catch (System.Exception e) { ShowToast("Не удалось сохранить"); Debug.LogException(e); }
            saveInfoDirty = true;
        }
        void LoadGame(int i)
        {
            SaveData d;
            try { d = JsonUtility.FromJson<SaveData>(System.IO.File.ReadAllText(SavePath(i))); }
            catch (System.Exception e) { ShowToast("Не удалось загрузить"); Debug.LogException(e); return; }
            if (d == null) return;
            LoadSaveData(d,SlotName(i));
        }

        void LoadSaveData(SaveData d,string title)
        {
            bool storySave = d.loc != null && d.loc.StartsWith("story:");
            if (storySave || !setDev)
            {
                string region = null;
                Vector2? movedPoint = null;
                bool relocated = false;
                RunLoading("Загрузка сохранения", () =>
                {
                    PrepareStory();
                    region = SavedStoryRegion(d, out movedPoint, out relocated);
                    ResetStory();
                    RestoreStoryState(d);
                    loadWork = BuildStoryLocationCo(region);
                }, () =>
                {
                    var location = SLoc(region);
                    if (location == null) { ShowToast("Не удалось загрузить сохранение"); return; }
                    ApplySavedHero(d);
                    if (storySave)
                    {
                        if (sDone.Add("wake")) sDone.Add("letter");
                        player.StopCut();
                        letterOn = false;
                        Vector3 at = movedPoint.HasValue ? location.ToWorld(movedPoint.Value)
                            : relocated ? location.SpawnW : new Vector3(d.x, 0, d.z);
                        StoryGo(location, at, d.heading);
                    }
                    else EnterStoryStart(location, false);
                    ShowToast("Загружено: " + title);
                });
                return;
            }

            ApplySavedHero(d);
            EnterWorld(d.loc == "tavern" ? 0 : d.loc == "cave" ? 2 : d.loc == "forest" ? 3 : 1);
            pos = new Vector3(d.x, 0, d.z); heroTrail = pos; player.heading = d.heading; player.ResetSim();
            hero.go.transform.position = pos; hero.go.transform.rotation = Quaternion.Euler(0, d.heading * Mathf.Rad2Deg, 0);
            camTgt = pos + Vector3.up * .6f;
            ShowToast("Загружено: " + title);
        }

        void ApplySavedHero(SaveData d)
        {
            cfg.sex = d.sex == "f" ? 'f' : 'm'; cfg.build = Mathf.Clamp(d.build, 0, 3); cfg.height = Mathf.Clamp(d.height, Body.DevMin(0), Body.DevMax(0));
            foreach (var a in Character.ARMORS) if (a[0] == d.armor) cfg.armor = d.armor;
            foreach (var w in Character.WEAPONS) if (w[0] == d.weapon) cfg.weapon = d.weapon;
            cfg.body = d.body != null && d.body.Length == Body.N ? (float[])d.body.Clone() : null;
            if (cfg.body == null) ResetBody();
            cfg.body[Body.Ix("height")] = cfg.height;
            SaveCfg();
            integrity.Load(d.hp, d.limbs, d.limbHp, d.limbBroken);
            keptDrop.Clear();
            ResetKit(d.gear);
            inventory.Clear(); if (d.items != null) inventory.AddRange(d.items);
            invOpen = false; menuFromWorld = false; inMenu = false; respawnT = 0; dashT = 99; presetIx = -1;
            Rebuild();
        }
        /// the newest of the saves (the autosave or a slot), -2 if there is none
        int NewestSave()
        {
            int best = -2; System.DateTime bt = System.DateTime.MinValue;
            for (int i = AUTO; i < SAVE_SLOTS; i++)
            {
                var pth = SavePath(i); if (!System.IO.File.Exists(pth)) continue;
                var t = System.IO.File.GetLastWriteTime(pth); if (t > bt) { bt = t; best = i; }
            }
            return best;
        }
        void NewGameConfirm(float cx, float y, float bw, float bh)
        {
            var panel = new Rect(cx - 220 * k, y - 10 * k, 440 * k, 150 * k); Smoke(panel, false, 0, 0.97f);
            GUI.Label(new Rect(panel.x + 14 * k, panel.y + 10 * k, panel.width - 28 * k, 70 * k), "Начать новую игру?\nСохранения в ячейках останутся, перезапишется только автосохранение.", sDesc);
            if (Button(new Rect(panel.x + 20 * k, panel.yMax - 50 * k, 190 * k, 36 * k), "НАЧАТЬ", true)) { confirmNew = false; NewGame(); }
            if (Button(new Rect(panel.xMax - 210 * k, panel.yMax - 50 * k, 190 * k, 36 * k), "ОТМЕНА")) confirmNew = false;
        }
        void SavesUI(float cx, float top, float bottom)
        {
            if (saveInfoDirty) RefreshSaveInfo();
            float pw = Mathf.Min(540 * k, Screen.width - 40 * k), x0 = cx - pw / 2, y0 = top + 56 * k;      // (inside the page's cloud)
            GUI.Label(new Rect(x0, y0, pw, 22 * k), saveMode == 1 ? "СОХРАНИТЬ ИГРУ" : saveMode == 2 ? "ЗАГРУЗИТЬ ИГРУ" : "СОХРАНЕНИЯ", sTitle);
            float rh = Mathf.Min(54 * k, (bottom - y0 - 40 * k) / (SAVE_SLOTS + 1) - 6 * k);
            {   // the autosave, on top (it is only loaded)
                var r = new Rect(x0, y0 + 32 * k, pw, rh); Smoke(r); float bwid = 120 * k;
                GUI.Label(new Rect(r.x + 10 * k, r.y + 4 * k, r.width - bwid - 28 * k, 20 * k), "Автосохранение", sName);
                GUI.Label(new Rect(r.x + 10 * k, r.y + 24 * k, r.width - bwid - 28 * k, rh - 26 * k), autoInfo, sDesc);
                var br = new Rect(r.xMax - 8 * k - bwid, r.y + (rh - 30 * k) / 2, bwid, 30 * k);
                if (saveMode != 1 && autoHas) { if (Button(br, "ЗАГРУЗИТЬ")) { LoadGame(AUTO); return; } } else GUI.Label(br, "—", sBtn);
            }
            for (int i = 0; i < SAVE_SLOTS; i++)
            {
                var r = new Rect(x0, y0 + 32 * k + (i + 1) * (rh + 6 * k), pw, rh);
                Smoke(r);
                float bwid = 120 * k, nb = (saveMode == 0 ? 2 : 1);
                GUI.Label(new Rect(r.x + 10 * k, r.y + 4 * k, r.width - nb * (bwid + 8 * k) - 20 * k, 20 * k), "Ячейка " + (i + 1), sName);
                GUI.Label(new Rect(r.x + 10 * k, r.y + 24 * k, r.width - nb * (bwid + 8 * k) - 20 * k, rh - 26 * k), saveInfo[i], sDesc);
                float bx2 = r.xMax - 8 * k - bwid, bby = r.y + (rh - 30 * k) / 2;
                if (saveMode != 1)
                {
                    if (saveHas[i]) { if (Button(new Rect(bx2, bby, bwid, 30 * k), "ЗАГРУЗИТЬ")) { LoadGame(i); return; } }
                    else GUI.Label(new Rect(bx2, bby, bwid, 30 * k), "—", sBtn);
                    bx2 -= bwid + 8 * k;
                }
                if (saveMode != 2 && Button(new Rect(bx2, bby, bwid, 30 * k), saveHas[i] ? "ПЕРЕЗАПИСАТЬ" : "СОХРАНИТЬ")) SaveGame(i);
            }
        }
    }
}
