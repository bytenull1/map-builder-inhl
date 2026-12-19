"""Compare or update the source distribution in sibling plugin checkouts."""
import argparse
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--write", action="store_true", help="copy changed source files")
args = parser.parse_args()
root = Path(__file__).resolve().parents[2]
package = Path("tools/Custom.Analyzers")
sources = [p for p in (root / package).iterdir() if p.is_file() and p.suffix in {".cs", ".csproj", ".md"}]
different = []
for name in ("npc-core-inhl", "yourbuddy-inhl", "russian-translation-inhl"):
    repo = root.parent / name
    if not (repo / ".git").exists():
        raise SystemExit(f"Missing checkout {repo}")
    for source in sources:
        target = repo / package / source.name
        if target.exists() and target.read_bytes() == source.read_bytes():
            continue
        if args.write:
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source.read_bytes())
        else:
            different.append(str(target))
if different:
    raise SystemExit("Analyzer copies differ:\n" + "\n".join(different))
