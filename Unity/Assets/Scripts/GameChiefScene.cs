using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        // Q-001 only. The existing director still owns choices, skip, saves and completion.
        Foe lastChief;
        Running chiefScene;
        AudioSource chiefAudio;
        AudioClip wilhelm, brass;
        bool playedSting;
        const float TopShot = 2.7f, StingTime = 3.28f, SkullShot = 4.02f;

        void PrepareChiefAudio()
        {
            elder = Resources.Load<AudioClip>("BossScene/Yorick");
            portalSound = Resources.Load<AudioClip>("BossScene/Portal");
            wilhelm = Resources.Load<AudioClip>("BossScene/Wilhelm");
            brass = Resources.Load<AudioClip>("BossScene/Sting");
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
            portalBeam = lastChief.L.PortalBeam(lastChief.p);
            ResetStick();
            ResetCommands();
            StopAim();
            chiefScene = sDir;
            chiefScene.tier = 3;
            playedSting = false;
            if (chiefAudio && wilhelm && lastChief.deadT < 1f)
                chiefAudio.PlayOneShot(wilhelm, .9f);
        }

        void StopChiefScene()
        {
            if (chiefAudio) chiefAudio.Stop();
            if (runningToEye)
            {
                if (hideCorpse && lastChief != null && lastChief.ch.go) lastChief.ch.go.SetActive(true);
                if (hadWeapon && hero.weapon) hero.weapon.gameObject.SetActive(true);
                if (hadLeft && hero.weaponL) hero.weaponL.gameObject.SetActive(true);
                if (hadShield && hero.shield) hero.shield.gameObject.SetActive(true);
                hero.go.transform.SetPositionAndRotation(pos, originalHeading);
                player.ResetSim();
                player.heading = originalHeading.eulerAngles.y * Mathf.Deg2Rad;
                runningToEye = false;
            }
            if (portalBeam) Destroy(portalBeam);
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
                // Keep the gameplay sightline while following the fall.
                float fall = Mathf.SmoothStep(0, 1, (f.deadT - .3f) / 1.8f);
                Vector3 target = center + up * Mathf.Lerp(.85f, .1f, fall);
                Vector3 offset = (cam.position - target).normalized;
                cam.position = target + offset * 3.65f;
                cam.LookAt(target);
                sceneCam.fieldOfView = 42;
                return;
            }
            // Near vertical, with the head-foot axis on a gentle diagonal.
            var screenUp = Quaternion.AngleAxis(70, up) * facing;
            float height = Mathf.Max(4.55f, 4.2f / Mathf.Max(.55f, sceneCam.aspect));
            cam.position = center + up * height - screenUp * .17f;
            cam.rotation = Quaternion.LookRotation(center - cam.position, screenUp);
            sceneCam.fieldOfView = 42 - 3 * Mathf.Clamp01((time - TopShot) / 1.3f);
        }
        const float SpeechDuration = 4f, RunDuration = 82f / 30f, MeadowDuration = 4.3f;
        AudioClip elder, portalSound;
        bool portalTransit, portalSkipped, runningToEye, meadowShot;
        float meadowTime;
        GameObject stagedHead, portalBeam, sideKey;
        Vector3 stone, eye;
        Foe walker;
        Vector3 walkerStart;
        Quaternion walkerRotation;
        bool hideCorpse;
        bool hadWeapon, hadShield, hadLeft, originalGlyphs;
        float oldNear, oldFar, oldExposure, oldBoost, oldFov;
        Quaternion originalHeading;
        bool PortalActive => chiefScene != null || portalTransit || meadowShot;
        bool PortalSpeaking => chiefScene != null && chiefScene.ix == 1 && !runningToEye;
        float RunFrame => (chiefScene.lineT - SpeechDuration) * 30;
        static readonly float[] JawBeats = { .08f, .245f, .44f, .645f, .90f, 1.08f, 1.29f, 1.56f, 1.76f, 2f, 2.17f, 2.38f, 2.57f, 2.95f, 3.14f, 3.40f, 3.57f, 3.75f };

        void PoseYorick()
        {
            float t = chiefScene.lineT, open = 0;
            foreach (float start in JawBeats)
            {
                float u = (t - start) / .167f;
                if (u >= 0 && u < 1)
                    open = Mathf.Max(open, Mathf.Sin(Mathf.PI * u) * (.65f + .35f * Mathf.Cos(start * 14)));
            }
            skullJaw.localRotation = Quaternion.Euler(1 + 17 * open, 0, 0);
            skullHead.localRotation = Quaternion.Euler(0, 90, 0);
            skullCam.aspect = (float)Screen.width / Screen.height;
            skullCam.transform.LookAt(SKULL_AT + Vector3.down * .05f);
            skullCam.fieldOfView = Mathf.SmoothStep(44, 40, t / 3.6f);
            skullAscii.surfaceGlyphs = false;
            skullAscii.SetSize(Screen.width, Screen.height, Mathf.Max(4, Screen.height / 120f));
        }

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
                if (walker != null)
                {
                    Vector3 q = pos + Vector3.right * 12 + Vector3.back * (4.9f - 1.08f * meadowTime);
                    var p = walker.L.OnGround(q.x, q.z);
                    walker.act.Locomotion(dt, Vector2.up, .8f, null, new Vector2(p.x, p.z), null);
                    walker.ch.go.transform.SetPositionAndRotation(p, Quaternion.identity);
                    walker.act.Animate(tNow, dt);
                    walker.bones?.Follow();
                }
            }
            else
            {
                if (sDir != chiefScene || lastChief.L != loc) { CancelPortal(); return; }
                DeadPose(lastChief, dt);
                if (!playedSting && chiefScene.lineT + dt >= StingTime)
                {
                    playedSting = true;
                    if (brass) chiefAudio.PlayOneShot(brass, .69f);
                }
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
            runningToEye = true;
            hideCorpse = HideProp(lastChief.ch.go.transform);
            if (portalSound) chiefAudio.PlayOneShot(portalSound);
            // Stage the portrait at the fight. Never move the quest pickup or save the staged hero position.
            stone = lastChief.p + Vector3.right * .85f;
            stone = lastChief.L.OnGround(stone.x, stone.z);
            if (portalBeam) portalBeam.transform.position = stone - Vector3.right * .5f;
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
            hadWeapon = HideProp(hero.weapon);
            hadShield = HideProp(hero.shield);
            hadLeft = HideProp(hero.weaponL);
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
            if (walker == null) return;
            walkerStart = walker.ch.go.transform.position;
            walkerRotation = walker.ch.go.transform.rotation;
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
            if (walker != null && walker.ch.go)
                walker.ch.go.transform.SetPositionAndRotation(walkerStart, walkerRotation);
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
            float flash = meadowShot ? 1 - Mathf.Clamp01(meadowTime / .83f) :
                runningToEye ? Mathf.InverseLerp(63, 79, RunFrame) : 0;
            if (flash > 0) Fill(screen, new Color(1, 1, 1, flash));
            if (Button(new Rect(safe.xMax - 146 * k, safe.y + 10 * k, 136 * k, 28 * k), "ПРОПУСТИТЬ", false, sSmallBtn()))
                SkipPortal();
        }

        void PortalCamera()
        {
            if (loadBusy || portalTransit || !sceneCam) return;
            if (meadowShot)
            {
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
        void EyeCamera()
        {
            float i = RunFrame;
            var U = Vector3.up;
            var R = Vector3.back;
            var F = Vector3.right;
            Transform B(string name) => hero.human.Bone(name);
            float S(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
            var wrist = B("wrist.R");
            float run = Mathf.Clamp01(i / 39f);
            float crouch = S(33, 54, i), strike = S(55, 64, i);
            var atHero = stone - F * (.86f + 5.25f * (1 - run)) - R * .15f;
            hero.go.transform.SetPositionAndRotation(atHero, Quaternion.Euler(0, 90, 0));
            Vector3 cam, aim;
            float lens;
            if (crouch > 0)
            {
                var root = B("root"); root.position -= U * (.43f * crouch);
                var spine = B("spine05") ?? B("spine03");
                spine.rotation = Quaternion.AngleAxis(47 * crouch + 24 * strike, R) * spine.rotation;
                foreach (string side in PortalLegs)
                {
                    var ankle = B("foot." + side); var target = atHero + U * .11f + (side == "R" ? R * .2f - F * .4f : -R * .21f + F * .38f);
                    PortalLimb(B("upperleg01." + side), B("lowerleg01." + side), ankle, target, F + (side == "R" ? R : -R) * .4f, crouch);
                }
                var arm = B("upperarm01.R"); var fore = B("lowerarm01.R");
                var dest = Vector3.Lerp(arm.position + R * .19f - F * .12f + U * .16f, eye + U * .043f - F * .023f, strike);
                PortalLimb(arm, fore, wrist, dest, R * .8f - F + U * .3f, crouch);
                var dir = (wrist.position - fore.position).normalized;
                if (hero.weapon) wrist.rotation = Quaternion.FromToRotation(hero.weapon.position - wrist.position, Vector3.Lerp(dir, (eye - wrist.position).normalized, strike)) * wrist.rotation;

            }
            if (i < 44)
            {
                var at = Vector3.Lerp(atHero, stone, Mathf.Lerp(.29f, .5f, run));
                aim = at + U * (.86f - .23f * crouch); cam = aim + R * Mathf.Lerp(5.1f, 2.98f, run) + U * .36f + F * .38f; lens = 45;
            }
            else if (i < 51)
            {
                cam = eye + R * 1.04f - F * .35f + U * .17f; aim = eye + U * .125f - F * .14f; lens = 37;
            }
            else if (i >= 59)
            {
                if (stagedHead) stagedHead.SetActive(true);
                float a = i < 63 ? 0 : 1 - S(63, 82, i);
                cam = eye + R * 1.04f - F * .48f + U * .235f + U * .046f * Mathf.Sin(i * 2.7f) * a;
                aim = eye + U * .066f - F * .045f + a * (U * .042f * Mathf.Cos(i * 2.7f) + R * .075f * Mathf.Sin(i * 1.8f)); lens = 35;
            }
            else
            {
                if (stagedHead) stagedHead.SetActive(false); cam = eye - F * .015f; aim = Vector3.Lerp(B("head").position, wrist.position, S(54, 61, i) * .88f); lens = 71;

            }

            sceneCam.transform.position = cam;
            sceneCam.transform.LookAt(aim);
            sceneCam.fieldOfView = lens;
            sceneCam.nearClipPlane = i >= 44 ? .045f : .08f;
            if (i >= 63) sceneCam.transform.Rotate(0, 0, Mathf.Sin(i * 1.8f) * 6 * (1 - S(63, 82, i)));
            heroLight.transform.position = atHero + U * 1.8f + R * .5f;
            ascii.exposure = i < 44 ? 1.04f : 1.95f;
        }
        static readonly string[] PortalLegs = { "R", "L" };
    }
}
