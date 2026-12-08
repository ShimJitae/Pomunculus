using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class OccluderGeometry
{
    private static readonly int[] frustumFaces =
    {
        0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 5, 4,
        1, 2, 6, 5, 2, 3, 7, 6, 3, 0, 4, 7
    };

    private readonly Plane[] meshPlanes = new Plane[6];
    private readonly Dictionary<Mesh, OccluderMeshData> meshData = new();

    internal bool Intersects(Collider collider, Plane[] planes, Vector3[] corners)
    {
        switch (collider)
        {
            case BoxCollider box:
                return IntersectsBox(box, planes, corners);
            case MeshCollider mesh:
                return IntersectsMesh(mesh, planes, corners);
            case SphereCollider sphere:
                return IntersectsSphere(sphere, planes, corners);
            default:
                return false;
        }
    }

    internal void AddMeshData(OccluderMeshData data)
    {
        meshData[data.Source] = data;
    }

    private static bool IntersectsBox(BoxCollider box, Plane[] planes, Vector3[] corners)
    {
        Transform transform = box.transform;
        Vector3 center = transform.TransformPoint(box.center);
        Vector3 extents = Vector3.Scale(box.size, Absolute(transform.lossyScale)) * 0.5f;
        Quaternion rotation = transform.rotation;
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 forward = rotation * Vector3.forward;

        // 분리축은 절두체의 면 법선, 박스의 축, 두 형상의 모서리 방향을 외적한 축이다.
        foreach (Plane plane in planes)
        {
            float radius = ProjectBoxRadius(plane.normal, right, up, forward, extents);
            if (HasSeparatingBoxAxis(plane.normal, radius, center, corners))
            {
                return false;
            }
        }

        return !HasSeparatingBoxAxis(right, extents.x, center, corners)
            && !HasSeparatingBoxAxis(up, extents.y, center, corners)
            && !HasSeparatingBoxAxis(forward, extents.z, center, corners)
            && !HasSeparatingEdgeAxis(right, right, up, forward, extents, center, corners)
            && !HasSeparatingEdgeAxis(up, right, up, forward, extents, center, corners)
            && !HasSeparatingEdgeAxis(forward, right, up, forward, extents, center, corners);
    }

    private static bool HasSeparatingEdgeAxis(
        Vector3 boxAxis, Vector3 right, Vector3 up, Vector3 forward, Vector3 extents, Vector3 center, Vector3[] corners)
    {
        for (int i = 0; i < 4; i++)
        {
            // 근평면과 바깥쪽 평면의 대응하는 변은 서로 평행하다.
            Vector3 nearEdge = corners[(i + 1) % 4] - corners[i];
            Vector3 depthEdge = corners[i + 4] - corners[i];
            Vector3 nearAxis = Vector3.Cross(boxAxis, nearEdge);
            Vector3 depthAxis = Vector3.Cross(boxAxis, depthEdge);
            if (HasSeparatingBoxAxis(nearAxis, ProjectBoxRadius(nearAxis, right, up, forward, extents), center, corners)
                || HasSeparatingBoxAxis(depthAxis, ProjectBoxRadius(depthAxis, right, up, forward, extents), center, corners))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasSeparatingBoxAxis(Vector3 axis, float radius, Vector3 center, Vector3[] corners)
    {
        bool allAbove = true;
        bool allBelow = true;
        foreach (Vector3 corner in corners)
        {
            float projected = Vector3.Dot(axis, corner - center);
            allAbove &= projected > radius;
            allBelow &= projected < -radius;
            if (!allAbove && !allBelow)
            {
                return false;
            }
        }
        return allAbove || allBelow;
    }

    private static float ProjectBoxRadius(Vector3 axis, Vector3 right, Vector3 up, Vector3 forward, Vector3 extents)
    {
        return Mathf.Abs(Vector3.Dot(axis, right)) * extents.x
            + Mathf.Abs(Vector3.Dot(axis, up)) * extents.y
            + Mathf.Abs(Vector3.Dot(axis, forward)) * extents.z;
    }

    private static bool IntersectsSphere(SphereCollider sphere, Plane[] planes, Vector3[] corners)
    {
        Transform transform = sphere.transform;
        Vector3 center = transform.TransformPoint(sphere.center);
        Vector3 scale = Absolute(transform.lossyScale);
        float radius = sphere.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
        bool centerInside = true;
        foreach (Plane plane in planes)
        {
            float distance = plane.GetDistanceToPoint(center);
            if (distance < -radius)
            {
                return false;
            }
            centerInside &= distance >= 0f;
        }
        if (centerInside)
        {
            return true;
        }

        // 절두체 바깥의 점과 가장 가까운 곳은 면 또는 그 경계에 있다.
        float squaredRadius = radius * radius;
        for (int i = 0; i < frustumFaces.Length; i += 4)
        {
            Vector3 a = corners[frustumFaces[i]];
            Vector3 b = corners[frustumFaces[i + 1]];
            Vector3 c = corners[frustumFaces[i + 2]];
            Vector3 d = corners[frustumFaces[i + 3]];
            if (SquaredDistanceToTriangle(center, a, b, c) <= squaredRadius
                || SquaredDistanceToTriangle(center, a, c, d) <= squaredRadius)
            {
                return true;
            }
        }
        return false;
    }

    private static float SquaredDistanceToTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        float distance = Vector3.Dot(point - a, normal);
        Vector3 projected = point - distance * normal;
        if (normal.sqrMagnitude > 0f
            && Vector3.Dot(Vector3.Cross(b - a, projected - a), normal) >= 0f
            && Vector3.Dot(Vector3.Cross(c - b, projected - b), normal) >= 0f
            && Vector3.Dot(Vector3.Cross(a - c, projected - c), normal) >= 0f)
        {
            return distance * distance;
        }

        return Mathf.Min(
            SquaredDistanceToSegment(point, a, b),
            Mathf.Min(SquaredDistanceToSegment(point, b, c), SquaredDistanceToSegment(point, c, a)));
    }

    private static float SquaredDistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 edge = b - a;
        float squaredLength = edge.sqrMagnitude;
        float t = squaredLength > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, edge) / squaredLength) : 0f;
        return (point - (a + t * edge)).sqrMagnitude;
    }

    private bool IntersectsMesh(MeshCollider collider, Plane[] planes, Vector3[] corners)
    {
        Mesh mesh = collider.sharedMesh;
        if (mesh == null)
        {
            return false;
        }

        if (!meshData.TryGetValue(mesh, out OccluderMeshData data))
        {
            data = OccluderMeshData.Create(mesh);
            meshData.Add(mesh, data);
        }
        if (data == null)
        {
            return false;
        }
        if (collider.convex)
        {
            return OccluderConvexIntersection.Intersects(data.Vertices, corners, collider.transform.worldToLocalMatrix);
        }

        // 월드 평면을 메시 로컬 좌표로 옮겨, 동일한 메시의 AABB 계층을 여러 인스턴스가 공유한다.
        Matrix4x4 transpose = collider.transform.localToWorldMatrix.transpose;
        for (int i = 0; i < planes.Length; i++)
        {
            Vector3 normal = planes[i].normal;
            Vector4 local = transpose * new Vector4(normal.x, normal.y, normal.z, planes[i].distance);
            Vector3 localNormal = new(local.x, local.y, local.z);
            float length = localNormal.magnitude;
            if (length == 0f)
            {
                return false;
            }
            meshPlanes[i] = new Plane(localNormal / length, local.w / length);
        }

        return data.Intersects(meshPlanes);
    }

    internal static bool TriangleIntersectsFrustum(Vector3 a, Vector3 b, Vector3 c, Plane[] planes)
    {
        // 볼록 다각형은 평면 하나로 자를 때 정점이 최대 하나 늘어난다.
        Span<Vector3> input = stackalloc Vector3[9];
        Span<Vector3> output = stackalloc Vector3[9];
        input[0] = a;
        input[1] = b;
        input[2] = c;
        int count = 3;

        foreach (Plane plane in planes)
        {
            int clippedCount = 0;
            Vector3 previous = input[count - 1];
            float previousDistance = plane.GetDistanceToPoint(previous);
            for (int i = 0; i < count; i++)
            {
                Vector3 current = input[i];
                float distance = plane.GetDistanceToPoint(current);
                if ((previousDistance >= 0f) != (distance >= 0f))
                {
                    float t = previousDistance / (previousDistance - distance);
                    output[clippedCount++] = Vector3.LerpUnclamped(previous, current, t);
                }
                if (distance >= 0f)
                {
                    output[clippedCount++] = current;
                }
                previous = current;
                previousDistance = distance;
            }
            if (clippedCount < 3)
            {
                return false;
            }

            Span<Vector3> temporary = input;
            input = output;
            output = temporary;
            count = clippedCount;
        }

        for (int i = 1; i < count - 1; i++)
        {
            if (Vector3.Cross(input[i] - input[0], input[i + 1] - input[0]).sqrMagnitude > 0f)
            {
                return true;
            }
        }
        return false;
    }

    private static Vector3 Absolute(Vector3 vector)
    {
        return new Vector3(Mathf.Abs(vector.x), Mathf.Abs(vector.y), Mathf.Abs(vector.z));
    }
}
