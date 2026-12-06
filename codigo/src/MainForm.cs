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
        public static Font F(float size, FontStyle st = FontStyle.Regular) { return new Font("Segoe UI", size, st, GraphicsUnit.Point); }
        public static Font Icons(float size) { return new Font("Segoe MDL2 Assets", size, FontStyle.Regular, GraphicsUnit.Point); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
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
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Panel);
            float d = Math.Min(Height - 12, Width - 96), cx = 6 + d / 2, cy = Height / 2f, R = d / 2;
            var circ = new RectangleF(cx - R, cy - R, d, d);
            using (var b = new SolidBrush(Color.FromArgb(15, 26, 18))) g.FillEllipse(b, circ);
            float lim = Bot == null ? 0.4f : Math.Max(0.1f, Bot.RadarLimit);
            float scale = R / (lim * 1.6f);                                   // o limite fica a 62% do raio
            using (var pen = new Pen(Color.FromArgb(35, 64, 42)))
            {
                g.DrawEllipse(pen, circ); g.DrawEllipse(pen, cx - R / 3, cy - R / 3, R * 2 / 3, R * 2 / 3);
                g.DrawLine(pen, cx - R, cy, cx + R, cy); g.DrawLine(pen, cx, cy - R, cx, cy + R);
            }
            using (var pen = new Pen(Color.FromArgb(70, 120, 70)) { DashStyle = DashStyle.Dash })
                g.DrawEllipse(pen, cx - lim * scale, cy - lim * scale, 2 * lim * scale, 2 * lim * scale);
            bool running = Bot != null && Bot.State == RunState.Running;
            int now = Environment.TickCount & int.MaxValue;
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
            var dots = Bot == null ? new Bot.RadarDot[0] : Bot.Radar;
            int k = 0;
            foreach (var dt in dots)
            {
                k++;
                float x = cx + (float)dt.X * scale, y = cy - (float)dt.Y * scale;
                double rr = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (rr > R - 5) { x = cx + (float)((x - cx) * (R - 5) / rr); y = cy + (float)((y - cy) * (R - 5) / rr); }
                Color c = dt.Target ? Color.FromArgb(224, 82, 79) : dt.Diff == Vision.Difficulty.Green ? Color.FromArgb(122, 224, 108) : dt.Diff == Vision.Difficulty.Grey ? Color.FromArgb(141, 134, 166)
                        : dt.Diff == Vision.Difficulty.Orange || dt.Diff == Vision.Difficulty.Red ? Color.FromArgb(255, 140, 60) : Color.FromArgb(255, 207, 106);
                if (dt.Target)
                {
                    // linha tracejada andando até o alvo + anel que cresce e some (1,8 s)
                    using (var pen = new Pen(Color.FromArgb(255, 207, 106), 2f) { DashPattern = new float[] { 2.5f, 2.5f }, DashOffset = -(now % 1000) / 1000f * 5f })
                        g.DrawLine(pen, cx, cy, x, y);
                    float ph = (now % 1800) / 1800f, rs = 8 * (0.3f + 1.3f * (1 - (1 - ph) * (1 - ph)));
                    using (var pen = new Pen(Color.FromArgb((int)(205 * (1 - ph)), c), 2f)) g.DrawEllipse(pen, x - rs, y - rs, 2 * rs, 2 * rs);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, x - 5, y - 5, 10, 10);
                }
                else
                {
                    // "blip": pulsa tamanho e brilho, cada mob num tempo diferente
                    double ph = ((now + k * 600) % 1800) / 1800.0, ez = (1 - Math.Cos(ph * 2 * Math.PI)) / 2;
                    float sz = (float)(9 * (0.8 + 0.45 * ez)); int al = (int)(255 * (0.35 + 0.65 * ez));
                    using (var b = new SolidBrush(Color.FromArgb(al, c))) g.FillEllipse(b, x - sz / 2, y - sz / 2, sz, sz);
                    if (dt.Hurt) using (var pen = new Pen(Color.FromArgb(224, 82, 79))) g.DrawEllipse(pen, x - 7, y - 7, 14, 14);
                }
            }
            using (var b = new SolidBrush(Theme.Purple)) g.FillEllipse(b, cx - 6, cy - 6, 12, 12);
            using (var pen = new Pen(Theme.Text, 1.5f)) g.DrawEllipse(pen, cx - 6, cy - 6, 12, 12);
            float lx = cx + R + 10; float ly = 8;
            using (var f = Theme.F(7.5f))
            {
                Action<Color, string> leg = (col, t) =>
                {
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, lx, ly + 4, 7, 7);
                    using (var b = new SolidBrush(Theme.Text)) g.DrawString(t, f, b, lx + 10, ly);
                    ly += 16;
                };
                leg(Theme.Purple, "você"); leg(Theme.Red, "alvo"); leg(Theme.Fel, "verde"); leg(Theme.Amber, "amarelo");
                leg(Color.FromArgb(255, 140, 60), "forte"); leg(Theme.Muted, "cinza");
                ly += 6;
                using (var b = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("tracejado =", f, b, lx, ly); ly += 14;
                    g.DrawString("limite de caça", f, b, lx, ly); ly += 20;
                    g.DrawString(dots.Length + " mob(s) à vista", f, b, lx, ly);
                }
            }
            if (!running) using (var f = Theme.F(8f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString("parado", f, b, new RectangleF(circ.X, cy + R / 2, circ.Width, 16), new StringFormat { Alignment = StringAlignment.Center });
        }
    }

    public sealed class MainForm : Form
    {
        readonly Config cfg;
        readonly Bot bot;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        readonly ListBox log = new ListBox();
        readonly Panel settings = new Panel();
        readonly FlatButton btnStart = new FlatButton(), btnPause = new FlatButton(), btnStop = new FlatButton();
        readonly FlatButton tabLive = new FlatButton(), tabSet = new FlatButton(), tabHist = new FlatButton();
        readonly RadarView radar = new RadarView();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 50 };   // animações (20 quadros/s)
        bool compact; Rectangle normalBounds, compactRect, cPauseRect, cOpenRect;
        double avgXpH = -1; DateTime lastLogAdded = DateTime.MinValue;
        readonly ListBox hist = new ListBox();
        int tab;   // 0 ao vivo (com o radar embaixo), 1 ajustes, 3 histórico
        Rectangle radarHdr;   // faixa "Radar" embaixo do Ao vivo: clique abre/minimiza
        readonly List<KeyValuePair<string, LogKind>> pending = new List<KeyValuePair<string, LogKind>>();
        Label lblBuffMark, lblPetMark, lblLearn;
        Rectangle pinRect, minRect, closeRect;

        const int W = 300, HeaderH = 38;
        // F7 marca buff, F8 marca pet, F9 iniciar/pausar, F10 parar
        static readonly int[] HotVk = { 0x76, 0x77, 0x78, 0x79, 0x75 };   // F7 F8 F9 F10 F6
        readonly bool[] hotRegistered = new bool[5], hotWasDown = new bool[5];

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
            TopMost = cfg.TopMost;
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = cfg.WindowX >= 0 && cfg.WindowY >= 0 && SystemInformation.VirtualScreen.Contains(cfg.WindowX + 20, cfg.WindowY + 20)
                ? new Point(cfg.WindowX, cfg.WindowY) : new Point(wa.Left + 8, wa.Top + 140);

            int y = 274;
            Btn(btnStart, "Iniciar", "", Theme.Fel, new Rectangle(12, y, 88, 32), (s, e) => { bot.Avoid = Bounds; bot.Start(); });
            Btn(btnPause, "Pausar", "", Theme.Amber, new Rectangle(106, y, 88, 32), (s, e) =>
            {
                if (bot.State == RunState.Running) bot.Pause(); else if (bot.State == RunState.Paused) bot.Resume();
            });
            Btn(btnStop, "Parar", "", Theme.Red, new Rectangle(200, y, 88, 32), (s, e) => bot.Stop());

            y = 346;
            Btn(tabLive, "Ao vivo", "", Theme.Purple, new Rectangle(12, y, 88, 26), (s, e) => { tab = 0; UpdateTabs(); });
            Btn(tabSet, "Ajustes", "", Theme.Purple, new Rectangle(106, y, 88, 26), (s, e) => { tab = 1; UpdateTabs(); });
            Btn(tabHist, "Histórico", "", Theme.Purple, new Rectangle(200, y, 88, 26), (s, e) => { tab = 3; UpdateTabs(); });
            foreach (var tb in new[] { tabLive, tabSet, tabHist }) tb.Font = Theme.F(8.25f, FontStyle.Bold);

            log.Bounds = new Rectangle(12, PanelTop, W - 24, PanelH);
            log.BorderStyle = BorderStyle.None;
            log.BackColor = Theme.Panel; log.ForeColor = Theme.Text;
            log.DrawMode = DrawMode.OwnerDrawVariable; log.Font = Theme.F(8.25f);
            log.MeasureItem += (s, e) =>
            {
                var it = (KeyValuePair<string, LogKind>)log.Items[e.Index];
                string msg = it.Key.Length > 10 ? it.Key.Substring(10) : it.Key;
                // largura fixa: com a aba Ajustes aberta a lista fica escondida e a largura dela pode vir errada
                var sz = e.Graphics.MeasureString(msg, log.Font, W - 24 - 58 - SystemInformation.VerticalScrollBarWidth);
                e.ItemHeight = Math.Min(120, Math.Max(17, (int)Math.Ceiling(sz.Height) + 2));
            };
            log.IntegralHeight = false;
            log.DrawItem += DrawLog;
            Controls.Add(log);

            settings.Bounds = log.Bounds; settings.BackColor = Theme.Panel; settings.AutoScroll = false; settings.Visible = false;
            BuildSettings();
            Controls.Add(settings);
            hist.Bounds = log.Bounds; hist.BorderStyle = BorderStyle.None; hist.BackColor = Theme.Panel; hist.ForeColor = Theme.Text;
            hist.DrawMode = DrawMode.OwnerDrawFixed; hist.ItemHeight = 34; hist.Font = Theme.F(8.25f); hist.IntegralHeight = false; hist.Visible = false;
            hist.DrawItem += DrawHist;
            Controls.Add(hist);
            radar.Bot = bot; radar.Bounds = new Rectangle(12, PanelTop + PanelH + RadarHdrH, W - 24, RadarH); radar.Visible = false;
            Controls.Add(radar);
            UpdateTabs();

            bot.OnAlarm += Alarm;
            Background("Atualização", CheckUpdate);
            tick.Tick += (s, e) => Refresh2();
            tick.Start();
            anim.Tick += (s, e) => Animate();
            anim.Start();
            avgXpH = AverageXpHour();
            AddLog("Abra o WoW, posicione o personagem e clique Iniciar (F9).", LogKind.Info);
            if (!cfg.HasPetSlot) AddLog("Marque o pet: no WoW, ponha o mouse em cima do ícone de invocar o pet e aperte F8.", LogKind.Warn);
        }

        void Btn(FlatButton b, string text, string glyph, Color accent, Rectangle r, EventHandler click)
        {
            b.Text = text; b.Glyph = glyph; b.Accent = accent; b.Bounds = r; b.Click += click; Controls.Add(b);
        }

        const int BaseH = 604, PanelTop = 378, PanelH = 202, RadarHdrH = 30, RadarH = 176;

        // Ajustes e Avisos sem barra de rolagem: a janela cresce até caber tudo (e volta ao tamanho normal no Ao vivo).
        static int ContentBottom(Control p)
        {
            int b = 0;
            foreach (Control c in p.Controls) if (c.Visible || !p.Visible) b = Math.Max(b, c.Bottom);
            return b + 8;
        }

        void UpdateTabs()
        {
            log.Visible = tab == 0 && !compact; settings.Visible = tab == 1 && !compact; hist.Visible = tab == 3 && !compact; radar.Visible = tab == 0 && cfg.RadarOpen && !compact;
            if (tab == 3) FillHist();
            var panel = tab == 1 ? settings : null;
            int h = panel == null ? PanelH : Math.Max(PanelH, ContentBottom(panel));
            foreach (var pnl in new Control[] { settings })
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
            tabHist.Accent = tab == 3 ? Theme.Purple : Theme.Muted;
            tabLive.Invalidate(); tabSet.Invalidate(); tabHist.Invalidate();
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
            settings.Controls.Add(l); return l;
        }

        TextBox Box(string val, int x, int y, int w, Action<string> set)
        {
            var t = new TextBox
            {
                Text = val, Left = x, Top = y, Width = w, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9f), TextAlign = HorizontalAlignment.Center
            };
            t.TextChanged += (s, e) => { set(t.Text.Trim()); cfg.Save(); };
            settings.Controls.Add(t); return t;
        }

        void Check(string text, bool val, int x, int y, Action<bool> set, int width = 128)
        {
            var c = new DarkCheck { Text = text, Checked = val, Left = x, Top = y, Width = width };
            c.CheckedChanged += (s, e) => { set(c.Checked); cfg.Save(); };
            settings.Controls.Add(c);
        }

        void BuildSettings()
        {
            int y = 6;
            Lbl("Ataques", 6, y + 3, 58, Theme.Muted);
            Box(cfg.KeyOpener, 66, y, 40, v => cfg.KeyOpener = v);
            Lbl("Loop", 124, y + 3, 40, Theme.Muted);
            Box(cfg.KeyLoop, 166, y, 22, v => cfg.KeyLoop = v);
            y += 26;
            Lbl("Interagir", 6, y + 3, 58, Theme.Muted);
            Box(cfg.InteractKey, 66, y, 22, v => cfg.InteractKey = v);
            Lbl("Último alvo", 124, y + 3, 76, Theme.Muted);
            Box(cfg.LastTargetKey, 202, y, 22, v => cfg.LastTargetKey = v);
            y += 30;
            var od = new DarkCheck { Text = "Só se defender (desmarcado = caça)", Checked = cfg.OnlyDefend, Left = 6, Top = y, Width = 240 };
            od.CheckedChanged += (s2, e2) => { cfg.OnlyDefend = od.Checked; cfg.Save(); };
            settings.Controls.Add(od);
            y += 24;
            var rb = new DarkCheck { Text = "Descansar antes de puxar", Checked = cfg.RestBeforePull, Left = 6, Top = y, Width = 240 };
            rb.CheckedChanged += (s2, e2) => { cfg.RestBeforePull = rb.Checked; cfg.Save(); };
            settings.Controls.Add(rb);
            y += 26;
            Lbl("Tecla da mana", 6, y + 3, 90, Theme.Muted);
            Box(cfg.RestKey, 98, y, 22, v => cfg.RestKey = v.Trim());
            Lbl("(opcional: beber)", 126, y + 3, 120, Theme.Muted, 7.5f);
            y += 26;
            Lbl("Distância máx.", 6, y + 3, 90, Theme.Muted);
            var dist = Lbl("", 98, y + 3, 150, Theme.Purple);
            dist.Cursor = Cursors.Hand;
            Action showDist = () => dist.Text = new[] { "", "◀ Perto ▶", "◀ Média ▶", "◀ Longe ▶" }[cfg.HuntRange];
            showDist();
            dist.Click += (s2, e2) => { cfg.HuntRange = cfg.HuntRange % 3 + 1; cfg.Save(); showDist(); };
            y += 24;
            Lbl("Mobs (nível)", 6, y + 3, 90, Theme.Muted);
            var lv = Lbl("", 98, y + 3, 160, Theme.Purple);
            lv.Cursor = Cursors.Hand;
            Action showLv = () => lv.Text = new[] { "", "◀ Verde e amarelo ▶", "◀ Até laranja ▶", "◀ Todos ▶" }[cfg.MobLevels];
            showLv();
            lv.Click += (s2, e2) => { cfg.MobLevels = cfg.MobLevels % 3 + 1; cfg.Save(); showLv(); };
            y += 28;
            Check("Manter buff", cfg.AutoBuff, 6, y, v => cfg.AutoBuff = v);
            Check("Reviver pet", cfg.AutoPet, 140, y, v => cfg.AutoPet = v);
            y += 24;
            Check("Pegar loot", cfg.AutoLoot, 6, y, v => cfg.AutoLoot = v);
            Check("Voltar ao ponto", cfg.ReturnHome, 140, y, v => cfg.ReturnHome = v);
            y += 24;
            Check("F anda até o corpo (Mover por clique)", cfg.ClickMoveLoot, 6, y, v => cfg.ClickMoveLoot = v, 250);
            y += 24;
            Lbl("Tecla do buff", 6, y + 4, 80, Theme.Text);
            Box(cfg.BuffKey, 88, y, 20, v => { cfg.BuffKey = v.Trim(); UpdateMarks(); });
            lblBuffMark = Lbl("", 116, y + 4, 148, Theme.Muted);
            y += 22;
            Lbl("Mouse no ícone do PET + F8", 6, y + 4, 168, Theme.Text);
            lblPetMark = Lbl("", 176, y + 4, 88, Theme.Muted);
            y += 24;
            var al = new DarkCheck { Text = "Alarme no PC se morrer ou desconectar", Checked = cfg.AlarmSound, Left = 6, Top = y, Width = 250 };
            al.CheckedChanged += (s2, e2) => { cfg.AlarmSound = al.Checked; cfg.Save(); };
            settings.Controls.Add(al);
            y += 24;
            Lbl("O que ele já aprendeu jogando", 6, y + 3, 180, Theme.Text);
            var zr = new FlatButton { Text = "Zerar", Accent = Theme.Red, Bounds = new Rectangle(200, y, 56, 22), Font = Theme.F(8f, FontStyle.Bold) };
            settings.Controls.Add(zr);
            y += 24;
            lblLearn = Lbl("", 8, y, 248, Theme.Muted, 7.5f);
            lblLearn.Height = 30;
            zr.Click += (s2, e2) =>
            {
                if (bot.State != RunState.Stopped) { AddLog("Pare o bot antes de zerar o aprendizado", LogKind.Warn); return; }
                bot.ResetLearning(); lblLearn.Text = bot.LearnSummary; AddLog("Aprendizado zerado — ele recomeça a aprender na próxima caçada", LogKind.Good);
            };
            y += 34;
            var up = new FlatButton { Text = "Procurar atualização", Accent = Theme.Fel, Bounds = new Rectangle(6, y, 136, 22), Font = Theme.F(8f, FontStyle.Bold) };
            up.Click += (s2, e2) => Background("Atualização", CheckUpdate);
            settings.Controls.Add(up);
            Lbl("v" + Program.Version + " instalada", 148, y + 3, 110, Theme.Muted);
            UpdateMarks();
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
            lblPetMark.Text = cfg.HasPetSlot ? "✔ marcado" : "✖ falta";
            lblPetMark.ForeColor = cfg.HasPetSlot ? Theme.Fel : Theme.Amber;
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
                log.TopIndex = Math.Max(0, log.Items.Count - 1);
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
            else { Invalidate(new Rectangle(0, 0, W, 272)); if (!radarHdr.IsEmpty) Invalidate(radarHdr); }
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var pen = new Pen(Theme.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            if (compact) { PaintCompact(g); return; }
            // header
            using (var hb = new LinearGradientBrush(new Rectangle(0, 0, W, HeaderH), Color.FromArgb(44, 32, 74), Theme.Bg, 0f)) g.FillRectangle(hb, 1, 1, W - 2, HeaderH);
            DrawLogo(g, 12, 9, 20);
            using (var f = Theme.F(11f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text)) g.DrawString("Nvs", f, b, 38, 9);
            using (var f = Theme.F(11f)) using (var b = new SolidBrush(Theme.Fel)) g.DrawString("Hunting", f, b, 70, 9);
            using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString("v" + Program.Version, f, b, 136, 14);
            compactRect = new Rectangle(W - 122, 7, 26, 24);
            pinRect = new Rectangle(W - 92, 7, 26, 24); minRect = new Rectangle(W - 62, 7, 26, 24); closeRect = new Rectangle(W - 32, 7, 26, 24);
            using (var f = Theme.Icons(10f))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using (var b = new SolidBrush(TopMost ? Theme.Fel : Theme.Muted)) g.DrawString(TopMost ? "" : "", f, b, pinRect, sf);
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("\uE73F", f, b, compactRect, sf);   // modo compacto (faixa em cima)
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("", f, b, minRect, sf);
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("", f, b, closeRect, sf);
            }

            // status (1.62): bolinha pulsando + o que está fazendo; 2ª linha: vida do alvo e ✓ do 3 e do 2 em cima dele
            var st = bot.State;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            string stText = st == RunState.Running ? "Rodando" : st == RunState.Paused ? "Pausado" : "Parado";
            var pill = new RectangleF(12, 46, W - 24, 44);
            using (var p = Theme.Round(pill, 12)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
            if (st == RunState.Running)
            {
                float ph = (Environment.TickCount % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, 26.5f - 4.5f - 6 * ph, 56.5f - 4.5f - 6 * ph, 9 + 12 * ph, 9 + 12 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, 22, 52, 9, 9);
            using (var f = Theme.F(8.75f, FontStyle.Bold)) using (var b = new SolidBrush(sc)) g.DrawString(stText, f, b, 36, 48);
            using (var f = Theme.F(8.5f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(st == RunState.Stopped ? "pronto para iniciar" : bot.Step, f, b, new RectangleF(98, 49, W - 116, 16), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            {
                var sn = bot.Snap;
                using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString("Alvo", f, b, 22, 69);
                var tb = new RectangleF(52, 73, 140, 6);
                using (var p = Theme.Round(tb, 3)) using (var b = new SolidBrush(Color.FromArgb(52, 30, 38))) g.FillPath(b, p);
                if (sn.TargetHp > 0)
                    using (var p = Theme.Round(new RectangleF(tb.X, tb.Y, Math.Max(6, tb.Width * (float)sn.TargetHp), tb.Height), 3)) using (var b = new SolidBrush(Theme.Red)) g.FillPath(b, p);
                int dx = 200;
                var keys = bot.DebuffKeys; var on = bot.DebuffsOn;
                using (var f = Theme.F(7.75f, FontStyle.Bold))
                    foreach (var k in keys)
                    {
                        bool ok = sn.TargetHp > 0 && Array.IndexOf(on, k) >= 0;
                        using (var b = new SolidBrush(sn.TargetHp <= 0 ? Theme.Muted : ok ? Theme.Amber : Theme.Red))
                            g.DrawString(k + (sn.TargetHp <= 0 ? " ·" : ok ? " ✓" : " ✗"), f, b, dx, 67);
                        dx += 34;
                    }
            }

            // cartões
            var el = bot.Elapsed;
            double hours = el.TotalHours;
            bool live = st != RunState.Stopped && bot.HuntStart != default(DateTime);
            Card(g, new Rectangle(12, 96, 135, 52), live ? "TEMPO · desde " + bot.HuntStart.ToString("HH:mm") : "TEMPO", string.Format("{0:00}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds), Theme.Text);
            Card(g, new Rectangle(153, 96, 135, 52), "MOBS", bot.Kills.ToString(), Theme.Purple);
            Spark(g, new RectangleF(210, 120, 70, 20), bot.KillTimes);
            Card(g, new Rectangle(12, 154, 135, 52), "EXP", bot.Xp.ToString("N0"), Theme.Fel);
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.F(9.5f + (k < 0.15f ? (0.15f - k) * 20 : 0), FontStyle.Bold))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - k * k)), 200, 120, 230)))
                    g.DrawString("+" + bot.LastXpGain, f, b, 92, 176 - 10 * k);
            }
            string xph = hours > 0.005 ? (bot.Xp / hours).ToString("N0") : "—";
            string cmp = "";
            if (hours > 0.1 && avgXpH > 0) { int pct = (int)Math.Round((bot.Xp / hours / avgXpH - 1) * 100); cmp = " · " + (pct >= 0 ? "▲" : "▼") + Math.Abs(pct) + "%"; }
            Card(g, new Rectangle(153, 154, 135, 52), "EXP / HORA" + cmp, xph, Theme.Fel);

            // nível (barra roxa de EXP do WoW), com brilho correndo
            {
                var lr = new RectangleF(12, 212, W - 24, 28);
                using (var p = Theme.Round(lr, 9)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                double lv = bot.LevelFill;
                var bar = new RectangleF(20, 229, W - 40, 5);
                using (var p = Theme.Round(bar, 2.5f)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
                if (lv >= 0)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(5, (float)(bar.Width * lv)), bar.Height);
                    using (var p = Theme.Round(fill, 2.5f)) using (var b = new SolidBrush(Theme.Purple)) g.FillPath(b, p);
                    if (st == RunState.Running)
                    {
                        float sx = fill.X + ((Environment.TickCount % 2400) / 2400f) * (fill.Width + 40) - 40;
                        var sr = new RectangleF(Math.Max(fill.X, sx), fill.Y, Math.Min(40, fill.Right - Math.Max(fill.X, sx)), fill.Height);
                        if (sr.Width > 1)
                            using (var lb = new LinearGradientBrush(new RectangleF(sx, fill.Y, 40, fill.Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                            {
                                var cb = new ColorBlend { Positions = new[] { 0f, 0.5f, 1f }, Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) } };
                                lb.InterpolationColors = cb;
                                g.FillRectangle(lb, sr);
                            }
                    }
                }
                string eta = double.IsNaN(bot.LevelEtaHours) ? (st == RunState.Stopped ? "—" : "calculando…")
                    : bot.LevelEtaHours >= 99 ? "muito tempo" : "~" + (int)bot.LevelEtaHours + "h" + ((int)((bot.LevelEtaHours % 1) * 60)).ToString("00");
                string lt = lv >= 0 ? "Nível " + (int)(lv * 100) + "%   ·   sobe em " + eta : "Nível: barra de EXP não lida ainda";
                using (var f = Theme.F(7.75f)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(lt, f, b, 20, 213);
            }

            // ouro / itens / bolsa
            {
                var lr = new RectangleF(12, 244, W - 24, 24);
                using (var p = Theme.Round(lr, 9)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                string lt = "Ouro " + History.Money(bot.Copper) + "  ·  " + bot.Items + " itens" + (bot.LootMissed > 0 ? "  ·  " + bot.LootMissed + " sem loot" : "");
                using (var f = Theme.F(7.75f)) using (var b = new SolidBrush(Theme.Amber)) g.DrawString(lt, f, b, 20, 249);
                if (bot.BagFull) using (var f = Theme.F(7.75f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Red)) g.DrawString("BOLSA CHEIA", f, b, W - 98, 249);
            }

            // sensors
            var s = bot.Snap;
            int x = 12; int y = 316;
            x = Chip(g, x, y, "Buff", s.Buff == 1 ? Theme.Fel : s.Buff == 0 ? Theme.Red : Theme.Muted);
            x = Chip(g, x, y, s.PetHp >= 0 ? "Pet " + (int)(s.PetHp * 100) + "%" : "Pet", s.PetHp > 0 ? Theme.Fel : s.PetHp == -1 ? Theme.Red : Theme.Muted);
            x = Chip(g, x, y, s.Mana >= 0 ? "Mana " + (int)(s.Mana * 100) + "%" : "Mana", s.Mana >= 0.4 ? Theme.Blue : s.Mana >= 0 ? Theme.Amber : Theme.Muted);
            x = Chip(g, x, y, s.TargetHp > 0 ? "Alvo " + (int)(s.TargetHp * 100) + "%" : (s.Combat ? "Combate" : "Alvo"), s.Combat ? Theme.Red : s.TargetHp > 0 ? Theme.Amber : Theme.Muted);

            // faixa do radar embaixo do Ao vivo (1.63): clique abre/minimiza
            if (tab == 0)
            {
                radarHdr = new Rectangle(12, PanelTop + PanelH + 6, W - 24, RadarHdrH - 8);
                using (var p = Theme.Round(radarHdr, 6)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                var rd = bot.Radar; int n = rd == null ? 0 : rd.Length;
                using (var f = Theme.F(8.25f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text))
                    g.DrawString((cfg.RadarOpen ? "▾  " : "▸  ") + "Radar", f, b, radarHdr.X + 8, radarHdr.Y + 4);
                using (var f = Theme.F(7.75f)) using (var b = new SolidBrush(Theme.Muted))
                {
                    string right = (n > 0 ? n + " mob(s) à vista · " : "") + (cfg.RadarOpen ? "minimizar" : "mostrar");
                    var sz = g.MeasureString(right, f);
                    g.DrawString(right, f, b, radarHdr.Right - 8 - sz.Width, radarHdr.Y + 5);
                }
            }
            else radarHdr = Rectangle.Empty;
            using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString("F6 print · F7 buff · F8 pet · F9 iniciar/pausar · F10 parar", f, b, new RectangleF(0, Height - 20, W, 16), new StringFormat { Alignment = StringAlignment.Center });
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
            using (var p = Theme.Round(r, 9)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y + 12, 3, r.Height - 24);
            using (var f = Theme.F(7.25f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(label, f, b, r.X + 11, r.Y + 6);
            using (var f = Theme.F(13f, FontStyle.Bold)) using (var b = new SolidBrush(c)) g.DrawString(value, f, b, r.X + 9, r.Y + 21);
        }

        int Chip(Graphics g, int x, int y, string text, Color c)
        {
            using (var f = Theme.F(7.75f))
            {
                int w = (int)g.MeasureString(text, f).Width + 20;
                var r = new RectangleF(x, y, w, 22);
                using (var p = Theme.Round(r, 11)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x + 8, y + 8, 6, 6);
                using (var b = new SolidBrush(Theme.Text)) g.DrawString(text, f, b, x + 15, y + 4);
                return x + w + 5;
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

        // Faixa fina em cima do jogo (1.62): status, mobs, EXP/h, tempo, nível, pausar e abrir o painel.
        void PaintCompact(Graphics g)
        {
            g.Clear(Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, Height / 2f - 1)) using (var b = new SolidBrush(Color.FromArgb(22, 20, 32))) g.FillPath(b, p);
            using (var p = Theme.Round(r, Height / 2f - 1)) using (var pen = new Pen(Color.FromArgb(70, 62, 110))) g.DrawPath(pen, p);
            var st = bot.State;
            Color sc = st == RunState.Running ? Theme.Fel : st == RunState.Paused ? Theme.Amber : Theme.Red;
            float cy = Height / 2f;
            if (st == RunState.Running)
            {
                float ph = (Environment.TickCount % 1600) / 1600f;
                using (var b = new SolidBrush(Color.FromArgb((int)(120 * (1 - ph)), sc))) g.FillEllipse(b, 20 - 6 * ph, cy - 4.5f - 6 * ph, 9 + 12 * ph, 9 + 12 * ph);
            }
            using (var b = new SolidBrush(sc)) g.FillEllipse(b, 20, cy - 4.5f, 9, 9);
            var el = bot.Elapsed; double h = el.TotalHours;
            float x = 36;
            Action<string, Color, bool> txt = (t, c, bold) =>
            {
                using (var f = Theme.F(8.75f, bold ? FontStyle.Bold : FontStyle.Regular)) using (var b = new SolidBrush(c))
                {
                    g.DrawString(t, f, b, x, cy - 8); x += g.MeasureString(t, f).Width + 1;
                }
            };
            txt(st == RunState.Running ? "Caçando" : st == RunState.Paused ? "Pausado" : "Parado", sc, true); x += 8;
            txt(bot.Kills.ToString(), Theme.Purple, true); x += 2; txt("mobs", Theme.Muted, false); x += 6;
            txt(h > 0.005 ? (bot.Xp / h).ToString("N0") : "—", Theme.Fel, true); x += 2; txt("EXP/h", Theme.Muted, false); x += 6;
            txt(string.Format("{0}:{1:00}", (int)h, el.Minutes), Theme.Text, false); x += 8;
            double lv = bot.LevelFill;
            var bar = new RectangleF(x, cy - 2.5f, 64, 5);
            using (var p = Theme.Round(bar, 2.5f)) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);
            if (lv >= 0) using (var p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(5, (float)(bar.Width * lv)), bar.Height), 2.5f)) using (var b = new SolidBrush(Theme.Purple)) g.FillPath(b, p);
            double sinceXp = (DateTime.Now - bot.LastXpAt).TotalSeconds;
            if (sinceXp < 2.5 && bot.LastXpGain > 0)
            {
                float k = (float)(sinceXp / 2.5);
                using (var f = Theme.F(8.5f, FontStyle.Bold)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - k * k)), 213, 140, 255)))
                    g.DrawString("+" + bot.LastXpGain, f, b, bar.Right + 6, cy - 8 - 4 * k);
            }
            cPauseRect = new Rectangle(Width - 72, (Height - 28) / 2, 28, 28);
            cOpenRect = new Rectangle(Width - 38, (Height - 28) / 2, 28, 28);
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
                var wa = Screen.FromControl(this).WorkingArea;
                Bounds = new Rectangle(wa.Left + (wa.Width - 560) / 2, wa.Top + 2, 560, 40);
            }
            else
            {
                Bounds = normalBounds;
                foreach (Control c in new Control[] { btnStart, btnPause, btnStop, tabLive, tabSet, tabHist }) c.Visible = true;
                UpdateTabs();
            }
            bot.Avoid = Bounds;
            Invalidate();
        }

        // Animações: só redesenha o que se mexe (bolinha, "+EXP", brilho da barra, radar, linha nova do Ao vivo).
        void Animate()
        {
            if (WindowState == FormWindowState.Minimized) return;
            if (compact) { Invalidate(); return; }
            bool run = bot.State == RunState.Running;
            if (run) Invalidate(new Rectangle(8, 44, 90, 26));
            if ((DateTime.Now - bot.LastXpAt).TotalSeconds < 2.6) Invalidate(new Rectangle(12, 154, 140, 54));
            if (run) Invalidate(new Rectangle(12, 224, W - 24, 16));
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
            if (radarHdr.Contains(e.Location)) { cfg.RadarOpen = !cfg.RadarOpen; cfg.Save(); UpdateTabs(); Invalidate(); return; }
            if (pinRect.Contains(e.Location)) { TopMost = !TopMost; cfg.TopMost = TopMost; cfg.Save(); Invalidate(); return; }
            if (minRect.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (closeRect.Contains(e.Location)) { Close(); return; }
            if (e.Y < HeaderH + 40) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var names = new[] { "F7", "F8", "F9", "F10", "F6" };
            var failed = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                try { hotRegistered[i] = Native.RegisterHotKey(Handle, i + 1, 0, (uint)HotVk[i]); } catch { hotRegistered[i] = false; }
                if (!hotRegistered[i]) failed.Add(names[i]);
            }
            if (failed.Count > 0) AddLog("Atalho " + string.Join("/", failed) + " já usado por outro programa — vou ler a tecla direto do teclado.", LogKind.Warn);
            var poll = new System.Windows.Forms.Timer { Interval = 40 };
            poll.Tick += (s2, e2) =>
            {
                for (int i = 0; i < 5; i++)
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
                if (id >= 1 && id <= 5) HotKey(id - 1);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bot.Stop();
            Input.ReleaseAll();
            try { for (int i = 0; i < 5; i++) if (hotRegistered[i]) Native.UnregisterHotKey(Handle, i + 1); } catch { }
            if (compact) { cfg.WindowX = normalBounds.Left; cfg.WindowY = normalBounds.Top; }
            else if (WindowState == FormWindowState.Normal) { cfg.WindowX = Left; cfg.WindowY = Top; }
            cfg.Save();
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        public const string Version = "1.63";
        [STAThread]
        static void Main(string[] args)
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch { }   // TLS 1.2 (GitHub)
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
