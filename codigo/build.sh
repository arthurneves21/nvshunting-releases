#!/bin/sh
# Build NvsHunting.exe (.NET Framework 4.x, runs on Windows 10/11 without installing anything).
# Needs: mono-devel (mcs) and binutils-mingw-w64-x86-64 (windres).
set -e
cd "$(dirname "$0")"
# 4.28: a versão vem só do Program.Version (src/MainForm.cs) — copia para o res/app.rc antes do windres
V=$(sed -n 's/.*public const string Version = "\([0-9][0-9]*\)\.\([0-9][0-9]*\)".*/\1 \2/p' src/MainForm.cs | head -n 1)
MA=${V% *}; MI=${V#* }
[ -n "$MA" ] && [ -n "$MI" ] || { echo "Program.Version não encontrado em src/MainForm.cs"; exit 1; }
sed -i -e "s/^FILEVERSION .*/FILEVERSION $MA,$MI,0,0/" -e "s/^PRODUCTVERSION .*/PRODUCTVERSION $MA,$MI,0,0/" \
       -e "s/VALUE \"FileVersion\", \"[^\"]*\"/VALUE \"FileVersion\", \"$MA.$MI.0\"/" \
       -e "s/VALUE \"ProductVersion\", \"[^\"]*\"/VALUE \"ProductVersion\", \"$MA.$MI.0\"/" res/app.rc
x86_64-w64-mingw32-windres --preprocessor=cat res/app.rc -O res -o res/app.res
mkdir -p out
mcs -sdk:4.5 -target:winexe -platform:anycpu -optimize+ -codepage:utf8 -out:out/NvsHunting.exe \
    -win32res:res/app.res -resource:assets/buff.png,buff.png -resource:assets/frame_win.png,frame_win.png -resource:assets/frame_bar.png,frame_bar.png -resource:assets/potion_back.png,potion_back.png -resource:assets/potion_front.png,potion_front.png \
    -r:System.Windows.Forms -r:System.Drawing -r:System.Core src/*.cs
