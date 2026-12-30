#!/usr/bin/env bash
set -eu
# Use on manually reviewed files only. From repository root.
echo 'static class Generated {'
tail -2 generation/open-prompt.txt
sed 's/ \[end of text\].*//' "generation/free/$1.txt"
echo '}'
