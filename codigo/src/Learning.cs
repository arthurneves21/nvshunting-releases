using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NvsHunting
{
    // O que o bot aprende sozinho jogando (pedido de 05/12: "tem que aprender tudo e fazer automático"):
    //  - alcance: a que distância na tela (PlateDist) o ataque pega e a partir de onde o WoW diz "Fora de alcance";
    //  - andar: quanto a distância na tela cai por segundo de W (para saber quanto anda até um mob mais longe);
    //  - debuffs: o desenho do ícone que cada tecla (3, 2...) deixa embaixo do quadro do alvo.
    // Guardado em %APPDATA%\NvsHunting\aprendizado.ini — apagar o arquivo zera tudo.
    public sealed class Learning
    {
        static string FilePath { get { return Path.Combine(Config.Dir, "aprendizado.ini"); } }
        const int Keep = 30;

        public readonly List<double> InRange = new List<double>();    // distâncias em que o ataque pegou
        public readonly List<double> OutRange = new List<double>();   // distâncias com "Fora de alcance"
        public readonly List<double> WalkRate = new List<double>();   // distância de tela por segundo andando
        public readonly List<double> XpLevel = new List<double>();    // EXP de um nível inteiro (EXP lida no chat ÷ quanto a barra andou)
        public readonly Dictionary<string, double[]> DebuffSig = new Dictionary<string, double[]>();
        // 1.83: o que ele aprende de cada TIPO de mob (nome lido no quadro do alvo)
        public sealed class MobStat
        {
            public int Fights, Kills, Lost, Deaths;
            public double Secs, Hp, Mana, Xp, MaxHp;   // somas (Secs/Xp só das mortes) e o pior gasto de vida
            public double AvgSecs { get { return Kills > 0 ? Secs / Kills : 0; } }
            public double AvgHp { get { return Fights > 0 ? Hp / Fights : 0; } }
            public double AvgXp { get { return Kills > 0 ? Xp / Kills : 0; } }
            public double XpPerMin { get { return Secs > 1 ? Xp / (Secs / 60.0) : 0; } }
            // ruim de puxar? (null = ok). Só decide com experiência suficiente.
            public string Bad()
            {
                if (Deaths > 0 && Fights < 15) return "já me matou " + Deaths + "×";
                if (Fights >= 3 && AvgHp > 0.65) return string.Format("custa ~{0:0}% da vida por luta", AvgHp * 100);
                if (Fights >= 4 && Lost > Fights * 0.6) return "quase sempre escapa (" + Lost + " de " + Fights + ")";
                return null;
            }
        }
        public readonly Dictionary<string, MobStat> Mobs = new Dictionary<string, MobStat>(StringComparer.OrdinalIgnoreCase);
        public MobStat Mob(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            MobStat m; lock (Mobs) if (!Mobs.TryGetValue(name, out m)) Mobs[name] = m = new MobStat();
            return m;
        }

        public double TurnGain = 1.5;   // 1.83: quanto girar a mais que a conta (aprendido; começa 50% a mais)
        public int TurnSign = 1;                                            // 1.82: sentido do giro ao voltar pelo mapa (aprendido)
        public readonly List<MapPos> Danger = new List<MapPos>();          // 1.82: onde o personagem já morreu (guardas, elites…)
        public void AddDanger(MapPos p) { if (!Danger.Any(d => d.Dist(p) < 0.5)) { Danger.Add(p); while (Danger.Count > 20) Danger.RemoveAt(0); } }

        void Push2(double v) { AddXpPerLevel(v); }
        static void Push(List<double> l, double v) { l.Add(v); while (l.Count > Keep) l.RemoveAt(0); }
        public void AddIn(double d) { if (d > 0 && d < 2) Push(InRange, d); }
        public void AddOut(double d) { if (d > 0 && d < 2) Push(OutRange, d); }
        // Sem "zerar quando muda": uma luta curta anda só uns 2–7 px na barra, e 1 px de erro já dá 15–40% — antes isso
        // apagava o que tinha aprendido. Agora só aprende com a barra andando ≥ 1% e usa a mediana das últimas 10
        // (o EXP por nível cresce ~10% a cada nível, a mediana acompanha sozinha).
        // 3.23: o EXP é lido num fio de fundo (3.14) — trava a lista para não brigar com o Save/leitura do outro fio
        void AddXpPerLevel(double v) { if (v > 50 && v < 10000000) lock (XpLevel) { XpLevel.Add(v); while (XpLevel.Count > 10) XpLevel.RemoveAt(0); } }
        // 4.54 (Regra 39; o arquivo dele tinha "414,711" de EXP para o nível 50 inteiro): uma leitura errada da barra no começo da luta (0%)
        // virava "a barra andou 96% com 400 de EXP". Uma luta só não anda mais que 1/8 da barra.
        const double MaxFightShare = 1 / 8.0;
        public void AddXpPerLevel(int xp, double moved) { if (xp > 0 && moved >= 0.01 && moved <= MaxFightShare) AddXpPerLevel(xp / moved); }
        public double XpPerLevel { get { lock (XpLevel) return XpLevel.Count < 2 ? -1 : Q(XpLevel, 0.5); } }
        public void AddWalk(double rate) { if (rate > 0.005 && rate < 1) Push(WalkRate, rate); }

        static double Q(List<double> l, double q)
        {
            var s = l.ToArray().OrderBy(v => v).ToList();
            return s[Math.Max(0, Math.Min(s.Count - 1, (int)Math.Round(q * (s.Count - 1))))];
        }

        // Distância máxima (na tela) em que o ataque pega. -1 = ainda não sabe.
        public double Reach
        {
            get
            {
                if (InRange.Count < 3) return OutRange.Count >= 3 ? Q(OutRange, 0.2) * 0.85 : -1;
                double hi = Q(InRange, 0.9);
                if (OutRange.Count < 2) return hi;
                double lo = Q(OutRange, 0.2);
                return lo > hi ? (hi + lo) / 2 : lo * 0.95;
            }
        }

        // Quanto a distância na tela cai por segundo de W. -1 = ainda não sabe.
        public double Speed { get { return WalkRate.Count < 3 ? -1 : Q(WalkRate, 0.5); } }

        // Quanto tempo (ms) precisa andar até ficar no alcance de um mob a "dist" da tela. -1 = não sabe.
        public int WalkMsFor(double dist)
        {
            double r = Reach, v = Speed;
            if (r <= 0 || v <= 0) return -1;
            return dist <= r ? 0 : (int)((dist - r) / v * 1000);
        }

        string lastSummary = "ainda aprendendo";
        public string Summary()
        {
            try { return lastSummary = SummaryInner(); } catch { return lastSummary; }   // a tela lê enquanto o bot escreve
        }

        string SummaryInner()
        {
            var parts = new List<string>();
            double r = Reach, v = Speed;
            parts.Add(r > 0 ? string.Format("alcance {0:0.00} da tela", r) : "alcance ainda aprendendo");
            parts.Add(v > 0 ? string.Format("anda {0:0.00}/s", v) : "velocidade ainda aprendendo");
            lock (Mobs)
                if (Mobs.Count > 0)
                {
                    var best = Mobs.Where(kv => kv.Value.Kills >= 2).OrderByDescending(kv => kv.Value.XpPerMin).FirstOrDefault();
                    parts.Add(Mobs.Count + " tipo(s) de mob" + (best.Key != null ? string.Format(" (melhor: {0}, {1:0} EXP/min)", best.Key, best.Value.XpPerMin) : ""));
                }
            if (DebuffSig.Count > 0) parts.Add("ícone do " + string.Join(" e ", DebuffSig.Keys.ToArray().OrderByDescending(k => k).ToArray()) + " no mob");
            return string.Join(" · ", parts.ToArray());
        }

        static string Join(IEnumerable<double> l) { return string.Join(";", l.Select(v => v.ToString("0.####", CultureInfo.InvariantCulture)).ToArray()); }
        static List<double> Split(string s)
        {
            var r = new List<double>();
            foreach (var p in (s ?? "").Split(';'))
            {
                double d; if (double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) r.Add(d);
            }
            return r;
        }

        public static void Delete() { try { File.Delete(FilePath); } catch { } }

        bool noSave;   // 4.30: não consegui ler o arquivo que existe → não gravo um aprendizado vazio por cima
        public void Save()
        {
            if (noSave) return;
            try
            {
                Directory.CreateDirectory(Config.Dir);
                var sb = new StringBuilder();
                sb.AppendLine("; Nvs Hunting — o que o bot aprendeu (apague para zerar)");
                sb.AppendLine("InRange=" + Join(InRange));
                sb.AppendLine("OutRange=" + Join(OutRange));
                sb.AppendLine("WalkRate=" + Join(WalkRate));
                lock (XpLevel) sb.AppendLine("XpLevel=" + Join(XpLevel));
                sb.AppendLine("DebuffGeom=353");
                sb.AppendLine("DangerRev=364");
                foreach (var kv in DebuffSig) sb.AppendLine("Debuff_" + kv.Key + "=" + Join(kv.Value));
                sb.AppendLine("TurnSign=" + TurnSign);
                sb.AppendLine("TurnGain=" + TurnGain.ToString("0.###", CultureInfo.InvariantCulture));
                lock (Mobs)
                    foreach (var kv in Mobs)
                    {
                        var m = kv.Value;
                        sb.AppendLine("Mob_" + kv.Key.Replace("=", "") + "=" + string.Join(" ", new[] { m.Fights, m.Kills, m.Lost, m.Deaths }.Select(i => i.ToString()).ToArray())
                            + " " + Join(new[] { m.Secs, m.Hp, m.Mana, m.Xp, m.MaxHp }).Replace(";", " "));
                    }
                sb.AppendLine("Danger=" + string.Join(";", Danger.Select(d => d.X.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + " " + d.Y.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture))));
                SafeFile.Write(FilePath, sb.ToString());
            }
            catch { }
        }

        public static Learning Load()
        {
            var l = new Learning(); bool geomOk = false, dangerOk = false;
            try
            {
                bool bad; var all = SafeFile.ReadLines(FilePath, s => s.IndexOf("TurnSign=") >= 0, out bad);
                if (bad) { l.noSave = true; return l; }
                foreach (var raw in all)
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k == "InRange") foreach (var d in Split(v)) l.AddIn(d);
                    else if (k == "OutRange") foreach (var d in Split(v)) l.AddOut(d);
                    else if (k == "WalkRate") foreach (var d in Split(v)) l.AddWalk(d);
                    else if (k == "XpLevel") foreach (var d in Split(v)) l.Push2(d);
                    else if (k.StartsWith("Mob_"))
                    {
                        var a = v.Split(' ');
                        if (a.Length == 9)
                        {
                            var m = new MobStat(); var ic = CultureInfo.InvariantCulture; var st = NumberStyles.Float;
                            int.TryParse(a[0], out m.Fights); int.TryParse(a[1], out m.Kills); int.TryParse(a[2], out m.Lost); int.TryParse(a[3], out m.Deaths);
                            double.TryParse(a[4], st, ic, out m.Secs); double.TryParse(a[5], st, ic, out m.Hp); double.TryParse(a[6], st, ic, out m.Mana);
                            double.TryParse(a[7], st, ic, out m.Xp); double.TryParse(a[8], st, ic, out m.MaxHp);
                            l.Mobs[k.Substring(4)] = m;
                        }
                    }
                    else if (k == "TurnGain") { double tg; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out tg) && tg >= 0.6 && tg <= 4) l.TurnGain = tg; }
                    else if (k == "TurnSign") { int t; if (int.TryParse(v, out t) && (t == 1 || t == -1)) l.TurnSign = t; }
                    else if (k == "Danger")
                        foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var xy = part.Trim().Split(' '); double dx, dy;
                            if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dx)
                                && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dy)) l.Danger.Add(new MapPos(dx, dy));
                        }
                    else if (k == "DebuffGeom") geomOk = v.Trim() == "353";
                    else if (k == "DangerRev") dangerOk = v.Trim() == "364";
                    else if (k.StartsWith("Debuff_"))
                    {
                        var sig = Split(v);
                        if (sig.Count == Vision.DebuffSigLen) l.DebuffSig[k.Substring(7)] = sig.ToArray();
                    }
                }
                // 3.53: os ícones agora são lidos pela borda (outro recorte) — os desenhos aprendidos antes são esquecidos uma vez
                // e reaprendidos na próxima luta ("Aprendi o ícone do 4 em cima do mob"). Nada mais do aprendizado muda.
                if (!geomOk) l.DebuffSig.Clear();
                // 4.54: esquece os valores de EXP por nível que não cabem com o que os mobs dão (menos de 8 mobs para subir)
                double kills = l.Mobs.Values.Sum(m => (double)m.Kills), xp = l.Mobs.Values.Sum(m => m.Xp);
                if (kills >= 20) l.XpLevel.RemoveAll(v => v < xp / kills / MaxFightShare);
                // 3.64 (pedido de 11/12 18:07: "exclua os pontos de morte"): no vídeo das 16:54 "Perto de onde já morri antes —
                // não puxo nada aqui" bloqueou 15 vezes. Os pontos antigos são apagados uma vez; mortes novas voltam a marcar.
                if (!dangerOk) l.Danger.Clear();
            }
            catch { }
            return l;
        }
    }
}
