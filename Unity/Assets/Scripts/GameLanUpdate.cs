using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Packet = AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    public partial class Game
    {
        const string LanUpdateResumeKey = "lan_resume_after_apk";
        const string LanUpdateBridge = "com.asciihero.updates.LanUpdateProvider";
        long lanInstalledBuild;
        string lanInstalledApk, lanUpdateDirectory;
        bool lanUpdateInitialized;
        CancellationTokenSource lanUpdateCancel;
        Task<LanApkTransfer.Offer> lanPrepareApk;
        Task lanServeApk;
        Task<string> lanGetApk;
        LanApkTransfer.Offer lanApkOffer;
        int lanUpdatePeer;
        long lanUpdateBuild, lanUpdateSize, lanReceivedBytes;
        float lanUpdateDeadline;
        string lanUpdateFingerprint, lanUpdatePath, lanUpdateMessage;
        bool lanUpdateInstallOpened;
        bool LanUpdateModal => lanUpdatePath != null || lanGetApk != null || lanUpdateDeadline > 0;

        void LanInitUpdate()
        {
            if (lanUpdateInitialized) return;
            lanUpdateInitialized = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                lanInstalledBuild = LanAndroid<long>("version");
                lanInstalledApk = LanAndroid<string>("sourceApk");
                lanUpdateDirectory = LanAndroid<string>("updateDirectory");
                if (Directory.Exists(lanUpdateDirectory))
                    foreach (var old in Directory.GetFiles(lanUpdateDirectory, "*.apk")) LanApkTransfer.Delete(old);
            }
            catch (Exception e) { Debug.LogWarning("LAN update: " + e.Message); }
#endif
            if (!long.TryParse(PlayerPrefs.GetString(LanUpdateResumeKey, ""), out var expected) ||
                expected <= 0 || lanInstalledBuild < expected) return;
            PlayerPrefs.DeleteKey(LanUpdateResumeKey);
            string address = PlayerPrefs.GetString(LanUpdateResumeKey + "_address", "");
            int slot = PlayerPrefs.GetInt(LanUpdateResumeKey + "_slot", -1);
            bool test = PlayerPrefs.GetInt(LanUpdateResumeKey + "_test", 0) != 0;
            PlayerPrefs.DeleteKey(LanUpdateResumeKey + "_address");
            PlayerPrefs.DeleteKey(LanUpdateResumeKey + "_slot");
            PlayerPrefs.DeleteKey(LanUpdateResumeKey + "_test");
            PlayerPrefs.Save();
            if (world || !inMenu) return;
            menuPage = LanMenu;
            if (slot >= 0 && slot < LanSlots) LanCreateLobby(slot, test);
            else if (!string.IsNullOrEmpty(address)) LanJoin(address);
        }

        static T LanAndroid<T>(string method, params object[] args)
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var bridge = new AndroidJavaClass(LanUpdateBridge))
            {
                var call = new object[args.Length + 1];
                call[0] = activity;
                Array.Copy(args, 0, call, 1, args.Length);
                return bridge.CallStatic<T>(method, call);
            }
        }

        Packet LanVersionPacket(string kind) => new Packet
        {
            kind = kind, build = lanInstalledBuild, buildLabel = VERSION,
            flag = !string.IsNullOrEmpty(lanInstalledApk)
        };

        bool LanSameVersion(Packet p) => p.build > 0 && lanInstalledBuild > 0
            ? p.build == lanInstalledBuild && p.buildLabel == VERSION
            : p.buildLabel == VERSION && p.build == lanInstalledBuild;

        bool LanCheckGuestVersion(int peer, Packet hello)
        {
            if (LanSameVersion(hello)) return true;
            if (hello.build <= 0 || lanInstalledBuild <= 0 || hello.build == lanInstalledBuild ||
                (hello.build > lanInstalledBuild && (!hello.flag || string.IsNullOrEmpty(lanUpdateDirectory))) ||
                (hello.build < lanInstalledBuild && string.IsNullOrEmpty(lanInstalledApk)))
            {
                lan.Send(peer, new Packet { kind = "reject", text = "Версии игры различаются. Установите одинаковую сборку на оба устройства." });
                return false;
            }
            if (lanUpdateCancel != null || lanUpdatePath != null || lanUpdateDeadline > 0)
            {
                lan.Send(peer, new Packet { kind = "reject", text = "Обновление уже передаётся. Подключитесь ещё раз после передачи." });
                return false;
            }
            if (hello.build < lanInstalledBuild) LanOfferUpdate(peer);
            else
            {
                lanUpdatePeer = peer;
                lanUpdateBuild = hello.build;
                lanUpdateDeadline = Time.unscaledTime + 40;
                lanUpdateMessage = "Запрашиваем новую версию у гостя…";
                lan.Send(peer, LanVersionPacket("apk_request"));
            }
            return false;
        }

        void LanOfferUpdate(int peer)
        {
            var remote = lan.RemoteAddress(peer);
            if (remote == null || string.IsNullOrEmpty(lanInstalledApk)) return;
            lanUpdatePeer = peer;
            lanUpdateMessage = "Готовим APK для передачи по Wi‑Fi…";
            lanUpdateFingerprint = null;
            lanUpdateCancel = new CancellationTokenSource();
            var token = lanUpdateCancel.Token;
            var path = lanInstalledApk;
            lanPrepareApk = Task.Run(() =>
            {
                var offer = new LanApkTransfer.Offer(path, remote);
                if (!token.IsCancellationRequested) return offer;
                offer.Dispose();
                token.ThrowIfCancellationRequested();
                return offer;
            });
        }

        void LanReceiveUpdate(int peer, Packet p)
        {
            if (p.build <= lanInstalledBuild || lanInstalledBuild <= 0 || string.IsNullOrEmpty(lanUpdateDirectory) ||
                lanUpdateCancel != null || lanUpdatePath != null ||
                (lanHost && (peer != lanUpdatePeer || p.build != lanUpdateBuild || lanUpdateDeadline <= 0))) return;
            var remote = lan.RemoteAddress(peer);
            if (remote == null || !LanApkTransfer.IsDigest(p.digest) || p.bytes <= 0 ||
                p.bytes > LanApkTransfer.MaxBytes || p.port < 1 || p.port > 65535 ||
                !Guid.TryParseExact(p.token, "N", out _)) return;
            lanUpdateDeadline = 0;
            lanUpdateBuild = p.build;
            lanUpdateSize = p.bytes;
            lanUpdateFingerprint = p.digest.Substring(0, 24).ToUpperInvariant();
            Interlocked.Exchange(ref lanReceivedBytes, 0);
            lanUpdateMessage = "Загружаем обновление по Wi‑Fi…";
            lanUpdateCancel = new CancellationTokenSource();
            var token = lanUpdateCancel.Token;
            string directory = lanUpdateDirectory;
            lanGetApk = Task.Run(() => LanApkTransfer.Download(remote, p.port, p.token, p.bytes, p.digest, directory,
                received => Interlocked.Exchange(ref lanReceivedBytes, received), token));
        }

        void LanUpdateTick()
        {
            LanInitUpdate();
            if (lanUpdateDeadline > 0 && Time.unscaledTime >= lanUpdateDeadline)
            {
                lanUpdateDeadline = 0;
                lanUpdateMessage = "Второе устройство не передало обновление. Подключитесь ещё раз.";
            }
            if (lanPrepareApk?.IsCompleted == true)
            {
                var task = lanPrepareApk;
                lanPrepareApk = null;
                if (task.Status != TaskStatus.RanToCompletion)
                {
                    if (lan != null) lan.Send(lanUpdatePeer, new Packet { kind = "reject", text = "Не удалось подготовить APK" });
                    LanUpdateFailed(task.Exception);
                    return;
                }
                lanApkOffer = task.Result;
                var p = LanVersionPacket("apk_offer");
                p.port = lanApkOffer.Port;
                p.bytes = lanApkOffer.Bytes;
                p.token = lanApkOffer.Token;
                p.digest = lanApkOffer.Hash;
                lan.Send(lanUpdatePeer, p);
                lanUpdateFingerprint = p.digest.Substring(0, 24);
                lanUpdateMessage = "Передаём обновление. Код для второго устройства";
                var offer = lanApkOffer;
                var token = lanUpdateCancel.Token;
                lanServeApk = Task.Run(() => offer.Serve(token));
            }
            if (lanServeApk?.IsCompleted == true)
            {
                var task = lanServeApk;
                lanServeApk = null;
                lanApkOffer?.Dispose();
                lanApkOffer = null;
                lanUpdateCancel.Dispose();
                lanUpdateCancel = null;
                lanUpdateMessage = task.IsFaulted ? "Передача обновления прервалась." : "Обновление передано. Код для второго устройства";
                if (task.IsFaulted) { Debug.LogWarning(task.Exception); lanUpdateFingerprint = null; }
            }
            if (lanGetApk?.IsCompleted != true) return;
            var download = lanGetApk;
            lanGetApk = null;
            if (download.Status != TaskStatus.RanToCompletion) { LanUpdateFailed(download.Exception); return; }
            lanUpdatePath = download.Result;
            try
            {
                if (!LanAndroid<bool>("validate", lanUpdatePath, lanUpdateBuild))
                    throw new IOException("APK имеет другую подпись, пакет или версию");
                lanUpdateMessage = "Сверьте код с экраном устройства, которое передало APK.";
                lanUpdateCancel.Dispose();
                lanUpdateCancel = null;
            }
            catch (Exception e) { LanUpdateFailed(e); }
        }

        void LanUpdateFailed(Exception error)
        {
            string reason = error?.GetBaseException().Message;
            LanResetUpdate();
            lanUpdateMessage = "Обновление не установлено. " + (reason ?? "Передача прервалась.");
        }

        void LanResetUpdate()
        {
            lanUpdateCancel?.Cancel();
            lanUpdateCancel?.Dispose();
            lanUpdateCancel = null;
            var prepared = lanPrepareApk;
            if (prepared != null) _ = prepared.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose();
                else if (t.IsFaulted) Debug.LogWarning(t.Exception);
            });
            var download = lanGetApk;
            if (download != null) _ = download.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion) LanApkTransfer.Delete(t.Result);
                else if (t.IsFaulted) Debug.LogWarning(t.Exception);
            });
            var serving = lanServeApk;
            if (serving != null) _ = serving.ContinueWith(t => { if (t.IsFaulted) Debug.LogWarning(t.Exception); });
            lanApkOffer?.Dispose();
            lanApkOffer = null;
            lanPrepareApk = null;
            lanGetApk = null;
            lanServeApk = null;
            if (!lanUpdateInstallOpened) LanApkTransfer.Delete(lanUpdatePath);
            lanUpdateInstallOpened = false;
            lanUpdatePath = null;
            lanUpdateFingerprint = lanUpdateMessage = null;
            lanUpdateDeadline = 0;
            lanUpdatePeer = 0;
        }

        void LanOpenInstaller()
        {
            try
            {
                if (lanHost) { LanFlushArea(); LanSave(); }
                PlayerPrefs.SetString(LanUpdateResumeKey, lanUpdateBuild.ToString());
                PlayerPrefs.SetString(LanUpdateResumeKey + "_address", lanHost ? "" : lanAddress);
                PlayerPrefs.SetInt(LanUpdateResumeKey + "_slot", lanHost ? lanSlot : -1);
                PlayerPrefs.SetInt(LanUpdateResumeKey + "_test", lanWorld?.armorTest == true ? 1 : 0);
                PlayerPrefs.Save();
                lanUpdateInstallOpened = LanAndroid<bool>("install", lanUpdatePath, lanUpdateBuild);
                lanUpdateMessage = lanUpdateInstallOpened
                    ? "Подтвердите обновление в Android. После установки откройте игру."
                    : "Разрешите установку из этого источника в Android, затем нажмите «УСТАНОВИТЬ» ещё раз.";
            }
            catch (Exception e) { LanUpdateFailed(e); }
        }

        void LanUpdateUI(float width, float height)
        {
            if (string.IsNullOrEmpty(lanUpdateMessage)) return;
            bool modal = LanUpdateModal;
            float w = Mathf.Min(safe.width - 12*k, 550*k);
            var box = new Rect((width-w)*.5f, modal ? (height-142*k)*.5f : safe.y+48*k, w, modal ? 142*k : 70*k);
            if (modal) Fill(new Rect(0,0,width,height), new Color(0,0,0,.62f));
            uiRects.Add(box);
            Fill(box, new Color(.035f,.023f,.062f,.97f));
            string message = lanUpdateMessage;
            if (lanGetApk != null)
                message += " " + (100L * Interlocked.Read(ref lanReceivedBytes) / lanUpdateSize) + "%";
            GUI.Label(new Rect(box.x+10*k,box.y+5*k,w-20*k,42*k),message,sSmall);
            if (lanUpdateFingerprint != null && lanGetApk == null)
                GUI.Label(new Rect(box.x+10*k,box.y+39*k,w-20*k,25*k),lanUpdateFingerprint,sTitle);
            if (modal)
            {
                if (Button(new Rect(box.x+10*k,box.yMax-40*k,125*k,32*k),"ЗАКРЫТЬ")) DismissLanUpdate();
                if (lanUpdatePath != null &&
                    Button(new Rect(box.xMax-245*k,box.yMax-40*k,235*k,32*k),"КОД СОВПАЛ — УСТАНОВИТЬ",true,sSmallBtn())) LanOpenInstaller();
            }
            else if (Button(new Rect(box.xMax-35*k,box.y+5*k,30*k,26*k),"×")) LanResetUpdate();
        }

        void DismissLanUpdate()
        {
            if (lanUpdatePath != null)
            {
                PlayerPrefs.DeleteKey(LanUpdateResumeKey);
                PlayerPrefs.Save();
                lanUpdateInstallOpened = false;
            }
            LanResetUpdate();
        }
    }
}
