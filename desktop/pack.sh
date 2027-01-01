#!/bin/sh
# pack.sh <folder>: the fonts and the languages, small, for the program (adeebometer-window.csproj calls it)
set -e
for f in ../assets/fonts/*.ttf; do gzip -9nc "$f" > "$1/font.$(basename "$f" .ttf).gz"; done
for c in fr es ar bn zh; do gzip -9nc "../knowledge/lang-$c.txt" > "$1/knowledge.lang-$c.gz"; done
for k in learn terms net-world net-cities; do gzip -9nc "../knowledge/$k.txt" > "$1/knowledge.$k.gz"; done
gzip -9nc words.txt > "$1/knowledge.words.gz"
