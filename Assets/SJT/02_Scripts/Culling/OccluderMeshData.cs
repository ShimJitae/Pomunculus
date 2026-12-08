using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

[Serializable]
internal sealed class OccluderMeshData
{
    private const int c_trianglesPerLeaf = 8;

    [SerializeField] private Mesh source;
    [SerializeField] private Vector3[] vertices;
    [SerializeField] private Triangle[] triangles;
    [SerializeField] private Node[] nodes;

    internal Mesh Source => source;
    internal Vector3[] Vertices => vertices;

    private OccluderMeshData(Mesh mesh, Mesh.MeshData data)
    {
        source = mesh;
        using var vertexBuffer = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
        data.GetVertices(vertexBuffer);
        vertices = vertexBuffer.ToArray();

        var triangleList = new List<Triangle>();
        for (int subMesh = 0; subMesh < data.subMeshCount; subMesh++)
        {
            var descriptor = data.GetSubMesh(subMesh);
            if (descriptor.topology != MeshTopology.Triangles)
            {
                continue;
            }

            using var indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp);
            data.GetIndices(indices, subMesh);
            for (int i = 0; i < indices.Length; i += 3)
            {
                triangleList.Add(new Triangle(indices[i], indices[i + 1], indices[i + 2]));
            }
        }
        triangles = triangleList.ToArray();

        var tree = new List<Node>();
        if (triangles.Length > 0)
        {
            BuildNode(tree, 0, triangles.Length);
        }
        nodes = tree.ToArray();
    }

    internal static OccluderMeshData Create(Mesh mesh)
    {
#if UNITY_EDITOR
        using Mesh.MeshDataArray data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
#else
        if (!mesh.isReadable)
        {
            return null;
        }
        using Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh);
#endif
        return new OccluderMeshData(mesh, data[0]);
    }

    internal bool Intersects(Plane[] planes)
    {
        return nodes.Length > 0 && IntersectsNode(0, planes);
    }

    private int BuildNode(List<Node> tree, int start, int count)
    {
        Triangle first = triangles[start];
        Bounds bounds = new(vertices[first.A], Vector3.zero);
        for (int i = start; i < start + count; i++)
        {
            Triangle triangle = triangles[i];
            bounds.Encapsulate(vertices[triangle.A]);
            bounds.Encapsulate(vertices[triangle.B]);
            bounds.Encapsulate(vertices[triangle.C]);
        }

        int nodeIndex = tree.Count;
        tree.Add(default);
        if (count <= c_trianglesPerLeaf)
        {
            tree[nodeIndex] = new Node(bounds, start, count);
            return nodeIndex;
        }

        Vector3 size = bounds.size;
        int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
        Array.Sort(triangles, start, count, Comparer<Triangle>.Create(
            (a, b) => CentroidAlong(a, axis).CompareTo(CentroidAlong(b, axis))));
        int leftCount = count / 2;
        BuildNode(tree, start, leftCount);
        int rightIndex = BuildNode(tree, start + leftCount, count - leftCount);
        tree[nodeIndex] = new Node(bounds, rightIndex, 0);
        return nodeIndex;
    }

    private float CentroidAlong(Triangle triangle, int axis)
    {
        return vertices[triangle.A][axis] + vertices[triangle.B][axis] + vertices[triangle.C][axis];
    }

    private bool IntersectsNode(int nodeIndex, Plane[] planes)
    {
        Node node = nodes[nodeIndex];
        if (!GeometryUtility.TestPlanesAABB(planes, node.Bounds))
        {
            return false;
        }
        if (node.Count == 0)
        {
            return IntersectsNode(nodeIndex + 1, planes) || IntersectsNode(node.Start, planes);
        }

        for (int i = node.Start; i < node.Start + node.Count; i++)
        {
            Triangle triangle = triangles[i];
            if (OccluderGeometry.TriangleIntersectsFrustum(
                    vertices[triangle.A], vertices[triangle.B], vertices[triangle.C], planes))
            {
                return true;
            }
        }
        return false;
    }

    [Serializable]
    private struct Triangle
    {
        public int A;
        public int B;
        public int C;

        public Triangle(int a, int b, int c)
        {
            A = a;
            B = b;
            C = c;
        }
    }

    [Serializable]
    private struct Node
    {
        public Bounds Bounds;
        public int Start; // 말단의 첫 삼각형 또는 분기점의 오른쪽 자식 인덱스
        public int Count;

        public Node(Bounds bounds, int start, int count)
        {
            Bounds = bounds;
            Start = start;
            Count = count;
        }
    }
}
