using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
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
        public bool OnlyDefend = true;
        public bool RestBeforePull = true;   // caçando sozinho: só puxa se vida/mana/pet aguentam mais um mob
        public string RestKey = "";          // tecla opcional para recuperar mana no descanso (beber etc.)
        public int HuntRange = 2;            // caçando: 1 perto, 2 média, 3 longe (distância na tela até a plaquinha)
        public bool ClickMoveLoot = true;    // "Mover por clique" ligado no WoW: o F anda sozinho até o corpo (testado pelo usuário em 05/12)
        public int MobLevels = 1;            // caçando: 1 = só verde e amarelo, 2 = até laranja, 3 = todos (cor do nível na plaquinha)
        public bool AlarmSound = true;       // alarme no PC quando morre ou o WoW desconecta
        public bool NtfyOn = false;          // ao vivo e avisos no celular de qualquer lugar (ntfy.sh, grátis)
        public string NtfyTopic = "";        // nome do canal no ntfy (gerado na primeira vez, difícil de adivinhar)
        public bool RemoteEnabled = false;   // página para ver pelo celular (mesmo Wi-Fi)
        public string RemoteCode = "";       // código no endereço, gerado na primeira vez
        public string DiscordWebhook = "", DiscordMessageId = "";   // ao vivo de qualquer lugar (canal seu)
        public string WhatsPhone = "", WhatsKey = "";               // seu número; apikey do CallMeBot (opção 1)
        public string GreenId = "", GreenToken = "", GreenApiUrl = "";   // Green-API (opção 2: 2º número manda para o seu)
        public int IdleAlertMin = 30;        // avisa se ficar esse tempo rodando sem novidade (0 = nunca)
        public string UpdateRepo = "arthurneves21/nvshunting-releases";      // só ataca quem bate em você ou no pet

        // Action-bar positions in 1920x1080 reference pixels; NaN = not set.
        public double BuffSlotX = double.NaN, BuffSlotY = double.NaN;
        public double PetSlotX = double.NaN, PetSlotY = double.NaN;

        public int PetWaitMs = 15000;        // max wait for the summon cast
        public double HomeTolerance = 0.15;  // map units (the x.y numbers under the minimap)
        public double TurnDegPerSec = 180;   // WoW keyboard turn speed (assumed default, closed loop corrects)
        public double RangeTintDrop = 0.5;   // icon (G+B)/2R below baseline*this => out of range (uncalibrated)
        public int WindowX = -1, WindowY = -1;
        public string FacingWins = "";       // ângulos que já resolveram o "precisa estar à sua frente" (aprendido)
        public string TurnCalibrated = "";   // dia da última medição do giro pelo minimapa

        public bool HasBuffSlot { get { return !double.IsNaN(BuffSlotX) && !double.IsNaN(BuffSlotY); } }
        public bool HasPetSlot { get { return !double.IsNaN(PetSlotX) && !double.IsNaN(PetSlotY); } }

        static string D(double v) { return double.IsNaN(v) ? "" : v.ToString("0.0", CultureInfo.InvariantCulture); }
        static double PD(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }

        public void Save()
        {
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
                sb.AppendLine("OnlyDefend=" + OnlyDefend);
                sb.AppendLine("RestBeforePull=" + RestBeforePull);
                sb.AppendLine("RestKey=" + RestKey);
                sb.AppendLine("HuntRange=" + HuntRange);
                sb.AppendLine("ClickMoveLoot=" + ClickMoveLoot);
                sb.AppendLine("MobLevels=" + MobLevels);
                sb.AppendLine("AlarmSound=" + AlarmSound);
                sb.AppendLine("NtfyOn=" + NtfyOn);
                sb.AppendLine("NtfyTopic=" + NtfyTopic);
                sb.AppendLine("RemoteEnabled=" + RemoteEnabled);
                sb.AppendLine("RemoteCode=" + RemoteCode);
                sb.AppendLine("DiscordWebhook=" + DiscordWebhook);
                sb.AppendLine("DiscordMessageId=" + DiscordMessageId);
                sb.AppendLine("WhatsPhone=" + WhatsPhone);
                sb.AppendLine("WhatsKey=" + WhatsKey);
                sb.AppendLine("GreenId=" + GreenId);
                sb.AppendLine("GreenToken=" + GreenToken);
                sb.AppendLine("GreenApiUrl=" + GreenApiUrl);
                sb.AppendLine("IdleAlertMin=" + IdleAlertMin);
                sb.AppendLine("UpdateRepo=" + UpdateRepo);
                sb.AppendLine("BuffSlotX=" + D(BuffSlotX));
                sb.AppendLine("BuffSlotY=" + D(BuffSlotY));
                sb.AppendLine("PetSlotX=" + D(PetSlotX));
                sb.AppendLine("PetSlotY=" + D(PetSlotY));
                sb.AppendLine("PetWaitMs=" + PetWaitMs);
                sb.AppendLine("HomeTolerance=" + HomeTolerance.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("TurnDegPerSec=" + TurnDegPerSec.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("RangeTintDrop=" + RangeTintDrop.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("WindowX=" + WindowX);
                sb.AppendLine("WindowY=" + WindowY);
                sb.AppendLine("FacingWins=" + FacingWins);
                sb.AppendLine("TurnCalibrated=" + TurnCalibrated);
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath)) { c.Save(); return c; }
                var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    kv[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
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
                if (kv.TryGetValue("OnlyDefend", out v) && bool.TryParse(v, out b)) c.OnlyDefend = b;
                if (kv.TryGetValue("RestBeforePull", out v) && bool.TryParse(v, out b)) c.RestBeforePull = b;
                if (kv.TryGetValue("RestKey", out v)) c.RestKey = v.Trim();
                if (kv.TryGetValue("ClickMoveLoot", out v) && bool.TryParse(v, out b)) c.ClickMoveLoot = b;
                int hr; if (kv.TryGetValue("HuntRange", out v) && int.TryParse(v, out hr) && hr >= 1 && hr <= 3) c.HuntRange = hr;
                int ml; if (kv.TryGetValue("MobLevels", out v) && int.TryParse(v, out ml) && ml >= 1 && ml <= 3) c.MobLevels = ml;
                if (kv.TryGetValue("AlarmSound", out v) && bool.TryParse(v, out b)) c.AlarmSound = b;
                if (kv.TryGetValue("NtfyOn", out v) && bool.TryParse(v, out b)) c.NtfyOn = b;
                if (kv.TryGetValue("NtfyTopic", out v)) c.NtfyTopic = v.Trim();
                if (kv.TryGetValue("RemoteEnabled", out v) && bool.TryParse(v, out b)) c.RemoteEnabled = b;
                if (kv.TryGetValue("RemoteCode", out v)) c.RemoteCode = v;
                if (kv.TryGetValue("DiscordWebhook", out v)) c.DiscordWebhook = v;
                if (kv.TryGetValue("DiscordMessageId", out v)) c.DiscordMessageId = v;
                if (kv.TryGetValue("WhatsPhone", out v)) c.WhatsPhone = v;
                if (kv.TryGetValue("WhatsKey", out v)) c.WhatsKey = v;
                if (kv.TryGetValue("GreenId", out v)) c.GreenId = v;
                if (kv.TryGetValue("GreenToken", out v)) c.GreenToken = v;
                if (kv.TryGetValue("GreenApiUrl", out v)) c.GreenApiUrl = v;
                if (kv.TryGetValue("IdleAlertMin", out v) && int.TryParse(v, out n)) c.IdleAlertMin = Math.Max(0, Math.Min(600, n));
                if (kv.TryGetValue("UpdateRepo", out v) && v.Length > 0) c.UpdateRepo = v;
                if (kv.TryGetValue("BuffSlotX", out v)) c.BuffSlotX = PD(v);
                if (kv.TryGetValue("BuffSlotY", out v)) c.BuffSlotY = PD(v);
                if (kv.TryGetValue("PetSlotX", out v)) c.PetSlotX = PD(v);
                if (kv.TryGetValue("PetSlotY", out v)) c.PetSlotY = PD(v);
                if (kv.TryGetValue("PetWaitMs", out v) && int.TryParse(v, out n)) c.PetWaitMs = Math.Max(2000, Math.Min(60000, n));
                if (kv.TryGetValue("HomeTolerance", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 0) c.HomeTolerance = d; }
                if (kv.TryGetValue("TurnDegPerSec", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 30) c.TurnDegPerSec = d; }
                if (kv.TryGetValue("RangeTintDrop", out v)) { d = PD(v); if (!double.IsNaN(d) && d > 0 && d < 1) c.RangeTintDrop = d; }
                if (kv.TryGetValue("WindowX", out v) && int.TryParse(v, out n)) c.WindowX = n;
                if (kv.TryGetValue("WindowY", out v) && int.TryParse(v, out n)) c.WindowY = n;
                if (kv.TryGetValue("FacingWins", out v)) c.FacingWins = v;
                if (kv.TryGetValue("TurnCalibrated", out v)) c.TurnCalibrated = v;
            }
            catch { }
            if (string.IsNullOrEmpty(c.RemoteCode)) { c.RemoteCode = new Random().Next(1000, 9999).ToString(); c.Save(); }
            if (string.IsNullOrEmpty(c.NtfyTopic)) { c.NtfyTopic = "nvs-" + Guid.NewGuid().ToString("N").Substring(0, 16); c.Save(); }
            return c;
        }
    }
}
