using System;
using System.Net;
using System.Net.Mail;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NvsHunting
{
    // 4.23 (pedido de 17/12 12:31: "notifique no meu e-mail sempre que ele parar de funcionar"): e-mail pelo iCloud
    // (smtp.mail.me.com:587, STARTTLS, login = o próprio e-mail, senha = SENHA DE APP da Apple). O e-mail vai dele para ele.
    // A senha fica no config.ini cifrada pelo Windows (DPAPI, só abre neste usuário do Windows) — nunca em texto puro.
    static class Mailer
    {
        public static bool Ready(Config cfg)
        {
            return cfg.MailOn && cfg.MailTo.Contains("@") && Unprotect(cfg.MailPass).Length > 0;
        }

        static readonly object gate = new object();
        static string lastSubject = ""; static DateTime lastAt = DateTime.MinValue;

        // Envia em segundo plano (não trava a tela nem o bot). done(null) = enviado; done("erro") = falhou.
        public static void Send(Config cfg, string subject, string body, Action<string> done)
        {
            lock (gate)
            {
                // o mesmo aviso no mesmo minuto não sai duas vezes
                if (subject == lastSubject && (DateTime.Now - lastAt).TotalSeconds < 60) return;
                lastSubject = subject; lastAt = DateTime.Now;
            }
            string to = cfg.MailTo.Trim(), pass = Unprotect(cfg.MailPass);
            var t = new Thread(() =>
            {
                string err = SendNow(to, pass, subject, body);
                if (err != null) { Thread.Sleep(20000); err = SendNow(to, pass, subject, body); }   // 1 nova tentativa (internet caiu junto?)
                if (done != null) try { done(err); } catch { }
            }) { IsBackground = false, Name = "NvsHuntingEmail" };   // não-background: termina de enviar mesmo se o app fechar
            t.Start();
        }

        // Envio direto (usado também quando o app vai cair — espera terminar, até 25 s)
        public static string SendNow(string to, string pass, string subject, string body)
        {
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
                using (var msg = new MailMessage(new MailAddress(to, "Nvs Hunting"), new MailAddress(to)))
                using (var smtp = new SmtpClient(Host(to), 587))
                {
                    msg.Subject = subject; msg.Body = body;
                    msg.SubjectEncoding = Encoding.UTF8; msg.BodyEncoding = Encoding.UTF8;
                    smtp.EnableSsl = true; smtp.Timeout = 25000;
                    smtp.DeliveryMethod = SmtpDeliveryMethod.Network;
                    smtp.UseDefaultCredentials = false;
                    smtp.Credentials = new NetworkCredential(to, pass);
                    smtp.Send(msg);
                }
                return null;
            }
            catch (Exception e)
            {
                string m = e.Message; if (e.InnerException != null) m += " (" + e.InnerException.Message + ")";
                if (m.Contains("535") || m.ToLowerInvariant().Contains("auth")) m = "o iCloud recusou o login — confira o e-mail e a SENHA DE APP (não é a senha da Apple)";
                return m;
            }
        }

        // iCloud (icloud.com, me.com, mac.com) → smtp.mail.me.com; Gmail/Outlook só por garantia
        static string Host(string to)
        {
            string d = to.Substring(to.IndexOf('@') + 1).ToLowerInvariant();
            if (d == "gmail.com") return "smtp.gmail.com";
            if (d == "outlook.com" || d == "hotmail.com" || d == "live.com") return "smtp-mail.outlook.com";
            return "smtp.mail.me.com";
        }

        // ---- DPAPI (crypt32) sem referência extra: a senha cifrada só abre neste usuário do Windows ----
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
}

namespace NvsHunting
{
    using System.Drawing;
    using System.Windows.Forms;

    // 4.24: janela comum do Windows (ativa, com foco de teclado) para o e-mail e a senha de app — digitar na janela
    // "vidro" do app não funcionou no PC dele (17/12 12:44)
    sealed class MailDialog : Form
    {
        readonly Config cfg; readonly Action<string, LogKind> log;
        readonly TextBox to, pw; readonly Label status;

