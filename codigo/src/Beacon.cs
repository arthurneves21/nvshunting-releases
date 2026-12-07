using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace NvsHunting
{
    // 1.86: "Farol" de posição. Um addon pequeno (NvsBeacon) pinta 4 quadradinhos no canto de cima à esquerda do WoW:
    // [magenta = marca] [X] [Y] [para onde o personagem olha]. Cada número 0..1 vira 16 bits (vermelho = alto, verde = baixo,
    // azul = conferência). O bot lê a cor exata dos pixels: posição sem OCR (antes lia "42.9, 52.7" embaixo do minimapa e
    // às vezes errava/falhava) e, de bônus, a DIREÇÃO do personagem — dá para virar exatamente para o ponto inicial.
    static class Beacon
    {
        public const string Toc =
"## Interface: 11507, 11508, 20505, 38000, 50500, 110205, 110207, 120000, 120001\r\n" +
"## Title: NvsBeacon\r\n" +
"## Notes: Posição e direção para o Nvs Hunting (quadradinhos no canto da tela)\r\n" +
"## Version: 1\r\n" +
"NvsBeacon.lua\r\n";

        public const string Lua =
"local B = CreateFrame(\"Frame\", \"NvsBeaconFrame\", UIParent)\n" +
"B:SetFrameStrata(\"TOOLTIP\")\n" +
"B:SetFrameLevel(9999)\n" +
"B:SetPoint(\"TOPLEFT\", UIParent, \"TOPLEFT\", 0, 0)\n" +
"local sq = {}\n" +
"for i = 1, 4 do sq[i] = B:CreateTexture(nil, \"OVERLAY\") end\n" +
"local function setc(t, r, g, b) if t.SetColorTexture then t:SetColorTexture(r / 255, g / 255, b / 255, 1) else t:SetTexture(r / 255, g / 255, b / 255, 1) end end\n" +
"local function layout()\n" +
"  local u = 1\n" +
"  if GetPhysicalScreenSize then local _, ph = GetPhysicalScreenSize(); if ph and ph > 0 then u = (768 / ph) / UIParent:GetEffectiveScale() end end\n" +
"  local s = 6 * u\n" +
"  B:SetSize(4 * s, s)\n" +
"  for i = 1, 4 do sq[i]:ClearAllPoints(); sq[i]:SetSize(s, s); sq[i]:SetPoint(\"TOPLEFT\", B, \"TOPLEFT\", (i - 1) * s, 0) end\n" +
"end\n" +
"local function enc(t, v)\n" +
"  if not v then setc(t, 0, 0, 0) return end\n" +
"  local n = math.floor(v * 65535 + 0.5)\n" +
"  if n < 0 then n = 0 elseif n > 65535 then n = 65535 end\n" +
"  local hi, lo = math.floor(n / 256), n % 256\n" +
"  setc(t, hi, lo, (hi * 7 + lo * 13 + 101) % 256)\n" +
"end\n" +
"layout()\n" +
"setc(sq[1], 255, 0, 255)\n" +
"local acc, lay = 0, 0\n" +
"B:SetScript(\"OnUpdate\", function(self, el)\n" +
"  acc = acc + el; lay = lay + el\n" +
"  if lay > 2 then lay = 0; layout() end\n" +
"  if acc < 0.05 then return end\n" +
"  acc = 0\n" +
"  local x, y\n" +
"  if C_Map and C_Map.GetBestMapForUnit then\n" +
"    local m = C_Map.GetBestMapForUnit(\"player\")\n" +
"    if m then local p = C_Map.GetPlayerMapPosition(m, \"player\"); if p then x, y = p.x, p.y end end\n" +
"  elseif GetPlayerMapPosition then\n" +
"    x, y = GetPlayerMapPosition(\"player\")\n" +
"  end\n" +
"  if x == 0 and y == 0 then x, y = nil, nil end\n" +
"  enc(sq[2], x); enc(sq[3], y)\n" +
"  local f = GetPlayerFacing and GetPlayerFacing()\n" +
"  enc(sq[4], f and (f / (2 * math.pi)) or nil)\n" +
"end)\n";

        // Lê o farol. pos em unidades do mapa (0..100, igual ao texto do minimapa); facing em graus (0 = norte, cresce virando para a ESQUERDA).
        public static bool Read(Frame f, out MapPos pos, out double facingDeg)
        {
            pos = new MapPos(); facingDeg = double.NaN;
            if (f == null || f.W < 50) return false;
            if (!Magenta(f.Get(1, 1))) return false;
            int w = 1;
            while (w < 40 && Magenta(f.Get(w, 1))) w++;
            if (w < 3) return false;
            int cy = Math.Max(1, w / 2);
            double x, y, fa;
            bool okX = Dec(f.Get(w + w / 2, cy), out x), okY = Dec(f.Get(2 * w + w / 2, cy), out y), okF = Dec(f.Get(3 * w + w / 2, cy), out fa);
            if (okF) facingDeg = fa * 360.0;
            if (!okX || !okY) { ColorsOff = true; return false; }
            ColorsOff = false;
            pos = new MapPos(Math.Round(x * 100, 2), Math.Round(y * 100, 2));
            LastOk = DateTime.Now;
            return true;
        }
        public static DateTime LastOk = DateTime.MinValue;
        public static bool ColorsOff;   // achou o magenta mas os números não fecham: Gamma/brilho do WoW mexendo nas cores
        public static bool Active { get { return (DateTime.Now - LastOk).TotalSeconds < 30; } }

        public static double Facing(Frame f) { MapPos p; double fa; Read(f, out p, out fa); return fa; }

        static bool Magenta(int c) { return Frame.R(c) > 235 && Frame.G(c) < 25 && Frame.B(c) > 235; }
        static bool Dec(int c, out double v)
        {
            int hi = Frame.R(c), lo = Frame.G(c), chk = Frame.B(c);
            v = 0;
            int want = (hi * 7 + lo * 13 + 101) % 256;
            int d = Math.Abs(chk - want); d = Math.Min(d, 256 - d);
            if (d > 3) return false;                    // cor estragada (ou quadradinho preto = sem posição)
            v = (hi * 256 + lo) / 65535.0;
            return true;
        }

        // Instala o addon na pasta do WoW que está aberto (Interface\AddOns\NvsBeacon) e guarda uma cópia na pasta do app.
        public static string Install()
        {
            string copy = Path.Combine(Config.Dir, "NvsBeacon");
            try { Write(copy); } catch { }
            foreach (var dir in WowDirs())
            {
                try
                {
                    var target = Path.Combine(dir, "Interface", "AddOns", "NvsBeacon");
                    bool had = File.Exists(Path.Combine(target, "NvsBeacon.lua")) && File.ReadAllText(Path.Combine(target, "NvsBeacon.lua")) == Lua;
                    if (!had) Write(target);
                    return had ? "ok:" + target : "novo:" + target;
                }
                catch { }
            }
            return "falhou:" + copy;
        }
        static void Write(string dir)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "NvsBeacon.toc"), Toc);
            File.WriteAllText(Path.Combine(dir, "NvsBeacon.lua"), Lua);
        }
        static string[] WowDirs()
        {
            var l = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (!p.ProcessName.StartsWith("Wow", StringComparison.OrdinalIgnoreCase)) continue;
                        var d = Path.GetDirectoryName(p.MainModule.FileName);
                        if (!string.IsNullOrEmpty(d) && !l.Contains(d)) l.Add(d);
                    }
                    catch { }
                }
            }
            catch { }
            return l.ToArray();
        }
    }
}
