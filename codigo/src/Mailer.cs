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
