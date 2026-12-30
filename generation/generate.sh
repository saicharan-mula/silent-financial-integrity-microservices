#!/usr/bin/env bash
set -eu
# From generation/ with llama.cpp b5046 and model paths supplied.
mkdir -p "$1"
for tag in q s; do
 model="$QWEN"
 if [ "$tag" = s ]; then model="$SMOL"; fi
 sha256sum "$model" | cut -d' ' -f1 > "$1/$tag.sha256"
 for seed in 11 23 37 53 71 97; do
   name="$tag$seed"
   llama-cli -m "$model" -t 4 -c 1024 -n 80 --temp 0.8 --top-p 0.95 --seed "$seed" -no-cnv --no-warmup --no-display-prompt --simple-io --grammar-file rules.gbnf -f prompt.txt > "$1/$name.txt"
   cat "$1/$name.txt"
 done
done
