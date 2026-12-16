#!/bin/sh
# Build NvsHunting.exe (.NET Framework 4.x, runs on Windows 10/11 without installing anything).
# Needs: mono-devel (mcs) and binutils-mingw-w64-x86-64 (windres).
set -e
cd "$(dirname "$0")"
x86_64-w64-mingw32-windres --preprocessor=cat res/app.rc -O res -o res/app.res
mkdir -p out
mcs -sdk:4.5 -target:winexe -platform:anycpu -optimize+ -codepage:utf8 -out:out/NvsHunting.exe \
    -win32res:res/app.res -resource:assets/buff.png,buff.png -resource:assets/frame_win.png,frame_win.png -resource:assets/frame_bar.png,frame_bar.png -resource:assets/potion_back.png,potion_back.png -resource:assets/potion_front.png,potion_front.png \
    -r:System.Windows.Forms -r:System.Drawing -r:System.Core src/*.cs
