#!/usr/bin/env bash
# Runs the published linux-x64 shell under Xvfb in a container: the feasibility gate scenario + a short multi-window run.
set -u
ROOT=$(cd "$(dirname "$0")/../.." && pwd); RES=$ROOT/results/v4/raw; mkdir -p $RES
docker build -q -t sts-linux-desktop -f $ROOT/bench/v4/docker/linux-desktop.Dockerfile $ROOT/bench/v4/docker >/dev/null
for SC in gate; do
docker run --rm --name sts-lin-$SC --cpus=4 --memory=4g --shm-size=1g -v $ROOT/out/pkg-linux/STS-linux-x64:/app:ro -v $RES:/results \
  -e STS_SCENARIO=$SC -e STS_NAME=linux-$SC -e STS_RESULTS=/results -e STS_DATA=/tmp/sts -e STS_NO_EXTERNAL=1 -e STS_DESKTOP_LOG=/results/linux-$SC.log \
  -e Logging__LogLevel__Default=Warning -e WEBKIT_DISABLE_SANDBOX_THIS_IS_DANGEROUS=1 -e LIBGL_ALWAYS_SOFTWARE=1 \
  sts-linux-desktop bash -c "timeout 400 dbus-run-session -- xvfb-run -a -s '-screen 0 1920x1080x24' /app/Sts.Desktop > /results/linux-$SC.out 2>&1; echo EXIT=\$?"
done
