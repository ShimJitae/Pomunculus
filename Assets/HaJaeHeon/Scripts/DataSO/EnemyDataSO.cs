using Unity.Behavior;
using UnityEngine;

public enum Monster_Kind
{
    Normal,
    Boss,
    Special,
}

public enum Monster_Zone
{
    설산 = 1,
    독늪 = 2,
    용암지대 = 3,
}

[CreateAssetMenu(fileName = "EnemyDataSO", menuName = "Scriptable Objects/EnemyDataSO")]
public class EnemyDataSO : EntityDataSO
{
    //[SerializeField] private int hp;

    [Header("시트 정보")]
    [SerializeField] private int monster_id;
    [SerializeField] private string monster_name;
    [SerializeField] private Monster_Kind kind;
    [SerializeField] private int atk;
    [SerializeField] private float speed;
    [SerializeField] private int zone_id;
    [SerializeField] private string zone_name;
    [SerializeField] private int drop_id;
    [SerializeField] private string drop_name;
    [SerializeField] private string behaviour;

    [Header("추가로 등록할 내용")]
    [SerializeField] private float detectRange;
    [SerializeField] private float attackRange;
    [SerializeField] private BehaviorGraph behaviourGraph;
    [SerializeField] private GameObject enemyPrefab;
    [SerializeField] private EnemyPatternDataSO normalAttackPattern;
    [SerializeField] private int dropItemCount;
    [SerializeField] private int dropItemAmount;

    [Header("소리 SO")]
    [SerializeField] private AudioSO groggySound;
    [SerializeField] private AudioSO dieSound;

    public AudioSO GroggySound => groggySound;
    public AudioSO DieSound => dieSound;

    // 드랍 아이템 / count > 떨어지는 갯수 / Amount > 중첩 수
    public int DropItemCount => dropItemCount;
    public int DropItemAmount => dropItemAmount;

    public int GetEnemyId()
    {
        return monster_id;
    }

    public int GetDropId()
    {
        return drop_id;
    }

    public string GetDropName()
    {
        return drop_name;
    }

    public GameObject GetEnemyPrefab()
    {
        return enemyPrefab;
    }

    public BehaviorGraph GetBehaviorGraph()
    {
        return behaviourGraph;
    }

    public float GetDetectRange()
    {
        return detectRange;
    }

    public float GetAttackRange()
    {
        return attackRange;
    }

    public int GetAtk()
    {
        return atk;
    }

    public EnemyPatternDataSO GetNormalAttackPattern()
    {
        return normalAttackPattern;
    }
}