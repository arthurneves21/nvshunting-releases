# Testa o código atual ANTES de publicar (Regra 18). Sai com 0 só se tudo passou.
#   pwsh -NoProfile -File codigo\testes\testar.ps1 [-Mudou campo1,campo2]
# 1 olhos do bot (quadros reais x gabarito) · 2 mesma leitura que a versão publicada · 3 teclas e ajustes dele · 4 addon · 5 régua e janela,
# 6 janela viva (numa área de trabalho escondida) · e as cenas (o bot assiste a um trecho e as teclas que ele apertaria são anotadas).
# -Mudou: campos cuja diferença para a versão publicada é proposital (o nome aparece na lista de diferenças).
# -Fonte: outra pasta codigo\ para testar no lugar desta (ex.: uma versão antiga, para provar que o teste pega o bug dela).
# Trabalha numa CÓPIA do código em que teclado, mouse, tela, pasta de dados e pasta do WoW são trocados: não toca no WoW nem no config.ini.
param([string[]]$Mudou = @(), [string]$Contra = 'origin/main', [string]$Fonte = '')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$dele = Join-Path $env:APPDATA 'NvsHunting'
$quadros = Join-Path $dele 'testes'
$tmp = Join-Path $env:TEMP ('nvs-testes-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Mudou = @($Mudou | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

function Edit-Once([string]$arquivo, [string]$de, [string]$para, [int]$vezes = 1) {
    $t = [IO.File]::ReadAllText($arquivo).Replace("`r`n", "`n")
    $n = ([regex]::Matches($t, [regex]::Escape($de))).Count
    if ($vezes -gt 0 -and $n -ne $vezes) { throw "testar.ps1 precisa ser atualizado: '$de' aparece $n vez(es) em $arquivo (esperava $vezes)" }
    [IO.File]::WriteAllText($arquivo, $t.Replace($de, $para))
}

function Build-Copy([string]$nome, [string]$origem) {
    $d = Join-Path $tmp $nome; $s = Join-Path $d 'src'; $dados = Join-Path $d 'dados'; $saida = Join-Path $d 'saida'
    New-Item -ItemType Directory -Force $dados, $saida | Out-Null
    Copy-Item (Join-Path $origem 'src') $s -Recurse
    Edit-Once "$s\Config.cs" 'Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NvsHunting")' 'Environment.GetEnvironmentVariable("NVS_TESTE_DADOS")'
    Edit-Once "$s\Native.cs" 'Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));' 'Palco.Tecla(i);' 2
    Edit-Once "$s\Native.cs" '            Native.SetCursorPos(x, y);' '            Palco.Mouse(x, y);'
    Edit-Once "$s\Native.cs" "public static bool Owns(IntPtr h, Point p)`n        {" "public static bool Owns(IntPtr h, Point p)`n        {`n            if (Palco.Teclas != null) return Palco.Dono;" 0   # 0 = tanto faz quantas vezes: as versões antigas não têm
    Edit-Once "$s\Native.cs" "public static IntPtr ForegroundWow()`n        {" "public static IntPtr ForegroundWow()`n        {`n            if (Palco.Teclas != null) return Palco.NaFrente ? (IntPtr)1 : IntPtr.Zero;"
    Edit-Once "$s\Native.cs" "public static Frame Capture(IntPtr h)`n        {" "public static Frame Capture(IntPtr h)`n        {`n            if (Palco.Teclas != null) return Palco.Tela();"
    Edit-Once "$s\Beacon.cs" "static string[] WowDirs()`n        {" "static string[] WowDirs()`n        {`n            if (Palco.Teclas != null) return new string[0];"
    Edit-Once "$s\DeathCam.cs" 'Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)' 'Environment.GetEnvironmentVariable("NVS_TESTE_DADOS")'   # os vídeos de morte do teste não vão para a pasta dele
    Edit-Once "$s\MainForm.cs" 'Background("Atualização", CheckUpdate);   // procura' '// procura'
    Edit-Once "$s\MainForm.cs" 'Native.RegisterHotKey(' 'Palco.Atalho('
    Edit-Once "$s\MainForm.cs" 'g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size);' 'g.Clear(Color.Teal);'   # a foto dos avisos: nunca a tela dele
    Edit-Once "$s\Bot.cs" 'Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)' 'Palco.Mesa' 2
    # cópia da configuração dele SEM as linhas do Telegram, e os nomes/ícones de magias já baixados
    Get-Content (Join-Path $dele 'config.ini') -Encoding utf8 | Where-Object { $_ -notmatch '^(Tg|WowDir)' } | Set-Content (Join-Path $dados 'config.ini') -Encoding utf8BOM
    Copy-Item (Join-Path $dele 'site') $dados -Recurse
    Copy-Item (Join-Path $origem 'addon\NvsBeacon\NvsBeacon.lua') $saida
    Copy-Item (Join-Path $PSScriptRoot 'addon\wow_simulado.lua') $saida
    $res = 'buff.png', 'frame_win.png', 'frame_bar.png', 'potion_back.png', 'potion_front.png' | ForEach-Object { "/resource:$origem\assets\$_,$_" }
    $c = Start-Prog $csc (@('/nologo', '/target:exe', '/platform:x64', '/optimize+', '/codepage:65001', '/warn:0', '/main:NvsHunting.Testes', "/out:$d\Testes.exe") + $(if (Test-Path "$s\ReturnPlan.cs") { '/define:QUEDA' }) + $res + @('/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', "$s\*.cs", (Join-Path $PSScriptRoot 'Testes.cs')))
    [pscustomobject]@{ Nome = $nome; Pasta = $d; Csc = $c }
}
function Wait-Copy($c) {
    $r = Wait-Prog $c.Csc
    if ($r.Codigo -ne 0) { $r.Texto -split "`n" | Select-String 'error' | Select-Object -First 8 | Out-Host; throw "não compilou: $($c.Nome)" }
    $c.Pasta
}

# As partes não dependem uma da outra: rodam ao mesmo tempo, cada uma com a SUA cópia dos dados, em prioridade baixa (o jogo dele pode estar aberto).
function Start-Prog([string]$exe, [string[]]$argumentos, [string]$dados = '') {
    $si = [Diagnostics.ProcessStartInfo]::new($exe)
    $si.UseShellExecute = $false; $si.CreateNoWindow = $true; $si.RedirectStandardOutput = $true; $si.RedirectStandardError = $true
    if ($dados) { $si.Environment['NVS_TESTE_DADOS'] = $dados; $si.StandardOutputEncoding = [Text.Encoding]::UTF8 }
    foreach ($x in $argumentos) { $si.ArgumentList.Add($x) }
    $p = [Diagnostics.Process]::Start($si); try { $p.PriorityClass = 'BelowNormal' } catch { }
    [pscustomobject]@{ P = $p; Saida = $p.StandardOutput.ReadToEndAsync(); Erro = $p.StandardError.ReadToEndAsync() }
}
function Wait-Prog($x) {
    $x.P.WaitForExit()
    [pscustomobject]@{ Codigo = $x.P.ExitCode; Texto = ($x.Saida.Result + $x.Erro.Result).TrimEnd() }
}
function Start-Mode([string]$d, [string]$modo) {
    $dados = Join-Path $d "dados-$modo"; Copy-Item (Join-Path $d 'dados') $dados -Recurse
    # As cenas foram montadas com as magias dele até 23/12 (magias.txt). Em 24/12 ele acrescentou o Sifão de Vida (F2): as fotos não têm esse ícone, e o teste reprovava a versão sem
    # defeito nenhum. Só 'teclas' e 'janela' conferem a configuração dele como está hoje
    if ($modo -notin 'teclas', 'janela') { $ini = Join-Path $dados 'config.ini'; @(Get-Content $ini -Encoding utf8 | Where-Object { $_ -notmatch '^(KeyOpener|SpellBinds)=' }) + @(Get-Content (Join-Path $PSScriptRoot 'magias.txt') -Encoding utf8) | Set-Content $ini -Encoding utf8BOM }
    Start-Prog "$d\Testes.exe" @($modo, $PSScriptRoot, $quadros, (Join-Path $d 'saida')) $dados
}

# as cópias de testes antigos (mais de 1 dia) saem daqui
Get-ChildItem $env:TEMP -Directory -Filter 'nvs-testes-*' | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-1) } | ForEach-Object { try { [IO.Directory]::Delete($_.FullName, $true) } catch { } }   # o Remove-Item levou 4 min em 24/12
$ruim = @()
if (-not $Fonte) { $Fonte = Join-Path $raiz 'codigo' }
New-Item -ItemType Directory -Force $tmp | Out-Null
$zip = Join-Path $tmp 'pub.zip'; $pubDir = Join-Path $tmp 'pub-fonte'
git -C $raiz archive --format=zip -o $zip $Contra codigo/src codigo/assets codigo/addon
if ($LASTEXITCODE -ne 0) { throw "não achei $Contra" }
Expand-Archive $zip $pubDir
$cn = Build-Copy 'novo' $Fonte
$cp = Build-Copy 'publicada' (Join-Path $pubDir 'codigo')
$novo = Wait-Copy $cn; $pub = Wait-Copy $cp

