local B = CreateFrame("Frame", "NvsBeaconFrame", UIParent)
B:SetFrameStrata("TOOLTIP")
B:SetFrameLevel(9999)
B:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
local sq = {}
for i = 1, 4 do sq[i] = B:CreateTexture(nil, "OVERLAY") end
local function setc(t, r, g, b) if t.SetColorTexture then t:SetColorTexture(r / 255, g / 255, b / 255, 1) else t:SetTexture(r / 255, g / 255, b / 255, 1) end end
local function layout()
  local u = 1
  if GetPhysicalScreenSize then local _, ph = GetPhysicalScreenSize(); if ph and ph > 0 then u = (768 / ph) / UIParent:GetEffectiveScale() end end
  local s = 6 * u
  B:SetSize(4 * s, s)
  for i = 1, 4 do sq[i]:ClearAllPoints(); sq[i]:SetSize(s, s); sq[i]:SetPoint("TOPLEFT", B, "TOPLEFT", (i - 1) * s, 0) end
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
B:SetScript("OnUpdate", function(self, el)
  acc = acc + el; lay = lay + el
  if lay > 2 then lay = 0; layout() end
  if acc < 0.05 then return end
  acc = 0
  local x, y
  if C_Map and C_Map.GetBestMapForUnit then
    local m = C_Map.GetBestMapForUnit("player")
    if m then local p = C_Map.GetPlayerMapPosition(m, "player"); if p then x, y = p.x, p.y end end
  elseif GetPlayerMapPosition then
    x, y = GetPlayerMapPosition("player")
  end
  if x == 0 and y == 0 then x, y = nil, nil end
  enc(sq[2], x); enc(sq[3], y)
  local f = GetPlayerFacing and GetPlayerFacing()
  enc(sq[4], f and (f / (2 * math.pi)) or nil)
end)
