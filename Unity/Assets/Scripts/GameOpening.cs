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
            float ph = t * .96f + a * 1.83f;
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
            return new Vector3(x * side, up * y * (outer ? 1 : .78f), z);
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
            var clip = Resources.Load<AudioClip>("BossScene/Awakening");
            var fx = openingSky = new Material(Resources.Load<Shader>("DeepSky"));
            openingTarget = new RenderTexture(width, height, 0);
            SkullCam(true, 4, true);
            var pivot = new GameObject("Void").transform; pivot.position = SKULL_AT;
            pivot.SetParent(props.transform, true);
            var arms = new GameObject("Eight").transform; arms.SetParent(pivot, false);
            var center = pivot.position;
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
                openingAudio.clip = clip; openingAudio.volume = Mathf.Clamp01(setSound / 100f); openingAudio.Play();
                float Clock()
                {
                    if (clip && openingAudio.isPlaying) return Mathf.Max(openingTime, openingAudio.timeSamples / (float)clip.frequency);
                    return openingTime + Time.deltaTime;
                }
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
                        var tr = hero.go.transform; tr.rotation = Quaternion.Euler(-8 + 14 * end, 27 - end * 24, 42 - 16 * end);
                        tr.position = center + Vector3.up * (Mathf.Sin(t * 1.4f) * .075f) - tr.up * .92f;
                    }
                    ascii.shiftX = 0; ascii.surfaceGlyphs = false; ascii.SetSize(width, height, Mathf.Max(3, pixels * (man || second ? 5 : 6)));
                    ascii.exposure = man ? 1.7f : 1.38f; ascii.bloom = .32f; ascii.outline = true;
                    float flash = 0;
                    foreach (int hit in new[] { 99, 228, 345 })
                    {
                        float delta = i - hit;
                        flash = Mathf.Max(flash, delta < 0 ? Mathf.SmoothStep(0, 1, (delta + 4) / 4) : 1 - Mathf.SmoothStep(0, 1, delta / 9));
                    }
                    fx.SetFloat("_T", t); fx.SetFloat("_Man", man ? 1 : 0); fx.SetFloat("_Flash", flash); fx.SetTexture("_Body", sceneCam.targetTexture);

                    yield return null;
                }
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
                    float rise = S(296, 323, i), lean = S(288, 303, i) - S(304, 322, i);
                    var go = hero.go.transform; go.SetPositionAndRotation(O, Quaternion.Euler(0, 90, 0));
                    player.heading = Mathf.PI * .5f; player.Locomotion(Mathf.Max(Time.deltaTime, .001f), null, 0, null, new Vector2(O.x, O.z), null); player.Animate(t, Mathf.Max(Time.deltaTime, .001f));
                    var hip = B("upperleg01.R");
                    var hipHeight = hip.position.y - O.y;
                    root.position += U * ((.205f - hipHeight) * (1 - rise)) + F * (.055f * reach + .18f * lean + .23f * rise);
                    float bend = (-13 + 76 * reach + 14 * S(89, 124, i) + 6 * tuck - 10 * S(286, 295, i)) * (1 - rise) + 40 * lean;
                    spine.rotation = Quaternion.AngleAxis(bend, R) * spine.rotation;
                    head.rotation = Quaternion.AngleAxis((19 + 14 * S(20, 54, i) - 14 * reach - 21 * S(289, 302, i)) * (1 - rise), R) * head.rotation;
                    foreach (var side in new[] { "L", "R" })
                    {
                        bool right = side == "R";
                        float gather = S(284, 304, i);
                        var foot = B("foot." + side); var rot = foot.rotation;
                        var target = V(Mathf.Lerp(right ? .84f : .58f, right ? .44f : .03f, gather), .118f, right ? .16f : -.23f);
                        PortalLimb(B("upperleg01." + side), B("lowerleg01." + side), foot, target, U * (1 - gather) + F * gather + (right ? R : -R) * .28f, 1 - rise);
                        foot.rotation = Quaternion.AngleAxis(-48 * (1 - gather) * (right ? 1 : .4f), R) * rot;
                    }
                    PortalLimb(B("upperarm01.L"), B("lowerarm01.L"), B("wrist.L"), V(.32f, .53f - .35f * lean, -.28f), -R - F, 1 - rise);
                    var grounded = V(.44f, .045f, .38f);
                    head.rotation = Quaternion.AngleAxis(S(285, 300, i) * -35, U) * head.rotation;
                    var read = V(.435f, .712f, .18f);
                    var pocket = V(-.044f, .266f, .278f);
                    var desired = Vector3.Lerp(V(-.017f, .13f, .26f), grounded, S(42, 78, i));
                    desired = Vector3.Lerp(desired, read, S(82, 119, i));
                    desired = Vector3.Lerp(desired, pocket, tuck);
                    desired += U * (.05f * Mathf.Sin(t * 4) * (S(110, 125, i) - S(133, 150, i)) + .09f * Mathf.Sin(tuck * Mathf.PI));
                    desired = Vector3.Lerp(desired, V(.43f, .48f, .25f), lean);
                    PortalLimb(B("upperarm01.R"), B("lowerarm01.R"), wrist, desired, R * .6f - F - U * .5f, 1 - rise);
                    float lift = S(82, 116, i);
                    slip.gameObject.SetActive(i < 185);
                    var posPaper = Vector3.Lerp(V(.56f, .029f, .41f), wrist.position + F * .1f + U * (.096f * lift - .042f * (1 - lift)), S(78, 85, i));
                    slip.position = posPaper;
                    slip.rotation = Quaternion.Slerp(Quaternion.Euler(-90, 0, -13), Quaternion.Euler(-12, -54, 8), lift) * Quaternion.Euler(tuck * 14, -tuck * 55, tuck * 34);
                    slip.localScale = new Vector3(1 - .55f * S(153, 168, i), 1 - .91f * S(164, 185, i), 1);
                    slip.position -= U * (S(166, 185, i) * .134f);
                    bag.position = V(-.017f, .266f, .281f) + U * (.76f * rise) + F * (rise * .23f + .18f * lean);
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
                        float a = 0;
                        foreach (float start in new float[] { .04f, .36f, .76f, .97f, 1.39f, 1.69f, 2.13f, 2.41f, 2.68f })
                        {
                            float u = (sec - start) / .25f; if (u >= 0 && u < 1) a = Mathf.Max(a, Mathf.Sin(Mathf.PI * u));
                        }
                        skullHead.gameObject.SetActive(true);
                        skullJaw.localRotation = Quaternion.Euler(2 + 21 * a, 0, 0);
                        skullCam.aspect = 16f / 9; skullCam.transform.position = SKULL_AT + Vector3.forward * .62f + U * .008f; skullCam.transform.LookAt(SKULL_AT + Vector3.down * .052f); skullCam.fieldOfView = Mathf.Lerp(43, 39, S(0, 3, sec));
                        skullHead.localRotation = Quaternion.Euler(a * 2, 0, 1.4f * Mathf.Sin(sec * 6)); skullAscii.exposure = 1.65f;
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
                        cam.Rotate(0, 0, i < 192 ? -14 + 3 * S(10, 180, i) : -14 + 14 * rise);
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
