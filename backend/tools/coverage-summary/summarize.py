"""Line/branch coverage of backend.dll per module folder from a Cobertura file.

Collect (no extra package; Microsoft.CodeCoverage ships with the test SDK):
  cd ../backend.Tests && dotnet test -c Release --no-restore --collect "Code Coverage;Format=cobertura" --results-directory <dir>
Summarize:
  python tools/coverage-summary/summarize.py <dir>/<guid>/<file>.cobertura.xml
"""
import re
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict

lines = defaultdict(lambda: [0, 0])     # module -> [covered, total]
branches = defaultdict(lambda: [0, 0])
seen = set()

root = ET.parse(sys.argv[1]).getroot()
for package in root.iter("package"):
    if package.get("name") != "backend":
        continue
    for cls in package.iter("class"):
        path = cls.get("filename", "").replace("\\", "/")
        m = re.search(r"/backend/((?:Modules/[^/]+)|[^/]+)/", path)
        module = m.group(1) if m else "(root)"
        if module in ("obj", "Migrations"):
            continue
        for line in cls.iter("line"):
            key = (path, line.get("number"))
            if key in seen:  # lines of a file can appear under several classes
                continue
            seen.add(key)
            lines[module][1] += 1
            lines[module][0] += int(line.get("hits", "0")) > 0
            cond = re.match(r"\d+% \((\d+)/(\d+)\)", line.get("condition-coverage", ""))
            if cond:
                branches[module][0] += int(cond.group(1))
                branches[module][1] += int(cond.group(2))


def pct(c, t):
    return f"{100 * c / t:5.1f}%" if t else "   - "


tc = sum(v[0] for v in lines.values()); tt = sum(v[1] for v in lines.values())
bc = sum(v[0] for v in branches.values()); bt = sum(v[1] for v in branches.values())
print("| Module | Lines | Line % | Branch % |\n|---|---|---|---|")
for module in sorted(lines, key=lambda k: lines[k][0] / max(1, lines[k][1])):
    c, t = lines[module]
    print(f"| {module} | {t} | {pct(c, t)} | {pct(*branches[module])} |")
print(f"| **Total** | {tt} | {pct(tc, tt)} | {pct(bc, bt)} |")
