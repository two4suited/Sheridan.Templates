#!/usr/bin/env bash
# Copies the files in shared/ into every template that has a file at the same path, unless shared/own-files.txt
# lists it. With a template's name, such as after a Dependabot update, first takes that template's copies into shared/.
set -euo pipefail
cd "$(dirname "$0")/.."

from="${1:-}"
[ -z "$from" ] || [ -d "templates/$from" ] || { echo "No template named '$from'." >&2; exit 1; }

own() { grep -qxF "$1" shared/own-files.txt; }

while IFS= read -r -d '' file; do
  path="${file#shared/}"
  [ "$path" != own-files.txt ] || continue
  if [ -n "$from" ] && [ -f "templates/$from/$path" ] && ! own "$from/$path"; then
    cp "templates/$from/$path" "$file"
  fi
  for directory in templates/*/; do
    template="$(basename "$directory")"
    if [ -f "$directory$path" ] && ! own "$template/$path" && ! cmp -s "$file" "$directory$path"; then
      cp "$file" "$directory$path"
      echo "$template/$path"
    fi
  done
done < <(find shared -type f -print0)
