FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NamanganXalqiBot.csproj ./
RUN dotnet restore
COPY *.cs ./
RUN dotnet publish NamanganXalqiBot.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
RUN apt-get update && \
    apt-get install -y --no-install-recommends ffmpeg ca-certificates curl tzdata && \
    rm -rf /var/lib/apt/lists/*

ENV TZ=Asia/Tashkent
ENV PORT=10000
ENV DOTNET_EnableDiagnostics=0
ENV DOTNET_GCHeapHardLimit=0x11000000

WORKDIR /app
COPY --from=build /app/publish ./bin/
COPY config.cloud.json ./config.json
COPY sources.json ./sources.json

RUN BASE="https://huggingface.co/chusttumani/chusttumani-bot-src/resolve/main" && \
    mkdir -p /app/assets/gifs /app/backups && \
    for f in assets/watermark_badge_v4_hd.png assets/gifs/chust_morning_uz.mp4 assets/gifs/chust_crest_uz.mp4 assets/gifs/chust_evening_uz.mp4; do \
      curl -fsSL "$BASE/$f" -o "/app/$f"; \
    done && \
    echo '{}' > /app/state.json && chown -R app:app /app

USER app
EXPOSE 10000
ENTRYPOINT ["dotnet", "/app/bin/NamanganXalqiBot.dll"]
