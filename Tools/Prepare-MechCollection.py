"""Run the validated miniature painting pipeline with resumable, hash-checked jobs."""

import argparse
from collections import Counter
from hashlib import sha256
from fnmatch import fnmatch
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import sys
import traceback

import bpy


OUTPUT_FILES = ("AO.png", "Paint.png", "Region_ID.png")
RECIPE = 1


def digest(path):
    with path.open("rb") as stream:
        result = sha256()
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            result.update(chunk)
    return result.hexdigest()


def write_json(path, value):
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")
    temporary.replace(path)


def resolve_jobs(source, pilots):
    files = sorted(source.rglob("*.fbx"), key=lambda path: (path.relative_to(source).as_posix().casefold(), str(path)))
    hashed = [(path, digest(path)) for path in files if path.is_file()]
    pilot_names = {path.name.casefold() for path in pilots.glob("*/*.fbx")
                   if all((path.parent / name).is_file() for name in OUTPUT_FILES)}
    if len(pilot_names) != 5:
        raise ValueError("Expected the five validated pilot FBXs and their textures")
    pilot_hashes = {}
    for name in pilot_names:
        matches = {checksum for path, checksum in hashed if path.name.casefold() == name}
        if len(matches) != 1:
            raise ValueError(f"Expected a single source hash for pilot {name}")
        pilot_hashes[next(iter(matches))] = name

    seen = set()
    jobs, excluded = [], []
    for path, checksum in hashed:
        relative = path.relative_to(source).as_posix()
        if checksum in seen:
            excluded.append({"source": relative, "status": "duplicate", "sourceHash": checksum})
            continue
        seen.add(checksum)
        if checksum in pilot_hashes:
            excluded.append({"source": relative, "status": "pilot", "sourceHash": checksum})
            continue
        slug = re.sub(r"[^a-z0-9]+", "-", path.stem.casefold()).strip("-") or "chassis"
        jobs.append((path, relative, checksum, f"{slug[:48]}-{checksum[:12]}"))
    return jobs, excluded


def use_recovery_packing(pipeline, profiles):
    """Change only UV packing candidates; retain the pilot's validation checks."""
    original = pipeline.uv_operator

    def pack(obj, operator, **options):
        if operator.idname_py() != "uv.pack_islands":
            return original(obj, operator, **options)
        shape, rotation, margin = profiles
        options.update(shape_method=shape, rotate_method=rotation, margin=margin / pipeline.SIZE)
        original(obj, operator, **options)
        layer = obj.data.uv_layers[pipeline.UV_NAME].data
        points = pipeline.np.empty(len(layer) * 2, dtype=pipeline.np.float32)
        layer.foreach_get("uv", points)
        points = points.reshape(-1, 2)
        low, high = points.min(axis=0), points.max(axis=0)
        tile = pipeline.np.floor((low + high) * .5)
        border = 1.25 / pipeline.SIZE
        if (low - tile).min() < border or (high - tile).max() > 1 - border:
            extent = (high - low).max()
            if not pipeline.np.isfinite(extent) or extent <= 0:
                return
            points[:] = (points - (low + high) * .5) * min(1, (1 - 2 * border) / extent) + .5
            layer.foreach_set("uv", points.ravel())
            obj.data.update()

    pipeline.uv_operator = pack


