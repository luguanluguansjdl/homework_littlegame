using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BoxEnemy 的完整攻击连招（一个组件、一个脚本）：
///
///   第一步：预摇 → 前脚斜上方突刺 → 顿住
///       · 身体绕后脚着地点向后仰，前脚向左上斜刺，前手往回收蓄力，后手向后下方压配重；
///       · 后脚完全钉死在地面（可选）。
///
///   最后一拍：① 前脚下挥触地 → ② 后脚蹬地 + 前手砸地（同一拍）→ 保持 → 收招
///       · 前脚从前一步的“抬起刺出”姿势劈到地面并踩稳；这一拍里前手保持蓄力方向；
///       · 前脚落地并短暂停顿后，后脚发力把身体向前送，同时前手绕肩砸向地面；
///       · 前手和机械臂是刚性组合（像锄头/锤子）：挥动中臂长、前手相对机械臂的夹角固定，
///         只绕肩锚点转动；砸地后根节点不再移动，前手尖角钉在地面。
///
/// 两个阶段共用同一套参数：第一步结束的姿势直接作为最后一拍的起始姿势，
/// 不再需要第二个脚本 / step1Source 来串联。
///
/// 关于“根节点”：本脚本在攻击期间接管根节点（关掉 BoxEnemy 的重力/地面钳制），
/// 前冲是真的位移（碰撞体/玩法位置一起走），结束时把重力/地面钳制还回去。
///
/// 刺击特效：第一步的突刺会顺带在前脚尖端拖出一条加色光刃（细亮芯 + 宽光晕），
/// 只做画面、不参与命中判定；参数在 Inspector 的“第一步 · 突刺特效”里，可在 Play 中调
///（播放速度会一起缩放淡出时间）。
///
/// 最后一拍的前手劈砍：
///   · 扇形特效：以肩锚点为圆心，外弧精确贴住前手尖端轨迹，厚度只向肩方向延伸；
///     材质用 RibbonMesh.CreateMaterial + Ribbon/Additive（ArcDefault 的噪声破碎/斑驳），
///     厚度沿挥动角度的变化由 slashFanWidthCurve 控制，和挥动同步写出来，挥完后淡出；
///   · 命中判定：前手绕肩扫过的扇形区域。扇形从肩锚点一直延伸到整只手的最大半径，
///     因此贴得很近的玩家也会被扫到，不会出现“手离得远才打中、贴脸反而没事”的情况；
///   · 判定只在“后脚蹬地 + 前手砸地”这一拍生效，同一玩家每次攻击最多受伤一次。
///
/// 用法：把本组件挂到场景里的 Enemy 上（同一个物体上已有 BoxEnemy）→ Play →
/// 按 testKey（默认数字键 2），或者勾 previewScrub 拖 previewProgress 逐帧看最后一拍的姿势。
/// </summary>
[RequireComponent(typeof(BoxEnemy))]
[DefaultExecutionOrder(50)]
public class BoxEnemyAttackFinisher : MonoBehaviour
{
    [Header("播放")]
    [Tooltip("调试按键；None = 不绑定，完全由外部调用 Play()")]
    public KeyCode testKey = KeyCode.Alpha2;

    [Tooltip("播放速度（<1 慢放，方便看细节）")]
    [Range(0.1f, 1f)] public float playbackSpeed = 1f;

    [Tooltip("播放时在 Console 打一条时间轴")]
    public bool logTimeline = true;

    [Header("第一步：身体后仰")]
    [Tooltip("身体后仰角。负值 = 朝左攻击时向后仰")]
    public float bodyLeanAngle = -35f;
    [Tooltip("预摇阶段先完成多少百分比的后仰")]
    [Range(0f, 1f)] public float bodyLeanAnticipation = 0.35f;

    [Header("第一步：姿势控制点（偏移；配合臂长决定最终位置）")]
    [Tooltip("前脚蓄力的控制点偏移（相对展开基础位置；X+右，Y+上）")]
    public Vector2 frontFootAnticipation = new Vector2(0.2f, 0.1f);
    [Tooltip("前脚突刺的控制点偏移")]
    public Vector2 frontFootThrust = new Vector2(-1.55f, -0.25f);
    [Tooltip("前手后缩的控制点偏移")]
    public Vector2 frontHandCharge = new Vector2(0.4f, 0.4f);
    [Tooltip("后手后仰的控制点偏移")]
    public Vector2 backHandLean = new Vector2(0.7f, -0.1f);

    [Header("第一步：机械臂绝对长度（-1 自动 / 0 收起 / >0 固定）")]
    public float frontHandArm = -1f;
    public float backHandArm = -1f;
    public float frontFootArm = -1f;
    [Tooltip("后脚臂长：钉住时通过平移身体来保持这个长度")]
    public float backFootArm = -1f;

    [Header("第一步：四个角的相对旋转（度，各自独立）")]
    public float frontHandRotation = -110f;
    public float backHandRotation = -10f;
    public float frontFootRotation = 60f;
    [Tooltip("后脚旋转（钉住时围绕接触点旋转，接触点仍固定）")]
    public float backFootRotation = 0f;

    [Header("第一步：后脚")]
    [Tooltip("勾上 = 后脚位置和朝向完全钉死；取消后后脚会跟着身体动，只适合调参")]
    public bool pinBackFoot = true;

    [Header("第一步：节奏（秒）")]
    [Min(0f)] public float anticipationTime = 1f;
    [Min(0f)] public float strikeTime = 0.3f;
    [Min(0f)] public float holdTime = 0.3f;

    [Header("第一步 · 突刺特效（只影响画面，不参与判定）")]
    [Tooltip("开启：突刺时让前脚尖端拖出一条冷白加色光刃（细亮芯 + 宽光晕）。关闭 = 无特效")]
    public bool thrustTrail = true;
    [Tooltip("细亮芯靠近尖端的颜色（头部）")]
    public Color thrustHeadColor = new Color(1f, 0.97f, 0.90f, 1f);
    [Tooltip("细亮芯尾端的颜色")]
    public Color thrustTailColor = new Color(0.42f, 0.70f, 1f, 1f);
    [Tooltip("外圈光晕的颜色")]
    public Color thrustHaloColor = new Color(0.35f, 0.63f, 1f, 1f);
    [Tooltip("细亮芯最大宽度（世界单位）")]
    [Min(0.005f)] public float thrustCoreWidth = 0.16f;
    [Tooltip("外圈光晕最大宽度（世界单位）")]
    [Min(0.005f)] public float thrustHaloWidth = 0.62f;
    [Tooltip("细亮芯亮度。>1 只有在相机开了 Bloom 时才多一层扩散；没开 Bloom 时超过 1 的部分会被裁成白色")]
    [Range(0.2f, 4f)] public float thrustCoreGlow = 1.8f;
    [Tooltip("外圈光晕亮度（加色叠加，不遮挡背景；不开 Bloom 也能看到柔光）")]
    [Range(0.05f, 2f)] public float thrustHaloGlow = 0.6f;
    [Tooltip("突刺结束后轨迹停留并淡出的时间（秒，攻击时间；会和 playbackSpeed 一起缩放）")]
    [Min(0f)] public float thrustFadeTime = 0.22f;
    [Tooltip("相邻采样点的最小距离（世界单位）；太小顶点过密，太大轨迹会像折线")]
    [Min(0.005f)] public float thrustSampleStep = 0.02f;
    [Tooltip("特效排序 = BoxEnemy.sortingOrder + 这个偏移；越大越靠前")]
    public int thrustSortingOffset = 8;

    [Header("最后一拍节奏（秒）")]
    [Tooltip("① 前脚下挥：从抬起姿势劈到触地")]
    [Min(0f)] public float chopTime = 1f;
    [Tooltip("前脚触地后、后脚发力前的短暂停顿")]
    [Min(0f)] public float landPause = 0.15f;
    [Tooltip("② 后脚蹬地前冲 + 前手下挥砸地（同一拍，同时开始、同时结束）")]
    [Min(0f)] public float slamTime = 0.8f;
    [Tooltip("砸完保持")]
    [Min(0f)] public float finishHold = 0.5f;
    [Tooltip("收招回待机用多久；autoRecover 关掉时不用")]
    [Min(0f)] public float recoverTime = 0.6f;
    [Tooltip("播完自动回待机；关掉 = 停在砸地姿势（根节点留在前进后的位置）")]
    public bool autoRecover = true;
    [Tooltip("触地/砸地瞬间身体往下沉多少（0 = 不沉）")]
    [Min(0f)] public float impactDip = 0.02f;

    [Header("最后一拍 · ① 前脚下挥触地")]
    [Tooltip("前脚着地点在根节点前方多远（前脚落地后一直踩着）")]
    public float footForward = 1.9f;
    [Tooltip("着地点相对地面的额外高度：0 = 长边正好贴地")]
    public float footLift = 0f;
    [Tooltip("长边着地的基础上再转几度（正 = 逆时针）")]
    public float footTilt = 0f;

    [Tooltip("前脚触地时身体前倾角")]
    public float landLean = 20f;
    [Tooltip("前脚触地时身体重心位置（相对根节点；x 负 = 朝攻击方向）")]
    public Vector2 landBody = new Vector2(-0.15f, -0.10f);

    [Tooltip("下劈期间前手蓄力的方向（只取方向；臂长按砸地几何自动算出，整次挥动保持这个长度）")]
    public Vector2 windupFrontHand = new Vector2(0.4f, 0.4f);

