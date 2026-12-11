# Cross-platform .NET 10 + FFmpeg Dockerfile tuned for Render Free (512MB RAM) & any Linux cloud host
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NamanganXalqiBot.csproj ./
RUN dotnet restore
COPY *.cs ./
RUN dotnet publish NamanganXalqiBot.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
RUN apt-get update && \
    apt-get install -y --no-install-recommends ffmpeg ca-certificates curl tzdata && \
    rm -rf /var/lib/apt/lists/* && \
    useradd -m -u 1000 user

ENV TZ=Asia/Tashkent
ENV PORT=10000
ENV DOTNET_EnableDiagnostics=0
ENV DOTNET_GCHeapHardLimit=0x11000000

WORKDIR /app
COPY --from=build /app/publish ./bin/
COPY --chown=user:user config.cloud.json ./config.json
COPY --chown=user:user sources.json ./sources.json
COPY --chown=user:user assets ./assets/

# Ensure real binary assets even if host clones without git-lfs
RUN BASE="https://huggingface.co/chusttumani/chusttumani-bot-src/resolve/main" && \
    for f in assets/watermark_badge_v4_hd.png assets/gifs/chust_morning_uz.mp4 assets/gifs/chust_crest_uz.mp4 assets/gifs/chust_evening_uz.mp4; do \
      if [ ! -f "$f" ] || [ "$(wc -c < "$f")" -lt 1000 ]; then \
        mkdir -p "$(dirname "$f")" && curl -fsSL "$BASE/$f" -o "$f"; \
      fi; \
    done && \
    echo '{}' > /app/state.json && mkdir -p /app/backups && chown -R user:user /app

USER user
EXPOSE 10000
ENTRYPOINT ["dotnet", "/app/bin/NamanganXalqiBot.dll"]
