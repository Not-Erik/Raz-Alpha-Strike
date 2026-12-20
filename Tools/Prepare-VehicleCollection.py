"""Extract private STL packs and run the validated BattleMech conversion and paint stages."""

import argparse
import importlib.util
import json
import os
from pathlib import Path
import re
import sys
import traceback
import zipfile

import bpy


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def extract(archive, destination):
    with zipfile.ZipFile(archive) as packed:
        for member in packed.infolist():
            path = destination.joinpath(*Path(member.filename).parts).resolve()
            if not path.is_relative_to(destination):
                raise ValueError(f"Archive member escapes output: {member.filename}")
            if member.is_dir():
                continue
            data = packed.read(member)
            path.parent.mkdir(parents=True, exist_ok=True)
            if not path.is_file():
                path.write_bytes(data)
            elif path.read_bytes() != data:
                raise ValueError(f"Existing extracted file differs: {path}")


def validate_overlaps(uv, np):
    """Stream the exact SAT check by UV bin without materializing all candidate pairs."""
    from collections import defaultdict
    grid = min(1024, max(128, int(len(uv) ** .5)))
    a, b = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
    area = a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]
    low, high = uv.min(axis=1), uv.max(axis=1)
    bins = defaultdict(list)
    first, last = (np.clip(np.floor(bounds * grid), 0, grid - 1).astype(np.int32) for bounds in (low, high))
    for face in np.flatnonzero(np.abs(area) > 1e-13):
        x0, y0 = first[face]
        x1, y1 = last[face]
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                bins[(x, y)].append(face)
    overlaps = []
    for cell, ids in bins.items():
        ids = np.asarray(ids, dtype=np.int32)
        for start in range(0, len(ids) - 1, 256):
            for end in range(start, len(ids), 256):
                left = ids[start:start + 256, None]
                right = ids[None, end:end + 256]
                candidate = ((left < right) &
                    (np.maximum(first[left], first[right]) == cell).all(axis=-1) &
                    (np.minimum(high[left], high[right]) > np.maximum(low[left], low[right])).all(axis=-1))
                a, b = np.nonzero(candidate)
                if not len(a):
                    continue
                pairs = np.column_stack((left[a, 0], right[0, b]))
                triangles = uv[pairs].astype(np.float64)
                edges = (np.roll(triangles, -1, axis=2) - triangles).reshape(-1, 6, 2)
                norm = np.maximum(np.linalg.norm(edges, axis=2), 1e-12)
                axes = edges[..., ::-1] * [-1, 1] / norm[..., None]
                ap = triangles[:, 0] @ axes.transpose(0, 2, 1)
                bp = triangles[:, 1] @ axes.transpose(0, 2, 1)
                depth = np.minimum(ap.max(axis=1), bp.max(axis=1)) - np.maximum(ap.min(axis=1), bp.min(axis=1))
                overlaps.extend(pairs[(depth > 2e-8).all(axis=1)].tolist())
    return np.array(overlaps, dtype=np.int32).reshape(-1, 2)


def prefer_native_atlas(paint):
    original = paint.unwrap

    def unwrap(obj, corners, loops, report):
        np = paint.np
        for smoothing in (0, 3):
            uv = paint.xatlas_uv(corners, smoothing)
            border = 1.25 / paint.SIZE
            low, high = uv.min(axis=(0, 1)), uv.max(axis=(0, 1))
            uv = (uv - (low + high) * .5) * min(1, (1 - 2 * border) / (high - low).max()) + .5
            if len(paint.overlaps(uv)):
                continue
            joints, _ = paint.welded_edges(corners)
            charts = paint.charts_from_uv(uv, joints)
            atlas = paint.rasterize(uv, charts)
            coverage, padding = np.mean(atlas >= 0), paint.measured_padding(atlas)
            if coverage >= .08 and padding >= 2:
                paint.write_uv(obj, loops, uv)
                report(f"  Native atlas: zero positive-area overlaps, {padding:.2f}px gutter, {coverage:.1%} coverage.")
                return uv, charts, atlas
        return original(obj, corners, loops, report)

    paint.unwrap = unwrap


