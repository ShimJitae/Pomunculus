using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 로컬 플레이어 주변 화면 사각형을 기준으로 장애물의 가림 여부를 2단계로 판정한다. 씬에 하나 배치한다.
/// 장애물 AABB로 후보를 고르고, 절두체 안에 후보의 콜라이더 형상이 들어오는지 확인한다.
/// </summary>
public sealed class OccluderDetector : MonoBehaviour
{
    private static OccluderTarget localTarget;

    [Tooltip("가린 장애물에 씌울 투명 머티리얼 (PP_Standard_Material을 복제해 Surface Type을 Transparent로 바꾼 것)")]
    [SerializeField] private Material fadeMaterial;
    [Tooltip("플레이어 주변 화면 사각형의 반 크기. 화면 높이 대비 비율 (0.12 = 12%)")]
    [SerializeField] private float halfSize = 0.12f;
    [SerializeField, HideInInspector] private OccluderMeshData[] bakedMeshes = System.Array.Empty<OccluderMeshData>();

    private readonly Plane[] planes = new Plane[6];
    private readonly Vector3[] corners = new Vector3[8];
    private readonly OccluderGeometry geometry = new();
    private Camera cam;
    private bool wasDetecting;

    /// <summary>로컬 플레이어가 자신을 검사 기준으로 지정한다</summary>
    public static void SetTarget(OccluderTarget target) => localTarget = target;

    /// <summary>지정했던 플레이어가 꺼질 때 기준을 비운다. 다른 대상이 지정돼 있으면 건드리지 않는다</summary>
    public static void ClearTarget(OccluderTarget target)
    {
        if (localTarget == target)
        {
            localTarget = null;
        }
    }

    private void Start()
    {
        cam = Camera.main;
        foreach (OccluderMeshData mesh in bakedMeshes)
        {
            geometry.AddMeshData(mesh);
        }
    }

#if UNITY_EDITOR
    internal void SetBakedMeshes(OccluderMeshData[] meshes) => bakedMeshes = meshes;
#endif

    private void Update()
    {
        if (cam == null || localTarget == null || !BuildFrustum(localTarget.CenterPosition))
        {
            // 검사할 시야 영역이 사라지면 반투명했던 장애물을 되돌린다.
            if (wasDetecting)
            {
                ClearAll();
            }
            return;
        }

        wasDetecting = true;

        IReadOnlyList<Occluder> occluders = Occluder.All;
        for (int i = 0; i < occluders.Count; i++)
        {
            Occluder occluder = occluders[i];
            bool hit = occluder.gameObject.activeInHierarchy
                    && occluder.TryGetBounds(out Bounds bounds)
                    && GeometryUtility.TestPlanesAABB(planes, bounds)
                    && occluder.IntersectsFrustum(geometry, planes, corners);
            occluder.SetOccluding(hit, fadeMaterial);
        }
    }

    private bool BuildFrustum(Vector3 playerCenter)
    {
        Vector3 viewport = cam.WorldToViewportPoint(playerCenter);
        float near = cam.nearClipPlane;
        float far = Mathf.Min(viewport.z, cam.farClipPlane);
        if (far <= near || halfSize <= 0f)
        {
            return false;
        }

        float halfWidth = halfSize / cam.aspect;
        SetCornerPair(0, viewport.x - halfWidth, viewport.y - halfSize, near, far);
        SetCornerPair(1, viewport.x + halfWidth, viewport.y - halfSize, near, far);
        SetCornerPair(2, viewport.x + halfWidth, viewport.y + halfSize, near, far);
        SetCornerPair(3, viewport.x - halfWidth, viewport.y + halfSize, near, far);
        Vector3 inside = (corners[0] + corners[6]) * 0.5f;

        planes[0] = MakePlane(0, 3, 4, inside);
        planes[1] = MakePlane(1, 5, 2, inside);
        planes[2] = MakePlane(0, 4, 1, inside);
        planes[3] = MakePlane(3, 2, 7, inside);
        planes[4] = new Plane(-cam.transform.forward, corners[4]);
        planes[5] = new Plane(cam.transform.forward, corners[0]);
        return true;
    }

    private void SetCornerPair(int index, float x, float y, float near, float far)
    {
        corners[index] = cam.ViewportToWorldPoint(new Vector3(x, y, near));
        corners[index + 4] = cam.ViewportToWorldPoint(new Vector3(x, y, far));
    }

    private Plane MakePlane(int a, int b, int c, Vector3 inside)
    {
        Plane plane = new Plane(corners[a], corners[b], corners[c]);
        if (!plane.GetSide(inside))
        {
            plane.Flip();
        }
        return plane;
    }

    private void ClearAll()
    {
        IReadOnlyList<Occluder> occluders = Occluder.All;
        for (int i = 0; i < occluders.Count; i++)
        {
            occluders[i].SetOccluding(false, fadeMaterial);
        }
        wasDetecting = false;
    }
}
