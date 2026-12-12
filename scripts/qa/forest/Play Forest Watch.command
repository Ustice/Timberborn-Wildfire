#!/bin/zsh
set -eu
cd "${0:A:h}/../../.."
export PATH="$HOME/.bun/bin:/opt/homebrew/bin:/usr/local/share/dotnet:/usr/local/bin:$PATH"
print 'Forest Watch · Keep this window open while Timberborn runs.'
print 'Accept the usual mod prompt. The trial loads a copy automatically.'
print 'Use Finish review to exit and restore your usual mod.'
exec bun scripts/qa/forest/play.ts watch "$@"