        public MailDialog(Config cfg, Action<string, LogKind> log)
        {
            this.cfg = cfg; this.log = log;
            Text = "Nvs Hunting — e-mail de aviso";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; TopMost = true; ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
            Font = new Font("Segoe UI", 10f); BackColor = Color.FromArgb(24, 22, 30); ForeColor = Color.Gainsboro;
            ClientSize = new Size(440, 250);

            Controls.Add(new Label { Text = "E-mail do iCloud:", Left = 16, Top = 18, Width = 130, AutoSize = false });
            to = new TextBox { Left = 150, Top = 15, Width = 272, Text = cfg.MailTo ?? "" };
            Controls.Add(to);
            Controls.Add(new Label { Text = "Senha de app:", Left = 16, Top = 56, Width = 130, AutoSize = false });
            pw = new TextBox { Left = 150, Top = 53, Width = 272, UseSystemPasswordChar = true };
            Controls.Add(pw);
            bool has = Mailer.Unprotect(cfg.MailPass).Length > 0;
            Controls.Add(new Label { Text = has ? "Já tem senha guardada — deixe em branco para manter." : "Ex.: abcd-efgh-ijkl-mnop (gerada em account.apple.com).", Left = 150, Top = 80, Width = 280, Height = 36, ForeColor = Color.DarkGray, Font = new Font("Segoe UI", 8.5f) });

            var save = new Button { Text = "Salvar", Left = 16, Top = 124, Width = 120, Height = 32, FlatStyle = FlatStyle.System };
            var test = new Button { Text = "Salvar e testar", Left = 146, Top = 124, Width = 150, Height = 32, FlatStyle = FlatStyle.System };
            var close = new Button { Text = "Fechar", Left = 306, Top = 124, Width = 116, Height = 32, FlatStyle = FlatStyle.System, DialogResult = DialogResult.Cancel };
            Controls.Add(save); Controls.Add(test); Controls.Add(close);
            CancelButton = close; AcceptButton = save;
            status = new Label { Left = 16, Top = 170, Width = 408, Height = 70, ForeColor = Color.Silver, Font = new Font("Segoe UI", 9f) };
            Controls.Add(status);

            save.Click += (s, e) => { if (Store()) { log("E-mail de aviso salvo (" + cfg.MailTo + ")", LogKind.Good); Close(); } };
            test.Click += (s, e) =>
            {
                if (!Store()) return;
                string addr = cfg.MailTo, pass = Mailer.Unprotect(cfg.MailPass);
                status.Text = "Enviando e-mail de teste para " + addr + "…"; test.Enabled = false;
                var th = new System.Threading.Thread(() =>
                {
                    string err = Mailer.SendNow(addr, pass, "Nvs Hunting — teste", "Teste do aviso por e-mail do Nvs Hunting v" + Program.Version + " (" + DateTime.Now.ToString("dd/MM HH:mm") + ").\nQuando o bot parar sozinho (morte, WoW fechou/desconectou, erro, 15 min travado ou o app cair), chega um e-mail assim.");
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            test.Enabled = true;
                            status.Text = err == null ? "Enviado! Confira a caixa de entrada (e o lixo eletrônico)." : "Não saiu: " + err;
                            status.ForeColor = err == null ? Color.LightGreen : Color.Orange;
                            log(err == null ? "E-mail de teste enviado para " + addr : "O e-mail de teste não saiu: " + err, err == null ? LogKind.Good : LogKind.Warn);
                        }));
                    }
                    catch { }
                }) { IsBackground = true };
                th.Start();
            };
            Shown += (s, e) => { Activate(); to.Focus(); };
        }

        bool Store()
        {
            string a = to.Text.Trim();
            if (!a.Contains("@") || a.IndexOf('@') == a.Length - 1) { status.Text = "Escreva o e-mail completo (ex.: nome@icloud.com)."; status.ForeColor = Color.Orange; return false; }
            string p = pw.Text.Trim().Replace(" ", "");
            if (p.Length == 0 && Mailer.Unprotect(cfg.MailPass).Length == 0) { status.Text = "Falta a senha de app."; status.ForeColor = Color.Orange; return false; }
            cfg.MailTo = a;
            if (p.Length > 0)
            {
                string enc = Mailer.Protect(p);
                if (enc.Length == 0) { status.Text = "O Windows não cifrou a senha — não guardei."; status.ForeColor = Color.Orange; return false; }
                cfg.MailPass = enc; pw.Text = "";
            }
            cfg.MailOn = true; cfg.Save();
            return true;
        }
    }
}

namespace NvsHunting
{
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Security;
    using System.Net.Sockets;
    using System.Security.Authentication;
    using System.Text.RegularExpressions;

