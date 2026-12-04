FROM mcr.microsoft.com/dotnet/aspnet:11.0
RUN apt-get update -qq && apt-get install -y -qq iproute2 procps >/dev/null && rm -rf /var/lib/apt/lists/*
WORKDIR /app
