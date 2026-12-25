using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 敌人 AI 决策层：
///   · 生命周期状态机：Spawn → Idle ↔ Chase → Attack → Recover → Dead；
///   · 在 Idle / Chase 中按 decisionInterval 定时评估；
///   · 选招：对每个可用动作做评分（权重 × 连续重复惩罚），再按评分做加权随机；
///   · 没有可攻击目标时，按 preferredRange 靠近或后撤；
///   · 地面上用 BoxEnemy.SetWalking / SetWalkDirection，浮空用 FloatingCrossEnemyMotor；
///   · 攻击脚本仍然是一整个原子动作：进入 Attack 后只等 IsRunning 变 false。
///
/// 所有可调参数都在 Inspector 的 strategy（EnemyStrategy）里。
/// 攻击适配器需要和攻击脚本挂在同一个物体上（子物体也可以，但组件本身必须和对应攻击脚本在同一物体）。
/// </summary>
[DisallowMultipleComponent]
public class EnemyBrain : MonoBehaviour
{
    public enum EnemyState { Spawn, Idle, Chase, Attack, Recover, Dead }
    public enum LocomotionMode { Auto, Ground, Air }

    [Header("目标与移动")]
    [Tooltip("目标玩家；留空时自动寻找场景里的 PlayerHealth")]
    public PlayerHealth target;
    [Tooltip("目标为空时自动寻找场景里的 PlayerHealth")]
    public bool autoFindTarget = true;
    [Tooltip("Auto = 按挂载的移动组件自动判断地面/浮空；也可手动指定")]
    public LocomotionMode locomotionMode = LocomotionMode.Auto;

    [Header("策略（可在 Inspector 调整）")]
    public EnemyStrategy strategy = new EnemyStrategy();

    [Header("调试")]
    [Tooltip("勾上后在 Console 打印状态切换和每次选招")]
    public bool debugLog = false;

    // ---------- 运行时 ----------
    private EnemyAttackAction[] actions;
    private BoxEnemy groundBody;
    private FloatingCrossEnemyMotor flyingMotor;
    private bool useGround;
    private bool useAir;

    private EnemyState state = EnemyState.Spawn;
    private bool stateInitialized;
    private EnemyAttackAction currentAction;
    private EnemyAttackRule currentRule;
    private float nextThinkTime;
    private float spawnDoneTime;
    private float recoverUntil;
    private float airSide = 1f;
    private string lastAttackId = "";
    private bool warnedNoTarget;

    public EnemyState CurrentState => state;
    public string CurrentActionId => currentAction != null ? currentAction.ActionId : "";
    public string LastAttackId => lastAttackId;
    public PlayerHealth Target => target;

    // ==================== 生命周期 ====================

    private void Reset()
    {
        strategy = new EnemyStrategy();
        CacheActions();
        RebuildDefaultRules();
    }

    private void Awake()
    {
        if (strategy == null) strategy = new EnemyStrategy();
        CacheActions();
        ResolveLocomotion();
        EnsureDefaultRules();
        ResetRuleCooldowns();

        // 这个组件是给 AI 敌人用的：如果同一物体上还挂着玩家输入控制器，会抢移动权
        if (groundBody != null)
        {
            BoxEnemyPlayer playerInput = GetComponent<BoxEnemyPlayer>();
            if (playerInput != null && playerInput.enabled)
            {
                playerInput.enabled = false;
                Debug.LogWarning("[EnemyBrain] 检测到 BoxEnemyPlayer，已禁用它，避免和 AI 抢移动控制。", this);
            }
        }
    }

    private void Start()
    {
        if (strategy == null) strategy = new EnemyStrategy();
        if (groundBody != null) groundBody.autoAdvance = true;

        ResolveTarget();
        if (target != null)
            airSide = transform.position.x >= target.transform.position.x ? 1f : -1f;

        StopLocomotion();
        spawnDoneTime = Time.time + Mathf.Max(0f, strategy.spawnDelay);
        nextThinkTime = spawnDoneTime;
        EnterState(EnemyState.Spawn);
    }

