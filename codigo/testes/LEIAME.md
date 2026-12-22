# Teste automático (Regra 18, 20/12)

`pwsh -NoProfile -File codigo\testes\testar.ps1` — uns 60 s, sai com 0 só se tudo passou. Roda antes de toda publicação.

Ele compila uma cópia do código atual e outra da versão publicada (`origin/main`), em que teclado, mouse, captura da tela, pasta de dados,
pasta do WoW e atualizador são trocados. Pode rodar com o WoW e o app abertos: não aperta nada nem mexe no `config.ini` (a cópia vai sem o Telegram).

| Parte | O que confere | Reprova quando |
|---|---|---|
| olhos | 40 quadros (vídeo de 17/12 e prints de 20 e 21/12) contra `gabarito.csv` (o que está escrito na tela, conferido a olho) e 8 fotos da noite de 22/12 no deserto (`noite_*`: barra de EXP, ícones no mob e chat; `conjurando_*`: o alvo lançando magia; `noite_mob_comum`: a barra colada na areia de 4 prints), 3 da Selva Maleva (`alvo_fiapo`: urso com 66 de 4.364 de vida; `alvo_urso_morto`; `mapa_seis`) a posição escrita embaixo do minimapa lida sem o addon e 3 fotos da neve roxa da Hibérnia (`neve_exp`: a barra de EXP; `neve_sol`: a faixa do nome do mob no sol; `neve_nomes`: nomes vermelhos de mobs longe no lugar do aviso) | leu errado e o erro não está em `limites.txt` |
| cenas (3 partes ao mesmo tempo) | o bot de verdade diante de telas gravadas ou pintadas; as teclas são anotadas | renova o buff só coberto pelo saque ou não renova o que acabou; almas (máximo 16, vida perto do limite); pedra pelo número do ALT+7; canal recusado apertado de novo; nível novo falso (também na neve roxa); tecla apertada com o bot pausado |
| luta (3 partes ao mesmo tempo: `luta`, `luta2` e `uivo`) | a luta inteira (`Fight`) com o quadro do alvo repintado num quadro real | mob morto lido como vivo (a luta não acabava), mob morto com o WoW já em outro (não contava e apertava TAB); troca de alvo de verdade volta ao machucado; faixa do nome que pisca; alvo que virou o pet; Uivo de emergência (vida crítica e sem pedra) no meio do canal, com a recarga acabando e com o mob fora da frente; depois do Uivo, sair atrás do principal com G e TAB; varinha religada antes da pedra ou do Uivo com a vida crítica; sem o Uivo: Medo recusado no 2º mob contado como recusa do principal, e andar atrás do mob que fugiu com o Medo da vida crítica |
| combate | o bot fora de luta com as espadas do retrato acesas (`Vision.CombatIcon`): pet brigando sozinho, mob selecionado pelo WoW, mob nas costas | não ajuda o pet; clica em mob longe ou logo depois de uma luta, com as espadas ainda apagando; solta com ESC o mob da briga; repete a magia antes de se virar para o mob que está atrás |
| alvo | o clique ou o TAB com um alvo que não é inimigo (faixa do nome cinza, nenhuma plaquinha com a borda de selecionado), o mob escolhido que sumiu da tela e o aviso "Alvo inválido" na abertura | aceita o alvo errado, gira ou ataca com ele; não solta com ESC; recusa mob de verdade na neve |
| virar (2 partes ao mesmo tempo) | um WoW de mentira que recusa quando o mob não está na metade da frente, com o aviso vermelho de 2,05 s: magia, canal e varinha recusados, e o mob em 8 posições em volta | não acaba de frente; demora; corta o próprio canal; deixa a varinha desligada; aperta de novo de costas; mob fora da tela procurado por mais de uma volta |
| varinha | um WoW de mentira com a varinha atirando nos tempos medidos em 22/12 (um tiro a cada 1,82 s, cada um travando as magias e a pedra por 1,1 s): magia e pedra apertadas em vários pontos do tiro, e a varinha que continua ou para depois da magia | magia recusada e pulada; pedra largada como "em recarga" sem estar; aperta o 1 com a varinha já atirando (desliga) |
| loot | mob morto com o personagem atordoado (o aviso "Atordoado" pintado num quadro de corpo) | aperta o F antes de o aviso sumir; acha que o atordoamento passou com o aviso ainda na tela |
| loot2 | um WoW de mentira com corpo e outro mob: o último golpe com a vida baixa, o F já dado, um mob vivo no lugar do corpo, outro mob que morreu depois, corpo vazio, vida em 42% e corpo largado com o loot chegando (22/12) | corpo largado no meio do loot que ninguém anota; a volta do loot aperta o F no corpo já saqueado; mostra "2× F" sem ter dado os dois |
| aviso | o aviso "Você recebeu: …" do WoW (recorte de 22/12 14:36) colado na frente das barras: 5 s de aviso, apanhando de verdade atrás dele, aviso que não sai mais, aviso desde o começo e Conversão de Vida atrás dele; e nas fotos dele sem o aviso, nenhum alarme, nem com a dica dos pontos de talento aberta embaixo das barras (`dica_talentos.png`) | o bot achar que está apanhando, descansar com a vida cheia ou evocar outro pet depois de um loot |
| chao | telas pintadas de chão vermelho, grama e neve (cores medidas nas fotos dele) com pedaços de fotos dele por cima: quadro e vida do alvo, corpo, aviso vermelho, Menu do jogo; barra de mob na beirada da área de procura; mana gasta no meio do descanso; mob que morreu fora da luta | chão lido como alvo, aviso ou menu; ESC repetido em cima do chão vermelho; Menu do jogo aberto que não é fechado; barra cortada ou com o centro errado; letra do aviso lida como barra de mob; corpo que ninguém volta para buscar |
| icones | 7 fotos dele com as três magias no mob (e uma com o Medo e o Drenar Vida), com o desenho da Ruína da Agonia certo e com o torto que ficou guardado no PC dele em 22/12; tira um ícone por vez | magia que está no mob dada como fora (tacada de novo à toa); magia que saiu e ele não viu; desenho torto que nunca se conserta; desenho aprendido de uma olhada ruim |
| telegram | `TelegramLink` contra um servidor de mentira neste PC (nada sai para a internet) | obedece comando velho, de outra pessoa ou de grupo; o "pausar" espera o vídeo subir; o app fecha com uma resposta ainda saindo |
| chat | linhas do chat dele coladas em cima de um chão que anda — areia, noite, mato e neve (`GameText.ChatScroll`, `Bot.LootNow`, itens, dinheiro e EXP) | chão andando, EXP, "Você cria" ou linha velha que some contando como loot; loot de item ou dinheiro que passa em branco; item, dinheiro ou EXP lido errado |
| descanso | Conversão de Vida, pausa, mob que o WoW seleciona sozinho, magia recusada com ele sentado, mana lida com a areia atrás da barra, aviso das barras desligadas e leitura de texto por 3 fios | efeito atrasado da Conversão julgado como "não fez nada"; tempo pausado contando como descanso ou como tempo no ponto; alvo solto com ESC no instante em que me bate; X apertado de novo (ficar em pé) quando a pedra, o pet ou a Armadura são recusados por falta de mana ou de fragmento; Armadura renovada com menos de 60% da mana (ela custa 27%); areia da noite atrás da barra vazia lida como mana; conselho de apertar V só porque descansou 2 min; erro do leitor de texto quando o EXP e o loot são lidos juntos |
| teclas | cópia da configuração dele: abrir, salvar, Iniciar; EXP por nível aprendida | alguma tecla, magia ou ajuste mudou sozinho; valor de EXP impossível guardado |
| addon | `Beacon.Lua` num WoW simulado (Lua 5.1 do OBS) que dá erro em evento desconhecido | parou no meio, valor errado ou diferente do arquivo em `addon/` |
| regua | desenha a régua com valores pequenos, enormes e vazios, e a janela | passou de 840 px ou encostou na borda; as imagens são para olhar |
| janela | a janela de verdade numa área de trabalho escondida do Windows (não aparece nem tira o foco do WoW): F11 com ela minimizada, desenho guardado × desenho direto, memória com os números mudando, erro num botão, clique na régua, olhar e trocar de classe na caixa de magias, e o clique no X | a régua não aparece ou a janela volta fora do lugar; o desenho guardado sai diferente; a memória cresce; o erro não vira linha no Ao vivo; clicar na régua tira o foco do WoW; só olhar outra classe muda alguma tecla; fechar dá erro |
| comparação | todas as leituras e teclas da nova contra a publicada | qualquer diferença não explicada com `-Mudou campo` |

