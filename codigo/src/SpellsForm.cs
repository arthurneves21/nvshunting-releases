using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace NvsHunting
{
    // 1.88: janela "Classe e magias". Esquerda: as 9 classes do WoW: Forever (estrela = favorita, vai para o topo).
    // Direita: as magias da classe lidas do jogo — ícone, nome, graus, papel (o que o bot faz com ela) e a tecla.
    // Mouse em cima do ícone: a descrição de TODOS os graus.
    sealed class SpellsForm : Form
    {
        readonly Config cfg;
        Dictionary<string, ClassData> data = new Dictionary<string, ClassData>();
        string sel;
        readonly DarkScrollPanel list = new DarkScrollPanel();
        readonly SequenceBar seq = new SequenceBar();
        readonly TextBox search = new TextBox();
        readonly FlatButton btnIcons = new FlatButton(), btnReload = new FlatButton(), btnClose = new FlatButton();
        readonly TipForm tip = new TipForm();
        readonly Timer poll = new Timer { Interval = 700 };
        public event Action Changed;
        public Func<int> IconsSaved;      // o bot conta os ícones guardados (para avisar aqui)
        int iconsSeen, whSeen;
        string status = "";
        Rectangle[] classRects = new Rectangle[0], starRects = new Rectangle[0];
        string[] classOrder = new string[0];
        int hoverClass = -1;

        // 1.89: janela maior (cabe mais) e sem barras de rolagem do Windows: a lista rola com a roda do mouse e tem só um
        // trilho fininho dentro dela (pedido: "não quero essas barras, tem que caber dentro, nem que aumente")
        readonly int Wd = 660, Ht = 760;
        const int LeftW = 178, Hdr = 40;
        readonly WheelFilter wheel;

        public SpellsForm(Config cfg)
        {
            this.cfg = cfg;
            try { Ht = Math.Max(640, Math.Min(900, Screen.PrimaryScreen.WorkingArea.Height - 60)); } catch { }
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Text = "Nvs Hunting — Classe e magias"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9f);
            ClientSize = new Size(Wd, Ht); DoubleBuffered = true; KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            using (var p = Theme.Round(new RectangleF(0, 0, Wd, Ht), 10)) Region = new Region(p);

            btnClose.Text = "✕"; btnClose.Accent = Theme.Muted; btnClose.Bounds = new Rectangle(Wd - 40, 7, 28, 26); btnClose.Click += (s, e) => Close();
            Controls.Add(btnClose);

            int rx = LeftW + 16;
            search.Bounds = new Rectangle(rx, Hdr + 58, 190, 24); search.BorderStyle = BorderStyle.FixedSingle;
            search.BackColor = Theme.Panel2; search.ForeColor = Theme.Text; search.Font = Theme.F(9f);
            SetCue(search, "Buscar magia…");
            search.TextChanged += (s, e) => FillList();
            Controls.Add(search);
            btnIcons.Text = "Pegar ícones"; btnIcons.Accent = Theme.Purple; btnIcons.Font = Theme.F(8f, FontStyle.Bold);
            btnIcons.Bounds = new Rectangle(rx + 198, Hdr + 57, 96, 26);
            btnIcons.Click += (s, e) => { status = "Os ícones vêm sozinhos ao dar /reload no WoW (a grade aparece 6 s no canto). Ou digite  /nvs icones  a qualquer hora."; Invalidate(); };
            Controls.Add(btnIcons);
            btnReload.Text = "Ler de novo"; btnReload.Accent = Theme.Fel; btnReload.Font = Theme.F(8f, FontStyle.Bold);
            btnReload.Bounds = new Rectangle(rx + 300, Hdr + 57, 88, 26);
            btnReload.Click += (s, e) => { Reload(); status = data.ContainsKey(sel ?? "") ? "Lista lida de novo." : "Ainda sem lista para essa classe — dê /reload no WoW."; Invalidate(); };
            Controls.Add(btnReload);

            seq.Bounds = new Rectangle(rx, Hdr + 90, Wd - rx - 12, 60);
            seq.Reordered += keys =>
            {
                cfg.KeyOpener = string.Join(",", keys.ToArray()); cfg.Save();
                status = "Ordem: " + string.Join(" → ", keys.ToArray()) + " → " + cfg.KeyLoop + " (loop). Debuff que já está no mob é pulado.";
                Invalidate(new Rectangle(0, Ht - 54, Wd, 54));
                var h = Changed; if (h != null) h();
            };
            Controls.Add(seq);
            list.Bounds = new Rectangle(rx, Hdr + 156, Wd - rx - 12, Ht - Hdr - 156 - 54);
            list.BackColor = Theme.Panel; list.AutoScroll = false;
            Controls.Add(list);

            sel = string.IsNullOrEmpty(cfg.ClassSel) ? "WARLOCK" : cfg.ClassSel;
            if (string.IsNullOrEmpty(cfg.ClassSel)) { cfg.ClassSel = sel; cfg.Save(); }   // 3.17: a aba Classe usa a mesma classe que a caixa mostra
            Reload();
            poll.Tick += (s, e) =>
            {
                if (Wowhead.Version != whSeen) { whSeen = Wowhead.Version; foreach (Control c in list.Controls) c.Invalidate(); seq.Invalidate(); Invalidate(); }
                int n = IconsSaved != null ? IconsSaved() : 0;
                if (n != iconsSeen) { iconsSeen = n; SpellBook.ForgetMissing(); status = "Guardei " + n + " ícones do WoW."; foreach (Control c in list.Controls) c.Invalidate(); Invalidate(); }
            };
            poll.Start();
            iconsSeen = IconsSaved != null ? IconsSaved() : 0;
            wheel = new WheelFilter(list);
            Application.AddMessageFilter(wheel);
            FormClosed += (s, e) => { poll.Stop(); tip.Close(); Application.RemoveMessageFilter(wheel); };
        }

        // a faixa "Ordem do ataque" (debuffs e ataques com tecla, na ordem do campo Ataques) e a lista logo abaixo
        void UpdateSeq(ClassData cd)
        {
            var items = new List<SequenceBar.Item>();
            bool inUse = sel == cfg.ClassSel;   // 4.56 (Regra 45): só olhando outra classe, a ordem da classe em uso não aparece (nem se arrasta) aqui
            foreach (var k in inUse ? SpellBook.SplitKeys(cfg.KeyOpener) : new List<string>())
            {
                SpellRole r; var e = SpellBook.ByKey(cfg, sel, cd, k, out r);
                if (e != null && r != SpellRole.Debuff && r != SpellRole.Attack) e = null;
                items.Add(new SequenceBar.Item { Key = k, Spell = e, Role = e != null ? r : SpellRole.Debuff });
            }
            SpellRole lr; var loop = SpellBook.ByKey(cfg, sel, cd, cfg.KeyLoop, out lr);
            seq.SetItems(items, inUse ? new SequenceBar.Item { Key = cfg.KeyLoop, Spell = lr == SpellRole.Loop ? loop : null, Role = SpellRole.Loop } : null);
            int top = Hdr + 90 + seq.Height + 6;
            list.Bounds = new Rectangle(list.Left, top, list.Width, Ht - top - 54);
            list.Arrange();
        }

        // carrega/atualiza com dados prontos (teste e prévia)
        public void SetData(Dictionary<string, ClassData> d) { data = Catalog.Merge(d); FillList(); Invalidate(); }

        void Reload()
        {
            try { if (Beacon.RunningWowDirs().Length > 0) Beacon.Install(); } catch { }
            if (!string.IsNullOrEmpty(Beacon.LastWowDir) && cfg.WowDir != Beacon.LastWowDir) { cfg.WowDir = Beacon.LastWowDir; cfg.Save(); }
            Dictionary<string, ClassData> game;
            try { game = SpellBook.Load(SpellBook.WowDirs(cfg)); } catch { game = new Dictionary<string, ClassData>(); }
            SpellBook.ForgetMissing();
            SpellBook.UpdateNeedIcons(cfg, game);
            data = Catalog.Merge(game);
            FillList();
        }

        // 4.56 (Regra 45)
        string Looking() { return "Só olhando " + SpellBook.NameOf(sel) + " — o bot continua com as teclas de " + SpellBook.NameOf(cfg.ClassSel) + ". Ele só troca de classe se você puser uma tecla numa magia daqui."; }

        List<string> Favs { get { return (cfg.FavClasses ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(); } }

        void FillList()
        {
            list.SuspendLayout();
            foreach (Control c in list.Controls.Cast<Control>().ToArray()) { list.Controls.Remove(c); c.Dispose(); }
            ClassData cd;
            bool has = data.TryGetValue(sel ?? "", out cd);
            search.Visible = btnIcons.Visible = btnReload.Visible = true;
            if (has)
            {
                var binds = SpellBook.Binds(cfg, sel);
                string q = search.Text.Trim();
                int y = 0, w = list.RowWidth;
                // com tecla primeiro, depois na ordem do livro
                var items = cd.Spells.Where(s => q.Length == 0 || s.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                KeyValuePair<SpellRole, string> tmp;
                Func<SpellEntry, bool> keyed = e => SpellBook.BindOf(binds, e, out tmp) && tmp.Value.Length > 0;
                // com tecla primeiro, depois as que ele já tem (ordem do livro), por último as do site que ainda não aprendeu
                foreach (var sp in items.Where(keyed).Concat(items.Where(e => !keyed(e) && e.Learned)).Concat(items.Where(e => !keyed(e) && !e.Learned)))
                {
                    KeyValuePair<SpellRole, string> b;
                    bool guessed = !SpellBook.BindOf(binds, sp, out b);
                    if (guessed) b = new KeyValuePair<SpellRole, string>(sp.Guess, "");
                    var row = new SpellRow(sp, b.Key, b.Value, tip, guessed) { Bounds = new Rectangle(0, y, w, SpellRow.H) };
                    row.BindChanged += (spell, role, key) =>
                    {
                        SpellBook.SetBind(cfg, sel, spell, role, key);
                        string applied = SpellBook.UseClass(cfg, sel, cd);
                        cfg.Save();
                        status = applied != null ? "Usando: " + applied : Looking();
                        UpdateSeq(cd);
                        Invalidate(new Rectangle(0, Ht - 54, Wd, 54));
                        var h = Changed; if (applied != null && h != null) h();
                    };
                    list.Controls.Add(row);
                    y += SpellRow.H;
                }
                if (items.Count == 0) status = "Nenhuma magia com \"" + q + "\".";
            }
            list.Offset = 0; list.Arrange();
            list.Visible = has; seq.Visible = has;
            if (has) UpdateSeq(cd);
            search.Visible = btnIcons.Visible = has;
            int rx0 = LeftW + 16;
            btnReload.Location = has ? new Point(rx0 + 300, Hdr + 57) : new Point(rx0, Hdr + 312);
            list.ResumeLayout();
            Invalidate();
        }

        // ---------------- desenho ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Wd - 1, Ht - 1), 10)) using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
            // cabeçalho
            using (var f = Theme.F(11f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text)) g.DrawString("Classe e magias", f, b, 16, 10);
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 12, Hdr, Wd - 12, Hdr);

            // classes
            var favs = Favs;
            classOrder = favs.Where(t => SpellBook.Tokens.Contains(t)).Concat(SpellBook.Tokens.Where(t => !favs.Contains(t))).ToArray();
            classRects = new Rectangle[classOrder.Length]; starRects = new Rectangle[classOrder.Length];
            int y = Hdr + 10;
            for (int i = 0; i < classOrder.Length; i++)
            {
                string t = classOrder[i];
                if (i == favs.Count(x => SpellBook.Tokens.Contains(x)) && favs.Count > 0)
                {
                    using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 20, y + 2, LeftW - 4, y + 2);
                    y += 8;
                }
                var r = new Rectangle(12, y, LeftW - 12, 46);
                classRects[i] = r;
                bool on = t == sel, hov = i == hoverClass;
                if (on || hov)
                    using (var p = Theme.Round(r, 8)) using (var b = new SolidBrush(on ? Theme.Panel2 : Color.FromArgb(120, Theme.Panel2))) g.FillPath(b, p);
                var cc = SpellBook.ColorOf(t);
                if (on) using (var p = Theme.Round(new RectangleF(r.X, r.Y + 8, 3, r.Height - 16), 1.5f)) using (var b = new SolidBrush(cc)) g.FillPath(b, p);
                ClassBadge(g, t, new RectangleF(r.X + 10, r.Y + 9, 28, 28));
                ClassData cd; bool has = data.TryGetValue(t, out cd);
                using (var f = Theme.F(9.25f, FontStyle.Bold)) using (var b = new SolidBrush(on ? cc : Theme.Text)) g.DrawString(SpellBook.Names[Array.IndexOf(SpellBook.Tokens, t)], f, b, r.X + 44, r.Y + 6);
                using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(has ? Theme.Muted : Color.FromArgb(110, Theme.Muted)))
                    g.DrawString(!has ? "sem lista" : cd.FromGame ? cd.Spells.Count(x => x.Learned) + " do jogo" + (string.IsNullOrEmpty(cd.Char) ? "" : " · " + cd.Char) : cd.Spells.Count + " magias", f, b, new RectangleF(r.X + 44, r.Y + 24, r.Width - 70, 16), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                var sr = new Rectangle(r.Right - 26, r.Y + 13, 20, 20);
                starRects[i] = sr;
                bool fav = favs.Contains(t);
                using (var f = Theme.F(12f)) using (var b = new SolidBrush(fav ? Theme.Amber : Color.FromArgb(hov || on ? 160 : 70, Theme.Muted)))
                    g.DrawString(fav ? "★" : "☆", f, b, sr, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                y += 50;
            }
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, LeftW + 6, Hdr + 10, LeftW + 6, Ht - 12);

            // classe aberta
            int rx = LeftW + 16;
            ClassData sd; bool sh = data.TryGetValue(sel ?? "", out sd);
            ClassBadge(g, sel, new RectangleF(rx, Hdr + 12, 36, 36));
            using (var f = Theme.F(13f, FontStyle.Bold)) using (var b = new SolidBrush(SpellBook.ColorOf(sel))) g.DrawString(SpellBook.NameOf(sel), f, b, rx + 44, Hdr + 10);
            using (var f = Theme.F(8f)) using (var b = new SolidBrush(Theme.Muted))
            {
                string sub = !sh ? "ainda não li as magias desta classe"
                    : sd.FromGame ? (string.IsNullOrEmpty(sd.Char) ? "" : sd.Char + " · ") + sd.Spells.Count(x => x.Learned) + " magias suas + " + sd.Spells.Count(x => !x.Learned) + " para aprender" + (sd.At > 0 ? " · lido em " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sd.At).ToLocalTime().ToString("dd/MM HH:mm") : "")
                    : sd.Spells.Count + " magias · dê /reload no WoW para marcar as que você já tem";
                g.DrawString(sub, f, b, rx + 46, Hdr + 33);
            }
            if (!sh)
            {
                var box = new RectangleF(rx, Hdr + 70, Wd - rx - 12, 230);
                using (var p = Theme.Round(box, 10)) using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                string how = "Para eu ler as magias do " + SpellBook.NameOf(sel) + ":\n\n" +
                             "1.  Abra o WoW com o Nvs Hunting aberto (eu instalo o addon NvsBeacon sozinho).\n" +
                             "2.  Entre com um personagem " + SpellBook.NameOf(sel) + ".\n" +
                             "3.  Digite  /reload  no chat do WoW.\n" +
                             "4.  Clique em  Ler de novo  aqui.\n\n" +
                             "Nome, graus, descrição e nível vêm do próprio jogo (WoW: Forever), em português. " +
                             "Depois, /nvs icones mostra os ícones para eu guardar.";
                using (var f = Theme.F(9f)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(how, f, b, new RectangleF(box.X + 16, box.Y + 14, box.Width - 32, box.Height - 20));
            }

            // rodapé
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, rx, Ht - 50, Wd - 12, Ht - 50);
            bool noIcons = sh && sd.Spells.Where(x => x.Learned).Any() && sd.Spells.Where(x => x.Learned).All(x => SpellBook.Icon(x) == null) && Wowhead.Offline;
            btnIcons.Accent = noIcons ? Theme.Amber : Theme.Purple;
            string foot = status.Length > 0 ? status
