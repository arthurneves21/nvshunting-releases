using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace NvsHunting
{
    public enum LogKind { Info, Action, Good, Warn, Error }
    public enum RunState { Stopped, Running, Paused }

    public sealed class Sensors
    {
        public int Buff = -1;          // 1 on, 0 off, -1 unknown
        public double PetHp = -2;      // -1 no pet frame, -2 unknown
        public bool Combat;
        public double TargetHp = -1;
        public double Mana = -1;
        public double Hp = -1;         // vida do personagem 0..1 (1.66, para a régua)
        public double HomeDist = -1;   // distância até o ponto inicial no mapa (-1 = sem leitura)
        public string Pos = "—", Home = "—";
        public bool WowFocused;
        public int Shards = -1;        // 1.92: fragmentos de alma (número em cima do botão de invocar o pet); -1 = sem leitura
    }

    sealed class StopSignal : Exception { }
    // 3.40 (morte de 09/12 22:38: morreu no meio da luta e o bot seguiu apertando 4/3/2 morto — só o laço principal
    // conferia a morte): qualquer captura com a barra de vida sumida há 2,5 s joga isto, que volta ao laço principal.
    sealed class DeadSignal : Exception { }

    public sealed class Bot
    {
        readonly Config cfg;
        public Bot(Config c) { cfg = c; }

        volatile RunState state = RunState.Stopped;
        public RunState State { get { return state; } }
        public event Action<string, LogKind> OnLog;
        public event Action<string> OnAlert;          // morte / parou por erro (só no Ao vivo desde a 1.53)
        public DateTime LastProgress = DateTime.Now;  // última vez que matou, ganhou EXP ou pegou loot
        void RaiseAlert(string m) { var h = OnAlert; if (h != null) h(m); }
        public event Action<string> OnAlarm;          // morreu / desconectou: alarme no PC + aviso urgente no celular
        void RaiseAlarm(string m) { var h = OnAlarm; if (h != null) h(m); RaiseAlert(m); }
        // 4.23: o bot parou SOZINHO (morte, WoW fechou/desconectou, erro) — a tela avisa no Telegram
        public event Action<string> OnStopped;
        public event Action<string> OnDeathVideo;    // 4.31: caminho do vídeo da morte, quando fica pronto
        void RaiseStopped(string m) { var h = OnStopped; if (h != null) try { h(m); } catch { } }

        public int Kills;
        public long Xp;
        public long Copper;            // ouro saqueado nesta caçada, em cobre
        public int Items, Deaths;      // itens saqueados; mortes
        public int LootMissed;         // kills em que nem a conferência achou loot entrando no chat
        public int Drops;              // 4.79 (Regra 4): quedas do servidor de que o bot voltou sozinho
        bool lootConfirmed;
        readonly object bagGate = new object();
        public bool BagFull;           // o WoW disse que a bolsa está cheia → para de lotear
        DateTime bagFullAt = DateTime.MinValue; bool bagTold;   // 4.53: hora do aviso, e aviso no celular só 1 vez por caçada
        DateTime huntStart; DateTime nextHistorySave;
        public volatile string Step = "Parado";
        public volatile Sensors Snap = new Sensors();
        public Rectangle Avoid;    // this app's window on screen (never click or read under it)
        readonly Stopwatch clock = new Stopwatch();
        public TimeSpan Elapsed { get { return clock.Elapsed + clockBase; } }
        TimeSpan clockBase = TimeSpan.Zero;   // 3.29: tempo da caçada de antes (continuada depois de fechar/abrir o app)
        public string LearnSummary { get { return learn.Summary(); } }

        // ---- dados para a tela nova (1.62): radar, "+139", mini gráfico de mobs, ✓ do 3 e do 2 ----
        public sealed class RadarDot { public double X, Y; public Vision.Difficulty Diff; public bool Target, Hurt; }
        public volatile RadarDot[] Radar = new RadarDot[0];   // X direita, Y para frente, na escala da distância da tela (PlateDist)
        public volatile float RadarLimit = 0.4f;              // limite de distância de caça (mesma escala)
        public int LastXpGain; public DateTime LastXpAt = DateTime.MinValue;
        public DateTime HuntStart { get { return huntStart; } }
        readonly List<DateTime> killTimes = new List<DateTime>();
        public DateTime[] KillTimes { get { lock (killTimes) return killTimes.ToArray(); } }
        public volatile string[] DebuffsOn = new string[0], DebuffKeys = new string[0];   // teclas no mob / teclas da sequência
        DateTime nextRadar = DateTime.MinValue;

        // 1.66: parado ou pausado o bot também LÊ a tela (sem apertar nada): vida, mana, pet, alvo, buff, nível e radar,
        // para o painel e a régua nunca ficarem vazios. Só com o WoW em primeiro plano; roda fora da tela do app.
        int peeking; DateTime nextPeek = DateTime.MinValue, nextIdleBuff = DateTime.MinValue, nextGridRead = DateTime.MinValue;
        public volatile int IconsSaved; public DateTime IconsSavedAt = DateTime.MinValue;
        public void PeekIdle()
        {
            if (state == RunState.Running || DateTime.Now < nextPeek) return;
            if (Interlocked.Exchange(ref peeking, 1) == 1) return;
            nextPeek = DateTime.Now.AddMilliseconds(400);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var h = Wow.ForegroundWow();
                    if (h == IntPtr.Zero) { var s0 = Snap; s0.WowFocused = false; return; }
                    var f = Wow.Capture(h);
                    if (f == null || state == RunState.Running) return;
                    double lv = Vision.XpLevelFill(f);
                    if (lv >= 0) LevelFill = lv;
                    var old = Snap;
                    int buff = old.Buff;
                    // 1.88: "/nvs icones" no WoW → grade de ícones no canto: recorta e guarda
                    ReadIconGrid(f);
                    if (DateTime.Now >= nextIdleBuff && (buffIcon != null || buffList.Count > 0))
                    {
                        nextIdleBuff = DateTime.Now.AddSeconds(2);
                        buff = buffList.Count > 0 ? (buffList.All(b => Vision.BuffScore(f, b.Icon, 25) >= 0.6) ? 1 : 0) : Vision.BuffScore(f, buffIcon, 25) >= 0.6 ? 1 : 0;
                    }
                    Snap = new Sensors
                    {
                        Buff = buff, PetHp = Vision.PetHp(f), Combat = old.Combat, TargetHp = Vision.TargetHp(f), Mana = Vision.PlayerMana(f),
                        Hp = Vision.PlayerHp(f), Pos = old.Pos, Home = old.Home, HomeDist = old.HomeDist, WowFocused = true, Shards = Shards
                    };
                    if (DateTime.Now >= nextShardRead) { nextShardRead = DateTime.Now.AddSeconds(4); ReadShards(f); }
                    if (DateTime.Now >= nextPosStatus) { nextPosStatus = DateTime.Now.AddSeconds(2); UpdatePosStatus(f); }
                    FeedRadar(f);
                }
                catch { }
                finally { peeking = 0; }
            });
        }

        // 1.69: o radar roda numa thread própria, com prioridade baixa, em cima da última tela capturada.
        // Antes (1.62–1.68) ele procurava as plaquinhas DENTRO da captura do bot a cada 400 ms — numa área cheia de folhas
        // vermelhas isso pesa e deixava o laço da luta mais lento (contagem de mobs/EXP falhando).
        volatile Frame radarFrame; Thread radarThread;
        void FeedRadar(Frame f)
        {
            return;   // 3.14: o radar saiu da tela (3.00) — não gasta mais uma leitura das plaquinhas a cada 0,4 s
#pragma warning disable 162
            radarFrame = f;
            if (radarThread != null) return;
            radarThread = new Thread(() =>
            {
                Frame done = null;
                while (true)
                {
                    var fr = radarFrame;
                    if (fr != null && fr != done) { done = fr; nextRadar = DateTime.MinValue; UpdateRadar(fr); }
                    Thread.Sleep(400);
                }
#pragma warning restore 162
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "NvsRadar" };
            radarThread.Start();
        }

        void UpdateRadar(Frame f)
        {
            if (DateTime.Now < nextRadar) return;
            nextRadar = DateTime.Now.AddMilliseconds(400);
            try
            {
                var list = new List<RadarDot>();
                foreach (var np in Vision.FindNameplates(f))
                {
                    double dx = (np.FullCx - f.W / 2.0) / f.H, dy = (f.H * 0.55 - np.Cy) / f.H;
                    if (Avoid.Width > 0 && Avoid.Contains(Scr(f, np.FullCx, np.Cy))) continue;
                    int full = f.L(Ref.NpWidth);
                    list.Add(new RadarDot { X = dx, Y = dy, Diff = Vision.PlateLevel(f, np), Target = np.IsTarget, Hurt = (np.X1 - np.X0 + 1) < full * 0.85 });
                }
                Radar = list.ToArray();
                RadarLimit = (float)HuntLimit();
            }
            catch { }
        }
        public void ResetLearning() { Learning.Delete(); learn = new Learning(); }
        // 3.87 (pedido de 15/12 00:24): botão para apagar os lugares onde morreu ("perigosos") quando ele quiser
        public int DangerCount { get { return learn.Danger.Count; } }
        public void ClearDanger() { learn.Danger.Clear(); learn.Save(); }

        Thread worker;
        IntPtr wowHwnd;
        Bitmap buffIcon;              // what the buff looks like
        Learning learn = Learning.Load();   // alcance, velocidade e ícones aprendidos jogando
        double rangeBase = double.NaN; // icon colour ratio of the opener with no out-of-range tint
        DateTime petMissingSince = DateTime.MaxValue, deadSince = DateTime.MaxValue, hpGoneSince = DateTime.MaxValue;
        DateTime nextBuffCheck = DateTime.MinValue, buffRetryAfter = DateTime.MinValue, petRetryAfter = DateTime.MinValue;
        bool buffOn = true;
        MapPos? home;
        bool[][] chatBase;          // chat antes da luta (para achar só a linha de EXP nova)
        readonly Dictionary<string, DateTime> warnedOnce = new Dictionary<string, DateTime>();
        readonly List<KeyValuePair<Point, DateTime>> badSpots = new List<KeyValuePair<Point, DateTime>>();
        volatile bool reloadBuffIcon;

        // ---------------- control (UI thread) ----------------

        public void Start()
        {
            if (state == RunState.Running) return;
            if (state == RunState.Paused) { Resume(); return; }
            // 1.87: Parar e Iniciar logo em seguida podia deixar DOIS laços rodando (o velho ainda não tinha visto o
            // "Parado" e o estado já voltava a "Rodando"): espera o velho terminar antes de criar o novo.
            var old = worker;
            if (old != null && old.IsAlive && old != Thread.CurrentThread) old.Join(3000);
            FreshState();
            DeathCam.Begin();
            NewLogFile();
            Copper = 0; Items = 0; Deaths = 0; LootMissed = 0; BagFull = false; huntStart = DateTime.Now; nextHistorySave = DateTime.Now.AddMinutes(2);
            Kills = 0; Xp = 0; lock (killTimes) killTimes.Clear(); LastXpAt = DateTime.MinValue; DebuffsOn = new string[0]; chatBase = null; levelStart = -1; levelLast = -1; levelUps = 0; LevelFill = -1; resting = false; fightCosts.Clear(); LastProgress = DateTime.Now; rangeBase = double.NaN; labelBase.Clear(); labelSeenRed = false; nextLabelBase = DateTime.MinValue; rangeKeySlot = -1;
            home = null; lifeTaps = 0; StonesUsed = 0; StonesMade = 0; stoneHave = true; makeStoneNext = DateTime.MinValue; FunnelsUsed = 0; SoulsDrained = 0; killsSinceSoul = 0;
            clock.Reset(); clock.Start(); clockBase = TimeSpan.Zero;
            Vision.LastPlateTick = Environment.TickCount;   // 4.53: "2 min sem ver barra de mob" conta a partir do Iniciar (avisava 1 s depois)
            LoadResume();   // 3.29: continua a caçada de antes se o app foi fechado/atualizado há pouco
            state = RunState.Running;
            worker = new Thread(Run) { IsBackground = true, Name = "NvsHuntingBot" };
            worker.Start();
        }
        // 3.22: pedido de 09/12 "rota… tenho que fechar e abrir o bot para ele ler corretamente; senão para de pegar loot,
        // caça estranhamente". Parar e Iniciar de novo deixava a memória da caçada anterior: caminho de volta (journal),
        // lugares/distâncias "ruins", pet/vida "atacado", ponto da rota, leitura de almas… Agora cada Iniciar começa como o
        // app recém-aberto (só ficam o que ele aprendeu no disco, as janelas de log e os avisos para a tela).
        static readonly HashSet<string> keepOnStart = new HashSet<string> { "cfg", "state", "worker", "OnLog", "OnAlert", "OnAlarm", "Avoid", "learn", "clock", "xpThread", "peeking", "nextPeek", "recent", "radarThread" };
        // 4.79 (Regra 4): na volta de uma queda do servidor a memória da luta e do caminho recomeça igual ao Iniciar, mas a caçada é a mesma: ficam os números dela
        static readonly HashSet<string> keepOnReturn = new HashSet<string> {
            "Kills", "Xp", "Copper", "Items", "Deaths", "LootMissed", "Drops", "killTimes", "huntStart", "nextHistorySave", "clockBase", "LastXpGain", "LastXpAt", "recentGains", "fightCosts",
            "levelStart", "levelLast", "levelUps", "LevelFill", "LevelEtaHours", "lifeTaps", "StonesUsed", "StonesMade", "FunnelsUsed", "SoulsDrained", "killsSinceSoul", "howlAt", "howlReady",
            "BagFull", "bagFullAt", "bagTold", "bagGate", "warnCounts", "warnedOnce", "menuClosed", "menuStays", "Step", "dropTimes", "campWas", "campFacing" };
        void FreshState(HashSet<string> also = null)
        {
            try
            {
                var fresh = new Bot(cfg) { learn = learn };
                foreach (var fi in typeof(Bot).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                {
                    if (keepOnStart.Contains(fi.Name) || also != null && also.Contains(fi.Name) || typeof(Delegate).IsAssignableFrom(fi.FieldType)) continue;
                    fi.SetValue(this, fi.GetValue(fresh));
                }
            }
            catch (Exception e) { Log("Não consegui limpar a caçada anterior (" + e.Message + ") — se algo ficar estranho, feche e abra o app", LogKind.Warn); }
        }

        // ---- 3.29: continuar a caçada depois de fechar/abrir o app (pedido de 09/12: "perco a quantidade de mobs e a caçada") ----
        // Ao parar e ao fechar o app, guarda os números da caçada. No próximo Iniciar, se faz menos de 20 min, continua de onde parou.
        static string ResumePath { get { return System.IO.Path.Combine(Config.Dir, "cacada_atual.txt"); } }
        public void SaveResume()
        {
            try
            {
                if (huntStart == default(DateTime) || (Kills == 0 && Xp == 0)) return;
                System.IO.Directory.CreateDirectory(Config.Dir);
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                System.IO.File.WriteAllLines(ResumePath, new[] {
                    "salvo=" + DateTime.Now.ToString("o", ci), "inicio=" + huntStart.ToString("o", ci), "segundos=" + (long)Elapsed.TotalSeconds,
                    "mobs=" + Kills, "exp=" + Xp, "cobre=" + Copper, "itens=" + Items, "mortes=" + Deaths, "semloot=" + LootMissed,
                    "pedras=" + StonesUsed, "criadas=" + StonesMade, "funis=" + FunnelsUsed, "almas=" + SoulsDrained, "conversoes=" + lifeTaps, "quedas=" + Drops });
            }
            catch { }
        }
        void LoadResume()
        {
            try
            {
                if (!System.IO.File.Exists(ResumePath)) return;
                var d = new Dictionary<string, string>();
                foreach (var l in System.IO.File.ReadAllLines(ResumePath)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
                System.IO.File.Delete(ResumePath);
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                DateTime saved, start; long secs;
                if (!DateTime.TryParse(d["salvo"], ci, System.Globalization.DateTimeStyles.RoundtripKind, out saved) || (DateTime.Now - saved).TotalMinutes > 20) return;
                if (!DateTime.TryParse(d["inicio"], ci, System.Globalization.DateTimeStyles.RoundtripKind, out start) || !long.TryParse(d["segundos"], out secs)) return;
                Func<string, long> L = k => { long v; string sv; return d.TryGetValue(k, out sv) && long.TryParse(sv, out v) ? v : 0; };
                huntStart = start; clockBase = TimeSpan.FromSeconds(secs);
                Kills = (int)L("mobs"); Xp = L("exp"); Copper = L("cobre"); Items = (int)L("itens"); Deaths = (int)L("mortes"); LootMissed = (int)L("semloot");
                StonesUsed = (int)L("pedras"); StonesMade = (int)L("criadas"); FunnelsUsed = (int)L("funis"); SoulsDrained = (int)L("almas"); lifeTaps = (int)L("conversoes"); Drops = (int)L("quedas");
                Log(string.Format("Continuando a caçada de antes (parada há {0:0} min): {1} mobs, {2} EXP, {3:hh\\:mm\\:ss} de caçada", (DateTime.Now - saved).TotalMinutes, Kills, Xp, clockBase), LogKind.Good);
            }
            catch { }
        }

        // 3.47 (pedido de 10/12 01:13: "botão para resetar o tempo etc. de caçada"): guarda a caçada de agora no Histórico e
        // recomeça tempo, mobs, EXP, loot e contadores do zero — rodando, pausado ou parado (e o próximo Iniciar não "continua" a antiga)
        public void ResetHunt()
        {
            try { History.Save(CurrentHunt()); } catch { }
            try { if (System.IO.File.Exists(ResumePath)) System.IO.File.Delete(ResumePath); } catch { }
            bool run = clock.IsRunning; clock.Reset(); if (run) clock.Start(); clockBase = TimeSpan.Zero;
            huntStart = state == RunState.Stopped ? default(DateTime) : DateTime.Now; nextHistorySave = DateTime.Now.AddMinutes(2);
            Kills = 0; Xp = 0; Copper = 0; Items = 0; Deaths = 0; LootMissed = 0; levelUps = 0;
            levelStart = -1; LevelEtaHours = double.NaN;   // 4.29: o "sobe em" recomeça junto (dividia o progresso velho pelo tempo novo)
            StonesUsed = 0; StonesMade = 0; FunnelsUsed = 0; SoulsDrained = 0; lifeTaps = 0; Drops = 0;
            lock (killTimes) killTimes.Clear();
            Log("Caçada zerada — tempo, mobs, EXP e loot recomeçam do zero (a anterior ficou no Histórico)", LogKind.Good);
        }

        public void Pause()
        {
            if (state != RunState.Running) return;
            state = RunState.Paused; clock.Stop(); Input.ReleaseAll();
            Log("Pausado — nenhuma tecla é enviada até continuar", LogKind.Warn);
        }
        public void Resume()
        {
            if (state != RunState.Paused) return;
            LastProgress = DateTime.Now;      // pausa não conta como "sem novidade"
            state = RunState.Running; clock.Start();
            Log("Continuando", LogKind.Info);
        }
        public Hunt CurrentHunt()
        {
            if (huntStart == default(DateTime)) return null;
            return new Hunt { Start = huntStart, End = DateTime.Now, Secs = (int)Elapsed.TotalSeconds, Kills = Kills, Xp = Xp, Copper = Copper, Items = Items, Deaths = Deaths, Levels = levelUps };
        }

        public void Stop()
        {
            if (state == RunState.Stopped) return;
            state = RunState.Stopped; clock.Stop(); Input.ReleaseAll();
        }
        // 4.53: fechar/atualizar o app com a caçada rodando matava o fio antes do "Parado…", do resumo e do histórico (4 caçadas de 20 e 21/12
        // ficaram sem _resumo.txt). O fio termina sozinho em menos de 1 s; espera por ele, com limite.
        public void WaitEnd(int ms)
        {
            var w = worker;
            try { if (w != null && w.IsAlive && w != Thread.CurrentThread) w.Join(ms); } catch { }
        }

        readonly List<KeyValuePair<string, LogKind>> recent = new List<KeyValuePair<string, LogKind>>();

        // Últimas 40 linhas do Ao vivo (para a página do celular).
        public KeyValuePair<string, LogKind>[] RecentLog() { lock (recent) return recent.ToArray(); }

        void Log(string msg, LogKind k = LogKind.Info)
        {
            var h = OnLog; if (h != null) h(msg, k);
            if (k != LogKind.Info && state == RunState.Running) ObsPrint(k.ToString());
            lock (recent)
            {
                recent.Add(new KeyValuePair<string, LogKind>(DateTime.Now.ToString("HH:mm:ss") + "  " + msg, k));
                if (recent.Count > 40) recent.RemoveAt(0);
            }
            // 3.37: o Ao vivo também vai para um arquivo só (%AppData%\NvsHunting\ao_vivo_ultima.txt), com vida/mana/pet/alvo
            // em cada linha — sem pasta de sessão (pedido de 29/11). Com ele dá para ver o que aconteceu num print como o de
            // 09/12 21:37 (troca de alvo, pedra, loot) sem o usuário ter de filmar. Recomeça a cada Iniciar; passa de 4 MB → .old.
            try
            {
                var sn = Snap;
                string line = DateTime.Now.ToString("HH:mm:ss.f") + "  [" + Step + "]"
                    + (sn != null ? string.Format("  v{0} m{1} p{2} a{3}", Pct(sn.Hp), Pct(sn.Mana), Pct(sn.PetHp), Pct(sn.TargetHp)) : "")
                    + "  " + msg + Environment.NewLine;
                lock (logFileLock)
                {
                    var lp = LogFilePath;
                    var fi = new System.IO.FileInfo(lp);
                    if (fi.Exists && fi.Length > 4 * 1024 * 1024) { ArchiveLog(); logPart++; try { System.IO.File.Delete(lp + ".old"); } catch { } System.IO.File.Move(lp, lp + ".old"); }
                    System.IO.File.AppendAllText(lp, line);
                }
            }
            catch { }
            if (k == LogKind.Warn || k == LogKind.Error)
            {
                // 3.63: conta os avisos da caçada (números viram #) para o resumo em historico\
                string key = System.Text.RegularExpressions.Regex.Replace(msg, @"\d+([.,]\d+)?", "#");
                if (key.Length > 140) key = key.Substring(0, 140) + "…";
                lock (warnCounts) { int c; warnCounts.TryGetValue(key, out c); warnCounts[key] = c + 1; }
            }
            try
            {
                if (sessionDir != null)
                    System.IO.File.AppendAllText(System.IO.Path.Combine(sessionDir, "ao_vivo.txt"),
                        DateTime.Now.ToString("HH:mm:ss.f") + "  [" + Step + "]  " + msg + Environment.NewLine);
            }
            catch { }
        }

        static readonly object logFileLock = new object();
        public static string LogFilePath { get { return System.IO.Path.Combine(Config.Dir, "ao_vivo_ultima.txt"); } }
        static string Pct(double v) { return v < 0 ? "-" : ((int)Math.Round(v * 100)).ToString(); }
        // 3.63 (pedido de 11/12 14:37: "salve isso no app e de vez em quando eu te peço para analisar"): cada caçada fica
        // guardada em %AppData%\NvsHunting\historico\ — o Ao vivo inteiro (AAAA-MM-DD_HHmmss.txt) e um resumo
        // (AAAA-MM-DD_HHmmss_resumo.txt: números da caçada + avisos mais repetidos). Guarda 60 dias.
        public static string HistoryDir { get { return System.IO.Path.Combine(Config.Dir, "historico"); } }
        static string logStamp; static int logPart = 1;
        readonly Dictionary<string, int> warnCounts = new Dictionary<string, int>();
        static string ArchiveName(string suffix)
        {
            string st = logStamp ?? DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            return System.IO.Path.Combine(HistoryDir, st + (logPart > 1 ? "_parte" + logPart : "") + suffix);
        }
        // chamado com logFileLock já pego (ou de dentro do lock)
        static void ArchiveLog()
        {
            try
            {
                var lp = LogFilePath;
                if (!System.IO.File.Exists(lp) || new System.IO.FileInfo(lp).Length < 300) return;
                System.IO.Directory.CreateDirectory(HistoryDir);
                // 4.29: o app abriu de novo (logStamp vazio) — se esta caçada já foi arquivada ao parar, usa o mesmo nome
                // (antes virava outra cópia idêntica: 36 dos 135 logs em 19/12)
                if (logStamp == null) logStamp = ArchivedAs(lp, HistoryDir) ?? System.IO.File.GetLastWriteTime(lp).ToString("yyyy-MM-dd_HHmmss");
                System.IO.File.Copy(lp, ArchiveName(".txt"), true);
            }
            catch { }
        }
        // nome (sem .txt) do arquivo do histórico que é este mesmo log, inteiro ou o começo dele; null = ainda não foi arquivado
        internal static string ArchivedAs(string log, string dir)
        {
            try
            {
                byte[] a = System.IO.File.ReadAllBytes(log);
                foreach (var fi in new System.IO.DirectoryInfo(dir).GetFiles("*.txt").OrderByDescending(x => x.LastWriteTime))
                {
                    if (fi.Length < 300 || fi.Length > a.Length || fi.Name.EndsWith("_resumo.txt")) continue;
                    byte[] b = new byte[fi.Length];
                    bool same = true;
                    using (var s = fi.OpenRead())
                    {
                        int at = 0, n;
                        while (same && at < b.Length && (n = s.Read(b, at, Math.Min(8192, b.Length - at))) > 0)
                        {
                            for (int i = at; i < at + n; i++) if (b[i] != a[i]) { same = false; break; }
                            at += n;
                        }
                        if (at < b.Length) same = false;
                    }
                    if (same) return System.IO.Path.GetFileNameWithoutExtension(fi.Name);
                }
            }
            catch { }
            return null;
        }
        static void PruneHistory()
        {
            try
            {
                if (!System.IO.Directory.Exists(HistoryDir)) return;
                foreach (var fpath in System.IO.Directory.GetFiles(HistoryDir))
                    if ((DateTime.Now - System.IO.File.GetLastWriteTime(fpath)).TotalDays > 60) { try { System.IO.File.Delete(fpath); } catch { } }
            }
            catch { }
        }
        void SaveHuntSummary()
        {
            try
            {
                lock (logFileLock) ArchiveLog();
                if (Elapsed.TotalMinutes < 1) return;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Nvs Hunting " + Program.Version + " — caçada de " + huntStart.ToString("dd/MM/yyyy HH:mm") + " até " + DateTime.Now.ToString("HH:mm"));
                sb.AppendLine(string.Format("Tempo {0:hh\\:mm\\:ss} · {1} mobs · {2} EXP · {3} morte(s) · {4} corpo(s) sem loot", Elapsed, Kills, Xp, Deaths, LootMissed));
                string rep = HuntReport(); if (rep != null) sb.AppendLine(rep);
                sb.AppendLine("Rota: " + (RouteActive ? (cfg.RouteName ?? "") : "sem rota") + " · leash " + cfg.MaxRoam.ToString("0.0#") + " · Drenar Vida até " + cfg.ChannelBelowHp + "% · descanso " + cfg.RestHpPct + "%/" + cfg.RestManaPct + "%");
                sb.AppendLine();
                sb.AppendLine("Avisos mais repetidos (vezes — texto, números trocados por #):");
                List<KeyValuePair<string, int>> top;
                lock (warnCounts) top = warnCounts.OrderByDescending(x => x.Value).Take(40).ToList();
                foreach (var w in top) sb.AppendLine(string.Format("{0,5}  {1}", w.Value, w.Key));
                System.IO.Directory.CreateDirectory(HistoryDir);
                System.IO.File.WriteAllText(ArchiveName("_resumo.txt"), sb.ToString());
            }
            catch { }
        }

        void NewLogFile()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Config.Dir);
                lock (logFileLock)
                {
                    var lp = LogFilePath;
                    ArchiveLog();   // 3.63: a caçada anterior vai para historico\ antes de recomeçar
                    logStamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss"); logPart = 1;
                    lock (warnCounts) warnCounts.Clear();
                    PruneHistory();
                    if (System.IO.File.Exists(lp)) { try { System.IO.File.Delete(lp + ".old"); } catch { } System.IO.File.Move(lp, lp + ".old"); }
                    System.IO.File.WriteAllText(lp, "Nvs Hunting " + Program.Version + " — caçada de " + DateTime.Now.ToString("dd/MM HH:mm") + "  (v = vida, m = mana, p = pet, a = alvo, em %)" + Environment.NewLine);
                }
            }
            catch { }
        }

        // ---------------- session recording (Área de Trabalho\NvsHunting_sessoes\<data>) ----------------
        string sessionDir;
        DateTime lastPeriodicShot = DateTime.MinValue;
        int shots;
        public string SessionDir { get { return sessionDir; } }

        void StartSessionFolder()
        {
            try
            {
                string root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NvsHunting_sessoes");
                sessionDir = System.IO.Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
                System.IO.Directory.CreateDirectory(sessionDir);
                shots = 0;
            }
            catch { sessionDir = null; }
        }

        // Saves what the bot sees at an important moment (max 120 per session).
        void Shot(string tag)
        {
            if (sessionDir == null || shots >= 120) return;
            try
            {
                var f = Wow.Capture(wowHwnd);
                if (f == null) return;
                shots++;
                string name = string.Format("{0:000}_{1}_{2}.jpg", shots, DateTime.Now.ToString("HHmmss"), tag);
                using (var bmp = f.Crop(0, 0, f.W, f.H)) bmp.Save(System.IO.Path.Combine(sessionDir, name), System.Drawing.Imaging.ImageFormat.Jpeg);
                System.IO.File.AppendAllText(System.IO.Path.Combine(sessionDir, "ao_vivo.txt"), "            (print " + name + ")" + Environment.NewLine);
            }
            catch { }
        }
        void WarnOnce(string key, string msg, int everySec = 120)
        {
            DateTime t;
            lock (warnedOnce)   // 3.23: o fio do EXP também avisa — dicionário mexido por 2 fios ao mesmo tempo pode quebrar
            {
                if (warnedOnce.TryGetValue(key, out t) && (DateTime.Now - t).TotalSeconds < everySec) return;
                warnedOnce[key] = DateTime.Now;
            }
            Log(msg, LogKind.Warn);
        }

        // ---------------- waiting / safety ----------------

        // Sleeps while honouring Stop, Pause and "WoW must be in the foreground".
        void Wait(int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            do
            {
                Gate();
                int left = (int)(end - DateTime.Now).TotalMilliseconds;
                if (left > 0) Thread.Sleep(Math.Min(20, left));
            } while (DateTime.Now < end);
        }

        // 4.80 (Regra 117, 24/12: "o aviso do telegram pode fazer"): o WoW saiu da frente no meio da caçada → aviso no celular. Em 22/12 21:05 o pedido de permissão do
        // Windows cobriu o jogo por 2 min, duas vezes seguidas, e o personagem morreu sem ele saber. Sair de novo menos de 10 s depois de voltar ainda é a mesma ausência
        static double awayAfter = 20, backAfter = 10;                      // segundos (só os testes mudam)
        DateTime awayAt = DateTime.MinValue, backAt = DateTime.MinValue;   // desde quando está fora, se já avisei; desde quando voltou
        static string InFront(string process)
        {
            switch (process)
            {
                case "Idle": return "o pedido de permissão do Windows, ou o PC está bloqueado";   // nenhuma janela
                case "LockApp": return "a tela de bloqueio do Windows";
                case "EaseOfAccessDialog": return "um aviso de acessibilidade do Windows";
                case "?": return "uma janela que não identifiquei";
                default: return process;
            }
        }
        static string Took(TimeSpan t) { return t.TotalSeconds < 120 ? string.Format("{0:0} s", t.TotalSeconds) : string.Format("{0:0} min", t.TotalMinutes); }

        void Gate()
        {
            if (state == RunState.Stopped) throw new StopSignal();
            ushort[] heldBefore = null; IntPtr h; var stoppedAt = DateTime.MinValue;
            // 4.56 (Regra 44): pausa e janela do WoW são conferidas juntas, até as duas estarem certas. Antes, pausando pelo botão do app (o WoW sai
            // da frente), ele só esperava o WoW voltar: ao clicar no jogo AINDA pausado escapava uma tecla (uma magia ou o W) antes de parar.
            while (true)
            {
                if (state == RunState.Paused)
                {
                    if (heldBefore == null) heldBefore = Input.Held();
                    if (stoppedAt == DateTime.MinValue) stoppedAt = DateTime.Now;
                    Input.ReleaseAll();
                    string was = Step; Step = "Pausado"; DeathCam.Blind("Bot pausado");
                    while (state == RunState.Paused) Thread.Sleep(50);
                    Step = was; awayAt = DateTime.MinValue;   // quem pausa já sabe
                }
                if (state == RunState.Stopped) throw new StopSignal();
                h = Wow.ForegroundWow();
                if (h != IntPtr.Zero) break;
                if (heldBefore == null) heldBefore = Input.Held();
                if (stoppedAt == DateTime.MinValue) stoppedAt = DateTime.Now;
                Input.ReleaseAll();
                string before = Step; Step = "Aguardando o WoW em primeiro plano"; DeathCam.Blind("WoW fora da frente");
                var s = Snap; s.WowFocused = false;
                var since = DateTime.Now; bool told = false; backAt = DateTime.MinValue;
                var lastWowSeen = DateTime.Now; var nextProcCheck = DateTime.MinValue;
                while (state != RunState.Paused && (h = Wow.ForegroundWow()) == IntPtr.Zero)
                {
                    if (state == RunState.Stopped) throw new StopSignal();
                    if (DateTime.Now >= nextProcCheck)
                    {
                        nextProcCheck = DateTime.Now.AddSeconds(3);
                        if (Wow.Running()) lastWowSeen = DateTime.Now;
                        else if ((DateTime.Now - lastWowSeen).TotalSeconds > 15)
                        {
                            Log("O WoW fechou (caiu ou desconectou). Bot parado.", LogKind.Error);
                            RaiseAlarm("O WoW fechou (caiu ou desconectou). O bot parou.");
                            RaiseStopped("O WoW fechou (caiu ou desconectou).");
                            state = RunState.Stopped; clock.Stop();
                            throw new StopSignal();
                        }
                    }
                    if (!told && (DateTime.Now - since).TotalSeconds > 6)
                    {
                        told = true;
                        Log("Esperando o WoW. Janela ativa agora: \"" + Wow.ForegroundProcessName() + "\" — clique dentro do WoW.", LogKind.Warn);
                    }
                    // (sem wowHwnd ainda não vi o WoW nesta caçada: ele está indo do botão Iniciar para o jogo)
                    if (awayAt == DateTime.MinValue && wowHwnd != IntPtr.Zero && (DateTime.Now - since).TotalSeconds > awayAfter)
                    {
                        awayAt = since;
                        RaiseAlert("Frente: O WoW saiu da frente às " + since.ToString("HH:mm") + "\nO bot está parado até ele voltar, e o personagem fica sem defesa.\nNa frente: " + InFront(Wow.ForegroundProcessName()));
                    }
                    Thread.Sleep(150);
                }
                Step = before;
                if (state == RunState.Paused) continue;
                Snap.WowFocused = true;
                if (told) Log("WoW em primeiro plano de novo — continuando", LogKind.Good);   // 1.75: sem isso o Ao vivo ficava parado em "Esperando o WoW"
                Thread.Sleep(250);
            }
            wowHwnd = h;
            if (awayAt != DateTime.MinValue && deadSince == DateTime.MaxValue)   // morto ou com a tela do jogo sumida, quem avisa é a morte ou a queda
            {
                if (backAt == DateTime.MinValue) backAt = DateTime.Now;
                else if ((DateTime.Now - backAt).TotalSeconds > backAfter)
                {
                    string news = "Frente: O WoW voltou para a frente\nFicou " + Took(backAt - awayAt) + " fora. A caçada continua."; awayAt = DateTime.MinValue;
                    ThreadPool.QueueUserWorkItem(_ => { try { RaiseAlert(news); } catch { } });   // fora daqui: a foto leva ~0,1 s, e o bot pode estar no meio de um giro
                }
            }
            if (stoppedAt != DateTime.MinValue)
            {
                // 4.58 (Regra 52; 20/12 14:53:39: pausou 84 s no descanso e, ao continuar, "a vida ficou em 85% por 45 s sem subir"; e 3 vezes "Fiquei 3 min no
                // ponto" logo depois da pausa, largando o mob que ia atacar): o tempo parado não é descanso nem tempo no ponto. O descanso recomeça a conta.
                resting = false; travelWaitSince = DateTime.MinValue;
                if (wpArrivedAt != DateTime.MinValue) wpArrivedAt += DateTime.Now - stoppedAt;
            }
            if (heldBefore != null && heldBefore.Length > 0) Input.PressAgain(heldBefore);   // a walk/turn interrupted by pause continues
        }

        Frame Cap()
        {
            for (int i = 0; i < 20; i++)
            {
                Gate();
                int sent = Input.Sent; var f = Wow.Capture(wowHwnd);
                if (f != null)
                {
                    f.Sent = sent; f.At = Stopwatch.GetTimestamp();
                    Sense(f); FeedRadar(f); lastFrame = f; escSent = false;
                    if (cfg.ObsPrints && DateTime.Now >= obsNext) ObsPrint("tela");
                    if (cfg.DeathCam) DeathCam.Feed(f, Snap, Step, RiskLive ? Risk : -1);   // 3.11: câmera de morte (últimos ~35 s)
                    if (!mainCap && deadSince != DateTime.MaxValue && (DateTime.Now - deadSince).TotalSeconds > 2.5) throw new DeadSignal();
                    // 4.79 (Regra 4): a tela do jogo sumiu. Quem está no meio da luta, do loot ou do descanso espera aqui até ela voltar (ou o DeadSignal de cima): em cima da
                    // tela de login ele contava "Mob morto!", "Descansado" e "Pet morreu/sumiu" e apertava a tecla do pet (17/12 10:48:59, 20/12 20:03:58)
                    if (!mainCap && deadSince != DateTime.MaxValue && ScreenGone(f)) { i = 0; Thread.Sleep(80); continue; }
                    // 3.42: Menu do jogo (ESC) aberto → fecha antes de qualquer clique/tecla (09/12 23:41: abriu AddOns e Macros)
                    if (Thread.CurrentThread == worker && DateTime.Now >= menuCheckAt)
                    {
                        menuCheckAt = DateTime.Now.AddMilliseconds(700);
                        if (CloseGameMenu(f)) continue;   // captura de novo, já sem o menu
                    }
                    return f;
                }
                Thread.Sleep(100);
            }
            throw new InvalidOperationException("não consegui capturar a tela do WoW");
        }

        // 4.61 (Regra 60): 1 em cada 4 cópias da tela saía menos de 10 ms depois da anterior (118 de 453 em 85 s de caçada) — a mesma imagem, o WoW só
        // desenha outra a cada 16 ms. Cada cópia gasta 17 ms do processador e deixa o bot parado uns 36 ms: ~0,1 s entre um passo e outro da rota e
        // antes da 1ª magia. Onde a pergunta é só "como está agora?", serve a imagem que acabou de ser tirada, se nada foi apertado depois dela.
        // Quem compara duas imagens, ou precisa ver o efeito de uma tecla ou de um giro, continua com o Cap().
        Frame CapNow()
        {
            Gate();
            var f = lastFrame;
            return JustTaken(f) ? f : Cap();
        }
        static bool JustTaken(Frame f) { return f != null && f.Sent == Input.Sent && Stopwatch.GetTimestamp() - f.At < Stopwatch.Frequency / 40; }   // 25 ms, sem tecla no meio

        Frame lastFrame;
        public Frame LastFrame { get { return lastFrame; } }   // 4.40 teste: o Status lê o ouro da última imagem do WoW, sem capturar de novo
        // 4.79 (Regra 4): nem as minhas barras nem a interface do WoW nesta imagem — o servidor caiu, carregamento, mapa aberto… (morto, a interface continua na tela)
        static bool ScreenGone(Frame f) { return f != null && Vision.PlayerHp(f) < 0 && Vision.PlayerMana(f) < 0 && !Vision.InterfaceOn(f); }
        bool escSent;   // apertei ESC e ainda não olhei a tela de novo
        [ThreadStatic] static bool mainCap;

        // 3.42 (09/12 23:41–23:44): o ESC sem alvo abria o "Menu do jogo" e o clique seguinte na plaquinha do mob caía em
        // AddOns/Macros (a janela de Macros ficou com "4321" digitado). Visto aberto: ESC para fechar e aviso no Ao vivo.
        DateTime menuCheckAt = DateTime.MinValue; bool menuGuarding; int menuClosed, menuStays;
        bool CloseGameMenu(Frame f)
        {
            if (menuGuarding || f == null || !Vision.GameMenuOpen(f) || ScreenGone(f)) return false;   // 4.79: a tela de carregar vermelha e o aviso da queda aparecendo passam pelo menu, e o ESC mexeria neles
            // 4.69 (Regra 84): no chão avermelhado (Durotar, Orgrimmar, Mil Agulhas) a terra passa pelos botões do menu, e o bot apertaria ESC a caçada inteira (cada
            // ESC larga o alvo, e sem alvo abre o menu de verdade). O próprio ESC responde: era o chão se o menu de verdade só aparece depois dele, ou se
            // a tela continua igual duas vezes. Daí em diante só o vermelho puro dos botões vale
            bool sure = Vision.GameMenuSure(f); if (!sure && menuStays >= 2) return false;
            menuGuarding = true;
            try
            {
                Input.Down("ESC"); Thread.Sleep(45); Input.Up("ESC"); Thread.Sleep(250);
                var g = sure ? null : Wow.Capture(wowHwnd); bool opened = g != null && Vision.GameMenuSure(g);
                if (opened || g != null && Vision.GameMenuOpen(g))
                {
                    if (opened) { menuStays = 1; Input.Down("ESC"); Thread.Sleep(45); Input.Up("ESC"); Thread.Sleep(250); }
                    if (++menuStays == 2) Log("O chão avermelhado daqui parece o Menu do jogo — não aperto mais ESC por causa dele", LogKind.Info);
                    return true;
                }
                if (!sure) menuStays = 0;
                menuClosed++;
                Log("O Menu do jogo (ESC) estava aberto — fechei com ESC antes de clicar/apertar qualquer coisa (" + menuClosed + "× na caçada)", LogKind.Warn);
            }
            finally { menuGuarding = false; }
            return true;
        }

        // 3.38 (pedido de 09/12: "assista minha tela por uma hora" — o WoW não pode ser visto pelo acesso à tela):
        // o bot guarda um print pequeno (960 px, JPG) do que ELE vê, a cada 20 s e em cada ação/aviso do Ao vivo, em
        // %AppData%\NvsHunting\prints. O nome tem o horário (HHmmss.f) igual ao do ao_vivo_ultima.txt. Fica só com os 300 últimos.
        DateTime obsNext = DateTime.MinValue, obsLast = DateTime.MinValue;
        int obsSaved;
        static string ObsDir { get { return System.IO.Path.Combine(Config.Dir, "prints"); } }
        void ObsPrint(string tag)
        {
            var f = lastFrame;
            if (f == null || !cfg.ObsPrints) return;
            var now = DateTime.Now;
            if ((now - obsLast).TotalMilliseconds < 1500) return;
            obsLast = now; obsNext = now.AddSeconds(20);
            string name = now.ToString("HHmmss.f") + "_" + new string((tag ?? "").Where(char.IsLetterOrDigit).Take(24).ToArray()) + ".jpg";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(ObsDir);
                    using (var full = f.Crop(0, 0, f.W, f.H))
                    using (var small = new System.Drawing.Bitmap(960, (int)Math.Round(960.0 * f.H / f.W)))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(small)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.DrawImage(full, 0, 0, small.Width, small.Height); }
                        var enc = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                        var ep = new System.Drawing.Imaging.EncoderParameters(1);
                        ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L);
                        small.Save(System.IO.Path.Combine(ObsDir, name), enc, ep);
                    }
                    if (Interlocked.Increment(ref obsSaved) % 25 == 0)
                    {
                        var all = new System.IO.DirectoryInfo(ObsDir).GetFiles("*.jpg").OrderByDescending(x => x.LastWriteTime).Skip(300).ToList();
                        foreach (var x in all) { try { x.Delete(); } catch { } }
                    }
                }
                catch { }
            });
        }
        // 4.65 (Regra 68): em combate = as espadas do retrato acesas agora. swordsOffAt = última imagem em que elas estavam apagadas.
        // litSince = desde quando estão acesas sem apagar nenhuma vez.
        DateTime lastCombatAt = DateTime.MinValue, swordsOffAt = DateTime.MinValue, litSince = DateTime.MinValue, fightOverAt = DateTime.MinValue;
        bool inFight;   // dentro do Attack (do 1º ataque até o loot)
        bool InCombat { get { return lastCombatAt > swordsOffAt && (DateTime.Now - lastCombatAt).TotalSeconds < 3; } }
        // 4.65 (Regras 67 e 68): espadas acesas sem nenhuma luta minha = tem um mob no pet (ou vindo em mim) que eu ainda não ataquei. Depois da morte do
        // último mob elas levam de 0,5 a 3,5 s para apagar (152 mortes do vídeo de 17/12): só conta 4,5 s depois; se já tinham apagado, conta logo.
        bool CombatNotMine(double litSec)
        {
            if (inFight || !InCombat || (DateTime.Now - litSince).TotalSeconds < litSec) return false;
            var over = killAt > fightOverAt ? killAt : fightOverAt;
            return swordsOffAt > over || (DateTime.Now - over).TotalSeconds > 4.5;
        }
        bool SilentCombat { get { return CombatNotMine(0.8); } }
        // Atacado DE NOVO depois do último kill (vida sua ou do pet caindo agora). O "em combate" (espadas do retrato)
        // continua aceso uns segundos depois de todo kill e NÃO serve para decidir loot — bug de 05/12: o loot
        // parava logo no começo e ficava tudo para trás.
        // Loot primeiro mesmo com outro mob batendo (o loot com "Mover por clique" leva 1-3 s); só larga o loot
        // para lutar se a SUA vida ou a do pet estiver baixa.
        bool MustFightNow
        {
            get
            {
                if (!HitAfterKill) return false;
                var f = lastFrame;
                if (f == null) return true;
                double me = Vision.PlayerHp(f), pet = Vision.PetHp(f);
                return (me >= 0 && me < 0.60) || (pet >= 0 && pet < 0.25);   // 3.12: 45% → 60% (não fica pegando loot apanhando)
            }
        }

        // 1.82: atacado agora (eu ou o pet perdendo vida nos últimos 4 s) — qualquer caminhada para na hora
        bool UnderAttack { get { return MeAttacked || PetAttacked; } }
        // 1.87: tem como saber a posição? (texto do minimapa pelo OCR OU o farol do addon). Antes vários lugares
        // olhavam só o OCR: sem ele, o farol ficava ligado mas a coleira/anti-travamento/conferência da volta não usavam.
        bool HasPos { get { return WinOcr.Available || Beacon.Active || (DateTime.Now - CoordReader.LastOk).TotalSeconds < 60; } }
        int turnSign = 1, lostCount;
        MapPos? lastPos;
        double homeFacing = double.NaN;

        bool HitAfterKill
        {
            get
            {
                var k = killAt.AddMilliseconds(700);
                return (MeAttacked && lastMeHit > k) || (PetAttacked && lastPetHit > k);
            }
        }
        readonly List<KeyValuePair<DateTime, double>> petHist = new List<KeyValuePair<DateTime, double>>();
        DateTime lastPetHit = DateTime.MinValue;
        bool PetAttacked { get { return (DateTime.Now - lastPetHit).TotalSeconds < 4; } }
        readonly List<KeyValuePair<DateTime, double>> meHist = new List<KeyValuePair<DateTime, double>>();
        DateTime lastMeHit = DateTime.MinValue;
        bool MeAttacked { get { return (DateTime.Now - lastMeHit).TotalSeconds < 4; } }
        DateTime lastMeHitStrong = DateTime.MinValue;
        DateTime selfDmgUntil = DateTime.MinValue;   // até quando a queda da minha vida é feitiço meu (Conversão de Vida, Funil de Vida)
        // "Só se defender": só vale como ataque uma queda grande (≥ 4%) — bug de 06/12: puxava mob nesse modo.
        bool MeHitForSure { get { return cfg.OnlyDefend ? (DateTime.Now - lastMeHitStrong).TotalSeconds < 4 : MeAttacked; } }   // minha vida caindo de verdade

        // ---------------- previsão de nível (barra roxa de EXP) ----------------
        double levelStart = -1, levelLast = -1, levelJump = -1; int levelUps; DateTime nextLevelRead = DateTime.MinValue;
        public double LevelFill = -1;              // 0..1 do nível atual (-1 = sem barra)
        public int LevelUps { get { return levelUps; } }   // 4.25: níveis subidos nesta caçada
        public double LevelEtaHours = double.NaN;  // horas até subir (NaN = ainda calculando)

        void TrackLevel(Frame f)
        {
            if (DateTime.Now < nextLevelRead) return;
            nextLevelRead = DateTime.Now.AddSeconds(5);
            double v = Vision.XpLevelFill(f);
            if (v < 0) return;
            // 4.54 (Regra 39): 6 avisos falsos entre 11 e 17/12 — o WoW caía (a interface some) e a barra era lida como 0%: a queda só vale se
            // continuar igual 1,5 s depois. 4.60 (Regra 56): 21/12 21:40:09, "Subiu de nível!" andando, com a barra em ~6% o tempo todo nos prints — uma
            // leitura alta errada entrava na hora e as duas certas depois dela viravam queda. Agora todo salto (para cima, para baixo ou a primeira
            // leitura da caçada) só vale se a leitura seguinte der o mesmo.
            if ((levelLast < 0 || Math.Abs(v - levelLast) > 0.1) && (levelJump < 0 || Math.Abs(v - levelJump) > 0.05)) { levelJump = v; nextLevelRead = DateTime.Now.AddSeconds(1.5); return; }
            levelJump = -1;
            if (levelStart < 0) levelStart = v;
            // 4.66 (Regra 72): subir de nível é a barra passar do fim para o começo; outra queda grande é leitura errada (a de agora ou a de antes):
            // só acerta a conta do "sobe em"
            if (levelLast >= 0.75 && v <= 0.25) { levelUps++; Log("Subiu de nível!", LogKind.Good); RaiseAlert("Subiu de nível!"); }
            else if (v < levelLast - 0.1) levelStart += v - levelLast;
            levelLast = v; LevelFill = v;
            double progress = levelUps + v - levelStart, h = clock.Elapsed.TotalHours;   // 3.29: só o tempo desde o Iniciar (o nível começa a contar daqui)
            LevelEtaHours = progress > 0.004 && h > 0.05 ? (1 - v) / (progress / h) : double.NaN;
        }

        // ---------------- perda de controle (1.93) ----------------
        // Aviso no meio da tela: "Silenciado" → não sai magia, mas o 1 (varinha, ataque automático) sai; "Atordoado",
        // medo etc. → não sai nada, só espera. "Enraizado" → não anda (não é obstáculo). Pedido de 07/12 com print.
        volatile string ccKind = ""; DateTime ccUntil = DateTime.MinValue, nextCcScan = DateTime.MinValue, nextCcOcr = DateTime.MinValue, ccLoggedAt = DateTime.MinValue;
        bool CcOn { get { return DateTime.Now < ccUntil; } }
        bool HardCc { get { return CcOn && ccKind == "hard"; } }
        // 3.27 (09/12: "fico Enraizado e ele para de soltar o 1 ou alguma habilidade"): quando a leitura do aviso falhava, o tipo
        // ficava "" e contava como SILÊNCIO — ele parava as magias o tempo do aviso. Agora tipo desconhecido age como PRESO:
        // continua tacando tudo (se for silêncio de verdade o WoW só recusa) e não anda.
        bool Silenced { get { return CcOn && ccKind == "silence"; } }
        bool Rooted { get { return CcOn && (ccKind == "root" || ccKind == "hard" || ccKind == ""); } }
        public string CcText { get { return CcOn ? (ccKind == "hard" ? "Atordoado" : ccKind == "root" ? "Preso" : ccKind == "disarm" ? "Desarmado" : ccKind == "silence" ? "Silenciado" : "Perda de controle") : ""; } }

        void ScanCc(Frame f)
        {
            if (DateTime.Now < nextCcScan) return;
            nextCcScan = DateTime.Now.AddMilliseconds(200);
            Rectangle box;
            if (!Vision.FindLocBanner(f, out box)) { if (CcOn && (DateTime.Now - ccLoggedAt).TotalSeconds > 0.4) ccUntil = DateTime.Now; return; }
            // 4.66: não deu para ler o texto (o aviso ainda aparecendo; 4 em 171 desde 14/12) → lê de novo já na olhada seguinte, 0,2 s depois. Eram 0,6 s,
            // e nesse tempo ele apertava tecla atordoado
            bool fresh = !CcOn, blank = !fresh && ccKind == "";
            if (fresh || blank || DateTime.Now >= nextCcOcr)
            {
                nextCcOcr = DateTime.Now.AddMilliseconds(600);
                double secs; string k = GameText.ReadLoc(f, box, out secs);
                if (k.Length > 0 || fresh) ccKind = k;
                ccUntil = DateTime.Now.AddSeconds(secs > 0 ? Math.Min(12, secs) + 0.2 : 0.8);
                if (fresh || blank && k.Length > 0)
                {
                    ccLoggedAt = DateTime.Now;
                    string what = ccKind == "hard" ? "não consigo fazer nada — espero passar" : ccKind == "root" ? "preso no lugar — não ando, mas taco magia"
                                : ccKind == "disarm" ? "desarmado" : ccKind == "silence" ? "sem magia — só o " + cfg.KeyLoop + " (varinha) até passar" : "não sei o tipo — não ando, mas taco magia";
                    Log(CcText + (secs > 0 ? string.Format(" ({0:0.#} s)", secs) : "") + ": " + what, LogKind.Warn);
                }
            }
            // o aviso continua na tela. 4.66 (Regra 77; 22/12 03:34:54: 41 olhadas seguidas com o aviso e o bot "saiu" do atordoamento 3 vezes no meio): sem ler
            // os segundos ele valia 0,8 s e só era renovado na leitura seguinte do texto (0,6 s) — uma olhada mais lenta e o bot apertava tecla atordoado
            else ccUntil = Max(ccUntil, DateTime.Now.AddMilliseconds(800));
        }

        // Espera a perda de controle que impede esta tecla. loopKey = o 1 (ataque automático: só o atordoado impede).
        // Silenciado: garante o 1 ligado enquanto espera. Devolve false se o alvo morreu/sumiu esperando.
        bool WaitCc(string key, bool needsTarget = true)
        {
            bool isLoop = key == cfg.KeyLoop;
            var limit = DateTime.Now.AddSeconds(14);
            bool loopPressed = false;
            while (DateTime.Now < limit && (HardCc || (!isLoop && Silenced)))
            {
                if (Silenced && !isLoop && !loopPressed && LoopOn != true && !string.IsNullOrEmpty(cfg.KeyLoop) && !LoopLit()) { Key(cfg.KeyLoop); loopPressed = true; Log("Silenciado — ligando " + SN(cfg.KeyLoop) + " (varinha) enquanto isso", LogKind.Action); }
                Step = CcText + " — esperando passar";
                Wait(150);
                var g = Cap();
                if (needsTarget && !HostileAlive(g)) return false;
            }
            return true;
        }

        // 4.74 (Regra 102): por ~5 s depois de alguns loots o aviso "Você recebeu: …" do WoW fica na frente das minhas barras e da do pet (ver Vision.BarsCovered):
        // enquanto isso valem a vida, a mana e o pet de antes dele. Passou de 12 s (dois avisos seguidos), é outra coisa: volta a valer o que se lê.
        double[] barsSeen; DateTime barsSeenAt = DateTime.MinValue; bool barsHidden, barsHeld;
        void HoldBars(Frame f)
        {
            bool covered = Vision.BarsCovered(f), hold = covered && barsSeen != null && (DateTime.Now - barsSeenAt).TotalSeconds < 12;
            f.Held = hold ? barsSeen : null;
            if (hold && !barsHeld) Log("Aviso de item do WoW na frente das minhas barras — até ele sair, uso a vida, a mana e o pet de antes", LogKind.Info);
            if (barsHeld && !hold) { meHist.Clear(); petHist.Clear(); }   // a Conversão de Vida feita atrás dele não é golpe; quem bate de verdade aparece no golpe seguinte
            barsHeld = hold; barsHidden = covered;
        }

        void Sense(Frame f)
        {
            HoldBars(f);
            ScanCc(f);
            if (Vision.CombatIcon(f)) { if (lastCombatAt <= swordsOffAt || (DateTime.Now - lastCombatAt).TotalSeconds > 3) litSince = DateTime.Now; lastCombatAt = DateTime.Now; }
            else swordsOffAt = DateTime.Now;
            double pet = Vision.PetHp(f);
            if (pet >= 0)
            {
                var now = DateTime.Now;
                petHist.Add(new KeyValuePair<DateTime, double>(now, pet));
                petHist.RemoveAll(kv => (now - kv.Key).TotalSeconds > 12);
                // pet perdendo vida = algo batendo nele: queda de 3% em até 5 s, confirmada em 2 leituras (histórico zera a cada morte de mob)
                int n = petHist.Count;
                // 06/12: 3% da barra do pet (~70 px) são só 2 px — com o número "514 / 555" em cima a leitura pode tremer isso.
                // Agora 5% (~3,5 px): um golpe de mob do nível dele tira ~4–5% e numa luta de verdade soma mais em 5 s.
                // 3.22: print de 09/12 — com "1.038 / 1.038" em cima a barra cheia era lida como 73% e voltava a 100%: parecia
                // o pet apanhando e o bot ia procurar quem atacou / largava o alvo. Leitura corrigida (Vision) e agora a queda
                // precisa de 6% e de 3 leituras seguidas abaixo.
                // 4.65 (Regra 67): um mob sozinho tira só 2–5% do pet a cada 5 s e passava batido (17 a 21/12: 7 descansos em que ele perdeu até 59%
                // da vida sem ninguém ajudar). Em combate sem luta minha não é tremida da leitura: 4% em até 12 s já vale, a cada nova queda.
                if (n >= 3)
                {
                    double low = Math.Max(petHist[n - 1].Value, Math.Max(petHist[n - 2].Value, petHist[n - 3].Value));
                    if (petHist.Where(kv => (now - kv.Key).TotalSeconds <= 5).Max(kv => kv.Value) - low >= 0.06) lastPetHit = now;
                    else if (n > 3 && SilentCombat && petHist.Max(kv => kv.Value) - low >= 0.04 && low < petHist.Take(n - 3).Min(kv => kv.Value) - 0.004) lastPetHit = now;
                }
            }
            if (pet < 0) { if (petMissingSince == DateTime.MaxValue) petMissingSince = DateTime.Now; }
            else { petMissingSince = DateTime.MaxValue; if (pet > 0) { petNoShow = 0; petReagentWarned = false; } }
            double hp = Vision.PlayerHp(f);
            if (hp >= 0)
            {
                var now = DateTime.Now;
                meHist.Add(new KeyValuePair<DateTime, double>(now, hp));
                meHist.RemoveAll(kv => (now - kv.Key).TotalSeconds > 5);
                int n = meHist.Count;
                double drop = n >= 2 ? meHist.Max(kv => kv.Value) - Math.Max(meHist[n - 1].Value, meHist[n - 2].Value) : 0;
                // 3.71 (11/12 23:45:10: matou o mob com 53%, a barra desceu a 48% pelo último golpe e por 5 s cada leitura
                // ainda dava "queda de 5%" contra o 53 → "fui atacado" de novo a cada quadro: largou o loot (MustFightNow),
                // não canibalizou e girou a câmera procurando ninguém). Só conta como golpe se é um NOVO mínimo agora.
                if (n >= 3 && Math.Max(meHist[n - 1].Value, meHist[n - 2].Value) > meHist.Take(n - 2).Min(kv => kv.Value) - 0.004) drop = 0;
                if (now < selfDmgUntil) meHist.Clear();          // 1.87: Conversão de Vida/Funil de Vida tiram a MINHA vida — não é mob batendo
                else
                {
                    if (drop >= 0.02) lastMeHit = now;
                    if (drop >= 0.04) lastMeHitStrong = now;
                }   // queda grande de verdade (não tremida da leitura)
            }
            double mana = Vision.PlayerMana(f);
            if (!barsHidden) { barsSeen = new[] { hp, mana, pet }; barsSeenAt = DateTime.Now; }
            // 3.48 (10/12 11:29: parou "morto" com 50 de 2.780 de vida — a barra de ~2% não é lida — e a mana em 2–3% SUBINDO;
            // gravou um lugar perigoso e uma morte falsa). Morto no WoW fica com a mana zerada (vídeos das mortes de 09/12 e 10/12:
            // "0 / 2.500" nas duas barras). Agora morte = sem barra de vida E sem barra de mana. Rede de segurança: sem barra de
            // vida por mais de 20 s conta como morte mesmo com mana (vivo com 2% a vida volta a aparecer antes disso).
            if (hp < 0)
            {
                if (hpGoneSince == DateTime.MaxValue) hpGoneSince = DateTime.Now;
                if (mana < 0 || (DateTime.Now - hpGoneSince).TotalSeconds > 20)
                { if (deadSince == DateTime.MaxValue) deadSince = mana < 0 ? DateTime.Now : hpGoneSince; }
                else
                {
                    if (deadSince != DateTime.MaxValue) deadSince = DateTime.MaxValue;
                    WarnOnce("hpfina", string.Format("Não leio a barra de vida (vida muito baixa?) — a mana está em {0:0}%, então estou vivo: sigo", mana * 100), 30);   // 4.30: texto por cima não cai mais aqui (Vision.HpUnderText)
                }
            }
            else { hpGoneSince = DateTime.MaxValue; deadSince = DateTime.MaxValue; }
            if (deadSince == DateTime.MaxValue) TrackLevel(f);   // 4.79 (Regra 4): na tela de login a barra de EXP era lida como 0% ("Subiu de nível!" em 17/12 10:48:58)
            var s = new Sensors
            {
                Buff = Snap.Buff, PetHp = pet, Combat = InCombat || PetAttacked, TargetHp = Vision.TargetHp(f), Mana = mana, Hp = hp,
                Pos = Snap.Pos, HomeDist = Snap.HomeDist, Home = home.HasValue ? home.Value.ToString() : "—", WowFocused = true, Shards = Shards
            };
            Snap = s;
        }

        Point Scr(Frame f, int x, int y) { return new Point(f.OX + x, f.OY + y); }

        // Aceita combinações: "CTRL+1", "SHIFT+3", "ALT+F".
        void Key(string k, int holdMs = 45)
        {
            Gate();
            // 4.79 (Regra 4): a tela de login não recebe tecla nenhuma. Nela o ESC fecha o aviso da queda e o TAB vale "Desconectar", que apaga a volta sem senha: TAB
            // logo depois de um ESC, só olhando a tela entre os dois
            if (deadSince != DateTime.MaxValue && ScreenGone(lastFrame) || escSent && k == "TAB") Cap();
            escSent = k == "ESC";
            // 3.28: qualquer tecla de ação (magia, interagir…) levanta o personagem; mirar (TAB/ESC/último alvo) não
            if (!string.Equals(k, cfg.KeySit, StringComparison.OrdinalIgnoreCase) && k != "TAB" && k != "ESC" && !string.Equals(k, cfg.LastTargetKey, StringComparison.OrdinalIgnoreCase)) { standBefore = standAt; standAt = DateTime.Now; }
            var parts = k.Split('+').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            if (parts.Length <= 1) { Input.Down(k); Thread.Sleep(holdMs); Input.Up(k); return; }
            for (int i = 0; i < parts.Length - 1; i++) { Input.Down(parts[i]); Thread.Sleep(25); }
            try { Input.Down(parts[parts.Length - 1]); Thread.Sleep(holdMs); Input.Up(parts[parts.Length - 1]); }
            finally { for (int i = parts.Length - 2; i >= 0; i--) { Thread.Sleep(20); Input.Up(parts[i]); } }
        }

        // Mob "nosso": o bot (ou o pet mandado por ele) mexeu nele há pouco. Mob machucado que não é nosso
        // está apanhando de outro jogador — não rouba (pedido de 04/12).
        DateTime ownActionAt = DateTime.MinValue;
        bool RecentlyOurs { get { return (DateTime.Now - ownActionAt).TotalSeconds < 20; } }

        // Tira o mouse de cima do jogo: em cima de árvore/peixe/mob o WoW mostra uma dica (tooltip) no canto de baixo
        // à direita, EM CIMA do chat de saque (print de 05/12). Em cima da janela do Nvs Hunting não aparece nada.
        void ParkMouse(Frame f)
        {
            // 3.90 (print de 15/12 14:50): com a régua flutuante o mouse parava no MEIO dela, em cima do Ao vivo. Na régua
            // (janela baixa) estaciona em cima do botão de abrir, na ponta direita; na janela grande continua como antes.
            if (Avoid.Width > 40 && Avoid.Height > 40 && Avoid.Height < 100) Input.MoveTo(Avoid.Right - 20, Avoid.Top + Avoid.Height / 2);
            else if (Avoid.Width > 40 && Avoid.Height > 40) Input.MoveTo(Avoid.Left + Avoid.Width / 2, Avoid.Top + 14);
            else Input.MoveTo(f.OX + f.W / 2, f.OY + (int)(f.H * 0.12));
        }

        void Hold(string k, int ms) { Gate(); standAt = DateTime.Now; Input.Down(k); try { Wait(ms); } finally { Input.Up(k); } }

        // 3.28 (pedido de 09/12: "ta descansando? senta" — sentado recupera ~33% mais vida): aperta Sentar quando o descanso
        // começa e de novo só se ele fez algo que levanta (magia, andar, girar). A tecla do WoW é de ligar/desligar: não aperta
        // duas vezes seguidas.
        DateTime sitAt = DateTime.MinValue, standAt = DateTime.MinValue, standBefore = DateTime.MinValue;
        bool sitLogged;
        // 4.59 (Regra 55): magia que o WoW RECUSA na hora ("Reagente ausente", "já tenho a pedra") não levanta o personagem. O Key() anotava que
        // levantou e o SitIfResting apertava o X de novo — que o punha em pé pelo resto do descanso (14 a 21/12: 114 descansos a 0,39 %/s de vida,
        // contra 0,48–0,50 %/s dos outros). Volta a valer o que valia antes do aperto: sentado continua sentado, em pé senta.
        void CastRefused() { standAt = standBefore; }
        void SitIfResting()
        {
            if (!cfg.SitRest || string.IsNullOrEmpty(cfg.KeySit) || InCombat || UnderAttack || HardCc) return;
            if (sitAt != DateTime.MinValue && standAt < sitAt) return;   // já sentou e nada o levantou
            if (state != RunState.Running || Wow.ForegroundWow() == IntPtr.Zero) return;   // 4.56: pausado ou outra janela na frente — senta na próxima volta
            Input.Down(cfg.KeySit); Thread.Sleep(45); Input.Up(cfg.KeySit);
            sitAt = DateTime.Now;
            if (!sitLogged) { sitLogged = true; Log("Descansando sentado (tecla " + cfg.KeySit + ") — recupera mais rápido. Se ele não sentar, confira a tecla Sentar/Levantar do WoW em Ajustes → Descanso.", LogKind.Action); }
        }

        // 1.84: andar para a frente OLHANDO a tela a cada ~200 ms. Se eu ou o pet levarmos dano DEPOIS que a caminhada
        // começou, solta o W na hora e devolve quanto andou (antes segurava o W 1–3 s às cegas: apanhava e seguia andando).
        int WalkW(int ms, DateTime since)
        {
            Gate(); standAt = DateTime.Now;
            int done = 0;
            Input.Down("W");
            try
            {
                while (done < ms)
                {
                    int step = Math.Min(200, ms - done);
                    Wait(step); done += step;
                    Cap();
                    if (HitSince(since)) break;
                }
            }
            finally { Input.Up("W"); }
            return done;
        }
        // levei dano (eu ou o pet) depois de "since"? (meio segundo de folga para não contar o golpe que já vinha)
        // 4.65: ou entrei em combate andando (as espadas acenderam depois de "since"): para antes de o mob chegar e de puxar outro
        bool HitSince(DateTime since)
        {
            var t = since.AddMilliseconds(500);
            return (MeAttacked && lastMeHit > t) || (PetAttacked && lastPetHit > t) || (swordsOffAt > since && SilentCombat);
        }
        // 4.71 (Regra 90): o alvo está brigando só com o PET — a vida do pet caindo, o mob já machucado e ninguém batendo em mim
        // (mob fugindo do Uivo não conta: a 4.01 não anda atrás dele)
        bool OnMyPet(Frame f)
        {
            double th = Vision.TargetHp(f);
            return PetAttacked && !MeAttacked && th > 0 && th < 0.995 && HostileAlive(f) && (DateTime.Now - howlAt).TotalSeconds >= 11;
        }

        void ClickAt(Point p, bool right, bool shift = false)
        {
            Gate();
            // 3.42: nunca clica com o Menu do jogo aberto (o clique na plaquinha caía em "AddOns"/"Macros")
            // 4.62 (Regra 63): a imagem em que o mob acabou de ser achado serve para essa conferência — o clique sai ~40 ms antes, com o mob ainda ali
            if (Thread.CurrentThread == worker)
            {
                Frame m = lastFrame; try { if (!JustTaken(m)) m = Wow.Capture(wowHwnd); } catch { m = null; }
                if (ScreenGone(m)) Cap();   // 4.79 (Regra 4): nem clique do jogo em cima da tela de login
                try { CloseGameMenu(m); } catch { }
            }
            if (right) standAt = DateTime.Now;   // 3.28: botão direito (magia/pet/loot) levanta
            Input.MoveTo(p.X, p.Y);
            Thread.Sleep(70);
            if (shift) Input.Down("SHIFT");
            try { if (right) Input.RightClick(); else Input.LeftClick(); }
            finally { if (shift) { Thread.Sleep(30); Input.Up("SHIFT"); } }
        }

        // ---------------- main loop ----------------

        void Run()
        {
            try
            {
                sessionDir = null;   // não grava mais a pasta NvsHunting_sessoes (pedido do usuário em 29/11)
                Log("Iniciado. Deixe o WoW em primeiro plano.", LogKind.Good);
                Gate();
                Init();
                int errors = 0; var errorWindow = DateTime.Now;
                while (true)
                {
                  try
                  {
                    mainCap = true; Frame f;
                    try { f = Cap(); } finally { mainCap = false; }
                    // 4.79 (Regra 4): a tela do jogo sumiu agora há pouco: não olha pet, buff, EXP nem mob em cima do que apareceu no lugar
                    if (deadSince != DateTime.MaxValue && (DateTime.Now - deadSince).TotalSeconds <= 3 && ScreenGone(f)) { Step = "A tela do jogo sumiu"; Wait(200); continue; }
                    if (DateTime.Now >= nextHistorySave) { nextHistorySave = DateTime.Now.AddMinutes(2); History.Save(CurrentHunt()); learn.Save(); }
                    if ((DateTime.Now - lastPeriodicShot).TotalSeconds >= 60) { lastPeriodicShot = DateTime.Now; Shot("a_cada_minuto"); }
                    if (deadSince == DateTime.MaxValue || !ScreenGone(f)) { CatchMissedKill(f); ReadIconGrid(f); }
                    if (deadSince != DateTime.MaxValue && (DateTime.Now - deadSince).TotalSeconds > 3)
                    {
                        // sem barra de vida E sem as barras de ação = não é morte, é a tela de login/carregando (desconectou)
                        if (!Vision.InterfaceOn(f))
                        {
                            string why = cfg.AutoReconnect ? Reconnect() : "a interface sumiu da tela";
                            if (why == null) continue;   // 4.79 (Regra 4): voltou ao jogo
                            Log("O WoW parece desconectado (" + why + "). Bot parado.", LogKind.Error);
                            RaiseAlarm("O WoW desconectou (" + why + "). O bot parou.");
                            RaiseStopped("O WoW desconectou (" + why + ").");
                        }
                        else
                        {
                            Deaths++;
                            string kn = fightName ?? ((DateTime.Now - lastFightAt).TotalSeconds < 60 ? lastFightName : null);
                            var killer = learn.Mob(kn); if (killer != null) { killer.Deaths++; killer.Fights++; learn.Save(); Log("Quem me matou: " + kn + " — não puxo mais esse tipo", LogKind.Warn); }
                            Log("Seu personagem parece morto (barra de vida vazia). Bot parado.", LogKind.Error);
                            if (lastPos.HasValue) { learn.AddDanger(lastPos.Value); learn.Save(); Log("Guardei este lugar como perigoso (" + lastPos.Value + ") — não volto a caçar perto dele", LogKind.Warn); }
                            RaiseAlarm("Seu personagem morreu. O bot parou.");
                            RaiseStopped("Seu personagem morreu" + (kn != null ? " (" + kn + ")" : "") + ".");
                            // 3.11: câmera de morte — grava os últimos ~35 s em Vídeos\Nvs Hunting (as 5 últimas mortes)
                            if (cfg.DeathCam)
                            {
                                Log("Gravando o vídeo da morte (últimos 30 s)…", LogKind.Info);
                                DeathCam.Save(RecentLog(), kn, r =>
                                {
                                    if (r.StartsWith("!")) { Log(r.Substring(1), LogKind.Warn); return; }
                                    int bar = r.IndexOf('|');
                                    string path = bar < 0 ? r : r.Substring(0, bar);
                                    Log("Vídeo da morte salvo: " + path + " — abra pelo botão \"Última morte\" na aba Caçada" + (DeathCam.Missed != null ? ". Antes da morte, " + DeathCam.Missed : ""), LogKind.Good);
                                    var dv = OnDeathVideo; if (dv != null) try { dv(path); } catch { }
                                    if (bar >= 0) Log("O gravador de MP4 do Windows não funcionou (" + r.Substring(bar + 1) + ") — salvei em AVI (abre no VLC)", LogKind.Warn);
                                });
                            }
                        }
                        Shot("personagem_morto");
                        state = RunState.Stopped; clock.Stop(); return;
                    }
                    if (reInit)   // 4.79 (Regra 4): voltei de uma queda: prepara tudo como no Iniciar
                    {
                        Init();
                        // sem rota, o ponto de caça é o de antes, não onde ele caiu (só vale o de agora se o servidor o devolveu longe dali)
                        if (routePts.Count == 0 && campWas.HasValue && home.HasValue && home.Value.Dist(campWas.Value) <= 2) { home = campWas; homeFacing = campFacing; }
                        reInit = false; continue;
                    }
                    if (HostileAlive(f))
                    {
                        if (FightSelected(ref f)) continue;
                    }
                    if (MeHitForSure || PetAttacked || DamagedPlate(f) != null) { AcquireAttacker(); continue; }
                    // 2.07: na rota, briga por perto (mob machucado perto, eu/pet em combate) vem antes de andar — bug de 07/12:
                    // ele seguia para o próximo ponto com mobs atrás, puxava mais e morria
                    if ((RouteActive || SilentCombat) && FightNearby(f)) { EngageNearby(f); continue; }
                    if (Idle(f)) continue;
                    if (routeReload)
                    {
                        routeReload = false;
                        var rp = PosNow(); if (rp.HasValue) home = rp;
                        Log("Rota mudou — recarrego os pontos", LogKind.Info);
                        StartRoute(); continue;
                    }
                    // 2.14: tempo máximo em cada ponto (pedido de 08/12: "está no mesmo waypoint faz 5 minutos") — com mob
                    // nascendo sem parar ele não saía; passou do limite, segue a rota (descansado, sem briga por perto)
                    // 4.21: chegou no ponto por outro caminho (a volta depois da luta no meio do trecho) — marca a chegada aqui
                    if (RouteActive && wpArrivedAt == DateTime.MinValue && home.HasValue && DateTime.Now >= nextArriveCheck)
                    {
                        nextArriveCheck = DateTime.Now.AddSeconds(2);
                        var pa = PosNow();
                        if (pa.HasValue && pa.Value.Dist(home.Value) <= RouteReach) { wpArrivedAt = DateTime.Now; Log("Cheguei no ponto " + (wpIdx + 1), LogKind.Good); Wait(300); continue; }
                    }
                    if (RouteActive && routePts.Count >= 2 && cfg.RouteStayMin > 0 && wpArrivedAt != DateTime.MinValue
                        && (DateTime.Now - wpArrivedAt).TotalMinutes >= cfg.RouteStayMin)
                    {
                        if (!FitToTravel(f)) { Wait(500); continue; }
                        Log(string.Format("Fiquei {0} min no ponto {1} — sigo a rota", cfg.RouteStayMin, wpIdx + 1), LogKind.Info);
                        NextWaypoint(); continue;
                    }
                    CheckPlatesOff(f);
                    if (!cfg.OnlyDefend)
                    {
                        if (!ReadyToPull(f)) { Wait(500); continue; }
                        var np = PickNameplate(f);
                        if (np == null) np = PickNameplate(f, true);   // a 2ª chamada só diz no Ao vivo por que não puxou
                        // 4.21: qualquer mob com a barra à vista vale; "longe" (mais de 0,40 da tela) só dá mais tempo de caminhada
                        bool far = np != null && PlateDist(f, np) > HuntRadius[2];
                        if (np != null) { noMobSince = DateTime.MinValue; Engage(f, np, far); continue; }
                        // 2.01: na rota, sem mob à vista no ponto → vai direto para o próximo (sem esperar nem olhar em volta)
                        if (RouteActive && routePts.Count >= 2)
                        {
                            if ((DateTime.Now - wpArrivedAt).TotalSeconds >= 1.5)
                            {
                                if (GroupWait()) { Wait(800); continue; }
                                if (!FitToTravel(f)) { Wait(500); continue; }
                                // 2.06: bug de 07/12 (Ao vivo: pulava de ponto em ponto a cada 2 s sem andar) — sem ler a posição
                                // ele achava que já estava no ponto. Agora: sem posição, não troca de ponto; espera conseguir ler.
                                var cur = PosNow();
                                if (!cur.HasValue)
                                {
                                    WarnOnce("routepos", "Rota: não consigo ler onde estou — os quadradinhos do addon NvsBeacon não aparecem no canto de cima à esquerda e não li as coordenadas do minimapa. Fico aqui caçando até conseguir (veja se o NvsBeacon está ligado na lista de AddOns e dê /reload).", 60);
                                    Step = "Rota: sem posição"; Wait(1000); continue;
                                }
                                if (cur.Value.Dist(home.Value) > RouteReach) { Step = "Indo para " + WpName(wpIdx); Log("Continuando até " + WpName(wpIdx), LogKind.Action); WalkToWaypoint(); continue; }
                                Log("Nenhum mob à vista no ponto " + (wpIdx + 1), LogKind.Info); NextWaypoint(); continue;
                            }
                            Wait(300); continue;   // acabou de chegar: as plaquinhas aparecem em ~1 s
                        }
                        if (GroupWait()) { Wait(800); continue; }
                        if (LookAround()) continue;
                    }
                    Step = cfg.OnlyDefend ? "Esperando algum mob atacar você ou o pet…" : "Esperando mob no alcance (respawn)…";
                    Wait(300);
                  }
                  catch (StopSignal) { throw; }
                  catch (DeadSignal) { Input.ReleaseAll(); Step = "Personagem morto?"; continue; }   // 3.40: volta aqui e o bloco da morte decide
                  catch (Exception e)
                  {
                    // um erro passageiro (captura, OCR) não derruba a caçada: solta as teclas e segue
                    Input.ReleaseAll();
                    if ((DateTime.Now - errorWindow).TotalSeconds > 60) { errors = 0; errorWindow = DateTime.Now; }
                    // 3.21: diz em que parte foi (print de 08/12: "Referência de objeto não definida", sem saber onde)
                    string where = "";
                    try { var fr = new System.Diagnostics.StackTrace(e).GetFrames(); if (fr != null) foreach (var x in fr) { var mt = x.GetMethod(); if (mt != null && mt.DeclaringType != null && mt.DeclaringType.Namespace == "NvsHunting") { where = " em " + mt.Name; break; } } } catch { }
                    Log("Erro passageiro (" + e.Message + where + ") — continuando", LogKind.Warn);
                    Shot("erro");
                    if (++errors >= 5) throw;
                    Wait(1000);
                  }
                }
            }
            catch (StopSignal) { }
            catch (DeadSignal) { Input.ReleaseAll(); Log("Seu personagem parece morto (barra de vida vazia). Bot parado.", LogKind.Error); state = RunState.Stopped; clock.Stop(); RaiseAlarm("Seu personagem morreu. O bot parou."); RaiseStopped("Seu personagem morreu."); }
            catch (Exception e) { Log("Erro: " + e.Message, LogKind.Error); Shot("erro"); state = RunState.Stopped; clock.Stop(); RaiseAlert("O bot parou por erro: " + e.Message); RaiseStopped("Erro: " + e.Message); }
            finally
            {
                Input.ReleaseAll();
                Step = "Parado";
                History.Save(CurrentHunt());
                learn.Save();
                SaveResume();
                Log(string.Format("Parado. {0} mobs, {1} EXP em {2:hh\\:mm\\:ss}.", Kills, Xp, Elapsed), LogKind.Info);
                try { string rep = HuntReport(); if (rep != null) Log(rep, LogKind.Info); } catch { }
                SaveHuntSummary();   // 3.63
            }
        }

        // ---------------- 4.79 (Regra 4): voltar ao jogo sozinho depois de uma queda do servidor ----------------
        // "Sim, pode fazer" (22/12). 17 quedas de 11 a 22/12: a caçada acabava ali. Na de 17/12 10:49 (vídeo) ele voltou em 18 s com "Ok", "Reconectar" e "Entrar no mundo",
        // com o pet, os buffs, a vida e a mana de antes. O bot dá os mesmos cliques e mais nada: nenhuma tecla (nessa tela o TAB vale "Desconectar", que apaga a volta sem
        // senha), nunca digita senha, não abre o WoW. Tela que ele não conhece, senha ou conta aberta em outro lugar = para com o alarme, como sempre foi.
        readonly List<DateTime> dropTimes = new List<DateTime>();
        bool reInit; MapPos? campWas; double campFacing = double.NaN;
        static double returnPace = 1;   // só os testes mudam: quantas vezes mais depressa passam as esperas da volta

        // null = voltou, a caçada segue; senão, por que não deu. O tempo fora do jogo não conta na caçada
        string Reconnect()
        {
            Input.ReleaseAll(); clock.Stop();
            try { return ComeBack(); }
            finally { if (state == RunState.Running) clock.Start(); }
        }

        string ComeBack()
        {
            var fell = deadSince; var was = lastPos; bool beacon = Beacon.Active; DeathCam.Blind("A tela do jogo sumiu");
            Log("A tela do jogo sumiu — se o servidor caiu, volto sozinho (só clico nos botões do WoW, nunca digito senha)", LogKind.Warn);
            dropTimes.RemoveAll(d => (DateTime.Now - d).TotalMinutes > 60);
            var plan = new ReturnPlan(dropTimes.Count(d => (DateTime.Now - d).TotalMinutes < 10) >= 2 ? 60 : 0);   // 3ª queda em 10 min: dá um tempo ao servidor
            string dir = System.IO.Path.Combine(Config.Dir, "quedas", fell.ToString("yyyy-MM-dd_HHmmss")), notice = null; var shot = (LoginStep)(-1);
            int shots = 0, back = 0; double t = 0, shotAt = 0; bool counted = false, told = false; var tick = DateTime.Now;
            while (true)
            {
                Step = plan.Say;
                Wait(400);
                if (clock.IsRunning) clock.Stop();   // "continuar" depois de uma pausa liga o relógio da caçada
                LastProgress = DateTime.Now;
                t += Math.Min(1, (DateTime.Now - tick).TotalSeconds) * returnPace; tick = DateTime.Now;   // pausado ou com outra janela na frente, o tempo não conta
                var f = Wow.Capture(wowHwnd); if (f == null) continue;
                lastFrame = f;
                if (Vision.InterfaceOn(f) || Vision.PlayerHp(f) >= 0 && Vision.PlayerMana(f) >= 0) { if (++back >= 2) break; continue; }
                back = 0;
                var v = Vision.LoginScreen(f);
                var act = plan.Next(t, v, () => GameText.ReadNotice(f, v.Button));
                if ((v.Step != shot || t - shotAt > 60) && shots < 25) { shot = v.Step; shotAt = t; SaveDrop(f, dir, ++shots, act == ReturnPlan.Act.GiveUp ? "desisti" : v.Step.ToString()); }
                if (plan.Drop && !counted)
                {
                    counted = true; dropTimes.Add(DateTime.Now);
                    if (dropTimes.Count > 6) return "o servidor caiu " + dropTimes.Count + " vezes em 1 h";
                    Log("O servidor caiu às " + fell.ToString("HH:mm:ss") + " — tentando voltar", LogKind.Warn);
                }
                if (plan.Notice != notice) { notice = plan.Notice; if (notice != null) Log("Aviso do WoW: " + (notice.Length > 0 ? "\"" + notice + "\"" : "(não consegui ler o texto)"), LogKind.Warn); }
                if (plan.News != null) { Log(plan.News, LogKind.Info); plan.News = null; }
                if (act == ReturnPlan.Act.GiveUp) return plan.Why;
                if (act == ReturnPlan.Act.Click && PressLogin(f, v, plan.Button)) plan.Clicked(t);
                if (plan.Drop && !told && t > 180) { told = true; RaiseAlert("Queda: o servidor caiu às " + fell.ToString("HH:mm") + " e ainda não consegui voltar. Continuo tentando."); }
            }
            // as barras e os quadradinhos do addon aparecem até uns segundos depois da interface; daqui em diante a morte volta a ser contada do zero
            Step = "Voltei ao jogo";
            for (int i = 0; i < 20; i++)
            {
                Wait(400);
                var f = Wow.Capture(wowHwnd); MapPos p; double fa;
                if (f != null && Vision.PlayerHp(f) >= 0 && Vision.PlayerMana(f) >= 0 && (!beacon || Beacon.Read(f, out p, out fa))) break;
            }
            hpGoneSince = deadSince = DateTime.MaxValue;
            if (!plan.Drop)
            {
                // voltou sem passar pela tela de queda (mapa aberto, /reload, carregamento): no mesmo lugar a caçada segue; em outro, para como sempre foi
                MapPos? now = null; for (int i = 0; i < 5 && was.HasValue && !now.HasValue; i++) now = ReadPos(4);
                if (now.HasValue && now.Value.Dist(was.Value) > 1) return "a interface sumiu da tela e o personagem voltou em outro lugar";
                Log("A tela do jogo voltou — sigo a caçada", LogKind.Good);
                try { System.IO.Directory.Delete(dir, true); } catch { }   // não foi queda: as fotos não servem
                return null;
            }
            Wait(1000);
            string took = Took(DateTime.Now - fell);
            Drops++;
            Log("Voltei ao jogo sozinho em " + took + " — a caçada continua com os mesmos números (o tempo fora não conta)", LogKind.Good);
            RaiseAlert("Queda: o servidor caiu às " + fell.ToString("HH:mm") + " e eu voltei sozinho em " + took + ". A caçada continua.");
            campWas = routePts.Count == 0 ? home : null; campFacing = homeFacing;
            FreshState(keepOnReturn);
            reInit = true; Vision.LastPlateTick = Environment.TickCount;
            return null;
        }

        // Clica num botão da tela de login e tira o mouse dali. false = não clicou: a tela mudou enquanto o mouse ia, ou tem outra janela em cima do botão
        bool PressLogin(Frame f, LoginView v, string name)
        {
            var p = Scr(f, v.Center.X, v.Center.Y);
            Input.MoveTo(p.X, p.Y); Thread.Sleep(120);
            var g = Wow.Capture(wowHwnd); if (g == null) return false;
            var now = Vision.LoginScreen(g);
            if (now.Step != v.Step || Math.Abs(now.Center.X - v.Center.X) > g.L(8) || Math.Abs(now.Center.Y - v.Center.Y) > g.L(8)) return false;
            if (!Wow.Owns(wowHwnd, p)) { WarnOnce("botaologin", "Tem outra janela na frente do botão \"" + name + "\" do WoW — tire ela dali para eu conseguir voltar"); return false; }
            if (state != RunState.Running || Wow.ForegroundWow() != wowHwnd) return false;
            Input.LeftClick(); Thread.Sleep(60);
            ParkMouse(g);
            Log("Cliquei em \"" + name + "\"", LogKind.Action);
            return true;
        }

        // As telas de cada queda em tamanho real, só neste PC (as 10 últimas quedas): para conferir a volta e para ensinar ao leitor uma tela que ele não conheça
        static void SaveDrop(Frame f, string dir, int n, string name)
        {
            try
            {
                if (!System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                    foreach (var old in System.IO.Directory.GetDirectories(System.IO.Path.GetDirectoryName(dir)).OrderByDescending(x => x).Skip(10)) try { System.IO.Directory.Delete(old, true); } catch { }
                }
                using (var bmp = f.Crop(0, 0, f.W, f.H)) bmp.Save(System.IO.Path.Combine(dir, string.Format("{0:00}_{1:HHmmss}_{2}.jpg", n, DateTime.Now, name)), System.Drawing.Imaging.ImageFormat.Jpeg);
            }
            catch { }
        }

        void Init()
        {
            Step = "Preparando";
            turnSign = learn.TurnSign; lostCount = 0;
            var f = Cap();
            Log(string.Format("WoW encontrado ({0}x{1}).", f.W, f.H));
            if (Math.Abs(f.W / (double)f.H - 16.0 / 9.0) > 0.05)
                Log("A tela não é 16:9 — as posições foram medidas em 1920x1080; confira o Ao vivo.", LogKind.Warn);

            // 3.39 (09/12: um Iniciar leu "1 barra, ícones de 42 px", o seguinte "2 barras, 34 px" — e aí não lia a pedra, as
            // almas nem o pet): lê as barras em 5 quadros e fica com a leitura que mais se repete. Guarda um print inteiro
            // (barras_inicio.png em %AppData%\NvsHunting) para conferir as medidas.
            var votes = new List<KeyValuePair<string, int[]>>();
            for (int vi = 0; vi < 5; vi++)
            {
                var fv = vi == 0 ? f : Cap();
                string r = Vision.LocateBars(fv);
                votes.Add(new KeyValuePair<string, int[]>(r, new[] { Ref.MainRowX, Ref.MainRowY, Ref.SlotPitch, Ref.IconSize, Ref.TopRowX, Ref.TopRowY, Ref.TopCount }));
                if (vi < 4) Wait(150);
            }
            var pick = votes.GroupBy(v => v.Value[3] + "/" + v.Value[2] + "/" + v.Value[6]).OrderByDescending(g => g.Count()).First().First();
            Ref.MainRowX = pick.Value[0]; Ref.MainRowY = pick.Value[1]; Ref.SlotPitch = pick.Value[2]; Ref.IconSize = pick.Value[3];
            Ref.TopRowX = pick.Value[4]; Ref.TopRowY = pick.Value[5]; Ref.TopCount = pick.Value[6];
            var bars = pick.Key;
            // 3.41: só aceita a busca se ela bater com o que medi no print dele; senão usa a medida
            if (!Vision.CheckBars())
            {
                if (Vision.TopRowSeen) Log("Barras de ação no lugar de sempre (vi a fileira de cima; a borda da de baixo some no chão claro).", LogKind.Good);
                else Log("A busca das barras achou outra coisa (" + (bars ?? "nada") + ") — uso as posições medidas no seu print (2 barras, principal em 684,798, botões a cada 42 px). Se você mudou as barras de lugar, me mande um print.", LogKind.Info);
                bars = null;
            }
            if (votes.Select(v => v.Value[3] + "/" + v.Value[2] + "/" + v.Value[6]).Distinct().Count() > 1) Log("Leitura das barras variou entre quadros — fiquei com a que mais repetiu", LogKind.Info);
            try { using (var bmp = f.Crop(0, 0, f.W, f.H)) bmp.Save(System.IO.Path.Combine(Config.Dir, "barras_inicio.png"), System.Drawing.Imaging.ImageFormat.Png); } catch { }
            if (bars != null) Log(bars, LogKind.Good);
            var barRect = Rectangle.FromLTRB(Vision.SlotCenter(f, false, 0).X - f.L(Ref.IconSize), Math.Min(Vision.SlotCenter(f, true, 0).Y, Vision.SlotCenter(f, false, 0).Y) - f.L(Ref.IconSize),
                                             Vision.SlotCenter(f, false, 11).X + f.L(Ref.IconSize), Vision.SlotCenter(f, false, 0).Y + f.L(Ref.IconSize));
            if (bars != null && (barRect.IntersectsWith(Rectangle.FromLTRB(f.X(Ref.TargetBannerX0, Anchor.Center), f.Y(Ref.TargetBannerY0), f.X(Ref.TargetBarRight, Anchor.Center), f.Y(Ref.TargetBarY)))
                || barRect.IntersectsWith(Rectangle.FromLTRB(f.X(Ref.PlayerBarLeft, Anchor.Center), f.Y(Ref.PlayerBannerY0), f.X(Ref.PlayerBarRight, Anchor.Center), f.Y(Ref.PlayerBarY)))))
                Log("ATENÇÃO: a barra de ações está em cima do quadro do alvo/personagem. O bot pode ler vida errada — mande um print com um mob selecionado.", LogKind.Warn);

            var regions = new[]
            {
                Tuple.Create("as coordenadas do minimapa", Rectangle.FromLTRB(f.X(Ref.CoordX0, Anchor.Right), f.Y(Ref.CoordY0), f.X(Ref.CoordX1, Anchor.Right), f.Y(Ref.CoordY1))),
                Tuple.Create("os buffs", Rectangle.FromLTRB(f.X(Ref.BuffWarnX0, Anchor.Right), f.Y(Ref.BuffY0), f.X(Ref.BuffX1, Anchor.Right), f.Y(Ref.BuffY1))),
                Tuple.Create("o chat de Saque", Rectangle.FromLTRB(f.X(Ref.ChatX0, Anchor.Right), f.Y(Ref.ChatY0), f.X(Ref.ChatX1, Anchor.Right), f.Y(Ref.ChatY1))),
                Tuple.Create("a barra de EXP", Rectangle.FromLTRB(f.X(Ref.XpBarLeft, Anchor.Center), f.Y(Ref.XpBarY - 6), f.X(Ref.XpBarRight, Anchor.Center), f.Y(Ref.XpBarY + 6))),
                Tuple.Create("as barras de vida / ações", Rectangle.FromLTRB(f.X(640, Anchor.Center), f.Y(670), f.X(1375, Anchor.Center), f.Y(940))),
            };
            foreach (var r in regions)
            {
                var sr = r.Item2; sr.Offset(f.OX, f.OY);
                if (sr.IntersectsWith(Avoid)) Log("A janela do Nvs Hunting está cobrindo " + r.Item1 + " — arraste ela para outro lugar.", LogKind.Warn);
            }

            // Buff ativo = o ícone em cima do minimapa, recortado da gravação (buff.png).
            // Até a v1.24 o ícone marcado com F7 (botão da barra, com moldura/tecla/contador) substituía esse
            // desenho: o bot deixava de reconhecer o buff ativo — bug relatado em 02/12.
            if (buffIcon == null)
                using (var s = typeof(Bot).Assembly.GetManifestResourceStream("buff.png")) buffIcon = new Bitmap(s);
            RelocateMarks(f);

            MeasureLabelBase(f);
            if (rangeKeySlot >= 0) Log((cfg.ClassSel == "WARLOCK" ? "Bruxo = à distância: " : "Alcance: ") + "ataco do mais longe possível — paro de andar assim que o número da tecla " + RangeKey() + " na barra sai do vermelho", LogKind.Info);
            // Opener icon colour without out-of-range tint.
            var slot = OpenerSlot();
            if (slot >= 0)
            {
                rangeBase = Vision.IconColorRatio(f, Ref.MainRowX + slot * Ref.SlotPitch, Ref.MainRowY);
                MeasureLoopIdle(f);
                if (Vision.TargetHp(f) > 0) Log("Já existe um alvo: a referência de alcance foi medida com ele.", LogKind.Warn);
            }
            else if (rangeKeySlot < 0) Log("Nenhuma tecla de ataque está nas barras (1–0, -, =, F1–F4, ALT+1–8): checagem de alcance desligada.", LogKind.Warn);
            Log("Aprendizado: " + learn.Summary(), LogKind.Info);

            journal.Clear(); lootPending = 0; lootChatBase = null; tooFar.Clear();
            if (cfg.TurnCalibrated != DateTime.Now.ToString("yyyy-MM-dd")) CalibrateTurn();
            if (!WinOcr.Available) Log("OCR do Windows indisponível (" + WinOcr.Error + "): contagem de EXP desligada.", LogKind.Warn);
            // 1.86: farol de posição (addon NvsBeacon) — instala/atualiza sozinho na pasta do WoW aberto
            {
                Beacon.SetOpenKey(cfg.OpenBag ? cfg.KeyOpenBag : "");   // 1.94: tecla de abrir itens da bolsa (NvsNeed.lua)
                string r = Beacon.Install();
                MapPos bp0; double bf0;
                bool on = Beacon.Read(Cap(), out bp0, out bf0);
                if (on) Log("Farol de posição ativo (addon NvsBeacon): posição e direção exatas", LogKind.Good);
                else if (r.StartsWith("novo:")) Log("Instalei o addon NvsBeacon no WoW (" + r.Substring(5) + "). Digite /reload no chat do WoW (ou relogue) e, se precisar, marque \"Carregar AddOns desatualizados\" na tela de AddOns. Até lá uso o texto do minimapa.", LogKind.Warn);
                else if (Beacon.ColorsOff) Log("Vejo os quadradinhos do NvsBeacon, mas as cores chegam alteradas — deixe o Gamma/Brilho/Contraste do WoW no padrão (Opções → Gráficos). Até lá uso o texto do minimapa.", LogKind.Warn);
                else if (r.StartsWith("ok:")) Log("Addon NvsBeacon instalado mas não estou vendo os quadradinhos no canto de cima à esquerda — ele está ligado na lista de AddOns? (dê /reload)", LogKind.Warn);
                else Log("Não achei a pasta do WoW para instalar o addon NvsBeacon. Copie a pasta " + r.Substring(7) + " para \"Interface\\AddOns\" do WoW e dê /reload.", LogKind.Warn);
            }
            LoadSpellSetup();
            Log("Sequência de ataque: " + string.Join(" → ", OpenerKeys.Select(SN).ToArray()) + " → " + SN(cfg.KeyLoop) + " (loop) · debuff que já está no mob é pulado", LogKind.Info);
            CheckStone(Cap(), true);
            // 3.39 (09/12 21:54 "ainda não fez outra pedra"): sem ler o número do botão, ele achava que tinha pedra e nunca
            // criava. Agora tenta criar uma fora de luta — se já tiver, o WoW recusa ("já tem") e ele conta como tendo.
            if (StoneCount(Cap()) < 0 && !string.IsNullOrEmpty(cfg.KeyMakeStone) && !string.IsNullOrEmpty(cfg.KeyStone))
            { stoneHave = false; makeStoneNext = DateTime.MinValue; Log("Não consigo ler o número da Pedra de Vida no botão " + cfg.KeyStone + " — vou criar uma (se já tiver, o WoW avisa e eu sigo)", LogKind.Info); }
            CheckKeyClash();
            // 4.49 (Regra 27): as almas vêm do addon (não precisa mais do F8); sem o addon novo, do número em cima do botão do pet
            if (cfg.HasPetSlot || (!string.IsNullOrEmpty(cfg.KeyDrainSoul) && finisherName.IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var fs = Cap(); int ad = Beacon.Souls(fs);
                ReadShards(fs);
                if (ad >= 0) Log("Fragmentos de alma: " + Shards + "/" + MaxShards + " (contados pelo addon)", LogKind.Good);
                else if (Shards >= 0) Log("Fragmentos de alma: " + Shards + "/" + MaxShards + " (número em cima do botão do pet)", LogKind.Good);
                else Log(ad == -1 ? "O addon não achou nas barras um botão de magia que gasta alma (Evocar Súcubo, Criar Pedra de Vida) — sem o número de almas, não uso Drenar Alma"
                                  : "Não consegui ler o número de almas — se o WoW ainda está com o addon antigo, digite /reload no chat do WoW (o addon novo conta as almas)", LogKind.Info);
            }
            if (WinOcr.Available || Beacon.Active)
            {
                home = ReadPos(5);
                // 4.54 (Regra 40; 20/12 01:11: Iniciar com o WoW ainda carregando depois de um /reload → "não sei onde estou — rota desligada nesta
                // caçada", e a caçada inteira ficava sem a rota): com a rota ligada, espera até 20 s a posição aparecer
                if (!home.HasValue && cfg.RouteOn && !cfg.OnlyDefend)
                {
                    Log("Ainda não leio onde estou (WoW carregando?) — espero até 20 s, porque a rota depende disso", LogKind.Info);
                    var lim = DateTime.Now.AddSeconds(20);
                    while (!home.HasValue && DateTime.Now < lim) { Wait(700); home = ReadPos(2); }
                }
                MapPos hp0; double hf0;
                homeFacing = Beacon.Read(Cap(), out hp0, out hf0) ? hf0 : double.NaN;
                if (home.HasValue) Log("Ponto inicial: " + home.Value + (double.IsNaN(homeFacing) ? "" : string.Format(", olhando para {0:0}°", homeFacing)) + " (o bot volta pelo mesmo caminho que andar)", LogKind.Good);
            }
            StartRoute();
            Log("Loot pela Tecla de interação (" + cfg.InteractKey + "). No WoW: Opções → Controles → Ativar tecla de interação.", LogKind.Info);
            Checkup(Cap());
            nextBuffCheck = DateTime.MinValue;
            Step = "Pronto";
        }


        // Checagem ao dar Iniciar (06/12): quase todo bug recente foi algo que mudou no WoW sem o bot perceber
        // (números em cima das barras, dica em cima do chat, barras dos mobs desligadas no V). Confere tudo e fala.
        void Checkup(Frame f)
        {
            var ok = new List<string>(); int bad = 0;
            double hp = Vision.PlayerHp(f), mana = Vision.PlayerMana(f), pet = Vision.PetHp(f);
            if (hp < 0) { bad++; Log("Checagem: não acho a sua barra de vida (embaixo, ao lado do retrato) — ela mudou de lugar?", LogKind.Warn); }
            else ok.Add("vida " + (int)Math.Round(hp * 100) + "%");
            if (mana < 0) { bad++; Log("Checagem: não acho a sua barra de mana (azul, embaixo da vida).", LogKind.Warn); }
            else ok.Add("mana " + (int)Math.Round(mana * 100) + "%");
            if (pet < 0) Log("Checagem: a pet não aparece (sem pet invocada ou o quadro dela mudou de lugar).", LogKind.Warn);
            else ok.Add("pet " + (int)Math.Round(pet * 100) + "%");
            if (Vision.XpLevelFill(f) < 0) Log("Checagem: não acho a barra roxa de EXP — a previsão de nível fica desligada.", LogKind.Info);
            else ok.Add("barra de EXP");
            if (GameText.ChatLit(f) < 40) { bad++; Log("Checagem: o chat \"Saque / Negociar\" (embaixo à direita) está vazio ou fora do lugar — sem ele EXP e loot não são contados.", LogKind.Warn); }
            else ok.Add("chat de saque");
            if (HasPos && !home.HasValue) Log("Checagem: não consegui ler as coordenadas embaixo do minimapa — a volta pelo mapa fica desligada.", LogKind.Warn);
            else if (home.HasValue) ok.Add("coordenadas");
            int plates = Vision.FindNameplates(f).Count;
            // 4.53: mob longe aparece só com o nome mesmo com as barras LIGADAS (21/12 16:50:42: aviso, e 5 s depois já via a barra) — e
            // apertar V aí desliga. Aqui só informa; quem manda apertar é o CheckPlatesOff, depois de 2 min sem ver barra nenhuma.
            if (plates == 0 && Vision.RedNamePixels(f, WinRect(f, Avoid)) > 40) Log("Checagem: por enquanto só vejo nome vermelho, sem barra de vida (mob longe é assim mesmo). Se perto dos mobs as barras não aparecerem, aperte V no WoW.", LogKind.Info);
            else if (plates > 0) ok.Add(plates + " mob(s) à vista");
            Log("Checagem: " + (ok.Count > 0 ? string.Join(" · ", ok.ToArray()) + " — ok" : "nada lido") + (bad > 0 ? " (veja os avisos acima)" : ""), bad > 0 ? LogKind.Warn : LogKind.Good);
        }

        // Retângulo da tela (ex. a janela do Nvs Hunting) em coordenadas do quadro do WoW.
        static Rectangle WinRect(Frame f, Rectangle screen) { var r = screen; r.Offset(-f.OX, -f.OY); return r; }

        // Barras dos mobs desligadas no meio da caçada (tecla V sem querer): avisa a cada 5 min.
        DateTime nextVCheck = DateTime.MinValue;
        void CheckPlatesOff(Frame f)
        {
            // 4.68 (Regra 81): descansando ele fica parado e pode não ter mob nenhum por perto — esse tempo não conta. Os 4 avisos de 21 e 22/12 fora do começo
            // da caçada saíram assim, com as barras ligadas (quem seguisse o conselho e apertasse V as desligava)
            if (resting || RouteActive && travelWaitSince != DateTime.MinValue) { Vision.LastPlateTick = Environment.TickCount; return; }
            if (DateTime.Now < nextVCheck) return;
            nextVCheck = DateTime.Now.AddSeconds(20);
            // 4.48: saía 145 vezes por dia com as barras LIGADAS (nenhum mob perto e algo vermelho na tela) — e apertar V aí DESLIGA
            // as barras. Barra desligada = nenhuma barra de mob em lugar nenhum, nem na luta: só avisa depois de 2 min sem ver nenhuma.
            if (Vision.FindNameplates(f).Count == 0 && unchecked(Environment.TickCount - Vision.LastPlateTick) > 120000 && Vision.RedNamePixels(f, WinRect(f, Avoid)) > 40)
                WarnOnce("tecla_v", "Faz 2 min que não vejo barra de vida em nenhum mob, só nome vermelho — se as barras dos inimigos estiverem desligadas, aperte V no WoW. Sem elas eu não acho os mobs.", 300);
        }

        MapPos? ReadPos(int tries)
        {
            for (int i = 0; i < tries; i++)
            {
                var p = GameText.ReadCoords(CapNow());
                if (p.HasValue) { lastPos = p; var s = Snap; s.Pos = p.Value.ToString(); s.HomeDist = home.HasValue ? p.Value.Dist(home.Value) : -1; return p; }
                Wait(tries > 3 ? 300 : 150);
            }
            return null;
        }

        // ---------------- idle duties (never while fighting/looting) ----------------

        bool Idle(Frame f)
        {
            if (DateTime.Now >= nextShardRead) { nextShardRead = DateTime.Now.AddSeconds(15); ReadShards(f); }
            if (DateTime.Now >= nextLabelBase) { nextLabelBase = DateTime.Now.AddSeconds(20); MeasureLabelBase(f); }
            // 3.48: a volta do loot (corpos que ficaram na luta) só sai com vida e mana nos mínimos de caça — antes de descansar
            // ela andava até o corpo quase morto; agora descansa primeiro (o descanso abaixo) e pega depois. Mesma volta de sempre
            // (G + F, um corpo, e volta desfazendo o caminho) — não procura mais longe.
            if (cfg.AutoLoot && lootPending > 0 && WinOcr.Available)
            {
                double meS = Vision.PlayerHp(f), mnS = Vision.PlayerMana(f);
                // 3.66: o corpo fica selecionado e o G acha "o último inimigo" — esperar 1–2 min descansando deixa algo trocar o
                // alvo e o corpo se perde. Com a vida ≥ 30% e nenhum mob vivo perto, pega já (a mana não importa para andar 2 s).
                bool clearNow = (meS < 0 || meS >= 0.30) && !MeAttacked && !PetAttacked && !Vision.FindNameplates(f).Any(n => PlateDist(f, n) < 0.35);
                bool fit = ((meS < 0 || meS >= cfg.RestHpPct / 100.0) && (mnS < 0 || mnS >= ManaFloor) || clearNow) && !MustFightNow;
                if (fit) { LootSweep(); return true; }
                WarnOnce("sweepwait", "Loot que ficou para trás: pego depois de descansar", 60);
            }
            lootPending = WinOcr.Available ? lootPending : 0;
            // 2.14: na rota, depois da luta DESCANSA ONDE ESTÁ antes de andar (pedido de 08/12: "só para pra descansar quando
            // chega no waypoint; se lá tiver nascido mob, vai ter mais uma luta sem vida"); e não desfaz o caminho até onde
            // puxou o mob — segue direto para o ponto pela coleira.
            bool restFirst = false;
            // 4.21 (pedido de 16/12 23:18): mob com a barra de vida à vista e vida/mana para caçar = vai nele primeiro; a volta ao
            // ponto/caminho fica para quando não tiver mais nenhum à vista (antes a volta saía na frente e ele passava do lado do mob)
            bool mobInSight = !cfg.OnlyDefend && FitToPullQuiet(f) && !MustFightNow && PickNameplate(f) != null;
            if (RouteActive)
            {
                journal.Clear();
                restFirst = !FitToTravel(f);   // 2.15: o resto do Idle (pet, buff…) continua; só não anda
            }
            else if (cfg.ReturnHome && !mobInSight && GoHome()) return true;
            // coleira: se as lutas/perseguições me levaram longe do ponto inicial, volta pelo mapa antes de puxar outro
            if (!restFirst && !mobInSight && (cfg.ReturnHome || RouteActive) && home.HasValue && HasPos && DateTime.Now >= nextLeashCheck)
            {
                nextLeashCheck = DateTime.Now.AddSeconds(RouteActive ? 3 : 10);
                var p = GameText.ReadCoords(f);
                // 06/12: coleira apertada — parado fora do ponto (mais que a tolerância + 0,25) volta pelo mapa antes de seguir
                if (p.HasValue && p.Value.Dist(home.Value) > (RouteActive ? RouteReach : Math.Min(LeashLimit, cfg.HomeTolerance + (Beacon.Active ? 0.12 : 0.25))) && p.Value.Dist(home.Value) < 30)
                {
                    routeWalking = RouteActive;   // 2.03: na rota, mob no caminho também interrompe a volta ao ponto
                    bool walked;
                    try { walked = HomeByCoords(true); } finally { routeWalking = false; }
                    if (walked) return true;
                }
            }
            if (!cfg.ReturnHome) journal.Clear();
            if (cfg.AutoPet && petMissingSince != DateTime.MaxValue && (DateTime.Now - petMissingSince).TotalSeconds > 2.5 && DateTime.Now > petRetryAfter && petNoShow < 2)
            { SummonPet(); return true; }

            if (reloadBuffIcon)
            {
                reloadBuffIcon = false;
                buffRetryAfter = DateTime.MinValue;
            }
            if (cfg.AutoBuff && buffList.Count > 0 && DateTime.Now >= nextBuffCheck)
            {
                // 1.88: vários buffs, cada um com o ícone recortado do jogo e a sua tecla (Classe e magias)
                nextBuffCheck = DateTime.Now.AddSeconds(3);
                bool all = true, later = false;
                foreach (var b in buffList)
                {
                    if (Vision.BuffScore(f, b.Icon, 25) >= 0.6) continue;
                    if (BuffTooDear(f)) { later = true; continue; }
                    DateTime ra; if (buffRetry.TryGetValue(b.Name, out ra) && DateTime.Now < ra) { all = false; continue; }
                    var gone = BuffReallyGone(b.Icon, b.Name);
                    if (gone == null) return true;      // atacado: luta primeiro
                    if (gone == false) continue;        // estava só coberto
                    all = false;
                    Step = "Renovando " + b.Name;
                    Log(b.Name + " acabou — renovando (tecla " + b.Key + ")", LogKind.Action);
                    WaitGcd(); lastSpellAt = DateTime.Now;
                    double manaBefore = Vision.PlayerMana(Cap());
                    Key(b.Key);
                    var end = DateTime.Now.AddMilliseconds(Math.Max(2500, b.Cast + 2000)); bool ok = false;
                    while (DateTime.Now < end) { Wait(300); if (Vision.BuffScore(Cap(), b.Icon, 25) >= 0.6) { ok = true; break; } }
                    double manaAfter = Vision.PlayerMana(Cap());
                    if (ok) Log(b.Name + " ativo", LogKind.Good);
                    else if (manaBefore >= 0 && manaAfter >= 0 && manaBefore - manaAfter >= 0.04)
                    {
                        // 3.56: bug de 10/12 23:38 — a Armadura pegava (mana 100→83) mas o ícone estava fora da área procurada e ele
                        // reaplicava a cada 20 s. Gastou mana = o buff pegou: não insiste; confere de novo em 10 min.
                        buffRetry[b.Name] = DateTime.Now.AddMinutes(10);
                        Log(string.Format("{0}: gastou mana ({1:0}% → {2:0}%), então pegou — mas não achei o ícone perto do minimapa. Não reaplico por 10 min (mande um print dos buffs se repetir)", b.Name, manaBefore * 100, manaAfter * 100), LogKind.Warn);
                    }
                    else { if (manaBefore >= 0 && manaAfter >= 0) CastRefused(); buffRetry[b.Name] = DateTime.Now.AddSeconds(20); Log("Não vi o ícone de " + b.Name + " perto do minimapa depois da tecla " + b.Key + " — tento de novo em 20 s", LogKind.Warn); }
                    return true;
                }
                if (!later) { buffOn = all; Snap.Buff = all ? 1 : 0; }
            }
            else if (cfg.AutoBuff && DateTime.Now >= nextBuffCheck)
            {
                nextBuffCheck = DateTime.Now.AddSeconds(3);
                double sc = Vision.BuffScore(f, buffIcon, 25);
                bool covered = false, later = sc < 0.6 && BuffTooDear(f);
                if (sc < 0.6 && !later && DateTime.Now > buffRetryAfter)
                {
                    var gone = BuffReallyGone(buffIcon, "Buff");
                    if (gone == null) return true;
                    covered = gone == false;
                }
                if (!later)
                {
                    buffOn = sc >= 0.6 || covered;
                    Snap.Buff = buffOn ? 1 : 0;
                    if (!buffOn && DateTime.Now > buffRetryAfter) { Rebuff(); return true; }
                }
            }
            if (LifeTap(f)) return true;
            if (MakeStone(f)) return true;
            if (OpenBagItems(f)) return true;

            return false;
        }

        // 4.75 (Regra 104; 22/12 14:43): a Armadura custa ~27% da mana. Com 23% o WoW recusou; com 35% ela deixou 10%, e o mob que veio 7 s depois me pegou sem
        // magia (vida a 27%). Abaixo do piso eu descanso de qualquer jeito: o buff espera a mana passar de 60% (ou do piso, se ele for menor).
        bool BuffTooDear(Frame f) { double mana = Vision.PlayerMana(f); return mana >= 0 && mana < Math.Min(0.60, ManaFloor); }

        // 4.43 (20/12, "o loot fica em cima do buff"): a janela de saque abre onde o mouse está (estacionado na ponta direita da régua) e,
        // com a descrição do item, cobre os ícones de buff por um instante — o bot achava que a Armadura acabou e renovava à toa (19/12: 88 de
        // 111 renovações antes de 25 min). Agora só vale "acabou" se o ícone não aparecer em NENHUMA leitura por BuffGoneMs.
        // true = acabou mesmo · false = apareceu, só estava coberto · null = atacado no meio da conferência.
        const int BuffGoneMs = 5000;   // medido no vídeo de 17/12: 8 de 8 renovações à toa eram o saque por cima, por 0,2 a 4,0 s
        bool? BuffReallyGone(Bitmap icon, string name)
        {
            Step = "Conferindo " + name;
            var end = DateTime.Now.AddMilliseconds(BuffGoneMs);
            do
            {
                Wait(300);
                var g = Cap();
                if (UnderAttack || HostileAlive(g)) return null;   // confere de novo em 3 s (nextBuffCheck)
                if (Vision.BuffScore(g, icon, 25) >= 0.6)
                {
                    Log(name + " continua ativo — o ícone só estava coberto (janela de saque), não renovo", LogKind.Info);
                    return false;
                }
            }
            while (DateTime.Now < end);
            return true;
        }

        // Os ícones marcados (F7 buff / F8 pet) mudam de lugar quando o usuário mexe nas barras:
        // procura o desenho salvo deles nas barras e corrige a posição.
        void RelocateMarks(Frame f)
        {
            if (string.IsNullOrEmpty(cfg.BuffKey) && cfg.HasBuffSlot)
            {
                Bitmap bar = LoadBuffBarIcon();
                if (bar != null) using (bar) Relocate(f, bar, "buff", ref cfg.BuffSlotX, ref cfg.BuffSlotY);
            }
            if (cfg.HasPetSlot)
            {
                Bitmap pet = null;
                try { if (System.IO.File.Exists(Config.PetIconPath)) using (var b = new Bitmap(Config.PetIconPath)) pet = new Bitmap(b); } catch { }
                if (pet == null)
                    Log("Marque o pet de novo uma vez (mouse no ícone de invocar o pet + F8): agora o bot guarda o desenho dele e acha sozinho se mudar de lugar.", LogKind.Warn);
                else using (pet) Relocate(f, pet, "pet", ref cfg.PetSlotX, ref cfg.PetSlotY);
            }
        }

        void Relocate(Frame f, Bitmap icon, string what, ref double sx, ref double sy)
        {
            // 06/12: continua no lugar marcado (mesmo fora das 2 barras, ex. invocar pet no F3)? Então não procura nem avisa.
            if (Vision.ScoreAt(f, icon, sx, sy) >= 0.5) return;
            PointF pos; double second;
            double best = Vision.FindOnBars(f, icon, out pos, out second);
            if (best >= 0.5 && best - second >= 0.12)
            {
                if (Math.Abs(pos.X - sx) > 4 || Math.Abs(pos.Y - sy) > 4)
                {
                    sx = Math.Round(pos.X, 1); sy = Math.Round(pos.Y, 1); cfg.Save();
                    Log(string.Format("Ícone do {0} mudou de lugar — achei na barra ({1:0.00}) e atualizei.", what, best), LogKind.Good);
                }
            }
            else Log(string.Format("Não achei o ícone do {0} na barra com segurança ({1:0.00}). Se ele mudou de lugar, marque de novo (F7 buff / F8 pet).", what, best), LogKind.Warn);
        }

        // 4.51 (Regra 30, caçada de 20/12 01:35–07:35): com a barra do pet ilegível o bot evocou a cada ~40 s achando que ele não vinha —
        // 16 almas gastas em 12 min e mais 527 tentativas com "Reagente ausente". Agora: 2 evocações seguidas sem ver o pet → para de
        // evocar e avisa (volta sozinho assim que a barra do pet aparecer de novo); sem fragmento → avisa uma vez e tenta a cada 5 min.
        int petNoShow; bool petReagentWarned;
        void PetNoShow(string m)
        {
            if (++petNoShow < 2) { Log(m + " Tento de novo em 20 s.", LogKind.Warn); petRetryAfter = DateTime.Now.AddSeconds(20); return; }
            string w = "Pet: evoquei 2 vezes e não vejo a barra do pet — paro de evocar para não gastar almas. Se o pet estiver vivo, a leitura da barra dele está errada; se não, evoque à mão.";
            Log(w, LogKind.Error); RaiseAlert(w);
        }

        void SummonPet()
        {
            // 1.91: com a magia de invocar marcada em Classe e magias, aperta a tecla dela (só quando o pet morreu/sumiu)
            if (!string.IsNullOrEmpty(cfg.KeyPet))
            {
                Step = "Invocando o pet";
                Log("Pet morreu/sumiu — invocando (tecla " + cfg.KeyPet + ")", LogKind.Action);
                WaitGcd();
                Key(cfg.KeyPet); lastSpellAt = DateTime.Now;
                int cast = CastMs(cfg.KeyPet);
                var until = DateTime.Now.AddMilliseconds(Math.Max(cfg.PetWaitMs, cast > 0 ? cast + 3000 : 0));
                var started = DateTime.Now; bool began = false;
                while (DateTime.Now < until)
                {
                    Wait(300);
                    var g = Cap();
                    if (Vision.PetHp(g) > 0) { Log("Pet de volta", LogKind.Good); return; }
                    if (Vision.Casting(g)) began = true;
                    if (UnderAttack) { Log("Atacado no meio da invocação — luto primeiro", LogKind.Warn); petRetryAfter = DateTime.Now.AddSeconds(5); return; }
                    if ((DateTime.Now - started).TotalSeconds > 1.5 && Vision.ErrorText(g))
                    {
                        string m = WinOcr.Available ? GameText.ReadErrorText(g) : "";
                        bool noShard = m.IndexOf("Reagente", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("Estilha", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!began) CastRefused();   // 4.67 (Regra 79): sem mana também (antes só na falta de fragmento) — sentado continua sentado
                        if (!noShard) { Log("O WoW não deixou invocar" + (m.Length > 0 ? ": \"" + m + "\"" : "") + " (em movimento?) — tento de novo em 30 s", LogKind.Warn); petRetryAfter = DateTime.Now.AddSeconds(30); return; }
                        if (!petReagentWarned)
                        {
                            petReagentWarned = true;
                            string w = "Pet: sem fragmento de alma para evocar (\"" + m + "\") — sigo sem pet e tento de novo a cada 5 min.";
                            Log(w, LogKind.Error); RaiseAlert(w);
                        }
                        petRetryAfter = DateTime.Now.AddMinutes(5); return;
                    }
                }
                PetNoShow("O pet não apareceu após a tecla " + cfg.KeyPet + ".");
                return;
            }
            if (!cfg.HasPetSlot)
            {
                WarnOnce("petslot", "Pet morto, mas o ícone de invocar o pet não foi marcado. Ajustes → Marcar pet (F8).");
                petRetryAfter = DateTime.Now.AddSeconds(30);
                return;
            }
            var f = Cap();
            Step = "Invocando o pet";
            Log("Pet sumiu — invocando (botão direito no ícone marcado)", LogKind.Action);
            WaitGcd();
            lastSpellAt = DateTime.Now;
            ClickAt(Scr(f, f.X(cfg.PetSlotX, Anchor.Center), f.Y(cfg.PetSlotY)), true);
            ParkMouse(f);
            var end = DateTime.Now.AddMilliseconds(cfg.PetWaitMs);
            while (DateTime.Now < end)
            {
                Wait(300);
                if (Vision.PetHp(Cap()) > 0) { Log("Pet de volta", LogKind.Good); return; }
            }
            PetNoShow("O pet não apareceu após " + cfg.PetWaitMs / 1000 + " s.");
        }

        // Desenho do botão do buff na barra (marcado com F7). NÃO serve para ver se o buff está ativo:
        // o botão tem moldura, tecla e contador escritos em cima; o buff ativo (em cima do minimapa) é o buff.png.
        static Bitmap LoadBuffBarIcon()
        {
            try { if (System.IO.File.Exists(Config.BuffIconPath)) using (var b = new Bitmap(Config.BuffIconPath)) return new Bitmap(b); } catch { }
            return null;
        }

        void Rebuff()
        {
            var f = Cap();
            if (!string.IsNullOrEmpty(cfg.BuffKey))
            {
                Step = "Renovando o buff";
                Log("Buff acabou — renovando (tecla " + cfg.BuffKey + ")", LogKind.Action);
                WaitGcd();
                lastSpellAt = DateTime.Now;
                Key(cfg.BuffKey);
                if (WaitBuffOn()) return;
                Log("O buff não apareceu depois da tecla " + cfg.BuffKey + ". Tento de novo em 15 s.", LogKind.Warn);
                buffRetryAfter = DateTime.Now.AddSeconds(15);
                return;
            }
            PointF pos;
            if (cfg.HasBuffSlot) pos = new PointF((float)cfg.BuffSlotX, (float)cfg.BuffSlotY);
            else
            {
                double second;
                double best;
                var bar = LoadBuffBarIcon();
                using (bar) best = Vision.FindOnBars(f, bar ?? buffIcon, out pos, out second);
                if (best < 0.40 || best - second < 0.08)
                {
                    WarnOnce("buffslot", string.Format("Buff acabou, mas não achei o ícone dele na barra com segurança ({0:0.00}). Ajustes → Marcar buff (F8).", best));
                    buffRetryAfter = DateTime.Now.AddSeconds(30);
                    return;
                }
                cfg.BuffSlotX = Math.Round(pos.X, 1); cfg.BuffSlotY = Math.Round(pos.Y, 1); cfg.Save();
                Log(string.Format("Ícone do buff achado na barra ({0:0.00}).", best));
            }
            Step = "Renovando o buff";
            Log("Buff acabou — renovando (botão direito na barra)", LogKind.Action);
            WaitGcd();
            lastSpellAt = DateTime.Now;
            ClickAt(Scr(f, f.X(pos.X, Anchor.Center), f.Y(pos.Y)), true);
            ParkMouse(f);
            if (WaitBuffOn()) return;
            Log("O buff não apareceu. Tento de novo em 15 s.", LogKind.Warn);
            buffRetryAfter = DateTime.Now.AddSeconds(15);
        }

        bool WaitBuffOn()
        {
            var end = DateTime.Now.AddSeconds(4);
            while (DateTime.Now < end)
            {
                Wait(400);
                if (Vision.BuffScore(Cap(), buffIcon, 25) >= 0.6) { buffOn = true; Snap.Buff = 1; Log("Buff ativo", LogKind.Good); return true; }
            }
            return false;
        }

        // ---------------- movement journal (to walk back exactly the same way) ----------------

        // Every turn/walk the bot makes is recorded; going home replays it backwards.
        // turn: +ms = E (direita), -ms = Q (esquerda); walk: ms of W.
        readonly List<KeyValuePair<char, int>> journal = new List<KeyValuePair<char, int>>();

        void TurnMs(int ms)
        {
            if (ms == 0) return;
            Hold(ms > 0 ? cfg.TurnRightKey : cfg.TurnLeftKey, Math.Abs(ms));
            journal.Add(new KeyValuePair<char, int>('T', ms));
        }

        // ---------------- anti-travamento ----------------
        // Lê as coordenadas do minimapa enquanto anda. Andou 1,5 s e não saiu do lugar → pula (Espaço) andando;
        // ainda preso → contorna (vira 45°, anda, desvira); ainda preso → desiste (devolve true).
        MapPos? stuckRef; int stuckWalked, stuckTries;

        double sceneThr = -1;      // diferença de cena acima disso = o mundo deslizou (andou)
        bool lastWalkBlocked;      // o último passo de W não mexeu a cena (encostado em árvore/cerca)
        int blockedSteps, freeSteps;

        void StuckReset()
        {
            stuckWalked = 0; stuckTries = 0; blockedSteps = 0; lastWalkBlocked = false;
            stuckRef = HasPos ? GameText.ReadCoords(Cap()) : null;
            var a = Cap(); Wait(120); var b = Cap();
            double noise = Vision.SceneDiff(a, b);
            sceneThr = Math.Max(noise * 2.2, noise + 1.5);   // mesmo critério do loot por clique (medido nos prints)
        }

        // Preso em obstáculo (pedido de 06/12: pomar com fileiras de árvores entre ele e o mob).
        // Detecta de dois jeitos: a cena não desliza com W apertado (rápido, ~0,8 s) ou as coordenadas não mudam (1,5 s).
        // Saída em escada, cada vez mais aberta e alternando o lado: pula → contorna pela direita (50°, 1 s) →
        // pela esquerda (80°, 1,6 s) → pela direita (110°, 2,2 s) → desiste. Tudo vai para o diário (a volta refaz).
        // Depois de cada contorno quem chamou vira de novo para o mob (WalkIntoRange mira pela plaquinha a cada passo).
        // 3.48 (print de 10/12 11:42: pedra/morro alto no caminho da rota — ele ficava travado): na rota/volta, cada vez que
        // não sai do lugar a saída abre mais, alternando o lado: pula + 45° direita 0,5 s (o que já fazia) → 60° esquerda 1,2 s →
        // 90° direita 2 s → 120° esquerda 2,5 s → desiste (antes desistia na 3ª). Depois de cada uma o laço vira de novo para o
        // ponto. Não muda nada para morro que ele já sobe: só entra quando as coordenadas não mudam.
        static readonly int[] escDeg = { 45, -60, 90, -120 }, escMs = { 500, 1200, 2000, 2500 };
        bool PathEscape(int still, DateTime walkStart)
        {
            if (still > escDeg.Length) return false;
            Input.Down("W"); try { Wait(80); Key("SPACE"); Wait(620); } finally { Input.Up("W"); }   // pula o obstáculo
            int d = escDeg[still - 1];
            if (still >= 2) Log("Obstáculo no caminho — contornando pela " + (d > 0 ? "direita" : "esquerda") + " (" + still + "ª tentativa)", LogKind.Action);
            TurnMs(Math.Sign(d) * (int)(Math.Abs(d) / cfg.TurnDegPerSec * 1000));
            WalkW(escMs[still - 1], walkStart);
            return true;
        }

        bool StuckAfterWalk(int ms)
        {
            // 06/12 (v1.60): na 1.54 a cena "parada" sozinha já contava como preso — em grama escura/árvores balançando
            // isso disparava contornos sem obstáculo nenhum ("sai correndo que nem louco"). Agora a cena parada só
            // ADIANTA a conferência das coordenadas; preso mesmo = coordenadas que não mudaram. Sem OCR: cena (3 passos).
            bool stuck = false, checkNow = false;
            if (Rooted) { stuckWalked = 0; blockedSteps = 0; lastWalkBlocked = false; return false; }   // 1.93: preso/atordoado não é obstáculo
            if (lastWalkBlocked) { freeSteps = 0; blockedSteps++; }
            else { blockedSteps = 0; if (++freeSteps >= 5) stuckTries = 0; }   // andou ~2 s livre: próximo obstáculo começa do pulo
            if (!HasPos) stuck = blockedSteps >= 3;
            else
            {
                stuckWalked += ms;
                if (blockedSteps >= 2 && stuckWalked >= 800) checkNow = true;
                if (stuckWalked >= 1500 || checkNow)
                {
                    var p = GameText.ReadCoords(Cap());
                    stuckWalked = 0;
                    if (p.HasValue)
                    {
                        if (!stuckRef.HasValue || p.Value.Dist(stuckRef.Value) >= 0.05) { stuckRef = p; blockedSteps = 0; }
                        else stuck = true;
                    }
                }
            }
            if (!stuck) return false;
            blockedSteps = 0; stuckWalked = 0; stuckTries++;
            int deg = 0, walk = 0;
            switch (stuckTries)
            {
                case 1:
                    Log("Parece preso (não estou saindo do lugar) — pulando", LogKind.Warn);
                    Input.Down("W"); try { Wait(80); Key("SPACE"); Wait(620); } finally { Input.Up("W"); }
                    journal.Add(new KeyValuePair<char, int>('W', 700));
                    return false;
                case 2: deg = 50; walk = 1000; break;
                case 3: deg = -80; walk = 1600; break;
                case 4: deg = 110; walk = 2200; break;
                default:
                    Log("Preso — tentei contornar pelos dois lados e não passei; desisti de andar para lá", LogKind.Warn);
                    return true;
            }
            Log("Obstáculo na frente — contornando pela " + (deg > 0 ? "direita" : "esquerda"), LogKind.Action);
            int q = (int)Math.Round(Math.Abs(deg) / cfg.TurnDegPerSec * 1000);
            TurnMs(deg > 0 ? q : -q);
            WalkMs(walk);
            TurnMs(deg > 0 ? -q : q);
            var c = HasPos ? GameText.ReadCoords(Cap()) : null;
            if (c.HasValue) stuckRef = c;
            return false;
        }

        DateTime walkHitLogAt = DateTime.MinValue;
        void WalkMs(int ms)
        {
            if (ms <= 0) return;
            var f0 = sceneThr > 0 ? CapNow() : null;
            int done = WalkW(ms, DateTime.Now);                       // 1.84: para se começar a apanhar no caminho
            journal.Add(new KeyValuePair<char, int>('W', done));
            if (done < ms && (DateTime.Now - walkHitLogAt).TotalSeconds > 5) { walkHitLogAt = DateTime.Now; Log("Apanhando enquanto andava — parei para lutar", LogKind.Warn); }
            lastWalkBlocked = f0 != null && Vision.SceneDiff(f0, Cap()) < sceneThr;
        }

        int WalkedMs { get { return journal.Where(j => j.Key == 'W').Sum(j => j.Value); } }

        DateTime nextLeashCheck = DateTime.MinValue;

        // Returns true if it walked.
        bool GoHome()
        {
            if (WalkedMs == 0) { journal.Clear(); return HomeByCoords(false); }
            Step = "Voltando ao ponto inicial";
            Log(string.Format("Voltando pelo mesmo caminho ({0:0.0} s de caminhada)", WalkedMs / 1000.0), LogKind.Action);
            int half = (int)Math.Round(180 / cfg.TurnDegPerSec * 1000);
            var path = new List<KeyValuePair<char, int>>(journal);
            journal.Clear();
            Hold(cfg.TurnRightKey, half);                                   // meia-volta
            var walkStart = DateTime.Now;
            for (int i = path.Count - 1; i >= 0; i--)
            {
                if (HitAfterKill || HitSince(walkStart)) { Log("Fui atacado no caminho — paro de voltar e luto primeiro", LogKind.Warn); RestoreJournal(path, i, half); return true; }
                if (path[i].Key == 'W')
                {
                    int w = WalkW(path[i].Value, walkStart);
                    if (w < path[i].Value)
                    {
                        Log("Apanhando no caminho de volta — paro e luto primeiro", LogKind.Warn);
                        path[i] = new KeyValuePair<char, int>('W', path[i].Value - w);   // guarda só o que falta deste trecho
                        RestoreJournal(path, i, half); return true;
                    }
                }
                else Hold(path[i].Value > 0 ? cfg.TurnLeftKey : cfg.TurnRightKey, Math.Abs(path[i].Value));   // curva espelhada
            }
            Hold(cfg.TurnRightKey, half);                                   // olha para onde olhava no início
            Shot("voltou_ao_ponto");
            // 06/12: antes dizia "No ponto inicial" sem conferir. Agora confere nas coordenadas e corrige qualquer erro
            // acima da tolerância (antes só acima de tolerância + 0,1).
            if (!HasPos || !home.HasValue) { Log("Voltei pelo caminho (sem coordenadas para conferir)", LogKind.Info); return true; }
            {
                ParkMouse(Cap());                  // 1.85: o mouse/tooltip em cima do minimapa estragava a leitura
                var p = ReadPos(10);               // antes 3 tentativas (~0,5 s); agora até ~3 s
                if (!p.HasValue) Log("Voltei pelo caminho, mas não consegui ler as coordenadas embaixo do minimapa para conferir (algo cobrindo? janela do app?)", LogKind.Warn);
                else
                {
                    Snap.Pos = p.Value.ToString();
                    double d = p.Value.Dist(home.Value);
                    if (d <= (Beacon.Active ? Math.Min(cfg.HomeTolerance, 0.08) : cfg.HomeTolerance)) { Log(string.Format("No ponto inicial — conferido ({0} = {1})", p.Value, home.Value), LogKind.Good); FaceHome(); }
                    else
                    {
                        Log(string.Format("O caminho de volta errou por {0:0.0} ({1} → {2}) — corrigindo pelas coordenadas do mapa", d, p.Value, home.Value), LogKind.Warn);
                        HomeByCoords(true);
                    }
                }
            }
            return true;
        }

        // Volta pelas coordenadas do minimapa (bug de 05/12: depois de várias lutas o "mesmo caminho de volta" errou
        // e ele se perdeu). Anda um pouco, vê para onde as coordenadas andaram (= para onde está olhando), vira o
        // ângulo até o ponto inicial e repete. Coordenadas do WoW: X cresce para leste, Y para sul (como a tela),
        // então ângulo positivo = virar à direita. Devolve true se andou.
        bool HomeByCoords(bool force)
        {
            if (!HasPos || !home.HasValue) return false;
            if (Beacon.Active) { var rb = HomeByBeacon(force); if (rb.HasValue) return rb.Value; }
            MapPos? start = null;
            for (int i = 0; i < 4 && !start.HasValue; i++) { start = GameText.ReadCoords(Cap()); if (!start.HasValue) Wait(250); }   // 2.06: tenta mais de uma vez
            if (!start.HasValue) return false;
            double tol = routeWalking ? RouteReach : cfg.HomeTolerance;
            if (start.Value.Dist(home.Value) <= tol + (force ? 0 : 0.1)) return false;
            Step = HomeIsRoutePoint ? "Indo para o " + HomeName() + " (pelo mapa)" : "Voltando ao ponto inicial (pelo mapa)";
            Log(string.Format("Estou a {0:0.0} do ponto — andando pelas coordenadas do mapa", start.Value.Dist(home.Value)), LogKind.Action);
            int walked = 0, still = 0, misses = 0, stepMs = 800, worse = 0, steps = 0;
            double startDist = start.Value.Dist(home.Value), best = startDist;
            // 1.82: limite de tempo proporcional à distância (antes: até 40 s andando, mesmo indo para o lado errado)
            int maxWalk = Math.Min(40000, 6000 + (int)(startDist * 9000));
            var walkStart = DateTime.Now;
            while (walked < maxWalk)
            {
                if (HitSince(walkStart)) { Log("Fui atacado no caminho — paro de andar e luto primeiro", LogKind.Warn); return true; }
                if (MobOnTheWay()) return true;
                var a = GameText.ReadCoords(Cap());
                if (!a.HasValue) { if (++misses > 4) break; Wait(300); continue; }
                if (a.Value.Dist(home.Value) <= tol) break;
                int w0 = WalkW(stepMs, walkStart); walked += w0;
                if (w0 < stepMs) { Log("Apanhando no caminho — paro de andar e luto primeiro", LogKind.Warn); return true; }
                var b = GameText.ReadCoords(Cap());
                if (!b.HasValue) { if (++misses > 4) break; continue; }
                double mx = b.Value.X - a.Value.X, my = b.Value.Y - a.Value.Y, moved = Math.Sqrt(mx * mx + my * my);
                if (moved > 3) { if (++misses > 4) break; continue; }   // leitura errada das coordenadas (ninguém anda isso em 1,5 s)
                double tx = home.Value.X - b.Value.X, ty = home.Value.Y - b.Value.Y, dist = Math.Sqrt(tx * tx + ty * ty);
                if (dist <= tol) break;
                steps++;
                // 1.82: está se AFASTANDO? 2 passos seguidos piorando = o giro está ao contrário → inverte e aprende;
                // se mesmo assim ficar mais longe que no começo, para (não sai andando sem rumo até os guardas)
                if (dist > best + 0.05 && moved >= 0.02)
                {
                    if (++worse >= 2)
                    {
                        worse = 0; turnSign = -turnSign; learn.TurnSign = turnSign; learn.Save();
                        Log("Voltando pelo mapa eu estava me afastando — inverti o sentido do giro", LogKind.Warn);
                    }
                }
                else worse = 0;
                best = Math.Min(best, dist);
                if (steps >= 6 && dist > startDist + 0.3)
                {
                    Log(string.Format("Estou ficando mais longe do ponto inicial ({0:0.0}) — parei para não me perder", dist), LogKind.Error);
                    if (++lostCount >= 2)
                    {
                        Log("Me perdi voltando ao ponto inicial duas vezes — parei o bot para não ir parar nos guardas", LogKind.Error);
                        RaiseAlarm("O bot se perdeu voltando ao ponto inicial e parou.");
                        Stop();
                        RaiseStopped("Ele se perdeu voltando ao ponto inicial.");   // 4.29: faltava o aviso
                        Gate();
                    }
                    break;
                }
                if (moved < 0.02)
                {
                    if (!PathEscape(++still, walkStart)) { walkStuck = true; Log("Preso voltando pelo mapa — contornei pelos dois lados e não passei; parei aqui", LogKind.Warn); break; }
                    continue;
                }
                still = 0;
                double ang = Math.Atan2(mx * ty - my * tx, mx * tx + my * ty) * 180 / Math.PI;
                int ms = (int)Math.Round(Math.Abs(ang) / cfg.TurnDegPerSec * 1000);
                if (ms > 25) Hold(ang * turnSign > 0 ? cfg.TurnRightKey : cfg.TurnLeftKey, ms);
                // passo do tamanho do que falta (velocidade medida neste passo), entre 0,3 e 1,5 s
                stepMs = Math.Max(300, Math.Min(1500, (int)(dist / (moved / stepMs))));
            }
            journal.Clear();
            var end = GameText.ReadCoords(Cap());
            if (end.HasValue)
            {
                Snap.Pos = end.Value.ToString();
                double d = end.Value.Dist(home.Value);
                Log(d <= tol + 0.05 ? "No " + HomeName() + " (pelo mapa)" : string.Format("Parei a {0:0.0} do {1}", d, HomeName()), d <= tol + 0.05 ? LogKind.Good : LogKind.Warn);
            }
            return walked > 0;
        }

        // 1.86: volta EXATA pelo farol: lê posição e direção, vira para o ponto (malha fechada pela direção) e anda em
        // passos que encolhem perto do ponto; no fim vira para onde olhava ao dar Iniciar. null = farol sumiu (usa o modo antigo).
        bool? HomeByBeacon(bool force)
        {
            MapPos p; double fa;
            if (!Beacon.Read(CapNow(), out p, out fa) || double.IsNaN(fa)) return null;
            double tol = routeWalking ? RouteReach : Math.Min(cfg.HomeTolerance, 0.08);
            double startDist = p.Dist(home.Value);
            if (startDist <= tol + (force ? 0 : 0.1)) { FaceHome(); return false; }
            bool naRota = HomeIsRoutePoint;
            Step = naRota ? "Indo para o " + HomeName() + " (farol)" : "Voltando ao ponto inicial (farol)";
            Log(string.Format(naRota ? "Estou a {0:0.00} do " + HomeName() + " — indo direto pelo farol" : "Estou a {0:0.00} do ponto inicial — voltando direto pelo farol", startDist), LogKind.Action);
            var walkStart = DateTime.Now;
            int walked = 0, still = 0, maxWalk = Math.Min(60000, 6000 + (int)(startDist * 9000)), noGainMs = 0, esc = 0;
            double speed = -1, bestD = startDist, escAt = startDist;   // speed: unidades do mapa por ms (medido)
            while (walked < maxWalk)
            {
                if (HitSince(walkStart)) { Log("Fui atacado no caminho — paro de andar e luto primeiro", LogKind.Warn); return true; }
                if (MobOnTheWay()) return true;
                if (!Beacon.Read(CapNow(), out p, out fa) || double.IsNaN(fa)) return null;
                double tx = home.Value.X - p.X, ty = home.Value.Y - p.Y, dist = Math.Sqrt(tx * tx + ty * ty);
                if (dist <= tol) break;
                // direção do WoW: 0 = norte, cresce para a esquerda; no mapa X cresce para o leste e Y para o SUL
                double want = Math.Atan2(-tx, -ty) * 180 / Math.PI;
                if (!TurnToFacing(want, dist < 0.3 ? 6 : 10)) return null;
                int stepMs = speed > 0 ? (int)(dist / speed * 0.9) : 600;
                stepMs = Math.Max(120, Math.Min(1500, stepMs));
                MapPos a = p;
                int w = WalkW(stepMs, walkStart); walked += w;
                if (w < stepMs) { Log("Apanhando no caminho — paro de andar e luto primeiro", LogKind.Warn); return true; }
                if (!Beacon.Read(Cap(), out p, out fa)) return null;
                double moved = a.Dist(p);
                if (moved < 0.005)
                {
                    if (!PathEscape(++still, walkStart)) { walkStuck = true; Log("Preso voltando pelo farol — contornei pelos dois lados e não passei; parei aqui", LogKind.Warn); break; }
                    continue;
                }
                still = 0;
                // 3.93 (vídeo 15-12-27: 40 s esfregando num tronco de árvore em Feralas): ele escorregava pelo tronco —
                // as coordenadas mudavam um pouco (não contava como "parado"), mas a distância até o ponto não caía.
                // 3 s andando sem chegar 0,015 mais perto = obstáculo: pula e contorna (45° → -60° → 90° → -120°).
                double nd = p.Dist(home.Value);
                if (nd < bestD - 0.015) { bestD = nd; noGainMs = 0; if (escAt - bestD >= 0.08) esc = 0; }
                else if ((noGainMs += w) >= 3000)
                {
                    noGainMs = 0; escAt = bestD;
                    Log(string.Format("Encostado em obstáculo (árvore/pedra?) — 3 s andando e não cheguei mais perto ({0:0.00}); contornando", nd), LogKind.Warn);
                    if (!PathEscape(++esc, walkStart)) { walkStuck = true; Log("Preso voltando pelo farol — contornei pelos dois lados e não passei; parei aqui", LogKind.Warn); break; }
                    continue;
                }
                double sp = moved / w; speed = speed < 0 ? sp : speed * 0.6 + sp * 0.4;
                // 3.39 (pedido de 09/12 21:55: "anda de lado às vezes — ele tem que perceber e ajeitar a câmera"): o farol dá
                // para onde o personagem olha (fa) e para onde ele andou (a → p). Mais de 35° de diferença = de lado
                // (tecla A/D presa, câmera torta): solta tudo, põe a câmera atrás e vira de novo para o caminho.
                if (moved > 0.02 && !double.IsNaN(fa))
                {
                    double heading = Math.Atan2(-(p.X - a.X), -(p.Y - a.Y)) * 180 / Math.PI;
                    double dd = heading - fa; while (dd > 180) dd -= 360; while (dd < -180) dd += 360;
                    if (Math.Abs(dd) > 35) { if (++sideways >= 2) { sideways = 0; Log(string.Format("Andando de lado ({0:0}° fora do rumo) — solto as teclas e ajeito a câmera", Math.Abs(dd)), LogKind.Warn); CameraReset(); } }
                    else sideways = 0;
                }
            }
            journal.Clear();
            // 3.23: se o farol falhar nesse quadro, não usa a posição vazia (dava "Parei a 70 do ponto" e travava a coleira)
            if (!Beacon.Read(CapNow(), out p, out fa)) { var rp = ReadPos(3); if (!rp.HasValue) { Log("Voltei pelo farol (não consegui conferir onde parei)", LogKind.Info); return true; } p = rp.Value; }
            double d = p.Dist(home.Value);
            lastPos = p; Snap.Pos = p.ToString(); Snap.HomeDist = d;
            FaceHome();
            Log(d <= tol + 0.03 ? string.Format("No {2} pelo farol ({0} = {1})", p, home.Value, HomeName()) : string.Format("Parei a {0:0.00} do {1}", d, HomeName()), d <= tol + 0.03 ? LogKind.Good : LogKind.Warn);
            return true;
        }

        int sideways;
        DateTime lastCamReset = DateTime.MinValue;
        // 3.39: solta qualquer tecla presa e aperta a "Visão 1" da câmera do WoW (se marcada nos Ajustes)
        void CameraReset()
        {
            Input.ReleaseAll();
            if (string.IsNullOrEmpty(cfg.KeyCamera)) { WarnOnce("nocam", "Marque em Ajustes → Descanso a tecla \"Visão 1\" da câmera do WoW (Opções → Atalhos → Câmera) para eu pôr a câmera atrás do personagem quando ela entortar.", 900); return; }
            // 3.44: trava — se a tecla da câmera for a mesma de uma magia/ação (ex.: "3" em vez de "NUM3"), não aperta: taca a magia
            var other = new List<string> { cfg.KeyControl, cfg.KeyPetControl, cfg.KeyPet, cfg.KeyEmerg, cfg.KeySit, cfg.InteractKey, cfg.LastTargetKey };
            if (IsAttackKey(cfg.KeyCamera) || other.Any(o => !string.IsNullOrEmpty(o) && string.Equals(o.Trim(), cfg.KeyCamera.Trim(), StringComparison.OrdinalIgnoreCase)))
            { WarnOnce("camclash", "A tecla da câmera (" + cfg.KeyCamera + ") é a mesma de uma magia/ação — não aperto. Em Ajustes → Descanso use a tecla da \"Visão 1\" (ex.: NUM3, do teclado numérico).", 900); return; }
            if ((DateTime.Now - lastCamReset).TotalSeconds < 3) return;
            lastCamReset = DateTime.Now;
            Key(cfg.KeyCamera); Wait(250);
        }

        // 3.44 (pedido de 10/12 00:09): a cada ida para o próximo ponto da rota, põe a câmera na "Visão 1" (tecla de Ajustes → Descanso)
        void CameraLeg()
        {
            if (string.IsNullOrEmpty(cfg.KeyCamera)) return;
            CameraReset();
        }

        void FaceHome() { if (!double.IsNaN(homeFacing)) TurnToFacing(homeFacing, 8); }

        // Vira até a direção do farol ficar a ±tolDeg do alvo (lê, vira, lê de novo). Aprende a velocidade real do giro.
        bool TurnToFacing(double want, double tolDeg)
        {
            for (int i = 0; i < 6; i++)
            {
                MapPos p; double fa;
                if (!Beacon.Read(i == 0 ? CapNow() : Cap(), out p, out fa) || double.IsNaN(fa)) return false;
                double d = want - fa;
                while (d > 180) d -= 360; while (d < -180) d += 360;
                if (Math.Abs(d) <= tolDeg) return true;
                int ms = (int)Math.Round(Math.Abs(d) / cfg.TurnDegPerSec * 1000);
                ms = Math.Max(30, Math.Min(2000, ms));
                Hold(d > 0 ? cfg.TurnLeftKey : cfg.TurnRightKey, ms);   // ângulo do WoW cresce virando para a esquerda
                Wait(60);
                double fb;
                if (Beacon.Read(Cap(), out p, out fb) && !double.IsNaN(fb) && ms >= 120)
                {
                    double turned = Math.Abs(fb - fa); if (turned > 180) turned = 360 - turned;
                    double rate = turned / (ms / 1000.0);
                    if (rate > 60 && rate < 720) cfg.TurnDegPerSec = cfg.TurnDegPerSec * 0.7 + rate * 0.3;   // velocidade real do giro, medida
                }
            }
            return true;
        }

        // Interrupted while walking back: keep what is still missing (as if we had just walked it out).
        void RestoreJournal(List<KeyValuePair<char, int>> path, int upTo, int half)
        {
            // we are facing backwards; turn around again so the remaining path is "outbound" again
            Hold(cfg.TurnRightKey, half);
            for (int i = 0; i <= upTo; i++) journal.Add(path[i]);
        }

        // ---------------- targeting ----------------

        // far = nenhum mob dentro da distância: aceita os que aparecem mais longe (até o bot calcular que anda
        // no máximo FarWalkMaxMs até ele) — pedido de 05/12: "não tem mob em volta, mas tem outros com a barra de vida".
        bool farPull;
        // 2.10: mobs juntos vistos agora (pedido de 08/12: "estudar se não é melhor esperar eles separarem para pegar só um")
        DateTime groupSeenAt = DateTime.MinValue, groupWaitSince = DateTime.MinValue;
        bool GroupWait()
        {
            if (!cfg.GroupAvoid) return false;   // 3.00: chave "Não puxar mob em grupo" desligada
            if ((DateTime.Now - groupSeenAt).TotalSeconds > 2) { groupWaitSince = DateTime.MinValue; return false; }
            if (groupWaitSince == DateTime.MinValue)
            {
                groupWaitSince = DateTime.Now;
                Log("Mobs juntos — não puxo o grupo; espero eles se separarem para pegar um sozinho (até " + cfg.GroupWaitSec + " s)", LogKind.Info);
            }
            if ((DateTime.Now - groupWaitSince).TotalSeconds > cfg.GroupWaitSec)
            {
                if ((DateTime.Now - groupWaitSince).TotalSeconds < cfg.GroupWaitSec + 1) Log("Continuam juntos — deixo esse grupo para lá", LogKind.Info);
                return false;
            }
            Step = "Esperando os mobs se separarem";
            return true;
        }
        DateTime lastLevelSkipLog = DateTime.MinValue, pathBlockedAt = DateTime.MinValue, nearMeLogAt = DateTime.MinValue;
        bool pullNoWalk;   // 3.98 (= teste 3.88): mob escolhido fora da coleira — ataca de onde está, não anda até ele
        double CloseOnlyReach { get { double rr = learn.Reach; return Math.Max(NearMeDist * 1.5, rr > 0 ? rr * 0.95 : 0.30); } }
        const double NearMeDist = 0.16;   // 3.16: "colado em mim" (fração da altura da tela, do centro do personagem até a plaquinha)
        // 3.12: alguma plaquinha (que não é o alvo) mais perto de mim que o alvo e a menos de ~110 px (escala da profundidade)
        // da linha entre o meu personagem e o alvo
        static bool MobInPath(Frame f, List<Nameplate> plates, Nameplate tgt)
        {
            double cx = f.W / 2.0, cy = f.Y(Ref.CharY - Ref.PlateBodyDy);
            double tx = tgt.FullCx, ty = tgt.Cy, vx = tx - cx, vy = ty - cy, len2 = vx * vx + vy * vy;
            if (len2 < 1) return false;
            foreach (var o in plates)
            {
                if (o == tgt || o.Cy <= tgt.Cy) continue;                // atrás do alvo (mais longe) não atrapalha
                double t = ((o.FullCx - cx) * vx + (o.Cy - cy) * vy) / len2;
                if (t <= 0.05 || t >= 0.95) continue;
                double px = cx + t * vx - o.FullCx, py = cy + t * vy - o.Cy;
                double gk = Math.Max(0.6, Math.Min(1.8, o.Cy / (f.H * 0.40)));
                if (Math.Sqrt(px * px + py * py) < f.L(110) * gk) return true;
            }
            return false;
        }
        DateTime leashCheckAt = DateTime.MinValue, leashLogAt = DateTime.MinValue, whyNotLogAt = DateTime.MinValue;
        const double DriftCap = 2.5;   // 4.21: longe assim do caminho/ponto = volta antes de ir atrás de mob (≈ 4× o alcance da barra do WoW)
        Nameplate PickNameplate(Frame f, bool far = false)
        {
            bool farCall = far;   // 3.50: o "por que não puxo" sai na 2ª chamada (a de longe), que é a decisão final
            badSpots.RemoveAll(kv => kv.Value < DateTime.Now);
            bool closeOnly = false; pullNoWalk = false;
            // 1.82: coleira — longe demais do ponto inicial não puxa nada (volta primeiro)
            if (home.HasValue && HasPos)
            {
                if (DateTime.Now >= leashCheckAt) { leashCheckAt = DateTime.Now.AddSeconds(3); ReadPos(1); }
                double hd = LeashDist();   // 2.09: na rota, distância até o caminho entre os pontos
                // 4.21 (pedido de 16/12 23:18, regra FINAL: "se o mob já aparece com a barra de vida, ele está perto o bastante —
                // vamos lá matá-lo, no waypoint ou no caminho; os critérios são os mesmos de vida e mana"): a coleira ("Longe do
                // ponto, no máximo", 0,1) NÃO segura mais a caça — ela só leva de volta ao caminho/ponto quando não tem mob à vista.
                // Única trava de distância que sobra: DriftCap (2,5 do mapa ≈ 4× o alcance da barra do WoW) — se uma corrente de
                // mobs me levar tão longe do caminho, só puxo no alcance da magia até voltar (não sumir para longe da rota).
                if (hd > DriftCap) { closeOnly = true; pullNoWalk = true; if ((DateTime.Now - leashLogAt).TotalSeconds > 20) { leashLogAt = DateTime.Now; Log(string.Format("Estou a {0:0.0} do caminho (muito longe) — só ataco mob no alcance da magia, sem andar, e volto para a rota", hd), LogKind.Warn); } }
                // perto de onde já morreu (guardas/elites): não puxa nem anda para lá
                if (lastPos.HasValue && learn.Danger.Any(d => d.Dist(lastPos.Value) < 1.2 && d.Dist(home.Value) > 0.8))
                {
                    if ((DateTime.Now - leashLogAt).TotalSeconds > 20) { leashLogAt = DateTime.Now; Log("Perto de onde já morri antes — só puxo mob no alcance da magia, sem andar", LogKind.Warn); }
                    closeOnly = true; pullNoWalk = true;
                }
            }
            Nameplate best = null; double bestScore = double.MinValue;
            var plates = Vision.FindNameplates(f);
            // 3.16 (pedido de 08/12: "assertividade, não ser letal"): mob colado em mim = só ele pode ser o alvo.
            // Nunca puxa outro mais longe com um mob do lado (ele entraria na luta).
            var nearMe = plates.Where(o => PlateDist(f, o) < NearMeDist && Vision.PlateLevel(f, o) != Vision.Difficulty.Grey)   // cinza não vem atrás
                .OrderBy(o => PlateDist(f, o)).FirstOrDefault();
            // 3.50 (pedido de 10/12 12:03): plaquinha vermelha na tela e nenhuma escolhida → diz por quê no Ao vivo
            int nFar = 0, nGroup = 0, nPath = 0, nBad = 0, nOther = 0, nWin = 0, nLevel = 0, nNear = 0;
            foreach (var np in plates)
            {
                if (nearMe != null && np != nearMe) { nNear++; continue; }
                // limite de distância (Ajustes → Distância máx.) e o que o bot aprendeu que é longe demais
                double dist = PlateDist(f, np);
                // 3.98 (= teste 3.88; 15/12 19:07: "ele ainda cola no mob para bater nele, geralmente só no waypoint"): fora da
                // coleira (0,1 — passagens estreitas) só valia mob COLADO; agora vale todo mob no ALCANCE da magia (o aprendido
                // na tela) e ele ataca DAQUI, sem andar (pullNoWalk). A coleira continua 0,1.
                if (closeOnly && dist > CloseOnlyReach) { nFar++; continue; }
                // 4.21: sem limite de distância na tela — se a barra aparece, ele está perto o bastante (o WoW só mostra a barra perto)
                // não puxa mob que está junto de outro (grupo): outra plaquinha perto dele na tela.
                // 2.10 (bug de 08/12: "acabei de juntar 3 mobs"): a distância na tela depende da profundidade — mob perto
                // (plaquinha mais baixa) fica mais espalhado na tela; o raio agora cresce com a altura da plaquinha (0,6×–1,8×)
                // e qualquer plaquinha hostil que não seja ele, nesse raio, conta (inclusive mais perto de mim).
                double gk = Math.Max(0.6, Math.Min(1.8, np.Cy / (f.H * 0.40)));
                // 2.12: na vertical o raio é menor — plaquinha bem mais acima/abaixo é mob atrás/na frente, não do lado
                if (plates.Any(o => o != np && Math.Abs(o.FullCx - np.FullCx) < f.L(300) * gk && Math.Abs(o.Cy - np.Cy) < f.L(100) * gk))
                {
                    groupSeenAt = DateTime.Now; nGroup++;
                    continue;
                }
                // 3.12 (morte de 08/12: "foi para o meio de 2 aranhas e puxou mais uma"): outro mob entre mim e o alvo,
                // perto do caminho = vou passar do lado dele e puxar junto → não escolhe esse alvo
                if (MobInPath(f, plates, np))
                {
                    if ((DateTime.Now - pathBlockedAt).TotalSeconds > 20) Log("Tem outro mob no caminho até o alvo — não puxo esse (passaria do lado e puxaria os dois)", LogKind.Info);
                    pathBlockedAt = DateTime.Now; nPath++; continue;
                }
                if (badSpots.Any(kv => Math.Abs(kv.Key.X - np.FullCx) < f.L(40) && Math.Abs(kv.Key.Y - np.Cy) < f.L(25))) { nBad++; continue; }
                // vida já caindo sem ter sido a gente = outro jogador está matando: não rouba
                if (!RecentlyOurs && (np.X1 - np.X0 + 1) < f.L(Ref.NpWidth) * 0.97) { nOther++; continue; }
                var av = Avoid; av.Inflate(f.L(70), f.L(20));
                if (av.Contains(Scr(f, np.FullCx, np.Cy))) { nWin++; continue; }   // under (or next to) the Nvs Hunting window
                // cor do nível (Ajustes → Mobs): laranja/vermelho = forte demais; cinza = não dá EXP
                if (cfg.MobLevels < 3)
                {
                    var lv = Vision.PlateLevel(f, np);
                    // 1.82: nível que não deu para ler (caveira "??" de guarda/elite) também é forte demais
                    bool strong = lv == Vision.Difficulty.Red || lv == Vision.Difficulty.Unknown || (lv == Vision.Difficulty.Orange && cfg.MobLevels < 2);
                    if (strong || lv == Vision.Difficulty.Grey)
                    {
                        if ((DateTime.Now - lastLevelSkipLog).TotalSeconds > 30)
                        {
                            lastLevelSkipLog = DateTime.Now;
                            Log(strong ? "Pulei um mob forte (nível " + (lv == Vision.Difficulty.Red ? "vermelho" : lv == Vision.Difficulty.Unknown ? "?? / caveira" : "laranja") + ")"
                                       : "Pulei um mob cinza (fraco demais, não dá EXP)", LogKind.Info);
                        }
                        nLevel++; continue;
                    }
                }
                double score = np.Cy - 0.15 * Math.Abs(np.FullCx - f.W / 2);
                if (score > bestScore) { bestScore = score; best = np; }
            }
            if (best == null && nearMe != null && (DateTime.Now - nearMeLogAt).TotalSeconds > 20)
            {
                nearMeLogAt = DateTime.Now;
                Log("Tem um mob colado em mim que não dá para puxar (grupo, forte ou de outro jogador) — não puxo outro enquanto ele estiver aqui", LogKind.Info);
            }
            if (best == null && plates.Count > 0 && farCall && (DateTime.Now - whyNotLogAt).TotalSeconds > 20)
            {
                var why = new List<string>();
                if (nFar > 0) why.Add(nFar + " fora do alcance (estou longe da rota ou perto de onde morri — volto antes)");
                if (nGroup > 0) why.Add(nGroup + " em grupo");
                if (nPath > 0) why.Add(nPath + " com outro mob no caminho");
                if (nBad > 0) why.Add(nBad + " que já larguei");
                if (nOther > 0) why.Add(nOther + " de outro jogador (vida caindo)");
                if (nLevel > 0) why.Add(nLevel + " forte/cinza");
                if (nWin > 0) why.Add(nWin + " embaixo da janela do bot");
                if (nNear > 0) why.Add(nNear + " porque tem um mob colado em mim");
                if (why.Count > 0)
                {
                    whyNotLogAt = DateTime.Now;
                    Log("Vejo " + plates.Count + " mob(s) com barra vermelha e não puxo: " + string.Join(", ", why.ToArray()), LogKind.Info);
                }
            }
            return best;
        }

        // Ângulo até o mob pela posição na tela RELATIVA AO PERSONAGEM (centro, ~55% da altura), não só pelo
        // lado: mob perto e de lado está a 40-60°, mesmo com a plaquinha pouco deslocada (print de 05/12:
        // o bot virava ~9° e o WoW continuava "O alvo precisa estar à sua frente").
        int TurnMsFor(Frame f, int screenDx, int screenY = -1)
        {
            double deg;
            if (screenY >= 0)
            {
                double up = f.H * 0.55 - screenY;                 // quanto a plaquinha está acima do personagem
                deg = Math.Atan2(screenDx, Math.Max(f.H * 0.06, up) * 1.3) * 180 / Math.PI;
            }
            else deg = screenDx / (f.W / 2.0) * 45.0;           // ~90° horizontal field of view
            int ms = (int)Math.Min(1000, Math.Max(40, Math.Abs(deg) / cfg.TurnDegPerSec * 1000));
            return screenDx > 0 ? ms : -ms;
        }

        void Turn(Frame f, int screenDx, int screenY = -1) { TurnMs(TurnMsFor(f, screenDx, screenY)); }

        bool OutOfRange(Frame f)
        {
            int slot = OpenerSlot();
            if (slot < 0 || double.IsNaN(rangeBase) || rangeBase < 0.05) return false;
            int rx = Ref.MainRowX + slot * Ref.SlotPitch;
            if (Vision.IconColorRatio(f, rx, Ref.MainRowY) < rangeBase * cfg.RangeTintDrop) return true;
            // hotkey number in the top-right corner of the button turns red out of range
            int cx = f.X(rx, Anchor.Center), cy = f.Y(Ref.MainRowY), red = 0;
            double k = Ref.IconSize / 30.0;
            for (int y = cy - f.L(14 * k); y < cy - f.L(4 * k); y++)
                for (int x = cx + f.L(3 * k); x < cx + f.L(14 * k); x++)
                {
                    int c = f.Get(x, y);
                    if (Frame.R(c) > 170 && Frame.G(c) < 70 && Frame.B(c) < 70) red++;
                }
            return red >= f.L(5);
        }

        // Distância na tela entre o personagem (centro, um pouco abaixo do meio) e a plaquinha, em alturas de tela.
        // É uma aproximação: mob mais longe fica mais perto do horizonte / da borda.
        static double PlateDist(Frame f, Nameplate np)
        {
            double dx = np.FullCx - f.W / 2.0, dy = np.Cy - f.H * 0.55;
            return Math.Sqrt(dx * dx + dy * dy) / f.H;
        }
        static readonly double[] HuntRadius = { 0, 0.25, 0.40, 0.60 };
        readonly List<double> tooFar = new List<double>();   // distâncias em que já desistiu por "longe demais"
        double pullDist = -1;

        double HuntLimit()
        {
            double lim = HuntRadius[cfg.HuntRange];
            if (tooFar.Count >= 2) { var t = tooFar.OrderBy(v => v).ToList(); lim = Math.Min(lim, Math.Max(0.15, t[t.Count / 2] * 0.95)); }
            return lim;
        }

        // ---------------- olhar em volta (Q/E) ----------------
        // Caçando e com vida/mana/pet prontos, mas nenhum mob na frente: gira 90° por vez com E (dá a volta inteira
        // e para no rumo de antes). Sem girar o tempo todo: só depois de 6 s sem mob à frente e no máximo
        // 1 volta a cada 25 s — pedido de 04/12.
        DateTime noMobSince = DateTime.MinValue, nextLook = DateTime.MinValue;
        int emptyLooks;

        bool LookAround()
        {
            if (noMobSince == DateTime.MinValue) noMobSince = DateTime.Now;
            if ((DateTime.Now - noMobSince).TotalSeconds < 6 || DateTime.Now < nextLook) return false;
            int quarter = (int)Math.Round(90 / cfg.TurnDegPerSec * 1000);
            Log("Nenhum mob na frente — olhando em volta (E)", LogKind.Action);
            for (int i = 1; i <= 4; i++)
            {
                Step = "Olhando em volta (" + (i * 90) + "°)";
                TurnMs(quarter);
                if (i == 4) break;                       // voltou ao rumo inicial
                Wait(900);                               // as plaquinhas aparecem depois de virar
                var f = Cap();
                if (MeAttacked || PetAttacked || SilentCombat || DamagedPlate(f) != null) { nextLook = DateTime.Now.AddSeconds(25); return true; }
                var np = PickNameplate(f);
                if (np == null) np = PickNameplate(f, true);
                bool far = np != null && PlateDist(f, np) > HuntRadius[2];   // 4.21
                if (np != null)
                {
                    Log(far ? "Achei mob longe olhando em volta — vou até ele" : "Achei mob olhando em volta", LogKind.Good);
                    emptyLooks = 0; noMobSince = DateTime.MinValue; nextLook = DateTime.Now.AddSeconds(25);
                    Engage(f, np, far);
                    return true;
                }
            }
            emptyLooks++;
            nextLook = DateTime.Now.AddSeconds(25);     // sempre de 25 em 25 s (pedido de 04/12)
            noMobSince = DateTime.MinValue;
            // a volta completa não precisa ser desfeita ao voltar para o ponto
            if (journal.Count >= 4) journal.RemoveRange(journal.Count - 4, 4);
            Log("Nada em volta — olho de novo em 25 s", LogKind.Info);
            return true;
        }

        // ---------------- rota (waypoints) — 1.98 ----------------
        // Pedido de 07/12: "ande até o local X que marquei e volte; se eu marcar bate e volta, faz os waypoints na ida e volta
        // ao contrário; se não marcar nada, termina o último waypoint e vai para o início". O início é onde o bot começou
        // (ponto 0); os pontos marcados com F12 vêm depois. Em cada ponto ele caça em volta (o ponto vira o "ponto inicial":
        // raio, coleira e volta depois da luta valem para ele); depois de N voltas olhando em volta sem achar mob, vai para o próximo.
        readonly List<MapPos> routePts = new List<MapPos>();
        int wpIdx, wpDir = 1;
        bool RouteActive { get { return cfg.RouteOn && routePts.Count >= 1 && !cfg.OnlyDefend && HasPos; } }
        // 4.48: na rota o destino da volta (home) é o ponto da rota, não o ponto inicial — os textos da volta dizem qual ("ponto 3")
        bool HomeIsRoutePoint { get { return RouteActive && wpIdx >= 0 && wpIdx < routePts.Count; } }
        string HomeName() { return HomeIsRoutePoint ? "ponto " + (wpIdx + 1) : "ponto inicial"; }
        DateTime wpArrivedAt = DateTime.MinValue;
        DateTime nextArriveCheck = DateTime.MinValue;   // 4.21
        bool routeWalking;   // andando de um ponto da rota para outro
        // 2.15: pedido de 08/12 "se ele só tiver passado próximo do waypoint já está bom": raio de chegada da rota
        // (cfg.RouteReach, padrão 0,6 no mapa; nunca menor que a tolerância do ponto inicial)
        // 3.49: nunca maior que a coleira ("Longe do ponto, no máximo", que agora vai até 0,4 — pedido de 10/12 12:01): com a
        // coleira 0,4 e o "chegou" 0,6 ele ficava entre os dois — longe demais para puxar e perto demais para voltar ao ponto
        // 3.55: pedido de 10/12 "longe do ponto, no máximo 0,1". Na rota vale o número dele (a coleira é medida até a linha
        // entre os pontos e no ponto ele segue para o próximo em 1,5 s, então não trava). Sem rota (ponto fixo) a coleira nunca
        // fica menor que a precisão da volta ao ponto (farol 0,08 / mapa 0,15) + 0,05 e ele volta assim que passar dela —
        // senão ficava parado entre "longe demais para puxar" e "perto demais para voltar". De 0,4 para cima nada muda.
        double LeashLimit { get { return RouteActive ? cfg.MaxRoam : Math.Max(cfg.MaxRoam, (Beacon.Active ? 0.08 : cfg.HomeTolerance) + 0.05); } }
        double RouteReach { get { return Math.Max(cfg.HomeTolerance + 0.15, Math.Min(cfg.RouteReach, cfg.MaxRoam * 0.9)); } }
        MapPos? legFrom;     // 2.09: de onde saiu o trecho atual da rota (ponto anterior ou onde apertou Iniciar)

        // 2.09: pedido de 08/12 "enquanto vai para o waypoint, vê um mob que dá para atacar, mata, depois continua".
        // O limite de distância (Distância máx. do ponto) era medido até o ponto de DESTINO: no meio do caminho ele ficava
        // "longe demais" e não puxava nada. Na rota, mede até o trecho (linha entre o ponto anterior e o próximo).
        double LeashDist()
        {
            double hd = Snap.HomeDist;
            if (!RouteActive || !legFrom.HasValue || !home.HasValue || !lastPos.HasValue) return hd;
            var p = lastPos.Value; var a = legFrom.Value; var b = home.Value;
            double vx = b.X - a.X, vy = b.Y - a.Y, len2 = vx * vx + vy * vy;
            double t = len2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2));
            double dx = p.X - (a.X + t * vx), dy = p.Y - (a.Y + t * vy);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // 2.03: pedido de 07/12 "na ida para o ponto ele também pode verificar se aparece algum mob": andando entre os pontos,
        // um mob escolhível perto (mesmas regras de sempre: nível, ninguém batendo nele, raio) faz parar e caçar.
        // Depois da luta ele continua até o ponto (o ponto de destino já é o "home").
        DateTime nextWayCheck = DateTime.MinValue;
        bool MobOnTheWay()
        {
            if (!routeWalking || DateTime.Now < nextWayCheck) return false;
            nextWayCheck = DateTime.Now.AddMilliseconds(500);
            var f = CapNow();
            if (FightNearby(f)) { Log("Briga por perto (mob machucado / em combate) — paro de andar e luto", LogKind.Warn); return true; }
            if (!cfg.RouteHuntOnWay) return false;
            var np = PickNameplate(f);
            if (np == null) return false;
            // 4.21: critérios de sempre (vida e mana para caçar) — sem eles continua andando para o ponto
            if (!FitToPullQuiet(f)) return false;
            Log("Mob com barra de vida no caminho para " + WpName(wpIdx) + " — paro e vou matar ele (depois continuo até o ponto)", LogKind.Good);
            return true;
        }
        // 4.21: vida ≥ "Só caça com vida acima de" (ou o que o tipo de mob pede) e mana ≥ "Só caça com mana acima de", sem
        // efeito colateral (não começa descanso nem aperta tecla) — para decidir parar a caminhada
        bool FitToPullQuiet(Frame f)
        {
            double hp = Vision.PlayerHp(f), mana = Vision.PlayerMana(f);
            if (hp >= 0 && hp < LifeGoal) return false;
            if (ManaFloor > 0 && mana >= 0 && mana < ManaFloor) return false;
            return true;
        }

        // Longe do ponto atual da rota (a caminhada foi interrompida por mob ou ataque)?
        bool AwayFromWaypoint()
        {
            if (!home.HasValue) return false;
            MapPos p; double fa; MapPos? cur = null;
            var f = Cap();
            if (Beacon.Read(f, out p, out fa)) cur = p; else cur = GameText.ReadCoords(f);
            return cur.HasValue && cur.Value.Dist(home.Value) > RouteReach;
        }

        // 2.04: bug de 07/12 "está seguindo para o próximo waypoint sem vida": antes de andar na rota confere vida, mana e pet
        // direto (independe do "Descansar antes de puxar" e da autoconferência do descanso). Espera no máximo 3 min.
        DateTime travelWaitSince = DateTime.MinValue;
        bool FitToTravel(Frame f)
        {
            double hp = Vision.PlayerHp(f), mana = Vision.PlayerMana(f), pet = Vision.PetHp(f);
            var cur = new[] { hp, mana, pet };
            var goal = new[] { cfg.RestHpPct / 100.0, ManaFloor > 0 ? ManaFloor : Math.Min(0.92, Need(1)), Math.Min(0.92, Need(2)) };   // 3.39: mana mínima marcada = até ela
            var low = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                bool underFloor = i == 1 && cur[i] >= 0 && cur[i] < ManaFloor;   // 3.32: o piso de mana do usuário nunca é ignorado
                if (cur[i] < 0 || (DateTime.Now < barIgnoreUntil[i] && !underFloor) || cur[i] >= goal[i]) { travelRise[i].Reset(cur[i]); continue; }
                travelRise[i].See(cur[i]);
                // 3.23: mesma autoconferência do descanso — mana/pet parados por 45 s = leitura errada: ignora só ela
                // (a vida nunca é ignorada: não anda pela rota com a vida baixa)
                if (i > 0 && !underFloor && travelWaitSince != DateTime.MinValue && travelRise[i].StillSec > 45)
                {
                    barIgnoreUntil[i] = DateTime.Now.AddMinutes(5); travelRise[i].Reset(cur[i]);
                    Log("Autoconferência: a " + ResName[i] + " ficou em " + (int)(cur[i] * 100) + "% por 45 s sem subir — ignoro essa leitura por 5 min", LogKind.Warn);
                    continue;
                }
                low.Add((i == 0 ? "vida " : i == 1 ? "mana " : "pet ") + (int)(cur[i] * 100) + "%");
            }
            if (low.Count == 0) { travelWaitSince = DateTime.MinValue; return true; }
            if (travelWaitSince == DateTime.MinValue)
            {
                travelWaitSince = DateTime.Now;
                for (int i = 0; i < 3; i++) travelRise[i].Reset(cur[i]);
                Log("Rota: " + string.Join(", ", low.ToArray()) + " — descanso aqui antes de andar", LogKind.Info);
                if (!string.IsNullOrEmpty(cfg.RestKey) && mana >= 0 && mana < 0.7 && DateTime.Now > restKeyAt) { restKeyAt = DateTime.Now.AddSeconds(30); Key(cfg.RestKey); }
            }
            // 3.23: era 3 min (saía com a vida ainda subindo); agora só desiste com 10 min — e nunca com a vida baixa
            if ((DateTime.Now - travelWaitSince).TotalMinutes > 10)
            {
                if (hp >= 0 && hp < goal[0] && DateTime.Now >= barIgnoreUntil[0]) WarnOnce("hp10r", "Descansando há 10 min antes de andar e a vida ainda não chegou — não ando pela rota com a vida baixa; confira o WoW.", 300);
                else if (mana >= 0 && mana < ManaFloor) WarnOnce("mana10r", "Descansando há 10 min antes de andar e a mana ainda está abaixo dos " + cfg.RestManaPct + "% que você marcou — não ando; confira o WoW.", 300);
                else { Log("Descansei 10 min e não encheu — sigo a rota assim mesmo", LogKind.Warn); travelWaitSince = DateTime.MinValue; return true; }
            }
            Step = "Descansando antes de andar: " + string.Join(" · ", low.ToArray());
            SitIfResting();
            return false;
        }

        // 2.08: de onde vem a posição agora (aba Rota mostra ao vivo) — o farol nunca foi visto no jogo do usuário
        public volatile string PosStatus = "";
        DateTime nextPosStatus = DateTime.MinValue;
        void UpdatePosStatus(Frame f)
        {
            MapPos p; double fa;
            if (Beacon.Read(f, out p, out fa)) { PosStatus = "✔ Farol do addon: " + p; return; }
            var c = GameText.ReadCoords(f);
            if (c.HasValue) { PosStatus = "✔ Minimapa: " + c.Value + " (sem o farol do addon)"; return; }
            PosStatus = Beacon.ColorsOff ? "✖ Farol com cores erradas (Gamma/Brilho do WoW)" : "✖ Sem posição: farol do addon não aparece e não li o minimapa";
        }

        // 2.06: lê a posição com até 4 tentativas (a leitura do minimapa às vezes falha num quadro só)
        MapPos? PosNow()
        {
            for (int i = 0; i < 4; i++)
            {
                MapPos p; double fa; var f = CapNow();
                if (Beacon.Read(f, out p, out fa)) { PosStatus = "✔ Farol do addon: " + p; return p; }
                var c = GameText.ReadCoords(f);
                if (c.HasValue) { PosStatus = "✔ Minimapa: " + c.Value + " (sem o farol do addon)"; return c; }
                if (i == 3) UpdatePosStatus(f);
                Wait(250);
            }
            return null;
        }

        int routeStuck; bool walkStuck;   // walkStuck (4.30): a última volta parou PRESA num obstáculo
        // Mob machucado na parte de baixo da tela (perto de mim), sem olhar se foi "a gente": andando pela rota, o pet briga
        // com o que vem atrás e a minha vida nem sempre cai antes.
        Nameplate NearDamagedPlate(Frame f)
        {
            int full = f.L(Ref.NpWidth);
            var av = Avoid; av.Inflate(f.L(70), f.L(20));
            return Vision.FindNameplates(f).FirstOrDefault(n =>
                n.Cy > f.H * 0.30 && (n.X1 - n.X0 + 1) < full * 0.85 && !av.Contains(Scr(f, n.FullCx, n.Cy))
                && !badSpots.Any(kv => kv.Value > DateTime.Now && Math.Abs(kv.Key.X - n.FullCx) < f.L(60) && Math.Abs(kv.Key.Y - n.Cy) < f.L(40)));
        }

        // 4.65 (Regras 67 e 68): o mob da briga em que eu ainda não entrei: já perdendo vida e perto de mim (o pet luta do meu lado; no vídeo de 17/12 a
        // plaquinha estava a 0,12, 0,17 e 0,18 da tela), ou de vida cheia e colado em mim. Fora disso não clica: pode não ter nada com a gente.
        Nameplate SilentFoe(Frame f)
        {
            int full = f.L(Ref.NpWidth);
            var av = Avoid; av.Inflate(f.L(70), f.L(20));
            var plates = Vision.FindNameplates(f).Where(n => n.Cy > f.H * 0.22 && !av.Contains(Scr(f, n.FullCx, n.Cy))
                && !badSpots.Any(kv => kv.Value > DateTime.Now && Math.Abs(kv.Key.X - n.FullCx) < f.L(60) && Math.Abs(kv.Key.Y - n.Cy) < f.L(40)))
                .OrderBy(n => PlateDist(f, n)).ToList();
            return plates.FirstOrDefault(n => n.X1 - n.X0 + 1 < full * 0.97 && PlateDist(f, n) < 0.25) ?? plates.FirstOrDefault(n => PlateDist(f, n) < NearMeDist);
        }

        DateTime combatOnlySince = DateTime.MinValue;
        bool FightNearby(Frame f)
        {
            // 3.23: mob machucado perto só conta se é "nosso" (mexemos nele há pouco) ou se eu/o pet estamos apanhando — antes
            // qualquer mob machucado de outro jogador fazia o bot largar a rota e ir bater nele (sem descansar)
            if (MeAttacked || PetAttacked || (RecentlyOurs && NearDamagedPlate(f) != null)) { combatOnlySince = DateTime.MinValue; return true; }
            if (!SilentCombat) { combatOnlySince = DateTime.MinValue; return false; }
            // só a marca de combate, sem ninguém batendo nem mob machucado: procura o mob colado em mim (EngageNearby) e não anda nem puxa outro enquanto
            // ela não some (no máximo 15 s — leitura errada não trava a caçada)
            if (combatOnlySince == DateTime.MinValue) combatOnlySince = DateTime.Now;
            return (DateTime.Now - combatOnlySince).TotalSeconds < 15;
        }

        DateTime nextTabNearby = DateTime.MinValue;
        void EngageNearby(Frame f)
        {
            Step = "Briga por perto — pegando o mob";
            bool silent = !MeAttacked && !PetAttacked && SilentCombat;
            var hurt = silent ? SilentFoe(f) : (RecentlyOurs || MeAttacked || PetAttacked) ? NearDamagedPlate(f) : null;   // 3.23: não rouba mob de outro jogador
            if (hurt != null)
            {
                ClickAt(Scr(f, hurt.FullCx, hurt.Cy), false);
                ParkMouse(f);
                for (int w = 0; w < 4; w++)
                {
                    Wait(200);
                    if (!HostileAlive(Cap())) continue;
                    Log(silent ? "Em combate sem eu ter atacado ninguém — este mob está no pet ou vindo em mim" : "Mob machucado perto de mim — atacando antes de seguir a rota", LogKind.Action);
                    AttackCurrent(); return;
                }
                badSpots.Add(new KeyValuePair<Point, DateTime>(new Point(hurt.FullCx, hurt.Cy), DateTime.Now.AddSeconds(5)));
            }
            if ((MeAttacked || PetAttacked) && DateTime.Now >= nextTabNearby)
            {
                nextTabNearby = DateTime.Now.AddSeconds(3);
                AcquireAttacker();
                return;
            }
            Step = "Em combate — espero acabar antes de andar";
            Wait(400);
        }

        void WalkToWaypoint()
        {
            var a = PosNow();
            bool r;
            routeWalking = true;
            walkStuck = false;
            try { r = HomeByCoords(true); } finally { routeWalking = false; }
            wpArrivedAt = DateTime.Now;
            // 2.05: diagnóstico (bug de 07/12: "Indo para o ponto 3" e ficou parado) — diz no Ao vivo quando não andou
            var b = PosNow();
            if (!home.HasValue) return;
            if (!a.HasValue || !b.HasValue) { Log("Rota: não consegui ler minha posição (farol/minimapa) — não sei andar até " + WpName(wpIdx), LogKind.Warn); return; }
            double moved = a.Value.Dist(b.Value), left = b.Value.Dist(home.Value);
            if (left <= RouteReach) { routeStuck = 0; Log("Cheguei no ponto " + (wpIdx + 1), LogKind.Good); return; }
            // 4.21 (pedido de 16/12 23:18: "parou durante a ida para matar? vai de novo para o waypoint que estava indo e conclui
            // a etapa"): parou no meio do trecho = ainda não chegou. O "tempo máximo no ponto" só começa quando chegar — antes,
            // luta longa no meio do caminho fazia pular para o PRÓXIMO ponto sem concluir este.
            wpArrivedAt = DateTime.MinValue;
            // 4.30: com o farol a volta devolve "andei" mesmo quando parou presa — o "3 tentativas" nunca contava
            if (walkStuck || (moved < 0.1 && !r))
            {
                routeStuck++;
                Log(string.Format("Rota: não consegui chegar (estou em {0}, {1} fica a {2:0.0}; farol {3})", b.Value, WpName(wpIdx), left, Beacon.Active ? "ativo" : "desligado"), LogKind.Warn);
                if (routeStuck >= 3) { Log("Rota: 3 tentativas sem chegar — pulo para o próximo ponto", LogKind.Warn); routeStuck = 0; NextWaypointNoWalk(); }
            }
        }

        void NextWaypointNoWalk()
        {
            int n = routePts.Count; if (n < 2) return;
            int next = cfg.RouteBackForth ? Math.Max(0, Math.Min(n - 1, wpIdx + wpDir)) : (wpIdx + 1) % n;
            if (cfg.RouteBackForth && (wpIdx + wpDir >= n || wpIdx + wpDir < 0)) { wpDir = -wpDir; next = wpIdx + wpDir; }
            legFrom = routePts[wpIdx];
            wpIdx = next; home = routePts[next]; homeFacing = double.NaN; journal.Clear();
        }
        public int RoutePoint { get { return state != RunState.Stopped && RouteActive && !routeReload ? wpIdx : -1; } }   // 2.02: ponto atual (aba Rota)

        public static string RouteText(List<MapPos> l)
        {
            return string.Join(";", l.Select(q => q.X.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "," + q.Y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        }

        public static List<MapPos> ParseRoute(string s)
        {
            var l = new List<MapPos>();
            foreach (var part in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var xy = part.Split(','); double x, y;
                if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                    && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                    l.Add(new MapPos(x, y));
            }
            return l;
        }

        // F12 dentro do WoW: marca onde o personagem está como o próximo ponto da rota.
        public string MarkWaypoint()
        {
            var h = Wow.ForegroundWow();
            if (h == IntPtr.Zero) return "!Aperte F12 com o WoW na frente (dentro do jogo) para marcar o ponto.";
            var f = Wow.Capture(h);
            if (f == null) return "!Não consegui ver a tela do WoW.";
            MapPos p; double fa;
            MapPos? pos = null;
            if (Beacon.Read(f, out p, out fa)) pos = p;
            else pos = GameText.ReadCoords(f);
            if (!pos.HasValue) return "!Não consegui ler onde você está (addon NvsBeacon ou as coordenadas do minimapa).";
            var l = ParseRoute(cfg.Route);
            if (l.Count > 0 && l[l.Count - 1].Dist(pos.Value) < 0.3) return "!Esse ponto é quase igual ao último marcado — ande mais um pouco.";
            l.Add(pos.Value);
            cfg.Route = RouteText(l);
            cfg.SyncNamedRoute();
            ReloadRoute();
            return "Ponto " + l.Count + (string.IsNullOrEmpty(cfg.RouteName) ? "" : " da rota \"" + cfg.RouteName + "\"") + " marcado: " + pos.Value + " (salvo)";
        }

        void StartRoute()
        {
            routePts.Clear(); wpIdx = 0; wpDir = 1;
            if (!cfg.RouteOn) return;
            var pts = ParseRoute(cfg.Route);
            if (pts.Count == 0) { Log("Rota ligada mas sem pontos — marque com F12 dentro do WoW (fico caçando aqui)", LogKind.Warn); return; }
            if (!home.HasValue) { Log("Rota: não sei onde estou (sem farol nem coordenadas) — rota desligada nesta caçada", LogKind.Warn); return; }
            if (cfg.OnlyDefend) { Log("Rota: no modo \"Só se defender\" eu não ando pela rota", LogKind.Info); return; }
            // 2.01: a rota começa num ponto marcado (não onde apertou Iniciar) — 2.16: o mais perto
            routePts.AddRange(pts);
            Log(string.Format((string.IsNullOrEmpty(cfg.RouteName) ? "Rota" : "Rota \"" + cfg.RouteName + "\"") + ": {0} ponto(s), {1} — caço em cada ponto; sem mob à vista, vou direto para o próximo", pts.Count,
                pts.Count == 1 ? "fico no ponto 1" : cfg.RouteBackForth ? "bate e volta (volta pelos mesmos pontos ao contrário)" : "no último volto direto para o ponto 1"), LogKind.Good);
            // 2.16: pedido de 08/12 "ao iniciar, ler o waypoint mais próximo de onde estou e começar por ele"
            int near = 0;
            for (int i = 1; i < routePts.Count; i++) if (routePts[i].Dist(home.Value) < routePts[near].Dist(home.Value)) near = i;
            if (cfg.RouteBackForth && near == routePts.Count - 1 && routePts.Count >= 2) wpDir = -1;   // no último: a volta começa ao contrário
            legFrom = home;   // 1º trecho: de onde apertou Iniciar até o ponto mais perto
            wpIdx = near; home = routePts[near]; homeFacing = double.NaN; journal.Clear();
            var s0 = Snap; s0.Home = home.Value.ToString();
            Step = "Indo para o ponto " + (near + 1);
            Log(string.Format("Ponto mais perto de mim: {0} de {1} — começo por ele ({2})", near + 1, routePts.Count, home.Value), LogKind.Action);
            // 3.23: com vida/mana/pet baixos (ex.: Iniciar logo depois de morrer) descansa antes; a coleira leva ao ponto depois
            if (!FitToTravel(Cap())) { wpArrivedAt = DateTime.MinValue; return; }   // 4.21: ainda não chegou (descansa e depois vai)
            CameraLeg();
            WalkToWaypoint();
        }

        string WpName(int i) { return "o ponto " + (i + 1); }

        // 3.19: pedido de 08/12 ("quando muda de script salvo, ele tem algum bug"): trocar de rota (◀ ▶), excluir,
        // F12/apagar/limpar/mover ponto ou ligar a rota com o bot rodando não valia — ele seguia os pontos antigos
        // (e o mapa/barra mostravam "ponto 5 de 3"). Agora a tela avisa e o bot recarrega fora de luta.
        volatile bool routeReload;
        public void ReloadRoute() { if (state != RunState.Stopped) routeReload = true; }

        void NextWaypoint()
        {
            int n = routePts.Count;
            if (n < 2) return;
            int next;
            if (cfg.RouteBackForth)
            {
                next = wpIdx + wpDir;
                if (next >= n) { wpDir = -1; next = n - 2; }
                else if (next < 0) { wpDir = 1; next = 1; }
            }
            else next = (wpIdx + 1) % n;
            legFrom = routePts[wpIdx];
            wpIdx = next; emptyLooks = 0;
            home = routePts[next]; homeFacing = double.NaN; journal.Clear();
            var s = Snap; s.Home = home.Value.ToString();
            Step = "Indo para " + WpName(next);
            Log(string.Format("Indo para {0} ({1})", WpName(next), home.Value), LogKind.Action);
            CameraLeg();
            WalkToWaypoint();   // mob ou ataque no caminho: luta e depois continua até o ponto
        }

        DateTime engageAt = DateTime.MinValue;   // 3.14: para medir o tempo de reação (mob escolhido → 1º ataque)
        void Engage(Frame f, Nameplate np, bool far = false)
        {
            engageAt = DateTime.Now;
            if (far)
            {
                int need = learn.WalkMsFor(PlateDist(f, np));
                Log(need > 0 ? string.Format("Nenhum mob perto — indo até um mais longe (~{0:0} s andando, depois volto)", need / 1000.0)
                             : "Nenhum mob perto — indo até um mais longe (depois volto)", LogKind.Action);
            }
            pullDist = PlateDist(f, np);
            Step = "Selecionando mob";
            var p = Scr(f, np.FullCx, np.Cy);
            double thBeforeClick = Vision.TargetHp(f);
            ClickAt(p, false);
            ParkMouse(f);   // tira o mouse de cima dos mobs
            // 3.73 (pedido de 12/12 16:06: "ele pega o target mas não tenta nem bater — esqueceu que é ranged"; caçada 3.71:
            // 153× "Cliquei no mob mas ele não virou alvo"): esperava só 250 ms e lia o quadro uma vez. Agora até 1 s; e se
            // a faixa do nome na neblina já ficou mais fácil de reconhecer na 3.72; se falhar, o log mostra quadro/barra e salva print.
            bool okT = false;
            for (int w = 0; w < 5 && !okT; w++)
            {
                Wait(200);
                f = Cap();
                okT = HostileAlive(f) || AcceptClickedTarget(f, thBeforeClick, np);
            }
            if (!okT)
            {
                badSpots.Add(new KeyValuePair<Point, DateTime>(new Point(np.FullCx, np.Cy), DateTime.Now.AddSeconds(4)));
                double th = Vision.TargetHp(f);
                Log(string.Format("Cliquei no mob mas ele não virou alvo (quadro do alvo: {0}, barra: {1}) — tentando outro",
                    Vision.TargetFramePresent(f) ? "sim" : "não", th < 0 ? "?" : ((int)(th * 100)) + "%"), LogKind.Warn);
                Shot("clique_sem_alvo");
                DropWrongTarget();
                return;
            }
            if (Vision.TargetHp(f) < 0.97 && !RecentlyOurs)
            {
                badSpots.Add(new KeyValuePair<Point, DateTime>(new Point(np.FullCx, np.Cy), DateTime.Now.AddSeconds(60)));
                Log("Esse mob já está apanhando de outro jogador — deixo para ele", LogKind.Info);
                ClearTarget();
                return;
            }
            Log("Mob selecionado", LogKind.Action);
            farPull = far;
            try { Attack(new Point(np.FullCx, np.Cy), false); } finally { farPull = false; }
        }


        // O alvo selecionado está brigando com a gente? (vida caindo só conta se fomos nós — senão é outro jogador matando;
        // "Só se defender" com o alvo de vida cheia: só se a minha vida caiu de verdade ou o pet apanha)
        bool TargetIsOurs(Frame f)
        {
            if (!HostileAlive(f)) return false;
            bool fullHp = Vision.TargetHp(f) >= 0.995;
            return (!fullHp && RecentlyOurs) || CombatNotMine(0.15) || (cfg.OnlyDefend && fullHp ? MeHitForSure || PetAttacked : MeAttacked || PetAttacked);
        }
        // Mob selecionado fora de uma luta: bate nele se está brigando com a gente, senão solta.
        // 4.58 (Regra 53; em 243 das 245 vezes que o bot disse "Já tenho um mob selecionado", de 14 a 21/12, o alvo sumiu 0,1 s depois): o WoW seleciona
        // sozinho quem me bate, um instante antes de a queda da minha vida ser confirmada (são 2 leituras seguidas). O bot soltava esse mob com ESC e
        // meio segundo depois clicava nele de novo. Agora olha mais 3 vezes (0,3 s) antes de soltar.
        bool FightSelected(ref Frame f)
        {
            for (int i = 0; i < 3 && HostileAlive(f) && !TargetIsOurs(f); i++) { Wait(100); f = Cap(); }
            if (TargetIsOurs(f)) { AttackCurrent(); return true; }
            if (HostileAlive(f)) ClearTarget();
            return false;
        }

        DateTime targetDroppedAt = DateTime.MinValue;
        // ESC only when a target exists: with nothing selected ESC would open the game menu.
        void ClearTarget()
        {
            var f = Cap();
            // 3.42: "quadro do alvo" só vale com a barra (verde ou a vazia escura do alvo morto) — o capim do Planalto Arathi
            // passava na faixa do nome e o ESC sem alvo abria o Menu do jogo
            if (Vision.TargetHp(f) > 0 || Vision.TargetFrameReal(f) || Vision.TargetCorpseFrame(f)) { Key("ESC"); targetDroppedAt = DateTime.Now; }
        }

        // 3.81 (pedido de 12/12 17:41 "a leitura de pegar target tá muito fraca"; print 17:39:38: mob selecionado, barra 92%, mas na
        // NEVE a faixa do nome do quadro do alvo sai cinza e TargetFramePresent dava "não"): quando o próprio bot selecionou um
        // mob hostil (clique numa plaquinha vermelha), ele fica "travado" como hostil enquanto a barra do alvo existir.
        static bool targetLatch;
        static bool HostileAlive(Frame f)
        {
            double th = Vision.TargetHp(f);
            if (th <= 0) { targetLatch = false; return false; }
            if (Vision.TargetFriendly(f)) { targetLatch = false; return false; }   // 3.86: pet/amigo nunca é hostil
            return Vision.TargetFramePresent(f) || targetLatch;
        }
        // depois de clicar numa plaquinha vermelha: alvo novo com barra = o mob que eu cliquei
        bool AcceptClickedTarget(Frame f, double thBefore, Nameplate clicked)
        {
            double th = Vision.TargetHp(f);
            if (th <= 0 || Vision.TargetFriendly(f)) return false;   // 3.86: o clique pegou o pet/amigo
            bool fresh = thBefore < 0 || Vision.FindNameplates(f).Any(n => n.IsTarget && Math.Abs(n.FullCx - clicked.FullCx) < f.W * 0.05 && Math.Abs(n.Cy - clicked.Cy) < f.H * 0.06);
            if (!fresh || !EnemyTarget(f)) return false;
            if (!Vision.TargetFramePresent(f)) WarnOnce("latch", "Não reconheci a faixa do nome no quadro do alvo (neve/neblina) — aceitei o alvo pela borda de selecionado na plaquinha dele", 300);
            targetLatch = true;
            return true;
        }
        // 4.75 (Regra 108): sem a faixa vermelha do nome, o alvo só vale como inimigo com a borda de selecionado numa plaquinha da tela. As 4 vezes em que ele foi
        // aceito só pela barra de vida (de 14 a 22/12) eram outra coisa: mob de outro jogador (2), o próprio pet (a morte de 15/12 00:18) e, em 22/12 13:57:32,
        // um alvo que o WoW recusou ("Alvo inválido") — o clique num mob longe caiu em quem estava na frente dele, e o bot girou 15 s procurando a barra.
        static bool EnemyTarget(Frame f) { return Vision.TargetFramePresent(f) || Vision.FindNameplates(f).Any(n => n.IsTarget); }
        // o clique selecionou outra coisa (jogador, NPC): solta, para o TAB e o próximo clique começarem do zero
        void DropWrongTarget() { var f = Cap(); if (Vision.TargetHp(f) > 0 && !HostileAlive(f)) { Log("O clique selecionou algo que não é inimigo — solto", LogKind.Info); ClearTarget(); } }

        // You or the pet are being hit and nothing is targeted: TAB until we find the attacker.
        // The attacker of the pet is already hurt (hp < 100%); when you are hit, any hostile in front is accepted.
        DateTime lastSpinAt = DateTime.MinValue, noSpinUntil = DateTime.MinValue; int spinsInRow;
        void AcquireAttacker()
        {
            Step = MeAttacked ? "Você está sendo atacado — pegando o alvo" : "O pet está sendo atacado — pegando o alvo";
            // the mob fighting the pet already lost life: click its bar directly (faster than TAB)
            var f0 = CapNow(); int kills0 = Kills;
            CatchMissedKill(f0); if (Kills > kills0) return;   // 4.71 (Regra 91): quem batia já morreu (o pet matou, ou caiu no meio da abertura). O EXP roxo some em 2 s e a procura com TAB leva 4: o mob não era contado e o corpo ficava para trás
            if ((DateTime.Now - targetDroppedAt).TotalMilliseconds < 300 && Vision.TargetHp(f0) > 0) { Wait(150); f0 = Cap(); }   // 4.58 (Regra 53): o alvo que acabei de soltar ainda está na tela
            var hurt = DamagedPlate(f0);
            // 3.41 (morte de 23:10: o TAB escolheu o Rastejante lá de trás e o bot andou até ele, com o Andarilho batendo
            // colado): primeiro clica no mob MAIS PERTO de mim (plaquinha na parte de baixo da tela); o TAB fica de reserva.
            var nearest = Vision.FindNameplates(f0).Where(n => n.Cy > f0.H * 0.30 && !Avoid.Contains(Scr(f0, n.FullCx, n.Cy))
                    && !badSpots.Any(kv => kv.Value > DateTime.Now && Math.Abs(kv.Key.X - n.FullCx) < f0.L(60) && Math.Abs(kv.Key.Y - n.Cy) < f0.L(40)))
                .OrderBy(n => PlateDist(f0, n)).FirstOrDefault();
            if (nearest != null && PlateDist(f0, nearest) < NearMeDist * 2.2 && (hurt == null || PlateDist(f0, nearest) < PlateDist(f0, hurt) - 0.04)) hurt = nearest;
            // 3.72 (morte de 12/12 13:28: um 3º mob de vida cheia batia no pet e depois em mim por 50 s, colado no meio da
            // tela, e o bot só "TAB não achou — virando"): alvo vivo já selecionado e alguém apanhando → bate nele.
            if (HostileAlive(f0) && (MeHitForSure || PetAttacked)) { Log("Já tenho um mob selecionado e estou/o pet está apanhando — bato nele", LogKind.Action); AttackCurrent(); return; }
            if (hurt != null)
            {
                double thB = Vision.TargetHp(f0);
                ClickAt(Scr(f0, hurt.FullCx, hurt.Cy), false);
                ParkMouse(f0);
                for (int w = 0; w < 4; w++)   // 3.72: até 0,8 s (era 200 ms) — o quadro do alvo demora a aparecer
                {
                    Wait(200);
                    var fc = Cap();
                    if (HostileAlive(fc) || AcceptClickedTarget(fc, thB, hurt)) { Log("Mob brigando com o pet — selecionado", LogKind.Action); AttackCurrent(); return; }
                }
                DropWrongTarget();
            }
            bool any = false;
            for (int i = 0; i < 5; i++)
            {
                Key("TAB"); Wait(250);
                var f = Cap();
                CatchMissedKill(f); if (Kills > kills0) return;
                if (Vision.TargetHp(f) > 0 && !Vision.TargetFriendly(f) && EnemyTarget(f)) targetLatch = true;   // 3.81: o TAB só seleciona inimigo (4.75: sem nenhum por perto, ele deixa o que estava)
                if (!HostileAlive(f)) continue;
                // 3.41: o TAB pega o de trás com frequência — alvo longe (fora do alcance aprendido) não serve, tenta o próximo
                var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp != null && PlateDist(f, tp) > HuntLimit()) continue;
                any = true;
                if (Vision.TargetHp(f) < 0.995) { AttackCurrent(); return; }
            }
            // 3.72: mob de vida cheia batendo no PET também conta (antes só quando a minha vida caía — o pet morria primeiro)
            if (any && (MeHitForSure || PetAttacked) && HostileAlive(Cap())) { AttackCurrent(); return; }   // "Só se defender": alvo de vida cheia só com queda grande da minha vida
            if (any) ClearTarget();
            UseStoneIfLow(Vision.PlayerHp(CapNow()));   // 3.39: apanhando sem achar quem — a pedra vale aqui também
            // the attacker may be behind the camera: turn a bit and try again next loop
            // 3.70 ("a câmera fica rodando sem lógica"): 11/12 21:10:21 e 21:11:15 girava a cada 2 s logo depois do kill, com a
            // vida parada/subindo — era o fim da luta, ninguém batendo. Só gira se a vida (ou a do pet) caiu no último 1,5 s,
            // e no máximo 2 giros seguidos; depois espera 10 s.
            bool hitNow = (DateTime.Now - lastMeHit).TotalSeconds < 1.5 || (DateTime.Now - lastPetHit).TotalSeconds < 1.5;
            if (!hitNow || DateTime.Now < noSpinUntil)
            {
                Step = "Em combate — espero acabar antes de andar";
                Wait(400);
                return;
            }
            // 3.72: tirei o limite de 2 giros + 10 s parado (da 3.70) — na morte das 13:28 ele ficou 14 s parado apanhando.
            // O giro só acontece com a vida (ou a do pet) caindo AGORA (3.71), então não gira mais à toa depois do kill.
            { var dg = Cap(); Log(string.Format("Apanhando sem alvo: {0} plaquinha(s) na tela, quadro do alvo {1}, barra do alvo {2}", Vision.FindNameplates(dg).Count(), Vision.TargetFramePresent(dg) ? "sim" : "não", Vision.TargetHp(dg) < 0 ? "?" : ((int)(Vision.TargetHp(dg) * 100)) + "%"), LogKind.Info); }
            Log("Algo está atacando mas o TAB não achou — virando um pouco", LogKind.Warn);
            Shot("tab_nao_achou");
            TurnMs(450);
        }

        // A hostile mob that already lost life, in the lower part of the view (near us): someone is fighting it.
        Nameplate DamagedPlate(Frame f)
        {
            if (!RecentlyOurs && !PetAttacked && !MeHitForSure) return null;   // machucado por outro jogador: não é com a gente
            int full = f.L(Ref.NpWidth);
            var av = Avoid; av.Inflate(f.L(70), f.L(20));
            badSpots.RemoveAll(kv => kv.Value < DateTime.Now);
            return Vision.FindNameplates(f).FirstOrDefault(n =>
                n.Cy > f.H * 0.22 && (n.X1 - n.X0 + 1) < full * 0.85 && !av.Contains(Scr(f, n.FullCx, n.Cy))
                && !badSpots.Any(kv => Math.Abs(kv.Key.X - n.FullCx) < f.L(60) && Math.Abs(kv.Key.Y - n.Cy) < f.L(40)));
        }

        // 3.39 (09/12: o OCR lê "Rastcintc cias rlnic", "Filhotc dc Urubu da", "Andarilho do"…): cada leitura virava um tipo de
        // mob novo no aprendizado. Junta no nome já conhecido mais parecido (até ~35% das letras diferentes, ou começo igual).
        string KnownName(string n)
        {
            if (string.IsNullOrEmpty(n)) return n;
            List<KeyValuePair<string, Learning.MobStat>> all; lock (learn.Mobs) all = learn.Mobs.ToList();
            if (all.Any(kv => string.Equals(kv.Key, n, StringComparison.OrdinalIgnoreCase) && kv.Value.Fights >= 3)) return n;
            string best = null; double bestD = 1; int bestF = 0;
            foreach (var kv in all)
            {
                if (kv.Value.Fights < 2 || string.Equals(kv.Key, n, StringComparison.OrdinalIgnoreCase)) continue;
                string a = n.ToLowerInvariant(), b = kv.Key.ToLowerInvariant();
                if (!SameWords(a, b, kv.Key == lastFightName && (DateTime.Now - lastFightAt).TotalMinutes < 30)) continue;
                double d = Lev(a, b) / (double)Math.Max(a.Length, b.Length);
                if (a.Length >= 8 && b.StartsWith(a)) d = Math.Min(d, 0.2);          // nome cortado ("Andarilho do")
                // o quadro do alvo corta nomes compridos: compara com o começo do nome conhecido (mesmo tamanho), com margem maior
                if (a.Length >= 12 && b.Length > a.Length) d = Math.Min(d, Math.Max(0.0, Lev(a, b.Substring(0, a.Length)) / (double)a.Length - 0.10));
                if (d < bestD - 0.02 || (Math.Abs(d - bestD) <= 0.02 && kv.Value.Fights > bestF)) { bestD = d; best = kv.Key; bestF = kv.Value.Fights; }
            }
            return best != null && bestD <= 0.35 ? best : n;
        }
        // 4.72 (Regra 96; 22/12, Selva Maleva): o urso "Espancador Garraivoso" entrava na conta do "Espancador do Planalto", de outro mapa: a 1ª palavra igual já
        // bastava para os dois "parecerem". Se um dos dois já tivesse matado o personagem, o outro era pulado, e o descanso saía pelo custo do mob errado.
        // Agora a 1ª palavra e o resto do nome têm de parecer cada um por si (letra trocada pelo leitor continua valendo: "cias rlnic" = "das Planic").
        // Só a 1ª palavra lida, o resto perdido: vale se foi o mob da última luta (just).
        static bool SameWords(string a, string b, bool just)
        {
            int i = a.IndexOf(' '), j = b.IndexOf(' ');
            if (j > 0 && i < 0 && b.StartsWith(a + " ")) return just;
            if (i < 0 || j < 0) return true;
            string ra = a.Substring(i + 1), rb = b.Substring(j + 1);
            if (Lev(a.Substring(0, i), b.Substring(0, j)) > 0.65 * Math.Max(i, j)) return false;
            return Lev(ra, rb) <= 0.6 * Math.Max(ra.Length, rb.Length) || rb.Length > ra.Length && Lev(ra, rb.Substring(0, ra.Length)) <= 0.6 * ra.Length;   // o quadro corta nome comprido
        }
        static int Lev(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        // A hostile target already selected (aggro / TAB): it is coming to us, never walk.
        void AttackCurrent()
        {
            Log("Mob atacando — revidando", LogKind.Action);
            Attack(null, true);
        }

        void Attack(Point? plate, bool aggro)
        {
            bool outer = !inFight; var began = DateTime.Now; inFight = true;
            try { AttackMob(plate, aggro); }
            finally { if (outer) { inFight = false; fightOverAt = killAt >= began ? killAt : DateTime.Now; } }
        }
        void AttackMob(Point? plate, bool aggro)
        {
            ownActionAt = DateTime.Now;
            JoinXp(1500);   // 3.14b: a leitura do EXP do mob anterior termina antes (usa a base do chat)
            var f0 = CapNow(); LoopIdleAgain(f0);
            fightStart = new[] { Vision.PlayerHp(f0), Vision.PlayerMana(f0), Vision.PetHp(f0) };
            xpFillAtStart = Vision.XpLevelFill(f0);
            if (WinOcr.Available) chatBase = GameText.ChatInk(f0);
            rangeWalked = 0;
            hpDrainMode = false; manaDrainMode = false; manaDrainChecked = false;
            // 3.42 (09/12 23:41: "Pulei Rastejante… já me matou" 4–5× seguidas, andando até ele antes de ler o nome): o nome é lido
            // ANTES de andar — mob ruim é largado na hora, com a plaquinha marcada por 2 min (sem andar, ela está no lugar certo)
            if (!aggro)
            {
                string pre = null;
                try { pre = KnownName(GameText.ReadTargetName(f0)); } catch { }
                var pms = string.IsNullOrEmpty(pre) ? null : learn.Mob(pre);
                string pbad = pms != null ? pms.Bad() : null;
                if (pbad != null) { SkipBadMob(pre, pbad, plate, f0); return; }
            }
            bool near = Approach(ref plate, aggro);
            pullDist = -1;
            if (!near) return;
            // 1.83: que mob é esse? (nome no quadro do alvo) — se o que ele aprendeu diz que é ruim, nem puxa
            // 3.22/3.23: o nome é lido com o alvo já na mira (a leitura de fundo da 3.14 pegava a tela de antes de mirar)
            string nameNow = null;
            try { nameNow = GameText.ReadTargetName(CapNow()); } catch { }
            nameNow = KnownName(nameNow);   // 3.39: "Rastcintc cias rlnic" → "Rastejante das Planícies" (o nome já conhecido mais parecido)
            fightName = nameNow;
            var ms = learn.Mob(fightName);
            if (!aggro && ms != null)
            {
                string bad = ms.Bad();
                if (bad != null) { SkipBadMob(fightName, bad, plate, Cap()); fightName = null; return; }
            }
            // 3.16: descanso pelo tipo de mob — o que ele aprendeu que esse mob custa (pior luta, limitado a 1,5× a média) + 15%
            if (!aggro && ms != null && ms.Fights >= 2 && !cfg.OnlyDefend)
            {
                double cost = Math.Min(ms.MaxHp, ms.AvgHp * 1.5), need = Math.Min(0.95, cost + 0.15);
                double meNow = Vision.PlayerHp(CapNow());
                if (meNow >= 0 && meNow < need && need > cfg.RestHpPct / 100.0 && !UnderAttack)
                {
                    Log(string.Format("{0} costuma tirar até {1:0}% da vida — não puxo com {2:0}%; descanso até {3:0}%", fightName, cost * 100, meNow * 100, need * 100), LogKind.Info);
                    pullHpNeed = need; pullHpNeedUntil = DateTime.Now.AddMinutes(4);
                    ClearTarget(); fightName = null; return;
                }
            }
            pullHpNeed = 0;
            Step = "Atacando";
            // 3.23: guardados aqui — o RecordFightCost (no kill) zera o fightStart, e a conta lá embaixo dava
            // "Referência de objeto não definida" depois de TODO mob com nome lido (o "Erro passageiro" do print de 08/12)
            long xp0 = Xp; int k0 = Kills; var t0 = DateTime.Now; double mana0 = fightStart[1], hp0 = fightStart[0];
            if (!aggro && engageAt != DateTime.MinValue && (DateTime.Now - engageAt).TotalSeconds < 30)
                Log(string.Format("Reação: {0:0.0} s do mob escolhido até o 1º ataque", (DateTime.Now - engageAt).TotalSeconds), LogKind.Info);
            engageAt = DateTime.MinValue;
            if (!Opener()) { fightName = null; return; }
            loopActiveAt = DateTime.MinValue;
            if (!ChannelReady(CapNow(), 1)) EnsureLoopOn();   // 3.30: com "Canalizar", a luta começa canalizando (3.39: só se a regra deixar)
            // 4.29: com um 2º mob a luta dele começa DENTRO desta (NextControlledAdd) — o aprendizado do 1º é fechado antes,
            // senão o EXP, o tempo e a vida dos dois mobs entravam na conta do 1º (e o nome ficava vazio)
            bool learned = false;
            Action<int> learnFight = xpWait =>
            {
              if (learned) return;
              learned = true;
              JoinXp(xpWait);   // 3.14b: o EXP deste mob (lido em paralelo com o loot) entra antes de guardar o aprendizado
              if (ms != null)
              {
                var fe = Cap();
                double hpNow = Vision.PlayerHp(fe), mnNow = Vision.PlayerMana(fe);
                bool won = Kills > k0;
                ms.Fights++;
                if (won) { ms.Kills++; ms.Secs += Math.Max(1, (killAt - t0).TotalSeconds); ms.Xp += Xp - xp0; } else ms.Lost++;
                if (hp0 >= 0 && hpNow >= 0) { double c = Math.Max(0, hp0 - hpNow); ms.Hp += c; ms.MaxHp = Math.Max(ms.MaxHp, c); }
                if (mana0 >= 0 && mnNow >= 0) ms.Mana += Math.Max(0, mana0 - mnNow);
                learn.Save();
                if (won) Log(string.Format("{0}: {1}ª luta · ~{2:0} s · ~{3:0}% de vida · {4:0} EXP em média", nameNow, ms.Fights, ms.AvgSecs, ms.AvgHp * 100, ms.AvgXp), LogKind.Info);
              }
              lastFightName = nameNow; lastFightAt = DateTime.Now; fightName = null;
            };
            closeFight = learnFight;
            Fight(plate);
            closeFight = null;
            learnFight(2500);
        }
        Action<int> closeFight;   // 4.29: fecha o aprendizado da luta atual (chamado antes de ir no 2º mob)
        // 3.42: larga o mob que o aprendizado diz ser ruim; marca a plaquinha dele por 2 min e avisa no máximo 1× por minuto por tipo
        void SkipBadMob(string name, string bad, Point? plate, Frame f)
        {
            Point? at = plate;
            if (!at.HasValue && f != null) { var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget); if (tp != null) at = new Point(tp.FullCx, tp.Cy); }
            if (at.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(at.Value, DateTime.Now.AddMinutes(2)));
            WarnOnce("pulei|" + name, "Pulei " + name + ": " + bad + " (não seleciono esse de novo por 2 min)", 60);
            ClearTarget();
        }
        string fightName, lastFightName; DateTime lastFightAt = DateTime.MinValue;
        double pullHpNeed; DateTime pullHpNeedUntil = DateTime.MinValue;   // 3.16: vida pedida pelo tipo do último mob escolhido
        double LifeGoal { get { return Math.Max(cfg.RestHpPct / 100.0, DateTime.Now < pullHpNeedUntil ? pullHpNeed : 0); } }   // mob da luta atual (para o aprendizado e para lembrar se ele me matar)

        DateTime lastSpellAt = DateTime.MinValue;

        // ---- o 1 (loop) está ligado? ----
        double loopBright = double.NaN, loopRG = double.NaN;     // ícone do 1 parado (medido no Init)
        DateTime loopActiveAt = DateTime.MinValue;

        int SlotOfKey(string key)
        {
            var k = (key ?? "").Trim();
            if (k.Length != 1 || !char.IsDigit(k[0])) return -1;
            int d = k[0] - '0';
            return d == 0 ? 9 : d - 1;
        }

        void MeasureLoopIdle(Frame f)
        {
            int slot = SlotOfKey(cfg.KeyLoop);
            if (slot < 0) return;
            double b, rg; Vision.IconLook(f, Ref.MainRowX + slot * Ref.SlotPitch, Ref.MainRowY, out b, out rg);
            loopBright = b; loopRG = rg; sweepFull = Vision.SweepLook(f);
            if (Vision.TargetHp(f) <= 0) loopIdle = loopSeen = LoopLight(f);
        }

        // Chamado a cada quadro na luta: guarda a última vez que o ícone do 1 piscou/girou.
        void WatchLoop(Frame f)
        {
            int slot = SlotOfKey(cfg.KeyLoop);
            if (slot < 0 || double.IsNaN(loopBright)) return;
            double b, rg; Vision.IconLook(f, Ref.MainRowX + slot * Ref.SlotPitch, Ref.MainRowY, out b, out rg);
            if (Math.Abs(rg - loopRG) > 0.2 || Math.Abs(b - loopBright) > 0.1 * loopBright) { loopActiveAt = DateTime.Now; litAt = DateTime.MinValue; }
            if (sweepFull != null) { var s = Vision.SweepLook(f); for (int i = 0; i < s.Length; i++) if (s[i] > sweepFull[i]) sweepFull[i] = s[i]; }
        }

        // 4.72 (Regras 97, 99 e 100), gravado nos botões dele em 22/12, umas 28 vezes por segundo: com a varinha ligada cada tiro trava TODAS as magias (e a
        // Pedra de Vida) por 1,1 s e sobram 0,7 s livres até o tiro seguinte. O aperto no começo da trava é recusado na hora ("não está pronto"); no último
        // quarto dela o WoW guarda o aperto e solta a magia assim que ela acaba. O bot não via essa trava: a Corrupção era recusada e pulada (~6 s cada).
        double[] sweepFull;      // brilho dos 12 botões sem trava: medido parado, no começo, e corrigido para cima na luta
        void WaitShot()
        {
            if (LoopOn != true || sweepFull == null) return;
            var end = DateTime.Now.AddMilliseconds(1300);
            while (DateTime.Now < end && Vision.SweepLight(Vision.SweepLook(CapNow()), sweepFull) < 0.8) Wait(40);
        }

        // A varinha está atirando AGORA? Desligada, o botão dela fica com o brilho de parado o tempo todo (até na trava das outras magias); ligada, pisca ou
        // escurece na trava e passa pelo brilho de parado só por um instante: três olhadas a 90 ms nunca caíram as três nele (923 olhadas com ela ligada).
        double loopIdle = double.NaN, loopSeen = double.NaN;   // brilho do botão com a varinha parada: o que vale e o da última vez
        DateTime litAt = DateTime.MinValue;                    // disse que está ligada e o WatchLoop ainda não confirmou
        double LoopLight(Frame f) { return Vision.IconLight(f, Ref.MainRowX + SlotOfKey(cfg.KeyLoop) * Ref.SlotPitch, Ref.MainRowY); }
        // Mob novo no alvo: a varinha está parada. Confere a medida do começo (ligado no meio de uma briga, varinha trocada): vale quando duas seguidas batem.
        void LoopIdleAgain(Frame f)
        {
            if (SlotOfKey(cfg.KeyLoop) < 0) return;
            double v = LoopLight(f); if (Math.Abs(v - loopSeen) <= 0.01 * v) loopIdle = v; loopSeen = v;
        }
        bool LoopLit()
        {
            if (SlotOfKey(cfg.KeyLoop) < 0 || double.IsNaN(loopIdle)) return false;
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) Wait(90);
                if (Math.Abs(LoopLight(CapNow()) - loopIdle) > 0.03 * loopIdle) return true;
            }
            return false;
        }

        // null = não dá para saber (tecla não é 1–0 ou sem medida parado)
        bool? LoopOn
        {
            get
            {
                if (SlotOfKey(cfg.KeyLoop) < 0 || double.IsNaN(loopBright)) return null;
                return (DateTime.Now - loopActiveAt).TotalSeconds < 3.0;
            }
        }

        // Liga o 1 e confere em até 3 s que o ícone começou a piscar/girar; tenta 2 vezes.
        // 3.44 (10/12 00:11: "O Drenar Alma não terminou — voltando ao 1" com 57% de vida; o Drenar Vida só veio 2 s depois):
        // a vida está na faixa do Drenar Vida (até 70%, ou drenando até 80%)? Só vale com o papel "Canalizar" e o limite < 100%.
        bool LifeForChannel(double me)
        {
            return !string.IsNullOrEmpty(cfg.KeyChannel) && cfg.ChannelBelowHp > 0 && cfg.ChannelBelowHp < 100 && me >= 0
                && (hpDrainMode || me <= cfg.ChannelBelowHp / 100.0);
        }

        void EnsureLoopOn()
        {
            // 3.44: antes de ligar o 1, confere a regra do Drenar Vida — se ela manda drenar, não liga (o canal entra na próxima volta da luta)
            // 4.75 (Regra 105): nem quando a vida pede a pedra ou o Uivo de emergência — a varinha trava os dois por ~1 s a cada tiro
            { var fc = Cap(); double th = Vision.TargetHp(fc), mc = Vision.PlayerHp(fc); if (th > 0 && (ChannelReady(fc, th) || StoneDue(fc, mc) || LastResortDue(fc, mc))) return; }
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                if (LoopOn == true) return;
                if (!WaitCc(cfg.KeyLoop)) return;
                // 4.22 (regra 2, vídeo de 17/12: Atirar apertado 0,3 s depois de outra magia → "O feitiço ainda não está pronto"
                // e a varinha não ligava): o Atirar também tem GCD no WoW Forever — espera ela acabar antes de apertar
                // 4.72 (Regra 100): depois de uma magia instantânea (ou de uma recusada) a varinha costuma continuar atirando, e apertar o 1 a DESLIGAVA:
                // 16 vezes em 22/12, ~3,5 s sem atirar cada uma. Olha no fim dessa espera, para não gastar tempo
                Func<int> gcdLeft = () => (int)(GcdMs - (DateTime.Now - lastSpellAt).TotalMilliseconds);
                bool waits = gcdLeft() > 0; if (gcdLeft() > 200) Wait(gcdLeft() - 200);
                bool lit = litAt == DateTime.MinValue && LoopLit();   // disse que sim e ninguém confirmou em 3 s: a medida não serve, aperta
                if (!lit && gcdLeft() > 0) Wait(gcdLeft());
                if (waits && (!HostileAlive(Cap()) || LoopOn == true)) return;
                if (lit) { litAt = loopActiveAt = DateTime.Now; Log(SN(cfg.KeyLoop) + " continua ligado (ícone girando)", LogKind.Good); return; }
                litAt = DateTime.MinValue;
                Key(cfg.KeyLoop);
                lastSpellAt = DateTime.Now;
                Log(attempt == 1 ? "Ataque: " + SN(cfg.KeyLoop) + " (em loop)" : SN(cfg.KeyLoop) + " não ligou — apertando de novo", LogKind.Action);
                if (LoopOn == null) return;
                var end = DateTime.Now.AddSeconds(3);
                while (DateTime.Now < end)
                {
                    Wait(120);
                    var f = Cap();
                    if (!HostileAlive(f)) return;
                    WatchLoop(f);
                    if (LoopOn == true) { Log(SN(cfg.KeyLoop) + " está ligado (ícone girando)", LogKind.Good); return; }
                    if (FacingError(f)) { Point? p = null; FixFacing(ref p, cfg.KeyLoop); if (LoopOn == true) return; break; }
                }
            }
        }

        // Waits the global cooldown left by the last spell we pressed (buff, pet, attack).
        const int GcdMs = 1700;   // GCD do WoW (1,5 s) + folga do ping
        void WaitGcd()
        {
            int left = (int)(GcdMs - (DateTime.Now - lastSpellAt).TotalMilliseconds);
            if (left > 0) Wait(left);
            WaitShot();
        }

        // Presses the opener until its debuff shows under the target frame.
        // Teclas da abertura, na ordem: "3,2" = aperta 3 (confere o debuff), depois 2, e só então o loop (1).
        string[] OpenerKeys
        {
            get
            {
                var keys = (cfg.KeyOpener ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(k => k.Trim()).ToArray();   // 1.90: "ALT+3" fica inteiro
                return keys.Length > 0 ? keys : new[] { "3" };
            }
        }

        // Abertura: aplica cada tecla (3, depois 2) e CONFERE que o ícone dela apareceu embaixo do quadro do alvo.
        // Bug de 05/12 (print do usuário): só o 2 estava no mob, o 3 tinha sumido e o bot não reaplicava —
        // ele contava ícones e só reaplicava o 2. Agora cada tecla tem o seu ícone aprendido (Learning.DebuffSig).
        // 1.88: a sequência é a ordem que o usuário arrastou em "Classe e magias" (campo Ataques). Debuff que JÁ está no
        // mob não é tacado de novo (pedido: "quando o mob já tiver com o debuff, não precisa tacar, daí é só o 1").
        // Ataque (sem debuff) vai uma vez, esperando o tempo de conjurar. Depois, o loop (1).
        HashSet<string> AttackSet { get { return new HashSet<string>(SpellBook.SplitKeys(cfg.KeyAttacks), StringComparer.OrdinalIgnoreCase); } }
        string[] DebuffSeq { get { var a = AttackSet; return OpenerKeys.Where(k => !a.Contains(k)).ToArray(); } }

        bool Opener()
        {
            var keys = OpenerKeys; var attacks = AttackSet;
            bool firstDone = false;
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                var f0 = CapNow();
                if (!HostileAlive(f0)) return false;
                double meK = Vision.PlayerHp(f0);
                // 3.65 (vídeo 18:15:32: 2º mob com a mana em 9% — tentou o 3 e o 2 por 13 s, "não pegou" 7 vezes): sem mana, a
                // abertura não taca nada — vai direto para o 1 / Drenar Vida (mesma regra da 3.53: volta às magias acima de 10%)
                if (ManaOut(f0)) { Log("Mana acabando — pulo as magias de abertura e vou de " + SN(cfg.KeyLoop), LogKind.Info); break; }
                if (SkipLow(k, meK)) { Log(string.Format("Vida em {0:0}% — não taco {1} (com menos de {2}% de vida só as outras)", meK * 100, SN(k), cfg.LowSkipHp), LogKind.Info); continue; }
                if (attacks.Contains(k)) { if (!CastOnce(k)) return false; firstDone = true; continue; }
                if (KeyOnTarget(k, Vision.TargetDebuffSigs(f0)) == true) { Log("O " + k + " já está no mob — pulando", LogKind.Info); continue; }
                if (!NextSpell(k, !firstDone)) return false;
                firstDone = true;
            }
            WaitGcd();
            return HostileAlive(CapNow());
        }

        // Ataque sem debuff para conferir: aperta uma vez e espera o tempo de conjurar (lido do jogo) ou ~1,7 s.
        bool CastOnce(string k)
        {
            if (!WaitCc(k)) return false;
            WaitGcd();
            if (!HostileAlive(Cap())) return false;
            Key(k); lastSpellAt = DateTime.Now;
            int cast = CastMs(k);
            Log("Ataque: " + SN(k), LogKind.Action);
            var end = DateTime.Now.AddMilliseconds(cast > 0 ? cast + 350 : 1700); int faced = 0;
            while (DateTime.Now < end)
            {
                Wait(120); var g = Cap();
                if (!HostileAlive(g)) return false;
                string ek = ErrorKind(g);
                if (ek == "frente") { Point? p = null; if (++faced > 2 || !FixFacing(ref p, k)) break; end = lastSpellAt.AddMilliseconds(cast > 0 ? cast + 350 : 1700); continue; }
                if (ek == "alcance") { if (DropIfOutOfRange(g, ek, null)) return false; break; }
            }
            return true;
        }

        const double SigSame = 0.06, SigMatch = 0.085, SigGood = 0.045, SigNear = 0.13;

        // A tecla está no mob? null = ainda não sei como é o ícone dela.
        bool? KeyOnTarget(string key, List<double[]> icons)
        {
            double[] sig;
            if (!learn.DebuffSig.TryGetValue(key, out sig)) return null;
            foreach (var ic in icons)
            {
                double d = Vision.SigDist(ic, sig);
                if (d > SigMatch) continue;
                if (!learn.DebuffSig.Any(kv => kv.Key != key && Vision.SigDist(ic, kv.Value) < d)) return true;
            }
            return false;
        }

        // Teclas da sequência que NÃO estão no mob agora.
        List<string> MissingKeys(List<double[]> icons)
        {
            var miss = new List<string>(); var unknown = new List<string>();
            foreach (var k in DebuffSeq)
            {
                var on = KeyOnTarget(k, icons);
                if (on == false) miss.Add(k); else if (on == null) unknown.Add(k);
            }
            // sem o ícone aprendido: confere pela quantidade (precisa de um ícone por tecla)
            if (unknown.Count > 0 && icons.Count < DebuffSeq.Length) miss.AddRange(unknown);
            // 4.70 (Regra 88): se o mob tem um ícone parecido para cada tecla, nenhuma saiu — é o desenho guardado que está um pouco torto. (O do Drenar Vida, que
            // aparece enquanto ele canaliza, fica a 0,21 ou mais de todos.)
            if (miss.Count > 0 && icons.Count(ic => DebuffSeq.Any(k => { double[] sig; return learn.DebuffSig.TryGetValue(k, out sig) && Vision.SigDist(ic, sig) < SigNear; })) >= DebuffSeq.Length) miss.Clear();
            return DebuffSeq.Where(miss.Contains).ToList();
        }

        // 3.42 (pedido de 09/12 23:52): com a vida baixa as teclas de "LowSkipKeys" (o 4) não são tacadas nem cobradas no mob —
        // só o 3 e o 2 — e o Drenar Vida não espera por elas. (09/12 23:46: vida 61% → 47% em 13 s tentando o 4 cinco vezes.)
        // 3.43 (correção de 09/12 23:58): "vida baixa" aqui é MENOS de 50% (cfg.LowSkipHp) — não os 70% do Drenar Vida.
        bool hpDrainMode, manaDrainMode, manaDrainChecked;   // 3.99: manaDrainMode = começou a luta com mana alta → só Drenar Vida
        bool SkipLow(string key, double me)
        {
            if (string.IsNullOrEmpty(cfg.LowSkipKeys) || cfg.LowSkipHp <= 0) return false;
            if (!(me >= 0 && me < cfg.LowSkipHp / 100.0)) return false;
            return SpellBook.SplitKeys(cfg.LowSkipKeys).Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        }
        bool DrainLow(double me) { return cfg.DrainOnlyHp > 0 && me >= 0 && me < cfg.DrainOnlyHp / 100.0 && !string.IsNullOrEmpty(cfg.KeyDrainLife); }   // vida na faixa da regra "só Drenar Vida"
        List<string> MissingNow(List<double[]> icons, double me)
        {
            if (manaOut) return new List<string>();   // 3.53: sem mana não reaplica nada — só o 1
            return MissingKeys(icons).Where(k => !SkipLow(k, me)).ToList();
        }

        // Depois de apertar a tecla: o ícone dela apareceu? Um ícone novo sozinho = é o dela (aprende/atualiza o desenho).
        // 4.70 (Regra 88): em 22/12 04:08:07 o ícone da Ruína foi guardado torto (a borda dele, lida errado na areia da noite até a 4.65) e ficou a 0,06–0,10 do de
        // verdade, em cima do limite de 0,085: passava no aperto, "sumia" 5 s depois e ela era tacada de novo — 150 vezes à toa em 85 mobs, ~5% de mana e
        // ~1,7 s cada (de dia, com o ícone certo: 0 em 291 mobs). O ícone certo fica até 0,04 do guardado (340 ícones nas fotos): passou disso, vale o que
        // acabou de aparecer. E só é guardado o que duas olhadas seguidas viram igual.
        bool Landed(string key, List<double[]> before, List<double[]> now)
        {
            bool on = KeyOnTarget(key, now) == true; double[] sig; bool had = learn.DebuffSig.TryGetValue(key, out sig);
            var fresh = now.Count > before.Count ? now.Where(ic => !before.Any(b => Vision.SigDist(ic, b) < SigSame)).ToList() : new List<double[]>();
            bool mine = fresh.Count == 1 && !learn.DebuffSig.Any(kv => kv.Key != key && Vision.SigDist(fresh[0], kv.Value) < SigMatch);
            if (on) { double d = mine ? Vision.SigDist(fresh[0], sig) : 0; mine = d > SigGood && d <= SigMatch; }
            if (!mine) return on || !had && fresh.Count > 0;
            Wait(100);
            if (!Vision.TargetDebuffSigs(Cap()).Any(ic => Vision.SigDist(ic, fresh[0]) < 0.02)) return on;
            learn.DebuffSig[key] = fresh[0];
            Log((on ? "Acertei" : had ? "Reaprendi" : "Aprendi") + " o ícone de " + SN(key) + " em cima do mob" + (on ? " (o que eu tinha guardado estava torto)" : ""), LogKind.Info);
            return true;
        }

        // Aplica uma tecla de ataque com debuff (3, 2...) e espera o ícone aparecer no mob antes do próximo
        // (senão o 1 cancelaria o feitiço). Tenta de novo se não pegou. false = o mob morreu/foi largado.
        bool NextSpell(string key, bool first = false)
        {
            // 3.39 (09/12 21:51: vida 35% → 25% na abertura e a pedra não veio — só o laço da luta conferia)
            UseStoneIfLow(Vision.PlayerHp(CapNow()));
            WaitGcd();
            int tries = first ? 4 : 3; int notReady = 0;
            // 3.91 (vídeo 2026-12-15 14-37-15, fim: 15:02:46–15:03:04): um 2º urso chegou enquanto o bot insistia no 4
            // ("não apareceu em cima do mob — tentando de novo", 3× de ~6 s). Esse laço não olhava o 2º mob nem a vida:
            // 18 s apanhando de 2 ursos (71% → 15%, salvo pela pedra) sem Sedução. Agora, dentro do laço: 2º mob colado →
            // Sedução/Medo na hora; e se a minha vida cair 15% ou mais desde o 1º aperto, larga a tecla e volta à luta.
            double hpStart = Vision.PlayerHp(CapNow());
            for (int attempt = 1; attempt <= tries; attempt++)
            {
                if (!WaitCc(key)) return false;
                if (attempt > 1)
                {
                    double hpNow = Vision.PlayerHp(Cap());
                    // 4.72 (Regra 93): com a vida na faixa do "só Drenar Vida" (3.25) não insiste na tecla que não pegou — cada volta custa uns 2 s sem
                    // drenar (15/12 21:50:33 e 18/12 13:40:18, vida 48%). Só a que a regra mantém no mob (o 3) é tacada de novo.
                    if (SkipLow(key, hpNow) || DrainLow(hpNow) && !string.Equals(key, (cfg.DrainKeepKey ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        Log(string.Format("Vida em {0:0}% — não insisto em {1}, cuido da vida primeiro", hpNow * 100, SN(key)), LogKind.Info);
                        return true;
                    }
                    if (hpStart > 0 && hpNow >= 0 && hpStart - hpNow >= 0.15)
                    {
                        Log(string.Format("Apanhando forte (vida {0:0}% → {1:0}%) — deixo {2} para depois e cuido da luta", hpStart * 100, hpNow * 100, SN(key)), LogKind.Warn);
                        return true;
                    }
                }
                if (first || attempt > 1) CenterOnTarget();   // 3.64
                WaitShot();
                var f0 = CapNow();
                if (!HostileAlive(f0)) return false;
                var before = Vision.TargetDebuffSigs(f0);
                // 4.22 (regra 2, vídeo de 17/12: o ícone aparecia 0,1–0,4 s depois do 2º aperto = o 1º já tinha pegado): antes de
                // apertar DE NOVO, confere se o ícone já está no mob — se está, não gasta GCD e mana repetindo
                if (attempt > 1 && KeyOnTarget(key, before) == true)
                {
                    sigMiss[key] = 0;
                    Log(SN(key) + " está em cima do mob (pegou do aperto anterior — não aperto de novo)", LogKind.Good);
                    Wait(150); return true;
                }
                bool errBefore = Vision.ErrorText(f0);   // 4.22: mensagem de erro já na tela antes do aperto = pode ser velha
                Key(key);
                var pressAt = DateTime.Now;
                lastSpellAt = pressAt;
                Log(attempt == 1 ? "Ataque: " + SN(key) : "Ataque: " + SN(key) + " de novo (não pegou)", LogKind.Action);
                // 3.29 (09/12: "está tacando Corrupção duas vezes, a tecla 4"): a Corrupção tem 2 s de conjuração e a espera
                // pelo ícone era 1,6 s — ele achava que não pegou e apertava de novo no meio do cast. Agora espera pelo
                // menos o tempo de conjurar (lido do jogo) + 0,9 s.
                int castMs = CastMs(key), waitMs = Math.Max(castMs > 0 ? castMs + 900 : 0, first ? Math.Max(700, cfg.OpenerDelayMs) : Math.Max(700, cfg.SecondDelayMs)), faced = 0;
                var end = DateTime.Now.AddMilliseconds(waitMs);
                // 4.22 (regra 2): nunca julga "não pegou" antes da espera entre magias (GCD) deste aperto acabar
                var gcdEnd = pressAt.AddMilliseconds(GcdMs);
                end = Max(end, gcdEnd);
                var hardEnd = DateTime.Now.AddMilliseconds((castMs > 0 ? castMs : 1500) + 3500);
                bool retry = false, sawNotReady = false, shot = false;
                while (DateTime.Now < end)
                {
                    Wait(120);
                    var f = Cap();
                    if (!HostileAlive(f)) return false;
                    if (ControlAdd(f, Vision.TargetHp(f))) return true;   // 3.91: 2º mob chegou no meio — Sedução/Medo agora
                    // 3.39 (print 21:59:36: barra "Corrupção 0,3 s" ainda enchendo e o bot já "não pegou — de novo"): apanhando,
                    // a conjuração atrasa. Com a barra de conjuração na tela, espera ela acabar antes de julgar.
                    if (Vision.Casting(f) && DateTime.Now < hardEnd) end = Max(end, DateTime.Now.AddMilliseconds(400));
                    if (Landed(key, before, Vision.TargetDebuffSigs(f)))
                    {
                        sigMiss[key] = 0;
                        Log(SN(key) + " está em cima do mob", LogKind.Good);
                        var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                        if (tp != null) learn.AddIn(PlateDist(f, tp));     // pegou dessa distância: está no alcance
                        Wait(150); return true;
                    }
                    string ek = ErrorKind(f);
                    if (ek == "alcance") { if (DropIfOutOfRange(f, ek, null)) return false; retry = true; break; }
                    if (ek == "frente")
                    {
                        Point? p = null;
                        if (++faced > 2 || !FixFacing(ref p, key)) { retry = true; break; }
                        // 4.66: o FixFacing já apertou de novo, virado — espera o ícone desse aperto em vez de apertar mais uma vez
                        pressAt = lastSpellAt; gcdEnd = pressAt.AddMilliseconds(GcdMs);
                        end = Max(pressAt.AddMilliseconds(waitMs), gcdEnd); hardEnd = pressAt.AddMilliseconds((castMs > 0 ? castMs : 1500) + 3500);
                        continue;
                    }
                    // 4.75 (Regra 108): "Alvo inválido" com a faixa vermelha é de outra tecla (21/12 08:45:45, a magia pegou); sem ela, o alvo não é inimigo
                    if (ek == "outro" && lastErrorLogged.ToLowerInvariant().Contains("lido") && !Vision.TargetFramePresent(f))
                    {
                        Log("O WoW diz que o alvo é inválido e ele não tem a faixa de inimigo — largo ele", LogKind.Warn);
                        targetLatch = false; ClearTarget();
                        return false;
                    }
                    if (ek == "outro")
                    {
                        // 4.22 (regra 2, vídeo de 17/12: ~27 vezes "O feitiço ainda não está pronto" → largava a conferência,
                        // apertava de novo ~1,8 s depois e o ícone já estava no mob): a mensagem pode ser velha (de um aperto
                        // anterior), da GCD ou do tiro da varinha (0,5 s de conjuração no WoW Forever). Não larga a conferência
                        // nem aperta de novo agora — segue olhando o ícone até a GCD deste aperto acabar (+0,2 s); se até lá
                        // o ícone não veio, aí aperta de novo (já fora da GCD, o WoW não recusa).
                        if ((lastErrorLogged ?? "").ToLowerInvariant().Contains("pronto")) sawNotReady = true;
                        // 4.72 (Regra 97): aviso novo com a varinha atirando = o aperto caiu na trava de um tiro; não há o que esperar deste aperto
                        if (sawNotReady && !errBefore && LoopOn == true && (DateTime.Now - pressAt).TotalMilliseconds >= 350) { shot = true; break; }
                        end = Max(end, gcdEnd.AddMilliseconds(200));
                    }
                }
                if (shot)
                {
                    if (attempt == tries) { Log("O WoW diz que " + SN(key) + " não está pronto — pulo agora", LogKind.Warn); return true; }
                    Log(SN(key) + " caiu no meio de um tiro da varinha (\"não está pronto\") — aperto de novo assim que ele liberar", LogKind.Info);
                    continue;
                }
                if (!retry && sawNotReady)
                {
                    // 3.65: duas vezes seguidas "não está pronto" (mensagem nova — a tela estava sem erro antes do aperto) e o
                    // ícone não veio → pula essa tecla agora; a luta reaplica depois se precisar
                    if (!errBefore && ++notReady >= 2) { Log("O WoW diz que " + SN(key) + " não está pronto — pulo agora", LogKind.Warn); return true; }
                    if (attempt < tries) Log(SN(key) + " não entrou (o WoW disse que não estava pronto) — aperto de novo já fora da espera entre magias", LogKind.Warn);
                }
                else if (!retry && attempt < tries) Log(SN(key) + " não apareceu em cima do mob — tentando de novo", LogKind.Warn);
                WaitGcd();
            }
            Log(SN(key) + " não apareceu no mob depois de " + tries + " tentativas — seguindo", LogKind.Warn);
            // 3.23: se o ícone guardado dessa tecla estiver errado, ele nunca "aparece" e o bot reaplica a luta inteira
            // (gasta mana e tempo). 2 vezes seguidas sem bater = esquece o ícone e reaprende no próximo mob.
            int miss; sigMiss.TryGetValue(key, out miss); sigMiss[key] = ++miss;
            if (miss >= 2 && learn.DebuffSig.ContainsKey(key))
            {
                learn.DebuffSig.Remove(key); sigMiss[key] = 0;
                Log("Esqueci o ícone que eu tinha guardado de " + SN(key) + " (não bateu 2 vezes seguidas) — reaprendo no próximo mob", LogKind.Warn);
            }
            return true;
        }
        readonly Dictionary<string, int> sigMiss = new Dictionary<string, int>();
        static DateTime Max(DateTime a, DateTime b) { return a > b ? a : b; }

        int OpenerSlot()
        {
            var k = OpenerKeys[0].Trim();
            if (k.Length != 1 || !char.IsDigit(k[0])) return -1;
            int d = k[0] - '0';
            return d == 0 ? 9 : d - 1;
        }

        // Turns until the target's nameplate (yellow border) is on screen and centred.
        // Spells only go off with the mob in front of the character.
        bool FaceTarget(ref Point? plate)
        {
            lastFaceAt = DateTime.Now;
            int stepMs = (int)Math.Round(45 / cfg.TurnDegPerSec * 1000);
            // procura: E 45°, Q 90° (fica em -45°) e segue para a esquerda de 45 em 45°, até achar a barra do alvo. 4.75 (Regra 107): era um leque (E 45, Q 90,
            // E 135, Q 180…): 1.260° para ver uma volta, 7,4 s girando no meio da luta quando ela não aparecia (27 vezes desde 15/12; 18/12 13:40:28: vida 10% → 2%)
            int[] offsets = { 0, 1, -1, -2, -3, -4, -5, -6 };
            int cur = 0;
            foreach (int o in offsets)
            {
                if (o != cur) { TurnMs((o - cur) * stepMs); cur = o; }
                var f = Cap();
                if (Vision.TargetHp(f) <= 0) return false;
                var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp != null)
                {
                    plate = new Point(tp.FullCx, tp.Cy);
                    for (int i = 0; i < 4; i++)                 // centraliza com Q/E (câmera e personagem juntos)
                    {
                        int dx = tp.FullCx - f.W / 2;
                        if (Math.Abs(dx) <= f.W * 0.05) break;
                        if (i == 0) Log("Virando " + (dx > 0 ? "para a direita (E)" : "para a esquerda (Q)") + " para ficar de frente pro mob", LogKind.Action);
                        Turn(f, dx, tp.Cy);
                        f = Cap();
                        tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                        if (tp == null) break;
                        plate = new Point(tp.FullCx, tp.Cy);
                    }
                    lastFaceAt = DateTime.Now;
                    return true;
                }
                if (o == 0) { Step = "Virando para achar o mob"; Log("Mob fora da tela — girando (Q/E) até ficar de frente", LogKind.Action); }
            }
            Log("Dei uma volta inteira e não vi a barra do alvo", LogKind.Warn);
            searchedAt = DateTime.Now;
            return false;
        }
        DateTime searchedAt = DateTime.MinValue;   // 4.75: fim da última volta inteira sem achar o alvo

        // última vez que virei (ou procurei) o mob; por 2,5 s o aviso vermelho que já estava na tela não vale (errMuteUntil). 4.66: depois de virar por causa
        // de uma recusa, PressFacing diz até quando exatamente.
        DateTime lastFaceVal = DateTime.MinValue, errMuteUntil = DateTime.MinValue;
        DateTime lastFaceAt { get { return lastFaceVal; } set { lastFaceVal = value; errMuteUntil = value == DateTime.MinValue ? value : value.AddSeconds(2.5); } }

        // 3.64 (pedido de 11/12 18:07: "por que já não vira para o mob assim que localizar ele? evita tentar tacar algo e não
        // pegar" — no vídeo das 16:54: 18× "Ataque de novo (não pegou)", 4× "O alvo precisa estar à sua frente"): antes da
        // 1ª magia (e antes de repetir uma que não pegou), se a barra do alvo está longe do meio da tela, gira com Q/E até
        // ela ficar no meio; se a barra nem aparece, faz a volta de procura (FaceTarget).
        void CenterOnTarget()
        {
            var f = CapNow();
            if (!HostileAlive(f)) return;
            var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
            if (tp == null)
            {
                if ((DateTime.Now - Max(lastFaceAt, searchedAt)).TotalSeconds < 3) return;   // acabou de procurar: não gira de novo
                Point? pl = null; FaceTarget(ref pl); return;
            }
            int dx = tp.FullCx - f.W / 2;
            if (Math.Abs(dx) <= f.W * 0.12) return;
            Log("Mob achado " + (dx > 0 ? "à direita" : "à esquerda") + " — virando de frente antes de atacar", LogKind.Action);
            for (int i = 0; i < 3; i++)
            {
                Turn(f, dx, tp.Cy);
                f = Cap();
                tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp == null) break;
                dx = tp.FullCx - f.W / 2;
                if (Math.Abs(dx) <= f.W * 0.05) break;
            }
            lastFaceAt = DateTime.Now;
        }

        // "O alvo precisa estar à sua frente": a barra do mob pode estar no meio da tela e mesmo assim
        // o mob estar atrás/do lado do personagem (colado nele, ou câmera girada). Então gira com Q/E
        // em ângulos diferentes e, em cada um, aperta o ataque e vê se o WoW aceita (PressFacing).

        // Mede a velocidade real do giro (Q/E) pelo minimapa, que gira junto com o personagem.
        // Dois pulsos (250 e 500 ms) para descontar o atraso de cada tecla. Volta para a mesma direção no fim.
        void CalibrateTurn()
        {
            if (InCombat || PetAttacked || MeAttacked) return;
            Step = "Medindo a velocidade do giro (minimapa)";
            double s1, s2;
            var a = Cap(); Hold(cfg.TurnRightKey, 250); Wait(250); var b = Cap();
            double d1 = Vision.MinimapRotation(a, b, out s1);
            Hold(cfg.TurnLeftKey, 250); Wait(250);
            a = Cap(); Hold(cfg.TurnRightKey, 500); Wait(250); b = Cap();
            double d2 = Vision.MinimapRotation(a, b, out s2);
            Hold(cfg.TurnLeftKey, 500); Wait(200);
            double rate = (d2 - d1) / 0.25;
            if (s1 < 0.6 || s2 < 0.6 || d2 < 5)
            {
                Log(string.Format("Não deu para medir o giro pelo minimapa (o minimapa gira? confiança {0:0.00}/{1:0.00}). Uso {2:0}°/s.", s1, s2, cfg.TurnDegPerSec), LogKind.Warn);
                return;
            }
            if (rate < 90 || rate > 400) { Log(string.Format("Medida de giro estranha ({0:0}°/s) — mantive {1:0}°/s", rate, cfg.TurnDegPerSec), LogKind.Warn); return; }
            cfg.TurnDegPerSec = Math.Round(rate); cfg.TurnCalibrated = DateTime.Now.ToString("yyyy-MM-dd"); cfg.Save();
            Log(string.Format("Giro medido: {0:0}°/s (250 ms = {1:0}°, 500 ms = {2:0}°)", rate, d1, d2), LogKind.Good);
        }

        // Vira até a plaquinha do alvo ficar no centro (±4% da tela). O "ganho" (quanto girar para cada grau calculado)
        // é aprendido: se depois de um giro o mob ainda está do mesmo lado e quase não andou na tela, o ganho sobe.
        bool CenterOnTarget(string attackKey)
        {
            int lastDx = int.MaxValue, lastDir = 0, lostPlate = 0;
            for (int i = 0; i < 14; i++)
            {
                var f = Cap();
                if (!HostileAlive(f)) return true;
                var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp == null)
                {
                    if (lastDir == 0 || ++lostPlate > 3) return false;            // sumiu da tela: deixa para a lista de giros
                    TurnMs(lastDir * (int)Math.Round(40 / cfg.TurnDegPerSec * 1000)); continue;   // passou do ponto/saiu de vista: mais um pouco
                }
                lostPlate = 0;
                int dx = tp.FullCx - f.W / 2;
                if (Math.Abs(dx) <= f.W * 0.04)
                {
                    Log("Mob no meio da tela — de frente", LogKind.Good);
                    centerOkAt = DateTime.Now;
                    if (PressFacing(attackKey)) return true;
                    // 3.75: no meio da tela e o WoW ainda reclama = o mob está nas costas (entre a câmera e eu) → meia-volta
                    if (HostileAlive(Cap()))
                    {
                        Log("Mob no meio da tela mas o WoW diz que não estou de frente — ele está nas minhas costas: meia-volta (180°)", LogKind.Action);
                        TurnMs((int)Math.Round(180 / cfg.TurnDegPerSec * 1000));
                        if (PressFacing(attackKey)) { LogFaced(" (180°)"); return true; }
                        TurnMs(-(int)Math.Round(180 / cfg.TurnDegPerSec * 1000));
                    }
                    // centralizado mas o WoW ainda reclama: o mob está muito perto/encostado — chega um passinho para trás
                    Hold("S", 250);
                    return PressFacing(attackKey);
                }
                int dir = dx > 0 ? 1 : -1;
                if (lastDx != int.MaxValue && Math.Sign(lastDx) == dir && Math.Abs(dx) > Math.Abs(lastDx) * 0.6)
                {
                    learn.TurnGain = Math.Min(4.0, learn.TurnGain * 1.25);         // girou pouco: aprende a girar mais
                    Log(string.Format("Girei pouco — aumentando o giro (×{0:0.00})", learn.TurnGain), LogKind.Info);
                }
                else if (lastDx != int.MaxValue && Math.Sign(lastDx) != dir && Math.Abs(dx) > f.W * 0.10)
                    learn.TurnGain = Math.Max(0.6, learn.TurnGain * 0.85);        // passou muito do ponto: um pouco menos
                int ms = (int)(TurnMsFor(f, dx, tp.Cy) * learn.TurnGain);
                ms = Math.Sign(ms) * Math.Max(60, Math.Min(1500, Math.Abs(ms)));
                if (i == 0) Log("Virando " + (dir > 0 ? "para a direita (E)" : "para a esquerda (Q)") + " até o mob ficar no meio", LogKind.Action);
                TurnMs(ms);
                lastDx = dx; lastDir = dir;
                Wait(120);
            }
            learn.Save();
            return false;
        }

        DateTime lastFixFacing = DateTime.MinValue;
        DateTime centerLiesUntil = DateTime.MinValue;
        DateTime centerOkAt = DateTime.MinValue;   // 3.74: última vez que "mob no meio da tela" foi aceito como de frente
        // true = virado e a tecla já foi apertada de novo (ou o mob acabou); false = nenhum lado serviu.
        bool FixFacing(ref Point? plate, string attackKey)
        {
            faceErrEnd = DateTime.Now.AddMilliseconds(ErrorShowMs);
            // 3.39 (09/12 22:17: "O alvo precisa estar à sua frente" 4x com o mob no meio da tela): a câmera não está atrás do
            // personagem — o meio da tela não é a frente dele. Na 2ª vez seguida, ajeita a câmera antes de virar.
            if ((DateTime.Now - lastFixFacing).TotalSeconds < 15) CameraReset();
            lastFixFacing = DateTime.Now;
            lastFaceAt = DateTime.Now;
            var f = Cap();
            var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
            int sideTurned = 0;   // graus já virados para o lado do mob
            // 1.96: mob colado do LADO do personagem (pedido de 07/12: "ele deveria virar 90° no sentido de onde está o mob"):
            // a plaquinha fica perto do meio da tela, mas o corpo do mob está na altura do personagem → vira 90° para o lado dele.
            // 3.74 (pedido de 12/12 16:11: "matou um mob a vida toda sem virar pra ele"): 16:10:19–16:10:43, 5× seguidas
            // "Mob no meio da tela — de frente" e o 1 desligava de novo ~4 s depois — a câmera não estava atrás do personagem,
            // então o meio da tela não era a frente dele. Se o "meio da tela" já falhou há pouco, vai direto para a lista de
            // giros (que confere pelo WoW), sem confiar na plaquinha.
            bool centerLied = (DateTime.Now - centerOkAt).TotalSeconds < 12 || DateTime.Now < centerLiesUntil;
            if (centerLied)
            {
                centerLiesUntil = DateTime.Now.AddSeconds(60);   // a câmera continua torta: por 1 min não confio no meio da tela
                Log("O mob está no meio da tela mas o personagem não está virado para ele (câmera fora das costas) — giro até o WoW aceitar", LogKind.Warn);
            }
            // 4.65 (Regra 70; de 14 a 21/12, 34 das 36 vezes): o WoW recusou com a plaquinha JÁ no meio da tela, sem eu ter virado nada = o mob está nas
            // minhas costas. Antes eu dizia "de frente", apertava a mesma magia, esperava ~5 s o aviso sumir e só na recusa seguinte dava a meia-volta.
            bool behind = !centerLied && tp != null && Math.Abs(tp.FullCx - f.W / 2) <= f.W * 0.04 && SideAngle(f, tp) == 0;
            if (behind) Log("O mob já está no meio da tela e o WoW diz que não estou de frente — ele está nas minhas costas", LogKind.Info);
            bool noPlate = centerLied || behind;
            if (noPlate) tp = null;
            if (tp != null && SideTurn(f, tp, attackKey)) return true;
            f = Cap(); tp = noPlate ? null : Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
            // 1.83: gira EM MALHA FECHADA pela plaquinha do alvo — vira, olha de novo, vira mais — até ela ficar no meio
            // da tela (antes: um giro calculado só, que ficava curto: "ele gira pouco para bater o 1").
            if (tp != null && CenterOnTarget(attackKey)) return true;
            f = Cap(); tp = noPlate ? null : Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
            if (tp != null && Math.Abs(tp.FullCx - f.W / 2) > f.W * 0.03)
            {
                // mob para um lado: vira o DOBRO do ângulo calculado (pedido de 06/12: "gira pouco, tem que ser o dobro")
                // e, se ainda não deu, mais 60° de cada vez para o mesmo lado
                int dir = tp.FullCx > f.W / 2 ? 1 : -1;
                int ms = Math.Max(-2000, Math.Min(2000, TurnMsFor(f, tp.FullCx - f.W / 2, tp.Cy) * 2));
                int deg0 = (int)Math.Round(Math.Abs(ms) * cfg.TurnDegPerSec / 1000);
                Log("Virando " + (dir > 0 ? "para a direita (E) " : "para a esquerda (Q) ") + deg0 + "° — mob de lado", LogKind.Action);
                TurnMs(ms); sideTurned = deg0 * dir;
                if (PressFacing(attackKey)) { LogFaced(""); return true; }
                for (int i = 0; i < 2; i++)
                {
                    if (!HostileAlive(Cap())) return true;
                    Log("Ainda não — mais 60° " + (dir > 0 ? "(E)" : "(Q)"), LogKind.Action);
                    TurnMs(dir * (int)Math.Round(60 / cfg.TurnDegPerSec * 1000)); sideTurned += 60 * dir;
                    if (PressFacing(attackKey)) { LogFaced(""); return true; }
                }
            }
            // 3.75 (12/12 16:14: "ele passou pelo mob, o mob o seguiu, bateu, e ele não virou para trás"). 4.66 (Regra 71): 180° SEMPRE primeiro — o WoW aceita
            // tudo o que está na metade da frente, então quem foi recusado está na de trás e a meia-volta o põe na da frente; 90° e -90° servem para quem está
            // bem na divisa. A ordem "pelos que já deram certo" punha -45° na frente: ganhava sempre porque o aviso some sozinho, não porque o WoW aceitou.
            var tries = new List<int> { 180, 90, -90, 45, -45, 135, -135 };
            if (behind) tries.Insert(1, 0);   // 4.65: em 2 das 36 vezes a recusa foi só de um instante e o rumo já estava certo — a meia-volta não serviu: volta a ele
            int stepPer45 = (int)Math.Round(45 / cfg.TurnDegPerSec * 1000);
            int cur = 0;
            if (sideTurned != 0) { TurnMs(-(int)Math.Round(sideTurned / cfg.TurnDegPerSec * 1000)); }   // volta ao rumo inicial antes da lista
            foreach (int deg in tries)
            {
                var g = Cap(); if (!HostileAlive(g)) return true;
                UseStoneIfLow(Vision.PlayerHp(g));   // 4.66: são até 8 lados — a vida não pode acabar no meio
                int delta = deg - cur;
                Log("Não estou de frente — girando " + (delta > 0 ? "E (direita) " : "Q (esquerda) ") + Math.Abs(delta) + "°", LogKind.Action);
                TurnMs(delta / 45 * stepPer45);
                cur = deg;
                if (PressFacing(attackKey)) { LogFaced(" (" + deg + "°)"); return true; }
            }
            Log("Tentei todos os lados e o WoW continua dizendo que não estou de frente", LogKind.Warn);
            Shot("de_frente_falhou");
            lastFaceAt = DateTime.Now;
            return false;
        }

        // Onde o mob está em volta do personagem, pela tela: corpo do mob ≈ plaquinha + PlateBodyDy. Se o corpo está na altura
        // do personagem (ou abaixo), ele está do lado (90°) ou atrás (135°/180°). Mob à frente na tela → false (segue o normal).
        public static int SideAngle(Frame f, Nameplate tp)
        {
            int cx = f.X(Ref.CharX, Anchor.Center), cy = f.Y(Ref.CharY);
            int bodyY = tp.Cy + f.L(Ref.PlateBodyDy), dx = tp.FullCx - cx;
            if (bodyY < cy - f.L(50)) return 0;                       // corpo bem acima do personagem na tela = à frente
            bool behind = bodyY > cy + f.L(35);
            if (Math.Abs(dx) < f.L(25)) return behind ? 180 : 0;
            return (behind ? 135 : 90) * Math.Sign(dx);
        }

        bool SideTurn(Frame f, Nameplate tp, string attackKey)
        {
            int deg = SideAngle(f, tp);
            if (deg == 0) return false;
            int dir = Math.Sign(deg);
            Log(string.Format("Mob {0} — girando {1}° {2}", Math.Abs(deg) >= 135 ? "atrás de mim" : "do meu lado", Math.Abs(deg), dir > 0 ? "para a direita (E)" : "para a esquerda (Q)"), LogKind.Action);
            // 4.66: recusado antes E depois de virar 90° (ou 135°) para um lado = o mob está um pouco além das costas; 90° a mais, para o mesmo lado, o põem sempre
            // na metade da frente (eram dois passos de 30°, que nunca chegaram a rodar: a conferência antiga aceitava qualquer lado)
            int turned = 0;
            foreach (int step in new[] { Math.Abs(deg), 90 })
            {
                if (!HostileAlive(Cap())) return true;
                TurnMs(dir * (int)Math.Round(step / cfg.TurnDegPerSec * 1000)); turned += step;
                if (PressFacing(attackKey)) { LogFaced(" (" + turned + "°)"); return true; }
                if (turned == Math.Abs(deg)) Log("Ainda não — mais 90° " + (dir > 0 ? "(E)" : "(Q)"), LogKind.Action);
            }
            TurnMs(-dir * (int)Math.Round(turned / cfg.TurnDegPerSec * 1000));   // volta e deixa o resto tentar
            return false;
        }

        // 4.66 (Regra 71). Medido no vídeo de 17/12 (45 recusas): o aviso vermelho fica 2,05 s na tela (de 2,00 a 2,10) e some de uma vez; recusado de novo,
        // a conta recomeça. A conferência antiga esperava ele sumir e ficar 1,5 s fora — como ele some sozinho, todo lado "servia" (594 de 594 viradas de 14
        // a 21/12) — e nesses ~3,5 s o bot não via mais nada. Com a varinha nem apertava: a recusa a DESLIGA, e o mob só perdia a vida dos debuffs (3,9% por
        // segundo; com ela, 5,8%). Com o Drenar Vida, voltava para a luta no meio do canal e apertava de novo, cortando o último segundo dele.
        const int ErrorShowMs = 2200;                      // 2,05 s + folga
        DateTime faceErrEnd = DateTime.MinValue;           // até quando o aviso da última recusa ainda pode estar na tela
        bool faceSure;                                     // o WoW aceitou (visto na tela), não só "ainda não recusou"

        // Já virado: aperta de novo e diz se serviu. Conjurando ou canalizando = aceitou. Aviso que volta depois de sumir, ou que passa da hora de sumir =
        // recusou. Sem aviso por 0,6 s = aceitou (a recusa chega 0,2 a 0,4 s depois do aperto em 85% das vezes). Com o aviso de antes ainda na tela: canal
        // sem a barra em 0,9 s = recusou; nas outras teclas não dá para saber — devolve true, e a luta confere assim que ele tiver de sumir (errMuteUntil).
        bool PressFacing(string key)
        {
            Func<string, bool> same = k => !string.IsNullOrEmpty(k) && string.Equals(k, key, StringComparison.OrdinalIgnoreCase);
            bool loop = same(cfg.KeyLoop), channel = castBarSeen && (same(cfg.KeyChannel) || same(cfg.KeyDrainLife) || same(cfg.KeyDrainSoul));
            int limit = channel ? 900 : 600, again = 0; bool off = false;
            if (loop) loopActiveAt = DateTime.MinValue;    // desligada pela recusa: em 176 de 183 vezes o aperto seguinte a ligou
            Key(key); lastSpellAt = DateTime.Now;
            while (true)
            {
                Wait(60);
                var f = Cap(); double ms = (DateTime.Now - lastSpellAt).TotalMilliseconds;
                if (!HostileAlive(f)) return Faced(false, true);
                if (loop) WatchLoop(f); else if (Vision.Casting(f)) return Faced(off, true);
                bool err = Vision.ErrorText(f); if (!err) off = true;
                if (!err || !off && DateTime.Now < faceErrEnd)   // nenhum aviso novo
                {
                    if (ms < limit) continue;
                    // a varinha não girou: ela estava ligada e o aperto a desligou (ou ele se perdeu) — aperta mais uma vez
                    if (loop && LoopOn == false && again++ == 0) { Key(key); lastSpellAt = DateTime.Now; continue; }
                    if (!err) return Faced(true, true);
                    if (!channel) return Faced(false, false);
                }
                string m = WinOcr.Available ? GameText.ReadErrorText(f).ToLowerInvariant() : "";
                if (m.Length > 0 && !m.Contains("frente") && !m.Contains("olhando") && !m.Contains("virad"))
                {
                    // recusado por outro motivo (a varinha no meio de um tiro, longe…): não diz nada do lado
                    if (m.Contains("pronto") && again++ < 2) { Key(key); lastSpellAt = DateTime.Now; off = false; faceErrEnd = DateTime.Now.AddMilliseconds(ErrorShowMs); continue; }
                    return Faced(true, true);
                }
                faceErrEnd = DateTime.Now.AddMilliseconds(ErrorShowMs);
                return false;
            }
        }
        bool Faced(bool clean, bool sure) { lastFaceAt = DateTime.Now; errMuteUntil = clean ? DateTime.MinValue : faceErrEnd; faceSure = sure; return true; }
        void LogFaced(string deg) { Log(faceSure ? "De frente pro mob" + deg : "Virei para o mob" + deg + " e apertei de novo — o aviso de antes ainda está na tela", faceSure ? LogKind.Good : LogKind.Info); }

        // Red WoW message about facing ("...de frente...") → turn with Q/E. Other errors (alcance, pronto) are not about facing.
        // Mensagem vermelha do WoW: "frente" (virar), "alcance" (longe), "outro" ou "" (nenhuma).
        string ErrorKind(Frame f)
        {
            if (DateTime.Now < errMuteUntil) return "";   // ainda é o aviso de antes
            if (!Vision.ErrorText(f)) return "";
            if (!WinOcr.Available) return "frente";
            string msg = GameText.ReadErrorText(f);
            if (msg.Length > 0 && msg != lastErrorLogged) { lastErrorLogged = msg; Log("WoW disse: \"" + msg + "\"", LogKind.Warn); }
            string m = msg.ToLowerInvariant();
            if (m.Contains("alcance") || m.Contains("longe") || m.Contains("distante") || m.Contains("fora de")) return "alcance";   // 4.72: "fora de", "sua fre" = o fim da frase às vezes sai cortado ou trocado
            if (m.Contains("frente") || m.Contains("sua fre") || m.Contains("olhando") || m.Contains("virad") || m.Length == 0) return "frente";
            return "outro";
        }

        bool FacingError(Frame f) { return ErrorKind(f) == "frente"; }

        int rangeWalked;          // ms andados nesta puxada por causa de "Fora de alcance"
        const int HuntWalkMaxMs = 6000;   // caçando: quanto pode andar até o mob escolhido quando ainda não aprendeu a velocidade
        const int FarWalkMaxMs = 20000;   // nunca anda mais que isso atrás de um mob (depois volta pelo mesmo caminho)
        const int RangeWalkMaxMs = 15000; // "Fora de alcance" no meio da luta: anda até isso por alvo, depois larga
        DateTime lastOutSample = DateTime.MinValue;

        // Está no alcance agora? Usa o que der: o ícone do 3 fica vermelho fora de alcance (OutOfRange) e a distância
        // aprendida (learn.Reach). null = não tem como saber (sem referência do ícone e nada aprendido ainda).
        bool? InRangeNow(Frame f, Nameplate tp)
        {
            var lab = LabelOutOfRange(f);
            if (lab == true) { labelSeenRed = true; NoteOutOfRange(f, tp); return false; }
            if (lab == false && labelSeenRed) { NoteInRange(f, tp); return true; }
            bool tint = !double.IsNaN(rangeBase) && rangeBase >= 0.05 && OpenerSlot() >= 0;
            if (tint && OutOfRange(f)) { NoteOutOfRange(f, tp); return false; }
            double reach = learn.Reach;
            if (tp != null && reach > 0) return PlateDist(f, tp) <= reach * 1.03;
            if (tint) return true;
            return null;
        }

        // ---- 1.94: alcance pelo rótulo da tecla (fica vermelho fora de alcance) ----
        // Pedido de 07/12: "as que não conseguem tacar porque ainda estão longe aparecem em vermelho, como a tecla 6 ...
        // estou com um bruxo, então ele é ranged". O bruxo ataca do mais longe possível: só anda até o rótulo ficar branco.
        Dictionary<int, int> labelBase = new Dictionary<int, int>();   // vermelho que o ícone já tem parado (sem alvo)
        DateTime nextLabelBase = DateTime.MinValue, lastInSample = DateTime.MinValue;
        bool labelSeenRed;        // só confia no "branco = alcança" depois de ver o rótulo vermelho uma vez
        int rangeKeySlot = -1;    // (barra de cima ? 100 : 0) + botão, da tecla usada para medir o alcance

        // A tecla que mede o alcance: a primeira da sequência que está nas barras (1–0, -, =, F1–F4, ALT+1–8).
        string RangeKey()
        {
            var keys = new List<string>(OpenerKeys);
            keys.AddRange(SpellBook.SplitKeys(cfg.KeyAttacks));
            foreach (var k in keys) { bool top; int idx; if (Vision.KeySlot(k, out top, out idx)) return k.Trim(); }
            return null;
        }

        void MeasureLabelBase(Frame f)
        {
            var k = RangeKey();
            bool top; int idx;
            if (k == null || !Vision.KeySlot(k, out top, out idx)) { rangeKeySlot = -1; return; }
            int id = (top ? 100 : 0) + idx;
            if (id != rangeKeySlot) labelSeenRed = false;
            rangeKeySlot = id;
            if (Vision.TargetHp(f) > 0) return;      // com alvo o rótulo pode estar vermelho: mede só sem alvo
            labelBase[id] = Vision.LabelRedCount(f, top, idx);
        }

        // true = rótulo vermelho (não alcança), false = branco, null = não dá para saber.
        bool? LabelOutOfRange(Frame f)
        {
            if (rangeKeySlot < 0) return null;
            int b;
            if (!labelBase.TryGetValue(rangeKeySlot, out b)) return null;
            int red = Vision.LabelRedCount(f, rangeKeySlot >= 100, rangeKeySlot % 100);
            return red - b >= f.L(5);
        }

        void NoteInRange(Frame f, Nameplate tp)
        {
            if (tp == null || (DateTime.Now - lastInSample).TotalSeconds < 2) return;
            lastInSample = DateTime.Now;
            learn.AddIn(PlateDist(f, tp));
        }

        void NoteOutOfRange(Frame f, Nameplate tp)
        {
            if (tp == null || (DateTime.Now - lastOutSample).TotalSeconds < 2) return;
            lastOutSample = DateTime.Now;
            learn.AddOut(PlateDist(f, tp));
        }

        // Anda até o mob alvo (vira para a plaquinha dele e segura W em passos de 400 ms) até ficar no alcance.
        // Pedido de 05/12: "ele tem que se aproximar e voltar de onde ele saiu" — todo passo vai para o diário
        // de movimentos (WalkMs/TurnMs) e depois da luta e do loot o GoHome desfaz o caminho.
        // minMs: anda pelo menos isso (quando o WoW já disse "Fora de alcance" e não temos outro jeito de medir).
        // Aprende a velocidade (quanto a distância na tela cai por segundo de W).
        bool retargetOk; int retargetTick;
        bool SwitchToCloser(Frame f, Nameplate tp, ref Point? plate)
        {
            double dt = PlateDist(f, tp);
            var near = PickNameplate(f);
            if (near == null || near.IsTarget || PlateDist(f, near) > dt - 0.06) return false;
            if (Math.Abs(near.FullCx - tp.FullCx) < f.L(30) && Math.Abs(near.Cy - tp.Cy) < f.L(20)) return false;
            ClickAt(Scr(f, near.FullCx, near.Cy), false);
            ParkMouse(f);
            Wait(200);
            var g = Cap();
            if (!HostileAlive(g) || Vision.TargetHp(g) < 0.97)
            {
                // o clique não pegou um mob bom: volta para o alvo de antes (tecla "Último alvo", G)
                if (!string.IsNullOrEmpty(cfg.LastTargetKey)) { Key(cfg.LastTargetKey); Wait(150); }
                return false;
            }
            plate = new Point(near.FullCx, near.Cy);
            Log("Tem um mob mais perto na frente — troco o alvo para ele", LogKind.Action);
            return true;
        }

        bool WalkIntoRange(ref Point? plate, int maxMs, int minMs, out int walked)
        {
            walked = 0;
            StuckReset();
            double d0 = -1; int sinceD0 = 0, lost = 0, turnsInRow = 0;
            var walkStart = DateTime.Now; bool onPet = OnMyPet(CapNow());   // 4.71 (Regra 90): indo ajudar o pet, a vida DELE caindo não é motivo para parar no caminho
            while (true)
            {
                var f = CapNow();
                if (!HostileAlive(f)) return false;
                // 3.12 (pedido de 08/12: "andou com mob batendo"): levou dano andando até o mob = para e luta daqui
                if (walked > 0 && (onPet ? MeAttacked && lastMeHit > walkStart.AddMilliseconds(500) : HitSince(walkStart))) { Log("Levei dano andando até o mob — paro de andar e luto daqui", LogKind.Warn); return true; }
                if (Rooted) { Log("Preso no lugar — não dá para andar até o mob; ataco daqui", LogKind.Warn); return true; }   // 3.27
                var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp != null)
                {
                    lost = 0;
                    plate = new Point(tp.FullCx, tp.Cy);
                    int dx = tp.FullCx - f.W / 2;
                    if (Math.Abs(dx) > f.W * 0.06 && turnsInRow < 3) { Turn(f, dx, tp.Cy); turnsInRow++; d0 = -1; continue; }   // virar estraga a medida da velocidade
                    double d = PlateDist(f, tp);
                    if (d0 < 0) { d0 = d; sinceD0 = 0; }
                    else if (sinceD0 >= 1200 && d < d0) { learn.AddWalk((d0 - d) / (sinceD0 / 1000.0)); d0 = d; sinceD0 = 0; }
                }
                else if (++lost >= 2) { lost = 0; d0 = -1; if (!FaceTarget(ref plate)) return false; continue; }
                if (walked >= minMs)
                {
                    var ok = InRangeNow(f, tp);
                    if (ok == true && walked > 0 && labelSeenRed && cfg.RangeMarginMs > 0)
                    {
                        // acabou de entrar no alcance: um passinho a mais, para o mob que anda à toa não sair dele no meio do cast
                        int m = Math.Min(cfg.RangeMarginMs, 1000);
                        WalkMs(m); walked += m;
                        Log(string.Format("No alcance (rótulo da tecla {0} branco) — ataco daqui", RangeKey()), LogKind.Info);
                    }
                    if (ok == true || (ok == null && walked > 0)) return true;
                }
                if (walked >= maxMs) return false;
                // 2.12: pedido de 08/12 "não pegar o target lá de trás, tendo um na frente e ele passando reto": andando até
                // um mob longe, se aparecer outro que dá para puxar bem mais perto, troca o alvo e para na distância dele
                if (retargetOk && tp != null && ++retargetTick % 2 == 0 && SwitchToCloser(f, tp, ref plate)) { d0 = -1; continue; }
                int step = Math.Min(400, Math.Max(100, maxMs - walked));
                WalkMs(step); walked += step; sinceD0 += step; turnsInRow = 0;
                if (StuckAfterWalk(step)) return false;
            }
        }

        // "Fora de alcance" (o WoW disse) no alvo atual: anda até ele, em qualquer modo, e depois volta pelo caminho.
        // Bug de 05/12: o bot andava 1 s e a mensagem antiga na tela fazia ele esperar; com o mob longe não chegava nunca.
        bool DropIfOutOfRange(Frame f, string kind, Point? plate)
        {
            if (kind != "alcance") return false;
            // 3.69 (morte de 11/12 20:07 — "não finalizou o mob, mudou para o outro sem justificativa"): às 20:06:16,9, logo
            // depois da Sedução e de voltar ao principal (a 59%), um "Fora de alcance" da própria Sedução ainda estava na tela;
            // o bot largou o principal e foi "lutar com quem bate". Até 3 s depois de controlar o 2º mob, ignora esse aviso.
            if ((DateTime.Now - addControlledAt).TotalSeconds < 3) return false;
            // 3.27: preso (Enraizado) e fora de alcance: andar não adianta — segurava o W até 8 s sem tacar nada. Fica tacando.
            if (Rooted) { lastFaceAt = DateTime.Now; Step = "Preso — longe do mob, espero soltar"; return false; }
            // 4.01: mob fugindo do Uivo (até 11 s) — não ando atrás dele (puxava mais mobs); ele volta quando o medo quebra
            if ((DateTime.Now - howlAt).TotalSeconds < 11)
            {
                string deQue = "Mob fugindo do " + (string.IsNullOrEmpty(cfg.KeyHowl) ? "Medo" : "Uivo") + " — ";   // 4.76 (Regra 109): o Medo da vida crítica também
                if (Step != deQue + "espero ele voltar") Log(deQue + "não ando atrás dele, espero voltar", LogKind.Info);
                Step = deQue + "espero ele voltar"; lastFaceAt = DateTime.Now; return false;
            }
            NoteOutOfRange(f, Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget));
            // 3.12: alvo longe e alguém me batendo agora = é outro mob → não anda até o alvo; larga e luta com quem bate
            if (MeAttacked && (DateTime.Now - lastMeHit).TotalSeconds < 1.5)
            {
                Log("Alvo fora de alcance e outro mob me batendo — não ando com mob batendo: largo o alvo e luto com quem bate", LogKind.Warn);
                ClearTarget();
                return true;
            }
            if (rangeWalked < RangeWalkMaxMs)
            {
                if (rangeWalked == 0) Log("Fora de alcance — andando até o mob", LogKind.Action);
                Step = "Andando até o mob";
                int w;
                bool ok = WalkIntoRange(ref plate, Math.Min(8000, RangeWalkMaxMs - rangeWalked), 800, out w);
                rangeWalked += Math.Max(w, 400);
                lastFaceAt = DateTime.Now;   // a mensagem antiga continua na tela por uns segundos
                if (!HostileAlive(Cap())) return true;
                if (ok || rangeWalked < RangeWalkMaxMs) return false;
            }
            Log("Andei até o mob e ele continua fora de alcance — larguei ele", LogKind.Info);
            if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(30)));
            lastFaceAt = DateTime.Now;
            ClearTarget();
            return true;
        }

        string lastErrorLogged = "";

        // Vira para o alvo e, se estiver longe, anda até ficar no alcance. aggro = o mob já vem até a gente:
        // espera até 3 s e, se não chegou (mob que ataca de longe), vai até ele também.
        bool Approach(ref Point? plate, bool aggro, int maxWalk = -1)
        {
            Step = "Mirando no mob";
            int turns = 0;
            Nameplate tp = null; Frame f = null;
            while (true)
            {
                f = CapNow();
                if (!HostileAlive(f)) { Log("Alvo sumiu antes do ataque", LogKind.Warn); return false; }
                tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                if (tp != null)
                {
                    plate = new Point(tp.FullCx, tp.Cy);
                    int dx = tp.FullCx - f.W / 2;
                    if (Math.Abs(dx) > f.W * 0.07 && turns < 6) { Turn(f, dx, tp.Cy); turns++; continue; }
                }
                else if (turns < 6)
                {
                    turns = 6;
                    if (FaceTarget(ref plate) || aggro || !HostileAlive(Cap())) continue;
                    // 4.75 (Regra 108): puxada minha e a plaquinha dele não está em lado nenhum. Antes atacava (ou andava) às cegas e dava outra volta
                    Log("O mob que escolhi não está em lado nenhum — largo ele", LogKind.Info);
                    if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(15)));
                    ClearTarget();
                    return false;
                }
                break;
            }
            if (InRangeNow(f, tp) != false) return true;
            if (aggro)
            {
                // 3.41 (morte de 23:10, e o pedido de 08/12 "andou com mob batendo"): bruxo bate de longe — com mob batendo,
                // NÃO anda até o alvo. Espera até 6 s ele chegar; se não chegou, é que não é ele quem bate: larga e o laço
                // pega o mais perto.
                Step = "Esperando o mob chegar";
                var since = DateTime.Now; bool onPet = false;
                while (!onPet && (DateTime.Now - since).TotalSeconds < 6)
                {
                    Wait(250);
                    f = Cap();
                    if (!HostileAlive(f)) return false;
                    tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
                    if (InRangeNow(f, tp) != false) return true;
                    onPet = tp != null && (DateTime.Now - since).TotalSeconds > 1.5 && OnMyPet(f);   // sem ver a barra dele não ando às cegas
                }
                if (!onPet)
                {
                    Log("O mob selecionado não veio até mim — não ando até ele; largo e pego quem está batendo", LogKind.Info);
                    if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(20)));
                    ClearTarget();
                    return false;
                }
                // 4.71 (Regra 90; 9 vezes de 14 a 16/12, ex.: 16/12 11:42:12–11:42:57): o mob brigava só com o pet, longe de mim, e o bot ficava parado
                // esperando ele vir, largava e escolhia o mesmo de novo — até 50 s, e o pet morreu em quase todas. Ninguém bate em mim: vai até ele.
                Log("O mob está brigando só com o pet, fora do meu alcance — vou até ele ajudar", LogKind.Action);
            }
            if (pullNoWalk && !aggro)
            {
                // 3.98: escolhido fora da coleira para bater DAQUI — se não está no alcance, não anda (passagens estreitas)
                pullNoWalk = false;
                Log("Fora da coleira e o mob não está no alcance daqui — não ando até ele", LogKind.Info);
                if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(15)));
                ClearTarget();
                return false;
            }
            if (maxWalk < 0)
            {
                int need = tp != null ? learn.WalkMsFor(PlateDist(f, tp)) : -1;
                maxWalk = need > 0 ? Math.Min(FarWalkMaxMs, Math.Max(HuntWalkMaxMs, need * 3 / 2 + 2000)) : (aggro ? 10000 : farPull ? 15000 : HuntWalkMaxMs);
            }
            Log(string.Format("Mob longe — andando até ele (até {0:0} s)", maxWalk / 1000.0), LogKind.Action);
            Step = "Andando até o mob";
            int walked;
            bool ok0;
            retargetOk = !aggro && !cfg.OnlyDefend;
            try { ok0 = WalkIntoRange(ref plate, maxWalk, 0, out walked); } finally { retargetOk = false; }
            if (ok0) return true;
            if (!HostileAlive(Cap())) return false;
            Log("Não consegui chegar no mob — largando esse", LogKind.Info);
            if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(60)));
            // 4.21: não aprende mais "longe demais" (mob com barra à vista sempre vale) — só larga esse por 60 s
            ClearTarget();
            return false;
        }

        // ---------------- fight / loot ----------------

        int reapplies; DateTime debuffLowSince = DateTime.MaxValue, lastReapply = DateTime.MinValue;

        DateTime swapCheckNext = DateTime.MinValue;
        void Fight(Point? plate)
        {
            Step = "Matando o mob";
            var start = DateTime.Now;
            // 4.53 (21/12 13:59:59 e 14:41:13): atacado no meio do descanso, a conta "45 s sem subir" seguia com a vida/mana de ANTES da
            // luta e avisava leitura errada à toa (com mana/pet, ignorava a barra por 5 min). A luta encerra o descanso; depois começa outro.
            resting = false; travelWaitSince = DateTime.MinValue;
            double lastHp = 2; var lastChange = DateTime.Now; var lastDrop = DateTime.Now; bool swapped = false;
            int noBand = 0; var noBandSince = DateTime.MinValue;   // 4.57: leituras seguidas com "vida" na barra do alvo e sem a faixa do nome de inimigo
            int restarts = 0, goneCount = 0;
            DateTime sliverSince = DateTime.MaxValue; bool sliverXpChecked = false;   // 3.83: mob vivo com a barra quase vazia
            bool frameSeen = false;
            reapplies = 0; debuffLowSince = DateTime.MaxValue; channelNext = DateTime.MinValue; castBarMisses = 0; soulThisFight = false; soulAskNext = DateTime.MinValue; drainOnly = false; keepNext = DateTime.MinValue;
            // 3.59 (11/12 11:09:51: luta começou com 7% de mana → Drenar Vida, "Interrompido" no 1 e canal sem mana): começou a
            // luta com menos de 10% de mana = já começa só no 1 (mesma regra da 3.53: volta às magias quando passar de 10%)
            { double m0 = Vision.PlayerMana(CapNow()); manaOut = m0 >= 0 && m0 < 0.10; if (manaOut) Log(string.Format("Luta começando com {0:0}% de mana — só o {1} até passar de 10%", m0 * 100, cfg.KeyLoop), LogKind.Warn); }
            dangerNow = false; dangerLogged = false; meHistF.Clear(); mobHistF.Clear(); attackers = 0; TtdSec = float.NaN; TtkSec = float.NaN; Risk = 0;
            lastResortDone = false; resortRetry = false; resortTries = 0;
            int iter = 0; Frame seen = null; var aliveAt = start;
            while (true)
            {
                var f = CapNow(); if (f == seen) f = Cap(); seen = f;   // 4.61: "2 leituras seguidas" aqui são sempre 2 imagens diferentes
                double hp = Vision.TargetHp(f);
                // 3.86 (morte de 15/12 00:18): alvo amigo (pet) ou o WoW dizendo "Alvo inválido" = estou na luta errada —
                // larga o alvo na hora e volta a procurar quem está batendo (antes: 1,5 min girando e apanhando até morrer).
                // 4.30 (print de 19/12 20:36:25): o mob morreu no Drenar Vida, o alvo sumiu e a GRAMA de Feralas no lugar do quadro
                // passou por barra verde + faixa "amiga" → ESC abria o Menu do jogo e o corpo ficava sem loot (12× em 359 mobs).
                // Já estava batendo num inimigo e o "amigo" é verde (o pet é azul) sem faixa vermelha = o alvo sumiu: segue a
                // conferência de sempre (EXP → conta o mob e pega o loot; sem EXP → "Alvo perdido", sem ESC).
                if (hp > 0 && frameSeen && Vision.TargetGoneGreen(f)) hp = -1;
                if (hp > 0 && (Vision.TargetFriendly(f) || (Vision.ErrorText(f) && WinOcr.Available && GameText.ReadErrorText(f).ToLowerInvariant().Contains("lido"))))
                {
                    Log("O alvo é o meu pet/um amigo (ou \"Alvo inválido\") — largo ele e procuro quem está batendo", LogKind.Warn);
                    Shot("alvo_amigo");
                    targetLatch = false; Key("ESC"); Wait(150);
                    return;
                }
                // 4.57 (Regra 48; 20/12 15:21:13–15:23:28: 2 min 15 s parado no meio da luta, sem apertar nada e sem uma linha no log): o mob morreu no
                // Drenar Vida e o cenário no lugar da barra vazia era lido como "1% de vida". Não era "vivo" para apertar magia nem "sumiu" para contar
                // como morto, e essa volta não passa pelo limite de 150 s. Vida há mais de 1 s sem a faixa do nome de inimigo, que não cai há 4 s ou
                // que pulou para cima = o alvo sumiu (segue a conferência de sempre: EXP → conta o mob e pega o loot).
                bool enemy = hp > 0 && HostileAlive(f);
                if (enemy || hp <= 0) noBand = 0; else if (noBand++ == 0) noBandSince = DateTime.Now;
                if (frameSeen && noBand >= 3 && (DateTime.Now - noBandSince).TotalSeconds > 1 && ((DateTime.Now - lastDrop).TotalSeconds > 4 || hp > lastHp + 0.15)) hp = -1;
                // 2.11: a plaquinha só precisa ser procurada de 3 em 3 leituras (é a parte mais pesada da tela)
                if (iter++ % 3 == 0) { var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget); if (tp != null) plate = new Point(tp.FullCx, tp.Cy); }
                if (hp > 0)
                {
                    goneCount = 0; frameSeen = true; aliveAt = DateTime.Now;
                    // 3.37 (print de 09/12 21:37: 2 mobs, largou um com 25% e foi bater no de vida cheia): mob não cura 25% de
                    // uma vez — se a vida do alvo PULA para cima, o alvo mudou (Medo/Sedução no 2º, clique, TAB do WoW).
                    // Volta ao mob machucado com o "último alvo" (G) e confere; se não der, segue no que está.
                    // 3.39: +15% (era +25%: 66% → 88% às 21:50 passou batido) e volta pelo ReturnToMain (G, plaquinha, TAB)
                    if (enemy && lastHp <= 1.0 && hp > lastHp + 0.15 && DateTime.Now >= swapCheckNext)
                    {
                        swapCheckNext = DateTime.Now.AddSeconds(3);
                        // 4.57 (Regra 49; 5 das 8 trocas de 15 a 21/12): o mob tinha MORRIDO e o WoW já tinha selecionado o outro que batia em mim. O bot
                        // procurava o morto com G e 5 TABs (~2 s; o TAB pode pegar um mob que não estava na luta), não contava o mob nem o EXP e o
                        // corpo ficava para trás. Entrou EXP = morreu: conta e vai no que está batendo.
                        if (XpCameIn()) { xpRead = true; swapped = true; Log("O mob morreu e o WoW já selecionou outro — conto esse e vou no que está batendo", LogKind.Info); break; }
                        Log(string.Format("O alvo mudou no meio da luta (mob com {0:0}% virou {1:0}%) — volto ao machucado", lastHp * 100, hp * 100), LogKind.Warn);
                        if (ReturnToMain(lastHp, null)) { double back = Vision.TargetHp(Cap()); Log(string.Format("De volta ao mob com {0:0}%", back * 100), LogKind.Good); loopActiveAt = DateTime.MinValue; EnsureLoopOn(); lastChange = lastDrop = DateTime.Now; continue; }
                        Log("Não consegui voltar ao mob machucado — sigo neste", LogKind.Warn);
                        double nowT = Vision.TargetHp(Cap());
                        lastHp = nowT > 0 ? nowT : hp; lastChange = lastDrop = DateTime.Now; reapplies = 0; drainOnly = false;
                        continue;
                    }
                    if (hp < lastHp - 0.004) { lastHp = hp; lastChange = lastDrop = DateTime.Now; }
                    DeathRisk(f, hp);
                    WatchLoop(f);
                    // 1.93: atordoado/silenciado: não adianta reaplicar nem virar; silenciado = só o 1 (varinha)
                    if (HardCc || Silenced)
                    {
                        lastChange = DateTime.Now; debuffLowSince = DateTime.MaxValue;
                        if (Silenced && !HardCc && LoopOn == false && (DateTime.Now - lastSpellAt).TotalSeconds > 1.5) { Key(cfg.KeyLoop); lastSpellAt = DateTime.Now; }
                        Step = CcText + " — esperando passar";
                        if (!HardCc && UseStoneIfLow(Vision.PlayerHp(f))) continue;
                        Wait(150); continue;
                    }
                    // 1.96: "O alvo precisa estar à sua frente" vem antes de tudo (print de 07/12: a mensagem ficou na tela várias vezes)
                    string ek = ErrorKind(f);
                    if (LastResort(f)) { lastChange = DateTime.Now; continue; }      // 3.16: vida crítica sem pedra/cura. 4.75: antes de virar — o Uivo não precisa de frente, e o giro leva de 1 a 6 s
                    if (ek == "frente") { FixFacing(ref plate, cfg.KeyLoop); lastChange = DateTime.Now; continue; }
                    if (ControlAdd(f, hp)) { lastChange = DateTime.Now; continue; }  // 3.16: 2º mob → Sedução / Medo
                    if (WarlockFight(f, hp)) { lastChange = DateTime.Now; continue; }
                    // o 3 e o 2 têm que estar SEMPRE no mob: confere tecla por tecla e reaplica a que saiu
                    var missing = MissingNow(Vision.TargetDebuffSigs(f), Vision.PlayerHp(f));   // 3.42: sem o 4 com a vida baixa
                    DebuffKeys = DebuffSeq; DebuffsOn = DebuffSeq.Where(k => !missing.Contains(k)).ToArray();
                    if (missing.Count > 0) { if (debuffLowSince == DateTime.MaxValue) debuffLowSince = DateTime.Now; }
                    else debuffLowSince = DateTime.MaxValue;
                    if (debuffLowSince != DateTime.MaxValue && (DateTime.Now - debuffLowSince).TotalSeconds > 1.0
                        && hp > 0.25 && (DateTime.Now - lastReapply).TotalSeconds > 4 && reapplies < 8)   // 3.39: era 12% (relançava a Corrupção a 14% e 3%)
                    {
                        lastReapply = DateTime.Now; debuffLowSince = DateTime.MaxValue; reapplies++;
                        Log("Não está no mob: " + string.Join(" e ", missing.Select(SN).ToArray()) + " — aplicando de novo", LogKind.Action);
                        foreach (var k in missing) if (!NextSpell(k)) break;
                        loopActiveAt = DateTime.MinValue;
                        EnsureLoopOn();
                        lastChange = DateTime.Now;
                        Wait(150); continue;
                    }
                    // 3.42: religa em 1 s (era 3 s: depois de cada canal ficava parado) — nunca no meio de uma conjuração
                    if (LoopOn == false && (DateTime.Now - lastSpellAt).TotalSeconds > 1 && !Vision.Casting(f) && !ChannelReady(f, hp))
                    {
                        Log(SN(cfg.KeyLoop) + " desligou — ligando de novo", LogKind.Warn);
                        EnsureLoopOn();
                        lastChange = DateTime.Now;
                    }
                    if (ek.Length == 0) ek = ErrorKind(f);
                    if (DropIfOutOfRange(f, ek, plate))
                    {
                        if (targetDroppedAt > aliveAt) return;
                        // 4.78 (Regra 116): não fui eu que larguei: o mob que fugia com um fio de vida morreu enquanto eu andava ou virava atrás dele. A luta acabava
                        // aqui, sem contar o mob nem pegar o loot (8 vezes em 92 min simulados com mob que foge). A conferência de sempre, acima, decide
                        lastChange = DateTime.Now; continue;
                    }
                    if (ek == "frente")
                    {
                        FixFacing(ref plate, cfg.KeyLoop);
                        lastChange = DateTime.Now;
                    }
                    else if ((DateTime.Now - lastChange).TotalSeconds > 3)
                    {
                        if (++restarts > 5)
                        {
                            Log("5 tentativas e o mob não perde vida — largo ele e procuro outro que esteja atacando", LogKind.Warn);
                            if (plate.HasValue) badSpots.Add(new KeyValuePair<Point, DateTime>(plate.Value, DateTime.Now.AddSeconds(30)));
                            ClearTarget(); return;
                        }
                        Log("O mob não está perdendo vida — virando de frente pra ele", LogKind.Warn);
                        FaceTarget(ref plate);
                        if (LoopOn != true) { loopActiveAt = DateTime.MinValue; EnsureLoopOn(); }
                        lastChange = DateTime.Now;
                    }
                }
                else if (++goneCount >= 2)
                {
                    if (targetDroppedAt > aliveAt) return;   // 4.66: fui eu que larguei (longe, com outro me batendo): sem esperar 3 s pelo EXP de um mob que não morreu
                    bool frame = Vision.TargetFramePresent(f);
                    // 3.83 (pedido de 14/12: "com 2 mobs ele para de matar quando a barra da vida do mob quase some, não finaliza e
                    // vai para o outro"; 13/12 07:27:36: mob a 8%, a barra fina não foi lida → "Mob morto!", sem EXP, e foi para o
                    // 2º mob). Quadro do alvo AINDA com a faixa do nome (morto a faixa fica cinza) e sem o "Morto" na barra = vivo
                    // com um fiapo de vida: continua batendo (até 6 s; se entrar EXP nesse meio, morreu).
                    if (frameSeen && frame && !Vision.TargetCorpseFrame(f) && lastHp <= 0.35 && (DateTime.Now - sliverSince).TotalSeconds < 6)
                    {
                        if (sliverSince == DateTime.MaxValue)
                        {
                            sliverSince = DateTime.Now;
                            Log("A barra do mob quase sumiu mas ele ainda está vivo (sem \"Morto\" no quadro) — sigo batendo até morrer", LogKind.Info);
                        }
                        if ((DateTime.Now - sliverSince).TotalSeconds > 1.5 && !sliverXpChecked)
                        {
                            sliverXpChecked = true;
                            long x0 = Xp; ReadXp();
                            if (Xp > x0) { xpRead = true; break; }
                        }
                        // 4.53: com o Drenar Vida/Alma ainda na tela, o próximo tique termina o mob — o 1 aqui só cortava o canal
                        if (LoopOn != true && Vision.ChannelBar(f) < 0) { loopActiveAt = DateTime.MinValue; EnsureLoopOn(); }
                        goneCount = 1;
                        Wait(120);
                        continue;
                    }
                    if (frameSeen && (lastHp <= 0.35 || frame)) break;      // died
                    // 1.79: antes de desistir, confere se entrou EXP (chat, "EXP" roxo ou barra) — se entrou, o mob MORREU
                    // e conta como kill (antes virava "Alvo perdido" e o mob/EXP não eram contados)
                    long xp0 = Xp;
                    ReadXp();
                    if (Xp > xp0) { xpRead = true; Log("O alvo sumiu da tela, mas entrou EXP — contei como mob morto", LogKind.Info); break; }
                    Log("Alvo perdido", LogKind.Warn);
                    Shot("alvo_perdido");
                    return;
                }
                if ((DateTime.Now - start).TotalSeconds > 150) { Log("Luta passou de 150 s — largando", LogKind.Warn); ClearTarget(); return; }
                Wait(80);   // 2.11: era 150 ms
            }

            Kills++; LastProgress = DateTime.Now; killAt = DateTime.Now; killsSinceSoul++;
            bool alreadyRead = xpRead; xpRead = false;
            lock (killTimes) killTimes.Add(DateTime.Now);
            DebuffsOn = new string[0];
            RecordFightCost();
            Log("Mob morto! (" + Kills + ")", LogKind.Good);
            petHist.Clear(); lastPetHit = DateTime.MinValue; meHist.Clear(); lastMeHit = DateTime.MinValue; lastMeHitStrong = DateTime.MinValue;   // a vida que o pet perdeu nessa luta não conta como "atacado de novo"
            if (!alreadyRead) ReadXpAsync();   // 3.14b: em paralelo com o loot
            ownActionAt = DateTime.MinValue;   // o nosso morreu: mob machucado agora é de outro (ou vem bater em nós)
            if (swapped)
            {
                // 4.57 (Regra 49): igual ao 2º mob da Sedução (NextControlledAdd): o corpo fica para a volta do loot e a luta seguinte começa já
                if (cfg.AutoLoot && WinOcr.Available && !BagFull) LeaveCorpse();
                addControlledAt = DateTime.MinValue;
                var done = closeFight; closeFight = null;
                if (done != null) done(1500);
                Attack(null, true);
                return;
            }
            // 3.64 (pedido de 11/12 18:07 "arrume outra maneira" para o loot): no vídeo das 16:54, 5 dos 8 corpos deixados para
            // depois eram de luta com 2 mobs — o principal ficava para depois e a busca com G só acha o ÚLTIMO inimigo (o 2º),
            // então o 1º se perdia. Agora, se o 2º mob está preso (Sedução/Medo nos últimos 30 s) e ninguém está batendo em
            // mim, pego o loot do principal ANTES (G + F, poucos segundos) e só depois vou no 2º.
            mainLootedFirst = false;
            // 3.65 (vídeo 18:14–18:16): às 18:14:40 o 2º mob estava no MEDO (a Sedução não estava pronta), vida 42%, mana 34% —
            // foi pegar o loot (6 s, e nem pegou), o mob voltou do Medo e a luta seguinte começou com 43% de vida. Agora só pega
            // antes se o 2º está na SEDUÇÃO há menos de 10 s (ela segura ~15 s) e com vida ≥ 60% e mana ≥ 30%.
            var lf = CapNow(); double lme = Vision.PlayerHp(lf), lmn = Vision.PlayerMana(lf);
            // 3.83 (pedido de 14/12: "se matou, pega o loot, depois vai para o outro — não deixamos loot para trás"): com o 2º na
            // SEDUÇÃO, pega antes com vida ≥ 45% e mana ≥ 20% (era 60%/30%) e Sedução até 12 s (era 10). No MEDO continua não
            // (3.65: ele volta do Medo no meio do loot).
            if (cfg.AutoLoot && addSeduced && (DateTime.Now - addControlledAt).TotalSeconds <= 12 && !MeAttacked && lme >= 0.45 && lmn >= 0.20)
            {
                Log("O 2º mob está preso — pego o loot deste antes de ir nele", LogKind.Action);
                Loot(plate); mainLootedFirst = true;
            }
            if (NextControlledAdd()) return;
            if (cfg.AutoLoot && !mainLootedFirst) Loot(plate);
        }

        // 3.59 (pedido de 11/12 11:10, print: o Ogro morreu e o Brutamontes ficou na Sedução, sem o bot nem o pet baterem):
        // ao matar o principal, o "mob machucado agora é de outro" fazia ele esperar o seduzido acordar e vir bater (~5 s ou
        // mais). Se um 2º mob levou Sedução/Medo nos últimos 30 s, ele é nosso: seleciona a plaquinha dele (machucada, ou a
        // mais perto de mim), manda o pet atacar (SHIFT+F1) e ataca. O corpo do 1º fica para depois.
        bool NextControlledAdd()
        {
            if ((DateTime.Now - addControlledAt).TotalSeconds > 30) return false;
            addControlledAt = DateTime.MinValue;
            var f = Cap();
            var av = Avoid; av.Inflate(f.L(70), f.L(20));
            int full = f.L(Ref.NpWidth);
            // 4.29: com a vida cheia e longe pode ser um mob que não estava na luta — só vale machucado ou perto de mim
            // (≤ 0,23, o limite do "colado"); na Sedução ele fica parado onde dormiu. Se o assustado voltar, a defesa normal pega.
            var np = Vision.FindNameplates(f).Where(n => n.Cy > f.H * 0.30 && PlateDist(f, n) < 0.40 && !av.Contains(Scr(f, n.FullCx, n.Cy))
                    && (addSeduced || (n.X1 - n.X0 + 1) < full * 0.85 || PlateDist(f, n) <= HowlDistMax))
                .OrderBy(n => (n.X1 - n.X0 + 1) < full * 0.85 ? 0 : 1).ThenBy(n => PlateDist(f, n)).FirstOrDefault();
            if (np == null) { Log("O 2º mob não está machucado nem perto de mim — sigo normal", LogKind.Info); return false; }
            ClickAt(Scr(f, np.FullCx, np.Cy), false);
            ParkMouse(f);
            Wait(220);
            if (!HostileAlive(Cap())) { ClearTarget(); return false; }
            Log("Principal morto — agora o 2º mob (o da Sedução/Medo)", LogKind.Action);
            if (cfg.AutoLoot && WinOcr.Available && !mainLootedFirst) LeaveCorpse();
            if (!string.IsNullOrEmpty(cfg.KeyPetAttack) && Vision.PetHp(Cap()) > 0)
            {
                Key(cfg.KeyPetAttack);
                Log("Pet: atacar o 2º mob (" + cfg.KeyPetAttack + ")", LogKind.Action);
            }
            var close = closeFight; closeFight = null;
            if (close != null) close(1500);   // 4.29: o aprendizado do 1º acaba aqui (a espera do EXP é a mesma que o Attack já fazia)
            Attack(null, true);
            return true;
        }

        // 1.87: resumo ao parar — o que rendeu e o que custou (para o usuário comparar caçadas e lugares)
        // 4.25: o que o aviso/status mostra além dos números da tela
        public string ExtraReport()
        {
            var parts = new List<string>();
            if (lifeTaps > 0) parts.Add(lifeTaps + " Conversão de Vida(s)");
            if (StonesUsed > 0) parts.Add(StonesUsed + " pedra(s) usada(s)");
            if (StonesMade > 0) parts.Add(StonesMade + " pedra(s) criada(s)");
            if (FunnelsUsed > 0) parts.Add(FunnelsUsed + " Funil de Vida");
            if (SoulsDrained > 0) parts.Add(SoulsDrained + " fragmento(s) de alma");
            if (Drops > 0) parts.Add(Drops + " queda(s) do servidor");
            return parts.Count == 0 ? null : string.Join(" · ", parts.ToArray());
        }
        string HuntReport()
        {
            double h = Elapsed.TotalHours;
            if (h < 1.0 / 60) return null;
            var parts = new List<string>();
            parts.Add(string.Format("{0:0} mobs/h · {1:N0} EXP/h", Kills / h, Xp / h));
            if (Kills > 0) parts.Add(string.Format("{0:0} s por mob (com descanso)", Elapsed.TotalSeconds / Kills));
            if (Copper > 0 || Items > 0) parts.Add(History.Money(Copper) + " · " + Items + " itens");
            if (LootMissed > 0) parts.Add(LootMissed + " corpo(s) sem loot");
            if (lifeTaps > 0) parts.Add(lifeTaps + " Conversão de Vida(s)");
            if (StonesUsed > 0) parts.Add(StonesUsed + " pedra(s)");
            if (StonesMade > 0) parts.Add(StonesMade + " pedra(s) criada(s)");
            if (FunnelsUsed > 0) parts.Add(FunnelsUsed + " Funil de Vida");
            if (SoulsDrained > 0) parts.Add(SoulsDrained + " fragmento(s) de alma");
            if (Deaths > 0) parts.Add(Deaths + " morte(s)");
            if (Drops > 0) parts.Add(Drops + " queda(s) do servidor");
            return "Resumo: " + string.Join(" · ", parts.ToArray());
        }

        // ---------------- Classe e magias (1.88) ----------------
        sealed class BuffSpell { public string Name, Key; public Bitmap Icon; public int Cast; }
        readonly List<BuffSpell> buffList = new List<BuffSpell>();
        readonly Dictionary<string, DateTime> buffRetry = new Dictionary<string, DateTime>();
        readonly Dictionary<string, int> keyCast = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // tecla → tempo de conjurar (ms)
        int finisherEvery = 3;
        string finisherName = "Drenar Alma";   // 1.95: o "Fim do mob" pode ser o Drenar Vida

        // grade de ícones na tela (/nvs icones ou automática ao dar /reload): recorta e guarda
        void ReadIconGrid(Frame f)
        {
            if (DateTime.Now < nextGridRead || !SpellBook.GridVisible(f)) return;
            nextGridRead = DateTime.Now.AddSeconds(3);
            int n = SpellBook.ReadGrid(f);
            if (n <= 0) return;
            IconsSaved += n; IconsSavedAt = DateTime.Now;
            Log("Guardei " + n + " ícones de magias do WoW (Classe e magias)", LogKind.Good);
            SpellBook.ForgetMissing();
            SpellBook.UpdateNeedIcons(cfg);
        }

        void LoadSpellSetup()
        {
            buffList.Clear(); buffRetry.Clear(); keyCast.Clear(); keyName.Clear(); finisherEvery = cfg.DrainSoulEvery; finisherName = "Drenar Alma"; lifeName = "Drenar Vida";
            if (!string.IsNullOrEmpty(Beacon.LastWowDir) && cfg.WowDir != Beacon.LastWowDir) { cfg.WowDir = Beacon.LastWowDir; cfg.Save(); }
            var game = SpellBook.Load(SpellBook.WowDirs(cfg));
            SpellBook.UpdateNeedIcons(cfg, game);
            var all = Catalog.Merge(game);
            if (string.IsNullOrEmpty(cfg.ClassSel)) return;
            ClassData cd;
            all.TryGetValue(cfg.ClassSel, out cd);
            if (cd == null) { Log("Classe e magias: ainda não li a lista do " + SpellBook.NameOf(cfg.ClassSel) + " (dê /reload no WoW com o addon NvsBeacon)", LogKind.Info); return; }
            // 4.04 (pedido de 15/12 21:18: "o Uivo, que tinha atalho, quando abri não tinha mais"): o config.ini dele às 21:17
            // estava com Canalizar (ALT+2), Conversão de Vida (5), Criar pedra (ALT+6) e Pet (ALT+3) VAZIOS, mas a lista de
            // magias (SpellBinds) inteira — as teclas que o bot usa só eram copiadas da lista quando a caixa de magias abria.
            // Agora toda vez que a caçada começa a lista é a fonte: copia as teclas dela (o mesmo "Aplicar" da caixa).
            try
            {
                string before = cfg.KeyChannel + "|" + cfg.KeyLifeTap + "|" + cfg.KeyMakeStone + "|" + cfg.KeyPet + "|" + cfg.KeyHowl + "|" + cfg.KeyControl;
                SpellBook.Apply(cfg, cfg.ClassSel, cd, true);
                string after = cfg.KeyChannel + "|" + cfg.KeyLifeTap + "|" + cfg.KeyMakeStone + "|" + cfg.KeyPet + "|" + cfg.KeyHowl + "|" + cfg.KeyControl;
                if (after != before) { cfg.Save(); Log("Teclas das magias conferidas com a lista da aba Classe (algumas estavam vazias e voltaram)", LogKind.Info); }
            }
            catch { }
            // 3.21/3.23: as teclas do Drenar Alma e do Drenar Vida saem das magias ligadas em "Fim do mob" (pelo nome da magia),
            // sem depender do que estava gravado antes (a 3.21 podia trocar uma pela outra em config antiga)
            {
                string soulK = null, lifeK = null; bool anyFin = false;
                foreach (var kv in SpellBook.Binds(cfg, cfg.ClassSel))
                {
                    if (kv.Value.Value.Length == 0) continue;
                    var e = SpellBook.Find(cd, kv.Key); if (e == null) continue;
                    // 3.26: Drenar Vida marcado como "Emergência" também vale (print de 09/12)
                    if ((kv.Value.Key == SpellRole.Emergency || kv.Value.Key == SpellRole.Channel) && SpellBook.IsDrainLife(e.Name)) { if (lifeK == null) lifeK = kv.Value.Value; anyFin = true; continue; }   // 3.39: + Canalizar
                    if (kv.Value.Key != SpellRole.Finisher) continue;
                    anyFin = true;
                    if ((e.Name ?? "").IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0) { if (soulK == null) soulK = kv.Value.Value; }
                    else if (lifeK == null) lifeK = kv.Value.Value;
                }
                if (anyFin) { cfg.KeyDrainSoul = soulK ?? ""; cfg.KeyDrainLife = lifeK ?? ""; }
            }
            var used = new List<string>();
            foreach (var kv in SpellBook.Binds(cfg, cfg.ClassSel))
            {
                var e = SpellBook.Find(cd, kv.Key);
                string key = kv.Value.Value;
                if (e == null || key.Length == 0 || kv.Value.Key == SpellRole.None) continue;
                keyCast[key] = e.Top.Cast;
                if (!keyName.ContainsKey(key)) keyName[key] = e.Name;   // 4.02: o Ao vivo fala o nome da magia
                used.Add(key + " " + e.Name + " (" + SpellBook.RoleNames[(int)kv.Value.Key] + ")");
                if (kv.Value.Key == SpellRole.Buff)
                {
                    var ic = SpellBook.Icon(e);
                    Bitmap mine = null;
                    if (ic != null) try { lock (ic) mine = new Bitmap(ic); } catch { }   // cópia só do bot (a tela desenha a original)
                    if (mine != null) buffList.Add(new BuffSpell { Name = e.Name, Key = key, Icon = mine, Cast = e.Top.Cast });
                    else Log("Buff " + e.Name + ": ainda não tenho o ícone — digite /nvs icones no WoW com o bot parado", LogKind.Warn);
                }
                // 3.21: o nome vem da tecla certa (antes: o último "Fim do mob" da lista — Drenar Vida no nome com a tecla do
                // Drenar Alma fazia o bot achar que não era alma e drenar sem olhar o máximo de 14)
                if (kv.Value.Key == SpellRole.Finisher && key == cfg.KeyDrainSoul) finisherName = e.Name;
                if ((kv.Value.Key == SpellRole.Finisher || kv.Value.Key == SpellRole.Emergency) && key == cfg.KeyDrainLife) lifeName = e.Name;
            }
            if (finisherName.IndexOf("alma", StringComparison.OrdinalIgnoreCase) < 0) finisherEvery = 1;
            channelName = "a magia " + cfg.KeyChannel;
            foreach (var kv in SpellBook.Binds(cfg, cfg.ClassSel))
                if (kv.Value.Key == SpellRole.Channel && kv.Value.Value == cfg.KeyChannel) { var e = SpellBook.Find(cd, kv.Key); if (e != null) channelName = e.Name; }
            if (used.Count > 0) Log("Magias (" + SpellBook.NameOf(cfg.ClassSel) + "): " + string.Join(" · ", used.ToArray()), LogKind.Info);
        }
        string lifeName = "Drenar Vida";
        // 4.02 (pedido de 15/12 21:00: "em vez de chamarmos de skills 4, 3, 2... chamar elas pelo nome"): nome da magia da tecla
        readonly Dictionary<string, string> keyName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string SN(string key)
        {
            string n;
            if (string.IsNullOrEmpty(key)) return "a magia";
            return keyName.TryGetValue(key, out n) && !string.IsNullOrEmpty(n) ? n : "a tecla " + key;
        }

        int CastMs(string key) { int c; return keyCast.TryGetValue(key ?? "", out c) ? c : -1; }

        // ---------------- fragmentos de alma e Pedra de Vida (1.92) ----------------
        public volatile int Shards = -1;          // número em cima do botão de invocar o pet (marcado com F8)
        DateTime nextShardRead = DateTime.MinValue;
        bool stoneHave = true;                    // começa achando que tem; usou ou não curou = não tem
        DateTime makeStoneNext = DateTime.MinValue;

        void ReadShards(Frame f)
        {
            // 4.49 (Regra 27): primeiro o addon (número exato, não precisa do F8); sem ele, o número em cima do botão do pet por imagem
            int s = Beacon.Souls(f);
            if (s >= 0) { AcceptShards(s); return; }
            if (!cfg.HasPetSlot) return;
            int n = GameText.ReadButtonCount(f, cfg.PetSlotX, cfg.PetSlotY);
            if (n >= 0) AcceptShards(n);
        }

        // 3.20: as almas só caem quando algo gasta (Pedra de Vida, invocar pet, você usando no jogo). Uma leitura que cai
        // mais de 1 de repente (14 → 4: o OCR perdeu o "1") é ignorada até se repetir em 3 leituras com 10 s+ entre a 1ª e a última.
        int lowRead = -1, lowCount; DateTime lowSince;
        void AcceptShards(int n)   // 4.49: o número do addon também passa por aqui — uma queda de repente (logo depois de um /reload) não vale na hora
        {
            if (Shards >= 0 && n < Shards - 1)
            {
                if (n != lowRead) { lowRead = n; lowCount = 0; lowSince = DateTime.Now; }
                lowCount++;
                if (lowCount < 3 || (DateTime.Now - lowSince).TotalSeconds < 10) return;
            }
            lowRead = -1; lowCount = 0;
            if (n != Shards && Shards >= 0 && state == RunState.Running) Log("Fragmentos de alma: " + n + "/" + MaxShards, LogKind.Info);
            Shards = n;
        }

        // Cria a Pedra de Vida: só FORA de luta, sem pedra, com fragmento de alma (ou sem saber quantos tem).
        // ---- 1.94: abrir itens da bolsa (mariscos, bolsinhas, caixas de saque) ----
        // Pedido de 07/12: "achar um jeito de abrir esses itens que são de abrir … de 15 em 15 minutos, sem luta".
        // Não precisa abrir a bolsa (B): o addon NvsBeacon olha a bolsa sozinho, deixa pronto o "/use" do próximo item
        // que abre (cofre trancado fica de fora) na tecla cfg.KeyOpenBag e mostra no 5º quadradinho quantos faltam.
        DateTime nextOpenBag = DateTime.MinValue;
        bool OpenBagItems(Frame f)
        {
            if (!cfg.OpenBag || string.IsNullOrEmpty(cfg.KeyOpenBag) || DateTime.Now < nextOpenBag || InCombat || UnderAttack || HostileAlive(f)) return false;
            nextOpenBag = DateTime.Now.AddMinutes(Math.Max(1, cfg.OpenBagEveryMin));
            MapPos bp; double bf;
            Beacon.Read(f, out bp, out bf);
            if (!Beacon.BagKnown)
            {
                // 4.47 (Regra 23): o 5º quadradinho nunca chega — a parte do addon que conta e abre os itens fica desligada desde a 4.42
                // (NvsExtras). Antes dizia "addon antigo, dê /reload" a cada 10 min, o que não resolvia. Agora avisa a verdade 1 vez por hora.
                WarnOnce("bagaddon", "Abrir itens da bolsa: não funciona com o addon atual (a parte do addon que abre os itens está desligada desde a 4.42) — nada vai ser aberto; pode desligar em Ajustes → Saque e bolsa", 3600);
                nextOpenBag = DateTime.Now.AddMinutes(60);
                return false;
            }
            if (!Beacon.OpenBound)
            {
                WarnOnce("bagkey", "Abrir itens da bolsa: a tecla " + cfg.KeyOpenBag + " ainda não está ligada no WoW — dê /reload", 600);
                nextOpenBag = DateTime.Now.AddMinutes(1);
                return false;
            }
            if (Beacon.OpenCount <= 0) return false;
            Step = "Abrindo itens da bolsa";
            Log(string.Format("Abrindo {0} item(ns) da bolsa (tecla {1})", Beacon.OpenCount, cfg.KeyOpenBag), LogKind.Action);
            int opened = 0, stuck = 0;
            for (int i = 0; i < 40 && Beacon.OpenCount > 0; i++)
            {
                if (Beacon.FreeSlots == 0) { Log("Bolsa sem espaço — parei de abrir (o que sai do item não cabe)", LogKind.Warn); break; }
                int before = Beacon.OpenCount;
                Key(cfg.KeyOpenBag);
                var end = DateTime.Now.AddMilliseconds(2500);
                while (DateTime.Now < end)
                {
                    Wait(250);
                    var g = Cap();
                    if (UnderAttack || HostileAlive(g)) { Log("Atacado abrindo a bolsa — luto primeiro (abro o resto depois)", LogKind.Warn); nextOpenBag = DateTime.Now.AddSeconds(30); return true; }
                    Beacon.Read(g, out bp, out bf);
                    if (Beacon.OpenCount < before) break;
                }
                if (Beacon.OpenCount < before) { opened++; stuck = 0; Wait(400); continue; }
                if (++stuck >= 2)
                {
                    Log("O item não abriu (talvez a janela de saque ficou aberta — ligue o \"Saque automático\" no WoW)", LogKind.Warn);
                    break;
                }
            }
            if (opened > 0) Log(string.Format("Abri {0} item(ns) da bolsa · {1} espaço(s) livre(s)", opened, Math.Max(0, Beacon.FreeSlots)), LogKind.Good);
            return true;
        }

        bool MakeStone(Frame f)
        {
            if (DateTime.Now >= nextStoneRead && !InCombat) { nextStoneRead = DateTime.Now.AddSeconds(20); CheckStone(f, true); }
            if (string.IsNullOrEmpty(cfg.KeyMakeStone) || stoneHave || DateTime.Now < makeStoneNext || InCombat || UnderAttack) return false;
            // 4.53 (REGRA dele de 21/12: "ALT+7 é para usar a pedra, e não para criar; se você tem pedra, ela aparece lá; se não tem, ela
            // não aparece — e isso quer dizer que tem que fazer uma"): quem decide é o número em cima do botão da pedra
            if (StoneCount(f) > 0) { stoneHave = true; stoneSlotWrong = false; return false; }
            if (DateTime.Now >= nextShardRead) { nextShardRead = DateTime.Now.AddSeconds(10); ReadShards(f); }
            if (Shards == 0) { WarnOnce("noshard", "Sem fragmento de alma para criar a Pedra de Vida — use Drenar Alma no fim dos mobs (papel \"Fim do mob\").", 300); return false; }
            Step = "Criando a Pedra de Vida";
            Log("Sem Pedra de Vida — criando outra (tecla " + cfg.KeyMakeStone + (Shards > 0 ? ", " + Shards + " almas" : "") + ")", LogKind.Action);
            WaitGcd();
            int s0 = Shards; bool began = false;
            Key(cfg.KeyMakeStone); lastSpellAt = DateTime.Now;
            int cast = CastMs(cfg.KeyMakeStone);
            var end = DateTime.Now.AddMilliseconds(Math.Max(3500, cast + 800));
            bool shown = false;
            while (DateTime.Now < end)
            {
                Wait(250);
                var g = Cap();
                if (UnderAttack) { Log("Atacado criando a pedra — luto primeiro", LogKind.Warn); makeStoneNext = DateTime.Now.AddSeconds(5); return true; }
                if (StoneCount(g) > 0) { shown = true; break; }   // 4.53: a pedra apareceu no botão = criada
                if (Vision.Casting(g)) { began = true; continue; }   // 4.53: está conjurando — um aviso de antes ainda na tela não quer dizer nada
                if (Vision.ErrorText(g))
                {
                    string m = WinOcr.Available ? GameText.ReadErrorText(g).ToLowerInvariant() : "";
                    // "você já tem" / "não pode carregar mais" = já tem pedra; sem reagente = sem alma
                    if (m.Contains("já") || m.Contains("mais") || m.Contains("carreg"))
                    {
                        if (!began) CastRefused();
                        int have = StoneCount(g);
                        stoneHave = have != 0;   // 4.53: com o botão em 0 não conta com ela na emergência (a tecla não usa a pedra da bolsa)
                        // 3.84 (print de 14/12 20:55, nível 41): o WoW diz "já tem", mas o botão da pedra mostra 0/apagado e eu não usei
                        // pedra — a pedra da bolsa é OUTRA (a criação subiu de nível e virou "Pedra de Vida Maior"); o botão ainda
                        // aponta para a antiga. Antes: "em recarga" → espera → "não tenho" → cria → "já tem" → espera… parado.
                        if (have == 0 || have < 0 && (DateTime.Now - stoneUsedAt).TotalMinutes > 2.5 && StoneCooling(g))
                        {
                            stoneSlotWrong = true; stoneCdUntil = DateTime.MinValue; makeStoneNext = DateTime.Now.AddMinutes(10);
                            WarnOnce("stoneslot", "O WoW diz que já tenho Pedra de Vida, mas o botão " + cfg.KeyStone + " mostra 0 — a pedra da bolsa é de outro nível. No WoW: arraste a Pedra de Vida da bolsa para o botão " + cfg.KeyStone + ". Até lá não espero pela pedra (sigo caçando).", 600);
                            return true;
                        }
                        if (StoneCooling(g)) stoneCdUntil = DateTime.Now.AddMinutes(2);
                        Log("O WoW diz que já tenho a Pedra de Vida", LogKind.Info); return true;
                    }
                    if (m.Contains("fragment") || m.Contains("reagente") || m.Contains("alma")) { if (!began) CastRefused(); Shards = 0; Log("Sem fragmento de alma para a Pedra de Vida", LogKind.Warn); makeStoneNext = DateTime.Now.AddMinutes(2); return true; }
                    // 3.58: 11/12 10:38 "sem mana suficiente" era contado como "já tenho a pedra" → ficou esperando a recarga de uma
                    // pedra que não existia. Sem mana = continua sem pedra; tenta de novo em 20 s (o descanso enche a mana).
                    // 4.67 (Regra 79): recusa por mana também não levanta — sem o CastRefused ele apertava o X de novo e descansava em pé (como na Regra 55)
                    if (m.Contains("mana")) { if (!began) CastRefused(); makeStoneNext = DateTime.Now.AddSeconds(20); Log("Sem mana para criar a Pedra de Vida — tento de novo quando a mana subir", LogKind.Info); return true; }
                    // 4.53 (21/12 16:50:44): "você não pode fazer isso em movimento" virava "conto como se já tivesse uma" e ele caçou 4 min
                    // sem pedra, achando que tinha. Movimento = tenta de novo parado; outro erro com o botão em 0 = continua sem pedra.
                    bool moving = m.Contains("movimento");
                    if ((DateTime.Now - lastSpellAt).TotalSeconds > 1 && (moving || StoneCount(g) == 0))
                    {
                        int again = ++stoneFails >= 3 ? 120 : moving ? 3 : 15;
                        makeStoneNext = DateTime.Now.AddSeconds(again);
                        Log("O WoW não deixou criar a pedra" + (m.Trim().Length > 0 ? ": \"" + m.Trim() + "\"" : "") + " — continuo sem pedra e tento de novo em " + again + " s", LogKind.Info);
                        return true;
                    }
                    // 3.22: outro erro (o OCR não leu o "já tem"): o mais comum é já ter a pedra — conta como tendo, confere em 10 min
                    if ((DateTime.Now - lastSpellAt).TotalSeconds > 1) { stoneHave = true; makeStoneNext = DateTime.Now.AddMinutes(10); Log("O WoW não deixou criar a pedra" + (m.Length > 0 ? ": \"" + m + "\"" : "") + " — conto como se já tivesse uma", LogKind.Info); return true; }
                }
            }
            // 4.53: só vale "criada" se ela aparecer no botão (ou se não der para ler o número)
            if (!shown && StoneCount(Cap()) == 0)
            {
                Wait(400);
                if (StoneCount(Cap()) == 0)
                {
                    int again = ++stoneFails >= 3 ? 120 : 5;
                    makeStoneNext = DateTime.Now.AddSeconds(again);
                    Log("Apertei " + cfg.KeyMakeStone + " mas a Pedra de Vida não apareceu no botão " + cfg.KeyStone + " — tento de novo em " + again + " s", LogKind.Warn);
                    return true;
                }
            }
            stoneHave = true; stoneSlotWrong = false; stoneFails = 0; StonesMade++;
            ReadShards(Cap());
            Log("Pedra de Vida criada" + (Shards >= 0 ? " (" + Shards + " almas)" : ""), LogKind.Good);
            return true;
        }
        public int StonesMade;
        int stoneFails;   // 4.53: tentativas seguidas de criar a pedra que não deram certo

        // 3.24 (morte de 09/12, 18:30): ao dar Iniciar ele ACHAVA que tinha pedra (o botão ALT+7 mostrava 0) — nunca criou
        // e, na hora H, apertou 3 vezes uma pedra que não existia. Agora lê o número em cima do botão da pedra (como as almas).
        // -1 = não deu para ler.
        public int StoneCount(Frame f)
        {
            bool top; int idx;
            if (f == null || string.IsNullOrEmpty(cfg.KeyStone) || !Vision.KeySlot(cfg.KeyStone, out top, out idx)) return -1;
            int d = Vision.SlotDigit(f, top, idx);   // 4.53: a pedra é 0 ou 1, e o OCR do Windows não lê um algarismo sozinho
            if (d >= 0) return d;
            var sc = Vision.SlotCenter(f, top, idx);
            return GameText.ReadButtonCount(f, f.RefX(sc.X, Anchor.Center), f.RefY(sc.Y));
        }
        DateTime nextStoneRead = DateTime.MinValue;
        void CheckStone(Frame f, bool say)
        {
            int n = StoneCount(f);
            if (n < 0) return;
            if (n > 0) stoneSlotWrong = false;   // 3.84: o botão voltou a mostrar a pedra
            if (n == 0 && stoneSlotWrong) return;
            if (n == 0 && stoneHave) { stoneHave = false; makeStoneNext = DateTime.MinValue; if (say) Log("Sem Pedra de Vida na bolsa (o botão " + cfg.KeyStone + " mostra 0) — crio uma fora de luta", LogKind.Warn); }
            else if (n > 0 && !stoneHave) { stoneHave = true; if (say) Log("Pedra de Vida na bolsa (" + n + ")", LogKind.Good); }
        }

        // ---------------- bruxo (1.87) ----------------
        // Tudo só com a tecla preenchida em Ajustes → Bruxo (vazio = desligado). Nada disso puxa mob nem anda.
        DateTime emergNext = DateTime.MinValue;
        DateTime lifeTapNext = DateTime.MinValue, stoneNext = DateTime.MinValue, funnelNext = DateTime.MinValue;
        int killsSinceSoul, lifeTaps;
        // máximo de almas (pedido de 07/12: 14; 3.54: em Ajustes → "Saque e bolsa", padrão 16 com a bolsa nova de 10/12)
        int MaxShards { get { return Math.Max(1, cfg.MaxShards); } }

        // 1.97: Drenar Alma só enquanto tiver MENOS de 14 almas — lendo o número em cima do botão do pet, drena em todo mob
        // até encher; com 14 não drena. Sem saber quantas tem (pet não marcado com F8), volta ao "a cada N mobs".
        // Outra magia no "Fim do mob" (ex. Drenar Vida) não tem a ver com almas: todo mob.
        bool SoulWanted()
        {
            bool soul = finisherName.IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!soul) return true;
            // 2.17: bug de 08/12 "não está respeitando o limite de 14 almas, temos 15": sem conseguir ler o número ele
            // drenava a cada 3 mobs às cegas, e a última leitura podia estar velha. Agora lê de novo na hora (2 leituras
            // iguais) e, sem leitura, NÃO drena.
            // 4.49 (Regra 27): com o addon novo o número vem exato do farol, na hora; sem ele, as 2 leituras por imagem de antes
            var f0 = Cap(); int a = -1, b = -1, ad = Beacon.Souls(f0);
            if (ad >= 0) { AcceptShards(ad); a = ad; }
            else if (cfg.HasPetSlot)
            {
                a = GameText.ReadButtonCount(f0, cfg.PetSlotX, cfg.PetSlotY);
                b = GameText.ReadButtonCount(Cap(), cfg.PetSlotX, cfg.PetSlotY);
                if (a >= 0 || b >= 0) AcceptShards(Math.Max(a, b));   // leituras diferentes: fica com a maior (mais seguro)
            }
            if (Shards < 0 || (a < 0 && b < 0))
            {
                WarnOnce("shardsunk", ad == -1 ? "O addon não achou nas barras um botão de magia que gasta alma (Evocar Súcubo, Criar Pedra de Vida) — sem saber quantas almas tenho, não uso Drenar Alma às cegas"
                                    : cfg.HasPetSlot ? "Não consegui ler quantas almas tenho (nem pelo addon, nem em cima do botão do pet) — não uso Drenar Alma às cegas. Se o WoW ainda está com o addon antigo, digite /reload no chat do WoW"
                                                     : "Para o Drenar Alma respeitar o máximo de " + MaxShards + " almas, digite /reload no WoW (o addon novo conta as almas) ou marque o botão do pet (mouse em cima + F8)", 300);
                return false;
            }
            // 3.20: o Drenar Alma é canalizado e o número só sobe no fim — com 13 lidas e um mob ainda morrendo com o
            // canal de antes, ia para 15. Só drena com 12 ou menos lidas se o último Drenar foi há menos de 20 s.
            if (Shards >= MaxShards || (Shards >= MaxShards - 1 && (DateTime.Now - lastDrainAt).TotalSeconds < 20)) { WarnOnce("shardsfull", "Li " + Shards + " almas (máx. " + MaxShards + ") — não uso Drenar Alma agora", 600); return false; }
            return true;
        }
        bool soulThisFight;
        DateTime lastDrainAt = DateTime.MinValue;
        public int LifeTapsUsed { get { return lifeTaps; } }
        public int StonesUsed, FunnelsUsed, SoulsDrained;

        // Conversão de Vida (Life Tap): parado e fora de luta, vida sobrando e mana baixa → troca vida por mana (bruxo descansa menos).
        // Só com a vida acima de "Caça com vida" + 5%. Medido em 4 caçadas (4.53): custa ~15% da vida e dá ~11% de mana; descansando a vida
        // sobe ~0,5%/s e a mana ~0,58%/s, então com a vida cheia ela corta o descanso quase pela metade (29 s → 12 s com 63% de mana).
        bool LifeTap(Frame f)
        {
            if (string.IsNullOrEmpty(cfg.KeyLifeTap) || DateTime.Now < lifeTapNext || InCombat || UnderAttack) return false;
            double hp = Vision.PlayerHp(f), mana = Vision.PlayerMana(f);
            if (hp < 0 || mana < 0) return false;
            double minHp = Math.Max(cfg.LifeTapMinHp, cfg.RestHpPct + 5) / 100.0;
            if (mana >= cfg.LifeTapMaxMana / 100.0 || hp <= minHp) return false;
            WaitGcd();
            selfDmgUntil = DateTime.Now.AddSeconds(2.2);
            Key(cfg.KeyLifeTap);
            lastSpellAt = DateTime.Now; lifeTapNext = DateTime.Now.AddMilliseconds(1600); lifeTaps++;
            Step = "Conversão de Vida (vida → mana)";
            Wait(400);
            var g = Cap();
            double hp2 = Vision.PlayerHp(g), mana2 = Vision.PlayerMana(g);
            // 4.58 (Regra 51; de 13 a 21/12, 24 das 25 Conversões "sem efeito" que dá para conferir no log tinham valido): com o servidor lento o efeito
            // chega depois desses 0,4 s, e a barra da vida às vezes cai ~0,2 s depois de a mana subir. O bot olhava uma vez só e ficava de 1 a 3 min
            // sem usar a Conversão. Agora espera as duas barras mudarem, até ~1,5 s do aperto.
            for (int i = 0; i < 10 && hp2 >= 0 && mana2 >= 0 && (hp2 > hp - 0.01 || mana2 <= mana + 0.005); i++)
            {
                Wait(100); g = Cap(); hp2 = Vision.PlayerHp(g); mana2 = Vision.PlayerMana(g);
            }
            selfDmgUntil = DateTime.Now.AddSeconds(1.5);
            if (hp2 >= 0 && mana2 >= 0 && hp2 > hp - 0.005 && mana2 <= mana + 0.005)
            {
                // não mexeu em nada: tecla errada, sem mana/vida, ou fora do alcance da barra — tenta de novo só daqui a 1 min
                lifeTapNext = DateTime.Now.AddMinutes(1);
                WarnOnce("lifetap", "Apertei a Conversão de Vida (" + cfg.KeyLifeTap + ") e nem a vida nem a mana mudaram — confira a tecla em Ajustes → Bruxo.", 300);
                return false;
            }
            // 3.92 (15/12 15:08:54–15:09:04: 4 Conversões com a vida LIDA em 95% → 97% → 99% → 96% e a vida de verdade em ~26%;
            // a pedra salvou): a mana subiu e a vida lida NÃO caiu = a leitura da vida está errada (em Feralas a grama verde
            // aparece pela parte vazia da barra). Conversão gasta vida sempre — se a vida lida não caiu, para por 3 min.
            if (hp2 >= 0 && hp >= 0 && hp2 >= hp - 0.01 && mana2 > mana + 0.02)
            {
                lifeTapNext = DateTime.Now.AddMinutes(3);
                Log(string.Format("A Conversão de Vida deu mana mas a vida lida não caiu ({0:0}% → {1:0}%) — a leitura da vida está errada; paro a Conversão por 3 min", hp * 100, hp2 * 100), LogKind.Warn);
                Shot("vida_errada");
                return true;
            }
            Log(string.Format("Conversão de Vida: vida {0:0}% → mana {1:0}%", hp2 * 100, mana2 * 100), LogKind.Action);
            // 4.53: a vida acabou de cair de propósito — o "45 s sem subir" do descanso recomeça daqui
            restRise[0].Reset(hp2); travelRise[0].Reset(hp2); restRise[1].Reset(mana2); travelRise[1].Reset(mana2);
            if (resting && restStart != null) { restStart = new[] { hp2, mana2, restStart[2] }; restSince = DateTime.Now; }
            return true;
        }

        // Na luta: Pedra de Vida com a vida baixa, Funil de Vida no pet apanhando, Drenar Alma no fim do mob.
        // true = fez alguma coisa (o laço da luta volta a olhar a tela do zero).
        // ---- 2.11: chance de morrer (pedido de 08/12: "mais ágil, leitura mais rápida, definir as possibilidades de morrer") ----
        // Mede, nos últimos 6 s da luta, quanto a MINHA vida cai por segundo e quanto a do mob cai. Tempo até eu morrer vs.
        // tempo até ele morrer: se eu acabo antes (com folga de 30%) ou se 2+ mobs estão em cima, é perigo → a pedra e a cura
        // de emergência deixam de esperar a vida chegar no limite (entram com vida < 60%).
        readonly List<KeyValuePair<DateTime, double>> meHistF = new List<KeyValuePair<DateTime, double>>(), mobHistF = new List<KeyValuePair<DateTime, double>>();
        bool dangerNow, dangerLogged;
        public volatile int Risk;                               // 3.00: 0 baixo, 1 médio, 2 alto (vale se RiskAt for recente)
        public volatile float TtdSec = float.NaN, TtkSec = float.NaN;   // segundos até eu cair / o mob cair (NaN = sem ritmo)
        public DateTime RiskAt = DateTime.MinValue;
        public bool RiskLive { get { return (DateTime.Now - RiskAt).TotalSeconds < 3; } }
        public bool StoneReady { get { return !string.IsNullOrEmpty(cfg.KeyStone) && stoneHave && DateTime.Now >= stoneNext && !StoneCooling(lastFrame); } }

        // 3.41 (morte de 09/12 23:10: a pedra foi apertada a 33% e o WoW disse "O item ainda não está pronto" — estava em
        // recarga e o bot entrou na briga contando com ela). Duas provas de recarga: (1) o WoW disse que o item não está pronto
        // (vale 60 s); (2) o botão da pedra escurecido pela sombra da recarga (como o 1 "girando"): brilho abaixo de 62% do
        // mais claro já visto nesse botão.
        double stoneBright = double.NaN; DateTime stoneCdUntil = DateTime.MinValue, stoneDarkSince = DateTime.MinValue, stoneDarkLast = DateTime.MinValue;
        bool stoneSlotWrong;   // 3.84: a pedra da bolsa não é a do botão (outro nível) — não espera recarga nem tenta criar a toda hora
        bool StoneCooling(Frame f)
        {
            if (DateTime.Now < stoneCdUntil) return true;
            bool top; int idx;
            if (f == null || string.IsNullOrEmpty(cfg.KeyStone) || !Vision.KeySlot(cfg.KeyStone, out top, out idx)) return false;
            double b, rg; Vision.IconLook(f, (top ? Ref.TopRowX : Ref.MainRowX) + idx * Ref.SlotPitch, top ? Ref.TopRowY : Ref.MainRowY, out b, out rg);
            if (double.IsNaN(stoneBright) || b > stoneBright) stoneBright = b;
            if (b >= stoneBright * 0.62) { stoneDarkSince = DateTime.MinValue; return false; }
            // 4.53 (21/12: 14 vezes "apagado… crio outra" logo depois da Conversão de Vida): depois de QUALQUER magia a sombra da recarga
            // global (1,5 s) passa em todos os botões. Usei a pedra há pouco = recarga dela; senão só conta escuro por 2 s fora dessa sombra.
            if ((DateTime.Now - stoneUsedAt).TotalMinutes < 2.5) return true;
            if ((DateTime.Now - lastSpellAt).TotalMilliseconds < GcdMs + 300) { stoneDarkSince = DateTime.MinValue; return false; }
            // 4.72: 2 s SEGUIDOS vendo escuro — dois tiros da varinha vistos com um intervalo no meio não são recarga
            if (stoneDarkSince == DateTime.MinValue || (DateTime.Now - stoneDarkLast).TotalMilliseconds > 700) stoneDarkSince = DateTime.Now;
            stoneDarkLast = DateTime.Now;
            return (DateTime.Now - stoneDarkSince).TotalSeconds >= 2;
        }
        int attackers; DateTime attackersAt = DateTime.MinValue;
        static double RatePerSec(List<KeyValuePair<DateTime, double>> h)
        {
            if (h.Count < 2) return 0;
            var a = h[0]; var b = h[h.Count - 1];
            double dt = (b.Key - a.Key).TotalSeconds;
            return dt < 1.5 ? 0 : (a.Value - b.Value) / dt;
        }
        void DeathRisk(Frame f, double mob)
        {
            var now = DateTime.Now;
            double me = Vision.PlayerHp(f);
            if (me >= 0) meHistF.Add(new KeyValuePair<DateTime, double>(now, me));
            mobHistF.Add(new KeyValuePair<DateTime, double>(now, mob));
            meHistF.RemoveAll(kv => (now - kv.Key).TotalSeconds > 6);
            mobHistF.RemoveAll(kv => (now - kv.Key).TotalSeconds > 6);
            double rMe = RatePerSec(meHistF), rMob = RatePerSec(mobHistF);
            if ((now - attackersAt).TotalMilliseconds > 450)
            {
                attackersAt = now;
                attackers = Vision.FindNameplates(f).Count(n => !n.IsTarget && n.Cy > f.H * 0.30 && (n.X1 - n.X0 + 1) < f.L(Ref.NpWidth) * 0.97);
            }
            bool was = dangerNow;
            double ttd = rMe > 0.005 && me > 0 ? me / rMe : double.PositiveInfinity;
            double ttk = rMob > 0.003 ? mob / rMob : double.PositiveInfinity;
            dangerNow = me >= 0 && me < 0.85 && (ttd < ttk * 1.3 || (attackers >= 1 && rMe > 0.02));
            // 3.00: para a tela (cartão Luta / régua): risco e os tempos estimados
            TtdSec = double.IsInfinity(ttd) ? float.NaN : (float)ttd; TtkSec = double.IsInfinity(ttk) ? float.NaN : (float)ttk;
            Risk = dangerNow ? 2 : (ttd < ttk * 2.2 || attackers >= 1 || (me >= 0 && me < 0.45)) ? 1 : 0;
            RiskAt = now;
            if (dangerNow && !dangerLogged)
            {
                dangerLogged = true;
                Log(string.Format("Perigo: eu caio em ~{0} s e o mob em ~{1} s{2}{3}",
                    double.IsInfinity(ttd) ? "?" : ((int)ttd).ToString(), double.IsInfinity(ttk) ? "?" : ((int)ttk).ToString(),
                    attackers >= 1 ? " (" + (attackers + 1) + " mobs em cima)" : "", cfg.DangerHp > 0 ? " — uso pedra/cura mais cedo" : ""), LogKind.Warn);   // 4.75: com "Em perigo, usa mais cedo" em "não", não promete
            }
            if (was && !dangerNow) dangerLogged = false;
        }

        // ---- 3.16: 2º mob na luta e última saída ----
        DateTime ctlNext = DateTime.MinValue, seduceUntil = DateTime.MinValue;
        bool lastResortDone, resortRetry; int resortTries;   // 4.29: Uivo de emergência recusado → tenta de novo

        // Plaquinha machucada (está brigando) que não é o alvo, perto de mim, com eu ou o pet apanhando = um 2º mob na luta.
        // Seleciona ele, Sedução do pet (seta para cima) ou Medo (6), e volta ao alvo com Último alvo (G).
        DateTime addSeenAt = DateTime.MaxValue; Point addSeenPos;
        DateTime addControlledAt = DateTime.MinValue;
        bool mainLootedFirst;
        bool addSeduced;                                 // 3.65: o 2º mob está na Sedução (true) ou no Medo (false)                            // 3.64: o loot do principal já foi pego antes de ir no 2º mob   // 3.59: quando o 2º mob levou Sedução/Medo nesta luta
        // 3.94 (15/12 17:01:53: Medo no 2º mob, SHIFT+F1 apertado UMA vez e o pet foi atrás do que fugiu e puxou mais 2):
        // a Sedução que "não saiu" já tinha mandado o pet para o 2º mob, e um aperto só às vezes não pega. Agora repete o
        // "Atacar" do pet no principal em +1,5 s, +3,5 s e +6 s — só se o alvo ainda é o principal (vida não pulou para cima).
        DateTime[] petRecallAt = new DateTime[0]; int petRecallIdx; double petRecallHp = -1;
        // 4.01: depois do Uivo o pet fica no "Seguir" até o principal voltar; aí "Atacar"
        DateTime howlAt = DateTime.MinValue, petEngageBy = DateTime.MinValue; bool petEngagePending;
        void PetFollowAfterHowl()
        {
            petRecallIdx = petRecallAt.Length;   // nada de repetir "Atacar" em mob fugindo
            if (Vision.PetHp(Cap()) <= 0) return;
            if (!string.IsNullOrEmpty(cfg.KeyPetFollow))
            {
                Key(cfg.KeyPetFollow);
                Log("Pet: seguir (" + cfg.KeyPetFollow + ") — o Uivo assusta todos, o pet não vai atrás de quem fugiu", LogKind.Action);
            }
            petEngagePending = !string.IsNullOrEmpty(cfg.KeyPetAttack);
            petEngageBy = DateTime.Now.AddSeconds(11);
        }
        void PetEngageTick(Frame f)
        {
            if (!petEngagePending || (DateTime.Now - howlAt).TotalMilliseconds < 1500) return;
            if (!HostileAlive(f) || Vision.PetHp(f) <= 0) { if (DateTime.Now > petEngageBy) petEngagePending = false; return; }
            var tp = Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget);
            bool near = tp != null && PlateDist(f, tp) < NearMeDist * 1.6;
            if (!near && DateTime.Now < petEngageBy) return;
            petEngagePending = false;
            Key(cfg.KeyPetAttack);
            Log("Pet: atacar o principal (" + cfg.KeyPetAttack + ") — " + (near ? "ele voltou para perto de mim" : "o medo do Uivo acabou"), LogKind.Action);
        }
        void PetRecallArm(double mainHp)
        {
            var t0 = DateTime.Now;
            petRecallAt = new[] { t0.AddMilliseconds(1500), t0.AddMilliseconds(3500), t0.AddMilliseconds(6000) };
            petRecallIdx = 0; petRecallHp = mainHp;
        }
        void PetRecallTick(Frame f)
        {
            PetEngageTick(f);
            if (petRecallIdx >= petRecallAt.Length || DateTime.Now < petRecallAt[petRecallIdx]) return;
            petRecallIdx++;
            if (string.IsNullOrEmpty(cfg.KeyPetAttack) || !HostileAlive(f) || Vision.PetHp(f) <= 0) return;
            double t = Vision.TargetHp(f);
            if (t < 0 || (petRecallHp >= 0 && t > petRecallHp + 0.08)) { petRecallIdx = petRecallAt.Length; return; }   // alvo mudou: não manda o pet
            petRecallHp = t;
            Key(cfg.KeyPetAttack);
            Log("Pet: atacar o principal de novo (" + cfg.KeyPetAttack + ", " + petRecallIdx + "ª vez) — para não ir atrás do que está no Medo", LogKind.Action);
        }
        // 4.22 (regra 1, pedido de 17/12 11:49): o Uivo do Terror pega 10 m — só vale com os mobs COLADOS em mim. Medido no vídeo
        // de 17/12: mob batendo em mim fica a 0,09–0,13 da tela; o que ainda vinha chegando, a 0,23–0,27 (09:08 e 09:37: Uivo
        // com o 2º urso longe, ele chegou depois do Uivo). Antes valia até 0,28.
        const double HowlDist = 0.17;
        // 4.28 (morte de 18/12 13:40, Esfipluma nível 45, vídeo "Morte 18-12 13h40m40"): mob GRANDE tem a plaquinha mais alta.
        // O principal, batendo em mim (círculo em cima do personagem), estava a 0,170 e o 2º a 0,212 (medido com o FindNameplates nos
        // quadros) — o 2º ficava fora do limite, e com vida 48% → 15% e "eu caio em ~2 s" não saiu Uivo nenhum. Agora "colado" se mede pelo principal: com
        // ele perto (≤ 0,20 = batendo em mim), vale até a distância dele + 0,05, no máximo 0,23. Ursos (principal a 0,09–0,13)
        // continuam em 0,17 — o que vinha chegando a 0,23–0,27 segue de fora.
        const double HowlMainNear = 0.20, HowlMargin = 0.05, HowlDistMax = 0.23;
        static double HowlReach(Frame f, List<Nameplate> plates)
        {
            var main = plates.FirstOrDefault(n => n.IsTarget);
            if (main == null) return HowlDist;
            double d = PlateDist(f, main);
            if (d > HowlMainNear) return HowlDist;
            return Math.Max(HowlDist, Math.Min(HowlDistMax, d + HowlMargin));
        }
        const double HowlCritHp = 0.35;   // vida crítica: aí uiva mesmo com o principal quase morto
        DateTime twoAddsSince = DateTime.MaxValue;
        bool ControlAdd(Frame f, double mobHp)
        {
            PetRecallTick(f);
            bool howlMode = !string.IsNullOrEmpty(cfg.KeyHowl);
            double meHp = Vision.PlayerHp(f);
            bool meCrit = meHp >= 0 && meHp <= HowlCritHp;
            if (!cfg.ControlAdds || DateTime.Now < ctlNext || HardCc || (mobHp < 0.12 && !(howlMode && meCrit))) return false;
            // 3.23: antes bastava o pet apanhando — e o pet apanha em TODA luta (ele segura o mob). Aí qualquer mob machucado
            // de outro jogador por perto levava Sedução/Medo: troca de alvo "sem lógica" e um mob a mais na briga.
            // 2º mob de verdade = eu apanhando E o pet apanhando (cada um com um mob), ou eu apanhando sem pet.
            // 3.24 (morte de 09/12, 18:30): o raptor que chegou estava de VIDA CHEIA e o pet nem apanhava (os dois em mim) —
            // a regra só aceitava mob machucado. Agora também vale mob de vida cheia colado em mim (< 0,28 da tela) quando a
            // luta está em perigo (eu caio antes do mob / 2 mobs em cima).
            // 3.53 (pedido de 10/12 20:00: "essa leitura tem que ser muito precisa — Medo em mob que não nos ataca e em 10 s
            // ele nos ataca"): o 2º mob só vale se (1) estou apanhando, (2) a plaquinha dele está COLADA em mim (< 0,28, a
            // distância de briga) e (3) ficou colada 1,5 s seguidos — quem só passa perto não fica. Saiu a regra antiga de
            // "plaquinha machucada perto (< 0,45) com o pet apanhando", que pegava mob que o pet bateu ou de outro jogador.
            if (!MeAttacked) { addSeenAt = DateTime.MaxValue; twoAddsSince = DateTime.MaxValue; return false; }
            // 4.22: com o Uivo, só os colados (HowlDist); sem Uivo (Sedução/Medo num mob só), a distância de sempre
            var plates = Vision.FindNameplates(f);
            double reach = howlMode ? HowlReach(f, plates) : 0.28;   // 4.28: com o Uivo, "colado" medido pelo principal
            var adds = plates.Where(n => !n.IsTarget && n.Cy > f.H * 0.30 && PlateDist(f, n) < reach)
                .OrderBy(n => PlateDist(f, n)).ToList();
            if (howlMode && reach > HowlDist + 0.001 && adds.Count > 0)
                WarnOnce("howlreach", string.Format("Plaquinha do principal alta (mob grande) — para o Uivo, conto como colado até {0:0.00} da tela", reach), 120);
            if (adds.Count == 0) { addSeenAt = DateTime.MaxValue; twoAddsSince = DateTime.MaxValue; return false; }
            if (adds.Count >= 2) { if (twoAddsSince == DateTime.MaxValue) twoAddsSince = DateTime.Now; }
            else twoAddsSince = DateTime.MaxValue;
            // 4.22: com 2 colados, segue a MESMA plaquinha (a mais perto da que estava sendo seguida) — senão os dois trocam de
            // "mais perto" e a confirmação de 1,5 s recomeça sem parar
            var add = addSeenAt == DateTime.MaxValue ? adds[0]
                : adds.OrderBy(n => Math.Abs(n.FullCx - addSeenPos.X) + Math.Abs(n.Cy - addSeenPos.Y)).First();
            var ap = new Point(add.FullCx, add.Cy);
            if (addSeenAt == DateTime.MaxValue || Math.Abs(ap.X - addSeenPos.X) > f.L(90) || Math.Abs(ap.Y - addSeenPos.Y) > f.L(60))
            { addSeenAt = DateTime.Now; addSeenPos = ap; return false; }
            addSeenPos = ap;
            if ((DateTime.Now - addSeenAt).TotalSeconds < 1.5) return false;
            if (howlMode) return HowlRule(mobHp, add, adds.Count, meHp, meCrit);
            addSeenAt = DateTime.MaxValue;
            // 4.00 (morte de 15/12 20:28: Uivo usado às 20:28:01, o 2º voltou em 10 s e o Uivo só ficava pronto às 20:28:42 —
            // sem nada para segurar o 2º, ele bateu até a morte): Uivo em recarga → Medo (6) no 2º, como reserva. Sedução não volta.
            // 4.05 (pedido de 15/12 21:21: "o Medo não usamos mais, só o Uivo"): com tecla de Uivo, só o Uivo — em recarga, nada
            bool howlCd = false;
            double pet = Vision.PetHp(f);
            bool usePet = !howlCd && !string.IsNullOrEmpty(cfg.KeyPetControl) && pet > 0.10 && DateTime.Now >= seduceUntil;
            string key = usePet ? cfg.KeyPetControl : (Silenced || IsAttackKey(cfg.KeyControl) || (howlCd && string.Equals(cfg.KeyControl, cfg.KeyHowl, StringComparison.OrdinalIgnoreCase)) ? "" : cfg.KeyControl);
            if (howlCd && !string.IsNullOrEmpty(key)) Log(string.Format("Uivo do Terror em recarga (~{0:0} s) — Medo ({1}) no 2º mob como reserva", (howlReady - DateTime.Now).TotalSeconds, key), LogKind.Warn);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(cfg.LastTargetKey)) { ctlNext = DateTime.Now.AddSeconds(5); return false; }
            Log(usePet ? "2º mob na luta — Sedução da Súcubo nele (" + key + ") e volto ao alvo" : "2º mob na luta — Medo nele (" + key + ") e volto ao alvo", LogKind.Warn);
            Step = usePet ? "Sedução no 2º mob" : "Medo no 2º mob";
            if (!usePet) WaitGcd();
            ClickAt(Scr(f, add.FullCx, add.Cy), false);
            Wait(220);
            var g = Cap();
            if (!HostileAlive(g)) { Key(cfg.LastTargetKey); Wait(200); ctlNext = DateTime.Now.AddSeconds(4); return true; }
            if (!usePet && !FearMana(g)) { ReturnToMain(mobHp, add); ctlNext = DateTime.Now.AddSeconds(5); return true; }
            Key(key);
            if (!usePet) { lastSpellAt = DateTime.Now; int cast = CastMs(key); Wait(Math.Max(600, cast > 0 ? cast + 250 : 1700)); }
            else
            {
                Wait(350);
                // 3.50 (13:42:22: "O feitiço ainda não está pronto" na Sedução e o 2º mob ficou batendo): Sedução recusada →
                // Medo (6) no mesmo mob, se der (tecla marcada, mana, não silenciado)
                var e = Cap();
                string em = Vision.ErrorText(e) && WinOcr.Available ? GameText.ReadErrorText(e).ToLowerInvariant() : "";
                if (em.Contains("pronto") || em.Contains("inválido") || em.Contains("invalido"))
                {
                    seduceUntil = DateTime.Now.AddSeconds(10);
                    string fk = Silenced || IsAttackKey(cfg.KeyControl) ? "" : cfg.KeyControl;
                    if (!string.IsNullOrEmpty(fk) && HostileAlive(e) && FearMana(e))
                    {
                        Log("A Sedução não saiu (" + em.Trim() + ") — Medo (" + fk + ") no 2º mob", LogKind.Warn);
                        Step = "Medo no 2º mob";
                        WaitGcd(); Key(fk); lastSpellAt = DateTime.Now;
                        int cast = CastMs(fk); Wait(Math.Max(600, cast > 0 ? cast + 250 : 1700));
                        usePet = false;
                    }
                }
            }
            // 3.39 (09/12 21:50 e 22:08: o G deixava o alvo no mob seduzido e o bot jogava 4/3/2 nele): volta e CONFERE
            // pela vida — o principal é o que estava com mobHp; o controlado está quase cheio
            addControlledAt = DateTime.Now; addSeduced = usePet;
            // 4.76 (Regra 109): o aviso vermelho que está na tela agora é do 2º mob ("de frente"): lido depois da volta, ele fazia o bot girar 180° com o principal na
            // frente (caçada simulada sem o Uivo: 4 s de costas, vida de 38% a 23%)
            if (Vision.ErrorText(Cap())) errMuteUntil = DateTime.Now.AddMilliseconds(ErrorShowMs);
            bool back = ReturnToMain(mobHp, add);
            if (!back) Log("Não consegui voltar ao mob principal depois do controle — não ataco o controlado; procuro o principal", LogKind.Warn);
            // 3.51 (pedido de 10/12 17:39): com o Medo o pet ia atrás do mob que fugiu, puxava outros e às vezes morria.
            // Já de volta ao principal: "Atacar" do pet (SHIFT+F1) nele. Só aqui — o pet atacar primeiro continua fora.
            if (!usePet && back && !string.IsNullOrEmpty(cfg.KeyPetAttack) && Vision.PetHp(Cap()) > 0)
            {
                Key(cfg.KeyPetAttack);
                Log("Pet: atacar o mob principal (" + cfg.KeyPetAttack + ") — não vai atrás do que fugiu com o Medo", LogKind.Action);
                PetRecallArm(Vision.TargetHp(Cap()));
            }
            ctlNext = DateTime.Now.AddSeconds(usePet ? 14 : 10);
            if (usePet && seduceUntil < DateTime.Now.AddSeconds(14)) seduceUntil = DateTime.Now.AddSeconds(14);
            loopActiveAt = DateTime.MinValue; EnsureLoopOn();
            return true;
        }

        // 3.97 (pedido de 15/12 18:33: "esquece pôr pra dormir com o pet, jogar fear... esse é o nosso fear agora"):
        // Uivo do Terror — 2 s de conjuração, recarga 40 s, até 5 inimigos a 10 m fogem 10 s (dano quebra). Com mais de 1 mob
        // em mim (mesma confirmação de sempre: 2º colado 1,5 s), uivo e continuo no principal; o principal com Corrupção/Agonia
        // volta logo (o dano quebra o medo dele) e o 2º fica fugindo. Pet: "Atacar" (SHIFT+F1) no principal, repetido.
        // Uivo em recarga → não faço nada no 2º (sem Sedução/Medo, a pedido).
        DateTime howlReady = DateTime.MinValue;
        int howlNotReady; DateTime howlFailAt = DateTime.MinValue;   // 4.22: "não está pronto" seguidos no Uivo (2 = recarga de verdade, não a GCD)

        // 4.22 (regra 1, pedido de 17/12 11:49 — vídeo de 17/12: 7 Uivos, todos com 2 mobs e a vida em 90–98%, e o bot mata 2
        // sem problema): 3 ou mais mobs em mim → Uivo na hora. Com 2 → só em perigo: vida ≤ 50% ou a conta do bot diz que eu
        // caio antes do principal. Nunca com o principal quase morto (< 20%) — 09:27: principal a 14% → 2% durante o Uivo, o
        // 2º fugiu e o bot ficou esperando —, a não ser com a vida crítica (≤ 35%).
        bool HowlRule(double mobHp, Nameplate add, int adds, double me, bool meCrit)
        {
            int mobs = adds + 1;   // o principal + os colados
            bool three = adds >= 2 && (DateTime.Now - twoAddsSince).TotalSeconds >= 1.0;
            bool lowHp = me >= 0 && me <= 0.50;
            // "eu caio antes": a mesma conta do Perigo (ritmo da minha vida × ritmo da vida do principal nos últimos 6 s),
            // só com a vida abaixo de 85% (como o Perigo) — no começo da luta 1 pancada forte não decide
            float ttd = TtdSec, ttk = TtkSec;
            bool losing = RiskLive && me >= 0 && me < 0.85 && !float.IsNaN(ttd) && (float.IsNaN(ttk) || ttd < ttk);
            if (!three && !lowHp && !losing)
            {
                if (adds >= 2) { ctlNext = DateTime.Now.AddMilliseconds(300); return false; }   // o 3º ainda confirmando
                WarnOnce("howl2", string.Format("2 mobs em mim, vida {0:0}% e sem perigo — sem Uivo (só com 3 mobs ou em perigo)", me * 100), 30);
                ctlNext = DateTime.Now.AddSeconds(1); return false;
            }
            if (mobHp < 0.20 && !meCrit)
            {
                WarnOnce("howlmain", string.Format("{0} mobs em mim, mas o principal está com {1:0}% — mato ele antes de pensar no Uivo", mobs, mobHp * 100), 15);
                ctlNext = DateTime.Now.AddSeconds(1); return false;
            }
            string why = mobs + " mobs em mim" + (three ? "" : lowHp ? string.Format(" e vida em {0:0}%", me * 100)
                : string.Format(" e eu caio antes (~{0:0} s contra ~{1} s do principal)", ttd, float.IsNaN(ttk) ? "?" : ((int)ttk).ToString()));
            return Howl(mobHp, add, why);
        }

        bool Howl(double mobHp, Nameplate add, string why)
        {
            if (DateTime.Now < howlReady)
            {
                double left = (howlReady - DateTime.Now).TotalSeconds;
                if (left > 2) WarnOnce("howlcd", string.Format("{0}, mas o Uivo do Terror está em recarga (~{1:0} s) — sigo no principal", why, left), 20);
                ctlNext = DateTime.Now.AddSeconds(Math.Min(3, Math.Max(0.3, left))); return false;
            }
            if (Silenced || IsAttackKey(cfg.KeyHowl)) { ctlNext = DateTime.Now.AddSeconds(5); return false; }
            var f = Cap();
            if (!FearMana(f)) { ctlNext = DateTime.Now.AddSeconds(5); return false; }
            Log(why + " — Uivo do Terror (" + cfg.KeyHowl + ")", LogKind.Warn);
            Step = "Uivo do Terror";
            WaitGcd();
            Key(cfg.KeyHowl); lastSpellAt = DateTime.Now;
            int cast = CastMs(cfg.KeyHowl);
            Wait(350);
            var e = Cap();
            // 4.22: a barra de conjuração na tela = o Uivo está saindo, mesmo com uma mensagem velha de erro na tela
            bool casting = Vision.Casting(e);
            string em = !casting && Vision.ErrorText(e) && WinOcr.Available ? GameText.ReadErrorText(e).ToLowerInvariant() : "";
            bool failed = em.Length > 0 && (em.Contains("pronto") || em.Contains("mana") || em.Contains("inválido") || em.Contains("invalido") || em.Contains("alcance"));
            if (failed) { Wait(250); if (Vision.Casting(Cap())) failed = false; }   // barra atrasada pelo ping
            if (failed)
            {
                // 4.22 (regra 1; 17/12 08:44:24: "O feitiço ainda não está pronto" com a varinha atirando — o último Uivo tinha
                // sido às 08:41 — e o bot achou que era a recarga: 8 s sem Uivo, vida 94% → 54%): sem Uivo há mais de 41 s,
                // "não está pronto" é a espera entre magias (GCD) ou o tiro da varinha → tenta de novo em 1,5 s. Duas recusas
                // seguidas assim = recarga de verdade (8 s).
                bool pronto = em.Contains("pronto");
                if ((DateTime.Now - howlFailAt).TotalSeconds > 10) howlNotReady = 0;
                bool shortWait = pronto && (DateTime.Now - howlAt).TotalSeconds > 41 && howlNotReady < 2;
                if (pronto) { howlNotReady++; howlFailAt = DateTime.Now; }
                Log("O Uivo não saiu (" + em.Trim() + ")" + (shortWait ? " — é só a espera entre magias: tento de novo em 1,5 s" : ""), LogKind.Warn);
                howlReady = DateTime.Now.AddSeconds(shortWait ? 1.5 : pronto ? 8 : 4);
                ctlNext = DateTime.Now.AddSeconds(shortWait ? 1.5 : 3);
                return true;
            }
            howlNotReady = 0;
            Wait(Math.Max(300, (cast > 0 ? cast : 2000) + 250 - 350));
            howlReady = DateTime.Now.AddSeconds(41);
            addSeenAt = DateTime.MaxValue; twoAddsSince = DateTime.MaxValue;
            addControlledAt = DateTime.Now; addSeduced = false;
            // 4.01 (15/12 20:48: "o pet saiu correndo atrás do mob e voltou com 3 mobs"; histórico 20:27:12–20:27:32): o Uivo
            // assusta TAMBÉM o principal — mandar o pet "Atacar" o principal (que está fugindo) era mandar o pet correr atrás
            // dele pelo mapa, e o bot ainda andou 9 s atrás do principal ("Fora de alcance — andando até o mob"). Agora: pet
            // "Seguir" (SHIFT+F2) logo depois do Uivo; o "Atacar" (SHIFT+F1) só quando o principal voltar para perto de mim
            // (ou em 11 s, quando o medo acaba); e o bot não anda atrás de mob fugindo do Uivo.
            // 4.29: no Uivo de emergência, mob já morto = não sai dando TAB. 4.75 (Regra 106): em nenhum. E o Uivo assusta em volta, não troca o alvo: a conta de "não
            // pode ser a plaquinha do 2º" (feita para o Medo, que seleciona ele) fazia largar o principal quando ele corria para onde o outro estava —
            // G, clique e 5 TABs, e o TAB pega mob que não estava na luta (1 de 27 Uivos reais, 17/12 04:10:06)
            if (HostileAlive(Cap())) ReturnToMain(mobHp, null);
            howlAt = DateTime.Now;
            PetFollowAfterHowl();
            ctlNext = DateTime.Now.AddSeconds(10);
            loopActiveAt = DateTime.MinValue; EnsureLoopOn();
            return true;
        }

        // 3.50 (pedido de 10/12 16:37: "o Medo (6) não está funcionando"): nas caçadas de hoje ele só foi apertado 1 vez, às
        // 13:42:57, com 3% de mana — o WoW não conjura. Sem mana para ele não aperta (e avisa), para não perder 1,7 s parado.
        bool FearMana(Frame f)
        {
            double mn = Vision.PlayerMana(f);
            if (mn >= 0 && mn < 0.05) { Log(string.Format("Sem mana para o Medo ({0:0}%) — não aperto", mn * 100), LogKind.Warn); return false; }
            return true;
        }

        // 3.39: duas funções na mesma tecla (09/12: Medo = ALT+2 = Drenar Vida). Avisa ao iniciar; o controle não usa tecla de ataque.
        bool IsAttackKey(string k)
        {
            if (string.IsNullOrEmpty(k)) return false;
            var atk = new List<string> { cfg.KeyChannel, cfg.KeyDrainLife, cfg.KeyDrainSoul, cfg.KeyLoop, cfg.KeyStone, cfg.KeyMakeStone, cfg.KeyFunnel, cfg.KeyLifeTap };
            atk.AddRange(OpenerKeys);
            return atk.Any(a => !string.IsNullOrEmpty(a) && string.Equals(a.Trim(), k.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        void CheckKeyClash()
        {
            if (IsAttackKey(cfg.KeyControl))
                WarnOnce("ctlclash", "A tecla do Medo (" + cfg.KeyControl + ") é a mesma de outra magia de ataque — não uso Medo até você trocar em Classe → Medo (o seu era o 6?).", 600);
        }

        // 3.39: volta ao mob da luta (vida perto de mainHp). Ordem: confere → G → clica na plaquinha com a vida mais parecida
        // (que não seja a do mob controlado) → TAB até 5x. true = está nele.
        bool ReturnToMain(double mainHp, Nameplate controlled)
        {
            // 3.62 (morte de 11/12 12:42:50): com os dois mobs de vida cheia, "vida ≤ principal + 10%" aceitava qualquer um — logo
            // depois da Sedução o alvo ainda ERA o seduzido, o 1º "ok" passava e ele jogou 4/3/2 no seduzido (acordou: 2 mobs
            // em cima). Agora o alvo não pode ser a plaquinha do mob controlado, e o 1º "ok" sem apertar nada só vale sem controle.
            Func<bool> ok = () =>
            {
                var c = Cap(); double t = Vision.TargetHp(c);
                if (t <= 0 || t > mainHp + 0.10) return false;
                if (controlled != null)
                {
                    var tp = Vision.FindNameplates(c).FirstOrDefault(n => n.IsTarget);
                    if (tp != null && Math.Abs(tp.FullCx - controlled.FullCx) <= c.L(40) && Math.Abs(tp.Cy - controlled.Cy) <= c.L(25)) return false;
                }
                return true;
            };
            if (controlled == null && ok()) return true;
            if (!string.IsNullOrEmpty(cfg.LastTargetKey)) { Key(cfg.LastTargetKey); Wait(220); if (ok()) { if (controlled != null) Log("De volta ao mob principal (G)", LogKind.Good); return true; } }
            var f = Cap(); int full = f.L(Ref.NpWidth);
            var cand = Vision.FindNameplates(f)
                .Where(n => controlled == null || Math.Abs(n.FullCx - controlled.FullCx) > f.L(40) || Math.Abs(n.Cy - controlled.Cy) > f.L(25))
                .Select(n => new { n, hp = (n.X1 - n.X0 + 1) / (double)full })
                .Where(x => x.hp <= mainHp + 0.12)
                .OrderBy(x => Math.Abs(x.hp - mainHp)).FirstOrDefault();
            if (cand != null) { ClickAt(Scr(f, cand.n.FullCx, cand.n.Cy), false); ParkMouse(f); Wait(220); if (ok()) { Log("De volta ao mob principal (cliquei na plaquinha dele)", LogKind.Good); return true; } }
            for (int i = 0; i < 5; i++) { Key("TAB"); Wait(250); if (ok()) { Log("De volta ao mob principal (TAB)", LogKind.Good); return true; } }
            return false;
        }

        // Vida crítica (< 25%), risco alto e sem pedra/cura pronta: Medo no próprio alvo (ganha tempo, os debuffs continuam)
        // e alarme no PC para você assumir. Uma vez por luta.
        bool LastResortDue(Frame f, double me)
        {
            if (me < 0 || me >= 0.25 || !RiskLive || Risk < 2) return false;
            if (lastResortDone && !(resortRetry && HowlPossible(f))) return false;
            // ainda tem cura: ela vem antes. 4.75: a "Emergência" que é o próprio Drenar Vida não conta (3.26) — com ela o Uivo de emergência nunca saía
            bool cure = !string.IsNullOrEmpty(cfg.KeyEmerg) && !string.Equals(cfg.KeyEmerg, cfg.KeyDrainLife, StringComparison.OrdinalIgnoreCase);
            return !StoneReady && (!cure || DateTime.Now < emergNext);
        }
        // 4.75 (Regra 105): a última saída só era olhada entre um canal e outro, e o Drenar Vida segura a luta por até 5 s. Numa caçada simulada a vida foi de
        // 26% a 0 dentro de um canal só, com o Uivo pronto. No meio do canal só vale quando eu caio ANTES do mob: se ele cai antes, o canal cura e mata.
        bool HowlCutsChannel(Frame f, double me)
        {
            if (Silenced || !LastResortDue(f, me) || !HowlPossible(f)) return false;
            float ttd = TtdSec, ttk = TtkSec;
            return !float.IsNaN(ttd) && (float.IsNaN(ttk) || ttd < ttk);
        }
        bool HowlPossible(Frame f)   // marcado, fora da recarga e com mana (abaixo de 5% o FearMana não aperta)
        {
            double mn = Vision.PlayerMana(f);
            return !string.IsNullOrEmpty(cfg.KeyHowl) && DateTime.Now >= howlReady && (mn < 0 || mn >= 0.05);
        }
        bool LastResort(Frame f)
        {
            double me = Vision.PlayerHp(f);
            if (!LastResortDue(f, me)) return false;
            if (resortRetry) { ResortHowl(f, me); return true; }
            lastResortDone = true;
            bool howl = HowlPossible(f);   // 3.97: com o Uivo do Terror marcado (e fora de recarga) é ele, não o Medo
            Log(string.Format("Vida crítica ({0:0}%) e sem pedra/cura — " + (string.IsNullOrEmpty(cfg.KeyHowl) ? (string.IsNullOrEmpty(cfg.KeyControl) ? "só o alarme" : "Medo no mob para ganhar tempo e alarme") : howl ? "Uivo do Terror para ganhar tempo e alarme"
                : DateTime.Now < howlReady ? "Uivo em recarga, só o alarme" : "sem mana para o Uivo, só o alarme"), me * 100), LogKind.Error);
            RaiseAlarm("Vida crítica no WoW — assuma o personagem se puder!");
            // 4.75 (Regra 105): sem Uivo agora (recarga ou mana) → sai assim que der, se a vida continuar crítica (antes era só o alarme e nunca mais nesta luta)
            resortRetry = !howl && !string.IsNullOrEmpty(cfg.KeyHowl);
            // 4.00 (morte de 15/12 20:28:34: "Uivo do Terror para ganhar tempo" com o Uivo em recarga — não apertou NADA):
            // Uivo em recarga → Medo (6) no mob
            // 4.05: com tecla de Uivo, o Medo não é usado (pedido de 15/12 21:21)
            string fk = howl ? cfg.KeyHowl : (string.IsNullOrEmpty(cfg.KeyHowl) ? cfg.KeyControl : "");
            if (!string.IsNullOrEmpty(fk) && !IsAttackKey(fk) && !Silenced && !HardCc)
            {
                if (howl) { ResortHowl(f, me); return true; }
                if (!FearMana(f)) return true;
                Log("Medo (" + fk + ") no mob", LogKind.Warn);
                WaitGcd();
                Key(fk); lastSpellAt = DateTime.Now;
                int cast = CastMs(fk); Wait(Math.Max(600, cast > 0 ? cast + 250 : 1700));
                howlAt = DateTime.Now;   // 4.76 (Regra 109): fugindo do Medo ele sai do alcance — não ando atrás dele com a vida crítica
            }
            return true;
        }
        // 4.29: o Uivo da vida crítica é o mesmo Uivo() de sempre, que confere se saiu. Antes a recusa do WoW ("não está
        // pronto") contava como Uivo feito: 41 s sem tentar e o pet mandado seguir à toa. Recusado → até 3 tentativas na luta.
        void ResortHowl(Frame f, double me)
        {
            var before = howlAt; var add0 = addControlledAt; bool sed0 = addSeduced;
            resortTries++;
            Howl(Vision.TargetHp(f), null, string.Format("Vida em {0:0}%", me * 100));
            bool went = howlAt != before;
            if (went) { addControlledAt = add0; addSeduced = sed0; }   // aqui não há um "2º mob" escolhido
            resortRetry = !went && howlReady > DateTime.Now && resortTries < 3;
        }

        bool WarlockFight(Frame f, double targetHp)
        {
            double me = Vision.PlayerHp(f), pet = Vision.PetHp(f);
            if (UseStoneIfLow(me)) return true;
            return WarlockFight2(f, targetHp, me, pet);
        }

        bool StoneDue(Frame f, double me) { return me >= 0 && me < cfg.StoneHp / 100.0 && !string.IsNullOrEmpty(cfg.KeyStone) && stoneHave && DateTime.Now >= stoneNext && !StoneCooling(f); }

        // pedra/poção é item: vale mesmo silenciado (atordoado não)
        bool UseStoneIfLow(double me)
        {
            // 4.53: botão em 0 = não tem pedra — não gasta 3 s da emergência apertando um botão vazio (como na morte de 09/12, 18:30)
            if (!string.IsNullOrEmpty(cfg.KeyStone) && !string.IsNullOrEmpty(cfg.KeyMakeStone) && stoneHave && me >= 0 && DateTime.Now >= stoneNext
                && me < Math.Max(cfg.StoneHp, dangerNow ? cfg.DangerHp : 0) / 100.0 && StoneCount(Cap()) == 0)
            {
                stoneHave = false; if (!stoneSlotWrong) makeStoneNext = DateTime.MinValue;
                WarnOnce("stonezero", "Vida baixa e sem Pedra de Vida (o botão " + cfg.KeyStone + " mostra 0) — sigo com a cura e crio uma depois da luta", 60);
                return false;
            }
            if (!string.IsNullOrEmpty(cfg.KeyStone) && me >= 0 && (me < cfg.StoneHp / 100.0 || (dangerNow && me < cfg.DangerHp / 100.0)) && DateTime.Now >= stoneNext && (stoneHave || string.IsNullOrEmpty(cfg.KeyMakeStone)) && !HardCc
                && StoneCooling(Cap())) { WarnOnce("stonecd", "Vida baixa e a Pedra de Vida está em recarga — não aperto (o WoW não deixa); sigo com Drenar Vida/Medo", 20); return false; }
            if (!string.IsNullOrEmpty(cfg.KeyStone) && me >= 0 && (me < cfg.StoneHp / 100.0 || (dangerNow && me < cfg.DangerHp / 100.0)) && DateTime.Now >= stoneNext && (stoneHave || string.IsNullOrEmpty(cfg.KeyMakeStone)) && !HardCc)
            {
                // 3.12 (morte de 08/12): a pedra divide a recarga com as magias — se acabou de lançar algo, o aperto não pega.
                // Espera a recarga global e tenta até 3 vezes (2,4 s) antes de achar que não tem pedra.
                WaitGcd();
                Log(string.Format("Vida em {0:0}% — Pedra de Vida/poção ({1})", me * 100, cfg.KeyStone), LogKind.Action);
                // 3.22 (09/12 "não usa corretamente a pedra"): com 2 mobs batendo a vida caía de novo antes da conferência
                // (800 ms) e ele achava que a pedra não curou → "sem pedra", não usava mais e queria criar outra tendo uma.
                // Agora: olha a vida a cada 100 ms e qualquer SALTO de 5%+ entre duas leituras = a pedra pegou.
                // 3.37 (print de 09/12 21:37: "não conseguiu usar a pedra; achou que tinha usado e tentou fazer outra"): o Drenar
                // Vida também cura — um tique dele virava "a pedra pegou". Agora a prova é o NÚMERO em cima do botão da pedra
                // (1 → 0). Só se não der para ler o número vale o salto de vida, e maior (12%: a pedra cura ~20% da vida dele).
                int cnt0 = StoneCount(Cap());
                double after = -1; bool healed = false; DateTime first = DateTime.Now, pressed = first;
                for (int tries = 0; tries < 3 && !healed; tries++)
                {
                    StopChannel();   // canalizando (Drenar Vida/Alma), o aperto do item pode não pegar
                    Key(cfg.KeyStone); pressed = DateTime.Now;
                    double prev = me;
                    for (int k = 0; k < 10 && !healed; k++)
                    {
                        Wait(100);
                        var g = Cap();
                        double v = Vision.PlayerHp(g);
                        if (cnt0 > 0 && k % 3 == 2) { int c = StoneCount(g); if (c >= 0 && c < cnt0) healed = true; }
                        if (v < 0) continue;
                        if (cnt0 <= 0 && (v - prev >= 0.12 || v - me >= 0.15)) healed = true;
                        if (!healed && Vision.ErrorText(g) && WinOcr.Available)
                        {
                            string em = GameText.ReadErrorText(g).ToLowerInvariant();
                            if (em.Contains("item") && em.Contains("pronto"))
                            {
                                // 4.72 (Regra 99): nas 8 vezes em que o WoW disse isso (11 a 18/12) a pedra não estava em recarga — o último uso tinha mais de 8
                                // minutos e a varinha estava ligada: era a trava de 1,1 s de um tiro, que vale para ela também (WaitShot). O bot desistia da
                                // pedra por 60 s, e em 15/12 20:07:46 e 18/12 13:40:25 ele morreu 22 e 15 s depois. Agora só é recarga se ela foi usada há
                                // pouco ou se a recusa passa de um tiro inteiro; antes disso aperta de novo a cada 0,2 s (a folga entre os tiros é de 0,7 s).
                                bool used = (DateTime.Now - stoneUsedAt).TotalMinutes < 2.5;
                                if (used || (DateTime.Now - first).TotalMilliseconds > 2400)
                                {
                                    int s = used ? 60 : 20; stoneCdUntil = DateTime.Now.AddSeconds(s);
                                    Log("O WoW diz que a Pedra de Vida ainda está em recarga — não aperto de novo por " + s + " s", LogKind.Warn);
                                    return false;
                                }
                                WarnOnce("stoneshot", "A Pedra de Vida caiu no meio de um tiro da varinha (\"não está pronto\") — aperto até ela entrar", 20);
                                if ((DateTime.Now - pressed).TotalMilliseconds >= 180) { Key(cfg.KeyStone); pressed = DateTime.Now; }
                            }
                        }
                        prev = v; after = v;
                    }
                    if (!healed && cnt0 > 0) { int c = StoneCount(Cap()); if (c >= 0 && c < cnt0) healed = true; }
                    if (!healed && tries < 2) Log("A pedra não pegou ainda (recarga? canalizando?) — aperto de novo", LogKind.Info);
                }
                if (!healed && cnt0 > 0 && StoneCount(Cap()) == cnt0)
                {
                    // o número não baixou: a pedra continua na bolsa (não pegou) — não cria outra, tenta de novo em 8 s
                    stoneNext = DateTime.Now.AddSeconds(8);
                    Log("A Pedra de Vida não pegou (o botão " + cfg.KeyStone + " ainda mostra " + cnt0 + ") — tento de novo em 8 s", LogKind.Warn);
                    return true;
                }
                // 1.92: a pedra é de UM uso — usou (ou não curou = não tinha) → sem pedra até criar outra fora de luta
                stoneHave = false;
                if (healed) { stoneNext = DateTime.Now.AddMinutes(2); stoneUsedAt = DateTime.Now; StonesUsed++; Log(string.Format("Curou: vida {0:0}%" + (string.IsNullOrEmpty(cfg.KeyMakeStone) ? "" : " — crio outra pedra quando a luta acabar"), after * 100), LogKind.Good); }
                else { stoneNext = DateTime.Now.AddMinutes(1); WarnOnce("stone", "A Pedra de Vida/poção (" + cfg.KeyStone + ") não curou — não tinha?" + (string.IsNullOrEmpty(cfg.KeyMakeStone) ? " Ponha a magia Criar Pedra de Vida como \"Criar pedra\" em Classe e magias." : " Crio outra fora de luta."), 180); }
                return true;
            }
            return false;
        }

        // 3.37: corta um canal (barra "Canalizando" na tela) com um toque curto no S — para a pedra/medo pegarem na hora
        void StopChannel()
        {
            if (Vision.ChannelBar(Cap()) <= 0) return;
            Hold("S", 70);
            Wait(60);
        }

        bool WarlockFight2(Frame f, double targetHp, double me, double pet)
        {
            // 3.26: se a "Emergência" é o próprio Drenar Vida, quem cuida dele é a regra "só Drenar Vida" (não aperta e espera)
            if (!string.IsNullOrEmpty(cfg.KeyEmerg) && !string.Equals(cfg.KeyEmerg, cfg.KeyDrainLife, StringComparison.OrdinalIgnoreCase) && me >= 0 && (me < cfg.StoneHp / 100.0 || (dangerNow && me < cfg.DangerHp / 100.0)) && DateTime.Now >= emergNext)
            {
                // 1.88: cura da classe (Classe e magias → Emergência): conjura e espera o tempo dela
                if (!WaitCc(cfg.KeyEmerg)) return true;
                WaitGcd();
                Key(cfg.KeyEmerg); lastSpellAt = DateTime.Now;
                Log(string.Format("Vida em {0:0}% — cura de emergência ({1})", me * 100, cfg.KeyEmerg), LogKind.Action);
                int cast = CastMs(cfg.KeyEmerg);
                Wait(Math.Max(900, cast + 400));
                double after = Vision.PlayerHp(Cap());
                emergNext = DateTime.Now.AddSeconds(after >= 0 && after - me >= 0.05 ? 6 : 20);
                loopActiveAt = DateTime.MinValue;
                if (HostileAlive(Cap())) EnsureLoopOn();
                return true;
            }
            if (!drainOnly && !string.IsNullOrEmpty(cfg.KeyFunnel) && pet >= 0 && pet < cfg.FunnelPetHp / 100.0 && me >= cfg.FunnelMinHp / 100.0
                && targetHp > 0.15 && DateTime.Now >= funnelNext)
            {
                HealPet(pet);
                return true;
            }
            // 3.21: Drenar Vida como cura (print de 08/12: 2 aranhas em cima, vida 18%, e ele não usava)
            bool lifeOk = !string.IsNullOrEmpty(cfg.KeyDrainLife) && targetHp > 0.05 && DateTime.Now >= drainLifeNext;
            // 3.25: REGRA DE LUTA (pedido de 09/12): vida abaixo de 40% → daí até o mob morrer é só Drenar Vida, canalizando
            // sem parar, e o 3 sempre no mob (se cair, taca o 3 e volta a drenar). Pedra/cura de emergência continuam na frente.
            if (!drainOnly && lifeOk && cfg.DrainOnlyHp > 0 && me >= 0 && me < cfg.DrainOnlyHp / 100.0)
            {
                drainOnly = true;
                Log(string.Format("Vida em {0:0}% — regra de luta: só {1} até o mob morrer" + (string.IsNullOrEmpty(cfg.DrainKeepKey) ? "" : " (mantendo o " + cfg.DrainKeepKey + " no mob)"), me * 100, lifeName), LogKind.Warn);
            }
            if (drainOnly && lifeOk && targetHp > 0)
            {
                // 3.53: sem mana, na regra dos 40% também vai de 1 (a luta liga o 1 quando isto devolve false)
                if (ManaOut(f)) { WarnOnce("drainnomana", "Sem mana para " + lifeName + " — usando o " + cfg.KeyLoop + " até ter 10% de mana", 20); return false; }
                string keep = (cfg.DrainKeepKey ?? "").Trim();
                // 4.62 (Regra 61): com o mob em 25% ou menos a luta normal não refaz debuff (3.39), mas esta regra ainda refazia — e refazer custa de 2 a
                // 6 s sem drenar (giro para achar o mob, recusa do WoW…). Aconteceu na última luta (ou na anterior) de 6 das 12 mortes de 12 a 18/12: em
                // 14/12 22:42:44, vida 7% e mob 9%, 3 tentativas da Ruína e morreu com o mob em ~2%; em 18/12 13:40:21, vida 32% → 15% e de novo a 11%.
                if (keep.Length > 0 && targetHp > 0.25 && DateTime.Now >= keepNext && MissingKeys(Vision.TargetDebuffSigs(f)).Contains(keep, StringComparer.OrdinalIgnoreCase))
                {
                    keepNext = DateTime.Now.AddSeconds(4);
                    Log(SN(keep) + " saiu do mob — aplicando de novo e volto a drenar", LogKind.Action);
                    if (!NextSpell(keep)) return true;
                }
                DrainLife(me, false);
                return true;
            }
            if (!string.IsNullOrEmpty(cfg.KeyDrainSoul) && !soulThisFight && targetHp > 0 && targetHp < FinisherAt()
                && (me < 0 || me > 0.30) && !dangerNow && DateTime.Now >= soulAskNext
                && !LifeForChannel(me)   // 3.44: com a vida até 70% é Drenar Vida, não Drenar Alma   // 3.24: em perigo não canaliza Drenar Alma
                // 4.54 (Regra 41; deserto, 21/12): começando com a vida até 5 pontos acima desse limite (76–79%), 7 de 7 Drenar Alma foram cortados
                // ~2 s depois pela regra de cima: 5% de mana e a espera entre magias jogadas fora, sem fragmento. Perto do limite espera o mob
                // chegar ao "Fim do mob" (15%), quando o canal termina antes de a vida cair.
                && (targetHp <= cfg.FinisherHp / 100.0 || !LifeForChannel(me - 0.05)))
            {
                // 3.23: o SoulWanted lê o número de almas 2× (OCR); com 14 almas ele era chamado a cada volta da luta (~80 ms)
                // no último terço de todo mob — a luta ficava lenta. Agora pergunta no máximo a cada 5 s.
                if (SoulWanted()) { soulThisFight = true; DrainSoul(); return true; }
                soulAskNext = DateTime.Now.AddSeconds(5);
            }
            // 3.30: papel "Canalizar (luta toda)" — pedido de 09/12: "Drenar Vida sempre ativo, canalizando enquanto o mob
            // estiver vivo; sem mana, silenciado ou atordoado, usa o 1; acabou, volta a drenar". Debuff que saiu do mob vem antes.
            if (ChannelReady(f, targetHp))
            {
                // 3.61 (11/12 12:25:45–12:26:26: mob em 24%→15%, Corrupção fora — parado, girando a câmera): esperava a luta
                // reaplicar com o mob acima de 12%, mas a luta só reaplica acima de 25% (e de 4 em 4 s). Entre 12% e 25% ninguém
                // fazia nada: nem canal, nem o 1 (o 1 também cede ao canal). Agora só espera se a reaplicação vai mesmo acontecer.
                if (MissingNow(Vision.TargetDebuffSigs(f), me).Count > 0 && targetHp > 0.25 && reapplies < 8 && (DateTime.Now - lastReapply).TotalSeconds > 4) return false;   // a luta reaplica e volta aqui (3.42: o 4 não segura o canal com a vida baixa)
                Channel();
                return true;
            }
            // almas cheias (ou sem Drenar Alma): o fim do mob vira Drenar Vida
            if (lifeOk && !soulThisFight && targetHp < cfg.FinisherHp / 100.0 && Vision.PlayerMana(f) >= 0.08
                && (me < 0 || me < 0.95))
            {
                soulThisFight = true;
                DrainLife(me, true);
                return true;
            }
            return false;
        }

        // 3.53 (pedido de 10/12 20:00; log 19:58:30: "Sem mana suficiente" e 7 s insistindo no Drenar Vida, sem o 1):
        // quase sem mana a barra azul some e era lida como "não sei" (-1), não como zero; e a regra dos 40% nem olhava a mana.
        // Sem mana = mana < 4%, ou sem barra de mana com a de vida visível, ou o WoW disse "Sem mana". Aí: só o 1 (sem magia
        // nenhuma, nem reaplicar debuff) até a mana passar de 10%.
        bool manaOut;
        bool ManaOut(Frame f)
        {
            double mana = Vision.PlayerMana(f), me = Vision.PlayerHp(f);
            if (manaOut) { if (mana >= 0.10) { manaOut = false; Log(string.Format("Mana em {0:0}% — volto às magias", mana * 100), LogKind.Info); } }
            else if ((mana >= 0 && mana < 0.04) || (mana < 0 && me >= 0)) manaOut = true;
            return manaOut;
        }
        void NoteNoManaError()
        {
            var e = Cap();
            if (!Vision.ErrorText(e) || !WinOcr.Available) return;
            string em = GameText.ReadErrorText(e).ToLowerInvariant();
            if (em.Contains("mana")) { manaOut = true; Log("O WoW disse \"" + em.Trim() + "\" — só " + SN(cfg.KeyLoop) + " até ter 10% de mana", LogKind.Warn); }
        }

        DateTime channelNext = DateTime.MinValue; string channelName = "";
        bool channelLogged;
        bool ChannelReady(Frame f, double targetHp)
        {
            if (string.IsNullOrEmpty(cfg.KeyChannel) || targetHp <= 0 || DateTime.Now < channelNext || Silenced || HardCc) return false;
            // 3.39 (pedido de 09/12 22:24): canaliza só com a vida em 60% ou menos, ou com 2 mobs batendo em nós; senão, varinha
            double meNow = Vision.PlayerHp(f);
            bool twoMobs = attackers >= 1 && (MeAttacked || PetAttacked);
            // 3.42 (pedido de 09/12 23:47): começou a drenar pela vida (até 70%), segue drenando até 80% — o Drenar Vida cura e
            // a vida passava do limite, voltava para o 1, caía e drenava de novo (cada troca perdia tempo)
            if (meNow >= 0)
            {
                if (meNow <= cfg.ChannelBelowHp / 100.0)
                {
                    if (!hpDrainMode && cfg.ChannelBelowHp < 100) Log(string.Format("Vida em {0:0}% — {1} até {2}% (ou o mob morrer)", meNow * 100, channelName.Length > 0 ? channelName : "canal", Math.Min(100, cfg.ChannelBelowHp + 10)), LogKind.Info);
                    hpDrainMode = true;
                }
                else if (meNow >= Math.Min(1.0, (cfg.ChannelBelowHp + 10) / 100.0)) hpDrainMode = false;
            }
            // 3.99 (pedido de 15/12 19:10: "a mana sobe mais rápido que a vida — acima de 80% de mana ele taca os debuffs e
            // começa só a drenar a vida"): decide UMA vez por luta, na 1ª vez que a luta pergunta (já depois dos debuffs).
            // Fica até a mana cair 20 pontos abaixo do limite (80% → 60%) ou o mob morrer. O Drenar Alma do fim (fragmentos) continua.
            if (!manaDrainChecked)
            {
                manaDrainChecked = true;
                double mn0 = Vision.PlayerMana(f);
                if (cfg.DrainManaPct > 0 && mn0 >= 0 && mn0 >= Math.Min(0.97, cfg.DrainManaPct / 100.0))
                {
                    manaDrainMode = true;
                    Log(string.Format("Mana em {0:0}% (≥ {1}%) — debuffs e só {2} nesta luta, sem o {3}", mn0 * 100, cfg.DrainManaPct, channelName.Length > 0 ? channelName : "Drenar Vida", cfg.KeyLoop), LogKind.Info);
                }
            }
            // 3.99 (pedido de 15/12 19:10: "quando ele tiver mais ou menos nos 60% de mana, para de drenar e segue a regra normal"):
            // sai 20 pontos abaixo do limite (80% → 60%)
            if (manaDrainMode)
            {
                double mnN = Vision.PlayerMana(f);
                if (mnN >= 0 && mnN < Math.Max(0.05, (cfg.DrainManaPct - 20) / 100.0))
                {
                    manaDrainMode = false;
                    Log(string.Format("Mana em {0:0}% — paro o {1} só pela mana e sigo a regra normal", mnN * 100, channelName.Length > 0 ? channelName : "Drenar Vida"), LogKind.Info);
                }
            }
            if (!hpDrainMode && !twoMobs && !manaDrainMode) return false;
            if (ManaOut(f))
            {
                if (!channelLogged) { channelLogged = true; Log("Sem mana para " + channelName + " — usando " + SN(cfg.KeyLoop) + " até ter 10% de mana", LogKind.Warn); }
                return false;
            }
            channelLogged = false;
            return true;
        }
        // Canaliza uma vez (até ~5,5 s); quem chama refaz na hora. Para: mob morreu, pedra/cura necessária, perda de controle,
        // debuff saiu do mob, ou o canal não está pegando (2,5 s sem o mob perder vida nem eu ganhar) → 10 s no 1 e tenta de novo.
        // 3.31 (print de 09/12 20:38): o tempo do canal não é fixo — se o mob bate, a barra "Canalizando" pula para a frente
        // e o canal acaba antes; com o tempo fixo de 5,6 s ele ficava parado esperando. Agora olha a barra verde embaixo do
        // personagem: sumiu = acabou → refaz na hora. Sem ver a barra (interface diferente), cai no jeito antigo (pelo tempo).
        bool castBarSeen;          // já viu a barra de canal alguma vez nesta caçada
        int castBarMisses;
        void Channel()
        {
            Step = "Canalizando " + channelName;
            WaitGcd();
            if (!HostileAlive(CapNow())) return;
            Key(cfg.KeyChannel); lastSpellAt = DateTime.Now;
            Wait(250); NoteNoManaError();   // 3.53
            if (manaOut) { loopActiveAt = DateTime.MinValue; if (HostileAlive(Cap())) EnsureLoopOn(); return; }
            // 3.69 (morte de 11/12 19:56: "não está pegando — 1 por 10 s" com vida 56% e mana 90%, 2–3 mobs batendo: ficou 10 s
            // só na varinha enquanto a vida ia a 31%). Com a vida abaixo de 60% e mana, tenta o Drenar Vida de novo em 3 s.
            ChannelWatch(cfg.KeyChannel, channelName, () =>
            {
                var q = Cap(); double qme = Vision.PlayerHp(q), qmn = Vision.PlayerMana(q);
                channelNext = DateTime.Now.AddSeconds(qme >= 0 && qme < 0.60 && qmn >= 0.10 ? 3 : 10);
                loopActiveAt = DateTime.MinValue; EnsureLoopOn();
            }, true);
        }

        // 4.54 (Regra 38; medido em 10 caçadas de 20 e 21/12): com a varinha ligada o WoW recusa 10 a 16% dos canais ("O feitiço ainda não
        // está pronto" — cada tiro tem 0,5 s de conjuração); sem ela, 0 de 711. O bot apertava uma vez e só tentava de novo 1,7 s depois, no
        // mesmo ritmo do tiro: a 2ª vez também era recusada e ele ficava 3,5 s sem curar, com a vida baixa. Agora, enquanto a barra
        // "Canalizando" não aparece, aperta de novo a cada 0,35 s. Se o canal já tinha começado, a espera entre magias (1,5 s) recusa o aperto a
        // mais e ele não corta o canal — por isso para antes de 1,3 s (o padrão do WoW é guardar o aperto feito nos últimos 0,4 s da espera;
        // não medido no WoW Forever).
        const int PressAgainMs = 350;
        void PressAgain(string key, DateTime pressedAt, ref int again)
        {
            double sinceFirst = (DateTime.Now - pressedAt).TotalMilliseconds;
            if (again >= 3 || sinceFirst > (castBarSeen ? 1300 : 1000) || (DateTime.Now - lastSpellAt).TotalMilliseconds < PressAgainMs || HardCc || Silenced) return;
            Key(key); lastSpellAt = DateTime.Now; again++;
        }

        // Acompanha um canal já apertado. true = acabou normalmente (barra sumiu / tempo); false = parou por outro motivo.
        bool ChannelWatch(string key, string name, Action notTaking, bool checkDebuffs)
        {
            var start = DateTime.Now; var pressedAt = lastSpellAt; int again = 0;
            double lastT = 2, best = -1; var lastProgress = DateTime.Now; var nextDebuffCheck = DateTime.Now.AddSeconds(1);
            bool barOn = false; DateTime barOffSince = DateTime.MinValue; int faced = 0;
            while ((DateTime.Now - start).TotalSeconds < (castBarSeen ? 9 : 5.6))
            {
                Wait(100);
                var g = Cap();
                double t = Vision.TargetHp(g), me = Vision.PlayerHp(g);
                if (t <= 0) return true;
                DeathRisk(g, t);
                if (ControlAdd(g, t)) return false;   // 3.91: 2º mob chegou durante o canal — Sedução/Medo sem esperar o canal acabar
                double bar = Vision.ChannelBar(g);
                if (bar >= 0) { barOn = true; barOffSince = DateTime.MinValue; if (!castBarSeen) { castBarSeen = true; Log("Vendo a barra \"Canalizando\" — refaço o canal assim que ela acabar", LogKind.Good); } }
                else if (barOn)
                {
                    // a barra sumiu: 2 leituras seguidas (~0,2 s) = o canal acabou → refaz já
                    if (barOffSince == DateTime.MinValue) barOffSince = DateTime.Now;
                    else return true;
                }
                else if (castBarSeen && (DateTime.Now - start).TotalMilliseconds > 1200 && (DateTime.Now - lastSpellAt).TotalMilliseconds > 900)
                {
                    // apertou e a barra não apareceu: não saiu (sem mana, longe, fora de visão…)
                    if (++castBarMisses >= 2 || again >= 2) { castBarMisses = 0; Log("O " + name + " não começou a canalizar — " + SN(cfg.KeyLoop) + " por 10 s e tento de novo", LogKind.Info); notTaking(); return false; }
                    return false;
                }
                if (barOn) castBarMisses = 0;
                if (t < lastT - 0.004) { lastT = t; lastProgress = DateTime.Now; }
                if (me > best + 0.004) { if (best >= 0) lastProgress = DateTime.Now; best = me; }
                if (HardCc || Silenced) return false;
                // pedra primeiro. 4.62 (Regra 62): menos com ela em recarga — a luta não aperta, e o canal era largado e recomeçado a cada ~1,8 s até a
                // recarga acabar: metade da cura e o dobro da mana, justo com a vida abaixo do limite da pedra
                if (StoneDue(g, me)) return false;
                if (HowlCutsChannel(g, me)) return false;   // 4.75 (Regra 105): a luta usa o Uivo de emergência na volta seguinte
                if (!barOn && Vision.ErrorText(g) && (DateTime.Now - pressedAt).TotalMilliseconds > 300)   // 4.66: canalizando, aviso nenhum é deste canal; e era 650 ms depois do aperto
                {
                    string ek = ErrorKind(g);
                    if (ek == "frente")
                    {
                        Point? p = null;
                        if (++faced > 2 || !FixFacing(ref p, key)) return false;
                        // 4.66: já apertou de novo, virado: acompanha este canal até o fim (antes voltava para a luta, que apertava outra vez e o cortava)
                        start = lastProgress = DateTime.Now; pressedAt = lastSpellAt; again = 0; nextDebuffCheck = DateTime.Now.AddSeconds(1);
                        continue;
                    }
                    if (ek == "alcance") { DropIfOutOfRange(g, ek, null); return false; }
                }
                if (!barOn) PressAgain(key, pressedAt, ref again);
                if (checkDebuffs && DateTime.Now >= nextDebuffCheck) { nextDebuffCheck = DateTime.Now.AddSeconds(1); if (t > 0.25 && MissingNow(Vision.TargetDebuffSigs(g), me).Count > 0) return false; }
                if (!castBarSeen && (DateTime.Now - lastProgress).TotalSeconds > 2.5)
                {
                    Log("O " + name + " não está pegando — " + SN(cfg.KeyLoop) + " por 10 s e tento de novo", LogKind.Info);
                    notTaking();
                    return false;
                }
            }
            return true;
        }

        DateTime drainLifeNext = DateTime.MinValue, soulAskNext = DateTime.MinValue, keepNext = DateTime.MinValue;
        bool drainOnly;   // 3.25: regra "só Drenar Vida" ligada nesta luta
        // Drenar Vida: canaliza até 5,5 s. Para se o mob morrer, a vida cair até a pedra ou não estiver pegando.
        void DrainLife(double me0, bool finisher)
        {
            Step = lifeName;
            if (!drainOnly || finisher) Log(string.Format(finisher ? "Mob com menos de {1}% — {2} ({3})" : "Vida em {0:0}% — {2} para curar ({3})", me0 * 100, cfg.FinisherHp, lifeName, cfg.KeyDrainLife), LogKind.Action);
            drainLifeNext = drainOnly ? DateTime.MinValue : DateTime.Now.AddSeconds(4);   // 3.25: na regra, recanaliza na hora
            if (!WaitCc(cfg.KeyDrainLife)) return;
            WaitGcd();
            Key(cfg.KeyDrainLife); lastSpellAt = DateTime.Now;
            Wait(250); NoteNoManaError();   // 3.53: "Sem mana suficiente" → só o 1
            if (manaOut) { loopActiveAt = DateTime.MinValue; if (HostileAlive(Cap())) EnsureLoopOn(); return; }
            // 3.31: acompanha pela barra "Canalizando" (refaz assim que acaba)
            ChannelWatch(cfg.KeyDrainLife, lifeName, () => { drainLifeNext = DateTime.Now.AddSeconds(15); }, false);
            if (drainOnly) return;   // na regra, a luta refaz o canal na hora (sem ligar o 1 no meio)
            loopActiveAt = DateTime.MinValue;
            if (HostileAlive(Cap())) EnsureLoopOn();
        }

        // Funil de Vida: canaliza (o 1 desligaria) até o pet passar de 75%, a minha vida cair 10% abaixo do limite ou 9 s.
        void HealPet(double pet0)
        {
            Step = "Funil de Vida no pet";
            Log(string.Format("Pet em {0:0}% — Funil de Vida ({1})", pet0 * 100, cfg.KeyFunnel), LogKind.Action);
            if (!WaitCc(cfg.KeyFunnel)) return;
            WaitGcd();
            selfDmgUntil = DateTime.Now.AddSeconds(10);
            Key(cfg.KeyFunnel); lastSpellAt = DateTime.Now; FunnelsUsed++;
            var end = DateTime.Now.AddSeconds(9); double pet = pet0;
            Wait(600);
            while (DateTime.Now < end)
            {
                Wait(200);
                var g = Cap();
                pet = Vision.PetHp(g); double me = Vision.PlayerHp(g);
                if (pet < 0 || pet >= 0.75 || (me >= 0 && me < cfg.FunnelMinHp / 100.0 - 0.10) || !HostileAlive(g)) break;
            }
            selfDmgUntil = DateTime.Now.AddSeconds(1.2);
            funnelNext = DateTime.Now.AddSeconds(pet > pet0 + 0.05 ? 8 : 30);
            if (pet >= 0 && pet <= pet0 + 0.02) WarnOnce("funnel", "O Funil de Vida (" + cfg.KeyFunnel + ") não curou o pet — tecla certa? pet longe?", 300);
            else if (pet >= 0) Log(string.Format("Pet curado: {0:0}%", pet * 100), LogKind.Good);
            loopActiveAt = DateTime.MinValue;
            if (HostileAlive(Cap())) EnsureLoopOn();
        }

        // Drenar Alma no fim do mob (fragmento de alma para invocar o pet de novo). Canaliza até o mob morrer (máx. 12 s).
        // 2.10: bug de 08/12 "não está coletando alma com o Drenar Alma": a 15% o mob morria (varinha + pet) antes do bot ver
        // e começar o canal. Drenar Alma entra a 30% (ou mais, se o "Fim do mob" for maior); Drenar Vida segue o ajuste.
        double FinisherAt()
        {
            bool soul = finisherName.IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0;
            return (soul ? Math.Max(cfg.FinisherHp, 30) : cfg.FinisherHp) / 100.0;
        }

        void DrainSoul()
        {
            Step = finisherName;
            bool soul = finisherName.IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0;
            Log(string.Format("Mob com menos de {0:0}% — {1} ({2}){3}", FinisherAt() * 100, finisherName, cfg.KeyDrainSoul, soul ? " para ganhar um fragmento" : ""), LogKind.Action);
            if (!WaitCc(cfg.KeyDrainSoul)) return;
            WaitGcd();
            Key(cfg.KeyDrainSoul); lastSpellAt = DateTime.Now;
            var pressedAt = lastSpellAt; int again = 0; bool barOn = false;   // 4.54 (Regra 38): recusado pelo tiro da varinha → aperta de novo
            var end = DateTime.Now.AddSeconds(12); int faced = 0;
            double last = 2; var lastDrop = DateTime.Now;
            while (DateTime.Now < end)
            {
                Wait(200);
                var g = Cap();
                double t = Vision.TargetHp(g);
                if (Vision.ChannelBar(g) >= 0) barOn = true;
                // morreu canalizando (o kill conta no laço da luta). 4.54: sem o canal ter começado, o mob morreu da varinha — não conta fragmento
                if (t <= 0) { if (barOn || !castBarSeen) { killsSinceSoul = -1; SoulsDrained++; if (Shards >= 0) Shards++; } lastDrainAt = DateTime.Now; return; }
                if (!barOn && Vision.ErrorText(g) && ErrorKind(g) == "frente")   // 4.66: aqui ele não olhava o aviso — recusado, apertava 3 vezes de costas e esperava 4 s
                {
                    Point? p = null;
                    if (++faced > 2 || !FixFacing(ref p, cfg.KeyDrainSoul)) break;
                    pressedAt = lastSpellAt; again = 0; lastDrop = DateTime.Now; continue;
                }
                if (!barOn) PressAgain(cfg.KeyDrainSoul, pressedAt, ref again);
                if (t < last - 0.004) { last = t; lastDrop = DateTime.Now; }
                DeathRisk(g, t);   // 3.24: o risco continua sendo medido durante o canal
                double me = Vision.PlayerHp(g);
                if ((DateTime.Now - lastDrop).TotalSeconds > 4 || (me >= 0 && me < cfg.StoneHp / 100.0)) break;   // não está pegando / vida baixa
                // 3.24 (morte de 09/12): canalizou o Drenar Alma com 2 mobs em cima, a vida foi de 54% a 34% — para se a vida cair
                // abaixo do "Drenar Vida para curar" ou se a luta virar perigo, para a cura/pedra/controle entrarem
                if (me >= 0 && ((cfg.DrainOnlyHp > 0 && !string.IsNullOrEmpty(cfg.KeyDrainLife) && me < cfg.DrainOnlyHp / 100.0) || (dangerNow && me < 0.60))) break;
                // 3.44: a vida caiu para a faixa do Drenar Vida (70%) — corta o Drenar Alma e vai drenar vida
                if (LifeForChannel(me)) { Log(string.Format("Vida em {0:0}% — paro o {1} e vou para o Drenar Vida", me * 100, finisherName), LogKind.Info); return; }
            }
            Log("O " + finisherName + " não terminou o mob — voltando para " + SN(cfg.KeyLoop), LogKind.Info);
            loopActiveAt = DateTime.MinValue;
            if (HostileAlive(Cap())) EnsureLoopOn();
        }

        // ---------------- descanso: dá para puxar mais um mob? ----------------
        // Guarda quanto de vida / mana / vida do pet as últimas lutas gastaram. Só puxa o próximo mob se,
        // depois de mais uma luta igual, ainda sobrar margem; senão espera encher (pedido de 04/12).
        double[] fightStart;
        readonly List<double[]> fightCosts = new List<double[]>();
        bool resting;
        readonly bool[] restLow = new bool[3];
        DateTime restKeyAt = DateTime.MinValue, restSince;
        static readonly string[] ResName = { "vida", "mana", "vida do pet" };
        static readonly double[] ResMargin = { 0.30, 0.15, 0.30 };       // o que tem que sobrar depois da luta
        static readonly double[] ResDefault = { 0.60, 0.40, 0.60 };      // antes de ter lutas medidas

        void RecordFightCost()
        {
            if (fightStart == null) return;
            var f = CapNow();
            var now = new[] { Vision.PlayerHp(f), Vision.PlayerMana(f), Vision.PetHp(f) };
            var c = new double[3];
            for (int i = 0; i < 3; i++) c[i] = fightStart[i] >= 0 && now[i] >= 0 ? Math.Max(0, fightStart[i] - now[i]) : double.NaN;
            fightCosts.Add(c);
            if (fightCosts.Count > 6) fightCosts.RemoveAt(0);
            fightStart = null;
        }

        double Need(int i)
        {
            var v = fightCosts.Select(c => c[i]).Where(x => !double.IsNaN(x)).ToList();
            double n = v.Count == 0 ? ResDefault[i] : Math.Max(0.25, Math.Min(0.95, v.Average() * 1.3 + ResMargin[i]));
            // 3.10: piso de mana escolhido nos Ajustes ("Só caça com mana acima de"; 0 = Auto = só o aprendido)
            if (i == 1 && cfg.RestManaPct > 0) n = Math.Max(n, ManaFloor);
            return n;
        }

        // 3.41: tem pedra mas ela está em recarga = não puxa o próximo mob ainda (no máx. 3 min esperando). Morte de 23:10.
        DateTime stoneWaitSince = DateTime.MinValue, stoneUsedAt = DateTime.MinValue;
        bool WaitStoneCooldown(Frame f)
        {
            if (string.IsNullOrEmpty(cfg.KeyStone) || !stoneHave || stoneSlotWrong || !StoneCooling(f)) { stoneWaitSince = DateTime.MinValue; return false; }
            // 3.58: a recarga da pedra é de 2 min depois de usar. Botão apagado sem ter usado nos últimos 2,5 min = não tem pedra
            // (o botão fica escuro com 0) → cria outra em vez de esperar para sempre (11/12 10:38–10:41).
            if ((DateTime.Now - stoneUsedAt).TotalMinutes > 2.5 && DateTime.Now >= stoneCdUntil)
            {
                if (StoneCount(f) > 0) { stoneWaitSince = DateTime.MinValue; return false; }   // 4.53: o número manda, não o brilho
                stoneHave = false; makeStoneNext = DateTime.MinValue; stoneWaitSince = DateTime.MinValue;
                Log("O botão da Pedra de Vida está apagado e não usei pedra nos últimos 2 min — não tenho pedra: crio outra", LogKind.Warn);
                return false;
            }
            if (stoneWaitSince == DateTime.MinValue) { stoneWaitSince = DateTime.Now; Log("A Pedra de Vida está em recarga — espero ela ficar pronta antes de puxar o próximo mob", LogKind.Info); }
            if ((DateTime.Now - stoneWaitSince).TotalMinutes > 3) return false;
            Step = "Esperando a Pedra de Vida sair da recarga";
            SitIfResting();
            return true;
        }

        // 3.32: piso de mana dos Ajustes (0 = Auto, sem piso)
        double ManaFloor { get { return cfg.RestManaPct <= 0 ? 0 : cfg.RestManaPct >= 100 ? 0.97 : cfg.RestManaPct / 100.0; } }   // 3.93: 100% = 97% (a leitura da barra cheia às vezes dá 98–99%)

        // 3.32: com o "Descansar antes de puxar" desligado, só o piso de mana segura o próximo mob
        bool ManaFloorOk(Frame f)
        {
            if (ManaFloor <= 0) return true;
            double m = Vision.PlayerMana(f);
            if (m < 0) { WarnOnce("manaread", "Não acho a barra de mana (azul embaixo da vida) — o \"Só caça com mana acima de " + cfg.RestManaPct + "%\" não tem como valer; me mande um print.", 300); return true; }
            if (m >= ManaFloor) return true;
            Step = "Esperando mana: " + (int)(m * 100) + "% → " + cfg.RestManaPct + "%";
            SitIfResting();
            return false;
        }

        // true = pode puxar. false = descansando (Step mostra o porquê).
        bool ReadyToPull(Frame f)
        {
            // 3.32 (09/12 "mesmo marcando para não caçar com menos de 60% de mana, ele está buscando mob"): o piso de mana
            // dos Ajustes vale sempre — antes, com o "Descansar antes de puxar" desligado, ele era pulado inteiro
            if (!cfg.RestBeforePull) { resting = false; return ManaFloorOk(f) && !WaitStoneCooldown(f); }
            if (WaitStoneCooldown(f)) return false;
            var cur = new[] { Vision.PlayerHp(f), Vision.PlayerMana(f), Vision.PetHp(f) };
            if (ManaFloor > 0 && cur[1] < 0) WarnOnce("manaread", "Não acho a barra de mana (azul embaixo da vida) — o \"Só caça com mana acima de " + cfg.RestManaPct + "%\" não tem como valer; me mande um print.", 300);
            var low = new List<string>();
            bool any = false;
            double etaMax = 0;
            for (int i = 0; i < 3; i++)
            {
                if (cur[i] < 0) continue;                        // barra não achada: não trava a caçada por ela
                // 1.75: descansando, enche o que estava baixo até dar para mais uma luta com folga (Need + 10%), não mais até 95% sempre
                // 3.23: no máximo 92% — barra cheia com o número em cima pode ser lida como 95–96% e nunca "encher"
                double goal = resting && restLow[i] ? Math.Min(0.92, Need(i) + 0.10) : Math.Min(0.92, Need(i));
                if (i == 1 && ManaFloor > 0) goal = ManaFloor;     // 3.39: com a mana mínima marcada, descansa só até ela (não +10%)
                if (DateTime.Now < barIgnoreUntil[i])             // 3.23: leitura dessa barra não subia — ignorada por um tempo
                {
                    if (i != 1 || ManaFloor <= 0) continue;
                    goal = ManaFloor;                               // 3.32: ...mas o piso de mana escolhido pelo usuário nunca é ignorado
                }
                if (i == 0) goal = LifeGoal;                       // vida: o número que o usuário escolheu (padrão 70%) ou o que o mob pede (3.16)
                if (cur[i] < goal)
                {
                    any = true;
                    string eta = "";
                    if (resting && restStart != null && restStart[i] >= 0)
                    {
                        double secs = (DateTime.Now - restSince).TotalSeconds, rate = secs > 4 ? (cur[i] - restStart[i]) / secs : 0;
                        if (rate > 0.0005) { double e = (goal - cur[i]) / rate; etaMax = Math.Max(etaMax, e); eta = " (~" + (e >= 60 ? (int)(e / 60) + " min" : (int)Math.Ceiling(e) + " s") + ")"; }
                    }
                    // 3.33: no texto, uma queda de < 3% descansando é tremida da leitura (o número em cima da barra) — mostra o maior visto
                    double show = resting && restRise[i].Best > cur[i] && restRise[i].Best - cur[i] < 0.03 ? restRise[i].Best : cur[i];
                    low.Add(ResName[i] + " " + (int)(show * 100) + "% → " + (int)Math.Round(goal * 100) + "%" + eta);
                }
            }
            if (!any)
            {
                if (resting) Log("Descansado — voltando a caçar", LogKind.Good);
                resting = false; return true;
            }
            if (!resting)
            {
                for (int i = 0; i < 3; i++) { restLow[i] = cur[i] >= 0 && cur[i] < (i == 0 ? LifeGoal : Need(i)); restRise[i].Reset(cur[i]); }
                resting = true; restSince = DateTime.Now; restStart = cur; restChecked = false;
                Log("Não dá para mais um mob agora (" + string.Join(", ", low) + ") — descansando até encher", LogKind.Info);
                if (!string.IsNullOrEmpty(cfg.RestKey) && cur[1] >= 0 && cur[1] < 0.7 && DateTime.Now > restKeyAt)
                {
                    restKeyAt = DateTime.Now.AddSeconds(30);
                    Key(cfg.RestKey);
                    Log("Apertei " + cfg.RestKey + " para recuperar mana", LogKind.Action);
                }
            }
            else
            {
                // 3.23 (09/12 "vai para o próximo mob sem vida"): antes, (a) com 3 min descansando ele voltava a caçar mesmo
                // com a vida subindo (18% → 70% leva ~5 min) e (b) se UMA barra não subia em 40 s (ex.: pet lido errado)
                // ele desligava TODO o descanso por 5 min. Agora: mana ou pet baixos que não sobem 1% em 45 s = leitura errada,
                // e só ELA é ignorada por 5 min. A VIDA nunca é ignorada (puxar com a vida baixa de verdade mata): parada,
                // ele avisa e continua descansando.
                bool hpLow = false, floorLow = ManaFloor > 0 && cur[1] >= 0 && cur[1] < ManaFloor;
                for (int i = 0; i < 3; i++)
                {
                    if (cur[i] < 0 || DateTime.Now < barIgnoreUntil[i]) continue;
                    double goal = i == 0 ? LifeGoal : Math.Min(0.92, Need(i) + (restLow[i] ? 0.10 : 0));
                    if (i == 1 && ManaFloor > 0) goal = ManaFloor;
                    if (cur[i] >= goal) { restRise[i].Reset(cur[i]); continue; }
                    if (i == 0) hpLow = true;
                    restRise[i].See(cur[i]);
                    if (restRise[i].StillSec > 45)
                    {
                        restRise[i].Reset(cur[i]);
                        if (i == 1 && cur[i] < ManaFloor) { WarnOnce("manastill", "Descansando, a mana ficou em " + (int)(cur[i] * 100) + "% por 45 s sem subir — não caço abaixo dos " + cfg.RestManaPct + "% que você marcou; confira o WoW e me mande um print se a mana estiver cheia.", 300); continue; }
                        if (i == 0) { WarnOnce("hpstill", "Descansando, a vida ficou em " + (int)(cur[i] * 100) + "% por 45 s sem subir (em combate? veneno? leitura errada?) — continuo descansando; confira o WoW e me mande um print se a vida estiver cheia.", 300); continue; }
                        barIgnoreUntil[i] = DateTime.Now.AddMinutes(5);
                        Log("Autoconferência: descansando, a " + ResName[i] + " ficou em " + (int)(cur[i] * 100) + "% por 45 s sem subir — deve ser leitura errada (barra coberta ou mudou de lugar?). Ignoro só ela no descanso por 5 min; me mande um print se repetir.", LogKind.Warn);
                    }
                }
                if ((DateTime.Now - restSince).TotalMinutes > 10)
                {
                    if (hpLow) WarnOnce("hp10", "Descansando há 10 min e a vida ainda não chegou no ponto — não puxo mob com a vida baixa; confira o WoW.", 300);
                    else if (floorLow) WarnOnce("mana10", "Descansando há 10 min e a mana ainda está abaixo dos " + cfg.RestManaPct + "% que você marcou — não puxo mob; confira o WoW.", 300);
                    else
                    {
                        Log("Descansei 10 min e não encheu — voltando a caçar assim mesmo", LogKind.Warn);
                        resting = false; restSince = DateTime.Now; return true;
                    }
                }
            }
            Step = "Descansando: " + string.Join(" · ", low);
            SitIfResting();
            return false;
        }

        double xpFillAtStart = -1;
        double[] restStart; bool restChecked;
        // 3.23: quanto tempo cada barra está sem subir (descanso e "descansar antes de andar" na rota)
        sealed class RiseWatch
        {
            // 4.69 (Regra 82, 22/12 02:38:04 "a mana ficou em 62% por 45 s sem subir"): a Armadura, a pedra e o pet gastam mana no meio do descanso, e a barra leva
            // mais de 45 s para passar do valor de antes do gasto. Na mana (Spends), cair 4% recomeça a conta do valor novo; vida que cai continua avisando.
            public bool Spends;
            double best = -1; DateTime bestAt = DateTime.Now;
            public void Reset(double v) { best = v; bestAt = DateTime.Now; }
            public void See(double v) { if (v < 0) return; if (best < 0 || v > best + 0.01 || Spends && v < best - 0.04) { best = v; bestAt = DateTime.Now; } }
            public double StillSec { get { return (DateTime.Now - bestAt).TotalSeconds; } }
            public double Best { get { return best; } }
        }
        readonly RiseWatch[] restRise = { new RiseWatch(), new RiseWatch { Spends = true }, new RiseWatch() }, travelRise = { new RiseWatch(), new RiseWatch { Spends = true }, new RiseWatch() };
        readonly DateTime[] barIgnoreUntil = new DateTime[3];

        // Quanto a barra de EXP andou nesta luta (0..1 do nível); -1 = não dá para saber (sem barra ou subiu de nível).
        double XpBarDelta() { return XpBarDelta(Cap()); }
        double XpBarDelta(Frame f)
        {
            double now = Vision.XpLevelFill(f);
            if (xpFillAtStart < 0 || now < 0 || now < xpFillAtStart) return -1;
            return now - xpFillAtStart;
        }

        // Plano B (bug de 05/12: "não identificou que subiu XP"): sem a linha de EXP no chat, conta pela barra
        // de EXP usando quanto EXP vale um nível inteiro — aprendido nas lutas em que o chat foi lido.
        bool XpFromBar() { return XpFromBar(Cap()); }
        bool XpFromBar(Frame f)
        {
            double d = XpBarDelta(f), per = learn.XpPerLevel;
            if (d < 0.002) return false;
            int got = per > 0 ? (int)Math.Round(d * per) : 0;   // 4.54: sem saber quanto vale o nível, usa a mediana das últimas lutas (abaixo)
            // 3.39 (09/12 22:00: "+1 EXP (pela barra)" com "EXP: 215" na tela): o "EXP por nível" aprendido pode estar errado.
            // Conta pela barra fora do normal (< 30% ou > 3× a mediana das últimas lutas lidas no chat) = usa a mediana.
            bool est = false;
            List<int> rg; lock (recentGains) rg = recentGains.OrderBy(x => x).ToList();
            if (rg.Count >= 3) { int med = rg[rg.Count / 2]; if (got < med * 0.3 || got > med * 3) { got = med; est = true; } }
            if (got <= 0) return false;
            GainXp(got, false);
            Log("+" + got + " EXP (" + (est ? "estimado pelas últimas lutas" : "pela barra") + " — não achei a linha no chat)", LogKind.Good);
            return true;
        }

        readonly List<int> recentGains = new List<int>();
        void GainXp(int n) { GainXp(n, true); }
        void GainXp(int n, bool fromChat)
        {
            Xp += n; LastXpGain = n; LastXpAt = DateTime.Now;
            if (fromChat && n > 0) lock (recentGains) { recentGains.Add(n); if (recentGains.Count > 10) recentGains.RemoveAt(0); }
        }

        // 4.64 (Regra 69; logs de 11 a 21/12): enquanto sobe, o número roxo às vezes sai cortado ("19" no lugar de 190) ou com um
        // dígito trocado ("584" no lugar de 184). Bem longe do de costume = só vale se a olhada seguinte der o mesmo número.
        int xpDoubt;
        int FloatXp(Frame f)
        {
            int n = GameText.ReadFloatXp(f), usual = UsualGain();
            if (n <= 0) return 0;
            if (usual == 0 || SeenGain(n)) { xpDoubt = 0; return n; }
            if (n != xpDoubt) { xpDoubt = n; return 0; }
            xpDoubt = 0;
            if (UsualXp(n, usual)) return n;
            // 4.66 (Regra 74; 22/12 02:23:36: "+2050 EXP", eram 205): o número errado também pode vir duas vezes seguidas — a linha do chat desempata
            var l = GameText.ReadXpLines(f); int c = l.Count > 0 ? GameText.ParseXp(l[l.Count - 1]) : 0;
            return c > 0 && UsualXp(c, usual) ? c : n;
        }
        static bool UsualXp(int n, int usual) { return n >= usual * 0.45 && n <= usual * 2.6; }
        int UsualGain() { lock (recentGains) return recentGains.Count == 0 ? 0 : recentGains.OrderBy(x => x).ElementAt(recentGains.Count / 2); }   // o que os últimos mobs deram (0 = ainda não sei)
        bool SeenGain(int n) { lock (recentGains) return recentGains.Contains(n); }   // 4.71 (22/12: "+83" e "+361", que mob nenhum dali dá): cada nível de mob dá sempre o mesmo número — número novo pede uma 2ª olhada

        // 1.80: rede de segurança pelo "EXP: 139" roxo que sobe do mob morto (print do usuário de 06/12).
        // A cada volta do laço: se esse texto aparece e nenhum kill foi contado nos últimos 6 s, o mob morreu sem o bot
        // perceber pela luta (alvo sumiu, pet matou, etc.) → conta o mob e o EXP lido.
        DateTime floatXpUsedAt = DateTime.MinValue;
        void CatchMissedKill(Frame f)
        {
            if ((DateTime.Now - killAt).TotalSeconds < 6 || (DateTime.Now - floatXpUsedAt).TotalSeconds < 6) return;
            int n = FloatXp(f);
            if (n <= 0) return;
            floatXpUsedAt = DateTime.Now;
            Kills++; LastProgress = DateTime.Now; killAt = DateTime.Now;
            lock (killTimes) killTimes.Add(DateTime.Now);
            DebuffsOn = new string[0];
            GainXp(n);
            Log("Vi o EXP roxo subir (+" + n + " EXP) — mob morto que a luta não tinha contado (" + Kills + ")", LogKind.Good);
            if (cfg.AutoLoot && WinOcr.Available && !BagFull) LeaveCorpse(true);   // 4.69 (Regra 85): o corpo ficava para trás (uns 21 mobs desde 14/12) — agora é a mesma volta do loot dos outros
            // 3.66 (vídeo 18:31:32–18:31:42): esse 2º mob morreu batendo em mim; 2 s depois o "fui atacado" ainda valia (dano
            // dele), o TAB pegou um mob LONGE, virou a câmera 180° e o G da volta do loot achou esse mob em vez dos corpos.
            meHist.Clear(); lastMeHit = DateTime.MinValue; lastMeHitStrong = DateTime.MinValue; petHist.Clear(); lastPetHit = DateTime.MinValue;
        }

        bool xpRead;              // 1.79: o EXP desta luta já foi lido (alvo sumiu mas entrou EXP)
        bool killGaveXp = true;   // o último mob morto deu EXP? (sem EXP e sem barra andando = mob de outro jogador → sem loot)

        void ReadXp() { ReadXpCore(Cap, Wait); }

        // 3.14b (pedido de 08/12: "faça em paralelo"): depois do kill o EXP é lido num fio de fundo enquanto ele pega o loot.
        // Usa as próprias capturas (não mexe no laço do bot). JoinXp espera ele acabar antes da próxima luta.
        Thread xpThread;
        void ReadXpAsync()
        {
            JoinXp(3500);
            killGaveXp = true;   // até saber: não deixa de pegar o loot por causa da leitura
            var hwnd = wowHwnd;
            Func<Frame> cap = () => { var fr = Wow.Capture(hwnd); return fr ?? lastFrame; };
            xpThread = new Thread(() => { try { ReadXpCore(cap, ms => Thread.Sleep(ms)); } catch { } }) { IsBackground = true, Name = "NvsXp" };
            xpThread.Start();
        }
        void JoinXp(int ms)
        {
            var t = xpThread;
            if (t != null && t.IsAlive) t.Join(ms);
        }

        // 4.57 (Regra 49): entrou EXP agora há pouco? (até ~1 s; se não entrou, não muda nada)
        bool XpCameIn()
        {
            if (!WinOcr.Available) return false;
            long x0 = Xp; bool gave = killGaveXp;
            ReadXpCore(Cap, Wait, 0.8, true);
            if (Xp > x0) return true;
            killGaveXp = gave; return false;
        }

        void ReadXpCore(Func<Frame> Cap, Action<int> Wait, double secs = 3, bool onlyLook = false)
        {
            killGaveXp = false;
            if (!WinOcr.Available) { killGaveXp = XpFromBar(Cap()) || XpBarDelta(Cap()) > 0.002; return; }
            var end = DateTime.Now.AddSeconds(secs);
            bool changed = false;
            while (DateTime.Now < end)
            {
                var f = Cap();
                var now = GameText.ChatInk(f);
                // 1º: o "EXP: 139" roxo grande em cima do personagem (06/12) — número exato, sem nada por cima
                int fx = FloatXp(f);
                if (fx > 0)
                {
                    killGaveXp = true; floatXpUsedAt = DateTime.Now;
                    GainXp(fx); chatBase = now; Log("+" + fx + " EXP", LogKind.Good);
                    double d0 = XpBarDelta(f);
                    learn.AddXpPerLevel(fx, d0);
                    return;
                }
                double c0;
                int s = GameText.ChatScroll(chatBase, now, out c0);
                if (s != 0)
                {
                    changed = true;
                    // s > 0: só as linhas que entraram embaixo; s = -1: chat estava vazio/apagado → a última linha de EXP
                    var lines = s > 0 ? GameText.ReadXpLines(f, now.Length - s - 4) : GameText.ReadXpLines(f);
                    if (s < 0 && lines.Count > 1) lines = lines.GetRange(lines.Count - 1, 1);
                    int got = lines.Sum(l => GameText.ParseXp(l)), usual = UsualGain();
                    // 4.71 (Regra 89; 22/12 03:47:59: "+3 EXP", eram uns 180): o número do chat também vem cortado (1 a 2 vezes por dia). Número que nenhum dos últimos
                    // mobs deu = junta o chat e o "EXP: N" roxo desta olhada e da seguinte e fica com o já conhecido, senão com um número normal, senão com o que mais se repete.
                    // A 2ª olhada também lê só as linhas novas (no chat inteiro, com a nova ilegível, valia a do mob anterior). Mob que dá pouco EXP mesmo repete o número e continua valendo.
                    if (got > 0 && usual > 0 && lines.Any(l => !SeenGain(GameText.ParseXp(l))))
                    {
                        var reads = new List<List<int>> { lines.Select(l => GameText.ParseXp(l)).ToList(), new List<int> { GameText.ReadFloatXp(f) } };
                        Wait(250);
                        double c2; var f2 = Cap(); var now2 = GameText.ChatInk(f2); int s2 = GameText.ChatScroll(chatBase, now2, out c2);
                        var again = s2 > 0 ? GameText.ReadXpLines(f2, now2.Length - s2 - 4) : s < 0 ? GameText.ReadXpLines(f2) : new List<string>();
                        reads.Add(again.Skip(again.Count - lines.Count).Select(l => GameText.ParseXp(l)).ToList()); reads.Add(new List<int> { GameText.ReadFloatXp(f2) });
                        reads.RemoveAll(v => v.Count != lines.Count || v.Any(n => n <= 0));
                        if (reads.Count > 0) got = reads.OrderByDescending(v => v.All(n => SeenGain(n))).ThenByDescending(v => v.All(n => UsualXp(n, usual))).ThenByDescending(v => reads.Count(o => o.SequenceEqual(v))).First().Sum();
                    }
                    if (got > 0)
                    {
                        killGaveXp = true;
                        GainXp(got); chatBase = now; Log("+" + got + " EXP", LogKind.Good);
                        double d = XpBarDelta(f);
                        learn.AddXpPerLevel(got, d);    // aprende quanto EXP vale o nível inteiro
                        return;
                    }
                }
                Wait(400);
            }
            if (onlyLook) return;
            chatBase = GameText.ChatInk(Cap());
            var fl = Cap();
            if (XpFromBar(fl)) { killGaveXp = true; return; }
            if (XpBarDelta(fl) > 0.002) killGaveXp = true;
            if (changed) WarnOnce("xp", "Não li a mensagem de EXP no chat \"Saque / Negociar\" desta vez.", 60);
            else Log("Sem mensagem de EXP nesse mob (mob cinza?)", LogKind.Info);
        }

        int lootPending;                 // corpses left behind because another mob attacked
        // 4.73 (Regra 103; 22/12 11:56: "ele está esquecendo loot algumas vezes, flagrei várias"): apanhando com a vida abaixo de 60% o loot para no meio (é o
        // combinado: luta primeiro, loot depois), mas ninguém anotava o corpo. De 11 a 22/12 ficaram 51 assim, e em 21 deles não havia outro mob: era o último
        // golpe do que acabava de morrer, e o bot descansava 1 min do lado do corpo cheio. O mesmo quando um mob vivo toma o lugar do corpo no quadro do alvo.
        // Agora todo corpo largado entra na volta do loot, que sai assim que ninguém estiver batendo.
        bool lootCut;                    // o loot deste corpo parou no meio
        int lootPresses;                 // quantos F este corpo já levou
        int leftKill = -1, leftTries;    // a conta de mobs quando ficou o último corpo (se outro morreu depois, o G acha esse outro) e as voltas já tentadas
        bool leftLoose;                  // mob que morreu fora da minha luta: talvez nem tenha sido meu alvo
        readonly List<double> leftFacings = new List<double>();   // para onde eu olhava quando ficou cada corpo: ele está nessa frente
        void LeaveCorpse(bool loose = false)
        {
            if (++lootPending == 1) leftFacings.Clear();
            leftKill = Kills; leftTries = 0; leftLoose = loose;
            MapPos p; double fa; if (!loose && lastFrame != null && Beacon.Read(lastFrame, out p, out fa) && !double.IsNaN(fa)) leftFacings.Add(fa);
        }
        DateTime killAt = DateTime.MinValue;
        bool[][] lootChatBase;           // chat na olhada anterior do loot: saque novo = o chat rolou com linha amarela/verde

        bool LootAppeared(int waitMs)
        {
            if (!WinOcr.Available) { Wait(waitMs); return false; }
            var end = DateTime.Now.AddMilliseconds(waitMs);
            do
            {
                Wait(300);
                if (LootNow()) return true;
            } while (DateTime.Now < end);
            return false;
        }

        // Confere uma vez (sem esperar) se entrou saque no chat: o chat rolou e as linhas novas têm cor de saque (funciona com linhas iguais
        // e com loot só de itens). Se a cor não disser, lê o texto amarelo dessas linhas novas.
        // 4.64 (Regra 65): o texto era lido no chat INTEIRO e comparado com a leitura do começo da caçada — a linha de dinheiro do mob ANTERIOR
        // contava como loot deste ~0,4 s depois do F, com ele ainda andando: o passo seguinte cancelava a ida e o loot ficava para trás
        // (logs de 10 a 14/12: 1.472 de 2.986 confirmações eram assim).
        bool LootNow()
        {
            if (!WinOcr.Available) return false;
            var f = CapNow(); var now = GameText.ChatInk(f); var was = lootChatBase;
            if (now == null) return false;
            // a comparação é sempre com a olhada ANTERIOR: assim uma linha velha que some (~2 min depois de entrar) não se mistura com uma que chega
            lootChatBase = now;
            if (was == null) return false;
            double c0; int sc = GameText.ChatScroll(was, now, out c0);
            if (sc == 0 || sc == -2) return false;                 // nada entrou, ou não dá para saber: não digo que pegou
            int from = sc > 0 ? now.Length - sc : 0;
            string what = GameText.LootInk(f, from) > 15 ? "Loot pego" : null;
            if (what == null)
            {
                var got = GameText.ReadLootLines(f, from - 2);
                if (got.Count == 0) return false;
                what = "Loot: " + string.Join(" · ", got.Select(GameText.ShortLoot));
            }
            lootConfirmed = true; LastProgress = DateTime.Now; Log(what, LogKind.Good);
            return true;
        }

        // Loot right after a kill. Tries, in order, checking the chat ("Você saqueia…") after each:
        // A) Interact key on the dead target, B) Interact key on the nearest corpse in front,
        // C) right-click where the mob was standing.
        // ---------------- loot com "Mover por clique" (05/12) ----------------
        // Com a opção do WoW ligada, Interagir (F) com o corpo selecionado faz o personagem ANDAR SOZINHO até ele e
        // pegar o loot (testado pelo usuário). O bot mede quanto tempo o personagem andou (a tela mexendo).
        // Se parar no meio do caminho sem loot (cerca, pedra — print de 05/12), contorna: 1º pula andando,
        // 2º recua e vai de lado pela esquerda (A), 3º pela direita (D), e aperta F de novo depois de cada um.
        // Cada movimento fica numa lista e, no fim, é desfeito de trás para frente para voltar onde estava
        // (andar para a frente se desfaz com 180° + W + 180°, pulando se travar). Isso não entra no diário.
        // Devolve 1 = pegou o loot, 2 = foi até o corpo e não veio loot, 0 = o F não fez o personagem andar.
        // Corpo selecionado? (quadro do alvo aberto e sem vida). Se não, aperta G (último inimigo) e confere de novo.
        // 3.60 (11/12: "falhando loot até depois de 1 mob só" — caçada das 10:27, 13 de 23 corpos com "O G não selecionou o
        // corpo"/"O corpo não está mais selecionado", e o print logo depois mostrava o corpo SELECIONADO, "Morto"): esperava
        // só 300 ms depois do G e o quadro do alvo ainda não tinha aparecido. Agora acompanha até 1,2 s depois de cada G.
        bool SelectCorpse(out bool alive)   // alive = no lugar do corpo veio um mob vivo
        {
            alive = false;
            for (int i = 0; i < 2; i++)
            {
                var g = CapNow();
                if (HostileAlive(g)) { ClearTarget(); alive = true; return false; }          // pegou um mob vivo: não é o corpo
                if ((Vision.TargetFramePresent(g) || Vision.TargetCorpseFrame(g)) && Vision.TargetHp(g) <= 0) return true;
                if (string.IsNullOrEmpty(cfg.LastTargetKey)) return false;
                Key(cfg.LastTargetKey);
                var until = DateTime.Now.AddMilliseconds(1200);
                while (DateTime.Now < until)
                {
                    Wait(100);
                    var h = Cap();
                    if (HostileAlive(h)) { ClearTarget(); alive = true; return false; }
                    if ((Vision.TargetFramePresent(h) || Vision.TargetCorpseFrame(h)) && Vision.TargetHp(h) <= 0) return true;
                }
            }
            return false;
        }

        // Loot com "Mover por clique" (pedido do usuário em 05/12): G → confere que o corpo está selecionado → F
        // (o WoW anda até o corpo e pega). Se não identificou o loot no chat: confere/G de novo e F de novo.
        // No máximo 2 F. Depois volta desfazendo o que andou. 0 = o F não andou nem pegou; 1 = pegou; 2 = sem loot.
        // 3.67 (pedido por voz de 11/12 20:00: "depois que ele pegou o loot, ele tenta canibalizar se estiver com vida abaixo
        // do ideal — o atalho é ALT+5"). Canibalizar (morto-vivo): come o corpo humanoide/morto-vivo ao lado, 7% de vida a
        // cada 2 s por 10 s, recarga de 2 min, levar dano interrompe. Só depois de pegar o loot (o personagem está em cima do
        // corpo), fora de luta, ninguém batendo nem mob vivo perto, vida < CannibalizeBelowHp. Para quando a vida enche,
        // quando algo bate ou em 10,5 s. Se o WoW recusar (corpo que não serve, longe), tenta de novo só no próximo corpo.
        DateTime cannibalNext = DateTime.MinValue;
        // 3.67 (11/12 20:01: "tem mobs que não vai dar para fazer, então não precisa ficar tentando"): mob que o WoW recusou
        // (fera, elemental…) fica nesta lista e não é tentado de novo nesta caçada.
        readonly HashSet<string> cannibalNo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Cannibalize()
        {
            if (!cfg.UseCannibalize || string.IsNullOrEmpty(cfg.KeyCannibalize) || DateTime.Now < cannibalNext || MustFightNow) return;
            string mob = fightName ?? lastFightName;
            if (mob != null && cannibalNo.Contains(mob)) return;
            var f = Cap();
            double me = Vision.PlayerHp(f);
            if (me < 0 || me >= cfg.CannibalizeBelowHp / 100.0) return;
            if (MeAttacked || PetAttacked || Vision.FindNameplates(f).Any(n => PlateDist(f, n) < 0.35)) return;
            Step = "Canibalizando";
            Key(cfg.KeyCannibalize);
            Wait(700);
            var e = Cap();
            string em0 = Vision.ErrorText(e) && WinOcr.Available ? GameText.ReadErrorText(e) : "";
            // 3.70 (21:20:46: "A habilidade ainda não está pronta" logo depois do loot = recarga global): espera 1,5 s e tenta 1× de novo
            if (em0.ToLowerInvariant().Contains("pronta"))
            {
                Wait(1500);
                Key(cfg.KeyCannibalize);
                Wait(700);
                e = Cap();
            }
            if (Vision.ErrorText(e))
            {
                string em = WinOcr.Available ? GameText.ReadErrorText(e) : "";
                if (em.ToLowerInvariant().Contains("pronta")) cannibalNext = DateTime.Now.AddSeconds(30);
                // só risca o mob se o WoW disse que o alvo não serve (outro erro, como distância, só pula este corpo)
                bool bad = mob != null && em.ToLowerInvariant().Contains("inv");
                if (bad) cannibalNo.Add(mob);
                Log("Canibalizar não pegou" + (em.Length > 0 ? " (WoW: \"" + em.Trim() + "\")" : "") + (bad ? " — não tento mais em " + mob : " — tento no próximo corpo"), LogKind.Info);
                return;
            }
            cannibalNext = DateTime.Now.AddMinutes(2);
            Log(string.Format("Canibalizando o corpo (vida {0:0}%)", me * 100), LogKind.Action);
            var end = DateTime.Now.AddMilliseconds(10500);
            double last = me;
            while (DateTime.Now < end)
            {
                Wait(400);
                var g = Cap();
                double h = Vision.PlayerHp(g);
                if (h >= 0) last = h;
                if (h >= 0.98) break;
                if (MeAttacked || PetAttacked) { Log("Apanhei — parei de canibalizar", LogKind.Warn); break; }
            }
            Log(string.Format("Canibalizar: vida {0:0}% → {1:0}%", me * 100, last * 100), LogKind.Good);
        }

        // 4.73 (Regra 103): free = um F só, sem alvo (na volta do loot, para o corpo que não é o do último mob).
        int ClickMoveLoot(Point? plate, bool free = false)
        {
            var moves = new List<int>();   // ms andados por cada F
            bool got = false, anyMove = false, alive = false; lootCut = false; lootPresses = 0;
            Step = "Indo até o corpo (Mover por clique)";
            for (int press = 1; press <= (free ? 1 : 2) && !got; press++)
            {
                if (free) ClearTarget();
                else if (!SelectCorpse(out alive))
                {
                    if (alive) break;
                    var d = Cap();   // 3.60: diagnóstico — o que o bot viu no quadro do alvo
                    Log((press == 1 ? "O G não selecionou o corpo" : "O corpo não está mais selecionado") + string.Format(" (quadro do alvo: {0}, barra: {1})", Vision.TargetFramePresent(d) || Vision.TargetCorpseFrame(d) ? "sim" : "não", Vision.TargetHp(d) < 0 ? "?" : ((int)(Vision.TargetHp(d) * 100)).ToString() + "%"), LogKind.Warn);   // Warn = sai print na pasta prints
                    break;
                }
                if (press == 2) Log("Não identifiquei o loot — corpo selecionado, apertando F de novo", LogKind.Action);
                bool moved; int ms = ClickWalk(out got, out moved);
                if (moved) anyMove = true;
                if (ms > 0) moves.Add(ms);
                if (got || MustFightNow) break;
            }
            lootCut = !got && (alive || MustFightNow && lootPresses < 2);
            // 3.70 (pedido de 11/12 21:25: "depois do loot ele tem que ver se dá para canibalizar"): tenta também quando foi até o
            // corpo e não veio loot (mob sem loot) — o personagem está do lado do corpo do mesmo jeito.
            if ((got || anyMove) && !MustFightNow) Cannibalize();
            int total = moves.Sum();
            if (total >= 700 && !MustFightNow)   // 4.73: com a vida baixa e um mob batendo, luta daqui mesmo (a volta leva de 3 a 5 s de costas para ele)
            {
                Log(string.Format("Andei {0:0.0} s até o corpo — voltando para onde eu estava", total / 1000.0), LogKind.Action);
                Step = "Voltando do corpo";
                int half = (int)Math.Round(180 / cfg.TurnDegPerSec * 1000);
                Hold(cfg.TurnRightKey, half);
                ForwardJumpingIfStuck(total);
                Hold(cfg.TurnRightKey, half);
            }
            if (got) return 1;
            if (!lootCut && !free) Log("Não peguei loot desse corpo (2× F)", LogKind.Info);
            return anyMove ? 2 : 0;
        }

        // 4.66 (Regra 73; caçadas de 21 e 22/12): o "Observador Silicouro" atordoa por 6 s, e atordoado o WoW não faz nada com o F. Em 14 deles os dois F
        // saíram durante o atordoamento e 10 corpos ficaram sem loot (esse mob, sem atordoamento, já vem vazio em 46% das vezes). Agora o F espera passar:
        // duas olhadas seguidas sem o aviso.
        void FreeForLoot()
        {
            if (!HardCc) return;
            var limit = DateTime.Now.AddSeconds(9); string was = Step; int free = 0;
            Step = "Atordoado — espero passar para pegar o loot";
            while (free < 2 && DateTime.Now < limit && !MustFightNow) { Wait(150); Cap(); free = HardCc ? 0 : free + 1; }
            Step = was;
        }

        // Aperta F e acompanha a caminhada do "Mover por clique": devolve quantos ms andou.
        // Bug de 05/12 (o usuário viu): andar era medido pelas coordenadas, que só mudam a cada vários passos —
        // o bot achava que o personagem tinha parado e começava a VOLTAR no meio do caminho, sem pegar o loot.
        // Agora "andando" = a cena da tela mexendo (Vision.SceneDiff) comparada com o ruído medido parado.
        // Só considera que chegou depois de 0,8 s com a tela parada; aí aperta F mais uma vez e confere o loot.
        int ClickWalk(out bool got, out bool moved)
        {
            got = false; moved = false;
            FreeForLoot(); if (MustFightNow) return 0;
            var a = Cap(); Wait(150); var b = Cap();
            double noise = Vision.SceneDiff(a, b);
            double thr = Math.Max(noise * 2.2, noise + 1.5);   // cena escura andando dá ~2,5-4 (medido nos prints)
            var start = DateTime.Now;
            Key(cfg.InteractKey); lootPresses++;
            DateTime lastMoving = DateTime.MinValue, lootAt = DateTime.MinValue, nextLootCheck = DateTime.Now.AddMilliseconds(300);
            var prev = Cap();
            while ((DateTime.Now - start).TotalSeconds < 12)
            {
                Wait(150);
                var cur = Cap();
                if (Vision.SceneDiff(prev, cur) > thr) { moved = true; lastMoving = DateTime.Now; }
                prev = cur;
                if (DateTime.Now >= nextLootCheck)
                {
                    nextLootCheck = DateTime.Now.AddMilliseconds(450);
                    if (LootNow()) { got = true; lootAt = DateTime.Now; break; }
                }
                // 4.73 (Regra 103): o F já dado termina o serviço — o loot entra de 1,0 a 1,4 s depois dele, e o personagem anda sozinho até lá de qualquer
                // jeito. Só larga antes disso com a vida abaixo de 45% (ou sem ler a vida).
                if (MustFightNow && ((DateTime.Now - start).TotalSeconds > 1.8 || Vision.PlayerHp(cur) < 0.45)) break;
                double since = (DateTime.Now - (moved ? lastMoving : start)).TotalSeconds;
                // um F só por vez (o ClickMoveLoot decide se aperta de novo): parado ou chegou → espera o loot entrar
                if ((!moved && since > 1.5) || (moved && since > 0.8))
                {
                    if (LootAppeared(MustFightNow ? 450 : 1200)) { got = true; lootAt = DateTime.Now; }
                    break;
                }
            }
            double ms = moved ? (lastMoving - start).TotalMilliseconds : 0;
            if (got && moved) ms = Math.Max(ms, Math.Min((lootAt - start).TotalMilliseconds - 600, ms + 400));
            return (int)Math.Max(0, Math.Min(11000, ms));
        }

        void JumpForward(int ms)
        {
            Input.Down("W");
            try { Wait(60); Key("SPACE"); Wait(ms - 60); }
            finally { Input.Up("W"); }
        }

        // Anda para a frente; se as coordenadas não mudarem por ~1,2 s, pula (para passar a cerca de volta).
        void ForwardJumpingIfStuck(int ms)
        {
            var p0 = HasPos ? GameText.ReadCoords(Cap()) : null;
            var lastMove = DateTime.Now; standAt = DateTime.Now;
            Input.Down("W");
            try
            {
                var end = DateTime.Now.AddMilliseconds(ms);
                while (DateTime.Now < end)
                {
                    Wait(Math.Min(300, Math.Max(1, (int)(end - DateTime.Now).TotalMilliseconds)));
                    var f = Cap(); CatchMissedKill(f);   // 4.71 (Regra 91): o pet matou o 2º mob enquanto eu voltava do corpo: não era contado e o corpo dele ficava para trás
                    if (!HasPos) continue;
                    var p = GameText.ReadCoords(f);
                    if (p.HasValue && p0.HasValue && p.Value.Dist(p0.Value) >= 0.05) { p0 = p; lastMove = DateTime.Now; }
                    else if ((DateTime.Now - lastMove).TotalSeconds > 1.2) { Key("SPACE"); lastMove = DateTime.Now; end = end.AddMilliseconds(500); }
                }
            }
            finally { Input.Up("W"); }
        }

        // Pegar o loot: chega do lado do corpo (pedido de 04/12 — print: corpo a uns metros e o F não pegava).
        // Vira para onde o mob morreu (última plaquinha) e anda para a frente (W) em passos de 400 ms apertando
        // Interagir a cada passo. Não depende da mensagem "longe demais" (nem sempre aparece). Com a mensagem anda
        // até 4 s; sem ela até 2,4 s (o mob pode não ter loot — EXP vale mais que loot). O caminho volta pelo diário.
        bool WalkToCorpse(Point? plate)
        {
            if (!WinOcr.Available) return false;
            var f = Cap();
            if (plate.HasValue)
            {
                int dx = plate.Value.X - f.W / 2;
                if (Math.Abs(dx) > f.W * 0.06) { Turn(f, dx, plate.Value.Y); Wait(150); }
            }
            lastFaceAt = DateTime.MinValue;
            bool farMsg = ErrorKind(Cap()) == "alcance";
            int walked = 0;
            // mob de longe (que ataca à distância) morre longe: quanto mais longe a última plaquinha, mais pode andar
            int limit = farMsg ? 4000 : 2400;
            if (plate.HasValue)
            {
                double dx = plate.Value.X - f.W / 2.0, dy = plate.Value.Y - f.H * 0.55;
                double d = Math.Sqrt(dx * dx + dy * dy) / f.H;
                limit = Math.Max(limit, Math.Min(7000, (int)(1500 + d * 9000)));
            }
            Log(farMsg ? "Corpo longe — andando até ele para pegar o loot" : "Indo até o corpo para pegar o loot", LogKind.Action);
            StuckReset();
            while (walked < (farMsg ? Math.Max(limit, 4000) : limit))
            {
                if (MustFightNow) return false;
                Step = "Andando até o corpo";
                WalkMs(400); walked += 400;
                if (StuckAfterWalk(400)) return false;
                lastFaceAt = DateTime.MinValue;
                Key(cfg.InteractKey);
                if (LootAppeared(700)) return true;
                string ek = ErrorKind(Cap());
                if (ek == "alcance") farMsg = true;
                else if (ek == "frente") { Point? p = null; FixFacing(ref p, cfg.InteractKey); }
            }
            Log("Não cheguei no corpo (ou o mob não tinha loot) — seguindo", LogKind.Info);
            return false;
        }

        // Conta ouro e itens das linhas novas do chat depois do loot (mesmo método da EXP: quanto o chat rolou),
        // e para de lotear se o WoW disser que a bolsa está cheia.
        void Loot(Point? plate)
        {
            // 4.53: "Bolsa cheia" valia até Parar/Iniciar, mesmo depois de ele esvaziar a bolsa. O addon conta os espaços livres: abriu lugar
            // (e faz mais de 1 min do aviso, para não ficar indo e voltando) = pega loot de novo.
            if (BagFull && Beacon.BagFree > 0 && (DateTime.Now - Beacon.BagSlotsAt).TotalSeconds < 60 && (DateTime.Now - bagFullAt).TotalSeconds > 60)
            {
                BagFull = false;
                Log("A bolsa tem " + Beacon.BagFree + " espaço(s) livre(s) — volto a pegar loot", LogKind.Good);
            }
            if (BagFull) return;
            // 3.42 (morte de 09/12 23:48): com 8–10% de vida e 14% de mana ele andou até o corpo e o 4º mob veio. Quase morto
            // ou sem mana, não anda até o corpo: fica, se recupera e deixa esse loot.
            var fl = CapNow(); double meL = Vision.PlayerHp(fl), mnL = Vision.PlayerMana(fl);
            // 3.66 (vídeo 18:31:24: vida 68%, mana 1%, nenhum mob vivo perto → deixou 2 corpos e perdeu os dois): mana baixa
            // sozinha só segura o loot se tem mob vivo perto (barra vermelha a menos de 0,35 da tela) ou alguém batendo.
            // Vida < 30% continua segurando sempre.
            bool mobNear = MeAttacked || PetAttacked || Vision.FindNameplates(fl).Any(n => PlateDist(fl, n) < 0.35);
            if ((meL >= 0 && meL < 0.30) || (mnL >= 0 && mnL < 0.15 && mobNear))
            {
                // 3.48: não abandona mais — fica para a volta do loot, que só sai depois de descansar até os mínimos
                if (WinOcr.Available) LeaveCorpse();
                Log(string.Format("Vida {0} / mana {1:0}% — não vou até o corpo agora (risco de pegar outro mob); pego depois de descansar", meL >= 0 ? (meL * 100).ToString("0") + "%" : "baixa", mnL * 100), LogKind.Warn);
                return;
            }
            bool[][] before = WinOcr.Available ? GameText.ChatInk(CapNow()) : null;
            lootConfirmed = false;
            int pendingBefore = lootPending; lootCut = false;
            LootInner(plate);
            if (before == null) return;
            if (lootCut && !lootConfirmed && lootPending == pendingBefore && !BagFull)
            {
                LeaveCorpse();
                Log(MustFightNow ? "Ainda estou apanhando e a vida está baixa — largo este corpo agora e volto para pegar o loot depois"
                    : "Um mob vivo entrou no lugar do corpo — volto para pegar o loot depois", LogKind.Warn);
            }
            // Conferência (05/12): se nada de saque entrou no chat, tenta de novo uma vez — G (corpo) + F.
            if (!lootConfirmed && lootPending == pendingBefore && !MustFightNow && !BagFull)
            {
                Wait(700);
                if (cfg.ClickMoveLoot) { }   // já tentou G + F (e pulo) no ClickMoveLoot: não anda de novo
                else if (!LootAppeared(300))
                {
                    Log("Conferência: o loot não entrou no chat — tentando de novo (G + F)", LogKind.Action);
                    Key(cfg.LastTargetKey); Wait(300);
                    var g = Cap();
                    if (HostileAlive(g)) ClearTarget();
                    else if (Vision.TargetFramePresent(g) || Vision.TargetHp(g) == 0)
                    {
                        if (cfg.ClickMoveLoot) ClickMoveLoot(null);
                        else { Key(cfg.InteractKey); LootAppeared(1500); }
                    }
                }
                if (!lootConfirmed && !LootSince(before))
                {
                    JoinXp(2000);
                    if (!killGaveXp)
                        Log("Esse mob não deu EXP nem loot — provavelmente outro jogador bateu nele primeiro (no chat não apareceu \"… morre, você ganha …\")", LogKind.Info);
                    else
                    {
                        LootMissed++;
                        Log("Conferência: esse corpo ficou sem loot (" + LootMissed + " na caçada) — pode ser mob sem loot", LogKind.Warn);
                    }
                }
            }
            // 3.14b: conferir bolsa cheia e somar ouro/itens (OCR do chat) num fio de fundo — o bot já segue para o próximo mob
            // 4.73 (Regra 103): corpo largado logo depois do F — o loot ainda pode entrar sozinho (1,0 a 1,4 s depois dele): olha mais tarde e, se entrou, não tem o que buscar
            var hwnd = wowHwnd; var before2 = before; bool left = lootCut && lootPresses > 0 && lootPending > pendingBefore;
            new Thread(() =>
            {
                try
                {
                    Thread.Sleep(left ? 1500 : 500);
                    var f = Wow.Capture(hwnd);
                    if (f == null) return;
                    if (Vision.ErrorText(f))
                    {
                        string e = GameText.ReadErrorText(f).ToLowerInvariant();
                        if (e.Contains("chei") || e.Contains("espaço") || e.Contains("espaco"))
                        {
                            // 4.33 (pedido de 20/12: "1 aviso se bolsa cheia"): só na 1ª vez da caçada — dois fios de loot ao mesmo tempo
                            // podiam ler o erro juntos e avisar duas vezes
                            bool first, told; lock (bagGate) { first = !BagFull; BagFull = true; bagFullAt = DateTime.Now; told = bagTold; bagTold = true; }
                            if (first)
                            {
                                Log("Bolsa cheia! Parei de pegar loot — a caçada segue só pela EXP.", LogKind.Warn);
                                if (!told) RaiseAlert("Bolsa cheia no WoW — o bot parou de pegar loot.");
                            }
                        }
                    }
                    var now = GameText.ChatInk(f);
                    double c0; int sc = GameText.ChatScroll(before2, now, out c0);
                    if (sc == 0) return;
                    var lines = GameText.ReadChatLines(f, sc > 0 ? now.Length - sc - 4 : -1);
                    if (sc < 0 && lines.Count > 3) lines = lines.GetRange(lines.Count - 3, 3);
                    long cu = lines.Sum(l => GameText.ParseMoney(l)); int it = lines.Sum(l => GameText.ParseItems(l));
                    if (cu > 0 || it > 0)
                    {
                        Copper += cu; Items += it;
                        Log("Saque: " + (cu > 0 ? History.Money(cu) : "") + (cu > 0 && it > 0 ? " · " : "") + (it > 0 ? it + " item(ns)" : "") + (left ? " (o corpo que larguei: não preciso voltar)" : ""), LogKind.Good);
                        if (left && lootPending > 0) lootPending--;
                    }
                }
                catch { }
            }) { IsBackground = true, Name = "NvsSaque" }.Start();
        }

        // Entrou linha com cor de saque no chat desde "before"? (última conferência antes de dizer que não pegou)
        bool LootSince(bool[][] before)
        {
            var f = Cap(); var now = GameText.ChatInk(f);
            double c0; int sc = GameText.ChatScroll(before, now, out c0);
            if ((sc > 0 || sc == -1) && GameText.LootInk(f, sc > 0 ? now.Length - sc : 0) > 15) { lootConfirmed = true; Log("Loot pego (conferido no chat)", LogKind.Good); return true; }
            return false;
        }

        void LootInner(Point? plate)
        {
            lootChatBase = GameText.ChatInk(CapNow());
            // Só deixa o loot para depois se OUTRO mob está batendo: vida (sua ou do pet) caindo depois do kill.
            // Antes usava "em combate", que continua aceso uns segundos depois de todo kill — o loot era adiado
            // e às vezes perdido (bug achado em 05/12).
            Wait(400); Cap();
            if (MustFightNow)
            {
                LeaveCorpse();
                Log("Outro mob atacando e vida baixa — luto primeiro e pego o loot depois", LogKind.Info);
                return;
            }
            if (HitAfterKill) Log("Outro mob atacando — pego o loot rapidinho antes de lutar", LogKind.Info);
            Step = "Pegando o loot";
            Shot("corpo_no_chao");
            Wait(300);
            // A: seleciona o corpo com "Selecionar último inimigo" (G) e aperta Interagir (F)
            if (!string.IsNullOrEmpty(cfg.LastTargetKey))
            {
                var g = Cap();
                if (!(Vision.TargetFramePresent(g) && Vision.TargetHp(g) <= 0)) { Key(cfg.LastTargetKey); Wait(250); }
                g = CapNow();
                if (HostileAlive(g)) { ClearTarget(); lootCut = cfg.ClickMoveLoot; }   // pegou um mob vivo: não é o corpo
                else if (cfg.ClickMoveLoot && WinOcr.Available)
                {
                    int r = ClickMoveLoot(plate);
                    if (r == 1) return;                                 // pegou
                    if (r == 2 || lootCut) return;                      // andou até o corpo e não tinha loot, ou parou no meio
                    // o F não andou: "Mover por clique" desligado no WoW? Não sai andando atrás do corpo.
                    WarnOnce("clickmove", "O F não fez o personagem andar (corpo colado sem loot, ou \"Mover por clique\" desligado no WoW: Opções → Controles).", 300);
                    return;
                }
                else
                {
                    Key(cfg.InteractKey);
                    if (LootAppeared(1200)) return;
                    if (WalkToCorpse(plate)) return;
                    plate = null;                                       // andou: a posição antiga na tela não vale mais
                }
            }
            else
            {
                Key(cfg.InteractKey);
                if (LootAppeared(1200)) return;
            }
            if (!WinOcr.Available) { Log("Loot: apertei " + cfg.InteractKey + " (sem leitura do chat para confirmar)", LogKind.Action); return; }
            if (cfg.ClickMoveLoot) return;   // com "Mover por clique" só o G + F: não gira nem anda procurando corpo

            // B: botão direito onde o mob caiu — NÃO com "Mover por clique": o clique no chão faria o personagem andar
            if (plate.HasValue && !cfg.ClickMoveLoot)
            {
                var f = Cap();
                foreach (int dy in new[] { 70, 45, 100 })
                {
                    var p = Scr(f, plate.Value.X, plate.Value.Y + f.L(dy));
                    if (Avoid.Contains(p)) continue;
                    ClickAt(p, true);
                    ParkMouse(f);
                    if (LootAppeared(900)) { if (HostileAlive(Cap())) ClearTarget(); return; }
                    if (HostileAlive(Cap())) { ClearTarget(); break; }  // clicked a living mob by mistake
                }
            }
            // C: gira primeiro para o lado onde o mob estava (esquerda se não sei), apertando F
            bool left = !plate.HasValue || plate.Value.X <= Cap().W / 2;
            if (ScanLoot(left) > 0) return;
            Log("Nenhum loot encontrado em volta (mob sem loot ou corpo longe)", LogKind.Info);
            Shot("loot_falhou");
        }

        // Turns in 45° steps pressing the Interact key at each heading: first 3 steps to one side,
        // then 3 to the other, then behind; finally turns back to the original heading.
        // Giro: Q = esquerda, E = direita (no WoW do usuário); A/D andam de lado. Returns how many loots appeared.
        int ScanLoot(bool leftFirst)
        {
            Step = "Procurando o corpo (girando " + (leftFirst ? "para a esquerda" : "para a direita") + ")";
            ClearTarget();
            int stepMs = (int)Math.Round(45 / cfg.TurnDegPerSec * 1000);
            int sgn = leftFirst ? -1 : 1;
            int[] offsets = { 0, 1, 2, 3, -1, -2, -3, 4 };
            int cur = 0, found = 0;
            foreach (int o in offsets)
            {
                if (MustFightNow) { Log("Combate — paro de procurar loot", LogKind.Warn); break; }
                int target = o * sgn;
                if (target != cur) { TurnMs((target - cur) * stepMs); cur = target; }
                Key(cfg.InteractKey);
                if (LootAppeared(800))
                {
                    found++;
                    Key(cfg.InteractKey);                   // pode ter outro corpo na mesma direção
                    if (LootAppeared(700)) found++;
                    if (lootPending <= 1) break;            // um corpo só: achou, para
                }
            }
            if (cur != 0) TurnMs(-cur * stepMs);              // volta a olhar para onde olhava
            return found;
        }

        // Out of combat: look for corpses left behind during a fight.
        void LootSweep()
        {
            Log("Procurando loot que ficou para trás (" + lootPending + ")", LogKind.Action);
            int found = 0, all = lootPending; leftTries++;
            lootChatBase = GameText.ChatInk(Cap());   // 4.64: compara com o chat de agora, não com o do último corpo
            if (cfg.ClickMoveLoot)
            {
                lootPresses = 0;
                // G (último inimigo) + F, que com "Mover por clique" anda até o corpo. 4.73 (Regra 103): o G só acha o ÚLTIMO — se outro mob morreu depois do
                // corpo que ficou, é nesse outro, já saqueado, que ele cai
                Action last = () => { if (found < all && leftKill == Kills && !MustFightNow && !string.IsNullOrEmpty(cfg.LastTargetKey) && ClickMoveLoot(null) == 1) found++; };
                // F sem alvo, olhando para onde eu olhava quando o corpo ficou: o WoW pega o corpo com loot que está na frente ("SoftTargetInteract 3", ligado no
                // WoW dele). Só vira para as direções guardadas (a mais nova primeiro): não sai girando nem andando atrás de corpo (pedido dele, 1.50)
                Action front = () =>
                {
                    var dirs = new List<double>();
                    for (int i = leftFacings.Count - 1; i >= 0; i--) if (!dirs.Any(d => Math.Abs(Math.IEEERemainder(leftFacings[i] - d, 360)) < 25)) dirs.Add(leftFacings[i]);
                    if (dirs.Count == 0) dirs.Add(double.NaN);   // sem o farol do addon: só para onde já estou olhando
                    foreach (double dir in dirs)
                    {
                        if (found >= all || MustFightNow) return;
                        if (!double.IsNaN(dir)) TurnToFacing(dir, 12);
                        while (found < all && !MustFightNow && ClickMoveLoot(null, true) == 1) { found++; Log("F sem alvo: peguei o corpo que tinha ficado", LogKind.Good); }
                    }
                };
                if (leftLoose) { front(); last(); }
                else { last(); if (all > 1 || lootPresses == 0) front(); }
            }
            else found = ScanLoot(true);
            if (found < all && MustFightNow && leftTries < 3)
            {
                lootPending = all - found;
                Log("Voltaram a me bater — o loot que ficou para trás espera", LogKind.Info);
                return;
            }
            LootMissed += Math.Max(0, all - found);
            Shot(found > 0 ? "volta_loot_ok" : "volta_loot_nada");
            Log(found > 0 ? "Pegou " + found + " loot(s) em volta" : "Nenhum corpo com loot ao alcance", found > 0 ? LogKind.Good : LogKind.Info);
            lootPending = 0;
        }

        // ---------------- diagnostics (F6) ----------------

        static readonly object printGate = new object();
        // Saves exactly what the bot sees of the WoW window, plus what it read from it.
        public string SaveSnapshot()
        {
            string proc;
            var h = Wow.ForegroundWow();
            if (h == IntPtr.Zero) h = Wow.WindowUnderMouse(out proc);
            if (h == IntPtr.Zero) return "!Clique no WoW e aperte F6 de novo.";
            var f = Wow.Capture(h);
            if (f == null) return "!Não consegui capturar a janela do WoW.";
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string stamp = "NvsHunting_print_" + DateTime.Now.ToString("HHmmss"), name = stamp + ".png";
            // 4.78 (Regra 115): dois F6 no mesmo segundo gravavam no mesmo arquivo, e o erro do segundo fechava o app inteiro no meio da caçada
            lock (printGate)
            {
                for (int i = 2; System.IO.File.Exists(System.IO.Path.Combine(dir, name)); i++) name = stamp + "_" + i + ".png";
                using (var bmp = f.Crop(0, 0, f.W, f.H)) bmp.Save(System.IO.Path.Combine(dir, name), System.Drawing.Imaging.ImageFormat.Png);
            }
            var plates = Vision.FindNameplates(f);
            return string.Format("Print salvo na Área de Trabalho: {0} — placas vistas: {1}, alvo {2:0}%, pet {3:0}%, combate {4}",
                name, plates.Count, Math.Max(0, Vision.TargetHp(f)) * 100, Math.Max(0, Vision.PetHp(f)) * 100, Vision.CombatIcon(f) ? "sim" : "não");
        }

        // ---------------- calibration (F8) ----------------

        // Marks the action-bar icon under the mouse. Returns a message for the log.
        public string MarkIcon(bool buff)
        {
            string proc;
            var h = Wow.WindowUnderMouse(out proc);
            if (h == IntPtr.Zero) return "!O mouse está em cima do Nvs Hunting. Coloque o mouse em cima do ícone dentro do WoW e aperte a tecla de novo.";
            var f = Wow.Capture(h);
            if (f == null) return "!Não consegui capturar a janela debaixo do mouse (" + proc + ").";
            Vision.LocateBars(f); Vision.CheckBars();   // 4.71 (Regra 92): sem o conferidor, F7/F8 no meio da caçada trocava o lugar das barras pelo da fileira de cima
            Native.POINT c; Native.GetCursorPos(out c);
            int x = c.X - f.OX, y = c.Y - f.OY;
            if (!f.In(x, y)) return "!O mouse não está dentro do WoW.";
            if (!proc.StartsWith("Wow", StringComparison.OrdinalIgnoreCase))
                Log("Aviso: a janela debaixo do mouse é \"" + proc + "\", não parece o WoW.", LogKind.Warn);
            // snap to the nearest action-button centre when the mouse is on one
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < (row == 0 ? Ref.TopCount : 12); i++)
                {
                    var sc = Vision.SlotCenter(f, row == 0, i);
                    if (Math.Abs(sc.X - x) <= f.L(Ref.IconSize * 0.45) && Math.Abs(sc.Y - y) <= f.L(Ref.IconSize * 0.45)) { x = sc.X; y = sc.Y; }
                }
            double rx = Math.Round(f.RefX(x, Anchor.Center), 1), ry = Math.Round(f.RefY(y), 1);
            if (buff)
            {
                // snap to the icon centre: crop a bar-icon-sized square around the mouse
                int half = f.L(Ref.IconSize) / 2;
                using (var crop = f.Crop(x - half, y - half, 2 * half, 2 * half))
                {
                    System.IO.Directory.CreateDirectory(Config.Dir);
                    crop.Save(Config.BuffIconPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                cfg.BuffSlotX = rx; cfg.BuffSlotY = ry; cfg.Save();
                reloadBuffIcon = true;
                return string.Format("Ícone do BUFF marcado (posição {0:0}, {1:0}).", rx, ry);
            }
            {
                int half = f.L(Ref.IconSize) / 2;
                using (var crop = f.Crop(x - half, y - half, 2 * half, 2 * half))
                {
                    System.IO.Directory.CreateDirectory(Config.Dir);
                    crop.Save(Config.PetIconPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            cfg.PetSlotX = rx; cfg.PetSlotY = ry; cfg.Save();
            return string.Format("Ícone do PET marcado (posição {0:0}, {1:0}).", rx, ry);
        }

    }
}
