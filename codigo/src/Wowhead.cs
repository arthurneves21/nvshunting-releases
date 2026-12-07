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
            s = Regex.Replace(s, @"</(tr|div|table|p|h\d)>", "\n", RegexOptions.IgnoreCase);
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
    // conquestcapped.com (páginas "WoW Forever <Classe> Abilities", 07/12/2026). O nome em português, a descrição e o ícone
    // vêm do Wowhead pelo id. As magias que o personagem já tem (lidas do jogo pelo addon) aparecem por cima.
    public static class Catalog
    {
        static readonly Dictionary<string, string> raw = new Dictionary<string, string>
        {
            { "WARRIOR", "1|Battle Stance|2457;1|Heroic Strike|78;1|Battle Shout|6673;4|Charge|100;4|Rend|772;6|Thunder Clap|6343;8|Hamstring|1715;10|Bloodrage|2687;10|Defensive Stance|71;10|Sunder Armor|7386;10|Taunt|355;12|Overpower|7384;12|Shield Bash|72;14|Tactical Mastery|1310185;14|Demoralizing Shout|1160;14|Revenge|6572;16|Mocking Blow|694;16|Shield Block|2565;18|Disarm|676;20|Retaliation|20230;20|Victory Rush|402927;20|Cleave|845;20|Slam|1240193;22|Intimidating Shout|5246;24|Execute|5308;26|Challenging Shout|1161;28|Shield Wall|871;30|Berserker Rage|18499;30|Berserker Stance|2458;30|Intercept|20252;36|Whirlwind|1680;38|Pummel|6552;40|Mortal Strike|12294;40|Bloodthirst|23881;40|Shield Slam|23922;50|Recklessness|1719" },
            { "PALADIN", "1|Holy Light|635;1|Seal of Righteousness|20154;1|Devotion Aura|465;4|Blessing of Might|19740;4|Judgement|20271;6|Divine Protection|498;6|Holy Strike|679;6|Seal of the Crusader|21082;8|Purify|1152;8|Hammer of Justice|853;10|Lay on Hands|633;10|Blessing of Protection|1022;10|Righteous Fury|25780;10|Seal of Fury|1311649;12|Redemption|7328;14|Blessing of Wisdom|19742;16|Retribution Aura|7294;18|Blessing of Freedom|1044;20|Consecration|26573;20|Exorcism|879;20|Flash of Light|19750;20|Voice of Truth|1310897;20|Blessing of Kings|20217;20|Seal of Command|20375;22|Concentration Aura|19746;22|Seal of Justice|20164;24|Turn Undead|2878;28|Shadow Resistance Aura|19876;30|Seal of Light|20165;30|Divine Intervention|19752;30|Holy Shock|1311606;30|Holy Shield|20925;32|Frost Resistance Aura|19888;34|Divine Shield|642;36|Fire Resistance Aura|19891;38|Seal of Wisdom|20166;40|Summon Warhorse|13819;40|Hammer of the Righteous|407632;40|Light's Vigil|1310911;42|Cleanse|4987;44|Hammer of Wrath|24275;46|Blessing of Sacrifice|6940;50|Holy Wrath|2812;52|Greater Blessing of Might|25782;54|Greater Blessing of Wisdom|25894;60|Greater Blessing of Kings|25898;60|Summon Charger|23214" },
            { "HUNTER", "1|Auto Shot|75;1|Raptor Strike|2973;1|Track Beasts|1494;4|Aspect of the Monkey|13163;4|Serpent Sting|1978;6|Arcane Shot|3044;6|Hunter's Mark|1130;8|Concussive Shot|5116;10|Tame Beast|1515;10|Aspect of the Hawk|13165;10|Call Pet|883;10|Dismiss Pet|2641;10|Feed Pet|6991;10|Revive Pet|982;10|Track Humanoids|19883;12|Mend Pet|136;12|Distracting Shot|20736;12|Wing Clip|2974;14|Eagle Eye|6197;14|Eyes of the Beast|1002;14|Scare Beast|1513;16|Immolation Trap|13795;16|Mongoose Bite|1495;18|Multi-Shot|2643;18|Track Undead|19884;20|Aspect of the Cheetah|5118;20|Aimed Shot|19434;20|Disengage|781;20|Freezing Trap|1499;22|Scorpid Sting|3043;24|Beast Lore|1462;24|Track Hidden|19885;25|Summon Hawk|1293241;25|Trueshot Aura|1299346;25|Counterattack|19306;26|Rapid Fire|3045;26|Track Elementals|19880;28|Frost Trap|13809;30|Aspect of the Beast|13161;30|Feign Death|5384;30|Lacerate|24118;32|Flare|1543;32|Track Demons|19878;34|Explosive Trap|13813;36|Viper Sting|3034;40|Aspect of the Pack|13159;40|Volley|1510;40|Track Giants|19882;40|Sniper Shot|1310687;46|Aspect of the Wild|20043;50|Track Dragonkin|19879;60|Tranquilizing Shot|19801" },
            { "ROGUE", "1|Eviscerate|2098;1|Sinister Strike|1752;1|Stealth|1784;1|Pick Lock|1804;4|Backstab|53;4|Pick Pocket|921;6|Gouge|1776;8|Evasion|5277;10|Slice and Dice|5171;10|Sprint|2983;10|Sap|6770;12|Kick|1766;14|Expose Armor|8647;14|Garrote|703;16|Feint|1966;18|Ambush|8676;18|Poised|1328825;20|Rupture|1943;20|Crippling Poison|3420;20|Instant Poison|8681;22|Distract|1725;22|Vanish|1856;24|Shank|1329283;24|Detect Traps|2836;24|Mind-numbing Poison|5763;26|Cheap Shot|1833;30|Kidney Shot|408;30|Disarm Trap|1842;30|Deadly Poison|2835;32|Wound Poison|13220;34|Blind|2094;40|Safe Fall|1860;40|Mutilate|399956;40|Death Mark|1316709" },
            { "PRIEST", "1|Shoot|5019;1|Power Word: Fortitude|1243;1|Lesser Heal|2050;1|Smite|585;4|Shadow Word: Pain|589;6|Power Word: Shield|17;8|Renew|139;8|Fade|586;10|Confounding Flash|1277455;10|Starshards|10797;10|Desperate Prayer|13908;10|Divine Grace|1277370;10|Resurrection|2006;10|Hex of Weakness|9035;10|Mind Blast|8092;10|Touch of Weakness|2652;12|Inner Fire|588;14|Cure Disease|528;14|Psychic Scream|8122;16|Heal|2054;18|Dispel Magic|527;20|Contingency Plan|1277462;20|Elune's Grace|2651;20|Feedback|13896;20|Shackle Undead|9484;20|Chastise|1277331;20|Fear Ward|6346;20|Flash Heal|2061;20|Holy Fire|14914;20|Dark Sacrifice|1277324;20|Devouring Plague|2944;20|Mind Soothe|453;20|Shadowguard|18137;20|Holy Nova|15237;20|Mind Flay|15407;22|Mind Vision|2096;24|Mana Burn|8129;30|Divine Spirit|14752;30|Prayer of Healing|596;30|Mind Control|605;30|Shadow Protection|976;30|Penance|402174;32|Abolish Disease|552;32|Shadow Word: Death|1309595;34|Levitate|1706;40|Greater Heal|2060;40|Lightwell|724;40|Prayer of Mending|401859;48|Prayer of Fortitude|21562;56|Prayer of Shadow Protection|27683;60|Prayer of Spirit|27681" },
            { "SHAMAN", "1|Lightning Bolt|403;1|Rockbiter Weapon|8017;1|Healing Wave|331;4|Earth Shock|8042;4|Stoneskin Totem|8071;6|Earthbind Totem|2484;8|Stoneclaw Totem|5730;8|Lightning Shield|324;10|Flame Shock|8050;10|Searing Totem|3599;10|Flametongue Weapon|8024;10|Strength of Earth Totem|8075;12|Fire Nova|408341;12|Purge|370;12|Ancestral Spirit|2008;16|Cure Poison|526;18|Tremor Totem|8143;20|Call of the Elements|66842;20|Frost Shock|8056;20|Totemic Recall|36936;20|Frostbrand Weapon|8033;20|Ghost Wolf|2645;20|Healing Stream Totem|5394;20|Lesser Healing Wave|8004;22|Totemic Call|437009;22|Water Breathing|131;22|Cure Disease|2870;22|Poison Cleansing Totem|8166;24|Frost Resistance Totem|8181;25|Mana Tide Totem|16190;26|Magma Totem|8190;26|Far Sight|6196;26|Mana Spring Totem|5675;28|Fire Resistance Totem|8184;28|Flametongue Totem|8227;28|Water Walking|546;30|Call of the Ancestors|66843;30|Astral Recall|556;30|Grounding Totem|8177;30|Nature Resistance Totem|10595;30|Windfury Weapon|8232;30|Reincarnation|20608;32|Chain Lightning|421;32|Windfury Totem|8512;34|Sentry Totem|6495;36|Windwall Totem|15107;38|Disease Cleansing Totem|8170;40|Call of the Spirits|66844;40|Chain Heal|1064;40|Riptide|408521;42|Grace of Air Totem|8835" },
            { "MAGE", "1|Shoot|5019;1|Arcane Intellect|1459;1|Fireball|133;1|Frost Armor|168;4|Conjure Water|5504;4|Frostbolt|116;6|Conjure Food|587;6|Fire Blast|2136;8|Arcane Missiles|5143;8|Polymorph|118;10|Frost Nova|122;12|Dampen Magic|604;12|Slow Fall|130;14|Arcane Explosion|1449;16|Flamestrike|2120;18|Amplify Magic|1008;18|Remove Lesser Curse|475;20|Blink|1953;20|Evocation|12051;20|Mana Shield|1463;20|Fire Ward|543;20|Blizzard|10;20|Arcane Blast|400574;20|Pyroblast|11366;20|Ice Lance|1312002;22|Scorch|2948;22|Frost Ward|6143;24|Counterspell|2139;25|Arcane Wrath|1326079;26|Cone of Cold|120;28|Conjure Mana Agate|759;30|Ice Armor|7302;30|Blast Wave|11113;34|Mage Armor|6117;38|Conjure Mana Jade|3552;40|Frostfire Bolt|401502;40|Ice Barrier|11426;56|Arcane Brilliance|23028;60|Polymorph: Cow|28270;60|Felfire|24530" },
            { "WARLOCK", "1|Shoot|5019;1|Demon Skin|687;1|Summon Imp|688;1|Immolate|348;1|Shadow Bolt|686;4|Corruption|172;4|Curse of Weakness|702;6|Life Tap|1454;8|Bane of Agony|980;8|Fear|5782;10|Drain Soul|1120;10|Create Healthstone|6201;10|Summon Voidwalker|697;12|Health Funnel|755;14|Curse of Recklessness|704;14|Drain Life|689;16|Unending Breath|5697;18|Create Soulstone|693;18|Searing Pain|5676;20|Curse of the Elements|440892;20|Demon Armor|706;20|Ritual of Summoning|698;20|Summon Incubus|713;20|Summon Succubus|712;20|Rain of Fire|5740;20|Shadowburn|17877;22|Eye of Kilrogg|126;24|Drain Mana|5138;24|Sense Demons|5500;25|Conflagrate|1293817;26|Curse of Tongues|1714;26|Detect Invisibility|132;28|Banish|710;28|Create Firestone|6366;30|Subjugate Demon|1098;30|Summon Felhunter|691;30|Hellfire|1949;30|Siphon Life|18265;32|Shadow Ward|6229;36|Create Spellstone|2362;40|Howl of Terror|5484;40|Incinerate|412758;42|Death Coil|6789;48|Soul Fire|6353;50|Inferno|1122;60|Bane of Doom|603" },
            { "DRUID", "1|Wrath|5176;1|Healing Touch|5185;1|Mark of the Wild|1126;4|Moonfire|8921;4|Rejuvenation|774;6|Thorns|467;8|Entangling Roots|339;10|Nature's Grasp|16689;10|Teleport: Moonglade|18960;10|Bear Form|5487;10|Demoralizing Roar|99;10|Growl|6795;10|Maul|6807;12|Enrage|5229;12|Regrowth|8936;12|Revive|437138;14|Bash|5211;14|Cure Poison|8946;16|Aquatic Form|1066;16|Swipe|779;18|Faerie Fire|770;18|Hibernate|2637;20|Omen of Clarity|16864;20|Starfire|2912;20|Cat Form|768;20|Claw|1082;20|Prowl|5215;20|Rip|1079;20|Shred|5221;20|Rebirth|20484;22|Soothe Animal|2908;24|Ferocious Bite|1328618;24|Rake|1822;24|Remove Curse|2782;25|Insect Swarm|5570;25|Lacerate|1328617;26|Dash|1850;26|Abolish Poison|2893;28|Challenging Roar|5209;28|Cower|8998;30|Travel Form|783;30|Tranquility|740;32|Ravage|6785;36|Frenzied Regeneration|22842;36|Pounce|9005;40|Hurricane|16914;40|Dire Bear Form|9634;40|Innervate|29166;40|Primal Bite|407995;40|Wild Growth|408120;44|Barkskin|22812;50|Gift of the Wild|21849" },
        };

        public static List<SpellEntry> For(string token)
        {
            var l = new List<SpellEntry>();
            string s;
            if (!raw.TryGetValue(token ?? "", out s)) return l;
            foreach (var part in s.Split(';'))
            {
                var p = part.Split('|');
                int lvl, id;
                if (p.Length != 3 || !int.TryParse(p[0], out lvl) || !int.TryParse(p[2], out id)) continue;
                var e = new SpellEntry { EnName = p[1], Learned = false };
                e.Ranks.Add(new SpellRank { Id = id, Lvl = lvl });
                l.Add(e);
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
                    if (!cd.Spells.Any(x => x.Ranks.Any(r => r.Id == e.Ranks[0].Id))) { e.Dim = g != null; cd.Spells.Add(e); }
                res[t] = cd;
            }
            foreach (var kv in game) if (!res.ContainsKey(kv.Key)) res[kv.Key] = kv.Value;
            return res;
        }
    }
}
