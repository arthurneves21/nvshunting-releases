# HANDOFF — Nvs Hunting (v1.42, 2026-11-30)

## Pedido do usuário (Arthur), resumido fiel
App de um único `.exe` (abre como administrador) que **lê a tela** do **WoW Forever** (o usuário confirmou em 28/11; cliente pt-BR,
1920x1080) e caça mobs do jeito que ele faz:
- Personagem: Bruxo nível 17 "Nvs Art", pet voidwalker **Kragzazt**. Zona: Floresta de Pinhaprata
  (Atracadouro da Maré do Norte), mobs **Glutão Lunafúria** (e Almanegra Lunafúria ao redor).
- Ataque: **3** (instantâneo, aplica debuff), depois **2** (pedido em 28/11; ícone vermelho/laranja, slot 2 da barra principal; se tem cast é desconhecido), e por fim **1** (varinha em loop — apertar de novo DESLIGA). Config `KeyOpener=3,2`.
- **Só atacar quem bate nele ou no pet** (pedido explícito, depois de o bot puxar mobs à toa). Não andar no meio dos mobs.
- Loot: corpo com brilho dourado, "botão direito pega". Saque automático LIGADO no WoW.
- Buff (ícone acima do minimapa com timer em min) sempre ativo: quando acabar, botão direito no mesmo ícone na barra.
- Pet morto (frame do Kragzazt some): botão direito no ícone de invocar e esperar o cast.
- **Nada interrompe luta/loot**: buff e pet só com o personagem parado.
- App: Iniciar/Pausar/Parar, contador de EXP, mobs mortos, tempo (pausa junto), "Ao vivo", fixar no topo, pequeno e bonito.
- Entregas: sempre **.zip com só o .exe dentro** (o chat dele não baixa .exe solto).
- Teclas do WoW DELE: **W frente, S trás, Q gira esquerda, E gira direita, A/D andam de lado**,
  F = "Interagir com alvo", G = "Selecionar último inimigo" (padrão, ele não confirmou), TAB = próximo inimigo.

## Arquitetura
C# 5 / .NET Framework 4.x, WinForms, sem dependências. Um processo, thread do bot separada da UI.

| Arquivo | O que tem |
|---|---|
| `src/Vision.cs` | `Frame` (captura em memória, coordenadas de referência 1920x1080 com âncoras Left/Center/Right), classe `Ref` com TODAS as posições medidas, detecção de nameplates vermelhas (alvo = borda amarela), barras de vida (player/alvo/pet), faixa de combate, debuff do alvo, texto vermelho de erro, NCC de ícones (buff). |
| `src/Bot.cs` | Máquina de estados: Run → Init → laço (alvo hostil? atacando nós? Idle: loot pendente → voltar ao ponto → pet → buff). Luta, loot, giro, diário de movimento, gravação de sessão, F6/F7/F8. |
| `src/Ocr.cs` | OCR nativo do Windows (`Windows.Media.Ocr`) via reflexão WinRT; leitura de coordenadas, linhas de EXP (roxo/azul), linhas de loot (amarelo), mensagem de erro (vermelho). |
| `src/Native.cs` | SendInput (scancode; setas como teclas estendidas), captura de tela, janela do WoW (processo começa com "Wow"). |
| `src/Config.cs` | `%APPDATA%\NvsHunting\config.ini` (+ `buff_icon.png` marcado com F7). |
| `src/Remote.cs` | Página para o celular (mesmo Wi-Fi): HttpListener na porta 8090, código `?k=` (RemoteCode no config), regra no Firewall só para redes privadas/domínio via netsh, `/status` (JSON), `/tela.jpg` (tela do WoW 960 px). Só leitura. |
| `src/Updater.cs` | Atualização automática: lê `version.txt` e baixa `NvsHunting.exe` de `raw.githubusercontent.com/<UpdateRepo>/main/` (padrão `arthurneves21/nvshunting-releases`, repo público SÓ de versões — criado pelo usuário em 29/11; v1.20 publicada lá, raw conferido); troca o .exe (renomeia o em uso para `.exe.old`) e reabre com `--depois-de-atualizar` (espera o mutex). Só troca com o bot parado. |
| `src/Notify.cs` | Discord: webhook do usuário; uma mensagem de status editada a cada 20 s, com tela a cada 60 s (multipart, `attachment://tela.jpg`). WhatsApp: CallMeBot (`api.callmebot.com/whatsapp.php?phone=&text=&apikey=`), só texto. Avisos: morte, parada por erro, `IdleAlertMin` (30) sem kill/loot rodando. |
| `src/MainForm.cs` | UI escura 300x500, abas Ao vivo/Ajustes, atalhos globais F6–F10 (com fallback por GetAsyncKeyState). |