def use_recovery_projection(pipeline, start_planar=False):
    """Try alternate chart shapes without moving any mesh vertices."""
    import xatlas
    np = pipeline.np

    def unwrap(obj, corners, loops, report):
        joints, _ = pipeline.welded_edges(corners)
        vertices, inverse = np.unique(corners.reshape(-1, 3), axis=0, return_inverse=True)
        faces = inverse.reshape(-1, 3).astype(np.uint32)
        vertices = ((vertices - vertices.mean(axis=0)) * (80 / np.ptp(vertices, axis=0).max())).astype(np.float32)

        def check(raw):
            border = 1.25 / pipeline.SIZE
            low, high = raw.min(axis=(0, 1)), raw.max(axis=(0, 1))
            span = (high - low).max()
            uv = raw
            if low.min() < border or high.max() > 1 - border:
                uv = (raw - (low + high) * .5) * min(1, (1 - 2 * border) / span) + .5
            overlap = len(pipeline.overlaps(uv))
            if overlap:
                raise ValueError(f"UV layout has {overlap:,} positive-area overlaps")
            charts = pipeline.charts_from_uv(uv, joints)
            atlas = pipeline.rasterize(uv, charts)
            padding = pipeline.measured_padding(atlas)
            if padding < 2:
                raise ValueError(f"native xatlas layout gutter is {padding:.2f}px (2px minimum)")
            zero = int(np.count_nonzero(np.abs(pipeline.cross2(uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0])) < 1e-13))
            return uv, charts, atlas, padding, border * pipeline.SIZE, zero

        def pack_rectangles(raw, balanced, ids=None):
            # Keep chart seams and relative UV geometry. A fixed pixel gutter
            # avoids Blender fitting packed UVs across multiple tiles.
            if ids is None:
                overlaps = pipeline.overlaps(raw)
                report(f"  Recovery UV overlap pairs before repacking: {len(overlaps):,}.")
                pipeline.separate_uv_conflicts(raw, overlaps)
                ids = pipeline.charts_from_uv(raw, joints)
            if balanced:
                pipeline.equalize_chart_scale(raw, corners, joints)
            count = int(ids.max()) + 1
            report(f"  Rectangle packing uses {count:,} charts across {len(ids):,} triangles.")
            low = np.full((count, 2), np.inf)
            high = np.full((count, 2), -np.inf)
            np.minimum.at(low, ids, raw.min(axis=1))
            np.maximum.at(high, ids, raw.max(axis=1))
            extents = high - low
            size = pipeline.SIZE
            margin = 1.5

            def fit(scale):
                dimensions = np.ceil(extents * scale + 2 * margin).astype(int)
                if (dimensions > size).any() or np.prod(dimensions, axis=1).sum() > size * size:
                    return None
                skyline = np.zeros(size, dtype=int)
                positions = np.empty((count, 2))
                for chart in np.lexsort((-dimensions[:, 0], -dimensions[:, 1])):
                    width, height = dimensions[chart]
                    rows = np.lib.stride_tricks.sliding_window_view(skyline, width).max(axis=1)
                    x = int(rows.argmin())
                    y = rows[x]
                    if y + height > size:
                        return None
                    skyline[x:x + width] = y + height
                    positions[chart] = (x, y)
                return positions

            start = 0.
            stop = size / extents.max()
            placement = None
            for _ in range(12):
                probe = (start + stop) * .5
                candidate = fit(probe)
                if candidate is None:
                    stop = probe
                else:
                    start, placement = probe, candidate
            if placement is None:
                raise ValueError("UV chart rectangles cannot fit inside the tile with the required gutter")
            uv = ((raw - low[ids, None]) * start + placement[ids, None] + margin).astype(np.float32) / size
            return uv

        def native(smoothing, slack):
            chart = xatlas.ChartOptions()
            chart.max_iterations = 1
            chart.normal_seam_weight = 0
            chart.normal_deviation_weight = smoothing
            chart.max_cost = slack
            pack = xatlas.PackOptions()
            pack.padding = 3
            pack.resolution = pipeline.SIZE
            atlas = xatlas.Atlas()
            atlas.add_mesh(vertices, faces)
            atlas.generate(chart, pack)
            mapping, indices, uv = atlas[0]
            if atlas.atlas_count != 1 or not np.array_equal(mapping[indices], faces):
                raise ValueError("native xatlas layout changed triangle correspondence")
            return (uv[indices] * [atlas.width, atlas.height] / max(atlas.width, atlas.height)).astype(np.float32)

        def smart(angle):
            # Projection may use a temporary welded mesh. The original index
            # order and positions remain the transfer and export source.
            mesh = bpy.data.meshes.new("UV projection only")
            proxy = bpy.data.objects.new("UV projection only", mesh)
            bpy.context.collection.objects.link(proxy)
            try:
                mesh.from_pydata(vertices.tolist(), [], faces.tolist())
                mesh.uv_layers.new(name=pipeline.UV_NAME)
                proxy_vertices, proxy_faces, proxy_loops, _ = pipeline.read_mesh(proxy)
                if not np.array_equal(proxy_vertices[proxy_faces], vertices[faces]):
                    raise ValueError("temporary UV projection mesh changed triangle correspondence")
                pipeline.uv_operator(proxy, bpy.ops.uv.smart_project, angle_limit=math.radians(angle),
                                     island_margin=.0001, area_weight=.5, correct_aspect=False,
                                     scale_to_bounds=False)
                return pipeline.read_uv(proxy, proxy_loops)
            finally:
                bpy.data.objects.remove(proxy, do_unlink=True)
                bpy.data.meshes.remove(mesh)

        def planar():
            # Different projection directions occupy separate chart rectangles.
            # Coincident UVs between charts are harmless before packing.
            normals = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
            axis = np.abs(normals).argmax(axis=1)
            sign = np.sign(normals[np.arange(len(axis)), axis])
            direction = axis * 2 + (sign > 0)
            face = np.arange(len(axis))[:, None]
            vertex = np.arange(3)[None, :]
            raw = np.stack((corners[face, vertex, ((axis + 1) % 3)[:, None]] * sign[:, None],
                            corners[face, vertex, ((axis + 2) % 3)[:, None]]), axis=2)
            parent = list(range(len(raw)))

            def root(face):
                while parent[face] != face:
                    parent[face] = parent[parent[face]]
                    face = parent[face]
                return face

            for (a, _, _), (b, _, _) in joints:
                if direction[a] == direction[b]:
                    parent[root(a)] = root(b)
            _, ids = np.unique([root(i) for i in range(len(raw))], return_inverse=True)
            uv = pack_rectangles(raw, False, ids)
            for _ in range(6):
                overlaps = pipeline.overlaps(uv)
                if not len(overlaps):
                    return check(uv)
                report(f"  Isolating {len(overlaps):,} overlapping pairs after planar chart packing.")
                pipeline.separate_uv_conflicts(uv, overlaps)
                ids = pipeline.charts_from_uv(uv, joints)
                uv = pack_rectangles(uv, False, ids)
            return check(uv)

        def finish(result):
            uv, charts, atlas, padding, border, zero = result
            coverage = np.mean(atlas >= 0)
            if coverage < .08:
                raise ValueError(f"occupied {coverage:.1%} of the atlas (8% minimum)")
            pipeline.write_uv(obj, loops, uv)
            report(f"  LOD0 atlas {charts.max()+1:,} islands, zero positive-area overlaps, "
                   f"{padding:.2f}px sampled gutter, {border:.2f}px border, "
                   f"{coverage:.1%} atlas coverage, {zero} zero-area UV triangles.")
            return uv, charts, atlas

        if start_planar:
            try:
                return finish(planar())
            except ValueError as error:
                report(f"  Rejected planar chart recovery: {error}")

        for label, generate, balanced in (
                ("Smart UV 89 degrees", lambda: smart(89), False),
                ("Smart UV 82 degrees", lambda: smart(82), True),
                ("Smart UV 66 degrees", lambda: smart(66), True),
                ("native xatlas 0.8/4", lambda: native(.8, 4), False),
                ("native xatlas 0.4/7", lambda: native(.4, 7), False)):
            try:
                report(f"  Trying {label} for recovery.")
                raw = generate()
            except ValueError as error:
                report(f"  Rejected {label}: {error}")
                continue
            for operation in ([check] if not label.startswith("Smart") else []) + [
                    lambda uv: check(pack_rectangles(uv, balanced)),
                    lambda uv: check(pack_rectangles(uv, not balanced)),
                    lambda uv: pipeline.pack_uv(obj, corners, loops, joints, uv, balanced, report)]:
                try:
                    return finish(operation(raw.copy()))
                except ValueError as error:
                    report(f"  Rejected {label}: {error}")
        raise ValueError("All alternate atlases failed the validated UV coverage or padding checks")

    pipeline.unwrap = unwrap


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ("source", "pilots", "output", "reports", "pipeline"):
        parser.add_argument("--" + option, type=Path, required=True)
    parser.add_argument("--worker", type=int, default=0)
    parser.add_argument("--workers", type=int, default=1)
    parser.add_argument("--samples", type=int, default=48)
    parser.add_argument("--size", type=int, choices=(512, 1024, 2048), default=512)
    parser.add_argument("--retry-results", type=Path, help="retry failed sources listed in previous worker JSONs")
    parser.add_argument("--defer", action="append", default=[], help="filename glob to leave for a later run")
    parser.add_argument("--only", action="append", default=[], help="select a filename glob within the worker shard")
    parser.add_argument("--planar-uv", action="store_true", help="start recovery with directional charts")
    parser.add_argument("--smart-uv", action="store_true", help="try alternate native xatlas and Smart UV layouts")
    options = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    if not 0 <= options.worker < options.workers or options.samples < 1:
        parser.error("invalid worker index, worker count or sample count")
    source, pilots, output = (path.resolve() for path in (options.source, options.pilots, options.output))
    if any(output == folder or folder in output.parents or output in folder.parents for folder in (source, pilots)):
        parser.error("output must be separate from source and pilot assets")
    output.mkdir(parents=True, exist_ok=True)
    options.reports.mkdir(parents=True, exist_ok=True)
    detail = options.reports / "Blender_Details"
    detail.mkdir(exist_ok=True)

    spec = importlib.util.spec_from_file_location("validated_painting", options.pipeline)
    pipeline = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = pipeline
    sys.dont_write_bytecode = True
    spec.loader.exec_module(pipeline)
    pipeline.SIZE = options.size
    sys.path.insert(0, str(Path(os.environ["LOCALAPPDATA"]) / "MechPainting" / "atlas-0.0.11"))
    import xatlas
    pipeline.adjacency = lambda *_: None  # Unity uses its imported triangle indices on demand.
    if options.smart_uv or options.planar_uv:
        use_recovery_projection(pipeline, start_planar=options.planar_uv)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = .001

    jobs, excluded = resolve_jobs(source, pilots)
    if options.retry_results:
        wanted = {row["source"] for path in options.retry_results.glob("Blender_Worker_*.json")
                  for row in json.loads(path.read_text(encoding="utf-8")) if row["status"] == "error"}
        jobs = [job for job in jobs if job[1] in wanted]
    if options.worker == 0:
        write_json(options.reports / "Blender_Inventory.json", {
            "remaining": len(jobs), "excluded": excluded, "blender": bpy.app.version_string,
            "pipelineSha256": digest(options.pipeline), "xatlas": xatlas.__file__,
        })
    recipe = {"version": RECIPE, "pipeline": digest(options.pipeline),
              "blender": bpy.app.version_string, "samples": options.samples}
    report_path = options.reports / f"Blender_Worker_{options.worker:02d}.json"
    results = []
    original_uv_operator = pipeline.uv_operator
    for path, relative, checksum, key in jobs[options.worker::options.workers]:
        if options.only and not any(fnmatch(path.name, pattern) for pattern in options.only):
            continue
        if any(fnmatch(path.name, pattern) for pattern in options.defer):
            continue
        destination = output / key
        marker = destination / "Prepared.json"
        result = {"source": relative, "key": key}
        try:
            try:
                entry = json.loads(marker.read_text(encoding="utf-8")) if marker.is_file() else {}
            except (OSError, json.JSONDecodeError):
                entry = {}
            if not isinstance(entry, dict):
                entry = {}
            files = (path.name, *OUTPUT_FILES)
            complete = (entry.get("sourceHash") == checksum and entry.get("recipe") == recipe and
                        all((destination / name).is_file() and digest(destination / name) == entry.get("files", {}).get(name)
                            for name in files))
            if not complete:
                marker.unlink(missing_ok=True)
                profiles = (("AABB", "AXIS_ALIGNED", 1.45), ("CONCAVE", "ANY", 1.25),
                            ("CONVEX", "AXIS_ALIGNED", 1.65)) if options.retry_results and not (options.smart_uv or options.planar_uv) else (None,)
                with (detail / f"{key}.txt").open("w", encoding="utf-8", buffering=1) as log:
                    def report(line):
                        print(line.replace("512x512", f"{options.size}x{options.size}"), file=log)

                    for profile in profiles:
                        pipeline.uv_operator = original_uv_operator
                        if profile:
                            use_recovery_packing(pipeline, profile)
                            report(f"Recovery UV packing: {profile}")
                        try:
                            pipeline.process(path.stem, path, destination, options.samples, False, report)
                            break
                        except Exception:
                            traceback.print_exc(file=log)
                            if profile == profiles[-1]:
                                raise
                entry = {"chassis": path.stem, "source": relative, "sourceHash": checksum,
                         "model": path.name, "recipe": recipe, "textureSize": options.size,
                         "files": {name: digest(destination / name) for name in files}}
                write_json(marker, entry)
            result["status"] = "skipped" if complete else "prepared"
        except Exception as error:
            result.update(status="error", error=str(error))
            print(f"ERROR {relative}: {error}", flush=True)
        results.append(result)
        write_json(report_path, results)
    write_json(report_path, results)
    counts = Counter(result["status"] for result in results)
    print(f"SUMMARY worker {options.worker}: {dict(counts)}", flush=True)
    if counts["error"]:
        raise RuntimeError(f'{counts["error"]} assets failed validation')


if __name__ == "__main__":
    main()
