#!/usr/bin/env bash
# Samples RSS/CPU of the desktop shell and the WebKit processes started after launch, every $2 s, until $1 (pid) exits.
# Output: one line per sample: epoch_ms kind pid rss_kb cputime
PID=$1; EVERY=${2:-5}; BEFORE=$(/bin/ps -axo pid= | tr -d ' ' | sort -n)
while kill -0 $PID 2>/dev/null; do
  t=$(python3 -c 'import time;print(int(time.time()*1000))')
  /bin/ps -axo pid=,rss=,time=,command= | while read -r p rss tm cmd; do
    k=""
    case "$cmd" in *"Sts.Desktop"*) [ "$p" = "$PID" ] && k=app ;; *com.apple.WebKit.WebContent*) k=webcontent ;; *com.apple.WebKit.GPU*) k=gpu ;; *com.apple.WebKit.Networking*) k=net ;; esac
    [ -n "$k" ] && ! grep -qx "$p" <<< "$BEFORE" && echo "$t $k $p $rss $tm"
  done
  sleep $EVERY
done
