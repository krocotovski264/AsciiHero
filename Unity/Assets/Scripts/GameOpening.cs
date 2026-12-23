using UnityEngine;
using UnityEngine.Rendering;
using System.Collections;
using System.Collections.Generic;

namespace AsciiHero
{
    public partial class Game
    {
        const int Sections = 116, Sides = 20;
        Mesh[] coils = new Mesh[8];
        Vector3[] vv = new Vector3[(Sections + 1) * Sides];
        Vector3[] coilPath = new Vector3[Sections + 1];
        Transform[,] cups = new Transform[8, 26];
        void CreateArm(int a, Transform parent)
        {
            var mesh = coils[a] = new Mesh(); mesh.MarkDynamic(); mesh.vertices = vv;
            var tri = new List<int>();
            for (int j = 0; j < Sections; j++) for (int k = 0; k < Sides; k++)
            {
                int x = j * Sides + k, y = j * Sides + (k + 1) % Sides;
                tri.AddRange(new[] { x, y, x + Sides, y, y + Sides, x + Sides });
            }
            mesh.triangles = tri.ToArray();
            MeshGen.Obj(mesh, actorMats.Tint("BONE", 0xe8a23c, 0x170801), parent, Vector3.zero, Quaternion.identity, false, "Tendril");
            var bead = MeshGen.Sphere(1, 10, 7);
            for (int j = 0; j < 26; j++) cups[a, j] = MeshGen.Obj(bead, actorMats.Tint("BONE", 0xffde85, 0x562104), parent, Vector3.zero, Quaternion.identity, false, "Cup").transform;
        }
        Vector3 Curve(int a, float u, float t)
        {
            float side = a % 2 == 0 ? 1 : -1, up = (a / 2) % 2 == 0 ? 1 : -1;
            float reveal=Mathf.SmoothStep(0,1,Mathf.Clamp01((t-3.23f-.11f*u-.026f*a)/.76f));
            float ph = t * (.81f+.046f*a) + a * 1.83f - .9f*u;
            bool outer = a < 4;
            float x = .045f + (outer ? .485f : .306f) * u;
            float y = (outer ? .012f : .058f) + (outer ? .066f : .143f) * Mathf.Sin(u * 3.82f) + u * (outer ? .083f : .178f);
            float z = -.072f + .054f * Mathf.Sin(6 * u + ph * .69f) * u + .069f * u;
            float wave = Mathf.Sin(7.5f * u + ph);
            y += .029f * u * wave + .013f * Mathf.Sin(5 * u + ph * .72f);
            x += .023f * u * Mathf.Cos(6 * u + ph);
            if (u > .70f)
            {
                float v = (u - .70f) / .30f;
                float ang = v * (4.7f + .62f * Mathf.Sin(ph));
                x += (outer ? .039f : .027f) * (Mathf.Sin(ang) - ang);
                y += (outer ? .031f : .038f) * (1 - Mathf.Cos(ang)) + (outer ? .034f : .101f) * v;
            }
            return new Vector3(x * side, up * y * (outer ? 1 : .78f), z)
                * Mathf.Lerp(.3f,1,reveal);
        }
        void WaveCoil(int a, float t)
        {
            for (int j = 0; j <= Sections; j++) coilPath[j] = Curve(a, (float)j / Sections, t);
            int cup = 0;
            for (int j = 0; j <= Sections; j++)
            {
                float u = (float)j / Sections;
                var f = (coilPath[Mathf.Min(Sections, j + 1)] - coilPath[Mathf.Max(0, j - 1)]).normalized;
                var n = Vector3.Cross(f, Vector3.forward).normalized; var b = Vector3.Cross(f, n);
                float r = .002f + .031f * Mathf.Pow(1 - u, 1.23f) * (1 + .045f * Mathf.Cos(98 * u - t * 2));
                for (int k = 0; k < Sides; k++)
                {
                    float angle = k * 2 * Mathf.PI / Sides;
                    vv[j * Sides + k] = coilPath[j] + r * (n * Mathf.Cos(angle) + b * Mathf.Sin(angle));
                }
                if (j >= 9 && (j - 9) % 4 == 0 && cup < 26)
                {
                    var p = cups[a, cup++];
                    float rot = .55f * Mathf.Sin(9 * u + t * .63f + a);
                    p.localPosition = coilPath[j] + r * (n * Mathf.Sin(rot) - b * Mathf.Cos(rot)) * .95f;
                    p.localScale = Vector3.one * r * .255f;
                }
            }
            coils[a].vertices = vv; coils[a].RecalculateNormals(); coils[a].RecalculateBounds();
        }