: noIcons ? "Sem internet para buscar os ícones no site — dê /reload no WoW com o app aberto que eu pego da tela (ou /nvs icones)."
                : "Clique na etiqueta para escolher o papel e digite a tecla. Mouse no ícone = descrição de todos os graus.";
            using (var f = Theme.F(8f)) using (var b = new SolidBrush(status.StartsWith("Usando") || status.StartsWith("Guardei") ? Theme.Fel : status.StartsWith("Só olhando") || noIcons && status.Length == 0 ? Theme.Amber : Theme.Muted))
                g.DrawString(foot, f, b, new RectangleF(rx, Ht - 44, Wd - rx - 14, 36));
        }

        // emblema da classe: círculo na cor dela com a inicial (sem arte do jogo)
        static void ClassBadge(Graphics g, string token, RectangleF r)
        {
            var c = SpellBook.ColorOf(token);
            using (var b = new LinearGradientBrush(r, Color.FromArgb(90, c), Color.FromArgb(30, c), 90f)) g.FillEllipse(b, r);
            using (var pen = new Pen(Color.FromArgb(200, c), 1.4f)) g.DrawEllipse(pen, r);
            string n = SpellBook.NameOf(token);
            using (var f = Theme.F(r.Width * 0.38f, FontStyle.Bold)) using (var b = new SolidBrush(c))
                g.DrawString(n.Substring(0, 1), f, b, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = Array.FindIndex(classRects, r => r.Contains(e.Location));
            if (h != hoverClass) { hoverClass = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(new Rectangle(0, Hdr, LeftW + 8, Ht - Hdr)); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hoverClass >= 0) { hoverClass = -1; Invalidate(); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < classRects.Length; i++)
            {
                if (starRects[i].Contains(e.Location))
                {
                    var favs = Favs; string t = classOrder[i];
                    if (favs.Contains(t)) favs.Remove(t); else favs.Add(t);
                    cfg.FavClasses = string.Join(",", favs.ToArray()); cfg.Save(); Invalidate(); return;
                }
                if (classRects[i].Contains(e.Location))
                {
                    sel = classOrder[i]; search.Text = "";
                    ClassData cd; data.TryGetValue(sel, out cd);
                    bool use = SpellBook.UseClass(cfg, sel, cd) != null;   // 4.56 (Regra 45): classe sem tecla = só olhar, as teclas em uso ficam
                    if (use) cfg.Save();
                    status = use ? "" : Looking();
                    FillList(); var h = Changed; if (use && h != null) h(); return;
                }
            }
            if (e.Y < Hdr) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

        static void SetCue(TextBox t, string cue)
        {
            t.HandleCreated += (s, e) => { try { Native.SendMessageStr(t.Handle, 0x1501, (IntPtr)1, cue); } catch { } };
        }
    }

    // 1.89: lista que rola sem barra do Windows: roda do mouse (WheelFilter) ou arrastando o trilho fininho à direita
    sealed class DarkScrollPanel : Panel
    {
        public int Offset, ContentH;
        const int Bar = 10;
        bool dragging; int dragY0, dragOff0;
        public int RowWidth { get { return Width - Bar; } }
        public DarkScrollPanel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }

        public void Arrange()
        {
            int total = 0; foreach (Control c in Controls) total += c.Height;
            ContentH = total;
            Offset = Math.Max(0, Math.Min(Offset, Math.Max(0, ContentH - Height)));
            SuspendLayout();
            int y = 0;
            foreach (Control c in Controls) { c.SetBounds(0, y - Offset, RowWidth, c.Height); y += c.Height; }
            ResumeLayout(false);
            Invalidate();
        }
        public void ScrollBy(int d) { int o = Offset; Offset += d; Arrange(); if (o != Offset) Update(); }

        Rectangle Thumb
        {
            get
            {
                if (ContentH <= Height) return Rectangle.Empty;
                int th = Math.Max(30, Height * Height / ContentH);
                int ty = (int)((long)Offset * (Height - th) / Math.Max(1, ContentH - Height));
                return new Rectangle(Width - 7, ty + 2, 4, th - 4);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var t = Thumb; if (t.IsEmpty) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(Width - 7, 2, 4, Height - 4), 2)) using (var b = new SolidBrush(Theme.Panel2)) e.Graphics.FillPath(b, p);
            using (var p = Theme.Round(t, 2)) using (var b = new SolidBrush(dragging ? Theme.Purple : Color.FromArgb(170, Theme.Purple))) e.Graphics.FillPath(b, p);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.X < Width - Bar || ContentH <= Height) return;
            var t = Thumb;
            if (!t.Contains(new Point(t.X + 1, e.Y))) { Offset = (int)((long)(e.Y - t.Height / 2) * (ContentH - Height) / Math.Max(1, Height - t.Height)); Arrange(); }
            dragging = true; dragY0 = e.Y; dragOff0 = Offset; Invalidate();   // o WinForms já segura o mouse no clique
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = e.X >= Width - Bar && ContentH > Height ? Cursors.Hand : Cursors.Default;
            // 1.90: se o Windows tirou o "segurar" do mouse sem soltar o botão, o arraste continuava ativo e o próximo
            // movimento jogava a lista para o começo ("volta para o início do nada"). Sem botão apertado = não arrasta.
            if (dragging && (e.Button & MouseButtons.Left) == 0) { dragging = false; Invalidate(); }
            if (!dragging) return;
            var t = Thumb;
            Offset = dragOff0 + (int)((long)(e.Y - dragY0) * (ContentH - Height) / Math.Max(1, Height - t.Height));
            Arrange(); Update();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; Invalidate(); }
    }

    // roda do mouse em cima da lista (mesmo com o foco numa caixinha de tecla) rola a lista
    sealed class WheelFilter : IMessageFilter
    {
        readonly DarkScrollPanel list;
        public WheelFilter(DarkScrollPanel l) { list = l; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || list.IsDisposed || !list.Visible) return false;
            var pos = Control.MousePosition;
            if (!list.RectangleToScreen(list.ClientRectangle).Contains(pos)) return false;
            int delta = (short)((long)m.WParam >> 16 & 0xFFFF);
            list.ScrollBy(-delta * SpellRow.H * 2 / 120);
            return true;
        }
    }

    // uma linha: ícone · nome e graus · papel · tecla
    sealed class SpellRow : Control
    {
        public const int H = 52;
        readonly SpellEntry sp; readonly TipForm tip;
        SpellRole role; readonly KeyBox key = new KeyBox { MinW = 40, MaxW = 66 };
        bool hover, hoverIcon, hoverChip;
        public event Action<SpellEntry, SpellRole, string> BindChanged;
        static readonly Color[] RoleColors = { Theme.Muted, Theme.Red, Theme.Amber, Theme.Blue, Theme.Fel, Color.FromArgb(90, 160, 255), Color.FromArgb(240, 120, 200), Theme.Purple, Color.FromArgb(255, 140, 70), Color.FromArgb(190, 120, 255), Color.FromArgb(120, 220, 140), Color.FromArgb(255, 105, 180), Color.FromArgb(80, 220, 200) };   // 3.30: + Canalizar   // 3.17: + Controle (faltava a cor → erro "índice fora dos limites")

        bool guessed;   // papel ainda é só a sugestão (acompanha a descrição que chega do site depois)
        public SpellRow(SpellEntry sp, SpellRole role, string k, TipForm tip, bool guessed = false)
        {
            this.sp = sp; this.role = role; this.tip = tip; this.guessed = guessed;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            key.Font = Theme.F(9f, FontStyle.Bold); key.Width = key.MinW; key.Text = k;   // 4.56 (Regra 46): sem tecla ela ficava com 100 px e cobria o papel da magia
            key.TextChanged += (s, e) => { PlaceKey(); Fire(); };
            Controls.Add(key);
        }

        void Fire() { guessed = false; var h = BindChanged; if (h != null) h(sp, role, key.Text.Trim()); Invalidate(); }

        Rectangle IconRect { get { return new Rectangle(8, (H - 38) / 2, 38, 38); } }
        Rectangle ChipRect { get { return new Rectangle(Width - 76 - 106, (H - 22) / 2, 100, 22); } }

        // caixa do atalho alinhada à direita (cresce para a esquerda com ALT+3 etc.)
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); PlaceKey(); }
        void PlaceKey() { key.Location = new Point(Width - 8 - key.Width, (H - key.Height) / 2); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Panel);
            if (guessed && key.Text.Trim().Length == 0) role = sp.Guess;
            bool bound = key.Text.Trim().Length > 0 && role != SpellRole.None;
            if (hover || bound)
                using (var p = Theme.Round(new RectangleF(2, 2, Width - 4, H - 4), 8)) using (var b = new SolidBrush(bound ? Color.FromArgb(hover ? 70 : 45, RoleColors[(int)role]) : Color.FromArgb(60, Theme.Panel2))) g.FillPath(b, p);
            // ícone
            var ir = IconRect; var ic = SpellBook.Icon(sp);
            using (var clip = Theme.Round(ir, 6))
            {
                if (ic != null)
                {
                    var st = g.Save(); g.SetClip(clip);
                    if (!sp.Dim) lock (ic) g.DrawImage(ic, ir);
                    else
                    {
                        // ainda não aprendeu: ícone mais apagado (como no livro do WoW)
                        var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f };
                        using (var ia = new System.Drawing.Imaging.ImageAttributes()) { ia.SetColorMatrix(cm); lock (ic) g.DrawImage(ic, ir, 0, 0, ic.Width, ic.Height, GraphicsUnit.Pixel, ia); }
                    }
                    g.Restore(st);
                }
                else
                {
                    var c = RoleColors[(int)sp.Guess];
                    using (var b = new LinearGradientBrush(ir, Color.FromArgb(110, c), Color.FromArgb(25, c), 60f)) g.FillPath(b, clip);
                    string ini = string.Concat(sp.Name.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2).Take(2).Select(w => char.ToUpper(w[0])));
                    if (ini.Length == 0) ini = sp.Name.Substring(0, 1).ToUpper();
                    using (var f = Theme.F(11f, FontStyle.Bold)) using (var b = new SolidBrush(Color.FromArgb(220, Theme.Text)))
                        g.DrawString(ini, f, b, ir, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                }
                using (var pen = new Pen(hoverIcon ? Theme.Amber : Color.FromArgb(90, 0, 0, 0), hoverIcon ? 1.6f : 1f)) g.DrawPath(pen, clip);
            }
            // nome e detalhes
            float tx = ir.Right + 10, tw = ChipRect.X - tx - 6;
            var nf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var f = Theme.F(9.5f, FontStyle.Bold)) using (var b = new SolidBrush(sp.Learned ? Theme.Text : Color.FromArgb(175, Theme.Text))) g.DrawString(sp.Name, f, b, new RectangleF(tx, 8, tw, 18), nf);
            using (var f = Theme.F(7.75f)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(Detail(sp), f, b, new RectangleF(tx, 27, tw, 16), nf);
            // papel
            // sem tecla = só SUGESTÃO (apagadinha, borda tracejada); com tecla = papel valendo (cor cheia)
            var cr = ChipRect; var rc = RoleColors[(int)role];
            bool live = bound || hoverChip;
            using (var p = Theme.Round(cr, 11))
            {
                using (var b = new SolidBrush(Color.FromArgb(role == SpellRole.None || !live ? 22 : (hoverChip ? 85 : 55), rc))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(role == SpellRole.None ? 70 : live ? 150 : 90, rc)) { DashStyle = live ? DashStyle.Solid : DashStyle.Dash }) g.DrawPath(pen, p);
            }
            using (var f = Theme.F(7.75f, FontStyle.Bold)) using (var b = new SolidBrush(role == SpellRole.None ? Theme.Muted : live ? rc : Color.FromArgb(150, rc)))
                g.DrawString(SpellBook.RoleNames[(int)role] + "  ▾", f, b, cr, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }

        static string Detail(SpellEntry sp)
        {
            var parts = new List<string>();
            if (!sp.Learned)
            {
                parts.Add("aprende no nível " + sp.Ranks[0].Lvl);
                var w = Wowhead.Get(sp.Ranks[0].Id);
                if (w != null && w.Cast >= 0) parts.Add(w.Cast > 0 ? (w.Cast / 1000.0).ToString("0.#") + " s" : "instantâneo");
                if (w == null) parts.Add("carregando…");
                return string.Join(" · ", parts.ToArray());
            }
            int mine = sp.Ranks.Count(r => !r.FromSite);
            if (sp.Ranks.Count > 1) parts.Add(mine < sp.Ranks.Count ? mine + " de " + sp.Ranks.Count + " graus" : sp.Ranks.Count + " graus");
            else if (!string.IsNullOrEmpty(sp.Top.Rank)) parts.Add(sp.Top.Rank);
            var own = sp.Ranks.Where(r => !r.FromSite).ToList(); if (own.Count == 0) own = sp.Ranks;
            int l0 = own.Where(r => r.Lvl > 0).Select(r => r.Lvl).DefaultIfEmpty(0).Min(), l1 = own.Max(r => r.Lvl);
            if (l1 > 0) parts.Add(l0 == l1 ? "nível " + l0 : "níveis " + l0 + "–" + l1);
            parts.Add(sp.Top.Cast > 0 ? (sp.Top.Cast / 1000.0).ToString("0.#") + " s" : "instantâneo");
            return string.Join(" · ", parts.ToArray());
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hi = IconRect.Contains(e.Location), hc = ChipRect.Contains(e.Location);
            if (!hover || hi != hoverIcon || hc != hoverChip) { hover = true; hoverIcon = hi; hoverChip = hc; Invalidate(); }
            Cursor = hc ? Cursors.Hand : Cursors.Default;
            if (hi) tip.ShowFor(sp, PointToScreen(new Point(IconRect.Right + 6, IconRect.Top)));
            else if (hc) tip.ShowText(SpellBook.RoleNames[(int)role], SpellBook.RoleHelp[(int)role] + "\n\nClique: próximo papel · botão direito: anterior", PointToScreen(new Point(ChipRect.X, ChipRect.Bottom + 4)));
            else tip.HideTip();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = hoverIcon = hoverChip = false; tip.HideTip(); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!ChipRect.Contains(e.Location)) return;
            int n = Enum.GetValues(typeof(SpellRole)).Length;
            role = (SpellRole)(((int)role + (e.Button == MouseButtons.Right ? n - 1 : 1)) % n);
            Fire();
            tip.ShowText(SpellBook.RoleNames[(int)role], SpellBook.RoleHelp[(int)role] + "\n\nClique: próximo papel · botão direito: anterior", PointToScreen(new Point(ChipRect.X, ChipRect.Bottom + 4)));
        }
    }

    // dica escura (descrição de todos os graus)
    sealed class TipForm : Form
    {
        string title = "", body = ""; SpellEntry sp; object shownFor;
        public TipForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            BackColor = Theme.Bg; DoubleBuffered = true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } }   // não ativa, fora do Alt+Tab

        const int Tw = 420;
        public void ShowFor(SpellEntry s, Point at)
        {
            if (shownFor == (object)s && Visible) return;
            shownFor = s; sp = s; title = s.Name; body = null; Place(at);
        }
        public void ShowText(string t, string b, Point at)
        {
            string key = t + b;
            if (shownFor as string == key && Visible) { return; }
            shownFor = key; sp = null; title = t; body = b; Place(at);
        }
        public void HideTip() { if (Visible) Hide(); shownFor = null; }

        void Place(Point at)
        {
            int h;
            using (var bmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(bmp)) h = Layout(g, false);
            var wa = Screen.FromPoint(at).WorkingArea;
            int x = Math.Min(at.X, wa.Right - Tw - 4), y = Math.Min(at.Y, wa.Bottom - h - 4);
            Bounds = new Rectangle(Math.Max(wa.Left, x), Math.Max(wa.Top, y), Tw, h);
            using (var p = Theme.Round(new RectangleF(0, 0, Tw, h), 8)) Region = new Region(p);
            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) { Layout(e.Graphics, true); }

        int Layout(Graphics g, bool draw)
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (draw) using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8)) using (var pen = new Pen(Theme.Purple)) g.DrawPath(pen, p);
            float y = 10, w = Tw - 24, tx = 12;
            var ic = sp != null ? SpellBook.Icon(sp) : null;
            if (ic != null)
            {
                if (draw) { var r = new Rectangle(12, 10, 34, 34); using (var clip = Theme.Round(r, 5)) { var st = g.Save(); g.SetClip(clip); lock (ic) g.DrawImage(ic, r); g.Restore(st); } }
                tx = 54;
            }
            using (var f = Theme.F(10f, FontStyle.Bold))
            {
                if (draw) using (var b = new SolidBrush(Theme.Text)) g.DrawString(title, f, b, tx, y);
                y += g.MeasureString(title, f, (int)(w - tx + 12)).Height + 4;
            }
            if (sp == null)
            {
                using (var f = Theme.F(8.5f))
                {
                    var sz = g.MeasureString(body ?? "", f, (int)w);
                    if (draw) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(body ?? "", f, b, new RectangleF(12, y, w, sz.Height + 2));
                    y += sz.Height + 10;
                }
                return (int)Math.Ceiling(y);
            }
            if (!string.IsNullOrEmpty(sp.Tab))
                using (var f = Theme.F(7.75f)) { if (draw) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(sp.Tab + (sp.Harm ? " · ofensiva" : sp.Help ? " · ajuda" : ""), f, b, tx, y); y += 16; }
            if (ic != null) y = Math.Max(y, 48);
            // do grau mais alto para o mais baixo (o que ele usa primeiro aparece em cima); máximo de 8 para caber na tela
            // 1.91: TODOS os graus, do 1º ao último (o usuário sabe qual é o dele). Os do jogo em dourado, os do site em lilás.
            var ranks = sp.Ranks.Select((r, i) => new { r, i }).OrderBy(x => x.r.Lvl > 0 ? x.r.Lvl * 1000 + x.i : 999000 + x.i).Select(x => x.r).ToList();
            for (int ri = 0; ri < ranks.Count; ri++)
            {
                var r = ranks[ri];
                if (draw) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 12, y + 2, Tw - 12, y + 2);
                y += 5;
                string full = r.Desc ?? "";
                var mana = System.Text.RegularExpressions.Regex.Match(full, @"(\d+) de Mana");
                string head = (!string.IsNullOrEmpty(r.Rank) ? r.Rank : ranks.Count > 1 ? "Grau " + (ri + 1) : "Grau único")
                              + (r.Lvl > 0 ? "  ·  nível " + r.Lvl : "") + (mana.Success ? "  ·  " + mana.Groups[1].Value + " mana" : "")
                              + (r.HasOwnDesc ? "  ·  você tem" : "");
                using (var f = Theme.F(8f, FontStyle.Bold)) { if (draw) using (var b = new SolidBrush(r.HasOwnDesc ? Theme.Amber : Color.FromArgb(200, 175, 255))) g.DrawString(head, f, b, 12, y); y += 15; }
                using (var f = Theme.F(8.25f))
                {
                    // só a frase do que faz (custo, alcance, tempo e nível já estão no cabeçalho/na linha da magia)
                    string d = string.Join("\n", full.Split('\n').Where(l => !System.Text.RegularExpressions.Regex.IsMatch(l, @"de Mana|Alcance|seg de lançamento|^Instantâneo|^Canalizado|^Requer|Recarga|^\d+(\.\d+)? seg")).ToArray()).Trim();
                    if (d.Length == 0) d = Wowhead.Get(r.Id) == null && !r.HasOwnDesc ? "carregando…" : full;
                    var sz = g.MeasureString(d, f, (int)w);
                    if (draw) using (var b = new SolidBrush(Theme.Text)) g.DrawString(d, f, b, new RectangleF(12, y, w, sz.Height + 2));
                    y += sz.Height + 2;
                }
            }
            return (int)Math.Ceiling(y + 8);
        }
    }
}

