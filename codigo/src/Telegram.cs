using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NvsHunting
{
    // 4.31 (pedido de 19/12: "faça pelo telegram… excluiremos a opção via email"): avisos e comandos pela API oficial de bots
    // do Telegram (https://core.telegram.org/bots/api). O bot é DELE (criado no @BotFather); a chave fica no config.ini cifrada
    // pelo Windows e nunca aparece no Ao vivo. Só a conversa pareada pelo código recebe avisos e manda comandos.

    // DPAPI (crypt32) sem referência extra: o segredo cifrado só abre neste usuário do Windows
    static class Secret
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Blob { public int cb; public IntPtr pb; }
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob inp, string desc, IntPtr ent, IntPtr res, IntPtr prompt, int flags, ref Blob outp);
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref Blob inp, IntPtr desc, IntPtr ent, IntPtr res, IntPtr prompt, int flags, ref Blob outp);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try { return "dp:" + Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(plain), true)); } catch { return ""; }
        }
        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith("dp:")) return "";
            try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(stored.Substring(3)), false)); } catch { return ""; }
        }
        static byte[] Run(byte[] data, bool protect)
        {
            var inp = new Blob { cb = data.Length, pb = Marshal.AllocHGlobal(data.Length) };
            var outp = new Blob();
            try
            {
                Marshal.Copy(data, 0, inp.pb, data.Length);
                bool ok = protect ? CryptProtectData(ref inp, "NvsHunting", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outp)
                                  : CryptUnprotectData(ref inp, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outp);
                if (!ok) throw new InvalidOperationException("DPAPI " + Marshal.GetLastWin32Error());
                var r = new byte[outp.cb]; Marshal.Copy(outp.pb, r, 0, outp.cb); return r;
            }
            finally { Marshal.FreeHGlobal(inp.pb); if (outp.pb != IntPtr.Zero) LocalFree(outp.pb); }
        }
    }

    // Leitor de JSON mínimo: objeto = Dictionary, lista = List<object>, número = long/double
    sealed class Json
    {
        readonly string s; int i;
        Json(string s) { this.s = s; }
        public static object Parse(string text)
        {
            var j = new Json(text ?? ""); object v = j.Value(0); j.Ws();
            if (j.i != j.s.Length) throw new FormatException("JSON");
            return v;
        }
        public static object Get(object o, params string[] path)
        {
            foreach (var k in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null; }
            return o;
        }
        public static string Str(object o, params string[] path) { return Get(o, path) as string ?? ""; }
        public static long Num(object o, params string[] path) { object v = Get(o, path); return v is long ? (long)v : 0; }

        void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        char Next() { if (i >= s.Length) throw new FormatException("JSON"); return s[i]; }
        object Value(int depth)
        {
            if (depth > 60) throw new FormatException("JSON");
            Ws(); char c = Next();
            if (c == '"') return Text();
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++; Ws();
                if (Next() == '}') { i++; return d; }
                while (true)
                {
                    Ws(); string k = Text(); Ws();
                    if (Next() != ':') throw new FormatException("JSON");
                    i++; d[k] = Value(depth + 1); Ws(); c = Next(); i++;
                    if (c == '}') return d;
                    if (c != ',') throw new FormatException("JSON");
                }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++; Ws();
                if (Next() == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(depth + 1)); Ws(); c = Next(); i++;
                    if (c == ']') return l;
                    if (c != ',') throw new FormatException("JSON");
                }
            }
            int a = i; while (i < s.Length && ",]} \r\n\t".IndexOf(s[i]) < 0) i++;
            string w = s.Substring(a, i - a);
            if (w == "true") return true;
            if (w == "false") return false;
            if (w == "null") return null;
            long n; if (long.TryParse(w, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) return n;
            return double.Parse(w, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        string Text()
        {
            if (Next() != '"') throw new FormatException("JSON");
            i++;
            var sb = new StringBuilder();
            while (true)
            {
                char c = Next(); i++;
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                c = Next(); i++;
                if (c == 'u')
                {
                    if (i + 4 > s.Length) throw new FormatException("JSON");
                    sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4;
                }
                else sb.Append(c == 'n' ? '\n' : c == 'r' ? '\r' : c == 't' ? '\t' : c == 'b' ? '\b' : c == 'f' ? '\f' : c);
            }
        }
    }

    sealed class TgError : Exception
    {
        public readonly int Code, RetryAfter;
        public TgError(int code, int retry, string m) : base(m) { Code = code; RetryAfter = retry; }
    }

    static class TgApi
    {
        public static string Base = "https://api.telegram.org";   // trocável só nos testes
        public static readonly Regex TokenRx = new Regex(@"^\d{6,}:[A-Za-z0-9_-]{30,}$");

        // Chama um método da API; devolve "result". Erro da API = TgError; sem internet = WebException. A chave nunca vai na mensagem.
        public static object Call(string token, string method, Dictionary<string, string> args, int timeoutMs) { return Call(token, method, args, null, null, null, timeoutMs, null); }
        public static object Call(string token, string method, Dictionary<string, string> args, string fileField, string fileName, byte[] file, int timeoutMs, Action<HttpWebRequest> started)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Base + "/bot" + token + "/" + method);
                req.Method = "POST"; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.UserAgent = "NvsHunting";
                req.ServicePoint.ConnectionLimit = 6;   // a espera por comandos ocupa uma conexão o tempo todo
                req.ServicePoint.Expect100Continue = false;
                byte[] body;
                if (file == null)
                {
                    var sb = new StringBuilder();
                    if (args != null) foreach (var kv in args) { if (sb.Length > 0) sb.Append('&'); sb.Append(kv.Key).Append('=').Append(Esc(kv.Value)); }
                    req.ContentType = "application/x-www-form-urlencoded"; body = Encoding.ASCII.GetBytes(sb.ToString());
                }
                else
                {
                    string b = "----nvs" + Guid.NewGuid().ToString("N");
                    req.ContentType = "multipart/form-data; boundary=" + b;
                    var ms = new MemoryStream();
                    Action<string> w = t => { var x = Encoding.UTF8.GetBytes(t); ms.Write(x, 0, x.Length); };
                    if (args != null) foreach (var kv in args) w("--" + b + "\r\nContent-Disposition: form-data; name=\"" + kv.Key + "\"\r\n\r\n" + kv.Value + "\r\n");
                    w("--" + b + "\r\nContent-Disposition: form-data; name=\"" + fileField + "\"; filename=\"" + fileName + "\"\r\nContent-Type: application/octet-stream\r\n\r\n");
                    ms.Write(file, 0, file.Length); w("\r\n--" + b + "--\r\n"); body = ms.ToArray();
                }
                req.ContentLength = body.Length;
                if (started != null) started(req);
                using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                string text;
                try { using (var res = req.GetResponse()) text = Read(res); }
                catch (WebException e) { if (e.Response == null) throw; using (var r = e.Response) text = Read(r); }
                object o; try { o = Json.Parse(text); } catch (FormatException) { throw new TgError(0, 0, "resposta estranha do Telegram"); }
                object ok = Json.Get(o, "ok");
                if (ok is bool && (bool)ok) return Json.Get(o, "result");
                throw new TgError((int)Json.Num(o, "error_code"), (int)Json.Num(o, "parameters", "retry_after"), Json.Str(o, "description"));
            }
            catch (WebException e) { throw new WebException(e.Message.Replace(token, "***"), e.Status); }
        }
        static string Read(WebResponse r) { using (var s = r.GetResponseStream()) using (var rd = new StreamReader(s, Encoding.UTF8)) return rd.ReadToEnd(); }
        static string Esc(string v)
        {
            var sb = new StringBuilder(); v = v ?? "";   // em pedaços (o EscapeDataString tem limite de tamanho), sem cortar um emoji ao meio
            for (int i = 0; i < v.Length; )
            {
                int n = Math.Min(2000, v.Length - i);
                if (i + n < v.Length && char.IsHighSurrogate(v[i + n - 1])) n--;
                sb.Append(Uri.EscapeDataString(v.Substring(i, n))); i += n;
            }
            return sb.ToString();
        }

        // Mensagem de erro que ele entende
        public static string Explain(Exception e)
        {
            var t = e as TgError;
            if (t == null) return e is WebException ? "sem conexão com o Telegram (" + e.Message + ")" : e.Message;
            if (t.Code == 401 || t.Code == 404) return "o Telegram não reconheceu a chave do bot — copie de novo do @BotFather";
            if (t.Code == 403) return "você bloqueou o bot no Telegram — desbloqueie e mande /start";
            if (t.Code == 409) return "esta chave está em uso em outro PC ou programa";
            return t.Message.Length > 0 ? t.Message : "erro " + t.Code;
        }
    }

    // 4.32 (pedido de 20/12: "melhorar a coloração de informações importantes como caçando"): o Telegram não deixa bot mudar a
    // cor do texto — só negrito/itálico/citação e emoji. Html = o texto vem em HTML do Telegram (tudo que é dinâmico passa por Esc);
    // se o Telegram recusar a formatação (400), vai em texto simples (Plain).
    sealed class TgReply
    {
        public string Text; public byte[] Photo; public string Video; public bool Html;
        public static string Esc(string t) { return (t ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }
        public static string Plain(string html)
        {
            return Regex.Replace(html ?? "", "<[^>]*>", "").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&amp;", "&");
        }
    }

    sealed class TelegramLink
    {
        readonly Config cfg; readonly Func<string, TgReply> command; readonly Action<string, LogKind> log;
        volatile bool stop; volatile HttpWebRequest polling;
        volatile string pairCode; DateTime pairUntil; int pairWrong;
        readonly object sendGate = new object(); int pendingSends; string lastKey = ""; DateTime lastAt = DateTime.MinValue;
        public static int[] RetrySec = { 0, 15, 45, 120, 300 };   // a internet costuma cair junto com o WoW
        public static int PollSec = 50;
        const string Buttons = "{\"keyboard\":[[{\"text\":\"📊 Status\"},{\"text\":\"📷 Print\"}],[{\"text\":\"⏸ Pausar\"},{\"text\":\"▶ Continuar\"},{\"text\":\"⏹ Parar\"}]],\"resize_keyboard\":true,\"is_persistent\":true}";
        const string Menu = "[{\"command\":\"status\",\"description\":\"Como está a caçada\"},{\"command\":\"print\",\"description\":\"A tela agora\"},{\"command\":\"pausar\",\"description\":\"Pausar\"},"
            + "{\"command\":\"continuar\",\"description\":\"Continuar\"},{\"command\":\"parar\",\"description\":\"Parar o bot\"},{\"command\":\"video\",\"description\":\"Vídeo da última morte\"}]";
        public const string Help = "📊 status: como está a caçada\n📷 print: a tela agora\n⏸ pausar, ▶ continuar, ⏹ parar\n🎬 video: o vídeo da última morte";

        public TelegramLink(Config cfg, Func<string, TgReply> command, Action<string, LogKind> log) { this.cfg = cfg; this.command = command; this.log = log; }
        public void Start() { new Thread(Loop) { IsBackground = true, Name = "NvsHuntingTelegram" }.Start(); }
        // fecha esperando até 8 s o aviso que ainda está saindo (o app pode estar reabrindo para se atualizar logo depois de parar)
        public void Stop()
        {
            stop = true; Wake();
            for (int i = 0; i < 80 && Thread.VolatileRead(ref pendingSends) > 0; i++) Thread.Sleep(100);
        }
        public void Wake() { var r = polling; if (r != null) try { r.Abort(); } catch { } }

        public static bool Paired(Config c) { return c.TgChat != 0 && Secret.Unprotect(c.TgToken).Length > 0; }
        public static bool Ready(Config c) { return c.TgOn && Paired(c); }

        // ---- pareamento: o app mostra um código, ele manda o código para o bot, e só essa conversa passa a valer ----
        public string BeginPair()
        {
            var b = new byte[4];
            using (var g = new System.Security.Cryptography.RNGCryptoServiceProvider()) g.GetBytes(b);
            string code = (BitConverter.ToUInt32(b, 0) % 900000 + 100000).ToString();
            pairWrong = 0; pairUntil = DateTime.Now.AddMinutes(15); pairCode = code; Wake();
            return code;
        }
        public void EndPair() { pairCode = null; }
        public bool Pairing { get { return pairCode != null && DateTime.Now < pairUntil; } }

        // ---- envio ----
        static Dictionary<string, string> Args(long chat, bool quiet)
        {
            var d = new Dictionary<string, string>(); d["chat_id"] = chat.ToString(CultureInfo.InvariantCulture);
            if (quiet) d["disable_notification"] = "true";
            return d;
        }
        static string Cut(string t, int max)
        {
            t = t ?? ""; if (t.Length <= max) return t;
            int n = max - 1; if (char.IsHighSurrogate(t[n - 1])) n--;
            return t.Substring(0, n) + "…";
        }
        static void SendText(string token, long chat, string text, bool quiet, bool html = false)
        {
            var a = Args(chat, quiet); a["reply_markup"] = Buttons;
            if (html)
            {
                a["text"] = Cut(text, 4096); a["parse_mode"] = "HTML";
                try { TgApi.Call(token, "sendMessage", a, 25000); return; }
                catch (TgError e) { if (e.Code != 400) throw; }   // formatação recusada: vai em texto simples
                a.Remove("parse_mode"); text = TgReply.Plain(text);
            }
            a["text"] = Cut(text, 4096);
            TgApi.Call(token, "sendMessage", a, 25000);
        }
        // foto com legenda; texto maior que o limite da legenda (1024) vai logo depois, sem tocar de novo
        static void SendReply(string token, long chat, TgReply r)
        {
            string text = r.Text ?? "";
            if (r.Photo != null)
            {
                bool one = text.Length <= 1024; int nl = text.IndexOf('\n');
                var a = Args(chat, false); a["caption"] = one ? text : Cut(nl > 0 ? text.Substring(0, nl) : text, 1024);
                if (one) a["reply_markup"] = Buttons;
                if (r.Html) a["parse_mode"] = "HTML";   // 4.32: cada linha fecha as próprias marcas, então a 1ª linha sozinha também vale
                bool sent = false;
                try { TgApi.Call(token, "sendPhoto", a, "photo", "tela.jpg", r.Photo, 60000, null); sent = true; }
                catch (TgError e) { if (e.Code != 400 && e.Code != 413) throw; }   // foto (ou formatação) recusada: manda pelo menos o texto
                if (!sent) SendText(token, chat, text, false, r.Html); else if (!one) SendText(token, chat, text, true, r.Html);
            }
            else if (r.Video != null)
            {
                var fi = new FileInfo(r.Video);
                if (!fi.Exists) { SendText(token, chat, "O vídeo não está mais na pasta.", false); return; }
                if (fi.Length > 49L * 1024 * 1024) { SendText(token, chat, text + "\nPassou de 50 MB (limite do Telegram). Está em Vídeos\\Nvs Hunting no PC.", false); return; }
                bool mp4 = fi.Extension.ToLowerInvariant() == ".mp4"; var a = Args(chat, true); a["caption"] = Cut(text, 1024);
                TgApi.Call(token, mp4 ? "sendVideo" : "sendDocument", a, mp4 ? "video" : "document", mp4 ? "morte.mp4" : "morte.avi", File.ReadAllBytes(r.Video), 180000, null);
            }
            else SendText(token, chat, text, false, r.Html);
        }

        // Aviso em segundo plano (não trava a tela nem o bot); tenta de novo se a internet caiu
        public void Notify(TgReply r)
        {
            if (!Ready(cfg)) return;
            string key = (r.Video ?? "") + "|" + (r.Text ?? "").Split('\n')[0];
            lock (sendGate)
            {
                if (key == lastKey && (DateTime.Now - lastAt).TotalSeconds < 60) return;   // o mesmo aviso no mesmo minuto não sai duas vezes
                lastKey = key; lastAt = DateTime.Now;
            }
            string token = Secret.Unprotect(cfg.TgToken); long chat = cfg.TgChat;
            Interlocked.Increment(ref pendingSends);
            var th = new Thread(() =>
            {
                try
                {
                    string err = null;
                    for (int t = 0; t < RetrySec.Length; t++)
                    {
                        for (int w = 0; w < RetrySec[t] * 10 && !stop; w++) Thread.Sleep(100);
                        if (t > 0 && stop) break;
                        try { SendReply(token, chat, r); err = null; break; }
                        catch (TgError e)
                        {
                            err = TgApi.Explain(e);
                            if (e.Code != 429 && e.Code != 0 && e.Code < 500) break;   // recusado de vez: insistir não adianta
                            if (e.RetryAfter > 0) Thread.Sleep(Math.Min(60, e.RetryAfter) * 1000);
                        }
                        catch (Exception e) { err = TgApi.Explain(e); }
                    }
                    if (err != null) log("O aviso no Telegram não saiu: " + err, LogKind.Warn); else log("Aviso enviado no Telegram", LogKind.Good);
                }
                finally { Interlocked.Decrement(ref pendingSends); }
            }) { IsBackground = true, Name = "NvsHuntingTgSend" };
            th.Start();
        }
        // o app vai cair: envia e espera
        public static void SendCrash(Config cfg, string text)
        {
            if (!Ready(cfg)) return;
            try { SendText(Secret.Unprotect(cfg.TgToken), cfg.TgChat, text, false); } catch { }
        }

        // ---- comandos ----
        public static string CommandOf(string text)
        {
            string s = (text ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in s) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            s = Regex.Replace(sb.ToString(), @"@\w+", ""); s = Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
            switch (s)
            {
                case "status": case "como esta": case "como esta a cacada": return "status";
                case "print": case "tela": case "foto": return "print";
                case "pausar": case "pausa": return "pausar";
                case "continuar": case "continua": return "continuar";
                case "parar": case "pare": return "parar";
                case "video": case "morte": return "video";
                case "start": case "ajuda": case "help": return "ajuda";
            }
            return "";
        }

        void Loop()
        {
            long offset = 0; string lastToken = "", lastErr = ""; int fails = 0; bool told = false, skip = true;
            while (!stop)
            {
                int waitS = 1;
                try
                {
                    string token = Secret.Unprotect(cfg.TgToken); bool pairing = Pairing;
                    if (token.Length == 0 || (!pairing && !(Ready(cfg) && cfg.TgRemote))) { told = false; skip = true; }
                    else
                    {
                        if (token != lastToken) { lastToken = token; offset = 0; skip = true; told = false; fails = 0; }
                        // skip: mensagens de quando o app estava fechado não viram comando agora ("parar" de ontem)
                        var a = new Dictionary<string, string>(); a["allowed_updates"] = "[\"message\"]";
                        a["offset"] = (skip ? -1 : offset).ToString(CultureInfo.InvariantCulture); a["timeout"] = (skip ? 0 : PollSec).ToString();
                        var got = TgApi.Call(token, "getUpdates", a, null, null, null, (PollSec + 20) * 1000, r => polling = r) as List<object>;
                        polling = null; fails = 0; lastErr = ""; waitS = 0;
                        bool old = skip; skip = false;
                        if (!told && !pairing) { told = true; log("Telegram ligado — mande status, print, pausar, continuar ou parar pelo celular", LogKind.Info); }
                        if (got != null) foreach (var u in got)
                        {
                            offset = Math.Max(offset, Json.Num(u, "update_id") + 1);
                            if (!old) Handle(token, u);
                        }
                    }
                }
                catch (Exception e)
                {
                    polling = null;
                    var we = e as WebException;
                    if (we != null && we.Status == WebExceptionStatus.RequestCanceled) waitS = 0;   // acordado de propósito
                    else
                    {
                        fails++; string m = TgApi.Explain(e);
                        if (m != lastErr && (fails >= 3 || e is TgError)) { lastErr = m; log("Telegram: " + m + " — tento de novo sozinho", LogKind.Warn); }
                        waitS = Math.Min(300, 3 << Math.Min(7, fails - 1));
                    }
                }
                for (int i = 0; i < waitS * 4 && !stop && !(Pairing && i >= 8); i++) Thread.Sleep(250);
            }
        }

        void Handle(string token, object u)
        {
            string text = Json.Str(u, "message", "text"); long chat = Json.Num(u, "message", "chat", "id");
            if (chat == 0 || Json.Str(u, "message", "chat", "type") != "private") return;   // nunca em grupo
            try
            {
                if (Pairing)
                {
                    string code = pairCode; var m = Regex.Match(text, @"^\s*(?:/start\s+)?(\d{3}\s?\d{3})\s*$");
                    if (m.Success && code != null) { TryPair(token, chat, m.Groups[1].Value.Replace(" ", "") == code); return; }
                    if (chat != cfg.TgChat) { if (text.StartsWith("/start")) SendText(token, chat, "Agora mande o código de 6 números que aparece no app.", false); return; }
                }
                if (chat != cfg.TgChat || !Ready(cfg) || !cfg.TgRemote) return;   // qualquer outra pessoa: silêncio
                string cmd = CommandOf(text); TgReply r;
                if (cmd == "") r = new TgReply { Text = "Não entendi. Você pode mandar:\n" + Help };
                else if (cmd == "ajuda") r = new TgReply { Text = Help };
                else
                {
                    log("Pedido pelo Telegram: " + cmd, LogKind.Info);
                    try { r = command(cmd); } catch (Exception e) { r = new TgReply { Text = "Não consegui fazer isso agora: " + e.Message }; }
                }
                Answer(token, chat, r);
            }
            catch (Exception e) { log("Telegram: a resposta não saiu — " + TgApi.Explain(e), LogKind.Warn); }
        }
        // 4.63 (Regra 64): o vídeo sobe em outra linha (o "parar" e o "pausar" esperavam o envio acabar), e a resposta conta como envio em
        // andamento: o app que fecha para se atualizar logo depois do "parar" espera ela sair (Stop)
        void Answer(string token, long chat, TgReply r)
        {
            Interlocked.Increment(ref pendingSends);
            ThreadStart go = () =>
            {
                try { SendReply(token, chat, r); }
                catch (Exception e) { log("Telegram: a resposta não saiu — " + TgApi.Explain(e), LogKind.Warn); }
                finally { Interlocked.Decrement(ref pendingSends); }
            };
            if (r.Video == null) go(); else new Thread(go) { IsBackground = true, Name = "NvsHuntingTgVideo" }.Start();
        }

        void TryPair(string token, long chat, bool right)
        {
            if (!right)
            {
                if (++pairWrong >= 8) { pairCode = null; log("Telegram: muitos códigos errados — gere outro em Configurar Telegram", LogKind.Warn); }
                else SendText(token, chat, "Código errado. Confira o número que aparece no app.", false);
                return;
            }
            pairCode = null; cfg.TgOn = true; cfg.TgChat = chat; cfg.Save();
            log("Telegram conectado", LogKind.Good);
            SendText(token, chat, "✅ Conectado ao Nvs Hunting.\nAviso aqui quando ele parar, morrer, travar, subir de nível, encher a bolsa, o servidor cair ou o WoW sair da frente.\n\n" + Help, false);
            var c = new Dictionary<string, string>(); c["commands"] = Menu;
            TgApi.Call(token, "setMyCommands", c, 25000);
        }
    }
}

