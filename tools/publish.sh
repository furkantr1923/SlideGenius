#!/bin/bash
# Windows paketi: dist/SlideGenius klasörü, SlideGenius-Setup.exe ve taşınabilir zip
set -e; cd "$(dirname "$0")/.."; rm -rf dist; mkdir -p dist
dotnet publish src/SlideGenius.App -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o dist/SlideGenius
V=dist/SlideGenius/libvlc/win-x64; rm -rf $V/{include,lib,locale,lua,hrtfs} $V/*.lib
(cd $V/plugins; rm -rf gui control lua services_discovery stream_out access_output mux visualization keystore logger; rm -f codec/libx26* text_renderer/libsapi*)
makensis -V2 installer/SlideGenius.nsi
(cd dist && zip -qr SlideGenius-Windows.zip SlideGenius)
ls -la dist
