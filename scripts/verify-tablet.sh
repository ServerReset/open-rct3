#!/bin/sh
# Checks the Android port on a connected tablet:
# - pushes the SharedTextures archives into the staged game data,
# - installs the built APK,
# - starts the game and opens the Rides tab,
# - taps a logged price button and checks the price log,
# - hires a mechanic and samples the simulation summary for riders on rides.
#
# Usage: verify-tablet.sh <serial> <apk> [sharedtextures.tar] [rct3-dir]
#   serial           adb serial, e.g. 192.168.86.39:46207
#   apk              the signed APK to install
#   sharedtextures   optional tar with the install's SharedTextures folders
#   rct3-dir         staged game data on the device (default /data/local/tmp/rct3)
#
# Prints PASS or FAIL per check and exits non-zero when any check fails.
set -u
SERIAL=${1:?usage: verify-tablet.sh <serial> <apk> [sharedtextures.tar] [rct3-dir]}
APK=${2:?usage: verify-tablet.sh <serial> <apk> [sharedtextures.tar] [rct3-dir]}
TEXTURES=${3:-}
RCT3=${4:-/data/local/tmp/rct3}
PACKAGE=llc.snow.rct3.android
ACTIVITY=$PACKAGE/crc64c0a3710dc91cfebc.MainActivity
FAILED=0

adb -s "$SERIAL" wait-for-device || exit 1
ADB="adb -s $SERIAL"

check() {
  # name, condition exit code
  if [ "$2" -eq 0 ]; then echo "PASS $1"; else echo "FAIL $1"; FAILED=1; fi
}

# The newest log line matching a pattern, or empty.
last_log() {
  $ADB logcat -d -s OpenRCT3 2>/dev/null | grep -E "$1" | tail -1
}

# Centre X of a logged button rect: "HUD button Name center X,Y".
button_x() {
  last_log "$1" | sed -n 's/.*center \([-0-9]*\),\([-0-9]*\).*/\1/p'
}
button_y() {
  last_log "$1" | sed -n 's/.*center \([-0-9]*\),\([-0-9]*\).*/\2/p'
}

# Tap a button once its rect is known; the first tap after a start is often dropped.
tap_button() {
  x=$(button_x "$1"); y=$(button_y "$1")
  [ -n "$x" ] && [ -n "$y" ] || return 1
  $ADB shell input tap "$x" "$y"
  sleep 1
  $ADB shell input tap "$x" "$y"
}

if [ -n "$TEXTURES" ]; then
  $ADB push "$TEXTURES" /data/local/tmp/sharedtextures.tar >/dev/null &&
    $ADB shell "cd $RCT3 && tar -xf /data/local/tmp/sharedtextures.tar"
  check "SharedTextures staged" $?
fi

$ADB install -r "$APK" >/dev/null
check "APK installed" $?

$ADB logcat -c
$ADB shell am start -n "$ACTIVITY" >/dev/null
sleep 40

tap_button "Park Info button Rides"
check "Rides tab opened" $?

tap_button "Park Info button pricier0"
PRICE=$(last_log "ride .* price")
[ -n "$PRICE" ]
check "price button logs a price ($PRICE)" $?

tap_button "HUD button HireMechanic"
sleep 60
ONRIDE=$($ADB logcat -d -s OpenRCT3 2>/dev/null |
  grep -oE "onRide=[0-9]+" | sort -u | tr '\n' ' ')
echo "onRide samples: $ONRIDE"
echo "$ONRIDE" | grep -qE "onRide=[1-9]"
check "a guest was on a ride (onRide>0)" $?

[ "$FAILED" -eq 0 ] && echo "all checks passed" || echo "some checks failed"
exit "$FAILED"