namespace NvsHunting
{
    using System.Drawing;
    using System.Windows.Forms;

    // Janela comum do Windows (com foco de teclado — digitar na janela "vidro" do app não funcionou no PC dele em 17/12)
    sealed class TelegramDialog : Form
    {
        readonly Config cfg; readonly TelegramLink link; readonly TextBox tk; readonly Label status, code, step3; readonly Button open, off;
        readonly System.Windows.Forms.Timer tick; string botUser = "", pair = ""; bool waiting;

        Label L(string t, int x, int y, int w, int h, Color c, float size)
        {
            var l = new Label { Text = t, Left = x, Top = y, Width = w, Height = h, ForeColor = c, Font = new Font("Segoe UI", size), UseMnemonic = false };
            Controls.Add(l); return l;
        }
        Button B(string t, int x, int y, int w)
        {
            var b = new Button { Text = t, Left = x, Top = y, Width = w, Height = 32, FlatStyle = FlatStyle.System };
            Controls.Add(b); return b;
        }

        public TelegramDialog(Config cfg, TelegramLink link)
        {
            this.cfg = cfg; this.link = link;
            Text = "Nvs Hunting — Telegram";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; TopMost = true; ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
            Font = new Font("Segoe UI", 10f); BackColor = Color.FromArgb(24, 22, 30); ForeColor = Color.Gainsboro;
            ClientSize = new Size(500, 376);
            bool has = Secret.Unprotect(cfg.TgToken).Length > 0;

            L("1.  No Telegram, abra o @BotFather e mande /newbot. Ele pede um nome e um usuário terminado em \"bot\" e devolve a chave.", 16, 14, 468, 44, Color.Gainsboro, 10f);
            L("2.  Cole a chave aqui:", 16, 66, 300, 22, Color.Gainsboro, 10f);
            tk = new TextBox { Left = 36, Top = 92, Width = 330, UseSystemPasswordChar = true }; Controls.Add(tk);
            var go = B("Conectar", 376, 89, 108);
            L(has ? "Já tem uma chave guardada. Deixe em branco para usar a mesma." : "Parece com 123456789:AAE… Fica cifrada pelo Windows neste PC.", 36, 124, 448, 20, Color.Silver, 9f);
            step3 = L("3.  Abra o seu bot no celular e mande o código que vai aparecer aqui:", 16, 156, 468, 22, Color.Gray, 10f);
            code = L("— — —", 32, 180, 230, 52, Color.Gray, 24f);
            open = B("Abrir no Telegram deste PC", 276, 190, 208); open.Enabled = false;
            status = L(TelegramLink.Paired(cfg) ? "Conectado. Para trocar de celular ou de bot, clique em Conectar." : "", 16, 248, 468, 64, Color.Silver, 10f);
            off = B("Desconectar", 16, 328, 130); off.Enabled = has;
            var close = B("Fechar", 376, 328, 108); close.DialogResult = DialogResult.Cancel;
            CancelButton = close; AcceptButton = go;

            go.Click += (s, e) => Connect(go);
            open.Click += (s, e) => { try { System.Diagnostics.Process.Start("https://t.me/" + botUser + "?start=" + pair); } catch { } };
            off.Click += (s, e) =>
            {
                link.EndPair(); waiting = false; cfg.TgToken = ""; cfg.TgChat = 0; cfg.TgOn = false; cfg.Save(); link.Wake();
                off.Enabled = false; open.Enabled = false; code.Text = "— — —"; code.ForeColor = Color.Gray;
                Say("Desconectado. A chave foi apagada do app.", Color.Silver);
            };
            tick = new System.Windows.Forms.Timer { Interval = 400 };
            tick.Tick += (s, e) =>
            {
                if (!waiting) return;
                if (cfg.TgChat != 0) { waiting = false; Say("✔ Conectado! Chegou uma mensagem no seu Telegram com os botões.", Color.LightGreen); }
                else if (!link.Pairing) { waiting = false; Say("O código não vale mais. Clique em Conectar para gerar outro.", Color.Orange); }
            };
            tick.Start();
            FormClosed += (s, e) => { tick.Dispose(); link.EndPair(); };
            Shown += (s, e) => { Activate(); tk.Focus(); };
        }
        void Say(string t, Color c) { status.Text = t; status.ForeColor = c; }

