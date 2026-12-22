// The intro and the loading:
//   - after Unity's own splash the intro plays (StreamingAssets/intro.mp4: the helmet's visor slams down, the violet light
//     comes up in its slots), not to be skipped
//   - loading is a bar at the bottom in the middle, in the interface's smoke, with motes rising from it; the bar never
//     jumps: it runs after what is done at a set pace (so a long step makes it run on after it rather than leap),
//     and the screen waits for it to fill. The same bar covers "continue" and the start after the hero is made.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace AsciiHero
{
    public partial class Game
    {
        // ---- the intro ----
        VideoPlayer introVp; RenderTexture introRT; bool introOn, introPending = true;      // (pending: from the first frame until the intro is over or skipped - only black on the screen, no flash of the loading)
        IEnumerator PlayIntro()
        {
            // (from StreamingAssets as it is: the build machine cannot import the movie as a clip)
            string url = System.IO.Path.Combine(Application.streamingAssetsPath, "intro.mp4");
            introRT = new RenderTexture(1920, 1080, 0) { name = "Intro" }; introRT.Create();
            var go = new GameObject("Intro"); introVp = go.AddComponent<VideoPlayer>();
            introVp.playOnAwake = false; introVp.source = VideoSource.Url; introVp.url = url; introVp.renderMode = VideoRenderMode.RenderTexture; introVp.targetTexture = introRT;
            introVp.audioOutputMode = VideoAudioOutputMode.Direct; introVp.isLooping = false; introVp.skipOnDrop = true;
            bool err = false; introVp.errorReceived += (v, m) => { err = true; Debug.LogWarning("Заставка: " + m); };
            introVp.Prepare();
            float t0 = Time.realtimeSinceStartup;
            while (!introVp.isPrepared && !err && Time.realtimeSinceStartup - t0 < 3f) yield return null;
            if (!introVp.isPrepared) { Debug.LogWarning("Заставка не подготовилась: пропущена"); Destroy(go); introRT.Release(); introRT = null; introPending = false; yield break; }
            introVp.SetDirectAudioVolume(0, Mathf.Clamp01(setSound / 100f));
            introOn = true; introVp.Play();
            float len = (float)introVp.length; if (len <= 0) len = 6.5f; t0 = Time.realtimeSinceStartup;
            while (!err && Time.realtimeSinceStartup - t0 < len + 1.5f && (introVp.isPlaying || Time.realtimeSinceStartup - t0 < 0.5f)) yield return null;
            introOn = false; introPending = false; Destroy(go); introRT.Release(); introRT = null;
        }
        void IntroGUI(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), Color.black);
            if (introRT == null || !introOn) return;
            float a = introRT.width / (float)introRT.height, w = W, h = W / a; if (h > H) { h = H; w = H * a; }
            GUI.DrawTexture(new Rect((W - w) / 2, (H - h) / 2, w, h), introRT, ScaleMode.StretchToFill, false);
        }

        // ---- the bar ----
        float loadShown, loadTarget; string loadLabel = "Загрузка"; bool loadBusy; float loadFade;
        class Mote { public Vector2 p, v; public float life, age, size; }
        readonly List<Mote> motes = new List<Mote>(); float moteAcc;
        const float LOAD_PACE = 0.75f;        // (of the bar a second: a full bar takes at least 1.3 s)
        /// the bar runs after what is done (called each frame the bar is shown)
        void LoadStep(float dt)
        {
            dt = Mathf.Min(dt, 1 / 15f);                         // (after a long frame the bar runs on, it does not leap)
            float pace = loadBusy && loadTarget >= 1f ? 2.5f : LOAD_PACE;
            loadShown = Mathf.MoveTowards(loadShown, loadTarget, dt * pace);
        }
        /// the bar is smoke: the part done is a billow of the interface's smoke growing from the left, a thin trace
        /// shows how far it has to go, motes break off its head and rise
        void LoadBar(float W, float H, string label, float p, float alpha = 1)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1 / 20f), t = Time.unscaledTime;
            float bw = Mathf.Min(560 * k, W * 0.52f), bh = 14 * k;
            var bar = new Rect((W - bw) / 2, H - (H - safe.yMax) - 44 * k, bw, bh);
            var old = GUI.color; GUI.color = new Color(1, 1, 1, alpha);
            GUI.Label(new Rect(bar.x, bar.y - 26 * k, bw, 18 * k), label + "…", sSmall);
            GUI.Label(new Rect(bar.x, bar.y - 26 * k, bw, 18 * k), Mathf.RoundToInt(p * 100) + " %", sRight);
            // the way to go: a faint dotted trace
            for (float x = bar.x; x < bar.xMax; x += 7 * k) Fill(new Rect(x, bar.center.y - 0.5f * k, 2 * k, Mathf.Max(1, k)), new Color(0.55f, 0.45f, 0.8f, 0.35f * alpha));
            // the part done: smoke (its billows and wisps are the interface's own, drawn by the smoke layer)
            float fw = bw * Mathf.Clamp01(p);
            if (fw > 6 * k) Smoke(new Rect(bar.x, bar.y, fw, bh), true, 0, 0.95f);
            moteAcc += dt * (30 + 300 * Mathf.Abs(loadTarget - loadShown));
            while (moteAcc >= 1 && motes.Count < 140)
            {
                moteAcc -= 1; bool head = Random.value < 0.65f;
                float x = head ? bar.x + fw + Random.Range(-4f, 2f) * k : bar.x + Random.value * Mathf.Max(1, fw);
                motes.Add(new Mote { p = new Vector2(x, bar.center.y + Random.Range(-bh / 2, bh / 2)), v = new Vector2(Random.Range(-14f, 8f) * k, -Random.Range(10f, 34f) * k), life = Random.Range(0.6f, 1.4f), size = Random.Range(1.2f, 2.8f) * k });
            }
            if (moteAcc > 1) moteAcc = 1;
            for (int i = motes.Count - 1; i >= 0; i--)
            {
                var m = motes[i]; m.age += dt; if (m.age >= m.life) { motes.RemoveAt(i); continue; }
                m.p += m.v * dt; m.v.x += Mathf.Sin(t * 3 + i) * 6 * k * dt; m.v *= 1 - 0.4f * dt;
                float u = m.age / m.life, a = (1 - u) * (u < 0.15f ? u / 0.15f : 1) * alpha;
                Fill(new Rect(m.p.x - m.size / 2, m.p.y - m.size / 2, m.size, m.size), new Color(0.78f, 0.6f, 1f, 0.85f * a));
            }
            GUI.color = old;
        }
        /// a loading over everything: steps one after another (a frame between them, so the bar is drawn), the bar
        /// running after them; the screen stays until the bar is full, then fades
        IEnumerator loadWork;        // (a step may hand over work to be cut into frames)
        void RunLoading(string label, params System.Action[] steps) { if (!loadBusy) StartCoroutine(LoadingCo(label, steps)); }
        IEnumerator LoadingCo(string label, System.Action[] steps)
        {
            // Portal travel covers loading with white. There is no progress bar to animate.
            bool whiteTransition = portalTransit;
            ResetStick(); lastLeftTapT = -9;
            loadBusy = true; loadLabel = label; loadShown = 0; loadTarget = 0.06f; loadFade = 1; motes.Clear();
            yield return null; yield return null;            // (the dark and the bar are on the screen before the work begins)
            // under the dark nothing of the world is drawn: every frame of the loading is only the bar (the world being
            // built behind it was drawn each frame, a third of a second a frame)
            if (ascii != null) ascii.SetEnabled(false);
            var sw = new System.Text.StringBuilder("Загрузка «" + label + "»:");
            float tAll = Time.realtimeSinceStartup;
            for (int i = 0; i < steps.Length; i++)
            {
                loadTarget = Mathf.Max(loadTarget, (i + 0.25f) / steps.Length);
                float t0 = Time.realtimeSinceStartup;
                IEnumerator work = null;
                try { steps[i](); work = loadWork; } catch (System.Exception e) { Debug.LogException(e); }
                loadWork = null;
                if (work != null)
                {   // a step cut into frames: the bar keeps moving through it
                    var frm = Slicer.Frames(work);
                    while (true)
                    {
                        bool more;
                        try { more = frm.MoveNext(); } catch (System.Exception e) { Debug.LogException(e); more = false; }
                        if (!more) break;
                        loadTarget = Mathf.Min((i + 0.95f) / steps.Length, loadTarget + 0.004f);
                        yield return null;
                    }
                }
                sw.Append(" шаг ").Append(i + 1).Append(" ").Append(((Time.realtimeSinceStartup - t0) * 1000).ToString("0")).Append(" мс;");
                loadTarget = (i + 1f) / steps.Length;
                yield return null;
            }
            int fr = 0; float tw = Time.realtimeSinceStartup;
            while (!whiteTransition && loadShown < 0.999f && !Cine) { fr++; yield return null; }
            sw.Append(" полоса догоняла ").Append(fr).Append(" кадров, ").Append(fr > 0 ? ((Time.realtimeSinceStartup - tw) * 1000 / fr).ToString("0") : "0").Append(" мс на кадр; всего ").Append(((Time.realtimeSinceStartup - tAll) * 1000).ToString("0")).Append(" мс");
            Debug.Log(sw.ToString());
            if (ascii != null) ascii.SetEnabled(true);
            yield return null;
            float f0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - f0 < 0.35f) { loadFade = 1 - (Time.realtimeSinceStartup - f0) / 0.35f; yield return null; }
            loadFade = 0; loadBusy = false;
        }
        void LoadingOverlayGUI(float W, float H)
        {
            if (Event.current.type == EventType.Repaint) LoadStep(Time.unscaledDeltaTime);
            Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.01f, 0.02f, loadFade));
            SmokeLayerDraw();
            LoadBar(W, H, loadLabel, loadShown, loadFade);
        }
    }
}
