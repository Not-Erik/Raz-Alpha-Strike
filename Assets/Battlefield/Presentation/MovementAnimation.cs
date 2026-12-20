using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal enum PlaybackSpeed { Instant, Normal, Double, Quadruple }

    internal sealed class MovementAnimation
    {
        private UnitPiece piece;
        private BattlefieldMap trailMap;
        private Vector3[] points, flightBases;
        private float[] routeLevels;
        private Quaternion[] flightHeadings;
        private Quaternion startFacing, finishFacing;
        private float elapsed, travel, total, peak;
        private int jumpDistance;
        private bool jump;
        private MovementMode mode;
        private float nextTrail;
        internal CombatFeedback Feedback { get; set; }
        internal TacticalAudio Audio { get; set; }
        internal Func<Hex, float, float> RampRestHeight { get; set; }
        internal Func<Vector3, float, float, float> RampTransitHeight { get; set; }

        internal PlaybackSpeed Speed { get; set; } = PlaybackSpeed.Normal;
        internal bool Busy => piece != null;
        internal float Duration => total;

        internal void Start(UnitPiece unit, IReadOnlyList<Hex> path, BattlefieldMap map,
            float step, MovementMode mode, HexDirection? arrivalFacing = null, IReadOnlyList<FlightStep> flight = null,
            int initialFloor = 0, IReadOnlyList<FlightStep> surfaceRoute = null, int? destinationFloor = null)
        {
            piece = unit;
            trailMap = map;
            this.mode = mode;
            nextTrail = 0;
            points = new Vector3[path.Count];
            for (int i = 0; i < path.Count; i++) points[i] = MovementOverlay.Position(map, path[i], step, piece.State.Definition.Profile);
            points[0].y += initialFloor * step;
            if (points.Length > 1) points[^1].y += (destinationFloor ?? piece.State.BuildingFloor) * step;
            if (surfaceRoute != null && surfaceRoute.Count == path.Count)
            {
                for (int i = 0; i < points.Length; i++)
                    if (surfaceRoute[i].Altitude is { } level) points[i].y = level * step;
                if (surfaceRoute[^1].Altitude.HasValue && unit.State.Position.Equals(path[^1]))
                    points[^1].y = unit.State.LevelOn(map[path[^1]]) * step;
            }
            routeLevels = null;
            if (flight == null && RampRestHeight != null && map.Bridges.Count > 0)
            {
                routeLevels = new float[path.Count];
                for (int i = 0; i < points.Length; i++)
                {
                    routeLevels[i] = points[i].y;
                    points[i].y = RampRestHeight(path[i], points[i].y);
                }
            }
            startFacing = unit.transform.localRotation;
            flightBases = null;
            if (flight != null)
            {
                flightBases = new Vector3[path.Count];
                flightHeadings = new Quaternion[path.Count];
                for (int i = 0; i < path.Count; i++)
                {
                    flightBases[i] = MovementOverlay.Position(map, path[i], step);
                    points[i] = MovementOverlay.FlightPosition(map, flight[i], step, unit.State.Definition.Profile);
                    if (!flight[i].Altitude.HasValue && RampRestHeight != null && map.Bridges.Count > 0)
                    {
                        float rest = RampRestHeight(path[i], points[i].y);
                        if (rest > points[i].y) points[i].y = flightBases[i].y = rest;
                    }
                    flightHeadings[i] = i == 0 ? startFacing :
                        path[i].Equals(path[i - 1]) ? flightHeadings[i - 1] : Heading(points[i - 1], points[i]);
                }
            }
            finishFacing = Quaternion.Euler(0, 60 * (int)(arrivalFacing ?? unit.State.Facing), 0);
            jump = mode == MovementMode.Jump;
            jumpDistance = path[0].Distance(path[path.Count - 1]);
            peak = JumpPeak(points[0], points[^1], step, unit.State.JumpMove);
            elapsed = 0;
            float length = jump ? 0.4f + 0.1f * jumpDistance :
                (path.Count - 1) * 0.15f / (mode == MovementMode.Sprint ? 1.5f : 1);
            float tail = path.Count == 1
                ? (Quaternion.Angle(startFacing, finishFacing) > 0.1f ? 0.15f : 0)
                : !jump && Quaternion.Angle(flightBases == null ? Heading(points[^2], points[^1]) : flightHeadings[^1], finishFacing) > 0.1f ? 0.15f : 0;
            float cap = Mathf.Min(1, 2 / Mathf.Max(0.001f, length + tail));
            travel = length * cap;
            total = (length + tail) * cap;
            if (Speed == PlaybackSpeed.Instant || total <= 0) Finish();
            else if (travel > 0) Audio?.StartMotion(unit, mode);
        }

        internal void Tick(float delta)
        {
            if (!Busy) return;
            if (Speed == PlaybackSpeed.Instant) { Finish(); return; }
            float rate = Speed == PlaybackSpeed.Quadruple ? 4 : Speed == PlaybackSpeed.Double ? 2 : 1;
            elapsed += delta * rate;
            if (elapsed >= total)
            {
                var landed = piece;
                Finish();
                if (jump && jumpDistance > 0)
                {
                    Feedback?.Trail(landed, mode, rate, landing: true, terrain: TrailTerrain(landed));
                    Audio?.Play("sfx.movement.landing", landed.FocusPoint);
                }
                return;
            }
            if (flightBases != null)
            {
                AnimateFlight();
                return;
            }
            if (jump)
            {
                float t = elapsed / travel;
                var position = JumpPoint(points[0], points[^1], peak, jumpDistance, t);
                if (routeLevels != null && RampTransitHeight != null)
                    position.y = RampTransitHeight(position, routeLevels[0], routeLevels[^1]);
                piece.transform.SetLocalPositionAndRotation(position,
                    Quaternion.Slerp(startFacing, finishFacing, Mathf.SmoothStep(0, 1, t)));
            }
            else if (elapsed >= travel || points.Length == 1)
            {
                var before = points.Length > 1 ? Heading(points[^2], points[^1]) : startFacing;
                piece.transform.SetLocalPositionAndRotation(points[^1],
                    Quaternion.Slerp(before, finishFacing, Mathf.SmoothStep(0, 1, (elapsed - travel) / (total - travel))));
            }
            else
            {
                float progress = elapsed / travel * (points.Length - 1);
                int edge = Mathf.Min(points.Length - 2, Mathf.FloorToInt(progress));
                float t = progress - edge;
                Vector3 a = points[edge], b = points[edge + 1];
                float ramp = b.y >= a.y ? Mathf.Min(1, t * 2) : Mathf.Max(0, t * 2 - 1);
                var position = Vector3.Lerp(a, b, t);
                position.y = Mathf.SmoothStep(a.y, b.y, ramp);
                if (routeLevels != null && RampTransitHeight != null)
                    position.y = RampTransitHeight(position, routeLevels[edge], routeLevels[edge + 1]);
                var before = edge == 0 ? startFacing : Heading(points[edge - 1], a);
                piece.transform.SetLocalPositionAndRotation(position,
                    Quaternion.Slerp(before, Heading(a, b), Mathf.SmoothStep(0, 1, Mathf.Min(1, t * 2))));
            }
            if (mode != MovementMode.Swim && points.Length > 1 && elapsed < travel && elapsed >= nextTrail)
            {
                Feedback?.Trail(piece, mode, rate, terrain: TrailTerrain(piece));
                nextTrail = elapsed + 0.065f;
            }
        }

        private string TrailTerrain(UnitPiece unit)
        {
            var position = unit.transform.localPosition;
            var hex = Hex.FromPlane(position.x, position.z);
            return trailMap.Contains(hex) ? trailMap[hex].TerrainId : null;
        }

        private void AnimateFlight()
        {
            if (elapsed >= travel || points.Length == 1)
            {
                float t = Mathf.SmoothStep(0, 1, (elapsed - travel) / (total - travel));
                piece.transform.SetLocalPositionAndRotation(flightBases[^1], Quaternion.Slerp(flightHeadings[^1], finishFacing, t));
                piece.SetFlightHeight(points[^1].y);
                return;
            }

            float progress = elapsed / travel * (points.Length - 1);
            int edge = Mathf.Min(points.Length - 2, (int)progress);
            float tEdge = progress - edge;
            var ground = Vector3.Lerp(flightBases[edge], flightBases[edge + 1], tEdge);
            ground.y = tEdge < 0.5f ? flightBases[edge].y : flightBases[edge + 1].y;
            piece.transform.SetLocalPositionAndRotation(ground,
                Quaternion.Slerp(flightHeadings[edge], flightHeadings[edge + 1], Mathf.SmoothStep(0, 1, tEdge)));
            piece.SetFlightHeight(Mathf.SmoothStep(points[edge].y, points[edge + 1].y, tEdge));
        }

        private void Finish()
        {
            piece.transform.SetLocalPositionAndRotation(flightBases == null ? points[^1] : flightBases[^1], finishFacing);
            if (flightBases != null) piece.SetFlightHeight(points[^1].y);
            piece = null;
            Audio?.StopMotion();
            Physics.SyncTransforms();
        }

        private static Quaternion Heading(Vector3 a, Vector3 b) => Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.z - a.z));

        internal static float JumpPeak(Vector3 a, Vector3 b, float step, int allowance) =>
            Mathf.Max(a.y + (allowance / 2) * step, b.y) + 0.3f;

        internal static Vector3 JumpPoint(Vector3 a, Vector3 b, float peak, int distance, float t)
        {
            float ramp = 0.4f / Mathf.Max(1, distance);
            var point = Vector3.Lerp(a, b, t);
            point.y = t < ramp ? Mathf.SmoothStep(a.y, peak, t / ramp) :
                t > 1 - ramp ? Mathf.SmoothStep(b.y, peak, (1 - t) / ramp) : peak;
            point.y += 0.24f * 4 * t * (1 - t);
            return point;
        }
    }
}