        void Connect(Button go)
        {
            string token = tk.Text.Trim(); if (token.Length == 0) token = Secret.Unprotect(cfg.TgToken);
            if (!TgApi.TokenRx.IsMatch(token)) { Say("Cole a chave inteira que o @BotFather mandou (números, dois-pontos e letras).", Color.Orange); return; }
            go.Enabled = false; Say("Conferindo a chave…", Color.Silver);
            var th = new Thread(() =>
            {
                string err = null, user = "";
                try { user = Json.Str(TgApi.Call(token, "getMe", null, 20000), "username"); } catch (Exception ex) { err = TgApi.Explain(ex); }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        go.Enabled = true;
                        if (err != null) { Say("Não deu: " + err, Color.Orange); return; }
                        string enc = Secret.Protect(token);
                        if (enc.Length == 0) { Say("O Windows não cifrou a chave, então não guardei.", Color.Orange); return; }
                        cfg.TgToken = enc; cfg.TgChat = 0; cfg.Save(); tk.Text = ""; botUser = user;
                        pair = link.BeginPair(); waiting = true; off.Enabled = true;
                        step3.Text = "3.  Abra @" + user + " no celular, toque em Iniciar e mande este código:"; step3.ForeColor = Color.Gainsboro;
                        code.Text = pair.Substring(0, 3) + " " + pair.Substring(3); code.ForeColor = Color.LightGreen; open.Enabled = true;
                        Say("Esperando o código chegar… (vale por 15 min)", Color.Silver);
                    }));
                }
                catch { }
            }) { IsBackground = true };
            th.Start();
        }
    }
}
