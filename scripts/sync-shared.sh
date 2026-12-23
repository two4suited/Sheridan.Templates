#!/usr/bin/env bash
# Copies the files in shared/ into every template that has a file at the same path, unless shared/own-files.txt
# lists it. With a template's name, such as after a Dependabot update, first takes that template's copies into
# shared/, and copies only those on: a file the template doesn't share is left alone everywhere.
set -euo pipefail
cd "$(dirname "$0")/.."

from="${1:-}"
from="${from%/}"
if [ -n "$from" ] && { [ "$from" = . ] || [ "$from" = .. ] || [ ! -f "templates/$from/.template.config/template.json" ]; }; then
  echo "No template named '$from'." >&2
  exit 1
fi

# A checkout on Windows may end the lines with CRLF.
own() { tr -d '\r' < shared/own-files.txt | grep -xF -- "$1" >/dev/null; }

while IFS= read -r -d '' file; do
  path="${file#shared/}"
  [ "$path" != own-files.txt ] || continue
  if [ -n "$from" ]; then
    [ -f "templates/$from/$path" ] && ! own "$from/$path" || continue
    cp "templates/$from/$path" "$file"
  fi
  for directory in templates/*/; do
    template="$(basename "$directory")"
    if [ -f "$directory$path" ] && ! own "$template/$path" && ! cmp -s "$file" "$directory$path"; then
      cp "$file" "$directory$path"
      echo "$template/$path"
    fi
  done
done < <(find shared -type f ! -path '*/bin/*' ! -path '*/obj/*' ! -name .DS_Store -print0)
