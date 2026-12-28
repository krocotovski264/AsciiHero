using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AsciiHero
{
    [Serializable] sealed class QuestCatalog
    {
        public Quest[] quests;
        [Serializable] internal sealed class Quest
        {
            public string id, title, giver, intro, ending, reward;
            public string[] requires;
            public Step anchor;
            public Step[] steps;
        }
        [Serializable] internal sealed class Step
        {
            public string area, npc, title, text, mode, remember, actor, variantIf, variantText;
            public float x, z, seconds;
            public bool night;
            public string[] args;
            public int answer;
            public float[] route;
        }
    }

    public partial class Game
    {
        QuestCatalog questCatalog;
        QuestCatalog.Quest questPrompt;
        QuestCatalog.Step questTask;
        string questTrack, questNotice;
        float questNoticeUntil, questTimer;
        bool questJournal;
        AnimalModel questAnimal;
        float questAnimalPhase;
        int questPage, questRoute;
        const int QuestPageSize = 5;

        bool QuestModal => questJournal || questPrompt != null;
        // Q-001-MQ-KQ follows the story director. The journal only displays its state.
        const string AwakeningBoss = "hf-173";
        static readonly string[] AwakeningGuards = { "hf-164", "hf-180", "hf-161", "hf-162", "hf-163", "hf-172" };
        bool AwakeningCave => story && loc is StoryLocation area && area.region == "rat_cave";

        bool AwakeningBossLocked(Foe foe) => foe.id == AwakeningBoss &&
            !sFlags.Contains("q001_guards") && !sDone.Contains("boss_intro");

        int AwakeningStage()
        {
            if (sFlags.Contains("q001_complete") || (sHasSkull && !AwakeningCave)) return 7;
            if (!AwakeningCave) return -1;
            if (sHasSkull) return 5;
            if (!sFlags.Contains("q001_letter") && !sDone.Contains("letter")) return 0;
            if (!sFlags.Contains("q001_guards") && !sDone.Contains("boss_intro") && !sDone.Contains("boss_dead"))
                return sFlags.Contains("q001_fighting") ? 2 : 1;
            return sDone.Contains("boss_dead") || QuestDead(AwakeningBoss) ? 4 : 3;
        }

        static readonly float[] AwakeningCallPositions = { 12f, 18f, 32f, 51f };

        void UpdateAwakening()
        {
            if (!AwakeningCave || LanGuestOnly || hp <= 0 || sDir != null || QuestModal || sHasSkull) return;
            if (!sFlags.Contains("q001_letter"))
            {
                // A save made at the start of the letter scene may precede the choice.
                if (!sDone.Contains("boss_intro") && !sDone.Contains("yorick_call") && !sFlags.Contains("letter_read"))
                {
                    sDone.Remove("letter");
                    Play("letter");
                    return;
                }
                sFlags.Add("q001_letter");
            }
            if (!sFlags.Contains("q001_guards") && (sDone.Contains("boss_intro") || AwakeningGuards.All(QuestDead)))
            {
                sFlags.Add("q001_guards");
                if (!sDone.Contains("boss_intro")) Play("yorick_terms");
                return;
            }
            if (!sFlags.Contains("q001_guards"))
            {
                float progress = ((StoryLocation)loc).ToMap(pos).x;
                for (int i = AwakeningCallPositions.Length - 1; i >= 0; i--)
                {
                    if (progress < AwakeningCallPositions[i]) continue;
                    Play("yorick_hint_" + i);
                    break;
                }
            }
            else if (AwakeningStage() == 4 && NearSkull()) TakeSkull();
        }

        void ApproachYorick(ref Vector2? direction, ref float speed)
        {
            if (!AwakeningCave || LanGuestOnly || sDir != null || hp <= 0 || QuestModal ||
                skullGo == null || loc != skullL || sHasSkull || !sDone.Contains("boss_dead") ||
                !sFlags.Contains("q001_guards") || NearSkull()) return;
            var target = skullGo.transform.position;
            if (!skullL.SightW(pos, target))
                target = skullL.ToWorld(skullL.NextStep(skullL.ToMap(pos), skullL.ToMap(target)));
            var delta = new Vector2(target.x - pos.x, target.z - pos.z);
            if (delta.sqrMagnitude < .001f) return;
            direction = delta.normalized;
            speed = 1f;
        }

        static string QuestFlag(QuestCatalog.Quest quest, int step) => "quest:" + quest.id + ":" + step;
        int QuestStage(QuestCatalog.Quest quest)
        {
            if (quest.id == "Q-001") return AwakeningStage();
            for (int i = 0; i <= quest.steps.Length + 2; i++)
                if (sFlags.Contains(QuestFlag(quest, i))) return i;
            return -1;
        }

        bool QuestAvailable(QuestCatalog.Quest quest) => quest.id != "Q-001" && (quest.requires == null ||
            quest.requires.All(id => questCatalog.quests.Any(other => other.id == id && QuestStage(other) == other.steps.Length + 1)));

        void LoadQuests()
        {
            var asset = Resources.Load<TextAsset>("Story/quests");
            if (asset != null) questCatalog = JsonUtility.FromJson<QuestCatalog>(asset.text);
        }

        void QuestClose()
        {
            if (questAnimal != null) { Destroy(questAnimal.root.gameObject); questAnimal = null; }
            questPrompt = null;
            questTask = null;
            questJournal = false;
            questTimer = 0;
            questRoute = 0;
            questActivity = null;
        }

        Vector3 QuestPosition(StoryLocation area, QuestCatalog.Step step)
        {
            if (!string.IsNullOrEmpty(step.npc))
            {
                var npc = folk.Find(person => person.L == area && person.id == step.npc);
                if (npc != null) return npc.p;
            }
            return area.ToWorld(new Vector2(step.x, step.z));
        }

        QuestCatalog.Step QuestNext(QuestCatalog.Quest quest, int phase)
        {
            if (phase < 0 || phase == quest.steps.Length) return quest.anchor;
            return phase < quest.steps.Length ? quest.steps[phase] : null;
        }

        bool QuestNear(QuestCatalog.Step step, float distance = 3.2f) => loc is StoryLocation area &&
            area.region == step.area && (QuestPosition(area, step) - pos).sqrMagnitude <= distance * distance;

        bool QuestNight => skyS.tod == 3;
        bool QuestDead(string id) => savedDeadFoes.Contains(id) || foes.Any(f => f.id == id && f.Dead) ||
            lanAreas.Values.Any(area => area.enemies != null && area.enemies.Any(e => e.id == id && e.hp <= 0));

        string QuestArea(string id) => storyCampaign?.areas.Find(area => area.id == id)?.title ?? id;

        void QuestAdvance(QuestCatalog.Quest quest, int choice = -1)
        {
            int current = QuestStage(quest);
            if (current > quest.steps.Length || LanGuestOnly) return;
            if (current >= 0)
            {
                if (current < quest.steps.Length && choice >= 0 && !string.IsNullOrEmpty(quest.steps[current].remember))
                    sFlags.Add("quest_choice:" + quest.steps[current].remember + ":" + choice);
                sFlags.Remove(QuestFlag(quest, current));
            }
            int next = current + 1;
            sFlags.Add(QuestFlag(quest, next));
            QuestClose();
            questTrack = quest.id;
            if (next > quest.steps.Length && !string.IsNullOrEmpty(quest.reward)) inventory.Add(quest.reward);
            if (quest.id == "Q-002" && current == 0 && choice == 0) inventory.Add("Медь Пробки");
            QuestAnnounce(next > quest.steps.Length ? "Выполнено · " + quest.title :
                current < 0 ? "Новый квест · " + quest.title : "Задача выполнена · " + quest.title);
            QuestSave();
        }

        void QuestSave()
        {
            if (!lanHost) { AutoSave(true); return; }
            LanSave();
            string progress=JsonUtility.ToJson(lanWorld.campaign);
            foreach (var member in lanMembers.Values)
                lan.Send(member.peer, new LanTransport.Message { kind = "campaign", text = progress });
        }

        void QuestAnnounce(string message)
        {
            questNotice = message;
            questNoticeUntil = Time.unscaledTime + 4f;
        }

        void QuestOpen(QuestCatalog.Quest quest, QuestCatalog.Step step)
        {
            questTrack = quest.id;
            questPrompt = quest;
            questTask = step;
            questTimer = 0;
            questRoute = 0;
            questActivity = null;
            ResetStick();

            // Cue once per interaction, outside the repeated GUI repaint.
            if (string.IsNullOrEmpty(step.npc)) return;
            int stage = QuestStage(quest);
            if (stage >= 0 && stage < quest.steps.Length && step.night && !QuestNight) return;
            var cue = MotionTracks.QuestGesture(stage, quest.steps.Length, step.mode);
            if (cue == Take.None) return;
            var speaker = folk.Find(person => person.L == loc && person.id == step.npc);
            if (speaker == null) return;
            float seconds = cue == Take.Bow ? 3.6f : cue == Take.Wave ? 3f : 2.5f;
            speaker.faceT = Mathf.Max(speaker.faceT, seconds);
            speaker.act.Speak(cue, seconds);
        }

        bool QuestWalkingTask => questPrompt != null && questTimer > 0 &&
            (questTask.mode == "trail" || questTask.mode == "mounted" || questTask.mode == "lure");
        bool QuestLocksControls => QuestModal && !QuestWalkingTask;

        void UpdateQuests()
        {
            if (questCatalog?.quests == null || LanGuestOnly) return;
            if (questPrompt != null && (hp <= 0 || HeroGrabbed || (!(loc is StoryLocation area) || area.region != questTask.area) ||
                (!QuestWalkingTask && !QuestNear(questTask, 4f))))
            {
                QuestClose();
                return;
            }
            if (questPrompt != null && questTimer > 0)
            {
                if (questTask.mode == "wait" && (!QuestNear(questTask, 2.8f) || (questTask.night && !QuestNight)))
                {
                    QuestClose();
                    QuestAnnounce("Действие прервано");
                    return;
                }
                if (QuestWalkingTask)
                {
                    var route = questTask.route;
                    var point = ((StoryLocation)loc).ToWorld(new Vector2(route[questRoute], route[questRoute + 1]));
                    bool ready = questTask.mode != "mounted" || campaignMount != null && campaignMount.whiteHorse;
                    if (questAnimal != null)
                    {
                        var root = questAnimal.root;
                        var direction = point - root.position;
                        root.position = Vector3.MoveTowards(root.position, point, Time.deltaTime*2.7f);
                        if (direction.sqrMagnitude > .02f) root.rotation = Quaternion.LookRotation(new Vector3(direction.x,0,direction.z));
                        questAnimal.AnimateCampaign(questTask.actor, ref questAnimalPhase, tNow, direction.sqrMagnitude > .02f ? 2.7f : 0f, Time.deltaTime);
                    }
                    if (questTask.mode == "lure")
                        ready = foes.Exists(f => f.id == questTask.args[0] && f.L == loc && !f.Dead && (f.p - pos).sqrMagnitude < 64f);
                    if (ready && (point - pos).sqrMagnitude < 6.25f)
                    {
                        questRoute += 2;
                        if (questRoute >= route.Length) { QuestAdvance(questPrompt); return; }
                    }
                    if (Time.unscaledTime >= questTimer) { QuestClose(); QuestAnnounce("Время вышло. Попробуйте ещё раз."); }
                }
                else if (questTask.mode == "wait" && Time.unscaledTime >= questTimer)
                    QuestAdvance(questPrompt);
            }
            if (questPrompt != null || questJournal || hp <= 0 || sDir != null) return;
            foreach (var quest in questCatalog.quests)
            {
                int stage = QuestStage(quest);
                if (stage < 0 || stage >= quest.steps.Length) continue;
                var step = quest.steps[stage];
                if ((step.mode == "kill" && step.args.All(QuestDead)) ||
                    (step.mode == "lure" && QuestDead(step.args[0]))) QuestAdvance(quest);
            }
        }

        bool QuestFishingTarget(StoryLocation area)
        {
            if (LanGuestOnly || questCatalog?.quests == null || !QuestNight || area?.region != "lake_west") return false;
            var quest = questCatalog.quests.FirstOrDefault(q => q.id == "Q-007");
            int stage = quest == null ? -1 : QuestStage(quest);
            return stage >= 0 && stage < quest.steps.Length && quest.steps[stage].mode == "fish";
        }

        void QuestCaughtFish(StoryLocation area)
        {
            if (LanGuestOnly || questCatalog?.quests == null || area?.region != "lake_west") return;
            var quest = questCatalog.quests.First(q => q.id == "Q-007");
            int stage=QuestStage(quest);
            if (stage>=0 && stage<quest.steps.Length && quest.steps[stage].mode=="fish") QuestAdvance(quest);
        }

        bool QuestPassageAllowed(StoryLocation area, StoryPassage passage)
        {
            if (questCatalog?.quests == null || area.region != "orc_village" ||
                passage.Other(area.region) != "o_samki") return true;
            if (sFlags.Contains("quest_choice:orc_gate:0")) return true;
            QuestAnnounce("Сначала пройдите проверку у ворот.");
            return false;
        }

        void QuestGUI(float width, float height)
        {
            if (questCatalog?.quests == null || !(loc is StoryLocation area)) return;
            if (questJournal) { QuestJournalGUI(width, height); return; }
            if (questPrompt != null && !QuestWalkingTask) { QuestPromptGUI(width, height); return; }
            if (sDir != null || hp <= 0) return;

            var tracked = questCatalog.quests.FirstOrDefault(q => q.id == questTrack && QuestStage(q) <= q.steps.Length);
            if (tracked == null)
                tracked = questCatalog.quests.FirstOrDefault(q => QuestStage(q) >= 0 && QuestStage(q) <= q.steps.Length);
            var active = tracked == null ? null : QuestNext(tracked, QuestStage(tracked));
            if (active != null)
            {
                int stage = QuestStage(tracked);
                string title = stage == tracked.steps.Length ? "Вернуться к " + tracked.giver : active.title;
                GUI.Label(new Rect(safe.x + 12*k, safe.y+46*k, 250*k, 54*k),
                    tracked.title + "\n" + title + " · " + QuestArea(active.area), sSmall);
                if (active.area == area.region && stage >= 0 && stage < tracked.steps.Length &&
                    (active.mode == "kill" || active.mode == "fish"))
                {
                    var point = QuestPosition(area, active);
                    if ((point-pos).sqrMagnitude <= 625f) QuestMarker(point, "◆");
                }
            }
            if (Time.unscaledTime < questNoticeUntil)
                GUI.Label(new Rect(safe.x+12*k,safe.y+101*k,260*k,36*k), questNotice, sSmall);

            if (QuestWalkingTask)
            {
                var route = questTask.route;
                var target = area.ToWorld(new Vector2(route[questRoute], route[questRoute + 1]));
                QuestMarker(target, "◆  " + Mathf.CeilToInt(Mathf.Max(0,questTimer-Time.unscaledTime)) + " с");
                return;
            }
            if (Button(new Rect(safe.x+12*k,safe.y+12*k,92*k,28*k), "КВЕСТЫ", false, sSmallBtn()))
            { questJournal = true; questPage = 0; ResetStick(); return; }
            if (LanGuestOnly) return;
            var offered = questCatalog.quests.Where(q => QuestAvailable(q))
                .Select(q => new { quest = q, stage = QuestStage(q) })
                .Where(q => q.stage <= q.quest.steps.Length)
                .Select(q => new { q.quest, q.stage, point = QuestNext(q.quest, q.stage) })
                .Where(q => q.point.area == area.region)
                .OrderBy(q => (QuestPosition(area,q.point) - pos).sqrMagnitude)
                .ThenBy(q => q.stage < 0 ? 1 : 0).ToArray();
            foreach (var entry in offered)
            {
                bool interact = entry.stage == -1 || entry.stage == entry.quest.steps.Length ||
                    (entry.point.mode != "kill" && entry.point.mode != "fish");
                if (!interact) continue;
                var target = QuestPosition(area, entry.point);
                if ((target - pos).sqrMagnitude > 100f) continue;
                QuestMarker(target, entry.stage < 0 ? "!" : "◆");
                if (QuestNear(entry.point) && Button(new Rect(width*.5f-121*k,height*.5f+55*k,242*k,31*k),
                    entry.stage < 0 ? entry.quest.giver + " · КВЕСТ" :
                    entry.stage == entry.quest.steps.Length ? "СДАТЬ КВЕСТ · " + entry.quest.giver : "ВЗАИМОДЕЙСТВОВАТЬ",
                    false, sSmallBtn()))
                    QuestOpen(entry.quest,entry.point);
                break;
            }
        }

        void QuestMarker(Vector3 at, string label)
        {
            var point = sceneCam.WorldToViewportPoint(at + Vector3.up*1.5f);
            if (point.z <= 0 || point.x < .03f || point.x > .97f || point.y < .03f || point.y > .97f) return;
            var vr = ViewRect();
            GUI.Label(new Rect(vr.x + vr.width*point.x-9*k, vr.y+vr.height*(1-point.y)-15*k,85*k,26*k),label,sTitle);
        }

        Rect QuestPanel(float W, float H)
        {
            float width=Mathf.Min(610*k,safe.width-20*k), height=Mathf.Min(307*k,safe.height-16*k);
            var r=new Rect((W-width)*.5f,(H-height)*.5f,width,height);
            uiRects.Add(new Rect(0,0,W,H));
            Fill(new Rect(0,0,W,H),new Color(.01f,.005f,.025f,.72f));
            Fill(r,new Color(.055f,.035f,.09f,.98f));
            return r;
        }

        void QuestJournalGUI(float W,float H)
        {
            var r=QuestPanel(W,H);
            GUI.Label(new Rect(r.x+12*k,r.y+8*k,r.width-95*k,28*k),"Журнал квестов",sTitle);
            if (Button(new Rect(r.xMax-83*k,r.y+6*k,73*k,27*k),"ЗАКРЫТЬ",false,sSmallBtn())) { QuestClose(); return; }
            var entries = questCatalog.quests
                .Where(q => AwakeningCave ? q.id == "Q-001" : QuestStage(q) >= 0 || QuestAvailable(q))
                .OrderBy(q => QuestStage(q) > q.steps.Length ? 2 : QuestStage(q) < 0 ? 1 : 0).ToArray();
            int last = Mathf.Max(0,(entries.Length-1)/QuestPageSize);
            questPage = Mathf.Clamp(questPage,0,last);
            for (int i = 0; i < QuestPageSize && questPage*QuestPageSize+i < entries.Length; i++)
            {
                var q = entries[questPage*QuestPageSize+i];
                int stage = QuestStage(q);
                var step = QuestNext(q,stage);
                float y=r.y+42*k+i*43*k;
                if (Button(new Rect(r.x+12*k,y,178*k,36*k),q.title,questTrack==q.id,sSmallBtn()) && step != null)
                { questTrack=q.id; QuestClose(); return; }
                string label=step==null ? (stage>q.steps.Length+1 ? "Провалено" : "Выполнено") : stage<0 ? "Даёт · " + q.giver :
                    stage==q.steps.Length ? "Вернуться к " + q.giver : step.title + (step.night ? " · ночью" : "");
                GUI.Label(new Rect(r.x+201*k,y,r.width-214*k,41*k),
                    label + (step==null ? "" : "\n" + QuestArea(step.area)),sSmall);
            }
            if (questPage>0 && Button(new Rect(r.x+12*k,r.yMax-36*k,90*k,26*k),"НАЗАД",false,sSmallBtn())) questPage--;
            if (questPage<last && Button(new Rect(r.xMax-102*k,r.yMax-36*k,90*k,26*k),"ДАЛЬШЕ",false,sSmallBtn())) questPage++;
        }

        void QuestPromptGUI(float W,float H)
        {
            var r=QuestPanel(W,H);
            var quest=questPrompt;
            int stage=QuestStage(quest);
            GUI.Label(new Rect(r.x+12*k,r.y+8*k,r.width-100*k,32*k),quest.title,sTitle);
            if (Button(new Rect(r.xMax-82*k,r.y+7*k,72*k,27*k),"ЗАКРЫТЬ",false,sSmallBtn())) { QuestClose(); return; }
            if (questActivity != null) { QuestActivityGUI(r); return; }
            bool intro=stage<0, finish=stage==quest.steps.Length;
            bool nightBlocked=!intro && !finish && questTask.night && !QuestNight;
            string body=intro ? quest.giver+"\n"+quest.intro : finish ? quest.ending : questTask.text;
            if (!intro && !finish && !string.IsNullOrEmpty(questTask.variantIf) &&
                sFlags.Contains("quest_choice:" + questTask.variantIf)) body = questTask.variantText;
            if (nightBlocked) body+="\nДоступно ночью.";
            if (questTimer>0) body+="\nОсталось " + Mathf.CeilToInt(Mathf.Max(0,questTimer-Time.unscaledTime)) + " с";
            GUI.Label(new Rect(r.x+12*k,r.y+48*k,r.width-24*k,105*k),body,sSmall);
            if (nightBlocked || questTimer>0) return;
            if (!intro && !finish && questTask.mode=="choice")
            {
                for (int i=0;i<questTask.args.Length;i++)
                {
                    if (!Button(new Rect(r.x+12*k,r.y+154*k+34*k*i,r.width-24*k,30*k),questTask.args[i],false,sSmallBtn())) continue;
                    if (questTask.answer > 0 && questTask.answer != i+1)
                    { QuestAnnounce("Попробуйте другой ответ"); QuestClose(); }
                    else QuestAdvance(quest,i);
                    return;
                }
            }
            else if (Button(new Rect(r.x+12*k,r.yMax-45*k,r.width-24*k,34*k),
                intro ? "ПРИНЯТЬ" : finish ? "ЗАВЕРШИТЬ" : QuestButtonText(questTask.mode),true,sSmallBtn()))
            {
                if (intro || finish) QuestAdvance(quest);
                else StartQuestTask(questTask);
            }
        }

        string QuestButtonText(string mode)
        {
            switch (mode)
            {
                case "wait": return "НАЧАТЬ ОЖИДАНИЕ";
                case "trail": case "mounted": case "lure": return "НАЧАТЬ МАРШРУТ";
                case "rap": case "rps": case "ttt": case "duel": case "forge": return "НАЧАТЬ ИСПЫТАНИЕ";
                case "trade": return "ПРОВЕСТИ ОБМЕН";
                case "fetch": return "ВЗЯТЬ";
                default: return "ПРОДОЛЖИТЬ";
            }
        }

        void StartQuestTask(QuestCatalog.Step step)
        {
            switch (step.mode)
            {
                case "wait": case "trail": case "mounted": case "lure":
                    questTimer=Time.unscaledTime+step.seconds;
                    if (!string.IsNullOrEmpty(step.actor) && loc is StoryLocation area)
                    {
                        questAnimalPhase=0;
                        questAnimal=AnimalModel.PlaceCampaign(step.actor,mats,area.root.transform,QuestPosition(area,step)-area.origin,
                            step.actor=="goose" || step.actor=="hen");
                    }
                    break;
                case "rap": case "rps": case "ttt": case "duel": case "forge":
                    questActivity=new QuestActivity { mode=step.mode };
                    QuestNewRound();
                    break;
                case "trade":
                    if (step.args.Length>0 && !inventory.Remove(step.args[0]))
                    { QuestClose(); QuestAnnounce("Для обмена нужно: "+step.args[0]); return; }
                    if (step.args.Length>1) inventory.Add(step.args[1]);
                    QuestAdvance(questPrompt); break;
                case "fetch":
                    if (step.args != null && step.args.Length > 0) inventory.Add(step.args[0]);
                    QuestAdvance(questPrompt); break;
                default: QuestAdvance(questPrompt); break;
            }
        }
    }
}
