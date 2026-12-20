using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace NvsHunting
{
    // Histórico de caçadas: uma linha por caçada em %APPDATA%\NvsHunting\historico.csv (nada na área de trabalho).
    public class Hunt
    {
        public DateTime Start, End;   // End = quando parou (ou a última gravação); antigas sem fim: Start + Secs
        public int Secs, Kills, Items, Deaths, Levels;
        public long Xp, Copper;
        public double XpHour { get { return Secs >= 60 ? Xp * 3600.0 / Secs : 0; } }
    }

    // 4.30: grava num .tmp e troca de uma vez, guardando a versão anterior em .bak — fechar/cair no meio não perde mais o arquivo.
    // Arquivo apagado pelo usuário continua zerado (o .bak só entra quando o arquivo existe e está estragado).
    public static class SafeFile
    {
        static readonly object gate = new object();
        public static void Write(string path, string text)
        {
            lock (gate)
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                if (!File.Exists(path)) { File.Move(tmp, path); return; }
                try { File.Replace(tmp, path, path + ".bak"); }
                catch (IOException) { File.Copy(tmp, path, true); try { File.Delete(tmp); } catch { } }
            }
        }
        // bad = o arquivo existe e não deu para ler (preso por outro programa, ou estragado e sem cópia boa)
        public static string[] ReadLines(string path, Func<string, bool> good, out bool bad)
        {
            bad = false;
            lock (gate)
            {
                if (!File.Exists(path)) return new string[0];
                string text = null;
                for (int t = 0; t < 5 && text == null; t++)
                    try { text = File.ReadAllText(path); } catch (Exception) { System.Threading.Thread.Sleep(100); }
                if (text == null) { bad = true; return new string[0]; }
                if (!good(text))
                {
                    string old = null;
                    try { if (File.Exists(path + ".bak")) old = File.ReadAllText(path + ".bak"); } catch (Exception) { }
                    if (old != null && good(old)) text = old;
                }
                return text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            }
        }
    }

    public static class History
    {
        static readonly object gate = new object();
        static bool readFailed;   // 4.30: o arquivo existe e não deu para ler → não grava por cima (perderia as caçadas antigas)
        public static string FilePath { get { return Path.Combine(Config.Dir, "historico.csv"); } }

        public static List<Hunt> Load()
        {
            var list = new List<Hunt>();
            lock (gate)
            {
                try
                {
                    readFailed = false;
                    bool bad; var all = SafeFile.ReadLines(FilePath, s => s.IndexOf("inicio;") >= 0, out bad);
                    if (bad) { readFailed = true; return list; }
                    foreach (var line in all)
                    {
                        var p = line.Split(';');
                        if (p.Length < 9 || p[0] == "inicio") continue;
                        DateTime d;
                        if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                        int secs, kills, items, deaths, levels; long xp, copper;   // 4.30: linha estragada pula só ela (antes perdia as de baixo)
                        if (!int.TryParse(p[1], out secs) || !int.TryParse(p[2], out kills) || !long.TryParse(p[3], out xp) || !long.TryParse(p[4], out copper)
                            || !int.TryParse(p[5], out items) || !int.TryParse(p[6], out deaths) || !int.TryParse(p[7], out levels)) continue;
                        var h = new Hunt { Start = d, Secs = secs, Kills = kills, Xp = xp, Copper = copper, Items = items, Deaths = deaths, Levels = levels };
                        DateTime e;
                        h.End = p.Length >= 10 && DateTime.TryParseExact(p[9], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out e) ? e : d.AddSeconds(h.Secs);
                        list.Add(h);
                    }
                }
                catch { readFailed = true; }
            }
            // Bug até a 1.56: cada gravação de 2 em 2 min virava uma caçada nova (o início guardado não tem milésimos e
            // nunca batia com o da caçada em andamento) → "200 caçadas, 742h". Junta as do mesmo início e fica com a maior.
            return list.GroupBy(x => Sec(x.Start)).Select(g => g.OrderByDescending(x => x.Secs).First()).OrderBy(x => x.Start).ToList();
        }

        static DateTime Sec(DateTime d) { return new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second); }
        public static bool Same(Hunt a, Hunt b) { return Sec(a.Start) == Sec(b.Start); }

        // Grava (ou atualiza, se já existe uma caçada com o mesmo início) — chamado a cada 2 min e ao parar.
        public static void Save(Hunt h)
        {
            if (h == null || h.Secs < 30) return;
            lock (gate)
            {
                try
                {
                    var list = Load();
                    if (readFailed) return;   // tenta de novo na próxima gravação (2 min)
                    list.RemoveAll(x => Same(x, h));
                    list.Add(h);
                    list = list.OrderBy(x => x.Start).Skip(Math.Max(0, list.Count - 200)).ToList();
                    Directory.CreateDirectory(Config.Dir);
                    var lines = new List<string> { "inicio;segundos;mobs;exp;cobre;itens;mortes;niveis;exp_hora;fim" };
                    foreach (var x in list)
                        lines.Add(string.Join(";", x.Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                            x.Secs, x.Kills, x.Xp, x.Copper, x.Items, x.Deaths, x.Levels, (int)x.XpHour,
                            (x.End == default(DateTime) ? x.Start.AddSeconds(x.Secs) : x.End).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
                    SafeFile.Write(FilePath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine);
                }
                catch { }
            }
        }

        public static string Money(long copper)
        {
            long g = copper / 10000, s = copper / 100 % 100, c = copper % 100;
            if (g > 0) return g + "o " + s + "p " + c + "c";
            if (s > 0) return s + "p " + c + "c";
            return c + "c";
        }

        public static string Dur(int secs)
        {
            return secs >= 3600 ? (secs / 3600) + "h" + (secs / 60 % 60).ToString("00") : (secs / 60) + "min";
        }
    }
}
