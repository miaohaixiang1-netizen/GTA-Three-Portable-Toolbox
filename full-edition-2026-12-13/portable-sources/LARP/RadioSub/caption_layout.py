import json
from pathlib import Path

DEFAULT = {"offset_ms": 500, "radio": {"x": 0.02, "y": 0.38, "width": 0.33, "size": 26, "align": "left", "color": "#F7F7F7"}, "npc": {"x": 0.65, "y": 0.55, "width": 0.33, "size": 26, "align": "center", "color": "#F7F7F7"}, "npc2": {"x": 0.65, "y": 0.75, "width": 0.33, "size": 26, "align": "center", "color": "#F7F7F7"}, "police": {"x": 0.65, "y": 0.16, "width": 0.33, "size": 26, "align": "center", "color": "#F7F7F7"}}

def read(root):
    result = {k: dict(v) if isinstance(v, dict) else v for k, v in DEFAULT.items()}
    for lane in ('radio', 'npc', 'npc2', 'police'):
        result[lane]['enabled'] = True
    try:
        data = json.loads((Path(root) / "caption-layout.json").read_text(encoding="utf-8-sig"))
        result["offset_ms"] = max(-5000, min(5000, int(data.get("offset_ms", result["offset_ms"]))))
        for lane in ("radio", "npc", "npc2", "police"):
            v = data.get(lane, {})
            if not isinstance(v, dict):
                continue
            result[lane]["enabled"] = v.get("enabled") is not False
            for key in ("x", "y"):
                result[lane][key] = max(0.0, min(0.95, float(v.get(key, result[lane][key]))))
            result[lane]["width"] = max(0.1, min(0.9, float(v.get("width", result[lane]["width"]))))
            result[lane]["size"] = max(12, min(64, int(v.get("size", result[lane]["size"]))))
            if v.get("align") in ("left", "center", "right"):
                result[lane]["align"] = v["align"]
            color = v.get("color", "")
            if isinstance(color, str) and len(color) == 7 and color.startswith("#"):
                try:
                    int(color[1:], 16)
                    result[lane]["color"] = color.upper()
                except ValueError:
                    pass
    except (OSError, ValueError, TypeError, AttributeError):
        pass
    return result


def display_line(layout, lane, line):
    """A display toggle must not suppress hotkey/status notices."""
    return line if layout.get(lane, {}).get("enabled", True) else ""