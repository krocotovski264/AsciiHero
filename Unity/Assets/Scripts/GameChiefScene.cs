using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        // Q-001 only. The existing director still owns choices, skip, saves and completion.
        Foe lastChief;
        Running chiefScene;
        AudioSource chiefAudio;
        AudioClip wilhelm;
        const float TopShot = 2.7f, SkullShot = 4.02f;

        void PrepareChiefAudio()
        {
            elder = Resources.Load<AudioClip>("BossScene/Yorick");
            portalSound = Resources.Load<AudioClip>("BossScene/Portal");
            wilhelm = Resources.Load<AudioClip>("BossScene/Wilhelm");
            if (!chiefAudio)
            {
                chiefAudio = gameObject.AddComponent<AudioSource>();
                chiefAudio.playOnAwake = false;
                chiefAudio.spatialBlend = 0;
            }
        }

        void BeginChiefScene()
        {
            if (sDir.s.id != "boss_dead" || lastChief == null || lastChief.L != loc ||
                !lastChief.ch.go || LanGuestOnly || Cine) return;
            portalSkipped = false;
            oldNear = sceneCam.nearClipPlane;
            oldFar = sceneCam.farClipPlane;
            oldFov = sceneCam.fieldOfView;
            oldBoost = ascii.actorBoost;
            oldExposure = ascii.exposure;
            originalGlyphs = ascii.surfaceGlyphs;
            originalHeading = hero.go.transform.rotation;
            ResetStick();
            ResetCommands();
            StopAim();
            chiefScene = sDir;
            LightCave();
            PortalDetail(1);
            chiefScene.tier = 3;
            if (chiefAudio && wilhelm && lastChief.deadT < 1f)
                chiefAudio.PlayOneShot(wilhelm, .9f);
        }

        void StopChiefScene()
        {
            if (chiefAudio) chiefAudio.Stop();
            HideOrder();
            ClearCave();
            PortalDetail(0);
            if (runningToEye)
            {
                if (hideCorpse && lastChief != null && lastChief.ch.go) lastChief.ch.go.SetActive(true);
                hero.go.transform.SetPositionAndRotation(pos, originalHeading);
                player.ResetSim();
                player.heading = originalHeading.eulerAngles.y * Mathf.Deg2Rad;
                runningToEye = false;
            }
            if (sideKey) Destroy(sideKey);
            if (stagedHead) Destroy(stagedHead);
            RestoreView();
            chiefScene = null;
            lastChief = null;
        }

        // Keep the original gear under the foe for cleanup. Pose it in world space
        // after animation, so even a skipped death ends with the props on the floor.
        static void LayDownGear(Foe f)
        {
            if (f.id != AwakeningBoss || f.deadT < .65f) return;
            var root = f.ch.go.transform;
            var spine = f.ch.human.Bone("pelvis");
            Vector3 center = spine ? spine.position : f.p;
            center.y = f.p.y;
            var right = Vector3.ProjectOnPlane(root.right, Vector3.up).normalized;
            var forward = Vector3.Cross(right, Vector3.up);
            float blend = Mathf.SmoothStep(0, 1, (f.deadT - .65f) / .46f);
            void Place(Transform item, Vector3 goal, Quaternion rotation)
            {
                if (!item) return;
                item.SetPositionAndRotation(Vector3.Lerp(item.position, goal, blend),
                    Quaternion.Slerp(item.rotation, rotation, blend));
            }
            Place(f.ch.shield, center - right * .81f + forward * .07f + Vector3.up * .085f,
                Quaternion.LookRotation(Vector3.up, Quaternion.AngleAxis(-22, Vector3.up) * forward));
            Place(f.ch.weapon, center + right * .81f - forward * .31f + Vector3.up * .05f,
                Quaternion.LookRotation(Vector3.up, Quaternion.AngleAxis(12, Vector3.up) * forward));
        }

        void ChiefCamera()
        {
            if (chiefScene == null) return;
            if (chiefScene != sDir || !world || lastChief == null || lastChief.L != loc || !lastChief.ch.go)
            { StopChiefScene(); return; }
            if (!sceneCam || inMenu || invOpen) return;
            var f = lastChief;
            float time = chiefScene.ix == 0 ? chiefScene.lineT : SkullShot + chiefScene.lineT;
            var cam = sceneCam.transform;
            Vector3 up = Vector3.up;
            var pelvis = f.ch.human.Bone("pelvis");
            Vector3 center = pelvis ? pelvis.position : f.p;
            center.y = f.p.y + .14f;
            var facing = Vector3.ProjectOnPlane(f.ch.go.transform.forward, up).normalized;
            if (time < TopShot)
            {
                // Track the fall from the side of the actual attack, then cut overhead.
                float ease = Mathf.SmoothStep(0, 1, time / 2.5f);
                var axis = Vector3.ProjectOnPlane(f.p - pos, up).normalized;
                if (axis.sqrMagnitude < .01f) axis = Vector3.right;
                var side = Vector3.Cross(up, axis);
                var focus = Vector3.Lerp(pos, f.p, .61f) + up * Mathf.Lerp(.91f, .38f, ease);
                cam.position = focus + axis * (-.72f + .94f * ease) + up * (1.04f + 1.83f * ease)
                    + side * (3.39f - .71f * ease);
                cam.LookAt(focus);
                sceneCam.fieldOfView = 41;
                return;
            }
            // Near vertical, with the head-foot axis on a gentle diagonal.
            var screenUp = Quaternion.AngleAxis(70, up) * facing;
            float height = Mathf.Max(4.55f, 4.2f / Mathf.Max(.55f, sceneCam.aspect));
            cam.position = center + up * height - screenUp * .17f;
            cam.rotation = Quaternion.LookRotation(center - cam.position, screenUp);
            sceneCam.fieldOfView = 42 - 3 * Mathf.Clamp01((time - TopShot) / 1.3f);
        }
        const float SpeechDuration = 4.8f, RunDuration = 82f / 30f, MeadowDuration = 4.3f;
        AudioClip elder, portalSound;
        bool portalTransit, portalSkipped, runningToEye, meadowShot;
        float meadowTime;
        GameObject stagedHead, sideKey;
        Vector3 stone, eye;
        Foe walker;
        bool hideCorpse;
        bool originalGlyphs;
        float oldNear, oldFar, oldExposure, oldBoost, oldFov;
        Quaternion originalHeading;
        bool PortalActive => chiefScene != null || portalTransit || meadowShot;
        bool PortalSpeaking => chiefScene != null && chiefScene.ix == 1 && !runningToEye;
        float RunFrame => (chiefScene.lineT - SpeechDuration) * 30;
        void TickPortal(float dt)
        {
            if (!world || !story || hp <= 0 || LanGuestOnly) { CancelPortal(); return; }
            if (portalTransit)
            {
                // A failed area load leaves the travel flags valid for the normal retry path.
                portalTransit = false;
                return;
            }
            if (meadowShot)
            {
                meadowTime += dt;
                if (meadowTime >= MeadowDuration) { EndMeadowShot(); return; }
                WalkMeadow(dt);
            }
            else
            {
                if (sDir != chiefScene || lastChief.L != loc) { CancelPortal(); return; }
                DeadPose(lastChief, dt);
                UpdateDirector(dt);
                if (chiefScene == null) return;
                if (PortalSpeaking && chiefScene.lineT >= SpeechDuration) StartEyeRun();
            }
            StoryLight(false);
            loc.Update(tNow);
            bool run = runningToEye && RunFrame < 37;
            player.Locomotion(dt, run ? (Vector2?)Vector2.right : null, run ? 2 : 0, null, new Vector2(pos.x, pos.z), null);
            if (player.driver == null) player.Animate(tNow, dt);
            sfx?.Update(dt);
        }

        void StartEyeRun()
        {
            HideOrder();
            runningToEye = true;
            hideCorpse = HideProp(lastChief.ch.go.transform);
            if (portalSound) chiefAudio.PlayOneShot(portalSound);
            // Stage the portrait at the fight. Never move the quest pickup or save the staged hero position.
            stone = lastChief.p + Vector3.right * .85f;
            stone = lastChief.L.OnGround(stone.x, stone.z);
            if (skullHead)
            {
                stagedHead = Instantiate(skullHead.gameObject);
                stagedHead.SetActive(true);
                stagedHead.transform.localScale *= 1.32f;
                stagedHead.transform.SetPositionAndRotation(stone + Vector3.up * .17f, Quaternion.Euler(0, -90, 0));
                var jaw = stagedHead.transform.Find("Jaw");
                if (jaw) jaw.localRotation = Quaternion.identity;
                var gem = stagedHead.transform.Find("Waystone");
                eye = gem ? gem.position : stagedHead.transform.position;
            }
            else eye = stone + Vector3.up * .19f;
            sideKey = new GameObject("Portal key");
            var light = sideKey.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 6;
            light.intensity = 1.35f;
            sideKey.transform.position = stone + new Vector3(-1.25f, 1.65f, -1.25f);
            player.ResetSim();
            player.heading = Mathf.PI * .5f;
        }

        static bool HideProp(Transform prop)
        {
            if (!prop || !prop.gameObject.activeSelf) return false;
            prop.gameObject.SetActive(false);
            return true;
        }

        void GiveYorick()
        {
            if (!inventory.Contains("Череп Ёрика")) inventory.Add("Череп Ёрика");
            sHasSkull = true;
            if (skullGo) skullGo.SetActive(false);
        }

        void FinishPortal()
        {
            StopChiefScene();
            GiveYorick();
            sDone.Add("skull");
            sFlags.Add(YorickTravelPending);
            sFlags.Add("q001_activate");
            passCd = 0;
            AutoSave(true);
            portalTransit = true;
            TravelWithYorick();
        }

        void StartMeadowShot(StoryLocation meadow)
        {
            portalTransit = false;
            if (portalSkipped) return;
            meadowShot = true;
            meadowTime = 0;
            walker = foes.Find(f => f.L == meadow && f.id == "heavy_knight" && !f.Dead && !f.gone);
            PortalDetail(2);
            OpenMeadow(meadow);
        }

        void EndMeadowShot()
        {
            RestoreMeadow();
            Play("yorick_arrival");
        }

        void RestoreMeadow()
        {
            if (!meadowShot) return;
            meadowShot = false;
            CloseMeadow();
            PortalDetail(0);
            walker = null;
            RestoreView();
        }

        void SkipPortal()
        {
            if (meadowShot) EndMeadowShot();
            else if (chiefScene != null) { portalSkipped = true; SkipScene(); }
        }

        void CancelPortal()
        {
            if (chiefScene != null) StopChiefScene();
            RestoreMeadow();
            portalTransit = false;
            lastChief = null;
        }

        // 0 gameplay, 1 stone cave, 2 open meadow. Keep the existing skinned mesh and gear.
        static void PortalDetail(float mode) => Shader.SetGlobalFloat("_PortalDetail", mode);

        void RestoreView()
        {
            sceneCam.nearClipPlane = oldNear;
            sceneCam.farClipPlane = oldFar;
            sceneCam.fieldOfView = oldFov;
            ascii.surfaceGlyphs = originalGlyphs;
            ascii.actorBoost = oldBoost;
            ascii.exposure = oldExposure;
        }

        void PortalGui(float w, float h)
        {
            var screen = new Rect(0, 0, w, h);
            if (portalTransit || loadBusy) { Fill(screen, Color.white); return; }
            if (PortalSpeaking && skullAscii?.final != null)
                GUI.DrawTexture(screen, skullAscii.final, ScaleMode.StretchToFill, false);
            SmokeLayerDraw();
            if (PortalSpeaking) StoryGUI(w, h);
            float flash = meadowShot ? 1 - Mathf.Clamp01(meadowTime / .34f) :
                runningToEye ? Mathf.InverseLerp(62, 75, RunFrame) : 0;
            if (flash > 0) Fill(screen, new Color(1, 1, 1, flash));
            if (Button(new Rect(safe.xMax - 146 * k, safe.y + 10 * k, 136 * k, 28 * k), "ПРОПУСТИТЬ", false, sSmallBtn()))
                SkipPortal();
        }

        void PortalCamera()
        {
            if (loadBusy || portalTransit || !sceneCam) return;
            if (meadowShot)
            {
                UpdateSky();
                float u = Mathf.SmoothStep(0, 1, meadowTime / MeadowDuration);
                sceneCam.transform.position = pos + new Vector3(-2.85f + .7f * u, 1.84f, -.75f);
                sceneCam.transform.LookAt(pos + new Vector3(7.5f, 1.32f, -1.45f));
                sceneCam.fieldOfView = 39 - 5 * u;
                return;
            }
            if (runningToEye) EyeCamera();
            else if (!PortalSpeaking) ChiefCamera();
        }


        static void PortalLimb(Transform a, Transform b, Transform c, Vector3 dest, Vector3 pole, float k)
        {
            if (!a || !b || !c) return;
            var delta = dest - a.position; var axis = delta.normalized;
            float l = (b.position - a.position).magnitude, m = (c.position - b.position).magnitude;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(l - m) + .001f, l + m - .002f);
            float x = (l * l - m * m + d * d) / (2 * d);
            var mid = axis * x + Vector3.ProjectOnPlane(pole, axis).normalized * Mathf.Sqrt(Mathf.Max(0, l * l - x * x));
            var end = a.position + axis * d;
            a.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(b.position - a.position, mid), k) * a.rotation;
            b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(c.position - b.position, end - b.position), k) * b.rotation;
        }

        // Choreography is specified in frames of the 30 Hz animatic, evaluated at game time.
        static readonly string[] PortalLegs = { "R", "L" };
    }
}
