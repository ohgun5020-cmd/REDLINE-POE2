#!/bin/zsh
# Run from an Apple Silicon Mac with Xcode command line tools.
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -s)" != Darwin || "$(uname -m)" != arm64 ]]; then
  print -u2 "Apple Silicon Mac에서 터미널을 열고 실행하세요."
  exit 1
fi
xcrun --find swiftc >/dev/null
zsh price/scripts/kr_core.zsh
zsh price/scripts/kr_test.zsh
zsh price/scripts/kr_build.zsh
zsh guide/build.zsh
mkdir -p ../dist
stage="$(mktemp -d "$PWD/../dist/.mac-build.XXXXXXXX")"
out="$stage/REDLINE POE2"
mkdir -p "$out"
ditto "$(cat price/.cache/build-path)" "$out/PoEPriceCheck KR.app"
ditto "$(cat guide/.cache/stage-dir)/POE2 길잡이.app" "$out/POE2 길잡이.app"
cp ../licenses/THIRD-PARTY.txt price/KR-사용법.txt ../LICENSE "$out/"
cp guide/'사용 안내.txt' "$out/길잡이-사용법.txt"
cp ../REDLINE-PC.html "$out/"
for app in "$out"/*.app; do
  codesign --verify --strict "$app"
  plutil -lint "$app/Contents/Info.plist"
  exe=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$app/Contents/Info.plist")
  lipo "$app/Contents/MacOS/$exe" -verify_arch arm64
done
archive=REDLINE-POE2-macOS-arm64-v1.2.0.zip
ditto -c -k --sequesterRsrc --keepParent "$out" "$stage/$archive"
unzip -tq "$stage/$archive"
mv "$stage/$archive" ../dist/
(cd ../dist && shasum -a 256 "$archive" > "$archive.sha256")
print "완료  dist/$archive"
