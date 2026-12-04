#!/usr/bin/env bash
# VPS harness: one Interactive Server run in containers on a private network, optional network shaping.
#   NAME=x PATHQ='/bench3?...' [SHAPE=netem|proxy|none] [RATE=1mbit] [OWD=75 (one-way ms)] [JITTER=0] [LOSS=0] [SRVENV='-e K=V'] [CLIENT=vdrive.mjs] ./run-web.sh
set -u
ROOT=$(cd "$(dirname "$0")/../.." && pwd); RES=$ROOT/results/v4/raw; mkdir -p "$RES"
SHAPE=${SHAPE:-none}; RATE=${RATE:-1gbit}; OWD=${OWD:-0}; JITTER=${JITTER:-0}; LOSS=${LOSS:-0}; CLIENT=${CLIENT:-vdrive.mjs}; TIMEOUT=${TIMEOUT:-900}
NETEM="tc qdisc add dev eth0 root netem limit 100000 rate $RATE delay ${OWD}ms ${JITTER}ms loss ${LOSS}%"
docker rm -f sts-srv-$NAME >/dev/null 2>&1
SRVSHAPE=":"; [ "$SHAPE" = netem ] && SRVSHAPE="$NETEM"
docker run -d --name sts-srv-$NAME --network stsnet --network-alias sts-srv --cap-add NET_ADMIN --cpus=${SRVCPUS:-4} --memory=${SRVMEM:-4g} \
  -v $ROOT/out/sts-web:/app -v $RES:/results -e STS_RESULTS=/results -e STS_METRICS=/results/$NAME.metrics.jsonl -e STS_METRICS_SEC=${METSEC:-5} \
  -e ASPNETCORE_ENVIRONMENT=Production -e Logging__LogLevel__Default=Warning -e STS_DATA=/tmp/stsdata ${SRVENV:-} \
  sts-srv bash -c "$SRVSHAPE; exec dotnet /app/Sts.Web.dll --urls http://0.0.0.0:5000" >/dev/null
( while docker inspect sts-srv-$NAME >/dev/null 2>&1; do docker stats --no-stream --format '{{.CPUPerc}} {{.MemUsage}} {{.NetIO}}' sts-srv-$NAME 2>/dev/null | sed "s/^/$(date +%s%3N) /"; sleep 2; done ) > $RES/$NAME.dockerstats.txt 2>/dev/null &
SAMPLER=$!
sleep 2
CLISHAPE=":"; [ "$SHAPE" = netem ] && CLISHAPE="$NETEM"
docker run --rm --name sts-cli-$NAME --network stsnet --cap-add NET_ADMIN --ipc=host -v $ROOT/bench/v4:/scripts:ro -v $RES:/results \
  -e NAME=$NAME -e PATHQ="$PATHQ" -e SHAPE=$SHAPE -e RATE=$RATE -e OWD=$OWD -e TIMEOUT=$TIMEOUT -e EXTRA="${EXTRA:-}" -e CLIENTS="${CLIENTS:-1}" -e PROXYFIX="${PROXYFIX:-0}" \
  sts-client bash -c "$CLISHAPE; cp /scripts/*.mjs /w/ && cd /w && node $CLIENT" 2>&1 | tail -${TAIL:-5}
docker logs sts-srv-$NAME > $RES/$NAME.server.log 2>&1
docker rm -f sts-srv-$NAME >/dev/null 2>&1; kill $SAMPLER 2>/dev/null
