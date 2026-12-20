-- WoW de mentira para o teste do addon: evento que o WoW Forever não tem dá erro, como no jogo. Chamado por Testes.cs (anota = guarda o resultado).
local known={PLAYER_LOGOUT=1,PLAYER_LOGIN=1,SPELLS_CHANGED=1,PLAYER_ENTERING_WORLD=1,BAG_UPDATE=1,PLAYER_REGEN_ENABLED=1,GET_ITEM_INFO_RECEIVED=1}
local frames={}
local M={} M.__index=function(t,k) if k=="RegisterEvent" then return function(s,e) if not known[e] then error('Attempt to register unknown event "'..e..'"') end; s.ev[e]=true end end
 if k=="SetScript" or k=="HookScript" then return function(s,n,f) s.sc[n]=f end end
 if k=="CreateTexture" or k=="CreateFontString" then return function() return CreateFrame() end end
 if k=="SetColorTexture" then return function(s,r,g,b) s.c={r*255,g*255,b*255} end end
 if k=="IsShown" then return function(s) return s.sh end end
 if k=="Show" then return function(s) s.sh=true end end
 if k=="Hide" then return function(s) s.sh=false end end
 if k=="SetText" then return function(s,t) s.tx=t; LASTTEXT=t end end
 if k=="GetStringWidth" or k=="GetStringHeight" or k=="GetID" then return function() return 10 end end
 if k=="GetEffectiveScale" then return function() return 1 end end
 if type(k)=="string" and (k:find("^Set") or k:find("^Clear") or k:find("^RegisterFor")) then return function() end end end
TEX={}
function CreateFrame(...) local f=setmetatable({ev={},sc={},sh=true},M); frames[#frames+1]=f; return f end
UIParent=CreateFrame(); ContainerFrameCombinedBags=CreateFrame(); ContainerFrameCombinedBags.sh=true; print=function() end
SlashCmdList={} C_Timer={After=function() end} function GetPhysicalScreenSize() return 1920,1080 end
function GetMoney() return 708264 end
function InCombatLockdown() return false end
-- bolsa: 20 flancos a 3p75c (branco), 7 lixos a 12p (cinza), item sem valor, item que dá erro, item ainda não carregado
local bag={[0]={ {itemID=1,stackCount=20,quality=1},{itemID=2,stackCount=7,quality=0},{itemID=3,stackCount=1,quality=1,hasNoValue=true} },[1]={ {itemID=4,stackCount=1,quality=1},{itemID=5,stackCount=2,quality=2} },[4]={ {itemID=2,stackCount=1,quality=0} } }
LOADED=false
C_Container={GetContainerNumSlots=function(b) return bag[b] and 6 or 0 end,GetContainerNumFreeSlots=function(b) return bag[b] and 3 or 0, 0 end,GetContainerItemInfo=function(b,s) return bag[b] and bag[b][s] end}
local price={[1]=375,[2]=1200,[3]=999}
C_Item={GetItemInfo=function(id) if id==4 then error("item estranho") end if id==5 and not LOADED then return nil end return "n","l",1,1,1,"","",1,"",1,price[id] or 50000 end}
-- acha os quadradinhos: as 12 primeiras texturas do farol
local ok,e=pcall(dofile,FILE)
anota("carregou", tostring(ok) .. (ok and "" or " " .. tostring(e))); anota("passo", NvsDiag and NvsDiag.step or "?")
local sqs={} local B=frames[0]
local function tick(n) for i=1,n do for _,f in ipairs(frames) do if f.sc.OnUpdate then f.sc.OnUpdate(f,0.3) end end end end
local function rd() local t={} for _,f in ipairs(frames) do if f.c then t[#t+1]=f.c end end
 local function v(i) local a,b=t[i],t[i+1]; return (a[1]*256+a[2])*65536+b[1]*256+b[2], a[3]==((a[1]*7+a[2]*13+101)%256) end
 if #t<12 then anota("ouro", "so "..#t.." quadradinhos"); return end
 local m,mo=v(7) local s,so=v(9) local j,jo=v(11); anota("ouro", string.format("%d", m)); anota("bolsa", string.format("%d", s)); anota("lixo", string.format("%d", j)); anota("conferencia", tostring(mo and so and jo))
 local q=t[13]; anota("espacos", q and string.format("%d de %d", q[2] + 0.5, q[1] + 0.5) or "sem o 13"); anota("espacos_conf", tostring(q ~= nil and math.floor(q[3] + 0.5) == ((math.floor(q[1] + 0.5) * 7 + math.floor(q[2] + 0.5) * 13 + 101) % 256))) end
tick(10); rd(); LOADED=true; tick(10); rd()
