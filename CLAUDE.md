# Nvs Hunting — instruções para o Claude Code

Bot de um único `.exe` (WinForms, .NET Framework 4.x, **C# 5**, sem dependências) que **lê a tela** do **WoW Forever**
(cliente pt-BR, 1920x1080) e caça com o bruxo do Arthur. Ao pesquisar atalhos/mecânicas, procurar pelo WoW Forever.
Código em `codigo/`. Versão publicada na raiz (`NvsHunting.exe` + `version.txt`): o app de todo mundo se atualiza sozinho
por este repositório público (arthurneves21/nvshunting-releases).

Como conversar com ele e entregar (persona Aero: primeira linha `[Aero]`, chamar de «бро», português, relatório em 4 partes):
@codigo/docs/instrucoes-aero.md

## Começo de toda sessão
1. `git pull` antes de mexer (em 05/12 uma conversa publicou por cima da outra).
2. Ler `codigo/HANDOFF.md`: **Estado atual** e **Pendências** (no topo). O resto do HANDOFF é o histórico, uma linha por
   versão com o porquê de cada mudança — procure pelo número da versão quando precisar.
3. Preferências dele que valem sempre:
   - Não mudar nada sem analisar antes (histórico, regras já combinadas, risco, o que funcionou ou não). Não estragar o que
     funciona: melhorar em vez de voltar versão.
   - Decidir e aplicar a melhor solução por completo, no app todo, sem entregar pela metade nem mostrar várias variações parecidas.
   - Melhoria que ele não pediu: apontar numerada ("Regra N") e esperar ele escolher ("faça a 1, não faça a 3, a 4 depois").
   - Quando ele disser que vai sair/desligar e pedir aviso: mandar "PRONTO" assim que terminar.

## Onde ficam as coisas no PC dele (Windows)
- Dados do app: `%APPDATA%\NvsHunting\`
  - `config.ini` (teclas, rota, opções; chave do Telegram cifrada — nunca mostrar nem copiar), `aprendizado.ini`
  - `historico\AAAA-MM-DD_HHMMSS.txt` = log da caçada (uma linha por evento:
    `HH:MM:SS.d  [passo]  vNN mNN pNNN aNN  mensagem`, com v vida, m mana, p pet, a alvo em %) e `..._resumo.txt`
  - `analise_video\` = quadros tirados dos vídeos para análise
- Vídeos dele (OBS): `%USERPROFILE%\Videos\` — o nome é o início da gravação (`2026-12-17 08-25-14.mp4`),
  então instante no vídeo = hora do log − início. Também `%USERPROFILE%\Videos\Nvs Hunting\`.
- WoW: `C:\Program Files (x86)\World of Warcraft\_forever_\`. Addon do bot: `codigo/addon/NvsBeacon`.
- `codigo/docs/referencias/`: quadros e prints dele usados para medir posições (os nomes dizem o que mostram).

## Build
- **Windows**: `codigo\build.cmd` → `codigo\out\NvsHunting.exe`. Usa o csc do .NET Framework que já vem no Windows (ele
  é C# 5, então compilar aqui já prova o C# 5) e mostra a versão gravada no .exe.
- **Linux/WSL**: `sh codigo/build.sh` (precisa de `mono-devel` e `binutils-mingw-w64-x86-64`) e conferir o C# 5:
  `mcs -langversion:5 -sdk:4.5 -target:winexe -out:/tmp/c5.exe -r:System.Windows.Forms -r:System.Drawing -r:System.Core codigo/src/*.cs`
- A versão sai **só** de `Program.Version` (`codigo/src/MainForm.cs`): no Windows o `src/AssemblyInfo.cs` grava ela no .exe;
  no Linux o `build.sh` copia para o `res/app.rc`. O atualizador do app confere a versão gravada no .exe.

## Publicar uma versão — skill `/publicar`
Subir `Program.Version` → build → `.exe` na raiz + `version.txt` (só "4.xx") → linha da versão no `codigo/HANDOFF.md` →
commit e push em `main` → conferir no GitHub. O passo a passo está em `.claude/skills/publicar/SKILL.md`.
Cada versão leva junto no mesmo commit: `codigo/` atualizado + `NvsHunting.exe` + `version.txt`.

Antes de copiar o .exe, rodar `pwsh -NoProfile -File codigo\testes\testar.ps1`: se não terminar em `TUDO CERTO`, não publicar (Regra 18 de 20/12, `codigo/testes/LEIAME.md`).

## Analisar uma caçada — skill `/analisar-cacada`
Log + resumo (+ vídeo, se houver) → números, o que aconteceu com horários, e melhorias numeradas para ele escolher.

## Regras deste projeto
- Entregar sempre **um único `.exe`** publicado neste repositório (não precisa de zip).
- Código **C# 5** (sem `$""`, `?.`, `nameof`, `=>` em membros, etc.) para compilar com o csc que já vem no Windows.
- Todas as posições de tela ficam na classe `Ref` (`src/Vision.cs`) em pixels de referência 1920x1080, com a âncora
  (Left/Center/Right). Não espalhar números mágicos.
- Não inventar teclas/posições do WoW dele: medir em print/vídeo dele ou deixar configurável e avisar no Ao vivo.
- Movimento: W frente, S trás, **Q/E giram**, A/D andam de lado, F = interagir, G = último inimigo, TAB. As magias estão no
  `config.ini` dele (lista atual no HANDOFF, Estado atual); a abertura é 4 Corrupção → 3 Ruína da Agonia →
  2 Maldição da Temeridade → 1 Atirar (varinha em loop: apertar de novo DESLIGA).
- Comportamento: modo "Só se defender" (ataca quem bate nele/no pet) ou "Caçar sozinho" (puxa mob isolado). REGRA FINAL
  de 16/12 23:18: mob com a barra de vida à vista = perto o bastante — vai matar, no ponto E no caminho, com os mesmos
  critérios de vida/mana; a coleira 0,1 não segura a caça, só leva de volta ao ponto/caminho sem mob à vista; parou no meio
  do trecho → depois volta ao MESMO ponto e conclui; descansa se vida/mana/pet não aguentam mais um; olha em volta com E a
  cada 25 s. Não roubar mob de outro jogador. Buff (tecla 0) e pet só parado. Nada interrompe luta/loot.
- Loot: "Mover por clique" ligado no WoW — G (corpo) + F anda sozinho até o corpo; o bot volta desfazendo os movimentos
  (HANDOFF 1.36–1.42).
- Uivo do Terror (REGRA de 17/12 11:49, 4.22): só mobs COLADOS contam (≤ 0,17 da tela; o Uivo pega 10 m). 3+ mobs em mim →
  Uivo na hora; com 2 → só em perigo (vida ≤ 50% ou o bot calcula que eu caio antes do principal). Não uivar com o principal
  < 20%, a não ser com vida ≤ 35%. "Não está pronto" sem Uivo há 41 s = GCD → tenta de novo em 1,5 s.
- Pedra de Vida (REGRA de 21/12, 4.53): ALT+6 CRIA, ALT+7 USA (não cria). Quem diz se tem pedra é o número em cima do botão ALT+7:
  1 = tem (não criar outra), 0 = não tem → criar uma, parado e fora de luta. "Criada" só quando aparecer no botão.
- Debuffs (REGRA de 17/12, 4.22): nunca julgar "não pegou" antes da GCD do aperto acabar; antes de apertar de novo,
  conferir se o ícone já está no mob. O Atirar também espera a GCD (no WoW Forever cada tiro da varinha tem 0,5 s de conjuração).
- Pet: ele pediu para REMOVER o pet atacar primeiro (CTRL+1): não recolocar sem ele pedir. Exceções: depois do Medo no 2º
  mob, o "Atacar" do pet (SHIFT+F1) manda o pet de volta ao principal (10/12, 3.51); principal morto com um 2º mob na
  Sedução/Medo → seleciona o 2º, SHIFT+F1 e ataca (11/12, 3.59).
- Visual: janela completa com FUNDO ametista animado a 50% numa 2ª janela por baixo (`src/Backdrop.cs`); a régua
  (minimizada) fica sem fundo — pedido dele. Com o fundo, texto limpo (sem contorno) alinhado ao pixel da tela.
  O desfoque do Windows (vidro fosco) fica DESLIGADO: na 4.26 ele tirou a transparência que ele quer.
- Telegram (`src/Telegram.cs`, 4.31, no lugar do e-mail): avisos quando o bot para sozinho/trava/sobe de nível, com foto, e comandos
  (status, print, pausar, continuar, parar, video) só da conversa pareada. Nunca escrever a chave dele em arquivo do repo.

## Antes de dizer que algo funciona
- Build com o código de saída real (e o C# 5).
- "Não verificado no jogo" até ver vídeo/print dele. Não dizer que verificou o que só simulou: em 17/12 o desfoque foi
  simulado no Linux e no Windows dele tirou a transparência.
- No PC dele dá para conferir o visual de verdade: com o app dele fechado, rodar `codigo\out\NvsHunting.exe`, tirar print
  da tela pelo PowerShell (`System.Drawing` + `Graphics.CopyFromScreen`) e olhar a imagem.
