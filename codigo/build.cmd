@echo off
rem Compila o NvsHunting.exe no Windows SEM instalar nada:
rem usa o compilador C# que já vem com o .NET Framework 4.x do Windows 10/11.
rem O código é C# 5 (verificado com mcs -langversion:5), compatível com esse csc.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe do .NET Framework 4 nao encontrado.
  exit /b 1
)
if not exist out mkdir out
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
  /out:out\NvsHunting.exe ^
  /win32manifest:res\app.manifest /win32icon:res\icon.ico ^
  /resource:assets\buff.png,buff.png /resource:assets\frame_win.png,frame_win.png /resource:assets\frame_bar.png,frame_bar.png /resource:assets\potion_back.png,potion_back.png /resource:assets\potion_front.png,potion_front.png ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  src\*.cs
set ERR=%ERRORLEVEL%
if not %ERR%==0 (echo FALHOU com codigo %ERR% & exit /b %ERR%)
rem 4.28: a versao gravada no .exe vem do Program.Version (src\AssemblyInfo.cs) - o atualizador confere este numero
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "(Get-Item 'out\NvsHunting.exe').VersionInfo.FileVersion"`) do set FV=%%v
echo OK: out\NvsHunting.exe (versao gravada: %FV%)
exit /b 0
