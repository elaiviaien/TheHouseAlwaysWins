"""Run the console projects, then optionally validate the Godot client."""
import argparse
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]


def run(*args, timeout=None):
    print("+", *args, flush=True)
    subprocess.run(args, cwd=ROOT, check=True, timeout=timeout)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot", help="Godot .NET executable for import and smoke tests")
    options = parser.parse_args()
    projects = sorted((ROOT / "tests").glob("*/*.Checks.csproj"))
    if not projects:
        sys.exit("No check projects found.")
    for project in projects:
        run("dotnet", "run", "--project", project.relative_to(ROOT))
    if options.godot:
        run("dotnet", "build", "House.Game.csproj", "-warnaserror", "-p:IncludeGameChecks=true")
        run(options.godot, "--headless", "--path", ".", "--import")
        run(options.godot, "--headless", "--path", ".", "--", "--smoke-test", timeout=240)


if __name__ == "__main__":
    try:
        main()
    except subprocess.TimeoutExpired:
        sys.exit("Godot did not finish the smoke test within four minutes.")
    except subprocess.CalledProcessError as error:
        sys.exit(error.returncode)