    private void Update()
    {
        if (state == EnemyState.Dead || strategy == null) return;

        if (target == null) ResolveTarget();
        if (target == null)
        {
            StopLocomotion();
            return;
        }

        if (target.IsDead)
        {
            EnterState(EnemyState.Dead);
            return;
        }

        switch (state)
        {
            case EnemyState.Spawn:
                if (Time.time >= spawnDoneTime)
                {
                    nextThinkTime = Time.time;
                    EnterState(EnemyState.Idle);
                }
                break;

            case EnemyState.Idle:
            case EnemyState.Chase:
                TickThinkAndMove();
                break;

            case EnemyState.Attack:
                if (currentAction == null || !currentAction.IsRunning)
                    FinishAttack();
                break;

            case EnemyState.Recover:
                if (Time.time >= recoverUntil)
                {
                    nextThinkTime = Time.time;
                    EnterState(EnemyState.Idle);
                }
                break;
        }
    }

    private void OnDisable()
    {
        StopLocomotion();
        currentAction = null;
        currentRule = null;
    }

    // ==================== 目标 / 动作发现 ====================

    private void ResolveTarget()
    {
        if (target != null || !autoFindTarget) return;

        target = FindObjectOfType<PlayerHealth>();
        if (target == null && !warnedNoTarget)
        {
            warnedNoTarget = true;
            Debug.LogWarning("[EnemyBrain] 找不到 PlayerHealth，敌人不会行动。", this);
        }
    }

    private void CacheActions()
    {
        EnemyAttackAction[] all = GetComponentsInChildren<EnemyAttackAction>(true);
        var active = new List<EnemyAttackAction>();
        for (int i = 0; i < all.Length; i++)
        {
            EnemyAttackAction action = all[i];
            if (action != null && action.enabled && action.gameObject.activeInHierarchy)
                active.Add(action);
        }

        // 同一个敌人身上可能有多个冲锋变种适配器，id 必须不同，否则它们会共用同一条策略规则
        for (int i = 0; i < active.Count; i++)
        {
            string id = active[i].ActionId;
            if (string.IsNullOrEmpty(id)) continue;
            for (int j = i + 1; j < active.Count; j++)
            {
                if (active[j].ActionId == id)
                {
                    Debug.LogWarning($"[EnemyBrain] 攻击动作 id 重复：{id}。多个变种请给适配器设置不同的 actionId。", this);
                }
            }
        }

        actions = active.ToArray();
    }

    private void ResolveLocomotion()
    {
        groundBody = GetComponent<BoxEnemy>();
        flyingMotor = GetComponent<FloatingCrossEnemyMotor>();

        useGround = locomotionMode == LocomotionMode.Ground
                    || (locomotionMode == LocomotionMode.Auto && groundBody != null);
        useAir = locomotionMode == LocomotionMode.Air
                 || (locomotionMode == LocomotionMode.Auto && !useGround && flyingMotor != null);

        if (useGround && groundBody == null)
        {
            Debug.LogError("[EnemyBrain] 选择了地面移动，但物体上没有 BoxEnemy。", this);
            useGround = false;
        }
        if (useAir && flyingMotor == null)
        {
            Debug.LogError("[EnemyBrain] 选择了浮空移动，但物体上没有 FloatingCrossEnemyMotor。", this);
            useAir = false;
        }
        if (!useGround && !useAir)
        {
            Debug.LogWarning("[EnemyBrain] 没有找到可用的移动组件（BoxEnemy 或 FloatingCrossEnemyMotor）。", this);
        }
    }

    private void EnsureDefaultRules()
    {
        if (strategy == null) strategy = new EnemyStrategy();
        if (strategy.attacks == null) strategy.attacks = new EnemyAttackRule[0];

        var list = new List<EnemyAttackRule>();
        for (int i = 0; i < strategy.attacks.Length; i++)
        {
            if (strategy.attacks[i] != null) list.Add(strategy.attacks[i]);
        }

        bool changed = list.Count != strategy.attacks.Length;
        if (actions != null)
        {
            for (int i = 0; i < actions.Length; i++)
            {
                EnemyAttackAction action = actions[i];
                if (action == null) continue;
                string id = action.ActionId;
                if (string.IsNullOrEmpty(id)) continue;
                if (FindRuleIn(list, id) != null) continue;

                list.Add(action.CreateDefaultRule());
                changed = true;
            }
        }
        if (changed) strategy.attacks = list.ToArray();
    }

