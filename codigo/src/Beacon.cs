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
"## Interface: 16001, 16002, 16003, 11508, 11509, 20505, 20506, 38000, 50500, 110207, 120000, 120001\r\n" +   // 3.05: 16001 = WoW: Forever 1.60.1 (sem ele o WoW achava o addon desatualizado e não carregava)
"## Title: NvsBeacon\r\n" +
"## Notes: Posição e direção para o Nvs Hunting (quadradinhos no canto da tela)\r\n" +
"## Version: 3\r\n" +
"## SavedVariables: NvsBeaconDB\r\n" +
"NvsNeed.lua\r\n" +
"NvsBeacon.lua\r\n";

        // 3.06: .toc próprio do WoW: Forever (o jogo usa NvsBeacon_Forever.toc antes do NvsBeacon.toc; Forever 1.60.1 = 16001)
        public static string TocForever { get { return Toc.Replace(Toc.Substring(0, Toc.IndexOf("\r\n")), "## Interface: 16001"); } }

        // 1.88: o .lua fica em addon/NvsBeacon.lua (fonte); aqui é a cópia embutida que o app instala.
        public const string Lua = @"-- 3.36: diagnóstico. Na pasta do WoW dele o NvsBeaconDB estava vazio (nil) e os quadradinhos nunca foram vistos:
