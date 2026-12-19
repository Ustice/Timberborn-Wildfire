#!/bin/zsh -f
# Install the verified Mac Experimental playtest. No administrator access needed.
emulate -LR zsh
set -eu -o pipefail
umask 077
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
fail() { print -u2 -r -- "Wildfire update stopped. $*"; exit 1; }
idle() {
  if pgrep -x Timberborn >/dev/null; then fail "Quit Timberborn and try again."; fi
  [[ ! -e "$HOME/Library/Application Support/Timberborn/WildfireQA/locks/build-deploy.lock" ]] || fail "A playtest is running."
}
fetch() { curl --proto '=https' --proto-redir '=https' -fsSL --retry 2 --max-time 180 "$1" -o "$2"; }
identity() { plutil -extract Id raw -o - "$1/manifest.json"; }
idle
(( $# == 0 )) || fail "Run without arguments to install the current Mac playtest."
base="$HOME/Documents/Timberborn"
mods="$base/Mods"
target="$mods/Wildfire"
id=JasonKleinberg.Wildfire
mkdir -p "$base"
[[ ! -L "$mods" && ! -L "$target" ]] || fail "Move the linked Mods or Wildfire folder manually."
temp=$(mktemp -d "$base/.wildfire-update.XXXXXXXX")
lock="$base/.wildfire-installing"
locked=no
backup=''
previous=''
installed=no
cleanup() {
  if [[ "$installed" == no && -n "$backup" && -d "$backup" && ! -e "$previous" ]]; then
    mv "$backup" "$previous"
  fi
  if [[ "$locked" == yes ]]; then rmdir "$lock"; fi
  rm -rf "$temp"
}
trap cleanup EXIT
trap 'exit 1' INT TERM HUP
mkdir "$lock" 2>/dev/null || fail "Another updater may be running. Check $lock."
locked=yes
print 'Checking the latest Wildfire playtest for Timberborn Experimental…'
fetch 'https://ustice.github.io/Timberborn-Wildfire/playtest/' "$temp/page"
version=$(sed -nE 's/^<meta name="wildfire-playtest" content="([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)">$/\1/p' "$temp/page")
[[ "$version" =~ '^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$' ]] || fail "Could not identify the current release."
url="https://github.com/Ustice/Timberborn-Wildfire/releases/download/$version"
fetch "$url/SHA256.txt" "$temp/checksums"
read -r digest filename < "$temp/checksums"
[[ "$digest" =~ '^[0-9a-f]{64}$' && "$filename" == "Wildfire-$version-macOS-${digest[1,12]}.zip" ]] || fail "Unexpected Mac package name."
grep -Fq "class=\"download\" href=\"$url/$filename\"" "$temp/page" || fail "The download page and release disagree."
print "Downloading Wildfire $version…"
fetch "$url/$filename" "$temp/kit.zip"
[[ $(shasum -a 256 "$temp/kit.zip" | cut -c1-64) == "$digest" ]] || fail "The ZIP checksum failed."
unzip -q "$temp/kit.zip" -d "$temp"
kit="$temp/Wildfire"
[[ -z $(find "$kit" -type l -print) && $(identity "$kit") == "$id" &&
   $(plutil -extract Version raw -o - "$kit/manifest.json") == "$version" &&
   -s "$kit/Scripts/Wildfire.Timberborn.dll" && -s "$kit/Scripts/Wildfire.Core.dll" &&
   -s "$kit/ComputeShaders/wildfire_compute_mac" ]] || fail "Unexpected package contents."
idle
mkdir -p "$mods"
for manifest in "$mods"/*/manifest.json(N); do
  [[ $(identity "${manifest:h}" 2>/dev/null) == "$id" ]] || continue
  [[ -z "$previous" ]] || fail "Found multiple Wildfire folders. Keep only one in Mods."
  previous=${manifest:h}
  [[ ! -L "$previous" && ! -L "$manifest" ]] || fail "Move the linked copy outside Mods manually."
done
[[ ! -e "$target" || "$previous" == "$target" ]] || fail "Cannot identify the existing Wildfire folder."
if [[ -n "$previous" ]]; then
  if [[ "$previous" == "$target" ]] && diff -qr "$target" "$kit" >/dev/null; then
    print "Wildfire $version is already installed."
    exit 0
  fi
  backups="$base/Wildfire Backups"
  mkdir -p "$backups"
  backup="$(mktemp -d "$backups/$(date +%Y%m%d-%H%M%S).XXXXXXXX")/${previous:t}"
  mv "$previous" "$backup"
  print -r -- "Previous copy saved in $backup"
fi
[[ ! -e "$target" && ! -L "$target" ]] || fail "Mods changed during the update. Check $mods."
mv "$kit" "$target"
if ! unzip -q "$temp/kit.zip" -d "$temp" || ! diff -qr "$kit" "$target" >/dev/null; then
  failed="$(mktemp -d "$base/Wildfire-check-failed.XXXXXXXX")"
  mv "$target" "$failed/"
  fail "Installed files differ. Check $failed."
fi
installed=yes
print -r -- "Installed Wildfire $version in $target"
print 'Launch Timberborn on the Experimental branch and enable Wildfire. Keep a separate copy of your save.'
