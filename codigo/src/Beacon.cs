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
"## Version: 2\r\n" +
"## SavedVariables: NvsBeaconDB\r\n" +
"NvsNeed.lua\r\n" +
"NvsBeacon.lua\r\n";

        // 1.88: o .lua fica em addon/NvsBeacon.lua (fonte); aqui é a cópia embutida que o app instala.
        public const string Lua = @"local B = CreateFrame(""Frame"", ""NvsBeaconFrame"", UIParent)
B:SetFrameStrata(""TOOLTIP"")
B:SetFrameLevel(9999)
B:SetPoint(""TOPLEFT"", UIParent, ""TOPLEFT"", 0, 0)
local sq = {}
for i = 1, 4 do sq[i] = B:CreateTexture(nil, ""OVERLAY"") end
local function setc(t, r, g, b) if t.SetColorTexture then t:SetColorTexture(r / 255, g / 255, b / 255, 1) else t:SetTexture(r / 255, g / 255, b / 255, 1) end end
local function layout()
  local u = 1
  if GetPhysicalScreenSize then local _, ph = GetPhysicalScreenSize(); if ph and ph > 0 then u = (768 / ph) / UIParent:GetEffectiveScale() end end
  local s = 6 * u
  B:SetSize(4 * s, s)
  for i = 1, 4 do sq[i]:ClearAllPoints(); sq[i]:SetSize(s, s); sq[i]:SetPoint(""TOPLEFT"", B, ""TOPLEFT"", (i - 1) * s, 0) end
end
local function enc(t, v)
  if not v then setc(t, 0, 0, 0) return end
  local n = math.floor(v * 65535 + 0.5)
  if n < 0 then n = 0 elseif n > 65535 then n = 65535 end
  local hi, lo = math.floor(n / 256), n % 256
  setc(t, hi, lo, (hi * 7 + lo * 13 + 101) % 256)
end
layout()
setc(sq[1], 255, 0, 255)
local acc, lay = 0, 0
B:SetScript(""OnUpdate"", function(self, el)
  acc = acc + el; lay = lay + el
  if lay > 2 then lay = 0; layout() end
  if acc < 0.05 then return end
  acc = 0
  local x, y
  if C_Map and C_Map.GetBestMapForUnit then
    local m = C_Map.GetBestMapForUnit(""player"")
    if m then local p = C_Map.GetPlayerMapPosition(m, ""player""); if p then x, y = p.x, p.y end end
  elseif GetPlayerMapPosition then
    x, y = GetPlayerMapPosition(""player"")
  end
  if x == 0 and y == 0 then x, y = nil, nil end
  enc(sq[2], x); enc(sq[3], y)
  local f = GetPlayerFacing and GetPlayerFacing()
  enc(sq[4], f and (f / (2 * math.pi)) or nil)
end)

-- 1.88: lista de magias da classe (nome, grau, descrição, nível) para a janela ""Classe e magias"" do Nvs Hunting.
-- Fica em NvsBeaconDB (WTF\...\SavedVariables\NvsBeacon.lua), que o WoW grava ao dar /reload ou sair.
local BOOK = BOOKTYPE_SPELL or ""spell""
local function bookName(i)
  if C_SpellBook and C_SpellBook.GetSpellBookItemName and Enum and Enum.SpellBookSpellBank then
    return C_SpellBook.GetSpellBookItemName(i, Enum.SpellBookSpellBank.Player)
  end
  return GetSpellBookItemName(i, BOOK)
end
local function bookInfo(i)
  if C_SpellBook and C_SpellBook.GetSpellBookItemInfo and Enum and Enum.SpellBookSpellBank then
    local t = C_SpellBook.GetSpellBookItemInfo(i, Enum.SpellBookSpellBank.Player)
    if type(t) == ""table"" then return (t.itemType == 1 or t.itemType == Enum.SpellBookItemType.Spell) and ""SPELL"" or ""OTHER"", t.spellID or t.actionID, t.isPassive end
  end
  local kind, id = GetSpellBookItemInfo(i, BOOK)
  return kind, id, IsPassiveSpell and IsPassiveSpell(i, BOOK)
end
local function spellInfo(id)
  if C_Spell and C_Spell.GetSpellInfo then
    local t = C_Spell.GetSpellInfo(id)
    if t then return t.iconID, t.castTime end
  end
  if GetSpellInfo then local _, _, icon, cast = GetSpellInfo(id); return icon, cast end
