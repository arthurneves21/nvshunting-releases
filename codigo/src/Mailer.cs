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
