#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// 런타임에서 읽을 수 없는 메시만 빌드 사본의 Detector에 넣는다.
[BuildCallbackVersion(1)]
internal sealed class OccluderMeshBake : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null && !BuildPipeline.isBuildingPlayer)
        {
            return;
        }

        GameObject[] roots = scene.GetRootGameObjects();
        var detectors = new List<OccluderDetector>();
        foreach (GameObject root in roots)
        {
            var rootDetectors = root.GetComponentsInChildren<OccluderDetector>(true);
            detectors.AddRange(rootDetectors);
        }
        if (detectors.Count == 0)
        {
            return;
        }

        var meshes = new Dictionary<Mesh, OccluderMeshData>();
        foreach (GameObject root in roots)
        {
            CollectUnreadableMeshes(root, meshes);
        }

        // 지역 채집물은 씬에 미리 배치되지 않고 월드 카탈로그에서 생성된다.
        NetworkPrefabCatalog catalog = Resources.Load<NetworkPrefabCatalog>(nameof(NetworkPrefabCatalog));
        if (catalog != null)
        {
            foreach (GameObject prefab in catalog.Entries)
            {
                if (prefab != null)
                {
                    CollectUnreadableMeshes(prefab, meshes);
                }
            }
        }

        var bakedMeshes = new OccluderMeshData[meshes.Count];
        meshes.Values.CopyTo(bakedMeshes, 0);
        foreach (OccluderDetector detector in detectors)
        {
            detector.SetBakedMeshes(bakedMeshes);
        }
    }

    private static void CollectUnreadableMeshes(GameObject root, Dictionary<Mesh, OccluderMeshData> meshes)
    {
        foreach (Occluder occluder in root.GetComponentsInChildren<Occluder>(true))
        {
            foreach (MeshCollider collider in occluder.GetComponentsInChildren<MeshCollider>(true))
            {
                Mesh mesh = collider.sharedMesh;
                if (mesh != null && !mesh.isReadable && !meshes.ContainsKey(mesh))
                {
                    meshes.Add(mesh, OccluderMeshData.Create(mesh));
                }
            }
        }
    }
}
#endif
