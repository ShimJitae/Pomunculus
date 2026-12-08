using System;
using UnityEngine;

// 원본 정점의 볼록 껍질과 절두체를 GJK로 비교한다.
internal static class OccluderConvexIntersection
{
    private const int c_maxIterations = 32;

    internal static bool Intersects(Vector3[] vertices, Vector3[] corners, Matrix4x4 worldToLocal)
    {
        if (vertices.Length == 0)
        {
            return false;
        }

        Span<Vector3> frustum = stackalloc Vector3[8];
        for (int i = 0; i < frustum.Length; i++)
        {
            frustum[i] = worldToLocal.MultiplyPoint3x4(corners[i]);
        }

        Span<Vector3> simplex = stackalloc Vector3[4];
        Vector3 direction = frustum[0] - vertices[0];
        simplex[0] = Support(vertices, frustum, direction);
        int count = 1;
        direction = -simplex[0];

        for (int i = 0; i < c_maxIterations; i++)
        {
            if (direction.sqrMagnitude == 0f)
            {
                return true;
            }

            Vector3 support = Support(vertices, frustum, direction);
            if (Vector3.Dot(support, direction) < 0f)
            {
                return false;
            }

            for (int j = count; j > 0; j--)
            {
                simplex[j] = simplex[j - 1];
            }
            simplex[0] = support;
            count++;

            if (count == 4 && ContainsOriginOrReduce(simplex, ref count))
            {
                return true;
            }
            if (count == 3)
            {
                ReduceTriangle(simplex, ref count, out direction);
            }
            else
            {
                ReduceLine(simplex, ref count, out direction);
            }
        }
        return false;
    }

    private static Vector3 Support(Vector3[] vertices, Span<Vector3> frustum, Vector3 direction)
    {
        return FurthestPoint(vertices, direction) - FurthestPoint(frustum, -direction);
    }

    private static Vector3 FurthestPoint(ReadOnlySpan<Vector3> vertices, Vector3 direction)
    {
        Vector3 furthest = vertices[0];
        float greatest = Vector3.Dot(furthest, direction);
        for (int i = 1; i < vertices.Length; i++)
        {
            float projection = Vector3.Dot(vertices[i], direction);
            if (projection > greatest)
            {
                greatest = projection;
                furthest = vertices[i];
            }
        }
        return furthest;
    }

    private static void ReduceLine(Span<Vector3> simplex, ref int count, out Vector3 direction)
    {
        Vector3 a = simplex[0];
        Vector3 edge = simplex[1] - a;
        float projection = Vector3.Dot(-a, edge);
        if (projection <= 0f)
        {
            count = 1;
            direction = -a;
            return;
        }

        float squaredLength = edge.sqrMagnitude;
        if (projection >= squaredLength)
        {
            simplex[0] = simplex[1];
            count = 1;
            direction = -simplex[0];
            return;
        }

        count = 2;
        direction = Vector3.Cross(Vector3.Cross(edge, -a), edge);
    }

    private static void ReduceTriangle(Span<Vector3> simplex, ref int count, out Vector3 direction)
    {
        Vector3 a = simplex[0];
        Vector3 ab = simplex[1] - a;
        Vector3 ac = simplex[2] - a;
        Vector3 normal = Vector3.Cross(ab, ac);
        if (normal.sqrMagnitude == 0f)
        {
            if (ac.sqrMagnitude > ab.sqrMagnitude)
            {
                simplex[1] = simplex[2];
            }
            ReduceLine(simplex, ref count, out direction);
            return;
        }

        if (Vector3.Dot(Vector3.Cross(normal, ac), -a) > 0f)
        {
            if (Vector3.Dot(ac, -a) > 0f)
            {
                simplex[1] = simplex[2];
            }
            ReduceLine(simplex, ref count, out direction);
        }
        else if (Vector3.Dot(Vector3.Cross(ab, normal), -a) > 0f)
        {
            ReduceLine(simplex, ref count, out direction);
        }
        else
        {
            direction = Vector3.Dot(normal, -a) >= 0f ? normal : -normal;
        }
    }

    private static bool ContainsOriginOrReduce(Span<Vector3> simplex, ref int count)
    {
        Vector3 a = simplex[0];
        Vector3 b = simplex[1];
        Vector3 c = simplex[2];
        Vector3 d = simplex[3];

        if (OriginOutsideFace(a, b, c, d))
        {
            count = 3;
        }
        else if (OriginOutsideFace(a, c, d, b))
        {
            simplex[1] = c;
            simplex[2] = d;
            count = 3;
        }
        else if (OriginOutsideFace(a, d, b, c))
        {
            simplex[1] = d;
            simplex[2] = b;
            count = 3;
        }
        return count == 4;
    }

    private static bool OriginOutsideFace(Vector3 a, Vector3 b, Vector3 c, Vector3 opposite)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(normal, opposite - a) > 0f)
        {
            normal = -normal;
        }
        return Vector3.Dot(normal, -a) > 0f;
    }
}
