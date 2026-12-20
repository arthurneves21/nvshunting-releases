---
name: publicar
description: Publica uma nova versão do Nvs Hunting (o app de todo mundo se atualiza sozinho por este repositório). Use quando o Arthur pedir para subir, publicar ou mandar a atualização.
---

# Publicar uma versão do Nvs Hunting

Só publique código que você compilou agora, nesta sessão, depois da última mudança.

1. `git pull`. Se veio coisa nova de outra sessão, junte com a sua mudança e compile de novo em cima dela.
2. Suba `Program.Version` em `codigo/src/MainForm.cs` (ex.: `"4.28"` → `"4.29"`). É o ÚNICO lugar da versão:
   o `codigo/src/AssemblyInfo.cs` usa ela no build do Windows e o `codigo/build.sh` copia para o `res/app.rc` no Linux.
3. Compile e confira o código de saída:
   - Windows: `codigo\build.cmd` → tem que terminar com `OK: out\NvsHunting.exe (versao gravada: X.YY.0.0)` e sair com 0.
     O csc do .NET Framework é C# 5, então isso já confere o C# 5.
   - Linux/WSL: `sh codigo/build.sh` e o teste de C# 5 do CLAUDE.md (tem que dar 0 erros).
   Se a versão gravada não for a nova, PARE: o atualizador do app confere esse número e ficaria baixando sem parar.
   **Teste obrigatório** (Regra 18, 20/12): `pwsh -NoProfile -File codigo\testes\testar.ps1` (~1 min) → tem que terminar com `TUDO CERTO` e
   sair com 0. Falhou = NÃO publique: conserte e rode de novo. Se uma leitura ou tecla mudou de propósito, confira cada linha `MUDOU` e
   só então use `-Mudou campo`. Olhe também as imagens `regua.png` e `janela.png` que ele indica. Erro novo achado no jogo = mais um
   quadro/cena no teste junto com a correção (`codigo/testes/LEIAME.md`).
4. Copie `codigo/out/NvsHunting.exe` para a raiz do repositório e escreva só `X.YY` em `version.txt` (sem quebra de linha).
   - PowerShell: `Copy-Item codigo\out\NvsHunting.exe . -Force` e `Set-Content version.txt 'X.YY' -NoNewline`
5. `codigo/HANDOFF.md`:
   - troque a versão e a data no título (`# HANDOFF — Nvs Hunting (vX.YY, AAAA-MM-DD)`);
   - acrescente a linha da versão logo depois da linha da versão anterior, no histórico:
     `X.YY (DD/MM) — pedido de HH:MM: <o pedido dele>. <o que mudou e por quê>. <o que foi medido/testado>. Não verificado no jogo.`
   - atualize **Estado atual** e **Pendências** se algo ali mudou.
6. `git add -A`, `git commit -m "X.YY: <resumo curto>"` e `git push origin main`.
   (O `.gitignore` de `codigo/` já deixa de fora `out/`, `*.res` e `*.old`.)
7. Confira que subiu: `git ls-remote origin main` tem que dar o mesmo hash de `git rev-parse HEAD`, e
   `https://api.github.com/repos/arthurneves21/nvshunting-releases/contents/version.txt` tem que mostrar a versão nova
   (o `raw.githubusercontent.com` pode demorar até 5 min; o app usa a API, que é na hora).
8. Avise no chat: a versão, o que mudou e o relatório em 4 partes — arquivos / build (comando e código de saída) /
   testes isolados / no jogo ("não verificado no jogo" até ele mandar print ou vídeo).
