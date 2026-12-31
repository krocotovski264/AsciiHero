using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using UnityEngine;
using Packet = AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    public partial class Game
    {
        const int LanMenu = 5, LanSlots = 4, LanLimit = 10, ArmorTestLanVersion = 4;
        [Serializable] sealed class LanWorld
        {
            public string session, worldId;
            public SaveData host;
            public SaveData campaign;
            public bool pvp, armorTest, ratMountain;
            public int mazeSeed, mazePlayers;
            public List<LanGuest> guests = new List<LanGuest>();
            public List<LanArea> areas = new List<LanArea>();
        }
        [Serializable] sealed class LanGuest
        {
            public string id;
            public SaveData save;
            public List<Packet> rewards=new List<Packet>();
        }
        [Serializable] sealed class LanArea
        {
            public string region;
            public LanEnemy[] enemies, residents;
            public string[] opened;
            public int[] piles;
        }
        [Serializable] sealed class LanEnemy
        {
            public string id;
            public float x,z,heading;
            public int hp,effects;
            public bool moving,cut,guard;
        }
        [Serializable] sealed class LanArrival
        {
            public bool started,pvp,armorTest,handoffLocked;
            public int armorTestVersion, mazeSeed, mazePlayers;
            public bool ratMountain;
            public SaveData hero,campaign;
            public Packet[] rewards;
            public string region, session;
            public float x,z;
        }
        sealed class LanMember
        {
            public int peer;
            public string id, address;
            public Packet pose;
            public float last,hitAt,ratHitAt;
        }
        sealed class LanAvatar
        {
            public Character hero;
            public MotionActor motion;
            public StoryLocation area;
            public StoryLocation.CampaignAnimal mount;
            public Transform rod;
            public int armour = -1,outfit=-1;
            public ArmourBook aura;
        }

        LanTransport lan;
        LanWorld lanWorld;
        bool lanHost, lanStarted, lanCreatingHero, lanAnnounced, lanPvp, lanNewPvp;
        int lanSlot;
        string lanId,lanAddress="",lanHostAddress="",lanStatus="",lanOwner,lanConfirmedRegion,lanCaption,lanLastCaption;
        string lanCaptionRoom;
        float lanNextPose,lanNextArea,lanNextSave,lanLastPacket,lanNextHeartbeat,lanSearchUntil,lanLeaveUntil;
        bool lanCloseAfterLoading, lanCloseAfterLoadingTest;
        LanArrival lanArrival;
        SaveData lanCampaign;
        CharConfig lanSoloConfig;
        TouchScreenKeyboard lanKeyboard;
        readonly Dictionary<int,LanMember> lanMembers = new Dictionary<int,LanMember>();
        readonly Dictionary<string,string> lanOwners = new Dictionary<string,string>();
        readonly Dictionary<string,Packet> lanPoses = new Dictionary<string,Packet>();
        readonly Dictionary<string,LanAvatar> lanAvatars = new Dictionary<string,LanAvatar>();
        readonly Dictionary<string,LanArea> lanAreas = new Dictionary<string,LanArea>();
        readonly Dictionary<string,string> lanLobbies = new Dictionary<string,string>();
        readonly HashSet<string> lanSentHits = new HashSet<string>();
        readonly HashSet<string> lanReceipts = new HashSet<string>();
        readonly Dictionary<string,float> lanPendingLoot = new Dictionary<string,float>();
        string LanRegion => world && loc is StoryLocation area ? area.region : null;
        bool LanGuestOnly => lan != null && !lanHost;
        bool LanSimulatesArea => lan == null || (lanOwner == lanId && lanConfirmedRegion == LanRegion);
        static bool LanFinite(float n) => !float.IsNaN(n) && !float.IsInfinity(n) && Mathf.Abs(n)<100000;
        static string LanPath(int slot) => Path.Combine(Application.persistentDataPath,"lan", "world"+(slot+1)+".json");

        void LanIdentity()
        {
            if (lanId != null) return;
            lanId=PlayerPrefs.GetString("lan_player_id","");
            if (!Guid.TryParseExact(lanId,"N",out _))
            {
                lanId=Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString("lan_player_id",lanId);
                PlayerPrefs.Save();
            }
        }

        void LanSave()
        {
            if (!lanHost || lanWorld == null || !lanStarted || lanWorld.armorTest) return;
            if (world && story && LanRegion != null)
            {
                lanWorld.host = CaptureSave();
                lanWorld.campaign = new SaveData { clock=gameClock };
                StorySaveInto(lanWorld.campaign);
            }
            lanWorld.areas = lanAreas.Values.ToList();
            if (lanSlot < 0) return;
            string path=LanPath(lanSlot), temp=path+".tmp", backup=path+".bak";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp,JsonUtility.ToJson(lanWorld));
                if (File.Exists(path))
                {
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(path,backup);
                }
                File.Move(temp,path);
            }
            catch (Exception e) { Debug.LogWarning("LAN save: "+e.Message); lanStatus="Не удалось сохранить сетевой мир"; }
        }

        static bool ReadLanWorld(int slot,out LanWorld found)
        {
            found=null;
            foreach (var path in new[] { LanPath(slot),LanPath(slot)+".bak" })
            {
                if (!File.Exists(path)) continue;
                try { found=JsonUtility.FromJson<LanWorld>(File.ReadAllText(path)); }
                catch (Exception) { continue; }
                if (found?.host != null) return true;
            }
            found=null;
            return false;
        }

        void LanClose(bool leaveWorld)
        {
            LanResetUpdate();
            LanClearHandoff();
            bool hadSession=lan != null && (lanHost || lanArrival != null || lanCreatingHero);
            if (lanHost) { LanFlushArea(); LanSave(); }
            lan?.Dispose();
            LanWifiDiscovery(false);
            lan=null; lanHost=lanStarted=lanCreatingHero=lanAnnounced=false;
            lanOwner=lanConfirmedRegion=null;
            lanLeaveUntil=lanSearchUntil=0;
            lanArrival=null; lanCampaign=null; lanWorld=null;
            remoteCast.Clear();
            lanMembers.Clear(); lanOwners.Clear(); lanAreas.Clear(); lanPoses.Clear(); lanLobbies.Clear();
            lanSentHits.Clear(); lanPendingLoot.Clear(); lanReceipts.Clear();
            lanCaption=lanLastCaption=lanCaptionRoom=null;
            LanClearAvatars();
            if (leaveWorld && loadBusy)
            {
                lanCloseAfterLoading = true;
                lanCloseAfterLoadingTest = armorTest != null;
            }
            else if (leaveWorld && world) LeaveWorld();
            if (leaveWorld && hadSession) { inMenu=true; menuPage=LanMenu; menuFromWorld=false; invOpen=false; }
            if (lanSoloConfig != null && (leaveWorld || !world))
            {
                cfg=lanSoloConfig; lanSoloConfig=null; Rebuild();
            }
        }

        AndroidJavaObject lanWifiLock;

        bool LanCheckAndroidPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var version=new AndroidJavaClass("android.os.Build$VERSION"))
            using (var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var info=activity.Call<AndroidJavaObject>("getApplicationInfo"))
            {
                if (version.GetStatic<int>("SDK_INT")>=37 && info.Get<int>("targetSdkVersion")>=37)
                {
                    const string permission="android.permission.ACCESS_LOCAL_NETWORK";
                    if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                    {
                        UnityEngine.Android.Permission.RequestUserPermission(permission);
                        lanStatus="Разреши доступ к локальной сети и повтори вход";
                        return false;
                    }
                }
            }
