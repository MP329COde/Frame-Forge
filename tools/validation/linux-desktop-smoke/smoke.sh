#!/bin/sh
set -eu
export DISPLAY=:77
mkdir -p "$HOME" "$XDG_CONFIG_HOME" "$XDG_DATA_HOME" "$XDG_CACHE_HOME" /validation/results
uname -a > /validation/results/kernel.txt
dpkg-query -W -f='${Package} ${Version}\n' > /validation/results/packages.txt
id > /validation/results/identity.txt
Xvfb "$DISPLAY" -screen 0 1440x900x24 -nolisten tcp -ac > /validation/results/xvfb.log 2>&1 &
xvfb=$!
app=
cleanup() {
    [ -z "$app" ] || kill "$app" 2>/dev/null || true
    kill "$xvfb" 2>/dev/null || true
}
trap cleanup EXIT
for i in $(seq 1 50); do
    xdpyinfo >/dev/null 2>&1 && break
    sleep .2
done
if ! xdpyinfo >/validation/results/display.txt; then
    cat /validation/results/xvfb.log >&2
    exit 1
fi
test -f /app/Avalonia.X11.dll
cd /app
./FrameForge.Desktop > /validation/results/app.log 2>&1 &
app=$!
window=
for i in $(seq 1 100); do
    kill -0 "$app"
    window=$(xdotool search --onlyvisible --pid "$app" --name '^FrameForge$' 2>/dev/null | head -n 1 || true)
    [ -z "$window" ] || break
    sleep .2
done
test -n "$window"
xprop -id "$window" _NET_WM_PID WM_NAME > /validation/results/window.txt
grep -q "_NET_WM_PID(CARDINAL) = $app" /validation/results/window.txt
grep -i 'libX11.so' "/proc/$app/maps" > /validation/results/x11-libraries.txt
grep -F 'Avalonia.X11.dll' "/proc/$app/maps" > /validation/results/avalonia-x11.txt
xdotool windowfocus --sync "$window"
sleep 3
capture() {
    import -display "$DISPLAY" -window root "/validation/results/$1.png"
    tesseract "/validation/results/$1.png" "/validation/results/$1" 2>/dev/null
}
capture home
xdotool key --clearmodifiers ctrl+p
sleep 2
capture catalog
grep -qi 'Langages' /validation/results/catalog.txt
xdotool key --clearmodifiers ctrl+comma
sleep 2
capture settings
grep -qi 'Apparence et navigation' /validation/results/settings.txt
kill -0 "$app"
sha256sum /validation/results/*.png > /validation/results/screenshots.sha256
echo "PASS: fenêtre X11, Ctrl+P catalogue, Ctrl+, paramètres"
