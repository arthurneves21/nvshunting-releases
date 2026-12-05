using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace NvsHunting
{
    // Página para acompanhar o bot pelo celular no mesmo Wi-Fi: http://<ip do PC>:8090/?k=<código>
    // Só leitura: estado, passo atual, tempo, mobs, EXP, EXP/h, sensores, últimas linhas do Ao vivo e a tela do WoW.
    public sealed class RemoteServer
    {
        public const int Port = 8090;
        readonly Bot bot;
        readonly string code;
        HttpListener listener;
        Thread thread;
        public string Error = "";

        public RemoteServer(Bot b, string accessCode) { bot = b; code = accessCode; }

        public bool Running { get { return listener != null && listener.IsListening; } }

        public string Url { get { return "http://" + LocalIp() + ":" + Port + "/?k=" + code; } }

        public bool Start()
        {
            if (Running) return true;
            try
            {
                OpenFirewall();
                listener = new HttpListener();
                listener.Prefixes.Add("http://+:" + Port + "/");
                listener.Start();
                thread = new Thread(Loop) { IsBackground = true, Name = "NvsHuntingRemote" };
                thread.Start();
                return true;
            }
            catch (Exception e) { Error = e.Message; listener = null; return false; }
        }

        public void Stop()
        {
            try { if (listener != null) { listener.Stop(); listener.Close(); } } catch { }
            listener = null;
        }

        // Libera a porta no Firewall do Windows só para redes privadas (casa). O app já roda como administrador.
        static void OpenFirewall()
        {
            try
            {
                var psi = new ProcessStartInfo("netsh", "advfirewall firewall delete rule name=\"Nvs Hunting celular\"")
                { CreateNoWindow = true, UseShellExecute = false };
                using (var p = Process.Start(psi)) p.WaitForExit(5000);
                psi.Arguments = "advfirewall firewall add rule name=\"Nvs Hunting celular\" dir=in action=allow protocol=TCP localport=" + Port + " profile=private,domain";
                using (var p = Process.Start(psi)) p.WaitForExit(5000);
            }
            catch { }
        }

        public static string LocalIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.GetIPProperties().GatewayAddresses.Count == 0) continue;     // a placa que sai para a internet
                    foreach (var a in ni.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork) return a.Address.ToString();
                }
            }
            catch { }
            return "IP-do-PC";
        }

        void Loop()
        {
            while (Running)
            {
                HttpListenerContext ctx;
                try { ctx = listener.GetContext(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
            }
        }

        void Handle(HttpListenerContext ctx)
        {
            try
            {
                var req = ctx.Request; var res = ctx.Response;
                if (req.QueryString["k"] != code) { Send(res, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Código errado. Use o endereço que aparece no Nvs Hunting.")); return; }
                string path = req.Url.AbsolutePath.ToLowerInvariant();
                if (path == "/status") Send(res, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(StatusJson()));
                else if (path == "/tela.jpg")
                {
                    var jpg = ScreenJpeg();
                    if (jpg == null) Send(res, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("WoW não encontrado"));
                    else Send(res, 200, "image/jpeg", jpg);
                }
                else Send(res, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page.Replace("__K__", code)));
            }
            catch { try { ctx.Response.Abort(); } catch { } }
        }

        static void Send(HttpListenerResponse res, int status, string type, byte[] body)
        {
            res.StatusCode = status; res.ContentType = type;
            res.AddHeader("Cache-Control", "no-store");
            res.ContentLength64 = body.Length;
            res.OutputStream.Write(body, 0, body.Length);
            res.OutputStream.Close();
        }

        static string J(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        string StatusJson()
        {
            var s = bot.Snap; var el = bot.Elapsed; double h = el.TotalHours;
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("{");
            sb.Append("\"estado\":").Append(J(bot.State == RunState.Running ? "Rodando" : bot.State == RunState.Paused ? "Pausado" : "Parado")).Append(',');
            sb.Append("\"passo\":").Append(J(bot.State == RunState.Stopped ? "parado" : bot.Step)).Append(',');
            sb.Append("\"tempo\":").Append(J(string.Format("{0:00}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds))).Append(',');
            sb.Append("\"mobs\":").Append(bot.Kills).Append(',');
            sb.Append("\"exp\":").Append(bot.Xp).Append(',');
            sb.Append("\"exph\":").Append(h > 0.005 ? ((long)(bot.Xp / h)).ToString(inv) : "0").Append(',');
            sb.Append("\"buff\":").Append(s.Buff).Append(',');
            sb.Append("\"pet\":").Append(s.PetHp.ToString("0.00", inv)).Append(',');
            sb.Append("\"combate\":").Append(s.Combat ? "true" : "false").Append(',');
            sb.Append("\"alvo\":").Append(s.TargetHp.ToString("0.00", inv)).Append(',');
            sb.Append("\"wow\":").Append(s.WowFocused ? "true" : "false").Append(',');
            sb.Append("\"versao\":").Append(J(Program.Version)).Append(',');
            sb.Append("\"log\":[");
            var lines = bot.RecentLog();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"t\":").Append(J(lines[i].Key)).Append(",\"k\":").Append((int)lines[i].Value).Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static byte[] ScreenJpeg()
        {
            IntPtr h = Wow.ForegroundWow();
            if (h == IntPtr.Zero)
                foreach (var p in Process.GetProcesses())
                {
                    try { if (p.ProcessName.StartsWith("Wow", StringComparison.OrdinalIgnoreCase) && p.MainWindowHandle != IntPtr.Zero) { h = p.MainWindowHandle; break; } }
                    catch { }
                }
            var f = Wow.Capture(h);
            if (f == null) return null;
            using (var full = f.Crop(0, 0, f.W, f.H))
            {
                int w = 960, hh = (int)(f.H * 960.0 / f.W);
                using (var small = new Bitmap(w, hh))
                {
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.DrawImage(full, 0, 0, w, hh);
                    }
                    var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    var ps = new EncoderParameters(1); ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 70L);
                    using (var ms = new MemoryStream()) { small.Save(ms, enc, ps); return ms.ToArray(); }
                }
            }
        }

        const string Page = @"<!DOCTYPE html><html lang='pt-BR'><head><meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'><title>Nvs Hunting</title>
<style>
body{margin:0;background:#14121c;color:#eae7f3;font-family:-apple-system,Segoe UI,Roboto,sans-serif}
.w{max-width:520px;margin:0 auto;padding:14px}
h1{font-size:20px;margin:4px 0 12px}h1 b{color:#84e266;font-weight:500}h1 small{color:#8e88a6;font-size:12px;font-weight:400}
.pill{display:flex;align-items:center;gap:10px;background:#1e1a2b;border-radius:14px;padding:10px 14px;margin-bottom:10px}
.dot{width:10px;height:10px;border-radius:50%}.st{font-weight:700}.step{color:#8e88a6;font-size:14px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.g{display:grid;grid-template-columns:1fr 1fr;gap:8px;margin-bottom:10px}
.c{background:#1e1a2b;border-radius:12px;padding:10px 12px;border-left:3px solid #9b6bff}
.c i{display:block;font-style:normal;font-size:11px;color:#8e88a6;font-weight:700;letter-spacing:.5px}
.c b{font-size:22px}
.chips{display:flex;flex-wrap:wrap;gap:6px;margin-bottom:10px}
.chip{background:#1e1a2b;border-radius:12px;padding:5px 10px;font-size:13px}.chip s{display:inline-block;width:7px;height:7px;border-radius:50%;margin-right:6px;text-decoration:none}
.log{background:#1e1a2b;border-radius:12px;padding:8px 10px;font-size:13px;line-height:1.45;max-height:46vh;overflow:auto}
.log div{border-bottom:1px solid #272238;padding:2px 0}
button{background:#272238;color:#eae7f3;border:1px solid #9b6bff;border-radius:10px;padding:8px 12px;font-size:14px;margin:4px 0 8px}
img{width:100%;border-radius:10px;margin-bottom:10px;display:none}
.off{color:#ff5c6c;font-size:13px;margin-bottom:8px;display:none}
</style></head><body><div class='w'>
<h1>Nvs <b>Hunting</b> <small id='v'></small></h1>
<div class='off' id='off'>Sem resposta do PC — o Nvs Hunting está aberto e no mesmo Wi-Fi?</div>
<div class='pill'><span class='dot' id='dot'></span><span class='st' id='st'>…</span><span class='step' id='step'></span></div>
<div class='g'>
<div class='c' style='border-color:#eae7f3'><i>TEMPO</i><b id='tempo'>—</b></div>
<div class='c'><i>MOBS</i><b id='mobs' style='color:#9b6bff'>—</b></div>
<div class='c' style='border-color:#84e266'><i>EXP</i><b id='exp' style='color:#84e266'>—</b></div>
<div class='c' style='border-color:#84e266'><i>EXP / HORA</i><b id='exph' style='color:#84e266'>—</b></div>
</div>
<div class='chips' id='chips'></div>
<button id='bt' onclick='tela()'>Ver a tela do WoW</button>
<img id='img'>
<div class='log' id='log'></div>
</div>
<script>
var K='__K__',showing=false,cols=['#eae7f3','#6ea8ff','#84e266','#f5b942','#ff5c6c'];
function n(x){return Number(x).toLocaleString('pt-BR')}
function chip(t,c){return ""<span class='chip'><s style='background:""+c+""'></s>""+t+""</span>""}
function up(){fetch('/status?k='+K).then(function(r){return r.json()}).then(function(d){
document.getElementById('off').style.display='none';
var c=d.estado=='Rodando'?'#84e266':d.estado=='Pausado'?'#f5b942':'#ff5c6c';
document.getElementById('dot').style.background=c;var st=document.getElementById('st');st.textContent=d.estado;st.style.color=c;
document.getElementById('step').textContent=d.passo;document.getElementById('v').textContent='v'+d.versao;
document.getElementById('tempo').textContent=d.tempo;document.getElementById('mobs').textContent=d.mobs;
document.getElementById('exp').textContent=n(d.exp);document.getElementById('exph').textContent=d.exph>0?n(d.exph):'—';
var g='#84e266',m='#8e88a6',r='#ff5c6c',a='#f5b942';
document.getElementById('chips').innerHTML=chip('Buff',d.buff==1?g:d.buff==0?r:m)+chip(d.pet>=0?'Pet '+Math.round(d.pet*100)+'%':'Pet',d.pet>0?g:d.pet==-1?r:m)
+chip('Combate',d.combate?r:m)+chip(d.alvo>0?'Alvo '+Math.round(d.alvo*100)+'%':'Alvo',d.alvo>0?a:m)+chip(d.wow?'WoW na frente':'WoW atrás',d.wow?g:a);
var h='';for(var i=d.log.length-1;i>=0;i--){var e=d.log[i];h+=""<div style='color:""+cols[e.k]+""'>""+e.t.replace(/</g,'&lt;')+""</div>""}
if(!h)h=""<div style='color:#8e88a6'>O Ao vivo aparece aqui quando o bot estiver rodando.</div>"";document.getElementById('log').innerHTML=h;
}).catch(function(){document.getElementById('off').style.display='block'})}
function tela(){showing=!showing;var im=document.getElementById('img');im.style.display=showing?'block':'none';
document.getElementById('bt').textContent=showing?'Esconder a tela':'Ver a tela do WoW';if(showing)foto()}
function foto(){if(!showing)return;var im=document.getElementById('img');im.onload=function(){setTimeout(foto,4000)};im.onerror=function(){setTimeout(foto,6000)};
im.src='/tela.jpg?k='+K+'&t='+Date.now()}
up();setInterval(up,2000);
</script></body></html>";
    }
}
