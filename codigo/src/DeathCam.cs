using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace NvsHunting
{
    // 3.11: câmera de morte (pedido de 08/12). Guarda na memória os últimos ~35 s da tela do WoW (4 quadros/s, 960x540, JPEG)
    // usando as capturas que o bot já faz. Quando o personagem morre, grava um vídeo em Vídeos\Nvs Hunting com o Ao vivo,
    // a vida/mana/pet/mob e o risco de cada momento por cima. Guarda as 5 últimas mortes.
    // 4.79 (pedido de 23/12: "a câmera de última morte parece não estar gravando"): são 35 s de IMAGEM, não de relógio. Em 22/12 21:05 o Windows escureceu a tela
    // para pedir permissão a outro programa; o bot ficou 2 min sem ver o WoW, duas vezes, e a primeira imagem da volta jogava fora todas as de antes: a morte ficou
    // sem vídeo. Agora elas ficam, e no lugar do pedaço que falta o vídeo diz por 2 s quanto tempo foi e por quê.
    static class DeathCam
    {
        public const int VW = 960, VH = 540, Fps = 4, KeepSec = 35, KeepFiles = 5;
        const double GapSec = 2; const int GapFrames = 2 * Fps;   // nas 5 mortes de dezembro nunca passou de 0,25 s entre duas imagens
        sealed class Shot { public DateTime At; public byte[] Jpg; public double Film, Gap, Hp, Mana, Pet, Mob; public int Risk; public string Step, Why; }   // Film: segundos de imagem até aqui; Gap: quanto tempo faltou antes desta
        static readonly LinkedList<Shot> ring = new LinkedList<Shot>();
        static readonly object gate = new object();
        static double lastAt, film; static string why;   // em segundos do Stopwatch: quando o Windows acerta a hora, não parece que faltou imagem
        static int busy;
        static ImageCodecInfo jpgCodec;
        static EncoderParameters jpgParams;

        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Nvs Hunting"); } }

        public static string Missed;   // no último vídeo gravado: quanto tempo ficou sem imagem e por quê (null = nada)

        public static string LastVideo
        {
            get
            {
                try
                {
                    if (!Directory.Exists(Folder)) return null;
                    return new DirectoryInfo(Folder).GetFiles("Morte *.*").Where(x => x.Extension == ".mp4" || x.Extension == ".avi")
                        .OrderByDescending(x => x.LastWriteTime).Select(x => x.FullName).FirstOrDefault();
                }
                catch { return null; }
            }
        }

        static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        // o bot vai ficar sem ver o WoW (pausa, outra janela na frente…): se demorar, é este o motivo escrito no vídeo
        public static void Blind(string reason) { if (why == null) why = reason; }

        // a cada Iniciar: só ficam as imagens de antes se o bot parou agora há pouco
        public static void Begin()
        {
            lock (gate) if (Now - lastAt > KeepSec) ring.Clear();
            Blind("Bot parado");
        }

        // chamado a cada captura do bot; guarda no máximo 4 por segundo. Reduz aqui (rápido) e comprime numa linha de fundo.
        public static void Feed(Frame f, Sensors sn, string step, int risk)
        {
            if (f == null || f.W < 640) return;
            double now = Now, gap = now - lastAt;
            if (gap < 1.0 / Fps - 0.015) return;
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;   // a anterior ainda comprimindo: pula este quadro
            lastAt = now; film += gap > GapSec ? 1.0 / Fps : gap;
            string reason = why; why = null;
            int[] small;
            try { small = Shrink(f); }
            catch { busy = 0; return; }
            var s = new Shot { At = DateTime.Now, Film = film, Gap = gap > GapSec ? gap : 0, Why = reason, Hp = sn != null ? sn.Hp : -1, Mana = sn != null ? sn.Mana : -1, Pet = sn != null ? sn.PetHp : -1, Mob = sn != null ? sn.TargetHp : -1, Risk = risk, Step = step ?? "" };
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    s.Jpg = Jpeg(small);
                    lock (gate)
                    {
                        ring.AddLast(s);
                        while (ring.Count > 0 && s.Film - ring.First.Value.Film > KeepSec) ring.RemoveFirst();
                    }
                }
                catch { }
                finally { busy = 0; }
            });
        }

        static int[] Shrink(Frame f)
        {
            var o = new int[VW * VH];
            var xs = new int[VW];
            for (int x = 0; x < VW; x++) xs[x] = Math.Min(f.W - 1, (int)((x + 0.5) * f.W / VW));
            for (int y = 0; y < VH; y++)
            {
                int sy = Math.Min(f.H - 1, (int)((y + 0.5) * f.H / VH)) * f.W, dy = y * VW;
                for (int x = 0; x < VW; x++) o[dy + x] = f.Px[sy + xs[x]] | unchecked((int)0xFF000000);
            }
            return o;
        }

        static byte[] Jpeg(int[] px)
        {
            using (var bmp = ToBitmap(px))
            using (var ms = new MemoryStream())
            {
                if (jpgCodec == null)
                {
                    jpgCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    jpgParams = new EncoderParameters(1); jpgParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L);
                }
                bmp.Save(ms, jpgCodec, jpgParams);
                return ms.ToArray();
            }
        }

        static Bitmap ToBitmap(int[] px)
        {
            var bmp = new Bitmap(VW, VH, PixelFormat.Format32bppArgb);
            var d = bmp.LockBits(new Rectangle(0, 0, VW, VH), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < VH; y++) Marshal.Copy(px, y * VW, d.Scan0 + y * d.Stride, VW);
            bmp.UnlockBits(d);
            return bmp;
        }

        // grava o vídeo da morte num fio separado (não trava o app); done recebe o caminho ou "!erro"
        public static void Save(KeyValuePair<string, LogKind>[] log, string killer, Action<string> done)
        {
            List<Shot> shots;
            lock (gate) shots = ring.ToList();
            if (shots.Count < 4) { if (done != null) done("!Câmera de morte: poucos quadros guardados (o bot tinha acabado de começar)"); return; }
            var t = new Thread(() =>
            {
                string r;
                try { r = Write(shots, log ?? new KeyValuePair<string, LogKind>[0], killer); }
                catch (Exception e) { r = "!Câmera de morte: não consegui gravar o vídeo (" + e.Message + ")"; }
                if (done != null) done(r);
            }) { IsBackground = true, Name = "NvsDeathCam" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        static string Write(List<Shot> shots, KeyValuePair<string, LogKind>[] log, string killer)
        {
            Directory.CreateDirectory(Folder);
            var when = shots[shots.Count - 1].At;
            string baseName = Path.Combine(Folder, "Morte " + when.ToString("dd-MM HH'h'mm'm'ss"));
            // linhas do Ao vivo com a hora
            var lines = new List<KeyValuePair<DateTime, KeyValuePair<string, LogKind>>>();
            foreach (var l in log)
            {
                DateTime tm;
                if (l.Key.Length >= 8 && DateTime.TryParseExact(l.Key.Substring(0, 8), "HH:mm:ss", null, System.Globalization.DateTimeStyles.None, out tm))
                {
                    tm = when.Date + tm.TimeOfDay; if (tm > when.AddMinutes(1)) tm = tm.AddDays(-1);
                    lines.Add(new KeyValuePair<DateTime, KeyValuePair<string, LogKind>>(tm, new KeyValuePair<string, LogKind>(l.Key.Length > 10 ? l.Key.Substring(10) : l.Key, l.Value)));
                }
            }
            // o filme: as imagens e, no lugar de cada pedaço sem imagem, a última vista com o aviso por cima (número negativo = o aviso antes da imagem i)
            var play = new List<int>(); var times = new List<DateTime>(); double at = 0;
            for (int i = 0; i < shots.Count; i++)
            {
                if (i > 0) at += shots[i].Film - shots[i - 1].Film;
                for (int k = 0; i > 0 && shots[i].Gap > 0 && k < GapFrames; k++) { play.Add(-i); times.Add(when.AddSeconds(at)); at += 1.0 / Fps; }
                play.Add(i); times.Add(when.AddSeconds(at));
            }
            var gaps = shots.Skip(1).Where(x => x.Gap > 0).ToList();
            Missed = gaps.Count == 0 ? null : Span(gaps.Sum(x => x.Gap)) + " sem imagem (" + string.Join(", ", gaps.Select(x => x.Why ?? "motivo desconhecido").Distinct().ToArray()) + ")";
            Func<int, int[]> frame = n =>
            {
                bool blind = play[n] < 0; var next = shots[Math.Abs(play[n])]; var s = blind ? shots[-play[n] - 1] : next; var until = blind ? next.At : s.At.AddSeconds(0.5);
                using (var ms = new MemoryStream(s.Jpg))
                using (var src = new Bitmap(ms))
                using (var bmp = new Bitmap(VW, VH, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.DrawImage(src, 0, 0, VW, VH);
                        Overlay(g, s, when, killer, lines.Where(x => x.Key <= until).Select(x => x.Value).ToList());
                        if (blind) GapCard(g, next);
                    }
                    var px = new int[VW * VH];
                    var d = bmp.LockBits(new Rectangle(0, 0, VW, VH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    for (int y = 0; y < VH; y++) Marshal.Copy(d.Scan0 + y * d.Stride, px, y * VW, VW);
                    bmp.UnlockBits(d);
                    return px;
                }
            };
            string path;
            try { path = baseName + ".mp4"; Mp4.Write(path, play.Count, frame, times); }
            catch (Exception e)
            {
                // sem o gravador de vídeo do Windows: AVI (MJPEG), que abre no VLC e na maioria dos players
                try { File.Delete(baseName + ".mp4"); } catch { }
                path = baseName + ".avi";
                Avi.Write(path, play.Count, i => Jpeg(frame(i)));
                Prune();
                return path + "|" + e.Message;
            }
            Prune();
            return path;
        }

        static void Prune()
        {
            try
            {
                var old = new DirectoryInfo(Folder).GetFiles("Morte *.*").Where(x => x.Extension == ".mp4" || x.Extension == ".avi")
                    .OrderByDescending(x => x.LastWriteTime).Skip(KeepFiles).ToList();
                foreach (var f in old) try { f.Delete(); } catch { }
            }
            catch { }
        }

        static readonly Color CText = Color.FromArgb(236, 233, 245), CMuted = Color.FromArgb(141, 135, 163), CFel = Color.FromArgb(61, 220, 132),
            CAmber = Color.FromArgb(245, 185, 66), CRed = Color.FromArgb(239, 90, 90), CBlue = Color.FromArgb(91, 140, 255), CPurple = Color.FromArgb(167, 139, 250);

        static string Span(double secs)
        {
            int s = (int)Math.Round(secs);
            return s < 100 ? s + " s" : s < 3600 ? s / 60 + " min" + (s % 60 > 0 ? " " + s % 60 + " s" : "") : History.Dur(s);
        }

        static void GapCard(Graphics g, Shot next)
        {
            var box = new RectangleF(0, VH / 2 - 100, VW, 104);
            using (var b = new SolidBrush(Color.FromArgb(215, 12, 10, 18))) g.FillRectangle(b, box);
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                using (var f = new Font("Segoe UI", 20f, FontStyle.Bold)) using (var b = new SolidBrush(CAmber)) g.DrawString(next.Why ?? "Sem imagem", f, b, new RectangleF(0, box.Y + 12, VW, 42), center);
                using (var f = new Font("Segoe UI", 13f)) using (var b = new SolidBrush(CText)) g.DrawString(Span(next.Gap) + " sem imagem do jogo", f, b, new RectangleF(0, box.Y + 56, VW, 30), center);
            }
        }

        static void Overlay(Graphics g, Shot s, DateTime death, string killer, List<KeyValuePair<string, LogKind>> lines)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var b = new SolidBrush(Color.FromArgb(170, 12, 10, 18))) g.FillRectangle(b, 0, 0, VW, 26);
            double secs = (s.At - death).TotalSeconds;
            using (var f = new Font("Segoe UI", 10f, FontStyle.Bold)) using (var b = new SolidBrush(CRed))
                g.DrawString("Nvs Hunting · câmera de morte · " + death.ToString("dd/MM HH:mm") + (string.IsNullOrEmpty(killer) ? "" : " · " + killer), f, b, 8, 4);
            using (var f = new Font("Segoe UI", 10f, FontStyle.Bold)) using (var b = new SolidBrush(CText))
            {
                string t = secs >= -0.5 ? "morte" : Span(-secs) + " antes";
                var sz = g.MeasureString(t, f); g.DrawString(t, f, b, VW - 8 - sz.Width, 4);
            }
            const int bandH = 112;
            using (var b = new SolidBrush(Color.FromArgb(190, 12, 10, 18))) g.FillRectangle(b, 0, VH - bandH, VW, bandH);
            // barras
            string[] names = { "Você", "Mana", "Pet", "Mob" };
            double[] vals = { s.Hp, s.Mana, s.Pet, s.Mob };
            Func<double, Color> life = v => v >= 0.5 ? CFel : v >= 0.25 ? CAmber : CRed;
            Color[] cols = { life(s.Hp), CBlue, life(s.Pet), CRed };
            using (var f = new Font("Segoe UI", 8.5f)) using (var fb = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                for (int i = 0; i < 4; i++)
                {
                    float y = VH - bandH + 10 + i * 18;
                    using (var b = new SolidBrush(CMuted)) g.DrawString(names[i], f, b, 10, y);
                    var bar = new RectangleF(52, y + 5, 150, 8);
                    using (var b = new SolidBrush(Color.FromArgb(42, 38, 56))) g.FillRectangle(b, bar);
                    if (vals[i] > 0) using (var b = new SolidBrush(cols[i])) g.FillRectangle(b, bar.X, bar.Y, (float)(bar.Width * Math.Min(1, vals[i])), bar.Height);
                    using (var b = new SolidBrush(CText)) g.DrawString(vals[i] >= 0 ? (int)Math.Round(vals[i] * 100) + "%" : "—", fb, b, 208, y);
                }
            using (var f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            {
                string rt = s.Risk >= 2 ? "Risco alto" : s.Risk == 1 ? "Risco médio" : s.Risk == 0 ? "Risco baixo" : "Fora de luta";
                Color rc = s.Risk >= 2 ? CRed : s.Risk == 1 ? CAmber : s.Risk == 0 ? CFel : CMuted;
                using (var b = new SolidBrush(rc)) g.DrawString(rt, f, b, 10, VH - 26);
            }
            // o que estava fazendo + últimas linhas do Ao vivo
            float x0 = 262;
            using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255))) g.DrawLine(pen, x0 - 10, VH - bandH + 8, x0 - 10, VH - 8);
            var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var f = new Font("Segoe UI", 10f, FontStyle.Bold)) using (var b = new SolidBrush(CText))
                g.DrawString(s.Step, f, b, new RectangleF(x0, VH - bandH + 6, VW - x0 - 10, 20), nowrap);
            var last = lines.Skip(Math.Max(0, lines.Count - 4)).ToList();
            using (var f = new Font("Segoe UI", 8.5f))
                for (int i = 0; i < last.Count; i++)
                {
                    var k = last[i].Value;
                    Color c = k == LogKind.Good ? CFel : k == LogKind.Warn ? CAmber : k == LogKind.Error ? CRed : k == LogKind.Action ? CBlue : CPurple;
                    float y = VH - bandH + 30 + i * 19;
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, x0, y + 6, 6, 6);
                    using (var b = new SolidBrush(i == last.Count - 1 ? CText : CMuted)) g.DrawString(last[i].Key, f, b, new RectangleF(x0 + 12, y, VW - x0 - 22, 18), nowrap);
                }
        }
    }

    // AVI com quadros JPEG (MJPEG) — reserva se o gravador de MP4 do Windows não estiver disponível
    static class Avi
    {
        public static void Write(string path, int n, Func<int, byte[]> jpg)
        {
            int w = DeathCam.VW, h = DeathCam.VH, fps = DeathCam.Fps;
            using (var fs = new FileStream(path, FileMode.Create))
            using (var bw = new BinaryWriter(fs))
            {
                Action<string> fcc = s => bw.Write(System.Text.Encoding.ASCII.GetBytes(s));
                fcc("RIFF"); long riffSize = fs.Position; bw.Write(0); fcc("AVI ");
                fcc("LIST"); long hdrlSize = fs.Position; bw.Write(0); fcc("hdrl");
                fcc("avih"); bw.Write(56);
                bw.Write(1000000 / fps); bw.Write(0); bw.Write(0); bw.Write(0x10);   // us/quadro, bytes/s, padding, AVIF_HASINDEX
                long totalFramesPos = fs.Position; bw.Write(n); bw.Write(0); bw.Write(1); bw.Write(0); bw.Write(w); bw.Write(h);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                fcc("LIST"); long strlSize = fs.Position; bw.Write(0); fcc("strl");
                fcc("strh"); bw.Write(56); fcc("vids"); fcc("MJPG");
                bw.Write(0); bw.Write((short)0); bw.Write((short)0); bw.Write(0);
                bw.Write(1); bw.Write(fps); bw.Write(0); bw.Write(n); bw.Write(0); bw.Write(-1); bw.Write(0);
                bw.Write((short)0); bw.Write((short)0); bw.Write((short)w); bw.Write((short)h);
                fcc("strf"); bw.Write(40);
                bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)24); fcc("MJPG"); bw.Write(w * h * 3);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                Patch(bw, fs, strlSize); Patch(bw, fs, hdrlSize);
                fcc("LIST"); long moviSize = fs.Position; bw.Write(0); fcc("movi");
                long moviStart = fs.Position - 4;
                var idx = new List<KeyValuePair<int, int>>();
                for (int i = 0; i < n; i++)
                {
                    var data = jpg(i);
                    idx.Add(new KeyValuePair<int, int>((int)(fs.Position - moviStart), data.Length));
                    fcc("00dc"); bw.Write(data.Length); bw.Write(data); if ((data.Length & 1) != 0) bw.Write((byte)0);
                }
                Patch(bw, fs, moviSize);
                fcc("idx1"); bw.Write(idx.Count * 16);
                foreach (var e in idx) { fcc("00dc"); bw.Write(0x10); bw.Write(e.Key); bw.Write(e.Value); }
                Patch(bw, fs, riffSize);
            }
        }
        static void Patch(BinaryWriter bw, FileStream fs, long sizePos)
        {
            long end = fs.Position;
            fs.Position = sizePos; bw.Write((int)(end - sizePos - 4)); fs.Position = end;
        }
    }

    // MP4 (H.264) pelo Media Foundation do próprio Windows — sem instalar nada
    static class Mp4
    {
        public static void Write(string path, int n, Func<int, int[]> frame, List<DateTime> times)
        {
            int w = DeathCam.VW, h = DeathCam.VH, fps = DeathCam.Fps;
            Check(MFStartup(0x00020070, 0), "MFStartup");
            try
            {
                IMFSinkWriter wr;
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out wr), "SinkWriter");
                try
                {
                    IMFMediaType outT, inT;
                    Check(MFCreateMediaType(out outT), "MediaType");
                    Check(outT.SetGUID(MT_MAJOR_TYPE, Video), "major");
                    Check(outT.SetGUID(MT_SUBTYPE, H264), "h264");
                    Check(outT.SetUINT32(MT_AVG_BITRATE, 1800000), "bitrate");
                    Check(outT.SetUINT32(MT_INTERLACE_MODE, 2), "interlace");
                    Check(outT.SetUINT64(MT_FRAME_SIZE, ((long)w << 32) | (uint)h), "size");
                    Check(outT.SetUINT64(MT_FRAME_RATE, ((long)fps << 32) | 1), "fps");
                    Check(outT.SetUINT64(MT_PIXEL_ASPECT_RATIO, (1L << 32) | 1), "par");
                    int stream;
                    Check(wr.AddStream(outT, out stream), "AddStream");
                    Check(MFCreateMediaType(out inT), "MediaType2");
                    Check(inT.SetGUID(MT_MAJOR_TYPE, Video), "major2");
                    Check(inT.SetGUID(MT_SUBTYPE, RGB32), "rgb32");
                    Check(inT.SetUINT32(MT_INTERLACE_MODE, 2), "interlace2");
                    Check(inT.SetUINT64(MT_FRAME_SIZE, ((long)w << 32) | (uint)h), "size2");
                    Check(inT.SetUINT64(MT_FRAME_RATE, ((long)fps << 32) | 1), "fps2");
                    Check(inT.SetUINT64(MT_PIXEL_ASPECT_RATIO, (1L << 32) | 1), "par2");
                    Check(inT.SetUINT32(MT_DEFAULT_STRIDE, w * 4), "stride");   // positivo = de cima para baixo
                    Check(wr.SetInputMediaType(stream, inT, IntPtr.Zero), "SetInputMediaType");
                    Check(wr.BeginWriting(), "BeginWriting");
                    long dur = 10000000L / fps, t0 = times[0].Ticks;
                    for (int i = 0; i < n; i++)
                    {
                        var px = frame(i);
                        IMFMediaBuffer buf; IMFSample smp;
                        Check(MFCreateMemoryBuffer(w * h * 4, out buf), "buffer");
                        IntPtr p; int max, cur;
                        Check(buf.Lock(out p, out max, out cur), "lock");
                        Marshal.Copy(px, 0, p, w * h);
                        buf.Unlock();
                        Check(buf.SetCurrentLength(w * h * 4), "len");
                        Check(MFCreateSample(out smp), "sample");
                        Check(smp.AddBuffer(buf), "addbuf");
                        // tempo real de cada quadro (fica no ritmo da vida real mesmo se algum quadro faltou)
                        long ts = Math.Max(i * dur, times[i].Ticks - t0);
                        Check(smp.SetSampleTime(ts), "time");
                        Check(smp.SetSampleDuration(i + 1 < n ? Math.Max(dur / 4, times[i + 1].Ticks - times[i].Ticks) : dur), "dur");
                        Check(wr.WriteSample(stream, smp), "WriteSample");
                        Marshal.ReleaseComObject(smp); Marshal.ReleaseComObject(buf);
                    }
                    Check(wr.Finalize_(), "Finalize");
                }
                finally { Marshal.ReleaseComObject(wr); }
            }
            finally { MFShutdown(); }
        }

        static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " 0x" + hr.ToString("X8")); }

        static readonly Guid MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
            Video = new Guid("73646976-0000-0010-8000-00AA00389B71"), H264 = new Guid("34363248-0000-0010-8000-00AA00389B71"),
            RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");

        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IMFMediaType t);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IMFSample s);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int max, out IMFMediaBuffer b);
        [DllImport("mfreadwrite.dll")] static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr stream, IntPtr attr, out IMFSinkWriter w);

        // Só os métodos usados têm assinatura certa; os outros ocupam o lugar na tabela (a ordem é a do mfobjects.h).
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            [PreserveSig] int GetItem(); [PreserveSig] int GetItemType(); [PreserveSig] int CompareItem(); [PreserveSig] int Compare();
            [PreserveSig] int GetUINT32(); [PreserveSig] int GetUINT64(); [PreserveSig] int GetDouble(); [PreserveSig] int GetGUID();
            [PreserveSig] int GetStringLength(); [PreserveSig] int GetString(); [PreserveSig] int GetAllocatedString(); [PreserveSig] int GetBlobSize();
            [PreserveSig] int GetBlob(); [PreserveSig] int GetAllocatedBlob(); [PreserveSig] int GetUnknown(); [PreserveSig] int SetItem();
            [PreserveSig] int DeleteItem(); [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
            [PreserveSig] int SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
            [PreserveSig] int SetDouble();
            [PreserveSig] int SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            [PreserveSig] int GetItem(); [PreserveSig] int GetItemType(); [PreserveSig] int CompareItem(); [PreserveSig] int Compare();
            [PreserveSig] int GetUINT32(); [PreserveSig] int GetUINT64(); [PreserveSig] int GetDouble(); [PreserveSig] int GetGUID();
            [PreserveSig] int GetStringLength(); [PreserveSig] int GetString(); [PreserveSig] int GetAllocatedString(); [PreserveSig] int GetBlobSize();
            [PreserveSig] int GetBlob(); [PreserveSig] int GetAllocatedBlob(); [PreserveSig] int GetUnknown(); [PreserveSig] int SetItem();
            [PreserveSig] int DeleteItem(); [PreserveSig] int DeleteAllItems(); [PreserveSig] int SetUINT32(); [PreserveSig] int SetUINT64();
            [PreserveSig] int SetDouble(); [PreserveSig] int SetGUID(); [PreserveSig] int SetString(); [PreserveSig] int SetBlob();
            [PreserveSig] int SetUnknown(); [PreserveSig] int LockStore(); [PreserveSig] int UnlockStore(); [PreserveSig] int GetCount();
            [PreserveSig] int GetItemByIndex(); [PreserveSig] int CopyAllItems();
            [PreserveSig] int GetSampleFlags(); [PreserveSig] int SetSampleFlags(); [PreserveSig] int GetSampleTime();
            [PreserveSig] int SetSampleTime(long t);
            [PreserveSig] int GetSampleDuration();
            [PreserveSig] int SetSampleDuration(long d);
            [PreserveSig] int GetBufferCount(); [PreserveSig] int GetBufferByIndex(); [PreserveSig] int ConvertToContiguousBuffer();
            [PreserveSig] int AddBuffer(IMFMediaBuffer b);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr p, out int max, out int cur);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out int len);
            [PreserveSig] int SetCurrentLength(int len);
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSinkWriter
        {
            [PreserveSig] int AddStream(IMFMediaType t, out int stream);
            [PreserveSig] int SetInputMediaType(int stream, IMFMediaType t, IntPtr encParams);
            [PreserveSig] int BeginWriting();
            [PreserveSig] int WriteSample(int stream, IMFSample s);
            [PreserveSig] int SendStreamTick(); [PreserveSig] int PlaceMarker(); [PreserveSig] int NotifyEndOfSegment(); [PreserveSig] int Flush();
            [PreserveSig] int Finalize_();
        }
    }
}
