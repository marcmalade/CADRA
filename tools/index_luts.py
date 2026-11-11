"""Build a local, reproducible reference catalog. NumPy is used only by this audit."""
import argparse
import hashlib
import itertools
import json
import re
import shutil
import warnings
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np


POINTS = np.array(list(itertools.product([.06, .25, .5, .75, .94], repeat=3))
                  + [(x, x, x) for x in np.linspace(.03, .97, 11)], dtype=np.float32)
RGB_WEIGHTS = np.array([.2126, .7152, .0722], dtype=np.float32)
TECHNICAL = re.compile(
    r"\b(?:s[- ]?log[123]?|v[- ]?log|f[- ]?log|[cnhd][- ]?log[123]?|cine4|log[- ]?c[34]?|log|"
    r"bm(?:d)?film|redlogfilm|alexa|arri|redwidegamut|aces(?:cg|cct)?|hlg|"
    r"rec[. ]?2020|davinci wide gamut|log2|dji|gopro|d[- ]?log|n[- ]?log|dctl|"
    r"conversion|identity|neutral lut|test lut|gamma correction|monitor|linear to)\b", re.I)
GENERIC = re.compile(r"^(?:[0-9a-z]{1,4}|lut[ _-]*\d+|untitled.*|look[ _-]*\d+|(?:standard|ultimate|default|creative|film)\s*\(\d+\))$", re.I)
FAMILIES = {
    "Noir et blanc": r"black.?and.?white|monochrome|\bb[&+ /_-]?w\b|noir|silver|tri.?x|ilford|\bacros\b|\bbnw\b",
    "Film et analogique": r"film|analog|ektar|\bportra\b|fuji|kodak|agfa|vintage|filmstock|cinestill|velvia|provia|\blomo\b",
    "Portrait et peau": r"portrait|skin|wedding|beauty|fashion|boudoir|bride|pastel|baby|soft",
    "Extérieur et nature": r"forest|landscape|nature|outdoor|beach|ocean|mountain|winter|autumn|summer|spring|fall|travel|desert",
    "Nuit et contraste": r"night|horror|low.?light|dark|moody|grit|nocturn|thriller|cyberpunk|\bneon\b",
    "Chaud et froid": r"teal|orange|warm|cool|gold|blue|copper|amber|cyan|ice|sunset",
    "Créatif et cinéma": r"cinema|movie|blockbuster|creative|retro|muted|dream|pop|faded|editorial|bleach|cross|\b90s\b|\b80s\b"
}


def matrix(rows, shape, point):
    coords = np.clip(point, 0, 1) * (shape - 1)
    lo = coords.astype(np.int32)
    hi = np.minimum(lo + 1, shape - 1)
    f = coords - lo
    result = np.zeros_like(point)
    for mask in itertools.product((0, 1), repeat=3):
        r, g, b = [hi[:, i] if take else lo[:, i] for i, take in enumerate(mask)]
        w = np.prod([f[:, i] if take else 1 - f[:, i] for i, take in enumerate(mask)], axis=0)
        result += rows[r + shape * g + shape * shape * b] * w[:, None]
    return result


