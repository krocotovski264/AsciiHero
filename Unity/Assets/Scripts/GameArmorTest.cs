using UnityEngine;
using Packet = AsciiHero.LanTransport.Message;
using Stage = AsciiHero.ArmorTestRound.Stage;

namespace AsciiHero
{
    public partial class Game
    {
        const string ArmorTestStart = "armor_test_start", ArmorTestRoom = "armor_test_room";
        const string ArmorTestSolo = "solo";
        const int ArmorTestHealth = 40, ArmorTestLeftLeg = 1 << 3;
        const float ArmorTestPickupRadius = 1.05f;
        static readonly Vector2 ArmorTestCenter = new Vector2(5, 5);

        ArmorTestRound armorTest;
        Packet armorTestState;
        ArmourPile armorTestPile;
        StoryCampaign previousTestCampaign;
        StoryLocation previousTestLocation;
        Vector3 previousTestPosition;
        float previousTestHeading, previousTestClock, previousTestPassCooldown;
        bool previousTestAutoAfterScene;
        int previousTestHealth;
        float previousTestAutoTimer;
        bool[] previousTestLimbs, previousTestBroken;
        int[] previousTestStrength;
        float armorTestLoadedAt = -1;
        int armorTestReduced = -1, armorTestRestored = -1, armorTestCollectRequest = -1;
        int armorTestReadyRequest = -1;
        string ArmorTestPlayer => lan != null ? lanId : ArmorTestSolo;

        static StoryCampaign CreateArmorTestCampaign()
        {
            var campaign = new StoryCampaign();
            foreach (var id in new[] { ArmorTestStart, ArmorTestRoom })
            {
                var map = new StoryMap { tile = 10, interior = true, floorOnly = true };
                map.tiles.Add(new StoryMap.Tile { i = 0, j = 0, b = "room", s = "F" });
                campaign.areas.Add(new StoryCampaign.Area
                {
                    id = id, kind = "interior", map = map, spawn = ArmorTestCenter,
                    title = id == ArmorTestStart ? "Тест брони · 1/2" : "Тест брони · 2/2"
                });
            }
            campaign.passages.Add(new StoryPassage
            {
                from = ArmorTestStart, to = ArmorTestRoom,
                pA = new Vector2(5, 9.25f), nA = Vector2.up, styleA = "trail",
                pB = new Vector2(5, .75f), nB = Vector2.down, styleB = "trail",
                radius = .75f
            });
            return campaign;
        }

        void StartArmorTest()
        {
            if (loadBusy || world || armorTest != null) return;
            previousTestCampaign = storyCampaign;
            previousTestLocation = sLast;
            previousTestPosition = sLastPos;
            previousTestHeading = sLastHeading;
            previousTestClock = gameClock;
            previousTestPassCooldown = passCd;
            previousTestAutoAfterScene = autoAfterScene;
            previousTestAutoTimer = autoT;
            previousTestHealth = hp;
            previousTestLimbs = (bool[])limbs.Clone();
            previousTestStrength = (int[])integrity.Strength.Clone();
            previousTestBroken = (bool[])integrity.Broken.Clone();

            armorTest = new ArmorTestRound();
            storyCampaign = CreateArmorTestCampaign();
            if (worldLightsRoot == null) SetupWorldLights();
            passCd = 0;
            integrity.Reset();
            player.SetLimbs(limbs);

            var session = lan;
            RunLoading("Загрузка теста брони", () => loadWork = BuildStoryLocationCo(ArmorTestStart), () =>
            {
                if (lan != session) return;
                var area = SLoc(ArmorTestStart);
                if (area == null)
                {
                    EndArmorTest();
                    ShowToast("Не удалось загрузить тест брони");
                    return;
                }
                inMenu = false;
                StoryGo(area, area.SpawnW, 0);
            });
        }

        void EndArmorTest()
        {
            if (armorTest == null) return;
            for (int i = sLocs.Count - 1; i >= 0; i--)
            {
                var area = sLocs[i];
                if (area.region != ArmorTestStart && area.region != ArmorTestRoom) continue;
                if (loc == area) loc = null;
                DiscardStoryLocation(area);
                sLocs.RemoveAt(i);
            }
            storyCampaign = previousTestCampaign;
            sLast = previousTestLocation;
            sLastPos = previousTestPosition;
            sLastHeading = previousTestHeading;
            gameClock = previousTestClock;
            passCd = previousTestPassCooldown;
            autoAfterScene = previousTestAutoAfterScene;
            autoT = previousTestAutoTimer;
            integrity.Load(previousTestHealth, previousTestLimbs, previousTestStrength, previousTestBroken);
            player.SetLimbs(limbs);

            armorTest = null;
            armorTestState = null;
            armorTestPile = null;
            armorTestLoadedAt = -1;
            armorTestReduced = armorTestRestored = armorTestCollectRequest = armorTestReadyRequest = -1;
            previousTestCampaign = null;
            previousTestLocation = null;
        }

