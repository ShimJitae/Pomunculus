// 포션으로 생긴 장애물의 모양 후보(자식) 중 하나만 보이게 하고 방향을 돌려, 여러 개가 놓여도 덜 똑같아 보이게 한다
// 놓인 위치로 고르므로 모든 화면에서 같은 모양이 나온다. 충돌·길막은 부모의 상자가 맡아 고른 모양과 상관없다
using UnityEngine;

public class PotionVisualVariant : MonoBehaviour
{
    [Tooltip("모양 후보. 이 중 하나만 켜진다")]
    [SerializeField] private Transform[] variants;
    [Tooltip("고른 모양을 세로축으로 돌린다")]
    [SerializeField] private bool rotateVariant = true;

    // 생성 위치가 정해진 뒤 모양을 고른다
    private void Start()
    {
        if (variants == null || variants.Length == 0) return;

        int seed = PositionSeed(transform.position);
        int chosen = (seed & int.MaxValue) % variants.Length;
        for (int i = 0; i < variants.Length; i++)
        {
            if (variants[i] != null) variants[i].gameObject.SetActive(i == chosen);
        }

        if (rotateVariant && variants[chosen] != null)
            variants[chosen].localRotation = Quaternion.Euler(0f, ((seed >> 8) & int.MaxValue) % 360, 0f);
    }

    // 위치를 0.5m 단위로 반올림해 만든 값. 화면마다 착탄 지점이 조금 달라도 같은 값이 나오게 한다
    private static int PositionSeed(Vector3 position)
    {
        unchecked
        {
            int x = Mathf.RoundToInt(position.x * 2f);
            int z = Mathf.RoundToInt(position.z * 2f);
            int hash = (x * 73856093) ^ (z * 19349663);
            // 아래쪽 비트까지 고르게 섞는다 (그대로 쓰면 좌표의 홀짝만으로 모양이 정해진다)
            hash ^= hash >> 13;
            hash *= 0x5bd1e995;
            hash ^= hash >> 15;
            return hash;
        }
    }
}
