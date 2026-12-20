using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace NvsHunting
{
    // Atualização automática: ao abrir, lê version.txt no repositório público de versões
    // (raw.githubusercontent.com/<repo>/main/version.txt). Se for maior que a versão deste .exe,
    // baixa o NvsHunting.exe novo, troca o arquivo e reabre o app sozinho.
    public static class Updater
    {
        // O raw.githubusercontent.com guarda cópia por até 5 min e IGNORA o ?t= (medido em 04/12: x-cache HIT com
        // query nova) — logo depois de publicar, o app via a versão antiga. A API do GitHub entrega o arquivo
        // na hora; o raw fica só de reserva (a API tem limite de 60 pedidos/hora por internet).
        static string Raw(string repo, string file) { return "https://raw.githubusercontent.com/" + repo + "/main/" + file + "?t=" + DateTime.UtcNow.Ticks; }
        static string Api(string repo, string file) { return "https://api.github.com/repos/" + repo + "/contents/" + file + "?ref=main"; }

        static byte[] Fetch(string repo, string file, int timeoutMs)
        {
            try { return Get(Api(repo, file), timeoutMs, true); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) throw;
                return Get(Raw(repo, file), timeoutMs, false);
            }
        }

        static byte[] Get(string url, int timeoutMs) { return Get(url, timeoutMs, false); }

        static byte[] Get(string url, int timeoutMs, bool api)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.UserAgent = "NvsHunting";
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            if (api) req.Accept = "application/vnd.github.raw";
            using (var res = req.GetResponse())
            using (var s = res.GetResponseStream())
            using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        // Versão gravada no .exe (FILEVERSION do app.rc), ex. "1.31"; null se não der para ler.
        static string ExeVersion(byte[] exe)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "nvs_check_" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                File.WriteAllBytes(tmp, exe);
                var v = FileVersionInfo.GetVersionInfo(tmp);
                return v.FileMajorPart + "." + v.FileMinorPart.ToString("00");
            }
            catch { return null; }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static int Compare(string a, string b)
        {
            var pa = a.Trim().TrimStart('v', 'V').Split('.'); var pb = b.Trim().TrimStart('v', 'V').Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = 0, y = 0;
                if (i < pa.Length) int.TryParse(pa[i], out x);
                if (i < pb.Length) int.TryParse(pb[i], out y);
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        // Apaga o .exe antigo que ficou da última atualização.
        public static void CleanOld()
        {
            try { var old = Application() + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
        }

        static string Application() { return Process.GetCurrentProcess().MainModule.FileName; }

        // Roda em segundo plano. Retorna true se baixou e vai reiniciar.
        public static bool CheckAndUpdate(string repo, Action<string, LogKind> log, Func<bool> canRestart)
        {
            if (string.IsNullOrEmpty(repo)) return false;
            string remote;
            try { remote = System.Text.Encoding.UTF8.GetString(Fetch(repo, "version.txt", 15000)).Trim(); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) log("Atualização: o repositório de versões (" + repo + ") ainda não existe ou está vazio.", LogKind.Info);
                else log("Atualização: sem conexão com o GitHub agora (" + e.Message + ").", LogKind.Info);
                return false;
            }
            if (remote.Length == 0 || remote.Length > 20) return false;
            if (Compare(remote, Program.Version) <= 0) { log("Você está na versão mais nova (v" + Program.Version + ").", LogKind.Info); return false; }

            log("Versão nova v" + remote + " encontrada — baixando…", LogKind.Action);
            byte[] exe;
            try { exe = Fetch(repo, "NvsHunting.exe", 120000); }
            catch (Exception e) { log("Não consegui baixar a versão nova: " + e.Message, LogKind.Warn); return false; }
            if (exe.Length < 50 * 1024 || exe[0] != (byte)'M' || exe[1] != (byte)'Z') { log("O arquivo baixado não parece o programa — atualização cancelada.", LogKind.Warn); return false; }

            // confere se o .exe baixado é mesmo a versão nova (se veio uma cópia antiga, não troca — evita ficar em loop)
            string got = ExeVersion(exe);
            if (got != null && Compare(got, remote) < 0)
            {
                log("O GitHub ainda entregou a versão antiga (v" + got + "). Ele tenta de novo quando você abrir o app outra vez.", LogKind.Warn);
                return false;
            }

            // espera o bot estar parado para trocar (nunca reinicia no meio da caça)
            while (!canRestart()) Thread.Sleep(2000);

            string me = Application(), dir = Path.GetDirectoryName(me), tmp = Path.Combine(dir, "NvsHunting.new.exe");
            try
            {
                File.WriteAllBytes(tmp, exe);
                if (File.Exists(me + ".old")) File.Delete(me + ".old");
                File.Move(me, me + ".old");          // o Windows deixa renomear o .exe em uso
                File.Move(tmp, me);
            }
            catch (Exception e)
            {
                log("Não consegui trocar o arquivo (" + e.Message + "). Baixe a versão nova manualmente.", LogKind.Warn);
                try { if (!File.Exists(me) && File.Exists(me + ".old")) File.Move(me + ".old", me); } catch { }
                return false;
            }
            log("Atualizado para v" + remote + " — reabrindo…", LogKind.Good);
            Process.Start(new ProcessStartInfo(me, "--depois-de-atualizar") { UseShellExecute = true });
            return true;
        }

        // ---- 4.49 (Regra 28, pedido de 20/12): voltar para a versão guardada como boa ----
        // O ramo a-versao-que-deu-certo do repositório de versões guarda o NvsHunting.exe que ele confirmou no jogo (em 20/12: a 4.42).
        // Serve para ele sair sozinho de uma versão nova com problema quando não pode pedir conserto. Quem chama (MainForm) desliga o
        // "Atualizar sozinho" antes da troca: sem isso a versão velha se atualizaria de volta para a nova ao abrir.
        public const string GoodBranch = "a-versao-que-deu-certo";
        static string ApiAt(string repo, string file, string branch) { return "https://api.github.com/repos/" + repo + "/contents/" + file + "?ref=" + branch; }
        static string RawAt(string repo, string file, string branch) { return "https://raw.githubusercontent.com/" + repo + "/" + branch + "/" + file + "?t=" + DateTime.UtcNow.Ticks; }
        static byte[] FetchAt(string repo, string file, string branch, int timeoutMs)
        {
            try { return Get(ApiAt(repo, file, branch), timeoutMs, true); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) throw;
                return Get(RawAt(repo, file, branch), timeoutMs, false);
            }
        }

        // versão guardada como boa (version.txt do ramo); null = não deu, e why diz por quê
        public static string GoodVersion(string repo, out string why)
        {
            why = null;
            try
            {
                string v = System.Text.Encoding.UTF8.GetString(FetchAt(repo, "version.txt", GoodBranch, 15000)).Trim();
                if (v.Length == 0 || v.Length > 20) { why = "o version.txt do ramo " + GoodBranch + " está vazio ou estranho"; return null; }
                return v;
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                why = r != null && r.StatusCode == HttpStatusCode.NotFound ? "não achei o ramo " + GoodBranch + " no GitHub" : "sem conexão com o GitHub agora (" + e.Message + ")";
                return null;
            }
            catch (Exception e) { why = e.Message; return null; }
        }

        // baixa o .exe guardado e confere que é o programa e que a versão gravada nele é a do version.txt do ramo; null = não deu
        public static byte[] DownloadGood(string repo, string good, Action<string, LogKind> log)
        {
            byte[] exe;
            try { exe = FetchAt(repo, "NvsHunting.exe", GoodBranch, 120000); }
            catch (Exception e) { log("Não consegui baixar a versão que deu certo: " + e.Message, LogKind.Warn); return null; }
            if (exe.Length < 50 * 1024 || exe[0] != (byte)'M' || exe[1] != (byte)'Z') { log("O arquivo baixado não parece o programa — não troquei nada.", LogKind.Warn); return null; }
            string got = ExeVersion(exe);
            if (got == null || Compare(got, good) != 0) { log("O programa guardado diz v" + (got ?? "?") + " e o version.txt do ramo diz v" + good + " — não troquei nada.", LogKind.Warn); return null; }
            return exe;
        }

        // troca o .exe deste processo pelo baixado (o Windows deixa renomear o .exe em uso), como na atualização; false = nada mudou
        public static bool SwapExe(byte[] exe, Action<string, LogKind> log)
        {
            string me = Application(), dir = Path.GetDirectoryName(me), tmp = Path.Combine(dir, "NvsHunting.new.exe");
            try
            {
                File.WriteAllBytes(tmp, exe);
                if (File.Exists(me + ".old")) File.Delete(me + ".old");
                File.Move(me, me + ".old");
                File.Move(tmp, me);
                return true;
            }
            catch (Exception e)
            {
                log("Não consegui trocar o arquivo (" + e.Message + ") — nada mudou.", LogKind.Warn);
                try { if (!File.Exists(me) && File.Exists(me + ".old")) File.Move(me + ".old", me); } catch { }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        // abre de novo o .exe (já trocado); o novo espera este fechar (--depois-de-atualizar)
        public static void Reopen() { Process.Start(new ProcessStartInfo(Application(), "--depois-de-atualizar") { UseShellExecute = true }); }
    }
}
