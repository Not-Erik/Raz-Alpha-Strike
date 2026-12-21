using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal static class MiniatureRegionGeometry
    {
        private const float MinPanel = .00035f;

        private sealed class Patch
        {
            internal readonly List<int> Faces = new();
            internal Bounds Box;
            internal Vector3 Center;
            internal Vector3 Normal;
            internal float Area;
            internal int Pixels;
            internal byte Region = 1;
            internal float Confidence = .5f;
        }

        internal static (byte[] Labels, float Confidence, float[] Coverage) Classify(
            Mesh mesh, MechPaintSurface surface, Matrix4x4 transform, string motive, bool missileCarrier,
            Dictionary<string, (byte[], float, float[])> cache, out bool reused)
        {
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = transform.MultiplyPoint3x4(vertices[i]);
            string identity = Identity(motive, missileCarrier, vertices, triangles);
            reused = cache.TryGetValue(identity, out var existing);
            if (reused) return existing;

            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(vertex);
            var sceneScale = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            var center = bounds.center;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - center) / sceneScale;
            Vector3 dimensions = bounds.size / sceneScale;
            int count = surface.TriangleCount;
            var normals = new Vector3[count];
            var areas = new float[count];
            float totalArea = 0;
            for (int f = 0; f < count; f++)
            {
                int i = 3 * f;
                var cross = Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]],
                    vertices[triangles[i + 2]] - vertices[triangles[i]]);
                float length = cross.magnitude;
                areas[f] = length * .5f;
                normals[f] = length > 1e-12f ? cross / length : Vector3.zero;
                totalArea += areas[f];
            }
            if (totalArea <= 0) throw new InvalidDataException("LOD0 geometry has zero surface area.");

            var labels = new byte[count];
            var texels = new int[count];
            int ownedPixels = 0;
            foreach (int owner in surface.Owners)
            {
                if (owner < 0) continue;
                texels[owner]++;
                ownedPixels++;
            }
            var visited = new bool[count];
            var assigned = new bool[count];
            var details = new List<Patch>();
            var coverage = new float[MechRegionDocument.Definitions.Length];
            float certainty = 0;
            bool mech = string.IsNullOrEmpty(motive);
            bool infantry = motive is "f" or "j" or "m";
            for (int f = 0; f < count; f++)
            {
                if (visited[f]) continue;
                var shell = Flood(f, visited, false);
                ClassifyShell(shell, dimensions, mech, infantry, totalArea);
                if (shell.Region != 1)
                {
                    Record(shell);
                    continue;
                }

                foreach (int seed in shell.Faces)
                {
                    if (assigned[seed]) continue;
                    var patch = Flood(seed, assigned, true);
                    ClassifyPanel(patch, dimensions, mech, infantry, missileCarrier, totalArea);
                    details.Add(patch);
                }
            }

            FillAccent(2, .09f);
            FillAccent(MechRegionDocument.TertiaryId, .035f);
            // Large parts of some sculpts are fused. Match visible panels across the
            // sagittal plane only when position, orientation and area all agree.
            foreach (var patch in details)
            {
                if (patch.Area < totalArea * MinPanel)
                {
                    Record(patch);
                    continue;
                }
                if (patch.Region is 2 or 7 && Mathf.Abs(patch.Center.x) > dimensions.x * .12f)
                {
                    var target = Vector3.Reflect(patch.Center, Vector3.right);
                    var normal = Vector3.Reflect(patch.Normal, Vector3.right);
                    Patch opposite = null;
                    float nearest = .045f * .045f;
                    foreach (var other in details)
                    {
                        if (other.Area < patch.Area * .6f || other.Area > patch.Area * 1.65f ||
                            Vector3.Dot(other.Normal, normal) < .9f) continue;
                        float distance = (other.Center - target).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        opposite = other;
                    }
                    if (opposite != null && opposite.Region == 1 && opposite.Confidence < patch.Confidence)
                    {
                        opposite.Region = patch.Region;
                        opposite.Confidence = patch.Confidence;
                    }
                }
            }
            float primary = 0;
            foreach (var patch in details)
                if (patch.Region == 1) primary += patch.Area;
            if (primary < totalArea * .55f)
            {
                var accents = details.FindAll(patch => patch.Region is 2 or MechRegionDocument.TertiaryId);
                accents.Sort((left, right) => left.Confidence.CompareTo(right.Confidence));
                foreach (var patch in accents)
                {
                    if (primary >= totalArea * .55f) break;
                    patch.Region = 1;
                    primary += patch.Area;
                }
            }
            EnsureAccent(2);
            EnsureAccent(MechRegionDocument.TertiaryId);
            foreach (var patch in details)
                if (patch.Area >= totalArea * MinPanel) Record(patch);
            for (int i = 0; i < coverage.Length; i++) coverage[i] /= totalArea;
            var result = (labels, certainty / totalArea, coverage);
            cache.Add(identity, result);
            return result;

            void EnsureAccent(byte region)
            {
                int minimum = Math.Max(8, ownedPixels / 400);
                int visible = 0, secondary = 0;
                foreach (var patch in details)
                {
                    if (patch.Region == region) visible += patch.Pixels;
                    if (patch.Region == 2) secondary += patch.Pixels;
                }
                if (visible >= minimum) return;
                Patch best = null;
                float highest = 0;
                foreach (var patch in details)
                {
                    float fraction = patch.Area / totalArea;
                    if (patch.Pixels < minimum || fraction is < MinPanel or > .16f) continue;
                    bool canUsePrimary = patch.Region == 1 && primary - patch.Area >= totalArea * .51f;
                    bool canUseSecondary = region == MechRegionDocument.TertiaryId && patch.Region == 2 &&
                        secondary - patch.Pixels >= 3 * minimum;
                    if (!canUsePrimary && !canUseSecondary) continue;
                    var location = Location(patch, dimensions);
                    float alignment = region == 2 ? Mathf.Max(patch.Normal.y, Mathf.Abs(patch.Normal.x)) :
                        Mathf.Max(patch.Normal.z, Mathf.Abs(patch.Normal.x) * .85f);
                    float score = .40f * alignment + .28f * location.y + .18f * location.z +
                        .14f * Mathf.Min(1, fraction * 35) + (canUsePrimary ? .15f : 0);
                    if (score <= highest) continue;
                    best = patch;
                    highest = score;
                }
                if (best == null) return;
                if (best.Region == 1) primary -= best.Area;
                best.Region = region;
                best.Confidence = .48f;
            }

            void FillAccent(byte region, float targetFraction)
            {
                var candidates = new List<(Patch Patch, float Score)>();
                float covered = 0;
                foreach (var patch in details)
                {
                    if (patch.Region == region) covered += patch.Area;
                    float fraction = patch.Area / totalArea;
                    if (patch.Region != 1 || fraction is < MinPanel or > .042f) continue;
                    Vector3 location = Location(patch, dimensions);
                    bool secondary = region == 2;
                    if (location.y < .48f || (!secondary && location.z < .58f)) continue;
                    float alignment = secondary ? Mathf.Max(patch.Normal.y, Mathf.Abs(patch.Normal.x)) : patch.Normal.z;
                    if (alignment < .35f) continue;
                    float lateral = Mathf.Abs(location.x - .5f);
                    float placement = secondary ? (mech ? lateral * 2 : location.y) : 1 - lateral * 2;
                    candidates.Add((patch, alignment * .4f + location.y * .25f + placement * .35f));
                }
                foreach (var (patch, _) in System.Linq.Enumerable.OrderByDescending(candidates, item => item.Score))
                {
                    if (covered >= totalArea * targetFraction) break;
                    patch.Region = region;
                    patch.Confidence = .60f;
                    covered += patch.Area;
                }
            }

            Patch Flood(int first, bool[] included, bool panel)
            {
                var patch = new Patch { Box = new Bounds(vertices[triangles[first * 3]], Vector3.zero) };
                patch.Faces.Add(first);
                included[first] = true;
                for (int i = 0; i < patch.Faces.Count; i++)
                {
                    int face = patch.Faces[i];
                    int t = face * 3;
                    var a = vertices[triangles[t]];
                    var b = vertices[triangles[t + 1]];
                    var c = vertices[triangles[t + 2]];
                    patch.Box.Encapsulate(a);
                    patch.Box.Encapsulate(b);
                    patch.Box.Encapsulate(c);
                    patch.Area += areas[face];
                    patch.Pixels += texels[face];
                    patch.Center += (a + b + c) * (areas[face] / 3);
                    patch.Normal += normals[face] * areas[face];
                    for (int edge = 0; edge < 3; edge++)
                    {
                        int next = surface.AdjacentFace(face, edge);
                        if (next < 0 || included[next] || (panel &&
                            (Vector3.Dot(normals[face], normals[next]) < .84f ||
                             Vector3.Dot(normals[first], normals[next]) < .57f))) continue;
                        included[next] = true;
                        patch.Faces.Add(next);
                    }
                }
                patch.Center /= Mathf.Max(patch.Area, .00000001f);
                float normalLength = patch.Normal.magnitude;
                if (normalLength > 1e-12f) patch.Normal /= normalLength;
                return patch;
            }

            void Record(Patch patch)
            {
                foreach (int face in patch.Faces) labels[face] = patch.Region;
                coverage[patch.Region] += patch.Area;
                certainty += patch.Area * patch.Confidence;
            }
        }

        private static void ClassifyShell(Patch patch, Vector3 dimensions, bool mech, bool infantry, float total)
        {
            var s = patch.Box.size;
            Vector3 c = Location(patch, dimensions);
            float fraction = patch.Area / total;
            if (fraction is < .0015f or > .14f) return;
            if (!infantry && s.z > Mathf.Max(s.x, s.y) * 1.8f &&
                patch.Box.max.z > dimensions.z * .37f && c.z > .57f && c.y > .37f)
                Set(4, .76f); // Detached, forward-projecting barrel.
            else if (!mech && !infantry && (c.x is < .19f or > .81f) && c.y < .32f &&
                (s.z > s.x * 1.5f || s.x < s.y * .85f))
                Set(5, .75f); // Running gear below hull armor.
            else if (!infantry && c.z < .18f && c.y is > .36f and < .83f && fraction < .021f &&
                Mathf.Max(s.x, s.y) < .19f)
                Set(6, .62f); // Small recessed rear component.
            else if (mech && c.y > .85f && Mathf.Abs(c.x - .5f) < .13f && c.z > .56f && fraction < .028f)
                Set(3, .65f); // Detached, central forward head detail.

            void Set(byte id, float confidence) { patch.Region = id; patch.Confidence = confidence; }
        }

        private static void ClassifyPanel(Patch patch, Vector3 dimensions, bool mech, bool infantry,
            bool missileCarrier, float total)
        {
            Vector3 c = Location(patch, dimensions);
            Vector3 n = patch.Normal;
            float fraction = patch.Area / total;
            if (fraction < MinPanel) return;
            var size = patch.Box.size;
            if (missileCarrier && c.y > .66f && c.z > .56f && n.z > .45f && Mathf.Abs(n.y) < .72f)
                Set(4, .84f);
            else if (!infantry && fraction < .016f && c.z > .81f && c.y > .42f &&
                (!mech || Mathf.Abs(c.x - .5f) > .14f) && Mathf.Abs(n.z) < .42f &&
                size.z > Mathf.Max(size.x, size.y) * 1.5f)
                Set(4, .65f); // Side faces of long, narrow fused projections.
            else if (!infantry && !missileCarrier && fraction < .025f && n.z > .54f && Mathf.Abs(c.x - .5f) < .16f &&
                c.z > .59f && c.y > (mech ? .77f : .53f) && Mathf.Abs(n.y) < .85f)
                Set(3, .61f);
            else if (!infantry && fraction < .014f && n.z < -.76f && c.z < .24f && c.y is > .36f and < .83f &&
                patch.Box.size.x < .16f && patch.Box.size.y < .13f)
                Set(6, .58f);
            else if (mech && fraction < .022f && Mathf.Abs(n.y) < .4f && c.y is > .31f and < .48f &&
                Mathf.Abs(c.x - .5f) is > .12f and < .36f && c.z is > .30f and < .69f)
                Set(5, .57f);
            else if (!mech && !infantry && c.y < .30f && Mathf.Abs(c.x - .5f) > .28f &&
                Mathf.Abs(n.x) > .56f && fraction < .075f)
                Set(5, .70f);
            else if (fraction < .026f && Mathf.Abs(n.y) < .55f && n.z > .55f &&
                c.y is > .42f and < .91f && c.z > .64f)
                Set(MechRegionDocument.TertiaryId, .67f);
            else if (fraction < .07f && (n.y > .58f && c.y > .60f ||
                Mathf.Abs(n.x) > .78f && c.y > .53f && c.z is > .25f and < .77f))
                Set(2, .69f);
            else if (fraction > .018f) patch.Confidence = .84f;

            void Set(byte id, float confidence) { patch.Region = id; patch.Confidence = confidence; }
        }

        private static Vector3 Location(Patch patch, Vector3 size) => new(
            .5f + patch.Center.x / Mathf.Max(.00001f, size.x),
            .5f + patch.Center.y / Mathf.Max(.00001f, size.y),
            .5f + patch.Center.z / Mathf.Max(.00001f, size.z));

        private static string Identity(string motive, bool missileCarrier, Vector3[] vertices, int[] triangles)
        {
            using var stream = new MemoryStream(16 + vertices.Length * 12 + triangles.Length * 4);
            using var writer = new BinaryWriter(stream);
            writer.Write(motive ?? "");
            writer.Write(missileCarrier);
            writer.Write(vertices.Length);
            foreach (var p in vertices) { writer.Write(p.x); writer.Write(p.y); writer.Write(p.z); }
            foreach (int index in triangles) writer.Write(index);
            return MechPaintSchemes.Hash(stream.ToArray());
        }
    }
}
