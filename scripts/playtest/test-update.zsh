#!/bin/zsh -f
# Offline Mac smoke tests. Use real plutil, zip, checksum and file operations.
emulate -LR zsh
set -eu -o pipefail
updater="${0:A:h}/Update-Wildfire.command"
HOME=$(mktemp -d)
export HOME
cleanup() {
  if [[ -n "$worker" ]]; then
    kill -KILL "$worker" 2>/dev/null || true
    wait "$worker" 2>/dev/null || true
  fi
  rm -rf "$HOME"
}
worker=''
trap cleanup EXIT
cd "$HOME"
export app="$HOME/Library/Application Support/Steam/steamapps/appmanifest_1062090.acf"
base="$HOME/Documents/Timberborn"
target="$base/Mods/Wildfire"
mkdir -p "${app:h}" Wildfire/{ComputeShaders,Scripts}
print '{"Id":"JasonKleinberg.Wildfire","Version":"0.1.0.7"}' > Wildfire/manifest.json
print license > Wildfire/LICENSE.txt
print credits > Wildfire/NOTICE.md
print bundle > Wildfire/ComputeShaders/wildfire_compute_mac
for part in Core Timberborn; do print code > "Wildfire/Scripts/Wildfire.$part.dll"; done
zip -qr package.zip Wildfire
hash=$(shasum -a 256 package.zip | cut -c1-64)
name="Wildfire-0.1.0.7-macOS-${hash[1,12]}.zip"
print "$hash  $name" > SHA256.txt
print '<meta name="wildfire-playtest" content="0.1.0.7">' > page
print "<a class=\"download\" href=\"https://github.com/Ustice/Timberborn-Wildfire/releases/download/0.1.0.7/$name\">" >> page

# Substitute the network, terminal and Steam only in this private copy.
cat > test.command <<'STUB'
pgrep() {
  if [[ -f query-error ]]; then return "$(<query-error)"; fi
  if [[ -f after-backup && ! -e "$HOME/Documents/Timberborn/Mods/Wildfire" ]]; then return 3; fi
  [[ -e running ]]
}
osascript() {
  print quit >> calls
  [[ ! -e refuse ]] || return 1
  rm running
  if [[ -f on-quit ]]; then cp on-quit "$app"; fi
}
open() {
  [[ "$*" == steam://rungameid/1062090 && ! -e running ]] || return 1
  print launch >> calls
  touch running
}
diff() {
  if [[ -f on-verify ]]; then cp on-verify "$app"; fi
  /usr/bin/diff "$@"
}
sleep() { :; }
curl() {
  local last="${@[-1]}"
  case "${@[-3]}" in
    */playtest/)
      if [[ -f pause ]]; then
        print waiting > started
        read -r line <pause-pipe
      fi
      cp page "$last" ;;
    */SHA256.txt) cp SHA256.txt "$last" ;;
    *.zip)
      if [[ -e interrupt ]]; then
        print try >> attempts
        print partial > "$last"
        [[ -e persist ]] || rm interrupt
        return 35
      fi
      [[ ! -s "$last" ]] || return 1
      if [[ -f on-download ]]; then cp on-download "$app"; fi
      cp package.zip "$last" ;;
    *) return 1 ;;
  esac
}
STUB
sed 's|</dev/tty||' "$updater" >> test.command
run_update() { /bin/zsh -f test.command "$@" >result 2>&1 || { cat result; return 1; }; }
reject() {
  if /bin/zsh -f test.command "${@:2}" >result 2>&1; then print "Unexpected success"; exit 1; fi
  grep -Fq "$1" result || { cat result; exit 1; }
}

