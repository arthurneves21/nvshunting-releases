// Testes do Nvs Hunting (Regra 18, 20/12). NÃO entra no app: o testar.ps1 compila isto junto com uma CÓPIA do código em que o teclado, o
// mouse, a captura da tela, a pasta de dados e a pasta do WoW foram trocados (ver testar.ps1). Nada aqui toca no WoW nem no config.ini dele.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NvsHunting
{
    static class Palco   // o "WoW" de mentira: de onde vem a tela e para onde vão as teclas
    {
        public static Func<Frame> Fonte;
        public static volatile bool NaFrente = true;   // o WoW de mentira está na frente? (falso = ele clicou em outra janela)
        public static readonly List<ushort> Teclas = new List<ushort>();
        public static Frame Tela() { return Fonte == null ? null : Fonte(); }
        public static int Cliques;   // botão esquerdo
        public static int MouseX, MouseY; public static Action<int, int> AoClicar;   // onde o mouse está e quem quer saber de cada clique (quando o botão sobe)
        public static void Mouse(int x, int y) { MouseX = x; MouseY = y; }
        public static volatile bool Dono = true;   // o ponto do clique é da janela do WoW? (falso = tem outra janela por cima)
        public static string Mesa = Environment.GetEnvironmentVariable("NVS_TESTE_DADOS");   // a "área de trabalho" dos testes: o F6 não grava na dele
        public static readonly List<uint> Atalhos = new List<uint>();   // as opções de cada atalho (F6 a F12) que a janela pediu ao Windows: os testes não pegam as teclas dele
        public static bool Atalho(IntPtr janela, int id, uint opcoes, uint tecla) { Atalhos.Add(opcoes); return true; }
        public static Action<ushort, bool> Ao;   // quem quer saber de cada tecla que desce (true) e sobe
        public static void Tecla(Native.INPUT i)
        {
            if (i.type == 1 && (i.U.ki.dwFlags & 2) == 0) lock (Teclas) Teclas.Add(i.U.ki.wScan);
            var ao = Ao; if (ao != null && i.type == 1) ao(i.U.ki.wScan, (i.U.ki.dwFlags & 2) == 0);
            if (i.type == 0 && (i.U.mi.dwFlags & 2) != 0) Interlocked.Increment(ref Cliques);
            var cl = AoClicar; if (cl != null && i.type == 0 && (i.U.mi.dwFlags & 4) != 0) cl(MouseX, MouseY);
        }
        public static bool Apertou(string k) { lock (Teclas) return Teclas.Contains((ushort)(Input.Scan(k) & 0xFF)); }
    }

    static class Testes
    {
        const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static int falhas, certos;
        static string dados, saida, aqui;

        static readonly HashSet<string> limites = new HashSet<string>(), vistos = new HashSet<string>();
        static void Ok(bool bom, string oque)
        {
            if (bom) certos++;
            else if (limites.Contains(oque)) vistos.Add(oque);
            else { falhas++; Console.WriteLine("  FALHOU: " + oque); }
        }

        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            System.Net.WebRequest.DefaultWebProxy = new System.Net.WebProxy("127.0.0.1:9");   // sem internet
            aqui = a[1]; dados = a[2]; saida = a[3];
            try
            {
                switch (a[0])
                {
                    case "olhos": Olhos(); break;
                    case "cenas": Cenas(); break;
                    case "cenas2": Cenas2(); break;
                    case "cenas3": Cenas3(); break;
                    case "luta": Luta(true); break;
                    case "luta2": Luta(false); break;
                    case "uivo": Luta(true, true); break;
                    case "telegram": Telegram(); break;
                    case "frente": Frente(); break;
                    case "descanso": Descanso(); break;
                    case "chat": Chat(); break;
                    case "combate": Combate(); break;
                    case "alvo": AlvoErrado(); break;
                    case "virar": Virar(false); break;
                    case "virar2": Virar(true); break;
                    case "varinha": Varinha(); break;
                    case "loot": Atordoado(); break;
                    case "loot2": Largado(); break;
                    case "aviso": Aviso(); break;
                    case "camera": Camera(); break;
                    case "chao": Chao(); break;
#if QUEDA
                    case "queda": Queda(); break;
                    case "queda2": Travas(); Queda2(0); break;
                    case "queda3": Queda2(1); break;
                    case "queda4": Queda2(2); break;
#endif
                    case "icones": Icones(); break;
                    case "teclas": Teclas(); break;
                    case "addon": Addon(); break;
                    case "regua": Regua(); break;
                    case "janela": Janela(); break;
                    case "massa": Massa(a[4]); break;
                    default: Console.WriteLine("modo?"); return 3;
                }
            }
            catch (Exception e) { Console.WriteLine("  ERRO no teste: " + (e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); Environment.Exit(1); }
            Console.WriteLine("  " + a[0] + ": " + certos + " certos, " + falhas + " falhas");
            Environment.Exit(falhas == 0 ? 0 : 1);
            return 0;
        }

        static Frame Abrir(string p) { using (var b = new Bitmap(p)) return Frame.FromBitmap(b, 0, 0); }
        static Bitmap Armadura() { var b = Wowhead.IconImage("spell_shadow_ragingscream"); if (b == null) throw new Exception("falta o ícone da Armadura em site\\"); return b; }

        // ---------- 1. olhos do bot ----------
        static object Le(Type t, string nome, params object[] args)
        {
            var m = t.GetMethods(BF).FirstOrDefault(x => x.Name == nome && x.GetParameters().Length == args.Length);
            return m == null ? "(não existe)" : m.Invoke(null, args);
        }
        static string Txt(object o)
        {
            if (o == null) return "nada";
            if (o is double) return ((double)o).ToString("0.000", Inv);
            if (o is string) return (string)o;
            if (o is IEnumerable) return "[" + string.Join(" ", ((IEnumerable)o).Cast<object>().Select(Txt).ToArray()) + "]";
            return Convert.ToString(o, Inv);
        }

        static void Olhos()
        {
            var buff = Armadura();
            foreach (var l in File.ReadAllLines(Path.Combine(aqui, "limites.txt"))) if (l.Trim().Length > 0 && l[0] != '#') limites.Add(l.Trim());
            var pasta = Path.Combine(dados, "quadros");
            var linhas = File.ReadAllLines(Path.Combine(aqui, "gabarito.csv")).Skip(1).Where(l => l.Trim().Length > 0).ToList();
            var dump = new List<string>();
            foreach (var l in linhas)
            {
                var c = l.Split(';'); string n = c[0], png = Path.Combine(pasta, n + ".png");
                if (!File.Exists(png)) { Ok(false, "falta o quadro " + n + " — rode testes\\tirar_quadros.ps1"); continue; }
                var f = Abrir(png);
                double vida = Vision.PlayerHp(f), mana = Vision.PlayerMana(f), pet = Vision.PetHp(f), alvo = Vision.TargetHp(f);
                Perto(n, "vida", c[1], vida); Perto(n, "mana", c[2], mana); Perto(n, "pet", c[3], pet);
                bool quadroAlvo = Vision.TargetFramePresent(f);
                if (c[4] == "-") Ok(!(quadroAlvo && Vision.TargetFrameReal(f) && alvo > 0.02), n + ": viu um alvo vivo que não existe (" + Txt(alvo) + ")");
                else { Perto(n, "alvo", c[4], alvo); Ok(quadroAlvo, n + ": não viu o quadro do alvo"); }
                Sim(n, "corpo", c[5], Vision.TargetCorpseFrame(f));
                int deb = Vision.TargetDebuffCount(f); if (c[4] != "-") Ok(deb == int.Parse(c[6]), n + ": debuffs " + deb + " (na tela " + c[6] + ")");
                Sim(n, "conjurando", c[7], Vision.Casting(f));
                var placas = Vision.FindNameplates(f); Ok(placas.Count == int.Parse(c[8]), n + ": barras de mob " + placas.Count + " (na tela " + c[8] + ")");
                if (c[4] != "-" && c[5] == "n" && placas.Count > 0) Ok(placas.Count(p => p.IsTarget) == 1, n + ": barras do alvo " + placas.Count(p => p.IsTarget) + " (na tela 1)");   // 4.67 (Regra 78)
                double sc = Vision.BuffScore(f, new Bitmap(buff), 25); Sim(n, "buff", c[9], sc >= 0.6);   // ícone "novo": procura na fileira toda
                bool lem = Vision.BuffScore(f, buff, 25) >= 0.6; Ok(lem == sc >= 0.6, n + ": com o lugar do ícone guardado a resposta do buff mudou para " + (lem ? "sim" : "não"));   // 4.60 (Regra 57)
                Sim(n, "erro vermelho", c[10], Vision.ErrorText(f)); Sim(n, "em combate", c[11], EmCombate(f));
                Ok(!Vision.GameMenuOpen(f), n + ": viu o Menu do jogo aberto");

                Action<string, object> d = (k, v) => dump.Add(n + "|" + k + "|" + Txt(v));
                d("vida", vida); d("mana", mana); d("pet", pet); d("alvo", alvo); d("debuffs", deb); d("placas", placas); d("buff", sc);
                foreach (var k in new[] { "XpLevelFill", "ChannelBar", "Casting", "TargetFramePresent", "TargetFrameReal", "TargetFriendly", "TargetGoneGreen", "TargetCorpseFrame", "TargetHasDebuff", "ErrorText", "CombatIcon", "GameMenuOpen", "TargetDebuffBoxes" })
                    d(k, Le(typeof(Vision), k, f));
                d("niveis", placas.Select(p => Le(typeof(Vision), "PlateLevel", f, p)).ToArray());
                d("rotulos", Enumerable.Range(0, 12).Select(i => (object)Vision.LabelRedCount(f, false, i)).ToArray());
                MapPos mp; double graus; bool leu = Beacon.Read(f, out mp, out graus);
                d("farol", leu ? mp + " " + Txt(graus) : "nada");
                // 4.49 (Regra 27): os quadros de antes dela não têm o addon novo — as almas têm que dar "sem leitura" (-2), nunca um número. Os da neve (22/12) têm: 13 na bolsa
                var mAlmas = typeof(Beacon).GetMethod("Souls", BF);
                if (mAlmas != null) { int al = (int)mAlmas.Invoke(null, new object[] { f }), certas = n.StartsWith("neve_") ? 13 : -2; Ok(al == certas, n + ": o farol deu almas = " + al + " (certo " + certas + ")"); }
                d("nome do alvo", Le(typeof(GameText), "ReadTargetName", f)); d("coordenadas", Le(typeof(GameText), "ReadCoords", f));
                d("saque", Le(typeof(GameText), "ReadLootLines", f)); d("texto do erro", Le(typeof(GameText), "ReadErrorText", f));
                d("itens do chat", ((List<string>)Le(typeof(GameText), "ReadChatLines", f, -1)).Sum(x => GameText.ParseItems(x))); d("EXP do chat", Le(typeof(GameText), "ReadXpLines", f));
            }
            // 4.51 (Regra 29): print de 21/12 com o pet no nível 50 ("2.025 / 2.025" cobre o começo da barra) = vida cheia; o mesmo quadro
            // com a grama do lado no lugar do quadro do pet = sem pet (-1), para a leitura nova não ver pet na grama
            var p50 = Path.Combine(pasta, "pet_nivel50.png");
            if (!File.Exists(p50)) Ok(false, "falta o quadro pet_nivel50 (print de 21/12)");
            else
            {
                double pv = Vision.PetHp(Abrir(p50)); Ok(pv >= 0.95, "pet_nivel50: pet " + Txt(pv) + " (na tela 100%)");
                using (var bm = new Bitmap(p50))
                using (var grama = bm.Clone(new Rectangle(1230, 885, 160, 60), bm.PixelFormat))
                {
                    using (var g = Graphics.FromImage(bm)) g.DrawImage(grama, 1020, 885, 160, 60);
                    double sv = Vision.PetHp(Frame.FromBitmap(bm, 0, 0)); Ok(sv < 0, "pet_nivel50 só com grama no lugar do pet: pet " + Txt(sv));
                }
                // 4.71 (Regra 92): 22/12 08:42:08, "ícones de 42 px" — sem a borda de cima das duas fileiras, a borda de baixo da fileira de cima virava a de cima da outra
                using (var bm = new Bitmap(p50))
                using (var g = Graphics.FromImage(bm)) using (var escuro = new SolidBrush(Color.FromArgb(30, 30, 30)))
                {
                    var mConf = typeof(Vision).GetMethod("CheckBars", BF); var mTela = typeof(Vision).GetMethod("InterfaceOn", BF);
                    foreach (int y in new[] { 734, 779 }) g.FillRectangle(escuro, 640, y - 2, 550, 5);
                    var f = Frame.FromBitmap(bm, 0, 0); string r = Vision.LocateBars(f); Ok(r == null || Ref.IconSize < Ref.SlotPitch, "barras sem a borda de cima: botão de " + Ref.IconSize + " px a cada " + Ref.SlotPitch + " (na tela 34 a cada 42)");
                    if (mConf != null) mConf.Invoke(null, null); int pedra = Vision.SlotDigit(f, true, 10); Ok(pedra == 1, "barras sem a borda de cima: número da pedra lido como " + pedra + " (na tela 1)");
                    // sem nenhuma borda à vista mas com o farol do addon na tela: ele ainda está no jogo (morreu), não desconectou
                    foreach (int y in new[] { 771, 815 }) g.FillRectangle(escuro, 640, y - 2, 550, 5);
                    f = Frame.FromBitmap(bm, 0, 0); Ok(mTela == null ? Vision.FindBars(f).Count > 0 : (bool)mTela.Invoke(null, new object[] { f }), "farol na tela e barras escondidas: disse que o WoW desconectou");
                    g.Clear(Color.Black); f = Frame.FromBitmap(bm, 0, 0); Ok(mTela == null || !(bool)mTela.Invoke(null, new object[] { f }), "tela preta: disse que a interface do WoW está lá");
                    Ref.MainRowX = Ref.TopRowX = Ref.MeasMainX; Ref.MainRowY = Ref.MeasMainY; Ref.TopRowY = Ref.MeasTopY; Ref.SlotPitch = Ref.MeasPitch; Ref.IconSize = Ref.MeasIcon; Ref.TopCount = 12;
                }
            }
            // 4.52: print de 21/12 13:38 no deserto com 3 debuffs (Corrupção, Ruína, Maldição) a cada 24 px — a areia e as células de 23 px
            // davam 4 e as assinaturas tortas
            var pAreia = Path.Combine(pasta, "debuffs_areia.png");
            if (!File.Exists(pAreia)) Ok(false, "falta o quadro debuffs_areia (print de 21/12)");
            else
            {
                var fa = Abrir(pAreia); var bxa = Vision.TargetDebuffBoxes(fa);
                Ok(Vision.TargetDebuffCount(fa) == 3, "debuffs_areia: debuffs " + Vision.TargetDebuffCount(fa) + " (na tela 3)");
                Ok(bxa.Count == 3 && bxa[0].X == 1186 && bxa[1].X == 1210 && bxa[2].X == 1234, "debuffs_areia: ícones em " + string.Join(" ", bxa.Select(r => r.X.ToString()).ToArray()) + " (na tela 1186 1210 1234)");
            }
            // 4.72 (Regras 95 e 96): ursos da Selva Maleva, fotos da tela dele de 22/12. Com menos de ~3% de vida a barra do alvo parece vazia, e o bot dava o mob por
            // morto antes da hora (vivo mostra "66 / 4.364"; morto, "Morto" em dourado). E do nome só saía a 1ª palavra
            foreach (var t in new[] { new { n = "alvo_fiapo", tela = "66 de 4.364" }, new { n = "alvo_urso_morto", tela = "Morto" } })
            {
                var pu = Path.Combine(pasta, t.n + ".png"); if (!File.Exists(pu)) { Ok(false, "falta o quadro " + t.n + " (foto de 22/12)"); continue; }
                var fu = Abrir(pu); double hu = Vision.TargetHp(fu); bool vivo = t.tela != "Morto"; string nome = (string)Le(typeof(GameText), "ReadTargetName", fu) ?? "";
                Ok(vivo ? hu > 0 && hu < 0.03 : hu <= 0, t.n + ": vida do alvo " + Txt(hu) + " (na tela " + t.tela + ")"); Sim(t.n, "corpo", vivo ? "n" : "s", Vision.TargetCorpseFrame(fu));
                Ok(nome.StartsWith("Espancador Garra"), t.n + ": nome \"" + nome + "\" (na tela Espancador Garraivoso)");
            }
            // 4.76 (Regra 111): fotos dele de 22/12 na neve da Hibérnia, onde a luz é roxa e passa pela parte vazia da barra de EXP (o resto delas está no gabarito)
            foreach (var t in new[] { "neve_exp", "neve_sol", "neve_nomes" })
            {
                var pn = Path.Combine(pasta, t + ".png"); if (!File.Exists(pn)) { Ok(false, "falta o quadro " + t + " (foto de 22/12)"); continue; }
                double xn = Vision.XpLevelFill(Abrir(pn)); Ok(Math.Abs(xn - 0.025) < 0.006, t + ": barra de EXP lida como " + Txt(xn) + " (na tela 0,025)");
            }
            // 4.72 (Regra 101): sem o addon, a posição sai do texto embaixo do minimapa. Na Selva Maleva todo 6 era lido como 5, e na areia de dia não saía nada
            // (escrito aqui o que aparece na tela, conferido a olho). Com um número apagado ("48.1, 4_.6") tem que não ler, em vez de ler 4.6
            foreach (var t in new[] { "mapa_seis|38.7, 46.2", "areia_sem_alvo|42.1, 48.7", "debuffs_areia|42.1, 48.7", "pedra_zero|52.0, 44.7", "pedra_um|48.1, 49.6", "pedra_um|" })
            {
                string nq = t.Split('|')[0], tela = t.Split('|')[1], pmm = Path.Combine(pasta, nq + ".png"); if (!File.Exists(pmm)) { Ok(false, "falta o quadro " + nq + " (foto de 22/12)"); continue; }
                var fm = Abrir(pmm); if (tela == "") for (int y = 215; y <= 226; y++) for (int x = 1814; x <= 1820; x++) fm.Px[y * fm.W + x] = fm.Px[229 * fm.W + x];
                var lm = CoordReader.Read(fm); Ok((lm.HasValue ? lm.Value.ToString() : "") == tela, nq + (tela == "" ? " sem o 9 do 49.6" : "") + ": posição no minimapa \"" + (lm.HasValue ? lm.Value.ToString() : "") + "\" (na tela \"" + (tela == "" ? "48.1, 4_.6" : tela) + "\")");
            }
            // 4.72 (Regra 98): em 133 de 151 começos a busca só acha a fileira de cima, no lugar certo, e o bot avisava "a busca das barras achou outra coisa"
            {
                var guarda = new[] { Ref.TopRowX, Ref.TopRowY, Ref.MainRowX, Ref.MainRowY, Ref.SlotPitch, Ref.IconSize, Ref.TopCount }; var viu = typeof(Vision).GetField("TopRowSeen", BF); var confere = typeof(Vision).GetMethod("CheckBars", BF);
                foreach (var t in new[] { new { x = 682, y = 752, p = 42, cima = true }, new { x = 684, y = 798, p = 42, cima = false }, new { x = 902, y = 300, p = 42, cima = false }, new { x = 682, y = 752, p = 33, cima = false } })
                {
                    Ref.MainRowX = t.x; Ref.MainRowY = t.y; Ref.SlotPitch = t.p; bool achou = (bool)confere.Invoke(null, null);
                    Ok(viu != null && (bool)viu.GetValue(null) == t.cima && achou == (t.y == 798) && Math.Abs(Ref.MainRowY - Ref.MeasMainY) <= 8, "fileira achada em " + t.x + "," + t.y + " a cada " + t.p + ": " + (viu == null ? "não sabe que é a de cima" : (bool)viu.GetValue(null) ? "é a de cima" : "não é a de cima") + ", usa y " + Ref.MainRowY);
                }
                Ref.TopRowX = guarda[0]; Ref.TopRowY = guarda[1]; Ref.MainRowX = guarda[2]; Ref.MainRowY = guarda[3]; Ref.SlotPitch = guarda[4]; Ref.IconSize = guarda[5]; Ref.TopCount = guarda[6];
            }
            // 4.65 (Regra 68): as espadas do retrato também na areia e com o retrato novo do personagem (prints de 21/12)
            foreach (var q in new[] { "debuffs_areia s", "pet_nivel50 s", "pedra_um n", "pedra_zero n", "areia_sem_alvo n" })
            {
                var pq = Path.Combine(pasta, q.Split(' ')[0] + ".png");
                if (!File.Exists(pq)) Ok(false, "falta o quadro " + q.Split(' ')[0] + " (print de 21/12)"); else Sim(q.Split(' ')[0], "em combate", q.Split(' ')[1], EmCombate(Abrir(pq)));
            }
            // 4.53: no deserto a areia tem a cor da moldura dos botões — a fileira de cima (F1–F4, ALT+1–8) era achada em cima da de baixo e o
            // número da Pedra de Vida (ALT+7) era lido no botão errado. Prints de 21/12: 16:50 sem pedra (0) e 16:55 com pedra (1)
            {
                var guarda = new[] { Ref.TopRowX, Ref.TopRowY, Ref.MainRowX, Ref.MainRowY, Ref.SlotPitch, Ref.IconSize, Ref.TopCount };
                var mNum = typeof(Vision).GetMethods(BF).FirstOrDefault(x => x.Name == "SlotDigit" && x.GetParameters().Length == 3);   // a versão publicada (comparação) ainda não tem
                foreach (var t in new[] { new { n = "pedra_zero", certo = 0 }, new { n = "pedra_um", certo = 1 }, new { n = "debuffs_areia", certo = 1 }, new { n = "pet_nivel50", certo = 1 } })
                {
                    var pp = Path.Combine(pasta, t.n + ".png");
                    if (!File.Exists(pp)) { Ok(false, "falta o quadro " + t.n + " (print de 21/12)"); continue; }
                    var fp = Abrir(pp); Vision.LocateBars(fp);
                    if (mNum == null) continue;
                    Ok(Math.Abs(Ref.MainRowY - Ref.MeasMainY) <= 3 && Math.Abs(Ref.TopRowY - Ref.MeasTopY) <= 3, t.n + ": fileiras em y " + Ref.TopRowY + " e " + Ref.MainRowY + " (certo: " + Ref.MeasTopY + " e " + Ref.MeasMainY + ")");
                    int num = (int)mNum.Invoke(null, new object[] { fp, true, 10 }); Ok(num == t.certo, t.n + ": número da pedra (ALT+7) = " + num + " (na tela " + t.certo + ")");
                    for (int i = 0; i < 12; i++) foreach (bool cima in new[] { true, false })
                        if (!(cima && i == 10) && !(!cima && i == 0)) { int o = (int)mNum.Invoke(null, new object[] { fp, cima, i }); Ok(o == -1, t.n + ": o botão " + (cima ? "de cima " : "de baixo ") + (i + 1) + " não tem 0 nem 1 e deu " + o); }
                }
                Ref.TopRowX = guarda[0]; Ref.TopRowY = guarda[1]; Ref.MainRowX = guarda[2]; Ref.MainRowY = guarda[3]; Ref.SlotPitch = guarda[4]; Ref.IconSize = guarda[5]; Ref.TopCount = guarda[6];
                var ps = Path.Combine(pasta, "areia_sem_alvo.png");
                if (!File.Exists(ps)) Ok(false, "falta o quadro areia_sem_alvo (print de 21/12)");
                else if (mNum != null) Ok(!Vision.TargetFramePresent(Abrir(ps)), "areia_sem_alvo: a areia virou quadro do alvo");
            }
            // 4.66 (Regras 72, 75 e 76): de noite no deserto a areia fica azul. Fotos da tela dele de 22/12: barra de EXP, ícones no mob e linhas de EXP do chat
            foreach (var t in new[] { new { n = "noite_barra", exp = 0.366, icones = "", chat = "183,161" }, new { n = "noite_icones", exp = 0.382, icones = "1186 1210 1234", chat = "183,141" },
                                      new { n = "noite_areia_clara", exp = 0.378, icones = "1186 1210 1234", chat = "183,183" }, new { n = "noite_chat", exp = 0.375, icones = "", chat = "183,161,183" } })
            {
                var pn = Path.Combine(pasta, t.n + ".png"); if (!File.Exists(pn)) { Ok(false, "falta o quadro " + t.n + " (foto de 22/12)"); continue; }
                var fn = Abrir(pn); double xp = Vision.XpLevelFill(fn); Ok(Math.Abs(xp - t.exp) < 0.01, t.n + ": barra de EXP " + Txt(xp) + " (na tela " + Txt(t.exp) + ")");
                string ic = string.Join(" ", Vision.TargetDebuffBoxes(fn).Select(r => r.X.ToString()).ToArray()); Ok(ic == t.icones, t.n + ": ícones no mob em \"" + ic + "\" (na tela \"" + t.icones + "\")");
                if (WinOcr.Available) { string ch = string.Join(",", GameText.ReadXpLines(fn).Select(x => GameText.ParseXp(x).ToString()).ToArray()); Ok(ch == t.chat, t.n + ": EXP no chat " + ch + " (na tela " + t.chat + ")"); }
            }
            // 4.67 (Regra 78): qual barra é a do alvo. O alvo conjurando ("Olhar de Cristal", "Rajada de Vento": a barra de conjuração cobre a moldura amarela) e a
            // barra de um mob comum, colada em vários lugares da areia clara de dia, que tem quase a cor da moldura
            foreach (var n in new[] { "conjurando_1", "conjurando_2", "conjurando_3" })
            {
                var pc = Path.Combine(pasta, n + ".png"); if (!File.Exists(pc)) { Ok(false, "falta o quadro " + n + " (foto de 22/12)"); continue; }
                var bc = Vision.FindNameplates(Abrir(pc)); Ok(bc.Count(p => p.IsTarget) == 1, n + ": barras do alvo " + bc.Count(p => p.IsTarget) + " de " + bc.Count + " (na tela 1)");
            }
            var pm = Path.Combine(pasta, "noite_mob_comum.png");
            if (!File.Exists(pm)) Ok(false, "falta o quadro noite_mob_comum (foto de 22/12)");
            else using (var bm = new Bitmap(pm))
            {
                var mob = Vision.FindNameplates(Frame.FromBitmap(bm, 0, 0)).FirstOrDefault(p => !p.IsTarget); if (mob == null) throw new Exception("noite_mob_comum: não achei a barra do mob comum");
                var corte = Rectangle.FromLTRB(mob.X0 - 4, mob.Y0 - 17, mob.X0 + 128, mob.Y1 + 2);   // o nome e a barra; a sombra e o chão debaixo dela ficam os da outra foto
                foreach (var n in new[] { "pedra_zero", "pedra_um", "debuffs_areia", "areia_sem_alvo" })
                {
                    var ps = Path.Combine(pasta, n + ".png"); if (!File.Exists(ps)) { Ok(false, "falta o quadro " + n + " (print de 21/12)"); continue; }
                    using (var ba = new Bitmap(ps))
                    {
                        var lugares = new List<Point>(); for (int y = 200; y < 560; y += 45) for (int x = 330 + y % 90; x < 1400; x += 150) lugares.Add(new Point(x, y));
                        using (var g = Graphics.FromImage(ba)) foreach (var l in lugares) g.DrawImage(bm, new Rectangle(l, corte.Size), corte, GraphicsUnit.Pixel);
                        var achadas = Vision.FindNameplates(Frame.FromBitmap(ba, 0, 0)).Where(p => lugares.Any(l => Math.Abs(p.X0 - l.X - 4) <= 2 && Math.Abs(p.Y0 - l.Y - 17) <= 2)).ToList();
                        Ok(achadas.Count >= lugares.Count * 0.9, n + ": de " + lugares.Count + " barras de mob comum na areia, achou " + achadas.Count);
                        Ok(!achadas.Any(p => p.IsTarget), n + ": " + achadas.Count(p => p.IsTarget) + " de " + achadas.Count + " barras de mob comum na areia lidas como a do alvo");
                    }
                }
            }
            foreach (var l in limites) if (!vistos.Contains(l)) Console.WriteLine("  consertado (tire de limites.txt): " + l);
            Console.WriteLine("  limites conhecidos: " + vistos.Count);
            File.WriteAllLines(Path.Combine(saida, "leituras.txt"), dump.ToArray(), Encoding.UTF8);
        }
        // uma pasta cheia de quadros (a[4]): só despeja as leituras, para comparar duas versões e olhar as diferenças (ver LEIAME.md)
        static void Massa(string pasta)
        {
            var arqs = Directory.GetFiles(pasta).OrderBy(x => x, StringComparer.Ordinal).ToArray(); var linhas = new string[arqs.Length];
            System.Threading.Tasks.Parallel.For(0, arqs.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var f = Abrir(arqs[i]);
                linhas[i] = Path.GetFileNameWithoutExtension(arqs[i]) + "|" + Txt(Vision.FindNameplates(f)) + "|" + Vision.TargetDebuffCount(f) + "|" + Vision.ErrorText(f) + "|" + Txt(Vision.TargetFramePresent(f) ? Vision.TargetHp(f) : -1);
            });
            File.WriteAllLines(Path.Combine(saida, "massa.txt"), linhas, Encoding.UTF8); Ok(linhas.Length > 0, "pasta vazia");
        }
        static void Perto(string n, string oque, string certo, double v)
        {
            if (certo == "?") return;
            double c = double.Parse(certo, Inv);
            Ok(Math.Abs(c - v) <= 0.06, n + ": " + oque + " " + Txt(v) + " (na tela " + certo + ")");
        }
        static void Sim(string n, string oque, string certo, bool v) { if (certo != "?") Ok((certo == "s") == v, n + ": " + oque + " = " + (v ? "sim" : "não") + " (na tela " + (certo == "s" ? "sim" : "não") + ")"); }

        // ---------- cenas: o bot de verdade assiste a um trecho e as teclas que ele apertaria são anotadas ----------
        static object Campo(object o, string n) { var f = o.GetType().GetField(n, BF); if (f == null) throw new Exception("campo " + n + " não existe mais"); return f.GetValue(o); }
        static void Por(object o, string n, object v) { var f = o.GetType().GetField(n, BF); if (f == null) throw new Exception("campo " + n + " não existe mais"); f.SetValue(o, v); }

        static Bot BotParado(out List<string> log)
        {
            var c = Config.Load(); Por(c, "noSave", true);
            c.RouteOn = false; c.ReturnHome = false; c.AutoLoot = false; c.AutoPet = false; c.OpenBag = false; c.ObsPrints = false; c.DeathCam = false; c.AutoBuff = true;
            c.RestHpPct = 30; c.RestManaPct = 20;
            var b = new Bot(c); var l = new List<string>(); b.OnLog += (m, k) => { lock (l) l.Add(m); }; log = l;
            b.GetType().GetMethod("LoadSpellSetup", BF).Invoke(b, null);
            c.KeyLifeTap = ""; c.KeyMakeStone = "";
            if (((ICollection)Campo(b, "buffList")).Count == 0) throw new Exception("o buff não foi carregado");
            Por(b, "state", RunState.Running);
            return b;
        }
        static void Roda(Bot b, double segundos)
        {
            lock (Palco.Teclas) Palco.Teclas.Clear();
            var cap = b.GetType().GetMethod("Cap", BF); var idle = b.GetType().GetMethod("Idle", BF);
            var fim = DateTime.Now.AddSeconds(segundos);
            while (DateTime.Now < fim) { idle.Invoke(b, new[] { cap.Invoke(b, null) }); Thread.Sleep(30); }
        }

        static void Cenas()
        {
            List<string> log; string key;
            var arqs = Directory.GetFiles(Path.Combine(dados, "cenas", "buff_coberto"), "*.jpg").OrderBy(x => x, StringComparer.Ordinal).ToList();
            Ok(arqs.Count >= 20, "cena buff_coberto: só " + arqs.Count + " quadros"); if (arqs.Count < 20) return;
            var fr = arqs.Select(Abrir).ToList();
            var b = BotParado(out log); key = (string)Campo(((IList)Campo(b, "buffList"))[0], "Key");
            var t0 = DateTime.Now;
            Palco.Fonte = () => fr[Math.Min(fr.Count - 1, (int)((DateTime.Now - t0).TotalSeconds * 4))];
            Roda(b, 10);
            Ok(!Palco.Apertou(key), "janela de saque cobrindo o buff: renovou a Armadura à toa (4.43)");
        }
        static void Cenas3()
        {
            List<string> log; var sem = Abrir(Path.Combine(dados, "quadros", "buff_ausente.png"));
            var b = BotParado(out log); var key = (string)Campo(((IList)Campo(b, "buffList"))[0], "Key"); Palco.Fonte = () => sem; Roda(b, 9);
            Ok(Palco.Apertou(key), "buff acabou de verdade: não renovou");
        }

        // cenas curtas, com telas fixas ou pintadas (rodam ao mesmo tempo que as de cima)
        static void Cenas2()
        {
            List<string> log; Bot b = BotParado(out log);

            // 4.61 (Regra 60): onde a pergunta é "como está agora?" serve a imagem que acabou de ser tirada — nunca uma de antes da última tecla ou mais velha que 25 ms
            var agora = b.GetType().GetMethod("CapNow", BF);
            if (agora != null)
            {
                var tira = b.GetType().GetMethod("Cap", BF); Palco.Fonte = () => new Frame(1920, 1080, new int[1920 * 1080], 0, 0);
                Por(b, "mainCap", true);   // tela preta = sem barra de vida: com o PC ocupado passava de 2,5 s e o bot se dava por morto no meio do teste
                bool reusou = false, tecla = true, velha = true; object x;
                for (int i = 0; i < 8; i++)
                {
                    x = tira.Invoke(b, null); if (agora.Invoke(b, null) == x) reusou = true;
                    x = tira.Invoke(b, null); Input.Up("F12"); if (agora.Invoke(b, null) == x) tecla = false;
                    x = tira.Invoke(b, null); Thread.Sleep(45); if (agora.Invoke(b, null) == x) velha = false;
                }
                Ok(reusou, "imagem repetida: tirou outra cópia da tela logo depois da primeira"); Ok(tecla, "imagem repetida: usou uma imagem de antes da tecla"); Ok(velha, "imagem repetida: usou uma imagem velha");
                // 4.62 (Regra 63): o clique confere o Menu do jogo na imagem que acabou de ser tirada (menu aberto = fecha antes de clicar); depois de uma tecla tira outra
                if (b.GetType().GetMethod("JustTaken", BF) != null)
                {
                    int copias = 0; var comInterface = ComFarol(new Frame(1920, 1080, new int[1920 * 1080], 0, 0), 50, 50);   // sem nada do WoW na tela o clique olha de novo (4.79)
                    Palco.Fonte = () => { copias++; return new Frame(1920, 1080, comInterface.Px, 0, 0); }; Por(b, "worker", Thread.CurrentThread); var clica = b.GetType().GetMethod("ClickAt", BF);
                    bool economizou = false, tirouOutra = true;
                    for (int i = 0; i < 8; i++)
                    {
                        tira.Invoke(b, null); int c0 = copias; clica.Invoke(b, new object[] { new Point(900, 400), false, false }); if (copias == c0) economizou = true;
                        tira.Invoke(b, null); Input.Up("F12"); c0 = copias; clica.Invoke(b, new object[] { new Point(900, 400), false, false }); if (copias == c0) tirouOutra = false;
                    }
                    Ok(economizou, "clique: tirou outra cópia da tela com uma recém-tirada na mão"); Ok(tirouOutra, "clique: conferiu o Menu do jogo numa imagem de antes da tecla");
                    Por(b, "worker", null); Beacon.LastOk = DateTime.MinValue;   // as cenas seguintes são sem o addon
                }
                Por(b, "mainCap", false); b = BotParado(out log); lock (Palco.Teclas) Palco.Teclas.Clear();
            }

            // 4.49 (Regra 27): o Drenar Alma pelo número de almas do addon. Com o máximo dele (16) não drena; com 1 a menos drena, a não ser
            // que o último Drenar tenha sido há menos de 20 s; queda grande de repente não vale na hora; addon antigo com o número do pet
            // ilegível, ou o addon sem saber = não drena às cegas
            if (typeof(Beacon).GetMethod("Souls", BF) != null)
            {
                Func<int, Frame> farol = n =>   // tela de mentira com o farol; n = almas, -1 = o addon não sabe (255), -2 = addon antigo (13 quadradinhos)
                {
                    int fw = 1920, fh = 1080, q = 6; var px = new int[fw * fh];
                    for (int i = 0; i < px.Length; i++) px[i] = unchecked((int)0xFF304050);
                    Func<int, int, int> cor = (hi, lo) => unchecked((int)0xFF000000) | (hi << 16) | (lo << 8) | ((hi * 7 + lo * 13 + 101) % 256);
                    var sqc = new List<int> { unchecked((int)0xFFFF00FF), cor(0, 0), cor(0, 0), cor(0, 0), cor(0, 0), unchecked((int)0xFF00FFFF), cor(0, 10), cor(206, 168), cor(0, 1), cor(201, 140), cor(0, 0), cor(37, 128), cor(18, 9) };
                    if (n != -2) { int v = n < 0 ? 255 : n; sqc.Add(cor(165, v)); sqc.Add(cor(90, 255 - v)); }
                    for (int s = 0; s < sqc.Count; s++) for (int y = 0; y < q; y++) for (int x = 0; x < q; x++) px[y * fw + s * q + x] = sqc[s];
                    return new Frame(fw, fh, px, 0, 0);
                };
                b = BotParado(out log); Por(b, "finisherName", "Drenar Alma");
                int max = (int)b.GetType().GetProperty("MaxShards", BF).GetValue(b, null);
                var quer = b.GetType().GetMethod("SoulWanted", BF); var leAlmas = b.GetType().GetMethod("ReadShards", BF);
                // a tela de mentira não tem barra de vida nem de mana (= morto para o bot): zera o "morto desde" antes de cada pergunta
                Func<Frame, bool> drena = fq => { Palco.Fonte = () => fq; Por(b, "deadSince", DateTime.MaxValue); return (bool)quer.Invoke(b, null); };
                var fMenos = farol(max - 1);
                Ok(!drena(farol(max)) && b.Shards == max, "almas: com " + max + " (o máximo) ia usar Drenar Alma (leu " + b.Shards + ")");
                Por(b, "lastDrainAt", DateTime.MinValue);
                Ok(drena(fMenos) && b.Shards == max - 1, "almas: com " + (max - 1) + " não ia usar Drenar Alma (leu " + b.Shards + ")");
                Por(b, "lastDrainAt", DateTime.Now.AddSeconds(-5));
                Ok(!drena(fMenos), "almas: com " + (max - 1) + " e um Drenar Alma há 5 s ia drenar de novo (passaria do máximo)");
                Por(b, "lastDrainAt", DateTime.MinValue);
                int baixo = Math.Max(0, max - 6); leAlmas.Invoke(b, new object[] { farol(baixo) });
                Ok(b.Shards == max - 1, "almas: uma queda de " + (max - 1) + " para " + baixo + " de repente valeu na hora (" + b.Shards + ")");
                Ok(!drena(farol(-2)), "almas: addon antigo e o número do pet ilegível — e mesmo assim ia drenar");
                Ok(!drena(farol(-1)), "almas: o addon não sabe (255) — e mesmo assim ia drenar");
                // 4.54 (Regra 41): vida perto do limite do Drenar Vida (75%) → o Drenar Alma espera o mob chegar a 15%; longe do limite continua nos 30%
                var luta2 = b.GetType().GetMethod("WarlockFight2", BF);
                Func<double, double, bool> almaCom = (alvo, vida) =>
                {
                    b = BotParado(out log); Por(b, "finisherName", "Drenar Alma"); Por(b, "deadSince", DateTime.MaxValue); Por(b, "manaDrainChecked", true);
                    var cf = (Config)Campo(b, "cfg"); cf.KeyDrainSoul = "-"; cf.KeyChannel = cf.KeyDrainLife = "ALT+2"; cf.ChannelBelowHp = 75; cf.FinisherHp = 15; cf.DrainOnlyHp = 40;
                    Palco.Fonte = () => fMenos; lock (Palco.Teclas) Palco.Teclas.Clear();
                    luta2.Invoke(b, new object[] { fMenos, alvo, vida, 1.0 });
                    return Palco.Apertou("-");
                };
                Ok(almaCom(0.25, 0.95), "almas: vida 95% e mob em 25% não usou Drenar Alma");
                Ok(almaCom(0.12, 0.78), "almas: vida 78% e mob em 12% não usou Drenar Alma");
                Ok(!almaCom(0.25, 0.74), "almas: vida 74% (é hora do Drenar Vida) e usou Drenar Alma");
                if (typeof(Bot).GetMethod("PressAgain", BF) != null) Ok(!almaCom(0.25, 0.78), "almas: vida 78% e mob em 25% usou Drenar Alma (seria cortado 2 s depois)");
            }

            // 4.53 (REGRA dele de 21/12: "ALT+7 é para usar a pedra, não para criar; se você tem pedra, ela aparece lá; se não tem, tem que
            // fazer uma"): com 1 no botão não cria, mesmo achando que não tem; com 0 cria (ALT+6) e só diz "criada" quando ela aparece no botão
            if (typeof(Vision).GetMethods(BF).Any(x => x.Name == "SlotDigit"))
            {
                var com = Abrir(Path.Combine(dados, "quadros", "pedra_um.png")); var semP = Abrir(Path.Combine(dados, "quadros", "pedra_zero.png"));
                Vision.LocateBars(semP);
                Func<Frame, Frame, bool, bool> cria = (antes, depois, acha) =>
                {
                    b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.KeyMakeStone = "ALT+6"; cf.KeyStone = "ALT+7";
                    Por(b, "stoneHave", acha); Por(b, "deadSince", DateTime.MaxValue); var ini = DateTime.Now;
                    Palco.Fonte = () => (DateTime.Now - ini).TotalSeconds < 2.5 ? antes : depois;
                    lock (Palco.Teclas) Palco.Teclas.Clear();
                    b.GetType().GetMethod("MakeStone", BF).Invoke(b, new object[] { antes });
                    return Palco.Apertou("6");
                };
                Ok(!cria(com, com, false) && (bool)Campo(b, "stoneHave"), "pedra: o botão mostra 1 e mesmo assim ia criar outra");
                Ok(cria(semP, com, true) && (bool)Campo(b, "stoneHave") && log.Any(x => x.StartsWith("Pedra de Vida criada")), "pedra: o botão mostra 0 e não criou (" + string.Join(" | ", log.ToArray()) + ")");
                Ok(cria(semP, semP, false) && !(bool)Campo(b, "stoneHave"), "pedra: não apareceu no botão e contou como criada (" + string.Join(" | ", log.ToArray()) + ")");
                Palco.Fonte = null;
            }

            // 4.54 (Regra 38): o WoW recusou o Drenar Vida (alvo vivo e nada da barra "Canalizando") → aperta de novo 2 ou 3 vezes e desiste em
            // ~2 s; canal que começou não leva nenhum aperto a mais; recusado uma vez e aceito na seguinte = o canal vale
            var mCanal = typeof(Bot).GetMethod("ChannelWatch", BF);
            if (typeof(Bot).GetMethod("PressAgain", BF) != null)
            {
                var semCanal = Abrir(Path.Combine(dados, "quadros", "debuffs_areia.png")); var comCanal = Abrir(Path.Combine(dados, "quadros", "canalizando_1.png"));
                ushort dois = (ushort)(Input.Scan("2") & 0xFF); bool largou = false, ate = false; double levou = 0;
                Func<Func<double, Frame>, int> canal = tela =>
                {
                    b = BotParado(out log); Por(b, "castBarSeen", true); Por(b, "deadSince", DateTime.MaxValue); largou = false;
                    var ini = DateTime.Now; Por(b, "lastSpellAt", ini.AddMilliseconds(-300)); Palco.Fonte = () => tela((DateTime.Now - ini).TotalSeconds);
                    lock (Palco.Teclas) Palco.Teclas.Clear();
                    ate = (bool)mCanal.Invoke(b, new object[] { "ALT+2", "Drenar Vida", (Action)(() => largou = true), false });
                    levou = (DateTime.Now - ini).TotalSeconds;
                    lock (Palco.Teclas) return Palco.Teclas.Count(x => x == dois);
                };
                int n = canal(s => semCanal);
                Ok(n >= 2 && n <= 3 && largou && levou < 3, "canal recusado sempre: " + n + " apertos a mais em " + levou.ToString("0.0", Inv) + " s, " + (largou ? "desistiu" : "não desistiu"));
                n = canal(s => s < 1.5 ? comCanal : semCanal);
                Ok(n == 0 && ate && !largou, "canal que começou de primeira: levou " + n + " aperto(s) a mais (cortaria o canal)");
                n = canal(s => s < 0.35 ? semCanal : s < 1.8 ? comCanal : semCanal);
                Ok(n >= 1 && n <= 2 && ate && !largou, "canal recusado e aceito em seguida: " + n + " aperto(s) a mais, " + (ate ? "acabou normal" : "largou"));
                Palco.Fonte = null;
            }

            // 4.54 (Regra 39): "Subiu de nível!" só com a barra de EXP zerada em 2 leituras E a interface na tela (o WoW caindo não vale)
            var mNivel = typeof(Bot).GetMethod("TrackLevel", BF);
            {
                bool noite = false, descansado = false;
                Func<bool, double, bool, Frame> pinta2 = (semInterface, exp, brilho) =>
                {
                    using (var bm = new Bitmap(Path.Combine(dados, "quadros", "debuffs_areia.png")))
                    {
                        using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(24, 20, 16)))
                        {
                            g.FillRectangle(br, 376, 934, 610, 9); if (semInterface) g.FillRectangle(br, 600, 840, 720, 88);
                            using (var ro = new SolidBrush(Color.FromArgb(80, 42, 112))) g.FillRectangle(ro, 383, 934, (int)(592 * exp), 7);
                            if (brilho) using (var az = new SolidBrush(Color.FromArgb(120, 150, 230))) g.FillRectangle(az, 890, 938, 12, 4);
                            if (noite)   // cores medidas na tela dele em 22/12, 03:22: a areia azulada atrás da parte vazia da barra e do lado dela
                            {
                                int fim = 384 + (int)(592 * exp);
                                using (var az = new SolidBrush(Color.FromArgb(28, 47, 75))) g.FillRectangle(az, fim, 934, 976 - fim, 9);
                                using (var az = new SolidBrush(Color.FromArgb(80, 130, 199))) { g.FillRectangle(az, 976, 925, 10, 24); g.FillRectangle(az, 374, 925, 9, 24); }
                                using (var az = new SolidBrush(Color.FromArgb(68, 95, 207))) if (descansado) g.FillRectangle(az, 383, 934, (int)(592 * exp), 7);
                            }
                        }
                        return Frame.FromBitmap(bm, 0, 0);
                    }
                };
                Func<bool, Frame> pinta = semInterface => pinta2(semInterface, 0, false);
                var cheia = pinta2(false, 0.97, false); var zerada = pinta(false); var caiu = pinta(true);
                Ok(Math.Abs(Vision.XpLevelFill(cheia) - 0.97) < 0.01 && Vision.XpLevelFill(zerada) == 0 && Vision.PlayerHp(zerada) > 0, "nível: os quadros do teste não servem (" + Txt(Vision.XpLevelFill(cheia)) + ", " + Txt(Vision.XpLevelFill(zerada)) + ")");
                Ok(Vision.XpLevelFill(caiu) < 0, "sem a interface na tela a barra de EXP deu " + Txt(Vision.XpLevelFill(caiu)));
                Func<Frame[], int> niveis = quadrosN =>
                {
                    b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue);
                    foreach (var q in quadrosN) { Por(b, "nextLevelRead", DateTime.MinValue); mNivel.Invoke(b, new object[] { q }); }
                    return b.LevelUps;
                };
                Ok(niveis(new[] { cheia, cheia, caiu, caiu, caiu }) == 0, "o WoW caiu e o bot disse que subiu de nível");
                Ok(niveis(new[] { cheia, cheia, zerada, cheia, cheia }) == 0, "uma leitura errada da barra de EXP virou nível novo");
                Ok(niveis(new[] { cheia, cheia, zerada, zerada, zerada }) == 1, "subiu de nível de verdade e não contou 1 vez");
                // 4.60 (Regra 56): 21/12 21:40:09, com a barra em ~6% — um brilho azulado lá na frente vale como fim da barra por uma leitura
                var pouca = pinta2(false, 0.06, false); var brilho6 = pinta2(false, 0.06, true); double p6 = Vision.XpLevelFill(pouca);
                Ok(Math.Abs(p6 - 0.06) < 0.01 && Math.Abs(Vision.XpLevelFill(brilho6) - p6) < 0.005, "um brilho azulado lá na frente contou como barra de EXP (" + Txt(p6) + ", " + Txt(Vision.XpLevelFill(brilho6)) + ")");
                brilho6 = cheia;   // e uma leitura alta errada, venha de onde vier, não pode contar
                int nb = niveis(new[] { pouca, pouca, brilho6, pouca, pouca, pouca }); Ok(nb == 0 && Math.Abs(b.LevelFill - p6) < 0.005, "um brilho na barra de EXP virou nível novo (" + nb + "×)");
                nb = niveis(new[] { pouca, pouca, brilho6 }); Ok(nb == 0 && Math.Abs(b.LevelFill - p6) < 0.005, "um brilho na barra de EXP foi mostrado como " + Txt(b.LevelFill) + " do nível");
                nb = niveis(new[] { brilho6, pouca, pouca, pouca }); Ok(nb == 0, "um brilho na primeira leitura da caçada virou nível novo (" + nb + "×)");
                nb = niveis(new[] { pouca, pouca, cheia, cheia, cheia }); Ok(nb == 0 && b.LevelFill > 0.5, "ganhou muito EXP de uma vez (missão) e a barra ficou em " + Txt(b.LevelFill));
                // 4.66 (Regra 72): 22/12, "Subiu de nível!" 28 vezes em 2h30 — de noite a areia azulada aparece na parte vazia da barra e do lado dela
                var meio = pinta2(false, 0.365, false); double p36 = Vision.XpLevelFill(meio); noite = true;
                foreach (double exp in new[] { 0.02, 0.06, 0.365, 0.8, 0.99 })
                    foreach (bool d in new[] { false, true }) { descansado = d; double li = Vision.XpLevelFill(pinta2(false, exp, false)); Ok(Math.Abs(li - exp) < 0.01, "de noite, a barra de EXP em " + Txt(exp) + (d ? " (azul, descansado)" : "") + " foi lida como " + Txt(li)); }
                descansado = false; var escuro = pinta2(false, 0.365, false); noite = false;
                nb = niveis(new[] { meio, meio, escuro, escuro, meio, escuro, meio, meio, escuro, escuro }); Ok(nb == 0 && Math.Abs(b.LevelFill - p36) < 0.005, "anoiteceu no deserto e o bot disse " + nb + "× que subiu de nível");
                var alta = pinta2(false, 0.62, false); nb = niveis(new[] { alta, alta, pouca, pouca, pouca }); Ok(nb == 0 && b.LevelFill < 0.1, "a barra lida de 62% para 6% (nunca passou pelo fim) virou nível novo");
                // 4.76 (Regra 111): na neve roxa a barra em 2,5% saía como 100% em algumas fotos, e a volta virava nível novo
                var sol = Abrir(Path.Combine(dados, "quadros", "neve_sol.png")); var neve = Abrir(Path.Combine(dados, "quadros", "neve_exp.png"));
                nb = niveis(new[] { sol, sol, neve, neve, sol, sol }); Ok(nb == 0 && Math.Abs(b.LevelFill - 0.025) < 0.006, "na neve o bot disse " + nb + "× que subiu de nível (barra em " + Txt(b.LevelFill) + ")");
            }

            // 4.56 (Regra 44): "Pausado — nenhuma tecla é enviada até continuar". Pausar pelo botão do app tira o WoW da frente; clicar no jogo ainda
            // pausado não pode soltar tecla nenhuma. Continuou: a tecla sai, e só com o WoW na frente.
            {
                var bp = BotParado(out log); var mKey = typeof(Bot).GetMethod("Key", BF);
                Func<int> apertos = () => { lock (Palco.Teclas) return Palco.Teclas.Count; };
                Func<Thread> aperta4 = () => { lock (Palco.Teclas) Palco.Teclas.Clear(); var fio = new Thread(() => { try { mKey.Invoke(bp, new object[] { "4", 45 }); } catch { } }) { IsBackground = true }; fio.Start(); return fio; };
                Palco.NaFrente = false; var t = aperta4(); Thread.Sleep(300); bp.Pause(); Thread.Sleep(100); Palco.NaFrente = true; Thread.Sleep(900);
                Ok(apertos() == 0, "pausado pelo botão do app: ao voltar para o jogo ainda pausado apertou uma tecla");
                bp.Resume(); t.Join(3000); Ok(Palco.Apertou("4") && apertos() == 1, "continuou e não apertou a tecla que faltava (" + apertos() + ")");
                bp.Pause(); t = aperta4(); Thread.Sleep(200); Palco.NaFrente = false; Thread.Sleep(100); bp.Resume(); Thread.Sleep(600);
                Ok(apertos() == 0, "continuou com outra janela na frente e a tecla foi para ela");
                Palco.NaFrente = true; t.Join(3000); Ok(apertos() == 1, "o WoW voltou para a frente e a tecla não saiu");
            }
        }

        // ---------- a luta inteira, com o quadro do alvo repintado num quadro real ----------
        static readonly Color FaixaMorto = Color.FromArgb(70, 70, 70), FaixaPet = Color.FromArgb(40, 60, 140);
        static Frame Alvo(double vida, Color? faixa = null, bool capim = false, bool exp = false)
        {
            using (var bm = new Bitmap(Path.Combine(dados, "quadros", "alvo_cheio_1.png"))) using (var g = Graphics.FromImage(bm))
            {
                var f = Frame.FromBitmap(bm, 0, 0); Func<int, int> X = x => f.X(x, Anchor.Center);
                int x0 = X(Ref.TargetBarLeft), x1 = X(Ref.TargetBarRight), y = f.Y(Ref.TargetBarY), h = f.L(6);
                if (faixa.HasValue) using (var br = new SolidBrush(faixa.Value)) g.FillRectangle(br, X(Ref.TargetBannerX0) - 2, f.Y(Ref.TargetBannerY0) - 2, X(Ref.TargetBannerX1) - X(Ref.TargetBannerX0) + 5, f.Y(Ref.TargetBannerY1) - f.Y(Ref.TargetBannerY0) + 5);
                using (var br = new SolidBrush(Color.FromArgb(26, 20, 18))) g.FillRectangle(br, x0 - 3, y - h, x1 - x0 + 7, 2 * h + 1);
                using (var br = new SolidBrush(Color.FromArgb(30, 150, 20)))
                {
                    if (vida > 0) g.FillRectangle(br, x0, y - h, (int)Math.Round((x1 - x0 + 1) * vida), 2 * h);   // a última linha fica escura: é ela que separa a barra da linha clara do quadro (y 710)
                    if (capim) g.FillRectangle(br, x0 - 2, y - 1, 2, 2);   // só do lado de fora da barra, como o capim de 20/12
                }
                if (exp) using (var c = new Bitmap(Path.Combine(dados, "quadros", "corpo_1.png")))   // o "EXP: 170" roxo em cima do personagem
                { var r = Rectangle.FromLTRB(X(Ref.FloatXpX0), f.Y(Ref.FloatXpY0), X(Ref.FloatXpX1), f.Y(Ref.FloatXpY1)); g.DrawImage(c, r, r, GraphicsUnit.Pixel); }
                return Frame.FromBitmap(bm, 0, 0);
            }
        }
        static void Luta(bool consertos, bool uivo = false)   // em três partes, para rodarem ao mesmo tempo: o que foi consertado, o Uivo de emergência e o que não podia mudar
        {
            List<string> log = null; Bot b = null; bool acabou = false; var mLuta = typeof(Bot).GetMethod("Fight", BF); Action<Config> antes = null;
            Func<Func<double, Frame>, double, string> luta = (tela, limite) =>
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); Por(b, "castBarSeen", true);
                var cf = (Config)Campo(b, "cfg"); cf.KeyChannel = cf.KeyDrainLife = "ALT+2"; cf.DrainManaPct = 50; cf.KeyDrainSoul = "";   // só Drenar Vida, como na luta de 20/12
                if (antes != null) antes(cf);
                lock (Palco.Teclas) Palco.Teclas.Clear();
                var ini = DateTime.Now; Palco.Fonte = () => tela((DateTime.Now - ini).TotalSeconds);
                var bb = b; var fio = new Thread(() => { try { mLuta.Invoke(bb, new object[] { null }); } catch { } }) { IsBackground = true }; fio.Start();
                acabou = fio.Join((int)(limite * 1000)); string r = (acabou ? "acabou em " : "ainda lutando aos ") + (DateTime.Now - ini).TotalSeconds.ToString("0.0", Inv) + " s, " + b.Kills + " mob(s), EXP " + b.Xp;
                Por(b, "state", RunState.Stopped); fio.Join(3000);
                lock (log) return r + " [" + string.Join(" | ", log.ToArray()) + "]";
            };
            var vivo10 = Alvo(0.10); var vivo20 = Alvo(0.20); var mortoCapim = Alvo(0, FaixaMorto, true);   // abaixo de 25% de vida ele não reaplica os debuffs (o quadro não tem os ícones)
            Ok(Math.Abs(Vision.TargetHp(vivo20) - 0.20) < 0.03 && Vision.TargetFramePresent(vivo20) && !Vision.TargetFramePresent(mortoCapim), "luta: os quadros do teste não servem");
            string q;
            if (consertos)
            {
                if (!uivo)
                {
                    Ok(Vision.TargetHp(mortoCapim) <= 0, "alvo morto com capim ao lado da barra: leu " + Txt(Vision.TargetHp(mortoCapim)) + " de vida");
                    // 4.57 (Regra 48): o mob morreu e ainda "lê" vida → a luta acaba em segundos e conta o mob (20/12: 2 min 15 s parado)
                    q = luta(s => s < 1.5 ? vivo10 : mortoCapim, 9);
                    Ok(acabou && b.Kills == 1, "mob morto lido como 1% de vida: " + q);
                    var fundo40 = Alvo(0.40, FaixaMorto);
                    q = luta(s => s < 1.5 ? vivo10 : fundo40, 10);
                    Ok(acabou && b.Kills == 1 && !Palco.Apertou("TAB"), "mob morto e o cenário lido como 40% de vida: " + q);
                    // 4.57 (Regra 49): o mob morreu e o WoW já selecionou o outro que batia → conta o mob e o EXP e vai nele, sem procurar o morto com TAB
                    if (WinOcr.Available)
                    {
                        var outroExp = Alvo(1.0, null, false, true); int e = GameText.ReadFloatXp(outroExp); Ok(e == 170, "luta: o EXP do quadro do teste não serve (" + e + ")");
                        q = luta(s => s < 1.5 ? vivo10 : outroExp, 6);
                        Ok(!acabou && b.Kills == 1 && b.Xp == 170 && !Palco.Apertou("TAB"), "o mob morreu e o WoW selecionou outro: " + q);
                        // 4.78 (Regra 116): o mob fugiu com um fio de vida e morreu enquanto o bot andava atrás dele → conta o mob (a luta acabava calada e o corpo ficava para trás)
                        var longe = Briga(vivo10, false, 1, 0, 0, "Fora de alcance."); var ninguem = Briga(Eu(0.60, 0.60), false);
                        antes = cf => { cf.KeyChannel = cf.KeyDrainLife = ""; cf.KeyStone = ""; };   // só a varinha: o Drenar Vida trata o "Fora de alcance" em outro lugar
                        q = luta(s => Palco.Apertou("W") ? ninguem : longe, 12); antes = null;
                        Ok(acabou && b.Kills == 1 && Palco.Apertou("W"), "o mob que fugia morreu enquanto eu andava atrás dele: " + q);
                }
                }
                // 4.62: vida baixa, na regra "só Drenar Vida", com a barra "Canalizando" na tela o tempo todo (o canal pegou)
                Func<string, int> apertos = k => { lock (Palco.Teclas) return Palco.Teclas.Count(t => t == (ushort)(Input.Scan(k) & 0xFF)); };
                var mob20 = Canal(Eu(0.40, 0.60, vivo20)); var mob60 = Canal(Eu(0.40, 0.60, Alvo(0.60))); var critico = Canal(Eu(0.25, 0.60, vivo20));
                Ok(Vision.ChannelBar(mob20) > 0.5 && Math.Abs(Vision.PlayerHp(critico) - 0.25) < 0.03, "vida baixa: os quadros do teste não servem");
                if (!uivo)
                {
                    antes = cf => { cf.DrainOnlyHp = 50; cf.DrainKeepKey = "3"; cf.KeyStone = ""; };
                    q = luta(s => mob20, 4);   // (Regra 61) mob quase morto e sem a Ruína: não refaz, só drena
                    Ok(!Palco.Apertou("3") && Palco.Apertou("2"), "vida baixa e mob com 20%: refez a Ruína em vez de drenar: " + q);
                    q = luta(s => mob60, 4);
                    Ok(Palco.Apertou("3"), "vida baixa e mob com 60%: não manteve a Ruína no mob: " + q);
                    antes = cf => { cf.DrainOnlyHp = 50; cf.DrainKeepKey = ""; cf.KeyStone = "ALT+7"; cf.KeyMakeStone = "ALT+6"; cf.StoneHp = 30; Por(b, "stoneHave", true); Por(b, "stoneCdUntil", DateTime.Now.AddSeconds(60)); };
                    q = luta(s => critico, 7);   // (Regra 62) pedra em recarga: um canal inteiro, sem recomeçar no meio
                    Ok(!Palco.Apertou("7") && (bool)Campo(b, "stoneHave") && apertos("2") == 1, "pedra em recarga e vida em 25%: recomeçou o Drenar Vida (" + apertos("2") + " apertos em 7 s): " + q);
                    antes = null; Palco.Fonte = null; return;
                }
                // 4.75 (Regra 105): sem pedra, a vida cai de 48% a menos de 25% dentro de UM canal → o Uivo de emergência sai na hora, sem esperar o canal acabar
                antes = cf => { cf.DrainOnlyHp = 50; cf.DrainKeepKey = ""; cf.KeyStone = ""; cf.KeyEmerg = cf.KeyDrainLife; cf.KeyHowl = "="; };   // a "Emergência" sendo o próprio Drenar Vida não pode segurar o Uivo
                Func<Func<double, double>, Func<double, double>, double, Func<double, Frame>> anda = (eu, mob, mana) => { var qs = Enumerable.Range(0, 37).Select(i => Canal(Eu(eu(i * 0.25), i < 6 ? 0.60 : mana, Alvo(mob(i * 0.25))))).ToArray(); return s => qs[Math.Min(qs.Length - 1, (int)(s / 0.25))]; };
                q = luta(anda(s => Math.Max(0.20, 0.48 - 0.05 * s), s => 0.60, 0.55), 7.5);
                Ok(Palco.Apertou("="), "vida crítica no meio do canal: não usou o Uivo na hora: " + q);
                // e, com o mob caindo antes de mim, o canal vai até o fim (é ele que cura e mata); sem mana para o Uivo também
                q = luta(anda(s => 0.36 - 0.02 * s, s => 0.64 - 0.04 * s, 0.55), 7.5);
                Ok(!Palco.Apertou("=") && apertos("2") == 1, "vida crítica, mas o mob cai antes: largou o canal (" + apertos("2") + " apertos): " + q);
                q = luta(anda(s => Math.Max(0.20, 0.48 - 0.05 * s), s => 0.60, 0.03), 7.5);
                Ok(!Palco.Apertou("=") && apertos("2") == 1, "vida crítica no meio do canal e sem mana para o Uivo: largou o canal à toa (" + apertos("2") + " apertos): " + q);
                // sem a regra "só Drenar Vida" (Drenar Vida só no fim do mob): largado o canal, o Uivo — e a pedra — vêm antes de religar a varinha, que trava os dois
                foreach (bool pedra in new[] { false, true })
                {
                    antes = cf => { cf.DrainOnlyHp = 0; cf.KeyChannel = ""; cf.FinisherHp = 15; cf.KeyStone = pedra ? "ALT+7" : ""; cf.StoneHp = 30; cf.KeyEmerg = ""; cf.KeyHowl = "="; Por(b, "stoneHave", true); };
                    q = luta(anda(s => Math.Max(0.20, 0.44 - 0.05 * s), s => 0.13, 0.55), 6.5); string salva = pedra ? "7" : "="; int nDreno, nSalva, nVarinha;
                    lock (Palco.Teclas) { Func<string, int, int> acha = (k, de) => { for (int i = de; i < Palco.Teclas.Count; i++) if (Palco.Teclas[i] == (ushort)(Input.Scan(k) & 0xFF)) return i; return 999; }; nDreno = acha("2", 0); nSalva = acha(salva, nDreno); nVarinha = acha("1", nDreno); }
                    Ok(nDreno < 999 && nSalva < nVarinha, "vida crítica no Drenar Vida do fim do mob: a varinha veio antes " + (pedra ? "da pedra" : "do Uivo") + " (" + nDreno + " " + nSalva + " " + nVarinha + "): " + q);
                }
                antes = cf => { cf.DrainOnlyHp = 50; cf.DrainKeepKey = ""; cf.KeyStone = ""; cf.KeyEmerg = cf.KeyDrainLife; cf.KeyHowl = "="; };
                // Uivo em recarga na hora da vida crítica (só o alarme) → sai assim que a recarga acaba
                var semBarra = Enumerable.Range(0, 9).Select(i => Eu(0.24 - 0.01 * i, 0.60, Alvo(0.60))).ToArray(); var antes1 = antes;
                antes = cf => { antes1(cf); Por(b, "howlReady", DateTime.Now.AddSeconds(4.5)); };
                q = luta(s => semBarra[Math.Min(8, (int)s)], 8);
                Ok(q.Contains("só o alarme") && Palco.Apertou("="), "vida crítica com o Uivo em recarga: a recarga acabou e o Uivo não saiu: " + q);
                var semMana = Enumerable.Range(0, 9).Select(i => Eu(0.24 - 0.01 * i, i < 1 ? 0.60 : i < 5 ? 0.03 : 0.08, Alvo(0.60))).ToArray(); antes = cf => { antes1(cf); Por(b, "stoneNext", DateTime.Now); };
                q = luta(s => semMana[Math.Min(8, (int)s)], 8);   // a mesma coisa quando o que faltava era a mana
                Ok(q.Contains("só o alarme") && Palco.Apertou("="), "vida crítica sem mana para o Uivo: a mana voltou e o Uivo não saiu: " + q);
                // o golpe que deixa a vida crítica chega junto com "precisa estar à sua frente": primeiro o Uivo (não precisa de frente), depois o giro
                var deCostas = Briga(Eu(0.22, 0.60, Alvo(0.60)), true, 1, 0, 0, "O alvo precisa estar à sua frente."); var deFrente = Eu(0.33, 0.60, Alvo(0.60)); antes = antes1;
                q = luta(s => s < 3 ? deFrente : deCostas, 6.5);
                Ok(Palco.Apertou("="), "vida crítica e mob fora da frente: foi virar antes do Uivo: " + q);
                // 4.75 (Regra 106): o Uivo não troca o alvo. O principal correu para onde estava o 2º mob, ou morreu durante o Uivo: nada de G nem TAB atrás dele
                var doisMobs = Abrir(Path.Combine(dados, "quadros", "dois_mobs_2.png")); var doAlvo = Vision.FindNameplates(doisMobs).FirstOrDefault(n => n.IsTarget); Ok(doAlvo != null, "Uivo: o quadro do teste não serve");
                foreach (bool morre in new[] { false, true })
                {
                    b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.KeyHowl = "="; cf.LastTargetKey = "G"; var ini = DateTime.Now; lock (Palco.Teclas) Palco.Teclas.Clear();
                    Palco.Fonte = () => morre && (DateTime.Now - ini).TotalSeconds > 1.5 ? mortoCapim : doisMobs;
                    typeof(Bot).GetMethod("Howl", BF).Invoke(b, new object[] { Vision.TargetHp(doisMobs), doAlvo, "teste" });
                    Ok(Palco.Apertou("=") && !Palco.Apertou("TAB") && !Palco.Apertou("G"), "Uivo e o principal " + (morre ? "morreu" : "continua no alvo") + ": saiu procurando com G/TAB [" + string.Join(" | ", log.ToArray()) + "]");
                }
                // 4.76 (Regra 109), para quem joga sem o Uivo: o Medo no 2º mob é recusado ("de frente") e o aviso continua na tela depois da volta ao principal: não vale para ele
                var recusado = Briga(doisMobs, true, 1, 0, 0, "O alvo precisa estar à sua frente."); var mE = typeof(Bot).GetMethod("ErrorKind", BF); var segundo = Vision.FindNameplates(doisMobs).FirstOrDefault(n => !n.IsTarget);
                {
                    b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.KeyHowl = ""; cf.KeyPetControl = ""; cf.KeyControl = "6"; cf.LastTargetKey = "G"; cf.ControlAdds = true; lock (Palco.Teclas) Palco.Teclas.Clear();
                    Ok((string)mE.Invoke(b, new object[] { recusado }) == "frente" && segundo != null, "Medo: o quadro do teste não serve"); Palco.Fonte = () => Palco.Apertou("6") ? recusado : doisMobs;
                    Por(b, "lastMeHit", DateTime.Now.AddSeconds(3)); Por(b, "lastMeHitStrong", DateTime.Now.AddSeconds(3)); if (segundo != null) { Por(b, "addSeenAt", DateTime.Now.AddSeconds(-3)); Por(b, "addSeenPos", new Point(segundo.FullCx, segundo.Cy)); }
                    typeof(Bot).GetMethod("ControlAdd", BF).Invoke(b, new object[] { doisMobs, Vision.TargetHp(doisMobs) }); string tipo = (string)mE.Invoke(b, new object[] { recusado });
                    Ok(Palco.Apertou("6") && tipo == "", "Medo recusado no 2º mob: o aviso valeu para o principal (\"" + tipo + "\") [" + string.Join(" | ", log.ToArray()) + "]");
                }
                // e o Medo da vida crítica: o mob foge e sai do alcance — não anda atrás dele
                antes = cf => { antes1(cf); cf.KeyHowl = ""; cf.KeyControl = "6"; cf.KeyPetControl = ""; }; var fugiu = Briga(Eu(0.22, 0.60, Alvo(0.60)), true, 1, 0, 0, "Fora de alcance.");
                q = luta(s => Palco.Apertou("6") ? fugiu : semBarra[Math.Min(8, (int)s)], 9);
                Ok(Palco.Apertou("6") && !Palco.Apertou("W") && !Palco.Apertou("ESC"), "Medo da vida crítica: andou atrás do mob que fugiu: " + q);
                antes = null; Palco.Fonte = null; return;
            }
            // a faixa que some por menos de 1 s num mob vivo não encerra a luta, e alvo amigo continua sendo largado com ESC
            var pisca = Alvo(0.20, FaixaMorto);
            q = luta(s => s > 5 && s % 2 < 0.7 ? pisca : vivo20, 8.5);
            Ok(!acabou && b.Kills == 0, "a faixa do mob vivo piscou e a luta foi largada: " + q);
            var pet = Alvo(1.0, FaixaPet);
            q = luta(s => s < 1.5 ? vivo20 : pet, 6);
            Ok(acabou && b.Kills == 0 && Palco.Apertou("ESC"), "alvo virou o pet no meio da luta: " + q);

            // troca de alvo de verdade (não entrou EXP): volta ao machucado, como antes
            var outro = Alvo(1.0);
            q = luta(s => s < 1.5 || Palco.Apertou(((Config)Campo(b, "cfg")).LastTargetKey) ? vivo20 : outro, 6);
            Ok(!acabou && b.Kills == 0 && log.Any(x => x.StartsWith("De volta ao mob com ")), "o alvo trocou de verdade e não voltou ao machucado: " + q);
            Palco.Fonte = null;
        }

        static Frame Canal(Frame fundo)   // com a barra verde "Canalizando" na tela, pela metade
        {
            using (var bm = fundo.Crop(0, 0, fundo.W, fundo.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(40, 160, 50)))
            {
                int x0 = fundo.X(Ref.CastBarLeft, Anchor.Center), x1 = fundo.X(Ref.CastBarRight, Anchor.Center);
                g.FillRectangle(br, x0, fundo.Y(Ref.CastBarY) - 5, (int)((x1 - x0) * 0.6), 11); return Frame.FromBitmap(bm, 0, 0);
            }
        }

        // ---------- chat do saque: letras tiradas dos prints dele, coladas em cima de um fundo que anda, como na caçada ----------
        const int ChX = 1445, ChY = 840, ChW = 335, ChH = 218;
        static List<int[]> LinhaChat(Frame f, int topo, bool amarela = false)   // uma linha do print: letra + sombra = o que se afasta do fundo dela
        {
            var r = new List<int[]>(); Func<Func<int, int>, int> med = c => Enumerable.Range(ChX, ChW).Select(x => c(f.Get(x, topo - 14))).OrderBy(v => v).ElementAt(ChW / 2);
            int R = med(Frame.R), G = med(Frame.G), B = med(Frame.B);
            for (int y = 0; y < 12; y++) for (int x = 0; x < ChW; x++)
                {
                    int c = f.Get(ChX + x, topo + y); if (Math.Abs(Frame.R(c) - R) + Math.Abs(Frame.G(c) - G) + Math.Abs(Frame.B(c) - B) <= 75) continue;
                    if (amarela && Frame.G(c) > 110) c = unchecked((int)0xFFBEBE00);   // a linha do dinheiro (190,190,0)
                    r.Add(new[] { x, y, c });
                }
            return r;
        }
        sealed class NoChat { public List<int[]> P; public double T; }   // T = quando a linha entrou (o WoW apaga cada uma ~2 min depois)
        static Frame TelaChat(int[] px, Frame fundo, Point de, double brilho, IEnumerable<NoChat> linhas, double agora)
        {
            for (int y = 0; y < ChH; y++) for (int x = 0; x < ChW; x++) { int c = fundo.Get(de.X + x, de.Y + y); px[(ChY + y) * 1920 + ChX + x] = Cor(Frame.R(c) * brilho, Frame.G(c) * brilho, Frame.B(c) * brilho); }
            int topo = 197; foreach (var l in linhas.Where(z => z.T <= agora).OrderByDescending(z => z.T))
            {
                double some = Math.Max(0, 1 - Math.Max(0, agora - l.T - 120) / 3);
                if (some > 0 && topo >= 0) foreach (var p in l.P) { int o = (ChY + topo + p[1]) * 1920 + ChX + p[0], c = px[o]; px[o] = Cor(Frame.R(p[2]) * some + Frame.R(c) * (1 - some), Frame.G(p[2]) * some + Frame.G(c) * (1 - some), Frame.B(p[2]) * some + Frame.B(c) * (1 - some)); }
                topo -= 12;
            }
            return new Frame(1920, 1080, px, 0, 0);
        }
        static int Cor(double r, double g, double b) { return unchecked((int)0xFF000000) | (int)r << 16 | (int)g << 8 | (int)b; }

        // 4.64 (Regras 65 e 66; vídeo de 17/12: em 152 mortes, 7 "Loot pego" sem loot e 5 loots pegos que ele deu como perdidos)
        static void Chat()
        {
            var q = Path.Combine(dados, "quadros"); foreach (var n in new[] { "areia_sem_alvo", "pedra_um", "debuffs_areia", "pet_nivel50", "sem_mob_andando" }) if (!File.Exists(Path.Combine(q, n + ".png"))) { Ok(false, "falta o quadro " + n); return; }
            var ar = Abrir(Path.Combine(q, "areia_sem_alvo.png")); var pu = Abrir(Path.Combine(q, "pedra_um.png")); var mato = Abrir(Path.Combine(q, "sem_mob_andando.png")); double c0;
            int rolou = GameText.ChatScroll(GameText.ChatInk(Abrir(Path.Combine(q, "debuffs_areia.png"))), GameText.ChatInk(ar), out c0); Ok(rolou == 36, "do print debuffs_areia para o areia_sem_alvo entraram 3 linhas (36 fileiras) e ele viu " + rolou);
            if (!WinOcr.Available) { Ok(false, "chat: o leitor de texto do Windows não está ligado — não deu para testar"); return; }
            foreach (var t in new[] { new { n = "areia_sem_alvo", certo = 3 }, new { n = "debuffs_areia", certo = 1 }, new { n = "pedra_um", certo = 3 }, new { n = "pet_nivel50", certo = 1 } })
            { int it = GameText.ReadChatLines(Abrir(Path.Combine(q, t.n + ".png")), -1).Sum(x => GameText.ParseItems(x)); Ok(it == t.certo, t.n + ": contou " + it + " item(ns) no chat (na tela " + t.certo + ")"); }
            foreach (var t in new[] { new { l = "Vooê reoeoe o saqJe: (Carne", n = 1 }, new { l = "Você recebe o saque: [Garra]x3.", n = 3 }, new { l = "Você recebe saque: [Garra].", n = 1 }, new { l = "Você cria: [Estilhaço de Alma].", n = 0 }, new { l = "Espretareia Escorpídeo morre, você ganha 224 de experiência.", n = 0 } })
                Ok(GameText.ParseItems(t.l) == t.n, "\"" + t.l + "\" = " + GameText.ParseItems(t.l) + " item(ns) (certo " + t.n + ")");
            foreach (var t in new[] { new { l = "Você saqueta 1 de Prata, 33 de Cobre.", n = 133L }, new { l = "Vocé saquea 2 de Pçata. 8 de Cobte", n = 208L }, new { l = "Você saqueia 4 de Prata, 12 de Cure.", n = 412L }, new { l = "Você saqueia 1 de Ouro, 2 de Prata.", n = 10200L }, new { l = "Você recebe o saque: [Carta de Prata]", n = 0L } })
                Ok(GameText.ParseMoney(t.l) == t.n, "\"" + t.l + "\" = " + GameText.ParseMoney(t.l) + " de cobre (certo " + t.n + ")");

            // o LootNow de verdade olhando o chat: E = EXP, S = saque, C = "Você cria: [Estilhaço de Alma]", D = dinheiro
            var E = new[] { LinhaChat(ar, 989), LinhaChat(ar, 1013) }; var S = new[] { LinhaChat(ar, 1001), LinhaChat(ar, 1025), LinhaChat(ar, 1037) }; var C = LinhaChat(pu, 965); var D = LinhaChat(ar, 1025, true);
            List<string> log; var b = BotParado(out log); var mLoot = typeof(Bot).GetMethod("LootNow", BF); var px = new int[1920 * 1080]; for (int y = 0; y < 1080; y++) for (int x = 0; x < 1920; x++) px[y * 1920 + x] = ar.Get(x, y);
            var g = new Random(5); var linhas = new List<NoChat>(); Frame fundo = ar; double brilho = 1, agora = 0; var de = new Point(100, 300);
            Action anda = () => { de = new Point(Math.Max(5, Math.Min(280, de.X + g.Next(-25, 26))), Math.Max(120, Math.Min(450, de.Y + g.Next(-25, 26)))); };   // o fundo atrás do chat transparente anda com a câmera
            Func<Frame> foto = () => { anda(); return TelaChat(px, fundo, de, brilho, linhas, agora); };
            Func<int, int> olha = vezes => { int sim = 0; for (int i = 0; i < vezes; i++) { agora += 0.3; var f = foto(); Palco.Fonte = () => f; Por(b, "deadSince", DateTime.MaxValue); if ((bool)mLoot.Invoke(b, null)) sim++; } return sim; };
            var neve = ChaoDe(Color.FromArgb(226, 232, 240), Color.FromArgb(196, 206, 222));   // 4.69 (Regra 86): chão claro atrás do chat transparente
            foreach (var cena in new[] { new { onde = "areia", f = ar, br = 1.0 }, new { onde = "areia à noite", f = ar, br = 0.65 }, new { onde = "mato", f = mato, br = 1.0 }, new { onde = "neve", f = neve, br = 1.0 }, new { onde = "neve na sombra", f = neve, br = 0.75 } })
            {
                fundo = cena.f; brilho = cena.br; agora = 1000; linhas = new List<NoChat> { new NoChat { P = E[0], T = 885 }, new NoChat { P = D, T = 886 }, new NoChat { P = E[1], T = 940 }, new NoChat { P = S[0], T = 943 } };
                Por(b, "lootChatBase", GameText.ChatInk(foto())); int n = olha(12); Ok(n == 0, cena.onde + ": nada entrou no chat e ele disse " + n + " vez(es) que pegou o loot");
                linhas.Add(new NoChat { P = E[0], T = agora }); n = olha(3); Ok(n == 0, cena.onde + ": entrou só a EXP e ele disse que pegou o loot");
                linhas.Add(new NoChat { P = C, T = agora }); n = olha(3); Ok(n == 0, cena.onde + ": \"Você cria: [Estilhaço de Alma]\" contou como loot");
                agora = 1009.5; n = olha(8); Ok(n == 0, cena.onde + ": uma linha velha sumiu e ele disse que pegou o loot");
                linhas.Add(new NoChat { P = S[1], T = agora }); n = olha(1); Ok(n == 1, cena.onde + ": entrou a linha do saque e ele não viu"); n = olha(3); Ok(n == 0, cena.onde + ": contou o mesmo saque de novo");
                linhas.Add(new NoChat { P = D, T = agora }); n = olha(1); Ok(n == 1, cena.onde + ": entrou o dinheiro e ele não viu");
                var li = GameText.ReadChatLines(foto(), -1); n = li.Count(z => GameText.ParseItems(z) > 0); Ok(n >= 1, cena.onde + ": a linha \"Você recebe o saque\" está no chat e o texto lido foi [" + string.Join(" / ", li.ToArray()) + "]");
            }
            // 40 mortes seguidas, com as linhas entrando e sumindo nas horas da caçada: nenhum loot falso e nenhum perdido
            int falso = 0, perdeu = 0, comLoot = 0; fundo = ar; brilho = 0.8; linhas.Clear(); agora = 0;
            for (int k = 0; k < 40; k++)
            {
                agora += 25 + g.NextDouble() * 60; double morte = agora, quando = morte + 2 + g.NextDouble() * 6; bool tem = g.Next(100) < 70, viu = false;
                linhas.RemoveAll(l => l.T < morte - 130); double e = morte + g.NextDouble() * 1.8; linhas.Add(new NoChat { P = E[g.Next(2)], T = e }); if (g.Next(3) == 0) linhas.Add(new NoChat { P = C, T = e + 0.1 });
                if (tem) { comLoot++; for (int i = g.Next(3); i >= 0; i--) linhas.Add(new NoChat { P = S[g.Next(3)], T = quando }); }
                Por(b, "lootChatBase", GameText.ChatInk(foto()));
                while (agora < morte + 10 && !viu) { if (g.Next(5) == 0) agora += 1.3; if (olha(1) > 0) { viu = true; if (!tem || agora < quando) falso++; } }
                if (tem && !viu) perdeu++;
            }
            Ok(falso == 0 && perdeu == 0, "40 mortes no deserto (" + comLoot + " com loot): " + falso + " loot(s) falso(s) e " + perdeu + " perdido(s)");
            // 4.64 (Regra 69): o número roxo cortado ("19" no lugar de 190) só vale se vier duas vezes seguidas; o normal vale na hora
            var mFx = typeof(Bot).GetMethod("FloatXp", BF); var roxo = Abrir(Path.Combine(q, "corpo_1.png")); var ganhos = (List<int>)Campo(b, "recentGains");
            if (mFx == null) Ok(false, "EXP: o número roxo cortado não é conferido");
            else
            {
                Func<int> le = () => (int)mFx.Invoke(b, new object[] { roxo }); ganhos.Clear(); ganhos.AddRange(new[] { 170, 185, 201 }); int um = le(); Ok(um == 170, "EXP: 170 normal deu " + um + " na primeira olhada");
                ganhos.Clear(); ganhos.AddRange(new[] { 400, 420, 410 }); um = le(); int dois = le(); Ok(um == 0 && dois == 170, "EXP: número muito menor que o de costume deu " + um + " e depois " + dois + " (certo 0 e 170)");
                ganhos.Clear(); ganhos.AddRange(new[] { 50, 55, 60 }); um = le(); dois = le(); Ok(um == 0 && dois == 170, "EXP: número muito maior que o de costume deu " + um + " e depois " + dois + " (certo 0 e 170)");
                ganhos.Clear(); um = le(); Ok(um == 170, "EXP: a primeira leitura da caçada deu " + um + " (certo 170)");
                ganhos.Clear(); ganhos.AddRange(new[] { 183, 161, 205 }); um = le(); dois = le(); Ok(um == 0 && dois == 170, "EXP: número que nenhum dos últimos mobs deu saiu " + um + " e depois " + dois + " (certo 0 e 170)");
                ganhos.Clear(); ganhos.Add(400); um = le(); dois = le(); Ok(um == 0 && dois == 170, "EXP: na segunda morte da caçada deu " + um + " e depois " + dois + " (certo 0 e 170)");
                // 4.66 (Regra 74): 22/12 02:23:36, "+2050 EXP" (eram 205) — o número errado veio duas vezes; a linha do chat desempata
                var comChat = Abrir(Path.Combine(q, "noite_chat.png"));   // foto da tela dele: a última linha do chat diz 183
                using (var bm = comChat.Crop(0, 0, comChat.W, comChat.H))
                {
                    using (var gr = Graphics.FromImage(bm)) using (var chao = new SolidBrush(Color.FromArgb(150, 112, 83))) using (var tinta = new SolidBrush(Color.FromArgb(150, 0, 126))) using (var fo = new Font("Times New Roman", 44, FontStyle.Bold, GraphicsUnit.Pixel))
                    { gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; gr.FillRectangle(chao, 700, 280, 520, 320); gr.DrawString("EXP: 1830", fo, tinta, 850, 400); }
                    var normal = roxo; roxo = Frame.FromBitmap(bm, 0, 0); ganhos.Clear(); ganhos.AddRange(new[] { 170, 185, 201 }); um = le(); dois = le(); roxo = normal;
                    Ok(um == 0 && dois == 183, "EXP: 1830 no roxo e 183 no chat deu " + um + " e depois " + dois + " (certo 0 e 183)");
                }
            }
            // 4.71 (Regra 89): 22/12 03:47:59, "+3 EXP" (eram uns 180) — a linha do chat lida cortada; longe do de costume, vale a olhada seguinte no chat inteiro
            {
                var mXp = typeof(Bot).GetMethod("ReadXpCore", BF); fundo = ar; brilho = 1; linhas = new List<NoChat> { new NoChat { P = E[0], T = 4930 }, new NoChat { P = E[1], T = 4950 } };
                Func<Frame> quieta = () => TelaChat(px, fundo, new Point(100, 300), brilho, linhas, agora);   // fundo parado: a mesma linha é lida sempre igual
                Func<List<int[]>, int[]> valor = p =>   // o que o bot lê quando a linha entra: na parte nova do chat e no chat inteiro
                {
                    agora = 5000; var antes = GameText.ChatInk(quieta()); var l = new NoChat { P = p, T = agora }; linhas.Add(l); var f = quieta(); var depois = GameText.ChatInk(f); double c; int s = GameText.ChatScroll(antes, depois, out c); var tudo = GameText.ReadXpLines(f); linhas.Remove(l);
                    return new[] { s > 0 ? GameText.ReadXpLines(f, depois.Length - s - 4).Sum(z => GameText.ParseXp(z)) : 0, tudo.Count > 0 ? GameText.ParseXp(tudo[tudo.Count - 1]) : 0 };
                };
                int inteiro = valor(E[0])[0], curto = 0; List<int[]> cortada = null;   // apaga um pedaço do número até a leitura virar outro, bem menor
                for (int x = 0; x < ChW && cortada == null; x += 3) for (int w = 6; w <= 14; w += 4) { var p = E[0].Where(z => z[0] < x || z[0] >= x + w).ToList(); var v = valor(p); if (v[0] > 0 && v[0] == v[1] && v[0] < inteiro * 0.45) { cortada = p; curto = v[0]; break; } }
                Ok(inteiro > 50 && cortada != null, "EXP no chat: não consegui montar a linha cortada (inteira " + inteiro + ")");
                if (cortada != null) foreach (var t in new[] { new { n = "só a 1ª olhada veio cortada", depois = E[0], costume = inteiro, certo = inteiro }, new { n = "mob que dá pouco mesmo", depois = cortada, costume = inteiro, certo = curto }, new { n = "1º mob da caçada", depois = cortada, costume = 0, certo = curto },
                    new { n = "a 1ª olhada veio com um número errado que podia ser", depois = E[0], costume = curto * 3 / 2, certo = inteiro } })
                {
                    ganhos.Clear(); if (t.costume > 0) ganhos.AddRange(new[] { t.costume - 10, t.costume, t.costume, t.costume + 10 }); if (t.costume > 0 && t.certo == inteiro) ganhos.Add(inteiro); int vez = 0; long antes = b.Xp; agora = 5000;
                    Por(b, "chatBase", GameText.ChatInk(quieta())); var entrou = new NoChat { P = cortada, T = 5000.1 }; linhas.Add(entrou);
                    Func<Frame> tira = () => { agora += 0.3; if (vez++ == 1) entrou.P = t.depois; return quieta(); }; Action<int> espera = ms => agora += ms / 1000.0;
                    mXp.Invoke(b, new object[] { tira, espera, 3.0, false }); linhas.Remove(entrou); Ok(b.Xp - antes == t.certo, "EXP no chat, " + t.n + ": contou " + (b.Xp - antes) + " (certo " + t.certo + "; a linha cortada diz " + curto + ")");
                }
                if (cortada != null)   // simulador, 22/12: o chat ilegível nas duas olhadas e o "EXP: 188" roxo certo na mesma tela — contava +10
                {
                    ganhos.Clear(); ganhos.AddRange(new[] { 161, 183, 205 }); long antes = b.Xp; agora = 5000; Por(b, "chatBase", GameText.ChatInk(quieta())); if (b.GetType().GetField("xpDoubt", BF) != null) Por(b, "xpDoubt", 0);
                    var entrou = new NoChat { P = cortada, T = 5000.1 }; linhas.Add(entrou); var tela170 = Abrir(Path.Combine(q, "corpo_1.png"));
                    Func<Frame> tira = () => { agora += 0.3; var fr = quieta(); for (int y = 280; y < 600; y++) for (int x = 700; x < 1220; x++) px[y * 1920 + x] = tela170.Get(x, y); return fr; };
                    mXp.Invoke(b, new object[] { tira, (Action<int>)(ms => agora += ms / 1000.0), 3.0, false }); linhas.Remove(entrou);
                    Ok(b.Xp - antes == 170, "EXP com o chat cortado (" + curto + ") e 170 no roxo: contou " + (b.Xp - antes));
                    // a linha nova some na 2ª olhada e a do mob anterior dá um número conhecido: vale o 170 do roxo, não a linha velha
                    int velha = valor(E[1])[0]; linhas.Clear(); linhas.Add(new NoChat { P = E[0], T = 4930 }); linhas.Add(new NoChat { P = E[1], T = 4950 }); agora = 5000;
                    ganhos.Clear(); ganhos.AddRange(new[] { velha, velha, 205 }); antes = b.Xp; Por(b, "chatBase", GameText.ChatInk(quieta())); if (b.GetType().GetField("xpDoubt", BF) != null) Por(b, "xpDoubt", 0); int olhada = 0; entrou = new NoChat { P = cortada, T = 5000.1 }; linhas.Add(entrou);
                    mXp.Invoke(b, new object[] { (Func<Frame>)(() => { if (olhada++ == 1) entrou.P = E[1].Where(z => z[0] < 20).ToList(); return tira(); }), (Action<int>)(ms => agora += ms / 1000.0), 3.0, false }); linhas.Remove(entrou);
                    Ok(velha > 50 && b.Xp - antes == 170, "EXP com a linha nova ilegível, a do mob anterior em " + velha + " e 170 no roxo: contou " + (b.Xp - antes));
                    for (int y = 280; y < 600; y++) for (int x = 700; x < 1220; x++) px[y * 1920 + x] = 0;
                    // mob de nível novo (número que ainda não saiu), com o 170 do mob anterior ainda "em dúvida": vale o do chat
                    ganhos.Clear(); ganhos.AddRange(new[] { 161, 170, 205 }); antes = b.Xp; agora = 5000; Por(b, "chatBase", GameText.ChatInk(quieta())); if (b.GetType().GetField("xpDoubt", BF) != null) Por(b, "xpDoubt", 170);
                    entrou = new NoChat { P = E[0], T = 5000.1 }; linhas.Add(entrou); mXp.Invoke(b, new object[] { (Func<Frame>)(() => { agora += 0.3; return quieta(); }), (Action<int>)(ms => agora += ms / 1000.0), 3.0, false }); linhas.Remove(entrou);
                    Ok(b.Xp - antes == inteiro, "EXP de um nível novo com a dúvida do mob anterior: contou " + (b.Xp - antes) + " (certo " + inteiro + ")");
                }
            }
            foreach (var t in new[] { new { s = "EXP: 170", n = 170 }, new { s = "EXP: 19()", n = 190 }, new { s = "EXP: 205.0", n = 205 }, new { s = "EXP: 1.050", n = 1050 }, new { s = "EXP: 1050", n = 1050 }, new { s = ": 75", n = 0 }, new { s = "XP99", n = 99 } })
            { var mRoxo = typeof(GameText).GetMethod("ParseFloatXp", BF); int v = mRoxo == null ? -1 : (int)mRoxo.Invoke(null, new object[] { t.s }); Ok(v == t.n, "EXP: \"" + t.s + "\" no roxo virou " + v); }
            foreach (var t in new[] { new { s = "Hiena Patapústula morre, você ganha 141 de experiência.", n = 141 }, new { s = "Urso morre, você ganha 9 9 de experiência.", n = 99 }, new { s = "Urso morre, você ganha 1.205 de experiência.", n = 1205 }, new { s = "Urso morre, você ganha 456 de experiência. (+228 bônus de Experiência de Descanso)", n = 456 }, new { s = "Você recebe o saque: [Linho Mágico]x2", n = 0 }, new { s = "Observador Silicouro morre, você ganha 216 de ekperiênch.", n = 216 }, new { s = "Sua pericia em Defesa subiu para 254.", n = 0 } })
            { int v = GameText.ParseXp(t.s); Ok(v == t.n, "EXP: \"" + t.s + "\" virou " + v); }
            // 4.72 (Regra 94): a linha nova sozinha numa tira fina virava "341" (era 141), sumia, ou vinha com uma letra trocada e era jogada fora; atordoado, o número roxo
            // está tapado e só existe esta leitura (de 21 a 22/12, 14 dos 16 EXP que faltaram)
            foreach (var t in new[] { new { n = "exp_tonto", linhas = 1, certo = "161" }, new { n = "exp_tonto_sim", linhas = 1, certo = "216" }, new { n = "exp_141", linhas = 1, certo = "141" }, new { n = "exp_228", linhas = 3, certo = "228" } })
            {
                var f = Abrir(Path.Combine(q, t.n + ".png")); string v = string.Join(" ", GameText.ReadXpLines(f, GameText.ChatInk(f).Length - 12 * t.linhas - 4).Select(z => GameText.ParseXp(z).ToString()).ToArray());
                Ok(v == t.certo, "EXP nas " + t.linhas + " últimas linhas do chat de " + t.n + ": \"" + v + "\" (certo " + t.certo + ")");
            }
            Palco.Fonte = null;
        }

        // ---------- Telegram: um servidor de mentira neste PC no lugar do api.telegram.org (nada sai para a internet) ----------
        sealed class CorreioFalso
        {
            public readonly List<string> Pedidos = new List<string>(); public readonly Queue<string> Fila = new Queue<string>(); public int VideoMs; public DateTime VideoFim = DateTime.MaxValue;
            readonly System.Net.Sockets.TcpListener srv = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); volatile bool vivo = true;
            public CorreioFalso()
            {
                srv.Start(); System.Net.WebRequest.DefaultWebProxy = null; TgApi.Base = "http://127.0.0.1:" + ((System.Net.IPEndPoint)srv.LocalEndpoint).Port;
                new Thread(() => { while (vivo) try { var c = srv.AcceptTcpClient(); new Thread(() => Atende(c)) { IsBackground = true }.Start(); } catch { } }) { IsBackground = true }.Start();
            }
            public void Fecha() { vivo = false; srv.Stop(); }
            public static Config Conta() { var cfg = Config.Load(); Por(cfg, "noSave", true); cfg.TgToken = Secret.Protect("123456:" + new string('A', 35)); cfg.TgChat = 42; cfg.TgOn = true; cfg.TgRemote = true; return cfg; }
            public static bool Espera(Func<bool> f, int ms) { var fim = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < fim) { if (f()) return true; Thread.Sleep(20); } return f(); }
            void Atende(System.Net.Sockets.TcpClient c)
            {
                try
                {
                    using (c) using (var s = c.GetStream())
                    {
                        var cab = new List<byte>(); int b;
                        while ((b = s.ReadByte()) >= 0) { cab.Add((byte)b); int n = cab.Count; if (n > 3 && cab[n - 1] == 10 && cab[n - 3] == 10) break; }
                        string h = Encoding.ASCII.GetString(cab.ToArray()); var ml = System.Text.RegularExpressions.Regex.Match(h, @"Content-Length: (\d+)"); int falta = ml.Success ? int.Parse(ml.Groups[1].Value) : 0;
                        var corpo = new byte[falta]; for (int lido = 0; lido < falta; ) { int k = s.Read(corpo, lido, falta - lido); if (k <= 0) return; lido += k; }
                        string metodo = System.Text.RegularExpressions.Regex.Match(h, @"/bot[^/]+/(\w+)").Groups[1].Value, res = "true", dados = Uri.UnescapeDataString(Encoding.UTF8.GetString(corpo, 0, Math.Min(falta, 3000)));
                        if (metodo == "getUpdates")
                        {
                            string um = null;
                            for (int i = 0; i < 100 && um == null && vivo; i++) { lock (Fila) if (Fila.Count > 0) um = Fila.Dequeue(); if (um == null) { if (dados.Contains("timeout=0")) break; Thread.Sleep(20); } }
                            res = um == null ? "[]" : "[" + um + "]";
                        }
                        else
                        {
                            lock (Pedidos) Pedidos.Add(metodo + " " + dados);
                            if (metodo == "sendVideo") { Thread.Sleep(VideoMs); VideoFim = DateTime.Now; }
                        }
                        var r = Encoding.UTF8.GetBytes("{\"ok\":true,\"result\":" + res + "}"); var t = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + r.Length + "\r\nConnection: close\r\n\r\n");
                        s.Write(t, 0, t.Length); s.Write(r, 0, r.Length);
                    }
                }
                catch { }
            }
        }
        static void Telegram()
        {
            var tg = new CorreioFalso(); var pedidos = tg.Pedidos; var fila = tg.Fila; int vez = 0;
            Func<long, string, string, string> msg = (chat, tipo, texto) => "{\"update_id\":" + (++vez) + ",\"message\":{\"chat\":{\"id\":" + chat + ",\"type\":\"" + tipo + "\"},\"text\":\"" + texto + "\"}}";

            string mp4 = Path.Combine(saida, "telegram.mp4"); File.WriteAllBytes(mp4, new byte[200000]);   // nome só daqui: o modo "camera" roda ao mesmo tempo e grava o morte.mp4
            var cfg = CorreioFalso.Conta();
            var feitos = new List<string>(); var log = new List<string>();
            var link = new TelegramLink(cfg, c => { lock (feitos) feitos.Add(c); return c == "video" ? new TgReply { Text = "vídeo", Video = mp4 } : new TgReply { Text = "ok " + c }; }, (m, k) => { lock (log) log.Add(m); });
            Func<Func<bool>, int, bool> espera = CorreioFalso.Espera;
            Func<string, bool> fez = c => { lock (feitos) return feitos.Contains(c); }; Func<string, bool> pediu = p => { lock (pedidos) return pedidos.Any(x => x.Contains(p)); };

            lock (fila) fila.Enqueue(msg(42, "private", "parar"));   // de quando o app estava fechado
            link.Start(); espera(() => { lock (fila) return fila.Count == 0; }, 5000); Thread.Sleep(400);
            Ok(feitos.Count == 0, "Telegram: obedeceu um comando de quando o app estava fechado");
            lock (fila) { fila.Enqueue(msg(43, "private", "parar")); fila.Enqueue(msg(42, "group", "parar")); fila.Enqueue(msg(42, "private", "status")); }
            Ok(espera(() => pediu("ok status"), 5000), "Telegram: o status não foi respondido [" + string.Join(" | ", log.ToArray()) + "]");
            Ok(!fez("parar") && !pediu("chat_id=43"), "Telegram: aceitou (ou respondeu) comando de outra pessoa ou de um grupo");
            // 4.63 (Regra 64): com o vídeo subindo, o "pausar" é atendido na hora; e o app que fecha espera a resposta que ainda está saindo
            tg.VideoMs = 2500; lock (fila) { fila.Enqueue(msg(42, "private", "video")); fila.Enqueue(msg(42, "private", "pausar")); }
            Ok(espera(() => pediu("ok pausar"), 6000) && tg.VideoFim == DateTime.MaxValue, "Telegram: o \"pausar\" esperou o vídeo terminar de subir");
            link.Stop(); Ok(tg.VideoFim != DateTime.MaxValue, "Telegram: o app fechou com uma resposta ainda saindo");
            tg.Fecha();
        }

        // ---------- 4.80 (Regra 117): o WoW sai da frente no meio da caçada → aviso no celular, um por ausência ----------
        static void Frente()
        {
            var fora = typeof(Bot).GetField("awayAfter", BF); if (fora == null) { Ok(true, ""); return; }   // a versão publicada ainda não tem
            fora.SetValue(null, 1.0); typeof(Bot).GetField("backAfter", BF).SetValue(null, 0.6);              // no jogo, 20 s e 10 s
            var porta = typeof(Bot).GetMethod("Gate", BF); Frame tela = ComFarol(Eu(0.95, 0.90), 50, 50); Palco.Fonte = () => new Frame(tela.W, tela.H, tela.Px, 0, 0);
            Action<bool, double> passa = (frente, seg) => { Palco.NaFrente = frente; Thread.Sleep((int)(seg * 1000)); };
            // o bot de verdade passando pela porta como na caçada (cada espera, tecla e imagem passa por ela)
            Func<bool, Action<Bot>, List<string>> cena = (comeca, passos) =>
            {
                List<string> log; var b = BotParado(out log); var avisos = new List<string>(); b.OnAlert += a => { lock (avisos) avisos.Add(a); }; Palco.NaFrente = comeca;
                var fio = new Thread(() => { try { while (true) { porta.Invoke(b, null); Thread.Sleep(20); } } catch { } }) { IsBackground = true }; fio.Start(); Thread.Sleep(150);
                passos(b); b.Stop(); fio.Join(3000); Palco.NaFrente = true; Thread.Sleep(60); lock (avisos) return avisos.ToList();
            };
            Func<List<string>, string> quais = l => l.Count == 0 ? "nenhum" : string.Join(", ", l.Select(a => a.StartsWith("Frente: O WoW saiu da frente às ") ? "saiu" : a.StartsWith("Frente: O WoW voltou para a frente\n") ? "voltou" : a).ToArray());
            List<string> doisAvisos = null;
            foreach (var c in new[] {
                new { nome = "saiu por 0,6 s", certo = "nenhum", comeca = true, passos = (Action<Bot>)(b => { passa(false, 0.6); passa(true, 1.3); }) },
                new { nome = "saiu e voltou", certo = "saiu, voltou", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); passa(true, 1.5); }) },
                new { nome = "voltou por 0,3 s e saiu de novo", certo = "saiu, voltou", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); passa(true, 0.3); passa(false, 1.7); passa(true, 1.5); }) },
                new { nome = "saiu duas vezes", certo = "saiu, voltou, saiu, voltou", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); passa(true, 1.5); passa(false, 1.7); passa(true, 1.5); }) },
                new { nome = "pausado depois do aviso", certo = "saiu", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); b.Pause(); passa(true, 0.3); b.Resume(); passa(true, 1.3); }) },
                new { nome = "pausado antes de sair", certo = "nenhum", comeca = true, passos = (Action<Bot>)(b => { b.Pause(); passa(false, 1.7); passa(true, 0.3); b.Resume(); passa(true, 1.3); }) },
                new { nome = "Iniciar e só depois clicar no WoW", certo = "nenhum", comeca = false, passos = (Action<Bot>)(b => { passa(false, 1.7); passa(true, 1.3); }) },
                new { nome = "voltou sem a tela do jogo (morto ou servidor caído)", certo = "saiu", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); Por(b, "deadSince", DateTime.Now); passa(true, 1.3); }) },
                new { nome = "parado lá fora", certo = "saiu", comeca = true, passos = (Action<Bot>)(b => { passa(false, 1.7); }) } })
            {
                var l = cena(c.comeca, c.passos); Ok(quais(l) == c.certo, "WoW fora da frente, " + c.nome + ": avisos " + quais(l) + " (certo: " + c.certo + ")");
                if (c.nome.StartsWith("voltou por")) { var m = System.Text.RegularExpressions.Regex.Match(l.LastOrDefault() ?? "", @"Ficou (\d+) s fora"); int s = m.Success ? int.Parse(m.Groups[1].Value) : -1; Ok(s >= 3 && s <= 5, "WoW fora da frente: a ausência de uns 4 s saiu como " + s); if (l.Count == 2) doisAvisos = l; }
            }
            var nome = typeof(Bot).GetMethod("InFront", BF); foreach (var n in new[] { "Idle", "LockApp", "EaseOfAccessDialog", "?" }) { string s = (string)nome.Invoke(null, new object[] { n }); Ok(s.Length > 12 && !s.Contains(n), "WoW fora da frente: a janela " + n + " aparece como " + s); }
            Ok((string)nome.Invoke(null, new object[] { "claude" }) == "claude", "WoW fora da frente: o nome do programa não aparece");

            // do bot até o celular: a saída vai só com texto (a tela dele está com outra janela), a volta vai com a foto do jogo
            if (doisAvisos == null) { Ok(false, "WoW fora da frente: sem os dois avisos para mandar"); return; }
            var correio = new CorreioFalso(); var cfg = CorreioFalso.Conta(); cfg.AutoUpdate = false; var janela = new MainForm(cfg); var avisa = (Action<string>)Campo(Campo(janela, "bot"), "OnAlert");
            Func<string, string, bool> chegou = (como, texto) => { lock (correio.Pedidos) return correio.Pedidos.Any(p => p.StartsWith(como) && p.Contains(texto)); };
            Func<string> tudo = () => { lock (correio.Pedidos) return string.Join(" | ", correio.Pedidos.Select(p => p.Substring(0, Math.Min(260, p.Length)).Replace("\n", "\\n")).ToArray()); };
            Palco.NaFrente = false; avisa(doisAvisos[0]); bool texto1 = CorreioFalso.Espera(() => chegou("sendMessage", "o personagem fica sem defesa"), 6000);
            Ok(texto1 && chegou("sendMessage", "<b>O WoW saiu da frente às ") && chegou("sendMessage", "Na frente: ") && !chegou("sendPhoto", ""), "WoW fora da frente: o aviso da saída chegou assim: " + tudo());
            Palco.NaFrente = true; avisa(doisAvisos[1]); bool foto = CorreioFalso.Espera(() => chegou("sendPhoto", "voltou para a frente"), 6000);
            Ok(foto && chegou("sendPhoto", "A caçada continua."), "WoW fora da frente: o aviso da volta chegou assim: " + tudo());
            File.WriteAllText(Path.Combine(saida, "avisos_frente.txt"), string.Join("\r\n---\r\n", doisAvisos.ToArray()));
            correio.Fecha(); Palco.Fonte = null;
        }

        // ---------- descanso: Conversão de Vida, pausa e a leitura de texto por dois fios ----------
        static Frame Eu(double vida, double mana, Frame fundo = null)   // as minhas barras repintadas num quadro parado, sem mob (ou em outro quadro)
        {
            using (var bm = fundo != null ? fundo.Crop(0, 0, fundo.W, fundo.H) : new Bitmap(Path.Combine(dados, "quadros", "sem_mob_parado.png"))) using (var g = Graphics.FromImage(bm))
            {
                var f = Frame.FromBitmap(bm, 0, 0); int x0 = f.X(Ref.PlayerBarLeft, Anchor.Center), x1 = f.X(Ref.PlayerBarRight, Anchor.Center), h = f.L(6);
                Action<int, Color, double> barra = (y, cor, v) =>
                {
                    using (var br = new SolidBrush(Color.FromArgb(26, 20, 18))) g.FillRectangle(br, x0 - 3, y - h, x1 - x0 + 7, 2 * h + 1);
                    using (var br = new SolidBrush(cor)) g.FillRectangle(br, x0, y - h, (int)Math.Round((x1 - x0 + 1) * v), 2 * h + 1);
                };
                barra(f.Y(Ref.PlayerBarY), Color.FromArgb(30, 150, 20), vida); barra(f.Y(Ref.PlayerManaY), Color.FromArgb(20, 60, 200), mana);
                return Frame.FromBitmap(bm, 0, 0);
            }
        }
        static Frame ComFarol(Frame f, double mx, double my)   // os quadradinhos do addon no canto: é por eles que o bot sabe que a interface do WoW está na tela
        {
            var px = (int[])f.Px.Clone(); Func<int, int, int> cor = (hi, lo) => unchecked((int)0xFF000000) | hi << 16 | lo << 8 | (hi * 7 + lo * 13 + 101) % 256; Func<double, int> n16 = v => { int n = (int)Math.Floor(v * 65535 + 0.5); return cor(n / 256, n % 256); };
            int[] c = { unchecked((int)0xFFFF00FF), n16(mx / 100), n16(my / 100), n16(0.3), cor(0, 0), unchecked((int)0xFF00FFFF), cor(0, 23), cor(200, 10), cor(0, 0), cor(20, 30), cor(0, 0), cor(2, 9), cor(96, 40), cor(165, 9), cor(90, 246) };
            for (int i = 0; i < 15; i++) for (int y = 0; y < 6; y++) for (int x = 0; x < 6; x++) px[y * f.W + i * 6 + x] = c[i];
            return new Frame(f.W, f.H, px, 0, 0);
        }
        static void Descanso()
        {
            List<string> log = null; Bot b = null;
            var antes = Eu(0.95, 0.60); var depois = Eu(0.80, 0.75); var soMana = Eu(0.95, 0.75);
            Ok(Math.Abs(Vision.PlayerHp(antes) - 0.95) < 0.03 && Math.Abs(Vision.PlayerMana(antes) - 0.60) < 0.03 && Math.Abs(Vision.PlayerHp(depois) - 0.80) < 0.03, "descanso: os quadros do teste não servem (" + Txt(Vision.PlayerHp(antes)) + ", " + Txt(Vision.PlayerMana(antes)) + ")");

            // 4.68 (Regra 80): a parte vazia da barra de mana é meio transparente; de noite uma faixa clara da areia atrás dela quase passa por azul escuro e não pode
            // virar mana (35% virou 89% e o descanso acabou). A sombra azul de verdade, embaixo das letras do número, continua valendo
            Func<double, double, double, Color, double> manaCom = (mana, de, ate, cor) =>
            {
                var o = Eu(0.90, mana); var px = (int[])o.Px.Clone(); int x0 = o.X(Ref.PlayerBarLeft, Anchor.Center), w = o.X(Ref.PlayerBarRight, Anchor.Center) - x0 + 1, y = o.Y(Ref.PlayerManaY);
                for (int x = x0 + (int)(w * de); x < x0 + (int)(w * ate); x++) for (int yy = y + 1; yy <= y + 4; yy++) px[yy * o.W + x] = Cor(cor.R, cor.G, cor.B);
                return Vision.PlayerMana(new Frame(o.W, o.H, px, 0, 0));
            };
            double ma = manaCom(0.35, 0.85, 0.89, Color.FromArgb(38, 43, 58)); Ok(Math.Abs(ma - 0.35) < 0.03, "mana 35% com a areia da noite aparecendo no fim da barra vazia: leu " + Txt(ma));
            ma = manaCom(0.60, 0.60, 0.72, Color.FromArgb(3, 34, 76)); Ok(Math.Abs(ma - 0.72) < 0.03, "mana 72% com o fim do azul na sombra das letras: leu " + Txt(ma));

            // 4.68 (Regra 81): 2 min descansando sem mob por perto não é "barras dos mobs desligadas" (apertar V aí as desliga), nem logo depois do descanso;
            // caçando 2 min sem ver barra nenhuma, com nome vermelho na tela, continua avisando
            Frame nomes; using (var bm = antes.Crop(0, 0, antes.W, antes.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(255, 30, 30))) using (var fo = new Font("Arial", 22, FontStyle.Bold, GraphicsUnit.Pixel))
            { g.DrawString("Escorpid da Areia", fo, br, 500, 300); nomes = Frame.FromBitmap(bm, 0, 0); }
            var mPlacas = typeof(Bot).GetMethod("CheckPlatesOff", BF); Ok(Vision.RedNamePixels(nomes, Rectangle.Empty) > 40 && Vision.FindNameplates(nomes).Count == 0, "barras desligadas: o quadro do teste não serve");
            foreach (bool descansa in new[] { true, false })
            {
                b = BotParado(out log); Por(b, "resting", descansa); Vision.LastPlateTick = unchecked(Environment.TickCount - 130000);
                mPlacas.Invoke(b, new object[] { nomes }); Por(b, "resting", false); Por(b, "nextVCheck", DateTime.MinValue); mPlacas.Invoke(b, new object[] { nomes });
                Ok(log.Any(x => x.StartsWith("Faz 2 min")) != descansa, descansa ? "2 min descansando sem mob por perto: mandou apertar V" : "2 min caçando sem ver barra nenhuma: não avisou das barras desligadas");
            }

            // 4.58 (Regra 51): a Conversão de Vida com o efeito atrasado vale; sem efeito nenhum, ou com a vida lida que nunca cai, continua parando
            var mTap = typeof(Bot).GetMethod("LifeTap", BF);
            Func<Func<double, Frame>, double> conversao = tela =>   // por quantos segundos ele fica sem usar a Conversão
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); var cf = (Config)Campo(b, "cfg"); cf.KeyLifeTap = "5"; cf.LifeTapMaxMana = 80; cf.LifeTapMinHp = 50;
                var ini = DateTime.Now; Palco.Fonte = () => tela((DateTime.Now - ini).TotalSeconds);
                mTap.Invoke(b, new object[] { antes });
                return ((DateTime)Campo(b, "lifeTapNext") - DateTime.Now).TotalSeconds;
            };
            double p = conversao(s => s < 0.9 ? antes : depois);
            Ok(p < 3 && log.Any(x => x.StartsWith("Conversão de Vida: vida")), "Conversão com o efeito 0,9 s depois: ficou " + p.ToString("0", Inv) + " s sem usar (" + log.Last() + ")");
            p = conversao(s => s < 0.2 ? antes : s < 0.7 ? soMana : depois);
            Ok(p < 3 && log.Any(x => x.StartsWith("Conversão de Vida: vida")), "Conversão com a vida caindo 0,5 s depois da mana: ficou " + p.ToString("0", Inv) + " s sem usar (" + log.Last() + ")");
            p = conversao(s => antes); Ok(p > 50 && p < 70, "Conversão que não fez nada: ficou " + p.ToString("0", Inv) + " s sem usar");
            p = conversao(s => s < 0.2 ? antes : soMana); Ok(p > 170, "Conversão com a vida lida errada (a mana subiu e ela não caiu): ficou " + p.ToString("0", Inv) + " s sem usar");

            // 4.58 (Regra 52): o tempo pausado (ou com o WoW atrás de outra janela) não conta como descanso nem como tempo no ponto da rota
            var mWait = typeof(Bot).GetMethod("Wait", BF); Palco.Fonte = () => antes;
            foreach (bool pausa in new[] { true, false })
            {
                b = BotParado(out log); var chegou = DateTime.Now.AddMinutes(-1); Por(b, "resting", true); Por(b, "wpArrivedAt", chegou);
                mWait.Invoke(b, new object[] { 60 });
                Ok((bool)Campo(b, "resting") && (DateTime)Campo(b, "wpArrivedAt") == chegou, "descanso: a conta recomeçou sem ninguém pausar");
                var bb = b; if (pausa) b.Pause(); else Palco.NaFrente = false;
                var fio = new Thread(() => { try { mWait.Invoke(bb, new object[] { 60 }); } catch { } }) { IsBackground = true }; fio.Start(); Thread.Sleep(700);
                if (pausa) b.Resume(); else Palco.NaFrente = true;
                fio.Join(3000); double andou = ((DateTime)Campo(b, "wpArrivedAt") - chegou).TotalSeconds; string q = pausa ? "pausado" : "com o WoW atrás de outra janela";
                Ok(!(bool)Campo(b, "resting"), "descanso: o tempo " + q + " contou como descanso"); Ok(andou > 0.5 && andou < 2, "rota: o tempo " + q + " contou como tempo no ponto (" + Txt(andou) + ")");
            }

            // 4.58 (Regra 53): o WoW seleciona quem me bate um instante antes de a minha vida cair na leitura → bate nele, sem ESC; mob que não briga com a gente é solto
            var mSel = typeof(Bot).GetMethod("FightSelected", BF);
            if (mSel == null) Ok(false, "alvo selecionado sozinho: esta versão solta o mob com ESC antes de ver se está apanhando");
            else
            {
                var mobCheio = Alvo(1.0); var inteiro = Eu(0.97, 0.90, mobCheio); var apanhei = Eu(0.92, 0.90, mobCheio);
                foreach (bool apanha in new[] { true, false })
                {
                    b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); Por(b, "ownActionAt", DateTime.Now.AddMinutes(-5)); lock (Palco.Teclas) Palco.Teclas.Clear();
                    Palco.Fonte = () => inteiro; var mCap = typeof(Bot).GetMethod("Cap", BF); for (int i = 0; i < 4; i++) mCap.Invoke(b, null);
                    var ini = DateTime.Now; bool ap = apanha; Palco.Fonte = () => ap && (DateTime.Now - ini).TotalSeconds > 0.05 ? apanhei : inteiro;
                    var bb = b; bool brigou = false, fim2 = false;
                    var fio = new Thread(() => { try { brigou = (bool)mSel.Invoke(bb, new object[] { inteiro }); fim2 = true; } catch { } }) { IsBackground = true }; fio.Start();
                    if (apanha)
                    {
                        for (int i = 0; i < 60 && !Palco.Apertou("4"); i++) Thread.Sleep(50);
                        Ok(Palco.Apertou("4") && !Palco.Apertou("ESC"), "o WoW selecionou quem me bate: " + (Palco.Apertou("ESC") ? "soltou o mob com ESC" : "não atacou") + " [" + string.Join(" | ", log.ToArray()) + "]");
                    }
                    else { fio.Join(3000); Ok(fim2 && !brigou && Palco.Apertou("ESC") && !Palco.Apertou("4"), "mob selecionado que não briga comigo: era para soltar com ESC [" + string.Join(" | ", log.ToArray()) + "]"); }
                    Por(b, "state", RunState.Stopped); fio.Join(3000);
                }
            }

            // 4.58 (Regra 50): o EXP e o loot são lidos por fios diferentes ao mesmo tempo — nenhuma leitura pode dar erro nem desligar o jeito rápido
            if (WinOcr.Available)
            {
                var q = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); int erros = 0, leituras = 0, vazias = 0; var fim = DateTime.Now.AddSeconds(2); string erro = "";
                var fios = Enumerable.Range(0, 3).Select(k => new Thread(() =>
                {
                    while (DateTime.Now < fim) try { if (GameText.ReadFloatXp(q) != 170) Interlocked.Increment(ref vazias); Interlocked.Increment(ref leituras); } catch (Exception e) { Interlocked.Increment(ref erros); erro = e.Message; }
                }) { IsBackground = true }).ToArray();
                foreach (var x in fios) x.Start(); foreach (var x in fios) x.Join();
                Ok(leituras > 5 && erros == 0 && vazias == 0 && (int)typeof(WinOcr).GetField("fastFails", BF).GetValue(null) == 0, "leitura de texto por 3 fios juntos: " + leituras + " leituras, " + erros + " erros, " + vazias + " erradas " + erro);
            }
            // 4.59 (Regra 55): magia recusada na hora não levanta o personagem — quem estava sentado continua (o X é liga/desliga); em pé, senta
            if (WinOcr.Available)
            {
                Func<Frame, string, bool, Frame> aviso = (f, texto, semPet) =>
                {
                    using (var bm = f.Crop(0, 0, f.W, f.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(255, 30, 30)))
                    using (var fo = new Font("Arial", 19, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                    {
                        if (semPet) g.FillRectangle(Brushes.Black, f.X(Ref.PetBarLeft, Anchor.Center) - 20, f.Y(Ref.PetBarY) - 20, f.L(Ref.PetBarRight - Ref.PetBarLeft) + 40, 40);
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.DrawString(texto, fo, br, f.X(960, Anchor.Center), f.Y(120), sf);
                        return Frame.FromBitmap(bm, 0, 0);
                    }
                };
                var pedraZero = Abrir(Path.Combine(dados, "quadros", "pedra_zero.png")); Vision.LocateBars(pedraZero);
                var jaTem = aviso(pedraZero, "Você não pode carregar mais itens desse tipo.", false); var semAlma = aviso(antes, "Reagente ausente: Fragmento de Alma", true);
                Ok(Vision.ErrorText(jaTem) && Vision.ErrorText(semAlma) && Vision.PetHp(semAlma) <= 0 && GameText.ReadErrorText(semAlma).Contains("Reagente"), "aviso vermelho: os quadros do teste não servem (" + GameText.ReadErrorText(jaTem) + " | " + GameText.ReadErrorText(semAlma) + ")");
                var pedraMana = aviso(pedraZero, "Sem mana suficiente", false); var petMana = aviso(antes, "Sem mana suficiente", true);   // 4.67 (Regra 79)
                foreach (string qual in new[] { "MakeStone", "SummonPet" })
                    foreach (bool semMana in new[] { false, true })
                    foreach (bool sentado in new[] { true, false })
                    {
                        b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.KeyMakeStone = "ALT+6"; cf.KeyStone = "ALT+7"; cf.KeyPet = "ALT+3"; cf.SitRest = true; cf.KeySit = "X";
                        Por(b, "deadSince", DateTime.MaxValue); Por(b, "petReagentWarned", true); var tela = qual == "MakeStone" ? semMana ? pedraMana : jaTem : semMana ? petMana : semAlma; Palco.Fonte = () => tela;
                        Por(b, "sitAt", DateTime.Now.AddSeconds(sentado ? -5 : -20)); Por(b, "standAt", DateTime.Now.AddSeconds(-10));
                        lock (Palco.Teclas) Palco.Teclas.Clear();
                        typeof(Bot).GetMethod(qual, BF).Invoke(b, qual == "MakeStone" ? new object[] { pedraZero } : null);
                        Ok(Palco.Apertou(qual == "MakeStone" ? "6" : "3"), qual + ": não tentou [" + string.Join(" | ", log.ToArray()) + "]");
                        typeof(Bot).GetMethod("SitIfResting", BF).Invoke(b, null);
                        Ok(Palco.Apertou("X") != sentado, qual + " recusado " + (semMana ? "por mana " : "") + "com ele " + (sentado ? "sentado: apertou X de novo (fica em pé)" : "em pé: não sentou") + " [" + string.Join(" | ", log.ToArray()) + "]");
                    }

                // 4.67 (Regra 79): renovar a Armadura sem mana também é recusado na hora; se a mana caiu, ela saiu (só o ícone não foi visto) e ele levantou
                Func<double, Frame> semBuff = mana =>
                {
                    var o = Eu(0.50, mana); var px = (int[])o.Px.Clone();
                    for (int y = o.Y(Ref.BuffY0); y <= o.Y(Ref.BuffY1); y++) for (int x = o.X(Ref.BuffX0, Anchor.Right); x < Math.Min(o.W, o.X(Ref.BuffX1, Anchor.Right)); x++) px[y * o.W + x] = Cor(20, 24, 18);
                    return new Frame(o.W, o.H, px, 0, 0);
                };
                foreach (bool saiu in new[] { false, true })
                {
                    b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.OnlyDefend = true; cf.SitRest = true; cf.KeySit = "X"; cf.RestManaPct = 0; string tecla = (string)Campo(((IList)Campo(b, "buffList"))[0], "Key");   // piso 0: não espera a mana (Regra 104)
                    var tela0 = semBuff(saiu ? 0.60 : 0.10); var tela1 = saiu ? semBuff(0.43) : tela0; Palco.Fonte = () => Palco.Apertou(tecla) ? tela1 : tela0;
                    Por(b, "deadSince", DateTime.MaxValue); Por(b, "sitAt", DateTime.Now.AddSeconds(-5)); Por(b, "standAt", DateTime.Now.AddSeconds(-10));
                    lock (Palco.Teclas) Palco.Teclas.Clear();
                    typeof(Bot).GetMethod("Idle", BF).Invoke(b, new object[] { tela0 });
                    Ok(Palco.Apertou(tecla), "renovar o buff: não apertou a tecla [" + string.Join(" | ", log.ToArray()) + "]");
                    typeof(Bot).GetMethod("SitIfResting", BF).Invoke(b, null);
                    Ok(Palco.Apertou("X") == saiu, "renovar o buff " + (saiu ? "com a mana caindo (saiu, levantou): não sentou de novo" : "sem mana, sentado: apertou X de novo (fica em pé)") + " [" + string.Join(" | ", log.ToArray()) + "]");
                }

                // 4.75 (Regra 104; 22/12 14:43): descansando, a Armadura (27% da mana) espera a mana passar de 60%
                foreach (var t in new[] { new { mana = 0.23, aperta = false }, new { mana = 0.50, aperta = false }, new { mana = 0.66, aperta = true } })
                {
                    b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.OnlyDefend = true; cf.RestManaPct = 80; string tecla = (string)Campo(((IList)Campo(b, "buffList"))[0], "Key");
                    var tela = semBuff(t.mana); Palco.Fonte = () => tela; Por(b, "deadSince", DateTime.MaxValue); lock (Palco.Teclas) Palco.Teclas.Clear();
                    typeof(Bot).GetMethod("Idle", BF).Invoke(b, new object[] { tela });
                    Ok(Palco.Apertou(tecla) == t.aperta, "Armadura com " + Txt(t.mana) + " de mana: " + (t.aperta ? "não renovou" : "gastou a mana no começo do descanso") + " [" + string.Join(" | ", log.ToArray()) + "]");
                }

                // 4.59 (Regra 54): o caminho de reserva do leitor de texto (grava um PNG) com erro devolve lista vazia, não derruba quem está lendo
                var fOff = typeof(WinOcr).GetField("fastOff", BF); object eraOff = fOff.GetValue(null); string tmp = Environment.GetEnvironmentVariable("TMP"), tmp2 = Environment.GetEnvironmentVariable("TEMP");
                try
                {
                    fOff.SetValue(null, true); Ok(GameText.ReadErrorText(semAlma).Contains("Reagente"), "leitor de texto: o caminho de reserva não lê");
                    string nada = Path.Combine(Path.GetTempPath(), "nvs_pasta_que_nao_existe", "x"); Environment.SetEnvironmentVariable("TMP", nada); Environment.SetEnvironmentVariable("TEMP", nada);
                    string leu = null; try { leu = GameText.ReadErrorText(semAlma); } catch (Exception e) { leu = "ERRO " + e.Message; }
                    Ok(leu == "", "leitor de texto: sem poder gravar o PNG deu \"" + leu + "\" em vez de lista vazia");
                }
                finally { fOff.SetValue(null, eraOff); Environment.SetEnvironmentVariable("TMP", tmp); Environment.SetEnvironmentVariable("TEMP", tmp2); }
            }
            Palco.Fonte = null;
        }

        // ---------- 4.65: espadas do retrato (em combate), pet brigando sozinho e mob nas minhas costas ----------
        static bool EmCombate(Frame f) { return Le(typeof(Vision), "CombatIcon", f) as bool? ?? (bool)Le(typeof(Vision), "CombatFlash", f); }   // até a 4.64 era o CombatFlash
        static readonly Dictionary<string, Frame> abertos = new Dictionary<string, Frame>();
        static Frame Briga(Frame fundo, bool espadas, double pet = 1, int mobX = 0, int mobY = 0, string aviso = null)   // as espadas, a barra do pet e uma barra de mob cheia, coladas em cima de um quadro
        {
            var px = (int[])fundo.Px.Clone(); int w = fundo.W;
            Action<string, int, int, int, int, int, int> cola = (n, x, y, lx, ly, px0, py0) =>
            {
                Frame o; if (!abertos.TryGetValue(n, out o)) abertos[n] = o = Abrir(Path.Combine(dados, "quadros", n + ".png"));
                for (int j = 0; j < ly; j++) Array.Copy(o.Px, (y + j) * w + x, px, (py0 + j) * w + px0, lx);
            };
            cola(espadas ? "canalizando_1" : "sem_mob_parado", 682, 888, 26, 24, 682, 888);
            int x0 = fundo.X(Ref.PetBarLeft, Anchor.Center), x1 = fundo.X(Ref.PetBarRight, Anchor.Center), yb = fundo.Y(Ref.PetBarY), cheio = (int)Math.Round((x1 - x0 + 1) * pet);
            for (int y = yb - 5; y <= yb + 5; y++) for (int x = x0; x <= x1; x++) px[y * w + x] = x - x0 < cheio ? Cor(30, 150, 20) : Cor(26, 20, 18);
            if (mobX > 0) cola("areia_sem_alvo", 1200, 616, 158, 28, mobX - 67, mobY - 22);   // sem a areia de baixo da barra: num fundo de grama ela parecia a moldura amarela do alvo
            var f = new Frame(w, fundo.H, px, 0, 0); if (aviso == null) return f;
            using (var bm = f.Crop(0, 0, f.W, f.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(255, 30, 30)))
            using (var fo = new Font("Arial", 19, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.DrawString(aviso, fo, br, f.X(960, Anchor.Center), f.Y(120), sf); return Frame.FromBitmap(bm, 0, 0); }
        }
        // 4.75 (Regra 108): o clique num mob longe pegou quem estava na frente dele (jogador, NPC): há barra de vida no quadro do alvo, mas a faixa do nome não é a
        // vermelha de inimigo e nenhuma plaquinha da tela tem a borda de selecionado (22/12 13:57:32, e a morte de 15/12 00:18)
        static void AlvoErrado()
        {
            var cinza = Color.FromArgb(92, 90, 88); var comBorda = Alvo(0.99, cinza); var tp = Vision.FindNameplates(comBorda).FirstOrDefault(n => n.IsTarget);
            if (tp == null) { Ok(false, "alvo errado: o quadro do teste não tem a barra do alvo"); return; }
            Func<Frame, Frame> semPlaca = f =>
            {
                using (var bm = f.Crop(0, 0, f.W, f.H)) using (var g = Graphics.FromImage(bm))
                {
                    var r = new Rectangle(tp.FullCx - 80, tp.Cy - 30, 160, 48); using (var chao = bm.Clone(new Rectangle(r.X - 200, r.Y, r.Width, r.Height), bm.PixelFormat)) g.DrawImage(chao, r);
                    return Frame.FromBitmap(bm, 0, 0);
                }
            };
            var antes = Briga(Eu(0.95, 0.90), false, 1, 1046, 330); var outro = Eu(0.95, 0.90, semPlaca(comBorda)); var errado = Briga(outro, false, 1, 1046, 330); var sumido = Eu(0.95, 0.90, semPlaca(Alvo(1.0)));
            Func<Frame, bool> borda = f => Vision.FindNameplates(f).Any(n => n.IsTarget); var mob = Vision.FindNameplates(antes).FirstOrDefault();
            Ok(mob != null && !borda(antes) && Vision.TargetHp(antes) <= 0 && Vision.TargetHp(errado) > 0.9 && !Vision.TargetFramePresent(errado) && !Vision.TargetFriendly(errado) && !borda(errado) && borda(comBorda) && !Vision.TargetFramePresent(comBorda)
                && Vision.TargetFramePresent(sumido) && !borda(sumido), "alvo errado: os quadros do teste não servem"); if (mob == null) return;

            List<string> log = null; Bot b = null; Func<string> diario = () => { lock (log) return " [" + string.Join(" | ", log.ToArray()) + "]"; };
            Action<Func<Frame>> novo = tela =>
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); Por(b, "targetLatch", false); var cf = (Config)Campo(b, "cfg"); cf.KeyStone = ""; cf.KeyCamera = ""; cf.OnlyDefend = false; cf.AutoBuff = false;
                Palco.Cliques = 0; Palco.Fonte = tela; lock (Palco.Teclas) Palco.Teclas.Clear();
            };
            double seg = 0; Func<string, object[], double, object> roda = (nome, args, limite) =>   // null = não acabou a tempo
            {
                object r = null; var bb = b; var fio = new Thread(() => { try { r = typeof(Bot).GetMethod(nome, BF).Invoke(bb, args) ?? "acabou"; } catch (Exception ex) { r = ex; } }) { IsBackground = true }; var ini = DateTime.Now; fio.Start();
                bool acabou = fio.Join((int)(limite * 1000)); seg = (DateTime.Now - ini).TotalSeconds; if (!acabou) { Por(bb, "state", RunState.Stopped); fio.Join(3000); return null; } return r;
            };
            // 1. o clique: não aceita, solta com ESC e não gira nem ataca
            novo(() => Palco.Cliques > 0 ? (Palco.Apertou("ESC") ? antes : errado) : antes); var r1 = roda("Engage", new object[] { antes, mob, true }, 6);
            Ok(r1 != null && Palco.Cliques > 0 && Palco.Apertou("ESC") && !Palco.Apertou("E") && !Palco.Apertou("Q") && !Palco.Apertou("4"), "clique que selecionou outra coisa: " + (r1 == null ? "ficou nele " + seg.ToString("0.0", Inv) + " s" : "acabou") + diario());
            // a faixa cinza na neve/neblina com a borda de alvo na plaquinha continua valendo (12/12 17:39:38)
            novo(() => comBorda); Ok((bool)typeof(Bot).GetMethod("AcceptClickedTarget", BF).Invoke(b, new object[] { comBorda, -1.0, tp }), "mob na neve, com a borda de alvo na plaquinha: não aceitou");
            // 2. apanhando com esse alvo selecionado: o TAB não acha ninguém e deixa o que estava — não luta com ele
            novo(() => outro); Por(b, "lastMeHit", DateTime.Now); Por(b, "lastMeHitStrong", DateTime.Now); roda("AcquireAttacker", null, 5);
            lock (log) Ok(!log.Any(m => m.StartsWith("Mob atacando")) && !Palco.Apertou("4"), "TAB com o alvo errado: foi lutar com ele [" + string.Join(" | ", log.ToArray()) + "]");
            // 3. puxada minha e a plaquinha do mob não está em lado nenhum: uma volta e larga
            novo(() => Palco.Apertou("ESC") ? antes : sumido); var r3 = roda("Approach", new object[] { new Point(1046, 330), false, -1 }, 12);
            Ok(r3 is bool && !(bool)r3 && Palco.Apertou("ESC") && seg < 4.5, "mob escolhido que sumiu da tela: devolveu " + (r3 ?? "nada") + " em " + seg.ToString("0.0", Inv) + " s" + diario());
            // 4. "Alvo inválido" na abertura: sem a faixa de inimigo larga na hora; com ela (o aviso era de outra tecla) segue
            var invalido = Briga(outro, false, 1, 0, 0, "Alvo inválido."); var comFaixa = Briga(sumido, false, 1, 0, 0, "Alvo inválido.");
            novo(() => Palco.Apertou("ESC") ? antes : Palco.Apertou("4") ? invalido : outro); Por(b, "targetLatch", true); var r4 = roda("NextSpell", new object[] { "4", false }, 9);
            Ok(r4 is bool && !(bool)r4 && Palco.Apertou("ESC") && seg < 3, "\"Alvo inválido\" sem a faixa de inimigo: devolveu " + (r4 ?? "nada") + " em " + seg.ToString("0.0", Inv) + " s" + diario());
            novo(() => Palco.Apertou("4") ? comFaixa : sumido); roda("NextSpell", new object[] { "4", false }, 2.5);
            Ok(Palco.Apertou("4") && !Palco.Apertou("ESC"), "\"Alvo inválido\" com a faixa de inimigo: largou o mob" + diario());
            Palco.Fonte = null;
        }

        static void Combate()
        {
            List<string> log = null; Bot b = null; Func<string> diario = () => { lock (log) return " [" + string.Join(" | ", log.ToArray()) + "]"; };
            var eu = Eu(0.60, 0.60); var parado = Briga(eu, false); var alvoCheio = Briga(Eu(0.60, 0.60, Alvo(1.0)), true);
            // o bot inteiro, descansando com 60% de vida; a tela muda a partir do instante 0 e ele tem "limite" segundos
            Func<Func<double, Frame>, double, Func<bool>, Action, double> caca = (tela, limite, ate, noZero) =>
            {
                b = BotParado(out log); Por(b, "state", RunState.Stopped);
                var cf = (Config)Campo(b, "cfg"); cf.RestHpPct = 90; cf.RestManaPct = 80; cf.OnlyDefend = false; cf.AutoBuff = false; cf.KeyStone = "";
                var ini = DateTime.MaxValue; Palco.Fonte = () => { var z = ini; return z == DateTime.MaxValue ? parado : tela((DateTime.Now - z).TotalSeconds); };
                b.Start(); var fim = DateTime.Now.AddSeconds(25);
                while (DateTime.Now < fim && !b.Step.StartsWith("Descansando")) Thread.Sleep(20);
                Ok(b.Step.StartsWith("Descansando"), "combate: ele não começou a descansar (" + b.Step + ")" + diario()); Thread.Sleep(300);
                lock (Palco.Teclas) Palco.Teclas.Clear(); Palco.Cliques = 0; if (noZero != null) noZero();
                ini = DateTime.Now; while ((DateTime.Now - ini).TotalSeconds < limite && !ate()) Thread.Sleep(20);
                double s = (DateTime.Now - ini).TotalSeconds; Por(b, "state", RunState.Stopped); ((Thread)Campo(b, "worker")).Join(3000); return s;
            };
            var comMob = Briga(eu, true, 1, 1046, 503); var semEspadas = Briga(eu, false, 1, 1046, 503); var mobLonge = Briga(eu, true, 1, 600, 330);
            Func<Frame, int> mobs = f => Vision.FindNameplates(f).Count(n => !n.IsTarget && n.X1 - n.X0 + 1 >= 120);
            Ok(mobs(comMob) == 1 && mobs(semEspadas) == 1 && mobs(mobLonge) == 1 && mobs(parado) == 0 && Math.Abs(Vision.PetHp(Briga(eu, true, 0.90)) - 0.90) < 0.03 && Vision.TargetFramePresent(alvoCheio) && Vision.TargetHp(alvoCheio) > 0.98,
                "combate: os quadros do teste não servem");

            // (Regra 68) as espadas acendem, ninguém perde vida e tem um mob de vida cheia colado em mim: é ele que está no pet — clica e luta
            double s1 = caca(s => Palco.Cliques > 0 ? alvoCheio : comMob, 6, () => Palco.Apertou("4"), null);
            Ok(Palco.Cliques > 0 && Palco.Apertou("4"), "pet brigando sozinho ao meu lado: em " + s1.ToString("0.0", Inv) + " s não atacou" + diario());
            // o fim da MINHA luta: as espadas demoram até 3,5 s para apagar — não é briga nova, e sem espadas o mob ao lado também não tem nada comigo
            caca(s => s < 3.4 ? comMob : semEspadas, 5.5, () => Palco.Cliques > 0, () => Por(b, "killAt", DateTime.Now));
            Ok(Palco.Cliques == 0, "as espadas ainda acesas da luta que acabou: clicou num mob que não tem nada com a briga" + diario());
            // em combate, mas o único mob à vista está longe: não vai nele
            caca(s => mobLonge, 3, () => Palco.Cliques > 0, null);
            Ok(Palco.Cliques == 0, "em combate e só um mob longe à vista: clicou nele" + diario());
            // (Regra 67) o pet perde 1% a cada 1,5 s, sem mob na tela: procura quem bate nele
            var pet = Enumerable.Range(0, 12).Select(i => Briga(eu, true, 1 - 0.015 * i)).ToArray();
            double s2 = caca(s => pet[Math.Min(11, (int)(s / 1.8))], 11, () => Palco.Apertou("TAB"), null);
            Ok(Palco.Apertou("TAB") && s2 > 3, "o pet perdendo vida devagar: em " + s2.ToString("0.0", Inv) + " s " + (Palco.Apertou("TAB") ? "já foi procurar" : "não foi ajudar") + diario());

            // o WoW selecionou sozinho o mob da briga e ninguém perdeu vida ainda: bate nele, sem ESC
            var mSel = typeof(Bot).GetMethod("FightSelected", BF); var mCap = typeof(Bot).GetMethod("Cap", BF);
            b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); Por(b, "ownActionAt", DateTime.Now.AddMinutes(-5)); lock (Palco.Teclas) Palco.Teclas.Clear();
            Palco.Fonte = () => parado; for (int i = 0; i < 3; i++) mCap.Invoke(b, null); Palco.Fonte = () => alvoCheio; var bb = b;
            var fio = new Thread(() => { try { mSel.Invoke(bb, new object[] { alvoCheio }); } catch { } }) { IsBackground = true }; fio.Start();
            for (int i = 0; i < 60 && !Palco.Apertou("4") && !Palco.Apertou("ESC"); i++) Thread.Sleep(50);
            Ok(Palco.Apertou("4") && !Palco.Apertou("ESC"), "o WoW selecionou o mob da briga: " + (Palco.Apertou("ESC") ? "soltou com ESC" : "não atacou") + diario());
            Por(b, "state", RunState.Stopped); fio.Join(3000);

            // (Regra 70) "precisa estar à sua frente" com a barra do mob já no meio da tela = ele está nas minhas costas: meia-volta antes de qualquer outra coisa
            var frente = Abrir(Path.Combine(dados, "quadros", "alvo_cheio_1.png")); var recusa = Briga(frente, true, 1, 0, 0, "O alvo precisa estar à sua frente."); var aceito = Briga(frente, true);
            var tp = Vision.FindNameplates(recusa).FirstOrDefault(n => n.IsTarget);
            Ok(Vision.ErrorText(recusa) && !Vision.ErrorText(aceito) && tp != null && Math.Abs(tp.FullCx - 960) < 60, "mob nas costas: os quadros do teste não servem");
            var mFrente = typeof(Bot).GetMethod("FixFacing", BF); ushort e = (ushort)(Input.Scan("E") & 0xFF), quatro = (ushort)(Input.Scan("4") & 0xFF);
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); lock (Palco.Teclas) Palco.Teclas.Clear(); ushort q = (ushort)(Input.Scan("Q") & 0xFF); bool virou = false;   // (a recusa só de um instante, com o rumo já certo, está no Virar)
                Palco.Fonte = () => { lock (Palco.Teclas) { int i = Palco.Teclas.LastIndexOf(quatro); virou = i > 0 && Palco.Teclas.IndexOf(e) >= 0 && Palco.Teclas.IndexOf(e) < i; } return virou ? aceito : recusa; };
                bb = b; var ini = DateTime.Now; fio = new Thread(() => { try { mFrente.Invoke(bb, new object[] { null, "4" }); } catch { } }) { IsBackground = true }; fio.Start();
                bool acabou = fio.Join(6000); double seg = (DateTime.Now - ini).TotalSeconds; ushort primeira; lock (Palco.Teclas) primeira = Palco.Teclas.FirstOrDefault(t => t == e || t == q || t == quatro);
                Ok(acabou && virou && primeira == e, "mob nas minhas costas: " + (primeira == quatro ? "apertou a magia de novo antes de virar" : "não resolveu") + " (" + seg.ToString("0.0", Inv) + " s)" + diario());
                Por(b, "state", RunState.Stopped); fio.Join(3000);
            }
            // 4.72 (Regra 93): a magia não pegou. Com a vida abaixo de 50% (faixa do "só Drenar Vida") só insiste na Ruína (o 3), que a regra mantém no mob
            {
                var mMagia = typeof(Bot).GetMethod("NextSpell", BF);
                foreach (var t in new[] { new { k = "2", v = 0.40, mais = false }, new { k = "4", v = 0.40, mais = false }, new { k = "3", v = 0.40, mais = true }, new { k = "2", v = 0.80, mais = true } })
                {
                    b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); var cf = (Config)Campo(b, "cfg"); cf.DrainOnlyHp = 50; cf.DrainKeepKey = "3"; cf.KeyChannel = cf.KeyDrainLife = "ALT+2"; cf.KeyStone = ""; cf.LowSkipKeys = "4"; cf.LowSkipHp = 50;
                    var semIcone = Briga(Eu(t.v, 0.60, Alvo(0.60)), true); lock (Palco.Teclas) Palco.Teclas.Clear(); Palco.Fonte = () => semIcone; bb = b; string k = t.k; ushort s = (ushort)(Input.Scan(k) & 0xFF);
                    fio = new Thread(() => { try { mMagia.Invoke(bb, new object[] { k, false }); } catch { } }) { IsBackground = true }; fio.Start();
                    Func<int> vezes = () => { lock (Palco.Teclas) return Palco.Teclas.Count(z => z == s); };
                    var ini = DateTime.Now; while (fio.IsAlive && (DateTime.Now - ini).TotalSeconds < 7 && vezes() < 2) Thread.Sleep(50);
                    Ok(t.mais ? vezes() == 2 : vezes() == 1 && !fio.IsAlive, "a magia do " + k + " não pegou com a vida em " + (t.v * 100).ToString("0") + "%: apertou " + vezes() + "×" + diario());
                    Por(b, "state", RunState.Stopped); fio.Join(3000);
                }
            }
            // 4.72 (Regra 96): o nome lido só vira o de um mob conhecido quando as duas partes se parecem ("Espancador Garraivoso" não é o "Espancador do Planalto").
            // Só a 1ª palavra lida: é o mob da última luta, e só ele
            {
                var mNome = typeof(Bot).GetMethod("KnownName", BF);
                foreach (var t in new[] { new { le = "Espancador Garraivo", antes = "", certo = "Espancador Garraivo" }, new { le = "Catador ratavil", antes = "", certo = "Catador Patavil" }, new { le = "Rastcintc cias rlnic", antes = "", certo = "Rastcintc das Planic" },
                    new { le = "Espancador do rlana", antes = "", certo = "Espancador do Plana" }, new { le = "Espancador", antes = "", certo = "Espancador" }, new { le = "Espancador", antes = "Espancador do Plana", certo = "Espancador do Plana" }, new { le = "Observador", antes = "Espancador do Plana", certo = "Observador" } })
                {
                    b = BotParado(out log); var ap = (Learning)Campo(b, "learn"); ap.Mobs.Clear();
                    foreach (var m in new[] { "Espancador do Plana", "Catador Patavil", "Rastcintc das Planic", "Observador Silicou" }) ap.Mobs[m] = new Learning.MobStat { Fights = 40, Kills = 40 };
                    Por(b, "lastFightName", t.antes.Length > 0 ? t.antes : null); Por(b, "lastFightAt", DateTime.Now); string r = (string)mNome.Invoke(b, new object[] { t.le });
                    Ok(r == t.certo, "nome lido \"" + t.le + "\"" + (t.antes.Length > 0 ? " depois de lutar com \"" + t.antes + "\"" : "") + ": virou \"" + r + "\" (certo: \"" + t.certo + "\")");
                }
            }
            // 4.72: o fim da frase do aviso vermelho às vezes sai cortado ou trocado (2.592 avisos dos logs)
            {
                var mAviso = typeof(Bot).GetMethod("ErrorKind", BF); var fundo = Alvo(0.60);
                foreach (var t in new[] { "Fora de alcance.>alcance", "Fora de alc>alcance", "O alvo precisa estar à sua frente.>frente", "O alvo precisa estar à sua fre>frente", "O feitiço ainda não está pronto.>outro" })
                {
                    var p = t.Split('>'); b = BotParado(out log); string r = (string)mAviso.Invoke(b, new object[] { Briga(fundo, true, 1, 0, 0, p[0]) }); Ok(r == p[1], "aviso \"" + p[0] + "\": entendeu \"" + r + "\" (certo: \"" + p[1] + "\")" + diario());
                }
            }
            // 4.71 (Regra 90; 16/12 11:42:12–11:42:57): o mob brigava só com o pet, fora do alcance — o bot ficava parado esperando ele vir e o pet morria
            {
                var mAprox = typeof(Bot).GetMethod("Approach", BF); ushort w = (ushort)(Input.Scan("W") & 0xFF);
                Func<double, double, Frame[]> cena = (alvo, perco) => Enumerable.Range(0, 16).Select(i => Briga(Eu(0.90 - perco * i, 0.80, Alvo(alvo)), true, 0.90 - 0.025 * i)).ToArray();   // uma tela a cada 0,5 s
                foreach (var t in new[] { new { n = "só o pet apanha", q = cena(0.80, 0), anda = true }, new { n = "eu também apanho", q = cena(0.80, 0.02), anda = false }, new { n = "o alvo está de vida cheia", q = cena(1, 0), anda = false } })
                {
                    b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); var ap = (Learning)Campo(b, "learn"); ap.InRange.Clear(); ap.InRange.AddRange(new[] { 0.01, 0.01, 0.01 }); ap.OutRange.Clear(); ap.OutRange.AddRange(new[] { 0.02, 0.02, 0.02 });
                    lock (Palco.Teclas) Palco.Teclas.Clear(); var ini = DateTime.Now; var q = t.q; Palco.Fonte = () => q[Math.Min(15, (int)((DateTime.Now - ini).TotalSeconds / 0.5))]; bb = b;
                    fio = new Thread(() => { try { mAprox.Invoke(bb, new object[] { null, true, -1 }); } catch { } }) { IsBackground = true }; fio.Start();
                    Func<int> passos = () => { lock (Palco.Teclas) return Palco.Teclas.Count(z => z == w); };
                    while (fio.IsAlive && (DateTime.Now - ini).TotalSeconds < 7.5 && passos() < 4) Thread.Sleep(50);
                    double seg = (DateTime.Now - ini).TotalSeconds; int p = passos(); bool parou; lock (log) parou = log.Any(z => z.StartsWith("Levei dano andando"));
                    if (t.anda) Ok(p >= 4 && seg < 6 && !parou, "mob fora do alcance e " + t.n + ": em " + seg.ToString("0.0", Inv) + " s deu " + p + " passo(s) para ajudar o pet" + diario());
                    else Ok(p == 0 && Palco.Apertou("ESC"), "mob fora do alcance e " + t.n + ": " + (p > 0 ? "andou até ele" : "não largou o alvo") + diario());
                    Por(b, "state", RunState.Stopped); fio.Join(3000);
                }
            }
            Palco.Fonte = null;
        }

        // ---------- a varinha ligada trava as magias e a pedra (4.72, Regras 97, 99 e 100) ----------
        // O WoW medido em 22/12: um tiro a cada 1,82 s, e cada tiro trava todas as magias e a Pedra de Vida por 1,1 s. O aperto na trava é recusado (o aviso fica 2,05 s); nos
        // últimos 0,4 s dela o WoW guarda a magia e a solta quando ela acaba — o item, não. O botão da varinha pisca com ela ligada; desligada, fica igual o tempo todo.
        sealed class WowVarinha
        {
            public bool Ligada = true, Segue = true, Recarga; public double PegouEm = -1, PedraEm = -1; public int Magias, Pedras, Uns, Aceitas;   // Magias, Pedras, Uns: apertos de cada tecla
            public Func<double, int, int, bool, bool, Frame> Quadro;   // quanto falta da trava (0 a 1), varinha (0 desligada, 1 e 2 piscando), aviso (0 nada, 1 magia, 2 item), a magia está no mob, usou a pedra
            double tiro, proximo, gcd = -9, avisoAte = -1; int aviso; readonly System.Diagnostics.Stopwatch rel = System.Diagnostics.Stopwatch.StartNew();
            readonly ushort um = S("1"), quatro = S("4"), sete = S("7"); static ushort S(string k) { return (ushort)(Input.Scan(k) & 0xFF); }
            public double T { get { return rel.Elapsed.TotalSeconds; } }
            public WowVarinha(double fase) { tiro = -fase; proximo = tiro + 1.82; }   // fase: há quanto tempo foi o último tiro
            double Falta(double t, out double total)
            {
                while (Ligada && t >= proximo) if (gcd + 1.5 > proximo) proximo = gcd + 2.0; else { tiro = proximo; proximo += 1.82; }
                double m = gcd + 1.5 - t, v = tiro + 1.1 - t; total = m > v ? 1.5 : 1.1; return Math.Min(total, Math.Max(0, Math.Max(m, v)));
            }
            public void Tecla(ushort s, bool desce)
            {
                if (desce) lock (this)
                {
                    double t = T, tot, f = Falta(t, out tot);
                    if (s == um) { Uns++; if (Ligada) Ligada = false; else { Ligada = true; proximo = Math.Max(t, gcd + 1.5) + 0.7; } }
                    else if (s == quatro) { Magias++; if (f > 0.4) { aviso = 1; avisoAte = t + 2.05; return; } Aceitas++; gcd = t + f; if (PegouEm < 0) PegouEm = gcd; if (!Segue) Ligada = false; }
                    else if (s == sete) { Pedras++; if (PedraEm >= 0 || Recarga || f > 0) { aviso = 2; avisoAte = t + 2.05; } else PedraEm = t; }
                }
            }
            public Frame Tela() { lock (this) { double t = T, tot, f = Falta(t, out tot); return Quadro(f / tot, !Ligada ? 0 : t % 0.8 < 0.4 ? 1 : 2, t < avisoAte ? aviso : 0, PegouEm >= 0 && t > PegouEm + 0.15, PedraEm >= 0 && t > PedraEm + 0.1); } }
        }
        static void Varinha()
        {
            Vision.CheckBars(); var nu = Abrir(Path.Combine(dados, "quadros", "noite_icones.png")); int w = nu.W;   // três debuffs no mob, botões sem trava e a varinha parada
            var parado = Abrir(Path.Combine(dados, "quadros", "pedra_um.png"));   // os mesmos botões, sem mob
            var caixas = Vision.TargetDebuffBoxes(nu); var sig = Vision.TargetDebuffSigs(nu); if (caixas.Count != 3 || sig.Count != 3) { Ok(false, "varinha: a foto do teste não tem os três debuffs"); return; }
            // o quadro parado de cada situação: vida, a magia do 4 já está no mob, o número no botão da pedra
            var base_ = new Dictionary<string, Frame>(); Func<double, bool, bool, Frame> fundo = (vida, tem, usou) =>
            {
                string k = vida + "/" + tem + "/" + usou; Frame f; if (base_.TryGetValue(k, out f)) return f;
                var px = (int[])Eu(usou ? vida + 0.40 : vida, 0.60, nu).Px.Clone(); var o = Abrir(Path.Combine(dados, "quadros", usou ? "pedra_zero.png" : "pedra_um.png"));
                for (int y = 734; y < 774; y++) Array.Copy(o.Px, y * w + 1084, px, y * w + 1084, 42);
                var r = caixas[2]; r.Inflate(3, 3); if (!tem) for (int y = r.Top; y < r.Bottom; y++) Array.Copy(nu.Px, y * w + r.Left + 60, px, y * w + r.Left, r.Width);   // sem o 4: tampado com o chão ao lado
                return base_[k] = new Frame(w, nu.H, px, 0, 0);
            };
            // o aviso vermelho, só os pontos que mudam
            Func<string, List<KeyValuePair<int, int>>> tinta = s => { var a = Briga(nu, true, 1, 0, 0, s); var b0 = Briga(nu, true); var l = new List<KeyValuePair<int, int>>(); for (int i = 110 * w; i < 155 * w; i++) if (a.Px[i] != b0.Px[i]) l.Add(new KeyValuePair<int, int>(i, a.Px[i])); return l; };
            var avisos = new[] { null, tinta("O feitiço ainda não está pronto."), tinta("O item ainda não está pronto.") };
            Func<double, Func<double, int, int, bool, bool, Frame>> monta = vida => (falta, pisca, aviso, tem, usou) =>
            {
                var px = (int[])fundo(vida, tem, usou).Px.Clone();
                for (int linha = 0; linha < 2; linha++) for (int i = 0; i < 12; i++)
                {
                    bool um = linha == 1 && i == 0; double g = um && pisca == 0 ? 0 : falta, e = um && pisca > 0 ? pisca == 1 ? 1.16 : 1.3 : 1; if (g <= 0 && e == 1) continue; int cx = (int)Math.Round(682 + 42.27 * i), cy = linha == 0 ? 752 : 797;
                    for (int dy = -17; dy <= 17; dy++) for (int dx = -17; dx <= 17; dx++)
                    {
                        if (linha == 0 && dx > 0 && dy > 4) continue; double an = Math.Atan2(dx, -dy) / (2 * Math.PI); if (an < 0) an += 1; double k = e * (an >= 1 - g ? 0.35 : 1);   // a sombra clareia a partir do alto; o número fica por cima dela
                        int p = (cy + dy) * w + cx + dx, c = px[p]; px[p] = Cor((int)Math.Min(255, ((c >> 16) & 255) * k), (int)Math.Min(255, ((c >> 8) & 255) * k), (int)Math.Min(255, (c & 255) * k));
                    }
                }
                if (aviso > 0) foreach (var t in avisos[aviso]) px[t.Key] = t.Value;
                return new Frame(w, nu.H, px, 0, 0);
            };
            var q7 = monta(0.70); var q25 = monta(0.25); Func<Frame, int> icones = f => Vision.TargetDebuffSigs(f).Count;
            Ok(icones(q7(0, 0, 0, false, false)) == 2 && icones(q7(0.5, 1, 1, true, false)) == 3 && Vision.TargetHp(q7(0, 0, 0, false, false)) > 0.4 && Vision.ErrorText(q7(0, 0, 1, false, false)) && !Vision.ErrorText(q7(0, 0, 0, false, false)) && GameText.ReadErrorText(q25(0, 0, 2, false, false)).Contains("item")
                && Math.Abs(Vision.PlayerHp(q25(0, 0, 0, false, false)) - 0.25) < 0.03 && Math.Abs(Vision.PlayerHp(q25(0, 0, 0, false, true)) - 0.65) < 0.03, "varinha: os quadros do teste não servem (" + icones(q7(0, 0, 0, false, false)) + " e " + icones(q7(0.5, 1, 1, true, false)) + " ícones; \"" + GameText.ReadErrorText(q25(0, 0, 2, false, false)) + "\")");

            List<string> log = null; Bot b = null; WowVarinha v = null; Func<string> diario = () => { lock (log) return " [" + string.Join(" | ", log.Skip(1).ToArray()) + "]"; };
            Action<double, double> novo = (vida, fase) =>
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); var cf = (Config)Campo(b, "cfg"); cf.KeyLoop = "1"; cf.KeyOpener = "4,3,2"; cf.KeyChannel = cf.KeyDrainLife = ""; cf.KeyStone = "ALT+7"; cf.StoneHp = 30; cf.SecondDelayMs = 2000; cf.KeyCamera = "";
                var ap = (Learning)Campo(b, "learn"); ap.DebuffSig.Clear(); ap.DebuffSig["3"] = sig[0]; ap.DebuffSig["2"] = sig[1]; ap.DebuffSig["4"] = sig[2]; Por(b, "stoneHave", true);
                var q = vida > 0.5 ? q7 : q25; typeof(Bot).GetMethod("MeasureLoopIdle", BF).Invoke(b, new object[] { parado }); Por(b, "loopActiveAt", DateTime.Now);
                v = new WowVarinha(fase) { Quadro = q }; Palco.Ao = v.Tecla; Palco.Fonte = v.Tela;
            };
            Func<string, object[], double, object> roda = (nome, args, limite) =>
            {
                object r = null; var bb = b; var fio = new Thread(() => { try { r = typeof(Bot).GetMethod(nome, BF).Invoke(bb, args) ?? "acabou"; } catch (Exception ex) { r = ex; } }) { IsBackground = true }; fio.Start();
                if (!fio.Join((int)(limite * 1000))) { Por(bb, "state", RunState.Stopped); fio.Join(3000); return null; } return r;
            };
            Func<double, string> S = z => z.ToString("0.0", Inv);
            // (Regra 97) a Corrupção que saiu do mob volta com a varinha atirando, em qualquer ponto do tiro — sem perder um tiro inteiro e sem tacar duas vezes
            foreach (double fase in new[] { 0, 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75 })
            {
                novo(0.70, fase); var r = roda("NextSpell", new object[] { "4", false }, 9); double t = v.T;
                Ok(r is bool && (bool)r && v.PegouEm >= 0 && v.PegouEm < 2.4 && v.Aceitas == 1 && t < 3.2, "magia " + S(fase) + " s depois de um tiro: " + (v.PegouEm < 0 ? "não entrou" : "entrou em " + S(v.PegouEm) + " s") + " com " + v.Magias + " aperto(s), " + S(t) + " s ao todo" + diario());
            }
            // (Regra 99) vida em 25% e só a varinha: a pedra recusada por causa do tiro não está em recarga — aperta até ela entrar
            foreach (double fase in new[] { 0, 0.3, 0.6, 0.9, 1.2, 1.7 })
            {
                novo(0.25, fase); roda("UseStoneIfLow", new object[] { 0.25 }, 9); double t = v.T; bool usou; lock (log) usou = log.Any(z => z.StartsWith("Curou"));
                Ok(v.PedraEm >= 0 && v.PedraEm < 2 && usou && t < 3.2, "pedra " + S(fase) + " s depois de um tiro: " + (v.PedraEm < 0 ? "não usou" : "usou em " + S(v.PedraEm) + " s") + " com " + v.Pedras + " aperto(s)" + diario());
            }
            // a recarga de verdade continua valendo: usada há pouco, larga na 1ª recusa; sem saber do uso (o bot acabou de abrir), larga depois de um tiro inteiro
            foreach (bool sabe in new[] { true, false })
            {
                novo(0.25, 1.3); v.Recarga = true; if (sabe) Por(b, "stoneUsedAt", DateTime.Now.AddSeconds(-100)); roda("UseStoneIfLow", new object[] { 0.25 }, 9); double t = v.T; bool disse; lock (log) disse = log.Any(z => z.Contains("em recarga"));
                Ok(disse && v.PedraEm < 0 && t < (sabe ? 1.5 : 4.5), "pedra em recarga de verdade" + (sabe ? ", usada há 100 s" : "") + ": " + (disse ? "levou " + S(t) + " s para largar" : "não percebeu") + diario());
            }
            // (Regra 100) depois da magia a varinha pode continuar atirando: aí o 1 não é apertado (desligaria); se ela parou, liga com um aperto
            foreach (bool ligada in new[] { true, false }) foreach (double fase in new[] { 0, 0.4, 0.8, 1.2, 1.6 })
            {
                novo(0.70, fase); v.Ligada = ligada; Por(b, "loopActiveAt", DateTime.MinValue); roda("EnsureLoopOn", null, 9);
                Ok(v.Ligada && v.Uns == (ligada ? 0 : 1), "varinha " + (ligada ? "já atirando, " : "parada, ") + S(fase) + " s depois de um tiro: apertou o 1 " + v.Uns + " vez(es) e ela ficou " + (v.Ligada ? "ligada" : "desligada") + diario());
            }
            // o brilho do botão parado foi medido errado (bot ligado no meio de uma briga): a varinha não pode ficar desligada para sempre, e a medida se conserta
            if (typeof(Bot).GetField("loopIdle", BF) != null)
            {
                novo(0.70, 0); v.Ligada = false; Por(b, "loopActiveAt", DateTime.MinValue); Por(b, "loopIdle", 150.0); roda("EnsureLoopOn", null, 9); Por(b, "loopActiveAt", DateTime.MinValue); roda("EnsureLoopOn", null, 9);
                Ok(v.Ligada && v.Uns == 1, "brilho do botão medido errado: apertou o 1 " + v.Uns + " vez(es) e a varinha ficou " + (v.Ligada ? "ligada" : "desligada") + diario());
                var mede = typeof(Bot).GetMethod("LoopIdleAgain", BF); double certo = (double)typeof(Vision).GetMethod("IconLight", BF).Invoke(null, new object[] { parado, Ref.MainRowX, Ref.MainRowY }); Por(b, "loopIdle", 150.0); Por(b, "loopSeen", 150.0);
                mede.Invoke(b, new object[] { parado }); double uma = (double)Campo(b, "loopIdle"); mede.Invoke(b, new object[] { parado }); double duas = (double)Campo(b, "loopIdle"); Ok(uma == 150 && Math.Abs(duas - certo) < 0.01, "a medida do botão parado: " + S(uma) + " e depois " + S(duas) + " (certo " + S(certo) + ")");
            }
            Palco.Ao = null; Palco.Fonte = null;
        }

        // ---------- virar para o mob (4.66, Regra 71) ----------
        // Um WoW que responde às teclas no tempo medido no jogo: a magia só sai com o mob na metade da frente; recusado, o aviso aparece em ~0,2 s e fica 2,05 s
        // (outra recusa recomeça a conta); a varinha recusada fica desligada, e apertar com ela ligada desliga; o canal dura 5 s e apertar no meio corta.
        sealed class WowVira
        {
            public double Mob, Rumo, CanalDe = -9, VarinhaDe = -1, Atraso = 0.2, PrimeiroGiro = double.NaN;   // graus para a direita, a partir do rumo do começo; segundos
            public int Recusas, Cortes, NaoPronto, Apertos;                // Apertos: desde o último giro
            public Func<int, int, double, Frame> Quadro;                   // aviso (0 nada, 1 "à sua frente", 2 "não está pronto"), estado (0 nada, 1 canal, 2 tiro da varinha), onde está o mob (graus para a direita)
            double avisoDe = 99, avisoAte = -1; int aviso; readonly System.Diagnostics.Stopwatch rel = System.Diagnostics.Stopwatch.StartNew(); readonly Dictionary<ushort, double> seguras = new Dictionary<ushort, double>();
            readonly ushort e = S("E"), q = S("Q"), um = S("1"), dois = S("2"), quatro = S("4");
            static ushort S(string k) { return (ushort)(Input.Scan(k) & 0xFF); }
            public double T { get { return rel.Elapsed.TotalSeconds; } }
            bool Canalizando { get { return T >= CanalDe + 0.2 && T < CanalDe + 5.2; } }
            public void Avisa(int qual) { if (T > avisoAte) avisoDe = T + Atraso; avisoAte = T + Atraso + 2.05; aviso = qual; if (qual == 1) Recusas++; }
            public void Tecla(ushort s, bool desce)
            {
                lock (this)
                {
                    double de;
                    if (s == e || s == q)
                    {
                        if (desce) { if (!seguras.ContainsKey(s)) seguras[s] = T; }
                        else if (seguras.TryGetValue(s, out de)) { double g = (T - de) * (s == e ? 179.2 : -179.2); Rumo += g; Apertos = 0; if (double.IsNaN(PrimeiroGiro)) PrimeiroGiro = g; seguras.Remove(s); }
                        return;
                    }
                    if (!desce || s != um && s != dois && s != quatro) return;
                    Apertos++; bool frente = NaFrente;
                    if (s == quatro) { if (!frente) Avisa(1); return; }
                    if (s == um) { if (VarinhaDe >= 0) VarinhaDe = -1; else if (frente) VarinhaDe = T; else Avisa(1); return; }
                    if (T < CanalDe + 1.5) return;   // dentro da espera entre magias: não faz nada
                    if (Canalizando) Cortes++;
                    if (NaoPronto > 0) { NaoPronto--; Avisa(2); } else if (frente) { CanalDe = T; VarinhaDe = -1; } else Avisa(1);
                }
            }
            public bool NaFrente { get { return Math.Cos((Mob - Rumo) * Math.PI / 180) > 0; } }
            public Frame Tela() { lock (this) return Quadro(T >= avisoDe && T < avisoAte ? aviso : 0, Canalizando ? 1 : VarinhaDe >= 0 && T > VarinhaDe + 0.1 && (T - VarinhaDe - 0.1) % 1.8 < 0.73 ? 2 : 0, Mob - Rumo); }
        }
        static void Virar(bool todos)   // em duas partes, para rodarem ao mesmo tempo: as cenas e "de onde quer que o mob esteja, acaba de frente"
        {
            var cheio = Abrir(Path.Combine(dados, "quadros", "alvo_cheio_1.png")); var tp = Vision.FindNameplates(cheio).FirstOrDefault(n => n.IsTarget); if (tp == null) { Ok(false, "virar: o quadro do teste não tem a barra do alvo"); return; }
            // a barra do alvo tirada do lugar (tampada com o chão ao lado) e posta em outro (null = fora da tela)
            Func<Point?, Frame> fundo = onde =>
            {
                using (var bm = cheio.Crop(0, 0, cheio.W, cheio.H)) using (var g = Graphics.FromImage(bm))
                {
                    var r = new Rectangle(tp.FullCx - 80, tp.Cy - 30, 160, 48); using (var barra = bm.Clone(r, bm.PixelFormat)) using (var chao = bm.Clone(new Rectangle(r.X - 200, r.Y, r.Width, r.Height), bm.PixelFormat))
                    { g.DrawImage(chao, r); if (onde.HasValue) g.DrawImage(barra, new Rectangle(onde.Value.X - 80, onde.Value.Y - 30, 160, 48)); }
                    return Frame.FromBitmap(bm, 0, 0);
                }
            };
            var avisos = new[] { null, "O alvo precisa estar à sua frente.", "O feitiço ainda não está pronto." };
            Func<Point?, Func<int, int, double, Frame>> monta = onde =>   // cada quadro é montado na 1ª vez em que é preciso
            {
                Frame f = null; var q = new Frame[3, 3];
                return (a, s, rel) =>
                {
                    if (f == null) f = fundo(onde); if (q[a, 0] == null) q[a, 0] = Briga(f, true, 1, 0, 0, avisos[a]); if (q[a, s] != null) return q[a, s];
                    var fa = q[a, 0]; if (s == 1) return q[a, 1] = Canal(fa);
                    var px = (int[])fa.Px.Clone(); int cx = fa.X(Ref.MainRowX, Anchor.Center), cy = fa.Y(Ref.MainRowY);   // o ícone do 1 escuro, como no tiro
                    for (int y = cy - 14; y <= cy + 14; y++) for (int x = cx - 14; x <= cx + 14; x++) { int c = px[y * fa.W + x]; px[y * fa.W + x] = Cor(((c >> 16) & 255) * 43 / 100, ((c >> 8) & 255) * 43 / 100, (c & 255) * 43 / 100); }
                    return q[a, 2] = new Frame(fa.W, fa.H, px, 0, 0);
                };
            };
            // colado em mim, onde a câmera de trás mostra a barra dele: à frente e atrás, no meio da tela (um pouco mais acima ou mais abaixo); dos lados, um pouco para o lado
            var lado = monta(new Point(1110, 480)); var nada = monta(null); var aFrente = monta(new Point(960, 420)); var aDireita = monta(new Point(1060, 462)); var atras = monta(new Point(960, 507)); var aEsquerda = monta(new Point(860, 462));
            Func<int, int, double, Frame> emVolta = (a, s, rel) => { double c = Math.Cos(rel * Math.PI / 180); return (c > 0.7 ? aFrente : c < -0.7 ? atras : Math.Sin(rel * Math.PI / 180) > 0 ? aDireita : aEsquerda)(a, s, rel); };
            Func<Frame, Nameplate> alvo = f => Vision.FindNameplates(f).FirstOrDefault(n => n.IsTarget); Func<Func<int, int, double, Frame>, int> angulo = q => { var n = alvo(q(1, 0, 0)); return n == null ? 999 : Bot.SideAngle(q(1, 0, 0), n); };
            Ok(angulo(lado) == 90 && angulo(aFrente) == 0 && angulo(aDireita) == 90 && angulo(atras) == 0 && angulo(aEsquerda) == -90 && alvo(nada(1, 0, 0)) == null && Vision.ErrorText(lado(1, 0, 0)) && !Vision.ErrorText(lado(0, 2, 0)) && Vision.ChannelBar(lado(1, 1, 0)) > 0.4 && Vision.ChannelBar(lado(1, 0, 0)) < 0
                && Vision.TargetHp(lado(0, 0, 0)) > 0.9, "virar: os quadros do teste não servem (" + angulo(lado) + " " + angulo(aFrente) + " " + angulo(aDireita) + " " + angulo(atras) + " " + angulo(aEsquerda) + ")");

            List<string> log = null; Bot b = null; WowVira w = null; Func<string> diario = () => { lock (log) return " [" + string.Join(" | ", log.Skip(1).ToArray()) + "]"; };
            Func<string, MethodInfo> M = n => typeof(Bot).GetMethod(n, BF);
            Action<Func<int, int, double, Frame>, double> novo = (quadro, mob) =>
            {
                b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); Por(b, "castBarSeen", true); var cf = (Config)Campo(b, "cfg"); cf.KeyLoop = "1"; cf.KeyChannel = cf.KeyDrainLife = "ALT+2"; cf.KeyStone = ""; cf.KeyCamera = "";
                w = new WowVira { Mob = mob, Quadro = quadro }; M("MeasureLoopIdle").Invoke(b, new object[] { quadro(0, 0, 0) }); var ww = w; Palco.Ao = ww.Tecla; Palco.Fonte = ww.Tela;
            };
            // roda um método do bot com limite de tempo; devolve o que ele devolveu (null = não acabou)
            Func<string, object[], double, object> roda = (nome, args, limite) =>
            {
                object r = null; var bb = b; var fio = new Thread(() => { try { r = M(nome).Invoke(bb, args) ?? "acabou"; } catch (Exception ex) { r = ex; } }) { IsBackground = true }; fio.Start();
                if (!fio.Join((int)(limite * 1000))) { Por(bb, "state", RunState.Stopped); fio.Join(3000); return null; } return r;
            };
            Func<double> giro = () => double.IsNaN(w.PrimeiroGiro) ? 0 : w.PrimeiroGiro;
            if (todos)
            {
                // de onde quer que o mob esteja (0 = já estava de frente: a recusa foi só de um instante), com qualquer tipo de magia, acaba de frente para ele — virando
                // de novo enquanto o WoW reclamar, como a luta faz
                foreach (var caso in new[] { "4 0", "4 95", "4 135", "4 180", "4 225", "4 265", "1 0", "1 100", "1 180", "ALT+2 0", "ALT+2 180", "ALT+2 260" })
                {
                    var p = caso.Split(' '); novo(emVolta, int.Parse(p[1])); w.Avisa(1); Thread.Sleep(320); double de = w.T, fim = de; int vezes = 0;
                    while (w.T - fim < 2.5 && w.T - de < 14)
                        if ((string)M("ErrorKind").Invoke(b, new object[] { w.Tela() }) == "frente") { vezes++; if (roda("FixFacing", new object[] { null, p[0] }, 14) == null) break; fim = w.T; } else Thread.Sleep(60);
                    Ok(w.NaFrente && vezes >= 1 && vezes <= 2 && fim - de < 5.5, "tecla " + p[0] + " com o mob a " + p[1] + "°: acabou " + (w.NaFrente ? "de frente" : "de costas") + " em " + (fim - de).ToString("0.0", Inv) + " s, virando " + vezes + " vez(es)" + diario());
                }
                Palco.Ao = null; Palco.Fonte = null; return;
            }

            // 1. a varinha foi recusada (e por isso parou) com o mob do lado: vira e ela volta a atirar logo, com um aperto só
            novo(lado, 100); w.Avisa(1); Thread.Sleep(320); Por(b, "loopActiveAt", DateTime.Now); double t0 = w.T; var r1 = roda("FixFacing", new object[] { null, "1" }, 9); double s1 = w.T - t0;
            Ok(r1 != null && w.VarinhaDe >= 0 && w.Apertos == 1 && w.VarinhaDe - t0 < 1.4 && s1 < 2.2, "varinha recusada com o mob do lado: " + (w.VarinhaDe < 0 ? "ficou parada" : "voltou em " + (w.VarinhaDe - t0).ToString("0.0", Inv) + " s") + ", " + w.Apertos + " aperto(s), " + s1.ToString("0.0", Inv) + " s sem olhar a luta" + diario());
            // 2. o aviso era de outra coisa e a varinha estava ligada: o aperto a desliga — percebe pelo ícone e liga de novo
            novo(lado, 100); w.VarinhaDe = 0; w.Rumo = 40; Thread.Sleep(150); w.Avisa(1); w.VarinhaDe = 0; Thread.Sleep(320); t0 = w.T; roda("FixFacing", new object[] { null, "1" }, 9);
            for (int i = 0; i < 20 && w.VarinhaDe < 0; i++) Thread.Sleep(50);
            Ok(w.VarinhaDe >= 0, "varinha que já estava ligada: ficou desligada depois de virar (" + w.Apertos + " aperto(s))" + diario());
            // 3. o Drenar Vida foi recusado: vira, o canal começa e vai até o fim sem outro aperto
            novo(lado, 100); w.Avisa(1); Thread.Sleep(200); Por(b, "lastSpellAt", DateTime.Now.AddMilliseconds(-200)); t0 = w.T;
            var r3 = roda("ChannelWatch", new object[] { "ALT+2", "Drenar Vida", (Action)(() => { }), false }, 12); double s3 = w.T - t0;
            Ok(r3 is bool && (bool)r3 && w.Cortes == 0 && w.Apertos == 1 && w.CanalDe - t0 < 1.6 && s3 > w.CanalDe - t0 + 4.5, "Drenar Vida recusado com o mob do lado: canal em " + (w.CanalDe - t0).ToString("0.0", Inv) + " s, " + w.Apertos + " aperto(s), devolveu " + r3 + " aos " + s3.ToString("0.0", Inv) + " s" + diario());
            // 4. a barra do mob não está na tela: a meia-volta primeiro (quem foi recusado está sempre na metade de trás)
            novo(nada, 170); w.Avisa(1); Thread.Sleep(300); t0 = w.T; roda("FixFacing", new object[] { null, "ALT+2" }, 14); double s4 = w.T - t0;
            Ok(Math.Abs(Math.Abs(giro()) - 180) < 25 && w.CanalDe >= 0 && w.CanalDe - t0 < 2, "mob fora da tela: o primeiro giro foi de " + giro().ToString("0", Inv) + "° e o canal começou em " + (w.CanalDe - t0).ToString("0.0", Inv) + " s (" + w.Recusas + " recusas)" + diario());

            // o Drenar Alma também: recusado, vira e canaliza (antes nem olhava o aviso)
            novo(lado, 100); ((Config)Campo(b, "cfg")).KeyDrainSoul = "ALT+2"; t0 = w.T; roda("DrainSoul", null, 3);
            Ok(w.CanalDe >= 0 && w.CanalDe - t0 < 2.2 && w.Apertos == 1, "Drenar Alma recusado com o mob do lado: " + (w.CanalDe < 0 ? "não canalizou" : "canal em " + (w.CanalDe - t0).ToString("0.0", Inv) + " s") + ", " + w.Recusas + " recusa(s)" + diario());
            // 5. a barra parecia de um lado e o mob estava além das costas: percebe a recusa e vira mais 90° para o mesmo lado
            novo(lado, 250); w.Avisa(1); Thread.Sleep(300); t0 = w.T; roda("FixFacing", new object[] { null, "ALT+2" }, 14);
            Ok(w.CanalDe >= 0 && w.CanalDe - t0 < 3.2 && Math.Abs(w.Rumo - 180) < 40, "mob um pouco além das costas: o canal começou em " + (w.CanalDe - t0).ToString("0.0", Inv) + " s, virado " + w.Rumo.ToString("0", Inv) + "°" + diario());

            // 4.75 (Regra 107): a barra do mob fora da tela (a câmera mostra uns 45° para cada lado) → acha em menos de uma volta; não está em lado nenhum → desiste em uma volta
            var vistas = new Dictionary<int, Func<int, int, double, Frame>>();
            Func<int, int, double, Frame> emVista = (a, s, rel) =>
            {
                double g = Math.IEEERemainder(rel, 360); if (Math.Abs(g) > 44) return nada(a, s, rel);
                int x = 960 + (int)Math.Round(g / 4) * 60; Func<int, int, double, Frame> v; if (!vistas.TryGetValue(x, out v)) vistas[x] = v = monta(new Point(x, 400)); return v(a, s, rel);
            };
            foreach (int grau in new[] { 60, -60, 110, -110, 180 })
            {
                novo(emVista, grau); t0 = w.T; var rv = roda("FaceTarget", new object[] { null }, 12); double sv = w.T - t0;
                Ok(rv is bool && (bool)rv && w.NaFrente && sv < 4, "mob fora da tela, a " + grau + "°: " + (rv is bool && (bool)rv ? "achou" : "não achou") + " em " + sv.ToString("0.0", Inv) + " s" + diario());
            }
            novo(nada, 180); t0 = w.T; var rn = roda("FaceTarget", new object[] { null }, 12); double sn = w.T - t0;
            Ok(rn is bool && !(bool)rn && sn < 4, "mob que não aparece em lado nenhum: procurou por " + sn.ToString("0.0", Inv) + " s" + diario());

            var mAperta = M("PressFacing"); Ok(mAperta != null, "virar: falta o PressFacing"); if (mAperta == null) { Palco.Ao = null; Palco.Fonte = null; return; }
            Func<string, bool, double, bool?> aperta = (tecla, avisoVelho, limite) =>   // devolve o que ele concluiu; avisoVelho = o da recusa de antes ainda na tela
            {
                if (avisoVelho) { w.Avisa(1); w.Recusas = 0; Thread.Sleep(700); } Por(b, "faceErrEnd", avisoVelho ? DateTime.Now.AddMilliseconds(1600) : DateTime.MinValue);
                t0 = w.T; var r = roda("PressFacing", new object[] { tecla }, limite); s1 = w.T - t0; return r is bool ? (bool?)(bool)r : null;
            };
            // 6. virou para o lado errado: percebe logo, com ou sem o aviso de antes na tela; do lado certo, também
            novo(lado, 180); var a5 = aperta("ALT+2", true, 6); Ok(a5 == false && s1 < 1.4, "canal para o lado errado: disse " + a5 + " em " + s1.ToString("0.0", Inv) + " s");
            novo(lado, 180); a5 = aperta("1", false, 6); Ok(a5 == false && s1 < 0.9, "varinha para o lado errado: disse " + a5 + " em " + s1.ToString("0.0", Inv) + " s");
            novo(lado, 0); a5 = aperta("ALT+2", true, 6); Ok(a5 == true && s1 < 0.8 && w.Apertos == 1, "canal para o lado certo: disse " + a5 + " em " + s1.ToString("0.0", Inv) + " s, " + w.Apertos + " aperto(s)");
            // 7. recusado por outro motivo ("não está pronto"): não é o lado — aperta de novo sem virar
            novo(lado, 0); w.NaoPronto = 1; a5 = aperta("ALT+2", false, 6); Ok(a5 == true && w.CanalDe >= 0 && w.Apertos == 2 && w.Rumo == 0, "\"não está pronto\" depois de virar: disse " + a5 + ", " + w.Apertos + " aperto(s), canal " + (w.CanalDe >= 0 ? "começou" : "não começou"));
            // 8. a recusa chega atrasada (0,9 s): ele já tinha seguido — o aviso novo não pode passar por velho
            novo(lado, 180); w.Atraso = 0.9; a5 = aperta("1", false, 6); Thread.Sleep(700); var k7 = (string)M("ErrorKind").Invoke(b, new object[] { w.Tela() });
            Ok(k7 == "frente", "recusa atrasada: o bot leu o aviso novo como \"" + k7 + "\"");
            Palco.Ao = null; Palco.Fonte = null;
        }

        // ---------- 3. teclas e ajustes ----------
        static SortedDictionary<string, string> Foto(object c)
        {
            var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) if (!f.Name.StartsWith("Tg")) d[f.Name] = Txt(f.GetValue(c));
            return d;
        }
        // 4.66 (Regra 73): mob morto com o personagem atordoado — o F no corpo só pode sair depois que o aviso some (atordoado, o WoW não faz nada e o loot fica no chão)
        static void Atordoado()
        {
            var corpo = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); Frame tonto;
            using (var bm = corpo.Crop(0, 0, corpo.W, corpo.H)) using (var g = Graphics.FromImage(bm)) using (var v = new SolidBrush(Color.FromArgb(208, 16, 16))) using (var am = new SolidBrush(Color.FromArgb(255, 210, 0))) using (var br = new SolidBrush(Color.White))
            using (var f1 = new Font("Arial", 20, FontStyle.Bold, GraphicsUnit.Pixel)) using (var f2 = new Font("Arial", 16, FontStyle.Bold, GraphicsUnit.Pixel))
            { g.FillRectangle(v, 865, 430, 190, 3); g.FillRectangle(v, 865, 492, 190, 3); g.DrawString("Atordoado", f1, am, 905, 440); g.DrawString("5,8 segundos", f2, br, 905, 466); tonto = Frame.FromBitmap(bm, 0, 0); }
            Rectangle cx; double seg; Ok(Vision.FindLocBanner(tonto, out cx) && GameText.ReadLoc(tonto, cx, out seg) == "hard" && !Vision.FindLocBanner(corpo, out cx), "loot: o quadro do teste não mostra o aviso de atordoado");
            {   // 4.66 (Regra 77): o aviso na tela o tempo todo, sem dar para ler os segundos, com o bot olhando a cada 0,28 s: não pode "sair" do atordoamento no meio
                Frame semSeg; using (var bm = corpo.Crop(0, 0, corpo.W, corpo.H)) using (var g = Graphics.FromImage(bm)) using (var v = new SolidBrush(Color.FromArgb(208, 16, 16))) using (var am = new SolidBrush(Color.FromArgb(255, 210, 0))) using (var f1 = new Font("Arial", 20, FontStyle.Bold, GraphicsUnit.Pixel))
                { g.FillRectangle(v, 865, 430, 190, 3); g.FillRectangle(v, 865, 492, 190, 3); g.DrawString("Atordoado", f1, am, 905, 440); semSeg = Frame.FromBitmap(bm, 0, 0); }
                List<string> log; var b = BotParado(out log); var mScan = typeof(Bot).GetMethod("ScanCc", BF); var pHard = typeof(Bot).GetProperty("HardCc", BF); mScan.Invoke(b, new object[] { semSeg }); int fora = 0;
                for (int i = 0; i < 12; i++) { Thread.Sleep(280); if (!(bool)pHard.GetValue(b, null)) fora++; mScan.Invoke(b, new object[] { semSeg }); }
                Ok(fora == 0, "atordoado 3,4 s com o aviso sempre na tela: o bot achou que passou " + fora + " vez(es) no meio"); Thread.Sleep(220); mScan.Invoke(b, new object[] { corpo }); Ok(!(bool)pHard.GetValue(b, null), "o aviso sumiu e o bot continua achando que está atordoado");
            }
            {   // 4.66: na 1ª olhada o aviso ainda está aparecendo (só as linhas vermelhas); na 2ª o texto já está lá e o bot tem de entender
                Frame nascendo; using (var bm = corpo.Crop(0, 0, corpo.W, corpo.H)) using (var g = Graphics.FromImage(bm)) using (var v = new SolidBrush(Color.FromArgb(208, 16, 16)))
                { g.FillRectangle(v, 865, 430, 190, 3); g.FillRectangle(v, 865, 492, 190, 3); nascendo = Frame.FromBitmap(bm, 0, 0); }
                List<string> log; var b = BotParado(out log); var mScan = typeof(Bot).GetMethod("ScanCc", BF); mScan.Invoke(b, new object[] { nascendo }); Thread.Sleep(220); mScan.Invoke(b, new object[] { tonto });
                Ok((bool)typeof(Bot).GetProperty("HardCc", BF).GetValue(b, null), "o aviso de atordoado foi lido enquanto aparecia e o bot não leu de novo na olhada seguinte");
            }
            var mWalk = typeof(Bot).GetMethod("ClickWalk", BF); ushort sf = (ushort)(Input.Scan(new Config().InteractKey) & 0xFF);
            foreach (var cena in new[] { new { ate = 0.0, falha = 0, nome = "sem atordoamento" }, new { ate = 2.5, falha = 0, nome = "atordoado por 2,5 s" }, new { ate = 2.5, falha = 4, nome = "atordoado por 2,5 s com o aviso sumindo por uma imagem de vez em quando" } })
            {
                List<string> log; var b = BotParado(out log); var rel = System.Diagnostics.Stopwatch.StartNew(); double f1a = -1; int nF = 0, tela = 0; var ce = cena;
                Palco.Fonte = () => rel.Elapsed.TotalSeconds < ce.ate && (ce.falha == 0 || ++tela % ce.falha != 0) ? tonto : corpo;
                typeof(Bot).GetMethod("Cap", BF).Invoke(b, null); Thread.Sleep(60); typeof(Bot).GetMethod("Cap", BF).Invoke(b, null);   // o bot já vinha olhando a tela
                Palco.Ao = (s, desce) => { if (desce && s == sf) { nF++; if (f1a < 0) f1a = rel.Elapsed.TotalSeconds; } };
                var ar = new object[] { false, false }; try { mWalk.Invoke(b, ar); } finally { Palco.Ao = null; Palco.Fonte = null; }
                Ok(nF == 1 && f1a >= ce.ate && f1a < ce.ate + 1.1, "loot, " + ce.nome + ": o F saiu " + nF + " vez(es), a primeira em " + f1a.ToString("0.0") + " s");
            }
        }

        // ---------- câmera de morte: em 22/12 21:05 o Windows escureceu a tela para pedir permissão a outro programa, duas vezes por 2 min, e a morte ficou sem vídeo ----------
        static ICollection Imagens() { return (ICollection)typeof(DeathCam).GetField("ring", BF).GetValue(null); }
        static void Passou(double segundos)   // faz de conta que o tempo passou: tudo o que a câmera já guardou fica mais velho
        {
            foreach (var s in Imagens()) { var at = s.GetType().GetField("At"); at.SetValue(s, ((DateTime)at.GetValue(s)).AddSeconds(-segundos)); }
            var ult = typeof(DeathCam).GetField("lastAt", BF); if (ult.FieldType == typeof(double)) ult.SetValue(null, (double)ult.GetValue(null) - segundos); else ult.SetValue(null, ((DateTime)ult.GetValue(null)).AddSeconds(-segundos));
        }
        static double Duracao(string mp4)   // o cabeçalho do vídeo diz quantos segundos ele tem
        {
            var b = File.ReadAllBytes(mp4); Func<int, long> n = p => (long)b[p] << 24 | (long)b[p + 1] << 16 | (long)b[p + 2] << 8 | b[p + 3];
            for (int i = 0; i < b.Length - 32; i++) if (b[i] == 'm' && b[i + 1] == 'v' && b[i + 2] == 'h' && b[i + 3] == 'd') return b[i + 4] == 0 ? n(i + 20) / (double)n(i + 16) : (n(i + 28) * 4294967296.0 + n(i + 32)) / n(i + 24);
            return -1;
        }
        static void Camera()
        {
            // a morte de 22/12, com o bot de verdade: 5 s vivo, 2 min com a tela do Windows na frente, volta já morto por 1 s, mais 2 min, volta
            Frame vivo = ComFarol(Eu(0.93, 0.69), 48.6, 51.0), morto;
            using (var bm = vivo.Crop(0, 0, vivo.W, vivo.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(26, 20, 18)))
            {
                int x0 = vivo.X(Ref.PlayerBarLeft, Anchor.Center) - 6, x1 = vivo.X(Ref.PlayerBarRight, Anchor.Center) + 6; foreach (int yy in new[] { Ref.PlayerBarY, Ref.PlayerManaY }) g.FillRectangle(br, x0, vivo.Y(yy) - 9, x1 - x0, 19);
                morto = Frame.FromBitmap(bm, 0, 0);
            }
            Ok(Vision.PlayerHp(vivo) > 0.9 && Vision.PlayerHp(morto) < 0 && Vision.PlayerMana(morto) < 0 && Vision.InterfaceOn(morto), "câmera: os quadros do teste não servem (vida " + Txt(Vision.PlayerHp(morto)) + ", mana " + Txt(Vision.PlayerMana(morto)) + ", interface " + Vision.InterfaceOn(morto) + ")");
            List<string> log; var b = BotParado(out log); Por(b, "state", RunState.Stopped); ((Config)Campo(b, "cfg")).DeathCam = true; string video = null; b.OnDeathVideo += p => video = p;
            Frame agora = vivo; Palco.Fonte = () => new Frame(agora.W, agora.H, agora.Px, 0, 0); Palco.NaFrente = true; b.Start(); Thread.Sleep(5500); int antes = Imagens().Count;
            Ok(b.State == RunState.Running && antes >= 6, "câmera: " + antes + " imagens em 5 s, bot " + b.State);
            Palco.NaFrente = false; Thread.Sleep(500); Passou(120); agora = morto; Palco.NaFrente = true; Thread.Sleep(1300);
            Palco.NaFrente = false; Thread.Sleep(500); Passou(120); Palco.NaFrente = true;
            for (int i = 0; i < 100 && b.State != RunState.Stopped; i++) Thread.Sleep(100); int ficou = Imagens().Count;
            for (int i = 0; i < 200 && video == null; i++) Thread.Sleep(100);
            string fim; lock (log) fim = log.LastOrDefault(x => x.StartsWith("Vídeo da morte salvo") || x.StartsWith("Câmera de morte")) ?? "nada no Ao vivo";
            Ok(video != null && File.Exists(video), "câmera: a morte ficou sem vídeo (" + fim + ")"); double dur = video != null ? Duracao(video) : 0, filme = 0; var campoFilme = Imagens().Cast<object>().First().GetType().GetField("Film"); if (campoFilme != null) filme = (double)campoFilme.GetValue(Imagens().Cast<object>().Last()) - (double)campoFilme.GetValue(Imagens().Cast<object>().First());
            Ok(ficou >= antes + 4, "câmera: tinha " + antes + " imagens antes de sair da frente e na hora da morte só " + ficou);
            Ok(Math.Abs(dur - filme - 4) < 1, "câmera: o vídeo tem " + dur.ToString("0.0", Inv) + " s para " + filme.ToString("0.0", Inv) + " s de imagem e dois avisos de 2 s");
            Ok(fim.Contains("Antes da morte, 4 min") && fim.Contains("(WoW fora da frente)"), "câmera: o Ao vivo não diz o que faltou: " + fim);
            if (video != null) File.Copy(video, Path.Combine(saida, "morte.mp4"), true);
            b.Stop(); b.WaitEnd(3000); Palco.Fonte = null;
            // guarda sempre os últimos 35 s, nem mais nem menos; sair da frente por um instante não vira aviso
            var ocupada = typeof(DeathCam).GetField("busy", BF); Action<double> tira = s => { Passou(s); DeathCam.Feed(vivo, null, "teste", -1); for (int i = 0; i < 200 && (int)ocupada.GetValue(null) != 0; i++) Thread.Sleep(2); };
            for (int i = 0; i < 200; i++) tira(0.25); int n = Imagens().Count; Ok(n >= 125 && n <= 142, "câmera: depois de 50 s guardou " + n + " imagens (certo: até 141)");
            tira(1.5); var gap = Imagens().Cast<object>().Last(); var campo = gap.GetType().GetField("Gap"); Ok(campo != null && (double)campo.GetValue(gap) == 0, "câmera: 1,5 s sem imagem virou aviso no vídeo");
            tira(3600); Ok(Imagens().Count >= n - 8, "câmera: 1 h de pausa apagou as imagens de antes (ficaram " + Imagens().Count + " de " + n + ")");
#if QUEDA
            Passou(10); DeathCam.Begin(); Ok(Imagens().Count >= n - 8, "câmera: parar e iniciar em 10 s apagou o filme"); Passou(50); DeathCam.Begin(); Ok(Imagens().Count == 0, "câmera: uma caçada nova começou com as imagens da outra");
#endif
            string r = null; tira(0.25); tira(0.25); DeathCam.Save(new KeyValuePair<string, LogKind>[0], null, x => r = x); for (int i = 0; i < 100 && r == null; i++) Thread.Sleep(50);
#if QUEDA
            Ok(r != null && r.StartsWith("!Câmera de morte: poucos quadros"), "câmera: com 2 imagens respondeu " + r);
#endif
        }