namespace NvsHunting
{
    // 1.88: "Ordem do ataque": as magias de abertura em ordem; ARRASTE uma para mudar a ordem. O bot segue essa ordem,
    // pula o debuff que já está no mob e, no fim, liga o loop (1).
    sealed class SequenceBar : Control
    {
        public sealed class Item { public string Key; public SpellEntry Spell; public SpellRole Role; }
        List<Item> items = new List<Item>(); Item loop;
        Rectangle[] rects = new Rectangle[0]; Rectangle loopRect;
        int drag = -1, dropAt = -1; Point dragPt, grab;
        public event Action<List<string>> Reordered;
        const int MinW = 118, CH = 32, Gap = 6, Top = 20;
        int CW = 122;

        public SequenceBar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        public void SetItems(List<Item> l, Item lp) { items = l; loop = lp; Relayout(); Invalidate(); }

        void Relayout()
        {
            int per = Math.Max(1, (Width + Gap) / (MinW + Gap)), n = items.Count + 1;
            CW = (Width - Gap * (per - 1)) / per;                       // fichas esticam para ocupar a largura toda
            rects = new Rectangle[items.Count];
            for (int i = 0; i < n; i++)
            {
                var r = new Rectangle((i % per) * (CW + Gap), Top + (i / per) * (CH + Gap), CW, CH);
                if (i < items.Count) rects[i] = r; else loopRect = r;
            }
            int h = Top + ((n + per - 1) / per) * (CH + Gap);
            if (Height != h) Height = h;
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (items != null) Relayout(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Bg);
            using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Purple)) g.DrawString("ORDEM DO ATAQUE", f, b, 0, 2);
            using (var f = Theme.F(7.5f)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(items.Count == 0 ? "ponha tecla num Debuff/Ataque para entrar aqui" : "arraste para mudar · debuff que já está no mob é pulado", f, b, 112, 2);
            for (int i = 0; i < items.Count; i++)
            {
                if (i == drag) { using (var p = Theme.Round(rects[i], 8)) using (var pen = new Pen(Theme.Line) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p); continue; }
                Chip(g, rects[i], items[i], (i + 1).ToString(), false);
            }
            if (loop != null) Chip(g, loopRect, loop, "↻", true);
            if (drag >= 0)
            {
                if (dropAt >= 0 && dropAt <= items.Count)
                {
                    var r = dropAt < items.Count ? rects[dropAt] : (items.Count > 0 ? rects[items.Count - 1] : loopRect);
                    float x = dropAt < items.Count ? r.X - Gap / 2f : r.Right + Gap / 2f;
                    using (var pen = new Pen(Theme.Amber, 2.5f)) g.DrawLine(pen, x, r.Y - 2, x, r.Bottom + 2);
                }
                var dr = new Rectangle(dragPt.X - grab.X, dragPt.Y - grab.Y, CW, CH);
                Chip(g, dr, items[drag], (drag + 1).ToString(), false, true);
            }
        }

