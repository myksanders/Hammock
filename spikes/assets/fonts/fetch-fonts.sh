#!/usr/bin/env bash
# Downloads fonts too large to commit. Safe to re-run.
set -euo pipefail
cd "$(dirname "$0")"
[ -f NotoSerifJP-Regular.ttf ] || curl -sSfo NotoSerifJP-Regular.ttf \
  https://fonts.gstatic.com/s/notoserifjp/v34/xn71YHs72GKoTvER4Gn3b5eMRtWGkp6o7MjQ2bwxOubA.ttf