# Omitting BetaKey in either block is Steam's default branch. Selection
# and installed files can disagree while Steam is waiting for a game exit.
config() {
  print -r -- "\"$1\""
  print '{'
  print '"language" "english"'
  if [[ "$2" != public ]]; then print -r -- "\"BetaKey\" \"$2\""; fi
  print '}'
}
config UserConfig experimental > selected
config MountedConfig experimental > installed
config UserConfig public > stable
config MountedConfig public > pending
cat selected pending > "$app"
reject 'Select Timberborn Experimental'
cat stable installed > "$app"
reject 'Select Timberborn Experimental'
cat pending selected > "$app"
reject 'Select Timberborn Experimental'
cat selected installed | sed '$d' > "$app"
reject 'Select Timberborn Experimental'
cat selected installed installed > "$app"
reject 'Select Timberborn Experimental'
cat installed selected > "$app"
cat stable pending > on-download
touch running
reject 'Select Timberborn Experimental' <<< y
[[ -e running && ! -e calls && ! -e "$target" ]]
mv on-download on-quit
cat selected installed > "$app"
reject 'Select Timberborn Experimental' <<< y
[[ ! -e running && "$(cat calls)" == quit && ! -e "$target" ]]
rm on-quit calls
cat installed selected > "$app"
run_update
diff -qr Wildfire "$target"
[[ "$(cat calls)" == launch ]]
rm running calls
# Finder writes view preferences even inside an otherwise untouched kit.
touch "$target/.DS_Store" "$target/Scripts/.DS_Store"
run_update --install-only
grep -q 'already installed' result
[[ ! -d "$base/Wildfire Backups" && -f "$target/Scripts/.DS_Store" ]]
rm "$target/.DS_Store" "$target/Scripts/.DS_Store"

