#!/usr/bin/env bash
set -eu
mkdir -p "$1"
for tag in q s; do
 model="$QWEN"
 if [ "$tag" = s ]; then model="$SMOL"; fi
 llama-cli -m "$model" -t 4 -c 1024 -n 320 --temp 0 --seed 11 -no-cnv --no-warmup --no-display-prompt --simple-io -f open-prompt.txt > "$1/$tag.txt"
done