        static void Chip(Graphics g, Rectangle r, Item it, string num, bool isLoop, bool lifted = false)
        {
            var c = isLoop ? Theme.Blue : it.Role == SpellRole.Attack ? Theme.Amber : Theme.Red;
            using (var p = Theme.Round(r, 8))
            {
                using (var b = new SolidBrush(lifted ? Theme.Panel2 : Color.FromArgb(isLoop ? 30 : 50, c))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(lifted ? 255 : 150, lifted ? Theme.Amber : c), lifted ? 1.6f : 1f) { DashStyle = isLoop ? DashStyle.Dash : DashStyle.Solid }) g.DrawPath(pen, p);
            }
            var nr = new RectangleF(r.X + 5, r.Y + 8, 16, 16);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, nr);
            using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Bg))
                g.DrawString(num, f, b, nr, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            var ir = new Rectangle(r.X + 25, r.Y + 5, 22, 22);
            var ic = it.Spell != null ? SpellBook.Icon(it.Spell) : null;
            using (var clip = Theme.Round(ir, 4))
            {
                if (ic != null) { var st = g.Save(); g.SetClip(clip); lock (ic) g.DrawImage(ic, ir); g.Restore(st); }
                else using (var b = new SolidBrush(Color.FromArgb(70, c))) g.FillPath(b, clip);
            }
            string name = it.Spell != null ? it.Spell.Name : isLoop ? "Loop" : "tecla " + it.Key;
            var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
            using (var f = Theme.F(7.75f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text)) g.DrawString(name, f, b, new RectangleF(r.X + 51, r.Y, r.Width - 51 - 10 - Math.Max(16, (it.Key ?? "").Length * 7), r.Height), sf);
            float kw;
            using (var f0 = Theme.F(7.5f, FontStyle.Bold)) kw = Math.Max(16, g.MeasureString(it.Key ?? "", f0).Width + 4);
            var kr = new RectangleF(r.Right - 5 - kw, r.Y + 8, kw, 16);
            using (var p = Theme.Round(kr, 3)) using (var b = new SolidBrush(Theme.Panel2)) g.FillPath(b, p);
            using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(c))
                g.DrawString(it.Key ?? "", f, b, kr, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            drag = Array.FindIndex(rects, r => r.Contains(e.Location));
            if (drag >= 0) { grab = new Point(e.X - rects[drag].X, e.Y - rects[drag].Y); dragPt = e.Location; dropAt = drag; Capture = true; Invalidate(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = drag >= 0 || rects.Any(r => r.Contains(e.Location)) ? Cursors.SizeAll : Cursors.Default;
            if (drag < 0) return;
            dragPt = e.Location;
            // posição de soltar: antes da ficha cujo centro está à direita/abaixo do mouse
            dropAt = items.Count;
            for (int i = 0; i < rects.Length; i++)
            {
                var r = rects[i];
                bool sameRow = e.Y < r.Bottom + Gap / 2 && e.Y >= r.Y - Gap / 2;
                if ((sameRow && e.X < r.X + r.Width / 2) || e.Y < r.Y - Gap / 2) { dropAt = i; break; }
            }
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag < 0) return;
            Capture = false;
            int from = drag, to = dropAt; drag = -1; dropAt = -1;
            if (to >= 0 && to != from && to != from + 1)
            {
                var it = items[from]; items.RemoveAt(from);
                if (to > from) to--;
                items.Insert(Math.Min(to, items.Count), it);
                var h = Reordered; if (h != null) h(items.Select(x => x.Key).ToList());
            }
            Invalidate();
        }
    }
}

