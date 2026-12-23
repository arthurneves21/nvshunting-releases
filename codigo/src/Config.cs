using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NvsHunting
{
    // Settings saved in %APPDATA%\NvsHunting\config.ini (created on first run).
    public sealed class Config
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NvsHunting");
        static string FilePath { get { return Path.Combine(Dir, "config.ini"); } }
        public static string BuffIconPath { get { return Path.Combine(Dir, "buff_icon.png"); } }
        public static string PetIconPath { get { return Path.Combine(Dir, "pet_icon.png"); } }

        public string KeyOpener = "3,2";     // sequência de abertura: 3 e depois 2 (pedido do usuário)
        public int SecondDelayMs = 2000;     // espera máx. pelo 2 terminar antes do 1 (o 1 cancelaria um cast)
        public bool SeqHas2 = false;         // migração: configs antigas tinham só "3"
        public string KeyLoop = "1";         // auto-repeat attack (user's ability 1)
        public int OpenerDelayMs = 1600;     // max wait for the opener debuff before pressing it again
        public string BuffKey = "0";         // tecla do buff no WoW (pedido de 02/12); vazio = botão direito no ícone marcado (F7)
        public string InteractKey = "F";     // WoW "Interagir com alvo" (pega o loot do corpo selecionado)
        public string LastTargetKey = "G";   // WoW "Selecionar último inimigo" (seleciona o corpo do mob que morreu)
        public string TurnLeftKey = "Q", TurnRightKey = "E";   // no WoW do usuário: Q vira à esquerda, E vira à direita (A/D andam de lado)
        public double MaxWalkSec = 2;        // how long it may walk toward a mob (0 = never walks)
        public bool AutoBuff = true, AutoPet = true, AutoLoot = true, ReturnHome = true;
        public bool TopMost = true;
        public bool RadarOpen = true;        // radar aberto embaixo do Ao vivo (1.63)
        public bool OnlyDefend = true;
        public int RestHpPct = 70;           // 1.77: com essa vida (%) já pode puxar o próximo (pedido: "pode voltar a caçar com 70%")
        public bool RestBeforePull = true;   // caçando sozinho: só puxa se vida/mana/pet aguentam mais um mob
        public string RestKey = "";          // tecla opcional para recuperar mana no descanso (beber etc.)
        public bool SitRest = true;          // 3.28: descansando, senta (pedido de 09/12: "sentado recupero 33% mais vida")
        public string KeySit = "X";          // tecla Sentar/Levantar do WoW (padrão do jogo: X) — confira nas Teclas do WoW
        // 1.87: bruxo — tudo DESLIGADO até o usuário pôr a tecla (não inventar teclas do WoW dele)
        public string KeyLifeTap = "";       // Conversão de Vida (Life Tap): vida → mana, parado e fora de luta
        public int LifeTapMinHp = 80;        // só usa com a vida acima disso (%)
        public int LifeTapMaxMana = 50;      // ...e a mana abaixo disso (%)
        public string KeyStone = "";         // Pedra de Vida / poção na luta
        public int StoneHp = 35;             // usa com a vida abaixo disso (%)
        public string KeyFunnel = "";        // Funil de Vida (Health Funnel) no pet na luta
        public int FinisherHp = 15;          // 1.95: "Fim do mob" (Drenar Vida/Alma) com o mob abaixo disso (%) — pedido de 07/12
        public bool RouteOn = false, RouteBackForth = false;   // 1.98: rota (waypoints)
        public string Route = "";                // "x,y;x,y" (coordenadas do mapa, marcadas com F12)
        public int RouteLooks = 1;
        public bool RouteHuntOnWay = true;
        public int RouteStayMin = 3;
        public double RouteReach = 0.6;           // 2.15: perto assim do ponto (no mapa) já conta como chegou              // 2.14: tempo máximo em cada ponto (min; 0 = sem limite)        // 2.03: caça mob que aparecer no caminho entre os pontos
        public string Routes = "";                // 1.99: rotas com nome: "nome|x,y;x,y¦nome|…"
        public string RouteName = "";             // rota escolhida ("" = sem nome)
        public string RouteDraft = "";            // 3.19: pontos da rota sem nome (não se perdem ao passar por outra rota com ◀ ▶)

        public List<KeyValuePair<string, string>> RouteList()
        {
            var l = new List<KeyValuePair<string, string>>();
            foreach (var part in (Routes ?? "").Split(new[] { '¦' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int bar = part.IndexOf('|');
                if (bar > 0) l.Add(new KeyValuePair<string, string>(part.Substring(0, bar), part.Substring(bar + 1)));
            }
            return l;
        }
        void SetRouteList(List<KeyValuePair<string, string>> l)
        {
            Routes = string.Join("¦", l.Select(kv => kv.Key + "|" + kv.Value).ToArray());
        }
        public static string CleanName(string n) { return (n ?? "").Replace("|", "").Replace("¦", "").Replace("=", "").Replace("\r", "").Replace("\n", "").Trim(); }
        public void SaveRouteAs(string name)
        {
            name = CleanName(name);
            var l = RouteList();
            int i = l.FindIndex(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase));
            var e = new KeyValuePair<string, string>(name, Route ?? "");
            if (i >= 0) l[i] = e; else l.Add(e);
            SetRouteList(l); RouteName = name; Save();
        }
        public void SelectRoute(string name)
        {
            // 3.19: saindo da rota sem nome, guarda os pontos dela; voltando para "(sem nome)", eles voltam
            if (string.IsNullOrEmpty(RouteName)) RouteDraft = Route ?? "";
            var kv = RouteList().FirstOrDefault(r => r.Key == name);
            if (kv.Key == null) { RouteName = ""; Route = RouteDraft ?? ""; }
            else { RouteName = kv.Key; Route = kv.Value; }
            Save();
        }
        public void DeleteRoute(string name)
        {
            var l = RouteList(); l.RemoveAll(r => r.Key == name); SetRouteList(l);
            if (RouteName == name) { RouteName = ""; Route = RouteDraft ?? ""; }
            Save();
        }
        // os pontos mudaram (F12, Apagar último, Limpar): a rota com nome escolhida é atualizada junto
        public void SyncNamedRoute()
        {
            if (string.IsNullOrEmpty(RouteName)) { Save(); return; }
            SaveRouteAs(RouteName);
        }                // voltas olhando em volta sem mob antes de ir para o próximo ponto
        public bool OpenBag = false;           // 1.94: abrir itens da bolsa (mariscos, bolsinhas) fora de luta
        public string KeyOpenBag = "CTRL+F12";  // tecla que o addon liga no WoW para abrir o próximo item (troque se já usa)
        public int OpenBagEveryMin = 15;
        public bool GroupAvoid = true;         // 3.00: não puxar mob em grupo (espera separarem)
        public int GroupWaitSec = 25;          // 3.00: quanto tempo espera o grupo se separar
        public bool DeathCam = true;
        public bool ObsPrints = true;          // 3.38: prints pequenos em %AppData%\NvsHunting\prints (a cada 20 s e nos momentos importantes), últimos 300
        public bool BackdropBlur = false;      // 4.26: vidro fosco (desfoque do Windows). 4.27: DESLIGADO por padrão — ele tirava a transparência (17/12 16:10)
        public int BackdropPct = 50;           // 4.25 (pedido de 17/12 12:51): fundo ametista da janela completa (0 = sem fundo; 50% = metade transparente)
        public int UiSize = 125;               // 4.20: tamanho do visual (100–200%; padrão 125%, escolhido por mim a pedido dele)
        public int DrainManaPct = 80;          // 3.99 (pedido de 15/12 19:10: "a mana sobe mais rápido que a vida"): começou a luta com mana nisso ou mais → debuffs e depois só Drenar Vida (0 = não)
        public int ChannelBelowHp = 75;        // 3.39: Canalizar (Drenar Vida) só com a vida nisso ou menos, ou com 2 mobs batendo (3.42: 70%; 3.45: 80%; 3.46: 75%, pedido de 10/12 00:48 — "80 está muito alto")
        public int MaxShards = 16;             // 3.54 (pedido de 10/12 23:03: "agora 16 almas com a bolsa nova"): limite do Drenar Alma
        public string LowSkipKeys = "4";       // 3.42 (pedido de 09/12 23:52): com a vida baixa essas teclas NÃO são tacadas (só o 3 e o 2)
        public int LowSkipHp = 50;             // 3.43 (correção de 09/12 23:58: "o 4 não buffa com menos de 50% de vida"): abaixo disso
        public string KeyCamera = "";          // 3.39: tecla do WoW "Visão 1" da câmera (Atalhos → Câmera) — põe a câmera atrás do personagem
        public bool ControlAdds = true;          // 3.16: 2º mob na luta → Sedução do pet (ou Medo) nele
        public string KeyHowl = "";            // 3.97: Uivo do Terror (pedido de 15/12 18:33: "esse é o nosso fear agora") — vazio = Sedução/Medo como antes
        public string KeyControl = "6";          // 3.16: Medo (o usuário: "medo fica no 6"); também vem do papel "Controle" na caixa de magias
        public string KeyPetControl = "UP";      // 3.16: Sedução da Súcubo ("fica na seta para cima")           // 3.11: câmera de morte (vídeo dos últimos 30 s em Vídeos\Nvs Hunting)
        public int RestManaPct = 0;            // 3.10: só caça com mana acima disso (0 = Auto: o que ele aprende das lutas)
        public int DangerHp = 60;              // 3.00: em perigo usa pedra/emergência com a vida abaixo disso (0 = desligado)
        public int RangeMarginMs = 250;      // 1.94: depois que o rótulo da tecla fica branco, anda mais isso (ms)
        public int FunnelPetHp = 30;         // pet abaixo disso (%)
        public int FunnelMinHp = 55;         // e a minha vida acima disso (%)
        public string KeyDrainLife = "";     // 3.21: Drenar Vida (cura em luta + fim do mob quando as almas estão cheias)
        public int DrainOnlyHp = 40;          // 3.25: regra de luta — vida abaixo disso: só Drenar Vida (canalizando sem parar) até o mob morrer
        public string DrainKeepKey = "3";
        public string KeyChannel = "";        // 3.30: papel "Canalizar (luta toda)" — ex.: Drenar Vida canalizando a luta inteira     // 3.25: ...mantendo só essa tecla (debuff) no mob
        public string KeyDrainSoul = "";     // Drenar Alma no fim da luta (fragmento de alma para invocar o pet)
        public int DrainSoulEvery = 3;       // a cada N mobs
        // 1.88: Classe e magias (lista lida do jogo pelo addon)
        public string ClassSel = "";         // classe aberta na janela (WARLOCK...)
        public string FavClasses = "";       // favoritas, na ordem (vão para o topo)
        public string SpellBinds = "";       // WARLOCK|Corrupção=debuff:3¦...
        public string WowDir = "";           // pasta do WoW (para achar o WTF com a lista)
        public string KeyAttacks = "";       // magias "Ataque" (uma vez na abertura, depois dos debuffs)
        public string KeyCannibalize = "ALT+5";  // 3.67 (pedido por voz de 11/12 20:00, tecla dita por ele: ALT+5): Canibalizar (morto-vivo) no corpo depois do loot
        public int CannibalizeBelowHp = 85;
        public bool UseCannibalize = true;       // 3.68: liga/desliga nos Ajustes      // 3.67: só canibaliza com a vida abaixo disso (%)
        public string KeyPetFollow = "SHIFT+F2"; // 4.01: "Seguir" do pet (patinha no slot SHIFT+F2 da barra do pet — print dele de 15/12 17:11)
        public string KeyPetAttack = "SHIFT+F1"; // 3.51 (pedido de 10/12 17:39; tecla dita por ele: SHIFT+F1): "Atacar" do pet — SÓ depois do Medo no 2º mob, para o pet voltar ao principal (o pet atacar primeiro continua fora)
        public string KeyPet = "";           // 1.91: magia de invocar o pet (Classe e magias → Invocar pet); vazio = clique no ícone marcado (F8)
        public string KeyEmerg = "";
        public string KeyMakeStone = "";     // 1.92: Criar Pedra de Vida (fora de luta, sem pedra e com alma)         // magia de "Emergência" (cura) com a vida baixa
        public int HuntRange = 2;            // caçando: 1 perto, 2 média, 3 longe (distância na tela até a plaquinha)
        public bool ClickMoveLoot = true;    // "Mover por clique" ligado no WoW: o F anda sozinho até o corpo (testado pelo usuário em 05/12)
        public int MobLevels = 1;            // caçando: 1 = só verde e amarelo, 2 = até laranja, 3 = todos (cor do nível na plaquinha)
        public bool AlarmSound = true;       // alarme no PC quando morre ou o WoW desconecta
        public bool AutoReconnect = true;    // 4.79 (Regra 4): o servidor caiu → volta ao jogo sozinho (só clica nos botões do WoW; nunca digita nem guarda senha)
        // 4.31 (19/12): avisos e comandos pelo Telegram (no lugar do e-mail). Só a conversa TgChat recebe e manda.
        public bool TgOn = false, TgRemote = true;
        public string TgToken = "";         // chave do bot, cifrada com DPAPI (só abre neste usuário do Windows)
        public long TgChat = 0;             // conversa pareada pelo código (0 = nenhuma)
        public string UpdateRepo = DefaultUpdateRepo;      // de onde o app se atualiza (version.txt + NvsHunting.exe)
        // 4.49 (Regra 28, pedido de 20/12): "Atualizar sozinho" desligado = UpdateRepo com um nome que não pode existir no GitHub (usuário
        // não começa com hífen; conferido em 20/12: a API e o raw dão 404). A versão nova entende "desligado"; as antigas (a 4.42 do ramo
        // a-versao-que-deu-certo) só acham "o repositório de versões não existe" e não se atualizam — é o que segura a volta para ela.
        public const string DefaultUpdateRepo = "arthurneves21/nvshunting-releases", UpdateOffRepo = "-atualizacao-desligada-/nvshunting";
        public bool AutoUpdate { get { return UpdateRepo != UpdateOffRepo; } set { UpdateRepo = value ? DefaultUpdateRepo : UpdateOffRepo; } }
        // o config.ini no disco já diz "não atualiza"? (a volta de versão só troca o .exe com isso gravado)
        public static bool SavedUpdateOff()
        {
            try { return File.Exists(FilePath) && File.ReadAllLines(FilePath).Any(l => l.Trim() == "UpdateRepo=" + UpdateOffRepo); }
            catch { return false; }
        }

        // Action-bar positions in 1920x1080 reference pixels; NaN = not set.
        public double BuffSlotX = double.NaN, BuffSlotY = double.NaN;
        public double PetSlotX = double.NaN, PetSlotY = double.NaN;

        public int PetWaitMs = 15000;        // max wait for the summon cast
        public double HomeTolerance = 0.15;
        public double MaxRoam = 1.5;         // 1.82: raio máximo (unidades do mapa) longe do ponto inicial; passou disso não puxa nada e volta
  // map units (the x.y numbers under the minimap)
        public double TurnDegPerSec = 180;   // WoW keyboard turn speed (assumed default, closed loop corrects)
        public double RangeTintDrop = 0.5;   // icon (G+B)/2R below baseline*this => out of range (uncalibrated)
        public int WindowX = -1, WindowY = -1;
        public string TurnCalibrated = "";   // dia da última medição do giro pelo minimapa

        public bool HasBuffSlot { get { return !double.IsNaN(BuffSlotX) && !double.IsNaN(BuffSlotY); } }
        public bool HasPetSlot { get { return !double.IsNaN(PetSlotX) && !double.IsNaN(PetSlotY); } }

        static string D(double v) { return double.IsNaN(v) ? "" : v.ToString("0.0", CultureInfo.InvariantCulture); }
        static double PD(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }

        static readonly object saveLock = new object();
        // 1.88: o bot (thread dele) e a tela salvam ao mesmo tempo às vezes — trava e grava num .tmp antes de trocar,
        // para nunca sobrar um config.ini pela metade (perdia as teclas).
        bool noSave;             // 4.29: não consegui ler o config.ini nem a cópia — não grava o padrão por cima dele
        public string LoadNote;  // aviso para o Ao vivo
        static string BackupPath { get { return FilePath + ".bak"; } }
        public void Save()
        {
            if (noSave) return;
            lock (saveLock)
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("; Nvs Hunting");
                sb.AppendLine("KeyOpener=" + KeyOpener);
                sb.AppendLine("SecondDelayMs=" + SecondDelayMs);
                sb.AppendLine("SeqHas2=True");
                sb.AppendLine("KeyLoop=" + KeyLoop);
                sb.AppendLine("OpenerDelayMs=" + OpenerDelayMs);
                sb.AppendLine("InteractKey=" + InteractKey);
                sb.AppendLine("BuffKey=" + BuffKey);
                sb.AppendLine("LastTargetKey=" + LastTargetKey);
                sb.AppendLine("TurnLeftKey=" + TurnLeftKey);
                sb.AppendLine("TurnRightKey=" + TurnRightKey);
                sb.AppendLine("MaxWalkSec=" + MaxWalkSec.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("AutoBuff=" + AutoBuff);
                sb.AppendLine("AutoPet=" + AutoPet);
                sb.AppendLine("AutoLoot=" + AutoLoot);
                sb.AppendLine("ReturnHome=" + ReturnHome);
                sb.AppendLine("TopMost=" + TopMost);
                sb.AppendLine("RadarOpen=" + RadarOpen);
                sb.AppendLine("OnlyDefend=" + OnlyDefend);
                sb.AppendLine("RestBeforePull=" + RestBeforePull);
                sb.AppendLine("RestHpPct=" + RestHpPct);
                sb.AppendLine("RestKey=" + RestKey);
                sb.AppendLine("SitRest=" + SitRest);
                sb.AppendLine("KeySit=" + KeySit);
                sb.AppendLine("KeyLifeTap=" + KeyLifeTap);
                sb.AppendLine("LifeTapMinHp=" + LifeTapMinHp);
                sb.AppendLine("LifeTapMaxMana=" + LifeTapMaxMana);
                sb.AppendLine("KeyStone=" + KeyStone);
                sb.AppendLine("StoneHp=" + StoneHp);
                sb.AppendLine("KeyFunnel=" + KeyFunnel);
                sb.AppendLine("FunnelPetHp=" + FunnelPetHp);
                sb.AppendLine("RangeMarginMs=" + RangeMarginMs);
                sb.AppendLine("FinisherHp=" + FinisherHp);
                sb.AppendLine("RouteOn=" + RouteOn);
                sb.AppendLine("RouteBackForth=" + RouteBackForth);
                sb.AppendLine("Route=" + Route);
                sb.AppendLine("RouteLooks=" + RouteLooks);
                sb.AppendLine("RouteHuntOnWay=" + RouteHuntOnWay);
                sb.AppendLine("RouteStayMin=" + RouteStayMin);
                sb.AppendLine("RouteReach=" + RouteReach.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("Routes=" + Routes);
                sb.AppendLine("RouteName=" + RouteName);
                sb.AppendLine("RouteDraft=" + RouteDraft);
                sb.AppendLine("OpenBag=" + OpenBag);
                sb.AppendLine("KeyOpenBag=" + KeyOpenBag);
                sb.AppendLine("OpenBagEveryMin=" + OpenBagEveryMin);
                sb.AppendLine("GroupAvoid=" + GroupAvoid);
                sb.AppendLine("GroupWaitSec=" + GroupWaitSec);
                sb.AppendLine("DangerHp=" + DangerHp);
                sb.AppendLine("RestManaPct=" + RestManaPct);
                sb.AppendLine("DeathCam=" + DeathCam);
                sb.AppendLine("ObsPrints=" + ObsPrints);
                sb.AppendLine("ChannelBelowHp=" + ChannelBelowHp);
                sb.AppendLine("DrainManaPct=" + DrainManaPct);
                sb.AppendLine("UiSize=" + UiSize);
                sb.AppendLine("BackdropPct=" + BackdropPct);
                sb.AppendLine("BackdropFrost=" + BackdropBlur);
                sb.AppendLine("ChannelRev=346");
                sb.AppendLine("LifeTapRev=364");
                sb.AppendLine("LowSkipKeys=" + LowSkipKeys);
                sb.AppendLine("MaxShards=" + MaxShards);
                sb.AppendLine("LowSkipHp=" + LowSkipHp);
                sb.AppendLine("KeyCamera=" + KeyCamera);
                sb.AppendLine("ControlAdds=" + ControlAdds);
                sb.AppendLine("KeyControl=" + KeyControl);
                sb.AppendLine("KeyHowl=" + KeyHowl);
                sb.AppendLine("KeyPetControl=" + KeyPetControl);
                sb.AppendLine("FunnelMinHp=" + FunnelMinHp);
                sb.AppendLine("KeyDrainSoul=" + KeyDrainSoul);
                sb.AppendLine("KeyDrainLife=" + KeyDrainLife);
                sb.AppendLine("DrainOnlyHp=" + DrainOnlyHp);
                sb.AppendLine("DrainKeepKey=" + DrainKeepKey);
                sb.AppendLine("KeyChannel=" + KeyChannel);
                sb.AppendLine("DrainSoulEvery=" + DrainSoulEvery);
                sb.AppendLine("ClassSel=" + ClassSel);
                sb.AppendLine("FavClasses=" + FavClasses);
                sb.AppendLine("SpellBinds=" + SpellBinds);
                sb.AppendLine("WowDir=" + WowDir);
                sb.AppendLine("KeyAttacks=" + KeyAttacks);
                sb.AppendLine("KeyEmerg=" + KeyEmerg);
                sb.AppendLine("KeyPet=" + KeyPet);
                sb.AppendLine("KeyPetAttack=" + KeyPetAttack);
                sb.AppendLine("KeyPetFollow=" + KeyPetFollow);
                sb.AppendLine("KeyCannibalize=" + KeyCannibalize);
                sb.AppendLine("CannibalizeBelowHp=" + CannibalizeBelowHp);
                sb.AppendLine("UseCannibalize=" + (UseCannibalize ? "1" : "0"));
                sb.AppendLine("KeyMakeStone=" + KeyMakeStone);
                sb.AppendLine("HuntRange=" + HuntRange);
                sb.AppendLine("ClickMoveLoot=" + ClickMoveLoot);
                sb.AppendLine("MobLevels=" + MobLevels);
                sb.AppendLine("AlarmSound=" + AlarmSound);
                sb.AppendLine("AutoReconnect=" + AutoReconnect);
                sb.AppendLine("TgOn=" + TgOn);
                sb.AppendLine("TgRemote=" + TgRemote);
                sb.AppendLine("TgToken=" + TgToken);
                sb.AppendLine("TgChat=" + TgChat.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("UpdateRepo=" + UpdateRepo);
                sb.AppendLine("BuffSlotX=" + D(BuffSlotX));
                sb.AppendLine("BuffSlotY=" + D(BuffSlotY));
                sb.AppendLine("PetSlotX=" + D(PetSlotX));
                sb.AppendLine("PetSlotY=" + D(PetSlotY));
                sb.AppendLine("PetWaitMs=" + PetWaitMs);
                sb.AppendLine("HomeTolerance=" + HomeTolerance.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MaxRoam=" + MaxRoam.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("TurnDegPerSec=" + TurnDegPerSec.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("RangeTintDrop=" + RangeTintDrop.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("WindowX=" + WindowX);
                sb.AppendLine("WindowY=" + WindowY);
                sb.AppendLine("TurnCalibrated=" + TurnCalibrated);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                try { if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); }
                catch { File.Copy(tmp, FilePath, true); try { File.Delete(tmp); } catch { } }
            }
            catch { }
        }

        // null = não leu (arquivo preso por outro programa) ou não é um config.ini (vazio/estragado)
        static Dictionary<string, string> ReadKeys(string path, int tries)
        {
            for (int t = 0; t < tries; t++)
            {
                if (t > 0) System.Threading.Thread.Sleep(200);
                try
                {
                    var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var raw in File.ReadAllLines(path))
                    {
                        var line = raw.Trim();
                        if (line.Length == 0 || line[0] == ';') continue;
                        int i = line.IndexOf('='); if (i <= 0) continue;
                        kv[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                    return kv.ContainsKey("KeyOpener") || kv.ContainsKey("KeyLoop") ? kv : null;
                }
                catch { }
            }
            return null;
        }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath) && !File.Exists(BackupPath)) { c.Save(); return c; }
                // 4.29: leitura com erro virava o padrão e o próximo Save apagava teclas e rotas. Agora tenta 5 vezes,
                // depois a cópia (feita a cada abertura que deu certo); sem nenhuma das duas, não grava nada por cima.
                var kv = ReadKeys(FilePath, 5);
                if (kv != null) { try { File.Copy(FilePath, BackupPath, true); } catch { } }
                else
                {
                    kv = ReadKeys(BackupPath, 2);
                    if (kv == null)
                    {
                        c.noSave = true;
                        c.LoadNote = "Não consegui ler o config.ini (nem a cópia) — estou com os ajustes padrão e NÃO gravo nada por cima. Feche e abra o app de novo.";
                        return c;
                    }
                    c.LoadNote = "Não consegui ler o config.ini — usei a cópia da última vez que o app abriu. Confira as teclas e a rota.";
                }
                string v; int n; bool b; double d;
                if (kv.TryGetValue("KeyOpener", out v) && v.Length > 0) c.KeyOpener = v;
                if (kv.TryGetValue("SecondDelayMs", out v) && int.TryParse(v, out n)) c.SecondDelayMs = Math.Max(500, Math.Min(6000, n));
                if (!kv.ContainsKey("SeqHas2") && c.KeyOpener.Trim() == "3") c.KeyOpener = "3,2";   // pedido de 28/11: depois do 3, o 2
                if (kv.TryGetValue("KeyLoop", out v) && v.Length > 0) c.KeyLoop = v;
                if (kv.TryGetValue("OpenerDelayMs", out v) && int.TryParse(v, out n)) c.OpenerDelayMs = Math.Max(0, Math.Min(10000, n));
                if (kv.TryGetValue("InteractKey", out v) && v.Length > 0) c.InteractKey = v;
                if (kv.TryGetValue("BuffKey", out v)) c.BuffKey = v.Trim();
                if (kv.TryGetValue("LastTargetKey", out v)) c.LastTargetKey = v;
                // v1.9 gravou setas por engano; o usuário confirmou Q/E
                if (kv.TryGetValue("TurnLeftKey", out v) && v.Length > 0 && v.ToUpperInvariant() != "LEFT") c.TurnLeftKey = v;
                if (kv.TryGetValue("TurnRightKey", out v) && v.Length > 0 && v.ToUpperInvariant() != "RIGHT") c.TurnRightKey = v;
                if (kv.TryGetValue("MaxWalkSec", out v)) { d = PD(v); if (!double.IsNaN(d) && d >= 0 && d <= 10) c.MaxWalkSec = d; }
                if (kv.TryGetValue("AutoBuff", out v) && bool.TryParse(v, out b)) c.AutoBuff = b;
                if (kv.TryGetValue("AutoPet", out v) && bool.TryParse(v, out b)) c.AutoPet = b;
                if (kv.TryGetValue("AutoLoot", out v) && bool.TryParse(v, out b)) c.AutoLoot = b;
                if (kv.TryGetValue("ReturnHome", out v) && bool.TryParse(v, out b)) c.ReturnHome = b;
                if (kv.TryGetValue("TopMost", out v) && bool.TryParse(v, out b)) c.TopMost = b;
                if (kv.TryGetValue("RadarOpen", out v) && bool.TryParse(v, out b)) c.RadarOpen = b;
                if (kv.TryGetValue("OnlyDefend", out v) && bool.TryParse(v, out b)) c.OnlyDefend = b;
                if (kv.TryGetValue("RestBeforePull", out v) && bool.TryParse(v, out b)) c.RestBeforePull = b;
                if (kv.TryGetValue("RestKey", out v)) c.RestKey = v.Trim();
                if (kv.TryGetValue("SitRest", out v)) c.SitRest = v.Trim().ToLowerInvariant() == "true";
                if (kv.TryGetValue("KeySit", out v)) c.KeySit = v.Trim();
                if (kv.TryGetValue("KeyLifeTap", out v)) c.KeyLifeTap = v.Trim();
                if (kv.TryGetValue("KeyStone", out v)) c.KeyStone = v.Trim();
                if (kv.TryGetValue("KeyFunnel", out v)) c.KeyFunnel = v.Trim();
                if (kv.TryGetValue("KeyDrainSoul", out v)) c.KeyDrainSoul = v.Trim();
                if (kv.TryGetValue("KeyDrainLife", out v)) c.KeyDrainLife = v.Trim();
                if (kv.TryGetValue("DrainOnlyHp", out v) && int.TryParse(v, out n)) c.DrainOnlyHp = Math.Max(0, Math.Min(80, n));
                if (kv.TryGetValue("DrainKeepKey", out v)) c.DrainKeepKey = v.Trim();
                if (kv.TryGetValue("KeyChannel", out v)) c.KeyChannel = v.Trim();
                if (kv.TryGetValue("LifeTapMinHp", out v) && int.TryParse(v, out n)) c.LifeTapMinHp = Math.Max(40, Math.Min(100, n));
                if (kv.TryGetValue("LifeTapMaxMana", out v) && int.TryParse(v, out n)) c.LifeTapMaxMana = Math.Max(5, Math.Min(95, n));
                if (kv.TryGetValue("StoneHp", out v) && int.TryParse(v, out n)) c.StoneHp = Math.Max(10, Math.Min(70, n));
                if (kv.TryGetValue("FinisherHp", out v) && int.TryParse(v, out n)) c.FinisherHp = Math.Max(5, Math.Min(50, n));
                if (kv.TryGetValue("RouteOn", out v) && bool.TryParse(v, out b)) c.RouteOn = b;
                if (kv.TryGetValue("RouteBackForth", out v) && bool.TryParse(v, out b)) c.RouteBackForth = b;
                if (kv.TryGetValue("Route", out v)) c.Route = v.Trim();
                if (kv.TryGetValue("Routes", out v)) c.Routes = v.Trim();
                if (kv.TryGetValue("RouteName", out v)) c.RouteName = v.Trim();
                if (kv.TryGetValue("RouteDraft", out v)) c.RouteDraft = v.Trim();
                { double rr; if (kv.TryGetValue("RouteReach", out v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rr)) c.RouteReach = Math.Max(0.1, Math.Min(3, rr)); }
                if (kv.TryGetValue("RouteStayMin", out v) && int.TryParse(v, out n)) c.RouteStayMin = Math.Max(0, Math.Min(30, n));
                if (kv.TryGetValue("RouteHuntOnWay", out v) && bool.TryParse(v, out b)) c.RouteHuntOnWay = b;
                if (kv.TryGetValue("RouteLooks", out v) && int.TryParse(v, out n)) c.RouteLooks = Math.Max(1, Math.Min(5, n));
                if (kv.TryGetValue("OpenBag", out v) && bool.TryParse(v, out b)) c.OpenBag = b;
                if (kv.TryGetValue("KeyOpenBag", out v)) c.KeyOpenBag = v.Trim();
                if (kv.TryGetValue("OpenBagEveryMin", out v) && int.TryParse(v, out n)) c.OpenBagEveryMin = Math.Max(1, Math.Min(120, n));
                if (kv.TryGetValue("GroupAvoid", out v) && bool.TryParse(v, out b)) c.GroupAvoid = b;
                if (kv.TryGetValue("GroupWaitSec", out v) && int.TryParse(v, out n)) c.GroupWaitSec = Math.Max(5, Math.Min(120, n));
                if (kv.TryGetValue("DeathCam", out v) && bool.TryParse(v, out b)) c.DeathCam = b;
                if (kv.TryGetValue("ObsPrints", out v) && bool.TryParse(v, out b)) c.ObsPrints = b;
                if (kv.TryGetValue("ChannelBelowHp", out v) && int.TryParse(v, out n)) c.ChannelBelowHp = Math.Max(0, Math.Min(100, n));
                if (kv.TryGetValue("DrainManaPct", out v) && int.TryParse(v, out n)) c.DrainManaPct = Math.Max(0, Math.Min(100, n));
                if (kv.TryGetValue("UiSize", out v) && int.TryParse(v, out n)) c.UiSize = Math.Max(100, Math.Min(200, n));
                if (kv.TryGetValue("BackdropPct", out v) && int.TryParse(v, out n)) c.BackdropPct = Math.Max(0, Math.Min(90, n));
                if (kv.TryGetValue("BackdropFrost", out v) && bool.TryParse(v, out b)) c.BackdropBlur = b;
                // 3.42: quem estava no padrão antigo (60%) passa para 70% uma vez (pedido de 09/12 23:47); depois vale o que ele escolher
                // 3.45: 70% → 80% (pedido de 10/12 00:44: "parado esperando vida — o Drenar Vida em 80% é o novo mínimo")
                int crev = 0; if (kv.TryGetValue("ChannelRev", out v)) int.TryParse(v, out crev);

                if (crev < 342 && c.ChannelBelowHp == 60) c.ChannelBelowHp = 70;
                if (crev < 345 && c.ChannelBelowHp == 70) c.ChannelBelowHp = 80;
                if (crev < 346 && c.ChannelBelowHp == 80) c.ChannelBelowHp = 75;   // 3.46: pedido de 10/12 00:48 — 75%
                if (kv.TryGetValue("LowSkipKeys", out v)) c.LowSkipKeys = v.Trim();
                if (kv.TryGetValue("MaxShards", out v) && int.TryParse(v, out n)) c.MaxShards = Math.Max(1, Math.Min(40, n));
                if (kv.TryGetValue("LowSkipHp", out v) && int.TryParse(v, out n)) c.LowSkipHp = Math.Max(0, Math.Min(100, n));
                if (kv.TryGetValue("KeyCamera", out v)) c.KeyCamera = v.Trim();
                if (kv.TryGetValue("ControlAdds", out v) && bool.TryParse(v, out b)) c.ControlAdds = b;
                if (kv.TryGetValue("KeyControl", out v)) c.KeyControl = v.Trim();
                if (kv.TryGetValue("KeyHowl", out v)) c.KeyHowl = v.Trim();
                // 3.97: em 15/12 18:34 o usuário pôs o Uivo (tecla =) na caixa do Medo — passa para a caixa do Uivo; o Medo volta ao 6
                if (c.KeyHowl.Length == 0 && c.KeyControl == "=") { c.KeyHowl = "="; c.KeyControl = "6"; }
                if (kv.TryGetValue("KeyPetControl", out v)) c.KeyPetControl = v.Trim();
                if (kv.TryGetValue("RestManaPct", out v) && int.TryParse(v, out n)) c.RestManaPct = Math.Max(0, Math.Min(100, n));
                if (kv.TryGetValue("DangerHp", out v) && int.TryParse(v, out n)) c.DangerHp = Math.Max(0, Math.Min(90, n));
                if (kv.TryGetValue("RangeMarginMs", out v) && int.TryParse(v, out n)) c.RangeMarginMs = Math.Max(0, Math.Min(1000, n));
                if (kv.TryGetValue("FunnelPetHp", out v) && int.TryParse(v, out n)) c.FunnelPetHp = Math.Max(10, Math.Min(80, n));
                if (kv.TryGetValue("FunnelMinHp", out v) && int.TryParse(v, out n)) c.FunnelMinHp = Math.Max(20, Math.Min(95, n));
                if (kv.TryGetValue("ClassSel", out v)) c.ClassSel = v.Trim();
                if (kv.TryGetValue("FavClasses", out v)) c.FavClasses = v.Trim();
                if (kv.TryGetValue("SpellBinds", out v)) c.SpellBinds = v;
                if (kv.TryGetValue("WowDir", out v)) c.WowDir = v.Trim();
                if (kv.TryGetValue("KeyAttacks", out v)) c.KeyAttacks = v.Trim();
                if (kv.TryGetValue("KeyEmerg", out v)) c.KeyEmerg = v.Trim();
                if (kv.TryGetValue("KeyPet", out v)) c.KeyPet = v.Trim();
                if (kv.TryGetValue("KeyPetAttack", out v)) c.KeyPetAttack = v.Trim();
                if (kv.TryGetValue("KeyPetFollow", out v)) c.KeyPetFollow = v.Trim();
                if (kv.TryGetValue("KeyCannibalize", out v)) c.KeyCannibalize = v.Trim();
                if (kv.TryGetValue("UseCannibalize", out v)) c.UseCannibalize = v.Trim() != "0";
                if (kv.TryGetValue("CannibalizeBelowHp", out v)) { int cb; if (int.TryParse(v, out cb)) c.CannibalizeBelowHp = Math.Max(0, Math.Min(100, cb)); }
                if (kv.TryGetValue("KeyMakeStone", out v)) c.KeyMakeStone = v.Trim();
                if (kv.TryGetValue("DrainSoulEvery", out v) && int.TryParse(v, out n)) c.DrainSoulEvery = Math.Max(1, Math.Min(50, n));
                if (kv.TryGetValue("ClickMoveLoot", out v) && bool.TryParse(v, out b)) c.ClickMoveLoot = b;
                int hr; if (kv.TryGetValue("HuntRange", out v) && int.TryParse(v, out hr) && hr >= 1 && hr <= 3) c.HuntRange = hr;
                int ml; if (kv.TryGetValue("MobLevels", out v) && int.TryParse(v, out ml) && ml >= 1 && ml <= 3) c.MobLevels = ml;
                int rh; if (kv.TryGetValue("RestHpPct", out v) && int.TryParse(v, out rh) && rh >= 30 && rh <= 100) c.RestHpPct = rh;
                if (kv.TryGetValue("AlarmSound", out v) && bool.TryParse(v, out b)) c.AlarmSound = b;
                if (kv.TryGetValue("AutoReconnect", out v) && bool.TryParse(v, out b)) c.AutoReconnect = b;
                if (kv.TryGetValue("TgOn", out v) && bool.TryParse(v, out b)) c.TgOn = b;
                if (kv.TryGetValue("TgRemote", out v) && bool.TryParse(v, out b)) c.TgRemote = b;
                if (kv.TryGetValue("TgToken", out v)) c.TgToken = v.Trim();
                long tc; if (kv.TryGetValue("TgChat", out v) && long.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out tc)) c.TgChat = tc;
                if (kv.TryGetValue("UpdateRepo", out v) && v.Length > 0) c.UpdateRepo = v;
                if (kv.TryGetValue("BuffSlotX", out v)) c.BuffSlotX = PD(v);
                if (kv.TryGetValue("BuffSlotY", out v)) c.BuffSlotY = PD(v);
                if (kv.TryGetValue("PetSlotX", out v)) c.PetSlotX = PD(v);
                if (kv.TryGetValue("PetSlotY", out v)) c.PetSlotY = PD(v);
                if (kv.TryGetValue("PetWaitMs", out v) && int.TryParse(v, out n)) c.PetWaitMs = Math.Max(2000, Math.Min(60000, n));
                if (kv.TryGetValue("HomeTolerance", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 0) c.HomeTolerance = d; }
                if (kv.TryGetValue("MaxRoam", out v)) { d = PD(v); if (!double.IsNaN(d) && d >= 0.1 && d <= 10) c.MaxRoam = d; /* 3.55: mínimo 0,1 */ }
                if (kv.TryGetValue("TurnDegPerSec", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 30 && d < 1000) c.TurnDegPerSec = d; }
                if (kv.TryGetValue("RangeTintDrop", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 0 && d < 1) c.RangeTintDrop = d; }
                if (kv.TryGetValue("WindowX", out v) && int.TryParse(v, out n)) c.WindowX = n;
                if (kv.TryGetValue("WindowY", out v) && int.TryParse(v, out n)) c.WindowY = n;
                if (kv.TryGetValue("TurnCalibrated", out v)) c.TurnCalibrated = v;
                // 3.64 (11/12 18:07: "está na tecla 5"): vídeo das 16:54 — 23% do tempo descansando, vários só por mana com a vida
                // alta. Conversão de Vida (Life Tap) na 5, também na lista da aba Classe (senão "Aplicar" apagaria), e ela vale
                // até a mana de descanso + 10% (antes 50%: com descanso em 60% ela nunca entrava).
                int ltrev = 0; if (kv.TryGetValue("LifeTapRev", out v)) int.TryParse(v, out ltrev);
                if (ltrev < 364)
                {
                    if (string.IsNullOrEmpty(c.KeyLifeTap)) c.KeyLifeTap = "5";
                    if ((c.SpellBinds ?? "").IndexOf("#1454=", StringComparison.Ordinal) < 0)
                        c.SpellBinds = (string.IsNullOrEmpty(c.SpellBinds) ? "" : c.SpellBinds + "¦") + "WARLOCK|#1454=mana:" + c.KeyLifeTap;
                    c.LifeTapMaxMana = Math.Max(c.LifeTapMaxMana, Math.Min(95, c.RestManaPct + 10));
                }
            }
            catch { }
            return c;
        }
    }
}
