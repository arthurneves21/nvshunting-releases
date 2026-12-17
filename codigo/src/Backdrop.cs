using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NvsHunting
{
    // 4.25 (pedido de 17/12 12:51: "um fundo para a versão completa, animado, em tons escuros, ametista, com os raios, a 50%
    // — ainda enxergando o que está por trás"): a janela principal não consegue ter fundo meio transparente com os controles
    // por cima (Caçada = transparência por pixel; Rota/Classe/Ajustes = cor-chave, que só faz 0% ou 100%). Então o fundo é
    // uma 2ª janela "layered", do mesmo tamanho e no mesmo lugar, sempre logo ABAIXO da principal na pilha de janelas.
    // Ela não ativa (não tira o foco do WoW), segura o clique (arrasta a janela principal) e repassa a rodinha do mouse.
    // Desenho direto numa DIB (sem cópia por quadro).
    sealed class Backdrop : Form
    {
        readonly Form main;
        public Action<Graphics, int, int> PaintFx;   // desenha o fundo (largura × altura em pixels da tela)
        IntPtr dc, dib, bits; int bw, bh; Bitmap view;

        public Backdrop(Form main)
        {
            this.main = main;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Text = "Nvs Hunting (fundo)";
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x08000000 | 0x80; return cp; }   // LAYERED | NOACTIVATE | TOOLWINDOW (fora do Alt+Tab)
        }

        [DllImport("user32.dll")] static extern IntPtr PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }            // WM_MOUSEACTIVATE → MA_NOACTIVATE
            if (m.Msg == 0x201)                                              // clique no fundo: arrasta a janela principal
            {
                if (main.IsHandleCreated) { Native.ReleaseCapture(); Native.SendMessage(main.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
                return;
            }
            if (m.Msg == 0x203 || m.Msg == 0x204 || m.Msg == 0x205 || m.Msg == 0x206 || m.Msg == 0x207 || m.Msg == 0x208) return;   // os outros botões: nada (não vai para o WoW)
            if (m.Msg == 0x20A) { if (main.IsHandleCreated) PostMessage(main.Handle, 0x20A, m.WParam, m.LParam); return; }   // rodinha → janela principal
            base.WndProc(ref m);
        }

        public void Render()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0 || PaintFx == null) return;
            int w = Width, h = Height;
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                if (dib == IntPtr.Zero || bw != w || bh != h)
                {
                    Free();
                    dc = Native.CreateCompatibleDC(screen);
                    var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };   // de cima para baixo
                    dib = Native.CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
                    if (dib == IntPtr.Zero || bits == IntPtr.Zero) { Free(); return; }
                    Native.SelectObject(dc, dib);
                    view = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
                    view.SetResolution(96, 96);
                    bw = w; bh = h;
                }
                using (var g = Graphics.FromImage(view))
                {
                    g.Clear(Color.Transparent);
                    PaintFx(g, w, h);
                    g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                }
                var size = new Native.SIZE { cx = w, cy = h };
                var src = new Native.POINT();
                var dst = new Native.POINT { X = Left, Y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, dc, ref src, 0, ref blend, 2);   // ULW_ALPHA
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }

        void Free()
        {
            if (view != null) { view.Dispose(); view = null; }
            if (dc != IntPtr.Zero) { Native.DeleteDC(dc); dc = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            bits = IntPtr.Zero; bw = bh = 0;
        }
        protected override void Dispose(bool disposing) { Free(); base.Dispose(disposing); }
    }
}