-- algum erro sem aviso na tela. Guarda os erros do addon e por onde ele passou; ao dar /reload ou sair, vai para
-- NvsBeaconDB.diag (WTF\...\SavedVariables\NvsBeacon.lua) para o app/Claude lerem.
NvsDiag = { v = ""4.51"", errs = {}, step = ""inicio"" }
local function nvsErr(where, e) local t = NvsDiag.errs; if #t < 30 then t[#t + 1] = where .. "": "" .. tostring(e) end end
NvsErr = nvsErr
-- 4.42: evento que este WoW não conhece dá erro e para o arquivo inteiro — registra em pcall
local function nvsReg(f, ev) local ok, e = pcall(f.RegisterEvent, f, ev); if not ok then nvsErr(""evento "" .. ev, e) end end
do
  local prev = geterrorhandler and geterrorhandler()
  if seterrorhandler and prev then
    seterrorhandler(function(e, ...) if tostring(e):find(""NvsBeacon"") then nvsErr(""lua"", e) end return prev(e, ...) end)
  end
  local D = CreateFrame(""Frame"")
  D:RegisterEvent(""PLAYER_LOGOUT"")
  D:SetScript(""OnEvent"", function()
    NvsBeaconDB = NvsBeaconDB or {}
    local cf = {}
    for i = 1, 6 do local f = _G[""ContainerFrame"" .. i]; if f then cf[#cf + 1] = ""CF"" .. i .. "" id="" .. tostring(f.GetBagID and f:GetBagID() or f:GetID()) .. "" shown="" .. tostring(f:IsShown()) end end
    NvsDiag.frames = table.concat(cf, ""; "") .. "" | combined="" .. tostring(ContainerFrameCombinedBags ~= nil)
    NvsDiag.api = ""C_Container="" .. tostring(C_Container ~= nil) .. "" C_Item.GetItemInfo="" .. tostring(C_Item and C_Item.GetItemInfo ~= nil) .. "" GetSpellTabInfo="" .. tostring(GetSpellTabInfo ~= nil) .. "" C_SpellBook="" .. tostring(C_SpellBook ~= nil) .. "" C_Map="" .. tostring(C_Map ~= nil) .. "" build="" .. tostring(select(4, GetBuildInfo()))
    NvsBeaconDB.diag = NvsDiag
  end)
end
local B = CreateFrame(""Frame"", ""NvsBeaconFrame"", UIParent)
B:SetFrameStrata(""TOOLTIP"")
B:SetFrameLevel(9999)
B:SetPoint(""TOPLEFT"", UIParent, ""TOPLEFT"", 0, 0)
local sq = {}
-- 4.34: 12 quadradinhos — 1–5 como antes; 6 = marca ciano; 7–8 ouro que tenho; 9–10 quanto a bolsa vende no NPC; 11–12 só o lixo
-- (cada número em cobre, 32 bits em 2 quadradinhos de 16). Ficam em 0..90 px (com os 15), antes da régua do app (110+).
-- 4.45: 13 = espaços da bolsa (total no byte alto, livres no baixo) para o Status do Telegram
-- 4.49: 14 e 15 = almas (Regra 27): 165 no byte alto e o número no baixo; 90 e 255 menos o número (um confere o outro; 255 = não sei)
local NSQ = 15
for i = 1, NSQ do sq[i] = B:CreateTexture(nil, ""OVERLAY"") end
local function setc(t, r, g, b) if t.SetColorTexture then t:SetColorTexture(r / 255, g / 255, b / 255, 1) else t:SetTexture(r / 255, g / 255, b / 255, 1) end end
local function layout()
  local u = 1
  if GetPhysicalScreenSize then local _, ph = GetPhysicalScreenSize(); if ph and ph > 0 then u = (768 / ph) / UIParent:GetEffectiveScale() end end
  local s = 6 * u
  B:SetSize(NSQ * s, s)
  for i = 1, NSQ do sq[i]:ClearAllPoints(); sq[i]:SetSize(s, s); sq[i]:SetPoint(""TOPLEFT"", B, ""TOPLEFT"", (i - 1) * s, 0) end
end
local function enc(t, v)
  if not v then setc(t, 0, 0, 0) return end
  local n = math.floor(v * 65535 + 0.5)
  if n < 0 then n = 0 elseif n > 65535 then n = 65535 end
  local hi, lo = math.floor(n / 256), n % 256
  setc(t, hi, lo, (hi * 7 + lo * 13 + 101) % 256)
end
local function raw16(t, n)
  n = math.floor(n) % 65536
  local hi, lo = math.floor(n / 256), n % 256
  setc(t, hi, lo, (hi * 7 + lo * 13 + 101) % 256)
end
local function put32(a, b, v)
  if not v or v < 0 then setc(a, 0, 0, 0); setc(b, 0, 0, 0) return end
  v = math.floor(v) % 4294967296
  raw16(a, math.floor(v / 65536)); raw16(b, v % 65536)
end
NvsWallet = { sell = nil, junk = nil }   -- valor da bolsa: calculado lá embaixo (bagValue), quando a bolsa muda
layout()
setc(sq[1], 255, 0, 255)
setc(sq[6], 0, 255, 255)
NvsDiag.step = ""farol""
-- 4.49 (Regra 27, 20/12): quantas almas eu tenho = o número que o WoW desenha nos botões de MAGIA com reagente (Evocar Súcubo,
-- Criar Pedra de Vida...): o mesmo que o app tentava ler por imagem em cima do botão do pet, e que desde 19/12 a imagem não lê (o
-- rosto do ícone encosta no ""16""). Botão de item ou de macro fica de fora. Números diferentes: vale o que aparece em mais da metade
-- desses botões; nenhum botão assim, ou sem maioria = 255 (não sei: o app não inventa número). Conta 1 vez por segundo, em pcall.
local souls, soulErr = 255, false
local function soulShards()
  local cnt, n = {}, 0
  for a = 1, 120 do
    if HasAction(a) and GetActionInfo(a) == ""spell"" then
      local c = GetActionCount(a) or 0
      if IsConsumableAction(a) or c > 0 then cnt[c] = (cnt[c] or 0) + 1; n = n + 1 end
    end
  end
  for c, k in pairs(cnt) do if k * 2 > n then return math.max(0, math.min(254, math.floor(c))) end end
  return 255
end
local acc, lay, sAcc = 0, 0, 1
B:SetScript(""OnUpdate"", function(self, el)
  acc = acc + el; lay = lay + el; sAcc = sAcc + el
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
  -- 1.94: 5º quadradinho = itens que abrem na bolsa (+128 se a tecla de abrir está ligada) e espaços livres
  if NvsBag then enc(sq[5], (NvsBag.hi * 256 + NvsBag.lo) / 65535) else enc(sq[5], nil) end
  put32(sq[7], sq[8], GetMoney and GetMoney() or nil)
  put32(sq[9], sq[10], NvsWallet.sell); put32(sq[11], sq[12], NvsWallet.junk)
  if NvsWallet.tot then raw16(sq[13], NvsWallet.tot * 256 + NvsWallet.free) else setc(sq[13], 0, 0, 0) end
  if sAcc >= 1 then
    sAcc = 0
    local ok, v = pcall(soulShards)
    -- 4.51 (Regra 31, caçada de 20/12): em luta o WoW Forever devolve o número dos botões como secret number e a conta dá erro
    -- (diag: attempt to compare ... a secret number value). Fica o último número lido FORA de luta (almas só mudam com Drenar Alma,
    -- pedra e pet; o app lê de novo entre as lutas); nunca leu = 255.
    if ok then souls = v elseif not soulErr then soulErr = true; nvsErr(""almas"", v) end
  end
  raw16(sq[14], 165 * 256 + souls); raw16(sq[15], 90 * 256 + 255 - souls)
end)

local numSlots = (C_Container and C_Container.GetContainerNumSlots) or GetContainerNumSlots
-- 3.34: quanto a bolsa vale no vendedor (pedido de 09/12). Quadrinho escuro à esquerda da mochila quando ela está aberta:
-- total que o NPC paga por tudo + quanto disso é lixo (itens cinza).
NvsDiag.step = ""valor bolsa""
local V = CreateFrame(""Frame"", ""NvsBagValue"", UIParent, BackdropTemplateMixin and ""BackdropTemplate"" or nil)
V:SetFrameStrata(""HIGH""); V:Hide()
if V.SetBackdrop then V:SetBackdrop({ bgFile = ""Interface\\Tooltips\\UI-Tooltip-Background"", edgeFile = ""Interface\\Tooltips\\UI-Tooltip-Border"", edgeSize = 12, insets = { left = 3, right = 3, top = 3, bottom = 3 } }); V:SetBackdropColor(0, 0, 0, 0.85) end
local VT = V:CreateFontString(nil, ""OVERLAY"", ""GameFontHighlightSmall"")
VT:SetPoint(""TOPLEFT"", V, ""TOPLEFT"", 8, -7); VT:SetJustifyH(""LEFT"")
local itemInfo = (C_Item and C_Item.GetItemInfo) or GetItemInfo
local function coins(c)
  if GetCoinTextureString then local ok, s = pcall(GetCoinTextureString, c); if ok and s then return s end end
  local g, s, k = math.floor(c / 10000), math.floor(c / 100) % 100, c % 100
  local t = """"
  if g > 0 then t = g .. ""o "" end
  if g > 0 or s > 0 then t = t .. s .. ""p "" end
  return t .. k .. ""c""
end
-- 4.35: cada espaço em pcall — um item estranho não derruba a soma inteira (o 1º erro vai para o NvsDiag)
local slotErr = false
local function bagValue()
  local total, junk, missing = 0, 0, false
  for bag = 0, 4 do
    for slot = 1, (numSlots(bag) or 0) do
      local ok, v, j, miss = pcall(function()
      local id, count, quality, novalue
      if C_Container and C_Container.GetContainerItemInfo then
        local t = C_Container.GetContainerItemInfo(bag, slot)
        if t then id, count, quality, novalue = t.itemID, t.stackCount, t.quality, t.hasNoValue end
      else
        local _, c, _, q, _, _, link, _, nv, iid = GetContainerItemInfo(bag, slot)
        count, quality, novalue, id = c, q, nv, iid
        if not id and link then id = tonumber(link:match(""item:(%d+)"")) end
      end
      if id and not novalue then
        local price = select(11, itemInfo(id))
        if price == nil and GetItemInfo and itemInfo ~= GetItemInfo then price = select(11, GetItemInfo(id)) end
        if price == nil then return 0, 0, true end
        if type(price) == ""number"" and price > 0 then
          local v = price * (count or 1)
          return v, quality == 0 and v or 0, false
        end
      end
      return 0, 0, false
      end)
      if ok then total = total + (v or 0); junk = junk + (j or 0); if miss then missing = true end
      elseif not slotErr then slotErr = true; nvsErr(""bolsa "" .. bag .. "" "" .. slot, v) end
    end
  end
  return total, junk, missing
end
local function bagText()
  local total, junk = bagValue()
  local s = ""|cffb48cffNvs|r  Vende no NPC: "" .. coins(total)
  if junk > 0 then s = s .. ""\n|cff9d9d9dsó o lixo (cinza):|r "" .. coins(junk) end
  return s
end
local vAcc, vDirty, vAnchor = 0, true, nil
-- 3.35: 1ª versão (3.34) não apareceu no jogo dele: a mochila pode não ter GetID 0 no cliente do Forever.
-- Agora: mochila (GetBagID/GetID = 0) > qualquer bolsa aberta > mochila aberta sem quadro conhecido (canto de baixo à direita).
local function bagFrame()
  if ContainerFrameCombinedBags and ContainerFrameCombinedBags:IsShown() then return ContainerFrameCombinedBags end
  local any
  for i = 1, (NUM_CONTAINER_FRAMES or 13) do
    local f = _G[""ContainerFrame"" .. i]
    if f and f:IsShown() then
      local id = (f.GetBagID and f:GetBagID()) or f:GetID()
      if id == 0 then return f end
      any = any or f
    end
  end
  if any then return any end
  if IsBagOpen and IsBagOpen(0) then return UIParent end
end
V.D = CreateFrame(""Frame"")
nvsReg(V.D, ""BAG_UPDATE""); nvsReg(V.D, ""GET_ITEM_INFO_RECEIVED""); nvsReg(V.D, ""PLAYER_ENTERING_WORLD"")
local wDirty, wAcc = true, 0
V.D:SetScript(""OnEvent"", function() vDirty = true; wDirty = true end)
-- 4.34: o valor da bolsa vai para o farol (quadradinhos 9–12) mesmo com a bolsa fechada; item que o WoW ainda não
-- carregou (preço nil) faz recalcular quando GET_ITEM_INFO_RECEIVED chegar
-- 4.45: espaços da bolsa (livres e total, só bolsas normais) para o 13º quadradinho. Fica aqui em cima porque a contagem antiga
-- (scanBags, mais abaixo) está na parte desligada desde a 4.42 e nunca chegou ao app.
local numFreeW = (C_Container and C_Container.GetContainerNumFreeSlots) or GetContainerNumFreeSlots
local function bagSlots()
  local fr, tot = 0, 0
  for bag = 0, 4 do
    local f, kind = numFreeW(bag)
    if f and (kind == nil or kind == 0) then fr = fr + f; tot = tot + (numSlots(bag) or 0) end
  end
  if tot > 255 then tot = 255 end
  if fr > tot then fr = tot end
  NvsWallet.free = fr; NvsWallet.tot = tot
end
local function wTick()
  local oks, es = pcall(bagSlots); if not oks then nvsErr(""espacos"", es) end
  local total, junk, missing = bagValue()
  NvsWallet.sell = total; NvsWallet.junk = junk
  if missing then wDirty = true end
end
local vErr = false
local function vTick()
  local bf = bagFrame()
  if not bf then V:Hide(); vAnchor = nil; return end
  if vAnchor ~= bf then
    vAnchor = bf; V:ClearAllPoints()
    if bf == UIParent then V:SetPoint(""BOTTOMRIGHT"", UIParent, ""BOTTOMRIGHT"", -260, 140)
    else V:SetPoint(""TOPRIGHT"", bf, ""TOPLEFT"", -2, -4) end
  end
  if vDirty or not V:IsShown() then
    vDirty = false
    local ok, s = pcall(bagText)
    if ok then VT:SetText(s); V:SetSize(VT:GetStringWidth() + 16, VT:GetStringHeight() + 14) else nvsErr(""bagText"", s) end
  end
  V:Show()
end
V.D:SetScript(""OnUpdate"", function(_, el)
  wAcc = wAcc + el
  if wDirty and wAcc >= 1 then
    wAcc = 0; wDirty = false
    local okw, ew = pcall(wTick)
    if not okw then nvsErr(""carteira"", ew) end
  end
  vAcc = vAcc + el
  if vAcc < 0.25 then return end
  vAcc = 0
  local ok, e = pcall(vTick)
  if not ok then nvsErr(""bolsa"", e) end
  if not ok and not vErr then vErr = true; print(""|cffb48cffNvs Hunting|r: erro no valor da bolsa: "" .. tostring(e)) end
end)
NvsBagText = bagText
NvsDiag.step = ""fim""

-- 4.42 (20/12): daqui para baixo (lista de magias, ícones, abrir itens da bolsa) NUNCA carregou no WoW Forever: o RegisterEvent de
-- LEARNED_SPELL_IN_TAB, que não existe nele, parava o arquivo ali (Logs\General.log) — e a bolsa, que vinha depois, junto. A bolsa subiu
-- para cima; o resto continua desligado como sempre esteve (a lista de magias mexe nas teclas do bot) até ele pedir: NvsExtras = true.
if not NvsExtras then return end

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
NvsDiag.step = ""magias""
local E = CreateFrame(""Frame"")
E:RegisterEvent(""PLAYER_LOGIN"")
E:RegisterEvent(""SPELLS_CHANGED"")
nvsReg(E, ""LEARNED_SPELL_IN_TAB"")
local pend = false
E:SetScript(""OnEvent"", function()
  if pend then return end
  pend = true
  C_Timer.After(2, function() pend = false; local ok, e = pcall(export); if not ok then nvsErr(""export"", e) end end)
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
  elseif msg:find(""bols"") or msg:find(""bag"") or msg:find(""vend"") then
    if NvsBagText then local ok, t = pcall(NvsBagText); if ok then print((t:gsub(""\n"", "" · ""))) end end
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

-- 1.94: abrir itens da bolsa (mariscos, bolsinhas, caixas de saque…): pedido de 07/12 ""para não lotar a bag"".
-- O WoW só deixa usar item com tecla apertada, então o addon deixa um botão seguro pronto com ""/use bolsa espaço""
-- do próximo item que abre, ligado na tecla que o app grava em NvsNeed.lua (NvsOpenKey). O app aperta essa tecla
-- fora de luta e vê no 5º quadradinho quantos ainda faltam. Item trancado (cofre) fica de fora.
NvsDiag.step = ""abrir bolsa""
NvsBag = { hi = 0, lo = 0 }
local O = CreateFrame(""Button"", ""NvsBeaconOpen"", UIParent, ""SecureActionButtonTemplate"")
O:SetAttribute(""type"", ""macro""); O:SetAttribute(""macrotext"", """")
O:RegisterForClicks(""AnyUp"", ""AnyDown"")
local tip = CreateFrame(""GameTooltip"", ""NvsBeaconTip"", nil, ""GameTooltipTemplate"")
local numFree = (C_Container and C_Container.GetContainerNumFreeSlots) or GetContainerNumFreeSlots
local function slotInfo(bag, slot)
  if C_Container and C_Container.GetContainerItemInfo then
    local t = C_Container.GetContainerItemInfo(bag, slot)
    if t then return true, t.hasLoot end
    return false
  end
  local tex, _, _, _, _, lootable = GetContainerItemInfo(bag, slot)
  return tex ~= nil, lootable
end
local function openable(bag, slot)
  local has, loot = slotInfo(bag, slot)
  if not has then return false end
  local can = loot and true or false
  tip:SetOwner(UIParent, ""ANCHOR_NONE""); tip:ClearLines(); tip:SetBagItem(bag, slot)
  for i = 1, tip:NumLines() do
    local l = _G[""NvsBeaconTipTextLeft"" .. i]
    local t = l and l:GetText()
    if t then
      if ITEM_OPENABLE and t == ITEM_OPENABLE then can = true end
      if LOCKED and t == LOCKED then can = false; break end
    end
  end
  tip:Hide()
  return can
end
local bound = false
local function scanBags()
  local n, free, first = 0, 0, nil
  for bag = 0, 4 do
    local fr, kind = numFree(bag)
    if fr and (kind == nil or kind == 0) then free = free + fr end   -- bolsa de almas/munição não conta
    for slot = 1, (numSlots(bag) or 0) do
      if openable(bag, slot) then n = n + 1; if not first then first = bag .. "" "" .. slot end end
    end
  end
  if n > 127 then n = 127 end
  if free > 255 then free = 255 end
  NvsBag.hi = n + (bound and 128 or 0); NvsBag.lo = free
  if not InCombatLockdown() then O:SetAttribute(""macrotext"", first and (""/use "" .. first) or """") end
end
local function bindKey()
  if InCombatLockdown() then return end
  ClearOverrideBindings(O)
  bound = false
  if NvsOpenKey and NvsOpenKey ~= """" then SetOverrideBindingClick(O, true, NvsOpenKey, ""NvsBeaconOpen""); bound = true end
end
local K = CreateFrame(""Frame"")
K:RegisterEvent(""PLAYER_ENTERING_WORLD"")
K:RegisterEvent(""BAG_UPDATE"")
K:RegisterEvent(""PLAYER_REGEN_ENABLED"")
local scanPend = false
K:SetScript(""OnEvent"", function(_, ev)
  if ev == ""PLAYER_ENTERING_WORLD"" or ev == ""PLAYER_REGEN_ENABLED"" then pcall(bindKey) end
  if scanPend then return end
  scanPend = true
  C_Timer.After(0.3, function() scanPend = false; local ok, e = pcall(scanBags); if not ok then nvsErr(""scanBags"", e) end end)
end)
NvsDiag.step = ""fim""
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
            double x = 0, y = 0, fa = 0;
            bool okX = false, okY = false, okF = false;
            // 3.57: bug de 10/12 23:51 ("não soube ler onde estava") — a janela do Nvs Hunting no canto de cima à esquerda cobria os
            // quadradinhos a partir da linha 2 (só as linhas 0–1 apareciam); a leitura era só no meio (linha 3) → "cores alteradas".
            // Agora tenta cada linha do quadradinho (meio primeiro) e usa a 1ª em que X e Y passam no conferidor.
            for (int k = 0; k < w && !(okX && okY); k++)
            {
                int yy = k == 0 ? cy : (k <= cy ? cy - k : k);
                if (yy < 0 || yy >= w || yy >= f.H) continue;
                okX = Dec(f.Get(w + w / 2, yy), out x); okY = Dec(f.Get(2 * w + w / 2, yy), out y); okF = Dec(f.Get(3 * w + w / 2, yy), out fa);
            }
            if (okF) facingDeg = fa * 360.0;
            // 1.94: 5º quadradinho (addon novo) = itens que abrem na bolsa (+128 = tecla de abrir ligada) e espaços livres
            int hi5, lo5;
            if (DecRaw(f.Get(4 * w + w / 2, cy), out hi5, out lo5)) { OpenCount = hi5 & 127; OpenBound = (hi5 & 128) != 0; FreeSlots = lo5; BagAt = DateTime.Now; }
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

        public static int OpenCount = -1, FreeSlots = -1;
        public static bool OpenBound;
        public static DateTime BagAt = DateTime.MinValue;
        public static bool BagKnown { get { return (DateTime.Now - BagAt).TotalSeconds < 10; } }
        // 4.34 (pedido de 20/12: o ouro que tenho + quanto a bolsa vende no NPC): addon novo pinta depois do 5º quadradinho uma
        // marca ciano e 6 quadradinhos — ouro, valor da bolsa no vendedor e só o lixo, em cobre (32 bits = 2 de 16). Addon velho
        // (sem a marca) ou janela por cima = não mexe no último valor lido.
        public static long Money = -1, BagSell = -1, BagJunk = -1;
        public static DateTime WalletAt = DateTime.MinValue, BagSellAt = DateTime.MinValue;
        // 4.46: total e livres num número só (total × 256 + livres): o Status e a leitura de 5 em 5 s rodam em fios diferentes e não podem misturar duas leituras
        public static int BagSlotsRaw = -1; public static DateTime BagSlotsAt = DateTime.MinValue;
        public static int BagTotal { get { int r = BagSlotsRaw; return r < 0 ? -1 : r / 256; } }
        public static int BagFree { get { int r = BagSlotsRaw; return r < 0 ? -1 : r % 256; } }
        // 4.49 (Regra 27): almas pelo 14º e 15º quadradinhos (o addon conta o número dos botões de magia com reagente). O 14º traz 165 e o
        // número; o 15º, 90 e 255 menos o número: só vale com os dois certos — com o addon antigo ali fica o mundo do jogo, e uma cor
        // qualquer não pode virar número de almas (o bot passaria do máximo que ele escolheu). -2 = sem leitura (addon antigo, algo
        // cobrindo), -1 = o addon não sabe (nenhum botão de magia com reagente, ou números sem maioria), 0..254 = quantas almas.
        public const int SoulTagA = 165, SoulTagB = 90;
        public static int Souls(Frame f)
        {
            if (f == null || f.W < 100 || f.H < 10 || !Magenta(f.Get(1, 1))) return -2;
            int w = 1;
            while (w < 40 && Magenta(f.Get(w, 1))) w++;
            if (w < 3 || 15 * w >= f.W) return -2;
            int cy = Math.Max(1, w / 2);
            int[] xo = { w / 2, Math.Max(1, w / 4), Math.Min(w - 2, w - w / 4) };
            for (int k = 0; k < w; k++)
            {
                int yy = k == 0 ? cy : (k <= cy ? cy - k : k);
                if (yy < 0 || yy >= w || yy >= f.H) continue;
                foreach (int ox in xo)
                {
                    int c6 = f.Get(5 * w + ox, yy);
                    if (!(Frame.R(c6) < 25 && Frame.G(c6) > 235 && Frame.B(c6) > 235)) continue;   // marca ciano: farol novo e inteiro nesta linha
                    int h1, n, h2, m;
                    if (!DecRaw(f.Get(13 * w + ox, yy), out h1, out n) || !DecRaw(f.Get(14 * w + ox, yy), out h2, out m)) continue;
                    if (h1 != SoulTagA || h2 != SoulTagB || n + m != 255) continue;
                    return n == 255 ? -1 : n;
                }
            }
            return -2;
        }
        // 4.35: por que a última leitura não deu (vai no Status do Telegram quando o ouro não aparece)
        public static string WalletWhy = "o app ainda não olhou o canto da tela do WoW";
        public static bool OldAddon { get { return WalletWhy == OldAddonWhy; } }
        public const string OldAddonWhy = "o WoW ainda está com o addon NvsBeacon antigo — digite /reload no chat do WoW";
        static DateTime walletTry = DateTime.MinValue;
        // lê só a carteira (no laço do bot, no máx. 1 vez a cada 2 s; fora dele, quando o Status pede)
        public static bool PeekWallet(Frame f, bool force = false)
        {
            if (!force && (DateTime.Now - walletTry).TotalSeconds < 2) return false;
            walletTry = DateTime.Now;
            if (f == null || f.W < 100) { WalletWhy = "não consegui ver a janela do WoW (minimizada?)"; return false; }
            if (!Magenta(f.Get(1, 1))) { WalletWhy = "não vejo o farol do NvsBeacon no canto de cima à esquerda do WoW (outra janela por cima?)"; return false; }
            int w = 1;
            while (w < 40 && Magenta(f.Get(w, 1))) w++;
            if (w < 3) return false;
            return ReadWallet(f, w, Math.Max(1, w / 2));
        }
        // 4.37 (20/12: "dei reload por mil" e nada): a 4.34–4.36 liam só a linha do meio e o centro de cada quadradinho. Na 3.57 algo
        // cobria o farol a partir da 2ª linha e a posição só voltou a funcionar lendo linha por linha — o ouro herdou o defeito.
        // Agora tenta cada linha (e 3 pontos na largura do quadradinho) e usa a 1ª em que a marca e o ouro fecham.
        static bool ReadWallet(Frame f, int w, int cy)
        {
            if (13 * w >= f.W) return false;
            LastDump = Dump(f, w);
            bool sawCyan = false;
            int[] xo = { w / 2, Math.Max(1, w / 4), Math.Min(w - 2, w - w / 4) };
            for (int k = 0; k < w; k++)
            {
                int yy = k == 0 ? cy : (k <= cy ? cy - k : k);
                if (yy < 0 || yy >= w || yy >= f.H) continue;
                foreach (int ox in xo)
                {
                    int c6 = f.Get(5 * w + ox, yy);
                    if (!(Frame.R(c6) < 25 && Frame.G(c6) > 235 && Frame.B(c6) > 235)) continue;
                    sawCyan = true;
                    long money, sell, junk;
                    if (!Dec32(f, w, 6, ox, yy, out money)) continue;
                    Money = money; WalletAt = DateTime.Now; WalletWhy = null;
                    // 4.35: a bolsa vai à parte — se a soma dela falhar no addon, o ouro continua chegando
                    if (Dec32(f, w, 8, ox, yy, out sell) && Dec32(f, w, 10, ox, yy, out junk) && junk <= sell) { BagSell = sell; BagJunk = junk; BagSellAt = DateTime.Now; }
                    // 4.45: 13º quadradinho = espaços da bolsa (total, livres). Addon antigo não pinta ele: exige total ≥ 4 e livres ≤ total
                    int st, sf;
                    if (DecRaw(f.Get(12 * w + ox, yy), out st, out sf) && st >= 4 && sf <= st) { BagSlotsRaw = st * 256 + sf; BagSlotsAt = DateTime.Now; }
                    return true;
                }
            }
            // sem a marca: addon antigo — a não ser que o WoW já tenha rodado o novo (NvsBeaconDB.diag), aí algo cobre o canto
            if (!sawCyan)
            {
                string ran = RanVersion();
                WalletWhy = ran != null && string.CompareOrdinal(ran, "4.34") >= 0
                    ? "o WoW roda o addon novo (v" + ran + "), mas os quadradinhos do ouro não aparecem no canto de cima à esquerda — algo cobre essa área?"
                    : OldAddonWhy;
            }
            else WalletWhy = "vejo a marca do ouro, mas as cores do número chegam alteradas (Gamma/brilho do WoW fora do padrão?)";
            return false;
        }
        // cores do farol (meio de cada quadradinho, linhas 1 e do meio) — vai no Status quando o ouro não aparece
        public static string LastDump;
        static string Dump(Frame f, int w)
        {
            var sb = new System.Text.StringBuilder("q=" + w + "px");
            int cy = Math.Max(1, w / 2);
            for (int i = 0; i < 15; i++)   // 4.49: 15 com as almas
            {
                int c = f.Get(i * w + w / 2, cy), c1 = f.Get(i * w + w / 2, 1);
                sb.Append(i == 0 ? " " : " ").Append((i + 1) + ":" + (c & 0xFFFFFF).ToString("X6"));
                if ((c & 0xFFFFFF) != (c1 & 0xFFFFFF)) sb.Append("/" + (c1 & 0xFFFFFF).ToString("X6"));
            }
            return sb.ToString();
        }
        // versão do addon que o WoW rodou no último /reload ou saída (lida do SavedVariables no máx. 1 vez por minuto)
        static DateTime ranAt = DateTime.MinValue; static string ranVer;
        public static string RanVersion()
        {
            if ((DateTime.Now - ranAt).TotalSeconds < 60) return ranVer;
            ranAt = DateTime.Now; DiagVersion = null;
            try { DiagErrors(); } catch { }
            ranVer = DiagVersion; return ranVer;
        }
        // quadradinhos i e i+1 (contando do 0) = 16 bits altos e baixos
        static bool Dec32(Frame f, int w, int i, int ox, int yy, out long v)
        {
            int h1, l1, h2, l2; v = -1;
            if (!DecRaw(f.Get(i * w + ox, yy), out h1, out l1) || !DecRaw(f.Get((i + 1) * w + ox, yy), out h2, out l2)) return false;
            v = ((long)(h1 * 256 + l1) << 16) | (long)(h2 * 256 + l2);
            return true;
        }
        static bool DecRaw(int c, out int hi, out int lo)
        {
            hi = Frame.R(c); lo = Frame.G(c);
            int want = (hi * 7 + lo * 13 + 101) % 256, chk = Frame.B(c);
            int d = Math.Abs(chk - want); d = Math.Min(d, 256 - d);
            return d <= 3;
        }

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

        // 4.35: erros que o addon guardou no NvsBeaconDB.diag (o WoW grava ao dar /reload ou sair) — vão para o Ao vivo
        public static string[] DiagErrors()
        {
            var r = new System.Collections.Generic.List<string>();
            foreach (var dir in WowDirs().Concat(new[] { LastWowDir }).Where(d => !string.IsNullOrEmpty(d)).Distinct())
            {
                try
                {
                    var acc = Path.Combine(dir, "WTF", "Account");
                    if (!Directory.Exists(acc)) continue;
                    foreach (var sv in Directory.GetFiles(acc, "NvsBeacon.lua", SearchOption.AllDirectories))
                    {
                        if (!sv.Replace('/', '\\').Contains("\\SavedVariables\\")) continue;
                        string t = File.ReadAllText(sv);
                        int i = t.IndexOf("[\"errs\"]");
                        if (i < 0) continue;
                        int a = t.IndexOf('{', i), b = a < 0 ? -1 : t.IndexOf('}', a);
                        if (a < 0 || b < 0) continue;
                        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t.Substring(a, b - a), "\"((?:[^\"\\\\]|\\\\.)*)\""))
                            if (r.Count < 10) r.Add(m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\n", " ").Replace("\\\\", "\\"));
                        int v = t.IndexOf("[\"v\"]");
                        if (v >= 0) { var mv = System.Text.RegularExpressions.Regex.Match(t.Substring(v), "\"([0-9.]+)\""); if (mv.Success) DiagVersion = mv.Groups[1].Value; }
                    }
                }
                catch { }
            }
            return r.ToArray();
        }
        public static string DiagVersion;
        // 4.36: o que está gravado na pasta do WoW (versão do NvsBeacon.lua e quando foi gravado) — para saber se o problema é
        // o arquivo (não foi gravado) ou o WoW (não recarregou)
        public static string InstalledInfo()
        {
            foreach (var dir in WowDirs().Concat(new[] { LastWowDir }).Where(d => !string.IsNullOrEmpty(d)).Distinct())
            {
                try
                {
                    var f = Path.Combine(dir, "Interface", "AddOns", "NvsBeacon", "NvsBeacon.lua");
                    if (!File.Exists(f)) return "não há NvsBeacon.lua em " + Path.GetDirectoryName(f);
                    var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(f), "NvsDiag = \\{ v = \"([0-9.]+)\"");
                    return "na pasta do WoW está o addon v" + (m.Success ? m.Groups[1].Value : "?") + " (gravado " + File.GetLastWriteTime(f).ToString("dd/MM HH:mm") + ")"
                        + (File.ReadAllText(f) == Lua ? ", igual ao deste app" : ", DIFERENTE do deste app");
                }
                catch (Exception e) { return "não consegui ler a pasta do addon (" + e.Message + ")"; }
            }
            return "não achei a pasta do WoW aberto";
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
                               && File.Exists(Path.Combine(target, "NvsBeacon.toc")) && File.ReadAllText(Path.Combine(target, "NvsBeacon.toc")) == Toc
                               && File.Exists(Path.Combine(target, "NvsBeacon_Forever.toc")) && File.ReadAllText(Path.Combine(target, "NvsBeacon_Forever.toc")) == TocForever;
                    LastWowDir = dir;
                    if (!had) Write(target);
                    return had ? "ok:" + target : "novo:" + target;
                }
                catch { }
            }
            return "falhou:" + copy;
        }
        // 1.88: avisa o addon se faltam ícones (vale no próximo /reload): a grade aparece sozinha por 6 s ao entrar.
        static bool needIcons = true;
        static string openKey = "";
        public static void SetNeedIcons(bool need) { needIcons = need; WriteNeed(); }
        // 1.94: tecla de "abrir o próximo item da bolsa" (formato do app, ex. CTRL+F12 → no WoW CTRL-F12). Vale no próximo /reload.
        public static void SetOpenKey(string appKey) { openKey = WowKey(appKey); WriteNeed(); }
        public static string WowKey(string appKey)
        {
            var parts = (appKey ?? "").ToUpperInvariant().Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
            if (parts.Count == 0) return "";
            string key = parts[parts.Count - 1];
            if (key.StartsWith("NUM") && key.Length == 4 && char.IsDigit(key[3])) key = "NUMPAD" + key[3];
            string pre = (parts.Contains("ALT") ? "ALT-" : "") + (parts.Contains("CTRL") ? "CTRL-" : "") + (parts.Contains("SHIFT") ? "SHIFT-" : "");
            return pre + key;
        }
        static string NeedText()
        {
            return "NvsNeedIcons = " + (needIcons ? "true" : "false") + "\n" + "NvsOpenKey = \"" + openKey.Replace("\\", "").Replace("\"", "") + "\"\n";
        }
        static void WriteNeed()
        {
            string txt = NeedText();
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
            File.WriteAllText(Path.Combine(dir, "NvsNeed.lua"), NeedText());
            File.WriteAllText(Path.Combine(dir, "NvsBeacon.toc"), Toc);
            File.WriteAllText(Path.Combine(dir, "NvsBeacon_Forever.toc"), TocForever);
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
                        if (!Wow.IsGame(p.ProcessName)) continue;   // 4.41: sem o WowVoiceProxy (pasta Utils)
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
