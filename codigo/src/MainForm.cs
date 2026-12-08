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
        public static readonly Color Bg = Color.FromArgb(20, 18, 28);
        public static readonly Color Panel = Color.FromArgb(30, 26, 43);
        public static readonly Color Panel2 = Color.FromArgb(39, 34, 56);
        public static readonly Color Line = Color.FromArgb(52, 46, 74);
        public static readonly Color Text = Color.FromArgb(234, 231, 243);
        public static readonly Color Muted = Color.FromArgb(142, 136, 166);
        public static readonly Color Purple = Color.FromArgb(155, 107, 255);
        public static readonly Color Fel = Color.FromArgb(132, 226, 102);
        public static readonly Color Amber = Color.FromArgb(245, 185, 66);
        public static readonly Color Red = Color.FromArgb(255, 92, 108);
        public static readonly Color Blue = Color.FromArgb(110, 168, 255);
        // 1.69: fontes guardadas (antes cada quadro criava e destruía dezenas de Font — pesado a 60 quadros/s).
        // O "using (var f = Theme.F(..))" continua valendo: FontRef.Dispose não faz nada.
        static readonly Dictionary<string, FontRef> fonts = new Dictionary<string, FontRef>();
        static FontRef Get(string fam, float size, FontStyle st)
        {
            string k = fam + "|" + size + "|" + (int)st; FontRef r;
            lock (fonts) if (!fonts.TryGetValue(k, out r)) fonts[k] = r = new FontRef(new Font(fam, size, st, GraphicsUnit.Point));
            return r;
        }
        public static FontRef F(float size, FontStyle st = FontStyle.Regular) { return Get("Segoe UI", size, st); }
        public static FontRef Icons(float size) { return Get("Segoe MDL2 Assets", size, FontStyle.Regular); }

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
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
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
            Cursor = Cursors.Hand; Font = Theme.F(9f, FontStyle.Bold); BackColor = Color.Transparent;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = !Enabled ? Theme.Panel : down ? ControlPaint.Dark(Accent, 0.1f) : hover ? Accent : Color.FromArgb(46, Accent);
            Color fg = !Enabled ? Theme.Muted : (hover || down) ? Theme.Bg : Accent;
            using (var p = Theme.Round(r, 7))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(Enabled ? Color.FromArgb(150, Accent) : Theme.Line))
            { g.FillPath(b, p); g.DrawPath(pen, p); }
            using (var ib = new SolidBrush(fg))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                if (Glyph.Length > 0)
                {
                    var ts = g.MeasureString(Text, Font);
                    float total = 16 + ts.Width;
                    float x0 = (Width - total) / 2;
                    using (var gf = Theme.Icons(9f)) g.DrawString(Glyph, gf, ib, new RectangleF(x0 - 2, 0, 18, Height), sf);
                    g.DrawString(Text, Font, ib, new RectangleF(x0 + 16, 0, ts.Width + 2, Height), sf);
                }
                else g.DrawString(Text, Font, ib, new RectangleF(0, 0, Width, Height), sf);
            }
        }
    }

    sealed class DarkCheck : Control
    {
        bool on;
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }
        public event EventHandler CheckedChanged;
        public DarkCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Font = Theme.F(8.5f); Height = 22;
        }
        protected override void OnClick(EventArgs e) { Checked = !on; var h = CheckedChanged; if (h != null) h(this, e); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var track = new RectangleF(1, 4, 28, 14);
            using (var p = Theme.Round(track, 7)) using (var b = new SolidBrush(on ? Theme.Fel : Theme.Line)) g.FillPath(b, p);
            float kx = on ? track.Right - 12 : track.X + 2;
            using (var b = new SolidBrush(on ? Theme.Bg : Theme.Muted)) g.FillEllipse(b, kx, track.Y + 2, 10, 10);
            using (var b = new SolidBrush(Theme.Text)) g.DrawString(Text, Font, b, 36, 3);
        }
    }

    // Aba Radar (1.62): os mobs que o bot enxerga em volta, com o feixe girando. Você no centro, para frente = para cima.
    sealed class RadarView : Control
    {
        public Bot Bot;
        public RadarView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Theme.Panel);
            float d = Math.Min(Height - 12, Width - 96), cx = 6 + d / 2, cy = Height / 2f, R = d / 2;
            var dots = Draw(g, Bot, new RectangleF(cx - R, cy - R, d, d), false);
            bool running = Bot != null && Bot.State == RunState.Running;
            float lx = cx + R + 10; float ly = 4;
            using (var f = Theme.F(7.5f))
            {
                Action<Color, string> leg = (col, t) =>
                {
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, lx, ly + 4, 7, 7);
                    using (var b = new SolidBrush(Theme.Text)) g.DrawString(t, f, b, lx + 10, ly);
                    ly += 14;
                };
                leg(Theme.Purple, "você"); leg(Theme.Red, "alvo"); leg(Theme.Fel, "verde"); leg(Theme.Amber, "amarelo");
                leg(Color.FromArgb(255, 140, 60), "forte"); leg(Theme.Muted, "cinza");
                ly += 4;
                using (var b = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("tracejado =", f, b, lx, ly); ly += 12;
                    g.DrawString("limite de caça", f, b, lx, ly); ly += 16;
                    g.DrawString(dots.Length + " mob(s) à vista", f, b, lx, ly);
                }
            }
            if (!running) using (var f = Theme.F(8f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString("parado", f, b, new RectangleF(cx - R, cy + R / 2, d, 16), new StringFormat { Alignment = StringAlignment.Center });
        }

        // 1.69: os mobs do radar deslizam até a posição nova (a leitura vem a cada 400 ms) em vez de pular; mob novo aparece aos poucos.
        static readonly Dictionary<bool, List<double[]>> shown = new Dictionary<bool, List<double[]>>();
        static readonly Dictionary<bool, double> shownT = new Dictionary<bool, double>();
        static List<double[]> Glide(bool key, Bot.RadarDot[] dots)
        {
            List<double[]> prev; if (!shown.TryGetValue(key, out prev)) prev = new List<double[]>();
            double t = Anim.T, last; if (!shownT.TryGetValue(key, out last)) last = t;
            double dt = Math.Min(0.25, (t - last) / 1000.0); shownT[key] = t;
            double a = 1 - Math.Exp(-8 * dt);
            var used = new bool[prev.Count]; var next = new List<double[]>();
            foreach (var d in dots)
            {
                int best = -1; double bd = 0.18 * 0.18;
                for (int i = 0; i < prev.Count; i++)
                {
                    if (used[i]) continue;
                    double ex = prev[i][2] - d.X, ey = prev[i][3] - d.Y, dd = ex * ex + ey * ey;   // compara com o alvo anterior
                    if (dd < bd) { bd = dd; best = i; }
                }
                double[] p;
                if (best >= 0) { used[best] = true; var o = prev[best]; p = new[] { o[0] + (d.X - o[0]) * a, o[1] + (d.Y - o[1]) * a, d.X, d.Y, Math.Min(1, o[4] + dt * 4) }; }
                else p = new[] { d.X, d.Y, d.X, d.Y, 0.0 };
                if (Math.Abs(p[0] - d.X) + Math.Abs(p[1] - d.Y) > 0.002 || p[4] < 1) Anim.Moving = true;
                next.Add(p);
            }
            shown[key] = next;
            return next;
        }

        // Desenha o radar (círculo, varredura, mobs, você) dentro de circ; devolve os mobs desenhados. small = versão da faixa compacta.
        public static Bot.RadarDot[] Draw(Graphics g, Bot bot, RectangleF circ, bool small)
        {
            float d = circ.Width, R = d / 2, cx = circ.X + R, cy = circ.Y + R;
            using (var b = new SolidBrush(Color.FromArgb(15, 26, 18))) g.FillEllipse(b, circ);
            float lim = bot == null ? 0.4f : Math.Max(0.1f, bot.RadarLimit);
            // 1.74: escala em raiz quadrada — mob perto sai de baixo do "você" e fica visível; o limite fica a ~79% do raio
            float span = lim * 1.6f;
            float me = small ? 2.5f : 4.5f;                      // "você" bem menor (antes cobria o mob perto)
            float minR = me + (small ? 3.5f : 6f), edge = small ? R - 3 : R - 5;
            Func<double, float> radial = dd => (float)Math.Min(edge, minR + (R - minR) * Math.Sqrt(Math.Max(0, dd) / span));
            using (var pen = new Pen(Color.FromArgb(35, 64, 42)))
            {
                g.DrawEllipse(pen, circ); g.DrawEllipse(pen, cx - R / 3, cy - R / 3, R * 2 / 3, R * 2 / 3);
                g.DrawLine(pen, cx - R, cy, cx + R, cy); g.DrawLine(pen, cx, cy - R, cx, cy + R);
            }
            using (var pen = new Pen(Color.FromArgb(70, 120, 70)) { DashStyle = DashStyle.Dash })
            {
                float lr = radial(lim);
                g.DrawEllipse(pen, cx - lr, cy - lr, 2 * lr, 2 * lr);
            }
            bool running = bot != null && bot.State == RunState.Running;
            int now = Anim.Now;
            // varredura igual ao desenho B: gira uma volta a cada 3 s, borda clara na frente e rastro de 60° sumindo (sempre gira; parado fica mais fraca)
            {
                float a = (now % 3000) / 3000f * 360f - 90f;
                int top = running ? 82 : 34;
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(circ); var old = g.Clip; g.SetClip(clip, CombineMode.Intersect);
                    for (int i = 0; i < 30; i++)
                        using (var b = new SolidBrush(Color.FromArgb((int)(top * (1 - i / 30f)), 122, 224, 108)))
                            g.FillPie(b, circ.X, circ.Y, circ.Width, circ.Height, a - (i + 1) * 2f, 2.2f);
                    using (var pen = new Pen(Color.FromArgb(running ? 150 : 60, 122, 224, 108), 1.2f))
                        g.DrawLine(pen, cx, cy, cx + R * (float)Math.Cos(a * Math.PI / 180), cy + R * (float)Math.Sin(a * Math.PI / 180));
                    g.Clip = old;
                }
            }
            var dots = bot == null ? new Bot.RadarDot[0] : bot.Radar;
            var pos = Glide(small, dots);
            int k = 0;
            foreach (var dt in dots)
            {
                var gp = pos[k];
                k++;
                double dd = Math.Sqrt(gp[0] * gp[0] + gp[1] * gp[1]);
                float rr = radial(dd);
                double ux = dd > 1e-6 ? gp[0] / dd : 0, uy = dd > 1e-6 ? gp[1] / dd : 1;   // bem em cima de você → aparece logo à frente
                float x = cx + (float)(ux * rr), y = cy - (float)(uy * rr);
                Color c = dt.Target ? Color.FromArgb(224, 82, 79) : dt.Diff == Vision.Difficulty.Green ? Color.FromArgb(122, 224, 108) : dt.Diff == Vision.Difficulty.Grey ? Color.FromArgb(141, 134, 166)
                        : dt.Diff == Vision.Difficulty.Orange || dt.Diff == Vision.Difficulty.Red ? Color.FromArgb(255, 140, 60) : Color.FromArgb(255, 207, 106);
                if (dt.Target)
                {
                    // linha tracejada andando até o alvo + anel que cresce e some (1,8 s)
                    using (var pen = new Pen(Color.FromArgb(255, 207, 106), 2f) { DashPattern = new float[] { 2.5f, 2.5f }, DashOffset = -(now % 1000) / 1000f * 5f })
                        g.DrawLine(pen, cx, cy, x, y);
                    float ph = (now % 1800) / 1800f, rs = (small ? 5 : 8) * (0.3f + 1.3f * (1 - (1 - ph) * (1 - ph)));
                    using (var pen = new Pen(Color.FromArgb((int)(205 * (1 - ph)), c), 2f)) g.DrawEllipse(pen, x - rs, y - rs, 2 * rs, 2 * rs);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, x - (small ? 3.5f : 5), y - (small ? 3.5f : 5), small ? 7 : 10, small ? 7 : 10);
                }
                else
                {
                    // "blip": pulsa tamanho e brilho, cada mob num tempo diferente
                    double ph = ((now + k * 600) % 1800) / 1800.0, ez = (1 - Math.Cos(ph * 2 * Math.PI)) / 2;
                    float sz = (float)((small ? 6 : 9) * (0.8 + 0.45 * ez)); int al = (int)(255 * (0.35 + 0.65 * ez));
                    al = (int)(al * gp[4]);
                    using (var b = new SolidBrush(Color.FromArgb(al, c))) g.FillEllipse(b, x - sz / 2, y - sz / 2, sz, sz);
                    if (dt.Hurt) using (var pen = new Pen(Color.FromArgb(224, 82, 79))) g.DrawEllipse(pen, x - 7, y - 7, 14, 14);
                }
            }
            using (var b = new SolidBrush(Theme.Purple)) g.FillEllipse(b, cx - me, cy - me, 2 * me, 2 * me);
            using (var pen = new Pen(Theme.Text, small ? 1.2f : 1.5f)) g.DrawEllipse(pen, cx - me, cy - me, 2 * me, 2 * me);
            return dots;
        }
    }

    public sealed class MainForm : Form
    {
        readonly Config cfg;
        readonly Bot bot;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        readonly ListBox log = new SmoothList();
        readonly Panel settings = new Panel(), routePanel = new Panel();   // 2.00: aba Rota separada dos Ajustes
        Panel host;   // onde os Lbl/Box/KBox/Check entram (Ajustes ou Rota)
        readonly FlatButton btnStart = new FlatButton(), btnPause = new FlatButton(), btnStop = new FlatButton();
        readonly FlatButton tabLive = new FlatButton(), tabSet = new FlatButton(), tabHist = new FlatButton(), tabRoute = new FlatButton();
        readonly RadarView radar = new RadarView();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };   // animações (~60 quadros/s; 1.69)
        bool compact; Rectangle normalBounds, compactRect, cPauseRect, cOpenRect;
        double avgXpH = -1; DateTime lastLogAdded = DateTime.MinValue;
        readonly ListBox hist = new SmoothList();
        int tab;   // 0 ao vivo (com o radar embaixo), 1 ajustes, 3 histórico
        Rectangle radarHdr;   // faixa "Radar" embaixo do Ao vivo: clique abre/minimiza
        readonly List<KeyValuePair<string, LogKind>> pending = new List<KeyValuePair<string, LogKind>>();
        Label lblBuffMark, lblPetMark, lblLearn;
        Rectangle pinRect, minRect, closeRect;

        const int W = 272, HeaderH = 32;   // 1.64: janela mais fina e mais baixa
        // F7 marca buff, F8 marca pet, F9 iniciar/pausar, F10 parar
        static readonly int[] HotVk = { 0x76, 0x77, 0x78, 0x79, 0x75, 0x7A, 0x7B };   // F7 F8 F9 F10 F6 F11 (1.88: radar) F12 (1.98: ponto da rota)
        readonly bool[] hotRegistered = new bool[7], hotWasDown = new bool[7];

        public MainForm(Config c)
        {
            cfg = c;
            bot = new Bot(cfg);
            bot.OnLog += (m, k) => { lock (pending) pending.Add(new KeyValuePair<string, LogKind>(DateTime.Now.ToString("HH:mm:ss") + "  " + m, k)); };

            Text = "Nvs Hunting";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            ClientSize = new Size(W, BaseH);
            DoubleBuffered = true;
            Font = Theme.F(9f);
            TopMost = false;   // 1.70: fica por cima SÓ do WoW (KeepOverWow), não de todas as janelas
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = cfg.WindowX >= 0 && cfg.WindowY >= 0 && SystemInformation.VirtualScreen.Contains(cfg.WindowX + 20, cfg.WindowY + 20)
                ? new Point(cfg.WindowX, cfg.WindowY) : new Point(wa.Left + 8, wa.Top + 140);

            int y = 154;
            Btn(btnStart, "Iniciar", "", Theme.Fel, new Rectangle(12, y, 78, 26), (s, e) => { bot.Avoid = Bounds; bot.Start(); });
            Btn(btnPause, "Pausar", "", Theme.Amber, new Rectangle(97, y, 78, 26), (s, e) =>
            {
                if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume();
            });
            Btn(btnStop, "Parar", "", Theme.Red, new Rectangle(182, y, 78, 26), (s, e) => bot.Stop());
            foreach (var bb in new[] { btnStart, btnPause, btnStop }) bb.Font = Theme.F(8.5f, FontStyle.Bold);

            y = 208;
            // 1.94: aba Histórico tirada a pedido (07/12: "ele não precisa mais"); o arquivo continua só para a média de EXP/h do cartão
            Btn(tabLive, "Ao vivo", "", Theme.Purple, new Rectangle(12, y, 78, 24), (s, e) => { tab = 0; UpdateTabs(); });
            Btn(tabSet, "Ajustes", "", Theme.Purple, new Rectangle(97, y, 78, 24), (s, e) => { tab = 1; UpdateTabs(); });
            Btn(tabRoute, "Rota", "", Theme.Purple, new Rectangle(182, y, 78, 24), (s, e) => { tab = 2; UpdateTabs(); });
            foreach (var tb in new[] { tabLive, tabSet, tabRoute }) tb.Font = Theme.F(8.25f, FontStyle.Bold);

            log.Bounds = new Rectangle(12, PanelTop, W - 24, PanelH);
            log.BorderStyle = BorderStyle.None;
            log.BackColor = Theme.Panel; log.ForeColor = Theme.Text;
            log.DrawMode = DrawMode.OwnerDrawVariable; log.Font = Theme.F(8.25f);
            log.MeasureItem += (s, e) =>
            {
                var it = (KeyValuePair<string, LogKind>)log.Items[e.Index];
                string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
                // largura fixa: com a aba Ajustes aberta a lista fica escondida e a largura dela pode vir errada
                var sz = e.Graphics.MeasureString(msg, log.Font, W - 24 - 63 - SystemInformation.VerticalScrollBarWidth);
                e.ItemHeight = Math.Min(120, Math.Max(17, (int)Math.Ceiling(sz.Height) + 2));
            };
            log.IntegralHeight = false;
            log.DrawItem += DrawLog;
            // 1.81: botão direito no Ao vivo copia tudo (para colar na conversa e eu ver o que aconteceu)
            log.MouseUp += (s0, e0) =>
            {
                if (e0.Button != MouseButtons.Right || log.Items.Count == 0) return;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Nvs Hunting v" + Program.Version + " — Ao vivo");
                foreach (var o in log.Items) sb.AppendLine(((KeyValuePair<string, LogKind>)o).Key);
                try { Clipboard.SetText(sb.ToString()); AddLog("Ao vivo copiado (" + log.Items.Count + " linhas) — é só colar (Ctrl+V) na conversa", LogKind.Good); }
                catch { AddLog("Não consegui copiar o Ao vivo agora — tente de novo", LogKind.Warn); }
            };
            Controls.Add(log);

            cfg.RadarOpen = false;   // 1.88: o radar sempre abre minimizado (F11 ou clique em "Radar" abre)
            settings.Bounds = log.Bounds; settings.BackColor = Theme.Panel; settings.AutoScroll = false; settings.Visible = false;
            BuildSettings();
            Controls.Add(settings);
            routePanel.Bounds = log.Bounds; routePanel.BackColor = Theme.Panel; routePanel.AutoScroll = false; routePanel.Visible = false;
            BuildRoute();
            Controls.Add(routePanel);
            hist.Bounds = log.Bounds; hist.BorderStyle = BorderStyle.None; hist.BackColor = Theme.Panel; hist.ForeColor = Theme.Text;
            hist.DrawMode = DrawMode.OwnerDrawFixed; hist.ItemHeight = 34; hist.Font = Theme.F(8.25f); hist.IntegralHeight = false; hist.Visible = false;
            hist.DrawItem += DrawHist;
            Controls.Add(hist);
            radar.Bot = bot; radar.Bounds = new Rectangle(12, PanelTop + PanelH + RadarHdrH, W - 24, RadarH); radar.Visible = false;
            Controls.Add(radar);
            UpdateTabs();
            // 1.78: barra de rolagem escura (Windows 10/11) em vez da branca
            foreach (var lb in new Control[] { log, hist })
            {
                var c0 = lb;
                c0.HandleCreated += (s0, e0) => { try { Native.SetWindowTheme(c0.Handle, "DarkMode_Explorer", null); } catch { } };
                if (c0.IsHandleCreated) try { Native.SetWindowTheme(c0.Handle, "DarkMode_Explorer", null); } catch { }
            }

            bot.OnAlarm += Alarm;
            Background("Atualização", CheckUpdate);
            tick.Tick += (s, e) => { if (bot.State != RunState.Running) bot.Avoid = Bounds; bot.PeekIdle(); Refresh2(); };
            tick.Start();
            anim.Tick += (s, e) => { try { KeepOverWow(); } catch { } Animate(); };
            anim.Start();
            avgXpH = AverageXpHour();
            AddLog("Abra o WoW, posicione o personagem e clique Iniciar (F9).", LogKind.Info);
            if (!cfg.HasPetSlot && string.IsNullOrEmpty(cfg.KeyPet)) AddLog("Marque o pet: no WoW, ponha o mouse em cima do ícone de invocar o pet e aperte F8.", LogKind.Warn);
        }

        void Btn(FlatButton b, string text, string glyph, Color accent, Rectangle r, EventHandler click)
        {
            b.Text = text; b.Glyph = glyph; b.Accent = accent; b.Bounds = r; b.Click += click; Controls.Add(b);
        }

        const int BaseH = 424, PanelTop = 236, PanelH = 170, RadarHdrH = 24, RadarH = 150;

        // Ajustes e Avisos sem barra de rolagem: a janela cresce até caber tudo (e volta ao tamanho normal no Ao vivo).
        static int ContentBottom(Control p)
        {
            int b = 0;
            foreach (Control c in p.Controls) if (c.Visible || !p.Visible) b = Math.Max(b, c.Bottom);
            return b + 8;
        }

        void UpdateTabs()
        {
            SetNoActivate(tab == 0);
            log.Visible = tab == 0 && !compact; settings.Visible = tab == 1 && !compact; routePanel.Visible = tab == 2 && !compact; hist.Visible = tab == 3 && !compact; radar.Visible = tab == 0 && cfg.RadarOpen && !compact;
            if (tab == 3) FillHist();
            var panel = tab == 1 ? settings : tab == 2 ? routePanel : null;
            int h = panel == null ? PanelH : Math.Max(PanelH, ContentBottom(panel));
            foreach (var pnl in new Control[] { settings, routePanel })
            {
                ((Panel)pnl).AutoScroll = false;
                pnl.Bounds = new Rectangle(12, PanelTop, W - 24, pnl == panel ? h : PanelH);
            }
            if (compact) return;
            int newH = BaseH + (h - PanelH) + (tab == 0 ? RadarHdrH + (cfg.RadarOpen ? RadarH : 0) : 0);
            if (ClientSize.Height != newH)
            {
                ClientSize = new Size(W, newH);
                var wa = Screen.FromControl(this).WorkingArea;
                if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
                Invalidate();
            }
            tabLive.Accent = tab == 0 ? Theme.Purple : Theme.Muted;
            tabSet.Accent = tab == 1 ? Theme.Purple : Theme.Muted;
            tabRoute.Accent = tab == 2 ? Theme.Purple : Theme.Muted;
            tabLive.Invalidate(); tabSet.Invalidate(); tabRoute.Invalidate();
        }

        // ---------------- histórico ----------------
        void FillHist()
        {
            var list = History.Load();
            var cur = bot.CurrentHunt();
            if (cur != null && cur.Secs >= 30) { list.RemoveAll(x => History.Same(x, cur)); list.Add(cur); }
            hist.BeginUpdate(); hist.Items.Clear();
            if (list.Count == 0) hist.Items.Add(new Hunt { Secs = -1 });
            else
            {
                var tot = new Hunt { Start = DateTime.MinValue, Secs = list.Sum(x => x.Secs), Kills = list.Sum(x => x.Kills), Xp = list.Sum(x => x.Xp),
                                     Copper = list.Sum(x => x.Copper), Items = list.Sum(x => x.Items), Deaths = list.Sum(x => x.Deaths), Levels = list.Sum(x => x.Levels) };
                hist.Items.Add(tot);
                foreach (var h in list.OrderByDescending(x => x.Start)) hist.Items.Add(h);
            }
            hist.EndUpdate();
        }

        void DrawHist(object sender, DrawItemEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(Theme.Panel)) g.FillRectangle(bg, e.Bounds);
            if (e.Index < 0) return;
            var h = (Hunt)hist.Items[e.Index];
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int x = e.Bounds.X + 6, y = e.Bounds.Y + 2;
            if (h.Secs < 0)
            {
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("Nenhuma caçada guardada ainda. Ela entra aqui a cada 2 min e ao parar.", hist.Font, b, new RectangleF(x, y, e.Bounds.Width - 12, 32));
                return;
            }
            bool total = h.Start == DateTime.MinValue;
            string top = total ? "TOTAL (" + (hist.Items.Count - 1) + " caçadas) · " + History.Dur(h.Secs)
                               : h.Start.ToString("dd/MM HH:mm") + " → " + (h.End == default(DateTime) ? h.Start.AddSeconds(h.Secs) : h.End).ToString(h.End.Date != h.Start.Date && h.End != default(DateTime) ? "dd/MM HH:mm" : "HH:mm") + " · " + History.Dur(h.Secs) + (h.Deaths > 0 ? " · morreu" : "") + (h.Levels > 0 ? " · +" + h.Levels + " nível" : "");
            string bottom = h.Kills + " mobs · " + h.XpHour.ToString("N0") + " EXP/h · " + History.Money(h.Copper) + " · " + h.Items + " itens";
            using (var f = Theme.F(8.25f, FontStyle.Bold)) using (var b = new SolidBrush(total ? Theme.Purple : Theme.Text)) g.DrawString(top, f, b, x, y);
            using (var b = new SolidBrush(Theme.Muted)) g.DrawString(bottom, hist.Font, b, x, y + 15);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, e.Bounds.X + 4, e.Bounds.Bottom - 1, e.Bounds.Right - 4, e.Bounds.Bottom - 1);
        }

        Label Lbl(string t, int x, int y, int w, Color c, float size = 8.25f)
        {
            var l = new Label { Text = t, Left = x, Top = y, Width = w, Height = 18, ForeColor = c, BackColor = Color.Transparent, Font = Theme.F(size) };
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

        // 1.90: caixa de atalho (clica, aperta a tecla — ALT+3 vale — e ela sai sozinha)
        TextBox KBox(string val, int x, int y, Action<string> set)
        {
            var t = new KeyBox { Left = x, Top = y, Font = Theme.F(8.5f, FontStyle.Bold), Text = val ?? "", MaxW = 58 };
            t.TextChanged += (s, e) => { set(t.Text.Trim()); cfg.Save(); };
            host.Controls.Add(t); return t;
        }

        void Check(string text, bool val, int x, int y, Action<bool> set, int width = 128)
        {
            var c = new DarkCheck { Text = text, Checked = val, Left = x, Top = y, Width = width };
            c.CheckedChanged += (s, e) => { set(c.Checked); cfg.Save(); };
            host.Controls.Add(c);
        }

        // 2.00: aba Rota (pedido de 07/12: "ajustes já está muito grande, tem que criar outra aba para waypoints")
        void BuildRoute()
        {
            host = routePanel;
            int y = 6;
            // 1.98: rota (waypoints) — F12 dentro do WoW marca o ponto onde o personagem está
            // 1.99: rotas com nome (ficam no config.ini; escolhe com ◀ ▶, salva com nome, exclui)
            Lbl("Rota", 6, y + 3, 40, Theme.Muted);
            var rsel = Lbl("", 46, y + 3, 140, Theme.Purple);
            rsel.Cursor = Cursors.Hand;
            var rDel = new FlatButton { Text = "Excluir", Accent = Theme.Red, Bounds = new Rectangle(188, y, 56, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            host.Controls.Add(rDel);
            y += 26;
            var rName = new TextBox { Left = 6, Top = y, Width = 140, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9f), Text = cfg.RouteName };
            host.Controls.Add(rName);
            var rSave = new FlatButton { Text = "Salvar com nome", Accent = Theme.Fel, Bounds = new Rectangle(150, y, 94, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            host.Controls.Add(rSave);
            Action showSel = () =>
            {
                string nm = string.IsNullOrEmpty(cfg.RouteName) ? "(sem nome)" : cfg.RouteName;
                if (nm.Length > 16) nm = nm.Substring(0, 15) + "…";
                rsel.Text = "◀ " + nm + " ▶";
                rName.Text = cfg.RouteName;
                ShowRoute();
            };
            showSel();
            rsel.MouseDown += (s2, e2) =>
            {
                var names = new List<string> { "" };
                names.AddRange(cfg.RouteList().Select(kv => kv.Key));
                int i = names.IndexOf(cfg.RouteName); if (i < 0) i = 0;
                i = (i + (e2.Button == MouseButtons.Right || e2.X < 20 ? names.Count - 1 : 1)) % names.Count;
                cfg.SelectRoute(names[i]); showSel();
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
                string nm = cfg.RouteName; cfg.DeleteRoute(nm); showSel();
                AddLog("Rota \"" + nm + "\" excluída", LogKind.Info);
            };
            y += 28;
            Check("Andar pela rota (pontos com F12)", cfg.RouteOn, 6, y, v => cfg.RouteOn = v, 240);
            y += 24;
            Check("Bate e volta (volta ao contrário)", cfg.RouteBackForth, 6, y, v => cfg.RouteBackForth = v, 240);
            y += 24;
            Check("Caçar mob que aparecer no caminho", cfg.RouteHuntOnWay, 6, y, v => cfg.RouteHuntOnWay = v, 240);
            y += 24;
            // 2.14: tempo máximo em cada ponto
            Lbl("Fico no ponto", 6, y + 3, 90, Theme.Muted);
            var rs = Lbl("", 98, y + 3, 150, Theme.Purple);
            rs.Cursor = Cursors.Hand;
            Action showRs = () => rs.Text = "◀ " + (cfg.RouteStayMin == 0 ? "sem limite" : "até " + cfg.RouteStayMin + " min") + " ▶";
            showRs();
            rs.MouseDown += (s2, e2) =>
            {
                int[] opts = { 1, 2, 3, 5, 10, 0 };
                int i = Array.IndexOf(opts, cfg.RouteStayMin); if (i < 0) i = 2;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.RouteStayMin = opts[i]; cfg.Save(); showRs();
            };
            y += 24;
            // 2.15: raio de chegada no ponto
            Lbl("Chegada", 6, y + 3, 90, Theme.Muted);
            var rr = Lbl("", 98, y + 3, 150, Theme.Purple);
            rr.Cursor = Cursors.Hand;
            Action showRr = () => rr.Text = "◀ a " + cfg.RouteReach.ToString("0.0") + " do ponto ▶";
            showRr();
            rr.MouseDown += (s2, e2) =>
            {
                double[] opts = { 0.3, 0.6, 1.0, 1.5, 2.0 };
                int i = Array.IndexOf(opts, cfg.RouteReach); if (i < 0) i = 1;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.RouteReach = opts[i]; cfg.Save(); showRr();
            };
            y += 24;
            lblRoute = Lbl("", 8, y + 4, 92, Theme.Muted, 7.5f);
            var rUndo = new FlatButton { Text = "Apagar último", Accent = Theme.Amber, Bounds = new Rectangle(102, y, 88, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            var rClear = new FlatButton { Text = "Limpar", Accent = Theme.Red, Bounds = new Rectangle(194, y, 52, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
            rUndo.Click += (s2, e2) =>
            {
                var l = Bot.ParseRoute(cfg.Route);
                if (l.Count == 0) return;
                l.RemoveAt(l.Count - 1);
                cfg.Route = Bot.RouteText(l);
                cfg.SyncNamedRoute(); ShowRoute(); AddLog("Rota: último ponto apagado (" + l.Count + " ponto(s))", LogKind.Info);
            };
            rClear.Click += (s2, e2) => { cfg.Route = ""; cfg.SyncNamedRoute(); ShowRoute(); AddLog("Rota: pontos apagados — marque de novo com F12 dentro do WoW", LogKind.Info); };
            host.Controls.Add(rUndo); host.Controls.Add(rClear);
            ShowRoute();
            y += 26;
            Lbl("F12 dentro do WoW marca onde você está como o próximo ponto. Ao Iniciar ele vai primeiro ao ponto mais perto e segue a ordem dali; em cada ponto caça o que estiver à vista e, sem mob, vai direto para o próximo.", 6, y, 240, Theme.Muted, 7.5f).Height = 56;
            y += 58;
            // 2.08: de onde vem a posição (farol do addon / minimapa / nada), ao vivo
            lblPos = Lbl("", 6, y, 240, Theme.Muted, 7.5f); lblPos.Height = 30;
            y += 32;
            // 2.02: lista dos pontos da rota (ver, subir/descer, apagar um)
            routeList = new Panel { Left = 0, Top = y, Width = W - 24, Height = 10, BackColor = Theme.Panel };
            host.Controls.Add(routeList);
            ShowRoute();
            host = settings;
        }

        void BuildSettings()
        {
            host = settings;
            int y = 6;
            Lbl("Ataques", 6, y + 3, 58, Theme.Muted);
            boxOpener = Box(cfg.KeyOpener, 66, y, 40, v => cfg.KeyOpener = v);
            Lbl("Loop", 124, y + 3, 40, Theme.Muted);
            boxLoop = KBox(cfg.KeyLoop, 166, y, v => cfg.KeyLoop = v);
            y += 26;
            Lbl("Interagir", 6, y + 3, 58, Theme.Muted);
            KBox(cfg.InteractKey, 66, y, v => cfg.InteractKey = v);
            Lbl("Último alvo", 124, y + 3, 76, Theme.Muted);
            KBox(cfg.LastTargetKey, 202, y, v => cfg.LastTargetKey = v);
            y += 30;
            var od = new DarkCheck { Text = "Só se defender (desmarcado = caça)", Checked = cfg.OnlyDefend, Left = 6, Top = y, Width = 240 };
            od.CheckedChanged += (s2, e2) => { cfg.OnlyDefend = od.Checked; cfg.Save(); };
            settings.Controls.Add(od);
            y += 24;
            var rb = new DarkCheck { Text = "Descansar antes de puxar", Checked = cfg.RestBeforePull, Left = 6, Top = y, Width = 240 };
            rb.CheckedChanged += (s2, e2) => { cfg.RestBeforePull = rb.Checked; cfg.Save(); };
            settings.Controls.Add(rb);
            y += 26;
            Lbl("Caça com vida", 6, y + 3, 90, Theme.Muted);
            var rh = Lbl("", 98, y + 3, 148, Theme.Purple);
            rh.Cursor = Cursors.Hand;
            Action showRh = () => rh.Text = "◀ " + cfg.RestHpPct + "% ▶";
            showRh();
            rh.MouseDown += (s2, e2) =>
            {
                int[] opts = { 50, 60, 70, 80, 90 };
                int i = Array.IndexOf(opts, cfg.RestHpPct); if (i < 0) i = 2;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.RestHpPct = opts[i]; cfg.Save(); showRh();
            };
            y += 24;
            Lbl("Raio do ponto", 6, y + 3, 90, Theme.Muted);
            var rr = Lbl("", 98, y + 3, 148, Theme.Purple);
            rr.Cursor = Cursors.Hand;
            Action showRr = () => rr.Text = "◀ " + cfg.MaxRoam.ToString("0.0") + " no mapa ▶";
            showRr();
            rr.MouseDown += (s2, e2) =>
            {
                double[] opts = { 0.8, 1.0, 1.5, 2.0, 3.0 };
                int i = Array.IndexOf(opts, cfg.MaxRoam); if (i < 0) i = 2;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.MaxRoam = opts[i]; cfg.Save(); showRr();
            };
            y += 24;
            Lbl("Tecla da mana", 6, y + 3, 90, Theme.Muted);
            KBox(cfg.RestKey, 98, y, v => cfg.RestKey = v.Trim());
            Lbl("(opcional: beber)", 126, y + 3, 120, Theme.Muted, 7.5f);
            y += 26;
            // 1.88: Classe e magias — a lista de magias vem do próprio WoW; cada uma com papel e tecla
            Lbl("Classe", 6, y + 4, 58, Theme.Muted);
            var cls = new FlatButton { Accent = Theme.Purple, Bounds = new Rectangle(66, y, 176, 24), Font = Theme.F(8.25f, FontStyle.Bold) };
            Action showCls = () => cls.Text = (string.IsNullOrEmpty(cfg.ClassSel) ? "Escolher classe" : SpellBook.NameOf(cfg.ClassSel)) + "  ·  magias ▸";
            showCls();
            cls.Click += (s2, e2) => OpenSpells(showCls);
            settings.Controls.Add(cls);
            y += 28;
            lblSpells = Lbl("", 8, y, 236, Theme.Muted, 7.5f); lblSpells.Height = 28;
            ShowSpellSummary();
            y += 30;
            Lbl("Pedra/poção", 6, y + 3, 76, Theme.Muted);
            KBox(cfg.KeyStone, 98, y, v => cfg.KeyStone = v.Trim());
            Lbl("vida < " + cfg.StoneHp + "% na luta", 126, y + 3, 120, Theme.Muted, 7.5f);
            y += 28;
            // 1.95: "Fim do mob" (Drenar Vida / Drenar Alma) com o mob abaixo de N% — pedido de 07/12: menos de 15%
            Lbl("Fim do mob", 6, y + 3, 90, Theme.Muted);
            var fm = Lbl("", 98, y + 3, 150, Theme.Purple);
            fm.Cursor = Cursors.Hand;
            Action showFm = () => fm.Text = "◀ mob < " + cfg.FinisherHp + "% ▶";
            showFm();
            fm.MouseDown += (s2, e2) =>
            {
                int[] opts = { 10, 15, 20, 25, 30 };
                int i = Array.IndexOf(opts, cfg.FinisherHp); if (i < 0) i = 1;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.FinisherHp = opts[i]; cfg.Save(); showFm();
            };
            y += 24;
            Lbl("Distância máx.", 6, y + 3, 90, Theme.Muted);
            var dist = Lbl("", 98, y + 3, 150, Theme.Purple);
            dist.Cursor = Cursors.Hand;
            Action showDist = () => dist.Text = new[] { "", "◀ Perto ▶", "◀ Média ▶", "◀ Longe ▶" }[cfg.HuntRange];
            showDist();
            dist.Click += (s2, e2) => { cfg.HuntRange = cfg.HuntRange % 3 + 1; cfg.Save(); showDist(); };
            y += 24;
            Lbl("Mobs (nível)", 6, y + 3, 90, Theme.Muted);
            var lv = Lbl("", 98, y + 3, 148, Theme.Purple);
            lv.Cursor = Cursors.Hand;
            Action showLv = () => lv.Text = new[] { "", "◀ Verde e amarelo ▶", "◀ Até laranja ▶", "◀ Todos ▶" }[cfg.MobLevels];
            showLv();
            lv.Click += (s2, e2) => { cfg.MobLevels = cfg.MobLevels % 3 + 1; cfg.Save(); showLv(); };
            y += 28;
            Check("Manter buff", cfg.AutoBuff, 6, y, v => cfg.AutoBuff = v);
            Check("Reviver pet", cfg.AutoPet, 124, y, v => cfg.AutoPet = v, 122);
            y += 24;
            Check("Pegar loot", cfg.AutoLoot, 6, y, v => cfg.AutoLoot = v);
            Check("Voltar ao ponto", cfg.ReturnHome, 124, y, v => cfg.ReturnHome = v, 122);
            y += 24;
            Check("F anda até o corpo (Mover por clique)", cfg.ClickMoveLoot, 6, y, v => cfg.ClickMoveLoot = v, 240);
            y += 24;
            // 1.94: abrir mariscos/bolsinhas fora de luta (o addon liga a tecla no WoW; vale depois de /reload)
            Check("Abrir itens da bolsa (mariscos…)", cfg.OpenBag, 6, y, v => { cfg.OpenBag = v; Beacon.SetOpenKey(v ? cfg.KeyOpenBag : ""); if (v) AddLog("Abrir itens da bolsa ligado — dê /reload no WoW para a tecla " + cfg.KeyOpenBag + " valer", LogKind.Info); }, 240);
            y += 24;
            Lbl("Tecla p/ abrir", 6, y + 3, 90, Theme.Muted);
            KBox(cfg.KeyOpenBag, 98, y, v => { cfg.KeyOpenBag = v.Trim(); if (cfg.OpenBag) Beacon.SetOpenKey(cfg.KeyOpenBag); });
            var ob = Lbl("", 170, y + 3, 80, Theme.Purple);
            ob.Cursor = Cursors.Hand;
            Action showOb = () => ob.Text = "◀ " + cfg.OpenBagEveryMin + " min ▶";
            showOb();
            ob.MouseDown += (s2, e2) =>
            {
                int[] opts = { 5, 10, 15, 20, 30, 60 };
                int i = Array.IndexOf(opts, cfg.OpenBagEveryMin); if (i < 0) i = 2;
                i = e2.Button == MouseButtons.Right || e2.X < 20 ? Math.Max(0, i - 1) : Math.Min(opts.Length - 1, i + 1);
                cfg.OpenBagEveryMin = opts[i]; cfg.Save(); showOb();
            };
            y += 26;
            Lbl("Tecla do buff", 6, y + 4, 80, Theme.Muted);
            boxBuff = KBox(cfg.BuffKey, 88, y, v => { cfg.BuffKey = v.Trim(); UpdateMarks(); });
            lblBuffMark = Lbl("", 116, y + 4, 130, Theme.Muted);
            y += 22;
            Lbl("Mouse no ícone do PET + F8", 6, y + 4, 168, Theme.Text);
            lblPetMark = Lbl("", 176, y + 4, 70, Theme.Muted);
            y += 24;
            var al = new DarkCheck { Text = "Alarme se morrer ou desconectar", Checked = cfg.AlarmSound, Left = 6, Top = y, Width = 240 };
            al.CheckedChanged += (s2, e2) => { cfg.AlarmSound = al.Checked; cfg.Save(); };
            settings.Controls.Add(al);
            y += 24;
            Lbl("O que ele já aprendeu jogando", 6, y + 3, 180, Theme.Text);
            var zr = new FlatButton { Text = "Zerar", Accent = Theme.Red, Bounds = new Rectangle(188, y, 54, 22), Font = Theme.F(8f, FontStyle.Bold) };
            settings.Controls.Add(zr);
            y += 24;
            lblLearn = Lbl("", 8, y, 234, Theme.Muted, 7.5f);
            lblLearn.Height = 44;
            zr.Click += (s2, e2) =>
            {
                if (bot.State != RunState.Stopped) { AddLog("Pare o bot antes de zerar o aprendizado", LogKind.Warn); return; }
                bot.ResetLearning(); lblLearn.Text = bot.LearnSummary; AddLog("Aprendizado zerado — ele recomeça a aprender na próxima caçada", LogKind.Good);
            };
            y += 48;
            var up = new FlatButton { Text = "Procurar atualização", Accent = Theme.Fel, Bounds = new Rectangle(6, y, 136, 22), Font = Theme.F(8f, FontStyle.Bold) };
            up.Click += (s2, e2) => Background("Atualização", CheckUpdate);
            settings.Controls.Add(up);
            Lbl("v" + Program.Version + " instalada", 148, y + 3, 96, Theme.Muted);
            UpdateMarks();
        }

        TextBox boxOpener, boxLoop, boxBuff; Label lblSpells, lblRoute; SpellsForm spellsForm;

        Panel routeList; int routeShownAt = -2; Label lblPos;

        void ShowRoute()
        {
            if (lblRoute == null) return;
            var pts = Bot.ParseRoute(cfg.Route);
            int n = pts.Count;
            lblRoute.Text = n == 0 ? "Sem pontos (F12)" : n + (n == 1 ? " ponto" : " pontos") + " (F12 +1)";
            if (routeList == null) return;
            int cur = bot.RoutePoint; routeShownAt = cur;
            routeList.SuspendLayout();
            foreach (Control c in routeList.Controls.Cast<Control>().ToList()) { routeList.Controls.Remove(c); c.Dispose(); }
            int y = 0;
            if (n == 0)
            {
                routeList.Controls.Add(new Label { Text = "Nenhum ponto ainda.", Left = 6, Top = 2, Width = 230, Height = 18, ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.F(8f) });
                y = 22;
            }
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool here = idx == cur;
                var num = new Label { Text = (idx + 1) + ".", Left = 6, Top = y + 3, Width = 24, Height = 18, ForeColor = here ? Theme.Fel : Theme.Purple, BackColor = Color.Transparent, Font = Theme.F(8.25f, FontStyle.Bold) };
                var pos = new Label { Text = pts[idx] + (here ? "  ◀ aqui" : ""), Left = 30, Top = y + 3, Width = 128, Height = 18, ForeColor = here ? Theme.Fel : Theme.Text, BackColor = Color.Transparent, Font = Theme.F(8.25f) };
                var up = new FlatButton { Text = "▲", Accent = Theme.Muted, Bounds = new Rectangle(160, y, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold), Enabled = idx > 0 };
                var dn = new FlatButton { Text = "▼", Accent = Theme.Muted, Bounds = new Rectangle(188, y, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold), Enabled = idx < n - 1 };
                var del = new FlatButton { Text = "✕", Accent = Theme.Red, Bounds = new Rectangle(216, y, 24, 22), Font = Theme.F(7.5f, FontStyle.Bold) };
                up.Click += (s2, e2) => MoveRoutePoint(idx, -1);
                dn.Click += (s2, e2) => MoveRoutePoint(idx, 1);
                del.Click += (s2, e2) =>
                {
                    var l = Bot.ParseRoute(cfg.Route); if (idx >= l.Count) return;
                    l.RemoveAt(idx); cfg.Route = Bot.RouteText(l); cfg.SyncNamedRoute(); ShowRoute();
                    AddLog("Rota: ponto " + (idx + 1) + " apagado (" + l.Count + " restantes)" + (bot.State != RunState.Stopped ? " — vale no próximo Iniciar" : ""), LogKind.Info);
                };
                routeList.Controls.Add(num); routeList.Controls.Add(pos); routeList.Controls.Add(up); routeList.Controls.Add(dn); routeList.Controls.Add(del);
                y += 26;
            }
            routeList.Height = y + 4;
            routeList.ResumeLayout();
            if (tab == 2) UpdateTabs();
        }

        void MoveRoutePoint(int idx, int d)
        {
            var l = Bot.ParseRoute(cfg.Route);
            int j = idx + d; if (idx < 0 || idx >= l.Count || j < 0 || j >= l.Count) return;
            var t = l[idx]; l[idx] = l[j]; l[j] = t;
            cfg.Route = Bot.RouteText(l); cfg.SyncNamedRoute(); ShowRoute();
        }

        void ShowSpellSummary()
        {
            if (lblSpells == null) return;
            if (string.IsNullOrEmpty(cfg.ClassSel)) { lblSpells.Text = "Escolha a classe para ver as magias (lidas do WoW) e pôr as teclas."; return; }
            var b = SpellBook.Binds(cfg, cfg.ClassSel).Where(kv => kv.Value.Value.Length > 0 && kv.Value.Key != SpellRole.None).ToList();
            lblSpells.Text = b.Count == 0 ? "Nenhuma magia com tecla ainda — o bot usa Ataques/Loop/Buff acima."
                : string.Join(" · ", b.Select(kv => kv.Value.Value + " " + kv.Key).ToArray());
        }

        void OpenSpells(Action refresh)
        {
            if (spellsForm != null && !spellsForm.IsDisposed) { spellsForm.Activate(); return; }
            spellsForm = new SpellsForm(cfg);
            spellsForm.IconsSaved = () => bot.IconsSaved;
            spellsForm.Changed += () =>
            {
                refresh(); ShowSpellSummary(); UpdateMarks();
                // os campos que o bot usa mudaram pela lista: mostra aqui (sem disparar de novo o salvar)
                if (boxOpener != null && boxOpener.Text != cfg.KeyOpener) boxOpener.Text = cfg.KeyOpener;
                if (boxLoop != null && boxLoop.Text != cfg.KeyLoop) boxLoop.Text = cfg.KeyLoop;
                if (boxBuff != null && boxBuff.Text != cfg.BuffKey) boxBuff.Text = cfg.BuffKey;
                if (bot.State != RunState.Stopped) AddLog("Magias mudaram — valem a partir do próximo Iniciar (Parar → Iniciar)", LogKind.Info);
            };
            spellsForm.Show();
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

        void CheckUpdate()
        {
            if (Updater.CheckAndUpdate(cfg.UpdateRepo, AddLog, () => bot.State == RunState.Stopped))
                BeginInvoke(new Action(Close));
        }


        void UpdateMarks()
        {
            bool byKey = !string.IsNullOrEmpty(cfg.BuffKey);
            lblBuffMark.Text = byKey ? "✔ aperta a tecla" : (cfg.HasBuffSlot ? "vazio: clica (F7 ✔)" : "vazio: clica (F7)");
            lblBuffMark.ForeColor = byKey || cfg.HasBuffSlot ? Theme.Fel : Theme.Muted;
            bool petKey = !string.IsNullOrEmpty(cfg.KeyPet);
            lblPetMark.Text = petKey ? "✔ tecla " + cfg.KeyPet : cfg.HasPetSlot ? "✔ marcado" : "✖ falta";
            lblPetMark.ForeColor = petKey || cfg.HasPetSlot ? Theme.Fel : Theme.Amber;
            if (lblLearn != null) { string ls = bot.LearnSummary; if (lblLearn.Text != ls) lblLearn.Text = ls; }
        }

        void AddLog(string m, LogKind k)
        {
            // uma linha só, sem quebras/espaços sobrando (o texto lido do jogo pode vir com quebras) — evita item vazio e alto
            m = System.Text.RegularExpressions.Regex.Replace(m ?? "", @"\s+", " ").Trim();
            if (m.Length == 0) return;
            if (m.Length > 220) m = m.Substring(0, 220) + "…";
            lock (pending) pending.Add(new KeyValuePair<string, LogKind>(DateTime.Now.ToString("HH:mm:ss") + "  " + m, k));
        }

        DateTime nextLearnShow = DateTime.MinValue;
        void Refresh2()
        {
            if (tab == 2 && routeList != null && bot.RoutePoint != routeShownAt) ShowRoute();   // 2.02: marca o ponto atual
            if (tab == 2 && lblPos != null)
            {
                string ps = bot.PosStatus;
                string t = "Posição agora: " + (ps.Length == 0 ? "— (deixe o WoW na frente)" : ps);
                if (lblPos.Text != t) { lblPos.Text = t; lblPos.ForeColor = ps.StartsWith("✔ Farol") ? Theme.Fel : ps.StartsWith("✔") ? Theme.Amber : ps.Length == 0 ? Theme.Muted : Theme.Red; }
            }
            if (lblLearn != null && DateTime.Now >= nextLearnShow)
            {
                nextLearnShow = DateTime.Now.AddSeconds(3);
                string ls = bot.LearnSummary; if (lblLearn.Text != ls) lblLearn.Text = ls;
            }
            List<KeyValuePair<string, LogKind>> items;
            lock (pending) { items = new List<KeyValuePair<string, LogKind>>(pending); pending.Clear(); }
            if (items.Count > 0)
            {
                log.BeginUpdate();
                foreach (var it in items) log.Items.Add(it);
                lastLogAdded = DateTime.Now;
                while (log.Items.Count > 300) log.Items.RemoveAt(0);
                log.EndUpdate();
                // rola até a última linha ficar INTEIRA à vista (as linhas têm alturas diferentes)
                int top = log.Items.Count - 1, used = 0;
                while (top >= 0 && used + log.GetItemHeight(top) <= log.ClientSize.Height) { used += log.GetItemHeight(top); top--; }
                log.TopIndex = Math.Max(0, Math.Min(log.Items.Count - 1, top + 1));
                log.Invalidate();
            }
            bot.Avoid = WindowState == FormWindowState.Minimized ? Rectangle.Empty : Bounds;
            var st = bot.State;
            btnStart.Enabled = st != RunState.Running;
            btnStart.Text = st == RunState.Paused ? "Continuar" : "Iniciar";
            btnPause.Enabled = st != RunState.Stopped;
            btnPause.Text = st == RunState.Paused ? "Continuar" : "Pausar";
            btnPause.Glyph = st == RunState.Paused ? "" : "";
            btnStop.Enabled = st != RunState.Stopped;
            btnStart.Invalidate(); btnPause.Invalidate();
            if (lblPetMark != null) UpdateMarks();
            if (compact) Invalidate();
            else { Invalidate(new Rectangle(0, 0, W, 208)); if (!radarHdr.IsEmpty) Invalidate(radarHdr); }
        }

        void DrawLog(object sender, DrawItemEventArgs e)
        {
            e.Graphics.FillRectangle(new SolidBrush(Theme.Panel), e.Bounds);
            if (e.Index < 0) return;
            double age = (DateTime.Now - lastLogAdded).TotalSeconds;
            if (e.Index == log.Items.Count - 1 && age < 1.2)
                using (var hb = new SolidBrush(Color.FromArgb((int)(70 * (1 - age / 1.2)), Theme.Purple))) e.Graphics.FillRectangle(hb, e.Bounds);
            var it = (KeyValuePair<string, LogKind>)log.Items[e.Index];
            Color c = it.Value == LogKind.Good ? Theme.Fel : it.Value == LogKind.Warn ? Theme.Amber : it.Value == LogKind.Error ? Theme.Red
                    : it.Value == LogKind.Action ? Theme.Blue : Theme.Text;
            string time = it.Key.Length > 8 ? it.Key.Substring(0, 8) : "";
            string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var mb = new SolidBrush(Theme.Muted)) e.Graphics.DrawString(time, log.Font, mb, e.Bounds.X + 4, e.Bounds.Y + 1);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ib = new SolidBrush(c))
            {
                float dy = e.Bounds.Y + e.Bounds.Height / 2f, dx0 = e.Bounds.X + 54;
                e.Graphics.FillPolygon(ib, new[] { new PointF(dx0, dy - 3f), new PointF(dx0 + 3f, dy), new PointF(dx0, dy + 3f), new PointF(dx0 - 3f, dy) });
            }
            using (var b = new SolidBrush(c))
            {
                var r = new RectangleF(e.Bounds.X + 61, e.Bounds.Y + 1, W - 24 - 63 - SystemInformation.VerticalScrollBarWidth, e.Bounds.Height);
                e.Graphics.DrawString(msg, log.Font, b, r);
            }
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
                int round = 2;   // DWMWCP_ROUND
                dwmRound = Native.DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0;
                int border = Theme.Line.R | (Theme.Line.G << 8) | (Theme.Line.B << 16);   // borda fina do Windows na cor da nossa linha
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
            if (compact || dwmRound) Region = null;
            else using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), WinRadius)) Region = new Region(p);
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
            catch { layered = false; }
        }

        // desenha a régua num bitmap com transparência e entrega pronto ao Windows (sem WM_PAINT)
        Bitmap layerBmp;
        void RenderLayered()
        {
            if (!layered || Width <= 0 || Height <= 0) return;
            if (layerBmp == null || layerBmp.Width != Width || layerBmp.Height != Height)
            {
                if (layerBmp != null) layerBmp.Dispose();
                layerBmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }
            using (var g = Graphics.FromImage(layerBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                PaintCompact(g, true);
            }
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hbmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
            try
            {
                hbmp = layerBmp.GetHbitmap(Color.FromArgb(0));
                oldBmp = Native.SelectObject(mem, hbmp);
                var size = new Native.SIZE { cx = Width, cy = Height };
                var src = new Native.POINT();
                var dst = new Native.POINT { X = Left, Y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);   // ULW_ALPHA
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screen);
                if (hbmp != IntPtr.Zero) { Native.SelectObject(mem, oldBmp); Native.DeleteObject(hbmp); }
                Native.DeleteDC(mem);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (compact) { PaintCompact(g); return; }
            if (!dwmRound) using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), WinRadius - 0.5f)) using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
            // header
            using (var hb = new LinearGradientBrush(new Rectangle(0, 0, W, HeaderH), Color.FromArgb(44, 32, 74), Theme.Bg, 0f)) g.FillRectangle(hb, 1, 1, W - 2, HeaderH);
            DrawLogo(g, 11, 6, 20);
            using (var f = Theme.F(11f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text)) g.DrawString("Nvs", f, b, 36, 6);
            using (var f = Theme.F(11f)) using (var b = new SolidBrush(Theme.Fel)) g.DrawString("Hunting", f, b, 68, 6);
            using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString("v" + Program.Version, f, b, 133, 11);
            compactRect = new Rectangle(W - 114, 4, 26, 24);
            pinRect = new Rectangle(W - 86, 4, 26, 24); minRect = new Rectangle(W - 58, 4, 26, 24); closeRect = new Rectangle(W - 30, 4, 26, 24);
            using (var f = Theme.Icons(10f))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using (var b = new SolidBrush(cfg.TopMost ? Theme.Fel : Theme.Muted)) g.DrawString(cfg.TopMost ? "" : "", f, b, pinRect, sf);
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("\uE73F", f, b, compactRect, sf);   // modo compacto (faixa em cima)
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("", f, b, minRect, sf);
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("", f, b, closeRect, sf);
            }

            // status: bolinha pulsando + o que está fazendo; 2ª linha: vida do alvo e ✓ do 3 e do 2 em cima dele
            var st = bot.State;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            string stText = st == RunState.Running ? "Caçando" : st == RunState.Paused ? "Pausado" : "Parado";
            var pill = new RectangleF(12, 36, W - 24, 34);
            using (var p = Theme.Round(pill, 10)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
            if (st == RunState.Running)
            {
                float ph = (Anim.Now % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, 24.5f - 4.5f - 6 * ph, 45.5f - 4.5f - 6 * ph, 9 + 12 * ph, 9 + 12 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, 20, 41, 9, 9);
            using (var f = Theme.F(8.5f, FontStyle.Bold)) using (var b = new SolidBrush(sc)) g.DrawString(stText, f, b, 33, 37);
            using (var f = Theme.F(8f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(st == RunState.Stopped ? "pronto para iniciar" : bot.Step, f, b, new RectangleF(92, 38, W - 108, 15), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            {
                var sn = bot.Snap;
                using (var f = Theme.F(7f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString("Alvo", f, b, 20, 53);
                var tb = new RectangleF(48, 57, 124, 5);
                using (var p = Theme.Round(tb, 2.5f)) using (var b = new SolidBrush(Color.FromArgb(52, 30, 38))) g.FillPath(b, p);
                if (sn.TargetHp > 0)
                    using (var p = Theme.Round(new RectangleF(tb.X, tb.Y, Math.Max(5, tb.Width * (float)Anim.Ease("tgt", sn.TargetHp)), tb.Height), 2.5f)) using (var b = new SolidBrush(Theme.Red)) g.FillPath(b, p);
                int dx = 182;
                var keys = bot.DebuffKeys; var on = bot.DebuffsOn;
                using (var f = Theme.F(7.5f, FontStyle.Bold))
                    foreach (var k in keys)
                    {
                        bool ok = sn.TargetHp > 0 && Array.IndexOf(on, k) >= 0;
                        using (var b = new SolidBrush(sn.TargetHp <= 0 ? Theme.Muted : ok ? Theme.Amber : Theme.Red))
                            g.DrawString(k + (sn.TargetHp <= 0 ? " ·" : ok ? " ✓" : " ✗"), f, b, dx, 51);
                        dx += 32;
                    }
            }

            // 4 cartões numa linha só (1.64)
            var el = bot.Elapsed;
            double hours = el.TotalHours;
            bool live = st != RunState.Stopped && bot.HuntStart != default(DateTime);
            const int cy0 = 74, ch = 42, cw = 59;
            Card(g, new Rectangle(12, cy0, cw, ch), live ? "DESDE " + bot.HuntStart.ToString("HH:mm") : "TEMPO", string.Format("{0}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds), Theme.Text);
            Card(g, new Rectangle(75, cy0, cw, ch), "MOBS", bot.Kills.ToString(), Theme.Purple);
            Spark(g, new RectangleF(75 + 32, cy0 + 20, 22, 14), bot.KillTimes);
            Card(g, new Rectangle(138, cy0, cw, ch), "EXP", ((long)Math.Round(Anim.Ease("xp", bot.Xp, 5))).ToString("N0"), Theme.Fel);   // o número conta até o valor novo
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            string xph = hours > 0.005 ? (bot.Xp / hours).ToString("N0") : "—";
            string cmp = "";
            if (hours > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / hours / avgXpH - 1) * 100); cmp = " " + (pct >= 0 ? "▲" : "▼") + Math.Abs(pct) + "%"; }
            Card(g, new Rectangle(201, cy0, cw, ch), "EXP/H" + cmp, xph, Theme.Fel);
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.F(8.5f + (k < 0.15f ? (0.15f - k) * 16 : 0), FontStyle.Bold))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - k * k)), 213, 140, 255)))
                    g.DrawString("+" + bot.LastXpGain, f, b, 160, cy0 + 2 - 8 * k);
            }

            // nível (barra roxa de EXP do WoW, com brilho correndo) + ouro / itens na mesma faixa
            {
                var lr = new RectangleF(12, 120, W - 24, 30);
                using (var p = Theme.Round(lr, 8)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                double lv = Anim.Ease("lv", bot.LevelFill, 4);
                var bar = new RectangleF(20, 140, W - 40, 5);
                using (var p = Theme.Round(bar, 2.5f)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
                if (lv >= 0)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(5, (float)(bar.Width * lv)), bar.Height);
                    using (var p = Theme.Round(fill, 2.5f)) using (var b = new SolidBrush(Theme.Purple)) g.FillPath(b, p);
                    if (st == RunState.Running)
                    {
                        float sx = fill.X + ((Anim.Now % 2400) / 2400f) * (fill.Width + 40) - 40;
                        var sr = new RectangleF(Math.Max(fill.X, sx), fill.Y, Math.Min(40, fill.Right - Math.Max(fill.X, sx)), fill.Height);
                        if (sr.Width > 1)
                            using (var lb = new LinearGradientBrush(new RectangleF(sx, fill.Y, 40, fill.Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                            {
                                lb.InterpolationColors = new ColorBlend { Positions = new[] { 0f, 0.5f, 1f }, Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) } };
                                g.FillRectangle(lb, sr);
                            }
                    }
                }
                string eta = double.IsNaN(bot.LevelEtaHours) ? (st == RunState.Stopped ? "—" : "calculando…")
                    : bot.LevelEtaHours >= 99 ? "muito" : "~" + (int)bot.LevelEtaHours + "h" + ((int)((bot.LevelEtaHours % 1) * 60)).ToString("00");
                string lt = lv >= 0 ? "Nível " + (int)(lv * 100) + "% · sobe " + eta : "Nível: barra não lida";
                using (var f = Theme.F(7.25f)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(lt, f, b, 18, 123);
                string gt = bot.BagFull ? "BOLSA CHEIA" : History.Money(bot.Copper) + " · " + bot.Items + " it." + (bot.LootMissed > 0 ? " · " + bot.LootMissed + " s/loot" : "");
                using (var f = Theme.F(7.25f, bot.BagFull ? FontStyle.Bold : FontStyle.Regular)) using (var b = new SolidBrush(bot.BagFull ? Theme.Red : Theme.Amber))
                {
                    var sz = g.MeasureString(gt, f);
                    g.DrawString(gt, f, b, W - 18 - sz.Width, 123);
                }
            }

            // sensores
            var s = bot.Snap;
            int x = 12; int y = 184;
            x = Chip(g, x, y, "Buff", s.Buff == 1 ? Theme.Fel : s.Buff == 0 ? Theme.Red : Theme.Muted);
            x = Chip(g, x, y, s.PetHp >= 0 ? "Pet " + (int)(s.PetHp * 100) + "%" : "Pet", s.PetHp > 0 ? Theme.Fel : s.PetHp == -1 ? Theme.Red : Theme.Muted);
            x = Chip(g, x, y, s.Mana >= 0 ? "Mana " + (int)(s.Mana * 100) + "%" : "Mana", s.Mana >= 0.4 ? Theme.Blue : s.Mana >= 0 ? Theme.Amber : Theme.Muted);
            x = Chip(g, x, y, s.TargetHp > 0 ? "Alvo " + (int)(s.TargetHp * 100) + "%" : (s.Combat ? "Combate" : "Alvo"), s.Combat ? Theme.Red : s.TargetHp > 0 ? Theme.Amber : Theme.Muted);

            // faixa do radar embaixo do Ao vivo (1.63): clique abre/minimiza
            if (tab == 0)
            {
                radarHdr = new Rectangle(12, PanelTop + PanelH + 4, W - 24, RadarHdrH - 4);
                using (var p = Theme.Round(radarHdr, 6)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                var rd = bot.Radar; int n = rd == null ? 0 : rd.Length;
                using (var f = Theme.F(8.25f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text))
                    g.DrawString((cfg.RadarOpen ? "▾  " : "▸  ") + "Radar", f, b, radarHdr.X + 8, radarHdr.Y + 3);
                using (var f = Theme.F(7.75f)) using (var b = new SolidBrush(Theme.Muted))
                {
                    string right = (n > 0 ? n + " mob(s) à vista · " : "") + (cfg.RadarOpen ? "minimizar" : "mostrar");
                    var sz = g.MeasureString(right, f);
                    g.DrawString(right, f, b, radarHdr.Right - 8 - sz.Width, radarHdr.Y + 4);
                }
            }
            else radarHdr = Rectangle.Empty;
            using (var f = Theme.F(7f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString("F6 print · F7/F8 buff/pet · F9/F10 · F11 radar · F12 ponto", f, b, new RectangleF(0, Height - 16, W, 14), new StringFormat { Alignment = StringAlignment.Center });
        }

        static void DrawLogo(Graphics g, int x, int y, int s)
        {
            using (var pen = new Pen(Theme.Fel, 2f))
            {
                g.DrawEllipse(pen, x + 3, y + 3, s - 6, s - 6);
                g.DrawLine(pen, x + s / 2f, y, x + s / 2f, y + 5); g.DrawLine(pen, x + s / 2f, y + s - 5, x + s / 2f, y + s);
                g.DrawLine(pen, x, y + s / 2f, x + 5, y + s / 2f); g.DrawLine(pen, x + s - 5, y + s / 2f, x + s, y + s / 2f);
            }
            using (var b = new SolidBrush(Theme.Purple)) g.FillEllipse(b, x + s / 2f - 3, y + s / 2f - 3, 6, 6);
        }

        static void Card(Graphics g, Rectangle r, string label, string value, Color c)
        {
            using (var p = Theme.Round(r, 8)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y + 10, 2, r.Height - 20);
            var nw = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.None };
            using (var f = Theme.F(6.25f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(label, f, b, new RectangleF(r.X + 5, r.Y + 4, r.Width + 4, 12), nw);
            using (var f = Theme.F(value.Length > 7 ? 9f : 10.5f, FontStyle.Bold)) using (var b = new SolidBrush(c)) g.DrawString(value, f, b, r.X + 4, r.Y + (value.Length > 7 ? 19 : 17));
        }

        int Chip(Graphics g, int x, int y, string text, Color c)
        {
            using (var f = Theme.F(7.25f))
            {
                int w = (int)g.MeasureString(text, f).Width + 16;
                var r = new RectangleF(x, y, w, 20);
                using (var p = Theme.Round(r, 10)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x + 6, y + 7, 6, 6);
                using (var b = new SolidBrush(Theme.Text)) g.DrawString(text, f, b, x + 12, y + 3);
                return x + w + 3;
            }
        }

        // Mini gráfico de mobs por 5 min (últimos 40 min).
        static void Spark(Graphics g, RectangleF r, DateTime[] kills)
        {
            if (kills.Length < 2) return;
            var now = DateTime.Now; var n = new int[8];
            foreach (var k in kills) { int i = 7 - (int)((now - k).TotalMinutes / 5); if (i >= 0 && i < 8) n[i]++; }
            int mx = Math.Max(1, n.Max());
            var pts = new PointF[8];
            for (int i = 0; i < 8; i++) pts[i] = new PointF(r.X + r.Width * i / 7f, r.Bottom - r.Height * n[i] / (float)mx);
            using (var pen = new Pen(Color.FromArgb(180, Theme.Purple), 1.6f)) g.DrawLines(pen, pts);
            using (var b = new SolidBrush(Theme.Purple)) g.FillEllipse(b, pts[7].X - 2.5f, pts[7].Y - 2.5f, 5, 5);
        }

        // Faixa em cima do jogo (1.65): uma linha só, como uma régua, tudo lado a lado entre os objetivos e os buffs.
        // Status · mobs · EXP/h · EXP · tempo · nível · pet · mana · alvo + teclas · Ao vivo (letreiro) · mini radar · pausar · abrir.
        string tickText = ""; LogKind tickKind; int tickSince;

        void PaintCompact(Graphics g, bool transparent = false)
        {
            if (!transparent) g.Clear(Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Height / 2f - 0.5f;
            using (var p = Theme.Round(r, rad)) using (var b = new SolidBrush(Color.FromArgb(22, 20, 32))) g.FillPath(b, p);
            using (var p = Theme.Round(r, rad)) using (var pen = new Pen(Color.FromArgb(70, 62, 110))) g.DrawPath(pen, p);
            var st = bot.State; var sn = bot.Snap;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            float cy = Height / 2f;
            if (st == RunState.Running)
            {
                float ph = (Anim.Now % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, 16 - 6 * ph, cy - 4.5f - 6 * ph, 9 + 12 * ph, 9 + 12 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, 16, cy - 4.5f, 9, 9);
            var el = bot.Elapsed; double h = el.TotalHours;
            float x = 31;
            var fB = Theme.F(8f, FontStyle.Bold); var fR = Theme.F(7.5f);
            Action<string, Color, bool> txt = (t, c, bold) =>
            {
                var f = bold ? fB : fR;
                using (var b = new SolidBrush(c)) g.DrawString(t, f, b, x, cy - (bold ? 7 : 6.5f), StringFormat.GenericTypographic);
                x += g.MeasureString(t, f, 400, StringFormat.GenericTypographic).Width + 2.5f;   // largura exata do texto + 3 px
            };
            Action sep = () =>
            {
                x += 2;
                using (var pen = new Pen(Color.FromArgb(60, 54, 90))) g.DrawLine(pen, x, cy - 9, x, cy + 9);
                x += 6;
            };
            Action<float, double, Color> mini = (w, v, c) =>
            {
                var bar = new RectangleF(x, cy - 2.5f, w, 5);
                using (var p = Theme.Round(bar, 2.5f)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
                if (v > 0) using (var p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(5, (float)(w * Math.Min(1, v))), 5), 2.5f)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
                x += w + 4;
            };
            Func<double, Color> lifeColor = v => v >= 0.5 ? Theme.Fel : v >= 0.25 ? Theme.Amber : Theme.Red;
            txt(st == RunState.Running ? "Caçando" : st == RunState.Paused ? "Pausado" : "Parado", sc, true);
            sep();
            txt(bot.Kills.ToString(), Theme.Purple, true); txt("mobs", Theme.Muted, false);
            sep();
            string cmp = "";
            if (h > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / h / avgXpH - 1) * 100); cmp = (pct >= 0 ? "▲" : "▼") + Math.Abs(pct) + "%"; }
            txt(h > 0.005 ? (bot.Xp / h).ToString("N0") : "—", Theme.Fel, true); txt("EXP/h", Theme.Muted, false);
            if (cmp.Length > 0) txt(cmp, cmp[0] == '▲' ? Theme.Fel : Theme.Red, false);
            sep();
            float expX = x;
            txt(((long)Math.Round(Anim.Ease("cxp", bot.Xp, 5))).ToString("N0"), Theme.Text, true); txt("EXP", Theme.Muted, false); sep();
            txt(string.Format("{0}:{1:00}", (int)h, el.Minutes), Theme.Text, true);
            sep();
            double lv = bot.LevelFill;
            txt("Nv", Theme.Muted, false); mini(30, Anim.Ease("clv", lv, 4), Theme.Purple); txt(lv >= 0 ? (int)(lv * 100) + "%" : "—", lv >= 0 ? Theme.Purple : Theme.Muted, true);
            if (lv >= 0 && !double.IsNaN(bot.LevelEtaHours) && bot.LevelEtaHours < 99)
                txt("~" + (int)bot.LevelEtaHours + "h" + ((int)((bot.LevelEtaHours % 1) * 60)).ToString("00"), Theme.Muted, false);
            sep();
            // vida/mana/pet: número sempre visível (lido na hora, parado ou rodando) com um tracinho de barra embaixo
            Action<string, double, Color> vital = (label, v, c) =>
            {
                txt(label, Theme.Muted, false);
                float x0 = x;
                txt(v >= 0 ? (int)Math.Round(v * 100) + "%" : "—", v >= 0 ? c : Theme.Muted, true);
                // 1.88: sem leitura = só o "—" (antes o tracinho vazio embaixo do "—" parecia um "=" quebrado)
                if (v >= 0)
                {
                    var ub = new RectangleF(x0, cy + 8, x - x0 - 3, 2);
                    using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, ub);
                    double ev = Anim.Ease("v" + label, v, 7);
                    if (ev > 0) using (var b = new SolidBrush(c)) g.FillRectangle(b, ub.X, ub.Y, ub.Width * (float)Math.Min(1, ev), ub.Height);
                }
                x += 3;
            };
            vital("Vida", sn.Hp, lifeColor(sn.Hp));
            vital("Mana", sn.Mana, Theme.Blue);
            vital("Pet", sn.PetHp, lifeColor(sn.PetHp));
            if (sn.Shards >= 0) { txt("Almas", Theme.Muted, false); txt(sn.Shards + "", sn.Shards == 0 ? Theme.Red : Theme.Purple, true); x += 3; }
            txt("Buff", Theme.Muted, false); txt(sn.Buff == 1 ? "✓" : sn.Buff == 0 ? "✗" : "—", sn.Buff == 1 ? Theme.Fel : sn.Buff == 0 ? Theme.Red : Theme.Muted, true);
            sep();
            vital("Alvo", sn.TargetHp, Theme.Red);
            foreach (var k in bot.DebuffKeys)
            {
                bool ok = sn.TargetHp > 0 && Array.IndexOf(bot.DebuffsOn, k) >= 0;
                txt(k + (sn.TargetHp <= 0 ? "·" : ok ? "✓" : "✗"), sn.TargetHp <= 0 ? Theme.Muted : ok ? Theme.Amber : Theme.Red, true);
            }
            sep();
            if (bot.BagFull) txt("BOLSA CHEIA", Theme.Red, true);
            else { txt(History.Money(bot.Copper), Theme.Amber, true); txt(bot.Items + " it.", Theme.Muted, false); }
            if (bot.Deaths > 0) txt(bot.Deaths + "✝", Theme.Red, true);
            sep();
            if (sn.HomeDist >= 0) { txt("⌂", Theme.Fel, true); txt(sn.HomeDist.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), sn.HomeDist <= 0.4 ? Theme.Fel : Theme.Amber, false); sep(); }
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)   // "+139" pulando em cima do número de EXP
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - k * k)), 213, 140, 255)))
                    g.DrawString("+" + bot.LastXpGain, f, b, expX + 4, 0 - 2 * k);
            }

            // botões e mini radar na ponta direita
            cOpenRect = new Rectangle(Width - 36, (Height - 28) / 2, 28, 28);
            cPauseRect = new Rectangle(Width - 68, (Height - 28) / 2, 28, 28);
            float rd = Height - 8;
            var rc = new RectangleF(cPauseRect.X - 8 - rd, 4, rd, rd);
            RadarView.Draw(g, bot, rc, true);

            // Ao vivo (1.66): as 2 últimas linhas, paradas, uma em cima da outra; a nova entra embaixo subindo e a de cima fica apagadinha.
            // Na ponta direita, 3 pontinhos ondulando = aguardando a próxima linha.
            int nItems = log.Items.Count;
            if (nItems > 0)
            {
                var it = (KeyValuePair<string, LogKind>)log.Items[nItems - 1];
                string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
                if (msg != tickText) { tickText = msg; tickKind = it.Value; tickSince = Anim.Now; }
            }
            var area = new RectangleF(x, 3, rc.X - 8 - x, Height - 6);
            if (area.Width > 40)
            {
                var old = g.Clip; g.SetClip(area);
                int age = Anim.Now - tickSince;
                float slide = age < 350 ? (1 - age / 350f) * 13 : 0;
                float dotsW = 18, lineW = area.Width - 12 - dotsW;
                var trim = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                // descansando: a linha de cima vira o descanso AO VIVO (vida/mana subindo e quanto falta) em vez de uma linha velha
                string step = bot.State == RunState.Running ? bot.Step ?? "" : "";
                bool restLine = step.StartsWith("Descansando") || step.StartsWith("Aguardando o WoW");   // estado AO VIVO (não uma linha velha)
                if (restLine)
                    using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Amber))
                    {
                        float ly = cy - 13;
                        float ph = (Anim.Now % 1400) / 1400f;   // reloginho girando
                        using (var pen = new Pen(Theme.Amber, 1.3f)) { g.DrawEllipse(pen, area.X, ly + 3, 7, 7); g.DrawLine(pen, area.X + 3.5f, ly + 6.5f, area.X + 3.5f + 2.6f * (float)Math.Cos(ph * 6.283 - 1.57), ly + 6.5f + 2.6f * (float)Math.Sin(ph * 6.283 - 1.57)); }
                        g.DrawString(step, f, b, new RectangleF(area.X + 11, ly, lineW - 2, 14), trim);
                    }
                using (var f = Theme.F(7.5f))
                    for (int i = 0; i < (restLine ? 1 : 2) && i < nItems; i++)
                    {
                        var it = (KeyValuePair<string, LogKind>)log.Items[nItems - 1 - i];
                        string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
                        Color c = it.Value == LogKind.Good ? Theme.Fel : it.Value == LogKind.Warn ? Theme.Amber : it.Value == LogKind.Error ? Theme.Red
                                : it.Value == LogKind.Action ? Theme.Blue : Theme.Text;
                        int alpha = i == 0 ? (age < 350 ? (int)(255 * age / 350f) : 255) : 120;
                        float ly = (i == 0 ? cy + 1 : cy - 13) + slide;
                        using (var b = new SolidBrush(Color.FromArgb(alpha, c)))
                        {
                            float dy = ly + 6;
                            g.FillPolygon(b, new[] { new PointF(area.X + 3, dy - 2.5f), new PointF(area.X + 5.5f, dy), new PointF(area.X + 3, dy + 2.5f), new PointF(area.X + 0.5f, dy) });
                            g.DrawString(msg, f, b, new RectangleF(area.X + 9, ly, lineW, 14), trim);
                        }
                    }
                // aguardando: 3 pontinhos em onda (mais fortes logo depois de uma linha nova, depois ficam calmos)
                int t = Anim.Now;
                for (int i = 0; i < 3; i++)
                {
                    double ph = ((t + i * 180) % 1200) / 1200.0, e = (1 - Math.Cos(ph * 2 * Math.PI)) / 2;
                    float dx = area.Right - dotsW + i * 6, dyy = cy + 7 - (float)(e * 3);
                    using (var b = new SolidBrush(Color.FromArgb((int)(70 + 150 * e), Theme.Purple))) g.FillEllipse(b, dx, dyy - 1.5f, 3.5f, 3.5f);
                }
                g.Clip = old;
            }
            fB.Dispose(); fR.Dispose();

            using (var b = new SolidBrush(Color.FromArgb(46, Theme.Amber))) g.FillEllipse(b, cPauseRect);
            using (var b = new SolidBrush(Color.FromArgb(46, Theme.Purple))) g.FillEllipse(b, cOpenRect);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = Theme.Icons(9f))
            {
                using (var b = new SolidBrush(Theme.Amber)) g.DrawString(st == RunState.Running ? "" : "", f, b, cPauseRect, sf);   // pausar / continuar
                using (var b = new SolidBrush(Theme.Text)) g.DrawString("", f, b, cOpenRect, sf);                                       // abrir o painel
            }
        }

        void SetCompact(bool on)
        {
            if (on == compact) return;
            compact = on;
            if (on)
            {
                normalBounds = Bounds;
                foreach (Control c in Controls) c.Visible = false;
                // régua em cima, centralizada, terminando antes dos buffs (Ref.CompactX1 < Ref.BuffX0), nunca por cima deles
                var sb = Screen.PrimaryScreen.Bounds;
                double k = sb.Width / 1920.0;
                // centralizada na tela; a metade da largura vai do centro até antes dos buffs (Ref.CompactX1) → 430..1490 na tela 1920
                int mid = sb.Left + sb.Width / 2, half = Math.Max(210, sb.Left + (int)(Ref.CompactX1 * k) - mid);
                Bounds = new Rectangle(mid - half, sb.Top + (int)(Ref.CompactY0 * k), 2 * half, (int)Math.Round(Ref.CompactH * k));
            }
            else
            {
                Bounds = normalBounds;
                foreach (Control c in new Control[] { btnStart, btnPause, btnStop, tabLive, tabSet, tabRoute }) c.Visible = true;
                UpdateTabs();
            }
            SetLayered(on);
            // 1.88: na régua o Windows 11 desenhava o PRÓPRIO canto arredondado + borda em volta do retângulo da janela,
            // por fora da nossa pílula (o "canto duplo" do print). Na régua: sem canto e sem borda do Windows.
            try
            {
                int corner = on ? 1 : 2;                                    // DWMWCP_DONOTROUND / DWMWCP_ROUND
                int border = on ? unchecked((int)0xFFFFFFFE) : (Theme.Line.R | (Theme.Line.G << 8) | (Theme.Line.B << 16));   // DWMWA_COLOR_NONE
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
        void KeepOverWow()
        {
            if (!IsHandleCreated) return;
            bool want;
            var fg = Native.GetForegroundWindow();
            if (fg == Handle || fg == IntPtr.Zero) return;
            want = cfg.TopMost && Wow.ForegroundWow() != IntPtr.Zero;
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

        // Animações: só redesenha o que se mexe (bolinha, "+EXP", brilho da barra, radar, linha nova do Ao vivo).
        void Animate()
        {
            if (WindowState == FormWindowState.Minimized) return;
            if (compact) { if (layered) RenderLayered(); else Invalidate(); return; }
            bool run = bot.State == RunState.Running, moving = Anim.Moving;
            Anim.Moving = false;
            if (moving) Invalidate(new Rectangle(0, 32, W, 120));   // barras/números deslizando
            if (run) Invalidate(new Rectangle(8, 34, 40, 24));
            if ((DateTime.Now - bot.LastXpAt).TotalSeconds < 2.6) Invalidate(new Rectangle(138, 60, 70, 58));
            if (run) Invalidate(new Rectangle(12, 136, W - 24, 12));
            if (radar.Visible) radar.Invalidate();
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
                if (cOpenRect.Contains(e.Location)) { SetCompact(false); return; }
                if (cPauseRect.Contains(e.Location))
                {
                    if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume(); else { bot.Avoid = Bounds; bot.Start(); }
                    Invalidate(); return;
                }
                Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); bot.Avoid = Bounds; return;
            }
            if (compactRect.Contains(e.Location)) { SetCompact(true); return; }
            if (radarHdr.Contains(e.Location)) { ToggleRadar(); return; }
            if (pinRect.Contains(e.Location)) { cfg.TopMost = !cfg.TopMost; cfg.Save(); overWow = null; KeepOverWow(); Invalidate(); return; }
            if (minRect.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (closeRect.Contains(e.Location)) { Close(); return; }
            if (e.Y < HeaderH + 4) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetupDwm();
            var names = new[] { "F7", "F8", "F9", "F10", "F6", "F11", "F12" };
            var failed = new List<string>();
            for (int i = 0; i < HotVk.Length; i++)
            {
                try { hotRegistered[i] = Native.RegisterHotKey(Handle, i + 1, 0, (uint)HotVk[i]); } catch { hotRegistered[i] = false; }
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
                case 5: ToggleRadar(); break;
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
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string m = bot.SaveSnapshot();
                        bool fail = m.StartsWith("!");
                        AddLog(fail ? m.Substring(1) : m, fail ? LogKind.Error : LogKind.Good);
                    });
                    break;
            }
        }

        // 1.88: F11 (ou clique no "Radar") abre/minimiza o radar. Abre sempre minimizado.
        void ToggleRadar()
        {
            cfg.RadarOpen = !cfg.RadarOpen; cfg.Save();
            if (!compact) { if (tab != 0) { tab = 0; } UpdateTabs(); Invalidate(); }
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
            // Só a aba Ajustes pega o foco (para digitar teclas nas caixinhas).
            if (m.Msg == 0x21 && tab == 0) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE → MA_NOACTIVATE
            base.WndProc(ref m);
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
            bot.Stop();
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
        public const string Version = "2.17";
        [STAThread]
        static void Main(string[] args)
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch { }   // TLS 1.2 (GitHub)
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
                Application.Run(new MainForm(cfg));
            }
        }
    }
}
