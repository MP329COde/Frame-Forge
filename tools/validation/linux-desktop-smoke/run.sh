#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
root=$PWD
socket=unix:///var/run/docker.sock
commit=b9ac3322c90542ab61ec49317ee8ead58dcfb3362cd5cfec228f42f1daf91915
source_dir="$root/artifacts/live-b9ac332/source"
id=$(python3 -c 'import uuid; print(uuid.uuid4().hex)')
output="$root/artifacts/linux-desktop-smoke/$id"
name="frameforge-linux-desktop-smoke-$id"
image="frameforge-linux-desktop-smoke:$id"
runtime_image="frameforge-linux-desktop-smoke:app-$id"
container=
mkdir -p "$output"
cleanup() {
    if [[ -n "$container" ]]; then
        mkdir -p "$output/results"
        docker --host "$socket" exec "$container" tar -C /validation/results -cf - . 2>/dev/null \
            | tar -C "$output/results" -xf - 2>/dev/null || true
        label=$(docker --host "$socket" inspect --format '{{index .Config.Labels "org.frameforge.validation.run"}}' "$container" 2>/dev/null || true)
        if [[ "$label" == "$id" ]]; then
            docker --host "$socket" rm -f "$container" >/dev/null
        fi
    fi
    echo "Artefacts : $output"
    echo "Images de validation conservées : $image et $runtime_image"
}
trap cleanup EXIT
printf '%s\n' "$commit" > "$output/commit.txt"
python3 tools/validation/linux-desktop-smoke/verify-snapshot.py "$source_dir" "$commit"
if [[ $# -eq 0 ]]; then
    export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
    export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true
    export DOTNET_CLI_HOME="$output/dotnet-home" NUGET_PACKAGES="$output/nuget" TMPDIR="$output/work"
    mkdir -p "$DOTNET_CLI_HOME" "$NUGET_PACKAGES" "$TMPDIR"
    dotnet publish "$source_dir/src/FrameForge.Desktop/FrameForge.Desktop.csproj" \
        -c Release -r linux-arm64 --self-contained true \
        --artifacts-path "$output/build" -o "$output/publish"
    publication="$output/publish"
elif [[ $# -eq 1 ]]; then
    publication=$(cd "$1" && pwd -P)
    echo "Publication fournie : $publication" | tee "$output/publication.txt"
else
    echo "Usage: $0 [répertoire de publication linux-arm64 autonome]" >&2
    exit 2
fi
test -x "$publication/FrameForge.Desktop"
test -f "$publication/Avalonia.X11.dll"
python3 - "$publication" > "$output/publication.sha256" <<'PY'
import hashlib, pathlib, sys
root = pathlib.Path(sys.argv[1])
for path in sorted(root.rglob("*")):
    if path.is_symlink():
        raise SystemExit(f"Lien refusé : {path}")
    if path.is_file():
        print(hashlib.sha256(path.read_bytes()).hexdigest(), path.relative_to(root))
PY
python3 tools/validation/linux-desktop-smoke/verify-snapshot.py "$source_dir" "$commit"
docker --host "$socket" build --quiet --platform linux/arm64 --label "org.frameforge.validation.run=$id" \
    -t "$image" tools/validation/linux-desktop-smoke
printf 'FROM %s\nCOPY . /app/\n' "$image" > "$output/Dockerfile.app"
docker --host "$socket" build --quiet --platform linux/arm64 --label "org.frameforge.validation.run=$id" \
    -t "$runtime_image" -f "$output/Dockerfile.app" "$publication"
container=$(docker --host "$socket" create --platform linux/arm64 --name "$name" \
    --label "org.frameforge.validation.run=$id" --network none --read-only \
    --tmpfs /validation:rw,nosuid,nodev,size=512m,mode=0700,uid=10001,gid=10001 \
    --tmpfs /tmp:rw,nosuid,nodev,size=128m,mode=1777 --cap-drop ALL \
    --security-opt no-new-privileges "$runtime_image")
docker --host "$socket" inspect --format 'id={{.Id}} network={{.HostConfig.NetworkMode}} ports={{json .HostConfig.PortBindings}} privileged={{.HostConfig.Privileged}} readonly={{.HostConfig.ReadonlyRootfs}}' "$container" > "$output/container.txt"
docker --host "$socket" start "$container" >/dev/null
status=
for ((i=0; i<120; i++)); do
    status=$(docker --host "$socket" exec "$container" cat /validation/status 2>/dev/null || true)
    [[ -z "$status" ]] || break
    [[ $(docker --host "$socket" inspect --format '{{.State.Running}}' "$container") == true ]] || break
    sleep 1
done
docker --host "$socket" logs "$container"
[[ "$status" == 0 ]] || { echo "Échec ou délai dépassé (statut : ${status:-absent})" >&2; exit 1; }
mkdir -p "$output/results"
docker --host "$socket" exec "$container" tar -C /validation/results -cf - . | tar -C "$output/results" -xf -
test -s "$output/results/settings.png"
printf 'PASS\n' > "$output/result.txt"
