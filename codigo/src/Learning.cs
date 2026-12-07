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
        public void AddXpPerLevel(double v) { if (v > 50 && v < 10000000) { XpLevel.Add(v); while (XpLevel.Count > 10) XpLevel.RemoveAt(0); } }
        public double XpPerLevel { get { return XpLevel.Count < 2 ? -1 : Q(XpLevel, 0.5); } }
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

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                var sb = new StringBuilder();
                sb.AppendLine("; Nvs Hunting — o que o bot aprendeu (apague para zerar)");
                sb.AppendLine("InRange=" + Join(InRange));
                sb.AppendLine("OutRange=" + Join(OutRange));
                sb.AppendLine("WalkRate=" + Join(WalkRate));
                sb.AppendLine("XpLevel=" + Join(XpLevel));
                foreach (var kv in DebuffSig) sb.AppendLine("Debuff_" + kv.Key + "=" + Join(kv.Value));
                sb.AppendLine("TurnSign=" + TurnSign);
                sb.AppendLine("Danger=" + string.Join(";", Danger.Select(d => d.X.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + " " + d.Y.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture))));
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public static Learning Load()
        {
            var l = new Learning();
            try
            {
                if (!File.Exists(FilePath)) return l;
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k == "InRange") foreach (var d in Split(v)) l.AddIn(d);
                    else if (k == "OutRange") foreach (var d in Split(v)) l.AddOut(d);
                    else if (k == "WalkRate") foreach (var d in Split(v)) l.AddWalk(d);
                    else if (k == "XpLevel") foreach (var d in Split(v)) l.Push2(d);
                    else if (k == "TurnSign") { int t; if (int.TryParse(v, out t) && (t == 1 || t == -1)) l.TurnSign = t; }
                    else if (k == "Danger")
                        foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var xy = part.Trim().Split(' '); double dx, dy;
                            if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dx)
                                && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dy)) l.Danger.Add(new MapPos(dx, dy));
                        }
                    else if (k.StartsWith("Debuff_"))
                    {
                        var sig = Split(v);
                        if (sig.Count == Vision.DebuffSigLen) l.DebuffSig[k.Substring(7)] = sig.ToArray();
                    }
                }
            }
            catch { }
            return l;
        }
    }
}
