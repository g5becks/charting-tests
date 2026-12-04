FROM mcr.microsoft.com/playwright:v1.65.2-noble
RUN apt-get update -qq && apt-get install -y -qq iproute2 >/dev/null && rm -rf /var/lib/apt/lists/*
WORKDIR /w
RUN npm init -y >/dev/null && npm i -s playwright@1.65.2 >/dev/null 2>&1