        // Meshy in character coordinates (+X right, +Z forward). Decimated at
        // 10 Hz after low-pass filtering. mm for offsets and mrad for angles.
        // Drift 01a2a3e9-fe2d-75b2-90e0-eabac9b6bc1e and sit-to-stand 53
        // 01a2a3e9-a3e5-7607-986d-169ae3fc0150. Each key has six vectors:
        // trunk pitch/yaw/bank, R/L wrists, R/L ankles, pelvis and neck.
        static readonly Vector3[] driftKeys={
            new Vector3(-81,60,-26), new Vector3(104,-445,48), new Vector3(-83,-432,56), new Vector3(35,-806,-87), new Vector3(-26,-800,-78), new Vector3(1055,48,46),
            new Vector3(-80,81,-25), new Vector3(103,-446,42), new Vector3(-83,-433,53), new Vector3(41,-805,-85), new Vector3(-20,-800,-79), new Vector3(1054,47,45),
            new Vector3(-79,116,-24), new Vector3(102,-447,34), new Vector3(-84,-434,50), new Vector3(49,-805,-80), new Vector3(-12,-799,-81), new Vector3(1054,46,45),
            new Vector3(-79,159,-22), new Vector3(103,-448,27), new Vector3(-85,-434,53), new Vector3(59,-805,-74), new Vector3(-3,-798,-83), new Vector3(1053,44,46),
            new Vector3(-78,203,-18), new Vector3(104,-448,19), new Vector3(-82,-433,62), new Vector3(68,-805,-68), new Vector3(5,-798,-85), new Vector3(1053,42,45),
            new Vector3(-77,246,-14), new Vector3(103,-448,12), new Vector3(-76,-430,75), new Vector3(76,-805,-62), new Vector3(12,-798,-86), new Vector3(1053,40,41),
            new Vector3(-74,289,-12), new Vector3(101,-449,3), new Vector3(-68,-429,85), new Vector3(83,-804,-56), new Vector3(19,-797,-86), new Vector3(1052,37,33),
            new Vector3(-70,328,-8), new Vector3(101,-449,-6), new Vector3(-59,-429,90), new Vector3(91,-804,-49), new Vector3(25,-797,-86), new Vector3(1052,34,26),
            new Vector3(-62,367,-3), new Vector3(104,-447,-12), new Vector3(-50,-430,91), new Vector3(99,-804,-41), new Vector3(31,-796,-86), new Vector3(1051,31,20),
            new Vector3(-55,409,4), new Vector3(111,-443,-17), new Vector3(-41,-431,90), new Vector3(110,-802,-32), new Vector3(40,-795,-86), new Vector3(1050,28,19),
            new Vector3(-50,447,18), new Vector3(115,-439,-24), new Vector3(-33,-431,90), new Vector3(122,-799,-24), new Vector3(49,-794,-85), new Vector3(1048,23,27),
            new Vector3(-47,466,37), new Vector3(115,-436,-36), new Vector3(-32,-431,90), new Vector3(131,-797,-17), new Vector3(57,-792,-81), new Vector3(1046,18,45),
            new Vector3(-42,448,50), new Vector3(118,-431,-54), new Vector3(-38,-430,90), new Vector3(133,-794,-14), new Vector3(61,-790,-75), new Vector3(1044,13,72),
            new Vector3(-34,384,57), new Vector3(139,-415,-66), new Vector3(-44,-425,95), new Vector3(131,-792,-18), new Vector3(63,-788,-66), new Vector3(1042,11,111),
            new Vector3(-27,285,74), new Vector3(183,-377,-43), new Vector3(-48,-415,104), new Vector3(126,-793,-25), new Vector3(62,-789,-55), new Vector3(1042,9,158),
            new Vector3(-20,182,112), new Vector3(208,-315,46), new Vector3(-57,-408,110), new Vector3(122,-790,-28), new Vector3(61,-790,-41), new Vector3(1043,4,192),
            new Vector3(-16,78,145), new Vector3(182,-250,161), new Vector3(-70,-412,105), new Vector3(117,-783,-31), new Vector3(57,-791,-26), new Vector3(1041,-2,212),
            new Vector3(-12,-44,156), new Vector3(137,-230,225), new Vector3(-80,-422,82), new Vector3(110,-777,-38), new Vector3(50,-792,-13), new Vector3(1041,-5,214),
            new Vector3(-7,-156,149), new Vector3(108,-243,239), new Vector3(-88,-430,45), new Vector3(103,-774,-48), new Vector3(41,-794,-4), new Vector3(1042,-3,205),
            new Vector3(-8,-223,134), new Vector3(88,-262,237), new Vector3(-94,-435,4), new Vector3(97,-771,-58), new Vector3(33,-795,-3), new Vector3(1042,2,195),
            new Vector3(-9,-255,119), new Vector3(72,-274,233), new Vector3(-93,-437,-22), new Vector3(92,-770,-65), new Vector3(27,-796,-5), new Vector3(1042,6,182),
            new Vector3(-6,-265,106), new Vector3(65,-279,226), new Vector3(-91,-435,-26), new Vector3(89,-771,-69), new Vector3(22,-797,-7), new Vector3(1043,9,168),
            new Vector3(0,-259,92), new Vector3(64,-286,218), new Vector3(-90,-432,-13), new Vector3(86,-772,-70), new Vector3(19,-797,-8), new Vector3(1043,11,154),
            new Vector3(7,-245,80), new Vector3(69,-300,207), new Vector3(-91,-428,5), new Vector3(83,-774,-69), new Vector3(18,-798,-9), new Vector3(1043,12,142),
            new Vector3(10,-227,72), new Vector3(81,-320,191), new Vector3(-92,-425,20), new Vector3(83,-775,-68), new Vector3(18,-798,-11), new Vector3(1043,13,132),
            new Vector3(7,-201,68), new Vector3(95,-350,169), new Vector3(-91,-427,26), new Vector3(85,-776,-68), new Vector3(21,-798,-15), new Vector3(1044,15,120),
            new Vector3(-3,-165,69), new Vector3(110,-382,140), new Vector3(-89,-431,27), new Vector3(88,-778,-68), new Vector3(25,-799,-21), new Vector3(1046,18,111),
            new Vector3(-12,-125,69), new Vector3(123,-409,106), new Vector3(-86,-435,29), new Vector3(92,-779,-68), new Vector3(29,-800,-28), new Vector3(1047,20,103),
            new Vector3(-19,-84,65), new Vector3(132,-429,71), new Vector3(-82,-437,34), new Vector3(96,-780,-65), new Vector3(34,-801,-35), new Vector3(1049,21,94),
            new Vector3(-23,-36,57), new Vector3(132,-440,42), new Vector3(-80,-437,40), new Vector3(99,-781,-62), new Vector3(38,-801,-41), new Vector3(1050,22,80),
            new Vector3(-30,18,48), new Vector3(127,-444,25), new Vector3(-80,-437,45), new Vector3(100,-783,-60), new Vector3(40,-801,-48), new Vector3(1051,24,62),
            new Vector3(-39,78,34), new Vector3(124,-445,15), new Vector3(-81,-436,51), new Vector3(102,-784,-59), new Vector3(42,-802,-58), new Vector3(1052,28,44),
            new Vector3(-47,135,19), new Vector3(124,-446,6), new Vector3(-82,-434,58), new Vector3(105,-785,-59), new Vector3(44,-802,-68), new Vector3(1053,32,32),
            new Vector3(-53,185,8), new Vector3(123,-448,-3), new Vector3(-81,-434,65), new Vector3(109,-784,-59), new Vector3(46,-802,-76), new Vector3(1053,35,32),
            new Vector3(-65,231,2), new Vector3(121,-450,-8), new Vector3(-76,-434,69), new Vector3(114,-782,-60), new Vector3(50,-801,-84), new Vector3(1051,38,50),
            new Vector3(-79,265,6), new Vector3(116,-452,-10), new Vector3(-70,-434,75), new Vector3(120,-778,-63), new Vector3(55,-800,-92), new Vector3(1048,42,81),
            new Vector3(-87,277,10), new Vector3(110,-454,-11), new Vector3(-63,-435,80), new Vector3(123,-777,-66), new Vector3(58,-800,-96), new Vector3(1048,45,106),
            new Vector3(-90,273,14), new Vector3(107,-455,-9), new Vector3(-59,-435,83), new Vector3(124,-776,-70), new Vector3(60,-800,-98), new Vector3(1047,47,117),
            new Vector3(-90,258,19), new Vector3(107,-455,-4), new Vector3(-59,-436,82), new Vector3(124,-776,-72), new Vector3(60,-800,-98), new Vector3(1047,48,124),
            new Vector3(-86,235,21), new Vector3(110,-453,3), new Vector3(-61,-437,79), new Vector3(122,-777,-73), new Vector3(59,-801,-95), new Vector3(1048,47,131),
        };
        static readonly Vector3[] riseKeys={
            new Vector3(239,-241,101), new Vector3(107,-346,252), new Vector3(13,-320,168), new Vector3(79,-428,410), new Vector3(-69,-429,283), new Vector3(0,0,570),
            new Vector3(254,-246,101), new Vector3(105,-348,244), new Vector3(16,-320,170), new Vector3(68,-425,407), new Vector3(-71,-430,282), new Vector3(2,1,572),
            new Vector3(285,-227,91), new Vector3(98,-366,222), new Vector3(14,-324,162), new Vector3(51,-423,361), new Vector3(-71,-431,283), new Vector3(6,4,576),
            new Vector3(336,-186,74), new Vector3(79,-382,190), new Vector3(12,-330,142), new Vector3(34,-421,302), new Vector3(-72,-432,285), new Vector3(11,9,600),
            new Vector3(405,-133,54), new Vector3(51,-392,150), new Vector3(13,-333,109), new Vector3(25,-424,269), new Vector3(-73,-434,288), new Vector3(18,15,635),
            new Vector3(498,-83,38), new Vector3(24,-397,102), new Vector3(17,-329,58), new Vector3(22,-432,256), new Vector3(-74,-441,291), new Vector3(37,24,690),
            new Vector3(600,-51,29), new Vector3(2,-393,55), new Vector3(13,-327,9), new Vector3(19,-446,249), new Vector3(-75,-460,288), new Vector3(83,37,769),
            new Vector3(677,-32,19), new Vector3(-16,-396,23), new Vector3(1,-340,-20), new Vector3(17,-473,236), new Vector3(-75,-491,276), new Vector3(158,56,854),
            new Vector3(705,-19,7), new Vector3(-32,-410,14), new Vector3(-13,-366,-19), new Vector3(16,-507,216), new Vector3(-77,-529,256), new Vector3(251,80,855),
            new Vector3(701,-1,-11), new Vector3(-49,-429,25), new Vector3(-26,-389,-5), new Vector3(11,-547,194), new Vector3(-81,-570,234), new Vector3(352,105,763),
            new Vector3(671,28,-31), new Vector3(-67,-450,47), new Vector3(-38,-413,7), new Vector3(5,-593,172), new Vector3(-86,-616,210), new Vector3(469,131,675),
            new Vector3(633,58,-60), new Vector3(-93,-451,76), new Vector3(-41,-438,9), new Vector3(2,-636,154), new Vector3(-92,-663,187), new Vector3(587,154,550),
            new Vector3(580,91,-84), new Vector3(-114,-434,112), new Vector3(-27,-443,21), new Vector3(0,-674,134), new Vector3(-97,-704,159), new Vector3(695,181,421),
            new Vector3(504,144,-99), new Vector3(-103,-422,133), new Vector3(-10,-432,48), new Vector3(-3,-708,104), new Vector3(-101,-739,123), new Vector3(790,214,294),
            new Vector3(412,181,-103), new Vector3(-63,-422,141), new Vector3(-9,-414,86), new Vector3(-4,-739,70), new Vector3(-105,-763,84), new Vector3(872,249,148),
            new Vector3(323,189,-96), new Vector3(-19,-430,136), new Vector3(-21,-395,126), new Vector3(-2,-765,35), new Vector3(-115,-776,54), new Vector3(937,284,20),
            new Vector3(247,174,-82), new Vector3(20,-442,115), new Vector3(-32,-381,162), new Vector3(5,-783,1), new Vector3(-128,-789,45), new Vector3(977,315,-77),
            new Vector3(181,153,-65), new Vector3(49,-452,88), new Vector3(-42,-380,184), new Vector3(17,-794,-34), new Vector3(-127,-800,38), new Vector3(992,345,-155),
            new Vector3(123,144,-42), new Vector3(75,-458,64), new Vector3(-50,-389,191), new Vector3(46,-800,-69), new Vector3(-100,-808,13), new Vector3(996,376,-216),
            new Vector3(76,144,-7), new Vector3(96,-462,43), new Vector3(-57,-404,183), new Vector3(90,-800,-99), new Vector3(-60,-813,-21), new Vector3(998,406,-268),
            new Vector3(38,137,29), new Vector3(109,-464,30), new Vector3(-66,-419,169), new Vector3(125,-796,-118), new Vector3(-21,-815,-50), new Vector3(1000,430,-309),
            new Vector3(11,115,58), new Vector3(112,-465,28), new Vector3(-78,-429,151), new Vector3(132,-789,-124), new Vector3(7,-814,-72), new Vector3(1003,449,-334),
            new Vector3(-7,82,79), new Vector3(115,-462,41), new Vector3(-91,-436,129), new Vector3(138,-788,-108), new Vector3(26,-813,-84), new Vector3(1007,464,-353),
            new Vector3(-11,36,91), new Vector3(120,-455,61), new Vector3(-103,-440,106), new Vector3(148,-795,-77), new Vector3(39,-812,-91), new Vector3(1009,474,-356),
            new Vector3(-11,-3,99), new Vector3(128,-444,86), new Vector3(-109,-443,83), new Vector3(151,-799,-56), new Vector3(46,-811,-97), new Vector3(1008,483,-350),
            new Vector3(-10,-30,103), new Vector3(136,-433,105), new Vector3(-110,-445,63), new Vector3(149,-801,-53), new Vector3(46,-810,-102), new Vector3(1005,492,-339),
        };
        // Speech-band energy from the original Yorick take at 30 Hz.
        static readonly byte[] openingVoice={
            56,91,142,217,235,208,159,112,92,97,100,113,158,224,241,218,176,127,98,92,82,76,103,147,
            210,247,249,218,162,141,138,166,226,226,170,134,98,88,87,63,42,62,131,202,224,244,249,229,
            186,136,123,160,225,245,217,170,135,109,103,94,69,42,32,48,72,100,122,193,242,245,228,206,
            160,162,195,224,214,172,131,104,106,141,180,169,117,70,50,46,44,28,7,1,3,8,3,0,
        };
        static readonly int[] openingHits={99,228,345};
        static Vector3 OpeningKey(Vector3[] keys,float phase,int channel)
        {
            int last=keys.Length/6-1;
            float sample=Mathf.Clamp01(phase)*last;
            int k=(int)sample;
            Vector3 At(int n)=>keys[6*Mathf.Clamp(n,0,last)+channel];
            var a=At(k-1); var b=At(k); var c=At(k+1); var d=At(k+2);
            float t=sample-k;
            return .001f*(b+.5f*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a))));
        }

        IEnumerator opening;
        float openingTime;
        bool openingSkip, openingTalk;
        Material openingSky;
        RenderTexture openingTarget;
        AudioSource openingAudio;

        void PocketLetter()
        {
            sDone.Add("wake");
            sDone.Add("letter");
            sDone.Add("yorick_call");
            sFlags.Add("q001_letter");
            const string item = "Записка из Крысиной пещеры";
            if (!inventory.Contains(item)) inventory.Add(item);
        }

        void BeginOpening()
        {
            if (!AwakeningCave || LanGuestOnly || Cine || hero?.human == null)
            {
                PocketLetter(); return;
            }
            openingTime = 0; openingSkip = false;
            ResetStick(); ResetCommands(); StopAim();
            opening = OpeningSequence();
        }

        void CloseOpening(bool complete)
        {
            var routine = opening;
            opening = null;
            (routine as System.IDisposable)?.Dispose();
            if (!complete) return;
            PocketLetter();
            player.StopCut(); player.ResetSim();
            player.Locomotion(0.016f, null, 0, null, new Vector2(pos.x, pos.z), null);
            player.Animate(tNow, .016f);
            ResetStick(); ResetCommands(); taps.Clear();
            autoAfterScene = true;
        }

        void OpeningFrame()
        {
            try
            {
                if (!openingSkip && opening.MoveNext()) return;
            }
            catch (System.Exception e) { Debug.LogException(e); }
            CloseOpening(true);
        }

        // Run after the ASCII composite. Switching render targets inside OnGUI can break Android UI.
        void DrawOpeningSky(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (openingTime >= 11.5f || !openingTarget || !ascii.final || !cameras.Contains(sceneCam)) return;
            var prev = RenderTexture.active;
            try { Graphics.Blit(ascii.final, openingTarget, openingSky); }
            finally { RenderTexture.active = prev; }
        }

        void OpeningGui(float w, float h)
        {
            Rect screen = new Rect(0, 0, w, h);
            Fill(screen, Color.black);
            var image = openingTalk ? skullAscii?.final : ascii.final;
            if (image)
            {
                if (openingSky && openingTime < 11.5f && openingTarget)
                {
                    image = openingTarget;
                }
                GUI.DrawTexture(screen, image, ScaleMode.ScaleToFit, false);
            }
            if (openingTalk)
            {
                SmokeLayerDraw();
                StoryGUI(w, h);
            }
            if (openingTime >= 11.5f && openingTime < 11.8f)
                Fill(screen, new Color(1, 1, 1, 1 - (openingTime - 11.5f) / .3f));
            if (Button(new Rect(safe.xMax - 146 * k, safe.y + 10 * k, 136 * k, 28 * k), "ПРОПУСТИТЬ", false, sSmallBtn())) openingSkip = true;
        }

        IEnumerator OpeningSequence()
        {
            // Only scenery is temporary. Keep the equipped character and the existing portrait rig.
            var props = new GameObject("Awakening");
            var caveProps = new GameObject("Cave props");
            caveProps.transform.SetParent(props.transform, false);
            var shotMaterials = new List<Material>();
            var hidden = new List<GameObject>();
            void Hide(GameObject go) { if (go && go.activeSelf) { go.SetActive(false); hidden.Add(go); } }
            var prevNear = sceneCam.nearClipPlane; var prevFar = sceneCam.farClipPlane; var prevFov = sceneCam.fieldOfView;
            var prevBoost = ascii.actorBoost; var prevExp = ascii.exposure; var prevGlyph = ascii.surfaceGlyphs;
            var prevBloom = ascii.bloom; var prevOutline = ascii.outline;
            var heading = player.heading;
            var O = pos;
            int width = Mathf.Min(Screen.width, 1920), height = Mathf.RoundToInt(width * 9 / 16f);
            float pixels = width / 1920f;
            var clip = Resources.Load<AudioClip>("Sounds/awakeningDeep");
            if (!clip) clip=Resources.Load<AudioClip>("BossScene/Awakening");
            var fx = openingSky = new Material(Resources.Load<Shader>("DeepSky"));
            openingTarget = new RenderTexture(width, height, 0);
            SkullCam(true, 4, true);
            var pivot = new GameObject("Void").transform; pivot.position = SKULL_AT;
            pivot.SetParent(props.transform, true);
            var arms = new GameObject("Eight").transform; arms.SetParent(pivot, false);
            var center = pivot.position;
            var rest = new Quaternion[hero.human.bones.Length];
            bool inDream=false;
            void ReturnHead()
            {
                skullHead.SetParent(skullRig.transform, false);
                skullHead.localRotation = Quaternion.identity;
                skullHead.gameObject.SetActive(true);
                foreach (string n in new[] { "Waystone", "Eye" }) skullHead.Find(n).gameObject.SetActive(true);
                skullRig.SetActive(false); skullAscii.SetEnabled(false);
            }
            try
            {
                RenderPipelineManager.endContextRendering += DrawOpeningSky;
                skullHead.SetParent(pivot, false);
                skullRig.SetActive(false); skullAscii.SetEnabled(false);
                foreach (string n in new[] { "Waystone", "Eye" }) skullHead.Find(n).gameObject.SetActive(false);
                for (int a = 0; a < 8; a++) CreateArm(a, arms);
                ascii.SetEnabled(true); ascii.shiftX = 0;
                sceneCam.aspect = 16f / 9;
                var U = Vector3.up; var F = Vector3.right; var R = Vector3.back;
                Light Key(Vector3 at, Color col, float power, float range)
                {
                    var light = new GameObject("VoidLight").AddComponent<Light>(); light.transform.SetParent(pivot, true); light.type = LightType.Point; light.color = col; light.range = range; light.intensity = power; light.transform.position = center + at; return light;
                }
                var sun = Key(new Vector3(.38f, .46f, .58f), new Color(1, .8f, .46f), 1.2f, 2);
                var rim = Key(new Vector3(-.25f, .2f, -.2f), new Color(1, .52f, .16f), .68f, 1);
                var cold = Key(new Vector3(-1, 1.1f, 1.6f), new Color(.43f, .74f, 1), 0, 6);
                var bright = Key(new Vector3(1, .55f, -1.2f), new Color(1, .62f, .22f), 0, 5);
                var hb = hero.human;
                Transform B(string name) => hb.Bone(name);
                Vector3 V(float x, float y, float z) => O + F * x + U * y + R * z;
                float S(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
                var root = B("root"); var spine = B("spine05") ?? B("spine03");
                var head = B("head"); var wrist = B("wrist.R");
                var rockMat = mats.Tint("ROCK", 0x948275);
                var rng = new System.Random(412);
                void Rock(Vector3 point, Vector3 sc)
                {
                    var mesh = MeshGen.Sphere(1, 11, 8);
                    var vv = mesh.vertices;
                    for (int k = 0; k < vv.Length; k++)
                    {
                        var p = vv[k]; p.x *= 1 + .105f * Mathf.Sin(p.z * 7 + p.y * 5); p.z *= 1 + .075f * Mathf.Sin(p.x * 7 - p.y * 8); p.y += .05f * Mathf.Cos(5 * p.x + p.z * 8);
                        vv[k] = p;
                    }
                    mesh.vertices = vv; mesh.RecalculateNormals();
                    var r = MeshGen.Obj(mesh, rockMat, caveProps.transform, point, Quaternion.Euler(5, 13, -8), false, "Shale"); r.transform.localScale = sc;
                }
                Rock(V(-.79f, .25f, -.1f), new Vector3(.59f, .9f, .71f));
                Rock(V(-1.22f, .22f, -.36f), new Vector3(.52f, .68f, .6f));
                Rock(V(-.77f, .08f, .50f), new Vector3(.47f, .36f, .42f));
                for (int j = 0; j < 20; j++)
                {
                    float r = .04f + .13f * (float)rng.NextDouble(); Rock(V(-.81f + (float)rng.NextDouble() * 1.04f, 0, .68f + .23f * (float)rng.NextDouble()), new Vector3(r * 1.35f, r * .67f, r));
                }
                var bag = new GameObject("Pocket").transform;
                MeshGen.Obj(MeshGen.Box(.208f, .171f, .071f), actorMats.Tint("LEATHER", 0x59371e), bag, Vector3.zero, Quaternion.identity, false);
                MeshGen.Obj(MeshGen.Box(.212f, .025f, .076f), actorMats.Tint("LEATHER", 0xb9773d), bag, new Vector3(0, .082f, 0), Quaternion.identity, false);
                MeshGen.Obj(MeshGen.Box(.028f, .075f, .079f), actorMats["GOLD"], bag, new Vector3(0, .024f, 0), Quaternion.identity, false);
                var slip = new GameObject("Letter").transform;
                MeshGen.Obj(MeshGen.Box(.24f, .32f, .005f), actorMats.Tint("BONE", 0xffdfa0, 0x563511), slip, Vector3.zero, Quaternion.identity, false);
                for (int j = 0; j < 8; j++)
                {
                    float len = j == 0 ? .104f : j == 7 ? .08f : .145f + .04f * (float)rng.NextDouble();
                    MeshGen.Obj(MeshGen.Box(len, .007f, .007f), actorMats["DARK"], slip, new Vector3(-.09f + .5f * len, .107f - .025f * j, .004f), Quaternion.identity, false);
                }
                MeshGen.Obj(MeshGen.Sphere(.023f), actorMats.Tint("BONE", 0xad2107, 0x440400), slip, new Vector3(.067f, -.104f, .006f), Quaternion.identity, false);
                Light L(Vector3 at, Color color, float intensity, float range)
                {
                    var lt = new GameObject("Light").AddComponent<Light>(); lt.transform.SetParent(props.transform, true); lt.transform.position = at; lt.type = LightType.Point; lt.range = range; lt.color = color; lt.intensity = intensity; return lt;
                }
                var amber = L(V(1.38f, 1.64f, 1.46f), new Color(1, .64f, .27f), 2.6f, 5);
                L(V(-.6f, 1.77f, -1.7f), new Color(.25f, .54f, 1), 5, 6);

                bag.SetParent(caveProps.transform, false); slip.SetParent(caveProps.transform, false);
                // Supply surface glyphs for each prop. Use local materials to keep the game world unchanged.
                foreach (var renderer in caveProps.GetComponentsInChildren<MeshRenderer>())
                {
                    var mat = new Material(renderer.sharedMaterial);
                    shotMaterials.Add(mat);
                    float size = renderer.transform.IsChildOf(slip) ? .006f :
                        renderer.transform.IsChildOf(bag) ? .009f : .024f;
                    mat.SetVector("_GlyphCell", new Vector4(size, size * 1.4f, 0, 0));
                    renderer.sharedMaterial = mat;
                }
                GlyphLayer.Build(caveProps, null, false, false);
                bag.gameObject.SetActive(false); slip.gameObject.SetActive(false);
                openingAudio = props.AddComponent<AudioSource>(); openingAudio.playOnAwake = false;
                openingAudio.clip = clip; openingAudio.volume = Mathf.Clamp01(setSound / 100f); if(clip) openingAudio.Play();
                float Clock()
                {
                    if (clip && openingAudio.isPlaying) return Mathf.Max(openingTime, openingAudio.timeSamples / (float)clip.frequency);
                    return openingTime + Time.deltaTime;
                }
                // Evaluate the dream from one pose, without feeding IK back into
                // the next sample. Restore before normal animation or a skip.

                void CaptureDream()
                {
                    for(int j=0;j<rest.Length;j++) rest[j]=hb.bones[j].localRotation;
                }
                void ResetDream()
                {
                    for(int j=0;j<rest.Length;j++) hb.bones[j].localRotation=rest[j];
                }
                CaptureDream();
                // The audio clock keeps the flashes locked to the bells on slower devices.
                for (; openingTime < 11.5f; openingTime = Clock())
                {
                    float i = openingTime * 30;
                    bool man = i >= 228, second = i >= 99 && !man;
                    float t = i / 30f, phase = (i - 99) / 129f, end = (i - 228) / 117f;
                    skullHead.gameObject.SetActive(!man); arms.gameObject.SetActive(second);
                    float scale = man ? 1 : second ? Mathf.SmoothStep(1.04f, .93f, phase) : Mathf.SmoothStep(.90f, 1.045f, i / 99f);
                    pivot.localScale = Vector3.one * scale;
                    skullHead.localRotation = Quaternion.Euler(4 + Mathf.Sin(t) * 2, second ? 7 * Mathf.Sin(t * 1.2f) : Mathf.SmoothStep(-19, 3, i / 99f), -4 + 2 * Mathf.Sin(t * .9f));
                    skullJaw.localRotation = Quaternion.Euler(second ? 10 + Mathf.Sin(t * 1.7f) * 4 : 1.5f, 0, 0);
                    if (second) for (int a = 0; a < 8; a++) WaveCoil(a, t);
                    sun.enabled = rim.enabled = !man; cold.intensity = man ? 11 : 0; bright.intensity = man ? 12 : 0;
                    sceneCam.nearClipPlane = .035f; sceneCam.farClipPlane = 16; sceneCam.aspect = 16f / 9;
                    sceneCam.fieldOfView = man ? 35 : second ? 44 : 30;
                    sceneCam.transform.position = center + Vector3.forward * (man ? Mathf.SmoothStep(4.0f, 6.8f, end) : second ? .79f : .59f);
                    sceneCam.transform.LookAt(center + Vector3.down * (man ? 0 : .013f));
                    if (man)
                    {
                        inDream=true;
                        ResetDream();
                        var tr = hero.go.transform; tr.rotation = Quaternion.Euler(-8 + 14 * end, 27 - end * 24, 42 - 16 * end);
                        tr.position = center + Vector3.up * (Mathf.Sin(t * 1.4f) * .075f) - tr.up * .92f;
                        var angles=OpeningKey(driftKeys,end,0);
                        var neck=OpeningKey(driftKeys,end,5);
                        float recoil=S(.27f,.43f,end)-S(.52f,.87f,end);
                        spine.rotation*=Quaternion.Euler(angles.x*57+9*recoil,angles.y*47,angles.z*36);
                        head.rotation*=Quaternion.Euler(12+neck.z*38-18*recoil,-angles.y*28,7-10*end);
                        foreach(string side in PortalLegs)
                        {
                            bool right=side=="R";
                            float sign=right?1:-1;
                            var arm=B("upperarm01."+side); var hip=B("upperleg01."+side);
                            var hand=OpeningKey(driftKeys,end,right?1:2);
                            var ankle=OpeningKey(driftKeys,end,right?3:4);
                            hand+=new Vector3(sign*(.12f+.06f*end),.08f+.09f*recoil,.045f);
                            // The source is captured upright. Release its floor locks.
                            float fold=right?.11f+.16f*recoil:.035f+.055f*end;
                            ankle+=new Vector3(sign*.09f,fold,-fold*.74f);
                            float limbScale=hb.height*hero.model.lossyScale.y/1.8f;
                            PortalLimb(arm,B("lowerarm01."+side),B("wrist."+side),
                                arm.position+tr.rotation*hand*limbScale,tr.rotation*new Vector3(sign*.75f,-.58f,-1),1);
                            PortalLimb(hip,B("lowerleg01."+side),B("foot."+side),
                                hip.position+tr.rotation*ankle*limbScale,tr.forward+sign*.2f*tr.right,1);
                        }
                    }
                    ascii.shiftX = 0; ascii.surfaceGlyphs = false; ascii.SetSize(width, height, Mathf.Max(3, pixels * (man || second ? 5 : 6)));
                    ascii.exposure = man ? 1.7f : 1.38f; ascii.bloom = .32f; ascii.outline = true;
                    float flash = 0;
                    foreach (int hit in openingHits)
                    {
                        float delta = i - hit;
                        flash = Mathf.Max(flash, delta < 0 ? Mathf.SmoothStep(0, 1, (delta + 4) / 4) : 1 - Mathf.SmoothStep(0, 1, delta / 9));
                    }
                    fx.SetFloat("_T", t); fx.SetFloat("_Man", man ? 1 : 0); fx.SetFloat("_Flash", flash); fx.SetTexture("_Body", sceneCam.targetTexture);

                    yield return null;
                }
                if(inDream) { ResetDream(); inDream=false; }
                ReturnHead(); pivot.gameObject.SetActive(false);
                if (hero.weapon) Hide(hero.weapon.gameObject);
                if (hero.weaponL) Hide(hero.weaponL.gameObject);
                if (hero.shield) Hide(hero.shield.gameObject);
                foreach (var foe in foes) if (foe.L == loc) Hide(foe.ch.go);
                bag.gameObject.SetActive(true);
                // Local frame numbers are the approved 30 fps shot timings, sampled continuously.
                for (; openingTime < 23; openingTime = Clock())
                {
                    float i = (openingTime - 11.5f) * 30;
                    float t = i / 30f;
                    bool talk = i >= 192 && i < 288;
                    float reach = S(41, 76, i) - S(84, 123, i), tuck = S(148, 185, i);
                    // Hide the start of the weight shift behind Yorick’s close-up.
                    float stand=Mathf.InverseLerp(284,338,i);
                    var pelvis=OpeningKey(riseKeys,stand,5);
                    var angles=OpeningKey(riseKeys,stand,0);
                    float take=S(281,296,i), settle=S(324,342,i);
                    float rise=Mathf.Clamp01(pelvis.x)*take;
                    float lean=Mathf.Clamp01(angles.x/.74f)*take*(1-settle);
                    float breath=Mathf.Sin(t*2.35f-.8f)*(1-take);
                    float readBeat=S(108,124,i)-S(141,154,i);
                    var go = hero.go.transform; go.SetPositionAndRotation(O, Quaternion.Euler(0, 90, 0));
                    player.heading = Mathf.PI * .5f; player.Locomotion(Mathf.Max(Time.deltaTime, .001f), null, 0, null, new Vector2(O.x, O.z), null); player.Animate(t, Mathf.Max(Time.deltaTime, .001f));
                    var hip = B("upperleg01.R");
                    var hipHeight = hip.position.y - O.y;
                    root.position += U * ((.205f - hipHeight) * (1 - rise)) + F * (.055f*reach + (.115f*lean + .4f*pelvis.y*take)*(1-settle));
                    float bend=(-13+76*reach+14*S(89,124,i)+6*tuck+1.6f*breath)*(1-take)
                        +angles.x*57.3f*take*(1-settle);
                    // Distribute the bend from the waist to the shoulders.
                    spine.rotation=Quaternion.AngleAxis(.54f*bend,R)*spine.rotation;
                    var chest=B("spine03");
                    chest.rotation=Quaternion.AngleAxis(.46f*bend,R)*chest.rotation;
                    chest.rotation=Quaternion.AngleAxis(7*reach-5*tuck*(1-take)+angles.y*42*take*(1-settle),U)*chest.rotation;
                    float gaze=(19+14*S(20,54,i)-14*reach+3*readBeat-12*S(177,190,i))*(1-take)
                        + (pelvis.z-angles.x)*36*take*(1-settle);
                    head.rotation=Quaternion.AngleAxis(gaze,R)*head.rotation;
                    foreach (var side in PortalLegs)
                    {
                        bool right = side == "R";
                        float gather = right ? S(286,301,i) : S(281,296,i);
                        var foot = B("foot." + side); var rot = foot.rotation;
                        var step=OpeningKey(riseKeys,stand,right?3:4);
                        float plant=right?.32f:.015f;
                        float toeLift=.06f*Mathf.Sin(gather*Mathf.PI);
                        var target=V(Mathf.Lerp(right?.84f:.58f,plant,gather)+.19f*step.z*take,
                            .118f+toeLift,right?.16f:-.19f);
                        PortalLimb(B("upperleg01."+side),B("lowerleg01."+side),foot,target,
                            U*(1-gather)+F*gather+(right?R:-R)*.28f,1-settle);
                        foot.rotation=Quaternion.AngleAxis(-48*(1-gather)*(right?1:.4f),R)*rot;
                    }
                    Vector3 CapturedHand(string side,int channel)
                    {
                        var h=OpeningKey(riseKeys,stand,channel);
                        return B("upperarm01."+side).position+go.rotation*h*(hb.height*hero.model.lossyScale.y/1.8f);
                    }
                    var brace=V(.32f,.53f-.35f*lean+.01f*breath,-.28f);
                    PortalLimb(B("upperarm01.L"),B("lowerarm01.L"),B("wrist.L"),
                        Vector3.Lerp(brace,CapturedHand("L",2),S(294,309,i)),-R-F-U*.3f,1-settle);
                    var grounded = V(.44f, .045f, .38f);
                    head.rotation = Quaternion.AngleAxis((S(277,291,i)-S(300,326,i))*-31 + 5*readBeat, U) * head.rotation;
                    var read = V(.435f, .712f, .18f);
                    var pocket = V(-.044f, .266f, .278f);
                    var desired = Vector3.Lerp(V(-.017f, .13f, .26f), grounded, S(42, 78, i));
                    desired = Vector3.Lerp(desired, read, S(82, 119, i));
                    desired = Vector3.Lerp(desired, pocket, tuck);
                    desired += U * (.05f * Mathf.Sin(t * 4) * (S(110, 125, i) - S(133, 150, i)) + .09f * Mathf.Sin(tuck * Mathf.PI));
                    desired+=R*.024f*readBeat;
                    desired=Vector3.Lerp(desired,CapturedHand("R",1),take);
                    PortalLimb(B("upperarm01.R"), B("lowerarm01.R"), wrist, desired, R * .6f - F - U * .5f, 1 - settle);
                    float lift = S(82, 116, i);
                    slip.gameObject.SetActive(i < 185);
                    var posPaper = Vector3.Lerp(V(.56f, .029f, .41f), wrist.position + F * .1f + U * (.096f * lift - .042f * (1 - lift)), S(78, 85, i));
                    slip.position = posPaper;
                    slip.rotation = Quaternion.Slerp(Quaternion.Euler(-90, 0, -13), Quaternion.Euler(-12, -54, 8), lift) * Quaternion.Euler(tuck * 14, -tuck * 55, tuck * 34);
                    slip.localScale = new Vector3(1 - .55f * S(153, 168, i), 1 - .91f * S(164, 185, i), 1);
                    slip.position -= U * (S(166, 185, i) * .134f);
                    bag.position = V(-.017f, .266f, .281f) + U * (.76f * rise) + F * ((.115f*lean+.4f*pelvis.y*take)*(1-settle));
                    bag.rotation = Quaternion.Euler(0, 0, -8 + rise * 8);
                    StoryLight(false); loc.Update(t); heroLight.transform.position = V(-.36f, 1.64f, 1.7f); heroLight.intensity = 1.04f;
                    amber.intensity = 1.83f + .17f * Mathf.Sin(t * 6.2f);

                    openingTalk = talk;
                    ascii.SetEnabled(!talk);
                    skullRig.SetActive(talk); skullAscii.SetEnabled(talk);
                    if (talk)
                    {
                        portraitWho = "Ёрик";
                        float sec = (i - 192) / 30f;
                        float sample=Mathf.Clamp(sec*30+.35f,0,openingVoice.Length-1);
                        int idx=(int)sample;
                        float a=Mathf.Lerp(openingVoice[idx],openingVoice[Mathf.Min(idx+1,openingVoice.Length-1)],sample-idx)/255f;
                        skullHead.gameObject.SetActive(true);
                        skullJaw.localRotation = Quaternion.Euler(2 + 21 * a, 0, 0);
                        skullCam.aspect = 16f / 9; skullCam.transform.position = SKULL_AT + Vector3.forward * .62f + U * .008f; skullCam.transform.LookAt(SKULL_AT + Vector3.down * .052f); skullCam.fieldOfView = Mathf.Lerp(43, 39, S(0, 3, sec));
                        skullHead.localRotation = Quaternion.Euler(a*3-2,5*Mathf.Sin(sec*1.83f),1.6f*Mathf.Sin(sec*4)); skullAscii.exposure = 1.65f;
                        skullAscii.surfaceGlyphs = false; skullAscii.SetSize(width, height, Mathf.Max(4, 8 * pixels));
                        SmokeLayerPrepare();
                    }
                    else
                    {
                        var cam = sceneCam.transform;
                        if (i < 55) { cam.position = V(1.42f, 1.06f, 2.42f); cam.LookAt(V(.12f, .48f, 0)); sceneCam.fieldOfView = 35 - 4 * S(0, 55, i); }
                        else if (i < 101) { cam.position = V(.99f, .94f, 1.4f); cam.LookAt(Vector3.Lerp(V(.43f, .165f, .32f), V(.42f, .6f, .26f), S(82, 102, i))); sceneCam.fieldOfView = 34; }
                        else if (i < 192) { cam.position = V(1.05f, 1.08f, 1.77f); cam.LookAt(Vector3.Lerp(V(.155f, .736f, .06f), V(.07f, .47f, .15f), S(148, 180, i))); sceneCam.fieldOfView = 36; }
                        else { cam.position = V(1.75f, .98f, 2.82f); cam.LookAt(V(.12f, .5f + rise * .46f, 0)); sceneCam.fieldOfView = 35 + rise * 6; }
                        cam.Rotate(0, 0, i < 192 ? -6 + 4 * S(10,180,i) : -4 + 4 * rise);
                        sceneCam.nearClipPlane = .04f; sceneCam.farClipPlane = 5.2f;
                        ascii.shiftX = 0; ascii.surfaceGlyphs = true; ascii.SetSize(width, height, Mathf.Max(3, 4 * pixels)); ascii.exposure = 1.09f; ascii.actorBoost = .35f; ascii.bloom = .11f;

                    }
                    yield return null;
                }
            }
            finally
            {
                RenderPipelineManager.endContextRendering -= DrawOpeningSky;
                openingTalk = false; portraitWho = null;
                if (openingAudio) openingAudio.Stop();
                if (skullRig && skullHead)
                {
                    ReturnHead(); skullAscii.surfaceGlyphs = true;
                    skullCam.ResetAspect();
                }
                foreach (var obj in hidden) if (obj) obj.SetActive(true);
                if(inDream && hero?.human!=null)
                    for(int j=0;j<rest.Length;j++) hero.human.bones[j].localRotation=rest[j];
                if (hero?.go) hero.go.transform.SetPositionAndRotation(O, Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0));
                player.heading = heading;
                if (sceneCam)
                {
                    sceneCam.nearClipPlane = prevNear; sceneCam.farClipPlane = prevFar; sceneCam.fieldOfView = prevFov;
                    sceneCam.ResetAspect();
                    ascii.actorBoost = prevBoost; ascii.exposure = prevExp; ascii.surfaceGlyphs = prevGlyph;
                    ascii.bloom = prevBloom; ascii.outline = prevOutline; ascii.SetEnabled(true);
                }

                var owned = new HashSet<Mesh>();
                foreach (var f in props.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh && owned.Add(f.sharedMesh)) Destroy(f.sharedMesh);
                props.SetActive(false); Destroy(props);
                foreach (var material in shotMaterials) Destroy(material);
                openingTarget.Release(); Destroy(openingTarget); Destroy(openingSky);
                openingTarget = null; openingSky = null;
            }
        }
    }
}
