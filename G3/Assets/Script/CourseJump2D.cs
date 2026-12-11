using System.Collections.Generic;
using UnityEngine;

/// <summary>Integrates a jump in distance along a road and height above it.</summary>
internal sealed class CourseJump2D
{
    private readonly List<Collider2D> nearby = new();
    private Road road;
    private float distance;
    private float height;
    private float takeoffGap;
    private float verticalSpeed;
    private float heading;

    public bool Active => road != null;

    public void Cancel() => road = null;

    public bool Begin(Collider2D surface, Vector2 position, Vector2 normal, Vector2 forward, float speed)
    {
        if (!Road.TryCreate(surface, position, normal, out var candidate, out distance)) return false;
        candidate.Sample(distance, out var point, out var tangent, out var outward);
        heading = Vector2.Dot(tangent, forward) >= 0 ? 1f : -1f;
        takeoffGap = Mathf.Max(0f, Vector2.Dot(position - point, outward));
        height = 0f;
        verticalSpeed = speed;
        road = candidate;
        return true;
    }

    public bool Advance(float speed, float gravity, float dt, out Vector2 position, out Vector2 forward,
        out Vector2 normal, out Vector2 velocity, out Collider2D landed)
    {
        landed = null;
        verticalSpeed -= gravity * dt;
        height += verticalSpeed * dt;
        distance += speed * heading * dt;
        bool hasRoad = road.Collider != null && road.Collider.isActiveAndEnabled;
        if (hasRoad && road.Closed)
            distance = Mathf.Repeat(distance, road.Length);
        for (int i = 0; hasRoad && (distance < 0f || distance > road.Length) && i < 4; i++)
            hasRoad = TryContinue();

        float sample = Mathf.Clamp(distance, 0f, road.Length);
        road.Sample(sample, out var point, out var tangent, out normal);
        forward = tangent * heading;
        velocity = forward * speed + normal * verticalSpeed;
        position = point + normal * (takeoffGap + Mathf.Max(0f, height));
        if (!hasRoad || distance < 0f || distance > road.Length)
        {
            Cancel();
            return false;
        }
        if (height <= 0f && verticalSpeed <= 0f)
        {
            landed = road.Collider;
            Cancel();
        }
        return true;
    }

