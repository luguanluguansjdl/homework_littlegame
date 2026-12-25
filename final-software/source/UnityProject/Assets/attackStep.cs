using UnityEngine;

// 单个判定区域：以多边形顶点数组定义任意形状，可表达矩形/圆形/L形/扇形等任意动作判定
[System.Serializable]
public class HitRegion
{
    public Vector2 offset = new Vector2(1f, 0f); // 区域中心相对角色的偏移（x 随面朝方向翻转）
    public Vector2[] points = new Vector2[]      // 多边形顶点（相对区域中心），默认 1×1 方框
    {
        new Vector2(-0.5f, -0.5f),
        new Vector2(0.5f, -0.5f),
        new Vector2(0.5f, 0.5f),
        new Vector2(-0.5f, 0.5f)
    };
    [Tooltip("该区域的独立伤害倍率")]
    public float damageMultiplier = 1f;
    [Tooltip("生效时间窗口起点（占招式时长比例。框架字段，当前全段生效）")]
    [Range(0f, 1f)] public float activeStart = 0f;
    [Tooltip("生效时间窗口终点（占招式时长比例。框架字段，当前全段生效）")]
    [Range(0f, 1f)] public float activeEnd = 1f;
}

// 连招接续：当前段如何连接同一技能内的下一段
[System.Serializable]
public class ComboLink
{
    [Tooltip("下一段在当前技能 steps 中的本地索引（从 0 开始）")]
    public int nextStepIndex;
    [Tooltip("勾选 = 当前段结束立刻接上这一段；不勾 = 决策窗口内按下 triggerKey 立刻接上")]
    public bool triggerImmediately = false;
    [Tooltip("决策窗口内的触发按键（triggerImmediately 勾选时不使用；None = 不启用该分支）")]
    public KeyCode triggerKey = KeyCode.None;
}

// 技能容器：一组用 ComboLink 连起来的 AttackStep。
// 单段技能（普攻/上劈等）steps 长度为 1；多段技能（贴身/拉开分支）steps 长度为 N。
[System.Serializable]
public class Skill
{
    public string skillName = "New Skill";
    public AttackStep[] steps = new AttackStep[] { new AttackStep() };
}

// 通用攻击槽位：招式的"输入身份"。所有武器都有这些槽，槽位留空 = 该武器没有这招
public enum AttackSlot
{
    Light,           // 点按攻击键：普攻
    Heavy,           // 长按攻击键蓄满松开：重击（槽空则降级为普攻）
    UpSlash,         // 按住上键 + 攻击键
    DownSlashAir,    // 空中按住下键 + 攻击键
    RunAttack,       // 奔跑中按攻击键
    AdvJump,         // 进阶蓄力满后按跳跃键
    AdvAttack,       // 进阶蓄力满后按攻击键
    AdvDashAttack    // 进阶蓄力满后按冲刺键
}

// 武器数据：基础伤害 + 通用槽位技能（留空=没有该招）+ 武器专属技能 + 大招
[System.Serializable]
public class Weapon
{
    public string weaponName = "Sword";
    public float baseDamage = 10f;   // 基础伤害数值（由武器决定，最终伤害 = baseDamage × damageMultiplier）

    [Header("通用槽位（留空 = 该武器没有这招）")]
    public Skill light;
    public Skill heavy;
    public Skill upSlash;
    public Skill downSlashAir;
    public Skill runAttack;
    [Header("进阶蓄力三招（所有武器均应配置）")]
    public Skill advJump;
    public Skill advAttack;
    public Skill advDashAttack;

    [Header("武器专属")]
    [Tooltip("武器专属技能，数量随武器不同")]
    public Skill[] weaponSkills;
    [Tooltip("武器大招")]
    public Skill ultimate;

    /// <summary>按槽位取技能；槽为空返回 null</summary>
    public Skill GetSlotSkill(AttackSlot slot)
    {
        switch (slot)
        {
            case AttackSlot.Light: return light;
            case AttackSlot.Heavy: return heavy;
            case AttackSlot.UpSlash: return upSlash;
            case AttackSlot.DownSlashAir: return downSlashAir;
            case AttackSlot.RunAttack: return runAttack;
            case AttackSlot.AdvJump: return advJump;
            case AttackSlot.AdvAttack: return advAttack;
            case AttackSlot.AdvDashAttack: return advDashAttack;
            default: return null;
        }
    }
}

// 攻击动作（一段）：可在 Inspector 面板中展开
[System.Serializable]
public class AttackStep
{
    [Header("基础配置")]
    public string animTrigger;                    // 动画触发器名（无动画阶段可留空）
    public HitRegion[] hitRegions = new HitRegion[] { new HitRegion() }; // 判定区域列表，默认一个方框方便调试
    public Vector2 moveDelta;                     // 攻击位移（x 随面朝方向翻转，y=0 时保留垂直速度）
    [Tooltip("招式总时长（秒）。无动画阶段作为连招窗口的计时依据；将来动画做好后让动画时长与该值接近即可")]
    public float moveDuration = 0.5f;
    [Tooltip("最终伤害 = 武器基础伤害 × 该倍率（× 普攻蓄力强化等临时加成）")]
    public float damageMultiplier = 1f;

    [Header("连招决策窗口（占 moveDuration 比例 0~1）")]
    [Tooltip("窗口开启时刻：开始检测下一段触发键与取消键，期间不能移动/发起新攻击")]
    [Range(0f, 1f)] public float cancelStart = 0.5f;
    [Tooltip("窗口关闭时刻：此后不再接受按键接续，招式打完自动结算")]
    [Range(0f, 1f)] public float cancelEnd = 1f;

    [Header("连招接续（仅在同一技能内部跳转）")]
    [Tooltip("下一段列表：立刻触发（招式结束自动接上）或窗口内按指定键触发；留空 = 该段为技能结尾")]
    public ComboLink[] nextMoves;
}