namespace NvsHunting
{
    // 1.90: caixa de atalho — clica, aperta a tecla (com ALT/CTRL/SHIFT se quiser: "ALT+3") e ela já sai da caixa.
    // Backspace/Delete apaga; Esc sai sem mudar. (Antes era texto comum: ALT+3 não dava para digitar.)
    sealed class KeyBox : TextBox
    {
        string before = "";
        public int MinW = 22, MaxW = 60;
        public KeyBox()
        {
            ReadOnly = true; Cursor = Cursors.Hand; ShortcutsEnabled = false; TabStop = false;
            BorderStyle = BorderStyle.FixedSingle; TextAlign = HorizontalAlignment.Center;
            BackColor = Theme.Panel2; ForeColor = Theme.Text;
            TextChanged += (s, e) => Fit();
        }
        bool armed;   // só grava depois de clicar na caixa; gravou → desarma (mesmo se o foco ficar)
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Arm(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Arm(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); armed = false; BackColor = Theme.Panel2; }
        void Arm() { if (armed) return; armed = true; before = Text; BackColor = Color.FromArgb(70, 50, 120); }
        protected override bool IsInputKey(Keys k) { return true; }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // ALT+número chega como "tecla de sistema": pega aqui antes do Windows (senão vira atalho de menu / bipe)
            if (Focused && armed && (keyData & Keys.Alt) != 0) { Take(keyData & Keys.KeyCode, keyData & Keys.Modifiers); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true; e.Handled = true;
            if (armed) Take(e.KeyCode, e.Modifiers);
        }
        protected override void OnKeyPress(KeyPressEventArgs e) { e.Handled = true; }

