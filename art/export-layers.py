"""Export the existing backgrounds before lettering and tint, without rewriting the originals."""
from pathlib import Path
from tempfile import TemporaryDirectory
import runpy
import numpy as np
from PIL import Image, ImageOps
from cyber_lettering import terminal_signature

here = Path(__file__).resolve().parent
pack = here.parent / "assets" / "neon-v9"

def export(root, phase, base, tint):
    lettering = terminal_signature(Image.new("RGBA", base.size), phase)
    combined = Image.alpha_composite(base.convert("RGBA"), tint)
    combined.alpha_composite(lettering)
    with Image.open(root / "underlay" / (phase + ".jpg")) as old:
        error = np.abs(np.asarray(combined.convert("RGB"), dtype=np.int16) - np.asarray(old)).mean()
        print(root.name, phase, "mean channel difference", round(error, 2), flush=True)
        assert error < 6, "Wrong source scene"
    for folder in ("background", "shade"):
        (root / folder).mkdir(exist_ok=True)
    base.save(root / "background" / (phase + ".jpg"), quality=96, subsampling=0)
    tint.save(root / "shade" / (phase + ".png"), optimize=True)
    if phase == "dawn":
        lettering.crop(lettering.getbbox()).save(root / "signature.png")

def composite(target, color, alpha):
    layer = Image.new("RGBA", target.size, "#" + color)
    layer.putalpha(scene["mask"](alpha))
    return Image.alpha_composite(target, layer)

runpy.run_path(str(here / "make-public-art.py"))["finish_public"](export)
if (pack / "make-wallpapers.py").exists():
    scene = runpy.run_path(str(pack / "make-wallpapers.py"))
    size = (scene["W"], scene["H"])
    with TemporaryDirectory() as tmp, Image.open(pack / "aldecados-user.png") as clan:
        # The original star painter also exports its own star tables.
        scene["painted_stars"].__globals__["DIR"] = Path(tmp)
        for name, cfg in scene["CFG"].items():
            with Image.open(pack / cfg["src"]) as source:
                base = ImageOps.fit(source.convert("RGB"), size, Image.Resampling.LANCZOS, centering=(.49, .50))
            base = scene["grade"](base, cfg, name)
            if name in ("dusk", "night"):
                base = scene["solar_body"](base, cfg, name)
            base = scene["painted_stars"](base, name)
            if name == "day":
                base = scene["camp_mural"](base, clan).convert("RGB")
            context = scene["shade_inside"].__globals__
            context["tint"] = composite
            shade = scene["shade_inside"](Image.new("RGBA", size), cfg)
            context["tint"] = scene["tint"]
            export(pack, name, base, shade)