#endif
            return true;
        }

        void LanWifiDiscovery(bool enable)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (enable && lanWifiLock==null)
            {
                try
                {
                    using (var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var context=activity.Call<AndroidJavaObject>("getApplicationContext"))
                    using (var wifi=context.Call<AndroidJavaObject>("getSystemService","wifi"))
                        lanWifiLock=wifi.Call<AndroidJavaObject>("createMulticastLock","AsciiHero LAN");
                    lanWifiLock.Call("setReferenceCounted",false);
                    lanWifiLock.Call("acquire");
                }
                catch (Exception e) { Debug.LogWarning("LAN Wi-Fi: "+e.Message); lanWifiLock?.Dispose(); lanWifiLock=null; }
            }
#endif
            if (!enable && lanWifiLock!=null)
            {
                try { lanWifiLock.Call("release"); }
                catch (Exception) { }
                lanWifiLock.Dispose();
                lanWifiLock=null;
            }
        }

        void LanCreateLobby(int slot, bool testLobby = false, bool ratMountain = false)
        {
            if (!LanCheckAndroidPermission()) return;
            LanClose(false); LanIdentity();
            lanSlot=slot;
            if (testLobby) lanWorld = new LanWorld { armorTest = true, ratMountain = ratMountain };
            else if (!ReadLanWorld(slot,out lanWorld))
            {
                if (File.Exists(LanPath(slot)) || File.Exists(LanPath(slot)+".bak"))
                { lanStatus="Сохранение сетевого мира повреждено"; return; }
                lanWorld=new LanWorld { pvp=lanNewPvp };
            }
            lanWorld.worldId = lanWorld.worldId ?? lanWorld.session ?? Guid.NewGuid().ToString("N");
            lanWorld.session = Guid.NewGuid().ToString("N");
            lanWorld.guests = lanWorld.guests ?? new List<LanGuest>();
            foreach (var area in lanWorld.areas ?? new List<LanArea>())
                if (area != null && !string.IsNullOrEmpty(area.region)) lanAreas[area.region]=area;
            lanPvp=lanWorld.pvp;
            lan=new LanTransport();
            try
            {
                LanWifiDiscovery(true);
                lan.Host(ratMountain ? RatMaze.Title : testLobby ? "Тест брони" : "Мир "+(slot+1)+(lanPvp ? " · PvP" : ""));
                lanHostAddress=LanTransport.LocalAddress();
                lanHost=true; lanStatus="";
            }
            catch (Exception)
            {
                LanClose(false);
                lanStatus="Не удалось открыть лобби. Порт 38761 может быть занят.";
            }
        }

        void LanSearch()
        {
            if (!LanCheckAndroidPermission()) return;
            LanClose(false); LanIdentity();
            lan=new LanTransport();
            try { LanWifiDiscovery(true); lan.Search(); lanStatus="Поиск по Wi‑Fi…"; lanSearchUntil=Time.unscaledTime+2.6f; }
            catch (Exception) { lanStatus="Поиск недоступен. Введи IP хоста вручную."; }
        }

        void LanJoin(string address)
        {
            if (!IPAddress.TryParse(address.Trim(),out var ip) || !LanTransport.IsLanAddress(ip))
            { lanStatus="Введи IPv4-адрес хоста"; return; }
            if (!LanCheckAndroidPermission()) return;
            LanClose(false); LanIdentity();
            lan=new LanTransport(); lanAddress=address.Trim();
            lanStatus="Подключение к "+lanAddress;
            lanLastPacket=Time.unscaledTime;
            lan.Join(ip);
        }

        void LanStartHost()
        {
            if (!lanHost || loadBusy || world || lanCreatingHero) return;
            LanLockHandoff();
            foreach (var member in lanMembers.Values) lan.Send(member.peer, new Packet { kind = "handoff_lock" });
            if (lanWorld.ratMountain)
            {
                lanWorld.mazeSeed = System.Guid.NewGuid().GetHashCode();
                lanWorld.mazePlayers = lanMembers.Count + 1;
                StartTest(new RatMaze(lanWorld.mazeSeed,lanWorld.mazePlayers));
                return;
            }
            if (lanWorld.armorTest) { StartArmorTest(); return; }
            lanSoloConfig=cfg.Clone();
            if (lanWorld.host == null)
            {
                lanCreatingHero=true;
                NewGame();
                cfg=new CharConfig { shadow=true };
                ResetBody(); Rebuild();
            }
            else
            {
                var save = lanWorld.host;
                var campaign = lanWorld.campaign;
                if (campaign != null)
                {
                    save.storyDone = campaign.storyDone; save.storyFlags = campaign.storyFlags;
                    save.deadFoes = campaign.deadFoes; save.openChests = campaign.openChests;
                    save.skull = campaign.skull; save.clock = campaign.clock;
                }
                LoadSaveData(save,"Сетевой мир");
            }
        }

        void LanStartGuest()
        {
            if (lanArrival == null || !lanArrival.started || lanCreatingHero || world) return;
            if (lanArrival.ratMountain) { StartTest(new RatMaze(lanArrival.mazeSeed,lanArrival.mazePlayers)); return; }
            if (lanArrival.armorTest) { StartArmorTest(); return; }
            lanSoloConfig=cfg.Clone();
            if (lanArrival.hero != null)
            {
                LoadLanGuest(lanArrival.hero);
                return;
            }
            lanCreatingHero=true;
            NewGame();
            cfg=new CharConfig { shadow=true };
            ResetBody(); Rebuild();
        }

        void LoadLanGuest(SaveData heroSave)
        {
            PrepareStory();
            ResetStory();
            if (lanCampaign != null) LanShareCampaign(lanCampaign);
            ApplySavedHero(heroSave);
            string region = heroSave.loc != null && heroSave.loc.StartsWith("story:",StringComparison.Ordinal)
                ? heroSave.loc.Substring(6) : lanArrival.region;
            if (string.IsNullOrEmpty(region)) region=InitialStoryRegion;
            WithStoryLocation(region, location =>
            {
                var spawn = heroSave.loc == null ? location.SpawnW : new Vector3(heroSave.x,0,heroSave.z);
                StoryGo(location,spawn,heroSave.heading);
            });
        }

        bool LanStartStory()
        {
            if (!LanGuestOnly || !lanCreatingHero) return false;
            var fresh=CaptureSave();
            fresh.loc=null;
            LoadLanGuest(fresh);
            return true;
        }

        void LanMenuUI(float cx,float top,float bottom)
        {
            float y=top+60*k,w=455*k,x=cx-w*.5f,row=35*k;
            if (Application.platform == RuntimePlatform.WebGLPlayer)
            { GUI.Label(new Rect(x,y,w,row),"LAN доступен в установленной игре",sSmall); return; }
            if (lanHost)
            {
                GUI.Label(new Rect(x,y,w,row),(lanWorld.ratMountain ? RatMaze.Title : lanWorld.armorTest ? "Тест брони" : lanSlot < 0 ? "Сетевое лобби" : "Лобби "+(lanSlot+1))+"   ·   "+(lanMembers.Count+1)+" / 10",sTitle);
                GUI.Label(new Rect(x,y+row,w,row),"IP "+(lanHostAddress.Length==0 ? "см. настройки Wi‑Fi" : lanHostAddress)+(lanPvp ? "   ·   PvP" : ""),sSmall);
                if (Button(new Rect(x,y+row*2,w,row),lanWorld.armorTest ? "НАЧАТЬ ТЕСТ" : lanWorld.host != null ? "ЗАГРУЗИТЬ МИР" : "СОЗДАТЬ МИР")) LanStartHost();
                GUI.Label(new Rect(x,y+row*3,w,row*1.6f),"Рекомендуем до 5 игроков. При 6–10 возможны ошибки и вылеты.",sSmall);
            }
            else if (lanArrival != null)
            {
                GUI.Label(new Rect(x,y,w,row),lanArrival.ratMountain ? RatMaze.Title : lanArrival.armorTest ? "Тест брони" : lanArrival.pvp ? "PvP включён" : "PvP отключён",sTitle);
                if (lanArrival.started && Button(new Rect(x,y+row,w,row),lanArrival.armorTest ? "ВОЙТИ В ТЕСТ" : lanArrival.hero == null ? "СОЗДАТЬ ГЕРОЯ" : "ВЕРНУТЬСЯ В МИР")) LanStartGuest();
                GUI.Label(new Rect(x,y+row*2,w,row),lanArrival.started ? "Рекомендуем до 5 игроков" : "Ждём, пока хост запустит мир",sSmall);
            }
            else
            {
                float half=(w-8*k)/2;
                if (Button(new Rect(x,y,half,row),"ПОИСК ПО WI‑FI")) LanSearch();
                if (Button(new Rect(x+half+8*k,y,half,row),lanNewPvp ? "PvP НОВОГО МИРА: ВКЛ" : "PvP НОВОГО МИРА: ВЫКЛ"))
                    lanNewPvp=!lanNewPvp;
                y+=row+4*k;
                if (Button(new Rect(x,y,half,row),string.IsNullOrEmpty(lanAddress) ? "ВВЕСТИ IP" : lanAddress))
                {
                    if (TouchScreenKeyboard.isSupported)
                        lanKeyboard=TouchScreenKeyboard.Open(lanAddress,TouchScreenKeyboardType.NumbersAndPunctuation);
                    else GUI.FocusControl("lanAddress");
                }
                if (!TouchScreenKeyboard.isSupported)
                {
                    GUI.SetNextControlName("lanAddress");
                    lanAddress=GUI.TextField(new Rect(x,y,half,row),lanAddress,15);
                }
                if (Button(new Rect(x+half+8*k,y,half,row),"ПОДКЛЮЧИТЬСЯ")) LanJoin(lanAddress);
                y+=row+7*k;
                for (int i=0;i<LanSlots;i++)
                {
                    bool exists=File.Exists(LanPath(i)) || File.Exists(LanPath(i)+".bak");
                    float bw=(w-12*k)/LanSlots;
                    if (Button(new Rect(x+i*(bw+4*k),y,bw,row),(exists ? "МИР " : "НОВЫЙ ")+(i+1),false,sSmallBtn())) LanCreateLobby(i);
                }
                y+=row+4*k;
                if (setDev)
                {
                    if (Button(new Rect(x,y,half,row),"ТЕСТ БРОНИ",false,sSmallBtn())) LanCreateLobby(0,true);
                    if (Button(new Rect(x+half+8*k,y,half,row),"КРЫСИНАЯ ГОРА",false,sSmallBtn())) LanCreateLobby(0,true,true);
                }
                else if (Button(new Rect(x,y,w,row),"СОЗДАТЬ ЛОББИ ТЕСТА БРОНИ")) LanCreateLobby(0, true);
                y+=row+4*k;
                foreach (var lobby in lanLobbies.Take(3).ToArray())
                {
                    if (Button(new Rect(x,y,w,row),lobby.Value+" · "+lobby.Key)) { LanJoin(lobby.Key); break; }
                    y+=row+3*k;
                }
            }
            if (!string.IsNullOrEmpty(lanStatus)) GUI.Label(new Rect(x,bottom-34*k,w,32*k),lanStatus,sSmall);
        }

        void LanRegionChanged()
        {
            if (lan == null || LanRegion == null) return;
            LanLockHandoff();
            lanCreatingHero=false; lanStarted=true;
            lanOwner=lanConfirmedRegion=null;
            lanPendingLoot.Clear(); lanSentHits.Clear();
            var pose=LanPose();
            if (lanHost)
            {
                LanAcceptPose(lanId,pose);
                LanSave();
                if (!lanAnnounced) { lanAnnounced=true; foreach (var m in lanMembers.Values) LanWelcome(m); }
            }
            else
            {
                lanPoses.Clear();
                LanClearAvatars();
                pose.kind="arrive";
                lan.Send(1,pose);
                if (lanArrival?.rewards!=null)
                {
                    var grants=lanArrival.rewards;
                    lanArrival.rewards=null;
                    foreach (var grant in grants) LanReward(grant,true);
                }
                LanSaveGuest();
            }
        }

        Packet LanPose() => new Packet { kind="pose",id=lanId,region=LanRegion,x=pos.x,y=pos.y,z=pos.z,
            heading=player.heading,number=hp,flag=player.Attacking,
            guard=player.guardHeld,flourish=kit.defence.elapsed,dash=dashT<DASH_T+.15f,text=cfg.sex.ToString(),
            mount=campaignMount!=null && mountedLocation!=null ? mountedLocation.LanMountIndex(campaignMount) : 0,
            pace=mountedSpeed,activity=IsFishing ? (int)fishingPhase : 0,
            armour=ArmorTestMask(),outfit=kit.OutfitCode() };

        void LanWelcome(LanMember m)
        {
            var guest=lanWorld.guests.FirstOrDefault(x=>x.id==m.id);
            var arrival=new LanArrival { started=lanStarted,pvp=lanPvp,armorTest=lanWorld.armorTest,ratMountain=lanWorld.ratMountain,mazeSeed=lanWorld.mazeSeed,mazePlayers=lanWorld.mazePlayers,hero=guest?.save,campaign=lanWorld.campaign,
                rewards=guest?.rewards?.ToArray(),armorTestVersion=ArmorTestLanVersion,
                region=LanRegion,x=pos.x,z=pos.z,session=lanWorld.session,handoffLocked=lanLobbyLocked };
            var packet = LanVersionPacket("welcome");
            packet.text = JsonUtility.ToJson(arrival);
            packet.number = lanMembers.Count + 1;
            lan.Send(m.peer, packet);
        }

        void PlayRatVoice(string cue, Vector3 at)
        {
            switch (cue)
            {
                case "ratAlert": Sound(cue, .9f, at); break;
                case "ratPain": Sound(cue, .8f, at); break;
                case "ratIdle": Sound(cue, .65f, at); break;
            }
        }

        // Only the area owner rolls the chance and runs the idle timer.
        void RatVoice(string cue, Vector3 at)
        {
            PlayRatVoice(cue, at);
            if (lan == null || LanRegion == null) return;
            var packet = new Packet { kind="ratVoice", region=LanRegion, text=cue, x=at.x, y=at.y, z=at.z };
            if (lanHost) LanSendToRoom(packet.region, packet);
            else lan.Send(1, packet);
        }

        void LanSendToRoom(string region,Packet p,int except=0)
        {
            foreach (var m in lanMembers.Values)
                if (m.peer!=except && m.pose?.region==region) lan.Send(m.peer,p);
        }

        bool IsLanOwner(string region,string owner) => region!=null && lanOwners.TryGetValue(region,out var active) && active==owner;

        void LanOwnerChanged(string region)
        {
            if (string.IsNullOrEmpty(region)) return;
            if (lanOwners.TryGetValue(region,out var owner) && lanPoses.TryGetValue(owner,out var active) && active.region==region) return;
            owner=region==RatMaze.Id && lanWorld?.ratMountain==true ? lanId
                : lanPoses.Values.FirstOrDefault(p=>p.region==region)?.id;
            if (owner == null) { lanOwners.Remove(region); return; }
            lanOwners[region]=owner;
            var update=new Packet { kind="authority",id=owner,region=region,
                text=lanAreas.TryGetValue(region,out var state) ? JsonUtility.ToJson(state) : null };
            LanSendToRoom(region,update);
            LanAuthority(update);
        }

        void LanAuthority(Packet p)
        {
            if (p.region!=LanRegion) return;
            lanOwner=p.id; lanConfirmedRegion=p.region;
            if (!string.IsNullOrEmpty(p.text))
            {
                var copy=ReadLanJson<LanArea>(p.text);
                if (copy!=null) LanApplyArea(copy);
            }
        }

        void LanAcceptPose(string id,Packet pose)
        {
            bool arriving=pose.kind=="arrive";
            pose.kind="pose";
            if (string.IsNullOrEmpty(pose.region) || pose.region.Length>120 ||
                !LanFinite(pose.x) || !LanFinite(pose.y) || !LanFinite(pose.z) || !LanFinite(pose.heading)) return;
            pose.id=id; pose.number=Mathf.Clamp(pose.number,0,100);
            if (!LanFinite(pose.pace)) pose.pace=0;
            pose.pace=Mathf.Clamp(pose.pace,0,8);
            if (pose.mount>0 && (pose.mount>256 || lanPoses.Values.Any(other=>other.id!=id &&
                other.region==pose.region && other.mount==pose.mount)))
            {
                pose.mount=0;
                if (id==lanId) LanMountDenied();
                else
                {
                    var denied=lanMembers.Values.FirstOrDefault(m=>m.id==id);
                    if (denied!=null) lan.Send(denied.peer,new Packet { kind="mount_denied" });
                }
            }
            lanPoses.TryGetValue(id,out var before);
            lanPoses[id]=pose;
            ArmorTestMembership(id, before?.region, pose.region);
            if (arriving || before?.region!=pose.region || (id==lanId && lanConfirmedRegion!=pose.region))
            {
                if (before!=null && before.region!=pose.region)
                {
                    LanSendToRoom(before.region,new Packet { kind="depart",id=id });
                    LanOwnerChanged(before.region);
                }
                LanOwnerChanged(pose.region);
                if (lanOwners.TryGetValue(pose.region,out var owner))
                {
                    var auth=new Packet { kind="authority",region=pose.region,id=owner,
                        text=lanAreas.TryGetValue(pose.region,out var copy) ? JsonUtility.ToJson(copy) : null };
                    if (id==lanId) LanAuthority(auth);
                    else
                    {
                        var peer=lanMembers.Values.FirstOrDefault(x=>x.id==id);
                        if (peer!=null)
                        {
                            lan.Send(peer.peer,auth);
                            foreach (var other in lanPoses.Values)
                                if (other.region==pose.region && other.id!=id) lan.Send(peer.peer,other);
                        }
                    }
                }
            }
            LanSendToRoom(pose.region,pose);
        }

        static T ReadLanJson<T>(string text) where T:class
        {
            if (string.IsNullOrEmpty(text)) return null;
            try { return JsonUtility.FromJson<T>(text); }
            catch (ArgumentException) { return null; }
        }

        void LanGameTick(float dt)
        {
            if (lanKeyboard!=null)
            {
                if (lanKeyboard.status==TouchScreenKeyboard.Status.Done) lanAddress=lanKeyboard.text;
                if (lanKeyboard.status!=TouchScreenKeyboard.Status.Visible) lanKeyboard=null;
            }
            if (lanCloseAfterLoading && !loadBusy)
            {
                lanCloseAfterLoading=false;
                if (world) LeaveWorld();
                if (lanCloseAfterLoadingTest) EndArmorTest();
                else ResetStory();
                lanCloseAfterLoadingTest = false;
                inMenu=true; menuPage=LanMenu;
            }
            if (lan==null) return;
            float time=Time.unscaledTime;
            if (LanHandoffTick(time)) return;
            if (lanSearchUntil>0 && time>=lanSearchUntil)
            {
                lanSearchUntil=0;
                LanWifiDiscovery(false);
                if (lanLobbies.Count==0) lanStatus="Лобби не найдено. Можно ввести IP хоста.";
            }
            if (lanLeaveUntil>0 && time>=lanLeaveUntil)
            { LanClose(true); lanStatus="Связь закрыта без подтверждения сохранения"; return; }
            for (int n=0;n<128 && lan!=null && lan.Read(out var e);n++)
            {
                if (e.error!=null)
                {
                    if (LanRecoverHost()) return;
                    LanClose(true); lanStatus="Сеть: "+e.error; return;
                }
                var p=e.message;
                if (p==null) continue;
                if (p.kind=="lobby" && e.address!=null)
                { lanLobbies[e.address]=p.text; lanStatus=""; continue; }
                if (lanHost) LanFromGuest(e.peer,p);
                else LanFromHost(p);
            }
            if (lan==null || lanRecovery != null) return;
            if (time>=lanNextHeartbeat)
            {
                lanNextHeartbeat=time+3;
                if (lanHost)
                {
                    foreach (var m in lanMembers.Values.ToArray())
                    {
                        if (time-m.last>22) { lan.Close(m.peer); LanRemove(m.peer); }
                        else lan.Send(m.peer,new Packet { kind="ping" });
                    }
                }
                else if (lanArrival!=null) lan.Send(1,new Packet { kind="ping" });
            }
            if (!lanHost && lanArrival!=null && time-lanLastPacket>22)
            {
                if (LanRecoverHost()) return;
                LanClose(true); lanStatus="Связь с хостом потеряна"; return;
            }
            if (!world || !story || loadBusy || LanRegion==null) return;
            if (time>=lanNextPose)
            {
                lanNextPose=time+.08f;
                var pose=LanPose();
                if (lanHost) LanAcceptPose(lanId,pose); else lan.Send(1,pose);
            }
            if (lanHost && armorTest == null) LanUpdateCaption();
            if (time>=lanNextArea && LanSimulatesArea)
            {
                lanNextArea=time+.18f;
                LanFlushArea();
            }
            if (armorTest == null && time>=lanNextSave)
            {
                lanNextSave=time+8;
                if (lanHost)
                {
                    LanSave();
                    foreach (var m in lanMembers.Values) lan.Send(m.peer,new Packet { kind="campaign",text=JsonUtility.ToJson(lanWorld.campaign) });
                }
                else LanSaveGuest();
            }
            LanDrawPlayers(dt);
        }

        void LanMountDenied()
        {
            if (campaignMount==null) return;
            Vector3 at=rideApproach;
            ReleaseCampaignMount();
            pos=Grounded(new Vector2(at.x,at.z));
            ShowToast("На это животное уже сел другой игрок");
        }

        void LanUpdateCaption()
        {
            string caption=sDir?.line==null ? null : sDir.choosing
                ? (sDir.line.choice?.FirstOrDefault() ?? "")+"  ·  выбор хоста"
                : (string.IsNullOrEmpty(sDir.line.who) ? "" : sDir.line.who+": ")+sDir.line.text;
            if (caption==lanLastCaption && LanRegion==lanCaptionRoom) return;
            if (lanCaptionRoom!=null && lanCaptionRoom!=LanRegion)
                LanSendToRoom(lanCaptionRoom,new Packet { kind="caption",region=lanCaptionRoom });
            lanLastCaption=caption; lanCaptionRoom=LanRegion;
            LanSendToRoom(LanRegion,new Packet { kind="caption",region=LanRegion,text=caption });
        }

        void LanGuestStoryTravel()
        {
            if (!LanGuestOnly || lanCampaign?.skull!=true || storyCampaign==null ||
                LanRegion!=InitialStoryRegion || loadBusy || passCd>0 ||
                string.IsNullOrEmpty(storyCampaign.yorickArrival)) return;
            passCd=1.5f;
            WithStoryLocation(storyCampaign.yorickArrival,area=>
            {
                if (LanGuestOnly && LanRegion==InitialStoryRegion)
                    Reprint(()=>StoryGo(area,area.SpawnW,Mathf.PI*.5f));
            });
        }

        void LanSaveGuest(bool leaving=false)
        {
            if (armorTest == null && LanRegion!=null) lan.Send(1,new Packet { kind="profile",region=LanRegion,text=JsonUtility.ToJson(CaptureSave()),flag=leaving,receipts=lanReceipts.ToArray() });
        }

        void LanEndGame()
        {
            if (LanHandoffBusy || LanHandOffAndLeave()) return;
            if (armorTest != null || !LanGuestOnly || LanRegion==null) { LanClose(true); return; }
            if (lanLeaveUntil>0) return;
            LanFlushArea();
            lan.Send(1,LanPose());
            LanSaveGuest(true);
            lanLeaveUntil=Time.unscaledTime+2.5f;
            ShowToast("Сохраняем прогресс у хоста");
        }

        void LanRemove(int peer)
        {
            if (!lanMembers.TryGetValue(peer,out var m)) return;
            lanMembers.Remove(peer); lanPoses.Remove(m.id);
            ArmorTestMembership(m.id, m.pose?.region, null);
            LanSendToRoom(m.pose?.region,new Packet { kind="depart",id=m.id });
            LanOwnerChanged(m.pose?.region);
            LanSave();
            LanPublishCheckpoint();
        }

        LanGuest LanGuestRecord(string id)
        {
            var record=lanWorld.guests.FirstOrDefault(x=>x.id==id);
            if (record!=null) return record;
            record=new LanGuest { id=id };
            lanWorld.guests.Add(record);
            return record;
        }

        void LanFromGuest(int peer,Packet p)
        {
            if (p.kind=="disconnected") { LanRemove(peer); return; }
            if (!lanMembers.TryGetValue(peer,out var m))
            {
                if (p.kind == "apk_offer") { LanReceiveUpdate(peer, p); return; }
                if (p.kind!="hello" || !Guid.TryParseExact(p.id,"N",out _) || p.id==lanId) return;
                if (lanMembers.Count>=LanLimit-1 || lanMembers.Values.Any(other=>other.id==p.id))
                { lan.Send(peer,new Packet { kind="reject",text="Лобби заполнено или герой уже подключён" }); return; }
                if (p.token != null && p.token != lanWorld.session)
                { lan.Send(peer,new Packet { kind="reject",text="Лобби недоступно" }); return; }
                if (!LanCheckGuestVersion(peer, p)) return;
                if (lanWorld.armorTest && p.number != ArmorTestLanVersion)
                { lan.Send(peer,new Packet { kind="reject",text="Для теста брони обновите игру на обоих устройствах" }); return; }
                m=new LanMember { peer=peer,id=p.id,last=Time.unscaledTime,address=lan.RemoteAddress(peer)?.ToString() };
                lanMembers.Add(peer,m); LanWelcome(m);
                LanPublishCheckpoint();
                if (lanMembers.Count==5)
                {
                    ShowToast("В лобби 6 игроков. Возможны ошибки и вылеты.");
                    foreach (var other in lanMembers.Values)
                        lan.Send(other.peer,new Packet { kind="party",number=6 });
                }
                return;
            }
            m.last=Time.unscaledTime;
            if (p.kind=="ping" || !lanStarted) return;
            if (p.kind=="pose" || p.kind=="arrive")
            {
                if (string.IsNullOrEmpty(p.region) || !LanFinite(p.x) || !LanFinite(p.y) || !LanFinite(p.z) || !LanFinite(p.heading)) return;
                if (storyCampaign==null || !storyCampaign.areas.Any(a=>a.id==p.region)) return;
                m.pose=p; LanAcceptPose(m.id,p); return;
            }
            if (m.pose==null || p.region!=m.pose.region) return;
            p.id=m.id;
            if (p.kind == "ratVoice")
            {
                if (!IsLanOwner(p.region, m.id)) return;
                if (p.region == LanRegion) PlayRatVoice(p.text, new Vector3(p.x, p.y, p.z));
                LanSendToRoom(p.region, p, peer);
                return;
            }
            if (lanWorld.ratMountain && p.kind=="ratHit" && p.region==RatMaze.Id)
            {
                if (m.pose.number<=0 || Time.unscaledTime<m.ratHitAt) return;
                m.ratHitAt=Time.unscaledTime+.21f;
                if(!LanFinite(p.pace) || !LanFinite(p.heading)) return;
                SweepWarren(new Vector3(m.pose.x,0,m.pose.z),p.heading,Mathf.Clamp(p.pace+.15f,.5f,2.65f),p.flag,false,Mathf.Clamp(p.number,10,20));
                return;
            }
            if (lanWorld.armorTest && !(lanWorld.ratMountain && p.kind=="pulse") && p.kind != "area" && p.kind != "pile" && p.kind != "reward") return;
            switch (p.kind)
            {
                case "profile":
                    var save=ReadLanJson<SaveData>(p.text);
                    if (save==null || save.loc!="story:"+p.region || !LanFinite(save.x) || !LanFinite(save.z)) return;
                    var record=LanGuestRecord(m.id);
                    save.x=m.pose.x; save.z=m.pose.z; save.heading=m.pose.heading;
                    if ((save.items?.Length ?? 0)>512 || (save.body?.Length ?? 0)>Body.N) return;
                    if (save.body!=null && save.body.Any(v=>!LanFinite(v))) return;
                    if (!LanFinite(save.height)) return;
                    save.items=save.items?.Where(x=>x!=null && x.Length<=160).ToArray();
                    save.storyFlags=save.storyDone=save.deadFoes=save.openChests=null;
                    record.save=save;
                    if (p.receipts!=null && p.receipts.Length<=512 && record.rewards!=null)
                    {
                        var received=new HashSet<string>(p.receipts);
                        if (record.rewards.RemoveAll(reward=>received.Contains(reward.token))>0)
                        {
                            LanSave();
                            lan.Send(peer,new Packet { kind="ack_reward",receipts=p.receipts });
                        }
                    }
                    if (p.flag)
                    {
                        LanSave();
                        lan.Send(m.peer,new Packet { kind="goodbye" });
                    }
                    break;
                case "area": LanReceiveArea(m.id,ReadLanJson<LanArea>(p.text)); break;
                case "strike": case "loot": case "pile": LanRouteAction(p); break;
                case "pulse": RemotePulse(p,peer); break;
                case "pvp": LanPvpEvent(p,m); break;
                case "reward":
                    var prize=ReadLanJson<Packet>(p.text);
                    if (prize!=null && prize.region==p.region && IsLanOwner(p.region,m.id)) LanForwardReward(prize);
                    break;
                case "rat_block":
                    if(ratMaze!=null && p.number>0 && p.number<=ratMaze.state.hunters.Length)
                    {
                        var hunter=ratMaze.state.hunters[p.number-1];
                        if(hunter!=null && hunter.pendingDefender==m.id && hunter.attack==p.pace && hunter.attack>=0)
                        {
                            hunter.pendingDefender=null;
                            hunter.Interrupt(ratMaze.state.clock);
                            RatSound(hunter.at,"block_clash",.65f,.85f);
                            ratMaze.sendIn=0;
                        }
                    }
                    break;
                case "enemy_damage":
                    if (IsLanOwner(p.region,m.id)) LanSendDamage(p.text,p.region,p.number,false,new Vector2(p.x,p.z));
                    break;
            }
        }

        void LanFromHost(Packet p)
        {
            lanLastPacket=Time.unscaledTime;
            switch (p.kind)
            {
                case "connected":
                    var hello = LanVersionPacket("hello");
                    hello.id = lanId;
                    hello.number = ArmorTestLanVersion;
                    hello.token = lanRecovery?.session;
                    lan.Send(1, hello);
                    break;
                case "apk_request":
                    if (lanArrival == null && p.build > 0 && p.build < lanInstalledBuild &&
                        lanUpdateCancel == null && lanUpdatePath == null) LanOfferUpdate(1);
                    break;
                case "apk_offer":
                    if (lanArrival == null) LanReceiveUpdate(1, p);
                    break;
                case "goodbye": LanClose(true); lanStatus="Прогресс сохранён у хоста"; break;
                case "disconnected":
                    if ((lanArrival == null &&
                        (lanUpdateCancel != null || lanUpdatePath != null || lanUpdateFingerprint != null)) ||
                        LanRecoverHost()) break;
                    goto case "reject";
                case "reject":
                    if (lanRecovery != null) { LanRetryHost(); break; }
                    LanClose(true); lanStatus=p.text ?? "Хост завершил сетевую игру"; break;
                case "welcome":
                    if (!LanSameVersion(p))
                    {
                        LanClose(true);
                        lanStatus = "Версии игры различаются. Установите одинаковую сборку на оба устройства.";
                        break;
                    }
                    var arrival = ReadLanJson<LanArrival>(p.text);
                    bool recovering = lanRecovery != null;
                    if (recovering && arrival?.session != lanRecovery.session) { LanRetryHost(); break; }
                    lanArrival = arrival;
                    if (lanArrival?.armorTest == true && lanArrival.armorTestVersion != ArmorTestLanVersion)
                    {
                        LanClose(true); lanStatus="Для теста брони обновите игру на обоих устройствах"; break;
                    }
                    if (lanArrival!=null)
                    {
                        lanPvp=lanArrival.pvp; lanCampaign=lanArrival.campaign;
                        if (lanArrival.handoffLocked || lanArrival.started) LanLockHandoff();
                        lanStatus=p.number>5 ? "6–10 игроков: возможны ошибки и вылеты." : "";
                    }
                    if (recovering) LanResumeHandoff();
                    break;
                case "handoff_lock": LanLockHandoff(); break;
                case "handoff_state": LanReadCheckpoint(p); break;
                case "party":
                    if (p.number>5) { lanStatus="6–10 игроков: возможны ошибки и вылеты."; ShowToast(lanStatus); }
                    break;
                case "campaign": LanShareCampaign(ReadLanJson<SaveData>(p.text)); break;
                case "pose": if (!string.IsNullOrEmpty(p.id)) lanPoses[p.id]=p; break;
                case "depart": if (p.id!=null) lanPoses.Remove(p.id); break;
                case "authority": LanAuthority(p); break;
                case "ratVoice":
                    if (p.region == LanRegion) PlayRatVoice(p.text, new Vector3(p.x, p.y, p.z));
                    break;
                case "ratMaze": if (ratMaze != null) ratMaze.Receive(p.text); break;
                case "armor_test_state": ArmorTestReceive(p); break;
                case "caption": lanCaption=p.text; lanCaptionRoom=p.region; break;
                case "mount_denied": LanMountDenied(); break;
                case "area":
                    var area=ReadLanJson<LanArea>(p.text);
                    if (area!=null) LanApplyArea(area);
                    break;
                case "strike": case "loot": case "pile": LanHandleAction(p); break;
                case "pulse": RemotePulse(p); break;
                case "reward": LanReward(p,true); break;
                case "ack_reward": if (p.receipts!=null) lanReceipts.ExceptWith(p.receipts); break;
                case "damage": if ((!p.flag || lanPvp) && p.region==LanRegion && p.number>0 && hp>0 && respawnT<=0) LanReceiveHit(Mathf.Min(12,p.number),new Vector2(p.x,p.z),p.activity,p.pace); break;
            }
        }
    }
}
