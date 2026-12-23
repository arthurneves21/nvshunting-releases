using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NvsHunting
{
    // Windows built-in OCR (Windows.Media.Ocr), reached through the WinRT projection of
    // .NET Framework by reflection, so the exe needs no extra files.
    static class WinOcr
    {
        static bool tried, ok;
        static MethodInfo asTask;
        static Type tFile, tMode, tStream, tDecoder, tSoftBmp, tEngine, tResult, tLine;
        static MethodInfo asBuffer, copyFromBuffer; static Type tPixFmt; static volatile bool fastOff; static volatile int fastFails, fastRetryAt;   // 3.16: OCR direto da memória
        public static string Error = "";

        static Type WinRt(string name, string asm)
        {
            return Type.GetType(name + ", " + asm + ", ContentType=WindowsRuntime", true);
        }

        public static bool Available
        {
            get
            {
                lock (typeof(WinOcr))
                {
                    if (tried) return ok;
                    tried = true;
                    try
                    {
                        var rt = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                        var ext = rt.GetType("System.WindowsRuntimeSystemExtensions", true);
                        asTask = ext.GetMethods().First(m => m.Name == "AsTask" && m.GetParameters().Length == 1
                            && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
                        tEngine = WinRt("Windows.Media.Ocr.OcrEngine", "Windows.Foundation");
                        tResult = WinRt("Windows.Media.Ocr.OcrResult", "Windows.Foundation");
                        tLine = WinRt("Windows.Media.Ocr.OcrLine", "Windows.Foundation");
                        tFile = WinRt("Windows.Storage.StorageFile", "Windows.Storage");
                        tMode = WinRt("Windows.Storage.FileAccessMode", "Windows.Storage");
                        tStream = WinRt("Windows.Storage.Streams.IRandomAccessStream", "Windows.Storage.Streams");
                        tDecoder = WinRt("Windows.Graphics.Imaging.BitmapDecoder", "Windows.Graphics");
                        tSoftBmp = WinRt("Windows.Graphics.Imaging.SoftwareBitmap", "Windows.Graphics");
                        try
                        {
                            var bx = rt.GetType("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions", true);
                            asBuffer = bx.GetMethod("AsBuffer", new[] { typeof(byte[]) });
                            tPixFmt = WinRt("Windows.Graphics.Imaging.BitmapPixelFormat", "Windows.Graphics");
                            var tBuf = WinRt("Windows.Storage.Streams.IBuffer", "Windows.Storage.Streams");
                            copyFromBuffer = tSoftBmp.GetMethod("CreateCopyFromBuffer", new[] { tBuf, tPixFmt, typeof(int), typeof(int) });
                            if (asBuffer == null || copyFromBuffer == null) fastOff = true;
                        }
                        catch { fastOff = true; }
                        var first = NewEngine();
                        if (first == null) throw new Exception("nenhum idioma de OCR instalado no Windows");
                        engines.Push(first);
                        ok = true;
                    }
                    catch (Exception e) { Error = (e.InnerException ?? e).Message; ok = false; }
                    return ok;
                }
            }
        }

        // 4.58 (Regra 50; 9 "Erro passageiro (… em Await)" de 12 a 19/12, 8 deles no meio do loot): depois de cada mob o EXP é lido num fio e o loot em
        // outro, e o leitor do Windows só faz uma leitura por vez ("Another RecognizeAsync operation is already running!"). A colisão desligava o jeito
        // rápido por 1 min e, repetida, o erro largava o loot no meio. Agora cada leitura usa um leitor só dela (criar um custa menos de 1 ms).
        static readonly Stack<object> engines = new Stack<object>();
        static object NewEngine() { return tEngine.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null); }
        static object Recognize(object softBitmap)
        {
            object en = null;
            lock (engines) if (engines.Count > 0) en = engines.Pop();
            if (en == null) en = NewEngine();
            var res = Await(tEngine.GetMethod("RecognizeAsync").Invoke(en, new[] { softBitmap }), tResult);
            lock (engines) engines.Push(en);   // com erro ou demora ele não volta: o próximo usa outro
            return res;
        }

        static object Await(object op, Type result)
        {
            var task = (Task)asTask.MakeGenericMethod(result).Invoke(null, new[] { op });
            if (!task.Wait(5000)) throw new TimeoutException("OCR demorou demais");
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        public static List<string> Lines(Bitmap bmp)
        {
            var lines = new List<string>();
            if (!Available) return lines;
            // 3.16 (pedido de 08/12: "leitura rápida"): a imagem vai direto da memória para o OCR (antes: PNG no disco →
            // abrir o arquivo → decodificar). Se falhar, volta para o jeito antigo.
            // 4.30: uma demora passageira não desliga mais o jeito rápido até fechar o app — tenta de novo em 1 min (5 falhas
            // seguidas = não funciona neste PC, aí sim desliga).
            if (!fastOff && (fastFails == 0 || Environment.TickCount - fastRetryAt >= 0))
            {
                try
                {
                    var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    var bytes = new byte[bmp.Width * bmp.Height * 4];
                    for (int y = 0; y < bmp.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * bmp.Width * 4, bmp.Width * 4);
                    bmp.UnlockBits(data);
                    var buf = asBuffer.Invoke(null, new object[] { bytes });
                    var sbm = copyFromBuffer.Invoke(null, new[] { buf, Enum.ToObject(tPixFmt, 87), bmp.Width, bmp.Height });   // Bgra8
                    var res0 = Recognize(sbm);
                    foreach (var l in (IEnumerable)tResult.GetProperty("Lines").GetValue(res0, null)) lines.Add((string)tLine.GetProperty("Text").GetValue(l, null));
                    var dd = sbm as IDisposable; if (dd != null) dd.Dispose();
                    fastFails = 0;
                    return lines;
                }
                catch (Exception e) { fastRetryAt = Environment.TickCount + 60000; int nf = fastFails + 1; fastFails = nf; if (nf >= 5) fastOff = true; lines.Clear(); Error = "OCR rápido indisponível: " + (e.InnerException ?? e).Message; }
            }
            string path = Path.Combine(Path.GetTempPath(), "nvshunting_ocr_" + System.Threading.Thread.CurrentThread.ManagedThreadId + ".png");
            object stream = null;
            try
            {
                bmp.Save(path, ImageFormat.Png);
                var file = Await(tFile.GetMethod("GetFileFromPathAsync").Invoke(null, new object[] { path }), tFile);
                stream = Await(tFile.GetMethod("OpenAsync", new[] { tMode }).Invoke(file, new[] { Enum.ToObject(tMode, 0) }), tStream);
                var dec = Await(tDecoder.GetMethod("CreateAsync", new[] { tStream }).Invoke(null, new[] { stream }), tDecoder);
                var sb = Await(tDecoder.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes).Invoke(dec, null), tSoftBmp);
                var res = Recognize(sb);
                var ls = (IEnumerable)tResult.GetProperty("Lines").GetValue(res, null);
                foreach (var l in ls) lines.Add((string)tLine.GetProperty("Text").GetValue(l, null));
                var d = sb as IDisposable; if (d != null) d.Dispose();
            }
            // 4.59 (Regra 54): este caminho (o de reserva) ainda soltava o erro, e quem lia o loot ou o EXP largava o serviço no meio
            catch (Exception e) { lines.Clear(); Error = "OCR: " + (e.InnerException ?? e).Message; }
            finally
            {
                var d = stream as IDisposable; if (d != null) d.Dispose();
                try { File.Delete(path); } catch { }
            }
            return lines;
        }

        // Renders the pixels selected by `keep` as dark text on white, upscaled.
        public static Bitmap Prepare(Frame f, Rectangle r, Func<int, double> ink, int scale, Func<int, int, bool> ground = null)   // ground(x, y) = esse ponto é chão, não letra
        {
            using (var small = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb))
            {
                // 3.16: escreve os pixels de uma vez (SetPixel um por um era lento)
                var px = new int[r.Width * r.Height];
                for (int y = 0; y < r.Height; y++)
                    for (int x = 0; x < r.Width; x++)
                    {
                        double a = ground != null && ground(r.X + x, r.Y + y) ? 0 : Math.Max(0, Math.Min(1, ink(f.Get(r.X + x, r.Y + y))));
                        int v = (int)Math.Round(255 * (1 - a));
                        px[y * r.Width + x] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;
                    }
                var sd = small.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < r.Height; y++) Marshal.Copy(px, y * r.Width, sd.Scan0 + y * sd.Stride, r.Width);
                small.UnlockBits(sd);
                int pad = 12;
                var big = new Bitmap(r.Width * scale + 2 * pad, r.Height * scale + 2 * pad, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(big))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(small, new Rectangle(pad, pad, r.Width * scale, r.Height * scale));
                }
                return big;
            }
        }
    }

    public struct MapPos
    {
        public double X, Y;
        public MapPos(double x, double y) { X = x; Y = y; }
        public double Dist(MapPos o) { return Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y)); }
        public override string ToString() { return X.ToString("0.0", CultureInfo.InvariantCulture) + ", " + Y.ToString("0.0", CultureInfo.InvariantCulture); }
    }

    static class GameText
    {
        static readonly Regex CoordRx = new Regex(@"(\d{1,3})\s*[\.,]\s*(\d)\D{1,4}?(\d{1,3})\s*[\.,]\s*(\d)");

        public static MapPos? ParseCoords(string s)
        {
            s = s.Replace('O', '0').Replace('o', '0').Replace('l', '1').Replace('I', '1').Replace('|', '1')
                 .Replace('S', '5').Replace('s', '5').Replace('B', '8').Replace('Z', '2').Replace('z', '2').Replace('g', '9').Replace('q', '9');
            var m = CoordRx.Match(s);
            if (!m.Success)
            {
                // 1.85: o OCR às vezes come os pontos ("429 527", "42.952.7"): só os dígitos, 6 = "dd d dd d"
                var d = Regex.Replace(s, @"\D", "");
                if (d.Length == 6) return Check(int.Parse(d.Substring(0, 2)) + (d[2] - '0') / 10.0, int.Parse(d.Substring(3, 2)) + (d[5] - '0') / 10.0);
                return null;
            }
            double x = int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) / 10.0;
            double y = int.Parse(m.Groups[3].Value) + int.Parse(m.Groups[4].Value) / 10.0;
            return Check(x, y);
        }
        static MapPos? Check(double x, double y) { return x > 100 || y > 100 ? (MapPos?)null : new MapPos(x, y); }

        // 1.92: número branco no canto de baixo à direita de um botão da barra (ex.: fragmentos de alma em cima do
        // "Evocar Súcubo"). -1 = não deu para ler (sem número ou sem OCR).
        public static int ReadButtonCount(Frame f, double refX, double refY)
        {
            if (f == null || !WinOcr.Available || double.IsNaN(refX) || double.IsNaN(refY)) return -1;
            int cx = f.X(refX, Anchor.Center), cy = f.Y(refY), h = Math.Max(6, f.L(Ref.IconSize) / 2);
            var r = Rectangle.FromLTRB(cx - h / 2 - 2, cy - 1, cx + h + 3, cy + h + 4);   // 2.17: mais largo à esquerda — "15" (2 dígitos) no a-3, foto de 08/12
            r.Intersect(new Rectangle(0, 0, f.W, f.H));
            if (r.Width < 6 || r.Height < 6) return -1;
            // 3.20: bug de 08/12 "está puxando 15 almas, em vez de 14": o OCR às vezes perde o "1" do "14" e lê "4" —
            // e com 4 ele drenava mais uma. Agora lê com os 3 cortes de cor e fica com o MAIOR número (perder um dígito
            // é o erro comum; inventar um não).
            int best = -1;
            foreach (int thr in new[] { 175, 135, 205 })
            {
                using (var bmp = WinOcr.Prepare(f, r, c => (Math.Min(Frame.R(c), Math.Min(Frame.G(c), Frame.B(c))) - thr) / 50.0, 6))
                    foreach (var line in WinOcr.Lines(bmp))
                    {
                        string t = line.Replace('O', '0').Replace('o', '0').Replace('l', '1').Replace('I', '1').Replace('|', '1').Replace('S', '5').Replace('b', '6');   // 3.54: "16" com o 6 lido como "b"
                        t = Regex.Replace(t, "[^0-9]", "");
                        int n;
                        if (t.Length >= 1 && t.Length <= 2 && int.TryParse(t, out n) && n <= 40 && n > best) best = n;
                    }
                if (best >= 10) break;   // já tem os 2 dígitos
            }
            return best;
        }

        // 1.93: lê o aviso de perda de controle ("Silenciado" dourado + "1,9 segundos" branco). kind: "silence", "hard"
        // (atordoado, medo, etc.: não faz nada), "root" (preso no lugar), "disarm" ou "" (não entendeu). secs = -1 sem número.
        public static string ReadLoc(Frame f, Rectangle box, out double secs)
        {
            secs = -1;
            if (f == null || !WinOcr.Available || box.Width < 20 || box.Height < 8) return "";
            var sb = new StringBuilder();
            using (var bmp = WinOcr.Prepare(f, box, c => (Math.Max(Frame.R(c), Frame.G(c)) - 120) / 80.0, 3))
                foreach (var line in WinOcr.Lines(bmp)) sb.Append(line).Append(' ');
            return ParseLoc(sb.ToString(), out secs);
        }

        // 4.79 (Regra 4): o texto do aviso da tela de login. A janelinha fica no meio da altura da tela, com o botão embaixo: o alto dela está à mesma distância do meio que o fim
        public static string ReadNotice(Frame f, Rectangle button)
        {
            if (f == null || !WinOcr.Available || button.Width < 20) return "";
            int cy = button.Top + button.Height / 2, top = f.H - cy - f.L(Ref.NoticeEdge) + f.L(6), x0 = f.X(Ref.NoticeX0, Anchor.Center), x1 = f.X(Ref.NoticeX1, Anchor.Center);
            var r = Rectangle.FromLTRB(x0, top, x1, button.Top - f.L(4)); r.Intersect(new Rectangle(0, 0, f.W, f.H));
            if (r.Width < 40 || r.Height < 8) return "";
            using (var bmp = WinOcr.Prepare(f, r, c => (Math.Max(Frame.R(c), Frame.G(c)) - 120) / 80.0, 3)) return string.Join(" ", WinOcr.Lines(bmp).ToArray()).Trim();
        }

        public static string ParseLoc(string text, out double secs)
        {
            secs = -1;
            string t = (text ?? "").ToLowerInvariant();
            var m = Regex.Match(t, @"(\d+(?:[.,]\d+)?)\s*(?:seg|s\b)");
            if (m.Success) { double v; if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) secs = v; }
            if (Regex.IsMatch(t, "silenciad|silêncio|silencio")) return "silence";
            if (Regex.IsMatch(t, "enraizad|imobilizad|preso")) return "root";
            if (Regex.IsMatch(t, "desarmad")) return "disarm";
            if (Regex.IsMatch(t, "atordoad|paralisad|incapacitad|desorientad|amedrontad|aterroriz|medo|horroriz|fugindo|dormindo|adormecid|congelad|enfeitiçad|enfeiticad|banid|polimorf|seduzid|possuíd|possuid|controlad|derrubad|sem controle")) return "hard";
            return "";
        }

        // Coordinates text under the minimap (light text).
        public static MapPos? ReadCoords(Frame f)
        {
            // 1.86: primeiro o farol do addon NvsBeacon (cor exata, sem OCR); o texto do minimapa fica de reserva
            MapPos bp; double bf;
            if (Beacon.Read(f, out bp, out bf)) { lastGood = bp; lastGoodAt = DateTime.Now; return bp; }
            // 2.13: leitor próprio do texto do minimapa (não depende do OCR do Windows)
            var own = CoordReader.Read(f);
            if (own.HasValue) return Sane(own);
            if (f == null || !WinOcr.Available) return null;
            var r = Rectangle.FromLTRB(f.X(Ref.CoordX0, Anchor.Right), f.Y(Ref.CoordY0), f.X(Ref.CoordX1, Anchor.Right), f.Y(Ref.CoordY1));
            // 1.85: se a 1ª leitura falha, tenta outro corte de cor e outro tamanho (fundo claro do mapa atrapalha)
            // 2.08: 4ª tentativa com um corte mais justo (sem a borda de bronze do minimapa em cima: print de 07/12, texto em y 217–226)
            var rTight = Rectangle.FromLTRB(r.Left, f.Y(Ref.CoordY0 + 4), r.Right, r.Bottom);
            int[][] tries = { new[] { 70, 4, 0 }, new[] { 110, 5, 0 }, new[] { 50, 3, 0 }, new[] { 120, 6, 1 } };
            foreach (var t in tries)
            {
                int thr = t[0];
                if (t[2] == 1) r = rTight;
                using (var bmp = WinOcr.Prepare(f, r, c =>
                {
                    int mn = Math.Min(Frame.R(c), Math.Min(Frame.G(c), Frame.B(c)));
                    return (mn - thr) / 110.0;
                }, t[1]))
                {
                    foreach (var line in WinOcr.Lines(bmp))
                    {
                        var p = ParseCoords(line.Replace(" ", ""));
                        if (p == null) p = ParseCoords(line);
                        if (p != null) return Sane(p);
                    }
                }
            }
            return null;
        }

        // 3.57: 10/12 23:51:02 "Parei a 40,6 do ponto inicial" — a seta da borda do minimapa ficou em cima do texto e escondeu o
        // "4" de "49.2" (leu 9.2). Leitura do minimapa que pula mais de 3 do último bom em menos de 15 s é descartada.
        static MapPos lastGood; static DateTime lastGoodAt = DateTime.MinValue;
        static MapPos? Sane(MapPos? p)
        {
            if (!p.HasValue) return null;
            if ((DateTime.Now - lastGoodAt).TotalSeconds < 15 && p.Value.Dist(lastGood) > 3) return null;
            lastGood = p.Value; lastGoodAt = DateTime.Now;
            return p;
        }

        // 4.66 (Regra 74): aceita um espaço no meio do número ("9 9 de experiência" virava 9) e o "ri" lido como "n" ("expenéncta": a linha era jogada fora).
        // 4.72 (Regra 94): e a letra antes do "per" trocada ("216 de ekperiênch", simulador 22/12) — com a tela parada (atordoado) a leitura sai igual até desistir
        static readonly Regex XpRx = new Regex(@"(\d(?:[\d\. ]*\d)?)\s*(de\s*)?\w{1,2}pe[rn]", RegexOptions.IgnoreCase), XpWordRx = new Regex(@"\wpe[rn]", RegexOptions.IgnoreCase);

        public static int ParseXp(string line)
        {
            var m = XpRx.Match(line);
            if (!m.Success) return 0;
            int v; return int.TryParse(m.Groups[1].Value.Replace(".", "").Replace(" ", ""), out v) ? v : 0;
        }

        // As linhas do chat da fileira fromRow (contada do topo dele) para baixo, prontas para o leitor do Windows; -1 = o chat inteiro.
        // 4.72 (Regra 94): com uma linha nova só, a imagem era uma tira de 25 px, e em tira fina ele trocava dígito ("341" no lugar de 141: é de onde vinham
        // os EXP que mob nenhum dá) ou não devolvia nada. Vão junto 45 px em branco no lugar das linhas de cima: nas fotos dele, 871 recortes certos em 871
        // (sem eles, 866; com 12, 20 ou 60 px, 867).
        static Bitmap ChatImage(Frame f, int fromRow, Func<int, double> ink)
        {
            var r = ChatRect(f); var ground = ChatGround(f);
            if (fromRow <= 0) return WinOcr.Prepare(f, r, ink, 3, ground);
            int top = r.Top + Math.Min(fromRow, r.Height - 8);
            return WinOcr.Prepare(f, Rectangle.FromLTRB(r.Left, top - f.L(45), r.Right, r.Bottom), ink, 3, (x, y) => y < top || ground != null && ground(x, y));
        }

        // Experience lines of the combat-log chat (purple/blue text), top to bottom.
        public static List<string> ReadXpLines(Frame f) { return ReadXpLines(f, -1); }

        // fromRow >= 0: only the chat rows from that offset (relative to the chat top) down to the bottom.
        public static List<string> ReadXpLines(Frame f, int fromRow)
        {
            var res = new List<string>();
            if (f == null || !WinOcr.Available) return res;
            using (var bmp = ChatImage(f, fromRow, c =>
            {
                int rr = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                if (b < 70) return 0;                       // XP lines are purple-blue (~120,115,205)
                return (b - Math.Max(rr, g) - 30) / 50.0 * Lilac(rr, g);   // 4.66: 30/50 leu todas as linhas em 79 fotos (noite e dia); com 15/55 faltava 1 em cada 5
            }))
            {
                foreach (var line in WinOcr.Lines(bmp))
                    if (XpWordRx.IsMatch(line)) res.Add(line);
            }
            return res;
        }

        // Tinta do "EXP: 139" roxo que sobe em cima do personagem (≈145,0,125): vermelho e azul altos, verde quase zero.
        public static double FloatXpInk(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            if (g > 45 || r < 80 || b < 70) return 0;
            return (Math.Min(r, b) - 2 * g - 50) / 40.0;
        }

        // 1.83: nome do alvo (letras douradas na faixa vermelha do quadro do alvo)
        static double NameInk(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            if (r <= 150 || g <= 110) return 0;
            return (Math.Min(r, g * 1.15) - b - 60) / 60.0;
        }
        public static string ReadTargetName(Frame f)
        {
            if (f == null || !WinOcr.Available) return null;
            // 4.72 (Regra 96): às vezes o leitor devolve só uma palavra ("Espancador", 35 de 97 fotos na Selva Maleva): aí lê de novo com outro aumento,
            // até sair o nome com duas; se não sair, fica com o mais comprido
            string best = null;
            foreach (int zoom in new[] { 3, 2, 4 })
            {
                string t = TargetNameAt(f, zoom); if (t != null && t.IndexOf(' ') > 0) return t;
                if (t != null && (best == null || t.Length > best.Length)) best = t;
            }
            return best;
        }
        static string TargetNameAt(Frame f, int zoom)
        {
            var r = Rectangle.FromLTRB(f.X(Ref.TargetNameX0, Anchor.Center), f.Y(Ref.TargetNameY0), f.X(Ref.TargetNameX1, Anchor.Center), f.Y(Ref.TargetNameY1));
            using (var bmp = WinOcr.Prepare(f, r, NameInk, zoom))
                foreach (var line in WinOcr.Lines(bmp))
                {
                    var t = System.Text.RegularExpressions.Regex.Replace(line, @"[^\p{L}\s'\-]", "").Trim();
                    if (t.Length >= 3) return t;
                }
            return null;
        }

        // Lê o "EXP: N" da tela (0 = não está lá). Só aceita linha com "XP"/"EX" (o roxo pode ser feitiço de sombra).
        public static int ReadFloatXp(Frame f)
        {
            if (f == null || !WinOcr.Available) return 0;
            var r = Rectangle.FromLTRB(f.X(Ref.FloatXpX0, Anchor.Center), f.Y(Ref.FloatXpY0), f.X(Ref.FloatXpX1, Anchor.Center), f.Y(Ref.FloatXpY1));
            int ink = 0;
            for (int y = r.Top; y < r.Bottom; y += 2)
                for (int x = r.Left; x < r.Right; x += 2)
                    if (FloatXpInk(f.Get(x, y)) > 0.5) ink++;
            if (ink < 40) return 0;                                   // nada roxo grande na tela: nem chama o OCR
            using (var bmp = WinOcr.Prepare(f, r, FloatXpInk, 1))
                foreach (var line in WinOcr.Lines(bmp))
                { int n = ParseFloatXp(line); if (n > 0) return n; }
            return 0;
        }
        public static int ParseFloatXp(string line)
        {
            string u = (line ?? "").ToUpperInvariant().Replace(" ", "");
            int i = u.IndexOf("XP"), n; if (i < 0) i = u.IndexOf("EX");
            if (i < 0) return 0;
            // 4.66 (Regra 74): o 0 do fim às vezes vem como "()" ("19()" virava 19), e só vale ponto de milhar ("205.0" virava 2050)
            var m = System.Text.RegularExpressions.Regex.Match(u.Substring(i).Replace("()", "0"), @"(\d{1,3}(?:[\.,]\d{3})+(?!\d)|\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value.Replace(".", "").Replace(",", ""), out n) && n > 0 && n < 1000000 ? n : 0;
        }

        // Só o começo das linhas do chat (rolagem e cor do saque), longe de onde aparece a dica do WoW.
        public static Rectangle ChatInkRect(Frame f)
        {
            var r = ChatRect(f);
            return Rectangle.FromLTRB(r.Left, r.Top, Math.Min(r.Right, f.X(Ref.ChatInkX1, Anchor.Right)), Math.Min(r.Bottom, f.Y(Ref.ChatInkY1)));
        }

        public static Rectangle ChatRect(Frame f)
        {
            return Rectangle.FromLTRB(f.X(Ref.ChatX0, Anchor.Right), f.Y(Ref.ChatY0), f.X(Ref.ChatX1, Anchor.Right), Math.Min(f.H, f.Y(Ref.ChatY1)));
        }

        // Letras do chat, uma fileira de bool por linha de pixels.
        // 4.64 (Regra 65): por COR, não por brilho. Com "brilho > 115" a areia atrás do chat transparente contava como letra (92–97% da
        // área nas fotos do deserto) e a grama que mexe atrás dele mudava o mapa: parecia linha nova. Medido nas fotos: verde do saque
        // (0,150,0), lilás da EXP (105,105,235), amarelo do dinheiro (190,190,0), item branco/cinza (157,157,157) — a areia (150,112,83)
        // e a grama (26,54,10) não passam em nenhuma.
        public static bool[][] ChatInk(Frame f)
        {
            if (f == null) return null;
            var r = ChatInkRect(f); var ground = ChatGround(f);
            var m = new bool[r.Height][];
            for (int y = 0; y < r.Height; y++)
            {
                m[y] = new bool[r.Width];
                for (int x = 0; x < r.Width; x++) m[y][x] = ChatLetter(f.Get(r.X + x, r.Y + y)) && (ground == null || !ground(r.X + x, r.Y + y));
            }
            return m;
        }

        // 4.69 (Regra 86): o chat é transparente, e chão da cor de uma letra (neve = branco) passava inteiro por letra: o loot entrava no chat e o bot não via.
        // O traço da letra tem 1 a 3 px: em 460 fotos dele, 4 linhas seguidas cheias da mesma cor nunca passam de 5 px de largura (10 no vídeo comprimido).
        // Trecho maciço de 16 x 4 px é chão ou uma barra atrás do chat: ele e o que estiver colado nele, da mesma cor, não contam como letra.
        // Devolve quem diz se o ponto (x, y) da tela é chão; null = não há nada assim (quase sempre).
        static Func<int, int, bool> ChatGround(Frame f)
        {
            var r = ChatRect(f); int w = r.Width, h = r.Height, wide = f.L(16), high = f.L(4);
            var kind = new byte[w * h]; var tall = new int[w]; Stack<int> todo = null; bool[] off = null;
            for (int y = 0; y < h; y++)
                for (int x = 0, run = 0; x < w; x++)
                {
                    int i = y * w + x; byte k = kind[i] = InkKind(f.Get(r.X + x, r.Y + y));
                    tall[x] = k == 0 ? 0 : y > 0 && kind[i - w] == k ? tall[x] + 1 : 1;
                    run = tall[x] < high ? 0 : x > 0 && run > 0 && kind[i - 1] == k ? run + 1 : 1;
                    if (run < wide) continue;
                    if (off == null) { off = new bool[w * h]; todo = new Stack<int>(); }
                    if (!off[i]) { off[i] = true; todo.Push(i); }
                }
            if (off == null) return null;
            while (todo.Count > 0)
            {
                int i = todo.Pop(), x = i % w;
                if (x > 0) Spread(kind, off, todo, i, i - 1);
                if (x < w - 1) Spread(kind, off, todo, i, i + 1);
                if (i >= w) Spread(kind, off, todo, i, i - w);
                if (i < w * h - w) Spread(kind, off, todo, i, i + w);
            }
            return (x, y) => r.Contains(x, y) && off[(y - r.Y) * w + x - r.X];
        }
        static void Spread(byte[] kind, bool[] off, Stack<int> todo, int from, int to)
        {
            if (off[to] || kind[to] != kind[from]) return;
            off[to] = true; todo.Push(to);
        }
        // cor de letra do chat: 1 amarelo, 2 verde, 3 branco/cinza, 4 lilás/azul; 0 = nenhuma
        static byte InkKind(int c)
        {
            double yellow, green, white, blue; ChatInks(c, out yellow, out green, out white, out blue);
            double m = Math.Max(Math.Max(yellow, green), Math.Max(white, blue));
            return (byte)(m <= 0.1 ? 0 : m == yellow ? 1 : m == green ? 2 : m == white ? 3 : 4);
        }

        static bool ChatLetter(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c), lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
            return g - Math.Max(r, b) >= 60 || (b - Math.Max(r, g) >= 60 && (r <= 30 || Lilac(r, g) > 0.5)) || ChatYellow(c) || (lo >= 125 && hi - lo <= 25);
        }

        // 4.66 (Regra 75): a letra da EXP é lilás (o verde passa do vermelho em 17 no máximo). De noite, a areia iluminada atrás do chat transparente
        // é azul puxando para o verde (48,96,160: 32 a 49 a mais) e passava por letra: "183 de experiência" saía "me experiênci".
        // Item raro (0,112,221) não tem vermelho: quem precisa dele olha o r <= 30.
        static double Lilac(int r, int g) { return Math.Max(0, Math.Min(1, (30 - (g - r)) / 10.0)); }

        static bool ChatYellow(int c) { return Frame.R(c) > 140 && Frame.G(c) > 140 && Frame.B(c) < 70; }

        // Pontos claros na área do chat (só a Checagem do começo usa: chat apagado ou em outro lugar).
        public static int ChatLit(Frame f)
        {
            if (f == null) return 0;
            var r = ChatRect(f); int n = 0, x1 = Math.Min(r.Right, f.X(Ref.ChatInkX1, Anchor.Right));
            for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < x1; x++) { int c = f.Get(x, y); if (Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))) > 115) n++; }
            return n;
        }

        public static int InkCount(bool[][] m)
        {
            int n = 0; if (m == null) return 0;
            foreach (var row in m) foreach (var v in row) if (v) n++;
            return n;
        }

        // Quantas fileiras de pixels o chat subiu entre "before" e "now".
        //  0 = não entrou nada; -1 = o chat estava vazio: tudo o que está nele agora é novo; -2 = não parece com o de antes (coberto,
        //  ou as linhas trocaram todas): não dá para saber o que entrou.
        // Funciona mesmo quando toda linha diz a mesma coisa ("... morre, você ganha 83 de experiência").
        // 4.64 (Regra 65, vídeo de 17/12: 8:27:29, 8:49:05, 9:25:45 e 10:22:08 "Loot pego" sem nada ter entrado): antes somava toda diferença
        // entre as duas fotos e, se "nada mudou" passasse de 3%, devolvia -1 = "tudo é novo" — bastava o fundo mexer ou uma linha velha
        // sumir (o WoW apaga cada linha depois de um tempo). Agora conta só LETRA DE AGORA que não estava lá antes, e vale o melhor encaixe.
        public static int ChatScroll(bool[][] before, bool[][] now, out double cost0)
        {
            cost0 = 1;
            if (before == null || now == null || before.Length != now.Length || before.Length < 30) return -1;
            if (InkCount(before) < 40) return -1;
            int h = now.Length; double best = 0.25;                // mais de 1/4 das letras sem par = não é esse o encaixe
            var cost = new double[h]; var ink = new int[h][];
            for (int y = 0; y < h; y++) { var l = new List<int>(); for (int x = 0; x < now[y].Length; x++) if (now[y][x]) l.Add(x); ink[y] = l.ToArray(); }
            for (int s = 0; s < h; s++)
            {
                int all = 0, fresh = 0; cost[s] = 1;
                for (int y = 0; y + s < h; y++)
                {
                    var b = before[y + s]; all += ink[y].Length;
                    foreach (int x in ink[y]) if (x >= b.Length || !b[x]) fresh++;
                }
                if (all < 40) continue;                             // quase sem letra nesse encaixe: não prova nada
                cost[s] = (double)fresh / all;
                if (cost[s] < best) best = cost[s];
            }
            cost0 = cost[0];
            if (best >= 0.25) return -2;
            // empate = o MENOR deslocamento: num deslocamento grande só a linha de cima fica para comparar, e "Corredor morre, você ganha 192"
            // encaixa em qualquer outra linha parecida (vídeo de 17/12: em 8 das 152 mortes davam 3 linhas novas sem nada ter entrado).
            // Até 0,10 é a mesma linha (nas fotos dele a mesma linha com outro fundo deixa até 0,07; dois saques diferentes, 0,17 ou mais).
            double same = Math.Max(0.10, best + 0.05);
            for (int s = 0; s < h; s++) if (cost[s] <= same) return s;
            return -2;
        }

        // Yellow loot lines of the combat-log chat ("Você saqueia ...", "Você recebe saque: ...").
        // fromRow > 0: só as linhas do chat dessa fileira para baixo (as que acabaram de entrar).
        public static List<string> ReadLootLines(Frame f) { return ReadLootLines(f, -1); }
        public static List<string> ReadLootLines(Frame f, int fromRow)
        {
            var res = new List<string>();
            if (f == null || !WinOcr.Available) return res;
            using (var bmp = ChatImage(f, fromRow, c =>
            {
                int rr = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                if (Math.Min(rr, g) < 110) return 0;              // loot lines are yellow (~225,230,120)
                return (Math.Min(rr, g) - b - 30) / 60.0;
            }))
            {
                foreach (var line in WinOcr.Lines(bmp))
                    if (line.IndexOf("saque", StringComparison.OrdinalIgnoreCase) >= 0) res.Add(line);
            }
            return res;
        }

        // Red error message at the top centre of the screen.
        public static string ReadErrorText(Frame f)
        {
            if (f == null || !WinOcr.Available) return "";
            var r = Rectangle.FromLTRB(f.X(700, Anchor.Center), f.Y(108), f.X(1220, Anchor.Center), f.Y(152));
            using (var bmp = WinOcr.Prepare(f, r, c =>
            {
                int rr = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                return rr < 120 ? 0 : (rr - Math.Max(g, b) - 60) / 60.0;   // texto vermelho
            }, 3))
                return string.Join(" ", WinOcr.Lines(bmp)).Trim();
        }

        // Pixels com cor de saque no chat a partir de uma linha: amarelo das moedas (~190,190,0) e verde de
        // "Você recebe o saque:" (~50,155,50) — medidos no print de 29/11.
        // 4.64 (Regra 65): "Você cria: [Estilhaço de Alma]" (Drenar Alma) tem o mesmo verde e contava como loot. Ele acaba em x = 1498;
        // "Você recebe o saque:" vai até 1553 — o verde só conta depois de onde o "Você cria:" termina.
        public static int LootInk(Frame f, int fromRow)
        {
            var r = ChatInkRect(f); var ground = ChatGround(f);
            int n = 0, x0 = f.X(Ref.ChatLootX, Anchor.Right) - r.X;
            for (int y = Math.Max(0, fromRow); y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    int c = f.Get(r.X + x, r.Y + y), R = Frame.R(c), G = Frame.G(c), B = Frame.B(c);
                    if ((ChatYellow(c) || (x >= x0 && G > 130 && R < 115 && B < 115 && G > R + 50)) && (ground == null || !ground(r.X + x, r.Y + y))) n++;
                }
            return n;
        }

        // Todas as linhas de texto do chat a partir de uma linha de pixels (qualquer cor clara).
        public static List<string> ReadChatLines(Frame f, int fromRow)
        {
            var res = new List<string>();
            if (f == null || !WinOcr.Available) return res;
            using (var bmp = ChatImage(f, fromRow, ChatTextInk))
                res.AddRange(WinOcr.Lines(bmp));
            return res;
        }

        // Tinta das letras do chat por COR (06/12: "o loot sempre contabiliza errado"). Antes era só "brilho > 90", e o
        // verde escuro de "Você recebe o saque:" (0,140,0) saía fraquinho (0,55) enquanto a grama atrás do chat
        // transparente (~90,110,40) virava sujeira (0,2). Agora cada cor de texto do chat tem a sua regra:
        // amarelo do dinheiro (200,200,0), verde do saque (0,140,0), branco do item, azul-lilás da EXP (85,85,200);
        // a grama/terra não passa em nenhuma (medido no print de 05/12).
        // 4.64 (Regra 66): em cima da areia clara a letra verde é mais fina e saía cortada ("Vooê reoeoe o saqJe"): 1 de 8 linhas de saque lida
        // nas fotos do deserto, e o "Saque: N item(ns)" só contava 1 em cada 4. Com 35 no lugar de 55: 8 de 8 (a grama das fotos dá 28).
        public static double ChatTextInk(int c)
        {
            double yellow, green, white, blue; ChatInks(c, out yellow, out green, out white, out blue);
            return Math.Max(Math.Max(yellow, green), Math.Max(white, blue));
        }
        static void ChatInks(int c, out double yellow, out double green, out double white, out double blue)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            yellow = (Math.Min(r, g) - b - 60) / 60.0;
            green = (g - Math.Max(r, b) - 35) / 50.0;
            white = (Math.Min(r, Math.Min(g, b)) - 110) / 60.0;
            blue = (b - Math.Max(r, g) - 45) / 50.0 * (r <= 30 ? 1 : Lilac(r, g));
        }

        // "Você saqueia 1 de Prata, 33 de Cobre." → cobre total (1 ouro = 100 prata = 10000 cobre).
        public static long ParseMoney(string line)
        {
            // 4.64: "saq" basta — o "saqueia" sai muitas vezes como "saqueta" (logs de 14/12) e o dinheiro não era somado
            if (line.IndexOf("saq", StringComparison.OrdinalIgnoreCase) < 0 && line.IndexOf("parte", StringComparison.OrdinalIgnoreCase) < 0) return 0;
            long total = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, @"(\d+)\s*de\s*(ouro|p\w{0,3}ta|c\w)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))   // "Plata", "Pçata", "Cobte", "Cure"
            {
                long n = long.Parse(m.Groups[1].Value);
                string u = m.Groups[2].Value.ToLowerInvariant();
                total += u == "ouro" ? n * 10000 : u[0] == 'p' ? n * 100 : n;
            }
            return total;
        }

        // "Você recebe o saque: [Linho]x2." → 2 itens; 0 se não for linha de item saqueado.
        public static int ParseItems(string line)
        {
            // 4.64: aceita "reoeoe o saqJe", "reoebe o saque" (letra fina em cima da areia)
            var m = System.Text.RegularExpressions.Regex.Match(line, @"re\w{2,5}\s*(o\s*)?saq\w{1,3}\s*:?(.*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            var q = System.Text.RegularExpressions.Regex.Match(m.Groups[2].Value, @"[x×]\s*(\d+)\s*\.?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int n; return q.Success && int.TryParse(q.Groups[1].Value, out n) && n > 0 && n < 1000 ? n : 1;
        }

        public static string ShortLoot(string line)
        {
            foreach (var p in new[] { "recebe saque:", "saqueia" })
            {
                int i = line.IndexOf(p, StringComparison.OrdinalIgnoreCase);
                if (i >= 0) return line.Substring(i + p.Length).Trim().TrimEnd('.');
            }
            return line;
        }
    }
}