Build: `build.cmd` (Windows, csc do .NET Framework — sem instalar nada) ou `build.sh` (Linux: mono `mcs` + `windres`).
`dist/NvsHunting.exe` = build da v1.20 (sha256 fc858c534ea8f06ea068e595350b06329ceebbdef5d24fb8dc0ad3e568377019, feito com build.sh).

## Fatos MEDIDOS (nos vídeos/prints do usuário, 1920x1080)
- Posições em `Ref` (Vision.cs): barras player (714–831, y860), alvo (908–1025, y777), pet (1086–1153, y919);
  faixa do nome do player fica vermelha piscando em combate (y846–852); debuff do alvo em (905–927, 801–822);
  barra de ações principal: centro do slot 1 em (770,721), passo 33 px; barra de cima (7 ícones) em (824,681).
  Ícone do buff na barra = slot 6 da barra de cima (989,681) — NCC ~0,45–0,55, margem baixa (por isso F7 existe).
  Coordenadas sob o minimapa (1765–1850, 211–230); chat "Saque / Negociar" (1445–1780, 840–1058).
- Nameplate inimiga: vermelho puro, ~124 px de largura, altura 8–12, borda cinza acima, nome claro acima; alvo = borda amarela embaixo.
  Detector testado em ~200 quadros de 7 vídeos (sem falsos positivos depois dos filtros de borda e texto).
- AO VIVO no PC dele: captura funciona, OCR do Windows funciona (leu coordenadas 44.9, 32.4 e "+47 EXP", "+61 EXP"),
  nameplates detectadas ("placas vistas: 1" no print F6), barras e combate funcionam, buff renova, kills contam.
- Erros do WoW vistos (vermelho, topo): "O feitiço ainda não está pronto.", "Fora de alcance.", "O alvo precisa estar à sua frente."
- Corpos dos Glutões no chão escuro têm a mesma cor do chão (~30); o brilho do loot NÃO aparece no vídeo → detectar corpo por imagem não é confiável.

## SUPOSIÇÕES (não confirmadas)
- Giro do teclado: padrão 180°/s (`TurnDegPerSec`). Desde a v1.15 é MEDIDO uma vez por dia pelo minimapa (que gira com o personagem) — ainda não visto rodando no PC dele.
- G = "Selecionar último inimigo" seleciona o corpo do mob morto (o wiki diz isso de "último alvo"; não confirmado no WoW Forever).
- `/console SoftTargetInteract 3` faz o F pegar corpo sem seleção (pedimos para ele rodar; não confirmado).
- "Mensagem vermelha some por 1,5 s = de frente" (FacingOk) — depende do tempo que o WoW mantém a mensagem.
- Checagem de alcance pela cor do ícone do 3 (`RangeTintDrop`) nunca foi calibrada (nenhum caso fora de alcance com ícone visível gravado).