    [Tooltip("前脚触地时后手甩到哪里（偏移）")]
    public Vector2 landBackHand = new Vector2(0.7f, -0.1f);
    [Tooltip("前脚触地时后手的相对旋转")]
    public float landBackHandRot = -10f;

    [Tooltip("前脚触地时后脚绕接触点转几度（抬脚跟；0 = 不动）")]
    public float landBackFootPhi = 4f;

    [Header("最后一拍 · ② 后脚蹬地 + 前手砸地（同一拍）")]
    [Tooltip("根节点（玩法位置）实际前进多少；碰撞体会一起走")]
    public float rootAdvance = 0.7f;
    [Tooltip("这一拍里身体的小跳高度（0 = 不跳，纯前冲）")]
    public float hopHeight = 0.28f;

    [Tooltip("砸地时身体前倾角")]
    public float slamLean = 46f;
    [Tooltip("砸地时身体重心位置（相对根节点）")]
    public Vector2 slamBody = new Vector2(-0.75f, 0f);

    [Tooltip("砸地点在（前进后的）根节点前方多远")]
    public float slamForward = 2.5f;
    [Tooltip("砸入深度（正数 = 扎进地面一点点）")]
    public float slamDepth = 0f;
    [Tooltip("勾上 = 尖角沿手臂方向（像长矛）；取消 = 用 slamTipDir 指定锄头/锤头的刃口方向")]
    public bool alignSlamWithArm = true;
    [Tooltip("alignSlamWithArm 取消时生效：砸地时尖角的世界朝向（度；255 = 朝下略偏前）")]
    public float slamTipDir = 240f;
    [Tooltip("自动对准时额外的腕部偏转（度）")]
    public float slamWrist = 0f;

    [Tooltip("砸地时后手甩到哪里（偏移）。往身后/外侧甩，不要扫进身体")]
    public Vector2 slamBackHand = new Vector2(-0.3f, 0.4f);
    public float slamBackHandRot = 30f;

    [Tooltip("勾上 = 蹬地后后脚离地、被身体甩到身后")]
    public bool releaseBackFoot = true;
    [Tooltip("后脚离地后相对展开位置的偏移")]
    public Vector2 releaseBackFootOffset = new Vector2(0.22f, 0.02f);
    [Tooltip("后脚离地后的相对旋转追加量（0 = 跟着身体转，脚本会自动补偿身体前倾）")]
    public float releaseBackFootRot = 0f;
    [Tooltip("不松后脚时，砸地时后脚绕接触点转几度（抬脚跟）")]
    public float slamBackFootPhi = 10f;

    [Header("最后一拍 · 前手劈砍命中")]
    [Tooltip("前手劈砍命中玩家时造成的伤害；0 = 不造成伤害")]
    [Min(0f)] public float slashDamage = 10f;
    [Tooltip("命中扇形向内延伸到的半径（世界单位）；0 = 一直延伸到肩锚点，避免贴脸反而打不到")]
    [Min(0f)] public float slashInnerRadius = 0f;
    [Tooltip("命中扇形在整只手最大半径之外额外增加的余量（世界单位）")]
    [Min(0f)] public float slashReachBonus = 0.10f;

    [Header("最后一拍 · 前手劈砍扇形特效")]
    [Tooltip("开启：前手砸地挥动期间画出一片带噪声破碎/斑驳的扇形刀光。关闭 = 无特效")]
    public bool slashFan = true;
    [Tooltip("扇形尾端颜色（挥动起点一侧）")]
    public Color slashTailColor = new Color(0.42f, 0.70f, 1f, 1f);
    [Tooltip("扇形前沿颜色（挥动终点一侧）")]
    public Color slashHeadColor = new Color(1f, 0.97f, 0.90f, 1f);
    [Tooltip("扇形从尖端轨迹向内延伸的厚度（世界单位）；外边界始终贴住前手尖端轨迹")]
    [Min(0.01f)] public float slashFanWidth = 0.9f;
    [Tooltip("弧带厚度沿挥动角度的变化：横轴 0=弧起点，1=弧终点，纵轴是 slashFanWidth 的倍率。" +
             "默认两端收尖；把起点/终点抬到非 0 即可取消那一端的收窄，设成 1 就是等宽")]
    public AnimationCurve slashFanWidthCurve = DefaultSlashFanWidthCurve();
    [Tooltip("弧线分段数，越大越圆滑")]
    [Min(2)] public int slashFanSegments = 24;
    [Tooltip("扇形材质外观（加色 / 横向渐变 / 噪声破碎 / 斑驳），和玩家 RibbonSlash 共用同一套 RibbonLook")]
    public RibbonLook slashFanLook = RibbonLook.ArcDefault();
    [Tooltip("挥完后扇形淡出时间（秒，攻击时间；会和 playbackSpeed 一起缩放）")]
    [Min(0f)] public float slashFadeTime = 0.25f;
    [Tooltip("特效排序 = BoxEnemy.sortingOrder + 这个偏移；越大越靠前")]
    public int slashSortingOffset = 8;

    [Header("最后一拍 · 前手尖端细轨迹（可选）")]
    [Tooltip("开启：前手尖端再拖出一条加色细轨迹（细亮芯 + 宽光晕），可以和上面的扇形同时显示")]
    public bool slashTrail = true;
    [Tooltip("细轨迹外圈光晕的颜色；细亮芯复用上面的 Tail/Head 颜色")]
    public Color slashHaloColor = new Color(0.35f, 0.63f, 1f, 1f);
    [Tooltip("细轨迹细亮芯最大宽度（世界单位）")]
    [Min(0.005f)] public float slashTrailCoreWidth = 0.28f;
    [Tooltip("细轨迹外圈光晕最大宽度（世界单位）")]
    [Min(0.005f)] public float slashTrailHaloWidth = 0.95f;
    [Tooltip("细轨迹细亮芯亮度。>1 只有在相机开了 Bloom 时才多一层扩散")]
    [Range(0.2f, 4f)] public float slashTrailCoreGlow = 1.8f;
    [Tooltip("细轨迹外圈光晕亮度（加色叠加，不遮挡背景）")]
    [Range(0.05f, 2f)] public float slashTrailHaloGlow = 0.6f;
    [Tooltip("细轨迹相邻采样点的最小距离（世界单位）")]
    [Min(0.005f)] public float slashTrailSampleStep = 0.02f;

    [Header("收招")]
    [Tooltip("收招时先把身体抬多少，让手和脚能收回来不蹭地")]
    [Min(0f)] public float recoverLift = 0.09f;

    [Header("方向")]
    [Tooltip("true = 朝左攻击（默认）；false = 朝右，左右手脚与偏移自动镜像")]
    public bool attackLeft = true;

    [Header("调参预览")]
    [Tooltip("Play 中勾上：把最后一拍停在下面进度处，拖进度条逐帧看姿势")]
    public bool previewScrub = false;
    [Tooltip("预览进度：0 = 第一步结束的姿势，1 = 保持结束时")]
    [Range(0f, 1f)] public float previewProgress = 1f;
    [Tooltip("在 Scene 视图画落点/砸地点/后脚接触点/根节点轨迹/前手轨迹")]
    public bool drawGizmos = true;

    // ==================== 内部数据 ====================

    private enum ActKind { Offset, Contact, Tip }

    private struct Act
    {
        public ActKind kind;
        public Vector2 offset;       // Offset：相对展开基础位置的偏移（rig 空间，已镜像）
        public float extra;          // Offset：相对生成朝向的旋转（度，已镜像）
        public Vector2 target;       // Contact/Tip：要钉到的世界目标点
        public float worldAngle;     // Contact/Tip：角块精灵的世界朝向
        public Vector2 localPoint;   // Contact：角块局部里落到目标上的点
    }

    private struct Pose
    {
        public float lean;
        public Vector2 body;         // 身体重心，相对根节点（世界方向）
        public Act[] acts;           // 4 个角块
    }

    private struct Pose4
    {
        public Vector2 frontFoot;
        public Vector2 frontHand;
        public Vector2 backHand;
        public Vector2 backFoot;

        public Pose4(Vector2 frontFoot, Vector2 frontHand, Vector2 backHand, Vector2 backFoot)
        {
            this.frontFoot = frontFoot;
            this.frontHand = frontHand;
            this.backHand = backHand;
            this.backFoot = backFoot;
        }

        public static readonly Pose4 Zero =
            new Pose4(Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);

        public static Pose4 Lerp(Pose4 a, Pose4 b, float t)
        {
            return new Pose4(
                Vector2.LerpUnclamped(a.frontFoot, b.frontFoot, t),
                Vector2.LerpUnclamped(a.frontHand, b.frontHand, t),
                Vector2.LerpUnclamped(a.backHand, b.backHand, t),
                Vector2.LerpUnclamped(a.backFoot, b.backFoot, t));
        }
    }

    private class Limb
    {
        public Vector2 anchor;        // 机械臂在身体上的锚点（rig 空间）
        public float baseAngle;       // 生成时的朝向（度）
        public Vector2[] tri;         // 3 个顶点，相对角块原点（重心）
        public int sharp;             // 最尖的角（33.7°）
        public int right;             // 直角
        public int mid;               // 56.3° 那个角
        public Vector2 sharpLocal;
        public Vector2 soleMidLocal;  // 长直角边（0.6）中点
        public Vector2 soleVecLocal;  // 长直角边方向（尖角 → 直角）
        public Vector2 soleApexLocal; // 56.3° 角相对长边中点
        public Vector2 lowLocal;      // 生成姿势下最低的顶点（后脚钉地用）
    }

