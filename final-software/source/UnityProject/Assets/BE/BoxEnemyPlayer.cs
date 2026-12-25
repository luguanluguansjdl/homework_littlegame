using UnityEngine;

/// <summary>
/// BoxEnemy 的玩家输入控制器：挂上就接管（autoAdvance = false），
/// 用 A/D 或 ←/→ 控制行走；禁用/移除本组件时会把 autoAdvance 还回去。
///
/// 分工：
///   · BoxEnemy 只负责"行走动画 + 算出这一步身体该前进多少（WalkStep）"；
///   · 本脚本关掉 autoAdvance，自己把 WalkStep 施加到根节点。
///
/// 说明：不再有控制权切换键；要停用玩家控制，直接禁用或移除本组件。
/// </summary>
[RequireComponent(typeof(BoxEnemy))]
public class BoxEnemyPlayer : MonoBehaviour
{
    [Tooltip("水平移动轴名，对应 A/D 与 ←/→")]
    public string horizontalAxis = "Horizontal";

    private BoxEnemy enemy;
    private bool savedAutoAdvance;

    void Awake()
    {
        enemy = GetComponent<BoxEnemy>();
    }

    void OnEnable()
    {
        if (enemy == null) enemy = GetComponent<BoxEnemy>();
        if (enemy == null) return;

        savedAutoAdvance = enemy.autoAdvance;
        enemy.autoAdvance = false;     // 改由本脚本移动主体
        enemy.SetWalking(false);
    }

    void OnDisable()
    {
        if (enemy == null) return;

        enemy.autoAdvance = savedAutoAdvance;
        enemy.SetWalking(false);
    }

    void Update()
    {
        if (enemy == null) return;

        float h = Input.GetAxisRaw(horizontalAxis);
        if (Mathf.Abs(h) > 0.01f)
        {
            enemy.SetWalkDirection(h);
            enemy.SetWalking(true);
        }
        else
        {
            enemy.SetWalking(false);
        }
    }

    void LateUpdate()
    {
        // 在 BoxEnemy.Update 算完 WalkStep 之后再移动主体，避免脚本执行顺序问题。
        // 注意：停止请求之后也要继续施加，直到 IsStepping 变 false，否则这一步会原地迈腿。
        if (enemy == null) return;
        if (enemy.WalkStep != Vector2.zero)
            enemy.transform.position += (Vector3)enemy.WalkStep;
    }
}
