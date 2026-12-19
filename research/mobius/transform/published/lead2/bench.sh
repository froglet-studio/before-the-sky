#!/bin/sh
# The one benchmark run of the recipe frozen in frozen_recipe.json (bars.json says when it may run).
#   CFVIEW=<the compiled ../verify/cfview> [ARM=lead2png LEAD2_PICTURES=<folder of the authors' fdb_K.png>] sh bench.sh <their repo> <gt_codes.json> <the frozen method's run folder> <work dir> <the verification's image dir>
# Step 1 is the recipe; steps 2 to 4 are the verification's own renderer, scorer and table (../verify/), unchanged.
set -e
REPO=$1; GT=$2; RUNS=$3; W=$4; IMG=$5; S=$(cd "$(dirname "$0")" && pwd); ARM=${ARM:-lead2}
: "${CFVIEW:?set CFVIEW to the compiled renderer (see ../verify/cfview.c)}"; export CFVIEW
mkdir -p $W; cd $S
python3 lead2.py polish $GT $RUNS@ours:rows $W/pol 4000 0.02 128 > $W/pol.log 2>&1
python3 lead2.py polish $GT $W/pol $W/fine 3000 0.01 256 16000 40 > $W/fine.log 2>&1
python3 lead2.py export $GT $W/fine $W/${ARM}_codes.json
for first in 0 25 50 75; do python3 ../verify/verify.py render $REPO $IMG $ARM $W/${ARM}_codes.json maps $first 25 > $W/render_$first.log 2>&1 & done; wait
python3 ../verify/verify.py score $REPO $IMG $ARM > $W/score.log 2>&1
python3 ../verify/verify_table.py $IMG $GT $W/table.json their_code evol ours rand bestof $( [ "$ARM" = lead2 ] || echo lead2 ) $ARM > $W/table.log 2>&1
echo BENCH DONE >> $W/table.log
