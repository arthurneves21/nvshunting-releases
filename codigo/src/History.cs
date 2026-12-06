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

    public static class History
    {
        static readonly object gate = new object();
        public static string FilePath { get { return Path.Combine(Config.Dir, "historico.csv"); } }

        public static List<Hunt> Load()
        {
            var list = new List<Hunt>();
            lock (gate)
            {
                try
                {
                    if (!File.Exists(FilePath)) return list;
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var p = line.Split(';');
                        if (p.Length < 9 || p[0] == "inicio") continue;
                        DateTime d;
                        if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                        var h = new Hunt
                        {
                            Start = d, Secs = int.Parse(p[1]), Kills = int.Parse(p[2]), Xp = long.Parse(p[3]),
                            Copper = long.Parse(p[4]), Items = int.Parse(p[5]), Deaths = int.Parse(p[6]), Levels = int.Parse(p[7])
                        };
                        DateTime e;
                        h.End = p.Length >= 10 && DateTime.TryParseExact(p[9], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out e) ? e : d.AddSeconds(h.Secs);
                        list.Add(h);
                    }
                }
                catch { }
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
                    list.RemoveAll(x => Same(x, h));
                    list.Add(h);
                    list = list.OrderBy(x => x.Start).Skip(Math.Max(0, list.Count - 200)).ToList();
                    Directory.CreateDirectory(Config.Dir);
                    var lines = new List<string> { "inicio;segundos;mobs;exp;cobre;itens;mortes;niveis;exp_hora;fim" };
                    foreach (var x in list)
                        lines.Add(string.Join(";", x.Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                            x.Secs, x.Kills, x.Xp, x.Copper, x.Items, x.Deaths, x.Levels, (int)x.XpHour,
                            (x.End == default(DateTime) ? x.Start.AddSeconds(x.Secs) : x.End).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
                    File.WriteAllLines(FilePath, lines);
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
