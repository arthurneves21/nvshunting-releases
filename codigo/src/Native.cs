using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace NvsHunting
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion U; }

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT ptScreenPos; }
        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO { public int fIcon, xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);   // 3.80
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);   // 4.25: quem está logo abaixo na pilha (GW_HWNDNEXT = 2)
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);   // 1.69: timer de 1 ms → animação a ~60 quadros/s sem tropeço
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageStr(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int size, out BITMAP bm);
        [DllImport("gdi32.dll")] public static extern int GetBitmapBits(IntPtr h, int count, byte[] bits);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, int usage, out IntPtr bits, IntPtr section, int offset);
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        // 1.72: janela com transparência por pixel (régua com bordas lisas) e cantos redondos do Windows 11 (painel)
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int idx, int v);
        [DllImport("user32.dll")] public static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, uint flags);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr h, string app, string idList);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    }

    // The WoW window (client area) currently in the foreground.
    static class Wow
    {
        // 4.61 (Regra 59): processo + janela → é o WoW? Guardava só pelo número do processo, e o Windows dá o mesmo número a outro programa depois: com o app
        // aberto por dias, o WoW reaberto podia ficar como "não é o WoW" até fechar o app, ou outra janela passar por WoW e receber as teclas.
        static readonly Dictionary<long, bool> isWow = new Dictionary<long, bool>();

        // Algum processo do WoW aberto? (para saber se o jogo fechou/caiu)
        public static bool Running()
        {
            try { foreach (var p in Process.GetProcesses()) { try { if (IsGame(p.ProcessName)) return true; } catch { } } }
            catch { return true; }
            return false;
        }

        // 4.41 (20/12): o WowVoiceProxy.exe (voz do jogo, na subpasta Utils) também começa com "Wow". O app pegava a pasta DELE e gravava
        // o addon novo em _forever_\Utils\Interface\AddOns, que o WoW não lê: o jogo seguiu no addon de 15/12 e o ouro nunca aparecia.
        public static bool IsGame(string proc)
        {
            return proc != null && proc.StartsWith("Wow", StringComparison.OrdinalIgnoreCase) && proc.IndexOf("Voice", StringComparison.OrdinalIgnoreCase) < 0;
        }

        // 4.35: a janela do WoW mesmo sem estar na frente (para ler o farol com o bot parado/pausado); minimizada = nenhuma
        public static IntPtr AnyWow()
        {
            IntPtr fg = ForegroundWow(); if (fg != IntPtr.Zero) return fg;
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (!IsGame(p.ProcessName)) continue;
                        IntPtr h = p.MainWindowHandle;
                        if (h != IntPtr.Zero && !Native.IsIconic(h)) return h;
                    }
                    catch { }
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        public static IntPtr ForegroundWow()
        {
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return IntPtr.Zero;
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            long key = (long)pid << 32 | (uint)h.ToInt64(); bool ok;
            lock (isWow)
            {
                if (!isWow.TryGetValue(key, out ok))
                {
                    try { ok = IsGame(Process.GetProcessById((int)pid).ProcessName); }
                    catch { return IntPtr.Zero; }   // não deu para perguntar agora: não guarda
                    isWow[key] = ok;
                }
            }
            return ok ? h : IntPtr.Zero;
        }

        // Top-level window under the mouse and its process name.
        public static IntPtr WindowUnderMouse(out string process)
        {
            process = "";
            Native.POINT c; Native.GetCursorPos(out c);
            IntPtr h = Native.WindowFromPoint(c);
            if (h == IntPtr.Zero) return IntPtr.Zero;
            h = Native.GetAncestor(h, 2);   // GA_ROOT
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            try { process = Process.GetProcessById((int)pid).ProcessName; } catch { }
            if (pid == (uint)Process.GetCurrentProcess().Id) return IntPtr.Zero;
            return h;
        }

        // 4.79 (Regra 4): um clique neste ponto da tela cai na janela h? (falso = tem outra janela na frente, ex.: o próprio app com "sempre na frente")
        public static bool Owns(IntPtr h, Point p)
        {
            return Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = p.X, Y = p.Y }), 2) == h;   // GA_ROOT
        }

        public static string ForegroundProcessName()
        {
            IntPtr h = Native.GetForegroundWindow();
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            try { return Process.GetProcessById((int)pid).ProcessName; } catch { return "?"; }
        }

        static readonly object capGate = new object();
        static IntPtr capDc, capBmp, capBits; static int capW, capH; static bool fastFailed;
        static Frame FastCapture(int w, int ht, int sx, int sy)
        {
            if (fastFailed) return null;
            lock (capGate)
            {
                IntPtr screen = Native.GetDC(IntPtr.Zero);
                try
                {
                    if (capDc == IntPtr.Zero || capW != w || capH != ht)
                    {
                        if (capDc != IntPtr.Zero) Native.DeleteDC(capDc);       // 3.23: o DC antes (imagem selecionada não apaga)
                        if (capBmp != IntPtr.Zero) Native.DeleteObject(capBmp);
                        capDc = Native.CreateCompatibleDC(screen);
                        var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -ht, biPlanes = 1, biBitCount = 32 };   // de cima para baixo
                        capBmp = Native.CreateDIBSection(screen, ref bi, 0, out capBits, IntPtr.Zero, 0);
                        if (capBmp == IntPtr.Zero || capBits == IntPtr.Zero) { fastFailed = true; return null; }
                        Native.SelectObject(capDc, capBmp);
                        capW = w; capH = ht;
                    }
                    if (!Native.BitBlt(capDc, 0, 0, w, ht, screen, sx, sy, 0x00CC0020)) return null;   // SRCCOPY
                    var px = new int[w * ht];
                    Marshal.Copy(capBits, px, 0, px.Length);
                    for (int i = 0; i < px.Length; i++) px[i] |= unchecked((int)0xFF000000);   // o DIB vem com alfa 0
                    return new Frame(w, ht, px, sx, sy);
                }
                finally { Native.ReleaseDC(IntPtr.Zero, screen); }
            }
        }

        public static Frame Capture(IntPtr h)
        {
            Native.RECT r;
            if (h == IntPtr.Zero || !Native.GetClientRect(h, out r)) return null;
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            if (w < 640 || ht < 480) return null;
            var p = new Native.POINT();
            Native.ClientToScreen(h, ref p);
            // 3.14: captura direta (BitBlt para uma imagem fixa reaproveitada + uma cópia só) — antes criava um Bitmap novo,
            // um Graphics e copiava linha por linha a cada leitura da tela
            try { var fr = FastCapture(w, ht, p.X, p.Y); if (fr != null) return fr; } catch { fastFailed = true; }
            using (var bmp = new Bitmap(w, ht, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(p.X, p.Y, 0, 0, new Size(w, ht));
                return Frame.FromBitmap(bmp, p.X, p.Y);
            }
        }
    }

    // Keyboard (scan codes) and mouse through SendInput.
    static class Input
    {
        const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
        const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8;
        const ushort EXT = 0x8000;   // marca interna: tecla estendida (setas)
        const uint MOUSE_MOVE = 1, LDOWN = 2, LUP = 4, RDOWN = 8, RUP = 16;

        public static int Sent;   // 4.61 (Regra 60): teclas e mouse que já saíram — imagem tirada antes da última não serve para "agora" (Bot.CapNow)
        static readonly HashSet<ushort> held = new HashSet<ushort>();
        static readonly object gate = new object();

        public static ushort Scan(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            key = key.Trim().ToUpperInvariant();
            uint vk = 0;
            if (key.Length == 1 && ((key[0] >= '0' && key[0] <= '9') || (key[0] >= 'A' && key[0] <= 'Z'))) vk = key[0];
            else if (key.StartsWith("F") && key.Length <= 3) { int n; if (int.TryParse(key.Substring(1), out n) && n >= 1 && n <= 24) vk = (uint)(0x6F + n); }
            else if (key.StartsWith("NUM") && key.Length == 4 && char.IsDigit(key[3])) vk = (uint)(0x60 + (key[3] - '0'));   // teclado numérico
            else if (key.StartsWith("NUMPAD") && key.Length == 7 && char.IsDigit(key[6])) vk = (uint)(0x60 + (key[6] - '0'));
            else switch (key)
                {
                    case "TAB": vk = 0x09; break;
                    case "SPACE": case "ESPACO": case "ESPAÇO": vk = 0x20; break;
                    case "ESC": vk = 0x1B; break;
                    case "SHIFT": vk = 0x10; break;
                    case "CTRL": case "CONTROL": vk = 0x11; break;
                    case "ALT": vk = 0x12; break;
                    case "-": vk = 0xBD; break;
                    case "LEFT": case "SETA ESQUERDA": return (ushort)(0x4B | EXT);
                    case "RIGHT": case "SETA DIREITA": return (ushort)(0x4D | EXT);
                    case "UP": return (ushort)(0x48 | EXT);
                    case "DOWN": return (ushort)(0x50 | EXT);
                    case "=": vk = 0xBB; break;
                    // 1.90: mesmos nomes que a caixa de atalho grava (teclado ABNT2: Ç ; [ ] ´ ' \)
                    case ",": vk = 0xBC; break;
                    case ".": vk = 0xBE; break;
                    case "Ç": vk = 0xBA; break;
                    case ";": vk = 0xBF; break;
                    case "/": vk = 0xC1; break;
                    case "'": vk = 0xC0; break;
                    case "´": vk = 0xDB; break;
                    case "[": vk = 0xDD; break;
                    case "]": vk = 0xDC; break;
                    case "\\": vk = 0xE2; break;
                    case "NUM.": vk = 0x6E; break;
                    case "ENTER": vk = 0x0D; break;
                    case "BACKSPACE": vk = 0x08; break;
                    case "INSERT": return (ushort)(0x52 | EXT);
                    case "DELETE": return (ushort)(0x53 | EXT);
                    case "HOME": return (ushort)(0x47 | EXT);
                    case "END": return (ushort)(0x4F | EXT);
                    case "PAGEUP": return (ushort)(0x49 | EXT);
                    case "PAGEDOWN": return (ushort)(0x51 | EXT);
                    case "NUM*": vk = 0x6A; break;
                    case "NUM-": vk = 0x6D; break;
                    case "NUM/": return (ushort)(0x35 | EXT);
                }
            return vk == 0 ? (ushort)0 : (ushort)Native.MapVirtualKey(vk, 0);
        }

        static void SendKey(ushort scan, bool up)
        {
            var i = new Native.INPUT { type = INPUT_KEYBOARD };
            uint ext = (scan & EXT) != 0 ? KEYEVENTF_EXTENDEDKEY : 0;
            i.U.ki = new Native.KEYBDINPUT { wScan = (ushort)(scan & 0xFF), dwFlags = KEYEVENTF_SCANCODE | ext | (up ? KEYEVENTF_KEYUP : 0) };
            System.Threading.Interlocked.Increment(ref Sent);
            Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        static void SendMouse(uint flags, int dx = 0, int dy = 0)
        {
            var i = new Native.INPUT { type = INPUT_MOUSE };
            i.U.mi = new Native.MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags };
            System.Threading.Interlocked.Increment(ref Sent);
            Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        public static void Down(string key)
        {
            ushort s = Scan(key); if (s == 0) return;
            lock (gate) { SendKey(s, false); held.Add(s); }
        }
        public static void Up(string key)
        {
            ushort s = Scan(key); if (s == 0) return;
            lock (gate) { SendKey(s, true); held.Remove(s); }
        }
        public static ushort[] Held() { lock (gate) return new List<ushort>(held).ToArray(); }
        public static void PressAgain(ushort[] scans)
        {
            lock (gate) foreach (var s in scans) { SendKey(s, false); held.Add(s); }
        }

        public static void ReleaseAll()
        {
            lock (gate)
            {
                foreach (var s in held) SendKey(s, true);
                held.Clear();
            }
        }

        public static void MoveTo(int x, int y)
        {
            Native.SetCursorPos(x, y);
            SendMouse(MOUSE_MOVE, 1, 0);   // a real move event so the game refreshes the hover state
            SendMouse(MOUSE_MOVE, -1, 0);
        }
        public static void LeftClick() { SendMouse(LDOWN); System.Threading.Thread.Sleep(35); SendMouse(LUP); }
        public static void RightClick() { SendMouse(RDOWN); System.Threading.Thread.Sleep(35); SendMouse(RUP); }
    }
}