## Histórico de versões (o que cada uma corrigiu)
1.0 primeira; 1.1 F7/F8 sem modo; 1.2 3 confere debuff + GCD, volta pelo diário em vez de coordenadas (coordenadas 0,1 fizeram ele correr para o meio dos mobs e morrer), loot pela tecla de interação;
1.3 só ataca quem bate (pet perdendo vida), F6 print; 1.4 loot em 3 etapas; 1.5 gravação de sessão; 1.6 virar de frente + pet "atacado" obsoleto pós-kill;
1.7 mob machucado perto = brigando com pet (clica na barra), loot gira para a esquerda primeiro; 1.8 nunca ataca mob 100% se ninguém está apanhando, G+F no loot;
1.9 setas (errado); 1.10 Q/E; 1.11 lê o texto do erro; 1.12 clique direito para alinhar com a câmera (NÃO funcionou — removido na 1.14);
1.13 "Fora de alcance" em mob intacto → larga; 1.14 FixFacing: gira Q/E em 180/90/-90/45/-45/135/-135 até a mensagem sumir;
1.15 erro passageiro não para mais o bot (para só com 5 erros em 1 min), mede o giro pelo minimapa (`Vision.MinimapRotation`, testado com rotações sintéticas de 0–135°: erro 0°), salva no config os ângulos que resolveram o "de frente" (`FacingWins`), mob machucado já largado não é re-selecionado, código morto removido, versão no cabeçalho.
1.16 sequência de abertura configurável ("3,2"): o 2 espera o tempo de recarga, é confirmado por um debuff novo embaixo do alvo (`Vision.TargetDebuffCount`) ou espera até `SecondDelayMs`=2000 (para o 1 não cancelar um cast), repete com "não está pronto" e vira com "de frente".
1.17 confirma o 1 ligado pelo ícone (pisca vermelho / recarga girando: `Vision.IconLook`, medido no 1º vídeo: parado 122/0,83, ligado 57–133/0,88–1,75; janela de 3 s = ligado contínuo na luta inteira), só aperta o 1 se estiver desligado (apertar ligado desliga); confirma o 2 em cima do mob pela contagem de debuffs (até 3 tentativas); reaplica 2 (e religa o 1) quando um debuff some com o mob acima de 15%. O usuário disse: o 2 impede o mob de correr; os debuffs aparecem também em cima da barra do mob (print `usuario_debuffs_no_mob_e_1_ligado.jpg`, mob "Refugiado Adoentado" nível 19 — outra zona).
1.18 página para acompanhar pelo celular no mesmo Wi-Fi (Ajustes → "Ver pelo celular"); testada no Linux: /status JSON válido, código errado = 403, página renderizada num navegador de celular (390 px). Não testada no Windows dele (firewall/perfil de rede).
1.19 aba "Avisos": Discord ao vivo, WhatsApp, aviso de 30 min sem novidade e morte, atualização automática. Testado aqui: JSON do Discord válido, comparação de versões, e o updater respondeu "repositório ainda não existe" (raw.githubusercontent alcançável, 404). Envio real para Discord/WhatsApp não testado.
1.20 o usuário NÃO quer Discord (UI do Discord removida; código fica inativo sem webhook). WhatsApp: opção 1 CallMeBot (em 29/11 o site dizia que o bot estava cheio, sem número disponível); opção 2 Green-API (plano Developer grátis, 3 chats/mês): um 2º número de WhatsApp conectado por QR manda para o número do usuário; o app lê mensagens recebidas (receiveNotification/deleteNotification, long-poll 20 s) e responde "status" (texto) e "tela" (foto via sendFileByUpload). Não testado com conta real. O usuário deixou o acompanhamento pelo celular de lado por enquanto.
1.21 o usuário NÃO quer a pasta `NvsHunting_sessoes`: a gravação de sessão foi desligada (sessionDir = null; `Shot()` vira no-op). F6 continua salvando um print só quando apertado. Para diagnóstico, pedir vídeo/print ao usuário.
1.22 EXP: comparar o texto do chat falhava porque toda linha era igual ("…ganha 83 de experiência"). Agora mede quantos pixels o chat rolou desde o início da luta (GameText.ChatScroll) e lê só as linhas novas. Validado só em teste sintético.
1.23 Usuário mudou as barras (30/11): agora 2 barras de 12 botões separados, ícones 36 px, passo 42, principal (1..=) em y≈797, de cima y≈752 (print docs/referencias/usuario_barras_novas_30-11.jpg). Vision.LocateBars acha as barras pela moldura bege de cada botão (Ref.* de barra viraram static); sem achar, volta ao padrão antigo. Buff/pet marcados são reencontrados por desenho (buff_icon.png / pet_icon.png, F8 agora salva pet_icon.png). Quadros resolvidos na 1.24.
1.24 Quadro do alvo medido no print docs/referencias/usuario_quadro_alvo_novo_30-11.jpg: mesmo desenho, deslocado +279,-74 (barra x1187-1304 y703, faixa do nome y683-692, debuffs y727-748 a partir de x1184 — debuffs ainda não vistos no layout novo). Quadro do personagem e do pet NÃO mudaram (conferido: barra verde 713-832 y860; pet 1086-1153 y919). Plaquinha: o teste de largura igual em todas as linhas aceitava 0 linhas diferentes e perdia plaquinhas apagadas (não-alvo); agora tolera 25% das linhas fora da mediana — nas referências antigas achou 2 plaquinhas reais que perdia antes, nenhuma falsa.
1.25 (02/12) Usuário pôs o buff na tecla 0: Config.BuffKey (padrão "0", vazio = clicar no ícone marcado com F7), campo "Tecla do buff" em Ajustes. Bug corrigido: o ícone marcado com F7 (botão da barra, com moldura/tecla/contador) substituía o buff.png como desenho do buff ATIVO em cima do minimapa, então o bot não reconhecia o buff ligado. Agora o buff ativo é sempre o buff.png (0.76 ligado / ~0.4 desligado nas referências); o F7 só serve para achar o botão na barra.
1.26 (04/12) Pedido: caçar sozinho + descanso + mana + previsão de nível. Mana = barra azul y871 (Vision.PlayerMana; print 03/12 = 48%). EXP do nível = barra roxa x384-975 y937 (Vision.XpLevelFill; print 03/12 = 46%), previsão = progresso desde o início / tempo. Caça (OnlyDefend desmarcado): PickNameplate pula plaquinha com outra a menos de 260x140 px (grupo). Descanso (RestBeforePull): guarda o gasto de vida/mana/vida do pet das últimas 6 lutas; só puxa se atual >= gasto médio*1.3 + margem (30% vida, 15% mana, 30% pet; sem histórico 60/40/60%); senão descansa até 95% (máx 3 min); RestKey opcional apertada 1x se mana < 70%. Não testado no jogo. (O 403 do GitHub foi resolvido em 04/12: o usuário deu ao app Claude acesso ao repositório.)
1.27 (04/12) Limite de distância na caça: Config.HuntRange 1/2/3 (Perto/Média/Longe = 0.25/0.40/0.60 alturas de tela entre o personagem (W/2, 0.55H) e a plaquinha — aproximação NÃO medida no jogo). Quando desiste por "longe demais", guarda a distância e reduz o limite (mediana*0.95, mín 0.15); spot fica bloqueado 60 s. Ajustes reorganizado em 2 linhas de teclas (nomes cortavam).
1.28 (04/12) Caçando: "Fora de alcance" no mob que nós escolhemos = anda 700 ms (W) e tenta de novo, até 6 s (antes largava). Loot: depois de G+F, se o WoW disser longe demais, anda 500 ms e aperta F de novo, até 4 s (WalkToCorpse). Barra de EXP azul (descansado) confirmada: print 04/12 lido 72%. Ajustes/Avisos sem rolagem: a janela cresce para caber (UpdateTabs). Ao vivo: linha só com a hora e vazia — causa provável: texto com quebras ou altura medida com a lista escondida; agora o texto vira uma linha e a altura usa largura fixa (máx 120 px).
1.29 (04/12) LookAround: caçando, pronto para puxar e sem mob na frente há 6 s → gira 90° com E (TurnDegPerSec), espera 0,9 s, procura plaquinha; 4 quartos = volta inteira e as 4 entradas saem do diário. Intervalo: 25 s entre voltas (1.30: o usuário pediu sempre 25 s, sem subir para 60 s).
1.31 (04/12) Atualização: raw.githubusercontent.com guarda cópia 5 min e ignora ?t= (medido: x-cache HIT, source-age) — o usuário abriu o app logo depois da publicação e não viu a versão nova. Updater agora busca version.txt e o .exe pela API do GitHub (Accept: application/vnd.github.raw, sem cache; reserva = raw) e confere a FILEVERSION do .exe baixado antes de trocar (evita loop com cópia antiga). Publicar: lembrar de mudar FILEVERSION no app.rc junto com Program.Version.
1.32 (04/12) Loot: prints do usuário mostram o corpo a alguns metros e o F não pegava (sem mensagem "longe demais"). WalkToCorpse(plate): vira para a última plaquinha, anda 400 ms + F por passo, até 4 s com a mensagem de longe / 2,4 s sem ela; depois de andar não usa mais o clique na posição antiga.
1.33 (04/12) Ouro/itens: depois do loot, linhas novas do chat (ChatScroll) → GameText.ParseMoney ("N de Ouro/Prata/Cobre") e ParseItems ("recebe o saque: [X]xN"); faixa "Ouro · itens" na tela. Bolsa cheia: texto vermelho com "chei"/"espaço" depois do loot → BagFull, para de lotear e avisa. Anti-travamento: StuckReset/StuckAfterWalk leem as coordenadas a cada 1,5 s andando; parado → pula (W+Espaço), depois contorna (45°, anda, desvira), depois desiste. Histórico: src/History.cs, %APPDATA%\NvsHunting\historico.csv (1 linha por caçada, salva a cada 2 min e ao parar), aba Histórico com total. Mortes contam no histórico. Nada disso testado no jogo (textos de bolsa cheia em pt-BR não confirmados).
1.34 (04/12) Não roubar: ownActionAt (Attack/kill/pet mandado) — vida caindo no alvo, DamagedPlate e plaquinha machucada só contam se RecentlyOurs (<20 s) ou se batem em você/pet; Engage larga alvo com vida <97% que não é nosso. BUG antigo corrigido: antes o bot atacava qualquer mob machucado (roubava de outros). Pet na frente: Config.PetAttackKey (aceita CTRL+/SHIFT+/ALT+), SendPetFirst espera a vida do mob cair (máx 5 s) + 0,9 s. Loot de mob à distância: WalkToCorpse anda até 1500+d*9000 ms (máx 7 s) conforme a distância da última plaquinha. Não testado no jogo.
1.35 (04/12) Revisão de bugs: (a) com o pet na frente a vida do mob já não está em 100% e o "andar até o mob" exigia 100% — nunca andava; agora vale se o mob é nosso (RecentlyOurs). (b) depois de matar, o mob "nosso" acabou: ownActionAt zera (antes 20 s em que mob machucado de outro jogador contava como nosso). (c) descanso enche até 95% só o que estava baixo (restLow), o resto usa o mínimo normal.
1.36 (05/12) "Mover por clique" ligado no WoW (Jogabilidade → Controles, com "Nunca ajustar câmera"); o usuário testou: G + F anda sozinho até o corpo e pega o loot. Config.ClickMoveLoot (padrão true): ClickMoveLoot() aperta F, mede o tempo andando (coordenadas mudando ou até o loot chegar), volta com 180° + W o mesmo tempo + 180° (fora do diário). Sem movimento cai no WalkToCorpse. Com a opção, o clique direito no chão (método B) fica desligado — andaria sem registro. Volta não testada no jogo.
1.37 (05/12) Virar para o mob: o ângulo era só pelo lado da plaquinha (dx/(W/2)*45°) — mob perto e de lado dava ~9° e o WoW seguia "O alvo precisa estar à sua frente" (print docs/referencias/usuario_frente_gira_pouco_05-12.jpg). Agora TurnMsFor usa atan2(dx, (0,55H − y da plaquinha)*1,3) (máx 1 s de giro); FixFacing vira esse ângulo e depois +30° para o mesmo lado até 3 vezes antes da lista de ângulos. Fator 1,3 e posição do personagem (0,55H) estimados, não medidos.
1.38 (05/12) O usuário pediu para REMOVER o pet atacar primeiro (CTRL+1): campo, SendPetFirst e Config.PetAttackKey removidos. Não recolocar sem ele pedir.
1.39 (05/12) Cerca no caminho do loot (docs/referencias/usuario_cerca_loot_05-12.jpg): o Mover por clique anda reto e trava. ClickMoveLoot(plate) agora: se parou antes de 70% do tempo esperado (pela distância da plaquinha) e o corpo segue selecionado → 1º pula andando (W+Espaço), 2º recua (S) e vai de lado A 1 s, 3º D 2 s; F de novo depois de cada um. Volta: desfaz a lista de trás para frente (frente = 180°+W+180°, pulando se as coordenadas pararem). Strafe A/D fixo (atalhos do usuário). Não testado no jogo.
1.40 (05/12) Loot às vezes não pegava com o corpo na frente. Bugs: (a) LootInner adiava o loot se InCombat||PetAttacked — o "em combate" continua aceso ~2,5 s depois de TODO kill, então o loot ia para o LootSweep (menos certeiro); agora só adia se a vida (sua/pet) cair DEPOIS do kill (killAt+700 ms; históricos zeram no kill). (b) LootAppeared só via texto amarelo novo: moedas iguais ("33 de Cobre" de novo) e loot só de itens (linha verde) não contavam → o bot achava que falhou e seguia andando/girando. Agora 1º confere o chat rolando com cor de saque (GameText.LootInk: amarelo ~190,190,0 / verde ~50,155,50), depois o texto antigo.
1.41 (deste chat, nunca publicada — o número 1.41 foi usado por outra conversa às 12:12 com: loot antes de lutar, procura com G+F, F de novo com corpo colado; o usuário mandou seguir com esta versão juntando essas ideias, publicada como 1.42) "Loot ficando todo para trás": ClickMoveLoot, ClickWalk, WalkToCorpse, a procura de loot e a volta (GoHome) paravam com "InCombat || PetAttacked" — a faixa de combate fica acesa ~2,5 s+ depois de todo kill, então o loot desistia logo no começo. Trocado por HitAfterKill (vida sua/pet caindo DEPOIS do kill). Conferência: se nada de saque entrou no chat, tenta G + F de novo uma vez; não achando, conta LootMissed (aparece "N sem loot" na faixa de ouro).
1.42 (05/12) = 1.41 deste chat + ideias da outra conversa refeitas aqui: MustFightNow (só larga o loot se outro mob bate E sua vida < 45% ou pet < 25%; senão pega o loot antes de lutar); ClickWalk aperta F de novo depois de 0,9 s parado (corpo colado / loot ainda não liberado) e espera até 2,2 s; LootSweep tenta G + F (Mover por clique) antes de girar. Simulação: chat com moeda repetida → LOOT, só EXP → sem loot, nada → sem loot. Corpo morto selecionado: faixa do nome continua vermelha (TargetFramePresent) e barra vazia — medido no print 05/12.