    // 4.25 (pedido de 17/12 12:51: "quero poder pedir, de forma remota, por e-mail, como está a caçada"): o app olha a caixa
    // de entrada (IMAP do iCloud, a MESMA senha de app) a cada 1 min. E-mail que chegou DEPOIS de abrir o app com o assunto
    // "status" → responde para o e-mail dele com o estado da caçada (o mesmo que a tela mostra). Só lê o cabeçalho (assunto e
    // remetente); não apaga, não move e não marca nada. A resposta vai sempre para o e-mail dele (nunca para quem pediu).
    sealed class MailWatch
    {
        readonly Config cfg; readonly Func<string[]> status; readonly Action<string, LogKind> log;
        volatile bool stop;
        public static Func<string, Imap> Connect = host => new Imap(host, 993);                   // trocáveis só nos testes
        public static Func<string, string, string, string, string> Send = Mailer.SendNow;
        public static int PollSec = 60;
        public static Func<string, string> Secret = Mailer.Unprotect;
        public MailWatch(Config cfg, Func<string[]> status, Action<string, LogKind> log) { this.cfg = cfg; this.status = status; this.log = log; }
        public void Start() { new Thread(Loop) { IsBackground = true, Name = "NvsHuntingStatusEmail" }.Start(); }
        public void Stop() { stop = true; }

        public static bool IsStatusRequest(string subject)
        {
            string s = (subject ?? "").Trim().ToLowerInvariant();
            while (true)
            {
                var m = Regex.Match(s, @"^(re|res|fw|fwd|enc|tr)\s*:\s*");
                if (!m.Success) break;
                s = s.Substring(m.Length);
            }
            if (s.StartsWith("nvs hunting")) return false;   // os e-mails do próprio app (parou / como está / teste)
            // 4.30: só o pedido mesmo — "Status do seu pedido" (loja) fazia o bot responder
            s = Regex.Replace(s, @"[\s\?\!\.]+", " ").Trim();
            return Regex.IsMatch(s, @"^(nvs|caçada|cacada|status( (da|do|de))?( (caçada|cacada|bot|nvs|app|hunting|agora))*|como (está|esta|estão|estao|estamos)( (a|o|as))?( (caçada|caçadas|cacada|cacadas|bot|nvs|aí|ai|agora|indo))*)$");
        }
        static string ImapHost(string to)
        {
            string d = to.Substring(to.IndexOf('@') + 1).ToLowerInvariant();
            if (d == "gmail.com") return "imap.gmail.com";
            if (d == "outlook.com" || d == "hotmail.com" || d == "live.com") return "outlook.office365.com";
            return "imap.mail.me.com";
        }

        void Loop()
        {
            Imap im = null; long nextUid = -1, validity = -1, tryUid = -1; int tries = 0; string badPass = null; int refused = 0; DateTime badUntil = DateTime.MinValue; int fails = 0, today = 0; bool told = false;
            DateTime lastReply = DateTime.MinValue, day = DateTime.Today;
            while (!stop)
            {
                int waitS = PollSec;
                try
                {
                    string pass = Secret(cfg.MailPass), to = (cfg.MailTo ?? "").Trim();
                    if (!cfg.MailOn || !cfg.MailRemote || !to.Contains("@") || pass.Length == 0 || (pass == badPass && DateTime.Now < badUntil)) { Close(ref im); waitS = 15; told = false; }
                    else
                    {
                        if (im == null)
                        {
                            im = Connect(ImapHost(to));
                            try { im.Login(to, pass); }
                            catch (ImapNo e)
                            {
                                // 4.29: a recusa pode ser passageira — tenta de novo em 2 min, 10 min e depois a cada 30 min
                                // (antes parava de responder até reabrir o app ou trocar a senha)
                                refused = pass == badPass ? refused + 1 : 1;
                                badPass = pass; badUntil = DateTime.Now.AddMinutes(refused == 1 ? 2 : refused == 2 ? 10 : 30); Close(ref im);
                                if (refused == 1 || refused == 3) log("Status por e-mail: o servidor recusou o login para ler os e-mails (" + e.Message + ") — tento de novo sozinho" + (refused >= 3 ? "; confira a senha de app em Ajustes → Avisos" : ""), LogKind.Warn);
                                continue;
                            }
                            badPass = null; refused = 0;
                            long uidv, uidn; im.Select("INBOX", out uidv, out uidn);
                            if (uidv != validity || nextUid < 0) { validity = uidv; nextUid = uidn > 0 ? uidn : 1; }   // só o que chegar daqui para frente
                            if (!told) { told = true; log("Status por e-mail ligado: mande para " + to + " um e-mail com o assunto \"status\" e eu respondo como está a caçada (olho a cada 1 min)", LogKind.Info); }
                        }
                        im.Noop();
                        foreach (long uid in im.SearchUidsFrom(nextUid))
                        {
                            if (uid < nextUid) continue;
                            // 4.30: o e-mail só conta como visto depois de respondido — conexão caindo aqui perdia o pedido (até 3 tentativas)
                            if (uid != tryUid) { tryUid = uid; tries = 0; }
                            if (++tries >= 3) nextUid = uid + 1;
                            string subj, from; im.FetchSubjectFrom(uid, out subj, out from);
                            if (!IsStatusRequest(subj)) { nextUid = uid + 1; continue; }
                            if (day != DateTime.Today) { day = DateTime.Today; today = 0; }
                            if ((DateTime.Now - lastReply).TotalSeconds < 45 || today >= 40) { log("Pedido de status por e-mail ignorado (muitos pedidos seguidos)", LogKind.Warn); nextUid = uid + 1; continue; }
                            lastReply = DateTime.Now; today++;
                            var r = status();
                            string err = Send(to, pass, r[0], r[1]);
                            if (err == null) nextUid = uid + 1;
                            log(err == null ? "Pedido de status por e-mail (de " + ShortFrom(from) + ") — respondi para " + to : "Pedido de status por e-mail: a resposta não saiu — " + err, err == null ? LogKind.Good : LogKind.Warn);
                            if (err != null) { lastReply = DateTime.MinValue; break; }   // tenta este mesmo pedido na próxima olhada
                        }
                        fails = 0;
                    }
                }
                catch (Exception e)
                {
                    Close(ref im); fails++;
                    if (fails == 1 || fails % 10 == 0) log("Status por e-mail: não consegui ler a caixa de entrada agora (" + e.Message + ") — tento de novo sozinho", LogKind.Warn);
                    waitS = Math.Min(900, PollSec << Math.Min(4, fails - 1));   // 1, 2, 4, 8, 15 min
                }
                for (int i = 0; i < waitS * 4 && !stop; i++) Thread.Sleep(250);
            }
            Close(ref im);
        }
        static string ShortFrom(string f)
        {
            var m = Regex.Match(f ?? "", @"<([^>]+)>");
            return m.Success ? m.Groups[1].Value : (f ?? "").Trim();
        }
        static void Close(ref Imap im) { if (im == null) return; try { im.Logout(); } catch { } try { im.Dispose(); } catch { } im = null; }
    }

