using UnityEngine;

// 공격 범위 예고 표시. 바닥에 눕힌 Quad 하나를 켜고 끄기만 한다.
public class EnemyAttackIndicator : MonoBehaviour
{
    private static readonly int fillId = Shader.PropertyToID("_Fill");
    private static readonly int angleId = Shader.PropertyToID("_Angle");
    private static readonly int isRectId = Shader.PropertyToID("_IsRect");
    private static readonly int colorId = Shader.PropertyToID("_Color");

    [SerializeField] private MeshRenderer indicatorRenderer;
    [SerializeField] private float groundOffset = 0.05f;   // 바닥과 겹쳐 깜빡이는 것 방지
    [SerializeField] private float extraShowTime = 1f;     // 판정 이벤트 누락 대비 안전 숨김

    [Header("스킬 종류별 장판 색")]
    [SerializeField] private Color attackColor = new Color(1f, 0.2f, 0.2f);
    [SerializeField] private Color selfHealColor = new Color(0.2f, 1f, 0.3f);
    [SerializeField] private Color debuffColor = new Color(0.6f, 0.2f, 1f);

    private MaterialPropertyBlock propertyBlock;
    private float telegraphDuration;
    private float elapsedTime;
    private bool isShowing;

    private Vector3 fixedPosition;
    private Quaternion fixedRotation;

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
        Hide();
    }

    public void Show(AttackAreaData area, SkillEffectType skillEffect, Vector3 origin, Quaternion rotation, float duration)
    {
        if (area.shape == AttackAreaShape.None || indicatorRenderer == null)
            return;

        bool isRectangle = area.shape == AttackAreaShape.Rectangle;
        Vector3 attackForward = rotation * Vector3.forward;
        Vector3 flatOffset = new Vector3(area.offset.x, 0f, area.offset.z);   // 표시는 바닥에 붙임
        Vector3 areaCenter = origin + rotation * flatOffset;
        Transform indicatorTransform = indicatorRenderer.transform;

        if (isRectangle)
        {
            indicatorTransform.position = areaCenter + attackForward * (area.length * 0.5f) + Vector3.up * groundOffset;
            indicatorTransform.localScale = new Vector3(area.width, area.length, 1f);
        }
        else
        {
            indicatorTransform.position = areaCenter + Vector3.up * groundOffset;
            indicatorTransform.localScale = new Vector3(area.radius * 2f, area.radius * 2f, 1f);
        }

        // Quad를 바닥에 눕힘: 면은 위쪽, UV 위쪽(v)은 공격 방향
        indicatorTransform.rotation = rotation * Quaternion.Euler(90f, 0f, 0f);

        fixedPosition = indicatorTransform.position;
        fixedRotation = indicatorTransform.rotation;

        propertyBlock.SetFloat(angleId, area.shape == AttackAreaShape.Sector ? area.angle : 360f);
        propertyBlock.SetFloat(isRectId, isRectangle ? 1f : 0f);
        propertyBlock.SetFloat(fillId, 0f);
        propertyBlock.SetColor(colorId, GetEffectColor(skillEffect));
        indicatorRenderer.SetPropertyBlock(propertyBlock);

        telegraphDuration = Mathf.Max(duration, 0.01f);
        elapsedTime = 0f;
        isShowing = true;
        indicatorRenderer.enabled = true;
    }

    public void Hide()
    {
        isShowing = false;

        if (indicatorRenderer != null)
            indicatorRenderer.enabled = false;
    }

    // 스킬 종류에 맞는 장판 색
    private Color GetEffectColor(SkillEffectType skillEffect)
    {
        switch(skillEffect)
        {
            case SkillEffectType.SelfHeal:
                return selfHealColor;
            case SkillEffectType.Debuff:
                return debuffColor;
            default:
                return attackColor;
        }
    }

    private void LateUpdate()
    {
        if (!isShowing)
            return;

        // WorldTransformSync(Update)와 NavMeshAgent가 위치를 바꾼 뒤에 다시 덮어써야 하기 때문
        indicatorRenderer.transform.SetPositionAndRotation(fixedPosition, fixedRotation);

        elapsedTime += Time.deltaTime;

        propertyBlock.SetFloat(fillId, Mathf.Clamp01(elapsedTime / telegraphDuration));
        indicatorRenderer.SetPropertyBlock(propertyBlock);

        if (elapsedTime >= telegraphDuration + extraShowTime)
            Hide();
    }
}