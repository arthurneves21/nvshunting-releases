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
-- 4.49 (Regra 27): botões das barras como no print dele de 20/12: as magias com reagente (Evocar Súcubo, Criar Pedra...) mostram as almas (16);
-- 7 = a pedra (item, 1); 1 = magia sem reagente (0); 40 = macro. ACTERR = a API das barras dá erro (o resto do farol tem que continuar).
ACT={[1]={"spell",0,false},[3]={"spell",16,true},[7]={"item",1,true},[15]={"spell",16,true},[27]={"spell",16,true},[40]={"macro",3,false}}
ACTERR=false
function HasAction(a) if ACTERR then error("barra estranha") end return ACT[a]~=nil end
function GetActionInfo(a) local x=ACT[a]; if x then return x[1],a end end
SECRET=false
function GetActionCount(a) local x=ACT[a]; if SECRET and x then return setmetatable({},{__lt=function() error("attempt to compare local c (a secret number value)") end}) end return x and x[2] or 0 end
function IsConsumableAction(a) local x=ACT[a]; return x~=nil and x[3] end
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
-- 4.49 (Regra 27): almas no 14º e 15º quadradinhos (165 e o número; 90 e 255 menos o número), em cada situação
local function n8(x) return math.floor(x+0.5) end
local function cores() local t={} for _,f in ipairs(frames) do if f.c then t[#t+1]=f.c end end return t end
local function almas(k) local t=cores(); local p,q=t[14],t[15]
 if not (p and q) then anota(k,"sem o 14/15"); return end
 local a1,a2,a3,b1,b2,b3=n8(p[1]),n8(p[2]),n8(p[3]),n8(q[1]),n8(q[2]),n8(q[3])
 local bom=a1==165 and b1==90 and a2+b2==255 and a3==(a1*7+a2*13+101)%256 and b3==(b1*7+b2*13+101)%256
 anota(k, bom and tostring(a2) or string.format("errado %d,%d,%d %d,%d,%d",a1,a2,a3,b1,b2,b3)) end
local function ouro() local t=cores(); local a,b=t[7],t[8]; return string.format("%d",(n8(a[1])*256+n8(a[2]))*65536+n8(b[1])*256+n8(b[2])) end
local function diag() for _,e in ipairs(NvsDiag.errs) do if tostring(e):find("^almas:") then return "true" end end return "false" end
almas("almas")
ACT[3][2]=14; ACT[15][2]=15; tick(10); almas("almas_sem_maioria")
ACTERR=true; tick(10); almas("almas_erro"); anota("ouro_no_erro", ouro()); anota("almas_diag", diag())
ACTERR=false; ACT[3][2]=16; ACT[15][2]=16; tick(10); almas("almas_volta")
-- 4.51 (Regra 31): em luta o WoW Forever devolve o número como "secret number" e comparar dá erro — fica o último lido fora de luta
SECRET=true; ACT[3][2]=15; tick(10); almas("almas_em_luta")
SECRET=false; tick(10); almas("almas_depois_da_luta"); ACT[3][2]=16
ACT[3][2]=0; ACT[15][2]=0; ACT[27][2]=0; tick(10); almas("almas_zero")
ACT[3]=nil; ACT[15]=nil; ACT[27]=nil; tick(10); almas("almas_sem_botao")
