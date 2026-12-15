#!/bin/sh
set -eu
cd "$(dirname "$0")"
umask 022
export PYTHONHASHSEED=0
export SOURCE_DATE_EPOCH="${SOURCE_DATE_EPOCH:-1704067200}"
exec /usr/bin/python3 -B -s build_deb.py "$@"
