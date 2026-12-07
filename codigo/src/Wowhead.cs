using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NvsHunting
{
    // 1.88: o que cada magia faz e o ícone dela, tirados do site (Wowhead, banco do WoW: Forever em português).
    // Baixa no SEU PC na 1ª vez que a magia aparece na tela e guarda em %AppData%\NvsHunting\site (não precisa de novo).
    //   dados:  https://nether.wowhead.com/tooltip/spell/<id>?dataEnv=16&locale=8   (16 = WoW: Forever, 8 = português)
    //   ícone:  https://wow.zamimg.com/images/wow/icons/large/<icone>.jpg
    public sealed class WhInfo { public string Name = "", Icon = "", Text = ""; public int Cast = -1; }

    public static class Wowhead
    {
        public const int DataEnv = 16, Locale = 8;
        static string Dir { get { return Path.Combine(Config.Dir, "site"); } }
        static readonly Dictionary<int, WhInfo> mem = new Dictionary<int, WhInfo>();
        static readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
        static readonly HashSet<string> pending = new HashSet<string>();
        static readonly Dictionary<string, DateTime> failedAt = new Dictionary<string, DateTime>();
        static readonly Semaphore slots = new Semaphore(4, 4);
        public static volatile int Version;          // sobe a cada coisa nova que chega (a tela redesenha)
        public static volatile bool Offline;         // a última tentativa falhou por rede
        public static bool Enabled = true;

        static Wowhead()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2 no .NET 4.x
        }

        // Dados da magia (null = ainda não tem; já pediu para baixar)
        public static WhInfo Get(int id)
        {
            if (id <= 0) return null;
            lock (mem)
            {
                WhInfo w;
                if (mem.TryGetValue(id, out w)) return w;
                var f = Path.Combine(Dir, id + ".txt");
                if (File.Exists(f)) { w = ReadFile(f); if (w != null) { mem[id] = w; return w; } }
            }
            Queue("s" + id, () => FetchSpell(id));
            return null;
        }

        public static Bitmap IconImage(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return null;
            icon = Regex.Replace(icon.ToLowerInvariant(), "[^a-z0-9_]", "");
            lock (icons)
            {
                Bitmap b;
                if (icons.TryGetValue(icon, out b)) return b;
                var f = Path.Combine(Dir, "icon_" + icon + ".jpg");
                if (File.Exists(f))
                {
                    try { using (var t = new Bitmap(f)) b = Crop(t); icons[icon] = b; return b; } catch { }
                }
            }
            Queue("i" + icon, () => FetchIcon(icon));
            return null;
        }

        // o ícone "large" do site tem 56×56 com uma borda; corta a borda para ficar igual ao do jogo
        static Bitmap Crop(Bitmap t)
        {
            int m = Math.Max(0, (int)Math.Round(t.Width * 0.07));
            var r = new Rectangle(m, m, t.Width - 2 * m, t.Height - 2 * m);
            var b = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(b)) g.DrawImage(t, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            return b;
        }

        static void Queue(string key, Action work)
        {
            if (!Enabled) return;
            lock (pending)
            {
                DateTime t;
                if (pending.Contains(key) || (failedAt.TryGetValue(key, out t) && (DateTime.Now - t).TotalMinutes < 10)) return;
                pending.Add(key);
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                slots.WaitOne();
                try { work(); lock (pending) failedAt.Remove(key); Offline = false; }
                catch { lock (pending) failedAt[key] = DateTime.Now; Offline = true; }
                finally { slots.Release(); lock (pending) pending.Remove(key); }
            });
        }

        static byte[] Download(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "NvsHunting/" + Program.Version;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        static void FetchSpell(int id)
        {
            string json = Encoding.UTF8.GetString(Download("https://nether.wowhead.com/tooltip/spell/" + id + "?dataEnv=" + DataEnv + "&locale=" + Locale));
            var w = Parse(json);
            if (w == null) throw new InvalidDataException("sem dados");
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, id + ".txt"), w.Name + "\n" + w.Icon + "\n" + w.Cast + "\n" + w.Text, Encoding.UTF8);
            lock (mem) mem[id] = w;
            Version++;
            if (w.Icon.Length > 0) IconImage(w.Icon);
        }

        static void FetchIcon(string icon)
        {
            var bytes = Download("https://wow.zamimg.com/images/wow/icons/large/" + icon + ".jpg");
            Directory.CreateDirectory(Dir);
            var f = Path.Combine(Dir, "icon_" + icon + ".jpg");
            File.WriteAllBytes(f, bytes);
            using (var t = new Bitmap(f)) { var b = Crop(t); lock (icons) icons[icon] = b; }
            Version++;
        }

        static WhInfo ReadFile(string f)
        {
            try
            {
                var lines = File.ReadAllText(f, Encoding.UTF8).Split(new[] { '\n' }, 4);
                if (lines.Length < 3) return null;
                int c; int.TryParse(lines[2], out c);
                return new WhInfo { Name = lines[0], Icon = lines[1], Cast = c, Text = lines.Length > 3 ? lines[3] : "" };
            }
            catch { return null; }
        }

        // {"name":"Seta Sombria","quality":-1,"icon":"spell_shadow_shadowbolt","tooltip":"<table>…</table>", …}
        public static WhInfo Parse(string json)
        {
            string name = JStr(json, "name"), icon = JStr(json, "icon"), tip = JStr(json, "tooltip");
            if (name == null && tip == null) return null;
            var w = new WhInfo { Name = name ?? "", Icon = icon ?? "" };
            string html = tip ?? "";
            // tempo de conjurar, antes de tirar o HTML ("1.7 s de conjuração" / "Conjuração de 1,7 s" / "Instantâneo")
            string plain = HtmlToText(html);
            var m = Regex.Match(plain, @"(\d+(?:[.,]\d+)?)\s*(?:s|seg|segundos?)\s+(?:de\s+)?(?:conjura|lança|tempo)", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(plain, @"(?:conjura\w*|tempo de lançamento)\D{0,12}(\d+(?:[.,]\d+)?)\s*(?:s|seg)", RegexOptions.IgnoreCase);
            if (m.Success) { double s; if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out s)) w.Cast = (int)Math.Round(s * 1000); }
            else if (Regex.IsMatch(plain, @"instant[âa]ne|canaliza", RegexOptions.IgnoreCase)) w.Cast = 0;
            // fórmulas que o site deixa entre colchetes: "[10.8 * ((((1))))]" → 11; "[(30 + Espírito) * (1)]" → "30 + Espírito"
            plain = Regex.Replace(plain, @"\[([^\[\]]*)\]", x => Formula(x.Groups[1].Value));
            plain = Regex.Replace(plain, @"(?<=\p{Ll})(?=Requer )", "\n");                           // "lançamentoRequer" → 2 linhas
            plain = Regex.Replace(plain, @"(^|\n)Requer (Guerreiro|Paladino|Caçador|Ladino|Sacerdote|Xamã|Mago|Bruxo|Druida)(?=\n|$)", "");
            // a linha "Nível 60" do site é o nível da página, não da magia: sai
            plain = Regex.Replace(plain, @"(^|\n)N[íi]vel \d+(?=\n|$)", "$1");
            // primeira linha é o nome — tira para não repetir no balão
            if (w.Name.Length > 0 && plain.StartsWith(w.Name)) plain = plain.Substring(w.Name.Length).TrimStart('\n', ' ');
            w.Text = plain;
            return w;
        }

        static string Formula(string f)
        {
            string t = Regex.Replace(f, @"\s*\*\s*\(+\s*1\s*\)+", "");          // "* (1)" não muda nada
            double v;
            if (Regex.IsMatch(t, @"^[\d\s.+\-*/()]+$") && Eval(t, out v)) return Math.Round(v).ToString(CultureInfo.InvariantCulture);
            t = t.Trim();
            while (t.StartsWith("(") && t.EndsWith(")") && t.IndexOf(')') == t.Length - 1) t = t.Substring(1, t.Length - 2).Trim();
            return t;
        }

        // conta simples (+ - * / e parênteses) para as fórmulas do site
        static bool Eval(string s, out double v)
        {
            int i = 0; v = 0;
            try { v = Expr(s.Replace(" ", ""), ref i); return i == s.Replace(" ", "").Length; } catch { return false; }
        }
        static double Expr(string s, ref int i) { double v = Term(s, ref i); while (i < s.Length && (s[i] == '+' || s[i] == '-')) { char o = s[i++]; double r = Term(s, ref i); v = o == '+' ? v + r : v - r; } return v; }
        static double Term(string s, ref int i) { double v = Atom(s, ref i); while (i < s.Length && (s[i] == '*' || s[i] == '/')) { char o = s[i++]; double r = Atom(s, ref i); v = o == '*' ? v * r : v / r; } return v; }
        static double Atom(string s, ref int i)
        {
            if (s[i] == '(') { i++; double v = Expr(s, ref i); if (s[i] != ')') throw new FormatException(); i++; return v; }
            if (s[i] == '-') { i++; return -Atom(s, ref i); }
            int st = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
            return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
        }

        public static string HtmlToText(string html)
        {
            string s = Regex.Replace(html ?? "", @"<!--.*?-->", "", RegexOptions.Singleline);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(tr|div|table|p|h\d)>|<table", "\n$0", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</t[hd]>", "  ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"[ \t ]+", " ");
            s = Regex.Replace(s, @" *\n *", "\n");
            s = Regex.Replace(s, @"\n{2,}", "\n");
            return s.Trim();
        }

        static string JStr(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return null;
            string v = m.Groups[1].Value;
            return Regex.Replace(v, @"\\(u[0-9a-fA-F]{4}|.)", x =>
            {
                string e = x.Groups[1].Value;
                if (e.Length == 5) return ((char)Convert.ToInt32(e.Substring(1), 16)).ToString();
                switch (e[0]) { case 'n': return "\n"; case 't': return "\t"; case 'r': return ""; case 'b': return ""; case 'f': return ""; default: return e; }
            });
        }
    }

    // 1.88: lista de magias de cada classe do WoW: Forever (nível em que aprende + id do 1º grau no Wowhead), tirada de
    // conquestcapped.com (páginas "WoW Forever <Classe> Abilities", 07/12/2026). 1.91: ids de TODOS os graus (do Classic, que o
    // Forever mantém — ex.: Imolação 8 graus, igual à metabot.gg) juntados de DoMeWhen-Classic e LibClassicDurations (GitHub). O nome em português, a descrição e o ícone
    // vêm do Wowhead pelo id. As magias que o personagem já tem (lidas do jogo pelo addon) aparecem por cima.
    public static class Catalog
    {
        static readonly Dictionary<string, string> raw = new Dictionary<string, string>
        {
            { "WARRIOR", "1|Battle Stance|2457;1|Heroic Strike|78,284,285,1608,11564,11565,11566,11567,25286;1|Battle Shout|6673,5242,6192,11549,11550,11551,25289;4|Charge|100,6178,11578;4|Rend|772,6546,6547,6548,11572,11573,11574;6|Thunder Clap|6343,8198,8204,8205,11580,11581;8|Hamstring|1715,7372,7373;10|Bloodrage|2687;10|Defensive Stance|71;10|Sunder Armor|7386,7405,8380,11596,11597;10|Taunt|355;12|Overpower|7384,7887,11584,11585;12|Shield Bash|72,1671,1672;14|Tactical Mastery|1310185;14|Demoralizing Shout|1160,6190,11554,11555,11556;14|Revenge|6572,6574,7379,11600,11601,25288;16|Mocking Blow|694,7400,7402,20559,20560;16|Shield Block|2565;18|Disarm|676;20|Retaliation|20230;20|Victory Rush|402927;20|Cleave|845,7369,11608,11609,20569;20|Slam|1240193;22|Intimidating Shout|5246;24|Execute|5308,20658,20660,20661,20662;26|Challenging Shout|1161;28|Shield Wall|871;30|Berserker Rage|18499;30|Berserker Stance|2458;30|Intercept|20252,20616,20617;36|Whirlwind|1680;38|Pummel|6552,6554;40|Mortal Strike|12294,21551,21552,21553;40|Bloodthirst|23881,23892,23893,23894;40|Shield Slam|23922,23923,23924,23925;50|Recklessness|1719" },
            { "PALADIN", "1|Holy Light|635,639,647,1026,1042,3472,10328,10329,25929;1|Seal of Righteousness|20154;1|Devotion Aura|465,643,1032,10290,10291,10292,10293;4|Blessing of Might|19740,19834,19835,19836,19837,19838,25291;4|Judgement|20271;6|Divine Protection|498,5573;6|Holy Strike|679;6|Seal of the Crusader|21082,20162,20305,20306,20307,20308;8|Purify|1152;8|Hammer of Justice|853,5588,5589,10308;10|Lay on Hands|633,2800,10310;10|Blessing of Protection|1022,5599,10278;10|Righteous Fury|25780;10|Seal of Fury|1311649;12|Redemption|7328,10322,10324,20772,20773;14|Blessing of Wisdom|19742,19850,19852,19853,19854,25290;16|Retribution Aura|7294,10298,10299,10300,10301;18|Blessing of Freedom|1044;20|Consecration|26573,20116,20922,20923,20924;20|Exorcism|879,5614,5615,10312,10313,10314;20|Flash of Light|19750,19939,19940,19941,19942,19943;20|Voice of Truth|1310897;20|Blessing of Kings|20217;20|Seal of Command|20375,20915,20918,20919,20920;22|Concentration Aura|19746;22|Seal of Justice|20164;24|Turn Undead|2878,5627;28|Shadow Resistance Aura|19876,19895,19896;30|Seal of Light|20165,20347,20348,20349;30|Divine Intervention|19752;30|Holy Shock|1311606;30|Holy Shield|20925,20927,20928;32|Frost Resistance Aura|19888,19897,19898;34|Divine Shield|642,1020;36|Fire Resistance Aura|19891,19899,19900;38|Seal of Wisdom|20166,20356,20357;40|Summon Warhorse|13819;40|Hammer of the Righteous|407632;40|Light's Vigil|1310911;42|Cleanse|4987;44|Hammer of Wrath|24275,24239,24274;46|Blessing of Sacrifice|6940,20729;50|Holy Wrath|2812;52|Greater Blessing of Might|25782,25916;54|Greater Blessing of Wisdom|25894,25918;60|Greater Blessing of Kings|25898;60|Summon Charger|23214" },
            { "HUNTER", "1|Auto Shot|75;1|Raptor Strike|2973,14260,14261,14262,14263,14264,14265,14266;1|Track Beasts|1494;4|Aspect of the Monkey|13163;4|Serpent Sting|1978,13549,13550,13551,13552,13553,13554,13555,25295;6|Arcane Shot|3044,14281,14282,14283,14284,14285,14286,14287;6|Hunter's Mark|1130,14323,14324,14325,19421,19422,19423,19424,19425;8|Concussive Shot|5116;10|Tame Beast|1515;10|Aspect of the Hawk|13165,14318,14319,14320,14321,14322,25296;10|Call Pet|883;10|Dismiss Pet|2641;10|Feed Pet|6991;10|Revive Pet|982;10|Track Humanoids|19883;12|Mend Pet|136,3111,3661,3662,13542,13543,13544;12|Distracting Shot|20736,14274,15629,15630,15631,15632;12|Wing Clip|2974,14267,14268;14|Eagle Eye|6197;14|Eyes of the Beast|1002;14|Scare Beast|1513,14326,14327;16|Immolation Trap|13795,14302,14303,14304,14305;16|Mongoose Bite|1495,14269,14270,14271;18|Multi-Shot|2643,14288,14289,14290,25294;18|Track Undead|19884;20|Aspect of the Cheetah|5118;20|Aimed Shot|19434,20900,20901,20902,20903,20904;20|Disengage|781,14272,14273;20|Freezing Trap|1499,14310,14311;22|Scorpid Sting|3043,14275,14276,14277;24|Beast Lore|1462;24|Track Hidden|19885;25|Summon Hawk|1293241;25|Trueshot Aura|1299346;25|Counterattack|19306,20909,20910;26|Rapid Fire|3045;26|Track Elementals|19880;28|Frost Trap|13809;30|Aspect of the Beast|13161;30|Feign Death|5384;30|Lacerate|24118;32|Flare|1543;32|Track Demons|19878;34|Explosive Trap|13813,14316,14317;36|Viper Sting|3034,14279,14280;40|Aspect of the Pack|13159;40|Volley|1510,14294,14295;40|Track Giants|19882;40|Sniper Shot|1310687;46|Aspect of the Wild|20043,20190;50|Track Dragonkin|19879;60|Tranquilizing Shot|19801" },
            { "ROGUE", "1|Eviscerate|2098,6760,6761,6762,8623,8624,11129,11300,31016;1|Sinister Strike|1752,1757,1758,1759,1760,8621,11293,11294;1|Stealth|1784,1785,1786,1787;1|Pick Lock|1804;4|Backstab|53,2589,2590,2591,8721,11279,11280,11281,25300;4|Pick Pocket|921;6|Gouge|1776,1777,8629,11285,11286;8|Evasion|5277;10|Slice and Dice|5171,6774;10|Sprint|2983,8696,11305;10|Sap|6770,2070,11297;12|Kick|1766,1767,1768,1769;14|Expose Armor|8647,8649,8650,11197,11198;14|Garrote|703,8631,8632,8633,11289,11290;16|Feint|1966,6768,8637,11303,25302;18|Ambush|8676,8724,8725,11267,11268,11269;18|Poised|1328825;20|Rupture|1943,8639,8640,11273,11274,11275;20|Crippling Poison|3420;20|Instant Poison|8681,323,8687,8691,11341,11342,11343;22|Distract|1725;22|Vanish|1856;24|Shank|1329283;24|Detect Traps|2836;24|Mind-numbing Poison|5763,8694,11400;26|Cheap Shot|1833;30|Kidney Shot|408,8643;30|Disarm Trap|1842;30|Deadly Poison|2835,2837,11357,11358,25347;32|Wound Poison|13220,13228,13229,13230;34|Blind|2094;40|Safe Fall|1860;40|Mutilate|399956;40|Death Mark|1316709" },
            { "PRIEST", "1|Shoot|5019;1|Power Word: Fortitude|1243,1244,1245,2791,10937,10938;1|Lesser Heal|2050,2052,2053;1|Smite|585,591,598,984,1004,6060,10933,10934;4|Shadow Word: Pain|589,594,970,992,2767,10892,10893,10894;6|Power Word: Shield|17,592,600,3747,6065,6066,10898,10899,10900,10901;8|Renew|139,6074,6075,6076,6077,6078,10927,10928,10929,25315;8|Fade|586,9578,9579,9592,10941,10942;10|Confounding Flash|1277455;10|Starshards|10797,19296,19299,19302,19303,19304,19305;10|Desperate Prayer|13908;10|Divine Grace|1277370;10|Resurrection|2006,2010,10880,10881,20770;10|Hex of Weakness|9035,19281,19282,19283,19284,19285;10|Mind Blast|8092,8102,8103,8104,8105,8106,10945,10946,10947;10|Touch of Weakness|2652;12|Inner Fire|588,602,1006,7128,10951,10952;14|Cure Disease|528;14|Psychic Scream|8122,8124,10888,10890;16|Heal|2054,2055,6063,6064;18|Dispel Magic|527,988;20|Contingency Plan|1277462;20|Elune's Grace|2651,19289,19291,19292,19293;20|Feedback|13896,19271,19273,19274,19275;20|Shackle Undead|9484,9485,10955;20|Chastise|1277331;20|Fear Ward|6346;20|Flash Heal|2061,9472,9473,9474,10915,10916,10917;20|Holy Fire|14914,15261,15262,15263,15264,15265,15266,15267;20|Dark Sacrifice|1277324;20|Devouring Plague|2944,19276,19277,19278,19279,19280;20|Mind Soothe|453,8192,10953;20|Shadowguard|18137;20|Holy Nova|15237,15430,15431,27799,27800,27801;20|Mind Flay|15407,17311,17312,17313,17314,18807;22|Mind Vision|2096,10909;24|Mana Burn|8129;30|Divine Spirit|14752,14818,14819,27841;30|Prayer of Healing|596,996,10960,10961,25316;30|Mind Control|605,10911,10912;30|Shadow Protection|976,10957,10958;30|Penance|402174;32|Abolish Disease|552;32|Shadow Word: Death|1309595;34|Levitate|1706;40|Greater Heal|2060,10963,10964,10965,25314;40|Lightwell|724,27870,27871;40|Prayer of Mending|401859;48|Prayer of Fortitude|21562,21564;56|Prayer of Shadow Protection|27683;60|Prayer of Spirit|27681" },
            { "SHAMAN", "1|Lightning Bolt|403,529,548,915,943,6041,10391,10392,15207,15208;1|Rockbiter Weapon|8017,8018,8019,10399,16314,16315,16316;1|Healing Wave|331,332,547,913,939,959,8005,10395,10396,25357;4|Earth Shock|8042,8044,8045,8046,10412,10413,10414;4|Stoneskin Totem|8071,8154,8155,10406,10407,10408;6|Earthbind Totem|2484;8|Stoneclaw Totem|5730,6390,6391,6392,10427,10428;8|Lightning Shield|324,325,905,945,8134,10431,10432;10|Flame Shock|8050,8052,8053,10447,10448,29228;10|Searing Totem|3599,6363,6364,6365,10437,10438;10|Flametongue Weapon|8024,8027,8030,16339,16341,16342;10|Strength of Earth Totem|8075,8160,8161,10442,25361;12|Fire Nova|408341;12|Purge|370,8012;12|Ancestral Spirit|2008,20609,20610,20776,20777;16|Cure Poison|526;18|Tremor Totem|8143;20|Call of the Elements|66842;20|Frost Shock|8056,8058,10472,10473;20|Totemic Recall|36936;20|Frostbrand Weapon|8033,8038,10456,16355,16356;20|Ghost Wolf|2645;20|Healing Stream Totem|5394,6375,6377,10462,10463;20|Lesser Healing Wave|8004,8008,8010,10466,10467,10468;22|Totemic Call|437009;22|Water Breathing|131;22|Cure Disease|2870;22|Poison Cleansing Totem|8166;24|Frost Resistance Totem|8181,10478,10479;25|Mana Tide Totem|16190,17354,17359;26|Magma Totem|8190,10585,10586,10587;26|Far Sight|6196;26|Mana Spring Totem|5675,10495,10496,10497;28|Fire Resistance Totem|8184,10537,10538;28|Flametongue Totem|8227,8249,10526,16387;28|Water Walking|546;30|Call of the Ancestors|66843;30|Astral Recall|556;30|Grounding Totem|8177;30|Nature Resistance Totem|10595,10600,10601;30|Windfury Weapon|8232,8235,10486,16362;30|Reincarnation|20608;32|Chain Lightning|421,930,2860,10605;32|Windfury Totem|8512,10613,10614;34|Sentry Totem|6495;36|Windwall Totem|15107,15111,15112;38|Disease Cleansing Totem|8170;40|Call of the Spirits|66844;40|Chain Heal|1064,10622,10623;40|Riptide|408521;42|Grace of Air Totem|8835,10627,25359" },
            { "MAGE", "1|Shoot|5019;1|Arcane Intellect|1459,1460,1461,10156,10157;1|Fireball|133,143,145,3140,8400,8401,8402,10148,10149,10150,10151,25306;1|Frost Armor|168,7300,7301;4|Conjure Water|5504,5505,5506,6127,10138,10139,10140;4|Frostbolt|116,205,837,7322,8406,8407,8408,10179,10180,10181,25304;6|Conjure Food|587,597,990,6129,10144,10145,28612;6|Fire Blast|2136,2137,2138,8412,8413,10197,10199;8|Arcane Missiles|5143,5144,5145,8416,8417,10211,10212,25345;8|Polymorph|118,12824,12825,12826,28270,28271,28272;10|Frost Nova|122,865,6131,10230;12|Dampen Magic|604,8450,8451,10173,10174;12|Slow Fall|130;14|Arcane Explosion|1449,8437,8438,8439,10201,10202;16|Flamestrike|2120,2121,8422,8423,10215,10216;18|Amplify Magic|1008,8455,10169,10170;18|Remove Lesser Curse|475;20|Blink|1953;20|Evocation|12051;20|Mana Shield|1463,8494,8495,10191,10192,10193;20|Fire Ward|543,8457,8458,10223,10225;20|Blizzard|10,6141,8427,10185,10186,10187;20|Arcane Blast|400574;20|Pyroblast|11366,12505,12522,12523,12524,12525,12526,18809;20|Ice Lance|1312002;22|Scorch|2948,8444,8445,8446,10205,10206,10207;22|Frost Ward|6143,8461,8462,10177,28609;24|Counterspell|2139;25|Arcane Wrath|1326079;26|Cone of Cold|120,8492,10159,10160,10161;28|Conjure Mana Agate|759;30|Ice Armor|7302,7320,10219,10220;30|Blast Wave|11113,13018,13019,13020,13021;34|Mage Armor|6117,22782,22783;38|Conjure Mana Jade|3552;40|Frostfire Bolt|401502;40|Ice Barrier|11426,13031,13032,13033;56|Arcane Brilliance|23028;60|Polymorph: Cow|28270,118,12824,12825,12826,28271,28272;60|Felfire|24530" },
            { "WARLOCK", "1|Shoot|5019;1|Demon Skin|687,696;1|Summon Imp|688;1|Immolate|348,707,1094,2941,11665,11667,11668,25309;1|Shadow Bolt|686,695,705,1088,1106,7641,11659,11660,11661,25307;4|Corruption|172,6222,6223,7648,11671,11672,25311;4|Curse of Weakness|702,1108,6205,7646,11707,11708;6|Life Tap|1454,1455,1456,11687,11688,11689;8|Bane of Agony|980,1014,6217,11711,11712,11713;8|Fear|5782,6213,6215;10|Drain Soul|1120,8288,8289,11675;10|Create Healthstone|6201;10|Summon Voidwalker|697;12|Health Funnel|755,3698,3699,3700,11693,11694,11695;14|Curse of Recklessness|704,7658,7659,11717;14|Drain Life|689,699,709,7651,11699,11700;16|Unending Breath|5697;18|Create Soulstone|693;18|Searing Pain|5676,17919,17920,17921,17922,17923;20|Curse of the Elements|440892;20|Demon Armor|706,1086,11733,11734,11735;20|Ritual of Summoning|698;20|Summon Incubus|713;20|Summon Succubus|712;20|Rain of Fire|5740,6219,11677,11678,20754;20|Shadowburn|17877,18867,18868,18869,18870,18871;22|Eye of Kilrogg|126;24|Drain Mana|5138;24|Sense Demons|5500;25|Conflagrate|1293817;26|Curse of Tongues|1714,11719;26|Detect Invisibility|132,2970,11743;28|Banish|710,18647;28|Create Firestone|6366;30|Subjugate Demon|1098,11725,11726;30|Summon Felhunter|691;30|Hellfire|1949,11683,11684;30|Siphon Life|18265,18879,18880,18881,18927,18928,18929;32|Shadow Ward|6229,11739,11740,28610;36|Create Spellstone|2362;40|Howl of Terror|5484,17928;40|Incinerate|412758;42|Death Coil|6789,17925,17926;48|Soul Fire|6353,17924;50|Inferno|1122;60|Bane of Doom|603" },
            { "DRUID", "1|Wrath|5176,5177,5178,5179,5180,6780,8905,9912;1|Healing Touch|5185,5186,5187,5188,5189,6778,8903,9758,9888,9889,25297;1|Mark of the Wild|1126,5232,5234,6756,8907,9884,9885;4|Moonfire|8921,8924,8925,8926,8927,8928,8929,9833,9834,9835;4|Rejuvenation|774,1058,1430,2090,2091,3627,8910,9839,9840,9841,25299;6|Thorns|467,782,1075,8914,9756,9910;8|Entangling Roots|339,1062,5195,5196,9852,9853;10|Nature's Grasp|16689,16810,16811,16812,16813,17329;10|Teleport: Moonglade|18960;10|Bear Form|5487;10|Demoralizing Roar|99,1735,9490,9747,9898;10|Growl|6795;10|Maul|6807,6808,6809,8972,9745,9880,9881;12|Enrage|5229;12|Regrowth|8936,8938,8939,8940,8941,9750,9856,9857,9858;12|Revive|437138;14|Bash|5211,6798,8983;14|Cure Poison|8946;16|Aquatic Form|1066;16|Swipe|779,769,780,9754,9908;18|Faerie Fire|770,778,9749,9907;18|Hibernate|2637,18657,18658;20|Omen of Clarity|16864;20|Starfire|2912,8949,8950,8951,9875,9876,25298;20|Cat Form|768;20|Claw|1082,3029,5201,9849,9850;20|Prowl|5215,6783,9913;20|Rip|1079,9492,9493,9752,9894,9896;20|Shred|5221,6800,8992,9829,9830;20|Rebirth|20484,20739,20742,20747,20748;22|Soothe Animal|2908,8955,9901;24|Ferocious Bite|1328618;24|Rake|1822,1823,1824,9904;24|Remove Curse|2782;25|Insect Swarm|5570,24974,24975,24976,24977;25|Lacerate|1328617;26|Dash|1850,9821;26|Abolish Poison|2893;28|Challenging Roar|5209;28|Cower|8998,9000,9892;30|Travel Form|783;30|Tranquility|740,8918,9862,9863;32|Ravage|6785,6787,9866,9867;36|Frenzied Regeneration|22842,22895,22896;36|Pounce|9005,9823,9827;40|Hurricane|16914;40|Dire Bear Form|9634;40|Innervate|29166;40|Primal Bite|407995;40|Wild Growth|408120;44|Barkskin|22812;50|Gift of the Wild|21849,21850" },
        };

        public static List<SpellEntry> For(string token)
        {
            var l = new List<SpellEntry>();
            string s;
            if (!raw.TryGetValue(token ?? "", out s)) return l;
            foreach (var part in s.Split(';'))
            {
                var p = part.Split('|');
                int lvl;
                if (p.Length != 3 || !int.TryParse(p[0], out lvl)) continue;
                var e = new SpellEntry { EnName = p[1], Learned = false };
                bool first = true;
                foreach (var sid in p[2].Split(','))
                {
                    int id; if (!int.TryParse(sid, out id)) continue;
                    // nível do 1º grau vem da lista; dos outros, do site ("Requer nível 20")
                    e.Ranks.Add(new SpellRank { Id = id, Lvl = first ? lvl : 0, FromSite = !first });
                    first = false;
                }
                if (e.Ranks.Count > 0) l.Add(e);
            }
            return l;
        }

        // Junta: as magias lidas do jogo (com todos os graus) + as do catálogo que não estão lá (ainda não aprendidas ou
        // jogo ainda não lido). Toda classe aparece com a lista, mesmo sem nunca ter logado com ela.
        public static Dictionary<string, ClassData> Merge(Dictionary<string, ClassData> game)
        {
            var res = new Dictionary<string, ClassData>();
            foreach (var t in SpellBook.Tokens)
            {
                ClassData g; game.TryGetValue(t, out g);
                var cd = new ClassData { Token = t, Name = g != null ? g.Name : SpellBook.NameOf(t), Char = g != null ? g.Char : "", At = g != null ? g.At : 0 };
                cd.FromGame = g != null;
                if (g != null) cd.Spells.AddRange(g.Spells);
                foreach (var e in For(t))
                {
                    var have = cd.Spells.FirstOrDefault(x => x.Ranks.Any(r => e.Ranks.Any(q => q.Id == r.Id)));
                    if (have == null) { e.Dim = g != null; cd.Spells.Add(e); continue; }
                    // magia que ele já tem: junta os graus que faltam (os mais altos, que ainda vai aprender), do site
                    foreach (var r in e.Ranks) if (!have.Ranks.Any(x => x.Id == r.Id)) { r.FromSite = true; r.Lvl = 0; have.Ranks.Add(r); }
                }
                res[t] = cd;
            }
            foreach (var kv in game) if (!res.ContainsKey(kv.Key)) res[kv.Key] = kv.Value;
            return res;
        }
    }
}