        void Take(Keys k, Keys mods)
        {
            if (k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu || k == Keys.LShiftKey || k == Keys.RShiftKey || k == Keys.LControlKey || k == Keys.RControlKey)
                return;                                                     // só o modificador: espera a tecla
            if (k == Keys.Escape) { Text = before; Leave(); return; }
            if ((k == Keys.Back || k == Keys.Delete) && mods == Keys.None) { Text = ""; Leave(); return; }
            string name = KeyName(k);
            if (name == null) { System.Media.SystemSounds.Beep.Play(); return; }
            string pre = ((mods & Keys.Control) != 0 ? "CTRL+" : "") + ((mods & Keys.Shift) != 0 ? "SHIFT+" : "") + ((mods & Keys.Alt) != 0 ? "ALT+" : "");
            Text = pre + name;
            Leave();
        }

        void Leave()
        {
            // pronto: desarma, volta a cor e tira o foco da caixa (vai para a janela)
            armed = false; BackColor = Theme.Panel2;
            var f = FindForm();
            if (f != null) { try { f.ActiveControl = null; Native.SetFocus(f.Handle); } catch { } }
        }

        internal void Fit()
        {
            using (var g = CreateGraphics())
            {
                float w = g.MeasureString(Text ?? "", Font).Width + 10;
                Width = Math.Max(MinW, Math.Min(MaxW, (int)Math.Ceiling(w)));
            }
        }

