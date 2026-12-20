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
        public static readonly List<ushort> Teclas = new List<ushort>();
        public static Frame Tela() { return Fonte == null ? null : Fonte(); }
        public static void Tecla(Native.INPUT i)
        {
            if (i.type == 1 && (i.U.ki.dwFlags & 2) == 0) lock (Teclas) Teclas.Add(i.U.ki.wScan);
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
                    case "teclas": Teclas(); break;
                    case "addon": Addon(); break;
                    case "regua": Regua(); break;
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
                double sc = Vision.BuffScore(f, buff, 25); Sim(n, "buff", c[9], sc >= 0.6);
                Sim(n, "erro vermelho", c[10], Vision.ErrorText(f));
                Ok(!Vision.GameMenuOpen(f), n + ": viu o Menu do jogo aberto");

                Action<string, object> d = (k, v) => dump.Add(n + "|" + k + "|" + Txt(v));
                d("vida", vida); d("mana", mana); d("pet", pet); d("alvo", alvo); d("debuffs", deb); d("placas", placas); d("buff", sc);
                foreach (var k in new[] { "XpLevelFill", "ChannelBar", "Casting", "TargetFramePresent", "TargetFrameReal", "TargetFriendly", "TargetGoneGreen", "TargetCorpseFrame", "TargetHasDebuff", "ErrorText", "CombatFlash", "GameMenuOpen", "TargetDebuffBoxes" })
                    d(k, Le(typeof(Vision), k, f));
                d("niveis", placas.Select(p => Le(typeof(Vision), "PlateLevel", f, p)).ToArray());
                d("rotulos", Enumerable.Range(0, 12).Select(i => (object)Vision.LabelRedCount(f, false, i)).ToArray());
                MapPos mp; double graus; bool leu = Beacon.Read(f, out mp, out graus);
                d("farol", leu ? mp + " " + Txt(graus) : "nada");
                d("nome do alvo", Le(typeof(GameText), "ReadTargetName", f)); d("coordenadas", Le(typeof(GameText), "ReadCoords", f));
                d("saque", Le(typeof(GameText), "ReadLootLines", f)); d("texto do erro", Le(typeof(GameText), "ReadErrorText", f));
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

            var sem = Abrir(Path.Combine(dados, "quadros", "buff_ausente.png"));
            b = BotParado(out log); Palco.Fonte = () => sem; Roda(b, 9);
            Ok(Palco.Apertou(key), "buff acabou de verdade: não renovou");
        }

        // ---------- 3. teclas e ajustes ----------
        static SortedDictionary<string, string> Foto(object c)
        {
            var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) if (!f.Name.StartsWith("Tg")) d[f.Name] = Txt(f.GetValue(c));
            return d;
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
            foreach (var kv in new Dictionary<string, string> { { "carregou", "true" }, { "passo", "fim" }, { "ouro", "708264" }, { "bolsa", "117100" }, { "lixo", "9600" }, { "conferencia", "true" }, { "espacos", "9 de 18" }, { "espacos_conf", "true" } })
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
        }

        // ---------- 5. régua e janela ----------
        static void Regua()
        {
            Native.SetProcessDPIAware();
            var cfg = new Config(); Por(cfg, "noSave", true); cfg.RouteName = "Feralas Base"; cfg.Route = "70.5,43.6;71,44;72,45;71.5,46;70,45";
            var m = new MainForm(cfg); var bot = (Bot)Campo(m, "bot");
            Por(bot, "huntStart", DateTime.Now.AddHours(-3.3)); bot.Xp = 32000; bot.Kills = 257; Por(bot, "Step", "Voltando ao ponto inicial (farol)"); Por(m, "compact", true);
            Ok(MainForm.FloatW <= 840, "a régua tem " + MainForm.FloatW + " px de largura — passou de 840 e pode cobrir os buffs (erro da 4.36)");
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
        }
    }
}
