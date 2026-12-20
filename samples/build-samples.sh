#!/usr/bin/env bash
# Zips each sample folder into the web app's wwwroot/samples folder.
# Run from anywhere:  ./samples/build-samples.sh
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
out="$here/../src/QuizTrainer/wwwroot/samples"
mkdir -p "$out"
for dir in gof-patterns lotr; do
  rm -f "$out/$dir.zip"
  (cd "$here/$dir" && zip -qr -X "$out/$dir.zip" quiz.json images)
  echo "wrote $out/$dir.zip"
done
