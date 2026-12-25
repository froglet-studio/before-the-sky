#!/bin/sh
# The one benchmark run of the gradient polish whose plan is fixed in sharp_bars.json (amended_7). It may run only
# after gates 1 and 2 of that file have passed. Start: the recipe's results on the authors' picture files.
#   CFVIEW=<the compiled ../verify/cfview> JUDGE_SO=<the compiled judge_draw.c> LEAD2_PICTURES=<folder of the authors' fdb_K.png> \
#     sh bench_sharp.sh <their repo> <gt_codes.json> <the recipe's results (bench.sh's work dir)/fine> <work dir> <the verification's image dir>
# Step 1 is the polish; the rest is the verification's own renderer, scorer and table (../verify/), with the same view draw as every earlier arm.
set -e
REPO=$1; GT=$2; FINE=$3; W=$4; IMG=$5; S=$(cd "$(dirname "$0")" && pwd); ARM=sharp
: "${CFVIEW:?set CFVIEW to the compiled renderer (see ../verify/cfview.c)}"; : "${LEAD2_PICTURES:?set LEAD2_PICTURES to the folder of the authors' picture files}"; export CFVIEW LEAD2_PICTURES
PLAN=$(python3 -c "import json,sys; print(json.load(open(sys.argv[1]))['amended_7']['plan'])" $S/sharp_bars.json)
mkdir -p $W; cd $S
python3 grad.py polish $GT $FINE $W/sharp "$PLAN" > $W/sharp.log 2>&1
python3 lead2.py export $GT $W/sharp $W/${ARM}_codes.json
for first in 0 25 50 75; do python3 ../verify/verify.py render $REPO $IMG $ARM $W/${ARM}_codes.json maps $first 25 > $W/render_$first.log 2>&1 & done; wait
python3 ../verify/verify.py score $REPO $IMG $ARM > $W/score.log 2>&1
python3 ../verify/verify_table.py $IMG $GT $W/table.json their_code evol ours lead2png $ARM > $W/table.log 2>&1
echo BENCH DONE >> $W/table.log
