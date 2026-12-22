"""Puts the published package versions into the site's template context.

The single record of what is published is src/Asdamir.Tools/published-versions.json; the header's release
line (overrides/main.html) reads it through config.extra.asdamir, so a release needs no edit in the docs site.
A missing or unreadable file leaves the line out rather than failing the build.
"""
import json
import os


def on_config(config):
    path = os.path.join(os.path.dirname(config["config_file_path"]), "src", "Asdamir.Tools", "published-versions.json")
    try:
        with open(path, encoding="utf-8") as f:
            packages = json.load(f)["packages"]
    except (OSError, ValueError, KeyError):
        packages = {}
    config["extra"]["asdamir"] = {
        "tools": packages.get("Asdamir.Tools"),
        "packages": len(packages),
    }
    return config
