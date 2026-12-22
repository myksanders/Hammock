#!/usr/bin/env bash
# Builds LittleCMS 2 (MIT, licenses/littlecms.txt), Hammock's colour engine (ADR 0007, ADR 0040), from its pinned source
# release into one native library for the system this runs on: liblcms2.so (Linux), liblcms2.dylib (macOS) or
# lcms2.dll (Windows, in Git Bash). CI runs it before building; it needs curl, tar and a C compiler (cc or clang).
#
#   tools/build-lcms.sh [output folder]      (default: src/Hammock.ColourManagement/native)
set -euo pipefail

VERSION=2.20
SHA256=49908a4492fe7fc886517d636474bd953ebe698d38ecd3ee5862dfa308dd43ae

out="${1:-$(dirname "$0")/../src/Hammock.ColourManagement/native}"
mkdir -p "$out"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

curl -fsSL --retry 4 --retry-delay 5 --retry-all-errors -o "$work/lcms.tar.gz" \
  "https://codeload.github.com/mm2/Little-CMS/tar.gz/refs/tags/lcms$VERSION"
actual="$( (sha256sum "$work/lcms.tar.gz" 2>/dev/null || shasum -a 256 "$work/lcms.tar.gz") | cut -d' ' -f1)"
if [ "$actual" != "$SHA256" ]; then
  echo "LittleCMS $VERSION download doesn't match its checksum ($actual): refusing to build it." >&2
  exit 1
fi

tar xzf "$work/lcms.tar.gz" -C "$work"
src="$work/Little-CMS-lcms$VERSION"
compiler="$(command -v clang || command -v cc)"
case "$(uname -s)" in
  Linux)
    "$compiler" -O2 -shared -fPIC -I"$src/include" "$src"/src/*.c -lm -o "$out/liblcms2.so" ;;
  Darwin)
    "$compiler" -O2 -dynamiclib -install_name @rpath/liblcms2.dylib -I"$src/include" "$src"/src/*.c -o "$out/liblcms2.dylib" ;;
  MINGW*|MSYS*|CYGWIN*)
    "$compiler" -O2 -shared -DCMS_DLL -DCMS_DLL_BUILD -I"$src/include" "$src"/src/*.c -o "$out/lcms2.dll" ;;
  *)
    echo "Don't know how to build LittleCMS on $(uname -s)." >&2
    exit 1 ;;
esac

echo "Built LittleCMS $VERSION in $out"
