#!/usr/bin/env python3
"""Pins published content from a Good.Merge.Content checkout: python eng/update_content.py ../Good.Merge.Content

Copies the bundled starter zone and the catalog snapshot into the app, small previews of catalog entries that have none
of their own, and the optional theme into the tests. Every archive must match the catalog.
"""
import hashlib, io, json, pathlib, subprocess, sys, zipfile
from PIL import Image

STARTER = "7bade3e3-2a63-4db6-83fd-e8ee67969bd2"
repo = pathlib.Path(__file__).resolve().parent.parent
content = pathlib.Path(sys.argv[1]).resolve()
raw = repo / "src/Good.Merge.App/Resources/Raw"
commit = subprocess.check_output(["git", "-C", str(content), "rev-parse", "HEAD"], text=True).strip()
data = subprocess.check_output(["git", "-C", str(content), "show", "HEAD:catalog.json"])
catalog = json.loads(data)
(raw / "previews").mkdir(parents=True, exist_ok=True)
(repo / "tests/content").mkdir(parents=True, exist_ok=True)
lock = {"repository": "https://github.com/phillipfisher/Good.Merge.Content", "commit": commit, "packages": []}
for entry in catalog["zones"] + catalog["themes"]:
    name = entry["url"].rsplit("/", 1)[1]
    archive = (content / "packages" / name).read_bytes()
    if len(archive) != entry["sizeBytes"] or hashlib.sha256(archive).hexdigest() != entry["sha256"]:
        sys.exit(f"{name} does not match the catalog")
    identity = entry.get("zoneId") or entry["packId"]
    target = raw / "starter.goodmerge" if identity == STARTER else repo / "tests/content" / name
    target.write_bytes(archive)
    with zipfile.ZipFile(io.BytesIO(archive)) as z:
        manifest = json.loads(z.read("manifest.json"))
        path = manifest.get("preview") or json.loads(z.read("assets.json"))[json.loads(z.read("zone.json"))["thumbnailAssetId"]]["path"]
        image = Image.open(io.BytesIO(z.read(path))).convert("RGB")
    image.resize((640, round(640 * image.height / image.width)), Image.LANCZOS).save(raw / "previews" / f"{identity}-{entry['contentVersion']}.jpg", quality=88)
    lock["packages"].append({"file": name, "sha256": entry["sha256"], "pinnedAs": target.relative_to(repo).as_posix()})
(raw / "catalog.json").write_bytes(data)
(repo / "eng/content.lock.json").write_text(json.dumps(lock, indent=2) + "\n", newline="\n")
print(json.dumps(lock, indent=2))
