# Antila task runner. Run `just` (no args) to list recipes.

set positional-arguments

# List available recipes (default)
default:
    @just --list

# Rebuild local C#, import assets, launch. Extra args go to Godot, e.g. `just run --headless --fixed-fps 60 --single-threaded-scene -- --self-test`
run *args:
    ./run.command "$@"

# Measure startup and menu memory at the requested window size, then quit.
memory *args:
    ./run.command "$@" -- --startup-memory

# Measure two Free Drive round trips. Pass --disable-render-loop for scheduled draws.
memory-drive *args:
    ./run.command --fixed-fps 60 "$@" -- --drive-memory