#if QUEDA
        // ---------- 4.79 (Regra 4): a volta ao jogo depois de uma queda do servidor ----------
        // As telas são do vídeo dele de 17/12 (queda_*.png, só no PC dele). As que nunca apareceram num vídeo (dois botões, aviso de várias linhas, conta e senha) são montadas com
        // pedaços das de verdade, nos lugares que o código da interface do WoW diz.
        static readonly Rectangle BotaoOk = new Rectangle(840, 552, 240, 44), BotaoCancelar = new Rectangle(840, 539, 240, 44);
        static Frame Tela(string nome) { Frame f; if (!abertos.TryGetValue(nome, out f)) abertos[nome] = f = Abrir(Path.Combine(dados, "quadros", nome + ".png")); return f; }
        static Frame Monta(Frame fundo, Action<int[], Action<Frame, Rectangle, int, int>, Action<Color, Rectangle>> faz)
        {
            var px = (int[])fundo.Px.Clone(); int w = fundo.W;
            faz(px, (de, r, x, y) => { for (int j = 0; j < r.Height; j++) Array.Copy(de.Px, (r.Y + j) * de.W + r.X, px, (y + j) * w + x, r.Width); },
                (cor, r) => { for (int j = r.Top; j < r.Bottom; j++) for (int i = r.Left; i < r.Right; i++) px[j * w + i] = Cor(cor.R, cor.G, cor.B); });
            return new Frame(w, fundo.H, px, 0, 0);
        }
        static Frame ContaESenha()
        {
            var rec = Tela("queda_reconectar"); var ceu = Color.FromArgb(150, 180, 190);
            return Monta(rec, (px, poe, pinta) => { pinta(ceu, new Rectangle(830, 505, 260, 75)); pinta(ceu, new Rectangle(850, 615, 220, 45)); poe(rec, new Rectangle(836, 508, 250, 64), 836, 653); });
        }
        static Frame AvisoDe(int linhas, bool cancelar = false)   // a janelinha cresce para os dois lados: cada linha a mais desce o botão 13,5 px
        {
            Frame ok = Tela("queda_aviso"), con = Tela("queda_conectando"); int dy = (int)Math.Round(13.5 * (linhas - 2));
            return Monta(cancelar ? con : ok, (px, poe, pinta) => { pinta(Color.FromArgb(20, 24, 24), new Rectangle(640, 480, 640, 130 + dy)); poe(cancelar ? con : ok, cancelar ? BotaoCancelar : BotaoOk, 840, 552 + dy); });
        }
        static Frame DoisBotoes(bool cancelar = false)
        {
            Frame ok = Tela("queda_aviso"), con = Tela("queda_conectando");
            return Monta(ok, (px, poe, pinta) => { pinta(Color.FromArgb(20, 24, 24), new Rectangle(640, 552, 640, 50)); poe(con, BotaoCancelar, 716, 552); poe(cancelar ? con : ok, cancelar ? BotaoCancelar : BotaoOk, 966, 552); });
        }
        static bool Sumiu(Frame f) { return (bool)typeof(Bot).GetMethod("ScreenGone", BF).Invoke(null, new object[] { f }); }

        static void Queda()
        {
            // 1) cada tela e o botão certo dela
            Action<string, Frame, LoginStep, int, int> eh = (nome, f, certo, x, y) =>
            {
                var v = Vision.LoginScreen(f); Ok(v.Step == certo && (x == 0 || Math.Abs(v.Center.X - x) <= 4 && Math.Abs(v.Center.Y - y) <= 4), "queda, tela " + nome + ": leu " + v.Step + " com o botão em " + v.Center.X + "," + v.Center.Y + " (certo: " + certo + (x == 0 ? "" : " em " + x + "," + y) + ")");
                Ok(Sumiu(f), "queda, tela " + nome + ": o bot acha que ainda está no jogo");
            };
            eh("aviso", Tela("queda_aviso"), LoginStep.Notice, 960, 574); eh("Reconectar", Tela("queda_reconectar"), LoginStep.Reconnect, 960, 540); eh("conectando", Tela("queda_conectando"), LoginStep.Connecting, 960, 561);
            eh("lista carregando", Tela("queda_lista"), LoginStep.List, 104, 1048); eh("personagens", Tela("queda_personagens"), LoginStep.Characters, 960, 1001); eh("carregando", Tela("queda_carregando"), LoginStep.None, 0, 0);
            eh("aviso com Mais info e Ok", DoisBotoes(), LoginStep.Notice, 1085, 574); eh("fila com dois botões", DoisBotoes(true), LoginStep.Queue, 0, 0); eh("conta e senha", ContaESenha(), LoginStep.Password, 0, 0);
            foreach (int n in new[] { 3, 4, 5, 6 }) { eh("aviso de " + n + " linhas", AvisoDe(n), LoginStep.Notice, 960, 574 + (int)Math.Round(13.5 * (n - 2))); eh("fila de " + n + " linhas", AvisoDe(n, true), LoginStep.Queue, 0, 0); }
            eh("só o Desconectar", Monta(Tela("queda_reconectar"), (px, poe, pinta) => pinta(Color.FromArgb(150, 180, 190), new Rectangle(830, 505, 260, 75))), LoginStep.None, 0, 0);
            foreach (var t in new[] { new Size(2560, 1440), new Size(1600, 900), new Size(1366, 768) })
                foreach (var c in new[] { new { n = "queda_aviso", s = LoginStep.Notice }, new { n = "queda_reconectar", s = LoginStep.Reconnect }, new { n = "queda_conectando", s = LoginStep.Connecting }, new { n = "queda_lista", s = LoginStep.List }, new { n = "queda_personagens", s = LoginStep.Characters } })
                    using (var bm = Tela(c.n).Crop(0, 0, 1920, 1080)) using (var z = new Bitmap(t.Width, t.Height)) { using (var g = Graphics.FromImage(z)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(bm, 0, 0, t.Width, t.Height); } Ok(Vision.LoginScreen(Frame.FromBitmap(z, 0, 0)).Step == c.s, "queda, " + c.n + " em " + t.Width + "x" + t.Height + ": leu " + Vision.LoginScreen(Frame.FromBitmap(z, 0, 0)).Step); }
            // 2) nenhuma foto do jogo passa por uma dessas telas, nem por "a tela do jogo sumiu"
            foreach (var p in Directory.GetFiles(Path.Combine(dados, "quadros"), "*.png").Where(z => !Path.GetFileName(z).StartsWith("queda_")))
            {
                var f = Abrir(p); if (f.W != 1920 || f.H != 1080) continue; string n = Path.GetFileName(p);
                Ok(Vision.LoginScreen(f).Step == LoginStep.None, "queda: a foto do jogo " + n + " passou pela tela " + Vision.LoginScreen(f).Step); Ok(!Sumiu(f), "queda: na foto do jogo " + n + " o bot acha que a tela sumiu");
            }
            // 3) o texto do aviso, e em quais não adianta (ou não se deve) tentar de novo — os textos oficiais do WoW em pt-BR
            var va = Vision.LoginScreen(Tela("queda_aviso")); string lido = GameText.ReadNotice(Tela("queda_aviso"), va.Button);
            Ok(lido.Contains("desconectado do servidor") && lido.Contains("WOW51900319") && ReturnPlan.WhyNot(lido) == null, "queda: leu no aviso \"" + lido + "\"");
            foreach (var s in new[] { "Você foi desconectado do servidor. (WOW51900319)", "Não foi possível conectar. Tente novamente mais tarde. Se o problema persistir, entre em contato com o suporte técnico.", "Os serviços da Blizzard estão em manutenção. Tente novamente mais tarde.",
                "O servidor de login está ocupado. Tente novamente mais tarde.", "O servidor do mundo está indisponível", "Falha no login", "Nenhum reino disponível no momento.", "Você fez tentativas de conexão demais. Tente novamente em alguns minutos.", "" })
                Ok(ReturnPlan.WhyNot(s) == null, "queda: desistiria com o aviso \"" + s + "\" (" + ReturnPlan.WhyNot(s) + ")");
            foreach (var s in new[] { "Sua conta se conectou em outro lugar. Se isso for inesperado, mude sua senha e verifique suas configurações de segurança.|outro lugar", "Não foi possível reconectar. Conecte-se novamente.|senha", "Não conseguimos conectar você com as informações utilizadas. Tente novamente.|senha",
                "Esta conta do World of Warcraft foi temporariamente suspensa.|problema na conta", "Você já usou todo o tempo pré-pago desta conta.|problema na conta", "Sua assinatura do World of Warcraft expirou.|problema na conta", "Você foi desconectado porque as informações da sua conta foram modificadas.|problema na conta",
                "Esta conta foi banida por violação ao Contrato de Termos de Uso|problema na conta", "Versão do cliente errada|atualizado", "V0ce foi desc0nectad0: sua c0nta se c0nect0u em 0utr0 1ugar|outro lugar" })
            { var c = s.Split('|'); var w = ReturnPlan.WhyNot(c[0]); Ok(w != null && w.Contains(c[1]), "queda: com o aviso \"" + c[0] + "\" devia desistir (" + c[1] + "), e respondeu \"" + (w ?? "tenta de novo") + "\""); }
            Planos();
        }

        // o plano com o tempo simulado (uma olhada a cada 0,4 s, como o bot faz): cada tela dura o que o teste diz, ou até o clique
        sealed class WowFora
        {
            public string Tela = "aviso", Texto = "Você foi desconectado do servidor. (WOW51900319)"; public double T, Desde; public readonly List<string> Cliques = new List<string>(); public readonly ReturnPlan Plano; public Action<WowFora, string> Clicou; public Action<WowFora> Passa;
            public WowFora(double espera = 0) { Plano = new ReturnPlan(espera); }
            public void Vai(string t) { Tela = t; Desde = T; }
            static readonly Dictionary<string, LoginStep> passos = new Dictionary<string, LoginStep> { { "aviso", LoginStep.Notice }, { "reconectar", LoginStep.Reconnect }, { "conectando", LoginStep.Connecting }, { "fila", LoginStep.Queue }, { "lista", LoginStep.List }, { "personagens", LoginStep.Characters }, { "senha", LoginStep.Password } };
            public string Roda(double ate)   // "voltou", "" (o tempo acabou) ou por que desistiu
            {
                for (; T < ate; T += 0.4)
                {
                    if (Passa != null) Passa(this); if (Tela == "mundo") return "voltou";
                    LoginStep p; var v = new LoginView(); if (passos.TryGetValue(Tela, out p)) { v.Step = p; v.Button = new Rectangle(850, 500 + 10 * (int)p, 220, 26); }
                    var a = Plano.Next(T, v, () => Texto); if (a == ReturnPlan.Act.GiveUp) return Plano.Why;
                    if (a == ReturnPlan.Act.Click) { string b = Plano.Button; Cliques.Add(T.ToString("0", Inv) + " " + b); Plano.Clicked(T); Clicou(this, b); }
                }
                return "";
            }
        }
        static void Planos()
        {
            // o WoW normal: Ok → Reconectar → conectando (6,6 s) → lista (1,8 s) → Entrar no mundo → carregando (8,3 s) → mundo
            Action<WowFora, string> normal = (w, b) => w.Vai(b == "Ok" || b == "Cancelar" || b == "Voltar" ? "reconectar" : b == "Reconectar" ? "conectando" : "carregando");
            Func<double, Action<WowFora>> anda = foraDoAr => w =>
            {
                double d = w.T - w.Desde;
                if (w.Tela == "conectando" && d > 6.6) w.Vai(w.T < foraDoAr ? "aviso" : "lista"); else if (w.Tela == "lista" && d > 1.8) w.Vai("personagens"); else if (w.Tela == "carregando" && d > 8.3) w.Vai("mundo");
            };
            var a = new WowFora { Clicou = normal, Passa = anda(0) }; string r = a.Roda(200);
            Ok(r == "voltou" && a.T < 26 && a.Cliques.Count == 3 && a.Cliques[0].EndsWith("Ok") && a.Cliques[1].EndsWith("Reconectar") && a.Cliques[2].EndsWith("Entrar no mundo"), "volta normal: " + r + " em " + a.T.ToString("0") + " s com os cliques " + string.Join(", ", a.Cliques.ToArray()));
            a = new WowFora { Clicou = normal, Passa = anda(20 * 60) }; r = a.Roda(3 * 3600); int rec = a.Cliques.Count(x => x.EndsWith("Reconectar"));
            Ok(r == "voltou" && a.T > 20 * 60 && a.T < 26 * 60 && rec >= 7 && rec <= 11, "servidor 20 min fora do ar: " + (r == "" ? "não voltou" : r) + " aos " + (a.T / 60).ToString("0") + " min com " + rec + " tentativas");
            a = new WowFora { Clicou = normal, Passa = anda(1e9) }; r = a.Roda(5 * 3600); rec = a.Cliques.Count(x => x.EndsWith("Reconectar"));
            Ok(r.StartsWith("tentei por 3 h") && a.T < 3 * 3600 + 60 && rec < 45, "servidor fora do ar o dia todo: \"" + r + "\" aos " + (a.T / 60).ToString("0") + " min com " + rec + " tentativas");
            bool travou = false; a = new WowFora { Clicou = normal }; a.Passa = w => { if (w.Tela == "conectando" && !travou) { if (w.Cliques.Last().EndsWith("Cancelar")) travou = true; return; } if (w.Tela == "reconectar" && w.Cliques.Last().EndsWith("Cancelar")) travou = true; anda(0)(w); }; r = a.Roda(600);
            Ok(r == "voltou" && a.Cliques.Count(x => x.EndsWith("Cancelar")) == 1 && a.T > 75 && a.T < 150, "conexão travada: " + r + " em " + a.T.ToString("0") + " s com os cliques " + string.Join(", ", a.Cliques.ToArray()));
            a = new WowFora { Clicou = (w, b) => { if (b != "Voltar") normal(w, b); }, Passa = w => { if (w.Tela == "conectando" && w.T - w.Desde > 6) w.Vai("lista"); } }; r = a.Roda(600);
            Ok(r == "a lista de personagens não abre" && a.T < 150 && a.Cliques.Count(x => x.EndsWith("Voltar")) == 1, "lista que não abre: \"" + r + "\" aos " + a.T.ToString("0") + " s");
            a = new WowFora { Clicou = (w, b) => { } }; r = a.Roda(600); Ok(r == "o aviso do WoW não fecha" && a.Cliques.Count == 5 && a.T < 40, "aviso que não fecha: \"" + r + "\" com " + a.Cliques.Count + " cliques aos " + a.T.ToString("0") + " s");
            a = new WowFora { Clicou = (w, b) => w.Vai(b == "Ok" ? "estranha" : "x") }; r = a.Roda(600); Ok(r == "apareceu uma tela que eu não conheço" && a.T > 70 && a.T < 90 && a.Cliques.Count == 1, "tela desconhecida depois do Ok: \"" + r + "\" aos " + a.T.ToString("0") + " s com " + a.Cliques.Count + " clique(s)");
            a = new WowFora { Clicou = (w, b) => w.Vai(b == "Ok" ? "senha" : "x") }; r = a.Roda(600); Ok(r.Contains("pedindo a senha") && a.T < 10 && a.Cliques.Count == 1, "tela de conta e senha: \"" + r + "\" aos " + a.T.ToString("0") + " s com " + a.Cliques.Count + " clique(s)");
            a = new WowFora { Tela = "sumiu" }; r = a.Roda(600); Ok(r == "a interface sumiu da tela" && a.T > 18 && a.T < 23 && a.Cliques.Count == 0, "tela sumiu sem aviso: \"" + r + "\" aos " + a.T.ToString("0") + " s");
            a = new WowFora { Tela = "personagens" }; r = a.Roda(600); Ok(r == "a interface sumiu da tela" && a.T < 3 && a.Cliques.Count == 0, "ele saiu para a lista de personagens: \"" + r + "\" com " + a.Cliques.Count + " clique(s)");
            a = new WowFora { Texto = "Sua conta se conectou em outro lugar." }; r = a.Roda(600); Ok(r.Contains("outro lugar") && a.Cliques.Count == 0, "conta aberta em outro lugar: \"" + r + "\" com " + a.Cliques.Count + " clique(s)");
            a = new WowFora(60) { Clicou = normal, Passa = anda(0) }; r = a.Roda(600); Ok(r == "voltou" && a.T > 75 && a.T < 95, "3ª queda em 10 min: " + r + " em " + a.T.ToString("0") + " s (tinha de esperar 60 s antes de reconectar)");
            a = new WowFora { Clicou = (w, b) => { if (b == "Reconectar") w.Vai("fila"); else normal(w, b); } }; a.Passa = w => { if (w.Tela == "fila" && w.T - w.Desde > 1800) w.Vai("lista"); else anda(0)(w); }; r = a.Roda(3 * 3600);
            Ok(r == "voltou" && a.T > 1800 && a.T < 1900 && a.Cliques.Count == 3, "fila de 30 min: " + r + " aos " + (a.T / 60).ToString("0") + " min com " + a.Cliques.Count + " cliques");
            int entradas = 0; a = new WowFora { Clicou = (w, b) => { if (b == "Entrar no mundo" && ++entradas < 3) return; normal(w, b); }, Passa = anda(0) }; r = a.Roda(600);   // o clique em "Entrar no mundo" não fez nada duas vezes
            Ok(r == "voltou" && entradas == 3 && a.T < 120, "\"Entrar no mundo\" que não responde: " + r + " aos " + a.T.ToString("0") + " s com " + entradas + " cliques nele");
            // a troca de uma tela para outra: uma olhada só não vale
            var pl = new ReturnPlan(0); var pisca = new LoginView { Step = LoginStep.Reconnect, Button = new Rectangle(840, 518, 240, 40) }; bool clicou = false;
            for (int i = 0; i < 20; i++) if (pl.Next(i * 0.4, i % 2 == 0 ? pisca : new LoginView(), () => "") == ReturnPlan.Act.Click) clicou = true; Ok(!clicou, "queda: clicou num botão que só apareceu numa olhada");
        }

        // o bot de verdade diante das telas: um WoW que só responde a cliques
        sealed class WowCaido
        {
            public string Tela = "jogo"; public readonly System.Diagnostics.Stopwatch Rel = System.Diagnostics.Stopwatch.StartNew(); public double Desde; public readonly List<string> Cliques = new List<string>(); public readonly Dictionary<string, Frame> Telas = new Dictionary<string, Frame>(); public Func<string, string> Depois; public double Conecta = 1.5, Lista = 0.8, Carrega = 2;
            public double T { get { return Rel.Elapsed.TotalSeconds; } }
            public void Vai(string t) { Tela = t; Desde = T; }
            public Frame Pinta()
            {
                lock (Cliques)
                {
                    double d = T - Desde; if (Tela == "conectando" && d > Conecta) Vai("lista"); else if (Tela == "lista" && d > Lista) Vai("personagens"); else if (Tela == "carregando" && d > Carrega) Vai("jogo");
                    var f = Telas[Tela]; return new Frame(f.W, f.H, f.Px, 0, 0);
                }
            }
            public void Clique(int x, int y)
            {
                lock (Cliques)
                {
                    Func<int, int, int, int, bool> em = (cx, cy, w, h) => Math.Abs(x - cx) <= w / 2 && Math.Abs(y - cy) <= h / 2;
                    string b = Tela == "aviso" && em(960, 574, 224, 26) ? "Ok" : Tela == "reconectar" && em(960, 540, 240, 56) ? "Reconectar" : Tela == "reconectar" && em(960, 640, 196, 28) ? "Desconectar" : Tela == "conectando" && em(960, 561, 224, 26) ? "Cancelar" : Tela == "personagens" && em(960, 1001, 220, 42) ? "Entrar no mundo" : Tela + " " + x + "," + y;
                    Cliques.Add(b); string vai = Depois == null ? null : Depois(b); if (vai == null) vai = b == "Ok" || b == "Cancelar" ? "reconectar" : b == "Reconectar" ? "conectando" : b == "Entrar no mundo" ? "carregando" : null; if (vai != null) Vai(vai);
                }
            }
        }
        // com a tela de login na frente: nem tecla, nem clique do jogo, nem ESC de "fechar menu"; quem está no meio de algo espera ela passar, ou sai pelo "morto?"
        static void Travas()
        {
            List<string> log; var b = BotParado(out log); Frame jogo = ComFarol(Eu(0.95, 0.90), 48.6, 51.0), agora = jogo; Palco.Fonte = () => new Frame(agora.W, agora.H, agora.Px, 0, 0); Palco.NaFrente = true;
            Por(b, "worker", Thread.CurrentThread); var principal = typeof(Bot).GetField("mainCap", BF);
            Func<string, object[], string> faz = (m, a) => { try { typeof(Bot).GetMethod(m, BF).Invoke(b, a); return "fez"; } catch (TargetInvocationException e) { return e.InnerException.GetType().Name; } };
            Action volta = () => { agora = jogo; Por(b, "deadSince", DateTime.MaxValue); Por(b, "escSent", false); faz("Cap", null); lock (Palco.Teclas) Palco.Teclas.Clear(); Palco.Cliques = 0; Thread.Sleep(40); };   // 40 ms: o clique confia na imagem tirada há menos de 25
            Func<int> mexeu = () => { lock (Palco.Teclas) return Palco.Teclas.Count + Palco.Cliques; };
            // uma tela de carregar com faixas vermelhas onde o Menu do jogo fica: com o jogo na tela o ESC sairia; ali, não
            Frame faixas = Monta(Tela("queda_carregando"), (px, poe, pinta) => { for (int y = Ref.GameMenuY0; y + 20 < Ref.GameMenuY1; y += 32) pinta(Color.FromArgb(120, 12, 10), new Rectangle(Ref.GameMenuX0 - 10, y, Ref.GameMenuX1 - Ref.GameMenuX0 + 20, 20)); });
            Ok(Vision.GameMenuOpen(faixas) && Sumiu(faixas), "queda: a tela de faixas vermelhas do teste não serve");
            foreach (var t in new[] { faixas, Tela("queda_troca"), Tela("queda_carregando2"), ContaESenha(), DoisBotoes(), AvisoDe(1), AvisoDe(3) })
            {
                volta(); agora = t; Por(b, "menuCheckAt", DateTime.MinValue); principal.SetValue(null, true); faz("Cap", null); principal.SetValue(null, false); Ok(mexeu() == 0, "queda, tela de passagem (parece menu: " + Vision.GameMenuOpen(t) + "): apertou " + mexeu() + " tecla(s)");
            }
            foreach (var n in new[] { "aviso", "reconectar", "conectando", "lista", "personagens", "carregando" })
            {
                volta(); agora = Tela("queda_" + n); Por(b, "menuCheckAt", DateTime.MinValue); principal.SetValue(null, true); string r = faz("Cap", null); principal.SetValue(null, false);
                Ok(r == "fez" && mexeu() == 0, "queda, tela " + n + ": o laço principal só olha, e " + r + " com " + mexeu() + " tecla(s)");
                foreach (var ato in new[] { "Cap", "Key", "ClickAt" })
                {
                    volta(); agora = Tela("queda_" + n); Por(b, "deadSince", DateTime.Now.AddSeconds(-2.2)); if (ato == "Key") Por(b, "lastFrame", agora); var t0 = DateTime.Now;
                    r = faz(ato, ato == "Cap" ? null : ato == "Key" ? new object[] { "ALT+3", 45 } : new object[] { new Point(960, 540), false, false });
                    Ok(r == "DeadSignal" && (DateTime.Now - t0).TotalSeconds < 3 && mexeu() == 0, "queda, tela " + n + ", " + ato + ": " + r + " com " + mexeu() + " tecla(s) ou clique(s)");
                }
            }
            // o servidor cai entre o ESC e o TAB (nessa tela o TAB é "Desconectar"): o TAB não sai
            volta(); Por(b, "escSent", true); agora = Tela("queda_reconectar"); string rt = faz("Key", new object[] { "TAB", 45 }); Ok(rt == "DeadSignal" && mexeu() == 0, "queda entre o ESC e o TAB: " + rt + " com " + mexeu() + " tecla(s)");
            // a tela some por 0,7 s e volta: a tecla espera e sai uma vez só, no jogo
            volta(); agora = Tela("queda_carregando"); Por(b, "lastFrame", agora); Por(b, "deadSince", DateTime.Now); bool noJogo = false; Palco.Ao = (k, desce) => { if (desce) noJogo = agora == jogo; };
            var fio = new Thread(() => { Thread.Sleep(700); agora = jogo; }); fio.Start(); rt = faz("Key", new object[] { "4", 45 }); fio.Join(); Palco.Ao = null;
            Ok(rt == "fez" && mexeu() == 1 && noJogo, "a tela sumiu por 0,7 s: " + rt + ", " + mexeu() + " tecla(s), já no jogo: " + noJogo);
            Palco.Fonte = null;
        }

        static void Queda2(int parte)   // em três partes, para rodarem ao mesmo tempo
        {
            // o jogo: a areia sem alvo, com o farol do addon desenhado no canto (é ele que diz que a interface está na tela)
            Func<double, double, Frame> jogo = (mx, my) => ComFarol(Eu(0.95, 0.90), mx, my);
            Frame aqui1 = jogo(48.6, 51.0), longe = jogo(60.2, 40.0); MapPos lugar; double dir; bool farol = Beacon.Read(aqui1, out lugar, out dir); Ok(farol && Vision.InterfaceOn(aqui1) && !Sumiu(aqui1) && Math.Abs(lugar.X - 48.6) < 0.01, "queda: o quadro do jogo do teste não serve");
            // o laço de verdade (Iniciar), com a opção desligada: para com o alarme em poucos segundos, sem clicar nem apertar nada na tela de login; com ela ligada, volta e segue
            foreach (bool ligada in new[] { false, true })
            {
                if (parte != 0) break;
                List<string> log; var b = BotParado(out log); Por(b, "state", RunState.Stopped); ((Config)Campo(b, "cfg")).AutoReconnect = ligada; string como = "queda com a opção " + (ligada ? "ligada" : "desligada"); var alarmes = new List<string>(); b.OnAlarm += m => { lock (alarmes) alarmes.Add(m); };
                var w = new WowCaido(); foreach (var n in new[] { "aviso", "reconectar", "conectando", "lista", "personagens", "carregando" }) w.Telas[n] = Tela("queda_" + n); w.Telas["jogo"] = aqui1; typeof(Bot).GetField("returnPace", BF).SetValue(null, 4.0);
                Palco.Fonte = w.Pinta; Palco.AoClicar = w.Clique; b.Start(); Thread.Sleep(6000); Ok(b.State == RunState.Running, como + ": o bot não ficou caçando antes dela (" + string.Join(" / ", log.ToArray()) + ")");
                w.Cliques.Clear(); w.Vai("aviso"); Thread.Sleep(700); lock (Palco.Teclas) Palco.Teclas.Clear(); var t0 = DateTime.Now;
                while ((DateTime.Now - t0).TotalSeconds < 20 && b.State == RunState.Running && b.Drops == 0) { if (w.Tela == "jogo") break; Thread.Sleep(20); } int teclas; lock (Palco.Teclas) teclas = Palco.Teclas.Count; double levou = (DateTime.Now - t0).TotalSeconds;
                Ok(teclas == 0, como + ": apertou " + teclas + " tecla(s) na tela de login");
                if (!ligada) lock (alarmes) Ok(b.State == RunState.Stopped && levou < 5 && w.Cliques.Count == 0 && alarmes.Count == 1 && alarmes[0] == "O WoW desconectou (a interface sumiu da tela). O bot parou.", como + ": " + b.State + " em " + levou.ToString("0.0") + " s, cliques " + w.Cliques.Count + ", alarme " + string.Join(" | ", alarmes.ToArray()));
                else
                {
                    Thread.Sleep(6000); lock (log) Ok(b.State == RunState.Running && b.Drops == 1 && alarmes.Count == 0 && log.Any(x => x.StartsWith("Voltei ao jogo sozinho")) && log.Count(x => x.StartsWith("WoW encontrado")) == 2, como + ": " + b.State + ", quedas " + b.Drops + ", passo \"" + b.Step + "\", " + string.Join(" / ", log.Skip(Math.Max(0, log.Count - 12)).ToArray()));
                    Ok(!log.Any(x => x.StartsWith("Pet morreu") || x.StartsWith("Subiu de nível") || x.StartsWith("Mob morto")), como + ": contou coisa que não houve: " + string.Join(" / ", log.Where(x => x.StartsWith("Pet morreu") || x.StartsWith("Subiu de nível") || x.StartsWith("Mob morto")).ToArray()));
                }
                b.Stop(); b.WaitEnd(3000); Palco.Fonte = null; Palco.AoClicar = null;
            }
            var nomes = new[] { "queda e volta", "conta e senha", "tela que ele não conhece", "mapa aberto por 6 s", "voltou em outro lugar", "F10 no meio", "pausa no meio", "outra janela em cima do botão", "aviso com dois botões", "conta aberta em outro lugar" };
            foreach (var cena in nomes.Where((x, i) => i % 2 + 1 == parte))
            {
                List<string> log; var b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); Por(b, "deadSince", DateTime.MaxValue);
                var alarmes = new List<string>(); var parou = new List<string>(); var avisos = new List<string>(); b.OnAlarm += m => { lock (alarmes) alarmes.Add(m); }; b.OnStopped += m => { lock (parou) parou.Add(m); }; b.OnAlert += m => { lock (avisos) avisos.Add(m); };
                var w = new WowCaido(); foreach (var n in new[] { "aviso", "reconectar", "conectando", "lista", "personagens", "carregando" }) w.Telas[n] = Tela("queda_" + n); w.Telas["jogo"] = aqui1; w.Telas["senha"] = ContaESenha();
                w.Telas["estranha"] = Monta(Tela("queda_carregando"), (px, poe, pinta) => pinta(Color.FromArgb(40, 60, 90), new Rectangle(0, 0, 1920, 1080)));
                if (cena == "conta e senha") w.Depois = q => q == "Ok" ? "senha" : null; if (cena == "tela que ele não conhece") w.Depois = q => q == "Ok" ? "estranha" : null;
                if (cena == "aviso com dois botões") { w.Telas["aviso"] = DoisBotoes(); w.Depois = q => { if (!q.StartsWith("aviso ")) return null; var c = q.Substring(6).Split(','); int x = int.Parse(c[0]), y = int.Parse(c[1]); return x > 975 && x < 1200 && y > 560 && y < 590 ? "reconectar" : null; }; }
                if (cena == "voltou em outro lugar") w.Telas["mapa"] = Tela("queda_carregando"); if (cena == "mapa aberto por 6 s") w.Telas["mapa"] = Tela("queda_carregando");
                if (cena == "conta aberta em outro lugar") w.Telas["aviso"] = Monta(AvisoDe(2), (px, poe, pinta) => { }); bool outro = cena == "conta aberta em outro lugar";
                if (outro) using (var bm = w.Telas["aviso"].Crop(0, 0, 1920, 1080)) { using (var g = Graphics.FromImage(bm)) using (var fo = new Font("Arial", 15, FontStyle.Regular, GraphicsUnit.Pixel)) using (var br = new SolidBrush(Color.FromArgb(255, 210, 0))) { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.DrawString("Sua conta se conectou em outro lugar.", fo, br, 820, 510); } w.Telas["aviso"] = Frame.FromBitmap(bm, 0, 0); }
                Palco.Fonte = w.Pinta; Palco.AoClicar = w.Clique; Palco.Dono = true; lock (Palco.Teclas) Palco.Teclas.Clear(); Palco.NaFrente = true;
                typeof(Bot).GetField("returnPace", BF).SetValue(null, cena == "tela que ele não conhece" ? 12.0 : 4.0);
                b.Kills = 37; b.Xp = 9100; Por(b, "lastPos", (MapPos?)lugar); typeof(Bot).GetMethod("Cap", BF).Invoke(b, null); bool rodava = true;
                // a caçada de verdade, começando já no laço (sem o Iniciar, que prepara o jogo)
                bool mapa = cena == "mapa aberto por 6 s" || cena == "voltou em outro lugar"; w.Vai(mapa ? "mapa" : "aviso"); string r = "?"; int teclas = 0;
                var fio = new Thread(() =>
                {
                    try
                    {
                        Por(b, "worker", Thread.CurrentThread); Por(b, "deadSince", DateTime.Now.AddSeconds(-3.1)); r = (string)typeof(Bot).GetMethod("Reconnect", BF).Invoke(b, null) ?? "voltou";
                    }
                    catch (TargetInvocationException e) { r = e.InnerException.GetType().Name; } finally { rodava = false; }
                }) { IsBackground = true };
                fio.Start();
                var t0 = DateTime.Now; bool mexeu = false; double limite = 25; TimeSpan antes = TimeSpan.Zero;
                while (rodava && (DateTime.Now - t0).TotalSeconds < limite)
                {
                    double t = (DateTime.Now - t0).TotalSeconds;
                    if (!mexeu && mapa && t > 3) { mexeu = true; if (cena == "voltou em outro lugar") w.Telas["jogo"] = longe; w.Vai("jogo"); }
                    if (!mexeu && cena == "F10 no meio" && t > 2.5) { mexeu = true; b.Stop(); }
                    if (!mexeu && cena == "pausa no meio" && t > 1.6) { mexeu = true; b.Pause(); Thread.Sleep(400); int n = w.Cliques.Count; Thread.Sleep(2500); Ok(w.Cliques.Count == n, "queda, pausado: o bot clicou " + (w.Cliques.Count - n) + " vez(es)"); b.Resume(); limite += 4; }
                    if (cena == "outra janela em cima do botão") Palco.Dono = t > 5;
                    if (cena == "outra janela em cima do botão" && t > 4.5 && t < 5) Ok(w.Cliques.Count == 0, "queda: clicou com outra janela em cima do botão");
                    Thread.Sleep(20);
                }
                lock (Palco.Teclas) teclas = Palco.Teclas.Count; string cl = string.Join(", ", w.Cliques.ToArray());
                Ok(!rodava, "queda, " + cena + ": não terminou em " + limite + " s (passo \"" + b.Step + "\", cliques " + cl + ")"); Ok(teclas == 0, "queda, " + cena + ": apertou " + teclas + " tecla(s)"); Ok(!cl.Contains("Desconectar"), "queda, " + cena + ": clicou em Desconectar");
                bool volta = cena == "queda e volta" || cena == "pausa no meio" || cena == "outra janela em cima do botão" || cena == "aviso com dois botões";
                if (volta)
                {
                    Ok(r == "voltou" && b.Drops == 1 && b.Kills == 37 && b.Xp == 9100 && (bool)Campo(b, "reInit"), "queda, " + cena + ": " + r + ", quedas " + b.Drops + ", mobs " + b.Kills + ", EXP " + b.Xp);
                    Ok(w.Cliques.Count == 3 && w.Cliques[1] == "Reconectar" && w.Cliques[2] == "Entrar no mundo", "queda, " + cena + ": cliques " + cl); lock (avisos) Ok(avisos.Count(x => x.StartsWith("Queda:")) == 1, "queda, " + cena + ": avisos " + string.Join(" | ", avisos.ToArray()));
                    Ok(b.Elapsed.TotalSeconds < 3, "queda, " + cena + ": o tempo fora do jogo contou na caçada (" + b.Elapsed.TotalSeconds.ToString("0") + " s)");
                    if (cena == "outra janela em cima do botão") lock (log) Ok(log.Any(x => x.StartsWith("Tem outra janela na frente")), "queda: não avisou da janela em cima do botão");
                }
                else if (cena == "conta e senha") Ok(r.Contains("pedindo a senha") && cl == "Ok", "queda, conta e senha: \"" + r + "\", cliques " + cl);
                else if (cena == "tela que ele não conhece") Ok(r == "apareceu uma tela que eu não conheço" && cl == "Ok", "queda, tela desconhecida: \"" + r + "\", cliques " + cl);
                else if (outro) Ok(r.Contains("outro lugar") && cl == "", "queda, conta em outro lugar: \"" + r + "\", cliques " + cl + ", log " + string.Join(" / ", log.Where(x => x.StartsWith("Aviso do WoW")).ToArray()));
                else if (cena == "F10 no meio") Ok(r == "StopSignal" && b.State == RunState.Stopped, "queda, F10 no meio: " + r);
                else if (cena == "mapa aberto por 6 s") Ok(r == "voltou" && b.Drops == 0 && cl == "" && !(bool)Campo(b, "reInit") && avisos.Count == 0, "mapa aberto por 6 s: " + r + ", quedas " + b.Drops + ", cliques " + cl);
                else if (cena == "voltou em outro lugar") Ok(r.Contains("outro lugar") && cl == "", "a tela sumiu e ele apareceu em outro lugar: \"" + r + "\"");
                try { b.Stop(); } catch { } Palco.Fonte = null; Palco.AoClicar = null; Palco.Dono = true; Palco.NaFrente = true; Thread.Sleep(100);
            }
        }
