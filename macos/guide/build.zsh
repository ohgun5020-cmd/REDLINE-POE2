#!/bin/zsh
set -eu
cd "${0:A:h}"
mkdir -p .cache
stage="$(mktemp -d "$PWD/.cache/guide.XXXXXXXX")"
printf '%s\n' "$stage" > .cache/stage-dir
folder="$stage/POE2 길잡이.app"
mkdir -p "$folder/Contents/MacOS" "$folder/Contents/Resources"
cat > "$folder/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>com.codex.poe2-guide</string>
<key>CFBundleDisplayName</key><string>POE2 길잡이</string>
<key>CFBundleExecutable</key><string>POE2Guide</string>
<key>CFBundleName</key><string>POE2 길잡이</string>
<key>CFBundleVersion</key><string>2</string>
<key>CFBundleShortVersionString</key><string>2.0</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSMinimumSystemVersion</key><string>14.2</string>
<key>LSUIElement</key><true/>
<key>LSMultipleInstancesProhibited</key><true/>
<key>NSHighResolutionCapable</key><true/>
<key>NSScreenCaptureUsageDescription</key><string>지포스 나우의 패스 오브 엑자일 2 지역명과 목표를 읽어 공략을 표시합니다. 이미지나 문구는 전송하거나 저장하지 않습니다.</string>
<key>NSInputMonitoringUsageDescription</key><string>보조 모드에서 게임 창의 Tab 단축키를 확인합니다.</string>
</dict></plist>
PLIST
cp guides.txt '사용 안내.txt' ../../licenses/THIRD-PARTY.txt "$folder/Contents/Resources/"
/usr/bin/swiftc -O -swift-version 5 -target arm64-apple-macosx14.2 *.swift -o "$folder/Contents/MacOS/POE2Guide"
/usr/bin/codesign --force --sign - --identifier com.codex.poe2-guide "$folder"
/usr/bin/codesign --verify --strict "$folder"
if [[ ${1:-} != --stage ]]; then "$folder/Contents/MacOS/POE2Guide" --qa; fi