# On case-insensitive volumes a manually named folder can be the target.
lower="$base/Mods/wildfire"
if [[ "$lower" -ef "$target" ]]; then
  mv "$target" "$lower"
  run_update --install-only
  grep -q 'already installed' result
  [[ ! -d "$base/Wildfire Backups" ]]
  print changed > "$lower/Scripts/Wildfire.Core.dll"
  run_update --install-only
  copies=("$base/Wildfire Backups"/*/wildfire/Scripts/Wildfire.Core.dll(N))
  [[ ${#copies} == 1 && "$(cat "$copies[1]")" == changed ]]
  diff -qr Wildfire "$target"
fi

# A different folder at the destination must survive discovery of a renamed mod.
mv "$target" "$target 2"
mkdir "$target"
print keep > "$target/keep"
reject 'Cannot identify' --install-only
[[ "$(cat "$target/keep")" == keep ]]
rm "$target/keep"
rmdir "$target"
ln -s "$target 2" "$target"
reject 'linked' --install-only
rm "$target"
mv "$target 2" "$target"
diff -qr Wildfire "$target"
[[ ! -e calls ]]

cat stable installed > on-verify
reject 'Select Timberborn Experimental'
[[ ! -e running && ! -e calls ]]
diff -qr Wildfire "$target"
rm on-verify
cat selected installed > "$app"
run_update
[[ "$(cat calls)" == launch ]]
mv "$target" "$target 2"
rm "$target 2/ComputeShaders/wildfire_compute_mac"
reject 'Cancelled' <<< n
touch refuse
reject 'Quit Timberborn yourself' <<< y
rm refuse
[[ -d "$target 2" && ! -e "$target" && "$(cat calls)" == $'launch\nquit' ]]
run_update <<< y
diff -qr Wildfire "$target"
[[ -d "$base/Wildfire Backups" && "$(cat calls)" == $'launch\nquit\nquit\nlaunch' ]]
run_update <<< y
grep -q 'already installed' result
[[ "$(tail -2 calls)" == $'quit\nlaunch' ]]
rm running calls
run_update --install-only
[[ ! -e calls ]]
# A failed process query does not mean the game has closed. Even a
# repairable installation must remain untouched while its owner is unknown.
touch running "$target/keep"
for code in 3 137; do
  print "$code" > query-error
  reject 'Could not check whether Timberborn is running' <<< y
  [[ -e running && ! -e calls && -f "$target/keep" && ! -e "$base/.wildfire-installing" ]]
done
rm query-error running
# If the final check fails after moving the old mod, restore that exact copy.
touch after-backup
reject 'Could not check whether Timberborn is running' --install-only
grep -q "Previous copy saved" result
[[ -f "$target/keep" && ! -e calls && ! -e "$base/.wildfire-installing" ]]
rm after-backup "$target/keep"
diff -qr Wildfire "$target"
# Steam lists Timberborn under another library. A leftover manifest at
# the default location must neither block Experimental nor approve stable.
external="$HOME/External Drive/SteamLibrary"
other="$external/steamapps/appmanifest_1062090.acf"
index="${app:h}/libraryfolders.vdf"
mkdir -p "${other:h}" "${app:h:h}/config"
cat > "$index" <<EOF
"libraryfolders"
{
  "0"
  {
    "path"  "${app:h:h}"
    "apps"
    {
      "999"  "1062090"
    }
  }
  "1"
  {
    "path"  "$external"
    "apps"
    {
      "1062090"  "1234567"
    }
  }
}
EOF
mv "$app" "$other"
run_update </dev/null
[[ "$(cat calls)" == launch ]]
rm running calls
print '"MountedConfig"' > "$app"
mv "$index" "${app:h:h}/config/libraryfolders.vdf"
run_update </dev/null
[[ "$(cat calls)" == launch ]]
rm running calls
mv "$other" "$app"
print '"MountedConfig"' > "$other"
reject 'Select Timberborn Experimental' </dev/null
rm "$other"
reject 'Cancelled' <<< n
[[ ! -e calls ]]
run_update <<< y
[[ "$(cat calls)" == launch ]]
rm running calls "${app:h:h}/config/libraryfolders.vdf"
# Never quit a running game or move its mod for a failed download.
touch running interrupt persist
reject 'Download failed after three attempts'
[[ "$(wc -l <attempts | tr -d ' ')" == 3 && ! -e calls && -e running && ! -e "$base/.wildfire-installing" ]]
diff -qr Wildfire "$target"
rm persist attempts running
run_update --install-only
[[ "$(cat attempts)" == try && ! -e calls ]]
diff -qr Wildfire "$target"
# An old pasted command creates an empty directory with no owner record.
# It must take an explicit confirmation to recover that case.
lock="$base/.wildfire-installing"
mkdir "$lock"
reject 'Cancelled' <<< n
[[ -d "$lock" && ! -e calls ]]
run_update --install-only <<< y
grep -q 'already installed' result
[[ ! -e "$lock" && ! -e calls ]]

# Leave unfamiliar contents, links and non-directory collisions alone.
mkdir "$lock"
print keep > "$lock/.private"
reject 'Unexpected contents' <<< y
[[ "$(cat "$lock/.private")" == keep ]]
rm "$lock/.private"
mkdir "$lock/zsh-flock"
print keep > "$lock/zsh-flock/unknown"
reject 'Unexpected contents' <<< y
[[ "$(cat "$lock/zsh-flock/unknown")" == keep ]]
rm "$lock/zsh-flock/unknown"
rmdir "$lock/zsh-flock" "$lock"
ln -s "$target" "$lock"
reject 'Unexpected item' <<< y
[[ -L "$lock" ]]
rm "$lock"
print keep > "$lock"
reject 'Unexpected item' <<< y
[[ "$(cat "$lock")" == keep ]]
rm "$lock"
mutex="$base/.wildfire-updater.lock"
rm "$mutex"
ln -s "$target/manifest.json" "$mutex"
reject 'Unexpected item' <<< y
[[ -L "$mutex" ]]
rm "$mutex"

# Pause one updater inside its first download. Even a yes response must
# never admit a second one. A hard exit cannot leave an active file lock.
mkfifo pause-pipe
touch pause
/bin/zsh -f -c "$(<test.command)" updater --install-only >first 2>&1 &
worker=$!
for i in {1..100}; do
  [[ ! -e started ]] || break
  /bin/sleep .05
done
[[ -e started && -d "$lock" ]] || { cat first; exit 1; }
rm pause
reject 'Another Wildfire update is running' <<< y
[[ -d "$lock" && ! -e calls ]]
kill -KILL "$worker"
wait "$worker" 2>/dev/null || true
worker=''
run_update --install-only </dev/null
grep -q 'Retrying an interrupted Wildfire update' result
grep -q 'already installed' result
[[ ! -e "$lock" && ! -e calls ]]
diff -qr Wildfire "$target"
print damage >>package.zip
reject 'checksum failed'
[[ ! -e calls ]]
diff -qr Wildfire "$target"
print 'Passed Mac branch selection, installation, restart, no-op, repair, cancellation, verification, concurrency and lock recovery.'
