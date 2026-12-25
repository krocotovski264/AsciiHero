using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        internal Transform FishingRack { get; private set; }
        internal Transform FishingDisplayRod { get; private set; }
        internal Vector3 FishingPickup => root.transform.TransformPoint(fishingPickup);
        internal Vector3 FishingEdge => root.transform.TransformPoint(fishingEdge);
        internal Vector3 FishingDirection => Vector3.back;
        Vector3 fishingPickup, fishingEdge;

        void PlaceFishingStation(Mats mats, Rect deck)
        {
            float tackleZ = deck.yMin + 2.45f;
            var rack = new GameObject("Fishing tackle").transform;
            rack.SetParent(root.transform, false);
            rack.localPosition = MeadowPoint(new Vector2(deck.xMin + .34f, tackleZ));
            FishingRack = rack;
            fishingPickup = MeadowPoint(new Vector2(deck.xMin + .93f, tackleZ));
            fishingEdge = MeadowPoint(new Vector2(deck.center.x, deck.yMin + .85f));
            MeshGen.Obj(MeshGen.Box(.43f, .34f, .65f), mats["WOOD"], rack,
                new Vector3(0, .17f, .31f), Quaternion.identity, true, "Tackle box");
            MeshGen.Obj(MeshGen.Box(.47f, .06f, .69f), mats["PLANK"], rack,
                new Vector3(0, .365f, .31f), Quaternion.identity, true, "Tackle box lid");
            MeshGen.Obj(MeshGen.Cylinder(.097f, .097f, .058f, 12), mats["LINEN"], rack,
                new Vector3(.05f, .44f, .39f), Quaternion.identity, true, "Line spool");
            MeshGen.Obj(MeshGen.Sphere(.043f, 8, 5), mats["RED"], rack,
                new Vector3(-.095f, .43f, .15f), Quaternion.identity, true, "Spare float");
            MeshGen.Obj(MeshGen.Box(.08f, 1.07f, .08f), mats["WOOD"], rack,
                new Vector3(-.08f, .535f, -.12f), Quaternion.identity, true, "Rod stand");
            FishingDisplayRod = FishingAssets.Rod(mats, rack);
            if (FishingDisplayRod == null) return;
            FishingDisplayRod.localPosition = new Vector3(-.14f, .99f, -.18f);
            FishingDisplayRod.localRotation = Quaternion.Euler(-70f, -6f, 0f);
            var spare = FishingAssets.Rod(mats, rack);
            spare.localPosition = new Vector3(.03f, .92f, .02f);
            spare.localRotation = Quaternion.Euler(-64f, 15f, 0f);
        }

        internal bool FishingWaterAt(Vector3 point)
        {
            var at = ToMap(point);
            return TileBiomeAt(at) != "bridge" && DepthW(point) > .075f;
        }
    }

    internal static class FishingAssets
    {
        // Fishing Rod by Quaternius, CC0 1.0. Source https://poly.pizza/m/lDlWQjn9Zg
        // Fish_Cast from Universal Animation Library 2 by Quaternius (CC0 1.0).
        // The source is retargeted to the KinemIQ humanoid and sampled as a wrist trajectory.
        // https://kinemiq.app/animations/action-cast-a-fishing-rod/
        static byte[] castGrip;
        const int CastSamples = 56;

        internal static Vector3 CastGrip(float frame)
        {
            if (castGrip == null)
            {
                var clip = Resources.Load<TextAsset>("Fishing/cast");
                castGrip = clip != null ? clip.bytes : System.Array.Empty<byte>();
            }
            if (castGrip.Length != 4 + CastSamples*3) return Vector3.zero;
            int first = Mathf.Clamp(Mathf.FloorToInt(frame),0,CastSamples-1);
            int next = Mathf.Min(CastSamples-1,first+1);
            Vector3 Sample(int i)
            {
                int offset = 4+i*3;
                return new Vector3(unchecked((sbyte)castGrip[offset]),unchecked((sbyte)castGrip[offset+1]),
                    unchecked((sbyte)castGrip[offset+2]))*.01f;
            }
            return Vector3.Lerp(Sample(first),Sample(next),frame-first);
        }

        static Mesh[] parts;
        static Mesh floatBody, floatCap;

        internal static Transform Float(Mats mats, Transform parent, Vector3 position)
        {
            if (floatBody == null) floatBody = MeshGen.Sphere(.065f, 9, 6);
            if (floatCap == null) floatCap = MeshGen.Sphere(.046f, 8, 5);
            var root = new GameObject("Fishing float").transform;
            root.SetParent(parent, false);
            root.position = position;
            MeshGen.Obj(floatBody, mats["LINEN"], root, Vector3.zero, Quaternion.identity, false, "Float");
            MeshGen.Obj(floatCap, mats["RED"], root, Vector3.up*.071f, Quaternion.identity, false, "Float top");
            return root;
        }

        internal static Transform Rod(Mats mats, Transform parent)
        {
            if (parts == null)
            {
                var file = Resources.Load<TextAsset>("Fishing/rod");
                if (file == null) return null;
                using (var reader = new BinaryReader(new GZipStream(new MemoryStream(file.bytes), CompressionMode.Decompress)))
                {
                    if (reader.ReadUInt32() != 0x31444f52) throw new InvalidDataException("Fishing rod mesh");
                    var meshes = new Mesh[2];
                    for (int p = 0; p < meshes.Length; p++)
                    {
                        int count = reader.ReadUInt16(), size = reader.ReadUInt16();
                        var vertices = new Vector3[count];
                        var normals = new Vector3[count];
                        var indices = new int[size];
                        Vector3 Point() => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                        for (int i = 0; i < count; i++) vertices[i] = Point();
                        for (int i = 0; i < count; i++) normals[i] = Point();
                        for (int i = 0; i < size; i++) indices[i] = reader.ReadUInt16();
                        meshes[p] = new Mesh { name = "Quaternius fishing rod", vertices = vertices, normals = normals, triangles = indices };
                        MeshGen.AddGlyphUV(meshes[p], false);
                        meshes[p].RecalculateBounds();
                    }
                    parts = meshes;
                }
            }
            var root = new GameObject("Fishing rod").transform;
            root.SetParent(parent, false);
            MeshGen.Obj(parts[0], mats["BEAM"], root, Vector3.zero, Quaternion.identity, true, "Rod blank");
            MeshGen.Obj(parts[1], mats["STEEL"], root, Vector3.zero, Quaternion.identity, true, "Reel");
            return root;
        }
    }

    public partial class Game
    {
        enum FishingPhase { None, Approach, Pickup, ToEdge, Ready, Charge, Cast, Waiting, Hook, ReelPause, Reel, Result }

        sealed class FishSpecies
        {
            public readonly string name, description;
            public readonly int chance, min, max, copperPerKilo, rarity;
            public FishSpecies(string name, string description, int chance, int min, int max, int copperPerKilo, int rarity)
            {
                this.name = name; this.description = description; this.chance = chance;
                this.min = min; this.max = max; this.copperPerKilo = copperPerKilo; this.rarity = rarity;
            }
        }

        static readonly FishSpecies[] fishSpecies = {
            new FishSpecies("Плотва", "Серебристая озёрная рыба с красными плавниками. Часто держится у камыша.", 45, 120, 480, 18, 0),
            new FishSpecies("Окунь", "Полосатый хищник с колючим спинным плавником. Попадается у свай.", 30, 230, 900, 27, 0),
            new FishSpecies("Линь", "Зеленовато-золотистая рыба. Ищет корм на мягком илистом дне.", 16, 420, 1700, 38, 1),
            new FishSpecies("Щука", "Длинный озёрный хищник с острыми зубами. Сильно тянет леску на рывках.", 7, 1100, 4400, 52, 2),
            new FishSpecies("Золотой сазан", "Редкая рыба с крупной золотистой чешуёй. На рынке за неё дают хорошую цену.", 2, 1700, 5600, 75, 3),
            new FishSpecies("Светящийся крокодил", "Редкий ночной улов Заячьего озера.", 0, 2800, 5100, 90, 3)
        };
        const float ChargeDuration = 1.35f;
        const string FishInventoryPrefix = "fish|";
        FishingPhase fishingPhase;
        StoryLocation fishingLocation;
        Transform fishingRod, fishingFloat, fishingWeapon;
        bool fishingWeaponActive;
        int chargingFinger = int.MinValue, reelDone, reelTotal;
        float fishingStarted, fishingUntil, castPower, reelCentre, reelHalf;
        Vector3 floatTarget, floatFrom;
        bool floatReleased;
        const float CastRelease = .24f;
        string fishingResult, fishingHand;
        bool IsFishing => fishingPhase != FishingPhase.None;

        float FishNow => Time.unscaledTime;
        float FishingProgress => Mathf.InverseLerp(fishingStarted, fishingUntil, FishNow);

        void FishingState(FishingPhase state, float duration = 0)
        {
            fishingPhase = state;
            fishingStarted = FishNow;
            fishingUntil = fishingStarted + duration;
        }

        StoryLocation NearbyFishing()
        {
            if (!(loc is StoryLocation at) || at.FishingDisplayRod == null || sceneCam == null ||
                hp <= 0 || invOpen || menuFromWorld || loadBusy || StoryLock() || HeroGrabbed || campaignMount != null ||
                player == null || player.Attacking || player.Casting || player.Staggered || player.combatT > 0 || dashT < DASH_T || !(limbs[1] || limbs[2]))
                return null;
            var p = at.FishingPickup;
            return FishDistance(p, pos) <= 2.25f && at.SightW(pos, p) ? at : null;
        }

        static float FishDistance(Vector3 a, Vector3 b) => new Vector2(a.x-b.x, a.z-b.z).magnitude;

        void BeginFishing(StoryLocation area)
        {
            fishingLocation = area;
            fishingHand = limbs[2] ? "R" : "L";
            fishingRod = FishingAssets.Rod(mats, hero.go.transform);
            if (fishingRod == null) { fishingLocation = null; return; }
            GlyphLayer.Build(fishingRod.gameObject, trackPairs: false);
            fishingRod.gameObject.SetActive(false);
            ResetStick();
            lastLeftTapT = -9;
            player.PokeIdle();
            FishingState(FishingPhase.Approach, 8f);
        }

        void EndFishing()
        {
            if (!IsFishing) return;
            ReleaseFish(fishingPhase==FishingPhase.Result);
            if (fishingLocation != null && fishingLocation.FishingDisplayRod != null)
                fishingLocation.FishingDisplayRod.gameObject.SetActive(true);
            if (fishingWeapon != null) fishingWeapon.gameObject.SetActive(fishingWeaponActive);
            if (fishingRod != null) Destroy(fishingRod.gameObject);
            if (fishingFloat != null) Destroy(fishingFloat.gameObject);
            fishingRod = null; fishingFloat = null; fishingWeapon = null; fishingLocation = null;
            chargingFinger = int.MinValue;
            FishingState(FishingPhase.None);
            ResetStick();
        }

        void FishingTick()
        {
            if (!IsFishing) return;
            if (loc != fishingLocation || hp <= 0 || HeroGrabbed || StoryLock() ||
                !limbs[fishingHand == "R" ? 2 : 1]) { EndFishing(); return; }
            if(hooked!=null && fishingPhase!=FishingPhase.Result && !fishingLocation.FishingWaterAt(floatTarget))
            {
                FinishFishing("Вода замёрзла",false);
                return;
            }
            float now = FishNow;
            switch (fishingPhase)
            {
                case FishingPhase.Approach:
                    if (FishDistance(fishingLocation.FishingPickup, pos) < .22f) FishingState(FishingPhase.Pickup, .85f);
                    else if (now > fishingUntil) EndFishing();
                    break;
                case FishingPhase.Pickup:
                    if (FishingProgress >= .58f && !fishingRod.gameObject.activeSelf)
                    {
                        fishingLocation.FishingDisplayRod.gameObject.SetActive(false);
                        fishingRod.gameObject.SetActive(true);
                        fishingWeapon = hero.weapon;
                        if (fishingWeapon != null)
                        {
                            fishingWeaponActive = fishingWeapon.gameObject.activeSelf;
                            fishingWeapon.gameObject.SetActive(false);
                        }
                    }
                    if (now >= fishingUntil) FishingState(FishingPhase.ToEdge, 17f);
                    break;
                case FishingPhase.ToEdge:
                    if (FishDistance(fishingLocation.FishingEdge, pos) < .31f) FishingState(FishingPhase.Ready);
                    else if (now > fishingUntil) EndFishing();
                    break;
                case FishingPhase.Cast:
                    if (now >= fishingUntil)
                    {
                        fishingFloat.position = floatTarget;
                        AddRipple(floatTarget.x, floatTarget.z, .95f);
                        if(!LureFish()) { FinishFishing("Здесь пока не клюёт",false); break; }
                        floatFrom=floatTarget;
                        FishingState(FishingPhase.Waiting, Mathf.Max(Random.Range(2.2f,5.2f),
                            FishDistance(approachStart,floatTarget)/2.1f));
                    }
                    break;
                case FishingPhase.Waiting:
                    if (now >= fishingUntil)
                    {
                        FollowBait(Mathf.Min(.1f,Time.unscaledDeltaTime));
                        AddRipple(floatTarget.x, floatTarget.z, .85f);
                        Sound("splash", .52f, floatTarget);
                        FishingState(FishingPhase.Hook, 1.25f);
                    }
                    break;
                case FishingPhase.Hook:
                    if (now > fishingUntil + .12f) FinishFishing("Рыба ушла", false);
                    break;
                case FishingPhase.ReelPause:
                    if (now >= fishingUntil)
                    {
                        reelCentre = Random.Range(.37f, .81f);
                        reelHalf = Mathf.Lerp(.095f, .052f, fishSpecies[hooked.species].rarity / 3f);
                        FishingState(FishingPhase.Reel, Mathf.Lerp(1.8f, 1.25f, fishSpecies[hooked.species].rarity / 3f));
                    }
                    break;
                case FishingPhase.Reel:
                    if (now > fishingUntil) FinishFishing("Рыба сорвалась", false);
                    break;
                case FishingPhase.Result:
                    if (now >= fishingUntil)
                    {
                        ReleaseFish(true);
                        if(fishingFloat!=null) Destroy(fishingFloat.gameObject);
                        fishingFloat=null;
                        FishingState(FishingPhase.Ready);
                    }
                    break;
            }
        }

        void FishingSteer(ref Vector2? dir, ref float magnitude, ref Vector2? look, ref bool analog)
        {
            dir = null; magnitude = 0; analog = false;
            Vector3 point = fishingLocation.FishingEdge;
            Vector3 facing = fishingLocation.FishingDirection;
            if (fishingPhase == FishingPhase.Approach || fishingPhase == FishingPhase.Pickup) point = fishingLocation.FishingPickup;
            if (fishingPhase == FishingPhase.Pickup)
                facing = fishingLocation.FishingDisplayRod.position - pos;
            if (fishingPhase == FishingPhase.Approach || fishingPhase == FishingPhase.ToEdge)
            {
                var delta = new Vector2(point.x-pos.x, point.z-pos.z);
                if (!player.IdleBusy && delta.sqrMagnitude > .04f)
                {
                    dir = delta.normalized;
                    magnitude = Mathf.Lerp(.52f, .93f, Mathf.Clamp01(delta.magnitude));
                    facing = new Vector3(delta.x, 0, delta.y);
                }
            }
            look = null;
            if (facing.x*facing.x + facing.z*facing.z > .01f)
                player.heading = Mathf.MoveTowardsAngle(player.heading*Mathf.Rad2Deg,
                    Mathf.Atan2(facing.x, facing.z)*Mathf.Rad2Deg, Time.deltaTime*420f)*Mathf.Deg2Rad;
        }

        void CastFishing(float held)
        {
            if (fishingPhase != FishingPhase.Charge) return;
            castPower = Mathf.Clamp01(held / ChargeDuration);
            chargingFinger = int.MinValue;
            Vector3 first = fishingLocation.FishingEdge;
            first.y = fishingLocation.origin.y + fishingLocation.WaterY + .035f;
            bool valid = false;
            float max = Mathf.Lerp(2.15f, 9.6f, castPower);
            for (float distance = .6f; distance <= max; distance += .16f)
            {
                var point = first + fishingLocation.FishingDirection * distance;
                var view = sceneCam.WorldToViewportPoint(point);
                if (view.z <= 0 || view.x < .085f || view.x > .915f || view.y < .09f || view.y > .9f) continue;
                if (!fishingLocation.FishingWaterAt(point)) continue;
                floatTarget = point;
                valid = true;
            }
            if (!valid) { FinishFishing("Нет места для заброса", false); return; }
            floatFrom = fishingRod.TransformPoint(0, 0, 1.84f);
            floatReleased = false;
            fishingFloat = FishingAssets.Float(mats, fishingLocation.root.transform, floatFrom);
            GlyphLayer.Build(fishingFloat.gameObject, trackPairs: false);
            FishingState(FishingPhase.Cast, Mathf.Lerp(.48f, .85f, castPower));
        }

        void FinishFishing(string message, bool caught)
        {
            if(!caught)
            {
                ReleaseFish(false);
                if(fishingFloat!=null) Destroy(fishingFloat.gameObject);
                fishingFloat=null;
            }
            if (caught)
            {
                landStart=hooked.spine[0];
                AddRipple(landStart.x,landStart.z,1.15f);
                Sound("splash",.65f,landStart);
                inventory.Add(FishInventoryPrefix + hooked.species + "|" + hooked.grams);
                if (hooked.species == fishSpecies.Length-1) QuestCaughtFish(fishingLocation);
                if (story) AutoSave(true);
            }
            fishingResult = message;
            FishingState(FishingPhase.Result, caught?2.1f:1.65f);
        }

        void FishingStrike()
        {
            if (fishingPhase == FishingPhase.Hook)
            {
                if (FishNow < fishingUntil - .20f || FishNow > fishingUntil + .12f)
                    FinishFishing("Не удалось подсечь", false);
                else { PullLine(); FishingState(FishingPhase.ReelPause, .60f); }
            }
            else if (fishingPhase == FishingPhase.Reel)
            {
                if (Mathf.Abs(FishingProgress-reelCentre) > reelHalf)
                    FinishFishing("Рыба сорвалась", false);
                else if (++reelDone == reelTotal)
                    FinishFishing("Улов: " + fishSpecies[hooked.species].name+" · "+hooked.grams+" г", true);
                else
                {
                    AddRipple(hooked.spine[0].x,hooked.spine[0].z,.62f);
                    PullLine();
                    FishingState(FishingPhase.ReelPause, Random.Range(.36f, .65f));
                }
            }
        }

        bool FishingPointerStart(Pointer point)
        {
            if (!world || invOpen || menuFromWorld) return false;
            if (!IsFishing)
            {
                var spot = NearbyFishing();
                if (spot == null || !FishingTarget(spot, point.pos)) return false;
                point.owner = "fishing:rod";
                return true;
            }
            point.owner = "fishing";
            if (FishingExitRect(Screen.width, Screen.height).Contains(point.pos)) { EndFishing(); return true; }
            if (fishingPhase == FishingPhase.Ready && point.pos.x < Screen.width*.5f)
            {
                chargingFinger = point.id;
                FishingState(FishingPhase.Charge, ChargeDuration);
            }
            else if (fishingPhase == FishingPhase.Reel || fishingPhase == FishingPhase.Hook &&
                     Vector2.Distance(point.pos, FishingScreen(floatTarget)) <= Mathf.Max(34*k, Screen.height*.08f))
                FishingStrike();
            return true;
        }

        bool FishingPointerEnd(Pointer point)
        {
            if (point.owner == "fishing:rod")
            {
                var spot = NearbyFishing();
                if (!IsFishing && !point.cancelled && spot != null && FishingTarget(spot, point.pos))
                    BeginFishing(spot);
                return true;
            }
            if (point.owner != "fishing") return false;
            if (point.id == chargingFinger && fishingPhase == FishingPhase.Charge)
            {
                if (point.cancelled) FishingState(FishingPhase.Ready);
                else CastFishing(FishNow - fishingStarted);
                chargingFinger = int.MinValue;
            }
            return true;
        }

        void PoseFishing()
        {
            if (!IsFishing || fishingRod == null) return;
            Vector3 forward = hero.go.transform.forward;
            Vector3 side = hero.go.transform.right * (fishingHand == "R" ? 1f : -1f);
            var wrist = hero.human.Bone("wrist." + fishingHand);
            var shoulder = hero.human.Bone("upperarm01." + fishingHand);
            if (wrist == null || shoulder == null) return;
            if (fishingPhase == FishingPhase.Pickup && !fishingRod.gameObject.activeSelf)
            {
                player.PlaceHands(fishingHand, fishingLocation.FishingDisplayRod.position, Vector3.zero,
                    Mathf.SmoothStep(0, 1, FishingProgress * 2), false);
                return;
            }
            if (!fishingRod.gameObject.activeSelf) return;
            float u = FishingProgress;
            var grip = shoulder.position + forward*.34f - Vector3.up*.27f - side*.09f;
            var direction = (forward + Vector3.up*.28f).normalized;
            if (fishingPhase == FishingPhase.Charge || fishingPhase == FishingPhase.Cast)
            {
                float power = fishingPhase == FishingPhase.Charge ? u : castPower;
                float high = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f,.77f,power));
                float middle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f,.46f,power));
                float load = Mathf.SmoothStep(.25f,1f,Mathf.Clamp01(power*2.7f));
                if (fishingPhase == FishingPhase.Charge) load *= Mathf.SmoothStep(0, 1, Mathf.Clamp01(u*8f));
                float throwT = fishingPhase == FishingPhase.Cast ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0,CastRelease,u)) : 0f;
                float settle = fishingPhase == FishingPhase.Cast ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CastRelease,1,u)) : 0f;
                // Short casts flick up from the hip, medium casts sweep out to the side,
                // and a full charge brings the rod up over the shoulder.
                Vector3 windGrip = Vector3.Lerp(forward*.16f-Vector3.up*.38f+side*.07f,
                    -forward*.10f-Vector3.up*.10f+side*.30f,middle);
                windGrip = Vector3.Lerp(windGrip,-forward*.20f+Vector3.up*.13f+side*.17f,high);
                Vector3 windRod = Vector3.Lerp(forward*.68f-Vector3.up*.85f,
                    -forward*.55f+side*.85f+Vector3.up*.12f,middle);
                windRod = Vector3.Lerp(windRod,-forward*.72f+Vector3.up*.91f,high).normalized;
                Vector3 releaseGrip = shoulder.position + forward*.47f - Vector3.up*.16f - side*.13f;
                Vector3 releaseRod = (forward + Vector3.up*Mathf.Lerp(.29f,.80f,high) - side*.11f*middle).normalized;
                var loadedGrip = Vector3.Lerp(grip,shoulder.position+windGrip,load);
                var loadedRod = Vector3.Slerp(direction,windRod,load);
                grip = Vector3.Lerp(Vector3.Lerp(loadedGrip,releaseGrip,throwT),grip,settle);
                direction = Vector3.Slerp(Vector3.Slerp(loadedRod,releaseRod,throwT),direction,settle);
                if (high > 0)
                {
                    float frame = fishingPhase == FishingPhase.Charge ? Mathf.Lerp(0,13,load) :
                        u < CastRelease ? Mathf.Lerp(13,19,u/CastRelease) : Mathf.Lerp(19,55,(u-CastRelease)/(1-CastRelease));
                    var elbow = hero.human.Bone("lowerarm01." + fishingHand);
                    var sample = FishingAssets.CastGrip(frame);
                    if (elbow != null && sample.sqrMagnitude > .01f)
                    {
                        float reach = Vector3.Distance(shoulder.position,elbow.position) + Vector3.Distance(elbow.position,wrist.position);
                        var sampledGrip = shoulder.position + reach * (side*sample.x + Vector3.up*sample.y + forward*sample.z);
                        grip = Vector3.Lerp(grip,sampledGrip,high*(1-settle)*.75f);
                    }
                }

            }
            else if (fishingPhase == FishingPhase.Reel || fishingPhase == FishingPhase.ReelPause)
            {
                float pull = .20f + .15f*Mathf.Sin(Time.time*10f);
                grip -= forward*pull*.31f - Vector3.up*pull*.34f;
                direction = Vector3.Slerp(direction,(-forward*.54f + Vector3.up*.85f).normalized,pull);
            }
            if(fishingPhase==FishingPhase.Result && hooked!=null)
            {
                float lift=Mathf.SmoothStep(0,1,Mathf.Clamp01(u*3.1f));
                direction=Vector3.Slerp(direction,(forward*.46f+side*.37f+Vector3.up*.80f).normalized,lift);
                grip+=Vector3.up*(.14f*lift);
            }
            if (fishingPhase == FishingPhase.Hook) direction += Vector3.down * (.08f + .12f*Mathf.Sin(Time.time*26f));
            string off = fishingHand == "R" ? "L" : "R";
            bool twoHands = fishingPhase != FishingPhase.ToEdge && limbs[off == "L" ? 1 : 2];
            player.PlaceHands(fishingHand, grip, grip + direction*.16f - side*.10f, 1, twoHands);
            fishingRod.position = wrist.position + forward*.035f;
            fishingRod.rotation = Quaternion.LookRotation(direction, Vector3.Cross(direction, hero.go.transform.right));
            if (fishingFloat == null) return;
            if(hooked!=null) FollowBait(Mathf.Min(.1f,Time.unscaledDeltaTime));
            if (fishingPhase == FishingPhase.Cast)
            {
                var tip = fishingRod.TransformPoint(0, 0, 1.84f);
                if (!floatReleased) floatFrom = tip;
                if (u >= CastRelease) floatReleased = true;
                float flight = Mathf.InverseLerp(CastRelease,1,u);
                fishingFloat.position = Vector3.Lerp(floatFrom,floatTarget,flight) +
                    Vector3.up*(4*flight*(1-flight)*Mathf.Lerp(.35f,1.20f,castPower));
            }
            else if(hooked!=null && fishingPhase!=FishingPhase.Waiting)
            {
                bool landed=fishingPhase==FishingPhase.Result;
                var mouth=hooked.spine[0];
                fishingFloat.position=mouth+Vector3.up*(landed?.17f:.058f);
                fishingFloat.rotation=Quaternion.Euler(0,0,(landed?7:24)*Mathf.Sin(swimClock*14));
            }
            else
            {
                float nibble=Mathf.InverseLerp(.78f,1,u);
                float dip=.052f*Mathf.Sin(Mathf.PI*nibble)*Mathf.Abs(Mathf.Sin(Mathf.PI*2*nibble));
                fishingFloat.position=floatTarget+Vector3.up*(Mathf.Sin(Time.time*7f)*.024f-dip);
            }
        }

        Vector2 FishingScreen(Vector3 point)
        {
            var v = sceneCam.WorldToViewportPoint(point);
            var r = ViewRect();
            return new Vector2(r.x+v.x*r.width, r.y+(1-v.y)*r.height);
        }

        Rect FishingTapRect(StoryLocation area)
        {
            var at = area.FishingDisplayRod.TransformPoint(0, 0, 1.64f) + Vector3.up*.14f;
            if (sceneCam.WorldToViewportPoint(at).z <= 0) return new Rect();
            var p = FishingScreen(at);
            return new Rect(p.x-35*k, p.y-22*k, 70*k, 44*k);
        }

        bool FishingTarget(StoryLocation area, Vector2 point)
        {
            var marker = FishingTapRect(area);
            if (marker.width <= 0) return false;
            if (marker.Contains(point)) return true;
            var grip = FishingScreen(area.FishingDisplayRod.position);
            Vector2 line = marker.center - grip;
            float t = Mathf.Clamp01(Vector2.Dot(point-grip, line) / Mathf.Max(1, line.sqrMagnitude));
            return Vector2.Distance(point, grip + line*t) < 23*k;
        }

        Rect FishingExitRect(float w, float h) => new Rect(w - safe.x - 142*k, h - 54*k, 124*k, 34*k);

        void FishingGui(float w, float h)
        {
            if (!IsFishing)
            {
                var area = NearbyFishing();
                if (area != null)
                {
                    var rect = FishingTapRect(area);
                    GUI.Label(new Rect(rect.x, rect.y, rect.width, 23*k), "tap", sBtn);
                    GUI.Label(new Rect(rect.x, rect.y+21*k, rect.width, 20*k), "▼", sBtn);
                }
                return;
            }
            var exit = FishingExitRect(w,h);
            Fill(exit, new Color(.055f,.06f,.09f,.88f));
            Frame(exit, new Color(.48f,.51f,.63f,.8f), Mathf.Max(1,k));
            GUI.Label(exit, "УЙТИ С ПИРСА", sSmallBtn());
            if (fishingFloat != null && fishingRod != null)
            {
                var start = FishingScreen(fishingRod.TransformPoint(0,0,1.84f));
                var end = FishingScreen(fishingFloat.position);
                if(hooked!=null && fishingPhase!=FishingPhase.Waiting)
                {
                    var mouth=FishingScreen(hooked.spine[0]);
                    for(int j=0;j<7;j++)
                    {
                        var pt=Vector2.Lerp(end,mouth,j/7f);
                        Fill(new Rect(pt.x,pt.y,Mathf.Max(1,k),Mathf.Max(1,k)),new Color(.84f,.89f,.8f,.8f));
                    }
                }
                for (int i = 1; i <= 22; i++)
                {
                    float u = i/22f;
                    var p = Vector2.Lerp(start,end,u);
                    p.y += 20*k*u*(1-u);
                    Fill(new Rect(p.x,p.y,Mathf.Max(1,k),Mathf.Max(1,k)),new Color(.87f,.87f,.76f,.78f));
                }
            }
            var mint = new Color(.62f,.96f,.71f,.95f);
            var hint = new Rect(w*.08f, h*.79f, w*.56f, 26*k);
            string label = null;
            if (fishingPhase == FishingPhase.Ready || fishingPhase == FishingPhase.Charge)
                label = "Удерживай слева и отпусти для заброса";
            else if (fishingPhase == FishingPhase.Waiting) label = "Ожидание клёва";
            else if (fishingPhase == FishingPhase.Result) label = fishingResult;
            else if (fishingPhase == FishingPhase.ReelPause || fishingPhase == FishingPhase.Reel)
                label = "ВЫВАЖИВАНИЕ   " + reelDone + " / " + reelTotal;
            if (label != null) GUI.Label(hint,label,sBtn);
            if (fishingPhase == FishingPhase.Charge)
            {
                var bar = new Rect(w*.18f,hint.yMax+4*k,w*.32f,6*k);
                Fill(bar,new Color(.16f,.18f,.22f,.9f));
                bar.width *= FishingProgress;
                Fill(bar,mint);
            }
            if (fishingPhase == FishingPhase.Hook)
            {
                var p = FishingScreen(floatTarget);
                float r = Mathf.Max(24*k, h*.047f);
                FishingRing(p,r,mint);
                FishingRing(p,r*Mathf.Lerp(2.45f,1f,FishingProgress),new Color(.96f,.83f,.49f, .93f));
                GUI.Label(new Rect(p.x-59*k,p.y-r*.48f,118*k,r),"ПОДСЕЧЬ",sSmallBtn());
            }
            if (fishingPhase == FishingPhase.Reel)
            {
                var centre = new Vector2(w*.76f,h*.46f);
                float r = Mathf.Max(52*k,h*.11f);
                var plate = new Rect(centre.x-r,centre.y-r,r*2,r*2);
                var old = GUI.color;
                GUI.color = new Color(.04f,.065f,.08f,.90f); GUI.DrawTexture(plate,texDisc); GUI.color = old;
                for (int i = 0; i < 72; i++)
                {
                    float u = i/72f;
                    float angle = (u-.25f)*Mathf.PI*2;
                    Vector2 point = centre + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*r;
                    bool window = Mathf.Abs(u-reelCentre) <= reelHalf;
                    float d = (window ? 6f : 3f)*k;
                    Fill(new Rect(point.x-d*.5f,point.y-d*.5f,d,d),
                        window ? mint : new Color(.49f,.56f,.64f,.8f));
                }
                float turn = (FishingProgress-.25f)*360f;
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(turn,centre);
                Fill(new Rect(centre.x,centre.y-1.5f*k,r-7*k,3*k),new Color(1f,.83f,.48f,1));
                GUI.matrix = m;
            }
        }

        void FishingRing(Vector2 p, float r, Color color)
        {
            var old = GUI.color; GUI.color = color;
            GUI.DrawTexture(new Rect(p.x-r,p.y-r,r*2,r*2), texRing);
            GUI.color = old;
        }

        static bool ReadFish(string item, out FishSpecies fish, out int weight)
        {
            fish = null; weight = 0;
            if (!item.StartsWith(FishInventoryPrefix, System.StringComparison.Ordinal)) return false;
            int split = item.IndexOf('|', FishInventoryPrefix.Length);
            if (split < 0 || !int.TryParse(item.Substring(FishInventoryPrefix.Length, split-FishInventoryPrefix.Length), out int species) ||
                species < 0 || species >= fishSpecies.Length || !int.TryParse(item.Substring(split+1), out weight) || weight <= 0)
                return false;
            fish = fishSpecies[species];
            return true;
        }
    }
}
