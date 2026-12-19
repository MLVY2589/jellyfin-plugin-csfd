"""Přidá novou verzi pluginu do manifest.json (repozitář pluginů Jellyfinu)."""
import argparse
import json
from datetime import datetime, timezone
from pathlib import Path

p = argparse.ArgumentParser()
p.add_argument("--manifest", required=True)
p.add_argument("--guid", required=True)
p.add_argument("--name", required=True)
p.add_argument("--owner", required=True)
p.add_argument("--description", required=True)
p.add_argument("--overview", required=True)
p.add_argument("--category", default="Metadata")
p.add_argument("--version", required=True)
p.add_argument("--target-abi", required=True)
p.add_argument("--url", required=True)
p.add_argument("--checksum", required=True)
p.add_argument("--changelog", default="")
a = p.parse_args()

path = Path(a.manifest)
manifest = json.loads(path.read_text(encoding="utf-8")) if path.exists() and path.read_text(encoding="utf-8").strip() else []

plugin = next((x for x in manifest if x.get("guid") == a.guid), None)
if plugin is None:
    plugin = {"guid": a.guid, "versions": []}
    manifest.append(plugin)

plugin.update({
    "name": a.name,
    "owner": a.owner,
    "description": a.description,
    "overview": a.overview,
    "category": a.category,
})

versions = [v for v in plugin.get("versions", []) if v.get("version") != a.version]
versions.insert(0, {
    "version": a.version,
    "changelog": a.changelog.strip() or f"Verze {a.version}",
    "targetAbi": a.target_abi,
    "sourceUrl": a.url,
    "checksum": a.checksum,
    "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
})
versions.sort(key=lambda v: tuple(int(x) for x in v["version"].split(".")), reverse=True)
plugin["versions"] = versions

path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"manifest: {a.name} {a.version} -> {a.url}")
