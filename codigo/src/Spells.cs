using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NvsHunting
{
    // 1.88: "Classe e magias". A lista vem do PRÓPRIO jogo (addon NvsBeacon grava nome, grau, descrição, nível e ícone de
    // cada magia em SavedVariables ao dar /reload) — nada de nome/descrição inventado. Os ícones vêm da tela: "/nvs icones"
    // no WoW mostra a grade com o número de cada magia e o app recorta e guarda (%AppData%\NvsHunting\icones).
    public enum SpellRole { None, Debuff, Attack, Loop, Buff, Mana, PetHeal, Finisher, Emergency, Pet, MakeStone, Control, Channel }   // 3.16: Control (Medo no 2º mob)

    public sealed class SpellRank
    {
        public int Id; public string Rank = "";
        public bool FromSite;               // grau que só existe no site (ainda não aprendeu)
        int lvl;
        // nível do grau; sem ele, o "Requer nível N" do texto do site
        public int Lvl
        {
            get
            {
                if (lvl > 0) return lvl;
                var w = Wowhead.Get(Id);
                if (w == null) return 0;
                var m = Regex.Match(w.Text, @"Requer n[íi]vel (\d+)");
                return m.Success ? int.Parse(m.Groups[1].Value) : 0;
            }
            set { lvl = value; }
        }
        int cast = -1; string desc = "";
        // vazio no jogo/catálogo → o que o site (Wowhead, WoW: Forever, pt-BR) diz sobre esse grau
        public string Desc { get { if (!string.IsNullOrEmpty(desc)) return desc; var w = Wowhead.Get(Id); return w != null ? w.Text : ""; } set { desc = value; } }
        public int Cast { get { if (cast >= 0) return cast; var w = Wowhead.Get(Id); return w != null ? Math.Max(0, w.Cast) : 0; } set { cast = value; } }
        public bool HasOwnDesc { get { return !string.IsNullOrEmpty(desc) && !FromSite; } }
    }

    public sealed class SpellEntry
    {
        string name = "";
        public string EnName = "";          // catálogo do site (inglês) até chegar o nome em português
        public bool Learned = true;         // false = do catálogo do site, o personagem ainda não tem
        public bool Dim;                    // jogo lido e ele ainda não tem: ícone apagado
        public string Name
        {
            get
            {
                if (name.Length > 0) return name;
                var w = Ranks.Count > 0 ? Wowhead.Get(Ranks[0].Id) : null;
                return w != null && w.Name.Length > 0 ? w.Name : EnName;
            }
            set { name = value ?? ""; }
        }
        public string Tab = "";
        public string BindKey { get { return "#" + Ranks[0].Id; } }
        public bool Matches(string bindKey) { return bindKey == Name || bindKey == name || Ranks.Any(r => "#" + r.Id == bindKey); }
        public bool Harm, Help;   // (do jogo; do site é adivinhado pela descrição)
        public readonly List<SpellRank> Ranks = new List<SpellRank>();
        public SpellRank Top { get { return Ranks[Ranks.Count - 1]; } }
        public SpellRole Guess
        {
            get
            {
                string d = (Top.Desc ?? "").ToLowerInvariant(), n = Name.ToLowerInvariant();
                if (!Harm && !Help && d.Length > 0) { if (Regex.IsMatch(d, "inimigo|dano|o alvo")) Harm = true; else Help = true; }
                if (n == "disparar" || n == "atirar" || d.Contains("varinha")) return SpellRole.Loop;
                if (n.StartsWith("drenar alma") || n.StartsWith("drenar vida")) return SpellRole.Finisher;   // 1.95: Drenar Vida no fim do mob (< 15%)
                if (n.StartsWith("criar pedra de vida") || n.StartsWith("create healthstone")) return SpellRole.MakeStone;
                if (Regex.IsMatch(n, "^(evocar|invocar) (súcubo|íncubo|diabrete|emissário|caçador vil|abissal|guarda vil)") || (Regex.IsMatch(n, "^(evocar|invocar)") && Regex.IsMatch(d, "sob o comando|controlad")))
                    return SpellRole.Pet;
                if (n == "medo" || n.StartsWith("medo ") || n == "fear") return SpellRole.Control;   // 3.16
                if (Regex.IsMatch(n, "^(invocar|evocar|criar|ritual)") || Regex.IsMatch(d, "^(invoca|evoca|cria)|amedronta|medo|aterroriz|fugir|foge|banir")) return SpellRole.None;
                if (Regex.IsMatch(d, @"(converte|transforma).{0,60}vida.{0,60}mana")) return SpellRole.Mana;
                if (Regex.IsMatch(d, "(demônio|ajudante|bicho|mascote)") && d.Contains("vida") && !Harm) return SpellRole.PetHeal;
                if (d.Contains("fragmento de alma") && Harm) return SpellRole.Finisher;
                bool lasts = Regex.IsMatch(d, @"(durante|ao longo de|por) \d+([,.]\d+)? (s|seg|min)");
                if (Harm && lasts) return SpellRole.Debuff;
                if (Harm) return SpellRole.Attack;
                if (Help && Regex.IsMatch(d, @"\d+ min") && !d.Contains("invoca")) return SpellRole.Buff;
                return SpellRole.None;
            }
        }
    }

    public sealed class ClassData
    {
        public string Token = "", Name = "", Char = "";
        public long At;
        public bool FromGame = true;   // false = só o catálogo do site (nunca logou com essa classe com o addon)
        public readonly List<SpellEntry> Spells = new List<SpellEntry>();
    }

    public static class SpellBook
    {
        public static readonly string[] Tokens = { "WARRIOR", "PALADIN", "HUNTER", "ROGUE", "PRIEST", "SHAMAN", "MAGE", "WARLOCK", "DRUID" };
        public static readonly string[] Names = { "Guerreiro", "Paladino", "Caçador", "Ladino", "Sacerdote", "Xamã", "Mago", "Bruxo", "Druida" };
        // cores das classes no WoW (as mesmas do quadro de raide)
        public static readonly Color[] Colors =
        {
            Color.FromArgb(198, 155, 109), Color.FromArgb(244, 140, 186), Color.FromArgb(170, 211, 114), Color.FromArgb(255, 244, 104), Color.FromArgb(235, 235, 235),
            Color.FromArgb(0, 112, 221), Color.FromArgb(63, 199, 235), Color.FromArgb(135, 136, 238), Color.FromArgb(255, 124, 10)
        };
        public static string NameOf(string token) { int i = Array.IndexOf(Tokens, token); return i < 0 ? token : Names[i]; }
        public static Color ColorOf(string token) { int i = Array.IndexOf(Tokens, token); return i < 0 ? Color.Gray : Colors[i]; }

        public static readonly string[] RoleNames = { "—", "Debuff no mob", "Ataque", "Loop", "Buff", "Mana", "Cura o pet", "Fim do mob", "Emergência", "Invocar pet", "Criar pedra", "Controle (2º mob)", "Canalizar (luta toda)" };
        public static readonly string[] RoleHelp =
        {
            "Não usar",
            "Aplica e CONFERE o ícone embaixo do quadro do alvo; reaplica se sair (ordem = campo Ataques)",
            "Aperta uma vez na abertura, depois dos debuffs, esperando o tempo de conjurar",
            "Ataque em loop (varinha): liga depois da abertura e religa se desligar",
            "Confere o ícone em cima, perto do minimapa; se sumiu, aperta (só parado)",
            "Parado com vida sobrando e mana baixa (Conversão de Vida)",
            "Na luta, pet com vida baixa e você com vida sobrando (Funil de Vida)",
            "Mob quase morto (abaixo do % de \"Fim do mob\" nos Ajustes, 15% padrão; Drenar Alma: a cada N mobs)",
            "Na luta, sua vida abaixo do limite (cura/pedra/poção)",
            "Só quando o pet MORRE ou some: aperta e espera a invocação (fora de luta). Precisa de fragmento de alma no caso da Súcubo",
            "Fora de luta, quando você NÃO tem Pedra de Vida (usou ou não curou) e tem fragmento de alma: cria outra",
            "Entrou um 2º mob na luta: seleciona ele, usa esta magia (Medo) e volta ao alvo com a tecla Último alvo. A Sedução do pet (aba Classe) vem antes. Também é a última saída com a vida crítica",
            "Fica canalizando a luta TODA (ex.: Drenar Vida): acabou o canal, refaz. Mantém os debuffs no mob. Sem mana, silenciado ou atordoado: usa o Loop (1) e volta a canalizar quando der"
        };

        // ---- arquivos ----
        public static string IconDir { get { return Path.Combine(Config.Dir, "icones"); } }
        public static string IconPath(int id) { return Path.Combine(IconDir, id.ToString(CultureInfo.InvariantCulture) + ".png"); }
        static readonly Dictionary<int, Bitmap> iconCache = new Dictionary<int, Bitmap>();
        static readonly HashSet<int> iconMissing = new HashSet<int>();

        // ícone da magia: qualquer grau que já foi recortado da tela
        public static Bitmap Icon(SpellEntry e)
        {
            lock (iconCache)
                foreach (var r in e.Ranks)
                {
                    Bitmap b;
                    if (iconCache.TryGetValue(r.Id, out b)) return b;
                    if (iconMissing.Contains(r.Id)) continue;
                    var p = IconPath(r.Id);
                    if (File.Exists(p))
                    {
                        try { using (var tmp = new Bitmap(p)) b = new Bitmap(tmp); iconCache[r.Id] = b; return b; } catch { }
                    }
                    iconMissing.Add(r.Id);
                }
            // 1.88: sem ícone recortado do jogo → o do site (Wowhead), baixado e guardado na 1ª vez
            foreach (var r in e.Ranks)
            {
                var w = Wowhead.Get(r.Id);
                if (w == null || w.Icon.Length == 0) continue;
                var b = Wowhead.IconImage(w.Icon);
                if (b != null) return b;
            }
            return null;
        }
        public static void ForgetMissing() { lock (iconCache) iconMissing.Clear(); }

        // Lê NvsBeaconDB de todas as contas (WTF\Account\*\SavedVariables\NvsBeacon.lua); fica a versão mais nova de cada classe.
        public static Dictionary<string, ClassData> Load(IEnumerable<string> wowDirs)
        {
            var res = new Dictionary<string, ClassData>();
            foreach (var dir in wowDirs.Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string acc = Path.Combine(dir, "WTF", "Account");
                if (!Directory.Exists(acc)) continue;
                foreach (var f in SafeFiles(acc))
                {
                    try
                    {
                        foreach (var cd in Parse(File.ReadAllText(f, Encoding.UTF8)))
                        {
                            ClassData old;
                            if (!res.TryGetValue(cd.Token, out old) || old.At < cd.At) res[cd.Token] = cd;
                        }
                    }
                    catch { }
                }
            }
            return res;
        }

        static IEnumerable<string> SafeFiles(string acc)
        {
            var l = new List<string>();
            try
            {
                foreach (var a in Directory.GetDirectories(acc))
                {
                    var p = Path.Combine(a, "SavedVariables", "NvsBeacon.lua");
                    if (File.Exists(p)) l.Add(p);
                }
            }
            catch { }
            return l;
        }

        public static List<ClassData> Parse(string text)
        {
            var list = new List<ClassData>();
            var root = LuaSv.ParseAssign(text, "NvsBeaconDB") as Dictionary<object, object>;
            if (root == null) return list;
            var classes = Get(root, "classes") as Dictionary<object, object>;
            if (classes == null) return list;
            foreach (var kv in classes)
            {
                var c = kv.Value as Dictionary<object, object>;
                if (c == null || !(kv.Key is string)) continue;
                var cd = new ClassData { Token = (string)kv.Key, Name = Str(c, "name"), Char = Str(c, "char"), At = (long)Num(c, "at") };
                var sp = Get(c, "spells") as Dictionary<object, object>;
                if (sp != null)
                    foreach (var k in sp.Keys.OfType<double>().OrderBy(x => x))
                    {
                        var s = sp[k] as Dictionary<object, object>;
                        if (s == null) continue;
                        string name = Str(s, "name");
                        if (name.Length == 0) continue;
                        var e = cd.Spells.FirstOrDefault(x => x.Name == name);
                        if (e == null)
                        {
                            e = new SpellEntry { Name = name, Tab = Str(s, "tab"), Harm = Num(s, "harm") > 0, Help = Num(s, "help") > 0 };
                            cd.Spells.Add(e);
                        }
                        var r = new SpellRank { Id = (int)Num(s, "id"), Rank = Str(s, "rank"), Desc = Str(s, "desc"), Lvl = (int)Num(s, "lvl"), Cast = (int)Num(s, "cast") };
                        if (r.Id > 0 && !e.Ranks.Any(x => x.Id == r.Id)) e.Ranks.Add(r);
                    }
                cd.Spells.RemoveAll(e => e.Ranks.Count == 0);
                foreach (var e in cd.Spells) e.Ranks.Sort((a, b) => a.Lvl != b.Lvl ? a.Lvl.CompareTo(b.Lvl) : RankNum(a.Rank).CompareTo(RankNum(b.Rank)));
                list.Add(cd);
            }
            return list;
        }

        static int RankNum(string r) { var m = Regex.Match(r ?? "", @"\d+"); return m.Success ? int.Parse(m.Value) : 0; }
        static object Get(Dictionary<object, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }
        static string Str(Dictionary<object, object> d, string k) { return Get(d, k) as string ?? ""; }
        static double Num(Dictionary<object, object> d, string k) { var v = Get(d, k); return v is double ? (double)v : 0; }

        // ---- grade de ícones na tela ("/nvs icones") ----
        // Cabeçalho em y 12..17 (pixels físicos): magenta, ciano, quantidade. Células de 40×46 a partir de y 18, 16 por linha:
        // ícone 36×36 em (x+2, y+2) e o número da magia em 2 quadradinhos 6×6 em (x+2, y+39) e (x+8, y+39).
        public static bool GridVisible(Frame f)
        {
            if (f == null || f.W < 700 || f.H < 300) return false;
            int a = f.Get(3, 15), b = f.Get(9, 15);
            return Frame.R(a) > 235 && Frame.G(a) < 25 && Frame.B(a) > 235 && Frame.R(b) < 25 && Frame.G(b) > 235 && Frame.B(b) > 235;
        }

        // Recorta e guarda os ícones. Devolve quantos guardou (-1 = grade não está na tela).
        public static int ReadGrid(Frame f)
        {
            if (!GridVisible(f)) return -1;
            int n;
            if (!Dec16(f.Get(15, 15), out n) || n <= 0 || n > 300) return -1;
            Directory.CreateDirectory(IconDir);
            int saved = 0;
            for (int i = 0; i < n; i++)
            {
                int x = (i % 16) * 40, y = 18 + (i / 16) * 46;
                if (y + 46 > f.H) break;
                int hi, lo;
                if (!Dec16(f.Get(x + 5, y + 42), out hi) || !Dec16(f.Get(x + 11, y + 42), out lo)) continue;
                int id = hi * 65536 + lo;
                if (id <= 0) continue;
                try
                {
                    using (var bmp = f.Crop(x + 2, y + 2, 36, 36)) bmp.Save(IconPath(id), System.Drawing.Imaging.ImageFormat.Png);
                    lock (iconCache) { iconMissing.Remove(id); Bitmap old; if (iconCache.TryGetValue(id, out old)) { iconCache.Remove(id); } }
                    saved++;
                }
                catch { }
            }
            return saved;
        }

        static bool Dec16(int c, out int v)
        {
            int hi = Frame.R(c), lo = Frame.G(c), chk = Frame.B(c);
            int want = (hi * 7 + lo * 13 + 101) % 256, d = Math.Abs(chk - want); d = Math.Min(d, 256 - d);
            v = hi * 256 + lo;
            return d <= 3;
        }

        // ---- teclas ligadas às magias ----
        // Config.SpellBinds: "WARLOCK|Corrupção=debuff:3¦WARLOCK|Disparar=loop:1"
        public static Dictionary<string, KeyValuePair<SpellRole, string>> Binds(Config cfg, string token)
        {
            var d = new Dictionary<string, KeyValuePair<SpellRole, string>>();
            foreach (var part in (cfg.SpellBinds ?? "").Split('¦'))
            {
                int bar = part.IndexOf('|'), eq = bar < 0 ? -1 : part.IndexOf('=', bar);   // 3.97: tecla "=" (Uivo do Terror do usuário) — o nome nunca tem "="
                if (eq <= 0 || bar <= 0 || bar > eq || part.Substring(0, bar) != token) continue;
                var v = part.Substring(eq + 1); int c = v.IndexOf(':');
                if (c < 0) continue;
                SpellRole role; if (!Enum.TryParse(v.Substring(0, c), true, out role)) continue;
                d[part.Substring(bar + 1, eq - bar - 1)] = new KeyValuePair<SpellRole, string>(role, v.Substring(c + 1));
            }
            return d;
        }

        // tecla/papel de uma magia (a chave é "#id do 1º grau"; ligações antigas por nome também valem)
        public static bool BindOf(Dictionary<string, KeyValuePair<SpellRole, string>> binds, SpellEntry e, out KeyValuePair<SpellRole, string> b)
        {
            foreach (var kv in binds) if (e.Matches(kv.Key)) { b = kv.Value; return true; }
            b = new KeyValuePair<SpellRole, string>(SpellRole.None, ""); return false;
        }
        public static SpellEntry Find(ClassData d, string bindKey) { return d == null ? null : d.Spells.FirstOrDefault(e => e.Matches(bindKey)); }

        public static void SetBind(Config cfg, string token, SpellEntry e, SpellRole role, string key)
        {
            var all = (cfg.SpellBinds ?? "").Split(new[] { '¦' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            string name = e.BindKey;
            all.RemoveAll(p => { int bar = p.IndexOf('|'), eq = bar < 0 ? -1 : p.IndexOf('=', bar); return bar > 0 && eq > bar && p.Substring(0, bar) == token && e.Matches(p.Substring(bar + 1, eq - bar - 1)); });
            string pre = token + "|" + name + "=";
            key = (key ?? "").Trim().ToUpperInvariant();
            if (role != SpellRole.None || key.Length > 0) all.Add(pre + role.ToString().ToLowerInvariant() + ":" + key.Replace("¦", ""));
            cfg.SpellBinds = string.Join("¦", all.ToArray());
        }

        // 4.56 (Regra 45): a classe tem alguma magia com papel e tecla?
        public static bool HasKeys(Config cfg, string token) { return Binds(cfg, token).Values.Any(v => v.Key != SpellRole.None && v.Value.Length > 0); }

        // 4.56 (Regra 45): classe aberta na caixa de magias, ou tecla posta numa magia dela. Clicar numa classe sem nenhuma tecla, só
        // para olhar, apagava na hora as teclas que o bot usa (Drenar Vida, pet, pedra, conversão), até no meio da caçada. Agora a
        // classe em uso só dá lugar a outra que tenha tecla. Devolve o que ficou valendo; null = só olhando, nada mudou.
        public static string UseClass(Config cfg, string token, ClassData data)
        {
            string now = string.IsNullOrEmpty(cfg.ClassSel) ? "WARLOCK" : cfg.ClassSel;
            if (token != now && !HasKeys(cfg, token) && HasKeys(cfg, now)) return null;
            if (token != now)
            {
                string order; openerOf[now] = cfg.KeyOpener;
                if (openerOf.TryGetValue(token, out order)) cfg.KeyOpener = order;
            }
            cfg.ClassSel = token;
            return data == null ? "" : Apply(cfg, token, data);
        }
        static readonly Dictionary<string, string> openerOf = new Dictionary<string, string>();   // foi para outra classe e voltou: a ordem do ataque volta como era

        // 4.29: tecla trocada na aba Classe (loop, buff, Uivo) → troca também na magia da lista que tinha a tecla antiga.
        // Só as ligações daquele papel; nada com a tecla antiga na lista = nada muda nela.
        public static void KeyTyped(Config cfg, SpellRole role, string oldKey, string newKey)
        {
            oldKey = (oldKey ?? "").Trim(); newKey = (newKey ?? "").Trim().ToUpperInvariant().Replace("¦", "");
            if (oldKey.Length == 0 || string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase)) return;
            string pre = (string.IsNullOrEmpty(cfg.ClassSel) ? "WARLOCK" : cfg.ClassSel) + "|", tail = "=" + role.ToString().ToLowerInvariant() + ":";
            var all = (cfg.SpellBinds ?? "").Split('¦');
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].StartsWith(pre, StringComparison.Ordinal)) continue;
                int at = all[i].IndexOf(tail, pre.Length, StringComparison.OrdinalIgnoreCase);
                if (at > 0 && string.Equals(all[i].Substring(at + tail.Length), oldKey, StringComparison.OrdinalIgnoreCase)) all[i] = all[i].Substring(0, at + tail.Length) + newKey;
            }
            cfg.SpellBinds = string.Join("¦", all);
        }

        // Passa as teclas da lista para os campos que o bot usa. Só mexe num campo se a lista tiver ao menos uma magia
        // daquele papel com tecla (quem não usa a lista continua com Ataques/Loop/Buff digitados à mão).
        // 4.29: keepOrder = ao abrir o app e ao Iniciar: a ordem digitada na aba Classe fica como está (antes voltava à da lista)
        public static string Apply(Config cfg, string token, ClassData data, bool keepOrder = false)
        {
            var b = Binds(cfg, token).Where(kv => kv.Value.Value.Length > 0).ToList();
            Func<SpellRole, List<string>> keys = r =>
            {
                Func<string, int> pos = k => { if (data == null) return 999; int i = data.Spells.FindIndex(e => e.Matches(k)); return i < 0 ? 999 : i; };
                return b.Where(kv => kv.Value.Key == r).OrderBy(kv => pos(kv.Key)).Select(kv => kv.Value.Value).Distinct().ToList();
            };
            var msgs = new List<string>();
            // 1.88: UMA sequência só (campo Ataques), na ordem que o usuário arrastou: debuffs (confere no mob, pula se já
            // estiver) e ataques (uma vez). Mantém a ordem que já existia e põe as magias novas no fim.
            var deb = keys(SpellRole.Debuff); var at = keys(SpellRole.Attack);
            var seqKeys = deb.Concat(at).Distinct().ToList();
            if (seqKeys.Count > 0 && !(keepOrder && SplitKeys(cfg.KeyOpener).Count > 0))
            {
                var cur = SplitKeys(cfg.KeyOpener).Where(seqKeys.Contains).Distinct().ToList();
                foreach (var k in seqKeys) if (!cur.Contains(k)) cur.Add(k);
                cfg.KeyOpener = string.Join(",", cur.ToArray()); msgs.Add("ordem " + cfg.KeyOpener.Replace(",", " → "));
            }
            cfg.KeyAttacks = string.Join(",", at.Where(k => !deb.Contains(k)).ToArray());
            var lp = keys(SpellRole.Loop); if (lp.Count > 0) { cfg.KeyLoop = lp[0]; msgs.Add("loop " + lp[0]); }
            var bf = keys(SpellRole.Buff); if (bf.Count > 0) { cfg.BuffKey = bf[0]; msgs.Add("buff " + string.Join(",", bf.ToArray())); }
            var mn = keys(SpellRole.Mana); cfg.KeyLifeTap = mn.Count > 0 ? mn[0] : ""; if (mn.Count > 0) msgs.Add("mana " + mn[0]);
            var ph = keys(SpellRole.PetHeal); cfg.KeyFunnel = ph.Count > 0 ? ph[0] : ""; if (ph.Count > 0) msgs.Add("cura pet " + ph[0]);
            // 3.21: print de 08/12 "não usa o Drenar Vida": os dois Drenar eram "Fim do mob" e só o 1º valia. Agora o
            // Drenar Alma fica no fim do mob e o Drenar Vida tem tecla própria (cura em luta + fim do mob com almas cheias).
            var fn = keys(SpellRole.Finisher);
            Func<string, bool> isSoul = k => b.Any(kv => kv.Value.Key == SpellRole.Finisher && kv.Value.Value == k && data != null
                && data.Spells.Any(e => e.Matches(kv.Key) && (e.Name ?? "").IndexOf("alma", StringComparison.OrdinalIgnoreCase) >= 0));
            var soulK = fn.Where(isSoul).ToList(); var lifeK = fn.Where(k => !isSoul(k)).ToList();
            if (data == null) { cfg.KeyDrainSoul = fn.Count > 0 ? fn[0] : ""; cfg.KeyDrainLife = ""; }   // sem os nomes: como antes
            else { cfg.KeyDrainSoul = soulK.Count > 0 ? soulK[0] : ""; cfg.KeyDrainLife = lifeK.Count > 0 ? lifeK[0] : ""; }   // 3.23: só Drenar Vida = cura + fim do mob
            // 3.26 (print de 09/12: Drenar Vida marcado como "Emergência"): o Drenar Vida vale com qualquer um desses papéis
            if (data != null && cfg.KeyDrainLife.Length == 0)
                foreach (var kv in b)
                    if ((kv.Value.Key == SpellRole.Emergency || kv.Value.Key == SpellRole.Finisher || kv.Value.Key == SpellRole.Channel) && data.Spells.Any(e => e.Matches(kv.Key) && SpellBook.IsDrainLife(e.Name)))   // 3.39: + Canalizar
                    { cfg.KeyDrainLife = kv.Value.Value; break; }
            if (cfg.KeyDrainSoul.Length > 0) msgs.Add("fim do mob " + cfg.KeyDrainSoul);
            if (cfg.KeyDrainLife.Length > 0) msgs.Add("drenar vida " + cfg.KeyDrainLife);
            var ms = keys(SpellRole.MakeStone); cfg.KeyMakeStone = ms.Count > 0 ? ms[0] : ""; if (ms.Count > 0) msgs.Add("criar pedra " + ms[0]);
            var pt = keys(SpellRole.Pet); cfg.KeyPet = pt.Count > 0 ? pt[0] : ""; if (pt.Count > 0) msgs.Add("pet " + pt[0]);
            var em = keys(SpellRole.Emergency); cfg.KeyEmerg = em.Count > 0 ? em[0] : ""; if (em.Count > 0) msgs.Add("emergência " + em[0]);
            var ch = keys(SpellRole.Channel); cfg.KeyChannel = ch.Count > 0 ? ch[0] : ""; if (ch.Count > 0) msgs.Add("canalizar " + ch[0]);   // 3.30
            // 3.97 (15/12 18:34: o usuário marcou o Uivo do Terror como "Controle (2º mob)" na tecla =): Uivo/Howl com esse papel
            // vira a tecla do Uivo (substitui Sedução e Medo no 2º mob); os outros "Controle" continuam sendo o Medo.
            Func<string, bool> isHowl = k => b.Any(kv => kv.Value.Key == SpellRole.Control && kv.Value.Value == k
                && (kv.Key == "#5484" || kv.Key == "#17928" || data != null && data.Spells.Any(e => e.Matches(kv.Key) && ((e.Name ?? "").IndexOf("uivo", StringComparison.OrdinalIgnoreCase) >= 0 || (e.Name ?? "").IndexOf("howl", StringComparison.OrdinalIgnoreCase) >= 0))));
            var ctAll = keys(SpellRole.Control);
            var hw = ctAll.Where(isHowl).ToList(); var ct = ctAll.Where(k => !isHowl(k)).ToList();
            if (hw.Count > 0) { cfg.KeyHowl = hw[0]; msgs.Add("Uivo do Terror " + hw[0]); }
            if (ct.Count > 0) { cfg.KeyControl = ct[0]; msgs.Add("controle " + ct[0]); }   // 3.16: sem papel, fica a tecla da aba Classe
            return msgs.Count == 0 ? "nenhuma tecla" : string.Join(" · ", msgs.ToArray());
        }

        public static bool IsDrainLife(string name) { var n = (name ?? "").ToLowerInvariant(); return n.Contains("drenar vida") || n.Contains("drain life"); }

        public static List<string> SplitKeys(string s) { return (s ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(k => k.Trim().ToUpperInvariant()).ToList(); }   // 1.90: sem '+' (ALT+3 é UMA tecla)

        // Magia ligada a uma tecla (para mostrar a sequência com nome e ícone)
        public static SpellEntry ByKey(Config cfg, string token, ClassData data, string key, out SpellRole role)
        {
            role = SpellRole.None;
            if (data == null) return null;
            foreach (var kv in Binds(cfg, token))
                if (string.Equals(kv.Value.Value, key, StringComparison.OrdinalIgnoreCase) && kv.Value.Key != SpellRole.None)
                {
                    var e = Find(data, kv.Key);
                    if (e != null) { role = kv.Value.Key; return e; }
                }
            return null;
        }

        // Buffs com tecla e ícone conhecido (para o bot conferir perto do minimapa)
        public static List<KeyValuePair<string, SpellEntry>> BuffSpells(Config cfg, string token, ClassData data)
        {
            var l = new List<KeyValuePair<string, SpellEntry>>();
            if (data == null) return l;
            foreach (var kv in Binds(cfg, token))
            {
                if (kv.Value.Key != SpellRole.Buff || kv.Value.Value.Length == 0) continue;
                var e = Find(data, kv.Key);
                if (e != null) l.Add(new KeyValuePair<string, SpellEntry>(kv.Value.Value, e));
            }
            return l;
        }

        // Falta ícone de alguma magia lida? Avisa o addon (NvsNeed.lua) para mostrar a grade sozinho no próximo /reload.
        public static bool UpdateNeedIcons(Config cfg, Dictionary<string, ClassData> data = null)
        {
            try
            {
                if (data == null) data = Load(WowDirs(cfg));
                bool need = data.Count == 0 || data.Values.Any(c => c.Spells.Any(e => Icon(e) == null));
                Beacon.SetNeedIcons(need);
                return need;
            }
            catch { return true; }
        }

        // Pastas do WoW: a do processo aberto e a guardada da última vez
        public static List<string> WowDirs(Config cfg)
        {
            var l = Beacon.RunningWowDirs().ToList();
            if (!string.IsNullOrEmpty(cfg.WowDir) && !l.Contains(cfg.WowDir)) l.Add(cfg.WowDir);
            return l;
        }
    }

    // Leitor mínimo do formato SavedVariables do WoW: tabelas, ["chave"] = valor, [1] = valor, valores soltos, strings com escapes.
    public static class LuaSv
    {
        public static object ParseAssign(string text, string name)
        {
            var m = Regex.Match(text, @"(^|\n)\s*" + Regex.Escape(name) + @"\s*=\s*");
            if (!m.Success) return null;
            int i = m.Index + m.Length;
            return Value(text, ref i);
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }
                if (s[i] == '-' && i + 1 < s.Length && s[i + 1] == '-') { while (i < s.Length && s[i] != '\n') i++; continue; }
                break;
            }
        }

        static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new FormatException("fim");
            char c = s[i];
            if (c == '{') return Table(s, ref i);
            if (c == '"' || c == '\'') return Str(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 3 && string.CompareOrdinal(s, i, "nil", 0, 3) == 0) { i += 3; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eExX".IndexOf(s[i]) >= 0) i++;
            double d;
            if (i > st && double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            throw new FormatException("valor em " + st);
        }

        static Dictionary<object, object> Table(string s, ref int i)
        {
            var t = new Dictionary<object, object>();
            i++; double n = 1;
            while (true)
            {
                Skip(s, ref i);
                if (i >= s.Length) throw new FormatException("tabela aberta");
                if (s[i] == '}') { i++; return t; }
                object key = null;
                if (s[i] == '[')
                {
                    i++; key = Value(s, ref i); Skip(s, ref i);
                    if (i < s.Length && s[i] == ']') i++;
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == '=') i++;
                }
                else
                {
                    int st = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    int save = i; Skip(s, ref i);
                    if (i > st && save > st && i < s.Length && s[i] == '=' && !char.IsDigit(s[st])) { key = s.Substring(st, save - st); i++; }
                    else i = st;
                }
                var v = Value(s, ref i);
                if (key == null) key = n++;
                if (key != null) t[key] = v;
                Skip(s, ref i);
                if (i < s.Length && (s[i] == ',' || s[i] == ';')) i++;
            }
        }

        static string Str(string s, ref int i)
        {
            char q = s[i++]; var sb = new StringBuilder(); var bytes = new List<byte>();
            Action flush = () => { if (bytes.Count > 0) { sb.Append(Encoding.UTF8.GetString(bytes.ToArray())); bytes.Clear(); } };
            while (i < s.Length && s[i] != q)
            {
                char c = s[i++];
                if (c != '\\') { flush(); sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                if (char.IsDigit(e))
                {
                    // \ddd = um byte (o WoW escapa UTF-8 assim às vezes): junta os bytes seguidos e decodifica
                    int v = e - '0', k = 0;
                    while (k < 2 && i < s.Length && char.IsDigit(s[i])) { v = v * 10 + (s[i++] - '0'); k++; }
                    bytes.Add((byte)Math.Min(255, v)); continue;
                }
                flush();
                switch (e)
                {
                    case 'n': case '\n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': break;
                    case '\r': if (i < s.Length && s[i] == '\n') i++; sb.Append('\n'); break;
                    default: sb.Append(e); break;
                }
            }
            flush();
            i++;
            return sb.ToString();
        }
    }
}
