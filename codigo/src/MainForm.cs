using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace NvsHunting
{
    static class Theme
    {
        // 3.88 (pedido de 15/12 12:17: "cansado dessas cores e layout; só o minimizado está bom"): duas paletas.
        // A régua minimizada continua com a paleta antiga (roxa) — PaintCompact troca para ela e volta.
        // A janela grande ganhou a paleta "grafite + verde-vil": fundo neutro, destaque verde-água, menos roxo.
        public static Color Bg, Panel, Panel2, Line, Line2, Nav, Text, Sub, Muted, Dim, Purple, Sel, SelText, Fel, Amber, Red, Blue, OnPill,
            WarnBg, WarnText, ErrBg, MissBg, MissText, MapBg, HereBg;
        static Theme() { UseMain(); }
        public static bool CompactNow { get; private set; }
        static Color H(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        public static void UseMain()
        {
            // 3.88 (opção "D · Anéis" escolhida pelo usuário em 15/12 12:36): azul-noite com laranja, anéis para vida/mana/pet/mob.
            // 4.02 (pedido de 15/12 20:52–21:00: "fundo preto, efeito de papel antigo… algo mais assim" — prévia aprovada):
            // pergaminho enrolado (textura gerada, embutida: paper.jpg + roll.png), texto em tinta, fora do papel preto.
            CompactNow = false;
            // 4.08 (pedido de 16/12 19:42 com a imagem de referência que ele aprovou): moldura de ferro escuro com raios
            // vil/roxo, fundo de fumaça escura, texto creme, botões de metal chanfrado
            Bg = H(0x121117); Panel = H(0x1b1a21); Panel2 = H(0x2a2832); Line = H(0x4c4857); Line2 = H(0x34313d); Nav = H(0x15141a);
            Text = H(0xefe6d0); Sub = H(0xc9c0ae); Muted = H(0x948c9e); Dim = H(0x6f6878);
            Purple = H(0xa477e6); Sel = H(0x3a2a56); SelText = H(0xeadcff);
            Fel = H(0x74d97e); Amber = H(0xe2a84c); Red = H(0xe25a4e); Blue = H(0x5a96ec); OnPill = H(0x101014);
            WarnBg = H(0x3a2e14); WarnText = H(0xf3cf7a); ErrBg = H(0x3c1c1c); MissBg = H(0x3a2030); MissText = H(0xf0a6c0);
            MapBg = H(0x18171d); HereBg = H(0x1d3524);
        }
        public static FontRef Serif(float size, FontStyle st = FontStyle.Bold) { return Get("Palatino Linotype", size, st); }   // 4.02: letra de livro antigo
        public static FontRef Num(float size) { return Get("Palatino Linotype", size, FontStyle.Bold); }   // 4.02: números e títulos (antes Bahnschrift)
        public static void UseCompact()
        {
            // 4.02 (opção B escolhida em 15/12 21:00): régua preta translúcida com moldura dourada — texto claro, destaque ouro
            CompactNow = true;
            Bg = H(0x0a0806); Panel = H(0x15110b); Panel2 = H(0x221a10); Line = H(0x6e5428); Line2 = H(0x4a3818); Nav = H(0x0a0806);
            Text = H(0xf2e2bc); Sub = H(0xdcc8a0); Muted = H(0xbaa47c); Dim = H(0x9a8660);
            Purple = H(0xb48cf0); Sel = H(0x3a2c14); SelText = H(0xf6dfa8);
            Fel = H(0x86d472); Amber = H(0xf0c068); Red = H(0xec846c); Blue = H(0x6eaaf2); OnPill = H(0x1a1300);
            WarnBg = H(0x2a2213); WarnText = H(0xf7d58a); ErrBg = H(0x2e171c); MissBg = H(0x2b2033); MissText = H(0xf0a6c0);
            MapBg = H(0x15110b); HereBg = H(0x162e22);
        }
        // 1.69: fontes guardadas (antes cada quadro criava e destruía dezenas de Font — pesado a 60 quadros/s).
        // O "using (var f = Theme.F(..))" continua valendo: FontRef.Dispose não faz nada.
        static readonly Dictionary<string, FontRef> fonts = new Dictionary<string, FontRef>();
        static FontRef Get(string fam, float size, FontStyle st)
        {
            string k = fam + "|" + size + "|" + (int)st; FontRef r;
            lock (fonts) if (!fonts.TryGetValue(k, out r)) fonts[k] = r = new FontRef(new Font(fam, size, st, GraphicsUnit.Point));
            return r;
        }
        public static FontRef F(float size, FontStyle st = FontStyle.Regular) { return Get(st == FontStyle.Regular && HasSemibold ? "Segoe UI Semibold" : "Segoe UI", size, st); }   // 4.17: corpo em Semibold (mais nítido)
        static int semi = -1;
        static bool HasSemibold { get { if (semi < 0) { try { using (var ff = new FontFamily("Segoe UI Semibold")) semi = 1; } catch { semi = 0; } } return semi == 1; } }
        public static FontRef Icons(float size) { return Get("Segoe MDL2 Assets", size, FontStyle.Regular); }

        // 4.02: o pergaminho (papel + rolos) do tamanho da janela; controles pintam o pedaço que fica atrás deles
        public const int RollT = 34, RollB = 30;
        static Bitmap paperSrc, paper;
        // 4.03 (print de 15/12 21:14: "Erro genérico de GDI+" e a janela com X vermelhos): o Bitmap feito direto do stream
        // precisa do stream aberto para sempre (o JPEG é lido aos poucos) — o using fechava e o primeiro desenho estourava.
        // Agora copia para um Bitmap próprio, independente do stream.
        static Bitmap Res(string n)
        {
            try
            {
                using (var st = typeof(Theme).Assembly.GetManifestResourceStream(n))
                {
                    if (st == null) return null;
                    using (var tmp = new Bitmap(st))
                    {
                        var copy = new Bitmap(tmp.Width, tmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(copy)) g.DrawImage(tmp, new Rectangle(0, 0, tmp.Width, tmp.Height));
                        return copy;
                    }
                }
            }
            catch { return null; }
        }
        // 4.09 (pedido de 16/12 19:52: "fundo transparente, tanto na completa quanto na minimizada… uma borda para cada
        // quadrado, menos os frascos"): a janela é transparente (cor-chave) e só as caixas são pintadas. Cada caixa tem a
        // sua moldura de ferro; os raios passam de vez em quando pela borda (MainForm.PaintBolts).
        public static readonly Color Key = Color.FromArgb(255, 3, 1, 4);
        static string paperSig = "";
        public static Bitmap Paper(int w, int h) { return Paper(w, h, null); }
        public static Bitmap Paper(int w, int h, List<Rectangle> boxes)
        {
            string sig = (Glass ? "G" : "") + w + "x" + h + (boxes == null ? "" : string.Join(";", boxes.Select(b => b.X + "," + b.Y + "," + b.Width + "," + b.Height).ToArray()));
            if (paper != null && sig == paperSig) return paper;
            if (boxes == null && paper != null && paper.Width == w && paper.Height == h) return paper;
            if (paperSrc == null) paperSrc = Res("frame_win.png");
            var bm = new Bitmap(Math.Max(1, w), Math.Max(1, h), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bm))
            {
                g.Clear(Glass ? Key : H(0x0e0d12));   // 4.13: vidro = cor-chave (transparente); senão quase preto com fumaça
                if (!Glass && paperSrc != null)
                    using (var ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f };
                        ia.SetColorMatrix(cm); ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(paperSrc, new Rectangle(0, 0, w, h), 40, 120, 300, 540, GraphicsUnit.Pixel, ia);
                    }
            }
            var old = paper; paper = bm; paperSig = sig; if (old != null) old.Dispose();
            return paper;
        }
        // caixa: fumaça escura por dentro, moldura de ferro chanfrada, losango roxo nos cantos
        public static void Box(Graphics g, RectangleF r)
        {
            var rr = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            using (var p = Round(rr, 6))
            {
                if (paperSrc != null)
                    using (var tb = new TextureBrush(paperSrc, new Rectangle(40, 120, 300, 540), new System.Drawing.Imaging.ImageAttributes()))
                    { tb.WrapMode = WrapMode.TileFlipXY; tb.TranslateTransform(r.X, r.Y); g.FillPath(tb, p); }
                else using (var b = new SolidBrush(Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(255, 8, 8, 10), 3.2f)) g.DrawPath(pen, p);
                using (var lb = new LinearGradientBrush(rr, H(0x9a96a8), H(0x3a3744), 90f))
                using (var pen = new Pen(lb, 1.8f)) g.DrawPath(pen, p);
            }
            using (var p = Round(RectangleF.Inflate(rr, -2.5f, -2.5f), 4)) using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), 1f)) g.DrawPath(pen, p);
            foreach (var c in new[] { new PointF(rr.X + 1, rr.Y + 1), new PointF(rr.Right - 1, rr.Y + 1), new PointF(rr.X + 1, rr.Bottom - 1), new PointF(rr.Right - 1, rr.Bottom - 1) })
            {
                var d = new[] { new PointF(c.X, c.Y - 4), new PointF(c.X + 4, c.Y), new PointF(c.X, c.Y + 4), new PointF(c.X - 4, c.Y) };
                using (var b = new SolidBrush(H(0x4a4656))) g.FillPolygon(b, d);
                using (var pen = new Pen(H(0x14131a), 1f)) g.DrawPolygon(pen, d);
                using (var b = new SolidBrush(H(0xa877ee))) g.FillEllipse(b, c.X - 1.3f, c.Y - 1.3f, 2.6f, 2.6f);
            }
        }
        // raio correndo por um trecho da borda (verde vil ou roxo); k = 0..1 do tempo de vida dele
        public static void Bolt(Graphics g, PointF a, PointF b, double k, int seed, bool green)
        {
            if (k < 0 || k > 1) return;
            bool on = k < 0.22 || (k > 0.32 && k < 0.6) || (k > 0.7 && k < 0.9);
            if (!on) return;
            var rnd = new Random(seed * 31 + (int)(k * 9));
            float len = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            float nx = -(b.Y - a.Y) / Math.Max(1, len), ny = (b.X - a.X) / Math.Max(1, len);
            float reach = (float)Math.Min(1, k * 2.2);   // cresce ao longo da borda
            var pts = new List<PointF>(); int n = Math.Max(3, (int)(len * reach / 7));
            for (int i = 0; i <= n; i++)
            {
                float u = reach * i / n, off = i == 0 ? 0 : (float)(rnd.NextDouble() - 0.5) * 7f;
                pts.Add(new PointF(a.X + (b.X - a.X) * u + nx * off, a.Y + (b.Y - a.Y) * u + ny * off));
            }
            var arr = pts.ToArray();
            Color c1 = green ? Color.FromArgb(255, 70, 190, 110) : Color.FromArgb(255, 140, 90, 230), c2 = green ? Color.FromArgb(255, 190, 255, 200) : Color.FromArgb(255, 225, 205, 255);
            using (var pen = new Pen(c1, 2.4f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
            using (var pen = new Pen(c2, 1f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
            // galhinhos
            for (int q = 1; q < arr.Length - 1; q += 3)
            {
                float dx = (float)(rnd.NextDouble() - 0.5) * 8, dy = (float)(rnd.NextDouble() - 0.5) * 8;
                using (var pen = new Pen(c1, 1f)) g.DrawLine(pen, arr[q], new PointF(arr[q].X + dx, arr[q].Y + dy));
            }
        }
        // 4.13 (pedido de 16/12 20:58: "Rota, Classe e Ajustes transparentes como a Caçada"): nessas abas a janela usa a
        // cor-chave (Key) — tudo que não é desenhado some. O texto vai sempre com halo escuro (HaloText), assim a borda da letra
        // se mistura com o halo e não com a cor-chave (sem serrilhado colorido).
        public static bool Glass;
        // 4.20 (pedido de 16/12 21:29: "verifique tudo, extraia o melhor e aplique — no bot todo"): todas as abas crescem juntas.
        // Os controles são montados em "pixels de desenho" e depois multiplicados por UiZ (Scaled = os que já foram);
        // cada controle desenhado à mão aplica a mesma escala no seu OnPaint (ZOf).
        public static float UiZ = 1f;
        public static readonly HashSet<Control> Scaled = new HashSet<Control>();
        public static float ZOf(Control c) { return Scaled.Contains(c) ? UiZ : 1f; }
        static float dpiK = -1;
        public static float DpiK { get { if (dpiK < 0) { dpiK = 1; try { using (var gg = Graphics.FromHwnd(IntPtr.Zero)) dpiK = gg.DpiX / 96f; } catch { } } return dpiK; } }
        // texto numa tela com DPI ≠ 96: a fonte (em pontos) já cresce sozinha — divide de volta, porque a escala já conta o DPI
        static readonly Dictionary<string, Font> dpiFonts = new Dictionary<string, Font>();
        public static Font DF(Graphics g, Font f)
        {
            float d = g.DpiX / 96f;
            if (Math.Abs(d - 1) < 0.01f) return f;
            string k = f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style + "|" + d; Font r;
            lock (dpiFonts) if (!dpiFonts.TryGetValue(k, out r)) dpiFonts[k] = r = new Font(f.FontFamily, f.SizeInPoints / d, f.Style, GraphicsUnit.Point);
            return r;
        }
        // 4.17 (pedido de 16/12 21:18: "texto extremamente nítido, como 4K"): a letra é desenhada alinhada ao pixel (posição
        // inteira + AntiAliasGridFit) e o contorno é a MESMA letra desenhada 1 px para cada lado em quase-preto (contorno firme,
        // como o texto do WoW) — sem o halo largo e borrado e sem o contorno de caminho, que não casava com a letra.
        // Corpo em Segoe UI Semibold (traço mais cheio fica mais nítido por cima do jogo).
        static readonly Dictionary<string, Font> crispFonts = new Dictionary<string, Font>();
        public static Font CrispFont(Font f)
        {
            if (f.FontFamily.Name != "Segoe UI" || f.Bold) return f;
            string k = f.SizeInPoints + "|" + (int)f.Style; Font r;
            lock (crispFonts) if (!crispFonts.TryGetValue(k, out r)) { try { r = new Font("Segoe UI Semibold", f.SizeInPoints, f.Style, GraphicsUnit.Point); if (r.FontFamily.Name != "Segoe UI Semibold") r = f; } catch { r = f; } crispFonts[k] = r; }
            return r;
        }
        static readonly PointF[] outline = { new PointF(-1, -1), new PointF(0, -1), new PointF(1, -1), new PointF(-1, 0), new PointF(1, 0), new PointF(-1, 1), new PointF(0, 1), new PointF(1, 1) };
        // 4.26 (pedido de 17/12 15:58: "nosso visual está borrado"): com o fundo ametista atrás (janela completa) o texto sai
        // LIMPO — sem o contorno de 8 lados, que engrossava a letra e enchia o "a"/"e" por dentro; só uma sombra fina de 1 px.
        // O contorno fica só onde o texto está direto em cima do jogo (régua, ou "Fundo da janela: sem fundo").
        public static bool Clean;
        const float Eps = 0.01f;   // 4.55: um tiquinho para dentro do pixel — a conta dava 171,99999 e a letra (ou um lado do contorno) saía 1 px fora do lugar
        public static void Crisp(Graphics g, string s, Font f0, Color c, RectangleF r, StringFormat sf, bool point)
        {
            if (string.IsNullOrEmpty(s)) return;
            var f = DF(g, CrispFont(f0));
            var th = g.TextRenderingHint; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            // 4.26: posição e deslocamentos em pixels inteiros DA TELA. Com a escala 1,25 o arredondamento antigo (em unidades
            // de desenho) caía no meio do pixel em 3 de cada 4 linhas, e o contorno/sombra ficavam 1,25 px para o lado — borrado.
            float x = (float)Math.Round(r.X), y = (float)Math.Round(r.Y), px = 1, py = 1;
            bool done = false;
            try
            {
                using (var m = g.Transform)
                {
                    var e = m.Elements;
                    if (Math.Abs(e[1]) < 1e-4f && Math.Abs(e[2]) < 1e-4f && e[0] > 0.01f && e[3] > 0.01f)
                    {
                        float X = (float)Math.Round(r.X * e[0] + e[4]), Y = (float)Math.Round(r.Y * e[3] + e[5]);
                        x = (X + Eps - e[4]) / e[0]; y = (Y + Eps - e[5]) / e[3];
                        px = 1f / e[0]; py = 1f / e[3];
                        if (Fast) done = CrispStamp(g, s, f, c, r, sf, point, (int)X, (int)Y, e[0], e[3]);
                    }
                }
            }
            catch { }
            if (!done) CrispDraw(g, s, f, c, new RectangleF(x, y, r.Width, r.Height), sf, point, px, py);
            g.TextRenderingHint = th;
        }

        // 4.55 (Regra 42): o app ocupava UM núcleo inteiro do processador só redesenhando a janela (medido em 21/12 com a caçada rodando:
        // 93% na parte da janela, 22 ms por quadro). Cada texto custa de 2 a 10 desenhos (contorno, sombra, letra) e quase nada muda
        // de um quadro para o outro: o desenho pronto fica guardado e, enquanto for o mesmo, só é colado (os mesmos pixels).
        // Vale só para a Caçada flutuante e a régua (Fast); se der qualquer erro, volta a desenhar direto, como antes.
        sealed class Stamp { public Bitmap Bmp; public int Dx, Dy, Used; }
        static readonly Dictionary<string, Stamp> stamps = new Dictionary<string, Stamp>();
        public static bool Fast; static bool stampBroken; static int stampFrame;
        public static bool Fine;   // o desenho vai por cima de outro (vidro e número do frasco, número do anel): cola com a mistura fina, igual ao desenho direto
        // cola em (X, Y) da tela o desenho da chave k. Se ainda não existe: area = o que ele ocupa em volta de (X, Y), em pixels da tela;
        // paint = desenha num Graphics igual ao g, sem escala, com (X, Y) em (0, 0)
        static bool PasteStamp(Graphics g, string k, int X, int Y, Func<Rectangle> area, Action<Graphics> paint)
        {
            if (stampBroken) return false;
            try
            {
                Stamp st;
                if (!stamps.TryGetValue(k, out st))
                {
                    var a = area();
                    if (a.Width <= 0 || a.Height <= 0 || a.Width > 2400 || a.Height > 1200) return false;
                    var bmp = new Bitmap(a.Width, a.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    bmp.SetResolution(g.DpiX, g.DpiY);
                    using (var q = Graphics.FromImage(bmp))
                    {
                        q.SmoothingMode = g.SmoothingMode; q.PixelOffsetMode = g.PixelOffsetMode; q.CompositingQuality = g.CompositingQuality;
                        q.InterpolationMode = g.InterpolationMode; q.TextRenderingHint = g.TextRenderingHint; q.TextContrast = g.TextContrast;
                        q.TranslateTransform(-a.X, -a.Y);
                        paint(q);
                    }
                    stamps[k] = st = new Stamp { Bmp = bmp, Dx = a.X, Dy = a.Y };
                }
                st.Used = stampFrame;
                var keep = g.Save();
                g.ResetTransform(); if (!Fine) g.CompositingQuality = CompositingQuality.HighSpeed; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImageUnscaled(st.Bmp, X + st.Dx, Y + st.Dy);
                g.Restore(keep);
                return true;
            }
            catch { stampBroken = true; return false; }
        }
        // fim de um quadro: joga fora o que não apareceu nos últimos ~10 s (relógio, "+EXP", linhas antigas do Ao vivo)
        public static void FrameDone()
        {
            Fast = Fine = false;
            if (++stampFrame % 300 != 0 && stamps.Count < 1500) return;
            foreach (var k in stamps.Where(x => stampFrame - x.Value.Used > 300 || stamps.Count >= 1500 && x.Value.Used < stampFrame - 1).Select(x => x.Key).ToList())
            { stamps[k].Bmp.Dispose(); stamps.Remove(k); }
        }
        static bool CrispStamp(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf, bool point, int X, int Y, float zx, float zy)
        {
            string k = "t|" + s + "|" + f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style + "|" + c.ToArgb() + "|" + (point ? "p" : r.Width + "x" + r.Height) + "|" + (int)sf.FormatFlags
                + "|" + (int)sf.Alignment + "|" + (int)sf.LineAlignment + "|" + (int)sf.Trimming + "|" + (Clean ? 1 : 0) + "|" + zx + "|" + zy + "|" + g.DpiX;
            return PasteStamp(g, k, X, Y, () =>
            {
                // o texto pode passar do retângulo (sem quebra de linha): vale o maior dos dois, com folga para a cauda da letra e o contorno
                bool wrap = !point && (sf.FormatFlags & StringFormatFlags.NoWrap) == 0;
                var sz = wrap ? g.MeasureString(s, f, new SizeF(r.Width, 10000), sf) : g.MeasureString(s, f, PointF.Empty, sf);
                float w = point ? 0 : r.Width, h = point ? 0 : r.Height, tw = wrap ? r.Width : sz.Width;
                float x0 = sf.Alignment == StringAlignment.Center ? (w - tw) / 2 : sf.Alignment == StringAlignment.Far ? w - tw : 0;
                float y0 = sf.LineAlignment == StringAlignment.Center ? (h - sz.Height) / 2 : sf.LineAlignment == StringAlignment.Far ? h - sz.Height : 0;
                int pad = (int)Math.Ceiling(f.SizeInPoints * g.DpiY / 72f * zy * 0.5f) + 4;
                return Rectangle.FromLTRB((int)Math.Floor(Math.Min(0, x0) * zx) - pad, (int)Math.Floor(Math.Min(0, y0) * zy) - pad,
                    (int)Math.Ceiling(Math.Max(w, x0 + tw) * zx) + pad, (int)Math.Ceiling(Math.Max(h, y0 + sz.Height) * zy) + pad);
            }, q => { q.ScaleTransform(zx, zy); CrispDraw(q, s, f, c, new RectangleF(Eps / zx, Eps / zy, r.Width, r.Height), sf, point, 1 / zx, 1 / zy); });
        }
        // o mesmo para um desenho que se repete (ícone, frasco, anel): area = tudo o que o paint pinta, em unidades do desenho; key = tudo o que muda o desenho
        public static void Stamped(Graphics g, string key, RectangleF area, Action<Graphics> paint)
        {
            bool done = false;
            if (Fast)
                using (var m = g.Transform)
                {
                    var e = m.Elements;
                    if (Math.Abs(e[1]) < 1e-4f && Math.Abs(e[2]) < 1e-4f && e[0] > 0.01f && e[3] > 0.01f)
                    {
                        float dx = area.X * e[0] + e[4], dy = area.Y * e[3] + e[5]; int X = (int)Math.Floor(dx), Y = (int)Math.Floor(dy);
                        // a parte quebrada da posição entra na chave: o anti-serrilhado depende dela
                        string k = key + "|" + area.Width + "x" + area.Height + "|" + (dx - X).ToString("0.000") + "|" + (dy - Y).ToString("0.000") + "|" + e[0] + "|" + e[3] + "|" + (int)g.TextRenderingHint;
                        done = PasteStamp(g, k, X, Y, () => new Rectangle(0, 0, (int)Math.Ceiling(area.Width * e[0]) + 2, (int)Math.Ceiling(area.Height * e[3]) + 2),
                            q => { using (var t = new Matrix(e[0], 0, 0, e[3], e[4] - X, e[5] - Y)) q.Transform = t; paint(q); });
                    }
                }
            if (!done) paint(g);
        }
        static void CrispDraw(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf, bool point, float px, float py)
        {
            float x = r.X, y = r.Y;
            Action<Brush, float, float> draw = (b, ox, oy) =>
            {
                if (point) g.DrawString(s, f, b, x + ox, y + oy, sf); else g.DrawString(s, f, b, new RectangleF(x + ox, y + oy, r.Width, r.Height), sf);
            };
            if (Clean)
                using (var sb = new SolidBrush(Color.FromArgb(c.A * 150 / 255, 6, 3, 10))) draw(sb, 0, py);   // sombra fina, 1 px embaixo
            else
            {
                using (var sb = new SolidBrush(Color.FromArgb(c.A * 70 / 255, 0, 0, 0))) draw(sb, 2 * px, 2 * py);   // sombra leve
                using (var ob = new SolidBrush(Color.FromArgb(c.A * 215 / 255, 8, 6, 12)))
                    foreach (var o in outline) draw(ob, o.X * px, o.Y * py);   // contorno de 1 px da tela (não 1,25)
            }
            using (var b = new SolidBrush(c)) draw(b, 0, 0);
        }
        public static void HaloText(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            if (string.IsNullOrEmpty(s)) return;
            var old = g.Clip; g.SetClip(RectangleF.Inflate(r, 8, 4), CombineMode.Intersect);
            Crisp(g, s, f, c, r, sf, false);
            g.Clip = old;
        }
        public static Bitmap Img(string n) { Bitmap b; lock (imgs) if (!imgs.TryGetValue(n, out b)) imgs[n] = b = Res(n); return b; }
        static readonly Dictionary<string, Bitmap> imgs = new Dictionary<string, Bitmap>();
        public static void PaintPaper(Graphics g, Control c)
        {
            if (Glass && !CompactNow) { using (var b = new SolidBrush(Key)) g.FillRectangle(b, c.ClientRectangle); return; }   // 4.15: vidro = cor-chave direto (sem sobra escura)
            try
            {
                var f = c.FindForm();
                if (f == null || paper == null || CompactNow) { using (var b = new SolidBrush(Panel)) g.FillRectangle(b, c.ClientRectangle); return; }
                var o = f.PointToClient(c.PointToScreen(Point.Empty));
                g.DrawImageUnscaled(paper, -o.X, -o.Y);
            }
            catch { using (var b = new SolidBrush(Panel)) g.FillRectangle(b, c.ClientRectangle); }   // 4.03: nunca derruba a janela
        }
        // 4.02: separador de tinta com um floreio no meio (no lugar das bordas dos cartões)
        public static void Divider(Graphics g, float x0, float x1, float y)
        {
            float mid = (x0 + x1) / 2;
            // 4.08: linha de ferro que some nas pontas + losango no meio (como na referência)
            using (var lb = new LinearGradientBrush(new PointF(x0, y), new PointF(mid, y), Color.FromArgb(0, 90, 86, 100), Color.FromArgb(200, 90, 86, 100)))
            using (var pen = new Pen(lb, 1f)) g.DrawLine(pen, x0, y, mid - 9, y);
            using (var lb = new LinearGradientBrush(new PointF(mid, y), new PointF(x1, y), Color.FromArgb(200, 90, 86, 100), Color.FromArgb(0, 90, 86, 100)))
            using (var pen = new Pen(lb, 1f)) g.DrawLine(pen, mid + 9, y, x1, y);
            var dia = new[] { new PointF(mid, y - 4.5f), new PointF(mid + 6, y), new PointF(mid, y + 4.5f), new PointF(mid - 6, y) };
            using (var b = new SolidBrush(Color.FromArgb(255, 58, 55, 66))) g.FillPolygon(b, dia);
            using (var pen = new Pen(Color.FromArgb(255, 120, 115, 132), 1f)) g.DrawPolygon(pen, dia);
            using (var b = new SolidBrush(Color.FromArgb(230, 150, 110, 220))) g.FillEllipse(b, mid - 1.6f, y - 1.6f, 3.2f, 3.2f);
        }

        static Color Mix(Color a, Color b, float k) { return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
        // 4.08: botão de metal chanfrado (fundo escuro em degradê, borda de ferro, fio de luz em cima); accent tinge a borda e o texto
        public static void Bevel(Graphics g, RectangleF r, Color accent, float tint, bool glow)
        {
            using (var p = Round(r, 4))
            {
                if (glow)
                    using (var pen = new Pen(Color.FromArgb(70, accent), 3f)) g.DrawPath(pen, p);
                using (var b = new LinearGradientBrush(r, Mix(H(0x2f2d37), accent, tint * 0.9f), Mix(H(0x15141a), accent, tint * 0.5f), 90f)) g.FillPath(b, p);
                using (var pen = new Pen(Mix(H(0x5c5868), accent, Math.Min(1, tint * 3.2f)), 1.2f)) g.DrawPath(pen, p);
            }
            using (var pen = new Pen(Color.FromArgb(45, 255, 255, 255), 1f)) g.DrawLine(pen, r.X + 4, r.Y + 1.6f, r.Right - 4, r.Y + 1.6f);
            using (var pen = new Pen(Color.FromArgb(120, 0, 0, 0), 1f)) g.DrawLine(pen, r.X + 4, r.Bottom - 1.4f, r.Right - 4, r.Bottom - 1.4f);
        }
        public static Color MixC(Color a, Color b, float k) { return Mix(a, b, k); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    // 1.73: lista sem piscar. A ListBox comum apaga o fundo e redesenha item por item direto na tela — com o Ao vivo
    // mudando várias vezes por segundo (e o mouse em cima) ficava "chuviscando". Aqui tudo é desenhado num buffer e vai pronto.
    sealed class SmoothList : ListBox
    {
        public SmoothList()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.PaintPaper(e.Graphics, this);   // 4.02: pergaminho atrás do Ao vivo
            if (Items.Count == 0) return;
            for (int i = Math.Max(0, TopIndex); i < Items.Count; i++)
            {
                var r = GetItemRectangle(i);
                if (r.Top >= ClientSize.Height) break;
                if (!r.IntersectsWith(e.ClipRectangle)) continue;
                var st = SelectedIndices.Contains(i) ? DrawItemState.Selected : DrawItemState.None;
                OnDrawItem(new DrawItemEventArgs(e.Graphics, Font, r, i, st, ForeColor, BackColor));
            }
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x115) Invalidate();   // WM_VSCROLL: arrastou a barra de rolagem
        }
    }

    sealed class FontRef : IDisposable
    {
        public readonly Font Font;
        public FontRef(Font f) { Font = f; }
        public static implicit operator Font(FontRef r) { return r.Font; }
        public void Dispose() { }
    }

    // 1.69: relógio de alta resolução e valores que deslizam (em vez de pular) para as animações.
    static class Anim
    {
        static readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        public static int Now { get { return (int)sw.ElapsedMilliseconds; } }
        public static double T { get { return sw.Elapsed.TotalMilliseconds; } }
        public static bool Moving;   // algum valor ainda está deslizando (a janela continua redesenhando)
        static readonly Dictionary<string, double[]> vals = new Dictionary<string, double[]>();
        // aproxima o valor mostrado do valor real (exponencial, "rate" por segundo); negativo = sem leitura, mostra na hora
        public static double Ease(string key, double target, double rate = 9)
        {
            double t = T; double[] v;
            if (target < 0 || !vals.TryGetValue(key, out v) || v[0] < 0) { vals[key] = new[] { target, t }; return target; }
            double dt = Math.Min(0.25, (t - v[1]) / 1000.0); v[1] = t;
            v[0] += (target - v[0]) * (1 - Math.Exp(-rate * dt));
            if (Math.Abs(target - v[0]) < Math.Max(0.0008, Math.Abs(target) * 0.0005)) v[0] = target; else Moving = true;
            return v[0];
        }
        public static float EaseOut(float k) { k = Math.Max(0, Math.Min(1, k)); return 1 - (1 - k) * (1 - k) * (1 - k); }
    }

    sealed class FlatButton : Control
    {
        public Color Accent = Theme.Purple;
        public string Glyph = "";
        bool hover, down;
        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand; Font = Theme.Serif(9f); BackColor = Color.Transparent;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.PaintPaper(g, this);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            var Font = Theme.DF(g, this.Font);
            var r = new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f);
            Theme.Bevel(g, r, Accent, !Enabled ? 0f : down ? 0.32f : hover ? 0.24f : 0.12f, Enabled && hover);
            Color fg = !Enabled ? Theme.Dim : Theme.MixC(Theme.Text, Accent, hover ? 0.25f : 0.55f);
            using (var ib = new SolidBrush(fg))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                if (Glyph.Length > 0)
                {
                    var ts = g.MeasureString(Text, Font);
                    float total = 16 + ts.Width;
                    float x0 = (Width - total) / 2;
                    using (var gf = Theme.Icons(9f)) g.DrawString(Glyph, Theme.DF(g, gf), ib, new RectangleF(x0 - 2, 0, 18, Height), sf);
                    g.DrawString(Text, Font, ib, new RectangleF(x0 + 16, 0, ts.Width + 2, Height), sf);
                }
                else g.DrawString(Text, Font, ib, new RectangleF(0, 0, Width, Height), sf);
            }
        }
    }

    sealed class DarkCheck : Control
    {
        bool on;
        public bool SwitchRight;   // 3.00: texto à esquerda, chave na ponta direita (linhas dos cartões)
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }
        public event EventHandler CheckedChanged;
        public DarkCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Font = Theme.F(8.25f); Height = 24;
        }
        protected override void OnClick(EventArgs e) { Checked = !on; var h = CheckedChanged; if (h != null) h(this, e); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias;
            Theme.PaintPaper(g, this);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            var track = SwitchRight ? new RectangleF(Width - 34, 4, 32, 16) : new RectangleF(1, 4, 30, 16);
            using (var p = Theme.Round(track, 8)) using (var b = new SolidBrush(on ? Theme.Fel : Theme.Line)) g.FillPath(b, p);
            float kx = on ? track.Right - 14 : track.X + 2;
            using (var b = new SolidBrush(on ? Theme.OnPill : Theme.Panel2)) g.FillEllipse(b, kx, track.Y + 2, 12, 12);
            var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
            var tr = SwitchRight ? new RectangleF(0, 0, Width - 42, Height) : new RectangleF(38, 0, Width - 38, Height);
            Theme.HaloText(g, Text, Font, SwitchRight ? Theme.Sub : Theme.Text, tr, new StringFormat(sf) { FormatFlags = StringFormatFlags.NoWrap });   // 4.13: com halo
        }
    }

    // 3.00: abas e botões "segmentados" no estilo da prévia (selecionado = fundo roxo escuro)
    sealed class TabBtn : Control
    {
        public bool Selected; public string Sub = "";
        bool hover;
        public TabBtn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand; BackColor = Color.Transparent; Font = Theme.Serif(10f);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.PaintPaper(g, this);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            var Font = Theme.DF(g, this.Font);
            var r = new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f);
            Theme.Bevel(g, r, Theme.Purple, Selected ? 0.34f : hover ? 0.14f : 0.02f, Selected);   // 4.08: abas de metal; a escolhida brilha roxo
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var b = new SolidBrush(Selected ? Theme.Text : hover ? Theme.Sub : Theme.Muted))
            {
                if (Sub.Length == 0) g.DrawString(Text, Font, b, new RectangleF(2, 0, Width - 4, Height), sf);
                else
                {
                    g.DrawString(Text, Font, b, new RectangleF(2, Height / 2f - 16, Width - 4, 18), sf);
                    using (var f = Theme.F(7.5f)) using (var b2 = new SolidBrush(Theme.Muted)) g.DrawString(Sub, Theme.DF(g, f), b2, new RectangleF(2, Height / 2f + 1, Width - 4, 16), sf);
                }
            }
        }
    }

    // 4.13: rótulo com halo (fica nítido por cima do jogo nas abas transparentes)
    class HaloLabel : Label
    {
        // 4.20: tamanho automático na escala da tela (o Windows mede com a fonte em pontos, que já conta o DPI)
        public override Size GetPreferredSize(Size proposed)
        {
            var sz = base.GetPreferredSize(proposed);
            float z = Theme.ZOf(this); if (z == 1f) return sz;
            float d = Theme.DpiK;
            return new Size((int)Math.Ceiling(sz.Width * z / d) + 2, (int)Math.Ceiling(sz.Height * z / d));
        }
        public HaloLabel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (BackColor.A == 0) Theme.PaintPaper(g, this);
            else using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            // 4.15 (prints de 21:04: valores "◀ Média ▶" e teclas sumidos): a caixa do texto não pode ser mais estreita que o texto
            // (o GDI+ não desenha nada se a 1ª letra não cabe) — uma linha, sem cortar
            var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoClip };
            if (AutoSize || Height < 30) sf.FormatFlags |= StringFormatFlags.NoWrap;
            var ta = TextAlign;
            sf.Alignment = (ta == ContentAlignment.TopRight || ta == ContentAlignment.MiddleRight || ta == ContentAlignment.BottomRight) ? StringAlignment.Far
                : (ta == ContentAlignment.TopCenter || ta == ContentAlignment.MiddleCenter || ta == ContentAlignment.BottomCenter) ? StringAlignment.Center : StringAlignment.Near;
            sf.LineAlignment = (ta == ContentAlignment.MiddleLeft || ta == ContentAlignment.MiddleCenter || ta == ContentAlignment.MiddleRight) ? StringAlignment.Center : StringAlignment.Near;
            var r = new RectangleF(Padding.Left, Padding.Top + 1, Math.Max(4, Width - Padding.Horizontal), Math.Max(4, Height - Padding.Vertical - 1));
            Theme.HaloText(g, Text, Font, Enabled ? ForeColor : Theme.Dim, r, sf);
        }
    }

    // 3.00: cartão (fundo arredondado com borda) — cada seção das abas é um cartão
    sealed class CardPanel : Panel
    {
        public string Title = "", Right = "";
        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.PaintPaper(g, this);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            using (var pen = new Pen(Color.FromArgb(40, 196, 160, 255), 1f)) g.DrawLine(pen, 10, 2.5f, Width - 10, 2.5f);   // 4.12: traço roxo bem leve
            if (Title.Length > 0)
                using (var f = Theme.Serif(7.75f)) Theme.HaloText(g, Title.ToUpperInvariant(), f, Theme.Muted, new RectangleF(11, 9, Width - 22, 16), new StringFormat(StringFormat.GenericTypographic));
            if (Right.Length > 0)
                using (var f = Theme.F(7.25f)) Theme.HaloText(g, Right, f, Theme.Dim, new RectangleF(11, 9, Width - 22, 16), new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far });
        }
        protected override void OnPaint(PaintEventArgs e) { }
    }

    // 3.00: mapinho da rota (pontos marcados com F12, o caminho entre eles e onde você está)
    sealed class RouteMap : Control
    {
        public Bot Bot; public Config Cfg;
        public string Status = ""; public Color StatusColor = Theme.Muted;
        public RouteMap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }
        static bool ParsePos(string s, out MapPos p)
        {
            p = new MapPos(0, 0);
            if (string.IsNullOrEmpty(s)) return false;
            var a = s.Split(',');
            double x, y;
            if (a.Length != 2 || !double.TryParse(a[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                || !double.TryParse(a[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y)) return false;
            p = new MapPos(x, y); return true;
        }
        // 3.85: versão pequena para a régua minimizada — pontos sem número (só o atual mostra o número), linha, você (▲)
        public static bool MiniNoBg;   // 4.09: régua flutuante (sem fundo)
        public static void DrawMini(Graphics g, RectangleF box, Bot bot, Config cfg)
        {
            var pts = Bot.ParseRoute(cfg.Route);
            if (pts.Count == 0) return;
            var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!MiniNoBg) using (var p = Theme.Round(box, 8)) using (var b = new SolidBrush(Color.FromArgb(200, Theme.MapBg))) g.FillPath(b, p);
            MapPos me; bool hasMe = ParsePos(bot.Snap.Pos, out me);
            double x0 = pts.Min(q => q.X), x1 = pts.Max(q => q.X), y0 = pts.Min(q => q.Y), y1 = pts.Max(q => q.Y);
            double span = Math.Max(0.6, Math.Max(x1 - x0, y1 - y0));
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
            var area = new RectangleF(box.X + 7, box.Y + 7, box.Width - 14, box.Height - 14);
            float scale = (float)(Math.Min(area.Width, area.Height) / span);
            Func<MapPos, PointF> P = q => new PointF(area.X + area.Width / 2 + (float)((q.X - cx) * scale), area.Y + area.Height / 2 + (float)((q.Y - cy) * scale));
            if (pts.Count >= 2)
                using (var pen = new Pen(Color.FromArgb(150, Theme.Purple), 1f))
                {
                    for (int i = 0; i + 1 < pts.Count; i++) g.DrawLine(pen, P(pts[i]), P(pts[i + 1]));
                    if (!cfg.RouteBackForth && pts.Count >= 3) g.DrawLine(pen, P(pts[pts.Count - 1]), P(pts[0]));
                }
            int cur = bot.RoutePoint;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i == cur) continue;
                var c = P(pts[i]);
                using (var b = new SolidBrush(Theme.Panel)) g.FillEllipse(b, c.X - 2.5f, c.Y - 2.5f, 5, 5);
                using (var pen = new Pen(Theme.Purple, 1f)) g.DrawEllipse(pen, c.X - 2.5f, c.Y - 2.5f, 5, 5);
            }
            if (cur >= 0 && cur < pts.Count)
            {
                var c = P(pts[cur]); var r = new RectangleF(c.X - 6.5f, c.Y - 6.5f, 13, 13);
                using (var b = new SolidBrush(Theme.Fel)) g.FillEllipse(b, r);
                using (var f = Theme.F(5.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Bg))
                    g.DrawString((cur + 1).ToString(), f, b, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }
            if (hasMe && me.Dist(new MapPos(cx, cy)) < span * 1.5 + 2)
            {
                var c = P(me);
                c.X = Math.Max(box.X + 4, Math.Min(box.Right - 4, c.X)); c.Y = Math.Max(box.Y + 4, Math.Min(box.Bottom - 4, c.Y));
                using (var b = new SolidBrush(Color.White)) g.FillPolygon(b, new[] { new PointF(c.X, c.Y - 4.5f), new PointF(c.X + 3.5f, c.Y + 3), new PointF(c.X - 3.5f, c.Y + 3) });
            }
            g.SmoothingMode = sm;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Theme.Glass) Theme.PaintPaper(g, this); else g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float zz = Theme.ZOf(this); if (zz != 1f) g.ScaleTransform(zz, zz);
            float Width = this.Width / zz, Height = this.Height / zz;   // 4.20: desenha em pixels de desenho
            var box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(box, 10)) using (var b = new SolidBrush(Theme.MapBg)) using (var pen = new Pen(Theme.Line)) { g.FillPath(b, p); g.DrawPath(pen, p); }
            using (var pen = new Pen(Color.FromArgb(22, 255, 255, 255)))
                for (int i = 1; i < 6; i++) { float gx = Width * i / 6f, gy = Height * i / 6f; g.DrawLine(pen, gx, 26, gx, Height - 4); g.DrawLine(pen, 4, gy, Width - 4, gy); }
            using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(StatusColor))
                g.DrawString("● " + (Status.Length == 0 ? "Posição: — (deixe o WoW na frente)" : Status), f, b, new RectangleF(10, 7, Width - 20, 16), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            if (Bot == null || Cfg == null) return;
            var pts = Bot.ParseRoute(Cfg.Route);
            MapPos me; bool hasMe = ParsePos(Bot.Snap.Pos, out me);
            if (pts.Count == 0)
            {
                using (var f = Theme.F(8.25f)) using (var b = new SolidBrush(Theme.Muted))
                    g.DrawString("Sem pontos ainda — no WoW, aperte F12 onde quer passar", f, b, new RectangleF(10, 26, Width - 20, Height - 30), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                return;
            }
            double x0 = pts.Min(q => q.X), x1 = pts.Max(q => q.X), y0 = pts.Min(q => q.Y), y1 = pts.Max(q => q.Y);
            if (hasMe && me.Dist(pts[0]) < 15) { x0 = Math.Min(x0, me.X); x1 = Math.Max(x1, me.X); y0 = Math.Min(y0, me.Y); y1 = Math.Max(y1, me.Y); }
            double span = Math.Max(0.6, Math.Max(x1 - x0, y1 - y0));
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
            var area = new RectangleF(22, 32, Width - 44, Height - 50);
            float scale = (float)(Math.Min(area.Width, area.Height) / span);
            Func<MapPos, PointF> P = q => new PointF(area.X + area.Width / 2 + (float)((q.X - cx) * scale), area.Y + area.Height / 2 + (float)((q.Y - cy) * scale));
            if (pts.Count >= 2)
                using (var pen = new Pen(Color.FromArgb(150, Theme.Purple), 1.6f) { DashStyle = DashStyle.Dash })
                {
                    for (int i = 0; i + 1 < pts.Count; i++) g.DrawLine(pen, P(pts[i]), P(pts[i + 1]));
                    if (!Cfg.RouteBackForth && pts.Count >= 3) g.DrawLine(pen, P(pts[pts.Count - 1]), P(pts[0]));
                }
            int cur = Bot.RoutePoint;
            using (var f = Theme.F(7f, FontStyle.Bold))
                for (int i = 0; i < pts.Count; i++)
                {
                    var c = P(pts[i]); bool here = i == cur;
                    var r = new RectangleF(c.X - 9, c.Y - 9, 18, 18);
                    using (var b = new SolidBrush(here ? Theme.Fel : Theme.Panel)) g.FillEllipse(b, r);
                    using (var pen = new Pen(here ? Theme.Fel : Theme.Purple, 1.4f)) g.DrawEllipse(pen, r);
                    using (var b = new SolidBrush(here ? Theme.Bg : Theme.Text))
                        g.DrawString((i + 1).ToString(), f, b, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                }
            if (hasMe && me.Dist(new MapPos(cx, cy)) < span * 1.5 + 2)
            {
                var c = P(me);
                c.X = Math.Max(6, Math.Min(Width - 6, c.X)); c.Y = Math.Max(28, Math.Min(Height - 6, c.Y));
                using (var b = new SolidBrush(Theme.Fel)) g.FillPolygon(b, new[] { new PointF(c.X, c.Y - 7), new PointF(c.X + 6, c.Y + 5), new PointF(c.X - 6, c.Y + 5) });
            }
            using (var f = Theme.F(7f)) using (var b = new SolidBrush(Theme.Dim))
                g.DrawString("▲ você   ○ ponto   ● ponto atual", f, b, 10, Height - 16);
        }
    }

    // 3.00: linha do Ao vivo (com categoria para os filtros Luta / Rota / Avisos)
    sealed class LogLine
    {
        public string Time, Msg; public LogKind Kind; public int Cat;   // Cat: 1 luta, 2 rota, 4 aviso
        public float High, HighW = -1;   // altura do texto já medida, e para qual largura
        public string Full { get { return Time + "  " + Msg; } }
        static readonly string[] fight = { "luta", "Luta", "mob", "Mob", "alvo", "Alvo", "Drenar", "aque", "EXP", "taque", "varinha", "Pedra", "morr", "Matando", "Puxando", "puxo", "debuff", "Corrup", "Funil", "Convers", "pet", "Pet", "Perigo", "Saque", "loot", "Loot", "alma" };
        static readonly string[] route = { "ponto", "Ponto", "Rota", "rota", "caminho", "Indo ", "osição", "coleira", "Voltando", "volto", "mapa" };
        public LogLine(string time, string msg, LogKind k)
        {
            Time = time; Msg = msg; Kind = k;
            if (k == LogKind.Warn || k == LogKind.Error) Cat |= 4;
            if (k == LogKind.Action || fight.Any(w => msg.Contains(w))) Cat |= 1;
            if (route.Any(w => msg.Contains(w))) Cat |= 2;
        }
    }

    public sealed class MainForm : Form
    {
        readonly Config cfg;
        readonly Bot bot;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        readonly ListBox log = new SmoothList();
        readonly Panel settings = new Panel(), routePanel = new Panel(), classPanel = new Panel();
        Panel host;   // onde os Lbl/Box/KBox/Check entram (o cartão aberto agora)
        readonly FlatButton btnStart = new FlatButton(), btnPause = new FlatButton(), btnStop = new FlatButton(), btnDeath = new FlatButton(), btnReset = new FlatButton();
        string deathVideo; DateTime deathCheckAt = DateTime.MinValue;
        void OpenDeathVideo()
        {
            string v = DeathCam.LastVideo;
            if (v == null) { AddLog("Ainda não tem vídeo de morte (fica em Vídeos\\Nvs Hunting quando o personagem morre com a câmera ligada)", LogKind.Info); return; }
            try { System.Diagnostics.Process.Start(v); } catch (Exception ex) { AddLog("Não consegui abrir o vídeo: " + ex.Message, LogKind.Warn); }
        }
        readonly TabBtn tabLive = new TabBtn(), tabSet = new TabBtn(), tabClass = new TabBtn(), tabRoute = new TabBtn();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };   // animações (~60 quadros/s; 1.69)
        bool compact; Rectangle normalBounds, compactRect, cPauseRect, cOpenRect;
        double avgXpH = -1; DateTime lastLogAdded = DateTime.MinValue;
        int tab;   // 0 caçada, 1 ajustes, 2 rota, 3 classe
        readonly List<KeyValuePair<string, LogKind>> pending = new List<KeyValuePair<string, LogKind>>();
        readonly List<LogLine> allLog = new List<LogLine>();
        int logFilter; int unseenWarn;           // 0 tudo, 1 luta, 2 rota, 4 avisos
        readonly Rectangle[] filterRects = new Rectangle[4];
        Rectangle pinRect, minRect, closeRect;
        Label lblRdPos, lblRdBeacon, lblRdBuff, lblRdPet, lblBuffMark, lblPetMark;
        RouteMap routeMap;

        // 3.00: janela mais larga, no visual da prévia
        // 4.02: tudo desce RollT (rolo de cima) e a janela ganha o rolo de baixo (RollB)
        const int RT = Theme.RollT, RB = Theme.RollB, W = 380, HeaderH = 72, NavY = RT + 48, NavH = 42, Top0 = 86,   // 4.12: cabeçalho igual ao da Caçada flutuante (abas = palavras)
            CW = 352, LiveH = 720 + RT + RB;
        // F7 marca buff, F8 marca pet, F9 iniciar/pausar, F10 parar, F6 print, F11 barra minimizada, F12 ponto da rota
        static readonly int[] HotVk = { 0x76, 0x77, 0x78, 0x79, 0x75, 0x7A, 0x7B };
        readonly bool[] hotRegistered = new bool[7], hotWasDown = new bool[7];

        public MainForm(Config c)
        {
            cfg = c; zoomPct = c.UiSize;   // 4.19/4.20
            bot = new Bot(cfg);
            bot.OnLog += (m, k) => { lock (pending) pending.Add(new KeyValuePair<string, LogKind>(DateTime.Now.ToString("HH:mm:ss") + "  " + m, k)); };

            Text = "Nvs Hunting";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg; ForeColor = Theme.Text;   // 4.09b: a Caçada é desenhada flutuante (layered); as outras abas têm fundo escuro
            ClientSize = new Size(W, LiveH);
            DoubleBuffered = true;
            Font = Theme.F(9f);
            TopMost = false;   // 1.70: fica por cima SÓ do WoW (KeepOverWow), não de todas as janelas
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = cfg.WindowX >= 0 && cfg.WindowY >= 0 && SystemInformation.VirtualScreen.Contains(cfg.WindowX + 20, cfg.WindowY + 20)
                ? new Point(cfg.WindowX, cfg.WindowY) : new Point(wa.Left + 8, wa.Top + 120);

            // abas
            int tw = (W - 20 - 12) / 4;
            Tab(tabLive, "Caçada", 0, 10);
            Tab(tabRoute, "Rota", 2, 10 + (tw + 4));
            Tab(tabClass, "Classe", 3, 10 + 2 * (tw + 4));
            Tab(tabSet, "Ajustes", 1, 10 + 3 * (tw + 4));

            // Iniciar / Pausar / Parar dentro do cartão de estado
            int bw = (CW - 24 - 12) / 3, by = Top0 + 74;
            Btn(btnStart, "Iniciar", "\uE768", Theme.Fel, new Rectangle(26, by, bw, 28), (s, e) => { bot.Avoid = Bounds; bot.Start(); });
            Btn(btnPause, "Pausar", "\uE769", Theme.Amber, new Rectangle(26 + bw + 6, by, bw, 28), (s, e) =>
            {
                if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume();
            });
            Btn(btnStop, "Parar", "\uE71A", Theme.Red, new Rectangle(26 + 2 * (bw + 6), by, bw, 28), (s, e) => bot.Stop());
            // 3.11: abre o vídeo da última morte (aparece quando existe um)
            Btn(btnDeath, "Última morte", "\uE714", Theme.Red, new Rectangle(14 + CW - 12 - 64 - 6 - 116, StatusTop + 8, 116, 22), (s, e) => OpenDeathVideo());
            btnDeath.Font = Theme.F(7.5f, FontStyle.Bold); btnDeath.Visible = false;
            // 3.47 (pedido de 10/12 01:13): zerar o tempo/mobs/EXP da caçada — a de antes fica no Histórico
            Btn(btnReset, "Zerar", "\uE72C", Theme.Amber, new Rectangle(14 + CW - 12 - 64, StatusTop + 8, 64, 22), (s, e) =>
            {
                if (MessageBox.Show(this, "Zerar a caçada? O tempo, os mobs, a EXP e o loot recomeçam do zero.\nOs números de agora ficam guardados no Histórico.", "Nvs Hunting", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                bot.ResetHunt(); Invalidate();
            });
            btnReset.Font = Theme.F(7.5f, FontStyle.Bold);
            foreach (var bb in new[] { btnStart, btnPause, btnStop }) bb.Font = Theme.F(8.5f, FontStyle.Bold);

            log.Bounds = new Rectangle(16, LogTop + 36, CW - 4, LiveH - RB - 30 - (LogTop + 36) - 4);
            log.BorderStyle = BorderStyle.None;
            log.BackColor = Theme.Panel; log.ForeColor = Theme.Text;
            log.DrawMode = DrawMode.OwnerDrawVariable; log.Font = Theme.F(8.25f);
            log.MeasureItem += (s, e) =>
            {
                var it = (LogLine)log.Items[e.Index];
                var sz = e.Graphics.MeasureString(it.Msg, log.Font, LogTextW);
                e.ItemHeight = Math.Min(120, Math.Max(20, (int)Math.Ceiling(sz.Height) + 6));
            };
            log.IntegralHeight = false;
            log.DrawItem += DrawLog;
            // 1.81: botão direito no Ao vivo copia tudo (para colar na conversa e eu ver o que aconteceu)
            log.MouseUp += (s0, e0) =>
            {
                if (e0.Button != MouseButtons.Right || allLog.Count == 0) return;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Nvs Hunting v" + Program.Version + " — Ao vivo");
                foreach (var o in allLog) sb.AppendLine(o.Full);
                try { Clipboard.SetText(sb.ToString()); AddLog("Ao vivo copiado (" + allLog.Count + " linhas) — é só colar (Ctrl+V) na conversa", LogKind.Good); }
                catch { AddLog("Não consegui copiar o Ao vivo agora — tente de novo", LogKind.Warn); }
            };
            Controls.Add(log);

            foreach (var pnl in new[] { settings, routePanel, classPanel })
            {
                pnl.Bounds = new Rectangle(14, Top0, CW, 200); pnl.BackColor = Color.Transparent; pnl.AutoScroll = false; pnl.Visible = false;
                pnl.Scroll += (s1, e1) => Invalidate(true);   // 4.09: as caixas dos cartões andam junto   // 4.02: fundo transparente (pergaminho) — redesenha ao rolar
                var pp = pnl;
                pp.HandleCreated += (s0, e0) => { try { Native.SetWindowTheme(pp.Handle, "DarkMode_Explorer", null); } catch { } };
                Controls.Add(pnl);
            }
            // 4.04: ao abrir, as teclas que o bot usa saem da lista de magias (algumas tinham ficado vazias no config)
            try
            {
                if (!string.IsNullOrEmpty(cfg.ClassSel))
                {
                    var allc = Catalog.Merge(SpellBook.Load(SpellBook.WowDirs(cfg))); ClassData cdc;
                    if (allc.TryGetValue(cfg.ClassSel, out cdc) && cdc != null) { SpellBook.Apply(cfg, cfg.ClassSel, cdc, true); cfg.Save(); }
                }
            }
            catch { }
            BuildSettings();
            BuildRoute();
            BuildClass();
            UpdateTabs();
            log.HandleCreated += (s0, e0) => { try { Native.SetWindowTheme(log.Handle, "DarkMode_Explorer", null); } catch { } };
            if (log.IsHandleCreated) try { Native.SetWindowTheme(log.Handle, "DarkMode_Explorer", null); } catch { }

            bot.OnAlarm += Alarm;
            // 4.31: avisos e comandos pelo Telegram (no lugar do e-mail da 4.23–4.25)
            telegram = new TelegramLink(cfg, TelegramCommand, AddLog);
            // 4.33 (pedido de 20/12: "quero aviso se morrer"): a morte tem aviso próprio, com tela e estatísticas (antes vinha como "O bot parou")
            bot.OnStopped += m => TellStopped(m.StartsWith("Seu personagem morreu") ? "💀 MORREU — " + m + " O bot parou." : "🛑 O bot parou: " + m, true);
            bot.OnAlert += m =>
            {
                if (m.StartsWith("Subiu de nível")) telegram.Notify(new TgReply { Text = "🎉 <b>Subiu de nível!</b>\n\n" + HuntStatusText(), Photo = WowShot(), Html = true });
                else if (m.StartsWith("Pet:")) telegram.Notify(new TgReply { Text = "🐾 <b>" + TgReply.Esc(m.Substring(4).Trim()) + "</b>", Photo = WowShot(), Html = true });   // 4.51 (Regra 30)
                else if (m.StartsWith("Queda:")) telegram.Notify(new TgReply { Text = "🔌 <b>" + TgReply.Esc(m.Substring(6).Trim()) + "</b>", Photo = WowShot(), Html = true });   // 4.79 (Regra 4)
                else if (m.StartsWith("Frente:"))   // 4.80 (Regra 117): a 1ª linha em negrito. A foto só vai com o WoW na frente: as outras janelas dele não saem do PC
                {
                    var l = m.Substring(7).Trim().Split(new[] { '\n' }, 2);
                    telegram.Notify(new TgReply { Text = "🪟 <b>" + TgReply.Esc(l[0]) + "</b>\n" + TgReply.Esc(l[1]), Photo = WowShot(), Html = true });
                }
                else if (m.StartsWith("Bolsa cheia")) telegram.Notify(new TgReply { Text = "🎒 <b>Bolsa cheia!</b>\nParei de pegar loot — a caçada segue só pela EXP. Este aviso vem uma vez por caçada.", Photo = WowShot(), Html = true });
            };
            bot.OnDeathVideo += p => telegram.Notify(new TgReply { Text = "🎬 Os últimos segundos antes da morte", Video = p });
            telegram.Start();
            Background("Atualização", CheckUpdate);   // procura atualização sozinho ao abrir
            // 3.05: já instala/atualiza o addon NvsBeacon ao abrir o app (com o WoW aberto) — basta um /reload no jogo
            Background("Addon", () =>
            {
                if (Beacon.RunningWowDirs().Length == 0) return;
                Beacon.SetOpenKey(cfg.OpenBag ? cfg.KeyOpenBag : "");
                string r = Beacon.Install();
                if (r.StartsWith("novo:")) AddLog("Addon NvsBeacon instalado/atualizado (agora aceito pelo WoW: Forever). Feche o WoW e abra de novo (o WoW só relê o .toc ao abrir) e confira se ele está ligado na lista de AddOns.", LogKind.Warn);
            });
            tick.Tick += (s, e) => { if (bot.State != RunState.Running) bot.Avoid = Bounds; bot.PeekIdle(); WalletTick(); Refresh2(); StuckWatch(); };
            tick.Start();
            anim.Tick += (s, e) => { try { KeepOverWow(); } catch { } Animate(); };
            anim.Start();
            avgXpH = AverageXpHour();
            AddLog("Abra o WoW, posicione o personagem e clique Iniciar (F9).", LogKind.Info);
            if (cfg.LoadNote != null) AddLog(cfg.LoadNote, LogKind.Warn);   // 4.29
            if (!cfg.HasPetSlot && string.IsNullOrEmpty(cfg.KeyPet)) AddLog("Marque o pet: no WoW, ponha o mouse em cima do ícone de invocar o pet e aperte F8.", LogKind.Warn);
        }

        const int StatusTop = Top0, StatusH = 112, FightTop = StatusTop + StatusH + 10, FightH = 152, TileTop = FightTop + FightH + 10, TileH = 58, LogTop = TileTop + TileH + 10;
        static int LogTextW { get { return CW - 4 - 58 - 10 - SystemInformation.VerticalScrollBarWidth; } }

        void Tab(TabBtn b, string text, int idx, int x)
        {
            int tw = (W - 20 - 12) / 4;
            b.Text = text; b.Bounds = new Rectangle(x, NavY + 6, tw, 30);
            b.Click += (s, e) => { tab = idx; UpdateTabs(); };
            Controls.Add(b);
        }

        void Btn(FlatButton b, string text, string glyph, Color accent, Rectangle r, EventHandler click)
        {
            b.Text = text; b.Glyph = glyph; b.Accent = accent; b.Bounds = r; b.Click += click; Controls.Add(b);
        }

        // altura do conteúdo de um painel (para a janela crescer até caber tudo, sem barra de rolagem)
        static int ContentBottom(Control p)
        {
            int b = 0;
            foreach (Control c in p.Controls) if (c.Visible || !p.Visible) b = Math.Max(b, c.Bottom);
            return b;
        }

        void UpdateTabs()
        {
            try { UpdateTabs0(); } finally { if (IsHandleCreated) BeginInvoke(new Action(() => SyncBackdrop(true))); }   // 4.25: fundo (raios só fora da Caçada)
        }
        void UpdateTabs0()
        {
            SetNoActivate(tab == 0);
            if (!compact && IsHandleCreated)
            {
                // 4.13: Caçada = layered (por pixel); Rota/Classe/Ajustes = cor-chave (vidro)
                bool glass = tab != 0;
                if (FloatLive) { if (!TransparencyKey.IsEmpty) TransparencyKey = Color.Empty; SetLayered(true); }
                else if (glass) { SetLayered(false); BackColor = Theme.Key; if (TransparencyKey != Theme.Key) TransparencyKey = Theme.Key; }
                else { SetLayered(false); if (!TransparencyKey.IsEmpty) TransparencyKey = Color.Empty; BackColor = Theme.Bg; }   // Caçada de reserva
                if (Theme.Glass != glass) { Theme.Glass = glass; Invalidate(true); }
            }
            // 4.09b: a Caçada é desenhada à mão (flutuante); se a janela não conseguir ficar "layered", volta a de antes com os botões
            bool live = tab == 0 && !compact && !layered;
            log.Visible = live;
            foreach (var bb in new Control[] { btnStart, btnPause, btnStop }) bb.Visible = live;
            btnDeath.Visible = live && deathVideo != null;
            btnReset.Visible = live;
            foreach (var tb in new[] { tabLive, tabSet, tabRoute, tabClass }) tb.Visible = false;   // 4.12: abas = palavras desenhadas no cabeçalho
            settings.Visible = tab == 1 && !compact; routePanel.Visible = tab == 2 && !compact; classPanel.Visible = tab == 3 && !compact;
            var panel = tab == 1 ? settings : tab == 2 ? routePanel : tab == 3 ? classPanel : null;
            var wa = Screen.FromControl(this).WorkingArea;
            Theme.Scaled.RemoveWhere(c => c.IsDisposed);
            foreach (var pp in new[] { settings, routePanel, classPanel }) ScaleTree(pp);   // 4.20: tudo na escala da tela
            if (panel != null)
            {
                // 3.00: cabe na tela; se não couber (Ajustes em tela baixa), o painel rola
                int contentH = Math.Max(Zi(40), ContentBottom(panel) - panel.AutoScrollPosition.Y), maxH = wa.Height - Zi(Top0 + 34 + RB) - 2;
                if (contentH > maxH)
                {
                    // 3.03: só a barra de cima para baixo — o painel fica 17 px mais largo (cabe a barra) e a lateral é desligada
                    int sbw = SystemInformation.VerticalScrollBarWidth;
                    panel.Bounds = new Rectangle(Zi(W - 1 - CW) - sbw, Zi(Top0), Zi(CW) + sbw, maxH);
                    panel.AutoScroll = false;
                    panel.HorizontalScroll.Maximum = 0; panel.HorizontalScroll.Enabled = false; panel.HorizontalScroll.Visible = false;
                    panel.VerticalScroll.Visible = true;
                    panel.AutoScroll = true;
                }
                else { panel.AutoScroll = false; panel.Bounds = new Rectangle(Zi(14), Zi(Top0), Zi(CW), contentH); }
            }
            tabLive.Selected = tab == 0; tabSet.Selected = tab == 1; tabRoute.Selected = tab == 2; tabClass.Selected = tab == 3;
            foreach (var tb in new[] { tabLive, tabSet, tabRoute, tabClass }) tb.Invalidate();
            if (compact) return;
            int newH = panel == null ? LiveH : Math.Max(Zi(420 + RT + RB), Zi(Top0) + panel.Height + Zi(34 + RB));
            newH = Math.Min(newH, wa.Height);
            int newW = panel == null ? W : Zi(W);   // 4.20: abas de configuração na escala da tela
            if (layered && FloatLive) { newW = Zi(W); newH = Math.Min(Zi(FullFloatH), wa.Height); }   // 4.18/4.20
            if (ClientSize.Height != newH || ClientSize.Width != newW)
            {
                ClientSize = new Size(newW, newH);
                if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
                if (Right > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);   // 4.20: ficou maior — não sai da tela
            }
            Invalidate();
        }

        // ---------------- peças das abas ----------------

        Label Lbl(string t, int x, int y, int w, Color c, float size = 8.25f)
        {
            var l = new HaloLabel { Text = t, Left = x, Top = y, Width = w, Height = 18, ForeColor = c, BackColor = Color.Transparent, Font = Theme.F(size) };
            host.Controls.Add(l); return l;
        }

        TextBox Box(string val, int x, int y, int w, Action<string> set)
        {
            var t = new TextBox
            {
                Text = val, Left = x, Top = y, Width = w, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9f), TextAlign = HorizontalAlignment.Center
            };
            t.TextChanged += (s, e) => { set(t.Text.Trim()); cfg.Save(); };
            host.Controls.Add(t); return t;
        }

        // 1.90: caixa de atalho (clica, aperta a tecla — ALT+3 vale — e ela sai sozinha). 3.00: encostada à direita do cartão.
        TextBox KBox(string val, int y, Action<string> set, int right = -1)
        {
            int r = right < 0 ? host.Width - 12 : right;
            var t = new KeyBox { Top = y, Font = Theme.F(8.5f, FontStyle.Bold), Text = val ?? "", MaxW = 70, MinW = 34 };
            t.Fit();
            t.Left = r - t.Width;
            t.SizeChanged += (s, e) => t.Left = (int)Math.Round(r * Theme.ZOf(t)) - t.Width;   // 4.20
            t.TextChanged += (s, e) => { set(t.Text.Trim()); cfg.Save(); };
            host.Controls.Add(t); t.BringToFront(); return t;
        }

        // linha "nome .......... [chave]"
        DarkCheck Toggle(string text, bool val, int y, Action<bool> set)
        {
            var c = new DarkCheck { Text = text, Checked = val, Left = 12, Top = y, Width = host.Width - 24, SwitchRight = true };
            c.CheckedChanged += (s, e) => { set(c.Checked); cfg.Save(); };
            host.Controls.Add(c); return c;
        }

        Label RowLbl(string text, int y) { return Lbl(text, 12, y + 4, host.Width - 110, Theme.Sub); }

        // linha "nome ........ ◀ valor ▶" (clique na metade direita sobe; na esquerda ou botão direito desce)
        Label Cycler<T>(string label, int y, T[] opts, int defIdx, Func<T> get, Action<T> set, Func<T, string> fmt)
        {
            var name = RowLbl(label, y);
            var v = new HaloLabel { AutoSize = true, Top = y + 4, ForeColor = Theme.Purple, BackColor = Color.Transparent, Font = Theme.F(8.25f, FontStyle.Bold), Cursor = Cursors.Hand };
            int right = host.Width - 12;
            // 3.04: o nome da linha não pode passar por cima do valor (o rótulo transparente cobria o começo do valor)
            Action fitName = () => { float z = Theme.ZOf(v); v.Left = (int)Math.Round(right * z) - v.Width; name.Width = Math.Max((int)(40 * z), v.Left - name.Left - (int)(6 * z)); };   // 4.20
            v.SizeChanged += (s, e) => fitName();
            Action show = () => { v.Text = "◀ " + fmt(get()) + " ▶"; fitName(); };
            host.Controls.Add(v); v.BringToFront();
            show();
            v.MouseDown += (s2, e2) =>
            {
                int i = Array.IndexOf(opts, get()); if (i < 0) i = defIdx;
                i = e2.Button == MouseButtons.Right || e2.X < v.Width / 2 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                set(opts[i]); cfg.Save(); show();
            };
            return v;
        }

        // cartão de seção: abre (host = cartão) e fecha (altura pelo conteúdo, empilha no painel)
        CardPanel OpenCard(Panel outer, string title)
        {
            var c = new CardPanel { Title = title, Left = 0, Top = ContentBottom(outer) + (outer.Controls.Count > 0 ? 10 : 0), Width = CW, Height = 40 };
            outer.Controls.Add(c);
            host = c; return c;
        }
        static void FitCard(CardPanel c) { float z = Theme.ZOf(c); c.Height = Math.Max((int)(36 * z), ContentBottom(c) + (int)Math.Round(10 * z)); }   // 4.20: escala
        static void Restack(Panel outer)
        {
            int y = 0;
            foreach (Control c in outer.Controls) { if (!c.Visible && outer.Visible) continue; c.Top = y; y = c.Bottom + (int)Math.Round(10 * Theme.ZOf(c)); }
        }

        // ---------------- aba Ajustes ----------------
        // 3.00: em cartões; todo liga/desliga é chave. Saíram (a pedido): radar, tecla de abrir a bolsa, aprendizado e atualização.
        void BuildSettings()
        {
            var outer = settings;
            // modo
            var mode = new Panel { Left = 0, Top = 0, Width = CW, Height = 48, BackColor = Color.Transparent };   // 4.02: pergaminho
            outer.Controls.Add(mode);
            int mw = (CW - 6) / 2;
            var mHunt = new TabBtn { Text = "Caçar sozinho", Sub = "puxa mob isolado", Bounds = new Rectangle(0, 0, mw, 46) };
            var mDef = new TabBtn { Text = "Só me defender", Sub = "ataca quem bater", Bounds = new Rectangle(mw + 6, 0, mw, 46) };
            Action showMode = () => { mHunt.Selected = !cfg.OnlyDefend; mDef.Selected = cfg.OnlyDefend; mHunt.Invalidate(); mDef.Invalidate(); };
            mHunt.Click += (s, e) => { cfg.OnlyDefend = false; cfg.Save(); showMode(); };
            mDef.Click += (s, e) => { cfg.OnlyDefend = true; cfg.Save(); showMode(); };
            mode.Controls.Add(mHunt); mode.Controls.Add(mDef); showMode();

            var c1 = OpenCard(outer, "Caça");
            int y = 28;
            // 4.21 (pedido de 16/12 23:18): "Distância para puxar" saiu — mob com a barra de vida à vista sempre vale
            Cycler("Mobs aceitos", y, new[] { 1, 2, 3 }, 0, () => cfg.MobLevels, v => cfg.MobLevels = v, v => new[] { "", "Verde · amarelo", "Até laranja", "Todos" }[Math.Max(1, Math.Min(3, v))]); y += 26;
            Toggle("Não puxar mob em grupo", cfg.GroupAvoid, y, v => cfg.GroupAvoid = v); y += 26;
            Cycler("Espera o grupo separar", y, new[] { 10, 25, 45, 60 }, 1, () => cfg.GroupWaitSec, v => cfg.GroupWaitSec = v, v => "até " + v + " s"); y += 26;
            Cycler("Longe do ponto, no máximo", y, new[] { 0.1, 0.2, 0.3, 0.4, 0.6, 0.8, 1.0, 1.5, 2.0, 3.0 }, 7, () => cfg.MaxRoam, v => cfg.MaxRoam = v, v => v.ToString("0.0")); y += 26;
            Toggle("Voltar ao ponto de partida", cfg.ReturnHome, y, v => cfg.ReturnHome = v);
            FitCard(c1);

            var c2 = OpenCard(outer, "Descanso e risco");
            y = 28;
            Cycler("Só caça com vida acima de", y, new[] { 50, 60, 70, 80, 90 }, 2, () => cfg.RestHpPct, v => cfg.RestHpPct = v, v => v + "%"); y += 26;
            Cycler("Só caça com mana acima de", y, new[] { 0, 30, 40, 50, 60, 70, 80, 90, 100 }, 0, () => cfg.RestManaPct, v => cfg.RestManaPct = v, v => v == 0 ? "Auto" : v + "%"); y += 26;
            // 3.99: mana alta no começo da luta → debuffs e só Drenar Vida (sem varinha)
            Cycler("Só Drenar Vida com mana acima de", y, new[] { 0, 50, 60, 70, 80, 90, 100 }, 4, () => cfg.DrainManaPct, v => cfg.DrainManaPct = v, v => v == 0 ? "não" : v + "%"); y += 26;
            Toggle("Descansar antes de puxar outro mob", cfg.RestBeforePull, y, v => cfg.RestBeforePull = v); y += 26;
            RowLbl("Tecla de comer/beber (opcional)", y); KBox(cfg.RestKey, y, v => cfg.RestKey = v.Trim()); y += 26;
            Toggle("Sentar quando descansar", cfg.SitRest, y, v => cfg.SitRest = v); y += 26;   // 3.28
            RowLbl("Tecla de sentar do WoW", y); KBox(cfg.KeySit, y, v => cfg.KeySit = v.Trim()); y += 26;
            RowLbl("Tecla \"Visão 1\" da câmera (WoW)", y); KBox(cfg.KeyCamera, y, v => cfg.KeyCamera = v.Trim()); y += 26;   // 3.39
            RowLbl("Tecla da Pedra de Vida/poção", y); KBox(cfg.KeyStone, y, v => cfg.KeyStone = v.Trim()); y += 26;
            Cycler("Usa a pedra com vida abaixo de", y, new[] { 20, 25, 30, 35, 40, 50 }, 3, () => cfg.StoneHp, v => cfg.StoneHp = v, v => v + "%"); y += 26;
            Cycler("Em perigo, usa mais cedo", y, new[] { 0, 50, 60, 70 }, 2, () => cfg.DangerHp, v => cfg.DangerHp = v, v => v == 0 ? "não" : v + "%");
            FitCard(c2);

            var c3 = OpenCard(outer, "Saque e bolsa");
            y = 28;
            Toggle("Pegar saque (G + F)", cfg.AutoLoot, y, v => cfg.AutoLoot = v); y += 26;
            Toggle("F anda até o corpo (Mover por clique)", cfg.ClickMoveLoot, y, v => cfg.ClickMoveLoot = v); y += 26;
            // 1.94: abrir mariscos/bolsinhas fora de luta (o addon liga a tecla no WoW; vale depois de /reload)
            Toggle("Abrir mariscos e bolsinhas", cfg.OpenBag, y, v => { cfg.OpenBag = v; Beacon.SetOpenKey(v ? cfg.KeyOpenBag : ""); if (v) AddLog("Abrir itens da bolsa: não funciona com o addon atual (a parte do addon que abre os itens está desligada desde a 4.42) — ligado, mas nada vai ser aberto", LogKind.Warn); }); y += 26;
            Cycler("Abrir a cada", y, new[] { 5, 10, 15, 20, 30, 60 }, 2, () => cfg.OpenBagEveryMin, v => cfg.OpenBagEveryMin = v, v => v + " min (sem luta)"); y += 26;
            // 3.54 (pedido de 10/12 23:03): bolsa de almas nova (16) — o Drenar Alma para de drenar nesse número
            Cycler("Máximo de almas", y, new[] { 10, 12, 14, 16, 20, 24, 28, 32 }, 3, () => cfg.MaxShards, v => cfg.MaxShards = v, v => v + " almas"); y += 26;
            // 3.68 (pedido por voz de 11/12 20:02): Canibalizar como opção nos Ajustes
            Toggle("Canibalizar o corpo depois do loot (" + cfg.KeyCannibalize + ")", cfg.UseCannibalize, y, v => cfg.UseCannibalize = v); y += 26;
            Cycler("Canibalizar com vida abaixo de", y, new[] { 50, 60, 70, 80, 85, 90, 95 }, 4, () => cfg.CannibalizeBelowHp, v => cfg.CannibalizeBelowHp = v, v => v + "%");
            FitCard(c3);

            var c4 = OpenCard(outer, "Teclas do jogo");
            y = 28;
            Lbl("Interagir", 12, y + 4, 70, Theme.Sub); KBox(cfg.InteractKey, y, v => cfg.InteractKey = v, 150);
            Lbl("Último alvo", 180, y + 4, 90, Theme.Sub); KBox(cfg.LastTargetKey, y, v => cfg.LastTargetKey = v);
            y += 26;
            Lbl("As magias, a ordem do ataque, o buff e o pet ficam na aba Classe.", 12, y + 2, CW - 24, Theme.Dim, 7.5f);
            FitCard(c4);

            var c5 = OpenCard(outer, "Avisos");
            // 4.79 (Regra 4): com o servidor caído, volta sozinho
            Toggle("Voltar sozinho se o servidor cair", cfg.AutoReconnect, 28, v => cfg.AutoReconnect = v);
            Lbl("Clica em Reconectar e Entrar no mundo. Não digita senha.", 12, 54, CW - 24, Theme.Dim, 7.5f);
            y = 48;   // o resto dos Avisos desce
            Toggle("Alarme se morrer ou desconectar", cfg.AlarmSound, y + 28, v => cfg.AlarmSound = v);
            // 3.11: câmera de morte
            Toggle("Câmera de morte (vídeo dos últimos 30 s)", cfg.DeathCam, y + 54, v => cfg.DeathCam = v);
            var vLast = new FlatButton { Text = "Ver última morte", Accent = Theme.Purple, Bounds = new Rectangle(12, y + 84, 140, 24), Font = Theme.F(7.75f, FontStyle.Bold) };
            vLast.Click += (s2, e2) => OpenDeathVideo();
            var vDir = new FlatButton { Text = "Abrir pasta", Accent = Theme.Muted, Bounds = new Rectangle(158, y + 84, 96, 24), Font = Theme.F(7.75f, FontStyle.Bold) };
            vDir.Click += (s2, e2) => { try { System.IO.Directory.CreateDirectory(DeathCam.Folder); System.Diagnostics.Process.Start("explorer.exe", "\"" + DeathCam.Folder + "\""); } catch (Exception ex) { AddLog("Não abri a pasta: " + ex.Message, LogKind.Warn); } };
            host.Controls.Add(vLast); host.Controls.Add(vDir);
            Lbl("Fica em Vídeos\\Nvs Hunting (as 5 últimas mortes).", 12, y + 112, CW - 24, Theme.Dim, 7.5f);
            // 3.87 (pedido de 15/12 00:24): apagar os lugares perigosos (onde morreu) quando quiser
            var vDanger = new FlatButton { Text = "Apagar lugares perigosos (" + bot.DangerCount + ")", Accent = Theme.Red, Bounds = new Rectangle(12, y + 138, 210, 24), Font = Theme.F(7.75f, FontStyle.Bold) };
            vDanger.Click += (s2, e2) =>
            {
                int n = bot.DangerCount;
                bot.ClearDanger();
                vDanger.Text = "Apagar lugares perigosos (0)";
                AddLog(n > 0 ? "Apaguei " + n + " lugar(es) perigoso(s) — o bot volta a caçar perto deles" : "Não tinha lugar perigoso guardado", LogKind.Good);
            };
            host.Controls.Add(vDanger);
            Lbl("Onde o personagem morreu: o bot evita puxar mob ali.", 12, y + 166, CW - 24, Theme.Dim, 7.5f);
            // 4.31 (19/12): avisos e comandos pelo Telegram. A chave vai numa janela normal do Windows (a janela do app é
            // "vidro"/não ativa por causa do WoW — digitar nela não funcionou no PC dele, 17/12)
            var tOn = Toggle("Avisos no Telegram", cfg.TgOn, y + 194, v => cfg.TgOn = v);
            var tStat = Lbl(TelegramStatus(), 12, y + 252, CW - 24, Theme.Sub, 7.75f);
            var tCfg = new FlatButton { Text = "Configurar Telegram…", Accent = Theme.Purple, Bounds = new Rectangle(12, y + 222, 200, 24), Font = Theme.F(7.75f, FontStyle.Bold) };
            tCfg.Click += (s2, e2) =>
            {
                using (var d = new TelegramDialog(cfg, telegram)) d.ShowDialog(this);
                tStat.Text = TelegramStatus();
                if (tOn.Checked != cfg.TgOn) tOn.Checked = cfg.TgOn;
            };
            host.Controls.Add(tCfg);
            Toggle("Aceitar comandos do celular", cfg.TgRemote, y + 276, v => { cfg.TgRemote = v; telegram.Wake(); });
            Lbl("Mande status, print, pausar, continuar ou parar.", 12, y + 304, CW - 24, Theme.Dim, 7.5f);
            Lbl("Só a sua conversa é aceita.", 12, y + 322, CW - 24, Theme.Dim, 7.5f);
            FitCard(c5);

            var c6 = OpenCard(outer, "Leitura da tela");
            y = 28;
            Func<string, int, Label> rd = (name, yy) => { Lbl(name, 12, yy + 2, 160, Theme.Sub); var l = new HaloLabel { Left = CW - 12 - 150, Width = 150, Height = 18, Top = yy + 2, TextAlign = ContentAlignment.TopRight, ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.F(8.25f, FontStyle.Bold) }; host.Controls.Add(l); return l; };
            lblRdPos = rd("Posição (minimapa)", y); y += 22;
            lblRdBeacon = rd("Addon NvsBeacon", y); y += 22;
            lblRdBuff = rd("Buff (F7 marca)", y); y += 22;
            lblRdPet = rd("Pet (F8 marca)", y); y += 22;
            FitCard(c6);

            // 3.05: botão de procurar atualização de volta (pedido de 08/12)
            var c7 = OpenCard(outer, "App");
            var up = new FlatButton { Text = "Procurar atualização", Accent = Theme.Fel, Bounds = new Rectangle(12, 30, 150, 26), Font = Theme.F(8f, FontStyle.Bold) };
            up.Click += (s2, e2) => { AddLog("Procurando atualização…", LogKind.Info); Background("Atualização", () => CheckUpdate(true)); };
            host.Controls.Add(up);
            Lbl("v" + Program.Version + " instalada", 172, 35, 160, Theme.Muted);
            // 4.19 (pedido de 16/12 21:25: "o máximo de pixels"): o monitor tem um número fixo de pixels — a única forma de cada
            // letra/poção ganhar mais pixels é desenhar maior. Caçada e régua acompanham este tamanho (e a escala do Windows).
            Cycler("Tamanho do visual", 66, new[] { 100, 115, 125, 150, 175, 200 }, 2, () => cfg.UiSize, v => { cfg.UiSize = v; BeginInvoke(new Action(() => ApplySize(v))); }, v => v + "%");
            // 4.25 (pedido de 17/12 12:51): fundo ametista da janela completa — quanto ele cobre (50% = metade transparente)
            Cycler("Fundo da janela", 92, new[] { 0, 30, 40, 50, 60, 70, 80 }, 3, () => cfg.BackdropPct, v => { cfg.BackdropPct = v; BeginInvoke(new Action(() => SyncBackdrop(true))); }, v => v == 0 ? "sem fundo" : v + "%");
            // 4.26 (17/12 15:58: "borrado, a imagem está ruim"): o que aparece atrás vira vidro fosco (o Windows desfoca)
            Toggle("Desfocar o que fica atrás (vidro fosco)", cfg.BackdropBlur, 118, v =>
            {
                cfg.BackdropBlur = v;
                if (backdrop != null && !backdrop.IsDisposed) { backdrop.BlurWanted = v; backdrop.ApplyBlur(); if (v && !backdrop.BlurOk) AddLog("O Windows não deixou desfocar o fundo — fica só a cor", LogKind.Warn); }
            });
            // 4.49 (Regra 28, pedido de 20/12): sair sozinho de uma versão com problema quando não dá para pedir conserto
            autoUpd = Toggle("Atualizar sozinho ao abrir", cfg.AutoUpdate, 144, v =>
            {
                if (quietUpd) return;
                cfg.AutoUpdate = v;
                if (v) { AddLog("Atualizar sozinho religado — procurando a versão mais nova…", LogKind.Info); Background("Atualização", () => CheckUpdate(true)); }
                else AddLog("Atualizar sozinho desligado — o app fica na v" + Program.Version + " até você religar", LogKind.Info);
            });
            var back = new FlatButton { Text = "Voltar para a versão que deu certo", Accent = Theme.Amber, Bounds = new Rectangle(12, 174, 250, 26), Font = Theme.F(8f, FontStyle.Bold) };
            back.Click += (s2, e2) => { AddLog("Vendo qual é a versão que deu certo…", LogKind.Info); Background("Voltar de versão", GoBack); };
            host.Controls.Add(back);
            Lbl("Volta para a versão boa e para de atualizar sozinho.", 12, 204, CW - 24, Theme.Dim, 7.5f);
            FitCard(c7);
            host = settings;
            UpdateMarks();
        }

        // 4.20: troca o tamanho na hora — remonta as três abas na escala nova
        void ApplySize(int pct)
        {
            try
            {
                zoomPct = pct; uiScale = -1; float s0 = S;
                Theme.Scaled.Clear();
                foreach (var pp in new[] { settings, routePanel, classPanel })
                    foreach (Control old in pp.Controls.Cast<Control>().ToList()) { pp.Controls.Remove(old); old.Dispose(); }
                routeList = null; routeCard = null; routeMap = null;
                var h0 = host;
                BuildSettings(); BuildRoute(); BuildClass();
                host = h0 ?? settings;
                UpdateTabs();
                if (layered) RenderLayered(); else Invalidate(true);
                AddLog("Tamanho do visual: " + pct + "%", LogKind.Info);
            }
            catch (Exception ex) { AddLog("Não consegui mudar o tamanho agora (" + ex.Message + ") — vale quando abrir o app de novo", LogKind.Warn); }
        }

        // ---------------- aba Classe ----------------
        TextBox boxOpener, boxLoop, boxBuff; SpellsForm spellsForm;

        // tecla → nome da magia (do que foi escolhido na caixa de magias)
        Dictionary<string, string> KeyNames()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string cls = string.IsNullOrEmpty(cfg.ClassSel) ? "WARLOCK" : cfg.ClassSel;   // 3.17: igual à caixa de magias
            try { foreach (var kv in SpellBook.Binds(cfg, cls)) if (kv.Value.Value.Length > 0 && !d.ContainsKey(kv.Value.Value)) d[kv.Value.Value] = NiceName(kv.Key, "Tecla " + kv.Value.Value); } catch { }
            return d;
        }
        Dictionary<string, string> keyNames = new Dictionary<string, string>();

        // 3.18 (print de 08/12: "#5500", "#712"…): a caixa de magias guarda cada magia pelo número dela ("#id").
        // Aqui vira o nome (do arquivo que a caixa já baixou); sem o nome ainda, usa o texto de reserva.
        static string NiceName(string bindKey, string fallback)
        {
            if (string.IsNullOrEmpty(bindKey) || bindKey[0] != '#') return string.IsNullOrEmpty(bindKey) ? fallback : bindKey;
            int id;
            if (int.TryParse(bindKey.Substring(1), out id))
            {
                var w = Wowhead.Get(id);
                if (w != null && !string.IsNullOrEmpty(w.Name)) return w.Name;
            }
            return fallback;
        }

        void BuildClass()
        {
            var outer = classPanel;
            foreach (Control old in outer.Controls.Cast<Control>().ToList()) { outer.Controls.Remove(old); old.Dispose(); }
            keyNames = KeyNames();
            string clsTok = string.IsNullOrEmpty(cfg.ClassSel) ? "WARLOCK" : cfg.ClassSel;   // 3.17: sem escolha salva = Bruxo, como a caixa de magias
            var binds = SpellBook.Binds(cfg, clsTok);

            // cabeçalho
            var c0 = OpenCard(outer, "");
            string cname = SpellBook.NameOf(clsTok);
            var av = new TabBtn { Text = cname.Substring(0, 1).ToUpperInvariant(), Selected = true, Bounds = new Rectangle(12, 12, 38, 38), Font = Theme.F(12f, FontStyle.Bold) };
            av.Click += (s, e) => OpenSpells();
            host.Controls.Add(av);
            Lbl(cname, 60, 12, 270, Theme.Text, 11f).Height = 22;
            int nk = binds.Count(kv => kv.Value.Value.Length > 0 && kv.Value.Key != SpellRole.None);
            Lbl(nk == 0 ? "Clique em \"Escolher e organizar magias\" lá embaixo" : nk + " magias com tecla" + (binds.Any(kv => kv.Value.Key == SpellRole.Pet) ? " · usa pet" : ""), 60, 34, 280, Theme.Muted, 7.75f);
            FitCard(c0);

            // ordem do ataque
            var c1 = OpenCard(outer, "Ordem do ataque"); c1.Right = "muda na caixa de magias";
            int y = 28, n = 0;
            foreach (var k in (cfg.KeyOpener ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                n++;
                string key = k.Trim(), nm;
                if (!keyNames.TryGetValue(key, out nm)) nm = "Tecla " + key;
                Lbl(n.ToString(), 12, y + 3, 18, Theme.Purple).Font = Theme.F(8.25f, FontStyle.Bold);
                Lbl(nm, 32, y + 3, 250, Theme.Text);
                KeyChip(key, y + 1);
                y += 24;
            }
            if (n == 0) { Lbl("Sem ataques ainda — escreva as teclas abaixo ou use a caixa de magias.", 12, y + 2, CW - 24, Theme.Muted, 7.75f); y += 22; }
            if (!string.IsNullOrEmpty(cfg.KeyLoop))
            {
                string nm; if (!keyNames.TryGetValue(cfg.KeyLoop, out nm)) nm = "loop";
                Lbl("↻  Depois: " + nm + " até o fim", 12, y + 3, 270, Theme.Purple);
                KeyChip(cfg.KeyLoop, y + 1);
                y += 24;
            }
            y += 4;
            Lbl("Teclas (ordem)", 12, y + 4, 92, Theme.Muted, 7.75f);
            boxOpener = Box(cfg.KeyOpener, 104, y, 70, v => cfg.KeyOpener = v);
            boxOpener.Leave += (s, e) => RebuildClassSoon();
            Lbl("Loop", 216, y + 4, 40, Theme.Muted, 7.75f);
            boxLoop = KBox(cfg.KeyLoop, y, v => { SpellBook.KeyTyped(cfg, SpellRole.Loop, cfg.KeyLoop, v); cfg.KeyLoop = v; RebuildClassSoon(); });   // 4.29: a lista de magias muda junto (senão voltava ao abrir)
            y += 28;
            Cycler("Fim do mob (Drenar)", y, new[] { 10, 15, 20, 25, 30 }, 1, () => cfg.FinisherHp, v => cfg.FinisherHp = v, v => "mob < " + v + "%");
            y += 28; Cycler("Só Drenar Vida (até matar)", y, new[] { 0, 30, 35, 40, 50, 60 }, 3, () => cfg.DrainOnlyHp, v => cfg.DrainOnlyHp = v, v => v == 0 ? "desligado" : "vida < " + v + "%");
            // 3.39 (pedido de 09/12 22:24): o "Canalizar" (Drenar Vida) só com a vida até X% ou com 2 mobs batendo; senão o loop (varinha)
            y += 28; Cycler("Canalizar só com vida até", y, new[] { 40, 50, 60, 70, 75, 80, 90, 100 }, 4, () => cfg.ChannelBelowHp, v => cfg.ChannelBelowHp = v, v => v >= 100 ? "sempre" : v + "% (até " + Math.Min(100, v + 10) + "%; ou 2 mobs)");
            FitCard(c1);

            // quando usar
            var c2 = OpenCard(outer, "Quando usar");
            y = 28;
            string buffName = binds.Where(kv => kv.Value.Key == SpellRole.Buff).Select(kv => NiceName(kv.Key, null)).FirstOrDefault(nmx => nmx != null);
            string petName = binds.Where(kv => kv.Value.Key == SpellRole.Pet).Select(kv => NiceName(kv.Key, null)).FirstOrDefault(nmx => nmx != null);
            Toggle("Manter buff" + (buffName != null ? " · " + buffName : ""), cfg.AutoBuff, y, v => cfg.AutoBuff = v); y += 26;
            Lbl("Tecla do buff", 30, y + 4, 90, Theme.Muted, 7.75f);
            lblBuffMark = Lbl("", 120, y + 4, 150, Theme.Muted, 7.75f);
            boxBuff = KBox(cfg.BuffKey, y, v => { SpellBook.KeyTyped(cfg, SpellRole.Buff, cfg.BuffKey, v); cfg.BuffKey = v.Trim(); UpdateMarks(); });
            y += 28;
            Toggle("Reviver / chamar o pet" + (petName != null ? " · " + petName : ""), cfg.AutoPet, y, v => cfg.AutoPet = v); y += 26;
            Lbl("Botão do pet (mouse em cima + F8)", 30, y + 4, 210, Theme.Muted, 7.75f);
            lblPetMark = Lbl("", 250, y + 4, 90, Theme.Muted, 7.75f);
            y += 26;
            // 3.16: 2º mob na luta — Sedução da Súcubo (barra do pet) e Medo
            // 3.97 (pedido de 15/12 18:34: "substitui aqui"): Sedução e Medo saíram — o controle agora é o Uivo do Terror
            Toggle("Controlar quando vier mais de 1 mob", cfg.ControlAdds, y, v => cfg.ControlAdds = v); y += 26;
            Lbl("Uivo do Terror (3+ mobs / 2 em perigo)", 30, y + 4, 230, Theme.Muted, 7.75f);   // 4.22: regra 1 de 17/12
            KBox(cfg.KeyHowl, y, v => { SpellBook.KeyTyped(cfg, SpellRole.Control, cfg.KeyHowl, v); cfg.KeyHowl = v.Trim(); });
            y += 28;   // 4.05: Medo saiu (só o Uivo)
            foreach (var kv in binds.Where(kv => kv.Value.Value.Length > 0 && (kv.Value.Key == SpellRole.Finisher || kv.Value.Key == SpellRole.PetHeal || kv.Value.Key == SpellRole.Mana || kv.Value.Key == SpellRole.Emergency || kv.Value.Key == SpellRole.MakeStone)))
            {
                string nm = NiceName(kv.Key, SpellBook.RoleNames[(int)kv.Value.Key]);
                Lbl(nm + " · " + When(nm, kv.Value.Key), 12, y + 3, 280, Theme.Text).Font = Theme.F(8f);
                KeyChip(kv.Value.Value, y + 1);
                y += 24;
            }
            FitCard(c2);

            host = outer;
            var sp = new FlatButton { Text = "Escolher e organizar magias", Accent = Theme.Purple, Left = 0, Top = ContentBottom(outer) + 10, Width = CW, Height = 34, Font = Theme.F(9f, FontStyle.Bold) };
            sp.Click += (s, e) => OpenSpells();
            outer.Controls.Add(sp);
            var cap = new HaloLabel { Text = "Abre a caixa com todas as magias, os graus e as teclas", Left = 0, Top = sp.Bottom + 4, Width = CW, Height = 16, ForeColor = Theme.Dim, BackColor = Color.Transparent, Font = Theme.F(7.5f), TextAlign = ContentAlignment.MiddleCenter };
            outer.Controls.Add(cap);
            host = settings;
            if (lblRdPos != null) UpdateMarks();
        }

        string When(string name, SpellRole r)
        {
            switch (r)
            {
                case SpellRole.Finisher:
                    if (name.IndexOf("Vida", StringComparison.OrdinalIgnoreCase) >= 0 && cfg.KeyDrainLife.Length > 0)
                        return "vida < " + cfg.DrainOnlyHp + "%: só ele até matar (" + (cfg.DrainKeepKey.Length > 0 ? cfg.DrainKeepKey + " no mob" : "nada mais") + ")";
                    return "mob < " + Math.Max(cfg.FinisherHp, name.Contains("Alma") ? 30 : 0) + "%" + (name.Contains("Alma") ? ", almas < " + cfg.MaxShards : "");
                case SpellRole.PetHeal: return "pet < " + cfg.FunnelPetHp + "%";
                case SpellRole.Mana: return "mana < " + cfg.LifeTapMaxMana + "%";
                case SpellRole.Emergency:
                    if (SpellBook.IsDrainLife(name) && cfg.DrainOnlyHp > 0) return "vida < " + cfg.DrainOnlyHp + "%: só ele até matar (" + (cfg.DrainKeepKey.Length > 0 ? cfg.DrainKeepKey + " no mob" : "nada mais") + ")";
                    return "vida < " + cfg.StoneHp + "%";
                case SpellRole.MakeStone: return "fora de luta, sem pedra";
                case SpellRole.Channel: return "a luta toda · sem mana/silenciado: " + cfg.KeyLoop;
            }
            return SpellBook.RoleNames[(int)r];
        }

        void KeyChip(string key, int y)
        {
            var l = new HaloLabel { Text = key, AutoSize = true, Top = y + 2, ForeColor = Theme.Text, BackColor = Theme.Panel2, Font = Theme.F(8f, FontStyle.Bold), Padding = new Padding(4, 1, 4, 1) };
            host.Controls.Add(l);
            l.Left = CW - 12 - l.Width;
            l.SizeChanged += (s, e) => l.Left = (int)Math.Round((CW - 12) * Theme.ZOf(l)) - l.Width;   // 4.20
        }

        bool rebuildClassPending;
        void RebuildClassSoon()
        {
            if (rebuildClassPending || IsDisposed) return;
            rebuildClassPending = true;
            BeginInvoke(new Action(() =>
            {
                rebuildClassPending = false;
                if (classPanel.ContainsFocus) return;   // ainda digitando: refaz quando sair da caixa
                BuildClass(); if (tab == 3) UpdateTabs();
            }));
        }

        void OpenSpells()
        {
            if (spellsForm != null && !spellsForm.IsDisposed) { spellsForm.Activate(); return; }
            spellsForm = new SpellsForm(cfg);
            spellsForm.IconsSaved = () => bot.IconsSaved;
            spellsForm.Changed += () =>
            {
                BuildClass(); if (tab == 3) UpdateTabs();
                UpdateMarks();
                if (bot.State != RunState.Stopped) AddLog("Magias mudaram — valem a partir do próximo Iniciar (Parar → Iniciar)", LogKind.Info);
            };
            spellsForm.Show();
        }

        // ---------------- aba Rota ----------------
        Panel routeList; CardPanel routeCard; int routeShownAt = -2;

        void BuildRoute()
        {
            var outer = routePanel;
            // 1.99: rotas com nome (ficam no config.ini; escolhe com ◀ ▶, salva com nome, exclui)
            var c0 = OpenCard(outer, "");
            Lbl("Rota", 12, 13, 40, Theme.Muted);
            var rsel = new HaloLabel { AutoSize = true, Left = 52, Top = 13, ForeColor = Theme.Purple, BackColor = Color.Transparent, Font = Theme.F(8.5f, FontStyle.Bold), Cursor = Cursors.Hand };
            host.Controls.Add(rsel);
            var rDel = new FlatButton { Text = "Excluir", Accent = Theme.Red, Bounds = new Rectangle(CW - 12 - 64, 9, 64, 24), Font = Theme.F(7.5f, FontStyle.Bold) };
            host.Controls.Add(rDel);
            var rName = new TextBox { Left = 12, Top = 42, Width = CW - 24 - 124, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9f), Text = cfg.RouteName };
            host.Controls.Add(rName);
            var rSave = new FlatButton { Text = "Salvar com nome", Accent = Theme.Fel, Bounds = new Rectangle(CW - 12 - 118, 41, 118, 25), Font = Theme.F(7.5f, FontStyle.Bold) };
            host.Controls.Add(rSave);
            FitCard(c0);
            Action showSel = () =>
            {
                string nm = string.IsNullOrEmpty(cfg.RouteName) ? "(sem nome)" : cfg.RouteName;
                if (nm.Length > 24) nm = nm.Substring(0, 23) + "…";
                rsel.Text = "◀ " + nm + " ▶";
                rName.Text = cfg.RouteName;
                ShowRoute();
            };
            rsel.MouseDown += (s2, e2) =>
            {
                var names = new List<string> { "" };
                names.AddRange(cfg.RouteList().Select(kv => kv.Key));
                int i = names.IndexOf(cfg.RouteName); if (i < 0) i = 0;
                i = (i + (e2.Button == MouseButtons.Right || e2.X < 20 ? names.Count - 1 : 1)) % names.Count;
                cfg.SelectRoute(names[i]); bot.ReloadRoute(); showSel();
                AddLog(names[i].Length == 0 ? "Rota nova (sem nome): marque os pontos com F12 e salve com um nome" : "Rota \"" + names[i] + "\" escolhida (" + Bot.ParseRoute(cfg.Route).Count + " pontos)", LogKind.Info);
            };
            rSave.Click += (s2, e2) =>
            {
                string nm = Config.CleanName(rName.Text);
                if (nm.Length == 0) { AddLog("Escreva um nome para a rota na caixa ao lado de \"Salvar com nome\"", LogKind.Warn); return; }
                cfg.SaveRouteAs(nm); showSel();
                AddLog("Rota \"" + nm + "\" salva (" + Bot.ParseRoute(cfg.Route).Count + " pontos) — fica guardada, não precisa marcar de novo", LogKind.Good);
            };
            rDel.Click += (s2, e2) =>
            {
                if (string.IsNullOrEmpty(cfg.RouteName)) { AddLog("Escolha uma rota com nome (◀ ▶) para excluir", LogKind.Warn); return; }
                string nm = cfg.RouteName; cfg.DeleteRoute(nm); bot.ReloadRoute(); showSel();
                AddLog("Rota \"" + nm + "\" excluída", LogKind.Info);
            };

            // mapinho
            routeMap = new RouteMap { Bot = bot, Cfg = cfg, Left = 0, Top = ContentBottom(outer) + 10, Width = CW, Height = 190 };
            outer.Controls.Add(routeMap);

            // como andar
            var c1 = OpenCard(outer, "");
            int y = 10;
            Toggle("Andar pela rota", cfg.RouteOn, y, v => { cfg.RouteOn = v; bot.ReloadRoute(); routeMap.Invalidate(); }); y += 30;
            int sw = (CW - 24 - 6) / 2;
            var sCirc = new TabBtn { Text = "Em círculo", Bounds = new Rectangle(12, y, sw, 28) };
            var sBack = new TabBtn { Text = "Bate e volta", Bounds = new Rectangle(12 + sw + 6, y, sw, 28) };
            Action showSeg = () => { sCirc.Selected = !cfg.RouteBackForth; sBack.Selected = cfg.RouteBackForth; sCirc.Invalidate(); sBack.Invalidate(); routeMap.Invalidate(); };
            sCirc.Click += (s, e) => { cfg.RouteBackForth = false; cfg.Save(); showSeg(); };
            sBack.Click += (s, e) => { cfg.RouteBackForth = true; cfg.Save(); showSeg(); };
            host.Controls.Add(sCirc); host.Controls.Add(sBack); showSeg();
            y += 36;
            Toggle("Caçar mob que aparecer no caminho", cfg.RouteHuntOnWay, y, v => cfg.RouteHuntOnWay = v); y += 28;
            // 2.14: tempo máximo em cada ponto · 2.15: raio de chegada no ponto
            Cycler("Tempo máx. em cada ponto", y, new[] { 1, 2, 3, 5, 10, 0 }, 2, () => cfg.RouteStayMin, v => cfg.RouteStayMin = v, v => v == 0 ? "sem limite" : v + " min"); y += 28;
            Cycler("Conta como chegou a", y, new[] { 0.3, 0.6, 1.0, 1.5, 2.0 }, 1, () => cfg.RouteReach, v => cfg.RouteReach = v, v => v.ToString("0.0") + " do ponto");
            FitCard(c1);

            // pontos
            routeCard = OpenCard(outer, "Pontos");
            var rUndo = new FlatButton { Text = "Apagar último", Accent = Theme.Amber, Bounds = new Rectangle(CW - 12 - 64 - 6 - 96, 6, 96, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            var rClear = new FlatButton { Text = "Limpar", Accent = Theme.Red, Bounds = new Rectangle(CW - 12 - 64, 6, 64, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            rUndo.Click += (s2, e2) =>
            {
                var l = Bot.ParseRoute(cfg.Route);
                if (l.Count == 0) return;
                l.RemoveAt(l.Count - 1);
                cfg.Route = Bot.RouteText(l);
                cfg.SyncNamedRoute(); bot.ReloadRoute(); ShowRoute(); AddLog("Rota: último ponto apagado (" + l.Count + " ponto(s))", LogKind.Info);
            };
            rClear.Click += (s2, e2) => { cfg.Route = ""; cfg.SyncNamedRoute(); bot.ReloadRoute(); ShowRoute(); AddLog("Rota: pontos apagados — marque de novo com F12 dentro do WoW", LogKind.Info); };
            host.Controls.Add(rUndo); host.Controls.Add(rClear);
            routeList = new Panel { Left = 1, Top = 34, Width = CW - 2, Height = 10, BackColor = Color.Transparent };   // 4.02: pergaminho
            host.Controls.Add(routeList);
            host = settings;
            showSel();
        }

        void ShowRoute()
        {
            if (routeList == null) return;
            var pts = Bot.ParseRoute(cfg.Route);
            int n = pts.Count;
            routeCard.Title = n == 0 ? "Pontos · F12 marca" : n + (n == 1 ? " ponto" : " pontos") + " · F12 marca";
            routeCard.Invalidate();
            int cur = bot.RoutePoint; routeShownAt = cur;
            routeList.SuspendLayout();
            foreach (Control c in routeList.Controls.Cast<Control>().ToList()) { routeList.Controls.Remove(c); c.Dispose(); }
            int y = 0;
            if (n == 0)
            {
                routeList.Controls.Add(new HaloLabel { Text = "Nenhum ponto ainda. No WoW, aperte F12 onde quer passar.", Left = 11, Top = 2, Width = CW - 24, Height = 18, ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.F(8f) });
                y = 24;
            }
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool here = idx == cur;
                if (here) routeList.Controls.Add(new Panel { Left = 4, Top = y, Width = CW - 10, Height = 26, BackColor = Theme.HereBg });
                var num = new HaloLabel { Text = (idx + 1).ToString(), Left = 11, Top = y + 4, Width = 22, Height = 18, ForeColor = here ? Theme.Fel : Theme.Purple, BackColor = Color.Transparent, Font = Theme.F(8.25f, FontStyle.Bold) };
                var pos = new HaloLabel { Text = pts[idx] + (here ? "  — você está indo aqui" : ""), Left = 34, Top = y + 4, Width = 210, Height = 18, ForeColor = here ? Theme.Fel : Theme.Text, BackColor = Color.Transparent, Font = Theme.F(8.25f) };
                var up = new FlatButton { Text = "▲", Accent = Theme.Muted, Bounds = new Rectangle(CW - 12 - 3 * 26 - 4, y + 2, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold), Enabled = idx > 0 };
                var dn = new FlatButton { Text = "▼", Accent = Theme.Muted, Bounds = new Rectangle(CW - 12 - 2 * 26 - 2, y + 2, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold), Enabled = idx < n - 1 };
                var del = new FlatButton { Text = "✕", Accent = Theme.Red, Bounds = new Rectangle(CW - 12 - 26, y + 2, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
                up.Click += (s2, e2) => MoveRoutePoint(idx, -1);
                dn.Click += (s2, e2) => MoveRoutePoint(idx, 1);
                del.Click += (s2, e2) =>
                {
                    var l = Bot.ParseRoute(cfg.Route); if (idx >= l.Count) return;
                    l.RemoveAt(idx); cfg.Route = Bot.RouteText(l); cfg.SyncNamedRoute(); bot.ReloadRoute(); ShowRoute();   // 4.29: vale na hora, como os outros botões
                    AddLog("Rota: ponto " + (idx + 1) + " apagado (" + l.Count + " restantes)", LogKind.Info);
                };
                routeList.Controls.Add(num); routeList.Controls.Add(pos); routeList.Controls.Add(up); routeList.Controls.Add(dn); routeList.Controls.Add(del);
                if (here) { num.BackColor = Theme.HereBg; pos.BackColor = Theme.HereBg; num.BringToFront(); pos.BringToFront(); up.BringToFront(); dn.BringToFront(); del.BringToFront(); }
                y += 28;
            }
            if (Theme.Scaled.Contains(routeList)) ScaleTree(routeList);   // 4.20: linhas novas na escala da tela
            routeList.Height = (int)Math.Round((y + 2) * Theme.ZOf(routeList));
            routeList.ResumeLayout();
            FitCard(routeCard);
            if (routeMap != null) routeMap.Invalidate();
            if (tab == 2) UpdateTabs();
        }

        void MoveRoutePoint(int idx, int d)
        {
            var l = Bot.ParseRoute(cfg.Route);
            int j = idx + d; if (idx < 0 || idx >= l.Count || j < 0 || j >= l.Count) return;
            var t = l[idx]; l[idx] = l[j]; l[j] = t;
            cfg.Route = Bot.RouteText(l); cfg.SyncNamedRoute(); bot.ReloadRoute(); ShowRoute();
        }

        void Background(string what, Action work)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { work(); }
                catch (Exception ex) { AddLog(what + " falhou: " + ex.Message, LogKind.Error); }
            });
        }

        void Alarm(string msg)
        {
            if (!cfg.AlarmSound) return;
            new System.Threading.Thread(() =>
            {
                for (int i = 0; i < 8; i++)
                {
                    try { System.Media.SystemSounds.Hand.Play(); } catch { }
                    try { Console.Beep(1300, 350); Console.Beep(900, 350); } catch { System.Threading.Thread.Sleep(700); }
                    System.Threading.Thread.Sleep(500);
                }
            }) { IsBackground = true, Name = "NvsHuntingAlarme" }.Start();
        }

        // 4.23/4.31: aviso quando o bot para sozinho, quando fica 15 min sem matar/saquear rodando (travado) e quando o app
        // cai. Parar pelo botão/F-tecla não manda nada.
        void TellStopped(string why, bool stopped)
        {
            if (!TelegramLink.Ready(cfg)) return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<b>" + TgReply.Esc(why) + "</b>");
            sb.AppendLine();
            sb.Append(HuntStatusText(stopped));
            AppendRecent(sb, 6);
            telegram.Notify(new TgReply { Text = sb.ToString(), Photo = WowShot(), Html = true });
        }

        // a tela com o WoW na frente; null se outra janela está na frente (não manda outra coisa sem ele pedir)
        static byte[] WowShot()
        {
            try { return Wow.ForegroundWow() == IntPtr.Zero ? null : ScreenShot(); } catch { return null; }
        }
        static byte[] ScreenShot()
        {
            var b = Screen.PrimaryScreen.Bounds;
            using (var bmp = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var ms = new System.IO.MemoryStream())
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size);
                var enc = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                using (var ep = new System.Drawing.Imaging.EncoderParameters(1))
                {
                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                    bmp.Save(ms, enc, ep);
                }
                return ms.ToArray();
            }
        }

        // comandos do celular (só a conversa pareada chega aqui)
        TgReply TelegramCommand(string cmd)
        {
            var st = bot.State;
            if (cmd == "print") return new TgReply { Text = "📷 " + DateTime.Now.ToString("HH:mm:ss") + " · " + StateHtml(st), Photo = ScreenShot(), Html = true };
            if (cmd == "video")
            {
                string v = DeathCam.LastVideo;
                return v == null ? new TgReply { Text = "Ainda não tem vídeo de morte guardado." } : new TgReply { Text = "🎬 " + System.IO.Path.GetFileNameWithoutExtension(v), Video = v };
            }
            if (cmd == "pausar")
            {
                if (st != RunState.Running) return new TgReply { Text = st == RunState.Paused ? "Já está pausado." : "O bot está parado." };
                bot.Pause(); return new TgReply { Text = "⏸ Pausado. O personagem fica onde está: se um mob chegar, ninguém defende." };
            }
            if (cmd == "continuar")
            {
                if (st == RunState.Stopped) return new TgReply { Text = "O bot está parado. Para começar uma caçada, use o Iniciar no PC." };
                if (st == RunState.Running) return new TgReply { Text = "Já está caçando." };
                bot.Resume(); return new TgReply { Text = "▶ Continuando a caçada." };
            }
            if (cmd == "parar")
            {
                if (st == RunState.Stopped) return new TgReply { Text = "O bot já está parado." };
                bot.Stop(); AddLog("Parado pelo Telegram", LogKind.Warn);
                return new TgReply { Text = "⏹ <b>Parado.</b>\n\n" + HuntStatusText(true), Html = true };
            }
            var sb = new System.Text.StringBuilder(HuntStatusText());
            AppendRecent(sb, 5);
            return new TgReply { Text = sb.ToString(), Html = true };
        }

        // 4.25 (pedido de 17/12 12:51: "o e-mail tem que vir com EXP/h, mobs caçados, mobs/h, EXP feita, tempo para upar…
        // todas as que aparecem para nós"): o que a tela mostra, em texto — no aviso de parada e na resposta do "status" (Telegram desde a 4.31)
        static readonly System.Globalization.CultureInfo ptBR = new System.Globalization.CultureInfo("pt-BR");
        // 4.32 (pedido de 20/12: "melhorar a coloração de informações importantes como caçando"): em HTML do Telegram. Cor só
        // dá para pôr com emoji: 🟢 caçando / 🟡 pausado / 🔴 parado (as mesmas cores do app) e bolinha na vida/mana/pet;
        // números principais em negrito; as últimas linhas do Ao vivo numa citação. Tudo que vem de fora passa por TgReply.Esc.
        string HuntStatusText(bool stopped = false)
        {
            Func<string, string> E = TgReply.Esc;
            var sb = new System.Text.StringBuilder();
            var st = stopped ? RunState.Stopped : bot.State; var sn = bot.Snap;   // 4.30: o aviso sai um instante antes de o estado virar "Parado"
            var el = bot.Elapsed; double h = el.TotalHours; bool started = bot.HuntStart != default(DateTime);
            sb.AppendLine(StateHtml(st));
            if (st != RunState.Stopped && !string.IsNullOrEmpty(bot.Step)) sb.AppendLine("<i>▸ " + E(bot.Step) + "</i>");
            sb.AppendLine();
            sb.AppendLine("⏱ Tempo de caçada: <b>" + (started ? string.Format("{0}h{1:00}", (int)h, el.Minutes) : "—") + "</b>");
            sb.AppendLine("⚔️ Mobs caçados: <b>" + bot.Kills + "</b>" + (h > 0.01 ? string.Format(ptBR, " · <b>{0:0} mobs/h</b>", bot.Kills / h) : "") + (bot.Kills > 0 ? string.Format(ptBR, " · {0:0} s por mob (com descanso)", el.TotalSeconds / bot.Kills) : ""));
            string cmp = "";
            if (h > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / h / avgXpH - 1) * 100); cmp = " · " + (pct >= 0 ? "📈 <b>+" : "📉 <b>−") + Math.Abs(pct) + "%</b> da sua média"; }
            sb.AppendLine("✨ EXP feita: <b>" + bot.Xp.ToString("N0", ptBR) + "</b>" + (h > 0.01 && bot.Xp > 0 ? " · <b>" + (bot.Xp / h).ToString("N0", ptBR) + " EXP/h</b>" + cmp : ""));
            double lv = bot.LevelFill;
            sb.AppendLine("📶 Nível: " + (lv >= 0 ? "<b>" + (int)(lv * 100) + "%</b> · sobe em " + E(Eta(bot.LevelEtaHours)) : "—") + (bot.LevelUps > 0 ? " · 🎉 <b>subiu " + bot.LevelUps + (bot.LevelUps == 1 ? " nível" : " níveis") + "</b>" : ""));
            sb.AppendLine((bot.Deaths > 0 ? "🔴 Mortes: <b>" + bot.Deaths + "</b>" : "💀 Mortes: 0"));
            string wl = WalletHtml(st); if (wl != null) sb.AppendLine(wl);
            string bs = BagSlotsHtml(); if (bs != null) sb.AppendLine(bs);
            sb.AppendLine("💰 Loot: " + E(History.Money(bot.Copper)) + " · " + bot.Items + " itens" + (bot.LootMissed > 0 ? " · ⚠️ " + bot.LootMissed + " corpo(s) sem loot" : "") + (bot.BagFull ? " · 🎒 <b>BOLSA CHEIA</b>" : ""));
            Func<double, string> P = v => v >= 0 ? (int)Math.Round(v * 100) + "%" : "—";
            // vida e pet: verde ≥ 60%, amarelo ≥ 35% (vida crítica do Uivo), vermelho abaixo; mana: verde ≥ 50%, amarelo ≥ 25%
            Func<double, double, double, string> Dot = (v, ok, low) => v < 0 ? "⚪" : v >= ok ? "🟢" : v >= low ? "🟡" : "🔴";
            if (st != RunState.Stopped)
                sb.AppendLine(Dot(sn.Hp, 0.60, 0.35) + " vida <b>" + P(sn.Hp) + "</b> · " + Dot(sn.Mana, 0.50, 0.25) + " mana <b>" + P(sn.Mana) + "</b> · "
                    + Dot(sn.PetHp, 0.60, 0.35) + " pet <b>" + P(sn.PetHp) + "</b> · 🎯 alvo " + (sn.TargetHp > 0 ? "<b>" + P(sn.TargetHp) + "</b>" : "nenhum"));
            int rp = bot.RoutePoint; if (rp >= 0) sb.AppendLine("🗺 Rota \"" + E(string.IsNullOrEmpty(cfg.RouteName) ? "sem nome" : cfg.RouteName) + "\": ponto " + (rp + 1) + " de " + Bot.ParseRoute(cfg.Route).Count);
            string ex = bot.ExtraReport(); if (ex != null) sb.AppendLine("➕ Também: " + E(ex));
            sb.AppendLine("<i>Nvs Hunting v" + Program.Version + "</i>");
            return sb.ToString();
        }
        // 4.40 (teste, pedido de 20/12: ouro que tenho + quanto a bolsa vende no NPC + lixo, no Status do Telegram), lidos do farol do
        // addon SÓ quando o Status é pedido — nada disso roda no laço do bot (a 4.34–4.36 liam no laço e mexiam no Iniciar/régua).
        // Caçando: usa a última imagem que o bot já tirou; parado/pausado: tira uma só agora.
        string WalletHtml(RunState st)
        {
            try
            {
                Frame f = st == RunState.Running ? bot.LastFrame : null;
                if (f == null) { var h = Wow.AnyWow(); if (h != IntPtr.Zero) f = Wow.Capture(h); }
                if (f == null) Beacon.WalletWhy = "o WoW está fechado ou minimizado";
                else Beacon.PeekWallet(f, true);
            }
            catch (Exception e) { Beacon.WalletWhy = "erro ao ler a tela: " + e.Message; }
            if (Beacon.Money < 0)
                return "🪙 Ouro: — <i>(" + TgReply.Esc(Beacon.WalletWhy ?? "sem leitura ainda") + ")</i>\n🔧 <code>" + TgReply.Esc(Beacon.InstalledInfo()
                    + " · o WoW rodou por último a v" + (Beacon.RanVersion() ?? "?") + (Beacon.LastDump != null ? " · farol " + Beacon.LastDump : "")) + "</code>";
            string old = (DateTime.Now - Beacon.WalletAt).TotalMinutes >= 2 ? " <i>(lido às " + Beacon.WalletAt.ToString("HH:mm") + ")</i>" : "";
            string line = "🪙 Ouro: <b>" + History.Money(Beacon.Money) + "</b>";
            if (Beacon.BagSell < 0) return line + " · 🎒 bolsa: <i>a soma do addon não chegou</i>" + old;
            return line + "\n🎒 Bolsa vende no NPC: <b>" + History.Money(Beacon.BagSell) + "</b>" + (Beacon.BagJunk > 0 ? " (lixo cinza " + History.Money(Beacon.BagJunk) + ")" : "")
                + "\n🧮 Ouro + bolsa: <b>" + History.Money(Beacon.Money + Beacon.BagSell) + "</b>" + old;
        }
        // 4.45 (pedido de 20/12: "quantos slots tem e faltam na bolsa" no Telegram): lido junto com o ouro (WalletHtml acabou de ler).
        // Addon antigo (sem o 13º quadradinho) = pede /reload; o 5º quadradinho não serve: a contagem dele está na parte desligada do addon.
        static string BagSlotsHtml()
        {
            // 4.46: já leu uma vez = addon novo; leitura velha (WoW minimizado ou fechado) sai com "lido às", como o ouro, em vez de pedir /reload
            int raw = Beacon.BagSlotsRaw;
            if (raw >= 0)
            {
                int fr = raw % 256, tot = raw / 256;
                string old = (DateTime.Now - Beacon.BagSlotsAt).TotalMinutes >= 2 ? " <i>(lido às " + Beacon.BagSlotsAt.ToString("HH:mm") + ")</i>" : "";
                return (fr == 0 ? "🔴" : fr <= 5 ? "🟡" : "🟢") + " 🎒 Espaços na bolsa: <b>" + fr + (fr == 1 ? " livre" : " livres") + "</b> de " + tot + " (" + (tot - fr) + (tot - fr == 1 ? " ocupado)" : " ocupados)") + (fr == 0 ? " · <b>CHEIA</b>" : "") + old;
            }
            return Beacon.Money >= 0 ? "🎒 Espaços na bolsa: — <i>(dê /reload no WoW para o addon novo mandar)</i>" : null;
        }
        // 4.41 (20/12: "não tem a leitura de ouro na barra, como vou saber se tá certo"): ouro e bolsa na régua e na janela. A cada 5 s,
        // fora do laço do bot e da tela do app: caçando usa a última imagem que o bot já tirou; parado/pausado tira uma.
        DateTime walletNext = DateTime.MinValue; int walletBusy;
        void WalletTick()
        {
            if (DateTime.Now < walletNext || Interlocked.CompareExchange(ref walletBusy, 1, 0) != 0) return;
            walletNext = DateTime.Now.AddSeconds(5);
            bool run = bot.State == RunState.Running;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Frame f = run ? bot.LastFrame : null;
                    if (f == null && !run) { var h = Wow.AnyWow(); if (h != IntPtr.Zero) f = Wow.Capture(h); }
                    if (f != null) Beacon.PeekWallet(f, true);
                }
                catch { }
                finally { Interlocked.Exchange(ref walletBusy, 0); }
            });
        }
        static string WalletGold() { return Beacon.Money >= 0 ? GoldShort(Beacon.Money) : Beacon.OldAddon ? "/reload" : "—"; }
        static string WalletBag() { return Beacon.BagSell >= 0 ? GoldShort(Beacon.BagSell) : "—"; }
        static string GoldShort(long c) { return c >= 10000000 ? (c / 10000) + "o" : c >= 10000 ? (c / 10000) + "o " + (c / 100 % 100) + "p" : History.Money(c); }
        // fonte dos números que cabe na largura
        static FontRef FitNum(Graphics g, string t, float maxW, float size)
        {
            for (float sz = size; sz > 6.5f; sz -= 0.5f)
            {
                var f = Theme.Num(sz);
                if (g.MeasureString(t, f, 1000, StringFormat.GenericTypographic).Width <= maxW) return f;
            }
            return Theme.Num(6.5f);
        }
        // estado com a bolinha da cor do app e a palavra em negrito ("🟢 <b>Caçando</b> · rota …")
        string StateHtml(RunState st)
        {
            string line = StateLine(st); int i = line.IndexOf(" · ");
            string word = i < 0 ? line : line.Substring(0, i), rest = i < 0 ? "" : line.Substring(i);
            return (st == RunState.Running ? "🟢" : st == RunState.Paused ? "🟡" : "🔴") + " <b>" + TgReply.Esc(word) + "</b>" + TgReply.Esc(rest);
        }
        void AppendRecent(System.Text.StringBuilder sb, int n)
        {
            var rl = bot.RecentLog();
            if (rl.Length == 0) return;
            sb.AppendLine();
            sb.AppendLine("<b>Últimas linhas do Ao vivo:</b>");
            var lines = new List<string>();
            foreach (var kv in rl.Skip(Math.Max(0, rl.Length - n)))
            {
                string t = kv.Key.Trim(), mark = kv.Value == LogKind.Error ? "❌ " : kv.Value == LogKind.Warn ? "⚠️ " : kv.Value == LogKind.Good ? "✅ " : "";
                int sp = t.IndexOf(' ');   // "HH:MM:SS  mensagem": hora em fonte fixa
                lines.Add(sp == 8 ? "<code>" + t.Substring(0, 8) + "</code> " + mark + TgReply.Esc(t.Substring(8).TrimStart()) : mark + TgReply.Esc(t));
            }
            sb.AppendLine("<blockquote>" + string.Join("\n", lines.ToArray()) + "</blockquote>");
        }

        string TelegramStatus()
        {
            return TelegramLink.Paired(cfg) ? "Conectado ✓" : Secret.Unprotect(cfg.TgToken).Length > 0 ? "Falta mandar o código no Telegram" : "Ainda não configurado";
        }

        bool stuckTold; TelegramLink telegram;
        void StuckWatch()
        {
            if (bot.State != RunState.Running) { stuckTold = false; return; }
            double min = (DateTime.Now - bot.LastProgress).TotalMinutes;
            if (min < 15) { stuckTold = false; return; }
            if (stuckTold) return;
            stuckTold = true;
            AddLog("15 min rodando sem matar nem saquear nada — pode estar travado", LogKind.Warn);
            TellStopped("⚠ O bot está ligado, mas há 15 min não mata nem saqueia nada — pode estar travado.", false);
        }

        int updating;   // 4.30: uma verificação por vez (duas esperando o bot parar trocavam o .exe ao mesmo tempo)
        void CheckUpdate() { CheckUpdate(false); }
        // asked = ele clicou em "Procurar atualização" (ou religou o "Atualizar sozinho"): procura mesmo com o atualizar sozinho desligado
        void CheckUpdate(bool asked)
        {
            // 4.49 (Regra 28): desligado (ex.: voltou para a versão que deu certo) — ao abrir não procura
            if (!asked && !cfg.AutoUpdate) { AddLog("Atualizar sozinho está desligado (Ajustes → App) — fico na v" + Program.Version, LogKind.Info); return; }
            if (System.Threading.Interlocked.CompareExchange(ref updating, 1, 0) != 0)
            { AddLog("Já estou cuidando da atualização — se há versão nova baixada, troco assim que o bot parar", LogKind.Info); return; }
            bool restart = false;
            try { restart = Updater.CheckAndUpdate(cfg.AutoUpdate ? cfg.UpdateRepo : Config.DefaultUpdateRepo, AddLog, () => bot.State == RunState.Stopped); }
            finally { if (!restart) System.Threading.Interlocked.Exchange(ref updating, 0); }
            if (restart) BeginInvoke(new Action(Close));
        }

        // 4.49 (Regra 28, pedido de 20/12): volta para a versão guardada como boa (ramo a-versao-que-deu-certo) e desliga o "Atualizar
        // sozinho" — sem isso ela se atualizaria de volta para a nova ao abrir. Roda em segundo plano, pergunta antes e só troca com o bot parado.
        void GoBack()
        {
            if (System.Threading.Interlocked.CompareExchange(ref updating, 1, 0) != 0)
            { AddLog("Já estou cuidando de uma atualização — espere ela terminar para voltar de versão", LogKind.Info); return; }
            bool restart = false;
            try
            {
                string why, good = Updater.GoodVersion(Config.DefaultUpdateRepo, out why);
                if (good == null) { AddLog("Não consegui ver qual é a versão que deu certo: " + why, LogKind.Warn); return; }
                if (Updater.Compare(good, Program.Version) == 0) { AddLog("Você já está na versão que deu certo (v" + good + ")", LogKind.Info); return; }
                bool yes = false;
                Invoke(new Action(() =>
                {
                    yes = MessageBox.Show(this, "Voltar para a v" + good + ", a versão guardada como a que deu certo?\n\n"
                        + "O app baixa essa versão do GitHub, troca o programa e abre de novo. Ela não se atualiza sozinha, para não voltar para a versão com problema."
                        + (bot.State != RunState.Stopped ? "\n\nO bot está rodando: eu troco assim que ele parar." : "")
                        + "\n\nPara voltar depois para a mais nova: no config.ini (pasta %APPDATA%\\NvsHunting), troque a linha\nUpdateRepo=" + Config.UpdateOffRepo
                        + "\npor\nUpdateRepo=" + Config.DefaultUpdateRepo + "\nou peça para o Claude religar.",
                        "Nvs Hunting", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                }));
                if (!yes) { AddLog("Fico na v" + Program.Version + " (não voltei de versão)", LogKind.Info); return; }
                AddLog("Baixando a v" + good + " (a versão que deu certo)…", LogKind.Action);
                var exe = Updater.DownloadGood(Config.DefaultUpdateRepo, good, AddLog);
                if (exe == null) return;
                if (bot.State != RunState.Stopped) AddLog("A v" + good + " está baixada — troco assim que o bot parar", LogKind.Info);
                while (bot.State != RunState.Stopped) Thread.Sleep(2000);
                bool wasOn = cfg.AutoUpdate;
                Invoke(new Action(() => SetAutoUpdate(false)));
                // sem o "não atualizar" gravado no disco a versão boa se atualizaria de volta para a nova ao abrir: aí não troca
                if (!Config.SavedUpdateOff())
                {
                    AddLog("Não consegui gravar no config.ini o \"não atualizar sozinho\" — não troquei de versão (a v" + good + " voltaria sozinha para a nova)", LogKind.Warn);
                    if (wasOn) Invoke(new Action(() => SetAutoUpdate(true)));
                    return;
                }
                if (!Updater.SwapExe(exe, AddLog)) { if (wasOn) Invoke(new Action(() => SetAutoUpdate(true))); return; }
                AddLog("Voltei para a v" + good + " — abrindo de novo, sem atualizar sozinho…", LogKind.Good);
                try { Updater.Reopen(); }
                catch (Exception e) { AddLog("Troquei para a v" + good + ", mas não consegui abrir de novo (" + e.Message + ") — feche e abra o app", LogKind.Warn); return; }
                restart = true;
            }
            finally { if (!restart) System.Threading.Interlocked.Exchange(ref updating, 0); }
            if (restart) BeginInvoke(new Action(Close));
        }

        // muda o "Atualizar sozinho" pelo código (volta de versão) sem o efeito do clique (procurar atualização na hora)
        void SetAutoUpdate(bool on)
        {
            cfg.AutoUpdate = on; cfg.Save();
            if (autoUpd != null && !autoUpd.IsDisposed && autoUpd.Checked != on) { quietUpd = true; try { autoUpd.Checked = on; } finally { quietUpd = false; } }
        }
        DarkCheck autoUpd; bool quietUpd;



        void UpdateMarks()
        {
            if (lblBuffMark != null)
            {
                bool byKey = !string.IsNullOrEmpty(cfg.BuffKey);
                lblBuffMark.Text = byKey ? "✔ aperta a tecla" : (cfg.HasBuffSlot ? "sem tecla: clica (F7 ✔)" : "sem tecla: clica (F7)");
                lblBuffMark.ForeColor = byKey || cfg.HasBuffSlot ? Theme.Fel : Theme.Muted;
            }
            bool petKey = !string.IsNullOrEmpty(cfg.KeyPet);
            if (lblPetMark != null)
            {
                lblPetMark.Text = petKey ? "✔ tecla " + cfg.KeyPet : cfg.HasPetSlot ? "✔ marcado" : "✖ falta";
                lblPetMark.ForeColor = petKey || cfg.HasPetSlot ? Theme.Fel : Theme.Amber;
            }
            if (lblRdPos == null) return;
            Action<Label, string, Color> set = (l, t, c) => { if (l.Text != t) l.Text = t; if (l.ForeColor != c) l.ForeColor = c; };
            string ps = bot.PosStatus;
            set(lblRdPos, ps.Length == 0 ? "—" : ps.StartsWith("✔") ? "ok" : "não leio", ps.Length == 0 ? Theme.Muted : ps.StartsWith("✔") ? Theme.Fel : Theme.Red);
            set(lblRdBeacon, Beacon.Active ? "ok" : "não aparece", Beacon.Active ? Theme.Fel : Theme.Amber);
            set(lblRdBuff, !string.IsNullOrEmpty(cfg.BuffKey) ? "tecla " + cfg.BuffKey : cfg.HasBuffSlot ? "marcado" : "falta", !string.IsNullOrEmpty(cfg.BuffKey) || cfg.HasBuffSlot ? Theme.Fel : Theme.Amber);
            set(lblRdPet, petKey ? "tecla " + cfg.KeyPet : cfg.HasPetSlot ? "marcado" : "falta", petKey || cfg.HasPetSlot ? Theme.Fel : Theme.Amber);
        }

        void AddLog(string m, LogKind k)
        {
            // uma linha só, sem quebras/espaços sobrando (o texto lido do jogo pode vir com quebras) — evita item vazio e alto
            m = System.Text.RegularExpressions.Regex.Replace(m ?? "", @"\s+", " ").Trim();
            if (m.Length == 0) return;
            if (m.Length > 220) m = m.Substring(0, 220) + "…";
            lock (pending) pending.Add(new KeyValuePair<string, LogKind>(DateTime.Now.ToString("HH:mm:ss") + "  " + m, k));
        }

        bool PassFilter(LogLine l) { return logFilter == 0 || (l.Cat & logFilter) != 0; }

        void SetFilter(int f)
        {
            logFilter = f;
            if (f == 4) unseenWarn = 0;
            log.BeginUpdate(); log.Items.Clear();
            foreach (var l in allLog) if (PassFilter(l)) log.Items.Add(l);
            log.EndUpdate();
            ScrollLogEnd();
            Invalidate(new Rectangle(14, LogTop, CW, 36));
        }

        void ScrollLogEnd()
        {
            // rola até a última linha ficar INTEIRA à vista (as linhas têm alturas diferentes)
            int top = log.Items.Count - 1, used = 0;
            while (top >= 0 && used + log.GetItemHeight(top) <= log.ClientSize.Height) { used += log.GetItemHeight(top); top--; }
            if (log.Items.Count > 0) log.TopIndex = Math.Max(0, Math.Min(log.Items.Count - 1, top + 1));
            log.Invalidate();
        }

        void Refresh2()
        {
            if (tab == 2 && bot.RoutePoint != routeShownAt) ShowRoute();   // 2.02: marca o ponto atual
            if (tab == 2 && routeMap != null)
            {
                string ps = bot.PosStatus;
                string t = ps.Length == 0 ? "Posição: — (deixe o WoW na frente)" : "Posição: " + ps;
                Color c = ps.StartsWith("✔ Farol") ? Theme.Fel : ps.StartsWith("✔") ? Theme.Amber : ps.Length == 0 ? Theme.Muted : Theme.Red;
                routeMap.Status = t; routeMap.StatusColor = c; routeMap.Invalidate();
            }
            List<KeyValuePair<string, LogKind>> items;
            lock (pending) { items = new List<KeyValuePair<string, LogKind>>(pending); pending.Clear(); }
            if (items.Count > 0)
            {
                log.BeginUpdate();
                foreach (var it in items)
                {
                    string time = it.Key.Length >= 8 ? it.Key.Substring(0, 8) : "";
                    string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
                    var ll = new LogLine(time, msg, it.Value);
                    allLog.Add(ll);
                    if (PassFilter(ll)) log.Items.Add(ll);
                    if ((ll.Cat & 4) != 0 && logFilter != 4) unseenWarn++;
                }
                lastLogAdded = DateTime.Now;
                while (allLog.Count > 400) allLog.RemoveAt(0);
                while (log.Items.Count > 300) log.Items.RemoveAt(0);
                log.EndUpdate();
                ScrollLogEnd();
            }
            bot.Avoid = WindowState == FormWindowState.Minimized ? Rectangle.Empty : Bounds;
            if (DateTime.Now >= deathCheckAt)
            {
                deathCheckAt = DateTime.Now.AddSeconds(5);
                string dv = DeathCam.LastVideo;
                if (dv != deathVideo) { deathVideo = dv; btnDeath.Visible = tab == 0 && !compact && !layered && dv != null; }
            }
            var st = bot.State;
            btnStart.Enabled = st != RunState.Running;
            btnStart.Text = st == RunState.Paused ? "Continuar" : "Iniciar";
            // 3.89: pausado mostrava "Continuar" em dois botões — agora só o primeiro continua; o Pausar fica apagado
            btnPause.Enabled = st == RunState.Running;
            btnPause.Text = "Pausar";
            btnPause.Glyph = "\uE769";
            btnStop.Enabled = st != RunState.Stopped;
            btnStart.Invalidate(); btnPause.Invalidate();
            if (tab == 1) UpdateMarks(); else if (tab == 3 && lblPetMark != null) UpdateMarks();
            if (compact) Invalidate();
            else if (tab == 0) Invalidate(new Rectangle(0, 0, W, LogTop + 36));
            else Invalidate(new Rectangle(0, 0, W, Top0));
        }

        void DrawLog(object sender, DrawItemEventArgs e)
        {
            var g = e.Graphics;
            if (e.Index < 0 || e.Index >= log.Items.Count) return;
            var it = (LogLine)log.Items[e.Index];
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var row = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 1, e.Bounds.Width - 4, e.Bounds.Height - 2);
            bool warn = it.Kind == LogKind.Warn, err = it.Kind == LogKind.Error;
            if (warn || err) using (var p = Theme.Round(row, 6)) using (var b = new SolidBrush(err ? Theme.ErrBg : Theme.WarnBg)) g.FillPath(b, p);
            double age = (DateTime.Now - lastLogAdded).TotalSeconds;
            if (e.Index == log.Items.Count - 1 && age < 1.2)
                using (var p = Theme.Round(row, 6)) using (var hb = new SolidBrush(Color.FromArgb((int)(60 * (1 - age / 1.2)), Theme.Purple))) g.FillPath(hb, p);
            Color dot = it.Kind == LogKind.Good ? Theme.Fel : warn ? Theme.Amber : err ? Theme.Red : it.Kind == LogKind.Action ? Theme.Blue : Theme.Purple;
            Color fg = warn ? Theme.WarnText : err ? Theme.Red : Theme.Text;
            string time = it.Time.Length >= 5 ? it.Time.Substring(0, 5) : it.Time;
            using (var mb = new SolidBrush(Theme.Dim)) g.DrawString(time, log.Font, mb, e.Bounds.X + 6, e.Bounds.Y + 3);
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, e.Bounds.X + 47, e.Bounds.Y + 8, 6, 6);
            using (var b = new SolidBrush(fg)) g.DrawString(it.Msg, log.Font, b, new RectangleF(e.Bounds.X + 58, e.Bounds.Y + 3, LogTextW, e.Bounds.Height));
        }

        // ---------------- painting ----------------

        // 1.71: a janela em si tem os cantos cortados (Region), não só o desenho — antes sobravam os cantos quadrados.
        // 1.72: bordas LISAS. Painel: cantos redondos do próprio Windows 11 (suavizados pelo DWM); no Windows 10 cai no recorte (Region).
        // Régua: janela "layered" com transparência por pixel (UpdateLayeredWindow) — a pílula é desenhada com anti-serrilhado de verdade.
        const float WinRadius = 8;
        bool dwmRound, layered;
        void SetupDwm()
        {
            try
            {
                int round = 1;   // 4.09: DWMWCP_DONOTROUND (janela transparente, sem canto do Windows)
                dwmRound = Native.DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0;
                int border = unchecked((int)0xFFFFFFFE);   // 4.09: sem a borda do Windows
                if (dwmRound) Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
                if (dwmRound && Region != null) { var old = Region; Region = null; old.Dispose(); }
            }
            catch { dwmRound = false; }
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width <= 0 || Height <= 0) return;
            var old = Region;
            Region = null;   // 4.09: transparente — sem recorte
            if (old != null) old.Dispose();
            if (layered) RenderLayered(); else Invalidate();
        }

        void SetLayered(bool on)
        {
            if (on == layered) return;
            try
            {
                const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000;
                int ex = Native.GetWindowLong(Handle, GWL_EXSTYLE);
                Native.SetWindowLong(Handle, GWL_EXSTYLE, on ? ex | WS_EX_LAYERED : ex & ~WS_EX_LAYERED);
                layered = on;
                if (on) RenderLayered();
                else Native.RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x1 | 0x4 | 0x80 | 0x100);   // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW
            }
            catch (Exception ex) { layered = false; floatErr = ex.GetType().Name + ": " + ex.Message; }
        }

        // desenha a régua num bitmap com transparência e entrega pronto ao Windows (sem WM_PAINT)
        // 4.55 (Regra 42): desenha direto na imagem que o Windows mostra (como o fundo já fazia) — antes copiava a janela inteira a cada quadro
        Bitmap layerBmp; IntPtr layerDc, layerDib;
        void FreeLayer()
        {
            if (layerBmp != null) { layerBmp.Dispose(); layerBmp = null; }
            if (layerDc != IntPtr.Zero) { Native.DeleteDC(layerDc); layerDc = IntPtr.Zero; }
            if (layerDib != IntPtr.Zero) { Native.DeleteObject(layerDib); layerDib = IntPtr.Zero; }
        }
        bool MakeLayer(int w, int h)
        {
            FreeLayer();
            IntPtr screen = Native.GetDC(IntPtr.Zero), bits;
            try
            {
                layerDc = Native.CreateCompatibleDC(screen);
                var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };   // de cima para baixo
                layerDib = Native.CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (layerDc == IntPtr.Zero || layerDib == IntPtr.Zero || bits == IntPtr.Zero) { FreeLayer(); return false; }
                Native.SelectObject(layerDc, layerDib);
                layerBmp = new Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bits);
                layerBmp.SetResolution(96, 96);
                return true;
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) FreeLayer(); }
        void RenderLayered()
        {
            if (!layered || IsDisposed || Disposing || !IsHandleCreated || Width <= 0 || Height <= 0) return;   // 4.55 (Regra 43): fechou no X = não há mais janela para desenhar
            if ((layerBmp == null || layerBmp.Width != Width || layerBmp.Height != Height) && !MakeLayer(Width, Height)) return;
            using (var g = Graphics.FromImage(layerBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                { float zr = CurZ; g.ScaleTransform(zr, zr); }   // 4.18/4.20: desenha na escala da tela (régua: Sb)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;   // poções vêm em 3x e descem para o tamanho certo
                try { Theme.Fast = true; if (compact) PaintCompact(g, true); else PaintFloatFull(g); }
                catch (Exception ex) { if (floatErr == null) { floatErr = "desenho: " + ex.GetType().Name + ": " + ex.Message; AddLog("Visual flutuante: erro no desenho — " + floatErr, LogKind.Warn); } }
                finally { Theme.FrameDone(); }
                g.Flush(FlushIntention.Sync);
            }
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                var size = new Native.SIZE { cx = Width, cy = Height };
                var src = new Native.POINT();
                var dst = new Native.POINT { X = Left, Y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, layerDc, ref src, 0, ref blend, 2);   // ULW_ALPHA
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }


        // ---------------- 4.25: fundo ametista animado (janela de baixo, ver Backdrop.cs) ----------------
        Backdrop backdrop; Bitmap bdBase; int bdPct = -1; Bitmap[] bdClouds, bdBig; int bdBigW; bool bdErr, bdSyncing, bdBroken, bdBlurTold;
        // 4.26: "Efeitos de transparência" desligados no Windows (ou economia de bateria) = sem desfoque
        static bool WinTransparencyOff()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("EnableTransparency");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }
        DateTime bdAt = DateTime.MinValue, bdCheckAt = DateTime.MinValue;
        bool BackdropWanted { get { return !bdBroken && cfg.BackdropPct > 0 && !compact && Visible && WindowState == FormWindowState.Normal && IsHandleCreated && !IsDisposed; } }
        void SyncBackdrop(bool render)
        {
            if (bdSyncing) return;
            bdSyncing = true;
            try
            {
                if (!BackdropWanted) { if (backdrop != null && !backdrop.IsDisposed && backdrop.Visible) backdrop.Hide(); return; }
                if (backdrop == null || backdrop.IsDisposed) { backdrop = new Backdrop(this); backdrop.PaintFx = PaintBackdrop; }
                backdrop.Corner = 17.5f * S; backdrop.BlurWanted = cfg.BackdropBlur;
                var b = Bounds;
                bool shown = backdrop.Visible, resized = backdrop.Size != b.Size;
                if (!shown) { backdrop.Bounds = b; backdrop.Show(); }
                const uint NOSIZE = 0x1, NOMOVE = 0x2, NOACT = 0x10;
                // "sempre por cima" igual ao da janela principal, e logo abaixo dela na pilha
                bool top = (Native.GetWindowLong(Handle, -20) & 0x8) != 0, btop = (Native.GetWindowLong(backdrop.Handle, -20) & 0x8) != 0;
                if (top != btop) Native.SetWindowPos(backdrop.Handle, new IntPtr(top ? -1 : -2), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACT);
                Native.SetWindowPos(backdrop.Handle, Handle, b.X, b.Y, b.Width, b.Height, NOACT);
                if (render || resized || !shown) { backdrop.Render(); bdAt = DateTime.Now; }
                if (!shown)
                {
                    backdrop.ApplyBlur();
                    if (cfg.BackdropBlur && !bdBlurTold)
                    {
                        bdBlurTold = true;
                        if (WinTransparencyOff()) AddLog("O vidro fosco precisa dos \"Efeitos de transparência\" do Windows (Configurações → Personalização → Cores), que estão desligados — o fundo fica só com a cor", LogKind.Warn);
                        else if (!backdrop.BlurOk) AddLog("O Windows não deixou desfocar o fundo — fica só a cor (dá para escurecer mais em Ajustes → App → Fundo da janela)", LogKind.Warn);
                    }
                }
            }
            catch (Exception ex)
            {
                bdBroken = true;
                try { if (backdrop != null) backdrop.Hide(); } catch { }
                if (!bdErr) { bdErr = true; AddLog("Fundo da janela desligado (" + ex.GetType().Name + ": " + ex.Message + ") — me manda um print disso", LogKind.Warn); }
            }
            finally
            {
                bdSyncing = false;
                // 4.26: com o fundo atrás, texto limpo; sem ele (régua / sem fundo), o contorno de sempre
                bool clean = !bdBroken && backdrop != null && !backdrop.IsDisposed && backdrop.Visible && BackdropWanted;
                if (Theme.Clean != clean) { Theme.Clean = clean; Invalidate(true); }
            }
        }
        // a cada quadro da animação: confere se o fundo continua logo abaixo e redesenha (~12 quadros/s; 30 nos raios)
        void BackdropTick()
        {
            if (bdBroken || backdrop == null || backdrop.IsDisposed || !backdrop.Visible) return;
            try
            {
                var now = DateTime.Now;
                if (now >= bdCheckAt)
                {
                    bdCheckAt = now.AddMilliseconds(400);
                    if (!BackdropWanted || Native.GetWindow(Handle, 2) != backdrop.Handle || backdrop.Bounds != Bounds) { SyncBackdrop(false); if (!backdrop.Visible) return; }
                }
                double k = (Anim.T / 1000.0 + 2 * 11.0) % 30.0;   // mesmo relógio do LocalBolts (sal 2)
                bool bolt = tab != 0 && k < 0.8;
                if ((now - bdAt).TotalMilliseconds >= (bolt ? 33 : 80)) { backdrop.Render(); bdAt = now; }
            }
            catch (Exception ex)
            {
                // nunca derruba o app: desliga o fundo nesta sessão e avisa uma vez
                bdBroken = true;
                try { backdrop.Hide(); } catch { }
                AddLog("Fundo da janela desligado (" + ex.GetType().Name + ": " + ex.Message + ") — me manda um print disso", LogKind.Warn);
            }
        }
        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var gp = new GraphicsPath(); float d = rad * 2;
            gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure(); return gp;
        }
        // fundo parado (cor, borda, cantos) guardado; por cima, a cada quadro, as nuvens ametista e os raios
        void BuildBackdropBase(int w, int h, int pct, float z)
        {
            if (bdBase != null) bdBase.Dispose();
            bdBase = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); bdPct = pct;
            bdBase.SetResolution(96, 96);   // 4.55: igual à da janela do fundo — em tela com escala do Windows (125%…) o fundo saía encolhido
            int a = (int)Math.Round(255 * pct / 100.0);
            using (var g = Graphics.FromImage(bdBase))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
                var r = new RectangleF(1.5f * z, 1.5f * z, w - 3f * z, h - 3f * z); float rad = 16 * z;
                using (var gp = RoundRect(r, rad))
                {
                    // ametista escuro, um pouco mais claro em cima
                    using (var lb = new LinearGradientBrush(r, Color.Black, Color.Black, 90f))
                    {
                        lb.InterpolationColors = new ColorBlend
                        {
                            Colors = new[] { Color.FromArgb(a, 58, 27, 96), Color.FromArgb(a, 37, 17, 64), Color.FromArgb(a, 26, 12, 45) },
                            Positions = new[] { 0f, 0.45f, 1f }
                        };
                        g.FillPath(lb, gp);
                    }
                    // bordas um pouco mais escuras (o meio fica mais limpo para ler)
                    using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(0, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(Math.Min(255, a / 3), 6, 2, 12) }, FocusScales = new PointF(0.78f, 0.86f) })
                        g.FillPath(pb, gp);
                    // contorno ametista com brilho
                    using (var pen = new Pen(Color.FromArgb(Math.Min(255, 40 + a / 6), 160, 110, 240), 5f * z)) g.DrawPath(pen, gp);
                    using (var pen = new Pen(Color.FromArgb(Math.Min(255, 110 + a / 4), 176, 130, 250), 1.2f * z)) g.DrawPath(pen, gp);
                }
                // fio de luz no alto
                using (var lb = new LinearGradientBrush(new RectangleF(r.X + rad, r.Y + 1, r.Width - 2 * rad, 2 * z), Color.Black, Color.Black, 0f))
                {
                    lb.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 210, 180, 255), Color.FromArgb(150, 210, 180, 255), Color.FromArgb(0, 210, 180, 255) }, Positions = new[] { 0f, 0.5f, 1f } };
                    g.FillRectangle(lb, r.X + rad, r.Y + 1, r.Width - 2 * rad, 1.2f * z);
                }
            }
        }
        static Bitmap[] MakeClouds()
        {
            Color[] cs = { Color.FromArgb(150, 92, 230), Color.FromArgb(118, 64, 205), Color.FromArgb(185, 120, 245) };
            int[] al = { 72, 60, 50 };
            var arr = new Bitmap[3];
            for (int i = 0; i < 3; i++)
            {
                arr[i] = new Bitmap(160, 160, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(arr[i]))
                using (var gp = new GraphicsPath())
                {
                    g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias;
                    gp.AddEllipse(0, 0, 160, 160);
                    using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(al[i], cs[i]), SurroundColors = new[] { Color.FromArgb(0, cs[i]) } })
                    {
                        pb.Blend = new Blend { Factors = new[] { 0f, 0.35f, 0.75f, 1f }, Positions = new[] { 0f, 0.35f, 0.7f, 1f } };
                        g.FillPath(pb, gp);
                    }
                }
            }
            return arr;
        }
        void PaintBackdrop(Graphics g, int w, int h)
        {
            float z = S; int pct = cfg.BackdropPct;
            if (bdBase == null || bdBase.Width != w || bdBase.Height != h || bdPct != pct) BuildBackdropBase(w, h, pct, z);
            g.DrawImageUnscaled(bdBase, 0, 0);
            if (bdClouds == null) bdClouds = MakeClouds();
            // 4.55 (Regra 42): esticar as 3 nuvens a cada quadro custava 59 ms (12× por segundo); agora são esticadas uma vez e só coladas no lugar
            if (bdBig == null || bdBigW != w)
            {
                if (bdBig != null) foreach (var o in bdBig) if (o != null) o.Dispose();
                bdBig = new Bitmap[3]; bdBigW = w;
                for (int i = 0; i < 3; i++)
                {
                    float d = w * (1.05f + 0.25f * i); int n = (int)Math.Ceiling(d);
                    bdBig[i] = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); bdBig[i].SetResolution(96, 96);
                    using (var q = Graphics.FromImage(bdBig[i])) { q.InterpolationMode = InterpolationMode.Bilinear; q.PixelOffsetMode = PixelOffsetMode.Half; q.DrawImage(bdClouds[i], new RectangleF(0, 0, d, d)); }
                }
            }
            double t = Anim.T / 1000.0;
            var r = new RectangleF(3 * z, 3 * z, w - 6 * z, h - 6 * z);
            using (var clip = RoundRect(r, 15 * z))
            {
                g.SetClip(clip);
                // nuvens ametista bem suaves, passeando devagar (períodos de 50–80 s) — a cor muda, a leitura não
                double[] px = { 57, 71, 83 }, py = { 66, 52, 77 };
                for (int i = 0; i < 3; i++)
                {
                    float d = w * (1.05f + 0.25f * i);
                    float cx = w * (0.5f + 0.42f * (float)Math.Sin(t * 2 * Math.PI / px[i] + i * 2.1));
                    float cy = h * (0.5f + 0.40f * (float)Math.Sin(t * 2 * Math.PI / py[i] + i * 1.3 + 0.7));
                    g.DrawImageUnscaled(bdBig[i], (int)Math.Round(cx - d / 2), (int)Math.Round(cy - d / 2));
                }
                g.ResetClip();
            }
            // raios: na Caçada ela mesma desenha os dela por cima; nas outras abas, aqui no fundo — os mesmos, no mesmo ritmo
            if (tab != 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var st = g.Save(); g.ScaleTransform(z, z);
                try { LocalBolts(g, new RectangleF(4, 4, w / z - 8, h / z - 8), 2); } catch { }
                g.Restore(st);
            }
        }

        // 4.09: as caixas da janela (em coordenadas da janela) — o resto é transparente
        List<Rectangle> Boxes()
        {
            var l = new List<Rectangle>();
            l.Add(new Rectangle(8, RT - 4, W - 16, 42));                                   // título
            if (tab == 0)
            {
                l.Add(new Rectangle(8, StatusTop - 3, CW + 12, StatusH + 6));
                l.Add(new Rectangle(8, FightTop - 3, CW + 12, FightH + 6));
                l.Add(new Rectangle(8, TileTop - 3, CW + 12, TileH + 6));
                l.Add(new Rectangle(8, LogTop - 3, CW + 12, LiveH - RB - 30 - LogTop + 6));
            }
            else
            {
                Rectangle clip = Rectangle.Empty;
                Action<Control> walk = null;
                walk = c =>
                {
                    foreach (Control k in c.Controls)
                    {
                        if (!k.Visible) continue;
                        if (k is CardPanel)
                        {
                            var r = RectangleToClient(k.RectangleToScreen(k.ClientRectangle));
                            r = new Rectangle(r.X - 6, r.Y - 3, r.Width + 12, r.Height + 6);
                            var vis = RectangleToClient(k.Parent.RectangleToScreen(k.Parent.ClientRectangle));
                            Control up = k.Parent; while (up != null && up != this) { var ur = RectangleToClient(up.RectangleToScreen(up.ClientRectangle)); vis = Rectangle.Intersect(vis, Rectangle.Inflate(ur, 6, 3)); up = up.Parent; }
                            r = Rectangle.Intersect(r, vis);
                            if (r.Width > 20 && r.Height > 12) l.Add(r);
                        }
                        else walk(k);
                    }
                };
                walk(this);
            }
            l.Add(new Rectangle(46, ClientSize.Height - RB - 24, W - 92, 23));                 // rodapé
            return l;
        }
        // raios correndo pelas bordas das caixas, um de cada vez, a cada ~4 s
        const double BoltEvery = 4.2, BoltLen = 0.55;
        Rectangle boltArea = Rectangle.Empty; bool boltWas;
        void PaintBolts(Graphics g)
        {
            double t = Anim.T / 1000.0, k = (t % BoltEvery) / BoltLen; int n = (int)(t / BoltEvery);
            if (k > 1) return;
            var bx = Boxes(); if (bx.Count == 0) return;
            var rnd = new Random(n * 13 + 5);
            var r = bx[rnd.Next(bx.Count)];
            int side = rnd.Next(4); bool rev = rnd.Next(2) == 0;
            PointF a, b;
            if (side == 0) { a = new PointF(r.X + 3, r.Y + 2); b = new PointF(r.Right - 3, r.Y + 2); }
            else if (side == 1) { a = new PointF(r.X + 3, r.Bottom - 2); b = new PointF(r.Right - 3, r.Bottom - 2); }
            else if (side == 2) { a = new PointF(r.X + 2, r.Y + 3); b = new PointF(r.X + 2, r.Bottom - 3); }
            else { a = new PointF(r.Right - 2, r.Y + 3); b = new PointF(r.Right - 2, r.Bottom - 3); }
            if (rev) { var tmp = a; a = b; b = tmp; }
            // trecho de 40–80% do lado
            float frac = 0.4f + (float)rnd.NextDouble() * 0.4f, st = (float)rnd.NextDouble() * (1 - frac);
            var a2 = new PointF(a.X + (b.X - a.X) * st, a.Y + (b.Y - a.Y) * st);
            var b2 = new PointF(a.X + (b.X - a.X) * (st + frac), a.Y + (b.Y - a.Y) * (st + frac));
            Theme.Bolt(g, a2, b2, k, n, rnd.Next(2) == 0);
            boltArea = Rectangle.Inflate(Rectangle.Round(RectangleF.FromLTRB(Math.Min(a2.X, b2.X), Math.Min(a2.Y, b2.Y), Math.Max(a2.X, b2.X), Math.Max(a2.Y, b2.Y))), 9, 9);
        }

        // 4.02: o pergaminho é o fundo da janela (os painéis transparentes e os cartões mostram o pedaço deles)
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (compact) { base.OnPaintBackground(e); return; }
            try { e.Graphics.DrawImageUnscaled(Theme.Paper(ClientSize.Width, ClientSize.Height, null), 0, 0); }
            catch { using (var b = new SolidBrush(Theme.Panel)) e.Graphics.FillRectangle(b, ClientRectangle); }   // 4.03: sem textura, papel liso
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (compact) { PaintCompact(g); return; }
            floatHits.Clear();
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var gsz = g.Save(); float zh = CurZ; g.ScaleTransform(zh, zh);   // 4.20
            PaintFloatHeader(g, W, Color.FromArgb(244, 236, 220), Color.FromArgb(214, 206, 192), Color.FromArgb(178, 170, 190), Color.FromArgb(242, 104, 92), Color.FromArgb(196, 160, 255));
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (tab == 0) PaintHunt(g);

            string foot = tab == 2 ? "F12 dentro do WoW marca onde você está como próximo ponto" : "F6 print · F7/F8 buff/pet · F9 inicia · F10 para · F11 barra · F12 ponto";
            using (var f = Theme.F(7f)) Theme.HaloText(g, foot, f, Theme.Dim, new RectangleF(0, Height / zh - RB - 20, W, 16), new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center });
            g.Restore(gsz);

        }

        static void CardBg(Graphics g, RectangleF r, float rad = 12)
        {
            Theme.Divider(g, r.X + 2, r.Right - 2, r.Y - 4);
        }
        static Color Lighter(Color c, int d) { return Color.FromArgb(c.A, Math.Min(255, c.R + d), Math.Min(255, c.G + d), Math.Min(255, c.B + d)); }
        // 3.88: título de seção com um tracinho na cor de destaque
        static void Section(Graphics g, string text, float x, float y)
        {
            using (var f = Theme.Serif(7.75f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(text.ToUpperInvariant(), f, b, x + 3, y);
        }

        // 3.13 (pedido de 08/12: "a barra azul da mana indo e voltando"): o que a TELA mostra é a mediana do último 1 s
        // (uma leitura errada solta não pisca a barra) e, se uma leitura falha, segura o último valor bom por até 2,5 s.
        // Só visual — o bot continua decidindo com a leitura da hora.
        readonly Dictionary<string, List<KeyValuePair<DateTime, double>>> steadyHist = new Dictionary<string, List<KeyValuePair<DateTime, double>>>();
        double Steady(string key, double v, bool combat)
        {
            List<KeyValuePair<DateTime, double>> h;
            if (!steadyHist.TryGetValue(key, out h)) steadyHist[key] = h = new List<KeyValuePair<DateTime, double>>();
            var now = DateTime.Now;
            if (v >= 0) h.Add(new KeyValuePair<DateTime, double>(now, v));
            h.RemoveAll(kv => (now - kv.Key).TotalSeconds > 2.5);
            if (h.Count == 0) return v;
            var recent = h.Where(kv => (now - kv.Key).TotalSeconds <= 1.0).Select(kv => kv.Value).OrderBy(x => x).ToList();
            if (recent.Count == 0) return h[h.Count - 1].Value;          // leitura falhou agora: mostra a última boa
            double med = recent[recent.Count / 2];
            // 3.33 (09/12 "eu nem gastei mana, ela só tende a subir, de repente sai de 55% para 54%, e eu sentado"): a barra tem
            // ~118 px (1 px ≈ 0,85%) e o fim dela fica embaixo dos números brancos — quando um dígito muda, a sombra dele
            // come 1 px e a leitura recua 1%. Fora de luta vida/mana/pet só sobem (descanso): queda pequena (< 3%) é tremida
            // da leitura e não aparece; se durar 15 s, aí mostra (gastou de verdade: buff, Conversão).
            double[] sh;
            if (!steadyShown.TryGetValue(key, out sh)) steadyShown[key] = sh = new double[] { -1, 0 };   // [mostrado, desde quando a leitura está abaixo]
            double nowS = now.Ticks / (double)TimeSpan.TicksPerSecond;
            if (!combat && sh[0] >= 0 && med < sh[0] && sh[0] - med < 0.03)
            {
                if (sh[1] == 0) sh[1] = nowS;
                if (nowS - sh[1] < 15) return sh[0];
            }
            sh[0] = med; sh[1] = 0;
            return med;
        }
        readonly Dictionary<string, double[]> steadyShown = new Dictionary<string, double[]>();

        static string Short(double v)
        {
            if (v >= 10000) return ((int)Math.Round(v / 1000)).ToString() + "k";
            if (v >= 1000) return (v / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + "k";
            return ((int)Math.Round(v)).ToString();
        }

        static string Eta(double h) { return double.IsNaN(h) ? "—" : h >= 99 ? "muito" : h < 1 ? "~" + Math.Max(1, (int)(h * 60)) + "min" : "~" + (int)h + "h" + (h % 1 >= 0.1 ? ((int)((h % 1) * 60)).ToString("00") : ""); }

        string DebuffName(string key)
        {
            string nm; return keyNames.TryGetValue(key, out nm) ? nm : "Tecla " + key;
        }

        string StateLine(RunState st)
        {
            if (st == RunState.Stopped) return "Parado";
            string s = st == RunState.Paused ? "Pausado" : "Caçando";
            if (bot.RoutePoint >= 0) return s + " · rota \"" + (string.IsNullOrEmpty(cfg.RouteName) ? "sem nome" : cfg.RouteName) + "\"";
            return s + (cfg.OnlyDefend ? " · só me defendendo" : " · caçando sozinho");
        }

        void PaintHunt(Graphics g)
        {
            var st = bot.State; var sn = bot.Snap;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            // ---- estado ----
            CardBg(g, new RectangleF(14, StatusTop, CW, StatusH));
            // 3.88: faixa na lateral esquerda na cor do estado (verde caçando, âmbar pausado, vermelho parado)
            using (var p = Theme.Round(new RectangleF(16, StatusTop + 12, 3.5f, StatusH - 24), 1.7f)) using (var b = new SolidBrush(Color.FromArgb(200, sc))) g.FillPath(b, p);
            float dx = 30, dy = StatusTop + 17;
            if (st == RunState.Running)
            {
                float ph = (Anim.Now % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, dx - 4 - 5 * ph, dy - 4 - 5 * ph, 8 + 10 * ph, 8 + 10 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, dx - 4, dy - 4, 8, 8);
            using (var f = Theme.F(8.25f, FontStyle.Bold)) using (var b = new SolidBrush(sc)) g.DrawString(StateLine(st), f, b, new RectangleF(38, StatusTop + 9, CW - 40 - 70 - (btnDeath.Visible ? 122 : 0), 16), nowrap);
            string big = st == RunState.Stopped ? "Pronto para iniciar" : bot.Step ?? "";
            using (var f = Theme.Num(12.5f)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(big, f, b, new RectangleF(24, StatusTop + 32, CW - 20, 24), nowrap);   // 3.89: desceu (encostava em "Última morte"/"Zerar")
            var parts = new List<string>();
            int rp = bot.RoutePoint; if (rp >= 0) parts.Add("Ponto " + (rp + 1) + " de " + Bot.ParseRoute(cfg.Route).Count);
            var el = bot.Elapsed;
            if (bot.Copper > 0 || bot.Items > 0) parts.Add(History.Money(bot.Copper) + " · " + bot.Items + " it.");
            if (bot.Deaths > 0) parts.Add(bot.Deaths + (bot.Deaths == 1 ? " morte" : " mortes"));
            float sx = 24;
            if (bot.BagFull)
                using (var f = Theme.F(8f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Red)) { g.DrawString("BOLSA CHEIA", f, b, sx, StatusTop + 56); sx += g.MeasureString("BOLSA CHEIA ·", f).Width; }
            using (var f = Theme.F(8f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(parts.Count == 0 ? (st == RunState.Stopped ? "F9 inicia · F10 para" : "começando…") : string.Join(" · ", parts.ToArray()), f, b, new RectangleF(sx, StatusTop + 56, CW + 14 - sx - 4, 16), nowrap);

            // ---- luta ----
            CardBg(g, new RectangleF(14, FightTop, CW, FightH));
            Section(g, "Luta", 22, FightTop + 10);
            bool fighting = st != RunState.Stopped && (sn.Combat || sn.TargetHp > 0);
            bool rl = fighting && bot.RiskLive;
            int risk = bot.Risk;
            string rt = !fighting ? "Sem luta" : !rl ? "Lendo o risco…" : risk >= 2 ? "Risco alto" : risk == 1 ? "Risco médio" : "Risco baixo";
            Color rc = !rl ? Theme.Panel2 : risk >= 2 ? Theme.Red : risk == 1 ? Theme.Amber : Theme.Fel;
            using (var f = Theme.F(7.5f, FontStyle.Bold))
            {
                var sz = g.MeasureString(rt, f);
                var pr = new RectangleF(14 + CW - 12 - sz.Width - 12, FightTop + 8, sz.Width + 12, 18);
                using (var p = Theme.Round(pr, 6)) using (var b = new SolidBrush(rc)) g.FillPath(b, p);
                using (var b = new SolidBrush(rl ? Theme.OnPill : Theme.Muted)) g.DrawString(rt, f, b, pr.X + 6, pr.Y + 2);
            }
            Func<double, Color> life = v => v >= 0.5 ? Theme.Fel : v >= 0.25 ? Theme.Amber : Theme.Red;
            string[] names = { "Você", "Mana", "Pet", "Mob" };
            double[] vals = { Steady("hp", sn.Hp, sn.Combat), Steady("mana", sn.Mana, sn.Combat), Steady("pet", sn.PetHp, sn.Combat), sn.TargetHp };
            Color[] cols = { life(sn.Hp), Theme.Blue, life(sn.PetHp), Theme.Red };
            // 3.88 (visual D): anéis com o número no meio, em vez de barras
            Color[] rcols = { life(sn.Hp), Theme.Blue, Color.FromArgb(0xa8, 0x70, 0xf0), Theme.Red };   // 4.08: roxo vivo no fundo escuro
            Color[] pcols = { Color.FromArgb(205, 32, 32), Color.FromArgb(40, 100, 225), Color.FromArgb(140, 60, 195), Color.FromArgb(70, 66, 78) };
            float slot = (CW - 20) / 4f;
            for (int i = 0; i < 4; i++)
            {
                float cxr = 14 + 10 + slot * i + slot / 2, cyr = FightTop + 62;
                double v = vals[i] >= 0 ? Anim.Ease("f" + i, vals[i], 7) : -1;
                // 4.10 (vídeo de referência dele): poções no lugar dos anéis — vida vermelha, mana azul (com relâmpago), pet roxo, mob escuro
                var gs = g.Save();
                g.TranslateTransform(cxr - 22 * 1.2f, cyr - 33 * 1.2f); g.ScaleTransform(1.2f, 1.2f);
                Potion(g, 0, 0, v, pcols[i], i == 1, 9f);
                g.Restore(gs);
                using (var f = Theme.F(6.75f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted))
                    g.DrawString(names[i].ToUpperInvariant(), f, b, new RectangleF(cxr - 30, cyr + 30, 60, 12), new StringFormat { Alignment = StringAlignment.Center });
            }
            // tempos estimados + pedra
            float ty = FightTop + 110, tx2 = 25;
            Action<string, Color, bool> run = (t, c, bold) =>
            {
                using (var f = Theme.F(8f, bold ? FontStyle.Bold : FontStyle.Regular)) using (var b = new SolidBrush(c))
                { g.DrawString(t, f, b, tx2, ty, StringFormat.GenericTypographic); tx2 += g.MeasureString(t, f, 400, StringFormat.GenericTypographic).Width; }
            };
            float ttd = bot.TtdSec, ttk = bot.TtkSec;
            if (!fighting) run("Fora de luta.", Theme.Sub, false);
            else if (!rl || (float.IsNaN(ttd) && float.IsNaN(ttk))) run("Medindo o ritmo da luta…", Theme.Sub, false);
            else
            {
                run("Você cai em ", Theme.Sub, false); run(float.IsNaN(ttd) ? "—" : "~" + (int)ttd + " s", Theme.Text, true);
                run(", o mob em ", Theme.Sub, false); run(float.IsNaN(ttk) ? "—" : "~" + (int)ttk + " s", Theme.Text, true); run(".", Theme.Sub, false);
            }
            if (!string.IsNullOrEmpty(cfg.KeyStone)) run(bot.StoneReady ? "  Pedra pronta." : "  Pedra em espera.", bot.StoneReady ? Theme.Sub : Theme.Muted, false);
            // debuffs no mob
            float cx = 25, cyy = FightTop + 128;
            var keys = bot.DebuffKeys; var on = bot.DebuffsOn;
            using (var f = Theme.F(7.5f))
                foreach (var k in keys)
                {
                    bool has = sn.TargetHp > 0, ok = has && Array.IndexOf(on, k) >= 0;
                    string t = DebuffName(k) + (!has ? "" : ok ? " ✓" : " — falta");
                    var sz = g.MeasureString(t, f);
                    if (cx + sz.Width + 12 > 14 + CW - 10) break;
                    var r = new RectangleF(cx, cyy, sz.Width + 12, 19);
                    using (var p = Theme.Round(r, 9.5f)) using (var b = new SolidBrush(!has ? Theme.Panel2 : ok ? Theme.Sel : Theme.MissBg)) g.FillPath(b, p);
                    using (var b = new SolidBrush(!has ? Theme.Muted : ok ? Theme.SelText : Theme.MissText)) g.DrawString(t, f, b, r.X + 6, r.Y + 3);
                    cx = r.Right + 6;
                }

            // ---- números ----
            float tw = (CW - 24) / 5f;   // 3.01: TEMPO · MOBS · EXP · EXP/H · NÍVEL (almas saíram da tela a pedido)
            double hours = el.TotalHours;
            string cmp = "";
            if (hours > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / hours / avgXpH - 1) * 100); cmp = (pct >= 0 ? "▲" : "▼") + Math.Abs(pct) + "%"; }
            double lv = bot.LevelFill;
            bool started = bot.HuntStart != default(DateTime);
            Tile(g, 0, tw, "TEMPO", started ? string.Format("{0}:{1:00}", (int)el.TotalHours, el.Minutes) : "—", "", Theme.Text);
            Tile(g, 1, tw, "MOBS", bot.Kills.ToString(), "", Theme.Text);
            Tile(g, 2, tw, "EXP", bot.Xp > 0 ? Short(Anim.Ease("xp", bot.Xp, 5)) : "—", "", Theme.Text);
            Tile(g, 3, tw, "EXP/H", hours > 0.005 && bot.Xp > 0 ? Short(bot.Xp / hours) : "—", cmp, cmp.StartsWith("▼") ? Theme.Red : Theme.Fel);
            Tile(g, 4, tw, "NÍVEL", lv >= 0 ? Eta(bot.LevelEtaHours) : "—", "", Theme.Text);
            if (lv >= 0)
            {
                var bar = new RectangleF(14 + 4 * (tw + 6) + 8, TileTop + TileH - 11, tw - 16, 4);
                using (var p = Theme.Round(bar, 2)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
                double ev = Anim.Ease("lv", lv, 4);
                using (var p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(4, (float)(bar.Width * ev)), bar.Height), 2)) using (var b = new SolidBrush(Theme.Purple)) g.FillPath(b, p);
                using (var f = Theme.F(6.5f)) using (var b = new SolidBrush(Theme.Muted)) { string lt = (int)(lv * 100) + "%"; var sz = g.MeasureString(lt, f); g.DrawString(lt, f, b, bar.Right - sz.Width + 2, TileTop + 5); }
            }
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.F(8.5f + (k < 0.15f ? (0.15f - k) * 16 : 0), FontStyle.Bold))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - k * k)), Theme.Purple)))
                    g.DrawString("+" + bot.LastXpGain, f, b, 14 + 2 * (tw + 6) + 24, TileTop + 2 - 10 * k);
            }

            // ---- ao vivo ----
            CardBg(g, new RectangleF(14, LogTop, CW, LiveH - RB - 30 - LogTop));
            Section(g, "Ao vivo", 22, LogTop + 11);
            string[] fl = { "Tudo", "Luta", "Rota", unseenWarn > 0 ? "Avisos " + Math.Min(99, unseenWarn) : "Avisos" };
            int[] fv = { 0, 1, 2, 4 };
            float fx = 14 + CW - 10;
            using (var f = Theme.F(7.5f, FontStyle.Bold))
                for (int i = 3; i >= 0; i--)
                {
                    var sz = g.MeasureString(fl[i], f);
                    var r = new Rectangle((int)(fx - sz.Width - 14), LogTop + 7, (int)sz.Width + 14, 21);
                    filterRects[i] = r;
                    bool sel = logFilter == fv[i];
                    if (sel) using (var p = Theme.Round(r, 10.5f)) using (var b = new SolidBrush(Theme.Sel)) g.FillPath(b, p);
                    using (var b = new SolidBrush(sel ? Theme.SelText : i == 3 ? Theme.Amber : Theme.Muted)) g.DrawString(fl[i], f, b, r.X + 7, r.Y + 3);
                    fx = r.X - 2;
                }
            using (var pen = new Pen(Theme.Line2)) g.DrawLine(pen, 15, LogTop + 34, 14 + CW - 1, LogTop + 34);
        }

        void Tile(Graphics g, int i, float tw, string label, string value, string extra, Color extraColor)
        {
            var r = new RectangleF(14 + i * (tw + 6), TileTop, tw, TileH);
            if (i == 0) Theme.Divider(g, 16, 14 + CW - 2, TileTop - 4);
            else using (var pen = new Pen(Color.FromArgb(110, Theme.Line))) g.DrawLine(pen, r.X - 3, r.Y + 8, r.X - 3, r.Bottom - 6);

            using (var f = Theme.F(6.75f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(label, f, b, r.X + 8, r.Y + 7);
            using (var f = Theme.Num(value.Length > 4 ? 10.5f : 12.5f)) using (var b = new SolidBrush(Theme.Text))
            {
                g.DrawString(value, f, b, r.X + 6, r.Y + 22);
                if (extra.Length > 0)
                {
                    float vw = g.MeasureString(value, f).Width;
                    using (var f2 = Theme.F(extra.StartsWith("/") ? 8.5f : 7f, FontStyle.Bold)) using (var b2 = new SolidBrush(extraColor))
                        g.DrawString(extra, f2, b2, r.X + 6, r.Y + 41);
                }
            }
        }

        static void DrawLogo(Graphics g, int x, int y, int s)
        {
            using (var pen = new Pen(Theme.Purple, 2f))
            {
                g.DrawEllipse(pen, x + 3, y + 3, s - 6, s - 6);
                g.DrawLine(pen, x + s / 2f, y, x + s / 2f, y + 5); g.DrawLine(pen, x + s / 2f, y + s - 5, x + s / 2f, y + s);
                g.DrawLine(pen, x, y + s / 2f, x + 5, y + s / 2f); g.DrawLine(pen, x + s - 5, y + s / 2f, x + s, y + s / 2f);
            }
            using (var b = new SolidBrush(Theme.Fel)) g.FillEllipse(b, x + s / 2f - 3, y + s / 2f - 3, 6, 6);
        }

        // ---------------- barra minimizada (3.00) ----------------
        // Estado + tempo · o que está fazendo agora + 3 últimas linhas do Ao vivo · Você/Mana/Pet/Mob · Risco · EXP/h · Nível · Almas · Buff.
        void PaintCompact(Graphics g, bool transparent = false)
        {
            // 3.88 (pedido de 15/12 12:22: "pode mudar as cores e o formato do minimizado também, sem perder informação"):
            // a régua usa a mesma paleta nova da janela grande (Theme.UseCompact fica guardado caso ele queira o roxo de volta)
            // 4.02: a régua tem a paleta dela (preto + ouro); a janela volta para o pergaminho logo depois
            Theme.UseCompact();
            try { PaintCompactInner(g, transparent); } finally { Theme.UseMain(); }
        }
        // 3.88 (pedido de 15/12 12:36–12:41, opção "E" do quadro): régua FLUTUANDO sobre o jogo — blocos soltos com o jogo
        // aparecendo entre eles, anéis de vida/mana/pet sem fundo, menor (56 px) e centralizada, terminando antes dos buffs.
        // Nada de informação saiu: estado·tempo, ponto, rota, mapinha, passo + 3 linhas, vida/mana/pet, EXP/h, Mobs/h, Upa em,
        // EXP, Mobs, Buff. Pixels transparentes deixam o clique passar para o WoW.
        public const int FloatW = 840, FloatH = 64;   // 4.09: sem moldura geral — cada bloco tem a sua; sobra espaço para os raios
        const float CIn0 = 5, CIn1 = 59, CX0 = 2, CX1 = 838;
        readonly List<RectangleF> chipRects = new List<RectangleF>();
        // 4.02 (opção B, 15/12 21:00): bloco preto translúcido com moldura dupla dourada e rebites nos cantos
        static readonly Color ChipBg = Color.FromArgb(178, 12, 11, 16), ChipGold = Color.FromArgb(235, 92, 88, 104), ChipGold2 = Color.FromArgb(150, 44, 42, 52);   // 4.08: ferro, não ouro
        void Chip(Graphics g, RectangleF r)
        {
            // 4.09: cada bloco com a sua moldura de ferro (fundo translúcido — o jogo aparece de leve)
            chipRects.Add(r);
            using (var p = Theme.Round(r, 6))
            {
                using (var b = new SolidBrush(ChipBg)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(230, 8, 8, 10), 3f)) g.DrawPath(pen, p);
                using (var lb = new LinearGradientBrush(RectangleF.Inflate(r, 0, 1), Color.FromArgb(255, 154, 150, 168), Color.FromArgb(255, 58, 55, 68), 90f))
                using (var pen = new Pen(lb, 1.7f)) g.DrawPath(pen, p);
            }
            foreach (var c in new[] { new PointF(r.X + 1, r.Y + 1), new PointF(r.Right - 1, r.Y + 1), new PointF(r.X + 1, r.Bottom - 1), new PointF(r.Right - 1, r.Bottom - 1) })
            {
                var d = new[] { new PointF(c.X, c.Y - 3.5f), new PointF(c.X + 3.5f, c.Y), new PointF(c.X, c.Y + 3.5f), new PointF(c.X - 3.5f, c.Y) };
                using (var b = new SolidBrush(Color.FromArgb(255, 74, 70, 86))) g.FillPolygon(b, d);
                using (var b = new SolidBrush(Color.FromArgb(255, 168, 119, 238))) g.FillEllipse(b, c.X - 1.2f, c.Y - 1.2f, 2.4f, 2.4f);
            }
        }
        void ChipBolts(Graphics g)
        {
            double t = Anim.T / 1000.0, per = 3.6, k = (t % per) / 0.55; int n = (int)(t / per);
            if (k > 1 || chipRects.Count == 0) return;
            var rnd = new Random(n * 17 + 3);
            var r = chipRects[rnd.Next(chipRects.Count)];
            bool topSide = rnd.Next(2) == 0, rev = rnd.Next(2) == 0;
            float y = topSide ? r.Y + 1 : r.Bottom - 1;
            float frac = 0.5f + (float)rnd.NextDouble() * 0.4f, st = (float)rnd.NextDouble() * (1 - frac);
            var a = new PointF(r.X + 4 + (r.Width - 8) * st, y); var b = new PointF(r.X + 4 + (r.Width - 8) * (st + frac), y);
            if (rev) { var tmp = a; a = b; b = tmp; }
            Theme.Bolt(g, a, b, k, n, rnd.Next(2) == 0);
        }
        // 4.06 (pedido de 16/12 09:58: "aspecto líquido nessas bolinhas, tipo uma animação… vida vermelha… estilo vidraria
        // de laboratório"): balão de laboratório (fundo redondo + gargalo) com líquido que ondula e bolhas subindo.
        // A régua já é redesenhada a ~60 quadros/s (timer anim), então a onda anda sozinha.
        static void Flask(Graphics g, float cx, float cy, float w, double v, Color col, float fontPt)
        {
            double t = Environment.TickCount / 1000.0;
            float d = w - 6, bx = cx - d / 2, by = cy - d / 2 + 6;          // bulbo
            var bulb = new RectangleF(bx, by, d, d);
            float nw = d * 0.34f, ny0 = cy - 24, ny1 = by + 4;              // gargalo
            var neck = new RectangleF(cx - nw / 2, ny0 + 2, nw, ny1 - ny0);
            using (var glass = new GraphicsPath { FillMode = FillMode.Winding })
            {
                glass.AddEllipse(bulb); glass.AddRectangle(neck);
                using (var b = new SolidBrush(Color.FromArgb(120, 12, 14, 18))) g.FillPath(b, glass);   // vidro escuro (o jogo aparece um pouco)
                var old = g.Clip;
                if (v > 0)
                {
                    using (var clip = new GraphicsPath()) { clip.AddEllipse(RectangleF.Inflate(bulb, -1.2f, -1.2f)); g.SetClip(clip, CombineMode.Intersect); }
                    float lvl = bulb.Bottom - bulb.Height * (float)Math.Min(1, v);
                    if (v >= 0.995) lvl = bulb.Top - 3;
                    var pts = new List<PointF>();
                    for (float x = bulb.Left - 2; x <= bulb.Right + 2; x += 1.5f)
                        pts.Add(new PointF(x, lvl + 1.4f * (float)Math.Sin(x * 0.32 + t * 3.1) + 0.8f * (float)Math.Sin(x * 0.71 - t * 4.3)));
                    pts.Add(new PointF(bulb.Right + 2, bulb.Bottom + 2)); pts.Add(new PointF(bulb.Left - 2, bulb.Bottom + 2));
                    using (var lb = new LinearGradientBrush(new RectangleF(bulb.X, lvl - 3, bulb.Width, bulb.Bottom - lvl + 6), ControlPaint.Light(col, 0.25f), ControlPaint.Dark(col, 0.35f), 90f))
                        g.FillPolygon(lb, pts.ToArray());
                    using (var pen = new Pen(Color.FromArgb(170, ControlPaint.LightLight(col)), 1.1f)) g.DrawLines(pen, pts.Take(pts.Count - 2).ToArray());   // brilho da superfície
                    // bolhas subindo
                    for (int j = 0; j < 4; j++)
                    {
                        double per = 1.7 + 0.55 * j, tt = (t / per + j * 0.31) % 1.0;
                        float yb = bulb.Bottom - 3 - (float)tt * (bulb.Bottom - 3 - lvl);
                        if (yb < lvl + 2) continue;
                        float xb = cx + (float)Math.Sin(tt * 7 + j * 2.1) * d * 0.22f, rb = 0.9f + 0.5f * (j % 2);
                        using (var bb = new SolidBrush(Color.FromArgb((int)(200 * (1 - tt * 0.6)), 255, 255, 255))) g.FillEllipse(bb, xb - rb, yb - rb, 2 * rb, 2 * rb);
                    }
                    g.Clip = old;
                }
                // vidro: contorno claro, risquinhos de medida e reflexos
                // 4.07 (print de 16/12 10:04: "por que esse quadrado dentro do vidro?"): o contorno é UMA linha só — o arco do
                // bulbo sem o pedaço da boca e as duas laterais do gargalo até onde encostam no bulbo
                {
                    float R = d / 2, half = nw / 2, bcy = by + R;
                    float yi = bcy - (float)Math.Sqrt(Math.Max(0, R * R - half * half));
                    float a = (float)(Math.Asin(Math.Min(1, half / R)) * 180 / Math.PI);
                    using (var pen = new Pen(Color.FromArgb(200, 225, 235, 240), 1.3f))
                    {
                        g.DrawArc(pen, bulb, 270 + a, 360 - 2 * a);
                        g.DrawLine(pen, cx - half, neck.Y, cx - half, yi);
                        g.DrawLine(pen, cx + half, neck.Y, cx + half, yi);
                    }
                }
                using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 0.9f))
                    for (int k = 1; k <= 3; k++) { float yk = bulb.Bottom - bulb.Height * k / 4f; g.DrawLine(pen, bulb.Right - d * 0.26f, yk, bulb.Right - d * 0.14f, yk); }
                using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.6f)) g.DrawArc(pen, RectangleF.Inflate(bulb, -3.5f, -3.5f), 200, 55);
                using (var pen = new Pen(Color.FromArgb(110, 255, 255, 255), 1.2f)) g.DrawLine(pen, neck.X + 2, neck.Y + 2, neck.X + 2, neck.Bottom - 2);
                // boca do balão
                using (var pr = Theme.Round(new RectangleF(cx - nw / 2 - 2.5f, ny0, nw + 5, 4), 2)) using (var b = new SolidBrush(Color.FromArgb(210, 225, 235, 240))) g.FillPath(b, pr);
            }
            string tx = v >= 0 ? ((int)Math.Round(v * 100)).ToString() : "—";
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Num(fontPt)) Shadowed(g, tx, f, Color.FromArgb(255, 250, 244), new RectangleF(bulb.X - 4, bulb.Y + 1, bulb.Width + 8, bulb.Height), sf);
        }

        // 4.08 (pedido de 16/12 19:42: poções como na imagem que ele mandou, "essa azul tem um raio dentro… imagina se de vez
        // em quando esse raio aparecesse dentro do frasco, como um relâmpago"): frasco de vidro (potion_back/front.png, 44×56)
        // com o líquido desenhado aqui — onda, brilho, faíscas e bolhas; na mana, um relâmpago a cada ~6 s.
        const float PCX = 22f, PCY = 35f, PR = 14.6f;   // bulbo (por dentro do vidro) no desenho do frasco
        static void Potion(Graphics g, float x0, float y0, double v, Color col, bool bolt, float fontPt)
        {
            double t = Environment.TickCount / 1000.0;
            var back = Theme.Img("potion_back.png"); var front = Theme.Img("potion_front.png");
            if (back != null) Theme.Stamped(g, "frasco", new RectangleF(x0 - 1, y0 - 1, 46, 58), q => q.DrawImage(back, x0, y0, 44, 56));
            float cx = x0 + PCX, cy = y0 + PCY;
            var bulb = new RectangleF(cx - PR, cy - PR, 2 * PR, 2 * PR);
            if (v > 0)
            {
                var old = g.Clip;
                using (var clip = new GraphicsPath()) { clip.AddEllipse(bulb); g.SetClip(clip, CombineMode.Intersect); }
                float lvl = bulb.Bottom - bulb.Height * (float)Math.Min(1, v);
                if (v >= 0.995) lvl = bulb.Top - 4;
                var pts = new List<PointF>();
                for (float x = bulb.Left - 2; x <= bulb.Right + 2; x += 1.5f)
                    pts.Add(new PointF(x, lvl + 1.2f * (float)Math.Sin(x * 0.33 + t * 3.0) + 0.7f * (float)Math.Sin(x * 0.74 - t * 4.1)));
                var surf = pts.ToArray();
                pts.Add(new PointF(bulb.Right + 2, bulb.Bottom + 2)); pts.Add(new PointF(bulb.Left - 2, bulb.Bottom + 2));
                using (var lp = new GraphicsPath())
                {
                    lp.AddPolygon(pts.ToArray());
                    // líquido: centro claro, bordas fundas (parece volume)
                    using (var rb = new PathGradientBrush(new[] { new PointF(bulb.X - 6, bulb.Y - 6), new PointF(bulb.Right + 6, bulb.Y - 6), new PointF(bulb.Right + 6, bulb.Bottom + 6), new PointF(bulb.X - 6, bulb.Bottom + 6) }))
                    {
                        rb.CenterPoint = new PointF(cx - 3, cy - 1);
                        rb.CenterColor = ControlPaint.Light(col, 0.55f);
                        rb.SurroundColors = new[] { ControlPaint.Dark(col, 0.55f) };
                        g.FillPath(rb, lp);
                    }
                    // brilho interno que respira
                    float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 2.2 + col.R);
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - PR * 0.75f, cy - PR * 0.55f, PR * 1.5f, PR * 1.4f);
                        using (var gb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb((int)(70 + 50 * pulse), 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, col) } })
                        { var o2 = g.Clip; g.SetClip(lp, CombineMode.Intersect); g.FillPath(gb, gp); g.Clip = o2; }
                    }
                    // faíscas flutuando
                    for (int j = 0; j < 7; j++)
                    {
                        double ph = (t * (0.18 + 0.05 * j) + j * 0.37) % 1.0;
                        float sx = cx + (float)Math.Sin(j * 2.3 + t * 0.7) * PR * 0.7f, sy = bulb.Bottom - 2 - (float)ph * (bulb.Bottom - lvl - 2);
                        if (sy < lvl + 1.5f) continue;
                        int a = (int)(220 * Math.Sin(ph * Math.PI));
                        using (var b = new SolidBrush(Color.FromArgb(a, ControlPaint.LightLight(col)))) g.FillEllipse(b, sx - 0.7f, sy - 0.7f, 1.4f, 1.4f);
                    }
                    // bolhas
                    for (int j = 0; j < 3; j++)
                    {
                        double per = 1.9 + 0.6 * j, tt = (t / per + j * 0.41) % 1.0;
                        float yb = bulb.Bottom - 3 - (float)tt * (bulb.Bottom - 3 - lvl);
                        if (yb < lvl + 2) continue;
                        float xb = cx + (float)Math.Sin(tt * 6 + j * 2.1) * PR * 0.35f, r = 0.9f + 0.45f * (j % 2);
                        using (var pen = new Pen(Color.FromArgb((int)(190 * (1 - tt * 0.5)), 255, 255, 255), 0.7f)) g.DrawEllipse(pen, xb - r, yb - r, 2 * r, 2 * r);
                    }
                }
                using (var pen = new Pen(Color.FromArgb(190, ControlPaint.LightLight(col)), 1.1f)) g.DrawLines(pen, surf);   // menisco
                // relâmpago na mana: ~6 s de intervalo, dura ~0,45 s piscando
                if (bolt)
                {
                    double per = 30.0, k = (t + 5) % per; int seed = (int)((t + 5) / per);   // 4.11: relâmpago da mana também a cada ~30 s
                    if (k < 0.45)
                    {
                        bool on = k < 0.08 || (k > 0.14 && k < 0.24) || (k > 0.32 && k < 0.4);
                        if (on)
                        {
                            int sub = (int)(k / 0.12);
                            var rnd = new Random(seed * 7 + sub);
                            using (var fb = new SolidBrush(Color.FromArgb(70, 200, 225, 255))) g.FillEllipse(fb, bulb);   // clarão
                            var bp = new List<PointF>();
                            float bx = cx + (float)(rnd.NextDouble() - 0.5) * PR * 0.8f, byy = Math.Max(bulb.Top + 1, lvl);
                            float end = bulb.Bottom - 2;
                            bp.Add(new PointF(bx, byy));
                            while (byy < end) { byy += 2.5f + (float)rnd.NextDouble() * 3f; bx += (float)(rnd.NextDouble() - 0.5) * 7f; bx = Math.Max(cx - PR + 2, Math.Min(cx + PR - 2, bx)); bp.Add(new PointF(bx, Math.Min(end, byy))); }
                            var arr = bp.ToArray();
                            using (var pen = new Pen(Color.FromArgb(90, 120, 180, 255), 4.5f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
                            using (var pen = new Pen(Color.FromArgb(200, 170, 215, 255), 2f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
                            using (var pen = new Pen(Color.FromArgb(255, 255, 255, 255), 0.9f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
                            // um galho
                            int bi = Math.Max(1, arr.Length / 2);
                            var br = new List<PointF> { arr[bi] }; float gx = arr[bi].X, gy = arr[bi].Y; int dir = rnd.Next(2) == 0 ? -1 : 1;
                            for (int q = 0; q < 3; q++) { gx += dir * (2 + (float)rnd.NextDouble() * 3); gy += 2 + (float)rnd.NextDouble() * 2; br.Add(new PointF(gx, gy)); }
                            using (var pen = new Pen(Color.FromArgb(170, 190, 225, 255), 0.8f)) g.DrawLines(pen, br.ToArray());
                        }
                    }
                }
                g.Clip = old;
            }
            Theme.Fine = true;
            if (front != null) Theme.Stamped(g, "vidro", new RectangleF(x0 - 1, y0 - 1, 46, 58), q => q.DrawImage(front, x0, y0, 44, 56));
            string tx = v >= 0 ? ((int)Math.Round(v * 100)).ToString() : "—";
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Num(fontPt)) Shadowed(g, tx, f, Color.FromArgb(255, 250, 244), new RectangleF(cx - 20, cy - 9, 40, 20), sf);
            Theme.Fine = false;
        }

        // 4.02: orbe de vidro com aro dourado — o "líquido" desce conforme a porcentagem (régua)
        static void Orb(Graphics g, float cx, float cy, float size, double v, Color col, float fontPt)
        {
            float r = size / 2 - 2;
            var rc = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (var clip = new GraphicsPath())
            {
                clip.AddEllipse(rc);
                var old = g.Clip; g.SetClip(clip, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(225, 16, 12, 8))) g.FillEllipse(b, rc);
                if (v > 0)
                {
                    float lvl = rc.Bottom - rc.Height * (float)Math.Min(1, v);
                    var lr = new RectangleF(rc.X, lvl, rc.Width, rc.Bottom - lvl + 1);
                    using (var b = new LinearGradientBrush(new RectangleF(rc.X - 1, rc.Y - 1, rc.Width + 2, rc.Height + 2), ControlPaint.Light(col, 0.35f), ControlPaint.Dark(col, 0.45f), 60f)) g.FillRectangle(b, lr);
                    using (var pen = new Pen(Color.FromArgb(120, ControlPaint.LightLight(col)), 1f)) if (v < 0.99) g.DrawLine(pen, rc.X, lvl, rc.Right, lvl);
                }
                using (var hp = new GraphicsPath())
                {
                    var hr = new RectangleF(cx - r * 0.7f, cy - r * 0.85f, r * 1.0f, r * 0.62f);
                    hp.AddEllipse(hr);
                    using (var b = new PathGradientBrush(hp) { CenterColor = Color.FromArgb(150, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } }) g.FillPath(b, hp);
                }
                g.Clip = old;
            }
            using (var pen = new Pen(Color.FromArgb(255, 70, 46, 14), 1f)) g.DrawEllipse(pen, RectangleF.Inflate(rc, 2.2f, 2.2f));
            using (var pen = new Pen(Color.FromArgb(255, 212, 166, 80), 2.2f)) g.DrawEllipse(pen, rc);
            string t = v >= 0 ? ((int)Math.Round(v * 100)).ToString() : "—";
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Num(fontPt)) Shadowed(g, t, f, Color.FromArgb(250, 236, 200), new RectangleF(cx - size / 2, cy - size / 2 + 1, size, size), sf);
        }
        static void Shadowed(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            var sf2 = new StringFormat(sf) { FormatFlags = sf.FormatFlags | StringFormatFlags.NoClip };
            Theme.Crisp(g, s, f, c, r, sf2, false);   // 4.17: contorno firme, alinhado ao pixel
        }
        // anel com o número no meio (vida/mana/pet/mob) — usado na régua e no cartão Luta
        public static void Ring(Graphics g, float cx, float cy, float size, float stroke, double v, Color col, bool shadow, float fontPt)
        {
            float r = size / 2 - stroke / 2 - 1;
            var rc = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            if (shadow) using (var b = new SolidBrush(Color.FromArgb(150, 8, 12, 22))) g.FillEllipse(b, rc);
            else using (var b = new SolidBrush(Color.FromArgb(235, 14, 13, 18))) g.FillEllipse(b, rc);   // 4.08: disco escuro, anel com brilho
            using (var pen = new Pen(shadow ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(55, col), stroke)) g.DrawEllipse(pen, rc);
            if (!shadow && v > 0) using (var pen = new Pen(Color.FromArgb(60, col), stroke + 5)) g.DrawArc(pen, rc, -90, (float)(360 * Math.Min(1, v)));
            if (v > 0) using (var pen = new Pen(col, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rc, -90, (float)(360 * Math.Min(1, v)));
            string t = v >= 0 ? ((int)Math.Round(v * 100)).ToString() : "—";
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Num(fontPt))
            {
                var box = new RectangleF(cx - size / 2, cy - size / 2 + 1, size, size);
                if (shadow) Shadowed(g, t, f, Theme.Text, box, sf);
                else using (var b = new SolidBrush(Theme.Text)) g.DrawString(t, f, b, box, sf);
            }
        }

        // ---------------- 4.09: régua FLUTUANTE ----------------
        // Pedido de 16/12 20:05: "não quero bordas, não quero fundo, letras nítidas, raios com vida, nada quadradão".
        // Nada de blocos: só texto (com halo escuro suave, como os números do WoW), as poções e os raios com brilho de verdade
        // (a régua tem transparência por pixel, então o brilho pode ir sumindo aos poucos por cima do jogo).
        static readonly Dictionary<string, string> cuts = new Dictionary<string, string>();
        static void Glow(Graphics g, string s, FontRef fr, Color c, float x, float y, float maxW = 0)
        {
            if (string.IsNullOrEmpty(s)) return;
            Font f = fr;
            float em = f.SizeInPoints * 96f / 72f;
            // 4.16: texto que não cabe termina em "…" numa palavra inteira (antes era cortado no meio da letra)
            f = Theme.CrispFont(f);
            if (maxW > 0)
            {
                string k = s + "|" + f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style + "|" + maxW, cut;   // 4.55 (Regra 42): a conta do corte (letra por letra) é feita uma vez só
                if (!cuts.TryGetValue(k, out cut))
                {
                    cut = s;
                    if (g.MeasureString(s, f, 4000, StringFormat.GenericTypographic).Width > maxW)
                    {
                        string t = s;
                        while (t.Length > 1 && g.MeasureString(t + "…", f, 4000, StringFormat.GenericTypographic).Width > maxW) t = t.Substring(0, t.Length - 1);
                        cut = t.TrimEnd(' ', '·', '—', ',') + "…";
                    }
                    if (cuts.Count > 1000) cuts.Clear();
                    cuts[k] = cut;
                }
                s = cut;
            }
            var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
            Theme.Crisp(g, s, f, c, maxW > 0 ? new RectangleF(x, y, maxW + 4, em * 1.6f) : new RectangleF(x, y, 0, 0), sf, maxW <= 0);
        }
        // raio de verdade: zigue-zague por deslocamento do meio, galhos, aura em camadas e núcleo branco
        static List<PointF> BoltPath(PointF a, PointF b, double rough, Random r)
        {
            var pts = new List<PointF> { a, b };
            double dev = rough;
            for (int it = 0; it < 6; it++)
            {
                var nl = new List<PointF>();
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var p = pts[i]; var q = pts[i + 1];
                    float mx = (p.X + q.X) / 2, my = (p.Y + q.Y) / 2, dx = q.X - p.X, dy = q.Y - p.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                    float off = (float)((r.NextDouble() - 0.5) * dev);
                    nl.Add(p); nl.Add(new PointF(mx - dy / Math.Max(1, len) * off, my + dx / Math.Max(1, len) * off));
                }
                nl.Add(pts[pts.Count - 1]); pts = nl; dev *= 0.55;
            }
            return pts;
        }
        static void DrawBolt(Graphics g, List<PointF> pts, Color c, float scale, float alpha)
        {
            var arr = pts.ToArray();
            float[] w = { 24, 13, 6.5f, 3f }; int[] a = { 14, 34, 100, 235 };
            for (int i = 0; i < 4; i++)
                using (var pen = new Pen(Color.FromArgb((int)(a[i] * alpha), c), w[i] * scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(pen, arr);
            using (var pen = new Pen(Color.FromArgb((int)(255 * alpha), 255, 255, 255), 1.6f * scale) { LineJoin = LineJoin.Round }) g.DrawLines(pen, arr);
        }
        void FloatBolts(Graphics g, float W0, float W1, float H)
        {
            double t = Anim.T / 1000.0, per = 5.0, k = t % per; int n = (int)(t / per);
            if (k > 0.9) return;
            var rnd = new Random(n * 7919 + 11);
            bool green = n % 2 == 0;
            Color c = green ? Color.FromArgb(90, 255, 140) : Color.FromArgb(170, 110, 255);
            // de uma ponta a outra da régua, passando por trás de tudo, com 2–3 galhos
            float y0 = H * (0.25f + (float)rnd.NextDouble() * 0.5f), y1 = H * (0.25f + (float)rnd.NextDouble() * 0.5f);
            bool ltr = rnd.Next(2) == 0;
            var a = new PointF(ltr ? W0 : W1, y0); var b = new PointF(ltr ? W1 : W0, y1);
            // cresce rápido (0,12 s), pisca 3 vezes e apaga devagar
            float grow = (float)Math.Min(1, k / 0.12);
            float alpha = k < 0.12 ? 1f : k < 0.2 ? 0.35f : k < 0.28 ? 1f : k < 0.34 ? 0.3f : k < 0.42 ? 0.9f : (float)Math.Max(0, 1 - (k - 0.42) / 0.48) * 0.7f;
            var main = BoltPath(a, b, H * 1.6, new Random(n * 31 + (k < 0.28 ? 0 : 1)));
            int cut = Math.Max(2, (int)(main.Count * grow));
            DrawBolt(g, main.GetRange(0, cut), c, 1f, alpha);
            for (int j = 0; j < 3; j++)
            {
                int at = (int)(main.Count * (0.15 + 0.25 * j + rnd.NextDouble() * 0.1));
                if (at >= cut - 1) continue;
                var s0 = main[at]; float dir = ltr ? 1 : -1;
                var e = new PointF(s0.X + dir * (40 + (float)rnd.NextDouble() * 60), Math.Max(2, Math.Min(H - 2, s0.Y + ((float)rnd.NextDouble() - 0.5f) * H)));
                DrawBolt(g, BoltPath(s0, e, 30, new Random(n * 97 + j)), c, 0.6f, alpha * 0.85f);
            }
            // clarão no ar em volta
            if (alpha > 0.8f)
                using (var gp = new GraphicsPath())
                {
                    var mid = main[main.Count / 2]; gp.AddEllipse(mid.X - 220, mid.Y - 60, 440, 120);
                    using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(35, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(pb, gp);
                }
        }
        // 4.09b (pedido de 16/12 20:09: "raio roxo claro, de vários desenhos, sem pegar de fora a fora; um pega aqui, outro
        // ali"): raios curtos em lugares e ângulos diferentes, às vezes dois juntos, com galhos — roxo-claro
        static void LocalBolts(Graphics g, RectangleF area, int salt)
        {
            double t = Anim.T / 1000.0 + salt * 11.0, per = 30.0; int n = (int)(t / per); double k = t % per;   // 4.11 (20:51): "trovão demais… de 30 em 30 s"
            if (k > 0.75) return;
            var rnd = new Random(n * 7919 + salt * 101);
            int count = 1;
            for (int b = 0; b < count; b++)
            {
                double kb = k - b * 0.18; if (kb < 0 || kb > 0.55) continue;
                float len = 50 + (float)rnd.NextDouble() * 120;
                double ang = (rnd.NextDouble() < 0.6 ? (rnd.NextDouble() - 0.5) * 0.9 : rnd.NextDouble() * Math.PI * 2);
                float x0 = area.X + (float)rnd.NextDouble() * area.Width, y0 = area.Y + (float)rnd.NextDouble() * area.Height;
                var a = new PointF(x0, y0);
                var e = new PointF(Math.Max(area.X, Math.Min(area.Right, x0 + (float)Math.Cos(ang) * len)), Math.Max(area.Y, Math.Min(area.Bottom, y0 + (float)Math.Sin(ang) * len)));
                float grow = (float)Math.Min(1, kb / 0.09);
                float alpha = kb < 0.09 ? 1f : kb < 0.14 ? 0.3f : kb < 0.22 ? 1f : kb < 0.27 ? 0.35f : (float)Math.Max(0, 1 - (kb - 0.27) / 0.28) * 0.85f;
                Color c = rnd.NextDouble() < 0.25 ? Color.FromArgb(225, 205, 255) : Color.FromArgb(196, 160, 255);
                var main = BoltPath(a, e, len * 0.38, new Random(n * 31 + b * 7 + (kb < 0.22 ? 0 : 1)));
                int cut = Math.Max(2, (int)(main.Count * grow));
                DrawBolt(g, main.GetRange(0, cut), c, 0.75f, alpha);
                int nb = 1 + rnd.Next(2);
                for (int j = 0; j < nb; j++)
                {
                    int at = (int)(main.Count * (0.25 + rnd.NextDouble() * 0.5)); if (at >= cut - 1) continue;
                    var s0 = main[at]; double ba = ang + (rnd.NextDouble() < 0.5 ? -1 : 1) * (0.5 + rnd.NextDouble() * 0.7);
                    float bl = len * (0.25f + (float)rnd.NextDouble() * 0.25f);
                    DrawBolt(g, BoltPath(s0, new PointF(s0.X + (float)Math.Cos(ba) * bl, s0.Y + (float)Math.Sin(ba) * bl), bl * 0.4, new Random(n * 97 + j + b * 13)), c, 0.45f, alpha * 0.8f);
                }
                if (alpha > 0.8f)
                    using (var gp = new GraphicsPath())
                    {
                        var mid = main[main.Count / 2]; gp.AddEllipse(mid.X - len * 0.7f, mid.Y - len * 0.35f, len * 1.4f, len * 0.7f);
                        using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(40, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(pb, gp);
                    }
            }
        }

        // ---------------- 4.10: moldura viva ----------------
        // Pedido de 16/12 20:47 (vídeo de outra IA, "em vez de verde, põe roxo; essas bolinhas em volta, que sejam raios"):
        // fumaça roxa subindo pelas laterais, brilho da moldura pulsando e raios correndo pela moldura de vez em quando.
        Rectangle[] FxStrips()
        {
            int h = ClientSize.Height;
            return new[] { new Rectangle(0, 0, 22, h), new Rectangle(W - 22, 0, 22, h), new Rectangle(0, 0, W, RT), new Rectangle(0, h - RB, W, RB) };
        }
        void FrameFx(Graphics g)
        {
            int h = ClientSize.Height; double t = Anim.T / 1000.0;
            var old = g.Clip;
            using (var rg = new Region(Rectangle.Empty)) { foreach (var r in FxStrips()) rg.Union(r); g.SetClip(rg, CombineMode.Intersect); }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // brilho da moldura pulsando (roxo)
            float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 1.7);
            using (var pen = new Pen(Color.FromArgb((int)(40 + 50 * pulse), 170, 110, 255), 3f)) g.DrawRectangle(pen, 7, 25, W - 15, h - 52);
            using (var pen = new Pen(Color.FromArgb((int)(20 + 30 * pulse), 170, 110, 255), 7f)) g.DrawRectangle(pen, 7, 25, W - 15, h - 52);
            // fumaça subindo nas laterais
            for (int i = 0; i < 10; i++)
            {
                double per = 5 + (i % 4), ph = (t / per + i * 0.137) % 1.0;
                bool left = i % 2 == 0;
                float x = (left ? 9 : W - 9) + (float)Math.Sin(t * 0.9 + i) * 5, y = (float)(h - 30 - ph * (h - 70));
                float rr = 8 + 10 * (float)ph; int a = (int)(55 * Math.Sin(ph * Math.PI));
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(x - rr, y - rr * 1.6f, rr * 2, rr * 3.2f);
                    using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(a, 160, 100, 240), SurroundColors = new[] { Color.FromArgb(0, 120, 60, 200) } }) g.FillPath(pb, gp);
                }
            }
            // raios correndo pela moldura (1 a cada ~2,6 s, às vezes 2)
            double per2 = 30.0; int n = (int)((t + 20) / per2); double k = (t + 20) % per2;   // 4.11: ~30 s
            var rnd = new Random(n * 7919 + 3);
            int cnt = 1;
            for (int b = 0; b < cnt; b++)
            {
                double kb = k - b * 0.2; if (kb < 0 || kb > 0.6) continue;
                int side = rnd.Next(4);
                float len = 60 + (float)rnd.NextDouble() * 140;
                PointF a, e;
                if (side < 2) { float x = side == 0 ? 8 : W - 8, y0 = 40 + (float)rnd.NextDouble() * (h - 80 - len); a = new PointF(x, y0); e = new PointF(x + (float)(rnd.NextDouble() - 0.5) * 8, y0 + len); }
                else { float y = side == 2 ? 26 : h - 26, x0 = 20 + (float)rnd.NextDouble() * (W - 40 - Math.Min(len, W - 60)); a = new PointF(x0, y); e = new PointF(x0 + Math.Min(len, W - 60), y + (float)(rnd.NextDouble() - 0.5) * 6); }
                if (rnd.Next(2) == 0) { var tmp = a; a = e; e = tmp; }
                float grow = (float)Math.Min(1, kb / 0.1);
                float alpha = kb < 0.1 ? 1f : kb < 0.15 ? 0.3f : kb < 0.24 ? 1f : kb < 0.29 ? 0.35f : (float)Math.Max(0, 1 - (kb - 0.29) / 0.31) * 0.85f;
                Color c = rnd.NextDouble() < 0.3 ? Color.FromArgb(225, 205, 255) : Color.FromArgb(190, 150, 255);
                var main = BoltPath(a, e, 10, new Random(n * 31 + b * 7 + (kb < 0.24 ? 0 : 1)));
                int cut = Math.Max(2, (int)(main.Count * grow));
                DrawBolt(g, main.GetRange(0, cut), c, 0.6f, alpha);
                for (int j = 0; j < 2; j++)
                {
                    int at = (int)(main.Count * (0.2 + rnd.NextDouble() * 0.6)); if (at >= cut - 1) continue;
                    var s0 = main[at]; float bl = 10 + (float)rnd.NextDouble() * 16;
                    var dir = side < 2 ? new PointF((side == 0 ? 1 : -1) * bl, (float)(rnd.NextDouble() - 0.5) * bl) : new PointF((float)(rnd.NextDouble() - 0.5) * bl, (side == 2 ? 1 : -1) * bl * 0.6f);
                    DrawBolt(g, BoltPath(s0, new PointF(s0.X + dir.X, s0.Y + dir.Y), 6, new Random(n * 97 + j + b)), c, 0.4f, alpha * 0.8f);
                }
            }
            g.Clip = old;
        }

        // ---------------- 4.09b: janela completa FLUTUANTE (aba Caçada) ----------------
        // Pedido de 16/12 20:05–20:09: sem fundo, sem bordas, letras nítidas, raios com vida, nada quadradão — "e a versão
        // completa?". A Caçada vira uma janela com transparência por pixel (como a régua): tudo desenhado aqui, os botões são
        // áreas clicáveis (floatHits). As abas de configuração continuam janelas normais (fundo escuro).
        // 4.18 (pedido de 16/12 21:22: "faça o melhor, independente do monitor"): a Caçada e a régua são desenhadas na
        // escala da tela (125%, 150%, 4K 200%…) — mais pixels por letra em vez de desenho pequeno; em 100% fica igual.
        static float uiScale = -1; static int zoomPct = 125;
        public static float S
        {
            get
            {
                if (uiScale < 0)
                {
                    uiScale = 1;
                    try { var ev = Environment.GetEnvironmentVariable("NVS_SCALE"); if (!string.IsNullOrEmpty(ev)) uiScale = float.Parse(ev, System.Globalization.CultureInfo.InvariantCulture); else using (var gg = Graphics.FromHwnd(IntPtr.Zero)) uiScale = Math.Max(1f, Math.Min(3f, gg.DpiX / 96f)); } catch { }
                    uiScale = Math.Min(4f, uiScale * Math.Max(100, Math.Min(200, zoomPct)) / 100f);
                    Theme.UiZ = uiScale;
                }
                return uiScale;
            }
        }
        // 4.20: a régua não pode passar de x≈1450 (em 1920) — ali começam os buffs que o bot lê (Ref.BuffX0..); ela fica centralizada
        float Sb
        {
            get
            {
                var sb = Screen.PrimaryScreen.Bounds; double k = sb.Width / 1920.0;
                float half = (float)(sb.Left + 1450 * k - (sb.Left + sb.Width / 2));
                return Math.Max(1f, Math.Min(S, 2 * half / FloatW));
            }
        }
        float CurZ { get { return compact ? Sb : (layered || tab != 0) ? S : 1f; } }
        Point L(Point p) { float z = CurZ; return new Point((int)(p.X / z), (int)(p.Y / z)); }   // pixel da tela → coordenada do desenho
        static int Zi(float v) { return (int)Math.Round(v * S); }
        const int FullFloatH = 720;   // 4.20: altura da Caçada flutuante (em pixels de desenho) — 900 px em 125%

        // monta em pixels de desenho e multiplica pela escala uma vez (os já escalados ficam em Theme.Scaled)
        void ScaleTree(Control root)
        {
            // 1º o que tem tamanho fixo, depois os de tamanho automático (o "◀ valor ▶" se ajusta olhando o nome já na escala)
            var all = root.Controls.Cast<Control>().ToList();
            foreach (var c in all) if (!(c is Label && ((Label)c).AutoSize) && !(c is KeyBox)) ScaleOne(c);
            foreach (var c in all) if (c is KeyBox) ScaleOne(c);
            foreach (var c in all) if (c is Label && ((Label)c).AutoSize) ScaleOne(c);
        }
        void ScaleOne(Control c)
        {
            if (!Theme.Scaled.Contains(c))
            {
                float z = S;
                var b = c.Bounds;
                var lbl = c as Label; bool auto = lbl != null && lbl.AutoSize;
                var kb = c as KeyBox;
                if (c is TextBox)
                {
                    float d = Theme.DpiK;
                    var f = c.Font; c.Font = new Font(f.FontFamily, f.SizeInPoints * z / d, f.Style, GraphicsUnit.Point);
                }
                if (kb != null) { kb.MinW = (int)Math.Round(kb.MinW * z); kb.MaxW = (int)Math.Round(kb.MaxW * z); }
                Theme.Scaled.Add(c);
                if (z != 1f)
                {
                    if (auto) c.Location = new Point((int)Math.Round(b.X * z), (int)Math.Round(b.Y * z));
                    else c.Bounds = new Rectangle((int)Math.Round(b.X * z), (int)Math.Round(b.Y * z), (int)Math.Round(b.Width * z), (int)Math.Round(b.Height * z));
                    if (auto) { lbl.AutoSize = false; lbl.AutoSize = true; }
                    if (kb != null) kb.Fit();
                }
            }
            ScaleTree(c);
        }
        bool FloatLive { get { return tab == 0 && !compact && !floatFailed; } }   // 4.11 (20:50): a Caçada flutuante é a escolhida
        bool floatFailed; int floatTries; string floatErr; DateTime hoverAt;
        readonly List<KeyValuePair<Rectangle, Action>> floatHits = new List<KeyValuePair<Rectangle, Action>>();
        Point mouseAt = new Point(-1, -1); int logScroll, floatTick;
        void Hit(Graphics g, RectangleF r, Action a)
        {
            var rr = Rectangle.Round(r);
            floatHits.Add(new KeyValuePair<Rectangle, Action>(rr, a));
            var cq = g.CompositingQuality; g.CompositingQuality = CompositingQuality.HighSpeed;   // 4.55: véu invisível não precisa da mistura fina (lenta)
            using (var hb = new SolidBrush(Color.FromArgb(2, 0, 0, 0))) g.FillRectangle(hb, rr);   // segura o clique (invisível)
            g.CompositingQuality = cq;
        }
        bool Over(RectangleF r) { return r.Contains(mouseAt); }
        static void GlowWrap(Graphics g, string s, FontRef fr, Color c, RectangleF r)
        {
            if (string.IsNullOrEmpty(s)) return;
            var old = g.Clip; g.SetClip(RectangleF.Inflate(r, 4, 4), CombineMode.Intersect);
            Theme.Crisp(g, s, fr, c, r, new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord }, false);
            g.Clip = old;
        }
        static void IconGlow(Graphics g, string glyph, float pt, Color c, RectangleF r, bool hot)
        {
            Theme.Stamped(g, "i|" + glyph + "|" + pt + "|" + c.ToArgb() + "|" + (hot ? 1 : 0), RectangleF.Inflate(r, 8, 8), q => IconGlowDraw(q, glyph, pt, c, r, hot));
        }
        static void IconGlowDraw(Graphics g, string glyph, float pt, Color c, RectangleF r, bool hot)
        {
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Icons(pt))
            {
                for (int i = 2; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) { var r2 = r; r2.Offset(i * 0.7f, i * 0.7f); g.DrawString(glyph, f, b, r2, sf); }
                if (hot) for (int i = 3; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(45, c))) g.DrawString(glyph, f, b, RectangleF.Inflate(r, i, i), sf);
                using (var b = new SolidBrush(c)) g.DrawString(glyph, f, b, r, sf);
            }
        }
        // "botão" de magia: palavra com aura colorida; mais forte com o mouse em cima
        void SpellBtn(Graphics g, string glyph, string text, Color c, RectangleF r, bool enabled, Action a)
        {
            bool hot = enabled && Over(r);
            if (enabled)
                Theme.Stamped(g, "b|" + (hot ? 110 : 55) + "|" + c.ToArgb(), RectangleF.Inflate(r, 8, 4), q =>
                {
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddEllipse(r.X - 6, r.Y - 2, r.Width + 12, r.Height + 4);
                        using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(hot ? 110 : 55, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) q.FillPath(pb, gp);
                    }
                });
            Color fc = enabled ? (hot ? Color.FromArgb(255, 255, 250, 240) : c) : Color.FromArgb(150, 150, 146, 160);
            float tw; using (var f = Theme.F(9.5f, FontStyle.Bold)) tw = g.MeasureString(text, f, 400, StringFormat.GenericTypographic).Width;
            float x0 = r.X + (r.Width - tw - 20) / 2;
            IconGlow(g, glyph, 10f, fc, new RectangleF(x0 - 2, r.Y, 18, r.Height), hot);
            Glow(g, text, Theme.F(9.5f, FontStyle.Bold), fc, x0 + 18, r.Y + r.Height / 2 - 8);
            if (enabled) Hit(g, r, a);
        }
        // 4.12 (pedido de 16/12 20:54: "Rota, Classe e Ajustes mais parecidos com a aba Caçada"): o mesmo cabeçalho em todas
        void PaintFloatHeader(Graphics g, float Wd, Color cream, Color soft, Color dim, Color red, Color violet)
        {
            // ---- título + ícones ----
            Hit(g, new RectangleF(8, 4, Wd - 150, 34), () => { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); });
            floatHits.RemoveAt(floatHits.Count - 1);   // o título só arrasta (cai no "arrastar" do clique)
            Theme.Stamped(g, "logo|" + Theme.Purple.ToArgb() + "|" + Theme.Fel.ToArgb(), new RectangleF(10, 8, 26, 26), q => DrawLogo(q, 12, 10, 22));
            Glow(g, "Nvs Hunting", Theme.Serif(15f), cream, 40, 8);
            float vx; using (var f = Theme.Serif(15f)) vx = 40 + g.MeasureString("Nvs Hunting", f, 400, StringFormat.GenericTypographic).Width + 6;
            Glow(g, "v" + Program.Version + (Program.Teste ? " TESTE" : ""), Theme.Serif(8f, FontStyle.Regular), dim, vx, 17);
            var close = new RectangleF(Wd - 32, 8, 24, 24); var min = new RectangleF(close.X - 28, 8, 24, 24); var pin = new RectangleF(min.X - 28, 8, 24, 24); var bar = new RectangleF(pin.X - 28, 8, 24, 24);
            IconGlow(g, "\uE8BB", 10f, Over(close) ? red : soft, close, Over(close)); Hit(g, close, () => Close());
            IconGlow(g, "\uE921", 10f, soft, min, Over(min)); Hit(g, min, () => { WindowState = FormWindowState.Minimized; });
            IconGlow(g, cfg.TopMost ? "\uE840" : "\uE718", 10f, cfg.TopMost ? red : soft, pin, Over(pin)); Hit(g, pin, () => { cfg.TopMost = !cfg.TopMost; cfg.Save(); overWow = null; KeepOverWow(); });
            IconGlow(g, "\uE73F", 10f, soft, bar, Over(bar)); Hit(g, bar, () => SetCompact(true));

            // ---- abas: só palavras; a escolhida com um traço de luz roxa ----
            string[] tn = { "Caçada", "Rota", "Classe", "Ajustes" }; int[] ti = { 0, 2, 3, 1 };
            float tx = 16;
            for (int i = 0; i < 4; i++)
            {
                float w; using (var f = Theme.Serif(10.5f)) w = g.MeasureString(tn[i], f, 400, StringFormat.GenericTypographic).Width;
                var r = new RectangleF(tx - 6, 42, w + 12, 26);
                bool sel = ti[i] == tab, hot = Over(r);
                Glow(g, tn[i], Theme.Serif(10.5f), sel ? cream : hot ? soft : dim, tx, 46);
                float ax = tx;
                if (sel)
                    Theme.Stamped(g, "aba|" + violet.ToArgb(), new RectangleF(ax - 6, 64, w + 12, 6), q =>
                    {
                        using (var lb = new LinearGradientBrush(new RectangleF(ax - 4, 66, w + 8, 2), Color.FromArgb(0, violet), violet, 0f))
                        {
                            var cb = new ColorBlend { Colors = new[] { Color.FromArgb(0, violet), violet, Color.FromArgb(0, violet) }, Positions = new[] { 0f, 0.5f, 1f } };
                            lb.InterpolationColors = cb; q.FillRectangle(lb, ax - 4, 66, w + 8, 2);
                        }
                    });
                int idx = ti[i]; Hit(g, r, () => { tab = idx; UpdateTabs(); });
                tx += w + 26;
            }

        }
        void PaintFloatFull(Graphics g)
        {
            floatHits.Clear();
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            float Wd = Width / CurZ, Hh = Height / CurZ;
            var st = bot.State; var sn = bot.Snap;
            Color cream = Color.FromArgb(244, 236, 220), soft = Color.FromArgb(214, 206, 192), dim = Color.FromArgb(178, 170, 190);
            Color green = Color.FromArgb(120, 230, 130), amber = Color.FromArgb(244, 192, 92), red = Color.FromArgb(242, 104, 92), violet = Color.FromArgb(196, 160, 255);
            Color sc = st == RunState.Running ? green : st == RunState.Paused ? amber : red;
            try { LocalBolts(g, new RectangleF(4, 4, Wd - 8, Hh - 8), 2); } catch { }

            PaintFloatHeader(g, Wd, cream, soft, dim, red, violet);

            // ---- estado ----
            float y = 84;
            if (st == RunState.Running)
            {
                float ph = (Anim.Now % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, 18 - 5 * ph, y + 5 - 5 * ph, 8 + 10 * ph, 8 + 10 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, 18, y + 5, 8, 8);
            Glow(g, StateLine(st), Theme.F(8.25f, FontStyle.Bold), sc, 32, y + 1, 200);
            float rx = Wd - 16;
            {
                float w; using (var f = Theme.F(8f, FontStyle.Bold)) w = g.MeasureString("Zerar", f, 200, StringFormat.GenericTypographic).Width;
                var r = new RectangleF(rx - w - 18, y - 2, w + 18, 20); bool hot = Over(r);
                IconGlow(g, "\uE72C", 8f, hot ? cream : amber, new RectangleF(r.X, r.Y, 14, 20), hot);
                Glow(g, "Zerar", Theme.F(8f, FontStyle.Bold), hot ? cream : amber, r.X + 16, y + 1);
                Hit(g, r, () =>
                {
                    if (MessageBox.Show(this, "Zerar a caçada? O tempo, os mobs, a EXP e o loot recomeçam do zero.\nOs números de agora ficam guardados no Histórico.", "Nvs Hunting", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) bot.ResetHunt();
                });
                rx = r.X - 12;
            }
            if (deathVideo != null)
            {
                float w; using (var f = Theme.F(8f, FontStyle.Bold)) w = g.MeasureString("Última morte", f, 200, StringFormat.GenericTypographic).Width;
                var r = new RectangleF(rx - w - 18, y - 2, w + 18, 20); bool hot = Over(r);
                IconGlow(g, "\uE714", 8f, hot ? cream : red, new RectangleF(r.X, r.Y, 14, 20), hot);
                Glow(g, "Última morte", Theme.F(8f, FontStyle.Bold), hot ? cream : red, r.X + 16, y + 1);
                Hit(g, r, () => OpenDeathVideo());
            }
            string big = st == RunState.Stopped ? "Pronto para iniciar" : bot.Step ?? "";
            Glow(g, big, Theme.Serif(13.5f), cream, 16, y + 20, Wd - 32);
            var parts = new List<string>();
            int rp = bot.RoutePoint; if (rp >= 0) parts.Add("Ponto " + (rp + 1) + " de " + Bot.ParseRoute(cfg.Route).Count);
            if (bot.Copper > 0 || bot.Items > 0) parts.Add(History.Money(bot.Copper) + " · " + bot.Items + " it.");
            if (bot.Deaths > 0) parts.Add(bot.Deaths + (bot.Deaths == 1 ? " morte" : " mortes"));
            string sub = parts.Count == 0 ? (st == RunState.Stopped ? "F9 inicia · F10 para" : "começando…") : string.Join(" · ", parts.ToArray());
            if (bot.BagFull) sub = "BOLSA CHEIA · " + sub;
            Glow(g, sub, Theme.F(8f), bot.BagFull ? red : dim, 16, y + 46, Wd - 32);
            float bw = (Wd - 32) / 3f, by = y + 68;
            SpellBtn(g, "\uE768", "Iniciar", green, new RectangleF(16, by, bw, 26), st == RunState.Stopped, () => { bot.Avoid = Bounds; bot.Start(); });
            SpellBtn(g, st == RunState.Paused ? "\uE768" : "\uE769", st == RunState.Paused ? "Continuar" : "Pausar", amber, new RectangleF(16 + bw, by, bw, 26), st != RunState.Stopped, () =>
            { if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume(); });
            SpellBtn(g, "\uE71A", "Parar", red, new RectangleF(16 + 2 * bw, by, bw, 26), st != RunState.Stopped, () => bot.Stop());

            // ---- luta ----
            y = by + 46;
            Glow(g, "LUTA", Theme.Serif(8f), dim, 18, y);
            bool fighting = st != RunState.Stopped && (sn.Combat || sn.TargetHp > 0);
            bool rl = fighting && bot.RiskLive; int risk = bot.Risk;
            string rt = !fighting ? "Sem luta" : !rl ? "Lendo o risco…" : risk >= 2 ? "Risco alto" : risk == 1 ? "Risco médio" : "Risco baixo";
            Color rc = !rl ? dim : risk >= 2 ? red : risk == 1 ? amber : green;
            float rtw; using (var f = Theme.F(8f, FontStyle.Bold)) rtw = g.MeasureString(rt, f, 300, StringFormat.GenericTypographic).Width;
            Glow(g, rt, Theme.F(8f, FontStyle.Bold), rc, Wd - 18 - rtw, y);
            Func<double, Color> life = v => v >= 0.5 ? green : v >= 0.25 ? amber : red;
            string[] names = { "Você", "Mana", "Pet", "Mob" };
            double[] vals = { Steady("hp", sn.Hp, sn.Combat), Steady("mana", sn.Mana, sn.Combat), Steady("pet", sn.PetHp, sn.Combat), sn.TargetHp };
            Color[] rcols = { life(sn.Hp), Color.FromArgb(90, 150, 245), Color.FromArgb(180, 125, 250), red };
            float slot = (Wd - 24) / 4f;
            for (int i = 0; i < 4; i++)
            {
                float cxr = 12 + slot * i + slot / 2, cyr = y + 50;
                double v = vals[i] >= 0 ? Anim.Ease("f" + i, vals[i], 7) : -1;
                FloatRing(g, cxr, cyr, 54, v, rcols[i]);
                float lw; using (var f = Theme.F(7f, FontStyle.Bold)) lw = g.MeasureString(names[i].ToUpperInvariant(), f, 200, StringFormat.GenericTypographic).Width;
                Glow(g, names[i].ToUpperInvariant(), Theme.F(7f, FontStyle.Bold), dim, cxr - lw / 2, cyr + 31);
            }
            float ty = y + 98;
            string fl;
            float ttd = bot.TtdSec, ttk = bot.TtkSec;
            if (!fighting) fl = "Fora de luta.";
            else if (!rl || (float.IsNaN(ttd) && float.IsNaN(ttk))) fl = "Medindo o ritmo da luta…";
            else fl = "Você cai em " + (float.IsNaN(ttd) ? "—" : "~" + (int)ttd + " s") + ", o mob em " + (float.IsNaN(ttk) ? "—" : "~" + (int)ttk + " s") + ".";
            if (!string.IsNullOrEmpty(cfg.KeyStone)) fl += bot.StoneReady ? "  Pedra pronta." : "  Pedra em espera.";
            Glow(g, fl, Theme.F(8.25f), soft, 18, ty, Wd - 36);
            // debuffs no mob: palavras coloridas
            float dx = 18;
            foreach (var k in bot.DebuffKeys)
            {
                bool has = sn.TargetHp > 0, ok = has && Array.IndexOf(bot.DebuffsOn, k) >= 0;
                string t = DebuffName(k) + (!has ? "" : ok ? " ✓" : " — falta");
                float w; using (var f = Theme.F(7.75f, FontStyle.Bold)) w = g.MeasureString(t, f, 400, StringFormat.GenericTypographic).Width;
                if (dx + w > Wd - 16) break;
                Glow(g, t, Theme.F(7.75f, FontStyle.Bold), !has ? dim : ok ? violet : Color.FromArgb(240, 150, 180), dx, ty + 18);
                dx += w + 14;
            }

            // ---- números ----
            y = ty + 46;
            var el = bot.Elapsed; double hours = el.TotalHours; bool started = bot.HuntStart != default(DateTime);
            string cmp = "";
            if (hours > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / hours / avgXpH - 1) * 100); cmp = (pct >= 0 ? "▲" : "▼") + Math.Abs(pct) + "%"; }
            double lv = bot.LevelFill;
            string[] lb2 = { "TEMPO", "MOBS", "EXP", "EXP/H", "NÍVEL" };
            string[] vv = { started ? string.Format("{0}:{1:00}", (int)el.TotalHours, el.Minutes) : "—", bot.Kills.ToString(), bot.Xp > 0 ? Short(Anim.Ease("xp", bot.Xp, 5)) : "—",
                hours > 0.005 && bot.Xp > 0 ? Short(bot.Xp / hours) : "—", lv >= 0 ? Eta(bot.LevelEtaHours) : "—" };
            float cw5 = (Wd - 32) / 5f;
            for (int i = 0; i < 5; i++)
            {
                float x0 = 16 + i * cw5;
                Glow(g, lb2[i], Theme.F(7f, FontStyle.Bold), dim, x0, y);
                Glow(g, vv[i], Theme.Num(vv[i].Length > 4 ? 11f : 13f), cream, x0, y + 13);
            }
            if (cmp.Length > 0) Glow(g, cmp, Theme.F(7.25f, FontStyle.Bold), cmp.StartsWith("▼") ? red : green, 16 + 3 * cw5, y + 34);
            if (lv >= 0)
            {
                var lbar = new RectangleF(16 + 4 * cw5, y + 38, cw5 - 10, 3);
                using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(b, lbar.X - 1, lbar.Y - 1, lbar.Width + 2, lbar.Height + 2);
                using (var b = new SolidBrush(violet)) g.FillRectangle(b, lbar.X, lbar.Y, (float)(lbar.Width * Anim.Ease("lv", lv, 4)), lbar.Height);
                Glow(g, (int)(lv * 100) + "%", Theme.F(6.5f, FontStyle.Bold), dim, 16 + 4 * cw5 + 36, y);
            }
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                Glow(g, "+" + bot.LastXpGain, Theme.Num(10f), Color.FromArgb((int)(255 * (1 - k * k)), violet), 16 + 2 * cw5 + 30, y - 4 - 10 * k);
            }

            // ---- carteira (4.41): ouro que tenho · o que a bolsa vende no NPC · total ----
            {
                float wy = y + 50, cw3 = (Wd - 32) / 3f;
                Color gold = Color.FromArgb(245, 205, 95);
                bool hasG = Beacon.Money >= 0, hasB = Beacon.BagSell >= 0;
                string[] wl = { "OURO", "BOLSA NO NPC", "TOTAL" };
                string[] wv = { WalletGold(), WalletBag(), hasG && hasB ? GoldShort(Beacon.Money + Beacon.BagSell) : "—" };
                for (int i = 0; i < 3; i++)
                {
                    float x0 = 16 + i * cw3;
                    Glow(g, wl[i], Theme.F(7f, FontStyle.Bold), dim, x0, wy);
                    Glow(g, wv[i], FitNum(g, wv[i], cw3 - 8, 11f), (i == 1 ? hasB : hasG) ? gold : wv[i] == "/reload" ? amber : dim, x0, wy + 12);
                }
            }

            // ---- ao vivo ----
            y += 92;   // 4.41: era 60 — a carteira entrou entre os números e o Ao vivo
            Glow(g, "AO VIVO", Theme.Serif(8f), dim, 18, y);
            string[] fln = { "Tudo", "Luta", "Rota", unseenWarn > 0 ? "Avisos " + Math.Min(99, unseenWarn) : "Avisos" };
            int[] fv = { 0, 1, 2, 4 };
            float fx = Wd - 16;
            for (int i = 3; i >= 0; i--)
            {
                float w; using (var f = Theme.F(8f, FontStyle.Bold)) w = g.MeasureString(fln[i], f, 200, StringFormat.GenericTypographic).Width;
                var r = new RectangleF(fx - w - 4, y - 3, w + 8, 20);
                bool sel = logFilter == fv[i], hot = Over(r);
                Glow(g, fln[i], Theme.F(8f, FontStyle.Bold), sel ? cream : i == 3 && unseenWarn > 0 ? amber : hot ? soft : dim, r.X + 4, y);
                if (sel) using (var b = new SolidBrush(violet)) g.FillRectangle(b, r.X + 4, y + 15, w, 1.6f);
                int fvi = fv[i]; Hit(g, r, () => { SetFilter(fvi); logScroll = 0; });
                fx = r.X - 8;
            }
            float ly0 = y + 26, ly1 = Hh - 30;
            var items = allLog.Where(PassFilter).ToList();
            float textW = Wd - 16 - 62;
            // 4.14 (print de 21:03: "o ao vivo tá lá embaixo"): as linhas começam logo abaixo do título; quando enche, as mais novas
            // ficam embaixo e as velhas saem por cima. Lista vazia não quebra mais o desenho (era o erro de "índice" do print).
            if (items.Count > 0)
                using (var f = Theme.F(9f))
                {
                    logScroll = Math.Min(logScroll, Math.Max(0, items.Count - 1));
                    int last = items.Count - 1 - logScroll;
                    var hs = new List<float>(); int first = last; float tot = 0;
                    for (int i = last; i >= 0; i--)
                    {
                        var li = items[i]; if (li.HighW != textW) { li.High = g.MeasureString(li.Msg, f, (int)textW).Height; li.HighW = textW; }   // 4.55: mede cada linha uma vez só
                        float h = Math.Min(62, li.High) + 5;
                        if (tot + h > ly1 - ly0) break;
                        tot += h; hs.Insert(0, h); first = i;
                    }
                    float cy = ly0;
                    for (int i = first, j = 0; i <= last && j < hs.Count; i++, j++)
                    {
                        var it = items[i]; float h = hs[j];
                        bool warn = it.Kind == LogKind.Warn, err = it.Kind == LogKind.Error;
                        Color dot = it.Kind == LogKind.Good ? green : warn ? amber : err ? red : it.Kind == LogKind.Action ? Color.FromArgb(110, 165, 250) : violet;
                        Color fg = warn ? Color.FromArgb(250, 214, 135) : err ? red : i == items.Count - 1 ? cream : soft;
                        string time = it.Time.Length >= 5 ? it.Time.Substring(0, 5) : it.Time;
                        Glow(g, time, Theme.F(8.25f), dim, 16, cy + 1);
                        using (var b = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillEllipse(b, 54, cy + 5, 9, 9);
                        using (var b = new SolidBrush(dot)) g.FillEllipse(b, 55.5f, cy + 6.5f, 6, 6);
                        GlowWrap(g, it.Msg, Theme.F(9f), fg, new RectangleF(66, cy, textW, h));
                        cy += h;
                    }
                }
            if (logScroll > 0) Glow(g, "▼ " + logScroll + " mais novas (role para baixo)", Theme.F(7f, FontStyle.Bold), violet, 16, ly1 + 2);
            string foot = "F6 print · F7/F8 buff/pet · F9 inicia · F10 para · F11 barra · F12 ponto";
            float fw; using (var f = Theme.F(6.75f)) fw = g.MeasureString(foot, f, 600, StringFormat.GenericTypographic).Width;
            Glow(g, foot, Theme.F(6.75f), Color.FromArgb(190, 170, 160, 180), Math.Max(6, (Wd - fw) / 2), Hh - 16, Wd - 12);   // 4.16: cabia cortado
        }
        static void FloatRingDraw(Graphics g, float cx, float cy, float size, double v, Color col)
        {
            float r = size / 2 - 4; var rc = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(b, rc);
            using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 7f)) g.DrawEllipse(pen, rc);
            using (var pen = new Pen(Color.FromArgb(45, col), 5f)) g.DrawEllipse(pen, rc);
            if (v > 0)
            {
                float sw = (float)(360 * Math.Min(1, v));
                using (var pen = new Pen(Color.FromArgb(50, col), 11f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rc, -90, sw);
                using (var pen = new Pen(col, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rc, -90, sw);
                using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.2f)) g.DrawArc(pen, RectangleF.Inflate(rc, -1.2f, -1.2f), -90, sw);
            }
        }
        // anel flutuante: trilho escuro translúcido, arco com brilho, número com halo
        static void FloatRing(Graphics g, float cx, float cy, float size, double v, Color col)
        {
            Theme.Stamped(g, "a|" + v.ToString("0.000") + "|" + col.ToArgb(), new RectangleF(cx - size / 2 - 4, cy - size / 2 - 4, size + 8, size + 8), q => FloatRingDraw(q, cx, cy, size, v, col));
            string t = v >= 0 ? ((int)Math.Round(v * 100)).ToString() : "—";
            float tw; using (var f = Theme.Num(11f)) tw = g.MeasureString(t, f, 200, StringFormat.GenericTypographic).Width;
            Theme.Fine = true; Glow(g, t, Theme.Num(11f), Color.FromArgb(250, 244, 230), cx - tw / 2, cy - 9); Theme.Fine = false;
        }

        void PaintFloat(Graphics g)
        {
            var st = bot.State; var sn = bot.Snap;
            Color sc = st == RunState.Running ? Color.FromArgb(120, 230, 130) : st == RunState.Paused ? Color.FromArgb(240, 190, 90) : Color.FromArgb(240, 100, 90);
            float H = Height / CurZ;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            Color cream = Color.FromArgb(244, 236, 220), soft = Color.FromArgb(214, 206, 192), dim = Color.FromArgb(176, 168, 186);
            float x = 10;
            // raio passa por TRÁS do texto
            try { LocalBolts(g, new RectangleF(6, 4, FloatW - 12, H - 8), 1); } catch { }

            // pausar/continuar: ícone com brilho
            var pr = new RectangleF(x, 8, 34, H - 16);
            cPauseRect = Rectangle.Round(pr);
            using (var hb = new SolidBrush(Color.FromArgb(2, 0, 0, 0))) g.FillEllipse(hb, pr);   // quase invisível: segura o clique
            using (var f = Theme.Icons(15f))
            {
                string ic = st == RunState.Running ? "\uE769" : "\uE768";
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                Color ic1 = st == RunState.Running ? Color.FromArgb(200, 160, 255) : Color.FromArgb(120, 235, 140);
                for (int i = 3; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(40, ic1))) { var r2 = RectangleF.Inflate(pr, i, i); g.DrawString(ic, f, b, r2, sf); }
                using (var b = new SolidBrush(ic1)) g.DrawString(ic, f, b, pr, sf);
            }
            x = pr.Right + 8;

            // estado · tempo / ponto / rota
            var el = bot.Elapsed; double hours = el.TotalHours;
            string s1 = (st == RunState.Running ? "CAÇANDO" : st == RunState.Paused ? "PAUSADO" : "PARADO") + (bot.HuntStart != default(DateTime) ? "  " + string.Format("{0}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds) : "");
            int rp = bot.RoutePoint;
            string s2 = rp >= 0 ? "Ponto " + (rp + 1) + "/" + Bot.ParseRoute(cfg.Route).Count : cfg.OnlyDefend ? "Só me defendendo" : "Caçando sozinho";
            string s3 = !string.IsNullOrEmpty(cfg.RouteName) && Bot.ParseRoute(cfg.Route).Count > 0 ? cfg.RouteName : "";
            Glow(g, s1, Theme.F(7f, FontStyle.Bold), sc, x, 9, 124);
            Glow(g, s2, Theme.Serif(10f), cream, x, 22, 124);
            if (s3.Length > 0) Glow(g, s3, Theme.F(7.5f), dim, x, 41, 124);
            x += 128;   // 4.41: 146 → 128 e o texto 244 → 188, para a coluna OURO/BOLSA caber nos mesmos 840 (a 4.36 alargou para 940 e cobriu os buffs)

            // mapinha (sem caixa)
            if (Bot.ParseRoute(cfg.Route).Count > 0)
            {
                RouteMap.MiniNoBg = true;
                try { RouteMap.DrawMini(g, new RectangleF(x, 4, H - 8, H - 8), bot, cfg); } finally { RouteMap.MiniNoBg = false; }
                x += H - 2;
            }

            // o que está fazendo + 3 linhas do Ao vivo
            string step = st == RunState.Stopped ? "Pronto para iniciar" : bot.Step ?? "";
            bool restLine = step.StartsWith("Descansando") || step.StartsWith("Aguardando o WoW");
            Glow(g, step, Theme.Serif(10f), restLine ? Color.FromArgb(245, 200, 110) : cream, x, 6, 180);
            for (int i = 0; i < 3 && i < allLog.Count; i++)
            {
                var it = allLog[allLog.Count - 1 - i];
                Glow(g, it.Msg, Theme.F(7.5f), i == 0 ? soft : i == 1 ? Color.FromArgb(235, dim) : Color.FromArgb(200, dim), x, 25 + i * 12.5f, 180);   // 4.16: a 3ª linha sumia
            }
            x += 188;

            // poções soltas
            Func<double, Color> life = v => v >= 0.5 ? Theme.Fel : v >= 0.25 ? Theme.Amber : Theme.Red;
            double[] vals = { Steady("hp", sn.Hp, sn.Combat), Steady("mana", sn.Mana, sn.Combat), Steady("pet", sn.PetHp, sn.Combat) };
            Color[] cols = { Color.FromArgb(205, 32, 32), Color.FromArgb(40, 100, 225), Color.FromArgb(140, 60, 195) };
            for (int i = 0; i < 3; i++)
            {
                double v = vals[i] >= 0 ? Anim.Ease("c" + i, vals[i], 7) : -1;
                Potion(g, x, H / 2 - 28, v, cols[i], i == 1, 8.5f);
                x += 46;
            }
            x += 8;

            // números
            string mh = hours > 0.05 && bot.Kills > 0 ? ((int)Math.Round(bot.Kills / hours)).ToString() : "—";
            string[,] lab = { { "EXP/H", "MOBS/H", "UPA EM" }, { "EXP", "MOBS", "BUFF" } };
            string[,] val = {
                { hours > 0.005 && bot.Xp > 0 ? Short(bot.Xp / hours) : "—", mh, bot.LevelFill >= 0 ? Eta(bot.LevelEtaHours) : "—" },
                { bot.Xp > 0 ? Short(bot.Xp) : "—", bot.Kills.ToString(), sn.Buff == 1 ? "✓" : sn.Buff == 0 ? "✗" : "—" } };
            Color gold = Color.FromArgb(245, 205, 95);
            Color[,] vc = { { Color.FromArgb(130, 235, 140), cream, cream }, { cream, cream, sn.Buff == 1 ? Color.FromArgb(130, 235, 140) : sn.Buff == 0 ? Color.FromArgb(240, 100, 90) : dim } };
            float cw = 51;
            for (int row = 0; row < 2; row++)
                for (int c = 0; c < 3; c++)
                {
                    float cx0 = x + c * cw, cy0 = 5 + row * 28;
                    Glow(g, lab[row, c], Theme.F(6.25f, FontStyle.Bold), dim, cx0, cy0);
                    Glow(g, val[row, c], FitNum(g, val[row, c], cw - 4, 9.5f), vc[row, c], cx0, cy0 + 10);
                }
            // 4.42: ouro que tenho · o que a bolsa vende no NPC · total ("pra eu ter uma ideia de quanto ouro eu tenho no total")
            {
                bool hasG = Beacon.Money >= 0, hasB = Beacon.BagSell >= 0;
                string[] wl = { "OURO", "BOLSA", "TOTAL" };
                string[] wv = { WalletGold(), WalletBag(), hasG && hasB ? GoldShort(Beacon.Money + Beacon.BagSell) : "—" };
                float wx = x + 3 * cw, vx = wx + 30;
                for (int i = 0; i < 3; i++)
                {
                    float wy = 5 + i * 18;
                    Glow(g, wl[i], Theme.F(6.25f, FontStyle.Bold), dim, wx, wy + 2);
                    Glow(g, wv[i], FitNum(g, wv[i], FloatW - 38 - vx, 8.5f), (i == 0 ? hasG : i == 1 ? hasB : hasG && hasB) ? gold : dim, vx, wy);
                }
            }
            float expX = x;
            // abrir a janela
            var orr = new RectangleF(FloatW - 38, 10, 30, H - 20);
            cOpenRect = Rectangle.Round(orr);
            using (var hb = new SolidBrush(Color.FromArgb(2, 0, 0, 0))) g.FillEllipse(hb, orr);
            using (var f = Theme.Icons(12f))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                for (int i = 2; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) { var r2 = orr; r2.Offset(i * 0.6f, i * 0.6f); g.DrawString("\uE740", f, b, r2, sf); }
                using (var b = new SolidBrush(soft)) g.DrawString("\uE740", f, b, orr, sf);
            }
            // área clicável: a janela layered só recebe clique onde há pixel; um véu quase invisível atrás do texto segura o clique
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                Glow(g, "+" + bot.LastXpGain, Theme.Num(9f), Color.FromArgb((int)(255 * (1 - k * k)), 255, 200, 120), expX + cw * 0.55f, 2 - 6 * k);
            }
        }

        void PaintCompactInner(Graphics g, bool transparent)
        {
            if (transparent) { PaintFloat(g); return; }   // 4.09: régua flutuante
            if (!transparent) g.Clear(Theme.Bg);
            var st = bot.State; var sn = bot.Snap;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            float H = Height;
            var nowrap = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            // 4.08: moldura de ferro com os raios (feita da imagem que ele aprovou); dentro dela continua transparente
            chipRects.Clear();
            float x = CX0 + 2, gap = 5, top = CIn0 + 1, ch = CIn1 - CIn0 - 2;

            // pausar/continuar
            var pr = new RectangleF(x, top, 42, ch); Chip(g, pr);
            cPauseRect = Rectangle.Round(pr);
            using (var f = Theme.Icons(10.5f)) using (var b = new SolidBrush(st == RunState.Running ? Theme.Purple : Theme.Fel))
                g.DrawString(st == RunState.Running ? "" : "", f, b, pr, center);
            x = pr.Right + gap;

            // estado · tempo / ponto / rota
            var el = bot.Elapsed; double hours = el.TotalHours;
            string s1 = (st == RunState.Running ? "CAÇANDO" : st == RunState.Paused ? "PAUSADO" : "PARADO") + (bot.HuntStart != default(DateTime) ? " · " + string.Format("{0}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds) : "");
            int rp = bot.RoutePoint;
            string s2 = rp >= 0 ? "Ponto " + (rp + 1) + "/" + Bot.ParseRoute(cfg.Route).Count : cfg.OnlyDefend ? "Só me defendendo" : "Caçando sozinho";
            string s3 = !string.IsNullOrEmpty(cfg.RouteName) && Bot.ParseRoute(cfg.Route).Count > 0 ? cfg.RouteName : "";
            var sr = new RectangleF(x, top, 132, ch); Chip(g, sr);
            float ly = s3.Length > 0 ? top + 6 : top + 12;
            using (var f = Theme.F(6.75f, FontStyle.Bold)) using (var b = new SolidBrush(sc)) g.DrawString(s1, f, b, new RectangleF(sr.X + 10, ly, sr.Width - 14, 13), nowrap);
            using (var f = Theme.Serif(8.5f)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(s2, f, b, new RectangleF(sr.X + 10, ly + 13, sr.Width - 14, 15), nowrap);
            if (s3.Length > 0) using (var f = Theme.F(7.25f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(s3, f, b, new RectangleF(sr.X + 10, ly + 28, sr.Width - 14, 14), nowrap);
            x = sr.Right + gap;

            // mapinha da rota
            if (Bot.ParseRoute(cfg.Route).Count > 0)
            {
                var mr = new RectangleF(x, top, ch, ch); Chip(g, mr);
                RouteMap.DrawMini(g, new RectangleF(mr.X + 3, mr.Y + 3, mr.Width - 6, mr.Height - 6), bot, cfg);
                x = mr.Right + gap;
            }

            // passo + 3 linhas do Ao vivo
            var ar = new RectangleF(x, top, 236, ch); Chip(g, ar);
            {
                var old = g.Clip; g.SetClip(new RectangleF(ar.X + 8, ar.Y, ar.Width - 14, ar.Height));
                string step = st == RunState.Stopped ? "Pronto para iniciar" : bot.Step ?? "";
                bool restLine = step.StartsWith("Descansando") || step.StartsWith("Aguardando o WoW");
                using (var f = Theme.Serif(8.75f)) using (var b = new SolidBrush(restLine ? Theme.Amber : Theme.Text)) g.DrawString(step, f, b, new RectangleF(ar.X + 10, top + 3, ar.Width - 16, 15), nowrap);
                using (var f = Theme.F(6.75f))
                    for (int i = 0; i < 3 && i < allLog.Count; i++)
                    {
                        var it = allLog[allLog.Count - 1 - i];
                        using (var b = new SolidBrush(i == 0 ? Theme.Text : Theme.Sub)) g.DrawString(it.Msg, f, b, new RectangleF(ar.X + 10, top + 17 + i * 10.5f, ar.Width - 16, 12), nowrap);
                    }
                g.Clip = old;
            }
            x = ar.Right + gap + 2;

            // anéis: você · mana · pet (sem fundo, por cima do jogo)
            Func<double, Color> life = v => v >= 0.5 ? Theme.Fel : v >= 0.25 ? Theme.Amber : Theme.Red;
            double[] vals = { Steady("hp", sn.Hp, sn.Combat), Steady("mana", sn.Mana, sn.Combat), Steady("pet", sn.PetHp, sn.Combat) };
            Color[] cols = { Color.FromArgb(205, 32, 32), Color.FromArgb(40, 100, 225), Color.FromArgb(140, 60, 195) };   // 4.06: vida vermelha (pedido de 16/12), mana azul, pet roxo
            float rs = 44;
            for (int i = 0; i < 3; i++)
            {
                double v = vals[i] >= 0 ? Anim.Ease("c" + i, vals[i], 7) : -1;
                Potion(g, x, H / 2 - 28, v, cols[i], i == 1, 8.5f);   // 4.08: poção de vidro com rolha; a de mana solta raio de vez em quando
                x += rs + 4;
            }
            x += gap - 3;

            // números: EXP/h · Mobs/h · Upa em / EXP · Mobs · Buff
            var nr = new RectangleF(x, top, CX1 - 2 - 40 - gap - x, ch); Chip(g, nr);
            string mh = hours > 0.05 && bot.Kills > 0 ? ((int)Math.Round(bot.Kills / hours)).ToString() : "—";
            string[,] lab = { { "EXP/H", "MOBS/H", "UPA EM" }, { "EXP", "MOBS", "BUFF" } };
            string[,] val = {
                { hours > 0.005 && bot.Xp > 0 ? Short(bot.Xp / hours) : "—", mh, bot.LevelFill >= 0 ? Eta(bot.LevelEtaHours) : "—" },
                { bot.Xp > 0 ? Short(bot.Xp) : "—", bot.Kills.ToString(), sn.Buff == 1 ? "✓" : sn.Buff == 0 ? "✗" : "—" } };
            Color[,] vc = { { Theme.Fel, Theme.Text, Theme.Text }, { Theme.Text, Theme.Text, sn.Buff == 1 ? Theme.Fel : sn.Buff == 0 ? Theme.Red : Theme.Muted } };
            float cw = (nr.Width - 16) / 3f, expX = nr.X + 8;
            for (int row = 0; row < 2; row++)
                for (int c = 0; c < 3; c++)
                {
                    // 3.90 (print de 15/12 14:50: o número ficava em cima do rótulo): sem o recuo automático do Windows e mais espaço
                    float cx0 = nr.X + 9 + c * cw, cy0 = top + 3 + row * 23;
                    var tf = StringFormat.GenericTypographic;
                    using (var f = Theme.F(5.75f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(lab[row, c], f, b, cx0, cy0, tf);
                    using (var f = Theme.Num(8.25f)) using (var b = new SolidBrush(vc[row, c])) g.DrawString(val[row, c], f, b, cx0, cy0 + 10, tf);
                }
            // abrir a janela
            var orr = new RectangleF(CX1 - 2 - 40, top, 40, ch); Chip(g, orr);
            cOpenRect = Rectangle.Round(orr);
            using (var f = Theme.Icons(9.5f)) using (var b = new SolidBrush(Theme.Sub)) g.DrawString("", f, b, orr, center);

            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)   // "+139" subindo em cima do EXP/h
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.Num(8f)) Shadowed(g, "+" + bot.LastXpGain, f, Color.FromArgb((int)(255 * (1 - k * k)), 255, 190, 110), new RectangleF(expX + cw * 0.55f, top + 2 - 6 * k, 60, 14), nowrap);
            }
            try { ChipBolts(g); } catch { }
        }

        // 4.55 (Regra 43): erro que escapou de um botão ou do desenho. Antes abria a janela de erro do .NET por cima do jogo: tirava o foco do WoW e
        // a caçada ficava parada até alguém clicar. Agora sai no Ao vivo (uma vez cada erro) e o app segue.
        readonly HashSet<string> uiErrors = new HashSet<string>();
        public void UiError(Exception ex)
        {
            string at = (ex.StackTrace ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("NvsHunting.")) ?? "";
            if (uiErrors.Count > 20 || !uiErrors.Add(ex.GetType().Name + at)) return;
            AddLog("Erro na janela do app (o bot continua) — " + ex.GetType().Name + ": " + ex.Message + " " + at + " — me manda um print disso", LogKind.Error);
        }

        void SetCompact(bool on)
        {
            if (on) Theme.Clean = false;   // 4.26: a régua fica em cima do jogo — texto com contorno
            if (on == compact) return;
            // 4.55 (Regra 43): F11 com a janela minimizada (no "—" ou escondida atrás de outro programa): a régua "abria" minimizada — nada
            // aparecia — e o lugar da janela era guardado errado. Primeiro volta ao tamanho normal, sem tirar o foco do WoW.
            if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 4);   // SW_SHOWNOACTIVATE
            hiddenForOther = false;
            compact = on;
            overWow = null;   // 3.52: régua sempre fixada — reavalia o "por cima do WoW" na próxima checagem
            if (on)
            {
                SetNoActivate(true);   // 4.56 (Regra 47): aberta a partir de Rota/Classe/Ajustes, clicar nela (pausar, arrastar) tirava o foco do WoW e o bot ficava esperando
                normalBounds = Bounds;
                foreach (Control c in Controls) c.Visible = false;
                // 3.77: régua em cima, centralizada, até antes dos buffs (Ref.CompactX1); números em 2 linhas para caber mais estreita
                var sb = Screen.PrimaryScreen.Bounds;
                double k = sb.Width / 1920.0;
                // 3.88: régua flutuante, centralizada, de tamanho fixo (840×56) — na tela 1920 vai de 540 a 1380, antes dos buffs
                int mid = sb.Left + sb.Width / 2;
                float zb = Sb; Bounds = new Rectangle(mid - (int)(FloatW * zb) / 2, sb.Top + (int)(Ref.CompactY0 * k) + 4, (int)(FloatW * zb), (int)(FloatH * zb));
            }
            else
            {
                Bounds = normalBounds;
                UpdateTabs();
            }
            if (on) { if (!TransparencyKey.IsEmpty) TransparencyKey = Color.Empty; Theme.Glass = false; }
            SetLayered(on || FloatLive);   // 4.09b: régua e Caçada = transparência por pixel
            if (!on) UpdateTabs();
            // 1.88: na régua o Windows 11 desenhava o PRÓPRIO canto arredondado + borda em volta do retângulo da janela,
            // por fora da nossa pílula (o "canto duplo" do print). Na régua: sem canto e sem borda do Windows.
            try
            {
                int corner = 1;                                             // 4.09: nunca arredonda (as duas são transparentes)
                int border = unchecked((int)0xFFFFFFFE);                     // DWMWA_COLOR_NONE
                Native.DwmSetWindowAttribute(Handle, 33, ref corner, 4);
                Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch { }
            bot.Avoid = Bounds;
            Invalidate();
        }

        // 1.70: alfinete ligado = a janela (aberta ou régua) fica por cima SÓ quando o WoW está em primeiro plano;
        // foi para o navegador/outro programa, ela deixa de ficar por cima (não atrapalha). Clicar no próprio app não muda nada.
        bool? overWow;
        bool hiddenForOther;   // 3.80: régua minimizada porque outro programa foi para a frente
        void KeepOverWow()
        {
            if (!IsHandleCreated) return;
            bool want;
            var fg = Native.GetForegroundWindow();
            if (fg == Handle || fg == IntPtr.Zero) return;
            // 3.52 (pedido de 10/12 20:10): a régua (versão minimizada) fica SEMPRE fixada por cima do WoW, com ou sem o alfinete;
            // o alfinete só vale para a janela aberta
            var wowH = Wow.ForegroundWow();
            // 3.80 (pedido de 12/12 16:48: "sobreposição só na tela do WoW ou se eu selecionar ela — às vezes quero mexer em
            // outra coisa"): a régua some (minimiza, sem tirar o foco de ninguém) quando outro programa está em primeiro plano e
            // volta sozinha quando o WoW volta para a frente. Clicar nela na barra de tarefas mostra de novo.
            if (compact)
            {
                if (wowH == IntPtr.Zero && WindowState != FormWindowState.Minimized)
                {
                    hiddenForOther = true; overWow = null;
                    Native.ShowWindow(Handle, 7);   // SW_SHOWMINNOACTIVE
                    return;
                }
                if (wowH != IntPtr.Zero && hiddenForOther)
                {
                    hiddenForOther = false; overWow = null;
                    Native.ShowWindow(Handle, 4);   // SW_SHOWNOACTIVATE — não rouba o foco do WoW
                    if (layered) RenderLayered(); else Invalidate();
                }
            }
            // 3.57: a janela aberta não pode cobrir o farol do NvsBeacon (quadradinhos no canto de cima à esquerda do WoW):
            // em 10/12 23:51 ela cobria e o bot ficou sem saber onde estava. Se encostar, desce só o necessário.
            if (wowH != IntPtr.Zero && !compact && WindowState == FormWindowState.Normal)
            {
                var o = new Native.POINT(); Native.ClientToScreen(wowH, ref o);
                var farol = new Rectangle(o.X, o.Y, 90, 18);
                if (Bounds.IntersectsWith(farol)) Top = farol.Bottom + 2;
            }
            want = (cfg.TopMost || compact) && wowH != IntPtr.Zero;
            if (overWow == want) return;
            overWow = want;
            const uint NOSIZE = 0x1, NOMOVE = 0x2, NOACTIVATE = 0x10;
            if (want) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE);
            else
            {
                Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE);   // tira o "sempre por cima"…
                Native.SetWindowPos(Handle, fg, 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE);              // …e vai para trás do programa que você abriu
            }
        }


        // Animações: só redesenha o que se mexe (bolinha, "+EXP", barras deslizando, linha nova do Ao vivo).
        void Animate()
        {
            if (WindowState == FormWindowState.Minimized) return;
            BackdropTick();   // 4.25
            if (layered) { if ((++floatTick & 1) == 0) RenderLayered(); return; }   // 4.55 (Regra 42): a régua no mesmo passo da janela (~33 quadros/s)
            if (compact) { Invalidate(); return; }
            // 4.11: a Caçada deveria estar flutuante e não está (print de 20:47) — tenta de novo algumas vezes e avisa o motivo
            if (FloatLive && !layered && IsHandleCreated && Visible && floatTick % 60 == 0)
            {
                if (++floatTries <= 3) { try { UpdateTabs(); } catch (Exception ex) { floatErr = ex.Message; } }
                else { floatFailed = true; AddLog("Não consegui deixar a janela flutuante (" + (floatErr ?? "sem motivo") + ") — usando a janela com moldura. Me manda um print disso.", LogKind.Warn); UpdateTabs(); }
            }
            ++floatTick;
            if (!layered && (DateTime.Now - hoverAt).TotalMilliseconds < 400) Invalidate(new Rectangle(0, 0, Width, (int)(HeaderH * CurZ) + 2), false);   // 4.12: brilho do mouse no cabeçalho
            if (tab != 0) return;
            bool run = bot.State == RunState.Running, moving = Anim.Moving;
            Anim.Moving = false;
            if (moving) Invalidate(new Rectangle(0, StatusTop, W, LogTop - StatusTop));
            if (run) Invalidate(new Rectangle(14, StatusTop + 4, 30, 26));
            if ((DateTime.Now - bot.LastXpAt).TotalSeconds < 2.6) Invalidate(new Rectangle(14, TileTop - 14, CW, TileH + 14));
            if (log.Visible && log.Items.Count > 0 && (DateTime.Now - lastLogAdded).TotalSeconds < 1.3)
                log.Invalidate(log.GetItemRectangle(log.Items.Count - 1));
        }

        // Média de EXP/h das caçadas de 10 min ou mais (para o "▲ 12%" do cartão).
        static double AverageXpHour()
        {
            try
            {
                var l = History.Load().Where(x => x.Secs >= 600 && x.Xp > 0).ToList();
                return l.Count == 0 ? -1 : l.Sum(x => (double)x.Xp) * 3600.0 / l.Sum(x => (double)x.Secs);
            }
            catch { return -1; }
        }


        // ---------------- window behaviour ----------------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (compact)
            {
                if (cOpenRect.Contains(L(e.Location))) { SetCompact(false); return; }
                if (cPauseRect.Contains(L(e.Location)))
                {
                    if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume(); else { bot.Avoid = Bounds; bot.Start(); }
                    Invalidate(); return;
                }
                Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); bot.Avoid = Bounds; return;
            }
            if (layered)   // 4.09b: Caçada flutuante — os "botões" são áreas desenhadas
            {
                foreach (var h in floatHits) if (h.Key.Contains(L(e.Location))) { h.Value(); RenderLayered(); return; }
                Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); return;
            }
            { var lp0 = L(e.Location); foreach (var h in floatHits.ToArray()) if (h.Key.Contains(lp0)) { h.Value(); Invalidate(); return; } }   // 4.12/4.20: cabeçalho novo (na escala)
            if (compactRect.Contains(e.Location)) { SetCompact(true); return; }
            if (pinRect.Contains(e.Location)) { cfg.TopMost = !cfg.TopMost; cfg.Save(); overWow = null; KeepOverWow(); Invalidate(); return; }
            if (minRect.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (closeRect.Contains(e.Location)) { Close(); return; }
            if (tab == 0)
            {
                int[] fv = { 0, 1, 2, 4 };
                for (int i = 0; i < 4; i++) if (filterRects[i].Contains(e.Location)) { SetFilter(fv[i]); return; }
            }
            if (L(e.Location).Y < HeaderH) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouseAt = L(e.Location);
            if (!compact) { var lp = mouseAt; Cursor = floatHits.Any(h => h.Key.Contains(lp)) ? Cursors.Hand : Cursors.Default; if (lp.Y < HeaderH) hoverAt = DateTime.Now; }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouseAt = new Point(-1, -1); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (layered && !compact) { logScroll = Math.Max(0, logScroll + (e.Delta > 0 ? 2 : -2)); RenderLayered(); }
            else if (!compact)
            {
                // 4.25: rodinha em cima do fundo (vem da janela de baixo) rola a aba aberta
                Panel p = tab == 1 ? settings : tab == 2 ? routePanel : tab == 3 ? classPanel : null;
                if (p != null && p.AutoScroll)
                {
                    int ny = Math.Max(0, -p.AutoScrollPosition.Y - Math.Sign(e.Delta) * Math.Max(1, Math.Abs(e.Delta) / 120) * (int)(48 * S));
                    p.AutoScrollPosition = new Point(0, ny); Invalidate(true);
                }
            }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetupDwm();
            if (FloatLive) BeginInvoke(new Action(() => { try { UpdateTabs(); } catch { } }));
            Shown += (s9, e9) => { try { UpdateTabs(); } catch { } };
            var names = new[] { "F7", "F8", "F9", "F10", "F6", "F11", "F12" };
            var failed = new List<string>();
            for (int i = 0; i < HotVk.Length; i++)
            {
                // 4.78 (Regra 115): 0x4000 = tecla segurada vale um aperto só (o Windows repetia: F9 segurado 0,5 s iniciava e já pausava)
                try { hotRegistered[i] = Native.RegisterHotKey(Handle, i + 1, 0x4000, (uint)HotVk[i]); } catch { hotRegistered[i] = false; }
                if (!hotRegistered[i]) failed.Add(names[i]);
            }
            if (failed.Count > 0) AddLog("Atalho " + string.Join("/", failed) + " já usado por outro programa — vou ler a tecla direto do teclado.", LogKind.Warn);
            var poll = new System.Windows.Forms.Timer { Interval = 40 };
            poll.Tick += (s2, e2) =>
            {
                for (int i = 0; i < HotVk.Length; i++)
                {
                    if (hotRegistered[i]) continue;
                    bool down;
                    try { down = (Native.GetAsyncKeyState(HotVk[i]) & 0x8000) != 0; } catch { return; }
                    if (down && !hotWasDown[i]) HotKey(i);
                    hotWasDown[i] = down;
                }
            };
            poll.Start();
        }

        void HotKey(int i)
        {
            switch (i)
            {
                case 0: Mark(true); break;
                case 1: Mark(false); break;
                case 2:
                    if (bot.State == RunState.Running) bot.Pause();
                    else if (bot.State == RunState.Paused) bot.Resume();
                    else { bot.Avoid = Bounds; bot.Start(); }
                    break;
                case 3: bot.Stop(); break;
                case 5: SetCompact(!compact); break;   // 3.00: F11 = barra minimizada (o radar saiu)
                case 6:
                    {
                        string m = bot.MarkWaypoint();
                        bool fail = m.StartsWith("!");
                        AddLog(fail ? m.Substring(1) : m, fail ? LogKind.Error : LogKind.Good);
                        ShowRoute();
                        try { (fail ? System.Media.SystemSounds.Hand : System.Media.SystemSounds.Asterisk).Play(); } catch { }
                    }
                    break;
                case 4:
                    Background("Print", () =>
                    {
                        string m = bot.SaveSnapshot();
                        bool fail = m.StartsWith("!");
                        AddLog(fail ? m.Substring(1) : m, fail ? LogKind.Error : LogKind.Good);
                    });
                    break;
            }
        }

        void Mark(bool buff)
        {
            string msg = bot.MarkIcon(buff);
            bool fail = msg.StartsWith("!");
            if (fail) msg = msg.Substring(1);
            AddLog(msg, fail ? LogKind.Error : LogKind.Good);
            try { (fail ? System.Media.SystemSounds.Hand : System.Media.SystemSounds.Asterisk).Play(); } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                int id = m.WParam.ToInt32();
                if (id >= 1 && id <= HotVk.Length) HotKey(id - 1);
                return;
            }
            // 1.78: clicar no app NÃO tira o foco do WoW (antes o bot ficava "Aguardando o WoW em primeiro plano" a cada clique).
            // Só as abas com caixas de tecla pegam o foco (para digitar teclas nas caixinhas).
            if (m.Msg == 0x21 && (tab == 0 || compact)) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE → MA_NOACTIVATE (4.56: a régua também)
            base.WndProc(ref m);
            // 4.25: a janela andou, mudou de tamanho, de lugar na pilha, apareceu ou sumiu → o fundo vai junto
            if (m.Msg == 0x47 && backdrop != null && m.LParam != IntPtr.Zero)
            {
                uint fl = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 2 * IntPtr.Size + 16);
                if ((fl & 0x7) != 0x7 || (fl & 0xC0) != 0) SyncBackdrop(false);   // não é só NOSIZE|NOMOVE|NOZORDER
            }
        }

        // estilo "não ativa" (vale também para arrastar a janela); tirado na aba Ajustes
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000; return cp; }   // WS_EX_NOACTIVATE
        }
        void SetNoActivate(bool on)
        {
            if (!IsHandleCreated) return;
            try
            {
                int ex = Native.GetWindowLong(Handle, -20);
                int nx = on ? ex | 0x08000000 : ex & ~0x08000000;
                if (nx != ex) Native.SetWindowLong(Handle, -20, nx);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { if (backdrop != null && !backdrop.IsDisposed) backdrop.Close(); } catch { }   // 4.25
            bot.Stop();
            bot.WaitEnd(4000);   // 4.53: deixa o bot escrever o fim do log, o resumo e o histórico antes de fechar
            if (telegram != null) telegram.Stop();
            bot.SaveResume();   // 3.29: o próximo Iniciar (em até 20 min) continua esta caçada
            Input.ReleaseAll();
            try { for (int i = 0; i < HotVk.Length; i++) if (hotRegistered[i]) Native.UnregisterHotKey(Handle, i + 1); } catch { }
            if (compact) { cfg.WindowX = normalBounds.Left; cfg.WindowY = normalBounds.Top; }
            else if (WindowState == FormWindowState.Normal) { cfg.WindowX = Left; cfg.WindowY = Top; }
            cfg.Save();
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        public const string Version = "4.80";
        // RELEITURA 1 (15/12): Teste = true só nas versões de TESTE (área de trabalho/Downloads, não se atualizam sozinhas)
        public const bool Teste = false;
        [STAThread]
        static void Main(string[] args)
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch { }   // TLS 1.2 (GitHub)
            // 3.14: cada leitura da tela é uma imagem de 8 MB — coleta de lixo sem pausas longas no meio da caçada
            try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
            try { Native.timeBeginPeriod(1); } catch { }
            bool created;
            using (var mutex = new Mutex(true, "NvsHunting_single_instance", out created))
            {
                if (!created && Array.IndexOf(args, "--depois-de-atualizar") >= 0)
                {
                    try { created = mutex.WaitOne(20000); } catch (AbandonedMutexException) { created = true; }   // espera a versão velha fechar
                }
                if (!created) { MessageBox.Show("O Nvs Hunting já está aberto.", "Nvs Hunting"); return; }
                Updater.CleanOld();
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var cfg = Config.Load();
                // 4.23: o app caiu de vez (erro fatal) → avisa, se ligado (espera até ~25 s para enviar)
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    var ex = e.ExceptionObject as Exception;
                    TelegramLink.SendCrash(cfg, "🛑 O app fechou com erro em " + DateTime.Now.ToString("dd/MM HH:mm:ss") + " (v" + Version + ").\n\n" + (ex != null ? ex.ToString() : "" + e.ExceptionObject));
                };
                var main = new MainForm(cfg);
                Application.ThreadException += (s, e) => main.UiError(e.Exception);   // 4.55 (Regra 43)
                Application.Run(main);
            }
        }
    }
}
