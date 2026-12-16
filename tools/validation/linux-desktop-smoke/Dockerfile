FROM debian:bookworm-slim@sha256:e67eeead736ff7bbe258ef088bff683635c561b1fcfefad0806c1df4ab49ce0e

RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    ca-certificates fontconfig fonts-dejavu-core imagemagick libfontconfig1 libfreetype6 \
    libice6 libicu72 libsm6 libx11-6 libx11-xcb1 libxcb1 libxcursor1 libxi6 libxrandr2 \
    libxrender1 libxext6 libxfixes3 libxcomposite1 libxdamage1 libxtst6 \
    procps python3 tesseract-ocr x11-utils xdotool xvfb \
    && apt-get clean

RUN groupadd --gid 10001 frameforge-smoke \
    && useradd --uid 10001 --gid 10001 --no-create-home --shell /usr/sbin/nologin frameforge-smoke \
    && mkdir -p /app /smoke /validation
COPY smoke.sh /smoke/smoke.sh
COPY supervise.sh /smoke/supervise.sh
ENV HOME=/validation/home XDG_CONFIG_HOME=/validation/home/config XDG_DATA_HOME=/validation/home/data \
    XDG_CACHE_HOME=/validation/home/cache TMPDIR=/validation DOTNET_CLI_TELEMETRY_OPTOUT=1
USER 10001:10001
ENTRYPOINT ["/bin/sh", "/smoke/supervise.sh"]
