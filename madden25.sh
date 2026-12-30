#!/bin/sh
# Sets up, builds and starts the game on Linux. Run it without arguments for the list of commands.
exec python3 "$(dirname "$(readlink -f "$0")")/tools/linux.py" "$@"