## Como publicar uma versão nova (depois que o repo existir)
No repo `arthurneves21/nvshunting-releases` (branch main): substituir `NvsHunting.exe` e escrever a versão em `version.txt` (ex.: `1.20`), igual a `Program.Version`. Os apps abertos atualizam ao abrir de novo (ou em Avisos → Procurar atualização).

## Estado / o que falta (por prioridade)
1. **Virar de frente** (v1.14 não testada): no vídeo 7 o mob estava colado no personagem com a barra no centro da tela e o WoW dizia "precisa estar à sua frente". Verificar com a pasta de sessão.
2. **Loot**: ainda não confirmado funcionando em jogo. Ordem atual: G (último inimigo) → F; botão direito abaixo da última posição da barra; giro em leque com F.
3. Confirmar no Ao vivo a linha "Giro medido: N°/s" (ou o aviso de que não deu para medir).

## Como verificar (próximo passo)
(Desde a v1.21 a pasta de sessão NÃO é criada.) Pedir vídeo da tela com o Ao vivo visível; antes era a pasta `Área de Trabalho\NvsHunting_sessoes\<data>`: tem `ao_vivo.txt` (com passo e hora) e prints JPG nos momentos-chave
(a cada minuto, corpo no chão, loot falhou, alvo perdido, TAB não achou, de_frente_falhou, erro). F6 salva um print do que o bot vê.

## Build/teste feitos nesta sessão
- `./build.sh` → exit 0 (mcs, Mono, Linux). `mcs -langversion:5` também compila → `build.cmd` com csc do Windows deve funcionar (não testado no Windows).
- Testes isolados (Mono) em quadros dos vídeos: nameplates, barras, combate, debuff do 3, buff NCC (0,77 presente vs 0,37 ausente), texto de erro, parsers de coordenadas/EXP/loot, alinhamento de linhas novas do chat.
- Em jogo: só o que o usuário mostrou nos vídeos; v1.13 e v1.14 não foram vistas rodando.
- As imagens de docs/referencias foram convertidas para .jpg (qualidade 72) em 05/12 para ocupar menos espaço no GitHub gratuito do usuário.
