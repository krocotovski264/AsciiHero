// The campaign floor plans and passages come from Resources/Maps/campaign.json.
// A place the hero leaves is switched off, preserving its people, corpses and opened chests.
//   * scenes come in four tiers (see the design doc «Диалоги в движении»): T0 a line over a head, T1 subtitles while
//     the hero walks on, T2 the same but at a walk, T3 a full scene - black bars, the hero is not his own, it can be skipped.
//   * the rat-men: a man's body with fur, a rat's head (3moji, CC BY-SA 4.0) and a tail; they wander, look about, see
//     only what is in front of them and not through walls, come at the hero they saw, strike, now and then leap back.
//     Their chief is a fifth taller and fights with his head: he reads the hero's guard, parries and answers at once,
//     side-steps a blow, circles, strikes in combinations, and gets reckless when badly hurt.
using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        // ================= the places =================
        bool story; StoryCampaign storyCampaign; readonly List<StoryLocation> sLocs = new List<StoryLocation>();
        readonly HashSet<string> sFlags = new HashSet<string>(), sDone = new HashSet<string>();
        readonly HashSet<string> savedDeadFoes = new HashSet<string>(), savedOpenChests = new HashSet<string>();
        float passCd; string sBiome; bool sHasSkull;
        const string YorickTravelPending = "yorick_travel_pending";
        static readonly Vector3 STORY_AT = new Vector3(0, 0, 4000);

        StoryLocation SLoc(string region) { foreach (var l in sLocs) if (l.region == region) return l; return null; }

        void PrepareStory()
        {
            PrepareChiefAudio();
            if (storyCampaign != null) return;
            worldBuilt = true;
            if (worldLightsRoot == null) SetupWorldLights();
            var campaign = StoryCampaign.Load();
            LoadScenes();
            LoadQuests();
            storyCampaign = campaign;
        }

        string InitialStoryRegion => storyCampaign.areas[0].id;
        StoryLocation sMain => SLoc(InitialStoryRegion);
        static Vector3 StoryAreaOrigin(int index) => STORY_AT + Vector3.right * (500 * index);

        System.Collections.IEnumerator BuildStoryLocationCo(string region)
        {
            if (SLoc(region) != null) yield break;
            int index = storyCampaign.areas.FindIndex(candidate => candidate.id == region);
            if (index < 0) throw new System.InvalidOperationException("Не найдена локация: " + region);
            var area = storyCampaign.areas[index];
            var at = StoryAreaOrigin(index);
            var built = new StoryLocation[1];
            bool complete = false;
            try
            {
                if (area.kind == "inn")
                    built[0] = StoryLocation.BuildInn(mats, area.map, area.id, storyCampaign.passages, at, 20 + index);
                else
                {
                    yield return StoryLocation.BuildCo(built, mats, area.map, area.id, null,
                        true, storyCampaign.passages, at, 11 + index, area.kind == "out");
                    built[0].spawn = built[0].ToWorld(area.spawn) - built[0].origin;
                }
                var l = built[0];
                l.title = area.title;
                string kind = area.kind;
                if (kind == "out") { l.ambSky = Mats.Hex(0x8fa4d8) * 0.55f; l.ambEq = Mats.Hex(0x4a5a58) * 0.55f; l.ambGround = Mats.Hex(0x1a2414) * 0.55f; l.moonK = 1; l.heroLightK = 1.6f; l.exposure = 1.3f; }
                else { l.ambSky = Mats.Hex(0x40506a) * 0.16f; l.ambEq = Mats.Hex(0x303840) * 0.14f; l.ambGround = Mats.Hex(0x181410) * 0.12f; l.moonK = 0; l.heroLightK = 1.05f; l.exposure = 1.3f; }
                if (kind == "inn" || (kind == "interior" && l.map?.ratMaze == null)) { l.ambSky = Mats.Hex(0x50465a) * 0.45f; l.ambEq = Mats.Hex(0x342b32) * 0.45f; l.ambGround = Mats.Hex(0x18100a) * 0.45f; l.heroLightK = 1f; }
                yield return null;
                l.CaptureMapLayout();
                GlyphLayer.Build(l.root);
                l.map?.ratMaze?.PrepareHunters(mats);
                if(l.map?.ratMaze!=null) yield return StageCrypt(l.map.ratMaze);
                if(region==GalleryId) yield return StageGallery(l);
                CollectGlows(l.root);
                l.addRipple = (x, z, strength) => AddRipple(x + l.origin.x, z + l.origin.z, strength);
                l.onDrip = (x, z) => Sound("drip", 0.5f, new Vector3(x + l.origin.x, 0, z + l.origin.z));

                foreach (var entity in area.map.ents)
                    if (entity.type == "hero") l.spawn = l.ToWorld(entity.p) - l.origin;
                yield return SpawnStoryThings(l, area, 5 + index);
                if(armorTest==null && lan==null)
                    for(int i=0;i<l.piles.Count;i++)
                        for(int j=0;j<l.piles[i].items.Length;j++)
                            if(takenArmour.Contains(ArmourKey(l,i,j))) l.piles[i].RemoveTaken(j);
                l.SetActive(false);
                sLocs.Add(l);
                complete = true;
            }
            finally
            {
                if (!complete && built[0] != null) DiscardStoryLocation(built[0]);
            }
        }

        void DiscardStoryLocation(StoryLocation location)
        {
            foes.RemoveAll(foe => foe.L == location);
            folk.RemoveAll(person => person.L == location);
            chests.RemoveAll(chest => chest.L == location);
            if (skullL == location) { skullL = null; skullGo = null; }
            if (location.root == null) return;
            var root = location.root.transform;
            glows.RemoveAll(glow => glow.t == null || glow.t.IsChildOf(root));
            location.SetActive(false);
            if(location.region==RatMaze.Id) GlyphLayer.ReleaseBurrow(location.root,location.raidDecor);
            Destroy(location.root);
        }

        void WithStoryLocation(string region, System.Action<StoryLocation> enter)
        {
            var current = SLoc(region);
            if (current != null) { enter(current); return; }
            RunLoading("Загрузка локации", () => loadWork = BuildStoryLocationCo(region), () =>
            {
                var loaded = SLoc(region);
                if (loaded == null) ShowToast("Не удалось загрузить локацию");
                else enter(loaded);
            });
        }

        string SavedStoryRegion(SaveData save, out Vector2? movedPoint, out bool relocated)
        {
            movedPoint = null;
            relocated = false;
            if (string.IsNullOrEmpty(save.loc) || !save.loc.StartsWith("story:")) return InitialStoryRegion;
            string region = save.loc.Substring(6);
            int index = storyCampaign.areas.FindIndex(candidate => candidate.id == region);
            if (index < 0)
            {
                relocated = true;
                switch (region)
                {
                    case "out0": return "meadow_2";
                    case "inn0": return "dragon_inn";
                    default: return InitialStoryRegion;
                }
            }
            if (save.storyLayout != 0) return region;

            var origin = StoryAreaOrigin(index);
            var point = new Vector2(origin.x - save.x, save.z - origin.z);
            if (region == "rat_cave")
            {
                if (save.skull) { relocated = true; return storyCampaign.yorickArrival; }
                movedPoint = point * 2f;
            }
            else if (region == "holupa" && point.x < 70f)
            {
                movedPoint = point;
                return "holupa_outskirts";
            }
            return region;
        }

        void StartStory()
        {
            if (LanStartStory()) return;
            if (sLast != null && sDone.Contains("wake")) { StoryGo(sLast, sLastPos, sLastHeading); return; }
            RunLoading("Загрузка пещеры", () =>
            {
                PrepareStory();
                loadWork = BuildStoryLocationCo(InitialStoryRegion);
            }, () =>
            {
                var firstLocation = storyCampaign != null ? SLoc(InitialStoryRegion) : null;
                if (firstLocation == null) { ShowToast("Не удалось загрузить пещеру"); return; }
                if (lanHost && lanWorld?.campaign != null)
                {
                    RestoreStoryState(lanWorld.campaign);
                    LanShareCampaign(lanWorld.campaign);
                }
                EnterStoryStart(firstLocation);
            });
        }

        void EnterStoryStart(StoryLocation location, bool newCharacter = true)
        {
            bool first = !sDone.Contains("wake");
            if (first && newCharacter) RestoreBody();
            StoryGo(location, location.SpawnW, Mathf.PI * 0.5f);
            if (first) BeginOpening();
        }

        StoryLocation sLast; Vector3 sLastPos; float sLastHeading; float visT;
        void ResetStory()
        {
            QuestClose();
            questTrack = null;
            if (story)
            {
                StoryHide();
                loc = null; world = false;
                if (worldLightsRoot != null) worldLightsRoot.SetActive(false);
                editorRoot.SetActive(true);
            }
            foreach (var l in sLocs) DiscardStoryLocation(l);
            sLocs.Clear(); sFlags.Clear(); sDone.Clear(); savedDeadFoes.Clear(); savedOpenChests.Clear();takenArmour.Clear();
            sHasSkull = false; sLast = null; sDir = null; queue.Clear(); barks.Clear();
            passCd = 0; grabT = 0; autoAfterScene = false; shownMeadowSign = null;
            knives.Clear();
            inventory.Remove("Череп Ёрика");
        }

        /// put the hero into one of the story's places (the others are switched off, as they are)
        void StoryGo(StoryLocation L, Vector3 at, float heading)
        {
            string previousRegion = LanRegion;
            QuestClose();
            LanFlushArea();
            EndFishing();
            ReleaseCampaignMount();
            if (armorTest == null) SaveCfg();
            story = true; world = true;
            if (tavern != null) { tavern.SetActive(false); bartenderChar.go.SetActive(false); }
            foreach (var l in outdoor) l.SetActive(false);
            foreach (var l in sLocs) l.SetActive(l == L);
            loc = L; sBiome = null;
            L.yardSound = Sound;
            worldLightsRoot.SetActive(true); editorRoot.SetActive(false);
            if (L.inn != null ? !L.WorldRect.Contains(new Vector2(at.x,at.z)) : !L.Walk(L.ToMap(at)))
                at = L.SpawnW;
            pos = L.OnGround(at.x, at.z); heroTrail = pos; player.heading = heading; player.ResetSim(); player.noLock = false;
            hero.go.transform.position = pos; hero.go.transform.rotation = Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0);
            camTgt = pos + Vector3.up * .6f;
            worldViewAngle = IdleViewAngle; sceneCam.fieldOfView = worldViewAngle; ascii.exposure = 1.3f; ascii.actorBoost = 1; Shader.SetGlobalFloat("_AsciiLod", ISO_LOD); Shader.SetGlobalFloat("_GlyphFarRef", GlyphFar);
            SetShadowDistance(26);
            StoryLight(true);
            L.focus = pos - L.origin; L.CullNow(); visT = 0;
            ShowToast(L.TitleAt(pos));
            ArmorTestRegionChanged(previousRegion, L);
            LanRegionChanged();
        }
        /// the light follows the ground under the hero: dark caves (his own glow), the night meadow, the warm inn
        // ---- the clock: the game starts in the evening of the first day of summer ----
        float gameClock = Sky.DAY_S * 0.585f;
        public int GameDay => Mathf.FloorToInt(gameClock / Sky.DAY_S);
        bool MeadowNight => skyS.tod >= 2; // The sky labels evening and night as phases 2 and 3.
        void StoryClock(float dt)
        {
            gameClock += dt;
            float d = gameClock / Sky.DAY_S, ph = d - Mathf.Floor(d);
            // morning to evening takes 16 of the day's 24 minutes: stretch the light part, squeeze the night
            float lightFrac = Sky.LIGHT_S / Sky.DAY_S;
            float keyPh = ph < lightFrac ? ph / lightFrac * 0.667f : 0.667f + (ph - lightFrac) / (1 - lightFrac) * 0.333f;
            skyS.SetClock(keyPh);
            skyS.season = (1 + GameDay / Sky.SEASON_DAYS) % 4;
        }
        /// the light follows the place: outside the sky (its clock, its season, its weather), the caves dark (the hero's
        /// own glow), the inns warm
        void StoryLight(bool force)
        {
            var L = loc as StoryLocation; if (L == null) return;
            StoryClock(Time.deltaTime);
            if (L.outdoor)
            {
                L.SetMeadowNight(MeadowNight);
                StoryWeather(Time.deltaTime, true);

                Color atn = skyS.ambTint * skyS.ambK;
                SetAmbient(L.ambSky * atn, L.ambEq * atn, L.ambGround * atn);
                if (moonLight != null) { moonLight.intensity = skyS.sunK * L.moonK; moonLight.enabled = moonLight.intensity > 0.01f; moonLight.color = skyS.sunCol; moonLight.transform.rotation = Quaternion.LookRotation(-skyS.sunDir); }
                heroLight.intensity = L.heroLightK * skyS.heroK; ascii.exposure = L.exposure * skyS.expK;
                sBiome = "out";
                return;
            }
            StoryWeather(Time.deltaTime, false);
            string b = L.inn != null ? "tavern" : "cave";
            if (!force && b == sBiome) return;
            sBiome = b;
            ascii.exposure = L.exposure;
            if (moonLight != null) moonLight.enabled = false;
            heroLight.intensity = 1.6f * L.heroLightK; SetAmbient(L.ambSky, L.ambEq, L.ambGround);
        }
        void StoryHide()
        {
            if (opening != null) CloseOpening(false);
            CancelPortal();
            QuestClose();
            EndFishing();
            ReleaseCampaignMount();
            Shader.SetGlobalFloat("_VisOn", 0);
            if (skyS != null) { skyS.clock = false; WeatherOff(); }
            foreach (var l in sLocs) l.SetActive(false);
            if (story && loc is StoryLocation) { sLast = (StoryLocation)loc; sLastPos = pos; sLastHeading = player != null ? player.heading : 0; }
            story = false; letter = 0; sDir = null;
        }

        /// through a hole or a door: the picture is retyped, the other place comes in behind it
        StoryLocation mountedLocation;
        StoryLocation.CampaignAnimal campaignMount;
        float mountedSpeed, mountedPace, mountedHeading, mountedLean, mountedYawRate;
        int mountedPivot;
        const float MountDuration = .82f, DismountDuration = .64f;
        float rideTransition;
        Vector3 rideGround, rideApproach;
        bool rideDismount;
        bool RideSettled => campaignMount == null || rideTransition <= 0;

        AttackDirection MountedAttackDirection()
        {
            var target = NearestEntity(AIM_R);
            if (!target.HasValue) return player.MountedCutSide > 0 ? AttackDirection.RightToLeft : AttackDirection.LeftToRight;
            var delta = target.Value - new Vector2(pos.x,pos.z);
            return Vector2.Dot(delta,new Vector2(Mathf.Cos(player.heading),-Mathf.Sin(player.heading))) >= 0
                ? AttackDirection.LeftToRight : AttackDirection.RightToLeft;
        }

        Vector2 MountedTravel(float dt, Vector2? direction, float magnitude)
        {
            if (rideTransition > 0)
            {
                rideTransition = Mathf.Max(0,rideTransition-dt);
                if (rideDismount && rideTransition <= 0)
                {
                    pos = rideGround;
                    ReleaseCampaignMount();
                }
                return Vector2.zero;
            }

            bool horse = campaignMount.model == "riding-horse";
            float effort = Mathf.Clamp(magnitude, 0, 2);
            float walk = horse ? 1.65f : 1.40f;
            float run = horse ? 6.8f : 4.25f;
            float target = direction.HasValue
                ? (effort <= 1 ? walk * effort : Mathf.Lerp(walk, run, effort - 1))
                : 0;
            float steer = 0;
            float yawTarget = 0;
            float yawAcceleration = horse ? 640f : 860f;
            float angle = 0;
            if (direction.HasValue)
            {
                var wanted = direction.Value;
                float heading = Mathf.Atan2(wanted.x, wanted.y) * Mathf.Rad2Deg;
                angle = Mathf.DeltaAngle(mountedHeading,heading);
                float absAngle = Mathf.Abs(angle);
                if (horse)
                {
                    if (absAngle >= 165f && mountedPivot != 0 && Mathf.Sign(angle) != mountedPivot)
                        angle += 360f*mountedPivot;
                    if (absAngle >= 72f) mountedPivot = angle < 0 ? -1 : 1;
                    else if (absAngle < 9f) mountedPivot = 0;
                }
                steer = Mathf.Clamp(angle/48f,-1,1);
                float maxYaw = horse ? Mathf.Lerp(155f,95f,Mathf.InverseLerp(1.4f,6.8f,mountedPace)) : 218f;
                if (mountedPivot != 0)
                {
                    // Plant the forefeet before turning through a large change of direction.
                    target = 0;
                    maxYaw = Mathf.Lerp(154f,35f,Mathf.InverseLerp(.25f,3.8f,mountedPace));
                }
                else target *= Mathf.Lerp(1f,.60f,Mathf.InverseLerp(18f,65f,absAngle));
                yawTarget = Mathf.Sign(angle)*Mathf.Min(maxYaw,Mathf.Sqrt(2*yawAcceleration*absAngle));
            }
            else mountedPivot = 0;

            float previousPace = mountedPace;
            float change = target > mountedPace ? 4.8f : mountedPivot != 0 ? 20f : 8f;
            mountedPace = Mathf.MoveTowards(mountedPace,target,dt*change);
            mountedYawRate = Mathf.MoveTowards(mountedYawRate,yawTarget,dt*yawAcceleration);
            float rotation = mountedYawRate*dt;
            if (direction.HasValue && Mathf.Sign(rotation) == Mathf.Sign(angle) && Mathf.Abs(rotation) >= Mathf.Abs(angle))
            {
                rotation = angle;
                mountedYawRate = 0;
            }
            mountedHeading = Mathf.Repeat(mountedHeading+rotation,360f);
            mountedLean = Mathf.Lerp(mountedLean,steer,1-Mathf.Exp(-dt*5.5f));
            player.heading = mountedHeading * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(player.heading), Mathf.Cos(player.heading)) * ((previousPace+mountedPace)*.5f*dt);
        }

        StoryLocation.CampaignAnimal NearbyCampaignMount()
        {
            if (!(loc is StoryLocation area) || !area.outdoor || hp <= 0 ||
                player == null || player.Attacking || player.Casting || player.Staggered || player.combatT > 0 || dashT < DASH_T) return null;
            return area.MountNear(pos);
        }

        void ToggleCampaignMount()
        {
            if (StoryLock() || HeroGrabbed || hp <= 0 || !RideSettled || (player != null && (player.Attacking || player.Casting || player.Staggered))) return;
            if (campaignMount != null)
            {
                var side = campaignMount.rig.root.right;
                float offset = campaignMount.radius + .68f;
                for (int i = 0; i < 2; i++)
                {
                    var q = pos + side * (i == 0 ? offset : -offset);
                    if (!mountedLocation.Walk(mountedLocation.ToMap(q)) || mountedLocation.DepthW(q) > .05f ||
                        !mountedLocation.SightW(pos, q)) continue;
                    var xy = new Vector2(q.x,q.z);
                    if ((mountedLocation.CollideNoClampW(xy,.27f)-xy).sqrMagnitude > .003f) continue;
                    rideGround = mountedLocation.OnGround(q.x,q.z);
                    rideDismount = true;
                    rideTransition = DismountDuration;
                    mountedSpeed = mountedPace = mountedYawRate = mountedLean = 0;
                    mountedPivot = 0;
                    return;
                }
                ShowToast("Рядом нет места, чтобы спешиться");
                return;
            }
            var mount = NearbyCampaignMount();
            if (mount == null) return;
            mountedLocation = (StoryLocation)loc; campaignMount = mount; mount.ridden = true;
            mountedSpeed = mountedPace = mountedLean = mountedYawRate = 0;
            mountedPivot = 0;
            rideApproach = pos;
            rideTransition = MountDuration;
            rideDismount = false;
            pos = mount.rig.root.position;
            mountedHeading = mount.rig.root.eulerAngles.y;
            player.heading = mountedHeading * Mathf.Deg2Rad;
            player.PokeIdle();
            player.ResetSim();
            player.Mounted = true;
        }

        void ReleaseCampaignMount()
        {
            if (campaignMount == null) return;
            mountedLocation.ReleaseMount(campaignMount);
            campaignMount = null; mountedLocation = null;
            mountedSpeed = mountedPace = mountedLean = mountedYawRate = rideTransition = 0;
            mountedPivot = 0;
            rideDismount = false;
            if (player != null)
            {
                player.Mounted = false;
                player.ResetSim();
            }
        }

        void PoseCampaignRider()
        {
            if (campaignMount == null || !world || hero == null) return;
            var animal = campaignMount.rig.root;
            bool horse = campaignMount.model == "riding-horse";
            var rig = campaignMount.rig;
            float phase = campaignMount.phase;
            float moving = Mathf.InverseLerp(.2f,2.4f,mountedSpeed);
            float gallop = Mathf.InverseLerp(3,6,mountedSpeed);
            float stride = Mathf.Sin(phase);
            var seat = rig.CampaignRidePoint(new Vector3(0, horse ? 1.28f : .91f, horse ? -.09f : -.15f));
            var h = hero.human;
            var pelvis = h.Bone("root");
            if (pelvis == null) return;

            float seated = 1f, transfer = 0f;
            Vector3 ground = rideDismount ? rideGround : rideApproach;
            if (rideTransition > 0)
            {
                float phaseT = 1 - Mathf.Clamp01(rideTransition/(rideDismount ? DismountDuration : MountDuration));
                seated = rideDismount ? 1-Mathf.SmoothStep(0,1,phaseT) : Mathf.SmoothStep(0,1,phaseT);
                transfer = Mathf.Sin(phaseT*Mathf.PI);
            }
            float side = Vector3.Dot(ground-animal.position,animal.right) < 0 ? -1f : 1f;
            float breath = Mathf.Sin(tNow*2.35f);
            float shift = Mathf.Sin(tNow*.86f);
            seat += animal.forward*(stride*.026f*moving + .025f*gallop) +
                animal.right*(Mathf.Sin(phase*.5f)*moving*.019f - mountedLean*.045f);
            hero.go.transform.rotation = animal.rotation;
            var pelvisOnGround = pelvis.position + ground - hero.go.transform.position;
            var seatTarget = Vector3.Lerp(pelvisOnGround,seat,seated) + Vector3.up*(.16f*transfer);
            hero.go.transform.position += seatTarget-pelvis.position;

            float attack = player.RidingArmFreedom;
            void TurnBone(string bone, Vector3 axis, float degrees)
            {
                var b = h.Bone(bone);
                if (b != null) b.rotation = Quaternion.AngleAxis(degrees,axis)*b.rotation;
            }
            float roll = -mountedLean * 8f + stride*moving*2.7f;
            float pitch = gallop*18f + moving*4f + stride*moving*4.8f + breath*(1-moving)*1.8f + transfer*18f;
            TurnBone("root",animal.right,pitch*.34f);
            TurnBone("spine03",animal.right,pitch*.57f);
            TurnBone("spine03",animal.forward,roll*.7f*(1-attack*.62f)+side*transfer*11f);
            TurnBone("neck01",animal.right,-pitch*.32f);
            TurnBone("head",Vector3.up,(shift*(1-moving)*9f + mountedLean*16f)*(1-attack*.75f));
            for (int i = 0; i < 2; i++)
            {
                string leg = i == 0 ? "L" : "R";
                if (!limbs[3+i]) continue;
                var thigh = h.Bone("upperleg01." + leg); var shin = h.Bone("lowerleg01." + leg); var foot = h.Bone("foot." + leg);
                if (thigh == null || shin == null || foot == null) continue;
                float sign = i == 0 ? -1 : 1;
                Vector3 stirrup = seat + animal.right*sign*(horse ? .36f : .33f) +
                    Vector3.down*(horse ? .49f : .42f) + animal.forward*(.14f + gallop*.04f);
                Vector3 step = ground + animal.right*sign*.16f + Vector3.up*.08f;
                step += Vector3.up*transfer*(sign == side ? .11f : .32f);
                LegIK(thigh,shin,foot,Vector3.Lerp(step,stirrup,seated),animal.forward+animal.right*sign*.75f);
            }
            var reins = rig.CampaignRidePoint(new Vector3(0,horse ? 1.62f : 1.19f,horse ? .47f : .37f)) +
                animal.right*(mountedLean*.09f) + Vector3.up*(stride*moving*.035f + breath*.012f);
            bool both = player.Casting || cfg.weapon == "sword" || cfg.weapon == "staff" || cfg.weapon == "spear" || hero.weaponL != null;
            if (limbs[1]) player.PlaceHands("L",reins-animal.right*.18f,Vector3.zero,seated*(1-(both || hero.weaponInLeft || cfg.weapon == "shield" ? attack : attack*.35f)),false);
            if (limbs[2]) player.PlaceHands("R",reins+animal.right*.18f,Vector3.zero,seated*(1-attack),false);
        }

        bool LivingBoss(StoryLocation location)
        {
            foreach (var foe in foes)
                if (foe.L == location && foe.Boss && !foe.Dead) return true;
            return false;
        }

        void StoryPassages(float dt)
        {
            passCd -= dt; var L = loc as StoryLocation; if (L == null || passCd > 0 || sDir != null && sDir.tier == 3) return;
            var m = L.ToMap(pos);
            foreach (var g in L.passages)
            {
                var gp = g.P(L.region); var nOut = g.N(L.region);
                if ((m - gp).sqrMagnitude > g.radius * g.radius) continue;
                var v = campaignMount != null
                    ? new Vector3(Mathf.Sin(player.heading),0,Mathf.Cos(player.heading))*mountedSpeed
                    : player.Velocity;
                var vm = new Vector2(-v.x,v.z);
                if (vm.sqrMagnitude < 0.01f || Vector2.Dot(vm.normalized, nOut) < 0.2f) continue;
                if (g.defeatBoss && L.region == g.from && LivingBoss(L))
                {
                    passCd = .8f;
                    ShowToast("Сначала одолей Большую Крысу");
                    continue;
                }
                if (!QuestPassageAllowed(L, g)) { passCd = .7f; continue; }
                passCd = 1.5f;
                string st = g.Style(L.region);
                WithStoryLocation(g.Other(L.region), other =>
                {
                    var into = -g.N(other.region);
                    var target = other.ToWorld(g.P(other.region) + into * 1.3f);
                    float heading = Mathf.Atan2(-into.x, into.y);
                    Reprint(() => { StoryGo(other, target, heading); autoT = 0; autoAfterScene = true; });
                });
                if (st != "trail")
                    Sound(st == "hole" || st == "mouth" ? "hit_stone" : "door_open", 0.6f, pos);
                return;
            }
        }

        // ================= the people and the creatures =================
        const float RatPainChance = 0.25f;

        class Foe
        {
            public SpellAffliction effects;
            public string id, name, kind, campaignModel; public Character ch; public MotionActor act; public StoryLocation L;
            public Vector3 p, home, goal; public int hp, maxHp; public float scale = 1;
            public int state; public float t, cd, seenT, lostT, dodgeCd, parryCd, leapT, stagger, deadT, barkCd, guardT, strafe = 1, dmgK = 1, think, biteT = -1, biteCd = 2; public bool fortitudeUsed;
            public Vector2 leapV, step; public float stepT; public bool noticed, swingHit, raged; public int combo; public Vector3 lastSeen;
            public BoneArm bones; public bool gone, sleeping; public Vector3 dFrom, dTo, triB; public float dropY; public Vector2 runDir; public float dDur, dT, trailT, seqT, triCd, summonCd = 8; public int seq; public bool grabber; public Foe grabbed; public float fourK, fourPh, retreatT, throwCd = 3, windT = -1; public bool parryRiposte; public Quaternion[] hunchRest, hunchPre, hunchSet; public bool hunchOn;
            // the rat's body language: crouch, paws, the nervous head, the tail (a sprung chain of bones)
            public float crouch, pawK, washK, curlK, jerk, lookY, lookT, fidT, lastStag; public int fid; public Vector3[] feetA = new Vector3[2];
            public Transform[] tailB; public Vector3[] tailP, tailQ, tailRest; public Transform tailRoot; public Vector3 tailOff; public float tailSeg;
            public bool Dead => hp <= 0;
            public bool Boss => kind == "boss";
            public bool IsHostileRat => kind == "rat" || Boss;
            public float idleSqueakTimer;
        }
        class Folk { public string id, name, scene; public Character ch; public MotionActor act; public StoryLocation L; public Vector3 p; public float yaw, barkT, faceT, pause; public Vector3 home, destination; public bool drunk, patrol; }
        class Chest { public string id, name, note; public GameObject go, lid; public StoryLocation L; public Vector3 p; public bool open; public float openT; }
        readonly List<Foe> foes = new List<Foe>(); readonly List<Folk> folk = new List<Folk>(); readonly List<Chest> chests = new List<Chest>();
        GameObject skullGo; StoryLocation skullL; float skullYaw, skullYawT;
        static Mesh ratHead;

        System.Collections.IEnumerator SpawnStoryThings(StoryLocation L, StoryCampaign.Area area, int seed)
        {
            var R = new System.Random(seed);
            foreach (var e in area.map.ents)
            {
                var w = L.ToWorld(e.p);
                try
                {
                    if (e.type == "enemy")
                    {
                        string kind = e.name.Contains("Босс") ? "boss" :
                            e.name.IndexOf("зомби",System.StringComparison.OrdinalIgnoreCase)>=0 || e.id == "heavy_knight" ? "zombie" : "rat";
                        if (kind == "zombie") w = L.MeadowZombieHome(e.id,w);
                        var foe = MakeFoe(e.id, e.name, kind, L, w, (float)R.NextDouble() * 6.28f, e.model);
                        if (e.id == "heavy_knight" || e.id == "quest_heavy") foe.hp = foe.maxHp *= 2;
                        if (e.id == "quest_gart") foe.act.SetLimbs(new[] { true, true, false, true, true });
                        RegisterStoryFoe(foe);
                    }
                    else if (e.type == "corpse")
                    {
                        L.PlaceCampaignCorpse(mats, e.p, e.name.Contains("крысолюд"));
                    }
                    else if (e.type == "npc" && e.name.Contains("Череп"))
                    {
                        skullL = L; skullGo = MeshGen.Obj(Cave.CaveMesh("skull", Vector3.one * 1.05f), mats["BONE"], L.root.transform, w - L.origin + Vector3.up * (e.height - .015f), Quaternion.identity, true, "Yorick");
                        MeshGen.Obj(MeshGen.Sphere(.023f), actorMats.Tint("STEEL", 0x59dce8u, 0x2cabccu),
                            skullGo.transform, new Vector3(.045f, .14f, .139f), Quaternion.identity, false, "Waystone");
                        GlyphLayer.Build(skullGo);
                        // turned away from where the hero wakes
                        Vector3 heroAt = L.SpawnW;
                        if (sHasSkull) skullGo.SetActive(false);
                        var d = heroAt - w; skullYaw = skullYawT = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
                    }
                    else if (e.type == "npc" || e.type == "sleeping")
                    {
                        bool drunk = e.type == "sleeping" || e.name.Contains("крысолюд");
                        var f = drunk ? MakeFoe(e.id, e.name, "drunk", L, w, (float)R.NextDouble() * 6.28f) : null;
                        if (drunk)
                        {
                            f.sleeping = e.type == "sleeping";
                            if (f.sleeping)
                            {
                                f.act.StopCut();
                                LaySleepingRat(f);
                            }
                            RegisterStoryFoe(f);
                        }
                        else
                        {
                            bool female = e.name.Contains("Хозяйка") || e.name.Contains("Жена") ||
                                e.name == "Жительница" || e.name.Contains("дриада");
                            var cfgN = new CharConfig { sex = female ? 'f' : 'm', build = e.name.Contains("Хозяин") ? 3 : e.name.Contains("Пьяница") ? 0 : 1, height = female ? 166 : 176, armor = "cloth", weapon = "none" };
                            if (e.name.Contains("Хозяин") && L.inn != null) w = L.inn.bartender + L.origin;          // behind his counter
                            var skinAsset = CampaignModels.Load(e.model, actorMats, CampaignModels.Form.Person);
                            if (skinAsset != null) cfgN.height = skinAsset.height * 100f;
                            var ch = Character.Build(cfgN, actorMats, e.name, skinAsset != null);
                            ch.go.transform.SetParent(L.root.transform, true); ch.go.transform.position = w;
                            if (skinAsset != null) BindCampaignModel(ch, skinAsset, e.model);
                            else if (e.name.Contains("Орк-") || e.name.Contains("орков") || e.name == "Шаман" ||
                                e.name == "Житель общежития" || e.name.Contains("дриада"))
                            {
                                var skin = actorMats.Tint("SKIN", e.name.Contains("дриада") ? 0x7d9e67u : 0x84904bu);
                                foreach (var renderer in ch.go.GetComponentsInChildren<Renderer>(true))
                                {
                                    var materials = renderer.sharedMaterials;
                                    bool changed = false;
                                    for (int i = 0; i < materials.Length; i++)
                                        if (materials[i] == actorMats["SKIN"]) { materials[i] = skin; changed = true; }
                                    if (changed) renderer.sharedMaterials = materials;
                                }
                            }
                            GlyphLayer.Build(ch.go);
                            var fo = new Folk { id = e.id, name = e.name, ch = ch, act = new MotionActor(ch), L = L, p = w, yaw = (float)R.NextDouble() * 6.28f, drunk = e.name.Contains("Пьяница") };
                            fo.act.personality=MotionTracks.Personality(e.name,e.model,female);
                            fo.act.floorHeight=GroundAt;
                            fo.home = fo.destination = w;
                            fo.patrol = e.id.StartsWith("ambient_") && L.outdoor;
                            fo.pause = 1f + (float)R.NextDouble()*4f;
                            fo.scene = e.name.Contains("Купец") ? "merchant" : e.name.Contains("Хозяйка") ? "hostess" : e.name.Contains("Пьяница") ? "drunkard" : null;
                            folk.Add(fo);
                            if (!fo.patrol) L.colliders.Add(Collider2.Circle(w.x - L.origin.x, w.z - L.origin.z, 0.3f));
                        }
                    }
                    else if (e.type == "item" && e.name.StartsWith("Труп"))
                    {   // the knights' pieces by the waking place lie together: one knight in a full set, on his bones
                        if (e.name.Contains(":") && !e.name.Contains("шлем")) continue;
                        L.piles.Add(DeadKnight(L, w, (float)R.NextDouble() * 360, new List<int> { 0, 1, 2, 3, 4 }));
                    }
                    else if (e.type == "item" || e.type == "letter")
                    {
                        var chest = MakeChest(e, L, w, (float)R.NextDouble() * 360);
                        if (savedOpenChests.Contains(chest.id)) { chest.open = true; chest.openT = 1; }
                        chests.Add(chest);
                    }
                }
                catch (System.Exception ex) { Debug.LogWarning("Не удалось поставить «" + e.name + "»: " + ex.Message); }
                yield return null;
            }
            // the arena: two who came before, still in their armour (it can be taken off them)
            foreach (var c in L.Arenas)
            {
                for (int k = 0; k < 2; k++)
                {
                    float a = 0.9f + k * 2.6f + (float)R.NextDouble() * 0.6f; var m = c.c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * c.r * 0.55f;
                    if (!L.Walk(m)) continue;
                    float yaw = (float)R.NextDouble() * 360;
                    L.piles.Add(DeadKnight(L, L.ToWorld(m), yaw, new List<int> { 0, 1, 2, 3, 4 }));
                    yield return null;
                }
            }
        }
        void RegisterStoryFoe(Foe foe)
        {
            if (savedDeadFoes.Contains(foe.id))
            {
                foe.hp = 0; foe.gone = true; foe.ch.go.SetActive(false);
            }
            foes.Add(foe);
        }

        static void LaySleepingRat(Foe rat)
        {
            var root = rat.ch.go.transform;
            root.position = rat.p + Vector3.up * .32f;
            root.rotation = Quaternion.Euler(0, rat.act.heading * Mathf.Rad2Deg, 85);
        }

        Chest MakeChest(StoryMap.Ent e, StoryLocation L, Vector3 w, float yaw)
        {
            var c = new Chest { id = e.id, name = e.name, note = e.note, L = L, p = w };
            c.go = new GameObject("Chest_" + e.id); c.go.transform.SetParent(L.root.transform, false); c.go.transform.position = w; c.go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (e.type == "letter")
            {
                MeshGen.Obj(MeshGen.Box(.19f,.018f,.26f),mats["LINEN"],c.go.transform,
                    Vector3.up*.03f,Quaternion.identity,false,"Letter");
                GlyphLayer.Build(c.go);
                return c;
            }
            bool small = !e.name.StartsWith("Сундук");
            float W = small ? 0.4f : 0.9f, H = small ? 0.3f : 0.45f, D = small ? 0.35f : 0.55f;
            MeshGen.Obj(MeshGen.Box(W, H, D), mats["WOOD"], c.go.transform, new Vector3(0, H / 2, 0), Quaternion.identity, true, "Box");
            if (!small) { foreach (float x in new[] { -W / 2 + 0.06f, W / 2 - 0.06f }) MeshGen.Obj(MeshGen.Box(0.05f, H + 0.02f, D + 0.02f), mats["STEEL"], c.go.transform, new Vector3(x, H / 2, 0), Quaternion.identity, true, "Band"); }
            var hinge = new GameObject("Lid"); hinge.transform.SetParent(c.go.transform, false); hinge.transform.localPosition = new Vector3(0, H, -D / 2); c.lid = hinge;
            MeshGen.Obj(MeshGen.Box(W + 0.02f, 0.08f, D + 0.02f), mats["WOOD"], hinge.transform, new Vector3(0, 0.04f, D / 2), Quaternion.identity, true, "LidBox");
            GlyphLayer.Build(c.go);
            L.colliders.Add(Collider2.Circle(w.x - L.origin.x, w.z - L.origin.z, small ? 0.25f : 0.5f));
            return c;
        }

        /// a rat-man (or the chief, a drunk, a dead knight risen)
        static void BindCampaignModel(Character character, CampaignModels.Asset asset, string model)
        {
            var visual = new GameObject(model);
            visual.transform.SetParent(character.go.transform, false);
            visual.AddComponent<CampaignPose>().Bind(character, asset, model);
        }

        Foe MakeFoe(string id, string name, string kind, StoryLocation L, Vector3 w, float heading, string model = null)
        {
            bool boss = kind == "boss", zombie = kind == "zombie", rat = !zombie;
            var cfgF = new CharConfig
            {
                sex = 'm', build = boss ? 3 : zombie ? 1 : 0, height = boss ? 186 : zombie ? 176 : 155,
                armor = zombie ? "plate" : "cloth",
                weapon = kind == "drunk" ? "none" : id == AwakeningBoss ? "shield" : boss ? "axe" : "sword",
                blade = id == AwakeningBoss ? null : boss ? "sabre" : rat ? "dagger" : null
            };
            var skinAsset = CampaignModels.Load(model, actorMats, CampaignModels.Form.Person);
            if (skinAsset != null) cfgF.height = skinAsset.height * 100f;
            var ch = Character.Build(cfgF, actorMats, name, skinAsset != null);
            if (skinAsset != null) BindCampaignModel(ch, skinAsset, model);
            var hb = ch.human;
            Transform[] tB = null; Vector3[] tRest = null; Transform tRoot = null; Vector3 tOff = Vector3.zero; float tSeg = 0;
            // the skin: grey-brown fur on the rats (near black on the chief), grey-green dead flesh on the risen
            var fur = actorMats.Tint("SKIN", boss ? 0x2c2826u : zombie ? 0x6c745au : 0x5e5650u);
            var hair = actorMats.Tint("HAIR", boss ? 0x1c1a18u : zombie ? 0x3a3a30u : 0x4a4440u);
            foreach (var r in ch.go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch2 = false;
                for (int i = 0; i < ms.Length; i++) { if (ms[i] == actorMats["SKIN"]) { ms[i] = fur; ch2 = true; } else if (ms[i] == actorMats["HAIR"]) { ms[i] = hair; ch2 = true; } }
                if (ch2) r.sharedMaterials = ms;
            }
            if (rat && skinAsset == null)
            {
                Transform head = hb.Bone("head"), neck = hb.Bone("neck01") ?? hb.Bone("neck");
                if (head != null && neck != null)
                {
                    var hp0 = head.position;
                    head.localScale = Vector3.one * 0.02f;          // the man's head shrinks to nothing inside the rat's
                    var rh = RatHeadObj(boss, ch.go.transform);
                    rh.transform.position = hp0 + Vector3.up * 0.02f + ch.go.transform.forward * 0.02f; rh.transform.rotation = ch.go.transform.rotation;
                    rh.transform.localScale = Vector3.one * (boss ? 1.1f : 1f);
                    rh.transform.SetParent(neck, true);
                    // on the head: a ragged hood (the rats), the chief's spiked iron helm (KayKit, CC0)
                    if (boss) KKObj("bosshelm", rh.transform, new Vector3(0, 0.0f, 0.08f), 0.27f, Quaternion.identity);
                    else if (kind != "drunk" || id.GetHashCode() % 2 == 0) KKObj("rathood", rh.transform, new Vector3(0, -0.08f, 0.06f), 0.22f, Quaternion.identity);
                }
                if (boss)
                {   // a fur cape from the shoulders (KayKit, CC0)
                    var sp1 = hb.Bone("spine01") ?? hb.Bone("spine03"); var nk = hb.Bone("neck01");
                    if (sp1 != null && nk != null)
                    {
                        var cape = KKObj("furcape", ch.go.transform, Vector3.zero, 0.55f, Quaternion.identity);
                        cape.transform.position = nk.position - Vector3.up * (0.55f * 1.18f - 0.02f) - ch.go.transform.forward * 0.16f;
                        cape.transform.SetParent(sp1, true);
                    }
                }
                // the tail: a long bare tube from the base of the spine, curling down and back - skinned on a chain of
                // bones that a spring pulls after the body (it lags on a turn and lashes the other way, trails straight
                // out behind at a run)
                Transform pel = hb.Bone("pelvis") ?? hb.Bone("root") ?? hb.Bone("spine05");
                if (pel != null)
                {
                    var b0 = pel.position + ch.go.transform.forward * -0.12f; var fw = ch.go.transform.forward; var path = new List<Vector3>();
                    for (int k2 = 0; k2 <= TAIL_N; k2++) { float u = k2 / (float)TAIL_N; path.Add(b0 - fw * (0.75f * u * (boss ? 1.3f : 1)) + Vector3.down * (0.75f * u * u) + ch.go.transform.right * (0.18f * Mathf.Sin(u * 3.3f))); }
                    var tg = new GameObject("Tail"); tg.transform.SetParent(ch.go.transform, false);
                    var lp = new List<Vector3>(); foreach (var q in path) lp.Add(tg.transform.InverseTransformPoint(q));
                    float r0 = boss ? 0.04f : 0.03f; var tm = MeshGen.Tube(lp, r0, 6);
                    var tv = tm.vertices; int ring = 7; var bw = new BoneWeight[tv.Length];
                    for (int vi = 0; vi < tv.Length; vi++)
                    {
                        int ri = Mathf.Min(vi / ring, TAIL_N); float u = ri / (float)TAIL_N;
                        tv[vi] = lp[ri] + (tv[vi] - lp[ri]) * (1 - 0.7f * u);             // tapering to the tip
                        bw[vi] = new BoneWeight { boneIndex0 = ri, weight0 = 1 };
                    }
                    tm.vertices = tv; tm.boneWeights = bw; tm.RecalculateNormals(); tm.RecalculateBounds();
                    tB = new Transform[TAIL_N + 1]; var bp = new Matrix4x4[TAIL_N + 1]; tRest = new Vector3[TAIL_N + 1];
                    var cr = Quaternion.Inverse(ch.go.transform.rotation);
                    for (int k2 = 0; k2 <= TAIL_N; k2++)
                    {
                        var bt = new GameObject("TailBone" + k2).transform; bt.SetParent(ch.go.transform, false); bt.position = path[k2]; bt.rotation = ch.go.transform.rotation;
                        tB[k2] = bt; bp[k2] = bt.worldToLocalMatrix * tg.transform.localToWorldMatrix; tRest[k2] = cr * (path[k2] - path[0]);
                    }
                    tm.bindposes = bp;
                    var smr = tg.AddComponent<SkinnedMeshRenderer>(); smr.sharedMesh = tm; smr.bones = tB; smr.rootBone = tB[0]; smr.updateWhenOffscreen = true;
                    smr.sharedMaterial = actorMats.Tint("SKIN", 0xc89a98u);
                    tRoot = pel; tOff = pel.InverseTransformPoint(b0); tSeg = (path[1] - path[0]).magnitude;
                    for (int k2 = 1; k2 < TAIL_N; k2++) tSeg = Mathf.Max(tSeg, (path[k2 + 1] - path[k2]).magnitude);
                }
                if (boss)
                {   // bone spikes on the shoulders and a jagged iron crown
                    foreach (string s in new[] { "L", "R" })
                    {
                        var sh = hb.Bone("upperarm01." + s); if (sh == null) continue;
                        for (int q = 0; q < 3; q++)
                        {
                            var sp = MeshGen.Obj(MeshGen.Cylinder(0.035f, 0.002f, 0.16f, 6), actorMats["BONE"], ch.go.transform, sh.position + Vector3.up * 0.06f + ch.go.transform.forward * (q - 1) * 0.06f, Quaternion.Euler(s == "L" ? -25 : 25, 0, (s == "L" ? 1 : -1) * 35), true, "Spike");
                            sp.transform.SetParent(sh, true);
                        }
                    }
                }
            }
            BoneArm arm = null;
            if (zombie && skinAsset == null)
            {
                Transform head = hb.Bone("head"), neck = hb.Bone("neck01") ?? hb.Bone("neck");
                if (head != null && neck != null)
                {
                    var hp0 = head.position; head.localScale = Vector3.one * 0.02f;          // (the helmet goes with the head)
                    var sk = new GameObject("Skull").transform; sk.SetParent(ch.go.transform, false); sk.position = hp0 + Vector3.up * 0.1f; sk.rotation = ch.go.transform.rotation;
                    var hinge = new Vector3(0, -0.127f, 0.147f) * 0.2f;
                    KKObj("yskull", sk, Vector3.zero, 0.2f, Quaternion.identity);
                    var jaw = new GameObject("Jaw").transform; jaw.SetParent(sk, false); jaw.localPosition = hinge; jaw.localRotation = Quaternion.Euler(14, 0, 0);       // hanging a little open
                    KKObj("yjaw", jaw, -hinge, 0.2f, Quaternion.identity);
                    sk.SetParent(neck, true);
                }
                arm = BoneArm.Make(hb, "L", ch.go.transform, actorMats["BONE"]);
            }
            ch.go.transform.SetParent(L.root.transform, true); ch.go.transform.position = w; ch.go.transform.rotation = Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0);
            GlyphLayer.Build(ch.go, trackPairs: L.map?.ratMaze == null);
            var f = new Foe { id = id, name = name, kind = kind, campaignModel = model, ch = ch, act = new MotionActor(ch), L = L, p = w, home = w, goal = w };
            if(zombie)
            {
                f.act.personality=Take.Tired;
                f.act.undead=true;
                f.act.floorHeight=GroundAt;
            }
            f.bones = arm; f.act.heading = heading;
            if (tB != null) { f.tailB = tB; f.tailRest = tRest; f.tailRoot = tRoot; f.tailOff = tOff; f.tailSeg = tSeg; } f.act.maxSpeed = boss ? player.maxSpeed * 1.05f : zombie ? 1.3f : player.maxSpeed;       // (as fast as the hero runs)
            f.maxHp = f.hp = boss ? 70 : zombie ? 40 : 30;
            f.think = Random.value * 2; f.cd = 1;
            if (kind == "drunk")
            {
                f.idleSqueakTimer = Random.Range(10f, 20f);
                f.act.PlayCut("talk", false, true, 0.7f + 0.3f * Random.value);
            }
            return f;
        }
        GameObject RatHeadObj(bool boss, Transform parent)
        {
            if (ratHead == null)
            {
                var ta = Resources.Load<TextAsset>("rathead"); var b = ta.bytes; int nv = System.BitConverter.ToInt32(b, 0), nt = System.BitConverter.ToInt32(b, 4), o = 8;
                var v = new Vector3[nv]; var tag = new byte[nv];
                for (int i = 0; i < nv; i++) { v[i] = new Vector3(System.BitConverter.ToSingle(b, o), System.BitConverter.ToSingle(b, o + 4), System.BitConverter.ToSingle(b, o + 8)); tag[i] = b[o + 12]; o += 13; }
                var subs = new List<int>[4]; for (int s = 0; s < 4; s++) subs[s] = new List<int>();
                for (int i = 0; i < nt; i++)
                {
                    int a = System.BitConverter.ToInt32(b, o), c = System.BitConverter.ToInt32(b, o + 4), d = System.BitConverter.ToInt32(b, o + 8); o += 12;
                    int s = Mathf.Max(tag[a], Mathf.Max(tag[c], tag[d])); subs[s].Add(a); subs[s].Add(c); subs[s].Add(d);
                }
                ratHead = new Mesh { name = "RatHead" }; ratHead.vertices = v; ratHead.subMeshCount = 4;
                for (int s = 0; s < 4; s++) ratHead.SetTriangles(subs[s], s);
                ratHead.RecalculateNormals(); ratHead.RecalculateBounds(); MeshGen.AddGlyphUV(ratHead, false);
            }
            var go = new GameObject("RatHead"); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = ratHead;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] {
                actorMats.Tint("SKIN", boss ? 0x2c2826u : 0x5e5650u),                                        // fur
                actorMats.Tint("SKIN", 0xd4949cu),                                                          // inside the ears, the nose
                boss ? actorMats.Tint("RED", 0xff2a1au, 0xc01808u) : actorMats["DARK"],                       // eyes
                actorMats["BONE"] };                                                                        // teeth
            return go;
        }

        // ---- the AI ----
        const float SEE_R = 9f, SEE_COS = 0.5f;          // 120 degrees in front, 9 m
        static void InterruptFoe(Foe f)
        {
            f.act.guardHeld=f.act.atkHeld=false;
            f.act.ResetSim();
            f.guardT=f.leapT=f.dDur=f.stepT=0;
            f.biteT=f.windT=-1;
            f.combo=f.seq=0;
            f.jerk=1;
        }
        void UpdateFoes(float dt)
        {
            var L = loc as StoryLocation; if (L == null) return;
            var hp2 = new Vector2(pos.x, pos.z);
            for (int i = 0; i < foes.Count; i++)
            {
                var f = foes[i]; if (f.L != L || f.gone) continue;
                if (f.grabber) { UpdateGrabber(f, dt); continue; }
                if(!f.Dead && f.effects.Active)
                {
                    int tick=f.effects.Tick(dt);
                    if(tick>0)
                    {
                        f.hp-=tick;
                        CheckFoeDeath(f);
                    }
                }
                // far from the hero they sleep (switched off: no thinking, no skinning)
                var remote=LanNearestEnemyTarget(f.p);
                var target=remote==null ? pos : new Vector3(remote.x,remote.y,remote.z);
                bool near = (new Vector2(f.p.x - target.x, f.p.z - target.z)).magnitude < 30f || f.noticed && !f.Dead;
                if (f.ch.go.activeSelf != near) f.ch.go.SetActive(near);
                if (!near) continue;
                if (f.Dead) { DeadPose(f, dt); continue; }
                if (f.sleeping) continue;
                f.t += dt; f.cd -= dt; f.dodgeCd -= dt; f.parryCd -= dt; f.barkCd -= dt; f.stagger -= dt; f.think -= dt; f.guardT -= dt;
                var me = new Vector2(f.p.x, f.p.z); var toH = new Vector2(target.x,target.z) - me; float dist = toH.magnitude;
                var fwd = new Vector2(Mathf.Sin(f.act.heading), Mathf.Cos(f.act.heading));
                bool alive = remote!=null || hp > 0 && respawnT <= 0;
                Vector2? dir2 = null; float mag = 0; Vector2? lockP = null;
                Vector2 retreat = Vector2.zero;
                bool repelled = f.kind == "zombie" && f.id != "heavy_knight" && L.InsideCampaignWard(f.p, out retreat);
                if (f.effects.Held)
                {
                    // Block AI decisions as well as root motion and attack contact.
                    if(f.act.Attacking || f.act.guardHeld || f.dDur>0) InterruptFoe(f);
                }
                else if (repelled)
                {
                    if (f.noticed) f.noticed = false;
                    dir2 = retreat.sqrMagnitude > .001f ? retreat.normalized : Vector2.right;
                    mag = .95f;
                }
                else if (f.kind == "drunk")
                {   // they sway, mutter, turn to the hero when he stands near; never fight
                    if (dist < 3.5f) { f.act.heading = Mathf.LerpAngle(f.act.heading * Mathf.Rad2Deg, Mathf.Atan2(toH.x, toH.y) * Mathf.Rad2Deg, dt * 2) * Mathf.Deg2Rad; }
                    f.idleSqueakTimer -= dt;
                    if (f.idleSqueakTimer <= 0f)
                    {
                        RatVoice("ratIdle", f.p);
                        f.idleSqueakTimer = Random.Range(10f, 20f);
                    }
                    if (dist < 4f) BestMark("drunk", false);
                }
                else
                {
                    // seeing: in front, near enough, nothing between (walls hide him); close by he is heard
                    bool sees = alive && dist < SEE_R && (Vector2.Dot(fwd, toH / Mathf.Max(dist, 0.01f)) > SEE_COS || dist < 2.2f) && L.SightW(f.p + Vector3.up, target + Vector3.up);
                    if (f.Boss && alive && dist < 7f) sees = true;          // (keen smell: the chief smells the hero through the rock)
                    if (sees) { if (!f.noticed) Notice(f); f.seenT = 0; f.lastSeen = target; } else f.seenT += dt;
                    if (f.noticed && f.seenT > (f.Boss ? 15 : 6)) { f.noticed = false; f.goal = f.lastSeen; f.state = 2; }
                    if (!alive) f.noticed = false;
                    if (f.noticed) Fight(f, dist, toH, fwd, dt, ref dir2, ref mag, ref lockP);
                    else Wander(f, dt, ref dir2, ref mag);
                }
                // the leap back / to the side
                Vector2 extra = Vector2.zero;
                if (f.leapT > 0) { f.leapT -= dt; extra = f.leapV * dt; f.leapV *= Mathf.Exp(-dt * 5); }
                if (f.stagger > 0) { dir2 = null; mag = 0; }
                if (f.dDur > 0) { dir2 = null; mag = 0; lockP = new Vector2(target.x,target.z); }
                if (L.outdoor) FoeFooting(f.act, f.p);
                f.act.gearWalk=f.act.gearRun=f.effects.Speed;
                var dd = f.act.Locomotion(dt, dir2, mag, lockP, me, q => FoeCollide(f, q));
                dd += f.act.TakeAttackDrift() + extra;
                var np = f.effects.Held ? me : FoeCollide(f, me + dd);
                if (f.dDur > 0)
                {   // a long dash along a set line: quick off, easing into its end
                    f.dT += dt; float u = Mathf.Clamp01(f.dT / f.dDur), e = 1 - (1 - u) * (1 - u);
                    var tgt = Vector3.Lerp(f.dFrom, f.dTo, e); np = FoeCollide(f, new Vector2(tgt.x, tgt.z));
                    f.trailT -= dt; if (f.trailT <= 0) { f.trailT = 0.05f; SpawnPuff(new Vector3(np.x, 0.6f, np.y), 0.05f, Vector3.zero, 0.35f); }
                    if (u >= 1) f.dDur = 0;
                }
                f.p = L.OnGround(np.x, np.y);
                f.ch.go.transform.position = f.p; f.ch.go.transform.rotation = Quaternion.Euler(0, f.act.heading * Mathf.Rad2Deg, 0);
                if (f.kind != "zombie") HunchReset(f);
                f.act.Animate(tNow, dt);
                if (f.kind != "zombie") RatBody(f, dist, dt);
                if (f.bones != null) f.bones.Follow();
                if (!f.effects.Held && !repelled && f.kind != "drunk") { StrikeHero(f,dist,toH,remote); Bite(f,dist,toH,dt,remote); }
            }
            // the hero is pushed out of the living
            foreach (var f in foes)
            {
                if (f.L != L || f.Dead) continue;
                var d = hp2 - new Vector2(f.p.x, f.p.z); float r = 0.62f * (f.Boss ? 1.2f : 1);
                if (d.magnitude < r && d.magnitude > 1e-4f) { var q = new Vector2(f.p.x, f.p.z) + d.normalized * r; var c = WCollide(q, 0.27f); pos = L.OnGround(c.x, c.y); hp2 = c; }
            }
        }
        Vector2 FoeCollide(Foe f, Vector2 q)
        {
            q = f.L.CollideW(q, 0.3f * (f.Boss ? 1.2f : 1));
            foreach (var o in foes)
            {
                if (o == f || o.L != f.L || o.Dead) continue;
                var d = q - new Vector2(o.p.x, o.p.z); float r = 0.6f; if (d.magnitude < r && d.magnitude > 1e-4f) q = new Vector2(o.p.x, o.p.z) + d.normalized * r;
            }
            return q;
        }
        void Notice(Foe f, bool hit = false)
        {
            if (AwakeningCave && System.Array.IndexOf(AwakeningGuards, f.id) >= 0)
                sFlags.Add("q001_fighting");
            if (f.IsHostileRat && !hit) RatVoice("ratAlert", f.p);
            BestMark(f.kind, false);
            f.noticed = true; f.cd = Mathf.Max(f.cd, 0.25f);
            if (f.Boss)
            {
                mind = new BossMind();
                if (f.id == AwakeningBoss)
                {
                    Bark(f.ch.go.transform, "boss_shout_" + Random.Range(0, 3));
                    Play("boss_intro");
                }
            }
            else if (f.barkCd <= 0)
            {
                Bark(f.ch.go.transform, f.kind == "zombie" ? "zombie_moan" : Random.value < .5f ? "rat_notice" : "rat_notice2");
                f.barkCd = 8;
                if (AwakeningCave && f.kind == "rat") Play("yorick_hint_4");
            }
            Sound("draw", 0.35f, f.p);
        }
        /// not after the hero: walk somewhere near home, stop, look about, rummage, go on
        void Wander(Foe f, float dt, ref Vector2? dir2, ref float mag)
        {
            var me = new Vector2(f.p.x, f.p.z); var g = new Vector2(f.goal.x, f.goal.z);
            if ((g - me).magnitude > 0.5f && f.state != 0)
            {
                var sw = PathStep(f, f.goal, dt); var d = new Vector2(sw.x - f.p.x, sw.z - f.p.z);
                if (d.magnitude > 0.05f) { dir2 = d.normalized; mag = f.state == 2 ? 0.9f : 0.55f; }
                if (f.think < -12) f.state = 0;           // stuck: give up
                return;
            }
            if (f.state != 0) { f.state = 0; f.think = 2 + Random.value * 4; if (Random.value < 0.35f) f.act.PlayCut(Random.value < 0.5f ? "pickup" : "inspect"); }
            if (f.think <= 0)
            {   // a new place to go: within 5 m of home, on the ground, in sight of where he stands
                for (int k2 = 0; k2 < 12; k2++)
                {
                    var c = new Vector2(f.home.x, f.home.z) + Random.insideUnitCircle * (f.kind == "zombie" ? 6 : 4.5f);
                    var cm = f.L.ToMap(new Vector3(c.x, 0, c.y));
                    if (!f.L.Walk(cm)) continue;
                    f.goal = new Vector3(c.x, 0, c.y); f.state = 1; f.think = 0; break;
                }
                if (f.state == 0) f.think = 1;
            }
        }
        /// after the hero: come close, strike; the chief fights with his head
        void Fight(Foe f, float dist, Vector2 toH, Vector2 fwd, float dt, ref Vector2? dir2, ref float mag, ref Vector2? lockP)
        {
            lockP = new Vector2(pos.x, pos.z);
            float reach = (f.act.Attacking ? f.act.Reach : 1.6f) * (f.Boss ? 1.15f : f.kind == "zombie" ? 1f : 0.85f);
            bool heroSwinging = (player.Attacking || Flanking) && player.combatT > 0;
            // the walk to him (round the walls, if he is out of sight)
            Vector2 toward = toH;
            if (f.seenT > 0.2f) { var sw = PathStep(f, f.lastSeen, dt); toward = new Vector2(sw.x - f.p.x, sw.z - f.p.z); }
            if (!f.Boss)
            {
                // the simple ones: walk (run when far), strike when near; now and then a leap back from his blow
                bool zomb = f.kind == "zombie";
                if (zomb)
                {   // the risen: slow and stubborn, straight at him, a heavy blow now and then
                    if (dist > reach * 0.9f) { dir2 = toward.normalized; mag = dist > 4 ? 1.3f : 1f; }
                    if (dist < reach * 1.05f && f.cd <= 0 && !f.act.Attacking) { f.act.StartAttack(); f.swingHit = false; f.cd = 1.6f + Random.value * 0.8f; }
                    return;
                }
                // ---- a rat: hit and run. In at a run (or a leap with a bite), one stab, straight back out, a breath at a
                // distance circling him, and in again ----
                f.biteCd -= dt;
                if (f.act.Attacking && f.act.CutDone && f.retreatT <= 0) { f.retreatT = 0.9f + Random.value * 0.8f; Leap(f, -toH.normalized + new Vector2(-toH.y, toH.x).normalized * f.strafe * 0.4f, 6.5f); }
                if (f.retreatT > 0)
                {   // out of his reach, sideways round him, until the next run in
                    f.retreatT -= dt;
                    var side = new Vector2(-toH.y, toH.x).normalized * f.strafe;
                    dir2 = (side + toH.normalized * (dist < 3f ? -1f : dist > 4f ? 0.6f : 0f)).normalized; mag = 2f;
                    if (Random.value < dt * 0.5f) f.strafe = -f.strafe;
                    if (heroSwinging && dist < 2.4f && f.dodgeCd <= 0) { f.dodgeCd = 1f; Leap(f, -toH.normalized, 6f); }
                    return;
                }
                if (dist > reach * 0.9f) { dir2 = toward.normalized; mag = 2f; }                      // the run in
                if (f.biteCd <= 0 && f.biteT < 0 && dist > 1.4f && dist < 2.6f && !f.act.Attacking && Random.value < dt * 2f)
                { f.biteCd = 3f + Random.value * 2; f.biteT = 0.3f; Leap(f, toH, 7f); f.retreatT = 0; }  // a leap in with a bite (out again after)
                if (dist < reach * 1.05f && f.cd <= 0 && !f.act.Attacking) { f.act.StartAttack(); f.swingHit = false; f.cd = 0.4f; }
                if (heroSwinging && dist < 2.2f && f.dodgeCd <= 0 && !f.act.Attacking) { f.dodgeCd = 1.2f; if (Random.value < 0.3f) Leap(f, -toH.normalized, 6f); }
                return;
            }
            // ---- the chief: he learns the hero. He keeps count of how often the hero swings (and how evenly), which way he
            // dashes, how much he guards, how far he keeps, how often his own defence fails - and answers with it: a hero
            // who swings a lot meets parries and a riposte, one who dashes to a side finds him there, one who keeps away
            // gets a knife thrown at where he is going. His blows are hard to read: a short, quiet wind-up. ----
            var M = mind;
            float tempo = f.raged ? 0.7f : 1f;
            M.Observe(this, f, dist, dt);
            f.triCd -= dt; f.summonCd -= dt;
            if (f.dDur > 0) return;                                   // (in the middle of a dash)
            if (f.seq > 0) { ChiefSeq(f, toH, dist, dt); return; }
            if (f.raged)
            {
                bool heroStill = player.Velocity.magnitude < 0.6f;
                // the hero stands and only swings: the blow meets nothing - a long dash back - and he comes straight back
                // in with a sabre; every blow of the hero's in a row makes it likelier (up to 90 %)
                if (heroSwinging && heroStill && dist < player.Reach + 0.6f && M.chain >= 1 && f.dodgeCd <= 0 && Random.value < M.EvadeK)
                {
                    f.dodgeCd = 0.5f; Sound("clash", 0.5f, f.p);
                    DashTo(f, f.p - new Vector3(toH.x, 0, toH.y).normalized * 3.2f, 0.28f); f.seq = 1; f.seqT = 0.18f; return;
                }
                // the hero hides behind his blade: two dashes along the legs of a right triangle to his back, a cut
                if (M.GuardSpam && f.triCd <= 0 && dist < 4.5f)
                {
                    f.triCd = 4.5f; var H = pos; var u = new Vector3(-toH.x, 0, -toH.y).normalized;          // from him to the chief
                    var A = f.p; var B = H - u * 1.3f; var mid = (A + B) / 2; var perp = Vector3.Cross(Vector3.up, (B - A).normalized) * (f.strafe >= 0 ? 1 : -1);
                    f.triB = B; DashTo(f, mid + perp * (B - A).magnitude / 2, 0.22f); f.seq = 10; return;
                }
                // the hero runs from him: a rat drops on the hero from above and holds him till the chief comes
                if (M.fleeT > 3.5f && f.summonCd <= 0 && dist > 5f) { f.summonCd = 18f; M.fleeT = 0; SummonGrabber(f); }
            }
            // a knife from his belt: when the hero keeps away (or has kept away of late), at where he will be
            f.throwCd -= dt;
            if (f.throwCd <= 0 && dist > 4.2f && dist < 11f && !f.act.Attacking && f.seenT <= 0.1f && (M.farK > 0.4f || dist > 6f))
            { ThrowKnife(f, M); f.throwCd = (M.farK > 0.6f ? 4f : 6.5f) + Random.value * 2f; f.windT = -1; }
            // defence: his blow coming, he is facing it
            if (heroSwinging && dist < player.Reach + 0.5f && f.dodgeCd <= 0 && !f.act.Attacking)
            {
                f.dodgeCd = f.raged ? 1.4f : 0.8f;
                float r = Random.value, pParry = (f.raged ? 0.6f : 1f) * M.ParryK, pDodge = M.DodgeK;
                if (f.parryCd <= 0 && r < pParry) { f.guardT = 0.45f; f.parryCd = f.raged ? 1.6f : 1.1f; f.parryRiposte = true; }          // the sabres up: turned aside, answered at once
                else if (r < pParry + 0.18f) { f.guardT = 0.5f; f.parryRiposte = false; }                                                    // a plain block: taken on crossed blades
                else if (r < pParry + 0.18f + pDodge)
                {   // a dash aside (to the side the hero does not favour) or straight back
                    float sideS = M.dashSide > 0.25f ? -1 : M.dashSide < -0.25f ? 1 : (Random.value < 0.5f ? 1 : -1);
                    var away = Random.value < 0.6f ? new Vector2(-toH.y, toH.x).normalized * sideS * 0.85f - toH.normalized * 0.35f : -toH.normalized;
                    away.Normalize(); DashTo(f, f.p + new Vector3(away.x, 0, away.y) * 2.6f, 0.26f);
                }
            }
            f.act.guardHeld = f.guardT > 0;
            if (f.guardT > 0) { mag = 0; return; }
            // a combination going on: the next blow
            if (f.combo > 0 && !f.act.Attacking && f.cd <= 0.25f)
            {
                if (dist < reach * 1.3f) { f.act.StartAttack(); f.swingHit = false; f.combo--; f.cd = 0.3f * tempo; }
                else { f.combo = 0; dir2 = toH.normalized; mag = 2f; }
            }
            // the quiet wind-up before a combination: a still moment, a little lower
            if (f.windT > 0) { f.windT -= dt; mag = 0; if (f.windT <= 0) { f.act.StartAttack(); f.swingHit = false; f.combo = M.ComboLen(); f.cd = (0.6f + Random.value * 0.6f) * tempo; } return; }
            if (dist > 3.2f) { dir2 = toward.normalized; mag = 2f; return; }
            if (f.act.Attacking) { if (dist > reach * 0.8f) { dir2 = toH.normalized; mag = 0.6f; } return; }
            if (player.guardHeld && f.cd > -0.6f && M.guardK > 0.35f)
            {   // he knows the hero waits behind his blade: round him, waiting for it to drop (or a knife, if far)
                var side = new Vector2(-toH.y, toH.x).normalized * (M.dashSide != 0 ? Mathf.Sign(M.dashSide) : f.strafe);
                dir2 = (side + toH.normalized * (dist > 2.6f ? 0.5f : dist < 1.8f ? -0.4f : 0)).normalized; mag = 1.1f;
                return;
            }
            if (f.cd <= 0)
            {
                if (dist < reach * 1.15f)
                {
                    if (Random.value < 0.2f && f.biteT < 0) { f.biteT = 0.25f; Leap(f, toH, 6.5f); f.combo = 1; f.cd = 0.4f; return; }      // the wererat's bite opens it
                    f.windT = f.raged ? 0.08f : 0.14f;
                }
                else { dir2 = toH.normalized; mag = 2f; }      // closing in at a run (where the hero is about to be)
            }
            else
            {   // between blows: at the edge of reach, on the side the hero likes to dash to
                float sideS = Mathf.Abs(M.dashSide) > 0.25f ? Mathf.Sign(M.dashSide) : f.strafe;
                var side = new Vector2(-toH.y, toH.x).normalized * sideS;
                float want = reach * 1.25f; dir2 = (side * 0.8f + toH.normalized * Mathf.Clamp(dist - want, -1, 1)).normalized; mag = 1f;
                if (Random.value < dt * 0.3f) f.strafe = -f.strafe;
            }
        }
        /// the chief's moves made of several steps
        void ChiefSeq(Foe f, Vector2 toH, float dist, float dt)
        {
            f.seqT -= dt; if (f.seqT > 0) return;
            switch (f.seq)
            {
                case 1:     // back from the dodge: straight at him, a cut
                    DashTo(f, pos - new Vector3(-toH.x, 0, -toH.y).normalized * 1.0f, 0.22f); f.seq = 2; f.seqT = 0.2f; break;
                case 2: f.act.StartAttack(); f.swingHit = false; f.cd = 0.5f; f.seq = 0; break;
                case 10:    // the second leg of the triangle: to his back
                    DashTo(f, f.triB, 0.22f); f.seq = 11; f.seqT = 0.24f; break;
                case 11: f.act.StartAttack(); f.swingHit = false; f.cd = 0.6f; f.combo = 1; f.seq = 0; break;
                default: f.seq = 0; break;
            }
        }
        /// a rat out of nowhere: drops on the hero from above, holds him fast; when the chief is on him it runs off
        void SummonGrabber(Foe chief)
        {
            var L = chief.L; var at = pos - new Vector3(Mathf.Sin(player.heading), 0, Mathf.Cos(player.heading)) * 0.45f;
            var g = MakeFoe("grab" + Time.frameCount, "Крысолюд", "rat", L, at, player.heading);
            g.grabber = true; g.noticed = true; g.hp = 999; g.grabbed = chief; g.p = at; g.dropY = 3.2f;
            foes.Add(g); ResetCommands(); player.React(player.ch.go.transform.forward,true,false); grabT = 6f; Sound("draw", 0.6f, at);
            Bark(g.ch.go.transform, "rat_notice");
        }
        float grabT;
        bool HeroGrabbed => story && grabT > 0;
        /// the holding rat: falls onto the hero, clings behind him, lets go when the chief is near (or after six seconds),
        /// runs off out of sight and is gone
        void UpdateGrabber(Foe g, float dt)
        {
            var back = new Vector3(Mathf.Sin(player.heading), 0, Mathf.Cos(player.heading)) * 0.45f;
            if (g.dropY > 0)
            {   // falling
                g.dropY = Mathf.Max(0, g.dropY - dt * 9f);
                g.p = pos - back;
                g.ch.go.transform.position = g.p + Vector3.up * g.dropY; g.act.heading = player.heading; g.ch.go.transform.rotation = Quaternion.Euler(0, g.act.heading * Mathf.Rad2Deg, 0);
                g.act.Locomotion(dt, null, 0, null, new Vector2(g.p.x, g.p.z), null); g.act.Animate(tNow, dt);
                if (g.dropY <= 0) { Sound("hit_armor", 0.6f, pos); player.PokeIdle(); }
                return;
            }
            var chief = g.grabbed; bool hold = grabT > 0 && chief != null && !chief.Dead && (new Vector2(chief.p.x - pos.x, chief.p.z - pos.z)).magnitude > 1.6f;
            if (hold)
            {   // clinging behind him
                grabT -= dt;
                g.p = pos - back; g.act.heading = player.heading;
                g.ch.go.transform.position = g.p; g.ch.go.transform.rotation = Quaternion.Euler(0, g.act.heading * Mathf.Rad2Deg, 0);
                g.act.Locomotion(dt, null, 0, null, new Vector2(g.p.x, g.p.z), null); g.act.Animate(tNow, dt); RatTail(g, dt);
                return;
            }
            grabT = 0;
            // off it runs, away from the camera's side, and is gone once out of sight
            if (g.runDir == Vector2.zero) { var cf = sceneCam.transform.forward; g.runDir = new Vector2(cf.x, cf.z).normalized; if (g.runDir == Vector2.zero) g.runDir = Vector2.up; }
            var dd = g.act.Locomotion(dt, g.runDir, 2f, null, new Vector2(g.p.x, g.p.z), null);
            g.p += new Vector3(dd.x, 0, dd.y); g.ch.go.transform.position = g.p; g.ch.go.transform.rotation = Quaternion.Euler(0, g.act.heading * Mathf.Rad2Deg, 0);
            HunchReset(g); g.act.Animate(tNow, dt); RatBody(g, 99, dt);
            var vp = sceneCam.WorldToViewportPoint(g.p);
            if (vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.1f || (g.p - pos).magnitude > 18f) { g.gone = true; g.hp = 0; Destroy(g.ch.go); }
        }
        // ---- what the chief has learnt about the hero (one fight's memory) ----
        class BossMind
        {
            readonly List<float> swings = new List<float>(); public float dashSide, guardK, farK, hitsK, fleeT; float lastDashT = 9, lastAtk = -9;
            public int chain; float guardHold; readonly List<float> guardUps = new List<float>(); bool guardWas;
            public void Swing(float t) { swings.Add(t); while (swings.Count > 0 && t - swings[0] > 8f) swings.RemoveAt(0); chain = t - lastAtk < 1.6f ? chain + 1 : 1; lastAtk = t; }
            /// each blow of the hero's in a row: likelier to be met with a long dash back (up to 90 %)
            public float EvadeK => Mathf.Min(0.9f, 0.3f + 0.15f * chain);
            /// he holds his guard up, or keeps putting it up
            public bool GuardSpam => guardHold > 0.7f || guardUps.Count >= 3;
            public void Hit() { hitsK = Mathf.Min(1, hitsK + 0.25f); }
            public void Observe(Game g, Foe f, float dist, float dt)
            {
                guardK += ((g.player.guardHeld && dist < 4 ? 1 : 0) - guardK) * dt * 0.25f;
                bool gh = g.player.guardHeld; guardHold = gh ? guardHold + dt : 0;
                if (gh && !guardWas) guardUps.Add(Time.time); guardWas = gh; while (guardUps.Count > 0 && Time.time - guardUps[0] > 3f) guardUps.RemoveAt(0);
                if (Time.time - lastAtk > 1.6f) chain = 0;
                // running from him: far and getting further
                var away = new Vector2(g.pos.x - f.p.x, g.pos.z - f.p.z); var hv = new Vector2(g.player.Velocity.x, g.player.Velocity.z);
                bool flee = dist > 5f && Vector2.Dot(hv, away.normalized) > 1.2f;
                fleeT = flee ? fleeT + dt : Mathf.Max(0, fleeT - dt * 0.5f);
                farK += ((dist > 4.2f ? 1 : 0) - farK) * dt * 0.15f;
                hitsK = Mathf.Max(0, hitsK - dt * 0.05f);
                // a new dash of the hero's: to which side of the chief?
                if (g.dashT < lastDashT && g.dashT < 0.05f)
                {
                    var to = new Vector2(f.p.x - g.pos.x, f.p.z - g.pos.z).normalized; var dd = new Vector2(g.dashDir.x, g.dashDir.z);
                    float sd = Mathf.Sign(to.x * dd.y - to.y * dd.x);
                    dashSide = Mathf.Clamp(dashSide * 0.7f + sd * 0.3f, -1, 1);
                }
                lastDashT = g.dashT;
            }
            /// a hero who swings a lot (and evenly) is parried more
            public float ParryK
            {
                get
                {
                    float rate = swings.Count / 6f, even = 0;
                    if (swings.Count >= 4) { float m = 0, v = 0; int n = swings.Count - 1; for (int i = 1; i < swings.Count; i++) m += swings[i] - swings[i - 1]; m /= n; for (int i = 1; i < swings.Count; i++) v += Mathf.Pow(swings[i] - swings[i - 1] - m, 2); even = Mathf.Clamp01(1 - Mathf.Sqrt(v / n) / Mathf.Max(0.1f, m)); }
                    return Mathf.Clamp(0.12f + 0.45f * Mathf.Clamp01(rate / 1.2f) + 0.2f * even, 0.12f, 0.7f);
                }
            }
            /// the more he has been hit, the more he gets out of the way
            public float DodgeK => 0.25f + 0.35f * hitsK;
            public int ComboLen() { return Random.value < 0.5f ? 1 : Random.value < 0.6f ? 2 : 0; }
        }
        BossMind mind = new BossMind();
        // ---- thrown knives ----
        class Knife { public GameObject go; public Vector3 p, v; public float life; public StoryLocation L; public bool stuck,reflected; }
        readonly List<Knife> knives = new List<Knife>();
        void ThrowKnife(Foe f, BossMind M)
        {
            var from = f.p + Vector3.up * 1.3f; var hv = player.Velocity;
            float t = (new Vector2(pos.x - from.x, pos.z - from.z)).magnitude / 14f;
            var aim = pos + hv * t + Vector3.up * 1.0f;
            if (Mathf.Abs(M.dashSide) > 0.4f) { var to = (aim - from); var side = Vector3.Cross(Vector3.up, to.normalized); aim += side * Mathf.Sign(M.dashSide) * 0.6f; }      // (where he tends to dash)
            var go = new GameObject("Knife"); go.transform.SetParent(f.L.root.transform, true); go.transform.position = from;
            MeshGen.Obj(MeshGen.Box(0.025f, 0.3f, 0.012f), actorMats["STEEL"], go.transform, new Vector3(0, 0.08f, 0), Quaternion.identity, true, "Blade");
            MeshGen.Obj(MeshGen.Cylinder(0.012f, 0.012f, 0.1f, 6), actorMats["LEATHER2"], go.transform, new Vector3(0, -0.07f, 0), Quaternion.identity, true, "Grip");
            GlyphLayer.Build(go);
            knives.Add(new Knife { go = go, p = from, v = (aim - from).normalized * 14f, L = f.L });
            Sound("cloth", 0.6f, from); f.act.PokeIdle();
        }
        void UpdateKnives(float dt)
        {
            var L = loc as StoryLocation;
            for (int i = knives.Count - 1; i >= 0; i--)
            {
                var kn = knives[i]; kn.life += dt;
                if (kn.go == null || kn.life > 6f || kn.L != L) { if (kn.go != null) Destroy(kn.go); knives.RemoveAt(i); continue; }
                if (kn.stuck) continue;
                kn.v += Vector3.down * 3f * dt; kn.p += kn.v * dt;
                kn.go.transform.position = kn.p; kn.go.transform.rotation = Quaternion.LookRotation(kn.v) * Quaternion.Euler(90, 0, 0) * Quaternion.Euler(0, kn.life * 1400f, 0);
                var d = new Vector2(kn.p.x - pos.x, kn.p.z - pos.z);
                if (!kn.reflected && d.magnitude < 0.45f && hp > 0 && respawnT <= 0)
                {
                    if (dashT < DASH_T + 0.15f) { }                                                     // (under the dash)
                    else if (BlockHit(d.normalized)) { Sound("block_clash", 0.7f, kn.p); kn.reflected=true; kn.v = -kn.v * 0.3f; kn.life = 5.5f; continue; }
                    else { Sound("hit_flesh", 0.6f, kn.p); Damage(6,kn.p); Destroy(kn.go); knives.RemoveAt(i); continue; }
                }
                if (kn.p.y < 0.05f || !L.Walk(L.ToMap(kn.p))) { kn.stuck = true; kn.life = Mathf.Max(kn.life, 3.5f); Sound("hit_stone", 0.4f, kn.p); }
            }
        }
        /// the next point on the way (the search is made at most twice a second per creature)
        Vector3 PathStep(Foe f, Vector3 goal, float dt)
        {
            f.stepT -= dt;
            if (f.stepT <= 0 || (f.L.ToWorld(f.step) - f.p).magnitude < 0.4f) { f.stepT = 0.5f + 0.2f * Random.value; f.step = f.L.NextStep(f.L.ToMap(f.p), f.L.ToMap(goal)); }
            return f.L.ToWorld(f.step);
        }
        /// rats stoop: the back bent forward, the head lifted to look ahead (laid over whatever the motion did)
        static readonly string[] HUNCH_B = { "spine04", "spine03", "spine01", "neck01", "head" };
        static readonly float[] HUNCH_D = { 10, 12, 10, -18, -8 };
        /// (the motion does not set every one of these bones each frame: the bend is laid over the pose they had before
        /// it, kept from the last frame - laid over itself frame after frame it turned the body round and round)
        static void HunchReset(Foe f)
        {
            var hb = f.ch.human;
            if (f.hunchRest == null) { f.hunchRest = new Quaternion[HUNCH_B.Length]; for (int i = 0; i < HUNCH_B.Length; i++) { var b = hb.Bone(HUNCH_B[i]); f.hunchRest[i] = b != null ? b.localRotation : Quaternion.identity; } }
            if (f.hunchSet == null) f.hunchSet = new Quaternion[HUNCH_B.Length];
            for (int i = 0; i < HUNCH_B.Length; i++)
            {
                var b = hb.Bone(HUNCH_B[i]); if (b == null) continue;
                // the motion left it as we bent it: put back what it was before the bend
                if (f.hunchOn) b.localRotation = f.hunchPre[i];
            }
        }
        static void Hunch(Foe f)
        {
            var hb = f.ch.human; var ax = f.ch.go.transform.right; float k2 = f.Boss ? 0.8f : 1f;
            if (f.hunchPre == null) f.hunchPre = new Quaternion[HUNCH_B.Length];
            for (int i = 0; i < HUNCH_B.Length; i++)
            {
                var b = hb.Bone(HUNCH_B[i]); if (b == null) continue;
                f.hunchPre[i] = b.localRotation;
                b.rotation = Quaternion.AngleAxis(HUNCH_D[i] * k2, ax) * b.rotation;
                f.hunchSet[i] = b.localRotation;
            }
            f.hunchOn = true;
        }
        /// running, a rat drops onto all fours: the back level, the head up, the arms reaching down to the ground and
        /// swinging like front legs (laid over the run of the legs); to fight he stands up on his hind legs again
        void Fours(Foe f, float dist, float dt)
        {
            float sp = f.act.Velocity.magnitude;
            bool fast = sp > f.act.maxSpeed * 0.6f || (f.noticed || f.grabber) && sp > 0.4f || f.fourK > 0.5f && sp > 0.25f;          // (a sneaking walk stays on the hind legs)
            bool on = fast && !f.act.Attacking && f.windT <= 0 && f.guardT <= 0 && f.biteT < 0 && f.kind != "drunk";       // (on all fours but to strike or guard)
            f.fourK = Mathf.MoveTowards(f.fourK, on ? 1 : 0, dt / (on ? 0.25f : 0.18f));
            if (f.fourK < 0.01f) return;
            float q = Mathf.SmoothStep(0, 1, f.fourK);
            f.fourPh += dt * sp / 1.5f;                     // a stride of 1.5 m
            var tr = f.ch.go.transform; var hb = f.ch.human; Vector3 ax = tr.right, fw = tr.forward;
            void B(string n, float deg) { var b = hb.Bone(n); if (b != null) b.rotation = Quaternion.AngleAxis(deg * q, ax) * b.rotation; }
            B("spine04", 16); B("spine03", 16); B("spine01", 12); B("neck01", -26); B("head", -16);
            foreach (var side in new[] { "L", "R" })
            {
                float sw = Mathf.Sin((f.fourPh + (side == "L" ? 0.5f : 0f)) * Mathf.PI * 2);
                var d = (-Vector3.up + fw * (0.25f + 0.45f * sw)).normalized;
                Transform u = hb.Bone("upperarm01." + side), lo = hb.Bone("lowerarm01." + side), w = hb.Bone("wrist." + side);
                if (u == null || lo == null || w == null) continue;
                var cu = (lo.position - u.position).normalized; u.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cu, d), q) * u.rotation;
                var cl = (w.position - lo.position).normalized; var dl = (d + fw * (sw < 0 ? 0.25f : -0.1f)).normalized;
                lo.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cl, dl), q) * lo.rotation;
            }
            tr.position = f.p + Vector3.down * (0.1f * q);
        }
        const int TAIL_N = 10;
        /// a rat's body language, laid over the motion: low on bent, heel-raised legs; the forearms held up before the
        /// chest like a rodent's front paws, the hands hanging; a nervous head that jerks round and holds, sniffs, looks
        /// over the shoulder, and washes the snout with both paws; curling up under the forearms to guard; jerking back
        /// when hit. Sharp starts and stops, no easing.
        void RatBody(Foe f, float dist, float dt)
        {
            var tr = f.ch.go.transform; var hb = f.ch.human;
            Hunch(f);
            // where the feet are before the body is lowered (they stay there: the knees bend instead)
            Transform[] hipB = new Transform[2], kneeB = new Transform[2], footB = new Transform[2];
            for (int s = 0; s < 2; s++)
            {
                string sd = s == 0 ? "L" : "R";
                hipB[s] = hb.Bone("upperleg01." + sd); kneeB[s] = hb.Bone("lowerleg01." + sd); footB[s] = hb.Bone("foot." + sd);
                if (footB[s] != null) f.feetA[s] = footB[s].position;
            }
            Fours(f, dist, dt);
            bool drunk = f.kind == "drunk";
            if (drunk) { RatTail(f, dt); return; }
            Vector3 ax = tr.right, fw = tr.forward, up = Vector3.up;
            float sp = f.act.Velocity.magnitude, four = Mathf.SmoothStep(0, 1, f.fourK), stand = 1 - four;
            bool atk = f.act.Attacking || f.windT > 0, curl = f.guardT > 0 && !f.Boss, cut = f.act.InCut;
            // hit: a jerk back, the tail lashing
            if (f.stagger > f.lastStag + 0.05f)
            {
                f.jerk = 1;
                if (f.tailQ != null) { float sg = Random.value < 0.5f ? -1 : 1; for (int i = 1; i <= TAIL_N; i++) f.tailQ[i] -= ax * (sg * 0.07f * i / TAIL_N); }
            }
            f.lastStag = f.stagger; f.jerk = Mathf.MoveTowards(f.jerk, 0, dt * 4);
            // -- the legs: crouched low, coiled lower to spring (the wind-up, a dodge), half up in the blow
            float cr = f.Boss ? 0.06f : 0.16f;
            if (curl) cr += 0.1f;
            if (f.leapT > 0) cr += 0.08f;
            if (f.windT > 0) cr *= 1.35f; else if (f.act.Attacking) cr *= 0.45f;
            f.crouch = Mathf.MoveTowards(f.crouch, cr * stand, dt * 1.6f);
            float heel = (f.Boss ? 0.03f : 0.06f) * stand;
            tr.position += Vector3.down * f.crouch;
            for (int s = 0; s < 2; s++)
            {
                if (hipB[s] == null || kneeB[s] == null || footB[s] == null) continue;
                var fq = footB[s].rotation;
                LegIK(hipB[s], kneeB[s], footB[s], f.feetA[s] + up * heel, fw + ax * (s == 0 ? -0.2f : 0.2f));
                footB[s].rotation = Quaternion.AngleAxis(32 * heel / 0.06f, ax) * fq;          // up on the toes
            }
            // -- the nervous head (not the chief: he does not fidget)
            if (!f.Boss)
            {
                f.fidT -= dt;
                if (f.fidT <= 0)
                {
                    if (f.fid != 0 || f.lookT != 0) { f.fid = 0; f.lookT = 0; f.fidT = cut ? 0.25f + 0.4f * Random.value : 0.4f + 1.2f * Random.value; }
                    else if (f.noticed) { f.lookT = (Random.value < 0.5f ? -1 : 1) * (8 + 10 * Random.value); f.fidT = 0.15f + 0.25f * Random.value; }
                    else
                    {
                        float r = Random.value; bool still = sp < 0.2f && !cut;
                        if (r < 0.45f || cut || sp > 1.5f) { f.fid = 1; f.lookT = (Random.value < 0.5f ? -1 : 1) * (sp > 1.5f ? 30 : 45 + 45 * Random.value); f.fidT = 0.35f + 0.8f * Random.value; }
                        else if (r < 0.68f) { f.fid = 2; f.fidT = 0.9f + 0.8f * Random.value; }
                        else if (r < 0.84f && still) { f.fid = 3; f.fidT = 1.6f + 1.2f * Random.value; }
                        else { f.fid = 4; f.lookT = (Random.value < 0.5f ? -1 : 1) * 120; f.fidT = 0.6f + 0.5f * Random.value; }
                    }
                }
                if (f.fid == 3 && (sp > 0.3f || atk || f.noticed)) { f.fid = 0; f.fidT = 0.3f; }
            }
            f.lookY = Mathf.MoveTowards(f.lookY, f.lookT, 900 * dt);          // a snap, then a hold
            // -- the arms: the paws before the chest; washing; curled up under the forearms
            bool free = !atk && !cut && !f.Boss && f.grabbed == null;
            f.pawK = Mathf.MoveTowards(f.pawK, free && !curl ? stand : 0, dt * 5);
            f.washK = Mathf.MoveTowards(f.washK, f.fid == 3 ? 1 : 0, dt * 4);
            f.curlK = Mathf.MoveTowards(f.curlK, curl ? 1 : 0, dt * 9);
            float pw = f.pawK * (1 - f.curlK);
            if (pw > 0.01f || f.curlK > 0.01f)
                foreach (var side in new[] { "L", "R" })
                {
                    Transform u = hb.Bone("upperarm01." + side), lo = hb.Bone("lowerarm01." + side), w = hb.Bone("wrist." + side);
                    if (u == null || lo == null || w == null) continue;
                    var sv = ax * (side == "L" ? -1 : 1);
                    float rub = Mathf.Sin(f.t * 16 + (side == "L" ? 0 : 3.1f));
                    Vector3 du = Vector3.Lerp((-up * 0.85f + fw * 0.45f + sv * 0.12f).normalized, (-up * 0.35f + fw * 0.9f + sv * 0.1f).normalized, f.washK);
                    Vector3 dl = Vector3.Lerp((fw * 0.75f + up * 0.35f - sv * 0.25f).normalized, (up * 0.95f + fw * (0.05f + 0.15f * rub) - sv * 0.3f).normalized, f.washK);
                    du = Vector3.Slerp(du, (fw * 0.7f + up * 0.55f + sv * 0.2f).normalized, f.curlK);          // forearms over the head
                    dl = Vector3.Slerp(dl, (-sv * 0.85f + up * 0.35f + fw * 0.1f).normalized, f.curlK);
                    float k = Mathf.Max(pw, f.curlK);
                    var cu = (lo.position - u.position).normalized; u.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cu, du), k) * u.rotation;
                    var cl = (w.position - lo.position).normalized; lo.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cl, dl), k) * lo.rotation;
                    w.rotation = Quaternion.AngleAxis(70 * pw * (1 - f.washK), ax) * w.rotation;          // the hands hang
                }
            // -- the spine and the head: the curl, the jerk back, the sniff, the wash, the look round
            void B(string n, float deg, Vector3 axis) { if (Mathf.Abs(deg) < 0.01f) return; var b = hb.Bone(n); if (b != null) b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
            float sniff = f.fid == 2 ? 1 : 0;
            B("spine03", 12 * f.curlK - 16 * f.jerk, ax); B("spine01", 8 * f.curlK - 10 * f.jerk, ax);
            B("head", 22 * f.curlK + 18 * f.washK - 22 * sniff + sniff * 4 * Mathf.Sin(f.t * 45) + f.jerk * 10 * Mathf.Sin(f.t * 60), ax);
            B("neck01", -10 * sniff, ax);
            float ly = f.lookY;
            B("spine03", ly * 0.25f, up); B("neck01", ly * 0.35f, up); B("head", ly * 0.4f, up);
            RatTail(f, dt);
        }
        static void LegIK(Transform hip, Transform knee, Transform foot, Vector3 target, Vector3 pole)
        {
            Vector3 hp = hip.position, kp = knee.position, ap = foot.position;
            float l1 = (kp - hp).magnitude, l2 = (ap - kp).magnitude; if (l1 < 1e-4f || l2 < 1e-4f) return;
            Vector3 toT = target - hp; float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.995f); toT.Normalize();
            Vector3 perp = pole - toT * Vector3.Dot(pole, toT); if (perp.sqrMagnitude < 1e-8f) return; perp.Normalize();
            float a = Mathf.Acos(Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1));
            Vector3 nk = hp + toT * (Mathf.Cos(a) * l1) + perp * (Mathf.Sin(a) * l1);
            hip.rotation = Quaternion.FromToRotation((kp - hp).normalized, (nk - hp).normalized) * hip.rotation;
            Vector3 kp2 = knee.position, ap2 = foot.position;
            knee.rotation = Quaternion.FromToRotation((ap2 - kp2).normalized, (hp + toT * d - kp2).normalized) * knee.rotation;
        }
        /// the tail: each joint pulled toward its place (stiff at the root, loose at the tip, so the tip lags and
        /// lashes), drooping to the floor at rest, straight out behind at a run; kept above the ground
        void RatTail(Foe f, float dt)
        {
            if (f.tailB == null || f.tailRoot == null || dt <= 0) return;
            var tr = f.ch.go.transform; int N = TAIL_N;
            Vector3 root = f.tailRoot.TransformPoint(f.tailOff);
            Vector3 runDir = (-tr.forward * 0.985f + Vector3.up * 0.17f).normalized;
            float runK = Mathf.Clamp01(f.act.Velocity.magnitude / Mathf.Max(0.1f, f.act.maxSpeed * 0.7f)) * (f.Dead ? 0 : 1);
            float ground = f.p.y + 0.025f;
            bool fresh = f.tailP == null || (f.tailP[0] - root).sqrMagnitude > 1f;
            if (fresh) { f.tailP = new Vector3[N + 1]; f.tailQ = new Vector3[N + 1]; }
            float kRoot = 1 - Mathf.Exp(-dt * 24), kTip = 1 - Mathf.Exp(-dt * 4.5f);
            for (int i = 0; i <= N; i++)
            {
                float u = i / (float)N;
                Vector3 rest = tr.rotation * f.tailRest[i], run = runDir * (f.tailSeg * i) + tr.right * (0.04f * u * Mathf.Sin(f.t * 9 + i * 0.7f));
                Vector3 tgt = root + Vector3.Lerp(rest, run, runK) + tr.right * (0.03f * u * Mathf.Sin(Time.time * 1.7f + i * 0.5f));
                if (fresh) { f.tailP[i] = f.tailQ[i] = tgt; continue; }
                if (i == 0) { f.tailP[0] = f.tailQ[0] = root; continue; }
                Vector3 v = f.tailP[i] - f.tailQ[i]; f.tailQ[i] = f.tailP[i];
                f.tailP[i] += v * 0.9f + Vector3.down * (2f * dt * dt);
                f.tailP[i] += (tgt - f.tailP[i]) * Mathf.Lerp(kRoot, kTip, u);
            }
            for (int it = 0; it < 2; it++)
                for (int i = 1; i <= N; i++)
                {
                    var d = f.tailP[i] - f.tailP[i - 1]; float m = d.magnitude;
                    if (m > 1e-5f) f.tailP[i] = f.tailP[i - 1] + d * (f.tailSeg / m);
                    if (f.tailP[i].y < ground) f.tailP[i].y = ground;
                }
            for (int i = 0; i <= N; i++)
            {
                var b = f.tailB[i]; b.position = f.tailP[i];
                int a0 = Mathf.Min(i, N - 1);
                Vector3 restD = tr.rotation * (f.tailRest[a0 + 1] - f.tailRest[a0]), curD = f.tailP[a0 + 1] - f.tailP[a0];
                b.rotation = (curD.sqrMagnitude > 1e-8f && restD.sqrMagnitude > 1e-8f ? Quaternion.FromToRotation(restD, curD) : Quaternion.identity) * tr.rotation;
            }
        }
        /// a long dash to a point (the chief): in a set time, from where he stands
        void DashTo(Foe f, Vector3 to, float time)
        {
            var d = new Vector2(to.x - f.p.x, to.z - f.p.z); var c = FoeCollide(f, new Vector2(f.p.x, f.p.z) + d);
            f.dFrom = f.p; f.dTo = new Vector3(c.x, 0, c.y); f.dDur = time; f.dT = 0; f.leapT = 0;
            SpawnPuff(f.p + Vector3.up * 0.5f, 0.06f, Vector3.zero, 0.5f); Sound("cloth", 0.6f, f.p);
        }
        void Leap(Foe f, Vector2 d, float sp) { f.leapV = d.normalized * sp; f.leapT = 0.28f; SpawnPuff(f.p + Vector3.up * 0.3f, 0.04f, Vector3.zero, 0.4f); Sound("cloth", 0.5f, f.p); }

        void Bite(Foe f, float dist, Vector2 toH, float dt, LanTransport.Message remote)
        {
            if (f.biteT < 0) return;
            f.biteT -= dt; if (f.biteT > 0) return; f.biteT = -1;
            if (remote!=null)
            {
                if (dist<=1.2f) LanEnemyStrike(f,remote,f.Boss ? 7 : 5);
                return;
            }
            if (dist > 1.2f || hp <= 0 || respawnT > 0 || dashT < DASH_T + 0.15f) return;
            if (BlockHit(-toH/Mathf.Max(dist,.01f))) { Sound("block_clash", 0.5f, f.p); f.stagger = 0.4f; return; }
            Sound("hit_flesh", 0.6f, f.p); Damage(f.Boss ? 7 : 5,f.p,f.Boss);
        }
        /// his blow reaches the hero: a guard facing it turns it (the chief's second blow of a combination breaks through),
        /// the dash goes under it
        void StrikeHero(Foe f, float dist, Vector2 toH, LanTransport.Message remote)
        {
            if (!f.act.Cutting || f.swingHit || remote==null && (hp <= 0 || respawnT > 0)) return;
            float reach = f.act.Reach * (f.Boss ? 1.15f : f.kind == "zombie" ? 1f : 0.85f);
            var fwd = new Vector2(Mathf.Sin(f.act.heading), Mathf.Cos(f.act.heading));
            if (dist > reach || Vector2.Dot(fwd, toH / Mathf.Max(dist, 0.01f)) < 0.3f) return;
            f.swingHit = true;
            if (remote!=null) { LanEnemyStrike(f,remote,f.kind=="zombie" ? 10 : 8); return; }
            if (dashT < DASH_T + 0.15f) return;           // under the dash
            bool blocked = BlockHit(-toH/Mathf.Max(dist,.01f));
            int dmg = f.kind == "zombie" ? 10 : 8;
            if (blocked)
            {
                Sound("block_clash", 0.7f, f.p);
                if (!Flanking && f.Boss && f.combo == 0 && f.cd < 0.5f) { Damage(dmg / 2,f.p); }      // the last of a combination: through the guard
                else if (!f.Boss) f.stagger = 0.5f;
                return;
            }
            Damage(dmg,f.p,f.Boss);
        }
        /// the hero's blade on the creatures
        void HeroHitsFoes()
        {
            var L = loc as StoryLocation; if (L == null || !player.Cutting) return;
            var hf = new Vector2(Mathf.Sin(player.heading), Mathf.Cos(player.heading));
            Vector3 impact=pos;
            float closest=float.MaxValue;
            for (int i = 0; i < foes.Count; i++)
            {
                var f = foes[i]; if (f.L != L || f.Dead || f.grabber || Flanking && f.kind=="drunk" || player.atkHits.Contains(1000 + i)) continue;
                var d = new Vector2(f.p.x - pos.x, f.p.z - pos.z); float dist = d.magnitude;
                var toward = d / Mathf.Max(dist,.01f);
                float reach = player.Reach + (f.Boss ? .15f : 0f);
                if (campaignMount != null)
                {
                    reach += .34f;
                    float front = Vector2.Dot(hf,toward);
                    float flank = Vector2.Dot(new Vector2(hf.y,-hf.x),toward)*player.MountedCutSide;
                    if (front < -.31f || (flank < .18f && front < .66f)) continue;
                }
                else if (Vector2.Dot(hf,toward) < .3f && !player.Around) continue;
                if (dist > reach || (Flanking || L.gridCollide) && !L.SightW(pos,f.p)) continue;
                if(dist<closest) { closest=dist;impact=f.p; }
                player.atkHits.Add(1000 + i);
                if (LanSimulatesArea) HitStoryFoe(f,pos,StrongHit(cfg.weapon=="none" ? 6 : 10));
                else LanSendAction("strike",f.id,StrongHit(cfg.weapon=="none"?6:10));
            }
            if(Flanking || closest==float.MaxValue || !player.atkHits.Add(-6000)) return;
            float radius=player.Reach+(campaignMount!=null?.34f:0);
            for(int i=0;i<foes.Count;i++)
            {
                var f=foes[i];
                if(f.L!=L || f.Dead || f.grabber || f.kind=="drunk" || player.atkHits.Contains(1000+i)) continue;
                var d=new Vector2(f.p.x-pos.x,f.p.z-pos.z);
                if(d.sqrMagnitude>(radius+.65f)*(radius+.65f)) continue;
                var gap=new Vector2(f.p.x-impact.x,f.p.z-impact.z);
                int damage=RatMazePlan.SweepDamage(false,player.Around,Vector2.Dot(hf,d.normalized),d.magnitude,radius,
                    gap.sqrMagnitude,!L.gridCollide || L.SightW(pos,f.p),!L.gridCollide || L.SightW(impact,f.p));
                if(damage==0) continue;
                player.atkHits.Add(1000+i);
                if(LanSimulatesArea) HitStoryFoe(f,pos,StrongHit(cfg.weapon=="none"?4:damage));
                else LanSendAction("strike",f.id,StrongHit(cfg.weapon=="none"?4:damage));
            }
        }

        void HitStoryFoe(Foe f,Vector3 attacker,int dmg)
        {
            var d=new Vector2(f.p.x-attacker.x,f.p.z-attacker.z);
            float dist=d.magnitude;
            if (f.leapT > 0.1f) return;                // he is out of the way
            if (f.kind == "drunk")
            {
                f.kind = "rat"; f.sleeping = false; f.act.StopCut();
                f.ch.go.transform.rotation = Quaternion.Euler(0, f.act.heading * Mathf.Rad2Deg, 0);
            }          // you hit him, he fights
            var ff = new Vector2(Mathf.Sin(f.act.heading), Mathf.Cos(f.act.heading));
            if (f.act.guardHeld && Vector2.Dot(ff, -d / Mathf.Max(dist, 0.01f)) > 0.3f)
            {   // parried: steel on steel, and he answers at once
                Sound("block_clash", 0.9f, f.p); SpawnPuff((f.p + attacker) / 2 + Vector3.up * 1.2f, 0.03f, Vector3.up, 0.3f);
                f.guardT = 0; f.act.guardHeld = false;
                if (f.parryRiposte || !f.Boss) { f.cd = 0; f.combo = 1; f.act.StartAttack(); f.swingHit = false; }      // parried: answered at once
                else f.cd = 0.3f;                                                                                       // only blocked
                player.combatT = Mathf.Max(player.combatT, 1);
                return;
            }

            f.hp -= dmg; f.stagger = f.Boss ? 0.12f : 0.35f; Sound("hit_flesh", 0.7f, f.p);
            if (dmg > 0 && f.IsHostileRat && Random.value < RatPainChance)
                RatVoice("ratPain", f.p);
            if (!f.noticed) Notice(f, hit: true);
            if (f.Boss) mind.Hit();
            f.lastSeen = attacker; f.seenT = 0;
            CheckFoeDeath(f);
        }
        // Periodic damage bypasses guard and never replays a hit or starts a
        // second stagger. Undead fortitude and story deaths still apply.
        void CheckFoeDeath(Foe f)
        {
            if (f.Dead && f.kind == "zombie" && !f.fortitudeUsed && Random.value < 0.5f)
            {   // undead fortitude: it should be down, and it is not (once)
                f.fortitudeUsed = true; f.hp = 1; f.stagger = 1.2f; Bark(f.ch.go.transform, "zombie_moan"); return;
            }
            if (f.Dead) Die(f);
            if (f.Boss && !f.Dead && !f.raged && f.hp <= f.maxHp * 0.5f)
            {
                f.raged = true;
                f.parryCd = 0;
                if (f.id == AwakeningBoss) Play("boss_rage");
            }
        }
        void Die(Foe f)
        {
            f.effects=default;
            BestMark(f.kind, true);
            f.ch.go.transform.position = f.p;          // (out of the crouch: he falls from where he stands)
            f.deadT = 0;
            f.act.guardHeld = false; f.act.atkHeld = false;
            f.act.ResetSim();
            f.act.PlayCut("die", false, false, 1, true);
            SpawnPuff(f.p + Vector3.up * 0.8f, 0.06f, Vector3.up * 0.4f, 0.8f);
            Sound("plates", 0.6f, f.p);
            if (f.id == AwakeningBoss && !LanGuestOnly && !sDone.Contains("boss_dead")) lastChief = f;
            if (f.Boss) { Play("boss_dead"); autoAfterScene = true; }
        }
        /// he falls (backwards, with a twist) and stays where he fell
        void DeadPose(Foe f, float dt)
        {
            if (f.deadT > 3.5f) return;                  // lying still: nothing more to move
            f.deadT += dt;
            f.act.Locomotion(dt, null, 0, null, new Vector2(f.p.x, f.p.z), null); f.act.Animate(tNow, dt);
            if (f.bones != null) f.bones.Follow();
            LayDownGear(f);
            RatTail(f, dt);
        }
        Vector2? StoryNearest(Vector2? best, ref float bd)
        {
            var L = loc as StoryLocation; if (L == null) return best;
            foreach (var f in foes)
            {
                if (f.L != L || f.Dead || f.kind == "drunk") continue;
                float d = new Vector2(f.p.x - pos.x, f.p.z - pos.z).magnitude; if (d < bd) { bd = d; best = new Vector2(f.p.x, f.p.z); }
            }
            return best;
        }

        void UpdateFolk(float dt)
        {
            var L = loc as StoryLocation; if (L == null) return;
            foreach (var p in folk)
            {
                if (p.L != L) continue;
                var toH = new Vector2(pos.x - p.p.x, pos.z - p.p.z); float d = toH.magnitude;
                float want = p.faceT > 0 || d < 3 ? Mathf.Atan2(toH.x, toH.y) : p.yaw; p.faceT -= dt;
                p.act.heading = Mathf.LerpAngle(p.act.heading * Mathf.Rad2Deg, want * Mathf.Rad2Deg, dt * 3) * Mathf.Deg2Rad;
                Vector2? route = null;
                if (p.patrol && d >= 1.7f && p.faceT <= 0)
                {
                    if ((p.destination-p.p).sqrMagnitude < .25f && (p.pause -= dt) <= 0f)
                    {
                        bool atHome = (p.p-p.home).sqrMagnitude < .45f;
                        p.destination = atHome ? p.home + new Vector3(Mathf.Sin(p.yaw), 0, Mathf.Cos(p.yaw))*2.2f : p.home;
                        p.pause = 2f + Mathf.Abs(Mathf.Sin(p.yaw))*3f;
                        if (!L.Walk(L.ToMap(p.destination)) || !L.SightW(p.p, p.destination)) p.destination = p.home;
                    }
                    var delta = new Vector2(p.destination.x-p.p.x, p.destination.z-p.p.z);
                    if (delta.sqrMagnitude > .25f) route = delta.normalized;
                }
                var at = new Vector2(p.p.x, p.p.z);
                p.act.noLock = false;
                p.act.tavernDancer=p.drunk && L.inn!=null && sDir==null && p.faceT<=0;
                var step = p.act.Locomotion(dt, route, route.HasValue ? .73f : 0f, null, at,
                    next => L.CollideNoClampW(next, .26f));
                if (route.HasValue)
                {
                    var q = L.CollideNoClampW(at + step, .26f);
                    if ((q-at).sqrMagnitude < .0000002f)
                    {
                        p.destination = p.p;
                        p.pause = 3f;
                    }
                    else
                    {
                        p.p = L.OnGround(q.x, q.y);
                        p.ch.go.transform.position = p.p;
                    }
                }
                p.ch.go.transform.rotation = Quaternion.Euler(0, p.act.heading * Mathf.Rad2Deg, 0);
                p.act.Animate(tNow, dt);
                p.barkT -= dt;
                if (p.scene != null && d < 2.4f && p.barkT <= 0 && sDir == null) { p.barkT = 25; Bark(p.ch.go.transform, p.scene); }
            }
        }
        void UpdateChests(float dt)
        {
            var L = loc as StoryLocation; if (L == null) return;
            foreach (var c in chests)
            {
                if (c.L != L) continue;
                if (c.open)
                {
                    if (c.lid == null) c.go.SetActive(false);
                    else
                    {
                        c.openT = Mathf.Min(1, c.openT + dt * 2.5f);
                        c.lid.transform.localRotation = Quaternion.Euler(-100 * Mathf.SmoothStep(0, 1, c.openT), 0, 0);
                    }
                    continue;
                }
                if (new Vector2(c.p.x - pos.x, c.p.z - pos.z).magnitude > 1.3f || hp <= 0) continue;
                if (LanSimulatesArea) OpenStoryChest(c,true);
                else if (!lanPendingLoot.TryGetValue(c.id,out var last) || Time.unscaledTime-last>.7f)
                {
                    lanPendingLoot[c.id]=Time.unscaledTime;
                    LanSendAction("loot",c.id);
                }
            }
        }

        string OpenStoryChest(Chest c,bool award)
        {
            c.open=true;
            savedOpenChests.Add(c.id);
            string item;
            if (c.lid==null)
            {
                c.go.SetActive(false);
                Sound("cloth",.5f,c.p);
                item=c.name;
            }
            else
            {
                Sound("door_open",.5f,c.p);
                if (c.name.Contains("оружием")) item="@sword";
                else if (c.name.Contains("Зелья")) item="@restore";
                else if (c.name.Contains("шлемом")) item="Шлем крысолюдов";
                else if (c.name.Contains("драгоценност")) item="Драгоценности";
                else if (c.name.Contains("алкогол")) item="Бутыль крысиного пойла";
                else item="Вещица из трактира";
            }
            if (award)
            {
                if (lan!=null) LanReward(new LanTransport.Message { region=LanRegion,text=item });
                else if (item=="@restore") { RestoreBody(); ShowToast("Зелья: доспех цел, целостность 100%"); }
                else if (item=="@sword") ReceiveCaveSword();
                else
                {
                    inventory.Add(item);
                    ShowToast("Подобрано: "+item);
                }
            }
            return item;
        }
        void ReceiveCaveSword()
        {
            if (cfg.weapon == "none") SetWeapon("sword");
            else inventory.Add("Меч");
            ShowToast("Подобрано: Меч");
        }

        float awakeningFlashUntil;

        void UpdateSkull(float dt)
        {
            if (skullGo == null || !skullGo.activeSelf) return;
            skullYaw = Mathf.MoveTowardsAngle(skullYaw, skullYawT, dt * 70);
            skullGo.transform.rotation = Quaternion.Euler(0, skullYaw, 0);
        }
        bool NearSkull() { return skullGo != null && skullGo.activeSelf && loc == skullL && !LivingBoss(skullL) && new Vector2(skullGo.transform.position.x - pos.x, skullGo.transform.position.z - pos.z).magnitude < 1.6f; }
        void TakeSkull()
        {
            if (sHasSkull) return;
            GiveYorick();
            ShowToast("Череп Ёрика теперь с тобой");
            Sound("cloth", 0.5f, pos);
            if (string.IsNullOrEmpty(storyCampaign.yorickArrival)) return;
            if (sDir == null) player.PlayCut("pickup");
            sFlags.Add(YorickTravelPending);
            Play("skull");
            AutoSave(true);
        }

        void TravelWithYorick()
        {
            // Includes saves made between picking up the skull and activating it in older builds.
            if (loadBusy || passCd > 0 || !sFlags.Contains(YorickTravelPending) || hp <= 0 || sDir != null) return;
            GiveYorick();
            passCd = 1.5f;
            WithStoryLocation(storyCampaign.yorickArrival, meadow =>
            {
                sFlags.Remove(YorickTravelPending);
                player.StopCut();
                if (portalTransit) StoryGo(meadow, meadow.SpawnW, Mathf.PI * .5f);
                else Reprint(() => StoryGo(meadow, meadow.SpawnW, Mathf.PI * .5f));
                awakeningFlashUntil = Time.unscaledTime + .45f;
                sFlags.Remove("q001_activate");
                if (sFlags.Add("q001_complete"))
                {
                    inventory.Add("Разряженный камень телепортации");
                    inventory.Add("Разряженный камень телепортации");
                    if (!portalTransit || portalSkipped) Play("yorick_arrival");
                    QuestAnnounce("Q-001 · Пробуждение выполнено");
                }
                if (portalTransit) StartMeadowShot(meadow);
                autoT = 0;
                AutoSave(true);
            });
        }

        MeadowSign shownMeadowSign;

        /// the trigger points of the map: a scene plays when the hero comes near (once)
        void StoryTriggers()
        {
            var L = loc as StoryLocation; if (L == null) return;
            var sign = L.ClosestMeadowSign(pos);
            if (sign != shownMeadowSign)
            {
                shownMeadowSign = sign;
                if (sign != null) ShowToast(sign.Label(sceneCam));
            }
            var m = L.ToMap(pos);
            foreach (var e in storyCampaign.story.ents)
            {
                if (e.type != "trigger" || e.location != L.region) continue;
                var tw = L.ToWorld(e.p); if ((new Vector2(tw.x - pos.x, tw.z - pos.z)).magnitude > (L.inn != null ? 2.5f : 4.5f)) continue;
                if (e.name.Contains("трактире")) Play("tavern_argument");
            }
            // the arena: the chief sees the hero come in
            foreach (var c in L.Arenas) if ((m - c.c).magnitude < c.r - 1.5f) foreach (var f in foes) if (f.Boss && !f.Dead && !f.noticed && f.L == L) Notice(f);
        }

        // ================= scenes =================
        class DLine { public int branch; public string who, text, act; public string[] choice; }
        class DScene { public string id, title; public int tier; public bool gameLeads; public readonly List<DLine> lines = new List<DLine>(); }
        readonly Dictionary<string, DScene> scenes = new Dictionary<string, DScene>();
        void LoadScenes()
        {
            scenes.Clear();
            var ta = Resources.Load<TextAsset>("Story/dialogues"); if (ta == null) { Debug.LogWarning("Нет диалогов"); return; }
            DScene cur = null;
            foreach (var raw in ta.text.Split('\n'))
            {
                var l = raw.TrimEnd('\r').Trim(); if (l.Length == 0 || l.StartsWith("#")) continue;
                if (l.StartsWith("==="))
                {
                    var p = l.Substring(3).Split('|');
                    cur = new DScene { id = p[0].Trim(), tier = p.Length > 1 ? (int)char.GetNumericValue(p[1].Trim()[1]) : 1, gameLeads = p.Length > 2 && p[2].Trim() == "B", title = p.Length > 3 ? p[3].Trim() : "" };
                    scenes[cur.id] = cur; continue;
                }
                if (cur == null) continue;
                var dl = new DLine();
                if (l.StartsWith("[")) { int e = l.IndexOf(']'); int.TryParse(l.Substring(1, e - 1), out dl.branch); l = l.Substring(e + 1).Trim(); }
                if (l.StartsWith("@")) dl.act = l.Substring(1).Trim();
                else if (l.StartsWith("?")) { var p = l.Substring(1).Split('|'); dl.choice = new string[p.Length]; for (int i = 0; i < p.Length; i++) dl.choice[i] = p[i].Trim(); }
                else { int c = l.IndexOf(':'); if (c > 0 && c < 40) { dl.who = l.Substring(0, c).Trim(); dl.text = l.Substring(c + 1).Trim(); } else dl.text = l; }
                cur.lines.Add(dl);
            }
        }
        // the director: one scene of T1-T3 at a time (the rest wait their turn); T0 lines over heads, any number
        class Running { public DScene s; public int ix = -1, chosen, tier; public float lineT, dur; public DLine line; public bool choosing, waitCut; public float choiceT; }
        Running sDir; readonly Queue<string> queue = new Queue<string>();
        class BarkLine { public Transform at; public string who, text; public float t, dur; }
        readonly List<BarkLine> barks = new List<BarkLine>();
        float letter;      // the black bars of a full scene, 0..1

        void Play(string id)
        {
            if (LanGuestOnly) return;
            DScene s; if (!scenes.TryGetValue(id, out s) || sDone.Contains(id)) return;
            if (s.tier == 0) { sDone.Add(id); return; }
            sDone.Add(id);
            if (sDir != null) { queue.Enqueue(id); return; }
            AutoSave();                    // (at the start of a scene)
            sDir = new Running { s = s, tier = s.tier }; BeginChiefScene(); Next();
        }
        void DialogueMotion(DLine line,float seconds,Transform source=null)
        {
            if(string.IsNullOrEmpty(line.who)) return;
            Folk speaker=null;
            float best=float.PositiveInfinity;
            foreach(var who in folk)
            {
                if(who.L!=loc || (source!=null ? who.ch.go.transform!=source : who.name!=line.who)) continue;
                float dist=(who.p-pos).sqrMagnitude;
                if(dist<best) { speaker=who; best=dist; }
            }
            if(speaker==null) return;
            speaker.faceT=Mathf.Max(speaker.faceT,seconds);
            string words=line.text.ToLowerInvariant();
            Take cue=words.Contains("садись") || words.Contains("слушай") || words.Contains("вон") ?
                Take.Guide : words.Contains("спасибо") || words.Contains("бесплатно") ? Take.Bow :
                words.Contains("!") ? Take.Wave : words.Contains("?") ? Take.Call : Take.Reply;
            speaker.act.Speak(cue,seconds);
        }
        void Bark(Transform at, string id)
        {
            DScene s; if (!scenes.TryGetValue(id, out s)) return;
            foreach (var l in s.lines) if (l.text != null) { DialogueMotion(l,1.6f+.05f*l.text.Length,at); barks.Add(new BarkLine { at = at, who = l.who, text = l.text, dur = 1.6f + 0.05f * l.text.Length }); PlayVoice(l.who, l.text); break; }
        }
        void Next()
        {
            while (true)
            {
                sDir.ix++;
                if (sDir.ix >= sDir.s.lines.Count) { End(); return; }
                var l = sDir.s.lines[sDir.ix];
                if (l.branch != 0 && l.branch != sDir.chosen) continue;
                if (l.act != null)
                {   // a clip waits for the one before it to end (the hero gets up before he looks at his hands)
                    if (l.act.StartsWith("cut") && player.InCut && !player.CutHeld && player.CutProgress < 0.97f) { sDir.ix--; sDir.waitCut = true; return; }
                    Act(l.act); continue;
                }
                sDir.line = l; sDir.lineT = 0;
                if (l.choice != null) { sDir.choosing = true; sDir.choiceT = 0; sDir.dur = 6; return; }
                sDir.dur = 1.4f + 0.055f * l.text.Length * (sDir.tier >= 2 ? 1.1f : 1);
                if (sDir == chiefScene)
                {
                    if (sDir.ix == 0) sDir.dur = SkullShot;
                    else
                    {
                        sDir.dur = SpeechDuration + RunDuration;
                        if (elder) chiefAudio.PlayOneShot(elder);
                    }
                }
                else { DialogueMotion(l,sDir.dur); PlayVoice(l.who, l.text); }
                return;
            }
        }
        void End()
        {
            bool finishPortal = sDir == chiefScene;
            string id = sDir.s.id; sDir = null; autoAfterScene = true;
            if (finishPortal) FinishPortal();
            if (id == "letter")
            {
                sFlags.Add("q001_letter");
                const string item = "Записка из Крысиной пещеры";
                if (!inventory.Contains(item)) inventory.Add(item);
                Play("yorick_call");
            }
            if (queue.Count > 0) { var n = queue.Dequeue(); sDone.Remove(n); Play(n); }
        }
        void Act(string a)
        {
            var p = a.Split(' ');
            switch (p[0])
            {
                case "letterbox": letterOn = p.Length > 1 && p[1] == "on"; break;
                case "cut": if (p.Length > 1) player.PlayCut(p[1], p.Length > 2 && p[2] == "hold"); break;
                case "damage": { int n; if (p.Length > 1 && int.TryParse(p[1], out n)) Damage(n); break; }
                case "face":
                    if (sDir != null && sDir.s.id == "skull" && skullGo != null) { var d = pos - skullGo.transform.position; skullYawT = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
                    else foreach (var f in folk) if (f.L == loc) f.faceT = 30;
                    break;
                case "flag": if (p.Length > 1) sFlags.Add(p[1]); break;
            }
        }
        bool letterOn;
        void SkipScene()
        {
            if (sDir == null) return;
            if (sDir.s.id == "letter" && sDir.chosen == 0) return;
            // the rest of the scene happens at once (its damage, its flags), without the words
            for (int i = sDir.ix + 1; i < sDir.s.lines.Count; i++) { var l = sDir.s.lines[i]; if (l.act != null && (l.branch == 0 || l.branch == sDir.chosen) && !l.act.StartsWith("cut")) Act(l.act); }
            player.StopCut(); letterOn = false; End();
        }
        void UpdateDirector(float dt)
        {
            letter = Mathf.MoveTowards(letter, letterOn && sDir != null ? 1 : 0, dt / 0.5f);
            for (int i = barks.Count - 1; i >= 0; i--) { barks[i].t += dt; if (barks[i].t > barks[i].dur || barks[i].at == null) barks.RemoveAt(i); }
            if (sDir == null) return;
            sDir.lineT += dt;
            if (sDir.waitCut) { if (!player.InCut || player.CutProgress >= 0.97f) { sDir.waitCut = false; Next(); } return; }
            if (sDir.choosing) { if (sDir.s.id != "letter" && sDir.lineT > sDir.dur) Choose(1); return; }
            if (sDir.lineT > sDir.dur) Next();
        }
        void Choose(int n) { if (sDir == null || !sDir.choosing) return; sDir.chosen = n; sDir.choosing = false; Next(); }
        /// a full scene takes the hero; the guided one slows him to a walk
        bool StoryLock() { return story && world && (QuestLocksControls || sDir != null && sDir.tier >= 3); }
        float StoryCapMag(float mag) { if (HeroGrabbed) return 0; return story && sDir != null && sDir.tier == 2 ? Mathf.Min(mag, 1f) : mag; }

        /// once a frame in the world, after the hero has moved
        void StoryUpdate(float dt)
        {
            if (!story || !(loc is StoryLocation)) return;
            StoryLight(false);
            visT -= dt;
            if (visT <= 0)
            {
                visT = ratMaze!=null ? .033f : .1f; var SL = (StoryLocation)loc;
                if (SL.useVis) { Vector4 vr; var tex = SL.VisUpdate(pos, out vr); Shader.SetGlobalTexture("_VisTex", tex); Shader.SetGlobalVector("_VisRect", vr); Shader.SetGlobalFloat("_VisOn", ratMaze!=null?2:1); }
                else Shader.SetGlobalFloat("_VisOn", 0);
            }
            if (armorTest != null) { StoryPassages(dt); return; }
            UpdateAwakening();
            UpdateQuests();
            autoT += dt; if (autoT > 300f) { autoT = 0; AutoSave(); }          // every five minutes
            if (autoAfterScene && sDir == null) { autoAfterScene = false; AutoSave(); }
            HeroHitsFoes(); LanRemotePvP();
            if (LanSimulatesArea) { UpdateFoes(dt); UpdateKnives(dt); UpdateFolk(dt); }
            else LanDrawArea(dt);
            UpdateChests(dt); UpdateSkull(dt);
            if (!LanGuestOnly && !QuestModal) StoryTriggers();
            if (!QuestModal || QuestWalkingTask) StoryPassages(dt);
            if (loadBusy) return;
            if (!LanGuestOnly) { UpdateDirector(dt); TravelWithYorick(); StoryIdleTalk(dt); }
            else LanGuestStoryTravel();
            hero.go.transform.position = pos + Vector3.down * heroSink;
        }

        // ---- on the screen ----
        GUIStyle sSub, sWho, sBark;
        bool GuestLine => LanGuestOnly && LanRegion == lanCaptionRoom && !string.IsNullOrEmpty(lanCaption);
        void Overhead(Rect view, Transform at, string text, float alpha)
        {
            if (at == null || !at.gameObject.activeInHierarchy || string.IsNullOrEmpty(text)) return;
            var v = sceneCam.WorldToViewportPoint(at.position + Vector3.up * 2.15f);
            if (v.z <= 0 || v.x < 0 || v.x > 1 || v.y < 0 || v.y > 1) return;
            float w = Mathf.Min(260*k, safe.width);
            float h = sBark.CalcHeight(new GUIContent(text), w);
            float x = Mathf.Clamp(view.x + v.x*view.width - w/2, safe.x, safe.xMax-w);
            float y = Mathf.Max(safe.y, view.y + (1-v.y)*view.height - h - 4*k);
            var old = GUI.color;
            GUI.color = new Color(1,1,1,alpha);
            GUI.Label(new Rect(x,y,w,h),text,sBark);
            GUI.color = old;
        }

        void EchoDialogue(Rect view, string who, string text)
        {
            if (string.IsNullOrEmpty(who) || who == "Череп" || who == "Ёрик" || who == "Игрок" || who == "Герой" || who == "Письмо") return;
            foreach (var f in folk)
                if (f.L == loc && f.name == who) { Overhead(view, f.ch.go.transform, text, 1); return; }
            foreach (var f in foes)
                if (f.L == loc && !f.gone && (f.name == who || (who == "Босс" && f.Boss)))
                { Overhead(view, f.ch.go.transform, text, 1); return; }
        }

        string Speaker()
        {
            if (!GuestLine) return sDir == null ? null : sDir.choosing ? "Игрок" : sDir.line?.who;
            int split = lanCaption.IndexOf(": ", System.StringComparison.Ordinal);
            return split > 0 ? lanCaption.Substring(0, split) : null;
        }

        void DrawFace(Rect face, AsciiRenderer source)
        {
            if (source?.final == null || Event.current.type != EventType.Repaint) return;
            if (keyMat == null)
            {
                var shader = Shader.Find("Hidden/AsciiHero/Key");
                if (shader != null) keyMat = new Material(shader);
            }
            if (keyMat != null) { keyMat.SetFloat("_KeyAlpha",1); Graphics.DrawTexture(face,source.final,keyMat); }
            else GUI.DrawTexture(face,source.final,ScaleMode.ScaleToFit,true);
        }

        Rect DialogueBox(string who, string message, int shown, bool choice = false)
        {
            bool named = !string.IsNullOrEmpty(who);
            float width = (PortalSpeaking || openingTalk) ? Mathf.Min(550*k, safe.width - 32*k) : Mathf.Min(440*k, safe.width - 410*k);
            bool raised = width < 300*k;
            if (raised) width = Mathf.Min(440*k, safe.width - 24*k);
            float bottom = safe.yMax - (raised ? 182 : magicBanner != null ? 76 : 54)*k;
            if (choice) bottom = safe.yMax - 235*k;
            if (PortalSpeaking || openingTalk) bottom = safe.yMax - 30*k;
            float column = named ? 84*k : 0;
            float tw = width - column - 24*k;
            float th = sSub.CalcHeight(new GUIContent(message), tw);
            float nh = named ? sWho.CalcHeight(new GUIContent(who), column - 6*k) : 0;
            float height = Mathf.Max(70*k, th + 16*k, nh + 54*k);
            var box = new Rect(safe.center.x - width/2, bottom-height, width, height);
            uiRects.Add(box);
            Smoke(box, false, 0, 0.85f);
            if (named)
            {
                float mid = box.x + column/2, top = box.center.y - (48*k+nh)/2;
                var face = new Rect(mid-24*k, top, 48*k, 48*k);
                if (who == "Письмо")
                {
                    var gold = new Color(.90f,.69f,.35f,.86f);
                    Frame(new Rect(mid-13*k, top+6*k, 26*k, 35*k),gold,k);
                    for (int i=0; i<4; i++) Fill(new Rect(mid-9*k,top+(14+i*5)*k,(i==3?10:18)*k,k),gold);
                }
                else if (openingTalk && skullAscii?.final != null)
                {
                    Color previous = GUI.color;
                    GUI.color = previous * new Color(1f, .78f, .32f);
                    GUI.DrawTexture(face, skullAscii.final, ScaleMode.ScaleToFit, false);
                    GUI.color = previous;
                }
                else if (who == ratWho) DrawFace(face, ratAscii);
                else if (portraitWho == who) DrawFace(face, skullAscii);
                GUI.Label(new Rect(box.x+3*k, top+48*k, column-6*k, nh), who, sWho);
            }
            string visible = shown >= message.Length ? message : message.Substring(0,shown);
            GUI.Label(new Rect(box.x+column+12*k, box.center.y-th/2, tw, th+2*k), visible, sSub);
            if (!choice && !openingTalk) EchoDialogue(ViewRect(), who, visible);
            return box;
        }
        void StoryGUI(float W, float H)
        {
            if (!story) return;
            float flash = (awakeningFlashUntil - Time.unscaledTime) / .45f;
            if (flash > 0) Fill(new Rect(0, 0, W, H), new Color(1f, 1f, 1f, flash));
            if (sSub == null || sSub.fontSize != Mathf.RoundToInt(15 * k))
            {
                sSub = new GUIStyle(sSmall) { fontSize = Mathf.RoundToInt(15 * k), wordWrap = true, alignment = TextAnchor.UpperLeft, richText = false }; sSub.normal.textColor = new Color(0.92f, 0.9f, 0.86f);
                sWho = new GUIStyle(sSub) { fontSize = Mathf.RoundToInt(12 * k), alignment = TextAnchor.UpperCenter }; sWho.normal.textColor = new Color(0.78f, 0.55f, 1f);
                sBark = new GUIStyle(sSub) { fontSize = Mathf.RoundToInt(12 * k), alignment = TextAnchor.LowerCenter }; sBark.normal.textColor = new Color(1f, 0.92f, 0.7f);
            }
            var vr = ViewRect();
            if (openingTalk)
            {
                int beat = openingTime < 2.25f ? 0 : openingTime < 4.02f ? 1 : openingTime < 5.85f ? 2 : 3;
                const string call = "Вставай! Вставай! Вставай! Очнись!";
                DialogueBox("Некрок", call, beat == 3 ? call.Length : 8 + 9 * beat);
                return;
            }
            // the black bars
            if (letter > 0) { float bh = H * 0.11f * Mathf.SmoothStep(0, 1, letter); Fill(new Rect(0, 0, W, bh), Color.black); Fill(new Rect(0, H - bh, W, bh), Color.black); }
            // T0 calls belong only to their source, even during another dialogue.
            foreach (var b in barks)
                Overhead(vr, b.at, b.text, Mathf.Clamp01(b.t / .2f) * Mathf.Clamp01((b.dur - b.t) / .4f));
            if (sDir == null && (campaignMount != null || NearbyCampaignMount() != null) &&
                Button(new Rect(W/2-91*k, H*.72f, 182*k, 34*k), campaignMount != null ? "СПЕШИТЬСЯ" : "СЕСТЬ ВЕРХОМ"))
                ToggleCampaignMount();
            if (GuestLine)
            {
                string name = Speaker();
                DialogueBox(name, name == null ? lanCaption : lanCaption.Substring(name.Length+2), int.MaxValue);
                return;
            }
            if (sDir == null || sDir.line == null) return;
            var L2 = sDir.line;
            if (!sDir.choosing)
            {
                int shown = Mathf.Min(L2.text.Length, Mathf.FloorToInt(sDir.lineT * 45));
                if (PortalSpeaking) shown = sDir.lineT < 2.76f ? L2.text.IndexOf('.') + 1 : L2.text.Length;
                var panel = DialogueBox(L2.who, L2.text, shown);
                if (sDir != chiefScene && sDir.tier >= 2 && Tapped(panel)) { if (shown < L2.text.Length) sDir.lineT = L2.text.Length / 45f; else Next(); }
            }
            else
            {
                var q = L2.choice; int n = q.Length - 1; float bw = Mathf.Min(260 * k, (safe.width - 60*k) / Mathf.Max(1, n) - 10 * k);
                var box = DialogueBox("Игрок", q[0], int.MaxValue, true);
                for (int i = 1; i <= n; i++)
                    if (Button(new Rect(safe.center.x - (n * (bw + 10 * k)) / 2 + (i - 1) * (bw + 10 * k), box.yMax + 6 * k, bw, 38 * k), q[i], i == 1)) { Choose(i); return; }
                if (sDir.s.id == "letter") return;
                float left = 1 - sDir.lineT / sDir.dur; Fill(new Rect(safe.center.x - 120 * k, box.yMax + 50 * k, 240 * k * left, 3 * k), new Color(0.78f, 0.55f, 1f, 0.8f));
            }
            if (sDir != null && sDir != chiefScene && sDir.tier >= 3 && (sDir.s.id != "letter" || sDir.chosen != 0) && Button(new Rect(W - safe.x - 150 * k, safe.y + 10 * k, 136 * k, 28 * k), "ПРОПУСТИТЬ", false, sSmallBtn())) SkipScene();
        }
        // the skull in the pocket: a little cloud of its own by the hero, the skull's own render on it
        void PocketSkull(Rect lp, float alpha)
        {
            if (!sHasSkull || alpha < 0.01f) return;
            var r = SkullRect(lp);
            AddPiece(r, r.width / 2, false, 0, alpha);
            if (skullAscii != null && skullAscii.final != null && keyMat != null) { keyMat.SetFloat("_KeyAlpha", alpha); Graphics.DrawTexture(r, skullAscii.final, keyMat); }

        }
        Location mapFor;

        void StoryMapCheck()
        {
            var location = story ? loc as StoryLocation : null;
            if (location == mapFor) return;
            if (mapTex != null) Destroy(mapTex);
            mapTex = location == null ? null : location.DrawLocationMap(out mapWorld);
            mapFor = location;
            mapFollow = true;
        }

        GUIStyle storyMapMarkerStyle;

        void DrawStoryMapMarkers(Rect rect,bool big,Vector2 viewCenter,float viewMpp)
        {
            var location = mapFor as StoryLocation;
            if (location == null) return;

            float radius = Mathf.Max(6,7f*k);
            int fontSize = Mathf.RoundToInt(radius*1.65f);
            var style = storyMapMarkerStyle;
            if (style == null || style.fontSize != fontSize || style.font != sMono.font)
            {
                style = new GUIStyle(sMono) { fontSize = fontSize, alignment = TextAnchor.MiddleCenter };
                style.normal.textColor = Color.white;
                storyMapMarkerStyle = style;
            }

            void Marker(Vector3 point, string symbol, Color color)
            {
                var p = new Vector2(rect.center.x-(point.x-viewCenter.x)/viewMpp,
                    rect.center.y+(point.z-viewCenter.y)/viewMpp);
                if (!rect.Contains(p)) return;
                if (!big)
                {
                    var oval = p-rect.center;
                    if (new Vector2(oval.x/rect.width,oval.y/rect.height).sqrMagnitude > .19f) return;
                }
                var previous = GUI.color;
                color.a = previous.a*uiAlpha;
                GUI.color = color;
                GUI.Label(new Rect(p.x-radius,p.y-radius,2*radius,2*radius),symbol,style);
                GUI.color = previous;
            }

            if(ratMaze!=null)
            {
                for(int i=1;i<=7;i++)
                    Marker(location.ToWorld(RatMaze.Node(i)),i.ToString(),Mats.Hex(i<=ratMaze.progress?0x79ae8au:0xe5c283u));
                return;
            }
            foreach (var passage in location.passages)
                Marker(location.ToWorld(passage.P(location.region)),"+",Mats.Hex(0xf2c36b));
            foreach (var chest in chests)
                if (chest.L == location && !chest.open) Marker(chest.p,"o",Mats.Hex(0xe7a76d));
            foreach (var person in folk)
                if (person.L == location) Marker(person.p,"@",Mats.Hex(0xadd6dd));
            foreach (var foe in foes)
                if (foe.L == location && !foe.Dead && !foe.gone) Marker(foe.p,"x",Mats.Hex(0xcc777a));
            foreach (var pile in location.piles)
                if (!pile.locked && pile.Count > 0) Marker(pile.pos+location.origin,"o",Mats.Hex(0xc9c6ce));
            if (skullL == location && !sHasSkull && skullGo != null)
                Marker(skullGo.transform.position,"o",Mats.Hex(0xc9c6ce));
            location.VisitYardAnimals(p => Marker(p,"*",Mats.Hex(0xddcaab)));
        }

        // ---- a knight who died here: the plate armour of the game lying as it fell on his bones. Each piece of the
        // armour is the hero's own (baked from a knight in the pose of the fall); under it the skeleton - long bones
        // between the joints, ribs, a pelvis, the skull in the helmet. A piece taken (for the limb it covers) shows
        // the bones beneath. ----
        ArmourPile DeadKnight(StoryLocation L, Vector3 w, float yaw, IList<int> have)
        {
            var pile = new ArmourPile { pos = w - L.origin, root = new GameObject("DeadKnight") };
            var P = pile.root.transform; P.SetParent(L.root.transform, false); P.position = w; P.rotation = Quaternion.Euler(0, yaw, 0);
            var ch = Character.Build(new CharConfig { sex = 'm', build = 0, height = 176, armor = "plate", weapon = "none" }, actorMats, "Fallen", true);
            // The worn mesh is one skinned piece. Use the existing segmented
            // version to let picking up a limb actually remove its plates.
            ch.BuildFlightArmour();
            ch.go.transform.position = w; ch.go.transform.rotation = P.rotation;
            var act = new MotionActor(ch); act.PlayCut("die", false, false, 1, true);
            for (int i = 0; i < 100; i++) { act.Locomotion(1 / 30f, null, 0, null, new Vector2(w.x, w.z), null); act.Animate(i / 30f, 1 / 30f); }
            var lob = Character.LimbOfBone(); HumanDB.Load();
            int LimbOf(Transform b) { while (b != null) { int bi; if (HumanDB.BI.TryGetValue(b.name, out bi)) return lob[bi] - 1; b = b.parent; } return -1; }
            var groups = new Transform[5]; Transform torso = new GameObject("Torso").transform; torso.SetParent(P, true);
            for (int l = 0; l < 5; l++) { groups[l] = new GameObject("Limb" + l).transform; groups[l].SetParent(P, true); }
            var skip = new HashSet<Material> { actorMats["SKIN"], actorMats["HAIR"], actorMats["EYE"], actorMats["SHADOW"] };
            foreach (var r in ch.go.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial == null || skip.Contains(r.sharedMaterial)) continue;
                Mesh m; Transform at = r.transform; int limb;
                var smr = r as SkinnedMeshRenderer;
                if (smr != null)
                {
                    m = new Mesh(); smr.BakeMesh(m, true);
                    // the limb most of its vertices hang on
                    var cnt = new int[6]; var bw = smr.sharedMesh.boneWeights;
                    var joints = smr.bones;
                    foreach (var b in bw) { var bt = b.boneIndex0 < joints.Length ? joints[b.boneIndex0] : null; cnt[LimbOf(bt) + 1]++; }
                    int best = 0; for (int q = 1; q < 6; q++) if (cnt[q] > cnt[best]) best = q; limb = best - 1;
                }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; m = Instantiate(mf.sharedMesh); limb = LimbOf(r.transform); var v = m.vertices; var sc = r.transform.lossyScale; for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], sc); m.vertices = v; }
                m.RecalculateBounds(); MeshGen.AddGlyphUV(m, false);
                var go = MeshGen.Obj(m, r.sharedMaterial, limb >= 0 ? groups[limb] : torso, Vector3.zero, Quaternion.identity, true, "Piece");
                go.transform.position = at.position; go.transform.rotation = at.rotation;
            }
            // the skeleton under it
            var hb = ch.human; var bone = mats["BONE"];
            void Stick(string a, string b, float r0, Transform par)
            {
                Transform ta = hb.Bone(a), tb = hb.Bone(b); if (ta == null || tb == null) return;
                var d = tb.position - ta.position; if (d.magnitude < 0.02f) return;
                var g = MeshGen.Obj(MeshGen.Cylinder(r0, r0 * 0.75f, d.magnitude, 6), bone, par, Vector3.zero, Quaternion.identity, false, "Bone");
                g.transform.position = ta.position; g.transform.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            }
            var skel = new GameObject("Bones").transform; skel.SetParent(P, true);
            foreach (var sd in new[] { "L", "R" })
            {
                Stick("upperarm01." + sd, "lowerarm01." + sd, 0.022f, skel); Stick("lowerarm01." + sd, "wrist." + sd, 0.016f, skel);
                Stick("upperleg01." + sd, "lowerleg01." + sd, 0.03f, skel); Stick("lowerleg01." + sd, "foot." + sd, 0.022f, skel);
            }
            Stick("spine05", "neck01", 0.025f, skel);
            var sp = hb.Bone("spine03"); if (sp != null) { var rib = MeshGen.Obj(MeshGen.Sphere(0.14f, 10, 7), bone, skel, Vector3.zero, Quaternion.identity, false, "Ribs"); rib.transform.position = sp.position; rib.transform.localScale = new Vector3(1, 0.6f, 1.25f); }
            Transform nk = hb.Bone("neck01"), hd = hb.Bone("head");
            if (nk != null && hd != null) { var up = (hd.position - nk.position).normalized; var sk = KKObj("yskull", skel, Vector3.zero, 0.19f, Quaternion.identity); KKObj("yjaw", sk.transform, Vector3.zero, 0.19f, Quaternion.identity); sk.transform.position = hd.position + up * 0.08f; sk.transform.rotation = Quaternion.LookRotation(Vector3.up, up); }
            foreach (var sd in new[] { "L", "R" })
            {
                var wr = hb.Bone("wrist." + sd); if (wr == null) continue;
                for (int k = 0; k < 4; k++) { var f = MeshGen.Obj(MeshGen.Cylinder(0.006f, 0.004f, 0.08f, 5), bone, skel, Vector3.zero, Quaternion.identity, false, "Finger"); f.transform.position = wr.position + wr.right * ((k - 1.5f) * 0.014f); f.transform.rotation = wr.rotation; }
            }
            Destroy(ch.go);
            System.Array.Resize(ref pile.items,6);pile.items[5]=torso.gameObject;
            for (int l = 0; l < 5; l++) { if (have.Contains(l)) pile.items[l] = groups[l].gameObject; else groups[l].gameObject.SetActive(false); }
            GlyphLayer.Build(pile.root, trackPairs: L.map?.ratMaze == null);
            return pile;
        }
        // ---- KayKit pieces (CC0, Kay Lousberg): Resources/kaykit.bytes, each a few one-colour meshes, 1 m wide ----
        static Dictionary<string, List<KeyValuePair<Mesh, uint>>> KK;
        GameObject KKObj(string name, Transform parent, Vector3 localPos, float scale, Quaternion rot)
        {
            if (KK == null)
            {
                KK = new Dictionary<string, List<KeyValuePair<Mesh, uint>>>();
                var b = Resources.Load<TextAsset>("kaykit").bytes; int n = System.BitConverter.ToInt32(b, 0), o = 4;
                for (int k = 0; k < n; k++)
                {
                    int ln = b[o]; string nm = System.Text.Encoding.ASCII.GetString(b, o + 1, ln); o += 1 + ln;
                    uint col = System.BitConverter.ToUInt32(b, o); int nv = System.BitConverter.ToInt32(b, o + 4), nt = System.BitConverter.ToInt32(b, o + 8); o += 12;
                    var v = new Vector3[nv]; for (int i = 0; i < nv; i++, o += 12) v[i] = new Vector3(System.BitConverter.ToSingle(b, o), System.BitConverter.ToSingle(b, o + 4), System.BitConverter.ToSingle(b, o + 8));
                    var t = new int[nt * 3]; for (int i = 0; i < t.Length; i++, o += 4) t[i] = System.BitConverter.ToInt32(b, o);
                    string key = nm.Split('#')[0]; List<KeyValuePair<Mesh, uint>> l; if (!KK.TryGetValue(key, out l)) { l = new List<KeyValuePair<Mesh, uint>>(); KK[key] = l; }
                    var m = new Mesh { name = nm }; m.vertices = v; m.uv = new Vector2[nv]; m.triangles = t; m.RecalculateNormals(); m.RecalculateBounds();
                    l.Add(new KeyValuePair<Mesh, uint>(m, col));
                }
            }
            var go = new GameObject("KK_" + name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos; go.transform.localRotation = rot;
            bool skullPart = name == "yskull" || name == "yjaw";
            Vector3 skullC = Vector3.zero;
            if (skullPart) { var bb = new Bounds(); bool f0 = true; foreach (var kv in KK["yskull"]) { if (f0) { bb = kv.Key.bounds; f0 = false; } else bb.Encapsulate(kv.Key.bounds); } skullC = bb.center * scale; }
            foreach (var kv in KK[name])
            {
                // the size is baked into the vertices (the characters are laid out on the mesh as it is)
                var src = kv.Key; var vv = src.vertices; for (int i = 0; i < vv.Length; i++) vv[i] *= scale;
                var tris = src.triangles;
                if (skullPart)
                {   // the skull's inside (the palate, the inner side of the jaw and the teeth, the vault): no characters, black -
                    // the open mouth shows darkness. A face is inside when it looks toward the skull's middle.
                    var outT = new List<int>(); var inT = new List<int>();
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a0 = vv[tris[t]], a1 = vv[tris[t + 1]], a2 = vv[tris[t + 2]], nrm = Vector3.Cross(a1 - a0, a2 - a0), cen = (a0 + a1 + a2) / 3;
                        bool inward = Vector3.Dot(nrm.normalized, (skullC - cen).normalized) > 0.2f;
                        (inward ? inT : outT).Add(tris[t]); (inward ? inT : outT).Add(tris[t + 1]); (inward ? inT : outT).Add(tris[t + 2]);
                    }
                    if (inT.Count > 0)
                    {
                        var mi = new Mesh { name = src.name + "_in" }; mi.vertices = vv; mi.triangles = inT.ToArray(); mi.RecalculateNormals(); mi.RecalculateBounds();
                        MeshGen.Obj(mi, actorMats["DARK"], go.transform, Vector3.zero, Quaternion.identity, false, "inside");
                    }
                    tris = outT.ToArray();
                }
                var m = new Mesh { name = src.name }; m.vertices = vv; m.uv = new Vector2[vv.Length]; m.triangles = tris; m.RecalculateNormals(); m.RecalculateBounds(); MeshGen.AddGlyphUV(m, false);
                var mat = actorMats.Tint("LEATHER", kv.Value);
                MeshGen.Obj(m, mat, go.transform, Vector3.zero, Quaternion.identity, true, "piece");
            }
            return go;
        }
        /// an arm down to the bone: the flesh and the armour of the limb shrink to nothing, two bones and a few
        /// knuckles follow its joints (worked out from the bones' turns and their lengths at rest)
        public class BoneArm
        {
            Transform up, lo; Vector3 dU, dL; float lU, lL; Transform mU, mL, mH;
            public static BoneArm Make(Human hb, string side, Transform parent, Material bone)
            {
                Transform u = hb.Bone("upperarm01." + side), l = hb.Bone("lowerarm01." + side), w = hb.Bone("wrist." + side);
                if (u == null || l == null || w == null) return null;
                var a = new BoneArm { up = u, lo = l };
                a.lU = (l.position - u.position).magnitude; a.lL = (w.position - l.position).magnitude;
                a.dU = Quaternion.Inverse(u.rotation) * (l.position - u.position).normalized; a.dL = Quaternion.Inverse(l.rotation) * (w.position - l.position).normalized;
                a.mU = MeshGen.Obj(MeshGen.Cylinder(0.022f, 0.016f, a.lU, 7), bone, parent, Vector3.zero, Quaternion.identity, true, "Humerus").transform;
                a.mL = MeshGen.Obj(MeshGen.Cylinder(0.016f, 0.012f, a.lL, 7), bone, parent, Vector3.zero, Quaternion.identity, true, "Ulna").transform;
                var hand = new GameObject("BoneHand").transform; hand.SetParent(parent, false); a.mH = hand;
                for (int k = 0; k < 4; k++) MeshGen.Obj(MeshGen.Cylinder(0.006f, 0.004f, 0.08f, 5), bone, hand, new Vector3((k - 1.5f) * 0.014f, 0, 0), Quaternion.identity, false, "Finger");
                MeshGen.Obj(MeshGen.Sphere(0.03f, 8, 5), bone, a.mU, Vector3.zero, Quaternion.identity, false, "Joint");
                MeshGen.Obj(MeshGen.Sphere(0.022f, 8, 5), bone, a.mL, Vector3.zero, Quaternion.identity, false, "Joint");
                u.localScale = Vector3.one * 1e-4f;          // the flesh and the plate of that arm: gone
                a.Follow();
                return a;
            }
            public void Follow()
            {
                var p0 = up.position; var da = up.rotation * dU; var p1 = p0 + da * lU; var db = lo.rotation * dL; var p2 = p1 + db * lL;
                mU.position = p0; mU.rotation = Quaternion.FromToRotation(Vector3.up, da);
                mL.position = p1; mL.rotation = Quaternion.FromToRotation(Vector3.up, db);
                mH.position = p2; mH.rotation = Quaternion.FromToRotation(Vector3.up, db);
            }
        }
        // ---- Yorick in the pocket: the skull (KayKit, CC0) with a jaw of its own, filmed in a corner of the studio ----
        GameObject skullRig; Transform skullJaw, skullHead; Camera skullCam; AsciiRenderer skullAscii;
        static readonly Vector3 SKULL_AT = STUDIO + new Vector3(40, 0, 0);
        // Use the renderer's screen grid for portraits only. Surface glyphs are sized in world units.
        const int PortraitPixels = 240;
        const float PortraitCell = 4f; // 60 columns, 36 rows
        void SizePortrait(AsciiRenderer renderer)
        {
            renderer.surfaceGlyphs = false;
            renderer.SetSize(PortraitPixels, PortraitPixels, PortraitCell);
            if (renderer.final != null) renderer.final.filterMode = FilterMode.Bilinear;
        }
        GameObject ratStudio, guardPortrait, bossPortrait;
        string ratWho;
        AsciiRenderer ratAscii;
        void RatCamera(string who)
        {
            ratWho = who;
            if (who == null)
            {
                ratAscii?.SetEnabled(false);
                if (ratStudio != null && ratStudio.activeSelf) ratStudio.SetActive(false);
                return;
            }
            if (ratStudio == null)
            {
                ratStudio = new GameObject("RatPortrait");
                ratStudio.transform.position = SKULL_AT + Vector3.right*12;
                var light = new GameObject("RatKey").AddComponent<Light>();
                light.transform.SetParent(ratStudio.transform,false);
                light.transform.localPosition = new Vector3(.5f,.6f,.9f);
                light.type = LightType.Point; light.range = 4; light.intensity = 2.2f; light.color = Mats.Hex(0xffe6c8);
                var view = new GameObject("RatCamera").AddComponent<Camera>();
                view.transform.SetParent(ratStudio.transform,false);
                view.transform.localPosition = new Vector3(0,.02f,.94f);
                view.transform.LookAt(ratStudio.transform.position);
                view.nearClipPlane = .05f; view.farClipPlane = 3; view.fieldOfView = 30;
                view.allowMSAA = false; view.allowHDR = false; view.aspect = 1;
                ratAscii = new AsciiRenderer(view) { surfaceGlyphs = true, actorBoost = 1, depthRef = .94f };
            }
            ratStudio.SetActive(true);
            bool boss = who == "Босс";
            var model = boss ? bossPortrait : guardPortrait;
            if (model == null)
            {
                model = RatHeadObj(boss, ratStudio.transform);
                if (boss) { bossPortrait = model; KKObj("bosshelm",model.transform,new Vector3(0,0,.08f),.27f,Quaternion.identity); }
                else { guardPortrait = model; KKObj("rathood",model.transform,new Vector3(0,-.08f,.06f),.22f,Quaternion.identity); }
                GlyphLayer.Build(model);
            }
            if (guardPortrait != null) guardPortrait.SetActive(!boss);
            if (bossPortrait != null) bossPortrait.SetActive(boss);
            model.transform.localRotation = Quaternion.Euler(0,14+6*Mathf.Sin(Time.unscaledTime),0);
            ratAscii.SetEnabled(true);
            ratAscii.exposure = ascii.exposure; ratAscii.bloom = ascii.bloom;
            ratAscii.outline = ascii.outline; ratAscii.litDiv = ascii.litDiv;
            SizePortrait(ratAscii);
        }
        string portraitWho;
        void SkullCam(bool on, float cellPx, bool forcePortrait = false)
        {
            string who = world && story && !invOpen ? Speaker() : null;
            bool rat = who == "Босс" || who == "Крысолюд", yorick = who == "Ёрик" || who == "Череп";
            RatCamera(rat ? who : null);
            // Follow the equipped mesh itself, including helmet changes while a line is open.
            bool playerLine = who == "Игрок" || who == "Герой";
            Character actor = playerLine ? hero : null;
            if (!string.IsNullOrEmpty(who) && !playerLine && !rat && !yorick && who != "Письмо")
                foreach (var f in folk)
                    if (f.L == loc && (f.name == who || f.name.Contains(who.Split(' ')[0]))) { actor = f.ch; break; }
            var head = actor?.human?.Bone("head");
            bool speaking = yorick || head != null;
            portraitWho = speaking ? who : null;
            if (!forcePortrait && !speaking && (!on || !sHasSkull)) { if (skullAscii != null) skullAscii.SetEnabled(false); if (skullRig != null && skullRig.activeSelf) skullRig.SetActive(false); return; }
            if (skullRig == null)
            {
                skullRig = new GameObject("YorickRig"); skullRig.transform.position = SKULL_AT;
                skullHead = new GameObject("Head").transform; skullHead.SetParent(skullRig.transform, false);
                // a real skull (BodyParts3D, DBCLS), its lower jaw cut off at the hinge so it can speak
                var hinge = new Vector3(0, -0.127f, 0.147f) * 0.22f;
                KKObj("yskull", skullHead, Vector3.zero, 0.22f, Quaternion.identity);
                skullJaw = new GameObject("Jaw").transform; skullJaw.SetParent(skullHead, false); skullJaw.localPosition = hinge;
                KKObj("yjaw", skullJaw, -hinge, 0.22f, Quaternion.identity);
                // black in the eye sockets and inside the mouth
                foreach (float ex in new[] { -0.17f, 0.17f })
                {
                    bool stone = ex > 0;
                    var material = stone ? actorMats.Tint("STEEL", 0x59dce8u) : actorMats["DARK"];
                    var eye = MeshGen.Obj(MeshGen.Sphere(.085f * .22f, 10, 8), material, skullHead,
                        new Vector3(ex, .07f, .62f) * .22f, Quaternion.identity, false, stone ? "Waystone" : "Eye");
                    eye.transform.localScale = new Vector3(1, .85f, .7f);
                }
                { var mo = MeshGen.Obj(MeshGen.Sphere(0.16f * 0.22f, 10, 8), actorMats["DARK"], skullHead, new Vector3(0, -0.25f, 0.58f) * 0.22f, Quaternion.identity, false, "Mouth"); mo.transform.localScale = new Vector3(1.3f, 0.45f, 0.9f); }
                // and dark all through inside: only the outer shell carries characters
                { var cav = MeshGen.Obj(MeshGen.Sphere(0.5f * 0.22f, 14, 10), actorMats["DARK"], skullHead, new Vector3(0, 0.08f, -0.12f) * 0.22f, Quaternion.identity, false, "Inside"); cav.transform.localScale = new Vector3(0.86f, 0.92f, 1.32f); }
                var noseD = MeshGen.Obj(MeshGen.Sphere(0.05f * 0.22f, 8, 6), actorMats["DARK"], skullHead, new Vector3(0, -0.07f, 0.66f) * 0.22f, Quaternion.identity, false, "Nose"); noseD.transform.localScale = new Vector3(0.8f, 1.2f, 0.6f);
                GlyphLayer.Build(skullRig);
                var lg = new GameObject("SkullKey"); lg.transform.SetParent(skullRig.transform, false); lg.transform.localPosition = new Vector3(0.5f, 0.6f, 0.9f);
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 4; l.intensity = 2.2f; l.color = Mats.Hex(0xffe6c8);
                skullCam = new GameObject("SkullCamera").AddComponent<Camera>(); skullCam.transform.SetParent(skullRig.transform, false);
                skullCam.nearClipPlane = 0.05f; skullCam.farClipPlane = 6; skullCam.fieldOfView = 30; skullCam.allowMSAA = false; skullCam.allowHDR = false;
                skullCam.transform.localPosition = new Vector3(0, 0.02f, 0.62f); skullCam.transform.LookAt(SKULL_AT);
                skullAscii = new AsciiRenderer(skullCam) { surfaceGlyphs = true, actorBoost = 1 };
            }
            skullRig.SetActive(true); skullAscii.SetEnabled(true);
            // it looks about; the jaw clacks when Yorick speaks, and now and then on its own
            float t = Time.unscaledTime;
            skullHead.localRotation = Quaternion.Euler(6 * Mathf.Sin(t * 0.7f), 28 * Mathf.Sin(t * 0.45f), 4 * Mathf.Sin(t * 0.9f));
            bool talking = yorick || yorickTalkT > 0;
            float open = talking ? (0.5f + 0.5f * Mathf.Sin(t * 13f)) * 16f : (Mathf.PerlinNoise(t * 0.8f, 3.3f) > 0.72f ? (0.5f + 0.5f * Mathf.Sin(t * 11f)) * 9f : 0);
            skullJaw.localRotation = Quaternion.Euler(open, 0, 0);
            skullHead.gameObject.SetActive(head == null);
            Vector3 target = head != null ? head.position + Vector3.up*.065f : SKULL_AT;
            float distance = playerLine ? .95f * cfg.height / 180f : head != null ? .83f : .62f;
            skullCam.transform.position = target + Vector3.up*.02f + (head != null ? actor.go.transform.forward : Vector3.forward)*distance;
            skullCam.transform.LookAt(target);
            skullCam.nearClipPlane = playerLine ? Mathf.Max(.05f, distance-.29f) : .05f;
            skullCam.farClipPlane = head != null ? distance+.22f : 6;
            skullCam.fieldOfView = 30;
            skullCam.aspect = 1;
            skullAscii.exposure = ascii.exposure; skullAscii.bloom = ascii.bloom; skullAscii.outline = ascii.outline; skullAscii.litDiv = ascii.litDiv;
            skullAscii.depthRef = distance;
            if (PortalSpeaking) PoseYorick();
            else if (speaking) SizePortrait(skullAscii);
            else
            {
                var r = SkullRect(PocketProjRect(Screen.width, Screen.height));
                skullAscii.surfaceGlyphs = true;
                skullAscii.SetSize(Mathf.Max(16, Mathf.RoundToInt(r.width)), Mathf.Max(16, Mathf.RoundToInt(r.height)), cellPx * .7f);
                skullAscii.SelfCheck();
            }
        }
        Rect SkullRect(Rect lp) { float r = lp.width * 0.27f * 1.2f; return new Rect(Mathf.Max(safe.x + 4 * k, lp.x - r * 1.55f), Screen.height * 0.10f, 2 * r, 2 * r); }      // (10 % from the top)
        // ================= saving =================
        float autoT, lastAuto = -99; bool autoAfterScene;
        void AutoSave(bool immediate = false)
        {
            if (armorTest != null || !story || !world || hp <= 0 || (!immediate && Time.time - lastAuto < 3f)) return;
            lastAuto = Time.time; SaveGame(AUTO);
        }
        /// what the story keeps in a save: the scenes seen, the choices made, the dead, the chests opened, the skull
        void StorySaveInto(SaveData d)
        {
            if (storyCampaign == null) return;
            d.storyDone = new List<string>(sDone).ToArray(); d.storyFlags = new List<string>(sFlags).ToArray();
            foreach (var foe in foes) if (foe.Dead) savedDeadFoes.Add(foe.id);
            foreach (var chest in chests) if (chest.open) savedOpenChests.Add(chest.id);
            d.deadFoes = new List<string>(savedDeadFoes).ToArray();
            d.openChests = new List<string>(savedOpenChests).ToArray();
            d.takenArmour=new List<string>(takenArmour).ToArray();
            d.skull = sHasSkull; d.yorickIdle = yorickIdleN; d.storyLayout = 1;
        }
        void RestoreStoryState(SaveData d)
        {
            if (d.storyDone != null) sDone.UnionWith(d.storyDone);
            if (d.storyFlags != null) sFlags.UnionWith(d.storyFlags);
            if (d.deadFoes != null) savedDeadFoes.UnionWith(d.deadFoes);
            if (d.openChests != null) savedOpenChests.UnionWith(d.openChests);
            if(d.takenArmour!=null) takenArmour.UnionWith(d.takenArmour);
            sHasSkull = d.skull;
            yorickIdleN = d.yorickIdle;
            if (d.clock > 0) gameClock = d.clock;
        }
        /// a new game: the story from its start, a new hero to make (the saves in the slots stay)
        void NewGame()
        {
            ResetStory();
            sLast = null; gameClock = Sky.DAY_S * 0.585f; inventory.Clear(); ResetKit(null); RestoreBody();
            yorickIdleN = 0; yorickFirstLimb = false; yorickLost2.Clear(); autoT = 0;
            if (lan==null) { PlayerPrefs.SetInt("char_made",0); PlayerPrefs.Save(); }
            inMenu = false; menuPage = 0;
        }

        // ================= Yorick talks (only while he is with the hero) =================
        static readonly string[] Y_FIGHT = {
            "Я всё понимаю - сражения, кровь, мясо, веселье. Но ты бы не мог поменьше меня трясти.",
            "Давай! Да! Ура! Даа! Давай!",
            "Смотри как у него кишки вывалились.",
            "Я когда-то тоже так мечом махал, пока мне... Ладно, не важно." };
        static readonly string[] Y_HURT = {
            "Ты будешь его бить, не?",
            "Ты если хочешь умереть, сразу скажи, я не буду к тебе привязываться.",
            "Ты точно рыцарь? Где вас таких учат?" };
        // per limb (1 left arm, 2 right arm, 3 left leg, 4 right leg): the first piece he ever loses; a piece lost for good
        static readonly string[] Y_LOST1 = { null, "Ты решил стать пиратом? Крюк есть?", "О, мне как-то раз тоже руку отрезали.", "Одна нога здесь, другая там.", "Забавно ты прыгаешь. Научишь?" };
        static readonly string[] Y_LOST2 = { null, "Всё-таки идея с пиратом понравилась?", "Ээээх... как же ты ночью-то будешь...", "Ножки в одну кучку, тушки в другую...", "Помнится, кто-то обещал меня научить так же прыгать..." };
        static readonly string[] Y_IDLE = {
            "Помнится, мы куда-то собирались. Не подскажешь?",
            "Ты пытаешься карту зарисовать или просто любуешься пейзажами?",
            "Я понял, ты решил бегать по вечерам! Молодец, так держать!.. А теперь, пошли уже отсюда.",
            "Ладно, если тебе так понравилось здесь, можешь дальше тут побегать, а я пока вздремну... Только сильно не тряси, меня укачивает." };
        float yorickCd, yorickIdleT; int yorickIdleN; bool yorickFirstLimb; readonly HashSet<string> yorickLost2 = new HashSet<string>();
        /// a line of Yorick's: over the hero's head (he is in the pocket), voiced when there is a voice for it
        void YorickSay(string text)
        {
            if (AwakeningCave || !sHasSkull || !story || string.IsNullOrEmpty(text)) return;
            barks.Add(new BarkLine { at = hero.go.transform, who = "Череп", text = text, dur = 2.2f + 0.055f * text.Length });
            yorickTalkT = 1.2f + 0.06f * text.Length; yorickCd = 8;
            PlayVoice("Череп", text);
        }
        float yorickTalkT;
        /// the hero swings at something (in a fight)
        void StoryFight()
        {
            mind.Swing(Time.time);
            if (!story || yorickCd > 0 || NearestEntity(5f) == null) return;
            if (Random.value < 0.4f) YorickSay(Y_FIGHT[Random.Range(0, Y_FIGHT.Length)]); else yorickCd = 4;
        }
        void StoryHurt()
        {
            if (!story || yorickCd > 0) return;
            if (Random.value < 0.25f) YorickSay(Y_HURT[Random.Range(0, Y_HURT.Length)]); else yorickCd = 3;
        }
        void StoryLimbLost(int l, bool second)
        {
            if (!story || l == 0) return;
            if (!second && !yorickFirstLimb) { yorickFirstLimb = true; yorickCd = 0; YorickSay(Y_LOST1[l]); return; }
            if (second && loc != null && yorickLost2.Add(loc.id + ":" + l)) { yorickCd = 0; YorickSay(Y_LOST2[l]); }
        }
        /// wandering about a place that is quiet now: every two minutes or so, in order, each once
        void StoryIdleTalk(float dt)
        {
            yorickCd -= dt; yorickTalkT -= dt;
            var L = loc as StoryLocation; if (L == null || !sHasSkull || yorickIdleN >= Y_IDLE.Length) return;
            bool hostile = false; foreach (var f in foes) if (f.L == L && !f.Dead && f.kind != "drunk") { hostile = true; break; }
            bool fighting = player.combatT > 0 || player.Attacking;
            bool moving = player.Velocity.sqrMagnitude > 0.3f;
            if (hostile || fighting || sDir != null) { yorickIdleT = 0; return; }
            if (moving) yorickIdleT += dt;
            if (yorickIdleT > 120f) { yorickIdleT = 0; YorickSay(Y_IDLE[yorickIdleN++]); }
        }

        // ================= voices (made with Voicebox, see tools/voicebox_voices.py): Resources/Voice/<key>.ogg =================
        AudioSource voiceSrc; readonly Dictionary<string, AudioClip> voiceCache = new Dictionary<string, AudioClip>();
        public static string VoiceKey(string who, string text)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var h = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes((who ?? "") + "|" + text));
                var sb = new System.Text.StringBuilder(); for (int i = 0; i < 6; i++) sb.Append(h[i].ToString("x2")); return sb.ToString();
            }
        }
        void PlayVoice(string who, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string key = VoiceKey(who, text); AudioClip c;
            if (!voiceCache.TryGetValue(key, out c)) { c = Resources.Load<AudioClip>("Voice/" + key); voiceCache[key] = c; }
            if (c == null) return;
            if (voiceSrc == null) { voiceSrc = gameObject.AddComponent<AudioSource>(); voiceSrc.playOnAwake = false; voiceSrc.spatialBlend = 0; }
            voiceSrc.Stop(); voiceSrc.clip = c; voiceSrc.volume = setSound / 100f; voiceSrc.Play();
        }

        // ================= the bestiary: who has been met (and beaten), as text; after D&D 5e's monsters =================
        class Beast { public string id, name, basis, look, ways, stats; }
        static readonly Beast[] BEASTS = {
            new Beast { id = "rat", name = "Крысолюд", basis = "по образу ратфолка (Tome of Beasts) и крысиного племени D&D",
                look = "Невысокий, сутулый, весь в серо-бурой шерсти; длинная морда, голый хвост. Рваный капюшон, кинжал. Бегает на четвереньках.",
                ways = "Бродит по норам, роется в хламе, оглядывается. Видит только то, что перед ним, но слышит шаги рядом. Заметив чужого — пищит и бежит на него на четвереньках. Бьёт и бежит: подскакивает (иногда с укусом в прыжке), режет кинжалом и сразу отпрыгивает, кружит на расстоянии и снова бросается.",
                stats = "Скорость: быстрая · Здоровье: низкое · Атаки: кинжал, укус в прыжке" },
            new Beast { id = "boss", name = "Большая Крыса", basis = "по образу оборотня-крысы (вэрэрат, Monster Manual)",
                look = "На голову выше других крысолюдов, чёрная шерсть, красные глаза. Шипастый железный шлем, меховой плащ, две сабли, ножи за поясом.",
                ways = "Чует добычу носом даже за стеной и учится по ходу боя: кто бьёт часто и одинаково, того ловит на две сабли и сразу отвечает; кто держит блок — того обходит кругом; кто рвётся в одну сторону — там его и встречает; кто держится подальше — получает нож туда, куда шагнёт. Замах у него короткий и тихий. Бьёт сериями, отпрыгивает в сторону и назад. Раненый свирепеет.",
                stats = "Скорость: очень быстрая · Здоровье: среднее · Атаки: серии двумя саблями, укус, брошенный нож, парирование с ответом, блок" },
            new Beast { id = "zombie", name = "Воин-зомби", basis = "по образу зомби (Monster Manual)",
                look = "Мёртвый рыцарь: латы с прорехами, голый череп с отвисшей челюстью, рука — одни кости.",
                ways = "Медлителен и упрям. Бредёт к живому, бьёт тяжело и редко. Нежитская стойкость: смертельный удар его не всегда валит — иногда он поднимается ещё раз.",
                stats = "Скорость: медленная · Здоровье: среднее · Атаки: удар мечом" },
            new Beast { id = "drunk", name = "Пьяный крысолюд", basis = "крысолюд вне службы",
                look = "Тот же крысолюд, только в рубахе и без меча; покачивается и машет лапами.",
                ways = "Сидит в крысином трактире и болтает. Сам не нападает; ударишь — вспомнит, что он крысолюд.",
                stats = "Мирный, пока его не трогают" },
        };
        readonly HashSet<string> seenBeasts = new HashSet<string>(), beatenBeasts = new HashSet<string>(); bool bestLoaded; float bestScroll;
        void BestLoad() { if (bestLoaded) return; bestLoaded = true; foreach (var x in PlayerPrefs.GetString("best_seen", "").Split(',')) if (x.Length > 0) seenBeasts.Add(x); foreach (var x in PlayerPrefs.GetString("best_beaten", "").Split(',')) if (x.Length > 0) beatenBeasts.Add(x); }
        void BestMark(string kind, bool beaten)
        {
            BestLoad(); bool ch = seenBeasts.Add(kind); if (beaten) ch |= beatenBeasts.Add(kind);
            if (ch) { PlayerPrefs.SetString("best_seen", string.Join(",", seenBeasts)); PlayerPrefs.SetString("best_beaten", string.Join(",", beatenBeasts)); PlayerPrefs.Save(); if (seenBeasts.Count > 0 && !beaten) ShowToast("Бестиарий: " + BeastName(kind)); }
        }
        static string BeastName(string id) { foreach (var b in BEASTS) if (b.id == id) return b.name; return id; }
        GUIStyle sBestT, sBestB;
        void BestiaryUI(float x0, float y0, float pw, float bottom)
        {
            BestLoad();
            if (sBestB == null || sBestB.fontSize != Mathf.RoundToInt(11 * k)) { sBestB = new GUIStyle(sBadge) { wordWrap = true, fontSize = Mathf.RoundToInt(11 * k), alignment = TextAnchor.UpperLeft }; sBestT = new GUIStyle(sBadge) { fontSize = Mathf.RoundToInt(14 * k), alignment = TextAnchor.UpperLeft }; }
            GUI.Label(new Rect(x0, y0, pw, 22 * k), "БЕСТИАРИЙ · открыто " + seenBeasts.Count + " из " + BEASTS.Length, sTitle);
            var area = new Rect(x0, y0 + 28 * k, pw, bottom - y0 - 34 * k); uiRects.Add(area);
            foreach (var pt in InputHub.active.Values) if (pt.owner == "ui" && area.Contains(pt.start)) bestScroll = Mathf.Max(0, bestScroll - pt.Delta.y);
            GUI.BeginGroup(area); float y = -bestScroll;
            foreach (var b in BEASTS)
            {
                bool open = seenBeasts.Contains(b.id), won = beatenBeasts.Contains(b.id);
                if (!open) { GUI.Label(new Rect(0, y, pw, 20 * k), "??? — ещё не встречен", sBestT); y += 30 * k; continue; }
                GUI.Label(new Rect(0, y, pw, 20 * k), b.name + (won ? "  · побеждён" : ""), sBestT); y += 20 * k;
                string txt = b.look + "\n" + b.ways + "\n" + b.stats + "\n(" + b.basis + ")";
                float h = sBestB.CalcHeight(new GUIContent(txt), pw); GUI.Label(new Rect(0, y, pw, h), txt, sBestB); y += h + 14 * k;
            }
            GUI.EndGroup();
        }
        string StoryTitle() { var L = loc as StoryLocation; return L != null ? L.TitleAt(pos) : null; }
    }
}
