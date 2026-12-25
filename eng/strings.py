"""Builds AppResources.resx from key=value lines, and checks it against the keys the code uses.

Usage: python eng/strings.py check | import <file>
"""
import pathlib, re, sys
from xml.sax.saxutils import escape

APP = pathlib.Path(__file__).resolve().parent.parent / "src" / "Good.Merge.App"
RESX = APP / "Resources" / "Strings" / "AppResources.resx"
HEAD = '''<?xml version="1.0" encoding="utf-8"?>
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
'''

if sys.argv[1] == "import":
    rows = dict(line.split("=", 1) for line in pathlib.Path(sys.argv[2]).read_text(encoding="utf-8").splitlines() if "=" in line)
    body = "".join(f'  <data name="{k}" xml:space="preserve"><value>{escape(v.replace(chr(92) + "n", chr(10)))}</value></data>\n' for k, v in sorted(rows.items()))
    RESX.write_text(HEAD + body + "</root>\n", encoding="utf-8", newline="\n")

have = set(re.findall(r'<data name="(\w+)"', RESX.read_text(encoding="utf-8")))
used = {m for f in APP.rglob("*.cs") if "obj" not in f.parts and "bin" not in f.parts for m in re.findall(r"\bS\.([A-Z]\w*)", f.read_text(encoding="utf-8"))} - {"Culture", "ResourceManager"}
print("missing:", sorted(used - have))
print("unused:", sorted(have - used))
sys.exit(1 if used - have else 0)