    sealed class ImapNo : Exception { public ImapNo(string m) : base(m) { } }

    // Cliente IMAP mínimo (LOGIN, SELECT, NOOP, UID SEARCH, UID FETCH do cabeçalho, LOGOUT) — o .NET Framework não tem um.
    sealed class Imap : IDisposable
    {
        readonly TcpClient tcp; readonly Stream s; int tag; readonly byte[] buf = new byte[16384]; int bufLen, bufPos;
        public Imap(string host, int port)
        {
            tcp = new TcpClient(); tcp.ReceiveTimeout = 30000; tcp.SendTimeout = 30000;
            var ar = tcp.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(20000)) { try { tcp.Close(); } catch { } throw new IOException("tempo esgotado ao conectar em " + host); }
            tcp.EndConnect(ar);
            var ssl = new SslStream(tcp.GetStream(), false);
            ssl.AuthenticateAsClient(host, null, SslProtocols.Tls12, false);
            ssl.ReadTimeout = 30000; ssl.WriteTimeout = 30000;
            s = ssl;
            Greeting();
        }
        public Imap(Stream plain) { s = plain; Greeting(); }   // testes (servidor falso local)
        void Greeting() { string g = ReadLine(); if (!g.StartsWith("* OK") && !g.StartsWith("* PREAUTH")) throw new IOException("IMAP: " + g); }

