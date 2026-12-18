---
name: analisar-cacada
description: Analisa uma caçada do Nvs Hunting pelo log do app (e pelo vídeo do OBS, se houver). Use quando o Arthur pedir para analisar a caçada, ver o que aconteceu, achar problemas ou melhorias.
---

# Analisar uma caçada do Nvs Hunting

A análise é só leitura: não mexa no código até ele escolher o que fazer.

1. **Ache o log**: o `.txt` mais recente em `%APPDATA%\NvsHunting\historico\` (ou o que ele indicar) e o `_resumo.txt`
   da mesma caçada. Formato da linha: `HH:MM:SS.d  [passo]  vNN mNN pNNN aNN  mensagem`
   (v = vida, m = mana, p = pet, a = alvo, em %; `-` = sem leitura). O resumo traz os avisos mais repetidos.
2. **Números gerais**: tempo, mobs, mortes, mobs/h, EXP/h, segundos por mob, vida mínima e quantas lutas ficaram abaixo
   de 70%, divisão do tempo (luta / descanso / andando / loot), por que acabou (ex.: `WOW51900319` = queda do servidor).
3. **O que olhar** (procure no log e conte): `Uivo`, `não está pronto`, `de novo (não pegou)`, `Perigo`,
   `Não leio a barra de vida`, `corpo(s) sem loot`, `Fora de alcance`, `de frente`, mortes e o que veio antes delas.
   Para cada problema: horário, o que o bot fez, o que deveria ter feito. Meça (tempos, contagens) em vez de supor.
4. **Vídeo** (se ele gravou): o nome do arquivo em `%USERPROFILE%\Videos\` é o início da gravação
   (`2026-12-17 08-25-14.mp4`), então instante no vídeo = hora do log − início.
   Quadros: `ffmpeg -nostdin -ss <segundos> -i "<vídeo>" -frames:v 1 -q:v 2 "<saída>.jpg"`
   (sem ffmpeg: `winget install Gyan.FFmpeg`). Guarde os úteis em `%APPDATA%\NvsHunting\analise_video\<AAAAMMDD>\`
   e olhe as imagens antes de concluir qualquer coisa sobre a tela.
5. **Entregue**: o que aconteceu (com horários), os números, e as melhorias numeradas como **Regra N** — cada uma com
   o dado que a justifica, o ganho esperado e o risco. Ele responde quais fazer ("faça a 1, não faça a 3, a 4 depois").
   Regras já combinadas (CLAUDE.md) só mudam se ele pedir.
