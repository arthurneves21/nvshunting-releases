# Tira do vídeo do Arthur os quadros usados pelo testar.ps1 (lista em quadros.txt: segundo do vídeo;nome).
# Os quadros ficam SÓ no PC dele (%APPDATA%\NvsHunting\testes): mostram o chat e nomes de outros jogadores e este repositório é público.
param([string]$Video = "$env:USERPROFILE\Videos\2026-12-17 08-25-14.mp4")
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:APPDATA 'NvsHunting\testes'
$quadros = Join-Path $dir 'quadros'
$cena = Join-Path $dir 'cenas\buff_coberto'
New-Item -ItemType Directory -Force $quadros, $cena | Out-Null
foreach ($q in Import-Csv (Join-Path $PSScriptRoot 'quadros.txt') -Delimiter ';') {
    $png = Join-Path $quadros ($q.nome + '.png')
    if (Test-Path $png) { continue }
    ffmpeg -nostdin -v error -ss $q.segundo -i $Video -frames:v 1 $png
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg falhou em $($q.nome)" }
}
# cena: a janela de saque cobre o ícone da Armadura por ~4 s (10:43:42 a 10:43:49)
if (-not (Get-ChildItem $cena -Filter *.jpg)) {
    ffmpeg -nostdin -v error -ss 8308 -i $Video -t 7 -vf fps=4 -q:v 2 (Join-Path $cena '%03d.jpg')
}
"quadros: $((Get-ChildItem $quadros -Filter *.png).Count) · cena: $((Get-ChildItem $cena -Filter *.jpg).Count)"