        int ReadByte()
        {
            if (bufPos >= bufLen) { bufLen = s.Read(buf, 0, buf.Length); bufPos = 0; if (bufLen <= 0) throw new IOException("a conexão IMAP fechou"); }
            return buf[bufPos++];
        }
        string ReadLine()
        {
            var ms = new MemoryStream();
            while (true)
            {
                int b = ReadByte();
                if (b == '\n') break;
                if (b != '\r') ms.WriteByte((byte)b);
                if (ms.Length > (1 << 20)) throw new IOException("IMAP: linha grande demais");
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        static readonly Regex literal = new Regex(@"\{(\d+)\}$");
        // uma resposta inteira, com os literais {n} costurados (separados por \n)
        string ReadResp()
        {
            var sb = new StringBuilder();
            while (true)
            {
                string l = ReadLine(); sb.Append(l);
                var m = literal.Match(l);
                if (!m.Success) return sb.ToString();
                int n = int.Parse(m.Groups[1].Value);
                if (n > (4 << 20)) throw new IOException("IMAP: resposta grande demais");
                var data = new byte[n];
                for (int i = 0; i < n; i++) data[i] = (byte)ReadByte();
                sb.Append('\n').Append(Encoding.UTF8.GetString(data));
            }
        }
        List<string> Cmd(string c)
        {
            string t = "n" + (++tag);
            var data = Encoding.UTF8.GetBytes(t + " " + c + "\r\n");
            s.Write(data, 0, data.Length); s.Flush();
            var lines = new List<string>();
            while (true)
            {
                string r = ReadResp();
                if (r.StartsWith(t + " "))
                {
                    string st = r.Substring(t.Length + 1);
                    if (st.StartsWith("OK", StringComparison.OrdinalIgnoreCase)) return lines;
                    throw new ImapNo(st.Length > 160 ? st.Substring(0, 160) : st);
                }
                lines.Add(r);
            }
        }
        static string Q(string v) { return "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        public void Login(string user, string pass) { Cmd("LOGIN " + Q(user) + " " + Q(pass)); }
        public void Select(string box, out long uidValidity, out long uidNext)
        {
            uidValidity = -1; uidNext = -1;
            foreach (var l in Cmd("SELECT " + box)) Parse(l, ref uidValidity, ref uidNext);
            if (uidNext < 0) foreach (var l in Cmd("STATUS " + box + " (UIDNEXT UIDVALIDITY)")) Parse(l, ref uidValidity, ref uidNext);
        }
        static void Parse(string l, ref long v, ref long n)
        {
            var m = Regex.Match(l, @"UIDNEXT[\s]+(\d+)", RegexOptions.IgnoreCase); if (m.Success) n = long.Parse(m.Groups[1].Value);
            m = Regex.Match(l, @"UIDVALIDITY[\s]+(\d+)", RegexOptions.IgnoreCase); if (m.Success) v = long.Parse(m.Groups[1].Value);
        }
        public void Noop() { Cmd("NOOP"); }
        public List<long> SearchUidsFrom(long from)
        {
            var r = new List<long>();
            foreach (var l in Cmd("UID SEARCH UID " + Math.Max(1, from) + ":*"))
                if (l.StartsWith("* SEARCH", StringComparison.OrdinalIgnoreCase))
                    foreach (var p in l.Substring(8).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { long u; if (long.TryParse(p, out u)) r.Add(u); }
            r.Sort(); return r;
        }
        public void FetchSubjectFrom(long uid, out string subject, out string from)
        {
            subject = ""; from = "";
            foreach (var l in Cmd("UID FETCH " + uid + " (BODY.PEEK[HEADER.FIELDS (SUBJECT FROM)])"))
            {
                string text = Regex.Replace(l, @"\r?\n[ \t]+", " ");   // cabeçalho dobrado em várias linhas
                foreach (var line in text.Split('\n'))
                {
                    string t = line.TrimEnd('\r');
                    if (t.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase)) subject = Mime.Decode(t.Substring(8).Trim());
                    else if (t.StartsWith("From:", StringComparison.OrdinalIgnoreCase)) from = Mime.Decode(t.Substring(5).Trim());
                }
            }
        }
        public void Logout() { Cmd("LOGOUT"); }
        public void Dispose() { try { s.Dispose(); } catch { } try { if (tcp != null) tcp.Close(); } catch { } }
    }

    // assunto/remetente com acento vêm codificados (=?UTF-8?Q?...?= / =?utf-8?B?...?=)
    static class Mime
    {
        static readonly Regex word = new Regex(@"=\?([^?]+)\?([QqBb])\?([^?]*)\?=");
        public static string Decode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf("=?", StringComparison.Ordinal) < 0) return s ?? "";
            s = Regex.Replace(s, @"\?=\s+=\?", "?==?");
            return word.Replace(s, m =>
            {
                try
                {
                    Encoding enc; try { enc = Encoding.GetEncoding(m.Groups[1].Value); } catch { enc = Encoding.UTF8; }
                    string body = m.Groups[3].Value;
                    if (m.Groups[2].Value == "B" || m.Groups[2].Value == "b") return enc.GetString(Convert.FromBase64String(body));
                    var ms = new MemoryStream();
                    for (int i = 0; i < body.Length; i++)
                    {
                        char c = body[i];
                        if (c == '_') ms.WriteByte(32);
                        else if (c == '=' && i + 2 < body.Length) { ms.WriteByte(Convert.ToByte(body.Substring(i + 1, 2), 16)); i += 2; }
                        else ms.WriteByte((byte)c);
                    }
                    return enc.GetString(ms.ToArray());
                }
                catch { return m.Value; }
            });
        }
    }
}
