# Both official image digests identify multi-platform indexes for Linux.
FROM denoland/deno:bin-2.9.9@sha256:74bca2de49326b26819757c96ba4f88a1dc38e4e63e02793a34891a5f5e704b9 AS deno
FROM python:3.13-slim-trixie@sha256:168d3a5d10f2152f8e8d77b6843ac82c22a846cfefeef7afdf9aa630404e82a7

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PYTHONUTF8=1 \
    HOME=/tmp \
    XDG_CACHE_HOME=/tmp/.cache \
    DENO_DIR=/tmp/deno \
    DENO_NO_UPDATE_CHECK=1

RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates ffmpeg \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -o 1000 -g 1000 /state /library \
    && install -d /config

WORKDIR /app
COPY --from=deno /deno /usr/local/bin/deno
COPY requirements.txt ./
RUN python -m pip install --disable-pip-version-check --no-cache-dir --only-binary=:all: -r requirements.txt \
    && python -m pip check

USER 1000:1000
RUN python -c "import yt_dlp_ejs" \
    && yt-dlp --ignore-config --version \
    && deno --version \
    && ffmpeg -version >/dev/null \
    && ffprobe -version >/dev/null

COPY --chmod=0444 ripstream.py watch_once.py /app/
ENTRYPOINT ["python", "/app/ripstream.py", "--config", "/config/subscriptions.json", "--state", "/state", "--library", "/library"]