    private BoxEnemy box;
    private readonly Limb[] limbs = new Limb[4];
    private static readonly Vector2[] signs =
    {
        new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f)
    };
    private Coroutine routine;
    private Coroutine previewRoutine;
    private bool busy;
    private bool prepared;
    private BoxEnemyThrustFx thrustFx;
    private BoxEnemySlashFanFx slashFanFx;
    private bool slashFanEnded;
    private BoxEnemyThrustFx slashTrailFx;
    private bool slashTrailActive;
    private bool slashTrailEndRequested;
    private PolygonCollider2D slashHitTool;
    private Vector2[] slashHitPointBuffer;
    private readonly List<Vector2> slashHitPoints = new List<Vector2>(24);
    private readonly List<Collider2D> slashHitResults = new List<Collider2D>(8);
    private readonly HashSet<PlayerHealth> slashDamagedPlayers = new HashSet<PlayerHealth>();
    private ContactFilter2D slashHitFilter;
    private float slashCheckedAngle;

    private bool savedUseGravity;
    private bool savedStandOnGround;
    private bool flagsSaved;

    private Vector2 rootStart;
    private float groundY;
    private float neutralLowestLocal;     // 中立展开姿势下最低点（rig/根节点局部 y）
    private Vector2 backFootContact;

    private Pose entryPose;
    private Pose landPose;
    private Pose slamPose;

    // 第一步的状态（原 BoxEnemyAttack）：后脚钉地时的旋转轴 / 基准位置
    private Pose4 currentPose = Pose4.Zero;
    private float currentLean;
    private float currentWeight;
    private Vector2 leanPivot;
    private Vector2 backFootBaseLocal;
    private bool pinThisAttack;
    private bool backFootPrepared;

    // 前手 + 机械臂 = 刚性工具：挥动时绕肩锚点转动，臂长与相对夹角固定
    private float swingAngleW;
    private float swingAngleS;
    private float swingLen;
    private float swingToolDelta;
    private float slashTipRadius;
    private float slashTipAngleOffset;

    // 前手挥动的世界角度范围（连续值，不做 360° 归一化）。
    // 注意：swingAngleS 来自 Atan2，范围是 -180..180；如果直接拿它加 lean 作为终点，
    // 起点超过 180° 时会出现“起点 278°、终点 -82°”这类假跨度（差 360°），
    // 会让按角度比例显示的扇形特效完全不可见。所以终点必须从起点沿挥动方向累加。
    private float SlashStartWorldAngle => swingAngleW + landPose.lean;
    private float SlashEndWorldAngle =>
        SlashStartWorldAngle + Mathf.DeltaAngle(swingAngleW, swingAngleS)
                               + (slamPose.lean - landPose.lean);
    // 扇形把外边缘对齐到“前手尖角轨迹”，所以角度再加上尖角相对重心的固定偏角。
    private float SlashFanStartWorldAngle => SlashStartWorldAngle + slashTipAngleOffset;
    private float SlashFanEndWorldAngle => SlashEndWorldAngle + slashTipAngleOffset;

    private int FrontHandIndex => attackLeft ? 0 : 1;
    private int BackHandIndex => attackLeft ? 1 : 0;
    private int FrontFootIndex => attackLeft ? 2 : 3;
    private int BackFootIndex => attackLeft ? 3 : 2;

    /// <summary>位置/角度镜像：朝右时 x 与角度取反。</summary>
    private float Mirror => attackLeft ? 1f : -1f;
    /// <summary>攻击方向（世界 x）：朝左 = -1。</summary>
    private float Dir => attackLeft ? -1f : 1f;

    // ---- 时间轴 ----
    private float ChopDuration => Mathf.Max(0.0001f, chopTime);
    /// <summary>后脚开始蹬地、前手开始下挥的时刻（前脚触地 + 停顿）。</summary>
    private float PushStart => ChopDuration + Mathf.Max(0f, landPause);
    private float SlamDuration => Mathf.Max(0.0001f, slamTime);
    /// <summary>后脚蹬地/前手砸地同时结束（砸地）的时刻。</summary>
    private float SlamEnd => PushStart + SlamDuration;
    private float FinishTime => SlamEnd + Mathf.Max(0f, finishHold);

    /// <summary>最后一拍在时间轴上的总时长（不含第一步/收招）。</summary>
    public float StepTime => FinishTime;
    public bool IsPlaying => busy;
    /// <summary>兼容旧 BoxEnemyAttack 的查询名。</summary>
    public bool IsAttacking => busy;

    /// <summary>前手劈砍命中玩家时触发（同一玩家每次攻击最多一次）。</summary>
    public event System.Action<PlayerHealth> OnHitPlayer;

    private Vector2 FinalRoot => new Vector2(rootStart.x + Dir * rootAdvance, rootStart.y);
    private Vector2 FootPlant => new Vector2(rootStart.x + Dir * footForward, groundY + footLift);
    private Vector2 SlamTarget => new Vector2(rootStart.x + Dir * (slamForward + rootAdvance), groundY - slamDepth);

    // ==================== 生命周期 ====================

    private void Awake()
    {
        box = GetComponent<BoxEnemy>();
        slashHitFilter = new ContactFilter2D();
        slashHitFilter.SetLayerMask(Physics2D.AllLayers);
        slashHitFilter.useTriggers = true;
    }

    private void Start()
    {
        BuildLimbs();   // BoxEnemy 在 Awake 里建 Rig，这里等它建完再读锚点
    }

    private void Update()
    {
        if (previewScrub)
        {
            if (previewRoutine == null && !busy) previewRoutine = StartCoroutine(PreviewRoutine());
            return;
        }

        if (previewRoutine != null)
        {
            StopCoroutine(previewRoutine);
            previewRoutine = null;
            busy = false;
            RestoreRig();
            return;
        }

        if (testKey != KeyCode.None && Input.GetKeyDown(testKey)) Play();
    }

    // 在 BoxEnemy.LateUpdate 把角块 Transform 摆好之后再采样尖端位置。
    private void LateUpdate()
    {
        UpdateThrustFx();
        UpdateSlashTrailFx();
        UpdateSlashFanFx();
    }

    private void UpdateThrustFx()
    {
        if (thrustFx == null) return;

        if (!thrustFx.IsFading && !thrustFx.IsFinished)
        {
            Transform tip = box != null ? box.GetCorner(FrontFootIndex) : null;
            if (tip != null && limbs[FrontFootIndex] != null)
                thrustFx.SampleTip(tip.TransformPoint(limbs[FrontFootIndex].sharpLocal));
        }

        thrustFx.Tick(Time.deltaTime * playbackSpeed);

        if (thrustFx.IsFinished)
        {
            thrustFx.Dispose();
            thrustFx = null;
        }
    }

    private void UpdateSlashFanFx()
    {
        if (slashFanFx == null) return;

        slashFanFx.Tick(Time.deltaTime * playbackSpeed);

        if (slashFanFx.IsFinished)
        {
            slashFanFx.Dispose();
            slashFanFx = null;
        }
    }

    private void UpdateSlashTrailFx()
    {
        if (slashTrailFx == null) return;

        if (slashTrailActive)
        {
            Transform tip = box != null ? box.GetCorner(FrontHandIndex) : null;
            if (tip != null && limbs[FrontHandIndex] != null)
            {
                Vector3 tipWorld = tip.TransformPoint(limbs[FrontHandIndex].sharpLocal);
                slashTrailFx.SampleTip(tipWorld);

                if (slashTrailEndRequested)
                {
                    slashTrailFx.End(tipWorld);
                    slashTrailActive = false;
                    slashTrailEndRequested = false;
                }
            }
            else if (slashTrailEndRequested)
            {
                slashTrailFx.End();
                slashTrailActive = false;
                slashTrailEndRequested = false;
            }
        }

        slashTrailFx.Tick(Time.deltaTime * playbackSpeed);

        if (slashTrailFx.IsFinished)
        {
            slashTrailFx.Dispose();
            slashTrailFx = null;
            slashTrailActive = false;
            slashTrailEndRequested = false;
        }
    }

    private void OnDisable()
    {
        StopRoutines();
        busy = false;
        DisposeSlashFx();
        if (box != null) RestoreRig();
    }

    private void OnDestroy()
    {
        DisposeSlashFx();
        DisposeThrustFx();
        if (slashHitTool != null)
        {
            if (Application.isPlaying) Destroy(slashHitTool.gameObject);
            else DestroyImmediate(slashHitTool.gameObject);
            slashHitTool = null;
        }
    }

    // ==================== 对外 ====================

    /// <summary>播放。正在播 / 预览中会忽略。</summary>
    public void Play()
    {
        if (busy || previewScrub || previewRoutine != null) return;
        routine = StartCoroutine(PlayRoutine());
    }

    /// <summary>立刻中断，清掉姿势/钉住/旋转，解锁移动。</summary>
    public void ResetPose()
    {
        StopRoutines();
        previewScrub = false;
        busy = false;
        DisposeSlashFx();
        RestoreRig();
    }

    // ==================== 角块几何 ====================

    // 按 BoxEnemy.Build() 的公式重建：角块三角形、最尖的角、长直角边（0.6）等等。
    private void BuildLimbs()
    {
        if (box == null) box = GetComponent<BoxEnemy>();
        if (box == null) return;

        float hw = box.bodyWidth * 0.5f;
        float hh = box.bodyHeight * 0.5f;
        float cx = Mathf.Clamp(box.cornerCutX, 0.02f, box.bodyWidth * 0.45f);
        float cy = Mathf.Clamp(box.cornerCutY, 0.02f, box.bodyHeight * 0.45f);
        float h = Mathf.Sqrt(cx * cx + cy * cy);
        for (int i = 0; i < 4; i++)
        {
            Limb l = new Limb();
            Vector2 s = signs[i];
            Vector2 corner = new Vector2(s.x * hw, s.y * hh);
            Vector2 a = new Vector2(s.x * (hw - cx), s.y * hh);
            Vector2 b = new Vector2(s.x * hw, s.y * (hh - cy));
            Vector2 mid = (a + b) * 0.5f;
            Vector2 u = (b - a).normalized;
            Vector2 v = new Vector2(-u.y, u.x);
            if (Vector2.Dot(v, corner - mid) < 0f) v = -v;

            Vector2 localRight = new Vector2(v.y, -v.x);
            bool mirrored = Vector2.Dot(localRight, u) < 0f;

            float apexY = cx * cy / h;
            float apexX = (cx * cx - cy * cy) / (2f * h);
            if (mirrored) apexX = -apexX;

            Vector2 p0 = new Vector2(-h * 0.5f, 0f);
            Vector2 p1 = new Vector2(h * 0.5f, 0f);
            Vector2 p2 = new Vector2(apexX, apexY);

            l.baseAngle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f;
            Vector2 cent = (p0 + p1 + p2) / 3f;
            l.tri = new[] { p0 - cent, p1 - cent, p2 - cent };
            l.anchor = box.GetCornerAnchorLocal(i);

            l.sharp = 0;
            l.right = 0;
            float minAng = 999f, maxAng = -1f;
            for (int k = 0; k < 3; k++)
            {
                Vector2 e1 = l.tri[(k + 1) % 3] - l.tri[k];
                Vector2 e2 = l.tri[(k + 2) % 3] - l.tri[k];
                float ang = Vector2.Angle(e1, e2);
                if (ang < minAng) { minAng = ang; l.sharp = k; }
                if (ang > maxAng) { maxAng = ang; l.right = k; }
            }
            l.mid = 3 - l.sharp - l.right;

            l.sharpLocal = l.tri[l.sharp];
            l.soleMidLocal = (l.tri[l.sharp] + l.tri[l.right]) * 0.5f;
            l.soleVecLocal = l.tri[l.right] - l.tri[l.sharp];
            l.soleApexLocal = l.tri[l.mid] - l.soleMidLocal;

            Quaternion r0 = Quaternion.Euler(0f, 0f, l.baseAngle);
            float bestY = float.PositiveInfinity;
            for (int k = 0; k < 3; k++)
            {
                float y = (r0 * (Vector3)l.tri[k]).y;
                if (y < bestY) { bestY = y; l.lowLocal = l.tri[k]; }
            }

            limbs[i] = l;
        }
    }

    /// <summary>完全展开后，中立姿势下最低点相对根节点的 y（用来判断“落地了没有”）。</summary>
    private void ComputeNeutralLowest()
    {
        float lowest = float.PositiveInfinity;
        for (int i = 0; i < 4; i++)
        {
            Limb l = limbs[i];
            if (l == null) continue;
            Quaternion r0 = Quaternion.Euler(0f, 0f, l.baseAngle);
            Vector2 basePos = box.GetCornerBaseLocal(i);
            for (int k = 0; k < 3; k++)
            {
                float wy = (basePos + (Vector2)(r0 * (Vector3)l.tri[k])).y;
                if (wy < lowest) lowest = wy;
            }
        }
        if (!float.IsPositiveInfinity(lowest)) neutralLowestLocal = lowest;
    }

    private static float Norm(float deg)
    {
        deg %= 360f;
        if (deg > 180f) deg -= 360f;
        if (deg <= -180f) deg += 360f;
        return deg;
    }

    private static Vector2 Rot(Vector2 v, float deg)
    {
        float r = deg * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(c * v.x - s * v.y, s * v.x + c * v.y);
    }

    /// <summary>长直角边着地：长边水平、56.3° 角朝上。返回角块精灵的世界朝向。</summary>
    private float SoleAngle(int i)
    {
        Limb l = limbs[i];
        float a = -Mathf.Atan2(l.soleVecLocal.y, l.soleVecLocal.x) * Mathf.Rad2Deg;
        if (Rot(l.soleApexLocal, a).y < 0f) a += 180f;
        return Norm(a);
    }

    /// <summary>让最尖的角指向 dirDeg（世界方向），返回角块精灵的世界朝向。</summary>
    private float TipAngle(int i, float dirDeg)
    {
        return Norm(dirDeg - Mathf.Atan2(limbs[i].sharpLocal.y, limbs[i].sharpLocal.x) * Mathf.Rad2Deg);
    }

    private static float EaseInQuad(float t) => t * t;
    private static float Smooth(float t) => t * t * (3f - 2f * t);

    // ==================== 根节点 / 准备 ====================

    /// <summary>根节点在第 t 秒的位置（t 以“进入姿势”为 0）。</summary>
    private Vector2 RootAt(float t)
    {
        if (t <= PushStart) return rootStart;
        if (t >= SlamEnd) return FinalRoot;

        float u = Mathf.Clamp01((t - PushStart) / SlamDuration);
        // 蹬地: 前段快、后段慢。先冲出去，再在砸地瞬间收住
        float ease = 1f - (1f - u) * (1f - u);
        Vector2 r = new Vector2(rootStart.x + Dir * rootAdvance * ease, rootStart.y);
        if (hopHeight != 0f)
            r.y += hopHeight * Mathf.Sin(Mathf.PI * Mathf.Pow(u, 1.25f));
        return r;
    }

    /// <summary>触地/砸地后身体的小下沉（手脚钉住，只有身体沉）。</summary>
    private float DipAt(float t)
    {
        float d = t - SlamEnd;
        if (d >= 0f && d <= 0.12f)
            return impactDip * Mathf.Sin(Mathf.PI * d / 0.12f);
        float d2 = t - ChopDuration;
        if (d2 >= 0f && d2 <= 0.10f)
            return impactDip * 0.6f * Mathf.Sin(Mathf.PI * d2 / 0.10f);
        return 0f;
    }

    private IEnumerator PrepareRoutine()
    {
        box.SetMovementLocked(true);
        box.SetWalking(false);
        while (box.IsStepping) yield return null;

        box.SetDeployed(true);
        while (!box.IsFullyDeployed) yield return null;
        yield return null;
        ComputeNeutralLowest();

        // 等它真正落到地面（从空中放下来时不会把姿势拉成一条线）
        float g = ResolveGroundY();
        float standingY = g - neutralLowestLocal;
        float waited = 0f;
        while (box.transform.position.y > standingY + 0.05f && waited < 3f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        PrepareAttack();
    }

    private void PrepareAttack()
    {
        if (limbs[0] == null) BuildLimbs();
        if (neutralLowestLocal == 0f) ComputeNeutralLowest();
        rootStart = box.transform.position;
        groundY = ResolveGroundY();
        ComputeNeutralLowest();

        // 攻击期间接管根节点：关掉重力和地面钳制，避免“我摆世界姿势 / 它每帧抬根节点”打架
        if (!flagsSaved)
        {
            savedUseGravity = box.useGravity;
            savedStandOnGround = box.standOnGround;
            flagsSaved = true;
        }
        box.useGravity = false;
        box.standOnGround = false;

        // 后脚在中立展开姿势下的落地点
        Vector2 baseB = box.GetCornerBaseLocal(BackFootIndex);
        Limb lb = limbs[BackFootIndex];
        backFootContact = rootStart + baseB + Rot(lb.lowLocal, lb.baseAngle);

        // 第一步结束姿势：按第一步参数算出最终姿势，作为最后一拍的入口（也是预览的起点）
        backFootBaseLocal = box.GetCornerBaseLocal(BackFootIndex);
        leanPivot = backFootBaseLocal + Rot(lb.lowLocal, lb.baseAngle);
        pinThisAttack = pinBackFoot;
        backFootPrepared = true;
        entryPose = BuildEntryPoseFromStep1();
        slamPose = BuildSlamPose();

        // 前手 + 机械臂 = 刚性工具（像锄头）：
        // 由砸地姿势反解出砸地时的臂长和“前手相对机械臂的固定夹角”；
        // 蓄力姿势只保留 windupFrontHand 的方向，臂长提前伸到这个长度、朝向也提前转到工具角，
        // 这样整个挥动过程机械臂长度和工具角都不变，只是绕肩锚点转动。
        int fh = FrontHandIndex;
        Vector2 baseHand = box.GetCornerBaseLocal(fh);
        Vector2 anchor = box.GetCornerAnchorLocal(fh);
        Vector2 windAuthored = new Vector2(windupFrontHand.x * Mirror, windupFrontHand.y);
        Vector2 vW = baseHand + windAuthored - anchor;
        float winAngle = Mathf.Atan2(vW.y, vW.x) * Mathf.Rad2Deg;

        Vector2 slamOff;
        float slamExtra;
        Solve(fh, slamPose.acts[fh], slamPose.lean, FinalRoot + slamPose.body, out slamOff, out slamExtra);
        Vector2 vS = baseHand + slamOff - anchor;
        float slamAngle = Mathf.Atan2(vS.y, vS.x) * Mathf.Rad2Deg;
        float toolLen = vS.magnitude;
        float toolDelta = Norm(limbs[fh].baseAngle + slamExtra - slamAngle);

        swingAngleW = winAngle;
        swingAngleS = slamAngle;
        swingLen = toolLen;
        swingToolDelta = toolDelta;

        // 前手尖角相对肩锚点的轨迹：手块随手臂刚性旋转，所以尖角到肩的距离是固定值。
        // 用它作为扇形外边界，扇形就永远和尖端细轨迹重合，不会再因为调大宽度而跑到轨迹外面。
        Vector2 tipVec = new Vector2(toolLen, 0f) + Rot(limbs[fh].sharpLocal, toolDelta);
        slashTipRadius = tipVec.magnitude;
        slashTipAngleOffset = Mathf.Atan2(tipVec.y, tipVec.x) * Mathf.Rad2Deg;

        float radW = winAngle * Mathf.Deg2Rad;
        Vector2 windOff = anchor + new Vector2(Mathf.Cos(radW), Mathf.Sin(radW)) * toolLen - baseHand;
        float windExtra = Norm(winAngle + toolDelta - limbs[fh].baseAngle);
        landPose = BuildLandPose(windOff, windExtra);

        prepared = true;
    }

    /// <summary>和 BoxEnemy.ResolveGroundY 一样：找地面高度（跳过自己、玩家和其他敌人）。</summary>
    private float ResolveGroundY()
    {
        Vector2 origin = new Vector2(box.transform.position.x,
                                     box.transform.position.y + box.bodyHeight * 0.5f + 1f);
        return BoxEnemyGround.ResolveGroundY(box.transform, origin, box.groundMask, box.groundY);
    }

    private void PinAll(bool on)
    {
        for (int i = 0; i < 4; i++) box.SetCornerPinned(i, on);
    }

    // ==================== 姿势构造（body 都是相对根节点） ====================

    private Pose NewPose(float lean, Vector2 bodyOffset)
    {
        Pose p = new Pose { lean = lean, body = bodyOffset, acts = new Act[4] };
        for (int i = 0; i < 4; i++) p.acts[i] = OffsetAct(Vector2.zero, 0f);
        return p;
    }

    private Act OffsetAct(Vector2 authored, float extraAuthored)
    {
        return new Act
        {
            kind = ActKind.Offset,
            offset = new Vector2(authored.x * Mirror, authored.y),
            extra = Norm(extraAuthored * Mirror),
            target = Vector2.zero,
            worldAngle = 0f,
            localPoint = Vector2.zero
        };
    }

    private Act ContactAct(Vector2 targetWorld, float worldAngle, Vector2 localPoint)
    {
        return new Act
        {
            kind = ActKind.Contact,
            offset = Vector2.zero,
            extra = 0f,
            target = targetWorld,
            worldAngle = Norm(worldAngle),
            localPoint = localPoint
        };
    }

    private Act TipAct(Vector2 targetWorld, float worldAngle)
    {
        return new Act
        {
            kind = ActKind.Tip,
            offset = Vector2.zero,
            extra = 0f,
            target = targetWorld,
            worldAngle = Norm(worldAngle),
            localPoint = limbs[FrontHandIndex].sharpLocal
        };
    }

    private Pose NeutralPose()
    {
        return NewPose(0f, Vector2.zero);
    }

    // ==================== 第一步（原 BoxEnemyAttack 的逻辑） ====================

    private static Vector2 MirrorVec(Vector2 v, float sign) => new Vector2(v.x * sign, v.y);

    /// <summary>第一步：按当前 Pose4 / 后仰角 / 权重算出 rig 平移和四个角的偏移/旋转。</summary>
    private void ComputePhase1Pose(Pose4 pose, float theta, float weight,
                                   out Vector2 rigTranslation, out Vector2[] offsets, out float[] extras)
    {
        float w = Mathf.Clamp01(weight);
        float mirror = attackLeft ? 1f : -1f;
        offsets = new Vector2[4];
        extras = new float[4];

        if (pinThisAttack && backFootPrepared)
        {
            // 后脚：位置/朝向钉死；臂长通过“沿后脚臂方向平移身体”来满足
            float phi = backFootRotation * w;
            Vector2 c0 = backFootBaseLocal;
            Vector2 pivot = leanPivot;

            Vector2 apexOffset = pivot - c0;
            Vector2 Q = pivot - Rot(apexOffset, phi);

            Vector2 T0 = pivot - Rot(pivot, theta);
            Vector2 anchorB = box.GetCornerAnchorLocal(BackFootIndex);
            Vector2 A0 = Rot(anchorB, theta) + T0;

            Vector2 v = A0 - Q;
            float naturalLen = v.magnitude;
            float targetLen = backFootArm < 0f ? naturalLen : backFootArm;
            float len = Mathf.LerpUnclamped(naturalLen, targetLen, w);
            Vector2 dir = naturalLen > 0.0001f ? v / naturalLen : Vector2.zero;
            Vector2 D = dir * (len - naturalLen);

            rigTranslation = T0 + D;
            Vector2 c = Rot(Q - rigTranslation, -theta);
            offsets[BackFootIndex] = c - c0;
            extras[BackFootIndex] = phi - theta;
        }
        else
        {
            rigTranslation = leanPivot - Rot(leanPivot, theta);
            offsets[BackFootIndex] = Step1LimbOffset(BackFootIndex,
                MirrorVec(pose.backFoot, mirror), backFootArm, w);
            extras[BackFootIndex] = backFootRotation * w;
        }

        offsets[FrontHandIndex] = Step1LimbOffset(FrontHandIndex,
            MirrorVec(pose.frontHand, mirror), frontHandArm, w);
        offsets[BackHandIndex] = Step1LimbOffset(BackHandIndex,
            MirrorVec(pose.backHand, mirror), backHandArm, w);
        offsets[FrontFootIndex] = Step1LimbOffset(FrontFootIndex,
            MirrorVec(pose.frontFoot, mirror), frontFootArm, w);

        extras[FrontHandIndex] = frontHandRotation * w;
        extras[BackHandIndex] = backHandRotation * w;
        extras[FrontFootIndex] = frontFootRotation * w;
    }

    private Vector2 Step1LimbOffset(int index, Vector2 poseOffset, float armLength, float weight)
    {
        Vector2 basePos = box.GetCornerBaseLocal(index);
        Vector2 anchor = box.GetCornerAnchorLocal(index);
        Vector2 poseTarget = basePos + poseOffset;
        Vector2 dir = poseTarget - anchor;
        float naturalLen = dir.magnitude;

        if (naturalLen < 0.0001f)
            return poseTarget - basePos;

        float targetLen = armLength < 0f ? naturalLen : armLength;
        float len = Mathf.LerpUnclamped(naturalLen, targetLen, weight);
        Vector2 pos = anchor + dir * (len / naturalLen);
        return pos - basePos;
    }

    /// <summary>第一步的最终（突刺结束）姿势，转换成最后一拍使用的 Pose。</summary>
    private Pose BuildEntryPoseFromStep1()
    {
        float finalLean = attackLeft ? bodyLeanAngle : -bodyLeanAngle;
        Pose4 strike = new Pose4(frontFootThrust, frontHandCharge, backHandLean, Vector2.zero);
        ComputePhase1Pose(strike, finalLean, 1f, out Vector2 rigTranslation,
                          out Vector2[] offsets, out float[] extras);
        Pose p = new Pose { lean = finalLean, body = rigTranslation, acts = new Act[4] };
        for (int i = 0; i < 4; i++)
        {
            p.acts[i] = new Act
            {
                kind = ActKind.Offset,
                offset = offsets[i],
                extra = extras[i],
                target = Vector2.zero,
                worldAngle = 0f,
                localPoint = Vector2.zero
            };
        }
        return p;
    }

    /// <summary>第一步的后脚准备：记录旋转轴和基准位置，重置角块旋转并按 pinBackFoot 设置钉住。</summary>
    private void PrepareBackFoot()
    {
        backFootBaseLocal = box.GetCornerBaseLocal(BackFootIndex);
        Limb lb = limbs[BackFootIndex];
        leanPivot = backFootBaseLocal + Rot(lb.lowLocal, lb.baseAngle);
        box.ResetCornerRotations();
        pinThisAttack = pinBackFoot;
        box.SetCornerPinned(BackFootIndex, pinThisAttack);
        backFootPrepared = true;
    }

    /// <summary>把第一步的一帧姿势写进 BoxEnemy（沿用原 BoxEnemyAttack 的摆法）。</summary>
    private void ApplyPhase1Pose(Pose4 pose, float lean, float weight)
    {
        currentPose = pose;
        currentLean = lean;
        currentWeight = weight;
        if (box == null) return;

        ComputePhase1Pose(pose, lean, weight, out Vector2 rigTranslation,
                          out Vector2[] offsets, out float[] extras);
        box.SetRigPose(lean, Vector2.zero, rigTranslation);
        for (int i = 0; i < 4; i++)
        {
            box.SetCornerOffset(i, offsets[i]);
            box.SetCornerRotation(i, extras[i]);
        }
    }

    private IEnumerator Step1Tween(Pose4 from, Pose4 to,
                                   float leanFrom, float leanTo,
                                   float weightFrom, float weightTo,
                                   float duration, System.Func<float, float> ease)
    {
        if (duration <= 0.0001f)
        {
            ApplyPhase1Pose(to, leanTo, weightTo);
            yield break;
        }

        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.MoveTowards(t, 1f, Time.deltaTime * playbackSpeed / duration);
            float e = ease(t);
            float lean = Mathf.LerpUnclamped(leanFrom, leanTo, e);
            float weight = Mathf.LerpUnclamped(weightFrom, weightTo, e);
            ApplyPhase1Pose(Pose4.Lerp(from, to, e), lean, weight);
            yield return null;
        }

        ApplyPhase1Pose(to, leanTo, weightTo);
    }

    // ==================== 第一步：突刺特效 ====================

    private void BeginThrustFx()
    {
        if (!thrustTrail) return;
        DisposeThrustFx();

        if (box == null) box = GetComponent<BoxEnemy>();
        if (box == null) return;
        if (limbs[FrontFootIndex] == null) BuildLimbs();

        Transform tip = box.GetCorner(FrontFootIndex);
        if (tip == null || limbs[FrontFootIndex] == null) return;

        thrustFx = new BoxEnemyThrustFx(
            thrustHeadColor, thrustTailColor, thrustHaloColor,
            thrustCoreWidth, thrustHaloWidth,
            thrustCoreGlow, thrustHaloGlow,
            box.sortingOrder + thrustSortingOffset,
            thrustFadeTime, thrustSampleStep);
        thrustFx.Begin(tip.TransformPoint(limbs[FrontFootIndex].sharpLocal));
    }

    private void EndThrustFx()
    {
        if (thrustFx == null) return;

        Transform tip = box != null ? box.GetCorner(FrontFootIndex) : null;
        if (tip != null && limbs[FrontFootIndex] != null)
            thrustFx.End(tip.TransformPoint(limbs[FrontFootIndex].sharpLocal));
        else
            thrustFx.End();
    }

    private void DisposeThrustFx()
    {
        if (thrustFx == null) return;
        thrustFx.Dispose();
        thrustFx = null;
    }

    // ==================== 最后一拍：前手劈砍扇形特效 ====================

    /// <summary>默认宽度曲线：等价于旧版 sin(π·t)^0.8，两端为 0（收尖）。</summary>
    private static AnimationCurve DefaultSlashFanWidthCurve()
    {
        const int count = 9;
        var keys = new Keyframe[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / (count - 1);
            float v = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * t)), 0.8f);
            keys[i] = new Keyframe(t, v);
        }

        var curve = new AnimationCurve(keys);
        for (int i = 0; i < count; i++)
            curve.SmoothTangents(i, 0f);
        return curve;
    }

    private void BeginSlashFan()
    {
        if (!slashFan || box == null) return;

        DisposeSlashFx();

        Vector2 center = box.RigPointToWorld(box.GetCornerAnchorLocal(FrontHandIndex));
        float startWorld = SlashFanStartWorldAngle;
        float endWorld = SlashFanEndWorldAngle;

        AnimationCurve widthCurve = slashFanWidthCurve;
        if (widthCurve == null) widthCurve = DefaultSlashFanWidthCurve();

        slashFanFx = new BoxEnemySlashFanFx(
            slashFanLook, slashTailColor, slashHeadColor,
            slashFanWidth, widthCurve, slashFanSegments,
            box.sortingOrder + slashSortingOffset, slashFadeTime);
        slashFanFx.Begin(center, Mathf.Max(0.01f, slashTipRadius), startWorld, endWorld);
        slashFanEnded = false;

        if (logTimeline)
        {
            Debug.Log($"[BoxEnemyAttackFinisher] 前手扇形：世界角 {startWorld:0.0}° → {endWorld:0.0}°" +
                      $"（跨度 {endWorld - startWorld:0.0}°），外半径 {slashTipRadius:0.###}，向内厚度 {slashFanWidth:0.###}", this);
        }
    }

    private void UpdateSlashFanGeometry(float curWorldAngle)
    {
        if (slashFanFx == null || box == null) return;

        Vector2 center = box.RigPointToWorld(box.GetCornerAnchorLocal(FrontHandIndex));
        float startWorld = SlashFanStartWorldAngle;
        float endWorld = SlashFanEndWorldAngle;
        slashFanFx.UpdateSweep(center, Mathf.Max(0.01f, slashTipRadius),
                               startWorld, curWorldAngle, endWorld);
    }

    private void DisposeSlashFx()
    {
        slashFanEnded = false;
        slashTrailActive = false;
        slashTrailEndRequested = false;

        if (slashFanFx != null)
        {
            slashFanFx.Dispose();
            slashFanFx = null;
        }

        if (slashTrailFx != null)
        {
            slashTrailFx.Dispose();
            slashTrailFx = null;
        }
    }

    private void BeginSlashTrail()
    {
        if (!slashTrail || box == null) return;
        if (limbs[FrontHandIndex] == null) BuildLimbs();

        Transform tip = box.GetCorner(FrontHandIndex);
        if (tip == null || limbs[FrontHandIndex] == null) return;

        Vector3 tipWorld = tip.TransformPoint(limbs[FrontHandIndex].sharpLocal);
        slashTrailFx = new BoxEnemyThrustFx(
            slashHeadColor, slashTailColor, slashHaloColor,
            slashTrailCoreWidth, slashTrailHaloWidth,
            slashTrailCoreGlow, slashTrailHaloGlow,
            box.sortingOrder + slashSortingOffset,
            slashFadeTime, slashTrailSampleStep);
        slashTrailFx.Begin(tipWorld);
        slashTrailActive = true;
        slashTrailEndRequested = false;
    }

    // ==================== 最后一拍：前手劈砍命中 ====================

    /// <summary>
    /// 按“最后一拍”的时间轴推进：算出前手当前的世界角度，
    /// 一边检查扇形命中，一边更新前手扇形刀光与尖端细轨迹。
    /// </summary>
    private void UpdateSlashAtTime(float t)
    {
        if (t < PushStart) return;

        float u = t >= SlamEnd ? 1f : Mathf.Clamp01((t - PushStart) / SlamDuration);
        // swingAngleW/S 是 rig 空间里的角度；身体前倾（lean）会一起旋转机械臂，
        // 所以世界角度必须加上当前 rig 旋转，否则判定和特效都会比实际挥砍偏一截。
        float rigAngle = swingAngleW + Mathf.DeltaAngle(swingAngleW, swingAngleS) * EaseInQuad(u);
        float lean = Mathf.LerpUnclamped(landPose.lean, slamPose.lean, Smooth(u));
        float curAngle = rigAngle + lean;
        float curTipAngle = curAngle + slashTipAngleOffset;

        if (slashDamage > 0f && Mathf.Abs(curAngle - slashCheckedAngle) > 0.0001f)
        {
            CheckSlashSweepHit(slashCheckedAngle, curAngle, GetSlashReach());
            slashCheckedAngle = curAngle;
        }

        bool swingOver = t >= SlamEnd;

        // 尖端细轨迹：挥动期间采样，挥完由 LateUpdate 采样最后一个点后开始淡出。
        if (slashTrail)
        {
            if (!swingOver)
            {
                if (slashTrailFx == null) BeginSlashTrail();
            }
            else if (slashTrailFx != null && slashTrailActive)
            {
                slashTrailEndRequested = true;
            }
        }

        if (!slashFan) return;

        if (swingOver)
        {
            if (slashFanFx != null && !slashFanEnded)
            {
                UpdateSlashFanGeometry(curTipAngle);
                slashFanFx.End();
                slashFanEnded = true;
            }
            return;
        }

        if (slashFanFx == null) BeginSlashFan();
        if (slashFanFx != null) UpdateSlashFanGeometry(curTipAngle);
    }

    /// <summary>前手整只角块离肩锚点的最大可能距离（手臂长 + 手块自身最远顶点 + 余量）。</summary>
    private float GetSlashReach()
    {
        float handExtent = 0f;
        Limb l = limbs[FrontHandIndex];
        if (l != null && l.tri != null)
        {
            for (int i = 0; i < l.tri.Length; i++)
                handExtent = Mathf.Max(handExtent, l.tri[i].magnitude);
        }

        return Mathf.Max(0.01f, swingLen) + handExtent + Mathf.Max(0f, slashReachBonus);
    }

    private void EnsureSlashHitTool()
    {
        if (slashHitTool != null) return;

        var go = new GameObject("BoxEnemySlashHitboxTool");
        go.hideFlags = HideFlags.HideInHierarchy;
        go.layer = gameObject.layer;
        slashHitTool = go.AddComponent<PolygonCollider2D>();
        slashHitTool.isTrigger = true;
        slashHitTool.enabled = false;
        slashHitTool.pathCount = 1;
    }

    private void CheckSlashSweepHit(float fromAngle, float toAngle, float outerRadius)
    {
        if (box == null || outerRadius <= 0.0001f) return;
        if (Mathf.Abs(toAngle - fromAngle) < 0.0001f) return;

        EnsureSlashHitTool();

        Vector2 shoulder = box.RigPointToWorld(box.GetCornerAnchorLocal(FrontHandIndex));
        float innerRadius = Mathf.Clamp(slashInnerRadius, 0f, outerRadius * 0.95f);
        BuildSlashSweepPolygon(shoulder, innerRadius, outerRadius, fromAngle, toAngle);

        slashHitResults.Clear();
        slashHitTool.OverlapCollider(slashHitFilter, slashHitResults);

        for (int i = 0; i < slashHitResults.Count; i++)
        {
            PlayerHealth player = EnemyAttackDamage.FindPlayer(slashHitResults[i]);
            if (player == null) continue;
            if (!slashDamagedPlayers.Add(player)) continue;

            player.TakeDamage(slashDamage, box.transform.position);
            OnHitPlayer?.Invoke(player);
        }
    }

    /// <summary>
    /// 把“从 fromDeg 扫到 toDeg 的一帧扇形”转成多边形。
    /// 内半径默认为 0，多边形尖角直接落在肩锚点上，所以贴脸目标也在判定范围内。
    /// 多边形顶点使用世界坐标，查询工具的 Transform 保持在原点。
    /// </summary>
    private void BuildSlashSweepPolygon(Vector2 apex, float innerRadius, float outerRadius,
                                        float fromDeg, float toDeg)
    {
        float delta = toDeg - fromDeg;
        int segments = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(delta) / 12f));

        slashHitPoints.Clear();

        // 外弧
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Lerp(fromDeg, toDeg, (float)i / segments) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            slashHitPoints.Add(apex + dir * outerRadius);
        }

        if (innerRadius > 0.0001f)
        {
            // 内弧反向绕回，形成环形扇区
            for (int i = segments; i >= 0; i--)
            {
                float a = Mathf.Lerp(fromDeg, toDeg, (float)i / segments) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                slashHitPoints.Add(apex + dir * innerRadius);
            }
        }
        else
        {
            // innerRadius = 0：扇形收拢到肩锚点
            slashHitPoints.Add(apex);
        }

        int count = slashHitPoints.Count;
        if (slashHitPointBuffer == null || slashHitPointBuffer.Length != count)
            slashHitPointBuffer = new Vector2[count];

        slashHitPoints.CopyTo(slashHitPointBuffer);
        slashHitTool.SetPath(0, slashHitPointBuffer);
    }

    private Pose BuildLandPose(Vector2 frontHandOffset, float frontHandExtra)
    {
        Pose p = NewPose(landLean * Mirror, landBody);
        p.acts[FrontFootIndex] = ContactAct(FootPlant,
            SoleAngle(FrontFootIndex) + footTilt * Mirror, limbs[FrontFootIndex].soleMidLocal);
        // 前手偏移/旋转已经由 PrepareAttack 按“刚性工具”算好（已含镜像），这里不再经过 OffsetAct 镜像
        p.acts[FrontHandIndex] = new Act
        {
            kind = ActKind.Offset,
            offset = frontHandOffset,
            extra = Norm(frontHandExtra),
            target = Vector2.zero,
            worldAngle = 0f,
            localPoint = Vector2.zero
        };
        p.acts[BackHandIndex] = OffsetAct(landBackHand, landBackHandRot);
        p.acts[BackFootIndex] = ContactAct(backFootContact,
            limbs[BackFootIndex].baseAngle + landBackFootPhi * Mirror, limbs[BackFootIndex].lowLocal);
        return p;
    }

    private Pose BuildSlamPose()
    {
        float lean = slamLean * Mirror;
        Pose p = NewPose(lean, slamBody);

        p.acts[FrontFootIndex] = ContactAct(FootPlant,
            SoleAngle(FrontFootIndex) + footTilt * Mirror, limbs[FrontFootIndex].soleMidLocal);

        Vector2 target = SlamTarget;
        float tipDir;
        if (alignSlamWithArm)
        {
            Vector2 shoulder = FinalRoot + p.body + Rot(limbs[FrontHandIndex].anchor, lean);
            Vector2 d = target - shoulder;
            tipDir = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + slamWrist * Mirror;
        }
        else
        {
            tipDir = (attackLeft ? slamTipDir : 180f - slamTipDir) + slamWrist * Mirror;
        }
        p.acts[FrontHandIndex] = TipAct(target, TipAngle(FrontHandIndex, tipDir));

        p.acts[BackHandIndex] = OffsetAct(slamBackHand, slamBackHandRot);
        p.acts[BackFootIndex] = releaseBackFoot
            ? OffsetAct(releaseBackFootOffset, -slamLean + releaseBackFootRot)
            : ContactAct(backFootContact,
                limbs[BackFootIndex].baseAngle + slamBackFootPhi * Mirror, limbs[BackFootIndex].lowLocal);
        return p;
    }

    // ==================== 混合 / 解算 ====================

    private static Pose Clone(Pose p)
    {
        return new Pose { lean = p.lean, body = p.body, acts = (Act[])p.acts.Clone() };
    }

    private Act ConcreteAct(Pose worldPose, int i)
    {
        Act a = worldPose.acts[i];
        if (a.kind == ActKind.Offset) return a;
        Vector2 off;
        float extra;
        Solve(i, a, worldPose.lean, worldPose.body, out off, out extra);
        return new Act
        {
            kind = ActKind.Offset,
            offset = off,
            extra = extra,
            target = Vector2.zero,
            worldAngle = 0f,
            localPoint = Vector2.zero
        };
    }

    /// <summary>
    /// 两个姿势按 t 混合。root 是这一帧根节点的位置：
    /// contact 动作要先换算成“世界身体位置”才能解算，所以内部会临时加上 root，
    /// 但返回的 body 仍然是相对根节点的偏移。
    /// </summary>
    private Pose Mix(Pose a, Pose b, float t, Vector2 root)
    {
        Pose aw = Clone(a);
        Pose bw = Clone(b);
        aw.body += root;
        bw.body += root;

        Pose q = new Pose
        {
            lean = Mathf.LerpUnclamped(a.lean, b.lean, t),
            body = Vector2.LerpUnclamped(a.body, b.body, t),
            acts = new Act[4]
        };

        for (int i = 0; i < 4; i++)
        {
            Act x = aw.acts[i];
            Act y = bw.acts[i];
            if (x.kind != y.kind)
            {
                x = ConcreteAct(aw, i);
                y = ConcreteAct(bw, i);
            }
            else if (x.kind != ActKind.Offset)
            {
                // 两边都是钉住的：目标插值后每帧重新钉一次（脚不会跟着身体滑）
                x = new Act
                {
                    kind = x.kind, offset = Vector2.zero, extra = 0f,
                    target = Vector2.LerpUnclamped(x.target, y.target, t),
                    worldAngle = Mathf.LerpAngle(x.worldAngle, y.worldAngle, t),
                    localPoint = x.localPoint
                };
                q.acts[i] = x;
                continue;
            }

            if (x.kind == ActKind.Offset)
            {
                q.acts[i] = new Act
                {
                    kind = ActKind.Offset,
                    offset = Vector2.LerpUnclamped(x.offset, y.offset, t),
                    extra = Mathf.LerpAngle(x.extra, y.extra, t),
                    target = Vector2.zero,
                    worldAngle = 0f,
                    localPoint = Vector2.zero
                };
            }
            else
            {
                q.acts[i] = new Act
                {
                    kind = x.kind, offset = Vector2.zero, extra = 0f,
                    target = Vector2.LerpUnclamped(x.target, y.target, t),
                    worldAngle = Mathf.LerpAngle(x.worldAngle, y.worldAngle, t),
                    localPoint = x.localPoint
                };
            }
        }
        return q;
    }

    /// <summary>
    /// 前手挥动：前手和机械臂是刚性组合，绕肩锚点从蓄力方向转到砸地方向。
    /// 臂长固定为 swingLen，前手相对机械臂的夹角固定为 swingToolDelta，
    /// 所以前手和机械臂一起像锄头/锤子一样转下来。
    /// </summary>
    private void SwingFrontHand(Pose q, float p)
    {
        int i = FrontHandIndex;
        float ang = Mathf.LerpAngle(swingAngleW, swingAngleS, p);
        float extra = Norm(ang + swingToolDelta - limbs[i].baseAngle);

        Vector2 anchor = box.GetCornerAnchorLocal(i);
        Vector2 basePos = box.GetCornerBaseLocal(i);
        float rad = ang * Mathf.Deg2Rad;
        Vector2 vec = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * swingLen;

        q.acts[i] = new Act
        {
            kind = ActKind.Offset,
            offset = anchor + vec - basePos,
            extra = extra,
            target = Vector2.zero,
            worldAngle = 0f,
            localPoint = Vector2.zero
        };
    }

    /// <summary>最后一步在时间轴上取姿势（body 相对根节点）。</summary>
    private Pose PoseAt(float t)
    {
        Vector2 root = RootAt(t);
        Pose q;

        if (t < ChopDuration)
        {
            // ① 前脚下挥：蓄力位前手保持不动；前脚从抬起姿势劈到着地点
            float u = Mathf.Clamp01(t / ChopDuration);
            q = Mix(entryPose, landPose, EaseInQuad(u), root);
        }
        else if (t < PushStart)
        {
            // 前脚触地后的短暂停顿
            q = Clone(landPose);
        }
        else if (t < SlamEnd)
        {
            // ② 后脚蹬地 + 前手砸地：身体/后脚/后手按姿势混合，前手走自己的挥动曲线
            float u = Mathf.Clamp01((t - PushStart) / SlamDuration);
            q = Mix(landPose, slamPose, Smooth(u), root);
            SwingFrontHand(q, EaseInQuad(u));
        }
        else
        {
            q = Clone(slamPose);
        }

        q.body += new Vector2(0f, -DipAt(t));
        return q;
    }

    /// <summary>把“某个局部点落到世界目标”解成角块偏移 / 相对旋转。</summary>
    private void Solve(int i, Act a, float lean, Vector2 bodyWorld, out Vector2 offset, out float extra)
    {
        Limb l = limbs[i];
        Vector2 localPoint = a.kind == ActKind.Tip ? l.sharpLocal : a.localPoint;
        float spriteAngle = a.worldAngle - lean;              // 角块在 rig 空间的朝向
        Vector2 centroid = Rot(a.target - bodyWorld, -lean)
                           - Rot(localPoint, spriteAngle);
        offset = centroid - box.GetCornerBaseLocal(i);
        extra = Norm(spriteAngle - l.baseAngle);
    }

    /// <summary>应用姿势：根节点放到 root，rig 平移 = body，角块用世界目标解算。</summary>
    private void ApplyPose(Pose p, Vector2 root)
    {
        Vector3 pos = box.transform.position;
        box.transform.position = new Vector3(root.x, root.y, pos.z);

        Vector2 bodyWorld = root + p.body;
        box.SetRigPose(p.lean, Vector2.zero, p.body);

        for (int i = 0; i < 4; i++)
        {
            Act a = p.acts[i];
            Vector2 off;
            float extra;
            if (a.kind == ActKind.Offset)
            {
                off = a.offset;
                extra = a.extra;
            }
            else
            {
                Solve(i, a, p.lean, bodyWorld, out off, out extra);
            }
            box.SetCornerOffset(i, off);
            box.SetCornerRotation(i, extra);
        }
    }

    // ==================== 播放 ====================

    private IEnumerator PlayRoutine()
    {
        busy = true;
        prepared = false;
        DisposeSlashFx();
        RestoreRig();

        yield return PrepareRoutine();
        slashDamagedPlayers.Clear();
        slashCheckedAngle = SlashStartWorldAngle;
        PinAll(true);
        PrepareBackFoot();

        if (logTimeline)
        {
            Debug.Log($"[BoxEnemyAttackFinisher] 第一步 {anticipationTime:0.###}+{strikeTime:0.###}+{holdTime:0.###}s  " +
                      $"最后一拍 前脚触地 {ChopDuration:0.###}s 停顿到 {PushStart:0.###}s " +
                      $"蹬地+砸地 {PushStart:0.###}→{SlamEnd:0.###}s 保持到 {FinishTime:0.###}s  " +
                      $"前手相对臂 {swingToolDelta:0.0}°  臂长 {swingLen:0.###}", this);
        }

        // ---------- 第一步：预摇 → 突刺 → 顿住 ----------
        currentPose = Pose4.Zero;
        currentLean = 0f;
        currentWeight = 0f;

        float finalLean = attackLeft ? bodyLeanAngle : -bodyLeanAngle;
        float anticipationLean = finalLean * bodyLeanAnticipation;
        Pose4 start = Pose4.Zero;
        Pose4 anticipation = new Pose4(frontFootAnticipation, frontHandCharge,
                                       backHandLean * 0.4f, Vector2.zero);
        Pose4 strike = new Pose4(frontFootThrust, frontHandCharge, backHandLean, Vector2.zero);

        yield return Step1Tween(start, anticipation, 0f, anticipationLean,
                                0f, 1f, anticipationTime, Smooth);
        BeginThrustFx();
        yield return Step1Tween(anticipation, strike, anticipationLean, finalLean,
                                1f, 1f, strikeTime, EaseInQuad);
        EndThrustFx();

        float hold = 0f;
        while (hold < holdTime)
        {
            hold += Time.deltaTime * playbackSpeed;
            yield return null;
        }

        // ---------- 最后一拍：前脚下挥触地 → 后脚蹬地 + 前手砸地 → 保持 → 收招 ----------
        PinAll(true);
        ApplyPose(entryPose, rootStart);

        float time = 0f;
        while (time < StepTime)
        {
            time += Time.deltaTime * playbackSpeed;
            float tt = Mathf.Min(time, StepTime);
            ApplyPose(PoseAt(tt), RootAt(tt));
            UpdateSlashAtTime(tt);
            yield return null;
        }
        ApplyPose(PoseAt(StepTime), RootAt(StepTime));
        UpdateSlashAtTime(StepTime);

        if (autoRecover)
        {
            Vector2 root = FinalRoot;
            Pose from = PoseAt(StepTime);
            Pose to = NeutralPose();
            float t = 0f;
            while (t < recoverTime)
            {
                t += Time.deltaTime * playbackSpeed;
                float u = Smooth(Mathf.Clamp01(t / Mathf.Max(recoverTime, 1e-4f)));
                Pose q = Mix(from, to, u, root);
                q.body += new Vector2(0f, recoverLift * Mathf.Sin(Mathf.PI * u));
                ApplyPose(q, root);
                yield return null;
            }
            ApplyPose(NeutralPose(), root);
            RestoreRig();
        }
        else
        {
            box.SetMovementLocked(true);
        }

        routine = null;
        busy = false;
    }

    private IEnumerator PreviewRoutine()
    {
        busy = true;
        prepared = false;
        RestoreRig();
        yield return PrepareRoutine();
        PinAll(true);

        while (previewScrub)
        {
            float t = previewProgress * StepTime;
            ApplyPose(PoseAt(t), RootAt(t));
            yield return null;
        }

        previewRoutine = null;
        busy = false;
        RestoreRig();
    }

    private void StopRoutines()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        if (previewRoutine != null) { StopCoroutine(previewRoutine); previewRoutine = null; }
    }

    private void RestoreRig()
    {
        DisposeThrustFx();
        prepared = false;
        for (int i = 0; i < 4; i++)
        {
            box.SetCornerPinned(i, false);
            box.SetCornerOffset(i, Vector2.zero);
        }
        box.ClearCornerPins();
        box.ResetCornerRotations();
        box.ResetRigLean();
        box.SetMovementLocked(false);
        currentPose = Pose4.Zero;
        currentLean = 0f;
        currentWeight = 0f;
        backFootPrepared = false;

        if (flagsSaved)
        {
            box.useGravity = savedUseGravity;
            box.standOnGround = savedStandOnGround;
            flagsSaved = false;
        }
    }

    // ==================== 菜单 / Gizmo ====================

    [ContextMenu("播放（运行时）")]
    private void PlayMenu()
    {
        if (Application.isPlaying) Play();
    }

    [ContextMenu("重置姿势（运行时）")]
    private void ResetMenu()
    {
        if (Application.isPlaying) ResetPose();
    }

    /// <summary>某个角块重心在世界空间的位置（用来画轨迹）。</summary>
    private Vector2 CornerCentroidWorld(Pose p, Vector2 root, int index)
    {
        Act a = p.acts[index];
        Vector2 off;
        float extra;
        if (a.kind == ActKind.Offset)
        {
            off = a.offset;
            extra = a.extra;
        }
        else
        {
            Solve(index, a, p.lean, root + p.body, out off, out extra);
        }
        Vector2 basePos = box.GetCornerBaseLocal(index);
        return root + p.body + Rot(basePos + off, p.lean);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || !Application.isPlaying || !prepared || box == null) return;

        Vector3 foot = new Vector3(FootPlant.x, FootPlant.y, 0f);
        Vector3 slam = new Vector3(SlamTarget.x, SlamTarget.y, 0f);

        Gizmos.color = new Color(0.2f, 1f, 0.6f);
        Gizmos.DrawWireSphere(foot, 0.06f);
        Gizmos.color = new Color(1f, 0.35f, 0.35f);
        Gizmos.DrawWireSphere(slam, 0.06f);
        Gizmos.color = new Color(0.4f, 0.7f, 1f);
        Gizmos.DrawWireSphere(backFootContact, 0.05f);

        Gizmos.color = new Color(0.5f, 0.55f, 0.65f, 0.6f);
        Gizmos.DrawLine(new Vector3(rootStart.x - 2f, groundY, 0f),
                        new Vector3(rootStart.x + 2f, groundY, 0f));

        // 根节点轨迹
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.7f);
        Vector3 prev = rootStart;
        const int N = 24;
        for (int k = 1; k <= N; k++)
        {
            float t = StepTime * k / N;
            Vector3 cur = RootAt(t);
            Gizmos.DrawLine(prev, cur);
            prev = cur;
        }
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(RootAt(previewScrub ? previewProgress * StepTime : StepTime), 0.05f);

        // 轨迹（整条时间轴采样）：前手橙、后手紫、前脚绿
        const int M = 48;
        Vector3 prevFH = Vector3.zero, prevBH = Vector3.zero, prevFF = Vector3.zero;
        for (int k = 0; k <= M; k++)
        {
            float t = StepTime * k / M;
            Vector2 root = RootAt(t);
            Pose q = PoseAt(t);
            Vector2 fh = CornerCentroidWorld(q, root, FrontHandIndex);
            Vector2 bh = CornerCentroidWorld(q, root, BackHandIndex);
            Vector2 ff = CornerCentroidWorld(q, root, FrontFootIndex);
            Vector3 curFH = new Vector3(fh.x, fh.y, 0f);
            Vector3 curBH = new Vector3(bh.x, bh.y, 0f);
            Vector3 curFF = new Vector3(ff.x, ff.y, 0f);
            if (k > 0)
            {
                Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
                Gizmos.DrawLine(prevFH, curFH);
                Gizmos.color = new Color(0.9f, 0.3f, 0.85f, 0.9f);
                Gizmos.DrawLine(prevBH, curBH);
                Gizmos.color = new Color(0.35f, 1f, 0.6f, 0.9f);
                Gizmos.DrawLine(prevFF, curFF);
            }
            prevFH = curFH; prevBH = curBH; prevFF = curFF;
        }
    }
}