def use_short_range_ao(paint, factor):
    original = paint.bake_ao

    def bake(obj, path, span, atlas, samples, report):
        materials = list(obj.data.materials)
        for reach in (factor, factor * .25, factor * .025):
            report(f"  Physical AO radius: {reach * .24:.2%} of the largest model dimension.")
            try:
                return original(obj, path, span * reach, atlas, samples, report)
            except ValueError as error:
                if "AO bake failed" not in str(error) or reach == factor * .025:
                    raise
                # An intersecting part can dominate AO on an assembled hull.
                # Restore the materials before baking smaller-scale occlusion.
                obj.data.materials.clear()
                for material in materials:
                    obj.data.materials.append(material)

    paint.bake_ao = bake


def cache_barycentric_basis(paint):
    """Keep the existing nearest-chart transfer while avoiding vector setup for every probe."""
    class Surface(paint.ChartSurface):
        def __init__(self, corners, uv, charts):
            super().__init__(corners, uv, charts)
            np = paint.np
            first, second = corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]
            normal = np.cross(first, second)
            axis = np.abs(normal).argmax(axis=1)
            face = np.arange(len(corners))
            x, y = (axis + 1) % 3, (axis + 2) % 3
            length = normal[face, axis]
            self.degenerate = np.abs(length) < 1e-14
            length[self.degenerate] = 1
            self.x, self.y = x.tolist(), y.tolist()
            self.origin_x, self.origin_y = corners[face, 0, x].tolist(), corners[face, 0, y].tolist()
            self.sx, self.sy = (second[face, y] / length).tolist(), (-second[face, x] / length).tolist()
            self.tx, self.ty = (-first[face, y] / length).tolist(), (first[face, x] / length).tolist()
            self.u, self.v = uv[:, :, 0].tolist(), uv[:, :, 1].tolist()

        def interpolate(self, point, face):
            u, v = self.u[face], self.v[face]
            if self.degenerate[face]:
                return (sum(u) / 3, sum(v) / 3)
            px, py = point[self.x[face]] - self.origin_x[face], point[self.y[face]] - self.origin_y[face]
            s, t = px * self.sx[face] + py * self.sy[face], px * self.tx[face] + py * self.ty[face]
            a, b, c = max(0., 1 - s - t), max(0., s), max(0., t)
            total = a + b + c
            return ((a*u[0] + b*u[1] + c*u[2]) / total, (a*v[0] + b*v[1] + c*v[2]) / total)

    paint.ChartSurface = Surface


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("workspace", type=Path)
    cli.add_argument("--archives", type=Path, nargs=2)
    cli.add_argument("--pipeline", type=Path)
    cli.add_argument("--shard", type=int, default=0)
    cli.add_argument("--workers", type=int, default=1)
    cli.add_argument("--retry", nargs="+")
    cli.add_argument("--planar", action="store_true")
    cli.add_argument("--ao-range", type=float, default=1)
    cli.add_argument("--samples", type=int, default=24)
    cli.add_argument("--forward-witnesses", action="store_true")
    args = cli.parse_args(sys.argv[sys.argv.index("--") + 1:])
    sys.dont_write_bytecode = True
    workspace = args.workspace.resolve()
    raw = workspace / "Sources"
    if args.archives:
        for archive, name in zip(args.archives, ("Vehicles", "Infantry")):
            extract(archive, raw / name)
        return

    convert = load("mech_converter", args.pipeline / "convert_mechs.py")
    paint = load("mech_painting", args.pipeline / "prepare_painting.py")
    collection = load("mech_collection", Path(__file__).with_name("Prepare-MechCollection.py"))
    sys.path.insert(0, str(Path(os.environ["LOCALAPPDATA"]) / "MechPainting" / "atlas-0.0.11"))
    paint.overlaps = lambda uv: validate_overlaps(uv, paint.np)
    prefer_native_atlas(paint)
    use_short_range_ao(paint, args.ao_range)
    cache_barycentric_basis(paint)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = .001
    if args.forward_witnesses:
        entries = []
        np = convert.np
        for manifest in sorted((workspace / "Prepared").glob("*/Prepared.json")):
            data = json.loads(manifest.read_text())
            paint.clear_scene()
            objects = paint.import_lods(manifest.parent / data["model"])
            levels = []
            for obj in objects:
                coords, faces, *_ = paint.read_mesh(obj)
                coords = coords[np.unique(faces)]
                picks = np.r_[coords.argmax(axis=0), coords.argmin(axis=0),
                              np.linspace(0, len(coords) - 1, 18, dtype=int)]
                # Expected mesh coordinates after the Unity visual-only yaw correction.
                samples = coords[picks][:, [0, 2, 1]] * .001
                levels.append({"points": [dict(zip("xyz", point)) for point in samples]})
            entries.append({"key": manifest.parent.name, "levels": levels})
        collection.write_json(workspace / "ForwardWitnesses.json", {"entries": entries})
        return
    importer, settings = convert.operators()
    jobs = sorted(raw.rglob("*.stl"), key=lambda path: (-path.stat().st_size, path.name.casefold()))
    if len(jobs) != 48:
        raise ValueError(f"Expected 48 original STLs, found {len(jobs)}")
    jobs = [path for path in jobs if path.stem in args.retry] if args.retry else jobs[args.shard::args.workers]
    paint_destination = workspace / "Prepared"
    paint_destination.mkdir(exist_ok=True)
    logs = workspace / "Logs"
    logs.mkdir(exist_ok=True)
    failures = []
    unwrap = paint.unwrap
    for path in jobs:
        key = re.sub(r"[^a-z0-9]+", "-", path.stem.lower()).strip("-")
        stage = workspace / "Converted" / (key + ".fbx")
        output = paint_destination / ("vehicle-pack-" + key)
        manifest = output / "Prepared.json"
        with (logs / (key + ".txt")).open("a", encoding="utf-8", buffering=1) as log:
            def report(line):
                print(line, file=log)

            try:
                source = convert.read_source(path, raw)
                source.output = stage
                if manifest.is_file():
                    prior = json.loads(manifest.read_text())
                    outputs = [stage.name, *collection.OUTPUT_FILES, "LOD0_Adjacency.npz"]
                    if prior["sourceHash"] == source.digest and all((output / name).is_file() for name in outputs):
                        continue
                if not stage.is_file():
                    convert.convert(source, .001, importer, settings, report)
                paint.SIZE = 512 if source.count < 80000 else 1024 if source.count < 300000 else 2048
                paint.unwrap = unwrap
                if args.planar:
                    collection.use_recovery_projection(paint, start_planar=True)
                try:
                    paint.process(path.stem, stage, output, args.samples, False, report)
                except ValueError:
                    if args.planar:
                        raise
                    traceback.print_exc(file=log)
                    collection.use_recovery_projection(paint, start_planar=True)
                    paint.process(path.stem, stage, output, args.samples, False, report)
                paint.clear_scene()
                lods = paint.import_lods(output / stage.name)
                counts = [len(convert.triangles(obj.data)) for obj in lods]
                collection.write_json(manifest, dict(
                    chassis=path.stem.replace("_", " "), sourceHash=source.digest, model=stage.name,
                    textureSize=paint.SIZE, source=source.relative.as_posix(), triangles=source.count,
                    lodTriangles=counts, sourceMm=source.dimensions.tolist()))
                print(f"PREPARED {path.stem}: {counts}", flush=True)
            except Exception as error:
                traceback.print_exc(file=log)
                failures.append(path.stem)
                print(f"ERROR {path.stem}: {error}", flush=True)
            finally:
                paint.clear_scene()
    if failures:
        raise RuntimeError(f"Failed preparation: {', '.join(failures)}")


if __name__ == "__main__":
    main()