        public static string KeyName(Keys k)
        {
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            if (k >= Keys.A && k <= Keys.Z) return k.ToString();
            if (k >= Keys.F1 && k <= Keys.F24) return k.ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "NUM" + (k - Keys.NumPad0);
            switch (k)
            {
                case Keys.Space: return "SPACE";
                case Keys.Tab: return "TAB";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.Oem1: return "Ç";
                case Keys.Oem3: return "'";
                case Keys.OemOpenBrackets: return "´";
                case Keys.Oem6: return "[";
                case Keys.Oem5: return "]";
                case Keys.Oem2: return ";";
                case Keys.Oem102: return "\\";
                case Keys.Decimal: return "NUM.";
                case (Keys)0xC1: return "/";
                case Keys.Insert: return "INSERT";
                case Keys.Home: return "HOME";
                case Keys.End: return "END";
                case Keys.PageUp: return "PAGEUP";
                case Keys.PageDown: return "PAGEDOWN";
                case Keys.Multiply: return "NUM*";
                case Keys.Subtract: return "NUM-";
                case Keys.Divide: return "NUM/";
                case Keys.Left: return "LEFT";
                case Keys.Right: return "RIGHT";
                case Keys.Up: return "UP";
                case Keys.Down: return "DOWN";
            }
            return null;
        }
    }
}
