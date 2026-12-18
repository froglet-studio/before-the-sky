#!/bin/sh
# Download the published benchmark (Djeacoumar, Mujkanovic, Seidel, Leimkuehler 2025, "Learning Image Fractals Using Chaotic
# Differentiable Point Splatting") into a new directory outside this repository. Their files are theirs; nothing of them is kept here.
#   sh fetch.sh /path/to/new/dir
set -e
D="${1:?usage: sh fetch.sh <new empty dir>}"; mkdir -p "$D"; cd "$D"
for f in full_dataset.zip optimized_fractal_codes.zip; do curl -fsSL -o "$f" "https://chaotic-fractals.mpi-inf.mpg.de/data/$f"; done
unzip -q -o full_dataset.zip -d full; unzip -q -o optimized_fractal_codes.zip -d opt
echo "pictures: $(ls full/ifs | wc -l), codes: $(ls full/ifs_codes | wc -l), their outputs: $(ls opt/ours | wc -l)"
# then, from this folder:  python3 calibrate.py "$D" calibration.json;  python3 run.py "$D" runs;  python3 score.py "$D" runs scores.json;  python3 table.py scores.json calibration.json result.json
