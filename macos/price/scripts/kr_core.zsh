#!/bin/zsh
set -eu
cd "${0:A:h}/.."
mkdir -p .cache/bin
swiftc -j 3 -O -whole-module-optimization -target arm64-apple-macosx14.2 -swift-version 5 -module-name PoECore -parse-as-library -emit-module -emit-module-path .cache/bin/PoECore.swiftmodule -emit-library -static Sources/PoECore/*.swift -o .cache/bin/libPoECore.a