def audit(path):
    row = {"file": path.name, "bytes": path.stat().st_size}
    try:
        data = path.read_bytes()
        header = {}
        first = 0
        for line in data.split(b"\n", 80):
            clean = line.lstrip(b"\xef\xbb\xbf \t\r")
            if clean[:1] in tuple(bytes([c]) for c in b"0123456789+-."):
                break
            if clean and not clean.startswith(b"#"):
                items = clean.split(None, 1)
                if len(items) != 2:
                    raise ValueError("en-tête invalide")
                header[items[0].decode("ascii")] = items[1].strip()
            first += len(line) + 1
        n = int(header.get("LUT_3D_SIZE", 0))
        m = int(header.get("LUT_1D_SIZE", 0))
        if not (0 <= m <= 65536 and 0 <= n <= 256 and (m > 1 or n > 1) and n != 1 and m != 1):
            raise ValueError("dimensions absentes ou hors limites")
        body = data[first:]
        if b"#" in body:
            body = re.sub(rb"#[^\r\n]*", b"", body)
        with warnings.catch_warnings():
            warnings.simplefilter("error", DeprecationWarning)
            values = np.fromstring(body, sep=" ", dtype=np.float32)
        if values.size != (m + n**3) * 3 or not np.isfinite(values).all():
            raise ValueError("nombre d’entrées ou valeurs invalides")
        values = values.reshape(-1, 3)
        lower = np.array([float(x) for x in header.get("DOMAIN_MIN", b"0 0 0").split()])
        upper = np.array([float(x) for x in header.get("DOMAIN_MAX", b"1 1 1").split()])
        if lower.shape != (3,) or upper.shape != (3,) or not np.isfinite([lower, upper]).all() or np.any(upper <= lower):
            raise ValueError("domaine invalide")

        def domain(dim, pts):
            range_key = f"LUT_{dim}D_INPUT_RANGE"
            if range_key not in header:
                return (pts - lower) / (upper - lower) if dim == 1 or not m else pts
            a, b = map(float, header[range_key].split())
            if not np.isfinite([a, b]).all() or a >= b:
                raise ValueError("plage d’entrée invalide")
            return (pts - a) / (b - a)

        point = POINTS
        if m:
            coord = np.clip(domain(1, point), 0, 1) * (m - 1)
            ix = coord.astype(np.int32)
            f = coord - ix
            channel = np.arange(3)
            point = values[ix, channel] * (1 - f) + values[np.minimum(ix + 1, m - 1), channel] * f
        if n:
            point = matrix(values[m:], n, domain(3, point))

        title = header.get("TITLE", b"").decode("utf-8", "replace").strip('"')
        name = path.stem
        lum = point @ RGB_WEIGHTS
        clip = np.mean((point <= .005) | (point >= .995))
        gray = float(np.mean(np.ptp(point, axis=1)))
        strength = np.sqrt(np.mean((point - POINTS) ** 2))
        tone = lum[-11:]
        family = next((k for k, pattern in FAMILIES.items() if re.search(pattern, name, re.I)), "Polyvalent")
        if gray < .032:
            family = "Noir et blanc"
        if family == "Noir et blanc" and gray > .14:
            family = "Créatif et cinéma"
        notes = [line.decode("utf-8", "replace").lstrip("# ").strip()
                 for line in data[:first].splitlines()
                 if re.match(rb"^\s*#.*(copyright|created by|license)", line, re.I)]
        row.update(title=title, attribution=notes[:4], grid_1d=m, grid_3d=n, sha256=hashlib.sha256(data).hexdigest(),
                   domain_min=lower.tolist(), domain_max=upper.tolist(),
                   technical=bool(TECHNICAL.search(name + " " + title)), generic=bool(GENERIC.fullmatch(name)),
                   family=family, clipping=round(float(clip), 5), strength=round(float(strength), 5),
                   grayscale=round(gray, 5), black=round(float(tone[0]), 5), white=round(float(tone[-1]), 5),
                   monotonic=bool(np.all(np.diff(tone) >= -.025)),
                   provenance_comment=bool(re.search(rb"(copyright|created by|license)", data[:first], re.I)))
        return row, np.clip(point, -.1, 1.1).astype(np.float32).ravel()
    except (ValueError, UnicodeError, OSError, DeprecationWarning, FloatingPointError) as exc:
        row["error"] = str(exc)
        return row, None