        void ArmorTestRegionChanged(string previous, StoryLocation area)
        {
            if (armorTest == null) return;
            armorTestLoadedAt = -1;
            armorTestReadyRequest = armorTestCollectRequest = -1;
            if (area.region == ArmorTestRoom && armorTestPile == null)
            {
                var center = area.ToWorld(ArmorTestCenter) - area.origin;
                armorTestPile = NatureLib.Pile(mats, area.root.transform, center, 0, new[] { 0, 1, 2, 4 }, false);
                GlyphLayer.Build(armorTestPile.root);
            }
            if (lan == null) ArmorTestMembership(ArmorTestSolo, previous, area.region);
            ArmorTestUpdatePile();
        }

        void ArmorTestMembership(string id, string previous, string current)
        {
            if (armorTest == null || current == previous) return;
            if ((current == ArmorTestRoom && armorTest.Enter(id)) ||
                (previous == ArmorTestRoom && armorTest.Leave(id)))
                ArmorTestPublish();
        }

        void ArmorTestPublish()
        {
            var state = new Packet
            {
                kind = "armor_test_state", region = ArmorTestRoom, id = armorTest.First,
                number = armorTest.Number, activity = (int)armorTest.Current
            };
            ArmorTestReceive(state);
            if (lanHost) LanSendToRoom(ArmorTestRoom, state);
        }

        void ArmorTestReceive(Packet state)
        {
            if (armorTest == null || state.region != ArmorTestRoom) return;
            armorTestState = state;
            ArmorTestUpdatePile();
        }

        void ArmorTestUpdatePile()
        {
            if (armorTestPile != null)
                armorTestPile.root.SetActive(armorTestState?.activity != (int)Stage.Collected);
        }

        static bool ArmorTestNearPile(Vector3 at, float radius)
        {
            var center = StoryAreaOrigin(1) + StoryLocation.L3(ArmorTestCenter);
            return new Vector2(at.x - center.x, at.z - center.z).sqrMagnitude <= radius * radius;
        }

        void ArmorTestAction(Packet request, Vector3 at)
        {
            if (armorTest == null || request.region != ArmorTestRoom) return;
            var stage = request.kind == "armor_test_ready" ? Stage.Reduced : Stage.Collected;
            if (stage == Stage.Collected && !ArmorTestNearPile(at, ArmorTestPickupRadius)) return;
            if (armorTest.Advance(request.id, request.number, stage)) ArmorTestPublish();
        }

        void ArmorTestSend(string kind, int round)
        {
            var request = new Packet { kind = kind, region = ArmorTestRoom, id = ArmorTestPlayer, number = round };
            if (LanGuestOnly)
            {
                if (kind == "armor_test_collect") lan.Send(1, LanPose());
                lan.Send(1, request);
            }
            else ArmorTestAction(request, pos);
        }

        void ArmorTestTick()
        {
            if (LanRegion != ArmorTestRoom) return;
            if (armorTestLoadedAt < 0) armorTestLoadedAt = Time.unscaledTime;
            var state = armorTestState;
            if (state == null || state.id != ArmorTestPlayer) return;
            int round = state.number;
            switch ((Stage)state.activity)
            {
                case Stage.Waiting:
                    if (armorTestReadyRequest == round || Time.unscaledTime - armorTestLoadedAt < 2f) return;
                    armorTestReadyRequest = round;
                    ArmorTestSend("armor_test_ready", round);
                    // Offline and the host receive their own confirmation synchronously.
                    if (armorTestState.activity == (int)Stage.Reduced) ArmorTestReduce(round);
                    break;
                case Stage.Reduced:
                    if (armorTestReduced != round) { ArmorTestReduce(round); return; }
                    if (armorTestCollectRequest == round || !ArmorTestNearPile(pos, ArmorTestPickupRadius)) return;
                    armorTestCollectRequest = round;
                    ArmorTestSend("armor_test_collect", round);
                    break;
                case Stage.Collected:
                    if (armorTestRestored == round || armorTestReduced != round) return;
                    armorTestRestored = round;
                    integrity.Reset();
                    player.SetLimbs(limbs);
                    ShowToast("Броня собрана · 100%");
                    break;
            }
        }

        void ArmorTestReduce(int round)
        {
            armorTestReduced = round;
            integrity.Load(ArmorTestHealth, ArmorTestLimbs(ArmorTestLeftLeg), null, null);
            player.SetLimbs(limbs);
            player.ResetSim();
            ShowToast("Торс и левая нога · 40%");
        }

        static bool[] ArmorTestLimbs(int mask)
        {
            var present = new bool[BodyIntegrity.PieceCount];
            for (int i = 0; i < present.Length; i++) present[i] = (mask & (1 << i)) != 0;
            return present;
        }

        int ArmorTestMask()
        {
            int mask = 0;
            for (int i = 0; i < limbs.Length; i++) if (limbs[i]) mask |= 1 << i;
            return mask;
        }

        void ArmorTestGUI()
        {
            var area = (StoryLocation)loc;
            var passage = area.passages[0];
            var point = sceneCam.WorldToScreenPoint(area.ToWorld(passage.P(area.region), .17f));
            var label = area.region == ArmorTestStart ? "▲  К БРОНЕ" : "▲  К ТОЧКЕ СПАВНА";
            if (point.z > 0) GUI.Label(new Rect(point.x - 55 * k, Screen.height - point.y - 20 * k, 150 * k, 22 * k), label, sSmall);
            GUI.Label(new Rect(safe.x + 12 * k, safe.y + 8 * k, 300 * k, 26 * k), area.title + "   ·   " + hp + "%", sSmall);
        }
    }
}
