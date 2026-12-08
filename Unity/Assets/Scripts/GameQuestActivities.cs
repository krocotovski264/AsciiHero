using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        sealed class QuestActivity
        {
            public string mode, message;
            public int round, wins, losses, right, opponent, player, fighter = 100, adversary = 100;
            public float start, duration;
            public bool cheating, reply;
            public int[] cells;
        }

        QuestActivity questActivity;
        static readonly string[] gestures = { "Камень", "Ножницы", "Бумага" };
        static readonly string[] cells = { "Слева вверху", "Сверху", "Справа вверху",
            "Слева", "Центр", "Справа", "Слева внизу", "Снизу", "Справа внизу" };
        static readonly int[,] lines = { {0,1,2},{3,4,5},{6,7,8},{0,3,6},{1,4,7},{2,5,8},{0,4,8},{2,4,6} };
        static readonly string[] rapOpponent = {
            "У меня на сапогах весь тракт, и что с того? Твой куплет потерян — поищи его.",
            "Зал замолк, на улице темно. Кто удержит такт, когда везде темно?",
            "Вот последний такт. Твой голос или мой? Не прячь ответ в кармане — пой!"
        };
        static readonly string[] rapGood = {
            "Ты строишь трон из слов, но под словами лёд.\nМой голос тише твоего — и всё же он дойдёт.",
            "Я не прошу толпу поверить мне на слово.\nПусть каждый сам решит, кто скажет что-то новое.",
            "Сбился ритм? Послушай шаг, и он тебя найдёт.\nПустой карман не страшен, если бит живёт."
        };
        static readonly string[] rapBad = {
            "Мне нечего сказать, но я повторю припев.\nМне нечего сказать. Мне нечего сказать.",
            "Моя рифма — очень длинная, совсем без пауз и без размера, а потом я просто замолкаю.",
            "Все слушают тебя, а я забыл слова.\nЯ лучше перечислю числа: восемь, три и два."
        };

        void QuestNewRound()
        {
            var a=questActivity;
            a.round++;
            a.start=Time.unscaledTime;
            a.duration=Random.Range(1.05f,1.8f);
            a.right=Random.Range(0,2);
            a.reply=false;
            a.opponent=Random.Range(0,3);
            if (a.mode=="ttt") { a.cells=new int[9]; a.player=0; }
        }

        void QuestActivityEnd(bool win)
        {
            if (win) { QuestAdvance(questPrompt); return; }
            bool rap = questActivity.mode == "rap";
            int stage=QuestStage(questPrompt);
            if (rap && questPrompt.id=="Q-010" && stage>=0 && stage<2)
            {
                // Beating the first two battles is a condition for facing the shaman.
                sFlags.Remove(QuestFlag(questPrompt,stage));
                sFlags.Add(QuestFlag(questPrompt,questPrompt.steps.Length+2));
                QuestClose();
                QuestAnnounce("Поражение. Следующий баттл закрыт.");
                QuestSave();
                return;
            }
            QuestAnnounce("Испытание проиграно. Можно повторить.");
            QuestClose();
        }

        void QuestScore(bool win, int required)
        {
            var a=questActivity;
            if (win) a.wins++; else a.losses++;
            if (a.wins>=required || a.losses>=required) { QuestActivityEnd(a.wins>=required); return; }
            QuestNewRound();
        }

        void QuestActivityGUI(Rect r)
        {
            var a=questActivity;
            float x=r.x+13*k, y=r.y+54*k, width=r.width-26*k;
            if (a.mode=="ttt") { QuestTicTacToe(r); return; }
            GUI.Label(new Rect(x,y,width,58*k),questTask.title + "\n" + (a.message ?? ""),sSmall);
            y+=60*k;
            if (a.mode=="rap")
            {
                int i=(a.round-1)%rapGood.Length;
                GUI.Label(new Rect(x,y,width,38*k),"Раунд "+a.round+" · "+a.wins+":"+a.losses+"\n"+rapOpponent[i],sSmall);
                if (Button(new Rect(x,y+39*k,width,46*k),a.right==0 ? rapGood[i] : rapBad[i],false,sSmallBtn())) QuestScore(a.right==0,2);
                else if (Button(new Rect(x,y+91*k,width,46*k),a.right==1 ? rapGood[i] : rapBad[i],false,sSmallBtn())) QuestScore(a.right==1,2);
                return;
            }
            if (a.mode=="rps")
            {
                GUI.Label(new Rect(x,y,width,35*k),"Счёт "+a.wins+":"+a.losses+" · до трёх побед",sSmall);
                if (a.reply)
                {
                    if (Button(new Rect(x,y+40*k,width*.48f,32*k),"ОБВИНИТЬ",false,sSmallBtn())) QuestActivityEnd(true);
                    else if (Button(new Rect(x+width*.52f,y+40*k,width*.48f,32*k),"ПРОМОЛЧАТЬ",false,sSmallBtn())) QuestRpsResolve();
                    return;
                }
                for (int i=0;i<gestures.Length;i++)
                {
                    if (!Button(new Rect(x+i*width/3f,y+38*k,width/3f-4*k,33*k),gestures[i],false,sSmallBtn())) continue;
                    a.player=i;
                    if (a.cheating)
                    {
                        a.cheating=false;
                        if (Random.value < .34f) { QuestActivityEnd(false); return; }
                        a.player=(a.opponent+2)%3;
                    }
                    if (Random.value < .24f)
                    {
                        a.opponent=(a.player+2)%3;
                        a.message="Староста назвал одну фигуру, а показал другую.";
                        a.reply=true;
                    }
                    else QuestRpsResolve();
                    return;
                }
                if (Button(new Rect(x,y+81*k,width,29*k),a.cheating ? "ПОДМЕНА ГОТОВА" : "ПОПРОБОВАТЬ СЖУЛЬНИЧАТЬ",false,sSmallBtn()))
                    a.cheating=!a.cheating;
                return;
            }

            float phase=Mathf.PingPong((Time.unscaledTime-a.start)/a.duration,1f);
            var bar=new Rect(x,y+26*k,width,9*k);
            Fill(bar,new Color(.18f,.12f,.29f));
            Fill(new Rect(bar.x+width*.65f,bar.y,width*.23f,bar.height),new Color(.44f,.67f,.33f));
            Fill(new Rect(bar.x+width*phase-2*k,bar.y-4*k,4*k,bar.height+8*k),Color.white);
            bool hot=phase>=.65f && phase<=.88f;
            if (a.mode=="forge")
            {
                GUI.Label(new Rect(x,y,width,25*k),"Точные удары "+a.wins+" / 3",sSmall);
                if (!Button(new Rect(x,y+50*k,width,38*k),"УДАРИТЬ ПО ЗАГОТОВКЕ",false,sSmallBtn())) return;
                if (hot && ++a.wins==3)
                {
                    SetWeapon("sword");
                    QuestAdvance(questPrompt);
                }
                else { a.message=hot ? "Металл поддался." : "Молот ударил невпопад."; QuestNewRound(); }
                return;
            }
            GUI.Label(new Rect(x,y,width,25*k),"Вы "+a.fighter+"% · соперник "+a.adversary+"% · до 20%",sSmall);
            bool hit=Button(new Rect(x,y+52*k,width*.48f,37*k),"УДАР",false,sSmallBtn());
            bool dodge=Button(new Rect(x+width*.52f,y+52*k,width*.48f,37*k),"УКЛОНИТЬСЯ",false,sSmallBtn());
            if (!hit && !dodge) return;
            if (hit && hot) { a.adversary-=20; a.message="Удар прошёл."; }
            else if (!dodge || !hot) { a.fighter-=20; a.message="Соперник ответил ударом."; }
            else { a.adversary-=10; a.message="Уклонение и контратака."; }
            if (a.fighter<=20 || a.adversary<=20)
            {
                bool mustLose = questTask.args?.Length == 1 && questTask.args[0] == "lose";
                QuestActivityEnd(mustLose ? a.fighter<=20 : a.adversary<=20);
                return;
            }
            QuestNewRound();
        }

        void QuestRpsResolve()
        {
            var a=questActivity;
            if (a.player==a.opponent) { a.message="Ничья · "+gestures[a.opponent]; QuestNewRound(); return; }
            bool win=(a.player+1)%3==a.opponent;
            a.message="Староста: "+gestures[a.opponent]+(win ? " · очко вам" : " · очко старосте");
            QuestScore(win,3);
        }

        static bool QuestThree(int[] board,int mark)
        {
            for (int i=0;i<8;i++)
                if (board[lines[i,0]]==mark && board[lines[i,1]]==mark && board[lines[i,2]]==mark) return true;
            return false;
        }

        void QuestTicTacToe(Rect r)
        {
            var a=questActivity;
            float x=r.x+12*k, y=r.y+58*k, w=r.width-24*k;
            if (a.player==0)
            {
                if (Button(new Rect(x,y,w,34*k),"ИГРАТЬ КРЕСТИКАМИ",false,sSmallBtn())) a.player=1;
                if (Button(new Rect(x,y+43*k,w,34*k),"ИГРАТЬ НОЛИКАМИ",false,sSmallBtn())) a.player=2;
                return;
            }
            GUI.Label(new Rect(x,y,w,26*k),a.message ?? "Назовите клетку.",sSmall);
            if (a.reply)
            {
                if (Button(new Rect(x,y+29*k,w*.48f,31*k),"ОБВИНИТЬ",false,sSmallBtn())) QuestActivityEnd(true);
                else if (Button(new Rect(x+w*.52f,y+29*k,w*.48f,31*k),"ПРОМОЛЧАТЬ",false,sSmallBtn())) QuestTicTacToeResult();
                return;
            }
            for (int i=0;i<cells.Length;i++)
            {
                string label=cells[i]+(a.cells[i]==1 ? " · X" : a.cells[i]==2 ? " · O" : "");
                if (!Button(new Rect(x+i%3*w/3f,y+28*k+i/3*32*k,w/3f-4*k,28*k),label,false,sSmallBtn())) continue;
                if (a.cells[i]!=0 && !a.cheating) return;
                if (a.cells[i]!=0 && Random.value<.28f) { QuestActivityEnd(false); return; }
                a.cheating=false;
                a.cells[i]=a.player;
                if (QuestThree(a.cells,a.player)) { QuestActivityEnd(true); return; }
                int npc=3-a.player, free=Random.Range(0,9), j=0;
                while (j<9 && a.cells[(free+j)%9]!=0) j++;
                if (j==9) { a.message="Рожа: «Я устал». Сыграем заново."; QuestNewRound(); return; }
                a.cells[(free+j)%9]=npc;
                if (Random.value<.17f)
                {
                    int extra=Random.Range(0,9);
                    if (a.cells[extra]!=npc)
                    {
                        a.cells[extra]=npc;
                        a.message="Рожа назвал две клетки подряд.";
                        a.reply=true;
                        return;
                    }
                }
                a.message="Рожа: "+cells[(free+j)%9]+".";
                QuestTicTacToeResult();
                return;
            }
            if (Button(new Rect(x,y+130*k,w,29*k),a.cheating ? "ПОДМЕНА ГОТОВА" : "СЖУЛЬНИЧАТЬ · НАЗВАТЬ ЗАНЯТУЮ КЛЕТКУ",false,sSmallBtn()))
                a.cheating=!a.cheating;
        }

        void QuestTicTacToeResult()
        {
            var a=questActivity;
            if (QuestThree(a.cells,3-a.player)) { QuestActivityEnd(false); return; }
            a.reply=false;
            if (System.Array.IndexOf(a.cells,0)<0) { a.message="Ничья. Сыграем заново."; QuestNewRound(); }
        }
    }
}
