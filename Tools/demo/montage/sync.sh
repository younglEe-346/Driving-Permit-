#!/bin/bash
# copy the game code from the project to the filming copy (the filming copy is never committed)
source "$(dirname "$0")/env.sh"
for d in Assets/Scripts Assets/Editor Assets/Tests; do cp -r "$REPO/$d/." "$FILM/$d/"; done
echo synced
