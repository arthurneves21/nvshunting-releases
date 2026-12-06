using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NvsHunting
{
    // Avisos e "ao vivo" fora de casa:
    //  - Discord: uma mensagem num canal seu (webhook) que é EDITADA a cada 20 s com o estado do bot
    //    e a tela do WoW a cada minuto. Abre no celular de qualquer lugar (4G).
    //  - WhatsApp (CallMeBot, grátis, uso pessoal, só texto): aviso quando morre, quando o bot para por erro,
    //    ou quando fica 30 min rodando sem matar nem pegar nada.
    public sealed class Notifier
    {
        readonly Bot bot;
        readonly Config cfg;
        readonly Action<string, LogKind> log;
        Timer timer;
        int busy;
        DateTime lastShot = DateTime.MinValue;
        bool idleAlerted;
        RunState lastState = RunState.Stopped;

        public Notifier(Bot b, Config c, Action<string, LogKind> logger)
        {
            bot = b; cfg = c; log = logger;
            bot.OnAlert += msg => ThreadPool.QueueUserWorkItem(_ => Alert(msg));
            timer = new Timer(_ => Tick(), null, 5000, 20000);
            new Thread(PollGreen) { IsBackground = true, Name = "NvsHuntingWhatsApp" }.Start();
        }

        public void Dispose() { if (timer != null) timer.Dispose(); timer = null; }

        void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                var st = bot.State;
                // 30 minutos rodando sem novidade (sem matar, sem EXP, sem loot)
                if (st == RunState.Running && cfg.IdleAlertMin > 0)
                {
                    var quiet = DateTime.Now - bot.LastProgress;
                    if (quiet.TotalMinutes >= cfg.IdleAlertMin && !idleAlerted)
                    {
                        idleAlerted = true;
                        Alert(string.Format("O bot está rodando há {0:0} min sem matar nem pegar nada. Último passo: {1}", quiet.TotalMinutes, bot.Step));
                    }
                    if (quiet.TotalMinutes < cfg.IdleAlertMin) idleAlerted = false;
                }
                if (st != lastState && lastState == RunState.Running && st == RunState.Stopped) idleAlerted = false;
                NtfyTick(st);
                lastState = st;

                if (!string.IsNullOrEmpty(cfg.DiscordWebhook) && (st != RunState.Stopped || cfg.DiscordMessageId.Length > 0))
                    UpdateDiscord(st != RunState.Stopped && (DateTime.Now - lastShot).TotalSeconds >= 60);
            }
            catch (Exception e) { log("Discord: " + e.Message, LogKind.Warn); }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        // ---------------- WhatsApp ----------------

        // ---------------- ntfy (celular de qualquer lugar) ----------------
        // Grátis, sem conta: o bot publica em https://ntfy.sh/<canal>. No celular abre esse endereço no navegador
        // ou no app ntfy (assinando o canal) e vê o resumo a cada 10 min + avisos (morte/desconexão tocam alto).
        // O ntfy.sh grátis limita mensagens por dia — por isso o resumo é a cada 10 min e não ao vivo de segundo em segundo.
        public string NtfyUrl { get { return "https://ntfy.sh/" + cfg.NtfyTopic; } }
        DateTime nextNtfyStatus = DateTime.MinValue;

        void NtfyTick(RunState st)
        {
            if (!cfg.NtfyOn || cfg.NtfyTopic.Length == 0) return;
            try
            {
                if (st == RunState.Running && lastState != RunState.Running && lastState != RunState.Paused)
                { Ntfy("Nvs Hunting: começou", StatusText(), 2, "crossed_swords"); nextNtfyStatus = DateTime.Now.AddMinutes(10); }
                else if (st == RunState.Stopped && lastState != RunState.Stopped)
                    Ntfy("Nvs Hunting: parou", StatusText(), 3, "stop_sign");
                else if (st == RunState.Running && DateTime.Now >= nextNtfyStatus)
                { Ntfy("Nvs Hunting: resumo", StatusText(), 1, "bar_chart"); nextNtfyStatus = DateTime.Now.AddMinutes(10); }
            }
            catch (Exception e) { log("Celular (ntfy) não enviou: " + e.Message, LogKind.Warn); nextNtfyStatus = DateTime.Now.AddMinutes(10); }
        }

        public void Ntfy(string title, string text, int priority, string tags)
        {
            var req = (HttpWebRequest)WebRequest.Create(NtfyUrl);
            req.Method = "POST"; req.Timeout = 15000; req.ReadWriteTimeout = 15000; req.UserAgent = "NvsHunting";
            req.Headers["Title"] = Ascii(title);
            req.Headers["Priority"] = priority.ToString();
            if (!string.IsNullOrEmpty(tags)) req.Headers["Tags"] = tags;
            var body = Encoding.UTF8.GetBytes(text);
            req.ContentType = "text/plain; charset=utf-8"; req.ContentLength = body.Length;
            using (var rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            using (req.GetResponse()) { }
        }

        public void TestNtfy() { Ntfy("Nvs Hunting: teste", "Se você está vendo isto no celular, está tudo certo.\n\n" + StatusText(), 3, "white_check_mark"); }

        // cabeçalho HTTP só aceita ASCII: tira acentos
        static string Ascii(string s)
        {
            var n = s.Normalize(NormalizationForm.FormD); var sb = new StringBuilder();
            foreach (char c in n) if (c < 128) sb.Append(c);
            return sb.ToString();
        }

        public void Alert(string text)
        {
            log("Aviso: " + text, LogKind.Warn);
            if (cfg.NtfyOn && cfg.NtfyTopic.Length > 0)
            {
                bool urgent = text.Contains("morreu") || text.Contains("WoW") || text.Contains("desconect");
                string body = text + "\n\n" + StatusText();
                // em segundo plano: a internet lenta não pode travar o bot no meio da caçada (até 15 s de espera)
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Ntfy(urgent ? "Nvs Hunting: URGENTE" : "Nvs Hunting: aviso", body, urgent ? 5 : 3, urgent ? "rotating_light" : "warning"); log("Aviso enviado no celular (ntfy)", LogKind.Info); }
                    catch (Exception e) { log("Celular (ntfy) não enviou o aviso: " + e.Message, LogKind.Warn); }
                });
            }
            if (WhatsConfigured)
            {
                try { SendWhatsApp("⚠️ Nvs Hunting: " + text); log("Aviso enviado no WhatsApp", LogKind.Info); }
                catch (Exception e) { log("WhatsApp não enviou: " + e.Message, LogKind.Warn); }
            }
            if (!string.IsNullOrEmpty(cfg.DiscordWebhook))
            {
                try { DiscordPost("{\"content\":" + J("⚠️ **Nvs Hunting:** " + text) + "}", null, false); }
                catch (Exception e) { log("Discord não enviou o aviso: " + e.Message, LogKind.Warn); }
            }
        }

        bool UseGreen { get { return cfg.GreenId.Length > 0 && cfg.GreenToken.Length > 0; } }
        bool WhatsConfigured { get { return cfg.WhatsPhone.Length > 0 && (UseGreen || cfg.WhatsKey.Length > 0); } }

        string PhoneDigits { get { var d = new StringBuilder(); foreach (char c in cfg.WhatsPhone) if (char.IsDigit(c)) d.Append(c); return d.ToString(); } }

        // Green-API (opção 2): um 2º número de WhatsApp conectado no green-api.com manda as mensagens para o seu número.
        string GreenUrl(string method)
        {
            string baseUrl = (cfg.GreenApiUrl.Length > 0 ? cfg.GreenApiUrl : "https://api.green-api.com").TrimEnd('/');
            return baseUrl + "/waInstance" + cfg.GreenId.Trim() + "/" + method + "/" + cfg.GreenToken.Trim();
        }

        static string Http(string method, string url, string contentType, byte[] body, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.UserAgent = "NvsHunting";
            if (body != null)
            {
                req.ContentType = contentType; req.ContentLength = body.Length;
                using (var rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            }
            using (var res = (HttpWebResponse)req.GetResponse())
            using (var rd = new StreamReader(res.GetResponseStream())) return rd.ReadToEnd();
        }

        void GreenText(string text)
        {
            string json = "{\"chatId\":\"" + PhoneDigits + "@c.us\",\"message\":" + J(text) + "}";
            Http("POST", GreenUrl("sendMessage"), "application/json", Encoding.UTF8.GetBytes(json), 20000);
        }

        void GreenImage(byte[] jpg, string caption)
        {
            string boundary = "----nvs" + DateTime.Now.Ticks.ToString("x");
            using (var ms = new MemoryStream())
            {
                Action<string> w = t => { var b = Encoding.UTF8.GetBytes(t); ms.Write(b, 0, b.Length); };
                w("--" + boundary + "\r\nContent-Disposition: form-data; name=\"chatId\"\r\n\r\n" + PhoneDigits + "@c.us\r\n");
                w("--" + boundary + "\r\nContent-Disposition: form-data; name=\"caption\"\r\n\r\n" + caption + "\r\n");
                w("--" + boundary + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"tela.jpg\"\r\nContent-Type: image/jpeg\r\n\r\n");
                ms.Write(jpg, 0, jpg.Length);
                w("\r\n--" + boundary + "--\r\n");
                Http("POST", GreenUrl("sendFileByUpload"), "multipart/form-data; boundary=" + boundary, ms.ToArray(), 60000);
            }
        }

        // Resumo em texto do que o bot está fazendo (resposta ao "status" no WhatsApp).
        public string StatusText()
        {
            var s = bot.Snap; var el = bot.Elapsed; double h = el.TotalHours; var br = new CultureInfo("pt-BR");
            var st = bot.State;
            var sb = new StringBuilder();
            sb.Append(st == RunState.Running ? "🟢 Rodando" : st == RunState.Paused ? "🟡 Pausado" : "🔴 Parado");
            sb.Append(" — ").Append(st == RunState.Stopped ? "parado" : bot.Step).Append('\n');
            sb.Append(string.Format("⏱ {0:00}:{1:00}:{2:00}  ⚔ {3} mobs  ✨ {4} EXP{5}\n", (int)el.TotalHours, el.Minutes, el.Seconds, bot.Kills,
                bot.Xp.ToString("N0", br), h > 0.005 ? " (" + ((long)(bot.Xp / h)).ToString("N0", br) + "/h)" : ""));
            sb.Append("Pet ").Append(s.PetHp >= 0 ? ((int)(s.PetHp * 100)) + "%" : "—").Append(" · Buff ").Append(s.Buff == 1 ? "ativo" : s.Buff == 0 ? "acabou" : "—");
            var quiet = DateTime.Now - bot.LastProgress;
            if (st == RunState.Running) sb.Append(string.Format("\nÚltima novidade há {0:0} min", quiet.TotalMinutes));
            var lines = bot.RecentLog();
            if (lines.Length > 0)
            {
                sb.Append("\n\nAo vivo:");
                for (int i = Math.Max(0, lines.Length - 5); i < lines.Length; i++) sb.Append('\n').Append(lines[i].Key);
            }
            return sb.ToString();
        }

        // Lê mensagens que você manda para o número do bot: "status", "tela" ou "ajuda".
        void PollGreen()
        {
            while (timer != null)
            {
                if (!UseGreen || cfg.WhatsPhone.Length == 0) { Thread.Sleep(5000); continue; }
                try
                {
                    string body = Http("GET", GreenUrl("receiveNotification") + "?receiveTimeout=20", null, null, 30000);
                    if (string.IsNullOrEmpty(body) || body.Trim() == "null") continue;
                    var rid = Regex.Match(body, "\"receiptId\"\\s*:\\s*(\\d+)");
                    string type = Regex.Match(body, "\"typeWebhook\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                    string chat = Regex.Match(body, "\"chatId\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                    var tm = Regex.Match(body, "\"(?:textMessage|text)\"\\s*:\\s*\"([^\"]*)\"");
                    if (rid.Success) Http("DELETE", GreenUrl("deleteNotification") + "/" + rid.Groups[1].Value, null, null, 15000);
                    if (type != "incomingMessageReceived" || chat != PhoneDigits + "@c.us" || !tm.Success) continue;
                    string cmd = tm.Groups[1].Value.Trim().ToLowerInvariant();
                    if (cmd.StartsWith("tela") || cmd.StartsWith("print") || cmd.StartsWith("foto"))
                    {
                        var jpg = RemoteServer.ScreenJpeg();
                        if (jpg != null) GreenImage(jpg, StatusText()); else GreenText("Não achei a janela do WoW.\n\n" + StatusText());
                    }
                    else if (cmd.StartsWith("status") || cmd == "s" || cmd.StartsWith("como"))
                        GreenText(StatusText());
                    else
                        GreenText("Nvs Hunting — mande:\n• status → como está a caça\n• tela → foto da tela do WoW");
                    log("WhatsApp: respondi \"" + cmd + "\"", LogKind.Info);
                }
                catch (Exception e)
                {
                    log("WhatsApp (Green-API): " + e.Message, LogKind.Warn);
                    Thread.Sleep(30000);
                }
            }
        }

        public string SendWhatsApp(string text)
        {
            if (cfg.WhatsPhone.Length == 0) throw new Exception("coloque o seu número em Avisos");
            if (UseGreen) { GreenText(text); return "ok"; }
            if (cfg.WhatsKey.Length == 0) throw new Exception("falta a apikey do CallMeBot ou os dados da Green-API");
            string phone = "+" + PhoneDigits;
            string url = "https://api.callmebot.com/whatsapp.php?phone=" + Uri.EscapeDataString(phone)
                + "&text=" + Uri.EscapeDataString(text) + "&apikey=" + Uri.EscapeDataString(cfg.WhatsKey.Trim());
            string body = Http("GET", url, null, null, 20000);
            if (body.IndexOf("APIKey is invalid", StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception("apikey inválida");
            return body;
        }

        public void TestWhatsApp()
        {
            if (UseGreen)
            {
                var jpg = RemoteServer.ScreenJpeg();
                GreenText("✔ Nvs Hunting conectado. Mande \"status\" ou \"tela\" aqui quando quiser ver a caça.");
                if (jpg != null) GreenImage(jpg, StatusText());
            }
            else SendWhatsApp("✔ Nvs Hunting: teste de aviso");
        }

        // ---------------- Discord ----------------

        static string J(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        string StatusPayload(bool withImage)
        {
            var s = bot.Snap; var el = bot.Elapsed; double h = el.TotalHours;
            var st = bot.State;
            string estado = st == RunState.Running ? "🟢 Rodando" : st == RunState.Paused ? "🟡 Pausado" : "🔴 Parado";
            int color = st == RunState.Running ? 0x84E266 : st == RunState.Paused ? 0xF5B942 : 0xFF5C6C;
            var lines = bot.RecentLog();
            var sb = new StringBuilder();
            for (int i = Math.Max(0, lines.Length - 8); i < lines.Length; i++) sb.Append(lines[i].Key).Append('\n');
            var inv = CultureInfo.InvariantCulture;
            string fields =
                "{\"name\":\"Tempo\",\"value\":" + J(string.Format("{0:00}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds)) + ",\"inline\":true}," +
                "{\"name\":\"Mobs\",\"value\":" + J(bot.Kills.ToString()) + ",\"inline\":true}," +
                "{\"name\":\"EXP\",\"value\":" + J(bot.Xp.ToString("N0", new CultureInfo("pt-BR")) + (h > 0.005 ? "  (" + ((long)(bot.Xp / h)).ToString("N0", new CultureInfo("pt-BR")) + "/h)" : "")) + ",\"inline\":true}," +
                "{\"name\":\"Pet\",\"value\":" + J(s.PetHp >= 0 ? ((int)(s.PetHp * 100)) + "%" : "—") + ",\"inline\":true}," +
                "{\"name\":\"Buff\",\"value\":" + J(s.Buff == 1 ? "ativo" : s.Buff == 0 ? "acabou" : "—") + ",\"inline\":true}," +
                "{\"name\":\"Alvo\",\"value\":" + J(s.TargetHp > 0 ? ((int)(s.TargetHp * 100)) + "%" : "—") + ",\"inline\":true}";
            string embed = "{\"title\":" + J("Nvs Hunting v" + Program.Version + " — " + estado) +
                ",\"description\":" + J("**Agora:** " + (st == RunState.Stopped ? "parado" : bot.Step) + "\n```\n" + (sb.Length > 0 ? sb.ToString() : "sem mensagens") + "```") +
                ",\"color\":" + color.ToString(inv) +
                ",\"fields\":[" + fields + "]" +
                ",\"footer\":{\"text\":" + J("Atualizado " + DateTime.Now.ToString("dd/MM HH:mm:ss")) + "}" +
                (withImage ? ",\"image\":{\"url\":\"attachment://tela.jpg\"}" : "") + "}";
            return "{\"embeds\":[" + embed + "]" + (withImage ? ",\"attachments\":[{\"id\":0,\"filename\":\"tela.jpg\"}]" : "") + "}";
        }

        void UpdateDiscord(bool withImage)
        {
            byte[] jpg = withImage ? RemoteServer.ScreenJpeg() : null;
            if (jpg != null) lastShot = DateTime.Now;
            string payload = StatusPayload(jpg != null);
            if (cfg.DiscordMessageId.Length > 0)
            {
                try { DiscordPost(payload, jpg, true); return; }
                catch (WebException e)
                {
                    var r = e.Response as HttpWebResponse;
                    if (r == null || r.StatusCode != HttpStatusCode.NotFound) throw;
                    cfg.DiscordMessageId = "";   // mensagem apagada: cria outra
                }
            }
            string body = DiscordPost(payload, jpg, false);
            var m = Regex.Match(body, "\"id\"\\s*:\\s*\"(\\d+)\"");
            if (m.Success) { cfg.DiscordMessageId = m.Groups[1].Value; cfg.Save(); }
        }

        public void TestDiscord()
        {
            cfg.DiscordMessageId = "";
            UpdateDiscord(true);
        }

        // edit = true: edita a mensagem de status; false: cria mensagem nova (?wait=true devolve o id).
        string DiscordPost(string payloadJson, byte[] jpg, bool edit)
        {
            string url = cfg.DiscordWebhook.Trim();
            if (!url.StartsWith("https://discord.com/api/webhooks/") && !url.StartsWith("https://discordapp.com/api/webhooks/"))
                throw new Exception("o endereço do webhook não parece do Discord");
            url = edit ? url + "/messages/" + cfg.DiscordMessageId : url + "?wait=true";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = edit ? "PATCH" : "POST";
            req.Timeout = 20000; req.UserAgent = "NvsHunting";
            byte[] body;
            if (jpg == null)
            {
                req.ContentType = "application/json";
                body = Encoding.UTF8.GetBytes(payloadJson);
            }
            else
            {
                string boundary = "----nvs" + DateTime.Now.Ticks.ToString("x");
                req.ContentType = "multipart/form-data; boundary=" + boundary;
                using (var ms = new MemoryStream())
                {
                    var head1 = Encoding.UTF8.GetBytes("--" + boundary + "\r\nContent-Disposition: form-data; name=\"payload_json\"\r\nContent-Type: application/json\r\n\r\n" + payloadJson + "\r\n");
                    var head2 = Encoding.UTF8.GetBytes("--" + boundary + "\r\nContent-Disposition: form-data; name=\"files[0]\"; filename=\"tela.jpg\"\r\nContent-Type: image/jpeg\r\n\r\n");
                    var tail = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
                    ms.Write(head1, 0, head1.Length); ms.Write(head2, 0, head2.Length); ms.Write(jpg, 0, jpg.Length); ms.Write(tail, 0, tail.Length);
                    body = ms.ToArray();
                }
            }
            req.ContentLength = body.Length;
            using (var rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            using (var res = (HttpWebResponse)req.GetResponse())
            using (var rd = new StreamReader(res.GetResponseStream())) return rd.ReadToEnd();
        }
    }
}
