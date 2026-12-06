using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using UnityEngine;
using Packet = AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    public partial class Game
    {
        const int LanHandoffPartSize = 120000, LanHandoffMaxParts = 32;

        [Serializable] sealed class LanCheckpoint
        {
            public string session, formerHost, successor, address;
            public bool started;
            public LanWorld state;
            public string[] armorOccupants;
            public int armorRound;
            public string armorFirst;
        }

        string lanSuccessor, lanCandidateSet, lanCheckpointToken;
        LanCheckpoint lanCheckpoint, lanRecovery;
        readonly StringBuilder lanCheckpointBuffer = new StringBuilder();
        int lanCheckpointParts, lanCheckpointIndex;
        float lanNextCheckpoint, lanHandoffExitAt, lanReconnectAt, lanRecoveryUntil, lanArmorRecoveryUntil;
        readonly HashSet<string> lanArmorRecovery = new HashSet<string>();

        bool LanHandoffBusy => lanRecovery != null || lanHandoffExitAt > 0;

        void LanClearHandoff()
        {
            lanCheckpoint = lanRecovery = null;
            lanSuccessor = lanCandidateSet = lanCheckpointToken = null;
            lanCheckpointBuffer.Clear();
            lanCheckpointParts = lanCheckpointIndex = 0;
            lanNextCheckpoint = lanHandoffExitAt = lanReconnectAt = lanRecoveryUntil = lanArmorRecoveryUntil = 0;
            lanArmorRecovery.Clear();
        }

        bool LanPublishCheckpoint()
        {
            if (!lanHost || lanWorld == null || lanHandoffExitAt > 0 || lanMembers.Count == 0) return false;

            var candidates = lanMembers.Values.Where(m => m.address != null && !m.leaving &&
                lan.RemoteAddress(m.peer) != null).ToArray();
            if (lanStarted && candidates.Any(m => m.pose != null))
                candidates = candidates.Where(m => m.pose != null).ToArray();
            if (candidates.Length == 0) return false;

            string candidateSet = string.Join(",", candidates.Select(m => m.id).OrderBy(id => id, StringComparer.Ordinal));
            if (lanCandidateSet != candidateSet)
            {
                lanCandidateSet = candidateSet;
                lanSuccessor = candidates[UnityEngine.Random.Range(0, candidates.Length)].id;
            }
            var successor = candidates.First(m => m.id == lanSuccessor);
            lanWorld.session = lanWorld.session ?? Guid.NewGuid().ToString("N");
            LanCaptureWorld();
            var guests = new List<LanGuest>(lanWorld.guests.Where(g => g.id != lanId));
            if (lanWorld.host != null) guests.Add(new LanGuest { id = lanId, save = lanWorld.host });

            var checkpoint = new LanCheckpoint
            {
                session = lanWorld.session, formerHost = lanId, successor = successor.id, address = successor.address,
                started = lanStarted && successor.pose != null,
                state = new LanWorld
                {
                    session = lanWorld.session, worldId = lanWorld.worldId, pvp = lanWorld.pvp, armorTest = lanWorld.armorTest,
                    campaign = lanWorld.campaign, guests = guests, areas = lanAreas.Values.ToList()
                },
                armorRound = armorTest?.Number ?? 0, armorFirst = armorTest?.First,
                armorOccupants = armorTest?.Occupants()
            };
            string json = JsonUtility.ToJson(checkpoint);
            if (json.Length == 0 || json.Length > LanHandoffPartSize * LanHandoffMaxParts) return false;
            int count = (json.Length + LanHandoffPartSize - 1) / LanHandoffPartSize;
            string token = Guid.NewGuid().ToString("N");
            for (int i = 0; i < count; i++)
            {
                int offset = i * LanHandoffPartSize;
                var frame = new Packet
                {
                    kind = "handoff_state", token = token, number = i, activity = count,
                    text = json.Substring(offset, Math.Min(LanHandoffPartSize, json.Length - offset))
                };
                foreach (var member in lanMembers.Values) if (!member.leaving) lan.Send(member.peer, frame);
            }
            return true;
        }

        void LanReadCheckpoint(Packet p)
        {
            if (lanArrival == null || lanRecovery != null || p.activity < 1 || p.activity > LanHandoffMaxParts ||
                string.IsNullOrEmpty(p.text) || p.text.Length > LanHandoffPartSize ||
                !Guid.TryParseExact(p.token, "N", out _)) return;
            if (p.number == 0)
            {
                lanCheckpointToken = p.token;
                lanCheckpointParts = p.activity;
                lanCheckpointIndex = 0;
                lanCheckpointBuffer.Clear();
            }
            if (p.token != lanCheckpointToken || p.activity != lanCheckpointParts || p.number != lanCheckpointIndex) return;
            lanCheckpointBuffer.Append(p.text);
            if (++lanCheckpointIndex != lanCheckpointParts) return;

            var checkpoint = ReadLanJson<LanCheckpoint>(lanCheckpointBuffer.ToString());
            lanCheckpointBuffer.Clear();
            lanCheckpointToken = null;
            if (checkpoint?.state?.guests == null || checkpoint.state.areas == null ||
                checkpoint.state.session != checkpoint.session || checkpoint.session != lanArrival.session ||
                !Guid.TryParseExact(checkpoint.session, "N", out _) ||
                !Guid.TryParseExact(checkpoint.successor, "N", out _) ||
                !IPAddress.TryParse(checkpoint.address, out var address) || !LanTransport.IsLanAddress(address)) return;
            lanCheckpoint = checkpoint;
        }

        bool LanHandOffAndLeave()
        {
            if (!lanHost || lanMembers.Count == 0) return false;
            LanFlushArea();
            if (!LanPublishCheckpoint()) return false;
            LanSave();
            lanHandoffExitAt = Time.unscaledTime + 4f;
            foreach (var member in lanMembers.Values) lan.CloseAfterSend(member.peer);
            lanStatus = "Передаём лобби новому хосту…";
            return true;
        }

        bool LanRecoverHost()
        {
            if (lanHost || lanLeaveUntil > 0 || lanCheckpoint == null) return false;
            if (lanRecovery != null) { LanRetryHost(); return true; }
            lanRecovery = lanCheckpoint;
            lan.Dispose();
            lanOwner = lanConfirmedRegion = null;
            lanRecoveryUntil = Time.unscaledTime + 18f;
            lanReconnectAt = Time.unscaledTime + .3f;
            lanStatus = "Хост вышел. Переподключаем лобби…";
            return true;
        }

        void LanRetryHost()
        {
            lan?.Dispose();
            lanReconnectAt = Time.unscaledTime + 1f;
        }

        bool LanHandoffTick(float now)
        {
            if (lanHandoffExitAt > 0)
            {
                if (now >= lanHandoffExitAt || lanMembers.Values.All(m => lan.RemoteAddress(m.peer) == null)) LanClose(true);
                return true;
            }
            if (lanRecovery != null)
            {
                if (loadBusy) { lanRecoveryUntil = now + 18f; return true; }
                if (now >= lanRecoveryUntil)
                {
                    LanClose(true);
                    lanStatus = "Не удалось подключиться к новому хосту.";
                    return true;
                }
                if (lanReconnectAt > 0 && now >= lanReconnectAt)
                {
                    lanReconnectAt = 0;
                    if (lanRecovery.successor == lanId) { LanBecomeHost(); return lanRecovery != null; }
                    lan?.Dispose();
                    lan = new LanTransport();
                    lan.Join(IPAddress.Parse(lanRecovery.address));
                }
                return lanReconnectAt > 0;
            }
            if (!lanHost) return false;
            if (lanArmorRecoveryUntil > 0 && now >= lanArmorRecoveryUntil)
            {
                lanArmorRecoveryUntil = 0;
                foreach (string id in lanArmorRecovery) ArmorTestMembership(id, ArmorTestRoom, null);
                lanArmorRecovery.Clear();
            }
            if (now >= lanNextCheckpoint)
            {
                lanNextCheckpoint = now + 5f;
                LanPublishCheckpoint();
            }
            return false;
        }

        void LanBecomeHost()
        {
            var checkpoint = lanRecovery;
            try
            {
                lan?.Dispose();
                lan = new LanTransport();
                lan.Host(checkpoint.state.armorTest ? "Тест брони" : "Сетевой мир" + (checkpoint.state.pvp ? " · PvP" : ""));
                LanWifiDiscovery(true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("LAN handoff: " + e.Message);
                LanRetryHost();
                return;
            }
            lanRecovery = lanCheckpoint = null;
            lanHost = true;
            lanWorld = checkpoint.state;
            lanPvp = lanWorld.pvp;
            lanWorld.host = lanWorld.guests.FirstOrDefault(g => g.id == lanId)?.save;
            var personal = lanWorld.guests.FirstOrDefault(g => g.id == lanId);
            lanWorld.guests.RemoveAll(g => g.id == lanId);
            lanSlot = LanFindHandoffSlot(lanWorld.worldId);
            lanStarted = checkpoint.started && LanRegion != null;
            lanAnnounced = lanStarted;
            lanHostAddress = LanTransport.LocalAddress();
            if (string.IsNullOrEmpty(lanHostAddress)) lanHostAddress = checkpoint.address;
            lanCampaign = lanWorld.campaign;
            lanArrival = null;
            lanPoses.Clear();
            lanOwners.Clear();
            lanAreas.Clear();
            LanClearAvatars();
            foreach (var area in lanWorld.areas)
                if (area != null && !string.IsNullOrEmpty(area.region)) lanAreas[area.region] = area;

            if (armorTest != null)
            {
                armorTest.Restore(checkpoint.armorRound, checkpoint.armorFirst, checkpoint.armorOccupants);
                foreach (var id in armorTest.Occupants())
                    if (id != checkpoint.formerHost) lanArmorRecovery.Add(id);
                ArmorTestMembership(checkpoint.formerHost, ArmorTestRoom, null);
                lanArmorRecoveryUntil = Time.unscaledTime + 18f;
                ArmorTestPublish();
            }
            else if (LanRegion != null && lanWorld.campaign != null)
            {
                RestoreStoryState(lanWorld.campaign);
                LanShareCampaign(lanWorld.campaign);
            }

            if (LanRegion != null)
            {
                LanRegionChanged();
                if (personal?.rewards != null)
                    foreach (var reward in personal.rewards) LanReward(reward, true);
            }
            lanNextCheckpoint = 0;
            lanStatus = "Теперь вы хост лобби";
            ShowToast(lanStatus);
        }

        int LanFindHandoffSlot(string worldId)
        {
            if (lanWorld.armorTest) return 0;
            int free = -1;
            for (int i = 0; i < LanSlots; i++)
            {
                if (!string.IsNullOrEmpty(worldId) && ReadLanWorld(i, out var saved) && saved.worldId == worldId) return i;
                if (free < 0 && !File.Exists(LanPath(i)) && !File.Exists(LanPath(i) + ".bak")) free = i;
            }
            return free;
        }

        void LanResumeHandoff(LanArrival arrival)
        {
            lanRecovery = lanCheckpoint = null;
            lanStarted = arrival.started;
            lanAddress = lan.RemoteAddress(1)?.ToString() ?? lanAddress;
            lanPoses.Clear();
            LanClearAvatars();
            if (LanRegion != null)
            {
                LanShareCampaign(arrival.campaign);
                LanRegionChanged();
            }
            lanStatus = "Новый хост подключён";
            ShowToast(lanStatus);
        }
    }
}
