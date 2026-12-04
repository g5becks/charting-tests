#!/usr/bin/env bash
cd "$(dirname "$0")"
TIMEOUT=600 NAME=net-1g-raw SHAPE=netem RATE=1gbit OWD=0.5 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-1g-deflate SHAPE=netem RATE=1gbit OWD=0.5 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-100m-raw SHAPE=netem RATE=100mbit OWD=10 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-100m-deflate SHAPE=netem RATE=100mbit OWD=10 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-25m-raw SHAPE=netem RATE=25mbit OWD=25 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-25m-deflate SHAPE=netem RATE=25mbit OWD=25 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-5m-raw SHAPE=netem RATE=5mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-5m-deflate SHAPE=netem RATE=5mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-1m-raw SHAPE=netem RATE=1mbit OWD=75 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-1m-deflate SHAPE=netem RATE=1mbit OWD=75 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-512k-raw SHAPE=netem RATE=512kbit OWD=100 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=600 NAME=net-512k-deflate SHAPE=netem RATE=512kbit OWD=100 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500&codec=deflate' ./run-web.sh
TIMEOUT=600 NAME=net-25m-jitter-loss SHAPE=netem RATE=25mbit OWD=25 JITTER=10 LOSS=1 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=1&initial=500' ./run-web.sh
TIMEOUT=300 NAME=proxy-v3-4m-1 SHAPE=proxy RATE=4mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=0' ./run-web.sh
TIMEOUT=300 NAME=proxy-v3-4m-2 SHAPE=proxy RATE=4mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=0' ./run-web.sh
TIMEOUT=300 NAME=proxy-v3-4m-3 SHAPE=proxy RATE=4mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=0' ./run-web.sh
TIMEOUT=300 NAME=proxy-fixed-4m PROXYFIX=1 SHAPE=proxy RATE=4mbit OWD=50 TAIL=1 PATHQ='/bench3?mode=remote&lib=kline&n=20000&win=5000&ind=4&vis=500&secs=6&engine=0' ./run-web.sh
