# WoW de mentira: o bot de verdade caça num mundo simulado (testes\Mundo.cs), com o tempo andando muito mais rápido que o normal.
#   pwsh -NoProfile -File codigo\testes\mundo.ps1 [-Seg 1800] [-Sementes '1,2,3'] [-Cenarios 'normal,perigo'] [-Fonte <pasta codigo>] [-Juntos 4] [-Foto <início do nome>] [-Ajuste "Chave=valor"] [-Saida <pasta>] [-Aprendizado <arquivo>]
# (as listas vão entre aspas: sem elas o pwsh separa os números e eles caem nos outros parâmetros)
# Cenários: normal, dois, perigo, resiste, semalma, tonto, costas, outros, bolsa, vazio, armadura, fraco, pausa, lento, foge, petfraco, torto, ataca, chega, rochas, morro, semfarol, semrota, semclique, urso, seco, semexp, queda, ou "todos".
# -Aprendizado: um aprendizado.ini parado no tempo. Para comparar duas versões enquanto ele caça: sem isso a 2ª versão começa sabendo mais que a 1ª e a mesma semente dá outra caçada.
# Dois ou mais juntos com +: "dois+rochas". Qualquer um pode ser em outro chão: "normal@noite" (noite, grama, vermelho, neve, marrom, laranja, cinza, roxo, hibernia).
# Como no testar.ps1, trabalha numa CÓPIA do código com teclado, mouse, tela, relógio e pasta de dados trocados: não toca no WoW nem no config.ini.
param([int]$Seg = 1800, [string[]]$Sementes = @('1'), [string[]]$Cenarios = @('normal'), [string]$Fonte = '', [int]$Juntos = 4, [string]$Foto = '', [string[]]$Ajuste = @(), [string]$Saida = '', [string]$Aprendizado = '')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$dele = Join-Path $env:APPDATA 'NvsHunting'
$tmp = Join-Path $env:TEMP ('nvs-mundo-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not $Fonte) { $Fonte = Join-Path $raiz 'codigo' }
if (-not $Saida) { $Saida = Join-Path $tmp 'saida' }
if ($Foto -and -not [IO.Path]::IsPathRooted($Foto)) { $Foto = Join-Path $Saida $Foto }   # tem um pedaço de print dele: nunca na pasta do repositório
$Sementes = @($Sementes | ForEach-Object { $_ -split ',' }); $Cenarios = @($Cenarios | ForEach-Object { $_ -split ',' })
if ($Cenarios -contains 'todos') { $Cenarios = 'normal', 'dois', 'perigo', 'resiste', 'semalma', 'tonto', 'costas', 'outros', 'bolsa', 'vazio', 'armadura', 'fraco', 'pausa', 'lento', 'foge', 'petfraco', 'torto', 'ataca', 'chega', 'rochas', 'morro', 'semfarol', 'semrota', 'semclique', 'urso', 'seco', 'semexp', 'queda', 'normal@noite', 'normal@grama', 'normal@vermelho', 'normal@neve' }

function Edit-Copy([string]$arquivo, [string]$de, [string]$para, [int]$vezes = 1) {
    $t = [IO.File]::ReadAllText($arquivo).Replace("`r`n", "`n")
    $n = ([regex]::Matches($t, [regex]::Escape($de))).Count
    if ($vezes -gt 0 -and $n -ne $vezes) { throw "mundo.ps1 precisa ser atualizado: '$de' aparece $n vez(es) em $arquivo (esperava $vezes)" }
    if ($n) { [IO.File]::WriteAllText($arquivo, $t.Replace($de, $para)) }
}

Get-ChildItem $env:TEMP -Directory -Filter 'nvs-mundo-*' | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-1) } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
$s = Join-Path $tmp 'src'; $dados = Join-Path $tmp 'dados'
New-Item -ItemType Directory -Force $dados, $Saida | Out-Null
Copy-Item (Join-Path $Fonte 'src') $s -Recurse
Edit-Copy "$s\Config.cs" 'Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NvsHunting")' 'Environment.GetEnvironmentVariable("NVS_TESTE_DADOS")'
Edit-Copy "$s\Native.cs" 'Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));' 'Palco.Tecla(i);' 2
Edit-Copy "$s\Native.cs" '            Native.SetCursorPos(x, y);' '            Palco.Mouse(x, y);'
Edit-Copy "$s\Native.cs" "public static IntPtr ForegroundWow()`n        {" "public static IntPtr ForegroundWow()`n        {`n            if (Palco.Teclas != null) return Palco.NaFrente ? (IntPtr)1 : IntPtr.Zero;"
Edit-Copy "$s\Native.cs" "public static Frame Capture(IntPtr h)`n        {" "public static Frame Capture(IntPtr h)`n        {`n            if (Palco.Teclas != null) return Palco.Tela();"
Edit-Copy "$s\Native.cs" "public static bool Owns(IntPtr h, Point p)`n        {" "public static bool Owns(IntPtr h, Point p)`n        {`n            if (Palco.Teclas != null) return true;" 0   # 0 = as versões antigas não têm
Edit-Copy "$s\Beacon.cs" "static string[] WowDirs()`n        {" "static string[] WowDirs()`n        {`n            if (Palco.Teclas != null) return new string[0];"
Edit-Copy "$s\MainForm.cs" 'Background("Atualização", CheckUpdate);   // procura' '// procura'
Edit-Copy "$s\Ocr.cs" "public static List<string> Lines(Bitmap bmp)`n        {" "public static List<string> Lines(Bitmap bmp)`n        {`n            Palco.Leu();"
foreach ($f in Get-ChildItem $s -Filter *.cs) {   # o relógio: tudo que pergunta as horas ou dorme
    Edit-Copy $f.FullName 'DateTime.Now' 'Relogio.Agora' 0; Edit-Copy $f.FullName 'Environment.TickCount' 'Relogio.Tique' 0
    Edit-Copy $f.FullName 'System.Threading.Thread.Sleep' 'Relogio.Dorme' 0
}
Get-Content (Join-Path $dele 'config.ini') -Encoding utf8 | Where-Object { $l = $_; $l -notmatch '^(Tg|WowDir)' -and -not ($Ajuste | Where-Object { $l.StartsWith(($_ -split '=')[0] + '=') }) } | Set-Content (Join-Path $dados 'config.ini') -Encoding utf8BOM
# as magias que este mundo conhece (magias.txt), e não as dele de hoje: em 24/12 ele acrescentou o Sifão de Vida (F2), que aqui não faria nada
$ini = Join-Path $dados 'config.ini'; $linhas = @(Get-Content $ini -Encoding utf8)
foreach ($m in Get-Content (Join-Path $PSScriptRoot 'magias.txt') -Encoding utf8) { $chave = ($m -split '=')[0] + '='; if (-not ($Ajuste | Where-Object { $_.StartsWith($chave) })) { $linhas = @($linhas | Where-Object { -not $_.StartsWith($chave) }) + $m } }
Set-Content $ini $linhas -Encoding utf8BOM
if ($Ajuste) { Add-Content (Join-Path $dados 'config.ini') $Ajuste -Encoding utf8 }
Copy-Item (Join-Path $dele 'site') $dados -Recurse
if (-not $Aprendizado) { $Aprendizado = Join-Path $dele 'aprendizado.ini' }
if (Test-Path $Aprendizado) { Copy-Item $Aprendizado (Join-Path $dados 'aprendizado.ini') }
$res = 'buff.png', 'frame_win.png', 'frame_bar.png', 'potion_back.png', 'potion_front.png' | ForEach-Object { "/resource:$Fonte\assets\$_,$_" }
$txt = & $csc /nologo /target:exe /platform:x64 /optimize+ /debug:pdbonly /codepage:65001 /warn:0 /main:NvsHunting.Simulador "/out:$tmp\Mundo.exe" $res /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "$s\*.cs" (Join-Path $PSScriptRoot 'Mundo.cs')
if ($LASTEXITCODE -ne 0) { $txt | Select-String 'error' | Select-Object -First 15 | ForEach-Object { "$_" }; throw 'não compilou' }

