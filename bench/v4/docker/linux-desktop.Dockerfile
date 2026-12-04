# Linux desktop run of the PhotinoX shell: WebKitGTK 4.1 + Xvfb (no desktop environment installed on the host)
FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends libwebkit2gtk-4.1-0 libgtk-3-0 xvfb xauth dbus-x11 ca-certificates libicu74 procps fonts-dejavu-core libnotify4 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
