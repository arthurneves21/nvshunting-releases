# Nvs Hunting — instruções para o Claude Code

Jogo: **WoW Forever** (cliente pt-BR, 1920x1080). Ao pesquisar atalhos/mecânicas, procurar pelo WoW Forever.

Leia primeiro `HANDOFF.md` (estado, fatos medidos, suposições, o que falta).
As preferências de trabalho e de conversa do usuário estão em `docs/instrucoes-aero.md` (persona "Aero": primeira linha `[Aero]`, chamar de «бро», responder em português).

## Onde fica o código (IMPORTANTE)
- O código oficial fica em **`codigo/`** dentro do repositório público **arthurneves21/nvshunting-releases** (o usuário escolheu deixar público em 05/12).
- **Sempre** começar do `codigo/` mais recente desse repositório (git pull) antes de mexer — em 05/12 uma conversa publicou por cima da outra porque cada uma tinha o seu código.
- A cada versão, o commit leva junto: `codigo/` atualizado + `NvsHunting.exe` + `version.txt` na raiz.

## Publicar uma versão (o app se atualiza sozinho)
1. Subir `Program.Version` (src/MainForm.cs) **e** o FILEVERSION/ProductVersion em `res/app.rc` (o atualizador confere a versão gravada no .exe).
2. Build (`build.cmd` ou `build.sh`) e conferir C# 5.
3. Copiar `out/NvsHunting.exe` para a raiz do repositório, escrever a versão em `version.txt` (só "1.xx"), atualizar `codigo/` e anotar a mudança no `HANDOFF.md`.
4. Commit e push em `main`. O app baixa pela API do GitHub (sem a espera de 5 min do raw).

## Regras deste projeto
- Entregar sempre **um único `.exe`** (WinForms/.NET Framework 4.x, sem dependências), publicado no repositório acima (não precisa mais de zip).
- O código precisa continuar **C# 5** para compilar com o `csc.exe` que já vem no Windows (`build.cmd`). Conferir com `mcs -langversion:5` se estiver no Linux.
- Todas as posições de tela ficam na classe `Ref` (src/Vision.cs) em pixels de referência 1920x1080, com a âncora (Left/Center/Right). Não espalhar números mágicos.
- Não inventar teclas/posições do WoW do usuário: medir em print/vídeo dele ou deixar configurável e avisar no Ao vivo.
- Teclas dele: W frente, S trás, **Q/E giram**, A/D andam de lado, 3 = ataque inicial (instantâneo, debuff), 2 = segundo ataque, 1 = varinha em loop (apertar de novo desliga), F = interagir, G = último inimigo, TAB.
- Comportamento: modo "Só se defender" (ataca quem bate nele/no pet) ou caçar sozinho (puxa mob isolado; REGRA FINAL de 16/12 23:18: mob com a barra de vida à vista = perto o bastante — vai matar, no ponto E no caminho, com os mesmos critérios de vida/mana; a coleira 0,1 não segura a caça, só leva de volta ao ponto/caminho sem mob à vista; parou no meio do trecho → depois volta ao MESMO ponto e conclui; descansa se vida/mana/pet não aguentam mais um, olha em volta com E a cada 25 s); não roubar mob de outro jogador; buff (tecla 0) e pet só parado; nada interrompe luta/loot.
- Loot: "Mover por clique" ligado no WoW — G (corpo) + F anda sozinho até o corpo; o bot volta desfazendo os movimentos. Ver HANDOFF 1.36–1.42.
- Uivo do Terror (REGRA de 17/12 11:49, 4.22): só mobs COLADOS contam (≤ 0,17 da tela; o Uivo pega 10 m). 3+ mobs em mim → Uivo na hora; com 2 → só em perigo (vida ≤ 50% ou o bot calcula que eu caio antes do principal). Não uivar com o principal < 20%, a não ser com vida ≤ 35%. "Não está pronto" sem Uivo há 41 s = GCD → tenta de novo em 1,5 s.
- Debuffs (REGRA de 17/12, 4.22): nunca julgar "não pegou" antes da GCD do aperto acabar; antes de apertar de novo, conferir se o ícone já está no mob. O Atirar também espera a GCD (no WoW Forever cada tiro da varinha tem 0,5 s de conjuração).
- O usuário pediu para REMOVER o pet atacar primeiro (CTRL+1): não recolocar sem ele pedir. Exceção pedida em 10/12 (3.51): depois do Medo no 2º mob, o "Atacar" do pet (SHIFT+F1, tecla dele) manda o pet de volta ao mob principal. Também (pedido de 11/12, 3.59): principal morto com um 2º mob na Sedução/Medo → seleciona o 2º, SHIFT+F1 e ataca.
- Visual (4.25): a janela completa tem um FUNDO ametista animado a 50% numa 2ª janela por baixo (src/Backdrop.cs, sempre logo abaixo da principal); a régua (minimizada) fica sem fundo — pedido dele. E-mail: aviso de parada com as estatísticas e resposta ao e-mail com assunto "status" (iCloud, senha de app cifrada; Mailer.cs).
- Antes de dizer que algo funciona: build com código de saída real; "não verificado no jogo" até ver vídeo/print dele (não existe mais pasta de sessão — ele não quer).

## Build
- Windows: `build.cmd` → `out\NvsHunting.exe` (sem instalar nada).
- Linux/WSL: `build.sh` (precisa de `mono-devel` e `binutils-mingw-w64-x86-64`; inclui as informações de versão de `res/app.rc`).

## Referências
`docs/referencias/` tem quadros dos vídeos e prints do usuário usados para medir as posições (nomes descrevem o conteúdo).
