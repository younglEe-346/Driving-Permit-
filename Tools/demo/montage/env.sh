# shared paths: override any of them with an environment variable
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -W 2>/dev/null || pwd)
REPO=$(cd "$HERE/../../.." && pwd -W 2>/dev/null || pwd)
DEMO=${DEMO_DIR:-$REPO/../DrivingPermit-Demo}
FILM=${FILM_PROJECT:-$REPO-work}      # second copy of the project, with the Unity Recorder package
UNITY=${UNITY:-"/c/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe"}
