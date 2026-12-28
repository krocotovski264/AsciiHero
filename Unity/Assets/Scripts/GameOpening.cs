using UnityEngine;
using UnityEngine.Rendering;
using System.Collections;
using System.Collections.Generic;

namespace AsciiHero
{
    public partial class Game
    {
        const int CoilCount = 12, Sections = 116, Sides = 20;
        Mesh[] coils = new Mesh[CoilCount];
        Vector3[] vv = new Vector3[(Sections + 1) * Sides];
        Vector3[] coilPath = new Vector3[Sections + 1];
        Transform[,] cups = new Transform[CoilCount, 26];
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
            MeshGen.Obj(mesh, actorMats.Tint("BONE", 0xeeeeee, 0x141414), parent, Vector3.zero, Quaternion.identity, false, "Tendril");
            var bead = MeshGen.Sphere(1, 10, 7);
            for (int j = 0; j < 26; j++) cups[a, j] = MeshGen.Obj(bead, actorMats.Tint("BONE", 0xffce52, 0x814300), parent, Vector3.zero, Quaternion.identity, false, "Cup").transform;
        }
        Vector3 Curve(int a, float u, float t)
        {
            // Six independently curling arms on each side. A travelling wave bends
            // the shafts, while the tips wind and unwind on a slower cycle.
            int lane = a % 6;
            float side = a < 6 ? -1 : 1;
            float phase = t * (2.55f + .046f * lane) + lane * .88f + (a < 6 ? 0 : 2.4f);
            float wave = Mathf.Sin(10.4f * u - phase);
            float swell = Mathf.Sin(5.3f * u - 1.41f * t + 1.22f * a);
            float curl = Mathf.Clamp01((u - .67f) / .33f);
            float bend = 4.65f + 1.62f * Mathf.Sin(phase * .65f);
            float arc = bend * curl;
            float along = u - .33f * curl + .33f * Mathf.Sin(arc) / bend;
            float x0 = lane switch { 0 => .048f, 1 => .114f, 2 => .131f, 3 => .132f, 4 => .121f, _ => .073f };
            float y0 = lane switch { 0 => .142f, 1 => .087f, 2 => .022f, 3 => -.052f, 4 => -.122f, _ => -.191f };
            float reach = lane switch { 0 => .40f, 1 => .448f, 2 => .575f, 3 => .605f, 4 => .51f, _ => .411f };
            float lift = lane switch { 0 => .165f, 1 => .11f, 2 => .065f, 3 => -.028f, 4 => -.068f, _ => -.051f };
            float y = y0 + lift * along;
            float amplitude = lane == 5 ? .016f : .033f;
            y += amplitude * (.24f + .86f * u) * wave + .014f * swell * u;
            y += (lane == 0 || lane == 1 || lane == 3 ? -1 : 1) * .028f * (1 - Mathf.Cos(arc));
            // Bend around the skip control, keeping the tip in frame.
            if (side > 0 && lane < 2)
                y -= Mathf.SmoothStep(0, .068f, Mathf.InverseLerp(.36f, .73f, u)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.135f, .25f, y));
            float x = x0 + reach * along + .019f * u * swell + .005f * Mathf.Sin(phase);
            return new Vector3(side * x, y, -.012f + .068f * u * Mathf.Cos(7.5f * u - phase));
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
                float r = (.0017f + .032f * Mathf.Pow(1 - u, .76f)) * Mathf.Sqrt(Mathf.Clamp01(u * 15)) * (1 + .075f * Mathf.Cos(88 * u - t * 2));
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
                    p.localScale = Vector3.one * r * .29f;
                }
            }
            coils[a].vertices = vv; coils[a].RecalculateNormals(); coils[a].RecalculateBounds();
        }

        // Dry commands, before echo. One amplitude sample per 1/30 s.
        static readonly byte[] openingVoice = {
            0,0,0,0,0,0,0,0,2,6,13,88,162,195,220,162,109,75,40,53,193,246,255,255,
            252,224,226,235,240,241,242,255,229,185,147,41,9,1,0,0,0,0,0,0,0,0,0,0,
            0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,6,10,20,124,185,
            195,244,199,128,104,53,67,191,255,255,255,255,255,193,114,45,8,1,0,0,0,0,0,0,
            0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,
            3,6,10,16,48,188,207,240,250,223,163,147,77,37,55,172,182,232,255,218,134,115,55,6,
            1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,
            0,0,0,0,0,0,0,0,0,0,91,185,176,191,84,21,17,12,4,1,0,0,0,0,
            102,244,255,255,233,120,123,35,36,169,210,210,201,208,196,168,113,31,0,0,0,0,0,0,
            0,0,0,0,0,0,0,0,0,0,0,0,
        };
        const float VoidDuration = 8.5f;
        IEnumerator opening;
        float openingTime;
        bool openingSkip, openingTalk;
        Material openingSky;
        RenderTexture openingTarget;
        AudioSource openingAudio;

        void BeginLetterChoice()
        {
            sDone.Add("wake");
            Play("letter");
        }

        void BeginOpening()
        {
            if (!AwakeningCave || LanGuestOnly || Cine || hero?.human == null)
            {
                BeginLetterChoice(); return;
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
            player.StopCut(); player.ResetSim();
            player.Locomotion(0.016f, null, 0, null, new Vector2(pos.x, pos.z), null);
            player.Animate(tNow, .016f);
            ResetStick(); ResetCommands(); taps.Clear();
            BeginLetterChoice();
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
            if (!openingTarget || !ascii.final || !cameras.Contains(sceneCam)) return;
            var prev = RenderTexture.active;
            try { Graphics.Blit(ascii.final, openingTarget, openingSky); }
            finally { RenderTexture.active = prev; }
        }

        void OpeningGui(float w, float h)
        {
            Rect screen = new Rect(0, 0, w, h);
            Fill(screen, Color.black);
            var image = ascii.final;
            if (image)
            {
                if (openingSky && openingTarget)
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
            if (Button(new Rect(safe.xMax - 146 * k, safe.y + 10 * k, 136 * k, 28 * k), "ПРОПУСТИТЬ", false, sSmallBtn())) openingSkip = true;
        }

        IEnumerator OpeningSequence()
        {
            // Only scenery is temporary. Keep the equipped character and the existing portrait rig.
            var props = new GameObject("Awakening");
            float oldShift = ascii.shiftX;
            var prevNear = sceneCam.nearClipPlane; var prevFar = sceneCam.farClipPlane; var prevFov = sceneCam.fieldOfView;
            var prevBoost = ascii.actorBoost; var prevExp = ascii.exposure; var prevGlyph = ascii.surfaceGlyphs;
            var prevBloom = ascii.bloom; var prevOutline = ascii.outline;
            int width = Mathf.Min(Screen.width, 1920), height = Mathf.RoundToInt(width * 9 / 16f);
            float pixels = width / 1920f;
            var clip = Resources.Load<AudioClip>("Sounds/awakeningDeep");

            var fx = openingSky = new Material(Resources.Load<Shader>("DeepSky"));
            openingTarget = new RenderTexture(width, height, 0);
            SkullCam(true, 4, true);
            var pivot = new GameObject("Void").transform; pivot.position = SKULL_AT;
            pivot.SetParent(props.transform, true);
            var arms = new GameObject("Necrok orbit").transform; arms.SetParent(pivot, false);
            var center = pivot.position;
            int portraitMask = skullCam.cullingMask;
            float portraitBloom = skullAscii.bloom;
            float portraitExposure = skullAscii.exposure;
            var mouth = skullHead.Find("Mouth");
            bool mouthEnabled = mouth && mouth.gameObject.activeSelf;
            var darkness = new Material(Resources.Load<Shader>("BossScene/OralVoid"));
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
                if (mouth) mouth.gameObject.SetActive(false);
                // The cut skull exposes the lit back of the palate. Cap the opening
                // between the two dental arches with an unlit recess for both cameras.
                var recess = MeshGen.Obj(MeshGen.Sphere(1, 32, 16), darkness, pivot,
                    Vector3.zero, Quaternion.identity, false, "Oral cavity");
                var cavity = recess.transform;
                skullRig.SetActive(false); skullAscii.SetEnabled(false);
                foreach (string n in new[] { "Waystone", "Eye" }) skullHead.Find(n).gameObject.SetActive(false);
                for (int a = 0; a < CoilCount; a++) CreateArm(a, arms);
                // Only the main view sees the orbit. Render the moving skull separately
                // through the existing portrait camera, before any DeepSky effects.
                const int orbitLayer = 2; // Ignore Raycast
                foreach (var renderer in arms.GetComponentsInChildren<Renderer>())
                    renderer.gameObject.layer = orbitLayer;
                skullCam.transform.SetParent(props.transform, true);
                skullCam.cullingMask = portraitMask & ~(1 << orbitLayer);
                skullCam.aspect = 1;
                skullCam.fieldOfView = 34;
                skullCam.transform.position = center + Vector3.forward * .625f;
                skullCam.transform.LookAt(center - Vector3.up * .032f);
                skullAscii.surfaceGlyphs = false;
                skullAscii.bloom = 0;
                skullAscii.exposure = 1.65f;
                skullAscii.SetSize(288, 288, 3f);
                ascii.SetEnabled(true); ascii.shiftX = 0;
                sceneCam.aspect = 16f / 9;
                Light Key(Vector3 at, Color col, float power, float range)
                {
                    var light = new GameObject("VoidLight").AddComponent<Light>(); light.transform.SetParent(pivot, true); light.type = LightType.Point; light.color = col; light.range = range; light.intensity = power; light.transform.position = center + at; return light;
                }
                Key(new Vector3(.38f, .46f, .58f), new Color(1, .8f, .46f), 1.2f, 2);
                Key(new Vector3(-.25f, .2f, -.2f), new Color(1, .52f, .16f), .68f, 1);
                openingAudio = props.AddComponent<AudioSource>(); openingAudio.playOnAwake = false;
                openingAudio.clip = clip; openingAudio.volume = Mathf.Clamp01(setSound / 100f); if(clip) openingAudio.Play();
                float Clock()
                {
                    if (clip && openingAudio.isPlaying) return Mathf.Max(openingTime, openingAudio.timeSamples / (float)clip.frequency);
                    return openingTime + Time.deltaTime;
                }
                for (; openingTime < VoidDuration; openingTime = Clock())
                {
                    float t = openingTime;
                    openingTalk = t >= .32f && t < 7.72f;
                    skullAscii.SetEnabled(openingTalk);
                    if (openingTalk) SmokeLayerPrepare();
                    float voice = openingVoice[Mathf.Min((int)(30 * t), openingVoice.Length - 1)] / 255f;
                    pivot.localScale = Vector3.one * Mathf.SmoothStep(1.02f, .97f, t / VoidDuration);
                    skullHead.gameObject.SetActive(true);
                    skullHead.localRotation = Quaternion.Euler(-2 - 3 * voice, 0, .6f * Mathf.Sin(t * 3));
                    skullJaw.localRotation = Quaternion.Euler(1 + 29 * voice, 0, 0);
                    var upper = new Vector3(0, -.064f, .163f);
                    var lower = skullJaw.localPosition + skullJaw.localRotation *
                        (new Vector3(0, -.072f, .158f) - skullJaw.localPosition);
                    cavity.localRotation = skullHead.localRotation;
                    cavity.localPosition = cavity.localRotation *
                        new Vector3(0, (upper.y + lower.y) * .5f, .18f);
                    cavity.localScale = new Vector3(.051f, (upper.y - lower.y) * .49f, .004f);
                    for (int a = 0; a < CoilCount; a++) WaveCoil(a, t);
                    sceneCam.nearClipPlane = .035f;
                    sceneCam.farClipPlane = 16;
                    sceneCam.fieldOfView = 46;
                    sceneCam.transform.position = center + Vector3.forward * Mathf.Lerp(.91f, .86f, t / VoidDuration);
                    sceneCam.transform.LookAt(center + Vector3.down * .064f);
                    ascii.surfaceGlyphs = false;
                    ascii.exposure = 1.38f;
                    ascii.bloom = .08f;
                    ascii.outline = true;
                    ascii.SetSize(width, height, Mathf.Max(3, pixels * 4.3f));
                    fx.SetFloat("_T", t);
                    fx.SetFloat("_Pulse", voice);
                    yield return null;
                }
            }
            finally
            {
                RenderPipelineManager.endContextRendering -= DrawOpeningSky;
                openingTalk = false; portraitWho = null;
                if (openingAudio) openingAudio.Stop();
                if (mouth) mouth.gameObject.SetActive(mouthEnabled);
                Destroy(darkness);
                if (skullRig && skullHead)
                {
                    skullCam.transform.SetParent(skullRig.transform, true);
                    skullCam.cullingMask = portraitMask;
                    skullAscii.bloom = portraitBloom;
                    skullAscii.exposure = portraitExposure;
                    ReturnHead(); skullAscii.surfaceGlyphs = true;
                    skullCam.ResetAspect();
                }
                ascii.shiftX = oldShift;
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
                openingTarget.Release(); Destroy(openingTarget); Destroy(openingSky);
                openingTarget = null; openingSky = null;
            }
        }
    }
}
