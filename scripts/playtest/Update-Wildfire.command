#!/bin/zsh -f
# Install the verified Mac Experimental playtest. No administrator access needed.
emulate -LR zsh
set -eu -o pipefail
umask 077
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
fail() { print -u2 -r -- "Wildfire update stopped. $*"; exit 1; }
running() {
  # Only exit 1 confirms that no game process matched.
  pgrep -x -u "$UID" Timberborn >/dev/null || {
    (( $? == 1 )) && return 1
    fail "Could not check whether Timberborn is running. Check the game and try again."
  }
}
available() {
  [[ ! -e "$HOME/Library/Application Support/Timberborn/WildfireQA/locks/build-deploy.lock" ]] || fail "A playtest is running."
}
idle() {
  available
  if running; then fail "Quit Timberborn and try again."; fi
}
confirm() {
  local answer
  print -r -- "$1 [y/N]"
  read -r answer </dev/tty && [[ "$answer" == [yY] ]] || fail "Cancelled."
}
steam_library() {
  local steam="$HOME/Library/Application Support/Steam" index library
  # Use the library Steam associates with this app. Moving a game can
  # leave a stale manifest behind, including in the default library.
  for index in "$steam/steamapps/libraryfolders.vdf" "$steam/config/libraryfolders.vdf"; do
    [[ -f "$index" && -r "$index" ]] || continue
    library=$(awk -F '"' '
      tolower($2) == "path" { root = $4 }
      $2 == "1062090" && root ~ /^\// { print root; exit }
    ' "$index") || continue
    if [[ -n "$library" ]]; then
      print -r -- "$library"
      return
    fi
  done
  print -r -- "$steam"
}
confirmed_manifest=''
check_branch() {
  [[ "$play" == yes ]] || return 0
  local manifest="$(steam_library)/steamapps/appmanifest_1062090.acf"
  local hint="Select Timberborn Experimental in Steam and let Steam finish updating."
  if [[ ! -f "$manifest" || ! -r "$manifest" ]]; then
    [[ "$confirmed_manifest" != "$manifest" ]] || return 0
    [[ "$1" == initial ]] || fail "Steam’s branch information changed. $hint"
    print "Couldn’t read Timberborn’s Steam branch. Check Game Versions & Betas in Steam."
    confirm "Is Experimental selected and the update complete? Type y to continue or press Return to cancel."
    confirmed_manifest="$manifest"
    return 0
  fi
  confirmed_manifest=''
  # A missing BetaKey means public. Steam can change the selection before
  # switching the mounted files, or finish a pending switch when the game quits.
  awk '
    function experimental(   keys) {
      if (NF == 1 && (getline) <= 0) return 0
      if ($NF != "{") return 0
      while ((getline) > 0) {
        if ($1 == "}") return keys == 1
        if ($NF == "{") return 0
        if (tolower($1) == "\"betakey\"") {
          if (tolower($2) != "\"experimental\"") return 0
          keys++
        }
      }
      return 0
    }
    tolower($1) == "\"userconfig\"" { selected++; if (!experimental()) exit 1; next }
    tolower($1) == "\"mountedconfig\"" { installed++; if (!experimental()) exit 1 }
    END { if (selected != 1 || installed != 1) exit 1 }
  ' "$manifest" || fail "$hint"
}
prepare_game() {
  check_branch recheck
  available
  if running; then
    [[ "$play" == yes ]] || fail "Quit Timberborn and try again."
    confirm "Save your settlement first. Quit Timberborn and reopen it after installing Wildfire $version?"
    available
    if running; then
      osascript -e 'if application "Timberborn" is running then tell application "Timberborn" to quit' ||
        fail "Quit Timberborn yourself and try again."
      for attempt in {1..60}; do
        running || break
        sleep 1
      done
      # Let Steam register the exit before asking it to start again.
      if ! running; then sleep 3; fi
    fi
    check_branch recheck
  fi
  idle
}
launch_game() {
  [[ "$play" == yes ]] || return 0
  available
  if running; then return 0; fi
  check_branch recheck
  print 'Starting Timberborn through Steam. Enable Wildfire in Mods and use a separate save.'
  open 'steam://rungameid/1062090' || fail "Wildfire is installed. Start Timberborn through Steam."
  for attempt in {1..45}; do
    if running; then print 'Timberborn started.'; return 0; fi
    sleep 1
  done
  print 'Wildfire is installed. If Timberborn has not started, check Steam and launch it there.'
}
# A TLS timeout can arrive as curl error 35, outside its default retry list.
# Start each attempt with an empty file, including after a partial ZIP.
fetch() {
  local attempt
  for attempt in 1 2 3; do
    if curl -q --proto '=https' --proto-redir '=https' -fsSL --connect-timeout 15 --max-time 180 "$1" -o "$2"; then
      return 0
    fi
    rm -f "$2"
    if (( attempt < 3 )); then
      print -u2 "Download interrupted. Retrying…"
      sleep "$attempt"
    fi
  done
  fail "Download failed after three attempts. Your installed mod is unchanged. Try again later or visit https://ustice.github.io/Timberborn-Wildfire/playtest/"
}
# Keep one stable inode. macOS releases the advisory lock even if Terminal
# closes mid-download. Never unlink the file while another process can open it.
lock_updater() {
  local file="$base/.wildfire-updater.lock"
  if [[ -e "$file" || -L "$file" ]]; then
    [[ -f "$file" && ! -L "$file" && -O "$file" && ! -s "$file" ]] ||
      fail "Unexpected item at $file. Leave it in place and use the manual install."
  fi
  : >> "$file" || fail "Cannot create the update lock in $base."
  zmodload zsh/system || fail "Cannot lock the updater. Use the manual install."
  zsystem flock -t 0.1 "$file" || {
    if (( $? == 2 )); then fail "Another Wildfire update is running. Wait for it to finish."; fi
    fail "Cannot lock $file. Check Terminal's access to Documents."
  }
}

# Older pasted commands only check for this directory. Keep them out of
# our install and distinguish their untagged locks from interrupted new runs.
claim_directory() {
  local -a entries
  local before
  if mkdir "$lock" 2>/dev/null; then
    mkdir "$tag" || fail "Cannot mark the update folder. Check $lock."
    return
  fi

  [[ -e "$lock" || -L "$lock" ]] || fail "Cannot create $lock. Check Terminal's access to Documents."
  [[ -d "$lock" && ! -L "$lock" && -O "$lock" ]] ||
    fail "Unexpected item at $lock. Leave it in place and use the manual install."
  [[ -r "$lock" && -w "$lock" && -x "$lock" ]] || fail "Check Terminal's access to $lock."
  before=$(stat -f '%d:%i' "$lock")
  entries=("$lock"/*(DN))
  if (( ${#entries} )); then
    [[ ${#entries} == 1 && "$entries[1]" == "$tag" && -d "$tag" && ! -L "$tag" && -O "$tag" ]] ||
      fail "Unexpected contents in $lock. Leave them in place and use the manual install."
    entries=("$tag"/*(DN))
    (( ${#entries} == 0 )) || fail "Unexpected contents in $tag. Leave them in place and use the manual install."
    print "Retrying an interrupted Wildfire update."
    return
  fi

  # The old installer recorded no PID. Recheck the folder after the prompt.
  confirm "An older Wildfire update may still be running. Type y to retry only if every other Wildfire updater has stopped."
  entries=("$lock"/*(DN))
  [[ ! -L "$lock" && ${#entries} == 0 && "$(stat -f '%d:%i' "$lock")" == "$before" ]] ||
    fail "Update folder changed. Try again."
  mkdir "$tag" || fail "Cannot mark the update folder. Check $lock."
}
identity() { plutil -extract Id raw -o - "$1/manifest.json"; }
play=yes
if (( $# )); then
  [[ $# == 1 && "$1" == --install-only ]] || fail "Usage: Update-Wildfire.command [--install-only]"
  play=no
fi
available
if [[ "$play" == yes ]]; then check_branch initial; else idle; fi
base="$HOME/Documents/Timberborn"
mods="$base/Mods"
target="$mods/Wildfire"
id=JasonKleinberg.Wildfire
mkdir -p "$base"
[[ ! -L "$mods" && ! -L "$target" ]] || fail "Move the linked Mods or Wildfire folder manually."
lock_updater
lock="$base/.wildfire-installing"
tag="$lock/zsh-flock"
temp=$(mktemp -d "$base/.wildfire-update.XXXXXXXX")
locked=no
backup=''
previous=''
installed=no
cleanup() {
  if [[ "$installed" == no && -n "$backup" && -d "$backup" && ! -e "$previous" ]]; then
    mv "$backup" "$previous"
  fi
  if [[ "$locked" == yes && ! -L "$lock" ]]; then
    rmdir "$tag" "$lock" || print -u2 -r -- "Could not remove the update marker. Check $lock."
  fi
  rm -rf "$temp"
}
trap cleanup EXIT
trap 'exit 1' INT TERM HUP
claim_directory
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
mkdir -p "$mods"
for manifest in "$mods"/*/manifest.json(N); do
  [[ $(identity "${manifest:h}" 2>/dev/null) == "$id" ]] || continue
  [[ -z "$previous" ]] || fail "Found multiple Wildfire folders. Keep only one in Mods."
  previous=${manifest:h}
  [[ ! -L "$previous" && ! -L "$manifest" ]] || fail "Move the linked copy outside Mods manually."
done
# Finder can preserve different capitalization for the same folder.
[[ ! -L "$target" && ( ! -e "$target" || "$previous" -ef "$target" ) ]] ||
  fail "Cannot identify the existing Wildfire folder."
prepare_game
if [[ -n "$previous" ]]; then
  # Ignore Finder preferences only when deciding whether to reinstall.
  # A new installation still has to match the extracted kit exactly.
  if [[ "$previous" -ef "$target" ]] && diff -qr -x .DS_Store "$target" "$kit" >/dev/null; then
    print "Wildfire $version is already installed."
    launch_game
    exit 0
  fi
  backups="$base/Wildfire Backups"
  mkdir -p "$backups"
  backup="$(mktemp -d "$backups/$(date +%Y%m%d-%H%M%S).XXXXXXXX")/${previous:t}"
  idle
  mv "$previous" "$backup"
  print -r -- "Previous copy saved in $backup"
fi
[[ ! -e "$target" && ! -L "$target" ]] || fail "Mods changed during the update. Check $mods."
idle
mv "$kit" "$target"
if ! unzip -q "$temp/kit.zip" -d "$temp" || ! diff -qr "$kit" "$target" >/dev/null; then
  failed="$(mktemp -d "$base/Wildfire-check-failed.XXXXXXXX")"
  mv "$target" "$failed/"
  fail "Installed files differ. Check $failed."
fi
installed=yes
print -r -- "Installed Wildfire $version in $target"
launch_game