end
local function spellDesc(id)
  if C_Spell and C_Spell.GetSpellDescription then return C_Spell.GetSpellDescription(id) or """" end
  if GetSpellDescription then return GetSpellDescription(id) or """" end
  return """"
end
local function tabs()
  if C_SpellBook and C_SpellBook.GetNumSpellBookSkillLines then
    local r = {}
    for t = 1, C_SpellBook.GetNumSpellBookSkillLines() do
      local i = C_SpellBook.GetSpellBookSkillLineInfo(t)
      if i then r[#r + 1] = { i.name, i.itemIndexOffset, i.numSpellBookItems } end
    end
    return r
  end
  local r = {}
  for t = 1, (GetNumSpellTabs and GetNumSpellTabs() or 0) do
    local name, _, offset, num = GetSpellTabInfo(t)
    r[#r + 1] = { name, offset, num }
  end
  return r
end
local NvsSpells = {}
local function export()
  local okc, locName, cls = pcall(UnitClass, ""player"")
  if not okc or not cls then return end
  NvsBeaconDB = NvsBeaconDB or {}
  NvsBeaconDB.classes = NvsBeaconDB.classes or {}
  local list = {}
  for ti, tb in ipairs(tabs()) do
    -- a 1a aba é a ""Geral"" (montaria, ataque, profissões): fica de fora, menos o ""Disparar"" (varinha)
    for i = tb[2] + 1, tb[2] + tb[3] do
      local name, sub = bookName(i)
      local kind, id, passive = bookInfo(i)
      if name and id and kind == ""SPELL"" and not passive and (ti > 1 or name == (GetSpellInfo and GetSpellInfo(5019) or """")) then
        local icon, cast = spellInfo(id)
        local lvl = GetSpellLevelLearned and GetSpellLevelLearned(id) or 0
        local harm = IsHarmfulSpell and IsHarmfulSpell(i, BOOK) and 1 or 0
        local help = IsHelpfulSpell and IsHelpfulSpell(i, BOOK) and 1 or 0
        list[#list + 1] = { id = id, name = name, rank = sub or """", desc = spellDesc(id), icon = icon or 0, cast = cast or 0, lvl = lvl or 0, harm = harm, help = help, tab = tb[1] or """" }
      end
    end
  end
  NvsSpells = list
  NvsBeaconDB.classes[cls] = { name = locName, char = UnitName(""player""), at = time(), spells = list }
end
local E = CreateFrame(""Frame"")
E:RegisterEvent(""PLAYER_LOGIN"")
E:RegisterEvent(""SPELLS_CHANGED"")
E:RegisterEvent(""LEARNED_SPELL_IN_TAB"")
local pend = false
E:SetScript(""OnEvent"", function()
  if pend then return end
  pend = true
  C_Timer.After(2, function() pend = false; pcall(export) end)
end)

-- ""/nvs icones"": mostra os ícones das magias em grade no canto de cima à esquerda, cada um com o número da magia
-- em 2 quadradinhos coloridos embaixo. O Nvs Hunting lê a tela e guarda os ícones (some sozinho em 20 s).
local G = CreateFrame(""Frame"", ""NvsBeaconIcons"", UIParent)
G:SetFrameStrata(""TOOLTIP""); G:SetFrameLevel(9998)
G:SetPoint(""TOPLEFT"", UIParent, ""TOPLEFT"", 0, 0)
G:Hide()
local cells, hdr = {}, {}
local function px() local u = 1; if GetPhysicalScreenSize then local _, ph = GetPhysicalScreenSize(); if ph and ph > 0 then u = (768 / ph) / UIParent:GetEffectiveScale() end end; return u end
local function sqr(parent) local t = parent:CreateTexture(nil, ""OVERLAY""); return t end
local function enc16(t, n)
  n = n % 65536
  local hi, lo = math.floor(n / 256), n % 256
  setc(t, hi, lo, (hi * 7 + lo * 13 + 101) % 256)
end
local function showIcons()
  pcall(export)
  local u = px()
  local s, C, H, cols = 6 * u, 40 * u, 46 * u, 16
  local seen, items = {}, {}
  for _, sp in ipairs(NvsSpells) do if not seen[sp.name] then seen[sp.name] = true; items[#items + 1] = sp end end
  for i = 1, 3 do hdr[i] = hdr[i] or sqr(G); hdr[i]:ClearAllPoints(); hdr[i]:SetSize(s, s); hdr[i]:SetPoint(""TOPLEFT"", G, ""TOPLEFT"", (i - 1) * s, -2 * s) end
  setc(hdr[1], 255, 0, 255); setc(hdr[2], 0, 255, 255); enc16(hdr[3], #items)
  local bg = G.bg or G:CreateTexture(nil, ""BACKGROUND""); G.bg = bg
  local rows = math.ceil(#items / cols)
  bg:ClearAllPoints(); bg:SetPoint(""TOPLEFT"", G, ""TOPLEFT"", 0, -3 * s); bg:SetSize(cols * C, math.max(1, rows) * H); setc(bg, 0, 0, 0)
  for i, sp in ipairs(items) do
    local c = cells[i]
    if not c then c = { ic = G:CreateTexture(nil, ""ARTWORK""), a = sqr(G), b = sqr(G) }; cells[i] = c end
    local x, y = ((i - 1) % cols) * C, 3 * s + math.floor((i - 1) / cols) * H
    c.ic:ClearAllPoints(); c.ic:SetSize(36 * u, 36 * u); c.ic:SetPoint(""TOPLEFT"", G, ""TOPLEFT"", x + 2 * u, -(y + 2 * u))
    c.ic:SetTexture(sp.icon); c.ic:SetTexCoord(0.07, 0.93, 0.07, 0.93); c.ic:Show()
    c.a:ClearAllPoints(); c.a:SetSize(s, s); c.a:SetPoint(""TOPLEFT"", G, ""TOPLEFT"", x + 2 * u, -(y + 39 * u)); enc16(c.a, math.floor(sp.id / 65536)); c.a:Show()
    c.b:ClearAllPoints(); c.b:SetSize(s, s); c.b:SetPoint(""TOPLEFT"", G, ""TOPLEFT"", x + 2 * u + s, -(y + 39 * u)); enc16(c.b, sp.id); c.b:Show()
  end
  for i = #items + 1, #cells do cells[i].ic:Hide(); cells[i].a:Hide(); cells[i].b:Hide() end
  G:SetSize(cols * C, 3 * s + math.max(1, rows) * H)
  G:Show()
  C_Timer.After(20, function() G:Hide() end)
  print(""|cffb48cffNvs Hunting|r: "" .. #items .. "" ícones na tela por 20 s (o app guarda sozinho). /nvs icones de novo para esconder."")
end
SLASH_NVSHUNT1 = ""/nvs""
SlashCmdList[""NVSHUNT""] = function(msg)
  msg = (msg or """"):lower()
  if msg:find(""ico"") then if G:IsShown() then G:Hide() else showIcons() end
  else pcall(export); print(""|cffb48cffNvs Hunting|r: magias lidas. Dê /reload para o app ver a lista nova. /nvs icones = mostrar os ícones para o app."") end
end

-- 1.88: ícones automáticos. O app grava NvsNeed.lua com NvsNeedIcons = true enquanto faltar ícone de alguma magia;
-- aí, ao entrar/dar /reload, a grade aparece sozinha por 6 s (uma vez) e o app guarda os ícones — sem digitar nada.
local A = CreateFrame(""Frame"")
A:RegisterEvent(""PLAYER_ENTERING_WORLD"")
local autoDone = false
A:SetScript(""OnEvent"", function()
  if autoDone or not NvsNeedIcons then return end
  autoDone = true
  C_Timer.After(4, function()
    if G:IsShown() then return end
    pcall(showIcons)
    C_Timer.After(6, function() G:Hide() end)
  end)
end)
";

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
                    bool had = File.Exists(Path.Combine(target, "NvsBeacon.lua")) && File.ReadAllText(Path.Combine(target, "NvsBeacon.lua")) == Lua
                               && File.Exists(Path.Combine(target, "NvsBeacon.toc")) && File.ReadAllText(Path.Combine(target, "NvsBeacon.toc")) == Toc;
                    LastWowDir = dir;
                    if (!had) Write(target);
                    return had ? "ok:" + target : "novo:" + target;
                }
                catch { }
            }
            return "falhou:" + copy;
        }
        // 1.88: avisa o addon se faltam ícones (vale no próximo /reload): a grade aparece sozinha por 6 s ao entrar.
        public static void SetNeedIcons(bool need)
        {
            string txt = "NvsNeedIcons = " + (need ? "true" : "false") + "\n";
            foreach (var dir in WowDirs().Concat(new[] { LastWowDir }).Where(d => !string.IsNullOrEmpty(d)).Distinct())
            {
                try
                {
                    var p = Path.Combine(dir, "Interface", "AddOns", "NvsBeacon", "NvsNeed.lua");
                    if (!Directory.Exists(Path.GetDirectoryName(p))) continue;
                    if (!File.Exists(p) || File.ReadAllText(p) != txt) File.WriteAllText(p, txt);
                }
                catch { }
            }
        }

        static void Write(string dir)
        {
            Directory.CreateDirectory(dir);
            if (!File.Exists(Path.Combine(dir, "NvsNeed.lua"))) File.WriteAllText(Path.Combine(dir, "NvsNeed.lua"), "NvsNeedIcons = true\n");
            File.WriteAllText(Path.Combine(dir, "NvsBeacon.toc"), Toc);
            File.WriteAllText(Path.Combine(dir, "NvsBeacon.lua"), Lua);
        }
        public static string LastWowDir;
        public static string[] RunningWowDirs() { return WowDirs(); }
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
