#!/bin/zsh
set -eu
cd "$(dirname "$0")/.."
mkdir -p .cache
stage="$(mktemp -d "$PWD/.cache/price.XXXXXXXX")"
out="$stage/PoEPriceCheck KR.app"
echo "$out" > .cache/build-path
mkdir -p "$out/Contents/MacOS" "$out/Contents/Resources"
cat > "$out/Contents/Info.plist" <<'PL'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>local.poepricecheck.kr</string>
<key>CFBundleDisplayName</key><string>PoEPriceCheck KR</string>
<key>CFBundleName</key><string>PoEPriceCheck KR</string>
<key>CFBundleExecutable</key><string>PoEPriceCheckKR</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleVersion</key><string>5</string>
<key>CFBundleShortVersionString</key><string>1.4</string>
<key>LSMinimumSystemVersion</key><string>14.2</string>
<key>LSUIElement</key><true/>
<key>LSMultipleInstancesProhibited</key><true/>
<key>NSHighResolutionCapable</key><true/>
<key>NSScreenCaptureUsageDescription</key><string>시세 단축키를 눌렀을 때 지포스 나우의 패스 오브 엑자일 2 아이템 설명을 맥에서 읽습니다. 화면과 인식 원문은 저장하거나 전송하지 않습니다.</string>
</dict></plist>
PL
cp -R Data/ko2 "$out/Contents/Resources/"
cp LICENSE "$out/Contents/Resources/"
cp ../../licenses/THIRD-PARTY.txt "$out/Contents/Resources/"
cp KR-사용법.txt "$out/Contents/Resources/사용 안내.txt"
swiftc -j 3 -swift-version 5 -O -whole-module-optimization -target arm64-apple-macosx14.2 -I .cache/bin -L .cache/bin -lPoECore Sources/KRApp/*.swift -o "$out/Contents/MacOS/PoEPriceCheckKR"
plutil -lint "$out/Contents/Info.plist"
codesign --force --sign - --identifier local.poepricecheck.kr "$out"
codesign --verify --strict --verbose=2 "$out"
echo "$out"
