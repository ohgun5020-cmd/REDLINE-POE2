#!/bin/zsh
set -eu
cd "${0:A:h}/.."
mkdir -p .cache/bin
opts=(-swift-version 5 -target arm64-apple-macosx14.2 -I .cache/bin -L .cache/bin -lPoECore)
reader=(Sources/KRApp/SearchTerms.swift Sources/KRApp/Korean.swift Sources/KRApp/NameReader.swift Sources/KRApp/Crafting.swift)
app=($reader Sources/KRApp/{Appraisal,Market,PanelView,Session}.swift)
swiftc -swift-version 5 Sources/KRApp/SearchTerms.swift Tests/KRTests/Shared.swift -o .cache/bin/Shared
.cache/bin/Shared
for test in Check Read; do
    swiftc $opts $reader "Tests/KRTests/$test.swift" -o ".cache/bin/$test"
    ".cache/bin/$test"
done
for test in Campaign Panel Redline; do
    swiftc $opts $app "Tests/KRTests/$test.swift" -o ".cache/bin/$test"
    ".cache/bin/$test"
done