#endif

        // ---------- 4.73 (Regra 103): o corpo que o bot largou no meio do loot ----------
        // um WoW que só tem o que importa para o loot: as minhas barras, o quadro do alvo (nada, um corpo ou um mob vivo) e o chat, onde a linha do saque entra 1,1 s depois do F
        sealed class WowCorpo
        {
            readonly Dictionary<string, Frame> telas = new Dictionary<string, Frame>(), fundos = new Dictionary<string, Frame>(); readonly List<NoChat> linhas; readonly List<int[]> saque; readonly Frame areia; double loot = -1;
            public readonly System.Diagnostics.Stopwatch Rel = System.Diagnostics.Stopwatch.StartNew(); public double T { get { return Rel.Elapsed.TotalSeconds; } }
            public string Alvo = "corpo", Ultimo = "corpo"; public Func<double, double> Vida = t => 0.70; public Func<string, bool> TemLoot = a => a == "corpo"; public Action<int> DepoisDoF = n => { };
            public readonly List<double> F = new List<double>(), G = new List<double>(); public readonly List<string> FEm = new List<string>();
            public WowCorpo()
            {
                areia = Abrir(Path.Combine(dados, "quadros", "areia_sem_alvo.png")); saque = LinhaChat(areia, 1025); linhas = new List<NoChat> { new NoChat { P = LinhaChat(areia, 989), T = -40 }, new NoChat { P = saque, T = -38 } };
                fundos[""] = areia; fundos["corpo"] = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); fundos["vivo"] = Testes.Alvo(1.0);
                ushort sf = (ushort)(Input.Scan(new Config().InteractKey) & 0xFF), sg = (ushort)(Input.Scan(new Config().LastTargetKey) & 0xFF), se = (ushort)(Input.Scan("ESC") & 0xFF);
                Palco.Ao = (s, desce) =>
                {
                    if (!desce) return;
                    lock (F)
                    {
                        if (s == sf) { F.Add(T); FEm.Add(Alvo); if (TemLoot(Alvo)) { loot = T + 1.1; TemLoot = a => false; } DepoisDoF(F.Count); }
                        else if (s == sg) { G.Add(T); Alvo = Ultimo; }
                        else if (s == se) Alvo = "";
                    }
                };
                Palco.Fonte = Tela;
            }
            Frame Tela()
            {
                lock (F)
                {
                    double t = T; if (loot >= 0 && t >= loot) { linhas.Add(new NoChat { P = saque, T = loot }); loot = -1; }
                    int v = (int)Math.Round(Vida(t) * 100); string k = Alvo + v; Frame f; if (!telas.TryGetValue(k, out f)) telas[k] = f = Eu(v / 100.0, 0.60, fundos[Alvo]);
                    return TelaChat((int[])f.Px.Clone(), areia, new Point(100, 300), 1, linhas, t);
                }
            }
        }
        static void Largado()
        {
            if (!WinOcr.Available) { Ok(false, "loot: o leitor de texto do Windows não está ligado — não deu para testar"); return; }
            var mLoot = typeof(Bot).GetMethod("Loot", BF); var mIdle = typeof(Bot).GetMethod("Idle", BF); var mCap = typeof(Bot).GetMethod("Cap", BF);
            foreach (var cena in new[] { "o último golpe", "vida baixa e o F já dado", "um mob vivo no lugar do corpo", "outro mob morreu depois", "corpo vazio", "vida em 42%", "largado com o loot chegando" })
            {
                List<string> log; var b = BotParado(out log); var cf = (Config)Campo(b, "cfg"); cf.ClickMoveLoot = true; cf.AutoLoot = true; cf.AutoBuff = false; cf.KeyStone = ""; cf.OnlyDefend = true; Por(b, "deadSince", DateTime.MaxValue);
                var w = new WowCorpo(); Func<string> tudo = () => { lock (log) return " [" + string.Join(" | ", log.ToArray()) + "] F em " + string.Join(", ", w.F.Select((z, i) => z.ToString("0.0", Inv) + " (" + (w.FEm[i] == "" ? "sem alvo" : w.FEm[i]) + ")").ToArray()); };
                Func<string, bool> disse = s => { lock (log) return log.Any(z => z.StartsWith(s)); }; Func<int> falta = () => (int)Campo(b, "lootPending");
                Action<double, Func<bool>> parado = (seg, ate) => { double fim = w.T + seg; while (w.T < fim && !ate()) { mIdle.Invoke(b, new[] { mCap.Invoke(b, null) }); Thread.Sleep(40); } };
                double tomba = cena == "vida em 42%" || cena == "largado com o loot chegando" ? 0.42 : cena == "um mob vivo no lugar do corpo" ? 0.85 : 0.58; double ate2 = cena == "um mob vivo no lugar do corpo" ? 2 : 3.2;   // perde 2% a cada 0,5 s, de 0,3 s até ate2 segundos depois da morte
                bool apanha = cena != "corpo vazio" && cena != "outro mob morreu depois"; double de = cena == "vida baixa e o F já dado" ? 1.35 : 0.3;
                w.Vida = t => !apanha || t < de ? tomba : tomba - 0.02 * (Math.Floor((Math.Min(t, ate2) - de) / 0.5) + 1);
                if (cena == "corpo vazio" || cena == "vida em 42%") w.TemLoot = a => false;   // em 42% ele larga o corpo e luta: o loot desse F não sai
                if (cena == "o último golpe") w.TemLoot = a => a == "corpo" && w.T > 2.2;   // 22/12: a morte foi dada 2 s antes da hora e o urso ainda bateu: o 1º F não pega nada
                if (cena == "um mob vivo no lugar do corpo") { w.TemLoot = a => false; w.DepoisDoF = n => { if (n == 1) { w.Alvo = w.Ultimo = "vivo"; } }; }
                for (int i = 0; i < 3; i++) { mCap.Invoke(b, null); Thread.Sleep(30); }
                w.Rel.Restart(); b.Kills = 1; Por(b, "killAt", DateTime.Now); foreach (var h in new[] { "meHist", "petHist" }) ((IList)Campo(b, h)).Clear(); Por(b, "lastMeHit", DateTime.MinValue); Por(b, "lastPetHit", DateTime.MinValue);
                if (cena == "outro mob morreu depois")
                {   // o corpo que ficou é o do 1º mob; o último inimigo (o que o G seleciona) já foi saqueado
                    var mDeixa = typeof(Bot).GetMethod("LeaveCorpse", BF); if (mDeixa != null) mDeixa.Invoke(b, new object[] { false }); else Por(b, "lootPending", 1);
                    b.Kills = 2; w.TemLoot = a => a == ""; Por(b, "killAt", DateTime.Now.AddSeconds(-20)); parado(12, () => falta() == 0);
                    Ok(disse("Pegou 1 loot(s)") && w.FEm.Count == 1 && w.FEm[0] == "" && falta() == 0, "loot, " + cena + ": não pegou o corpo que tinha ficado" + tudo()); continue;
                }
                mLoot.Invoke(b, new object[] { null }); int fs = w.F.Count, ficou = falta();
                if (cena == "corpo vazio") { Ok(ficou == 0 && fs == 2, "loot, " + cena + ": devia dar 2 F e seguir" + tudo()); continue; }
                if (cena == "vida baixa e o F já dado") { Ok(ficou == 0 && fs == 1 && disse("Loot pego"), "loot, " + cena + ": largou o corpo com o loot chegando" + tudo()); continue; }
                Ok(ficou == 1 && fs <= 1, "loot, " + cena + ": o corpo largado não ficou anotado (" + ficou + " para depois, " + fs + " F)" + tudo());
                if (cena == "largado com o loot chegando")
                {   // o F já tinha saído: a linha do saque entra no chat depois que ele largou, e o corpo não precisa de volta
                    double z = w.T; while (w.T < z + 4 && falta() > 0) { mCap.Invoke(b, null); Thread.Sleep(40); }
                    Ok(falta() == 0 && w.F.Count == 1, "loot, " + cena + ": o loot entrou e mesmo assim ficou um corpo para buscar" + tudo()); continue;
                }
                if (cena == "um mob vivo no lugar do corpo") { w.Alvo = ""; w.Ultimo = "corpo"; b.Kills = 2; }   // lutei com ele e ele morreu: o G agora acha o corpo dele, já saqueado
                string onde = cena == "um mob vivo no lugar do corpo" ? "" : "corpo"; w.TemLoot = a => a == onde; w.DepoisDoF = n => { }; if (cena == "vida em 42%") w.Vida = t => 0.50; double calmo = w.T; parado(14, () => falta() == 0);
                Ok(disse("Pegou 1 loot(s)") && w.FEm[w.FEm.Count - 1] == onde && falta() == 0, "loot, " + cena + ": não voltou para pegar o corpo em " + (w.T - calmo).ToString("0.0", Inv) + " s" + tudo());
            }
            Palco.Ao = null; Palco.Fonte = null;
        }

        // ---------- 4.74 (Regra 102): o aviso "Você recebeu: …" do WoW parado na frente das barras ----------
        // aviso_item.png = o aviso da foto de 22/12 14:36:12 (item azul); entra = o quanto dele já apareceu (ele nasce e some aos poucos)
        static Frame ComAviso(Frame o, double entra = 1)
        {
            Frame a; if (!abertos.TryGetValue("aviso_item", out a)) abertos["aviso_item"] = a = Abrir(Path.Combine(dados, "quadros", "aviso_item.png"));
            var px = (int[])o.Px.Clone(); Func<int, int, double> mistura = (de, para) => de + (para - de) * entra;
            for (int y = 0; y < a.H; y++) for (int x = 0; x < a.W; x++)
                {
                    int i = (846 + y) * o.W + 834 + x, c = px[i], n = a.Px[y * a.W + x];
                    px[i] = Cor(mistura(Frame.R(c), Frame.R(n)), mistura(Frame.G(c), Frame.G(n)), mistura(Frame.B(c), Frame.B(n)));
                }
            return new Frame(o.W, o.H, px, 0, 0);
        }
        static void Aviso()
        {
            var mCobre = typeof(Vision).GetMethod("BarsCovered", BF); Func<Frame, bool> tapado = f => mCobre != null && (bool)mCobre.Invoke(null, new object[] { f });
            // sem o aviso nunca diz que tem (55 fotos dele); com o aviso em cima da mesma foto, diz — menos nas que vieram de vídeo, onde a cor da moldura já não é exata
            int certas = 0, fotos = 0;
            foreach (var p in Directory.GetFiles(Path.Combine(dados, "quadros"), "*.png").Where(z => !z.EndsWith("aviso_item.png")))
            {
                var f = Abrir(p); if (f.W != 1920 || f.H != 1080) continue; fotos++;
                Ok(!tapado(f), "aviso do WoW: viu um aviso que não existe em " + Path.GetFileName(p)); if (tapado(ComAviso(f))) certas++;
            }
            Ok(certas >= 36, "aviso do WoW: com ele na frente, percebeu só em " + certas + " de " + fotos + " fotos");
            // 4.76 (Regra 110): a dica "Você tem pontos de talento não gastos." (recorte da tela dele de 22/12 15:58:24, nível 52) abre embaixo das barras e não cobre nenhuma
            {
                var dica = Abrir(Path.Combine(dados, "quadros", "dica_talentos.png")); var areia = Abrir(Path.Combine(dados, "quadros", "areia_sem_alvo.png")); var px = (int[])areia.Px.Clone();
                for (int y = 0; y < dica.H; y++) Array.Copy(dica.Px, y * dica.W, px, (836 + y) * areia.W + 700, dica.W);
                var comDica = new Frame(areia.W, areia.H, px, 0, 0); Ok(!tapado(comDica) && Math.Abs(Vision.PlayerHp(comDica) - 0.87) < 0.03, "a dica dos pontos de talento embaixo das barras passou por aviso na frente delas (vida " + Txt(Vision.PlayerHp(comDica)) + ")");
                Ok(tapado(ComAviso(comDica)), "aviso do WoW: com a dica dos pontos de talento embaixo, não percebeu o aviso na frente das barras");
            }
            // 4.77 (Regra 114): a janelinha com "Aceitar" e "Cancelar" (recorte da tela dele de 22/12 16:44:58, na estalagem; a do convite de grupo e a do duelo têm os mesmos botões) não tem mob
            foreach (var q in new[] { "areia_sem_alvo", "alvo_cheio_3", "neve_sol", "dois_mobs_1" })
            {
                var jan = Abrir(Path.Combine(dados, "quadros", "janela_aceitar.png")); var b0 = Abrir(Path.Combine(dados, "quadros", q + ".png")); var px = (int[])b0.Px.Clone();
                for (int y = 0; y < jan.H; y++) Array.Copy(jan.Px, y * jan.W, px, (137 + y) * b0.W + 801, jan.W);
                var com = new Frame(b0.W, b0.H, px, 0, 0); Func<Frame, string> barras = z => string.Join(" ", Vision.FindNameplates(z).Select(n => n.FullCx + "," + n.Cy).ToArray());
                Ok(barras(com) == barras(b0) && !Vision.ErrorText(com), "a janelinha do WoW com Aceitar e Cancelar em cima de " + q + ": barras de mob [" + barras(com) + "] e sem ela [" + barras(b0) + "], aviso vermelho " + Vision.ErrorText(com));
            }

            // o bot olhando a tela: vida 95%, mana 60%, pet inteiro; o aviso fica 5 s e some aos poucos no último segundo
            var mCap = typeof(Bot).GetMethod("Cap", BF); var fundo = Abrir(Path.Combine(dados, "quadros", "areia_sem_alvo.png")); var limpa = Eu(0.95, 0.60, fundo); double pet0 = Vision.PetHp(limpa); Ok(pet0 > 0.95, "aviso do WoW: o quadro do teste não serve (pet " + Txt(pet0) + ")");
            var some = Enumerable.Range(0, 11).Select(i => ComAviso(limpa, i / 10.0)).ToArray(); var caiu = Enumerable.Range(0, 6).Select(i => ComAviso(Eu(0.95 - 0.10 * i, 0.60, fundo))).ToArray(); var troca = Eu(0.83, 0.75, fundo); var trocou = ComAviso(troca);
            foreach (var cena in new[] { "5 s de aviso", "apanhando de verdade atrás do aviso", "aviso que não sai mais", "aviso desde o começo", "Conversão de Vida atrás do aviso" })
            {
                List<string> log; var b = BotParado(out log); Por(b, "deadSince", DateTime.MaxValue); double piorVida = 0, piorMana = 0, piorPet = 0, vida = -1; bool atacado = false, semPet = false; int avisou = 0; var rel = System.Diagnostics.Stopwatch.StartNew(); double ini = cena == "aviso desde o começo" ? 0 : 0.6;
                Palco.Fonte = () =>
                {
                    double t = rel.Elapsed.TotalSeconds - ini; if (t < 0) return limpa;
                    if (cena == "apanhando de verdade atrás do aviso") return caiu[Math.Min(5, (int)(t / 0.4))];
                    if (cena == "aviso que não sai mais") return some[10];
                    if (cena == "Conversão de Vida atrás do aviso") return t < 0.8 ? some[10] : t < 1.5 ? trocou : troca;
                    return t < 0.2 ? some[(int)(t * 50)] : t < 4 ? some[10] : t < 5 ? some[(int)((5 - t) * 10)] : limpa;
                };
                double ate = cena == "5 s de aviso" ? 6.5 : 3;
                while (rel.Elapsed.TotalSeconds < ate)
                {
                    if (cena == "aviso que não sai mais" && rel.Elapsed.TotalSeconds > 1.5 && mCobre != null) Por(b, "barsSeenAt", DateTime.Now.AddSeconds(-20));
                    mCap.Invoke(b, null); var s = b.Snap; vida = s.Hp; piorVida = Math.Max(piorVida, Math.Abs(s.Hp - 0.95)); piorMana = Math.Max(piorMana, Math.Abs(s.Mana - 0.60)); piorPet = Math.Max(piorPet, Math.Abs(s.PetHp - pet0));
                    atacado |= (DateTime)Campo(b, "lastMeHit") > DateTime.MinValue || (DateTime)Campo(b, "lastPetHit") > DateTime.MinValue; semPet |= (DateTime)Campo(b, "petMissingSince") < DateTime.MaxValue; Thread.Sleep(35);
                }
                lock (log) avisou = log.Count(z => z.StartsWith("Aviso de item")); string li = " (vida errou até " + Txt(piorVida) + ", mana " + Txt(piorMana) + ", pet " + Txt(piorPet) + "; avisou " + avisou + "×)";
                if (cena == "5 s de aviso") { Ok(piorVida < 0.03 && piorMana < 0.03 && piorPet < 0.05, cena + ": leu errado as barras atrás dele" + li); Ok(!atacado, cena + ": achou que estava apanhando" + li); Ok(!semPet, cena + ": achou que o pet tinha sumido" + li); Ok(avisou == 1, cena + ": devia contar no Ao vivo uma vez" + li); }
                else if (cena == "apanhando de verdade atrás do aviso") Ok(atacado && Math.Abs(vida - 0.45) < 0.03, cena + ": não viu a vida cair para 45% (leu " + Txt(vida) + ")" + li);
                else if (cena == "aviso que não sai mais") Ok(vida < 0.80, cena + ": continuou com a leitura velha depois de 12 s (vida " + Txt(vida) + ")");
                else if (cena == "Conversão de Vida atrás do aviso") Ok(!atacado && Math.Abs(vida - 0.83) < 0.03, cena + ": achou que era golpe (vida " + Txt(vida) + ")" + li);
                else Ok(vida > 0.55, cena + ": quebrou sem ter leitura de antes (vida " + Txt(vida) + ")" + li);
            }
            Palco.Fonte = null;
        }

        // ---------- 4.69: chão da cor do que o bot procura na tela, barra de mob na beirada da área e mob que morreu fora da luta ----------
        // uma tela só de chão: faixas deitadas das duas cores (como as camadas de pedra dos cânions), com um pouco de variação; e os pedaços de fotos dele colados em cima
        static Frame ChaoDe(Color a, Color b, params KeyValuePair<string, Rectangle>[] pedacos)
        {
            var px = new int[1920 * 1080]; var g = new Random(7);
            for (int y = 0; y < 1080; y++) for (int x = 0; x < 1920; x++)
                {
                    var c = Math.Sin(y * 2 * Math.PI / 38 + 0.6 * Math.Sin(x / 90.0)) > 0 ? a : b; double k = 0.94 + 0.12 * g.NextDouble();
                    px[y * 1920 + x] = Cor(Math.Min(255, c.R * k), Math.Min(255, c.G * k), Math.Min(255, c.B * k));
                }
            foreach (var p in pedacos)
            {
                Frame o; if (!abertos.TryGetValue(p.Key, out o)) abertos[p.Key] = o = Abrir(Path.Combine(dados, "quadros", p.Key + ".png"));
                for (int y = p.Value.Top; y < p.Value.Bottom; y++) Array.Copy(o.Px, y * 1920 + p.Value.Left, px, y * 1920 + p.Value.Left, p.Value.Width);
            }
            return new Frame(1920, 1080, px, 0, 0);
        }
        static Frame ComMenu(Frame f)   // o Menu do jogo aberto: fundo escuro e 12 botões vermelhos puros (vermelho 36 vezes o verde ou mais nos botões do WoW dele)
        {
            using (var bm = f.Crop(0, 0, f.W, f.H)) using (var g = Graphics.FromImage(bm)) using (var br = new SolidBrush(Color.FromArgb(122, 3, 2)))
            { g.FillRectangle(Brushes.Black, 850, 290, 220, 490); for (int i = 0; i < 12; i++) g.FillRectangle(br, 866, 310 + 38 * i, 188, 24); return Frame.FromBitmap(bm, 0, 0); }
        }
        // ---------- os ícones das magias em cima do mob (Regra 88) ----------
        // o desenho da Ruína da Agonia que ficou guardado no PC dele em 22/12 04:08 (cor de cada pedaço do ícone): fica a 0,06–0,10 do de verdade
        const string RuinaTorta = "0.528;0.1906;0.2811;0.6635;0.2362;0.1;0.4375;0.3517;0.2107;0.5074;0.3052;0.1872;0.5013;0.1877;0.3108;0.3564;0.3389;0.3046;0.3683;0.3519;0.2796;0.3759;0.334;0.2898;" +
            "0.5878;0.1209;0.291;0.3586;0.3408;0.3004;0.3539;0.3432;0.3026;0.3385;0.3326;0.3287;0.5345;0.1819;0.2833;0.4326;0.3234;0.2437;0.3387;0.3314;0.3297;0.403;0.3232;0.2736";
        // a mesma foto só com alguns dos ícones, na ordem dada ("0,2" = sem o do meio); o resto da fileira vira o chão que está à direita dela
        static Frame SoIcones(Frame f, params int[] quais)
        {
            var px = (int[])f.Px.Clone(); int w = f.W;
            for (int y = 722; y < 752; y++) for (int k = 0; k < 5; k++) for (int i = 0; i < 24; i++) px[y * w + 1185 + 24 * k + i] = k < quais.Length ? f.Px[y * w + 1185 + 24 * quais[k] + i] : f.Px[y * w + 1290 + i];
            return new Frame(f.W, f.H, px, 0, 0);
        }
        static void Icones()
        {
            var fotos = new[] { "conjurando_1", "conjurando_2", "conjurando_3", "debuffs_areia", "noite_areia_clara", "noite_icones", "noite_mob_comum" }.ToDictionary(n => n, n => Abrir(Path.Combine(dados, "quadros", n + ".png")));
            var bom = Vision.TargetDebuffSigs(fotos["noite_icones"]); var torta = RuinaTorta.Split(';').Select(v => double.Parse(v, Inv)).ToArray(); var teclas = new[] { "4", "3", "2" };
            List<string> log; var b = BotParado(out log); var sig = ((Learning)Campo(b, "learn")).DebuffSig; var mFalta = typeof(Bot).GetMethod("MissingKeys", BF); var mPegou = typeof(Bot).GetMethod("Landed", BF);
            Action<double[]> guarda = tres => { sig.Clear(); sig["4"] = bom[0]; sig["3"] = tres; sig["2"] = bom[2]; lock (log) log.Clear(); };
            Func<Frame, string> falta = f => string.Join(",", ((List<string>)mFalta.Invoke(b, new object[] { Vision.TargetDebuffSigs(f) })).ToArray());
            foreach (var par in fotos)
            {
                var f = par.Value; string n = par.Key;
                // com os três no mob não falta nenhum, nem com o desenho guardado torto (na 4.69 a Ruína "sumia" e era tacada de novo)
                guarda(bom[1]); Ok(falta(f) == "", n + ", desenho certo: disse que falta " + falta(f)); guarda(torta); Ok(falta(f) == "", n + ", desenho torto: disse que falta " + falta(f));
                // um que saiu mesmo continua sendo visto
                guarda(bom[1]); for (int k = 0; k < 3; k++) { var g = SoIcones(f, Enumerable.Range(0, 3).Where(z => z != k).ToArray()); Ok(falta(g) == teclas[k], n + " sem o " + teclas[k] + ": disse que falta " + falta(g)); }
                guarda(torta); Ok(falta(SoIcones(f, 0, 2)) == "3", n + ", desenho torto, sem o 3: disse que falta " + falta(SoIcones(f, 0, 2)));

                // acabou de tacar o 3 e o ícone apareceu: o desenho torto é trocado pelo que está na tela, e o certo fica como está
                var antes = Vision.TargetDebuffSigs(SoIcones(f, 0)); var tela = SoIcones(f, 0, 1); var agora = Vision.TargetDebuffSigs(tela); Palco.Fonte = () => tela;
                guarda(torta); bool ok = (bool)mPegou.Invoke(b, new object[] { "3", antes, agora }); double d = Vision.SigDist(sig["3"], agora[1]);
                Ok(ok && d < 0.02, n + ": tacou a Ruína com o desenho torto guardado: pegou " + ok + ", o guardado ficou a " + Txt(d) + " do que está no mob"); Ok(falta(f) == "" && log.Count == 1, n + ": depois de acertar o desenho ainda falta " + falta(f) + " (" + log.Count + " linhas no registro)");
                guarda(bom[1]); ok = (bool)mPegou.Invoke(b, new object[] { "3", antes, agora }); Ok(ok && sig["3"] == bom[1] && log.Count == 0, n + ": o desenho certo foi trocado à toa");
                // um ícone que só uma olhada viu (a borda lida errado por um instante) não vira o desenho guardado
                var outra = SoIcones(f, 0, 2); Palco.Fonte = () => outra;
                guarda(torta); mPegou.Invoke(b, new object[] { "3", antes, agora }); Ok(sig["3"] == torta, n + ": guardou um ícone que a olhada seguinte não viu");
                sig.Remove("3"); ok = (bool)mPegou.Invoke(b, new object[] { "3", antes, agora }); Ok(!sig.ContainsKey("3"), n + ": aprendeu um ícone que a olhada seguinte não viu");
                Palco.Fonte = null;
            }
            // outra magia no lugar da Maldição (o Medo), com o Drenar Vida ao lado: a Maldição está faltando mesmo
            var medo = Abrir(Path.Combine(dados, "quadros", "pet_nivel50.png")); guarda(bom[1]); Ok(falta(medo) == "2", "Medo no lugar da Maldição: disse que falta " + falta(medo)); guarda(torta); Ok(falta(medo).Contains("2"), "Medo no lugar da Maldição, desenho torto: disse que falta " + falta(medo));
        }

        static void Chao()
        {
            Func<string, int, int, int, int, KeyValuePair<string, Rectangle>> peca = (n, x, y, w, h) => new KeyValuePair<string, Rectangle>(n, new Rectangle(x, y, w, h));
            // cores medidas nas fotos dele: pedra de Durotar, terra de Mil Agulhas, chão de Orgrimmar; e a grama
            var rocha = Color.FromArgb(170, 70, 20); var rocha2 = Color.FromArgb(120, 74, 52); var terra = Color.FromArgb(75, 39, 22); var terra2 = Color.FromArgb(96, 52, 43); var grama = Color.FromArgb(60, 132, 34); var grama2 = Color.FromArgb(44, 96, 26);
            var alvo = peca("alvo_cheio_1", 1172, 672, 220, 72); var corpo = peca("corpo_1", 1172, 672, 220, 72);

            // Regra 84: sem alvo, o chão vermelho ou verde não é quadro de alvo nem vida de alvo; com alvo, o quadro e a vida continuam sendo lidos em cima dele
            foreach (var c in new[] { new { n = "pedra vermelha", a = rocha, b = rocha2 }, new { n = "terra vermelha", a = terra, b = terra2 }, new { n = "grama", a = grama, b = grama2 }, new { n = "neve", a = Color.FromArgb(226, 232, 240), b = Color.FromArgb(196, 206, 222) } })
            {
                var so = ChaoDe(c.a, c.b); double v = Vision.TargetHp(so);
                Ok(!Vision.TargetFramePresent(so) && !Vision.TargetFrameReal(so) && !Vision.TargetCorpseFrame(so) && v <= 0, c.n + " sem alvo: quadro do alvo " + (Vision.TargetFramePresent(so) ? "sim" : "não") + ", corpo " + (Vision.TargetCorpseFrame(so) ? "sim" : "não") + ", vida " + Txt(v));
                Ok(!Vision.ErrorText(so), c.n + ": viu aviso vermelho sem ter");
                var com = ChaoDe(c.a, c.b, alvo); v = Vision.TargetHp(com); Ok(Vision.TargetFramePresent(com) && Vision.TargetFrameReal(com) && Math.Abs(v - 1) < 0.03, c.n + " com alvo cheio: quadro " + (Vision.TargetFramePresent(com) ? "sim" : "não") + ", vida " + Txt(v));
                var morto = ChaoDe(c.a, c.b, corpo); Ok(Vision.TargetCorpseFrame(morto) && Vision.TargetFramePresent(morto) && Vision.TargetHp(morto) <= 0, c.n + ": o corpo selecionado não foi reconhecido");
                Ok(Vision.ErrorText(Briga(so, false, 1, 0, 0, "O alvo precisa estar à sua frente.")), c.n + ": o aviso vermelho está na tela e ele não viu");
            }

            // Regra 84: em cima do chão vermelho o ESC não pode sair a caçada inteira; o Menu do jogo de verdade continua sendo fechado, em qualquer chão
            ushort esc = (ushort)(Input.Scan("ESC") & 0xFF); var mMenu = typeof(Bot).GetMethod("CloseGameMenu", BF);
            foreach (bool vermelho in new[] { true, false })
            {
                // (com o Menu do jogo aberto a interface do WoW continua na tela)
                var chao = ComFarol(vermelho ? ChaoDe(rocha, rocha2) : ChaoDe(grama, grama2), 50, 50); var menu = ComMenu(chao); List<string> log; var b = BotParado(out log); bool aberto = false; int n = 0, fim = 0; string q = vermelho ? "chão vermelho" : "grama";
                Ok(Vision.GameMenuOpen(menu), q + ": o Menu do jogo aberto não foi reconhecido");
                Palco.Fonte = () => aberto ? menu : chao; Palco.Ao = (s, desce) => { if (desce && s == esc) { n++; aberto = !aberto; } };   // sem alvo, o ESC abre e fecha o menu
                for (int i = 0; i < 9; i++) { if (i == 6) fim = n; mMenu.Invoke(b, new object[] { Palco.Tela() }); }
                Ok(!aberto && n - fim == 0 && n <= 4, q + ", sem menu: apertou ESC " + n + " vez(es), " + (n - fim) + " nas 3 últimas olhadas, e o menu ficou " + (aberto ? "aberto" : "fechado"));
                for (int i = 0; i < 3; i++) { aberto = true; n = 0; mMenu.Invoke(b, new object[] { Palco.Tela() }); Ok(!aberto && n == 1, q + ": o Menu do jogo aberto não foi fechado com 1 ESC (" + n + ")"); }
                Palco.Ao = null; Palco.Fonte = null;
            }

            // Regra 83: barra cheia em cima da beirada da área de procura (x 270 e 1650) é uma barra cheia, com o centro no lugar certo; com o centro fora dela não interessa
            var fundo = ChaoDe(Color.FromArgb(70, 100, 40), Color.FromArgb(60, 88, 36));
            foreach (int x in new[] { 285, 300, 320, 600, 1600, 1620, 1640 })
            {
                var l = Vision.FindNameplates(Briga(fundo, false, 1, x, 400)); double larga = l.Count == 1 ? (l[0].X1 - l[0].X0 + 1) / (double)Ref.NpWidth : 0;
                Ok(l.Count == 1 && Math.Abs(l[0].FullCx - x) <= 4 && larga > 0.95, "barra de mob cheia com o centro em x " + x + ": " + (l.Count == 0 ? "não viu" : "centro " + l[0].FullCx + ", " + (int)(larga * 100) + "% cheia"));
            }
            foreach (int x in new[] { 225, 250, 1670, 1700 }) { var l = Vision.FindNameplates(Briga(fundo, false, 1, x, 400)); Ok(l.Count == 0, "barra com o centro em x " + x + " (fora da área): ia clicar em " + (l.Count == 0 ? "" : l[0].ToString())); }

            // Regra 87: em cima da neve, as letras do aviso vermelho (tiradas das fotos dele) não são barra de mob; e a barra de mob continua sendo achada
            var neve = ChaoDe(Color.FromArgb(226, 232, 240), Color.FromArgb(196, 206, 222));
            foreach (string n in new[] { "conjurando_1", "conjurando_2", "conjurando_3", "erro_nao_pronto", "noite_areia_clara" })
            {
                var o = Abrir(Path.Combine(dados, "quadros", n + ".png")); var px = (int[])neve.Px.Clone();
                Func<int, int, bool> letra = (x, y) => { int c = o.Get(x, y); return Frame.R(c) >= 60 && Frame.R(c) >= 2.4 * Math.Max(Frame.G(c), Frame.B(c)); };
                for (int y = 110; y < 152; y++) for (int x = 700; x < 1220; x++)   // a letra e o contorno escuro dela
                    {
                        int c = o.Get(x, y); bool contorno = Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))) < 90 && Enumerable.Range(0, 9).Any(k => letra(x + k % 3 - 1, y + k / 3 - 1));
                        if (contorno || letra(x, y)) px[y * 1920 + x] = c;
                    }
                var t = new Frame(1920, 1080, px, 0, 0); var l = Vision.FindNameplates(t);
                Ok(Vision.ErrorText(t) && l.Count == 0, "aviso vermelho de " + n + " em cima da neve: aviso " + (Vision.ErrorText(t) ? "sim" : "não") + ", " + l.Count + " barra(s) de mob que não existe(m) " + string.Join(" ", l.Select(z => z.ToString()).ToArray()));
            }
            { var l = Vision.FindNameplates(Briga(neve, false, 1, 600, 400)); Ok(l.Count == 1 && Math.Abs(l[0].FullCx - 600) <= 4, "a barra de um mob em cima da neve não foi achada (" + l.Count + ")"); }

            // Regra 82: a mana gasta na Armadura/pedra/pet no meio do descanso recomeça a conta dos 45 s; vida que cai, não
            {
                List<string> log; var b = BotParado(out log);
                foreach (string campo in new[] { "restRise", "travelRise" })
                    for (int i = 0; i < 2; i++)
                    {
                        var w = ((Array)Campo(b, campo)).GetValue(i); var see = w.GetType().GetMethod("See", BF); see.Invoke(w, new object[] { 0.62 }); Por(w, "bestAt", DateTime.Now.AddSeconds(-46)); see.Invoke(w, new object[] { 0.50 });
                        double parado = (double)w.GetType().GetProperty("StillSec", BF).GetValue(w, null); Ok(i == 1 ? parado < 5 : parado > 45, "descanso: " + (i == 1 ? "a mana gasta numa magia contou como mana que não sobe" : "a vida caindo deixou de contar como vida que não sobe") + " (" + Txt(parado) + " s)");
                    }
            }

            // Regra 85: o mob que morreu fora da luta (só o EXP roxo aparece) também tem corpo: fica marcado para a volta do loot; com a bolsa cheia, não
            if (WinOcr.Available)
                foreach (bool cheia in new[] { false, true })
                {
                    List<string> log; var b = BotParado(out log); ((Config)Campo(b, "cfg")).AutoLoot = true; b.BagFull = cheia; var tela = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); Palco.Fonte = () => tela; Por(b, "deadSince", DateTime.MaxValue);
                    typeof(Bot).GetMethod("CatchMissedKill", BF).Invoke(b, new object[] { tela }); int falta = (int)Campo(b, "lootPending"); Palco.Fonte = null;
                    Ok(b.Kills == 1 && falta == (cheia ? 0 : 1), "mob que morreu fora da luta" + (cheia ? ", bolsa cheia" : "") + ": contou " + b.Kills + " mob(s) e marcou " + falta + " corpo(s) para buscar [" + string.Join(" | ", log.ToArray()) + "]");
                }
            // Regra 91: o pet matou o 2º mob enquanto o bot voltava do corpo do 1º (o EXP roxo fica ~2 s na tela). O roxo do 1º, que acabou de morrer, não conta de novo
            if (WinOcr.Available)
                foreach (double faz in new[] { 8.0, 1.0 })
                {
                    List<string> log; var b = BotParado(out log); ((Config)Campo(b, "cfg")).AutoLoot = true; Por(b, "deadSince", DateTime.MaxValue); Por(b, "killAt", DateTime.Now.AddSeconds(-faz)); var ini = DateTime.Now;
                    var sem = Abrir(Path.Combine(dados, "quadros", "sem_mob_parado.png")); var com = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); Palco.Fonte = () => { double s = (DateTime.Now - ini).TotalSeconds; return s > 0.4 && s < 1.6 ? com : sem; };
                    typeof(Bot).GetMethod("ForwardJumpingIfStuck", BF).Invoke(b, new object[] { 2000 }); int falta = (int)Campo(b, "lootPending"); Palco.Fonte = null; int certo = faz > 6 ? 1 : 0;
                    Ok(b.Kills == certo && falta == certo, "EXP roxo na volta do corpo, " + faz.ToString("0", Inv) + " s depois do último mob: contou " + b.Kills + " mob(s) e marcou " + falta + " corpo(s) (certo " + certo + ") [" + string.Join(" | ", log.ToArray()) + "]");
                }
            // ... e quando ele morre enquanto o bot ainda procura quem está batendo (TAB): já na tela ao começar, no meio da procura, e o roxo do mob anterior
            if (WinOcr.Available)
                foreach (var caso in new[] { new[] { 8.0, 0 }, new[] { 8.0, 0.6 }, new[] { 1.0, 0 } })
                {
                    List<string> log; var b = BotParado(out log); ((Config)Campo(b, "cfg")).AutoLoot = true; Por(b, "deadSince", DateTime.MaxValue); Por(b, "killAt", DateTime.Now.AddSeconds(-caso[0])); var ini = DateTime.Now;
                    var sem = Abrir(Path.Combine(dados, "quadros", "sem_mob_parado.png")); var com = Abrir(Path.Combine(dados, "quadros", "corpo_1.png")); Palco.Fonte = () => { double s = (DateTime.Now - ini).TotalSeconds; return s >= caso[1] && s < caso[1] + 1.2 ? com : sem; };
                    typeof(Bot).GetMethod("AcquireAttacker", BF).Invoke(b, null); int falta = (int)Campo(b, "lootPending"); Palco.Fonte = null; int certo = caso[0] > 6 ? 1 : 0;
                    Ok(b.Kills == certo && falta == certo, "EXP roxo aos " + caso[1].ToString("0.0", Inv) + " s da procura por quem ataca, " + caso[0].ToString("0", Inv) + " s depois do último mob: contou " + b.Kills + " mob(s) e marcou " + falta + " corpo(s) (certo " + certo + ") [" + string.Join(" | ", log.ToArray()) + "]");
                }
        }

        static void Iguais(string quando, SortedDictionary<string, string> a, SortedDictionary<string, string> b)
        {
            foreach (var kv in a) { string v; b.TryGetValue(kv.Key, out v); Ok(v == kv.Value, quando + ": " + kv.Key + " era \"" + kv.Value + "\" e virou \"" + v + "\""); }
        }
        static void Teclas()
        {
            var c = Config.Load(); var antes = Foto(c);
            Ok(c.KeyOpener.Length > 0 && c.SpellBinds.Length > 0, "a cópia da configuração dele não carregou");
            c.Save(); Iguais("salvar e abrir de novo", antes, Foto(Config.Load()));
            var b = new Bot(c); b.GetType().GetMethod("LoadSpellSetup", BF).Invoke(b, null);
            var depois = Foto(c); antes.Remove("WowDir"); Iguais("apertar Iniciar", antes, depois);
            var dump = depois.Select(kv => "config|" + kv.Key + "|" + kv.Value).ToList();
            foreach (var n in new[] { "keyCast", "keyName" })
                foreach (DictionaryEntry e in (IDictionary)Campo(b, n)) dump.Add(n + "|" + e.Key + "|" + Txt(e.Value));
            foreach (var s in (IEnumerable)Campo(b, "buffList")) dump.Add("buff|" + Campo(s, "Key") + "|" + Campo(s, "Name") + " " + ((Bitmap)Campo(s, "Icon")).Size);
            File.WriteAllLines(Path.Combine(saida, "teclas.txt"), dump.ToArray(), Encoding.UTF8);

            // 4.54 (Regra 39): EXP por nível — a barra lida errada (96% numa luta só) não ensina nada, e o valor impossível que já estava
            // guardado (414,711 para o nível 50) é esquecido ao abrir; um valor certo fica
            var mXp = typeof(Learning).GetMethod("AddXpPerLevel", new[] { typeof(int), typeof(double) });
            if (mXp != null)
            {
                var ap = new Learning(); foreach (var m in new[] { 0.9645, 0.9645, 0.002 }) mXp.Invoke(ap, new object[] { 400, m });
                Ok(ap.XpPerLevel < 0, "EXP por nível: aprendeu " + Txt(ap.XpPerLevel) + " com a barra lida errada");
                mXp.Invoke(ap, new object[] { 200, 0.02 }); mXp.Invoke(ap, new object[] { 210, 0.021 });
                Ok(Math.Abs(ap.XpPerLevel - 10000) < 1, "EXP por nível: era 10000 e deu " + Txt(ap.XpPerLevel));
                Func<string, double> abre = vals => { File.WriteAllText(Path.Combine(Config.Dir, "aprendizado.ini"), "TurnSign=1\r\nXpLevel=" + vals + "\r\nMob_Ogro=30 30 0 0 600 3 3 4800 0.3\r\n", Encoding.UTF8); return Learning.Load().XpPerLevel; };
                Ok(abre("414.711;414.711") < 0, "EXP por nível: o valor impossível continuou guardado");
                Ok(Math.Abs(abre("414.711;147500;147900") - 147900) < 500, "EXP por nível: esqueceu os valores certos junto");
            }

            // 4.50 (Regra 28): o "Atualizar sozinho" desligado fica guardado no config.ini (UpdateRepo com um nome que não pode existir no
            // GitHub, que a 4.42 também entende como "não atualiza") e, religado, volta ao repositório de versões de sempre
            var pAuto = typeof(Config).GetProperty("AutoUpdate");   // a versão publicada (comparação) ainda não tem
            if (pAuto != null)
            {
                string padrao = (string)typeof(Config).GetField("DefaultUpdateRepo").GetValue(null), desl = (string)typeof(Config).GetField("UpdateOffRepo").GetValue(null);
                var c1 = Config.Load(); pAuto.SetValue(c1, false, null); c1.Save();
                var mOff = typeof(Config).GetMethod("SavedUpdateOff");   // a volta de versão só troca o .exe com isso gravado no disco
                if (mOff != null) Ok((bool)mOff.Invoke(null, null), "o config.ini gravado não diz \"não atualiza\" (a volta de versão não trocaria o .exe)");
                var c2 = Config.Load(); Ok(c2.UpdateRepo == desl && !(bool)pAuto.GetValue(c2, null), "atualizar sozinho desligado não ficou guardado (UpdateRepo=" + c2.UpdateRepo + ")");
                Ok(desl.StartsWith("-") && desl.IndexOf(' ') < 0 && desl != padrao, "o nome de \"desligado\" (" + desl + ") poderia existir no GitHub");
                pAuto.SetValue(c2, true, null); c2.Save();
                if (mOff != null) Ok(!(bool)mOff.Invoke(null, null), "o config.ini religado ainda diz \"não atualiza\"");
                var c3 = Config.Load(); Ok(c3.UpdateRepo == padrao && (bool)pAuto.GetValue(c3, null), "religar o atualizar sozinho não voltou ao repositório de sempre (" + c3.UpdateRepo + ")");
            }
        }

        // ---------- 4. addon num WoW simulado (Lua 5.1 do OBS) ----------
        const string Dll = "C:\\Program Files\\obs-studio\\bin\\64bit\\lua51.dll"; const CallingConvention CC = CallingConvention.Cdecl;
        [DllImport(Dll, CallingConvention = CC)] static extern IntPtr luaL_newstate();
        [DllImport(Dll, CallingConvention = CC)] static extern void luaL_openlibs(IntPtr l);
        [DllImport(Dll, CallingConvention = CC)] static extern int luaL_loadfile(IntPtr l, string f);
        [DllImport(Dll, CallingConvention = CC)] static extern int lua_pcall(IntPtr l, int a, int b, int c);
        [DllImport(Dll, CallingConvention = CC)] static extern IntPtr lua_tolstring(IntPtr l, int i, out IntPtr n);
        [DllImport(Dll, CallingConvention = CC)] static extern void lua_pushcclosure(IntPtr l, LuaF f, int n);
        [DllImport(Dll, CallingConvention = CC)] static extern void lua_setfield(IntPtr l, int i, string k);
        [DllImport(Dll, CallingConvention = CC)] static extern void lua_pushstring(IntPtr l, string s);
        [UnmanagedFunctionPointer(CC)] delegate int LuaF(IntPtr l);
        static string LuaTxt(IntPtr l, int i) { IntPtr n; var p = lua_tolstring(l, i, out n); if (p == IntPtr.Zero) return "nil"; var b = new byte[(int)n]; Marshal.Copy(p, b, 0, b.Length); return Encoding.UTF8.GetString(b); }

        static void Addon()
        {
            if (!File.Exists(Dll)) throw new Exception("falta o lua51.dll do OBS em " + Dll);
            Func<string, string> limpo = s => s.Replace("\r", "").TrimEnd();
            Ok(limpo(File.ReadAllText(Path.Combine(saida, "NvsBeacon.lua"))) == limpo(Beacon.Lua), "o addon dentro do app (Beacon.Lua) é diferente de addon\\NvsBeacon\\NvsBeacon.lua");
            File.WriteAllText(Path.Combine(saida, "embutido.lua"), Beacon.Lua, new UTF8Encoding(false));
            var r = new Dictionary<string, string>();
            LuaF f = l => { r[LuaTxt(l, 1)] = LuaTxt(l, 2); return 0; };
            Directory.SetCurrentDirectory(saida);
            var L = luaL_newstate(); luaL_openlibs(L); lua_pushcclosure(L, f, 0); lua_setfield(L, -10002, "anota"); lua_pushstring(L, "embutido.lua"); lua_setfield(L, -10002, "FILE");
            bool rodou = luaL_loadfile(L, "wow_simulado.lua") == 0 && lua_pcall(L, 0, 0, 0) == 0;
            Ok(rodou, "o WoW simulado parou: " + (rodou ? "" : LuaTxt(L, -1))); GC.KeepAlive(f);
            foreach (var kv in new Dictionary<string, string> { { "carregou", "true" }, { "passo", "fim" }, { "ouro", "708264" }, { "bolsa", "117100" }, { "lixo", "9600" }, { "conferencia", "true" }, { "espacos", "9 de 18" }, { "espacos_conf", "true" },
                // 4.49 (Regra 27): almas pelos botões de magia com reagente; sem maioria, sem botão ou com erro = 255 (não sei) e o farol continua
                { "almas", "16" }, { "almas_sem_maioria", "255" }, { "almas_erro", "255" }, { "ouro_no_erro", "708264" }, { "almas_diag", "true" }, { "almas_volta", "16" }, { "almas_em_luta", "16" }, { "almas_depois_da_luta", "16" }, { "almas_zero", "0" }, { "almas_sem_botao", "255" } })
            { string v; r.TryGetValue(kv.Key, out v); Ok(v == kv.Value, "addon: " + kv.Key + " = " + v + " (certo: " + kv.Value + ")"); }
            // 4.45: o app lê o 13º quadradinho (espaços da bolsa); sem ele (addon antigo) não inventa número
            Func<int, int, int> cor = (hi, lo) => unchecked((int)0xFF000000) | (hi << 16) | (lo << 8) | ((hi * 7 + lo * 13 + 101) % 256);
            var fRaw = typeof(Beacon).GetField("BagSlotsRaw"); var fTot = typeof(Beacon).GetProperty("BagTotal"); var fFree = typeof(Beacon).GetProperty("BagFree");   // a versão publicada (comparação) ainda não tem
            if (fRaw != null) foreach (bool com13 in new[] { true, false })
            {
                int fw = 400, fh = 300, q = 6; var px = new int[fw * fh];
                for (int i = 0; i < px.Length; i++) px[i] = unchecked((int)0xFF000000);
                int[] sqc = { unchecked((int)0xFFFF00FF), cor(0, 0), cor(0, 0), cor(0, 0), cor(0, 0), unchecked((int)0xFF00FFFF), cor(0, 10), cor(206, 168), cor(0, 1), cor(201, 140), cor(0, 0), cor(37, 128), com13 ? cor(18, 9) : unchecked((int)0xFF000000) };
                for (int s = 0; s < sqc.Length; s++) for (int y = 0; y < q; y++) for (int x = 0; x < q; x++) px[y * fw + s * q + x] = sqc[s];
                fRaw.SetValue(null, -1); Beacon.Money = -1;
                Beacon.PeekWallet(new Frame(fw, fh, px, 0, 0), true);
                Ok(Beacon.Money == 708264, "app: ouro lido do farol = " + Beacon.Money + " (certo: 708264)");
                string esp = fFree.GetValue(null, null) + " de " + fTot.GetValue(null, null), certo = com13 ? "9 de 18" : "-1 de -1";
                Ok(esp == certo, "app: espaços da bolsa " + (com13 ? "com" : "sem") + " o 13º quadradinho = " + esp + " (certo: " + certo + ")");
            }
            // 4.49 (Regra 27): o app lê as almas no 14º e 15º quadradinhos — só com os dois certos. Addon antigo, marca faltando ou cor
            // qualquer = sem número: um número errado faria o Drenar Alma passar do máximo dele
            var mSouls = typeof(Beacon).GetMethod("Souls", BF);   // a versão publicada (comparação) ainda não tem
            if (mSouls != null)
            {
                int fw = 400, fh = 300, q = 6, fundo = unchecked((int)0xFF304050); var px = new int[fw * fh];
                for (int i = 0; i < px.Length; i++) px[i] = fundo;
                var fr = new Frame(fw, fh, px, 0, 0);
                Action<int, int> pinta = (s, c) => { for (int y = 0; y < q; y++) for (int x = 0; x < q; x++) px[y * fw + s * q + x] = c; };
                int[] base13 = { unchecked((int)0xFFFF00FF), cor(0, 0), cor(0, 0), cor(0, 0), cor(0, 0), unchecked((int)0xFF00FFFF), cor(0, 10), cor(206, 168), cor(0, 1), cor(201, 140), cor(0, 0), cor(37, 128), cor(18, 9) };
                for (int s = 0; s < base13.Length; s++) pinta(s, base13[s]);
                Func<int, int, int> le = (c14, c15) => { pinta(13, c14); pinta(14, c15); return (int)mSouls.Invoke(null, new object[] { fr }); };
                int chkErrado = unchecked((int)0xFF000000) | (165 << 16) | (16 << 8) | ((165 * 7 + 16 * 13 + 101 + 20) % 256);
                foreach (var t in new[] {
                    new { a = cor(165, 16), b = cor(90, 239), certo = 16, oque = "16 almas" }, new { a = cor(165, 15), b = cor(90, 240), certo = 15, oque = "15 almas" },
                    new { a = cor(165, 0), b = cor(90, 255), certo = 0, oque = "nenhuma alma" }, new { a = cor(165, 255), b = cor(90, 0), certo = -1, oque = "addon sem saber (255)" },
                    new { a = fundo, b = fundo, certo = -2, oque = "addon antigo (o jogo no lugar dos quadradinhos)" }, new { a = cor(165, 16), b = cor(90, 238), certo = -2, oque = "os dois quadradinhos não batem" },
                    new { a = cor(164, 16), b = cor(90, 239), certo = -2, oque = "marca errada no 14º" }, new { a = cor(165, 16), b = cor(91, 239), certo = -2, oque = "marca errada no 15º" },
                    new { a = chkErrado, b = cor(90, 239), certo = -2, oque = "conferência errada no 14º" } })
                { int v = le(t.a, t.b); Ok(v == t.certo, "app: almas com " + t.oque + " = " + v + " (certo: " + t.certo + ")"); }
                pinta(5, unchecked((int)0xFF000000));
                Ok(le(cor(165, 16), cor(90, 239)) == -2, "app: farol sem a marca ciano deu número de almas");
                pinta(5, base13[5]);
                var rnd = new Random(449); int falsos = 0;
                for (int i = 0; i < 20000; i++) if (le(rnd.Next() | unchecked((int)0xFF000000), rnd.Next() | unchecked((int)0xFF000000)) >= 0) falsos++;
                Ok(falsos == 0, "app: cor qualquer nos quadradinhos 14/15 virou número de almas " + falsos + " vez(es) em 20000");
            }
        }

        // ---------- 5. régua e janela ----------
        // ---------- 6. a janela viva (4.55, Regras 42 e 43) ----------
        // Roda numa área de trabalho ESCONDIDA do Windows: nada aparece na tela dele, nada tira o foco do WoW nem ouve o teclado.
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string nome, IntPtr a, IntPtr b, int f, uint acesso, IntPtr sa);
        [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr h);
        static void Janela()
        {
            Exception erro = null;
            var th = new Thread(() => { try { Janela2(); } catch (Exception e) { erro = e; } });   // a área só pode ser trocada antes da 1ª janela da linha
            th.Start(); th.Join();
            if (erro != null) throw erro;
        }
        static void Espera(int ms) { var fim = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < fim) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(2); } }
        static byte[] Pixels(object janela)
        {
            var b = (Bitmap)Campo(janela, "layerBmp");
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var r = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, r, 0, r.Length); b.UnlockBits(d); return r;
        }
        static void Janela2()
        {
            var area = CreateDesktop("nvs-teste-" + System.Diagnostics.Process.GetCurrentProcess().Id, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (area == IntPtr.Zero || !SetThreadDesktop(area)) { Ok(false, "não consegui abrir a área de trabalho escondida (erro " + Marshal.GetLastWin32Error() + ")"); return; }
            Native.SetProcessDPIAware();
            var erros = new List<string>(); System.Windows.Forms.Application.ThreadException += (s, e) => erros.Add(e.Exception.GetType().Name + ": " + e.Exception.Message);
            var cfg = Config.Load(); Por(cfg, "noSave", true); cfg.AutoUpdate = false; cfg.WindowX = 40; cfg.WindowY = 60;
            var m = new MainForm(cfg); var bot = (Bot)Campo(m, "bot");
            Por(bot, "huntStart", DateTime.Now.AddHours(-1.3)); bot.Xp = 32000; bot.Kills = 157; Beacon.Money = 565081; Beacon.BagSell = 32050;
            var snap = Campo(bot, "Snap"); foreach (var n in new[] { "Hp", "Mana", "PetHp", "TargetHp" }) Por(snap, n, 0.63); Por(bot, "Snap", snap);
            m.Show(); Espera(600);
            Ok((bool)Campo(m, "layered"), "a Caçada não abriu flutuante");
            var lugar = m.Bounds; var desenha = m.GetType().GetMethod("RenderLayered", BF);
            foreach (var t in new[] { "anim", "tick" }) ((System.Windows.Forms.Timer)Campo(m, t)).Stop();

            // F11 com a janela minimizada: a régua aparece, e a janela volta depois para o lugar dela
            var f11 = m.GetType().GetMethod("SetCompact", BF);
            m.WindowState = System.Windows.Forms.FormWindowState.Minimized; Espera(60);
            f11.Invoke(m, new object[] { true }); Espera(60);
            Ok(m.WindowState == System.Windows.Forms.FormWindowState.Normal && m.Width > 700 && m.Height < 200, "F11 com a janela minimizada: a régua não apareceu (" + m.WindowState + " " + m.Bounds + ")");
            f11.Invoke(m, new object[] { false }); Espera(60);
            Ok(m.Bounds == lugar, "F11 com a janela minimizada: a janela não voltou para o lugar (" + m.Bounds + ", era " + lugar + ")");

            // 4.56 (Regra 47): régua aberta com os Ajustes abertos: clicar nela não tira o foco do WoW (WM_MOUSEACTIVATE: 3 = não ativa);
            // de volta à janela, os Ajustes pegam o foco, para dar para digitar as teclas
            var abas = m.GetType().GetMethod("UpdateTabs", BF); Func<int> clique = () => (int)Native.SendMessage(m.Handle, 0x21, m.Handle, (IntPtr)0x02010001);
            Por(m, "tab", 1); abas.Invoke(m, null); Espera(60); f11.Invoke(m, new object[] { true }); Espera(60);
            Ok(clique() == 3 && (Native.GetWindowLong(m.Handle, -20) & 0x08000000) != 0, "régua aberta com os Ajustes abertos: clicar nela tira o foco do WoW (" + clique() + ")");
            f11.Invoke(m, new object[] { false }); Espera(60);
            Ok(clique() != 3 && (Native.GetWindowLong(m.Handle, -20) & 0x08000000) == 0, "Ajustes: a janela não pega o foco, não dá para digitar as teclas (" + clique() + ")");
            Por(m, "tab", 0); abas.Invoke(m, null); Espera(60);
            Ok(clique() == 3, "de volta à Caçada, clicar na janela tira o foco do WoW (" + clique() + ")"); m.Location = lugar.Location;   // os Ajustes são mais altos que a tela: a janela sobe

            // o desenho guardado é igual ao direto, e nada novo é guardado enquanto a tela não muda (senão a memória cresceria)
            var guardados = (IDictionary)Campo2(typeof(Theme), "stamps").GetValue(null); var quebrou = Campo2(typeof(Theme), "stampBroken");
            foreach (bool regua in new[] { false, true })
            {
                string qual = regua ? "régua" : "janela"; f11.Invoke(m, new object[] { regua });
                for (int i = 0; i < 40; i++) desenha.Invoke(m, null);
                int n0 = guardados.Count; for (int i = 0; i < 20; i++) desenha.Invoke(m, null);
                Ok(n0 > 20 && !(bool)quebrou.GetValue(null), qual + ": os desenhos guardados não estão valendo (" + n0 + ", erro " + quebrou.GetValue(null) + ")");
                Ok(guardados.Count <= n0 + 3, qual + ": guarda desenho novo a cada quadro (" + n0 + " → " + guardados.Count + ")");
                int dif = 0, tinta = 0;
                for (int vez = 0; vez < 4 && (vez == 0 || dif * 50 >= tinta); vez++)   // os brilhos andam com o relógio: com o PC ocupado entre um desenho e o outro, eles mudam de lugar — diferença de verdade aparece nas 4 vezes
                {
                    if (vez > 0) Espera(150); desenha.Invoke(m, null); var a = Pixels(m); quebrou.SetValue(null, true); desenha.Invoke(m, null); var b = Pixels(m); quebrou.SetValue(null, false); dif = tinta = 0;
                    for (int i = 0; i < a.Length; i += 4) { int d = 0; for (int c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(a[i + c] - b[i + c])); if (d > 24) dif++; if (b[i + 3] > 40) tinta++; }
                }
                Ok(tinta > 5000 && dif * 50 < tinta, qual + ": o desenho guardado ficou diferente do direto em " + dif + " de " + tinta + " pixels");
            }
            for (int i = 0; i < 700; i++) { bot.Xp += 137; if (i % 7 == 0) bot.Kills++; desenha.Invoke(m, null); }   // números mudando: os velhos têm de sair da memória
            Ok(guardados.Count < 1500, "os desenhos velhos não saem da memória (" + guardados.Count + ")");
            f11.Invoke(m, new object[] { false }); desenha.Invoke(m, null);

            // erro num botão: uma linha no Ao vivo por erro, sem a janela de erro do .NET
            var fila = (IList)Campo(m, "pending"); lock (fila) fila.Clear();
            for (int i = 0; i < 3; i++) m.GetType().GetMethod("UiError", BF).Invoke(m, new object[] { new InvalidOperationException("teste") });
            lock (fila) Ok(fila.Count == 1 && fila[0].ToString().Contains("InvalidOperationException"), "erro na janela: esperava 1 linha no Ao vivo, vieram " + fila.Count);

            // 4.78 (Regra 115): a tecla de atalho segurada vale um aperto só; dois F6 no mesmo segundo dão dois prints; e se não der para gravar sai uma
            // linha no Ao vivo (o erro fechava o app inteiro no meio da caçada)
            Ok(Palco.Atalhos.Count >= 7 && Palco.Atalhos.All(q => (q & 0x4000) != 0), "atalhos F6 a F12: segurar a tecla repete o aperto (" + string.Join(" ", Palco.Atalhos.Select(q => q.ToString("X")).ToArray()) + ")");
            var atalho = m.GetType().GetMethod("HotKey", BF); var tela = Eu(0.90, 0.90); Palco.Fonte = () => tela; string mesa = Path.Combine(saida, "mesa"); Directory.CreateDirectory(mesa); Palco.Mesa = mesa;
            Func<string> avisos = () => { lock (fila) return string.Join(" | ", fila.Cast<object>().Select(q => q.ToString()).ToArray()); };
            for (int i = 0; i < 2; i++) atalho.Invoke(m, new object[] { 4 });
            for (int i = 0; i < 60 && avisos().Split(new[] { "Print salvo" }, StringSplitOptions.None).Length < 3; i++) Espera(100);
            Ok(Directory.GetFiles(mesa, "NvsHunting_print_*.png").Length == 2 && !avisos().Contains("Print falhou"), "dois F6 seguidos: " + Directory.GetFiles(mesa).Length + " print(s) [" + avisos() + "]");
            Palco.Mesa = Path.Combine(saida, "pasta que nao existe"); atalho.Invoke(m, new object[] { 4 }); for (int i = 0; i < 40 && !avisos().Contains("Print falhou"); i++) Espera(100);
            Ok(avisos().Contains("Print falhou"), "F6 sem poder gravar: não avisou [" + avisos() + "]"); Palco.Mesa = mesa; Palco.Fonte = null;

            // 4.56 (Regra 45): na caixa de magias, clicar em outra classe só para olhar não mexe nas teclas em uso; pôr uma tecla lá passa a
            // usar a classe, e clicar de volta na dele devolve tudo
            m.GetType().GetMethod("OpenSpells", BF).Invoke(m, null); Espera(300);
            var cx = (System.Windows.Forms.Form)Campo(m, "spellsForm");
            Action<string> clica = classe =>
            {
                var r = ((Rectangle[])Campo(cx, "classRects"))[Array.IndexOf((string[])Campo(cx, "classOrder"), classe)]; var p = (IntPtr)(((r.Y + 8) << 16) | (r.X + 60));
                Native.SendMessage(cx.Handle, 0x201, (IntPtr)1, p); Native.SendMessage(cx.Handle, 0x202, IntPtr.Zero, p); Espera(150);
            };
            var dele = Foto(cfg);
            clica("MAGE"); Ok((string)Campo(cx, "sel") == "MAGE", "caixa de magias: o clique no Mago não abriu a lista dele (" + Campo(cx, "sel") + ")");
            Iguais("só olhar o Mago na caixa de magias", dele, Foto(cfg));
            using (var bm = new Bitmap(cx.Width, cx.Height)) { cx.DrawToBitmap(bm, new Rectangle(0, 0, cx.Width, cx.Height)); bm.Save(Path.Combine(saida, "magias.png")); }
            var linhas = ((System.Windows.Forms.Control)Campo(cx, "list")).Controls.Cast<System.Windows.Forms.Control>().ToList(); var papel = linhas[0].GetType().GetProperty("ChipRect", BF);
            Ok(linhas.Count > 10 && linhas.All(k => ((System.Windows.Forms.Control)Campo(k, "key")).Left >= ((Rectangle)papel.GetValue(k, null)).Right), "caixa de magias: a caixinha da tecla cobre o papel da magia");
            var linha = linhas.First(k => Campo(k, "role").ToString() == "Attack");
            ((System.Windows.Forms.Control)Campo(linha, "key")).Text = "9"; Espera(60);
            Ok(cfg.ClassSel == "MAGE" && cfg.KeyOpener == "9", "caixa de magias: a tecla posta no Mago não passou a valer (classe " + cfg.ClassSel + ", ataques " + cfg.KeyOpener + ")");
            clica("WARLOCK"); dele.Remove("SpellBinds"); Iguais("voltar para o Bruxo na caixa de magias", dele, Foto(cfg));
            cx.Close();

            // fechar no X não dá erro
            float z = (float)m.GetType().GetProperty("CurZ", BF).GetValue(m, null); int x = (int)((m.Width / z - 20) * z), y = (int)(20 * z);
            Ok(erros.Count == 0, "erro com a janela aberta: " + string.Join(" / ", erros.ToArray()));
            Native.SendMessage(m.Handle, 0x201, (IntPtr)1, (IntPtr)((y << 16) | x));
            Ok(m.IsDisposed, "cliquei no X e a janela não fechou");
            Ok(erros.Count == 0, "fechar no X deu erro: " + string.Join(" / ", erros.ToArray()));
        }
        static FieldInfo Campo2(Type t, string n) { var f = t.GetField(n, BF); if (f == null) throw new Exception("campo " + n + " não existe mais"); return f; }

        static void Regua()
        {
            Native.SetProcessDPIAware();
            var cfg = new Config(); Por(cfg, "noSave", true); cfg.RouteName = "Feralas Base"; cfg.Route = "70.5,43.6;71,44;72,45;71.5,46;70,45";
            var m = new MainForm(cfg); var bot = (Bot)Campo(m, "bot");
            Por(bot, "huntStart", DateTime.Now.AddHours(-3.3)); bot.Xp = 32000; bot.Kills = 257; Por(bot, "Step", "Voltando ao ponto inicial (farol)"); Por(m, "compact", true);
            Ok(MainForm.FloatW <= 840, "a régua tem " + MainForm.FloatW + " px de largura — passou de 840 e pode cobrir os buffs (erro da 4.36)");
            // 4.71 (Regra 92): o aviso "a janela está cobrindo os buffs" saía em todo Iniciar com a régua no lugar dela
            var cAviso = typeof(Ref).GetField("BuffWarnX0", BF); int aviso = cAviso == null ? Ref.BuffX0 : (int)cAviso.GetValue(null), fim = 960 + (int)(MainForm.FloatW * (float)m.GetType().GetProperty("Sb", BF).GetValue(m, null)) / 2;
            Ok(fim <= aviso, "a régua vai até x " + fim + " e o aviso de \"cobrindo os buffs\" começa em " + aviso);
            var pf = m.GetType().GetMethod("PaintFloat", BF); var fundo = Color.FromArgb(42, 91, 51); int w = MainForm.FloatW * 2, h = MainForm.FloatH * 2;
            m.Height = (int)(64 * (float)m.GetType().GetProperty("CurZ", BF).GetValue(m, null));
            var v = new[] { new long[] { 565081, 32050 }, new long[] { 12345678, 9995099 }, new long[] { -1, -1 } };
            using (var tudo = new Bitmap(w, 3 * (h + 12))) using (var g0 = Graphics.FromImage(tudo))
            {
                g0.Clear(fundo);
                for (int i = 0; i < 3; i++)
                {
                    Beacon.Money = v[i][0]; Beacon.BagSell = v[i][1];
                    using (var b = new Bitmap(w, h)) using (var g = Graphics.FromImage(b))
                    {
                        g.Clear(fundo); g.ScaleTransform(2, 2); pf.Invoke(m, new object[] { g });
                        int borda = 0, cheio = 0;
                        for (int y = 0; y < h; y++) { for (int x = w - 4; x < w; x++) if (b.GetPixel(x, y).ToArgb() != fundo.ToArgb()) borda++; for (int x = 0; x < w; x += 3) if (b.GetPixel(x, y).GetBrightness() > 0.5) cheio++; }
                        Ok(borda == 0, "régua (valores " + (i + 1) + "): desenho encostando/cortado na borda direita (" + borda + " px)");
                        Ok(cheio > 300, "régua (valores " + (i + 1) + "): quase nada desenhado");
                        g0.DrawImageUnscaled(b, 0, i * (h + 12));
                    }
                }
                tudo.Save(Path.Combine(saida, "regua.png"));
            }
            Beacon.Money = 565081; Beacon.BagSell = 32050; Por(m, "compact", false); m.ClientSize = new Size(400, 760);
            using (var b = new Bitmap(800, 1520)) using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(42, 40, 60)); g.ScaleTransform(2, 2); m.GetType().GetMethod("PaintFloatFull", BF).Invoke(m, new object[] { g });
                b.Save(Path.Combine(saida, "janela.png")); Ok(true, "");
            }

            // o que é novo num cartão dos Ajustes não encavala com nada, fica dentro do cartão e o texto cabe; desenha o cartão num .png para conferir a olho.
            // 4.50 (Regra 28): "Atualizar sozinho" e o botão de voltar; 4.79: "Voltar sozinho se o servidor cair"
            Func<System.Windows.Forms.Control, IEnumerable<System.Windows.Forms.Control>> todos = null;
            todos = x => x.Controls.Cast<System.Windows.Forms.Control>().SelectMany(y => new[] { y }.Concat(todos(y)));
            Action<string, string, string[]> cartao = (nome, arquivo, novos) =>
            {
                var um = todos(m).FirstOrDefault(x => x.Text == novos[0]); if (um == null) return;   // a versão publicada ainda não tem
                var card = um.Parent; var kids = card.Controls.Cast<System.Windows.Forms.Control>().ToList();
                Func<System.Windows.Forms.Control, bool> novo = k => novos.Any(t => k.Text.StartsWith(t));
                Ok(kids.Count(novo) == novos.Length, "cartão " + nome + ": achei " + kids.Count(novo) + " das " + novos.Length + " coisas novas");
                for (int i = 0; i < kids.Count; i++) for (int j = i + 1; j < kids.Count; j++)
                    if (novo(kids[i]) || novo(kids[j])) Ok(!kids[i].Bounds.IntersectsWith(kids[j].Bounds), "cartão " + nome + ": \"" + kids[i].Text + "\" " + kids[i].Bounds + " encavala com \"" + kids[j].Text + "\" " + kids[j].Bounds);
                foreach (var k in kids.Where(novo))
                {
                    Ok(k.Bottom <= card.Height && k.Right <= card.Width, "cartão " + nome + ": \"" + k.Text + "\" passa da borda do cartão (" + k.Bounds + ", cartão " + card.Size + ")");
                    if (!(k is DarkCheck)) Ok(System.Windows.Forms.TextRenderer.MeasureText(k.Text, k.Font).Width <= k.Width - 8, "cartão " + nome + ": o texto \"" + k.Text + "\" não cabe em " + k.Width + " px");
                }
                var op = typeof(System.Windows.Forms.Control).GetMethod("OnPaint", BF);
                using (var bm = new Bitmap(card.Width * 2, card.Height * 2)) using (var g = Graphics.FromImage(bm))
                {
                    g.Clear(Color.FromArgb(42, 40, 60)); g.ScaleTransform(2, 2);
                    foreach (var k in kids)
                    {
                        var st = g.Save(); g.TranslateTransform(k.Left, k.Top); g.SetClip(new Rectangle(0, 0, k.Width, k.Height));
                        try { op.Invoke(k, new object[] { new System.Windows.Forms.PaintEventArgs(g, new Rectangle(0, 0, k.Width, k.Height)) }); } catch { }
                        g.Restore(st);
                    }
                    bm.Save(Path.Combine(saida, arquivo));
                }
            };
            cartao("App", "cartao_app.png", new[] { "Voltar para a versão que deu certo", "Atualizar sozinho ao abrir", "Volta para a versão boa" });
            cartao("Avisos", "cartao_avisos.png", new[] { "Voltar sozinho se o servidor cair", "Clica em Reconectar", "Alarme se morrer ou desconectar" });
        }
    }
}
