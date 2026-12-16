#!/bin/sh
/bin/sh /smoke/smoke.sh
status=$?
printf '%s\n' "$status" > /validation/status
sleep 300
exit "$status"