    private bool TryContinue()
    {
        const float seamTolerance = .22f;
        bool pastEnd = distance > road.Length;
        float end = pastEnd ? road.Length : 0f;
        float overflow = Mathf.Abs(distance - end);
        road.Sample(end, out var point, out var tangent, out var normal);
        Vector2 direction = pastEnd ? tangent : -tangent;
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = 1 << road.Collider.gameObject.layer };
        Physics2D.OverlapCircle(point, seamTolerance, filter, nearby);
        Road best = null;
        bool bestAtStart = false;
        float bestHeading = .7f;
        foreach (var candidate in nearby)
        {
            if (candidate == road.Collider || candidate.isTrigger ||
                !Road.TryCreate(candidate, point, normal, out var next, out float nearest))
                continue;

            bool atStart = nearest < next.Length * .5f;
            if (Mathf.Min(nearest, next.Length - nearest) > seamTolerance) continue;
            next.Sample(atStart ? 0f : next.Length, out var join, out var nextTangent, out var nextNormal);
            if ((join - point).sqrMagnitude > seamTolerance * seamTolerance ||
                Vector2.Dot(nextNormal, normal) < .7f)
                continue;
            float alignment = Vector2.Dot(atStart ? nextTangent : -nextTangent, direction);
            if (alignment <= bestHeading) continue;
            best = next;
            bestHeading = alignment;
            bestAtStart = atStart;
        }
        if (best == null) return false;
        road = best;
        distance = bestAtStart ? overflow : road.Length - overflow;
        if (pastEnd != bestAtStart) heading *= -1f;
        return true;
    }

    private sealed class Road
    {
        private readonly Vector2[] points;
        private readonly float[] lengths;
        private readonly float side;

        public Collider2D Collider { get; }
        public float Length => lengths[^1];
        public bool Closed { get; }

        private Road(Collider2D collider, Vector2[] points, float side, bool closed)
        {
            Collider = collider;
            this.points = points;
            this.side = side;
            Closed = closed;
            lengths = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                lengths[i] = lengths[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        }

        public static bool TryCreate(Collider2D surface, Vector2 position, Vector2 normal, out Road road, out float s)
        {
            road = null;
            s = 0f;
            if (surface == null) return false;
            if (surface.TryGetComponent<StageCurve>(out var curve))
            {
                var center = StageCurve.SampleCenterline(curve.ControlPoints, curve.SegmentsPerSpan,
                    curve.SmoothCurve, curve.ClosedLoop);
                if (center.Count < 2) return false;
                StageCurve.BuildRibbonEdges(center, curve.Thickness, curve.ClosedLoop, out var top, out var bottom);
                if (curve.ClosedLoop)
                {
                    top.Add(top[0]);
                    bottom.Add(bottom[0]);
                }
                var a = FromLocal(surface, top.ToArray(), 1f, curve.ClosedLoop);
                var b = FromLocal(surface, bottom.ToArray(), -1f, curve.ClosedLoop);
                float aDist = a.Project(position, normal, out float aS);
                float bDist = b.Project(position, normal, out float bS);
                road = aDist <= bDist ? a : b;
                s = aDist <= bDist ? aS : bS;
                return !float.IsPositiveInfinity(Mathf.Min(aDist, bDist));
            }
            if (surface is BoxCollider2D box)
            {
                var transform = box.transform;
                Vector2 localUp = transform.InverseTransformDirection(normal);
                var extent = box.size * .5f;
                var face = Mathf.Abs(localUp.y) >= Mathf.Abs(localUp.x)
                    ? new Vector2(0f, Mathf.Sign(localUp.y))
                    : new Vector2(Mathf.Sign(localUp.x), 0f);
                var along = new Vector2(face.y, -face.x);
                var center = box.offset + Vector2.Scale(face, extent);
                var offset = Vector2.Scale(along, extent);
                road = FromLocal(surface, new[] { center - offset, center + offset }, 1f);
                return !float.IsPositiveInfinity(road.Project(position, normal, out s));
            }
            return false;
        }

        private static Road FromLocal(Collider2D surface, Vector2[] points, float side, bool closed = false)
        {
            if (surface.transform.localToWorldMatrix.determinant < 0f) side = -side;
            for (int i = 0; i < points.Length; i++) points[i] = surface.transform.TransformPoint(points[i]);
            return new Road(surface, points, side, closed);
        }

        private float Project(Vector2 position, Vector2 normal, out float distance)
        {
            float best = float.PositiveInfinity;
            distance = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                var line = points[i] - points[i - 1];
                if (line.sqrMagnitude < 1e-8f) continue;
                var tangent = line.normalized;
                if (Vector2.Dot(new Vector2(-tangent.y, tangent.x) * side, normal) <= .2f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(position - points[i - 1], line) / line.sqrMagnitude);
                float error = (position - (points[i - 1] + line * t)).sqrMagnitude;
                if (error >= best) continue;
                best = error;
                distance = Mathf.Lerp(lengths[i - 1], lengths[i], t);
            }
            return best;
        }

        public void Sample(float s, out Vector2 point, out Vector2 tangent, out Vector2 normal)
        {
            int i = System.Array.BinarySearch(lengths, s);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 1, points.Length - 1);
            float t = Mathf.InverseLerp(lengths[i - 1], lengths[i], s);
            var along = (points[i] - points[i - 1]).normalized;
            var before = i > 1 ? (points[i - 1] - points[i - 2]).normalized :
                Closed ? (points[^1] - points[^2]).normalized : along;
            var after = i + 1 < points.Length ? (points[i + 1] - points[i]).normalized :
                Closed ? (points[1] - points[0]).normalized : along;
            tangent = Vector2.Lerp((before + along).normalized, (along + after).normalized, t).normalized;
            normal = new Vector2(-tangent.y, tangent.x) * side;
            point = Vector2.Lerp(points[i - 1], points[i], t);
        }
    }
}