    private void ResetRuleCooldowns()
    {
        if (strategy == null || strategy.attacks == null) return;
        for (int i = 0; i < strategy.attacks.Length; i++)
        {
            if (strategy.attacks[i] != null) strategy.attacks[i].nextReadyTime = 0f;
        }
    }

    /// <summary>
    /// Inspector 组件右键菜单：按当前挂载的攻击适配器重建规则列表。
    /// 已存在的同名规则会保留你调好的权重/距离/冷却，只补新增动作、去掉已不存在的动作。
    /// </summary>
    [ContextMenu("按当前动作重建默认攻击规则")]
    public void RebuildDefaultRules()
    {
        CacheActions();
        if (strategy == null) strategy = new EnemyStrategy();

        EnemyAttackRule[] old = strategy.attacks ?? new EnemyAttackRule[0];
        var list = new List<EnemyAttackRule>();

        if (actions != null)
        {
            for (int i = 0; i < actions.Length; i++)
            {
                EnemyAttackAction action = actions[i];
                if (action == null) continue;
                string id = action.ActionId;
                if (string.IsNullOrEmpty(id)) continue;

                EnemyAttackRule rule = FindRuleIn(old, id);
                if (rule == null) rule = action.CreateDefaultRule();
                list.Add(rule);
            }
        }

        strategy.attacks = list.ToArray();
        if (Application.isPlaying) ResetRuleCooldowns();
    }

    private static EnemyAttackRule FindRuleIn(IList<EnemyAttackRule> rules, string id)
    {
        if (rules == null || string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < rules.Count; i++)
        {
            EnemyAttackRule rule = rules[i];
            if (rule != null && rule.id == id) return rule;
        }
        return null;
    }

    // ==================== 决策与选招 ====================

    private void TickThinkAndMove()
    {
        if (Time.time >= nextThinkTime)
        {
            nextThinkTime = Time.time + Mathf.Max(0.01f, strategy.decisionInterval);
            if (TryStartAttack()) return;
        }

        bool moving = UpdateLocomotion();
        if (state == EnemyState.Idle && moving)
            EnterState(EnemyState.Chase);
        else if (state == EnemyState.Chase && !moving)
            EnterState(EnemyState.Idle);
    }

    private bool TryStartAttack()
    {
        if (target == null || actions == null || actions.Length == 0) return false;

        Vector2 targetPos = target.transform.position;
        float distance = Vector2.Distance(transform.position, targetPos);

        float totalScore = 0f;
        for (int i = 0; i < actions.Length; i++)
        {
            EnemyAttackAction action = actions[i];
            if (action == null) continue;
            EnemyAttackRule rule = strategy.FindRule(action.ActionId);
            totalScore += ScoreAction(action, rule, distance);
        }
        if (totalScore <= 0.0001f) return false;

        float roll = Random.value * totalScore;
        for (int i = 0; i < actions.Length; i++)
        {
            EnemyAttackAction action = actions[i];
            if (action == null) continue;
            EnemyAttackRule rule = strategy.FindRule(action.ActionId);
            float score = ScoreAction(action, rule, distance);
            if (score <= 0f) continue;

            if (roll <= score)
                return StartAttack(action, rule, distance);
            roll -= score;
        }

        return false;
    }

    /// <summary>
    /// 单招评分：不满足条件返回 0；否则以 weight 为基础，
    /// 对“上一招刚用过”的动作再乘 repeatWeightMultiplier。
    /// 之后按这些评分做加权随机，所以分越高越容易被抽中，但并非必定。
    /// </summary>
    private float ScoreAction(EnemyAttackAction action, EnemyAttackRule rule, float distance)
    {
        if (action == null || rule == null || !rule.enabled) return 0f;
        if (!action.enabled || !action.gameObject.activeInHierarchy) return 0f;
        if (action.IsRunning) return 0f;
        if (Time.time < rule.nextReadyTime) return 0f;
        if (distance < rule.minRange || distance > rule.maxRange) return 0f;

        float score = Mathf.Max(0f, rule.weight);
        if (!string.IsNullOrEmpty(lastAttackId) && action.ActionId == lastAttackId)
            score *= Mathf.Clamp01(strategy.repeatWeightMultiplier);
        return score;
    }