Os quadros ficam só no PC dele (`%APPDATA%\NvsHunting\testes`), porque têm chat e nomes de outros jogadores. Sem eles o teste reprova;
`tirar_quadros.ps1` tira de novo do vídeo `2026-12-17 08-25-14.mp4` (os prints e as fotos de 20 a 22/12 não estão no vídeo: só existem lá).

**Erro novo no jogo:** acrescentar o quadro em `quadros.txt`, rodar `tirar_quadros.ps1`, escrever a linha no `gabarito.csv` olhando a imagem
(`?` = não dá para saber, `-` = sem alvo vivo; `placas` = barras de mob com o centro dentro da área de procura) e ver o teste falhar antes da correção. Se depende do tempo, fazer uma cena em `Cenas2()`.

**Provado em 20/12** com `-Fonte`: reprovou a 4.42 (Armadura renovada à toa) e a 4.41 (addon parando em `LEARNED_SPELL_IN_TAB`), e três erros
plantados: régua de 940 px, tecla de abertura trocada e posição da barra do alvo 12 px fora.

**Não pega:** o que depende da resposta do jogo (andar, travar, câmera, tempo das magias, lag), outra zona ou iluminação. Para a caçada inteira há o WoW simulado, logo abaixo.

## WoW simulado (`mundo.ps1` + `Mundo.cs`, 22/12)