def select(results, limit):
    allowed = [(row, sig) for row, sig in results if sig is not None and row["grid_3d"] >= 16
               and not row["technical"] and not row["generic"] and row["monotonic"]
               and row["clipping"] < .31 and .027 < row["strength"] < .43 and row["white"] > .56
               and row["black"] < .35 and row["domain_min"] == [0, 0, 0] and row["domain_max"] == [1, 1, 1]]
    allowed = [(row, sig) for row, sig in allowed if
               (row["family"] != "Polyvalent" or row["strength"] < .185 and row["clipping"] < .16)
               and (row["family"] != "Portrait et peau" or row["strength"] < .24 and row["clipping"] < .20)
               and (row["family"] != "Noir et blanc" or row["grayscale"] < .095)]
    allowed.sort(key=lambda v: (not v[0]["provenance_comment"], -v[0]["grid_3d"], v[0]["file"].casefold()))
    unique = {}
    for row, sig in allowed:
        unique.setdefault(row["sha256"], (row, sig))
    eligible = list(unique.values())
    if not eligible:
        return [], len(allowed), 0
    rows, signatures = zip(*eligible)
    vec = np.asarray(signatures).reshape(-1, len(POINTS), 3)
    # Give neutral ramps extra weight. Use luma and opponent channels so small warm/cool shifts
    # remain distinguishable from a change in exposure.
    luma = vec @ RGB_WEIGHTS
    transformed = np.stack([luma, (vec[:, :, 0] - vec[:, :, 1]) * .52,
                            (vec[:, :, 2] - vec[:, :, 1]) * .52], axis=2)
    transformed[:, -11:, :] *= 1.9
    quality = np.array([np.clip(.98 - r["clipping"] * 1.35 - abs(r["strength"] - .125) * .60,
                                .36, 1) * (1.035 if r["provenance_comment"] else 1) for r in rows])
    labels = [r["family"] for r in rows]
    quotas = {"Polyvalent": 8, "Noir et blanc": 5, "Film et analogique": 8, "Portrait et peau": 6,
              "Extérieur et nature": 6, "Nuit et contraste": 4, "Chaud et froid": 6, "Créatif et cinéma": 7}
    nearest = np.full(len(rows), np.inf)
    selected = []
    seen_series = {}
    neutral_reference = np.ravel(POINTS)
    for _ in range(max(quotas.values())):
        for family, quota in quotas.items():
            if quota <= sum(r["family"] == family for r in selected) or len(selected) >= limit:
                continue
            candidates = np.array([i for i, name in enumerate(labels)
                                   if name == family and nearest[i] >= .019 and
                                   seen_series.get(series(rows[i]["file"]), 0) < 2], dtype=int)
            if not len(candidates):
                continue
            diversity = np.minimum(nearest[candidates], .18)
            choice = int(candidates[np.argmax(quality[candidates] * (.025 + diversity))])
            item = dict(rows[choice], nearest_rms=None if not selected else round(float(nearest[choice]), 5))
            selected.append(item)
            key = series(item["file"])
            seen_series[key] = seen_series.get(key, 0) + 1
            distance = np.sqrt(np.mean((transformed - transformed[choice]) ** 2, axis=(1, 2)))
            nearest = np.minimum(nearest, distance)
    return selected, len(allowed), len(unique)


def series(name):
    stem = Path(name).stem.casefold()
    return re.sub(r"[\s#_.-]+(?:v|lut)?\s*\d+[a-z]?$", "", stem)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--workers", type=int, default=5)
    args = parser.parse_args()
    others = sorted((p for p in (args.root / "others").iterdir() if p.suffix.lower() == ".cube"),
                    key=lambda p: p.name.casefold())
    mine = sorted((p for p in (args.root / "mine").iterdir() if p.suffix.lower() == ".cube"),
                  key=lambda p: p.name.casefold())
    args.output.mkdir(parents=True, exist_ok=True)
    prior_path = args.output / "selection.json"
    prior = json.loads(prior_path.read_text(encoding="utf-8"))["selected"] if prior_path.exists() else []
    identity = np.array([(r, g, b) for b, g, r in itertools.product([0., 1.], repeat=3)], dtype=np.float32)
    if not np.allclose(matrix(identity, 2, POINTS), POINTS, atol=1e-6):
        raise RuntimeError("Échec du contrôle d’ordre et d’interpolation RGB.")
    results = []
    with ProcessPoolExecutor(max_workers=args.workers) as pool, (args.output / "index.jsonl").open("w", encoding="utf-8") as out:
        for i, (record, sig) in enumerate(pool.map(audit, others, chunksize=8), start=1):
            results.append((record, sig))
            out.write(json.dumps(record, ensure_ascii=False) + "\n")
            if i % 500 == 0:
                print(f"{i}/{len(others)}", flush=True)
        own = list(pool.map(audit, mine))
    chosen, eligible, unique = select(results, 50)
    for row in chosen:
        source = args.root / "others" / row["file"]
        destination = args.output / row["file"]
        shutil.copyfile(source, destination)
        assert hashlib.sha256(destination.read_bytes()).hexdigest() == row["sha256"]
    keep = {row["file"].casefold() for row in chosen}
    for row in prior:
        name = row["file"]
        candidate = args.output / name
        if (Path(name).name == name and name.casefold() not in keep and candidate.exists()
                and hashlib.sha256(candidate.read_bytes()).hexdigest() == row["sha256"]):
            candidate.unlink()
    summary = dict(others=len(others), parsed=sum(sig is not None for _, sig in results),
                   mine=len(mine), mine_parsed=sum(sig is not None for _, sig in own),
                   eligible=eligible, unique_eligible=unique, count=len(chosen),
                   selected=chosen, personal=[row for row, _ in own])
    (args.output / "selection.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print({k: v for k, v in summary.items() if isinstance(v, int)})


if __name__ == "__main__":
    main()