    private bool StartAttack(EnemyAttackAction action, EnemyAttackRule rule, float distance)
    {
        currentAction = action;
        currentRule = rule;

        StopLocomotion();
        action.Execute(target.transform.position, target.transform);

        if (!action.IsRunning)
        {
            if (debugLog)
                Debug.LogWarning($"[EnemyBrain] {name}: 动作 {action.ActionId} 启动失败（可能被预览或忙碌状态挡住）。", this);
            currentAction = null;
            currentRule = null;
            nextThinkTime = Time.time + Mathf.Max(0.05f, strategy.decisionInterval);
            return false;
        }

        if (debugLog)
            Debug.Log($"[EnemyBrain] {name}: 选择 {action.ActionId}（距离 {distance:0.00}，权重 {rule.weight:0.00}）", this);

        EnterState(EnemyState.Attack);
        return true;
    }

    private void FinishAttack()
    {
        if (currentAction != null) lastAttackId = currentAction.ActionId;
        if (currentRule != null)
            currentRule.nextReadyTime = Time.time + Mathf.Max(0f, currentRule.cooldown);

        string finishedId = currentAction != null ? currentAction.ActionId : "";
        float recover = currentRule != null ? Mathf.Max(0f, currentRule.recoverTime) : 0f;
        currentAction = null;
        currentRule = null;

        if (debugLog)
            Debug.Log($"[EnemyBrain] {name}: 攻击 {finishedId} 结束，冷却开始，进入 Recover {recover:0.00}s", this);

        if (recover <= 0.0001f)
        {
            nextThinkTime = Time.time;
            EnterState(EnemyState.Idle);
        }
        else
        {
            recoverUntil = Time.time + recover;
            EnterState(EnemyState.Recover);
        }
    }

    // ==================== 移动 ====================

    private bool UpdateLocomotion()
    {
        if (target == null) return false;
        if (useGround) return UpdateGroundLocomotion();
        if (useAir) return UpdateAirLocomotion();
        return false;
    }

    private bool UpdateGroundLocomotion()
    {
        Vector2 pos = transform.position;
        Vector2 playerPos = target.transform.position;
        float dx = playerPos.x - pos.x;
        float distance = Vector2.Distance(pos, playerPos);
        float dead = Mathf.Max(0f, strategy.moveDeadzone);
        float near = strategy.preferredRange - dead;
        float far = strategy.preferredRange + dead;

        if (distance > near && distance < far)
        {
            groundBody.SetWalking(false);
            return false;
        }
        if (Mathf.Abs(dx) < 0.05f)
        {
            groundBody.SetWalking(false);
            return false;
        }

        bool approach = distance > far;
        float dir = approach ? Mathf.Sign(dx) : -Mathf.Sign(dx);
        groundBody.SetWalkDirection(dir);
        groundBody.SetWalking(true);
        return true;
    }

    private bool UpdateAirLocomotion()
    {
        Vector2 pos = transform.position;
        Vector2 playerPos = target.transform.position;

        float dx = pos.x - playerPos.x;
        if (Mathf.Abs(dx) > 0.25f) airSide = Mathf.Sign(dx);

        Vector2 desired = new Vector2(
            playerPos.x + airSide * strategy.preferredRange,
            playerPos.y + strategy.airHeightOffset);
        float tolerance = Mathf.Max(0.05f, strategy.moveDeadzone);

        if (Vector2.Distance(pos, desired) <= tolerance)
        {
            flyingMotor.Stop();
            return false;
        }

        flyingMotor.MoveTo(desired);
        return true;
    }

    private void StopLocomotion()
    {
        if (groundBody != null) groundBody.SetWalking(false);
        if (flyingMotor != null) flyingMotor.StopImmediate();
    }

    // ==================== 状态切换 ====================

    private void EnterState(EnemyState newState)
    {
        if (stateInitialized && state == newState) return;

        EnemyState old = state;
        bool first = !stateInitialized;
        state = newState;
        stateInitialized = true;

        if (newState == EnemyState.Attack
            || newState == EnemyState.Recover
            || newState == EnemyState.Dead)
        {
            StopLocomotion();
        }

        if (debugLog)
        {
            if (first) Debug.Log($"[EnemyBrain] {name}: 初始状态 → {newState}。", this);
            else Debug.Log($"[EnemyBrain] {name}: {old} → {newState}", this);
        }
    }
}