`pwsh -NoProfile -File codigo\testes\mundo.ps1 -Seg 1200 -Sementes '1,2,3' -Cenarios 'normal,perigo'` — o bot de verdade caça num mundo de mentira que
responde às teclas (mobs, magias, vida, mana, pet, chat, farol e rota), com o relógio também simulado: 20 min de caçada em ~2 min, e a mesma semente dá a mesma
caçada. Serve para achar defeito e para comparar duas versões (`-Fonte`, com o mesmo `-Aprendizado <cópia do aprendizado.ini>` nas duas: o app dele, aberto, muda esse arquivo, e aí a mesma semente dá outra caçada); **não** decide a publicação e não prova nada sobre o jogo: custos, danos e tempos são
aproximados pelos logs dele, e onde os mobs nascem e quem bate em quem é inventado. Cenários: `normal`, `dois`, `perigo`, `resiste`, `semalma`, `tonto` (o mob atordoa por
6 s, como o Observador Silicouro), `costas` (mob que chega por trás), `outros`, `bolsa`, `vazio`, `armadura`, `fraco`, `pausa`,
`lento` (servidor com atraso), `foge` (mob que corre machucado), `petfraco` (pet que morre), `torto` (o ícone da Ruína da Agonia guardado torto), `ataca` (fora da luta, um mob vem bater nele ou só no pet), `chega` (outro mob ataca de 0,2 a 1,2 s depois da morte, na hora do loot),
`rochas` e `morro` (o caminho e a vista do mob são barrados), `semfarol` (sem o addon: posição pelo texto do minimapa), `semrota`, `semclique` (sem "Mover por clique"), `urso` (os mobs da Selva Maleva: mais vida e mais EXP) e `seco`
(começa com pouca mana e apanha cedo, para usar a pedra com a varinha ligada). Juntam-se com `+` (`dois+rochas`). Desde 22/12 a varinha trava as magias e a pedra a cada tiro, como medido no jogo dele; as magias da abertura, a Armadura e a criação da pedra custam o que os logs dele mostram no nível 51; e os mobs que batem no mesmo alvo abrem para os lados (antes ficavam no mesmo ponto, uma plaquinha tampava as outras e o bot nunca via 3). Qualquer um deles aceita um chão depois de `@`, como `normal@neve`: `noite`, `grama`, `vermelho`,
`neve`, `marrom`, `laranja`, `cinza`, `roxo` e `hibernia` (a neve roxa, medida nas fotos dele: ela passa pela parte vazia da barra de EXP e pela faixa do nome do mob, como no jogo).

No fim de cada registro vem o resumo e as linhas `!!`, o que o mundo sabe e o bot não viu: "disse que pegou o loot e não pegou", "pegou o loot e não viu",
"descansando em pé", "sentado apanhando", "briga sem alvo", "parado sem fazer nada" e "leitura": a cada ~1 s ele compara o que o bot leu na tela (vida, mana, pet, alvo, aviso vermelho, menu, barras de mob) com o que
o mundo desenhou. Com `NVS_MUNDO_GUARDA=1` ele guarda as últimas imagens do chat de cada erro
de loot. Os registros e as imagens ficam na pasta temporária: as imagens têm pedaço de print dele, não entram no repositório.

**Mexeu em como o bot enxerga?** 35 quadros são poucos: tirar ~2.000 do vídeo (`ffmpeg -i video -vf fps=1/5 -q:v 1 pasta\%05d.jpg`, demora) e rodar
`Testes.exe massa codigo\testes %APPDATA%\NvsHunting\testes <saida> <pasta>` das duas cópias que o `testar.ps1` deixa em `%TEMP%\nvs-testes-*`
(com `NVS_TESTE_DADOS` apontando para a pasta `dados` de cada uma); comparar os dois `massa.txt` e olhar cada diferença (feito na 4.44).
