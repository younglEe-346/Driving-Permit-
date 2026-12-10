#!/bin/bash
# usage: film.sh <chapter...>   films the chapters one after another (one Unity Editor at a time)
source "$(dirname "$0")/env.sh"
mkdir -p "$DEMO/takes"
for c in "$@"; do
  echo "== $c $(date +%T)"
  timeout 3600 "$UNITY" -projectPath "$FILM" -executeMethod DemoRecorder.Run -demoChapter "$c" \
    -demoOut "$DEMO/takes" -logFile "$DEMO/takes/$c.log"
  echo "exit $?"
  grep -h "RESULT\|TP[0-9]\|FAULT\|time limit" "$DEMO/takes/$c.timeline.txt" 2>/dev/null | head -12
done
echo "== done $(date +%T)"