$rodando = [ordered]@{}
foreach ($m in 'olhos', 'cenas', 'cenas2', 'cenas3', 'luta', 'luta2', 'uivo', 'combate', 'alvo', 'virar', 'virar2', 'varinha', 'loot', 'loot2', 'aviso', 'chao', 'queda', 'queda2', 'queda3', 'queda4', 'camera', 'icones', 'descanso', 'chat', 'telegram', 'frente', 'teclas', 'addon', 'regua', 'janela') { $rodando[$m] = Start-Mode $novo $m }
$rodandoPub = foreach ($m in 'olhos', 'teclas') { Start-Mode $pub $m }
foreach ($m in $rodando.Keys) {
    $r = Wait-Prog $rodando[$m]
    Write-Host ("== $m ({0:0} s)" -f ($rodando[$m].P.ExitTime - $rodando[$m].P.StartTime).TotalSeconds); Write-Host $r.Texto
    if ($r.Codigo -ne 0) { $ruim += $m }
}
$rodandoPub | ForEach-Object { $null = Wait-Prog $_ }

Write-Host "== comparação com a versão publicada ($Contra)"
foreach ($par in @('olhos', 'leituras.txt'), @('teclas', 'teclas.txt')) {
    $a = "$pub\saida\$($par[1])"; $b = "$novo\saida\$($par[1])"
    if (-not (Test-Path $a) -or -not (Test-Path $b)) { Write-Host "  FALHOU: não deu para comparar $($par[1])"; $ruim += 'comparação'; continue }
    $velho = @{}; Get-Content $a -Encoding utf8 | ForEach-Object { $p = $_ -split '\|', 3; $velho["$($p[0])|$($p[1])"] = $p[2] }
    $n = 0; $dif = 0; $vistos = @{}
    foreach ($l in Get-Content $b -Encoding utf8) {
        $p = $l -split '\|', 3; $k = "$($p[0])|$($p[1])"; $n++; $vistos[$k] = 1
        if ($velho.ContainsKey($k) -and $velho[$k] -ceq $p[2]) { continue }
        $querido = $Mudou -contains $p[1]
        Write-Host "  $(if ($querido) { 'mudou (esperado)' } else { 'MUDOU' }): $k  publicada=$($velho[$k])  nova=$($p[2])"
        if (-not $querido) { $dif++ }
    }
    foreach ($k in $velho.Keys) { if (-not $vistos.ContainsKey($k) -and $Mudou -notcontains ($k -split '\|')[1]) { Write-Host "  SUMIU: $k"; $dif++ } }
    Write-Host "  $($par[1]): $n valores comparados, $dif diferença(s) sem explicação"
    if ($dif -gt 0 -or $n -eq 0) { $ruim += "comparação de $($par[0])" }
}

Write-Host "imagens para conferir a olho: $novo\saida\regua.png e janela.png"
if ($ruim.Count) { Write-Host "NÃO PUBLICAR — falhou: $($ruim -join ', ')"; exit 1 }
Write-Host 'TUDO CERTO — pode publicar'
exit 0