$fila = [Collections.Queue]::new(); foreach ($c in $Cenarios) { foreach ($n in $Sementes) { $fila.Enqueue(@($c, $n)) } }
$rodando = @(); $ruim = 0; $t0 = Get-Date
while ($fila.Count -or $rodando.Count) {
    while ($fila.Count -and $rodando.Count -lt $Juntos) {
        $c, $n = $fila.Dequeue(); $d = Join-Path $tmp "dados-$c-$n"; Copy-Item $dados $d -Recurse
        $si = [Diagnostics.ProcessStartInfo]::new("$tmp\Mundo.exe"); $si.UseShellExecute = $false; $si.CreateNoWindow = $true; $si.RedirectStandardOutput = $true; $si.RedirectStandardError = $true
        $si.StandardOutputEncoding = [Text.Encoding]::UTF8; $si.Environment['NVS_TESTE_DADOS'] = $d
        foreach ($x in @("$Seg", "$n", $c, (Join-Path $dele 'testes\quadros'), (Join-Path $Saida "$c-$n.txt")) + @($Foto | Where-Object { $_ })) { $si.ArgumentList.Add($x) }
        $p = [Diagnostics.Process]::Start($si); try { $p.PriorityClass = 'BelowNormal' } catch { }
        $rodando += [pscustomobject]@{ P = $p; Nome = "$c-$n"; Out = $p.StandardOutput.ReadToEndAsync(); Err = $p.StandardError.ReadToEndAsync() }
    }
    Start-Sleep -Milliseconds 150
    foreach ($r in @($rodando | Where-Object { $_.P.HasExited })) {
        Write-Host ("== {0} ({1:0} s de verdade)" -f $r.Nome, ($r.P.ExitTime - $r.P.StartTime).TotalSeconds); Write-Host ($r.Out.Result + $r.Err.Result).TrimEnd()
        if ($r.P.ExitCode -ne 0) { $ruim++ }
    }
    $rodando = @($rodando | Where-Object { -not $_.P.HasExited })
}
Write-Host ("tudo em {0:0} s — registros em {1}" -f ((Get-Date) - $t0).TotalSeconds, $Saida)
exit $ruim
