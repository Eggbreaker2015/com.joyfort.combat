# Combat 系统参考

本文档记录 `BattleSimulation.Step()` 的权威阶段顺序、Core 系统职责和 `BattleWorld` flush 合同。它描述发布包本身，不包含消费项目的关卡或玩法编排。

## 阅读约定

- `BattleSimulation.Step()` 是有效 Tick 入口。
- internal `BattleSimulationPhasePipeline` 保存静态阶段表。
- `BattleWorld` 是状态和 flush 的权威 facade；内部 resolver 承接具体 spawn/action/effect/death/snapshot 规则。
- 普通攻击使用基础能力模型，没有独立 `AttackSystem`。
- Core 产生规则事实；Runtime/Unity 只消费和表现。

## Tick 顺序

| 顺序 | 阶段 | 主要职责与输出 |
| --- | --- | --- |
| 1 | `FlushSpawnCombatantCommands` | 按 `InitialCombatantSpawn.CurrentHealth` 创建单位，写 `UnitSpawned`，初始 facing 为 `BattleVector2.Right` |
| 2 | `StatusSystem.Run` | 推进状态持续时间、周期效果、控制保护/抗性窗口和过期，写 `StatusExpired` 或排 status effect |
| 3 | `FlushEffectCommands.Status` | 结算状态 effect、reaction、death check |
| 4 | `VictorySystem.TryGetWinningTeam` | 状态阶段后 victory checkpoint |
| 5 | `ProjectileEmitterSystem.Run` | 推进 emitter 并排 `SpawnProjectileCommand` |
| 6 | `FlushSpawnProjectileCommands` | 创建 projectile，建立 `ProjectileId` 索引，写 `ProjectileSpawned` |
| 7 | `ProjectileSystem.Run` | 按类别推进锁定追踪或世界轨迹、命中与生命周期，写 projectile facts 并排 impact effects |
| 8 | `FlushEffectCommands.Projectile` | 结算 projectile impact effects、reaction、death check |
| 9 | `VictorySystem.TryGetWinningTeam` | projectile 阶段后 victory checkpoint |
| 10 | `InputIntentSystem.Run` | 标准化 `SetUnitOrder`、`Garrison` 与 transient `UseAbilityRequest`；按显式策略在 release 前结束 active action |
| 11 | `UnitActionExecutionSystem.Run` | 释放到期 ability effect frames，写 `AbilityReleased` / `AbilityEnded` |
| 12 | `FlushEffectCommands.ActionRelease` | 结算 action release effects、reaction、death check |
| 13 | `VictorySystem.ActionRelease` | action release 后 victory checkpoint |
| 14 | `TargetingSystem.Run` | 按 intent 获取、保留、释放或锁定目标 |
| 15 | `MovementSystem.Run` | 构造同 Tick movement frame，提交直线移动或可选局部避让 |
| 16 | `AiDecisionSystem.Run` | 更新轻量 `BrainState` |
| 17 | `AbilitySystem.Run` | 推进 cooldown，自动或显式选择能力并排 action |
| 18 | `FlushActionCommands` | 启动 active ability action，写 `AbilityStarted` |
| 19 | `FlushEffectCommands.Action` | 保留 action start 同阶段的 effect flush；当前 ability effects 不在 start 时释放 |
| 20 | `VictorySystem.TryGetWinningTeam` | Tick 末 victory checkpoint |
| 21 | `ApplyStructuralCommands` | 应用延迟 entity/component 结构变化 |

关键顺序约束：

- `InputIntentSystem` 必须位于 `UnitActionExecutionSystem` 之前，使 `Interrupt` order 可以阻止同 Tick effect frame release。
- status、projectile 和 action release 分别拥有自己的 effect flush 与 victory checkpoint。
- `FinishBattle` 先清理 active status 与 projectile，依次写 `StatusExpired` / `ProjectileDestroyed`，最后写 `BattleEnded` 作为终局事实。
- 即使提前判胜，也必须执行结构命令收尾。

## Core 系统

### `StatusSystem`

读取 `StatusComponent` 和生命状态；推进持续时间、周期倒计时、控制保护和增量抗性窗口。周期伤害按当前层数缩放，只排 `BattleEffectCommand`，不直接改血。死亡 owner 的状态被移除；正常过期写 `StatusExpired`。`UnitControlRules` 将 status control locks 与 active action locks 合并读取。详细规则见 [Status 系统](status-system-reference.md)。

### `ProjectileEmitterSystem`

读取 emitter、source/target position 和 `TicksPerSecond`，按 pattern、direction mode 与发射节奏生成 projectile command：

- `FollowSource` 从当前 source 位置发射。
- `FixedPosition` 从记录 origin 发射。
- `Single` 支持 `FixedDirection` / `TargetDirection`。
- `Circle` 使用 fixed-backed 圆周方向。
- payload speed 表示战斗单位/秒，生成 velocity 时除以 TPS。

### `ProjectileSystem`

读取 projectile runtime，并在同一个稳定阶段内按 `ProjectileCategory` 分流：

1. `WorldTrajectory` 保存 start，按 velocity 移动；默认先对静态 Blocking entry 执行 Circle/Aabb sweep，再以裁剪后的终点执行 culling 与动态 Circle-Circle sweep。
2. 世界轨迹候选按 `(ProjectileId, Fraction, TargetUnitId)` 稳定排序；墙体同 fraction 优先，支持墙前 `DestroyOnFirstHit` 与有限 `Pierce`，随后在墙上销毁且不隐式触发 impact effects。`ProjectileWallInteraction.Ignored` 显式跳过墙体。
3. `LockedTarget` 保存原始 `EntityId + UnitId` 和最后有效位置，每 Tick 只追踪原目标，完全绕过单位 sweep 与 culling。
4. 锁定目标存活且到达时写 `ProjectileHit` 并排 impact effects；目标死亡、驻防或身份失效时飞到最后有效位置，只写移动与销毁事实。
5. 锁定弹最后 lifetime Tick 强制到达当前/最后有效目标位置，保证飞行有界；世界轨迹仍在最后 Tick 移动、sweep 后过期。

`AbilityLineOfSightMode.Required` 在 action queue 与最终 start resolve 时检查静态 LOS；release 阶段只复核既有存活、阵营和距离，因此目标在 windup 后进入墙后不会取消已成功开始的动作。

系统不直接改血；命中效果在后续 projectile effect flush 结算。详细几何合同见 [Spatial 碰撞系统](spatial-collision-system-guide.md)。

### `InputIntentSystem`

把 `BattleInputFrame` 标准化为持久 `UnitOrderComponent` 与只存在一个 Tick 的 `UnitActionRequestComponent`。当前输入：

- `SetUnitOrder`
- `Garrison`
- transient `UseAbilityRequest`

单位生成时即获得 revision 1 的 `AutomaticApproach + Automatic` order。空输入不会重写持久 order；死亡单位也保留最后 order，使 terminal runtime snapshot 仍完整可读，实体真正销毁时组件才随之清理。每个新 order 必须显式选择 `Preserve` 或 `Interrupt`；无效 focus 在打断前被拒绝。与当前 active order 语义等价的提交不增加 revision、不重复打断、也不重复写 accepted 事实；但若单位处于驻防状态，该提交仍完成正交的部署转换并写一次 `UnitDeployed`。同一输入帧内，同一单位最多一个持久控制命令（`SetUnitOrder` 或 `Garrison`）和一个 `UseAbilityRequest`。`AbilityRuntimeSnapshot` 直接复制权威 `AbilityState` 的 `CooldownRemainingTicks`、`MaxUsesPerBattle` 与 `UsesRemaining`，供只读 HUD/observer 使用；上层不得依据表现状态重建次数规则。

`Garrison` 保持独立生命周期命令，使单位退出战场候选。`UseAbilityRequest` 不替换持久 order；输入阶段会清除上 Tick 未消费的 request，再写入本 Tick request。

### UnitOrder V2 输入合同

`BattleUnitOrder` 将移动与交战拆为正交策略：

| 维度 | 模式 | 语义 |
| --- | --- | --- |
| locomotion | `Hold` | 不因 order 主动移动 |
| locomotion | `MoveToPosition` | 向确定性位置移动，在实际提交位置进入 tolerance 后完成 |
| locomotion | `AutomaticApproach` | 为自动或指定交战目标接近 |
| engagement | `Disabled` | 不自动选目标或启动能力 |
| engagement | `Automatic` | 自动选择能力目标并交战 |
| engagement | `FocusTarget` | 只以指定合法敌人为交战目标 |

常用工厂：

- `BattleUnitOrder.Automatic()`：自动接近 + 自动交战。
- `BattleUnitOrder.Hold()`：原地等待且不交战。
- `BattleUnitOrder.Hold(BattleUnitEngagementMode.Automatic)`：原地保持自动职责，适合不能离开阵位的辅助单位。
- `BattleUnitOrder.MoveToPosition(destination, tolerance, engagement)`：移动策略可独立搭配交战策略。
- `BattleUnitOrder.FocusTarget(target, locomotion)`：指定目标，可自动接近或原地交战。

提交方式：

```csharp
BattleInputCommand.SetUnitOrder(
    unitId,
    BattleUnitOrder.MoveToPosition(destination, arrivalTolerance),
    BattleActionInterruptionMode.Interrupt);

BattleInputCommand.UseAbilityRequest(
    unitId,
    abilityIndex,
    targetUnitId);
```

旧输入 API 不保留兼容包装，迁移关系如下：

| 旧输入 | UnitOrder V2 |
| --- | --- |
| `Auto(unit)` | `SetUnitOrder(unit, BattleUnitOrder.Automatic(), policy)` |
| `Hold(unit)` | `SetUnitOrder(unit, BattleUnitOrder.Hold(), policy)` |
| `MoveToPosition(unit, destination)` | `SetUnitOrder(unit, BattleUnitOrder.MoveToPosition(destination, tolerance), policy)` |
| `FocusTarget(unit, target)` | `SetUnitOrder(unit, BattleUnitOrder.FocusTarget(target), policy)` |
| `UseAbility(unit, index, target)` | `UseAbilityRequest(unit, index, target)` |

`UnitRuntimeSnapshot.UnitOrder` 暴露 revision、order 与 `Active` / `Completed` 状态。Core 同时写：

- `UnitOrderAccepted`：有效的新 order 已成为权威状态。
- `UnitOrderCompleted`：有限目标 order 已完成；当前 `MoveToPosition` 到达和失效 focus 会完成一次。
- `UnitOrderRejected`：order 未成为权威状态；当前包含无效 focus。

这些事件用于规则投影、回放诊断和产品 reducer，不直接驱动动画，`VisualCommandDispatcher` 默认忽略它们。

### `TargetingSystem`

统一通过 `BattleUnitQuery` 选择候选：

- `Automatic` engagement 首次在警戒范围内选择最近敌人，距离平局按 `UnitId`。
- 合法目标离开警戒范围后仍保持粘性。
- 攻击范围外且允许移动时按单位到目标的中心距离累计接敌进展；能力射程变化只决定是否仍需接近，不改变进展基线。超时后短期排除旧目标并同 Tick 重选。
- 无合法目标时可以消费有效攻击者刺激。
- `FocusTarget` engagement 只尝试指定敌人，无效时不回退自动目标；目标后续失效会完成对应 order。
- 自动选敌前先解析存活 status 的 targeting override。`ForceSource` 只接受存活敌对 source；冲突按 priority 降序、source `UnitId` 升序、status id ordinal 排序。显式 `Disabled` engagement 不被 override 绕过。

目标、朝向与 action lock 分离：允许选中目标不等于允许转向。

### `MovementSystem`

读取 locomotion order、position/radius、team、effective stats、目标、action locks 和 `BattleConfig.LocalAvoidanceEnabled`：

- `AutomaticApproach` 配合自动或指定交战向接战范围移动。
- 敌方接战范围只按当前敌人适用的 `CurrentEnemyTarget` 能力解析：优先采用在本 Tick `AbilitySystem` 冷却递减后就绪、仍有次数、activation condition 成立且满足当前静态 LOS 的技能，否则回退到合法基础能力。`LowestHealthAlly` 与 `Self` 能力可以照常自动施放，但不扩大追敌停止距离。
- `MoveToPosition` 向确定性目标点移动。
- 没有战斗目标的自动接近可用全局最近敌人作为直线推进引导，但不写 `TargetComponent`。
- `MoveToPosition` 在本 Tick 实际提交的位置进入 arrival tolerance 后清理交战目标、标记完成并写一次 `UnitOrderCompleted`；若该 Tick 确实发生位移，`UnitMoved` 的序号必须先于完成事实。
- 默认关闭 LocalAvoidance，直接按 `UnitId` 提交 `PreferredStep`。
- 显式开启后才执行 overlap recovery、grid 邻居和 RVO-like 候选。

移动和距离计算使用 `BattleScalar` / `BattleVector2`。

### `AiDecisionSystem`

只更新 `Idle / Chase / Attack / Dead` brain state，不排 action、不结算 effect、不访问 Unity。`Attack` 使用与 `AbilitySystem` 相同的 `AutomaticAbilitySelector` 结果，并投影稍后同 Tick 会发生的一次 cooldown 递减，避免仅按无关技能距离误报或在实际施法 Tick 仍显示 `Chase`。

### `AbilitySystem`

每 Tick 先推进 cooldown，再按 engagement order 与 transient request 决策：

- `AbilitySystem` 只负责编排 cooldown、显式 request、自动选择入口和 action 排队，不再内嵌自动能力遍历规则。
- `AutomaticAbilitySelector` 负责 `Automatic` / 有效 `FocusTarget` 的确定性选择：按技能列表顺序检查可用技能，再回退基础能力；每个候选仍通过 `AbilityTargeting` 解析目标，是否允许移动不改变自动职责。
- `UseAbilityRequest` 只尝试指定 ability index 和 target，不回退自动技能，也不替换持久 order。
- 目标解析与显式校验统一经过 `AbilityTargeting`；`LowestHealthAlly` 只选择范围内受伤的存活友军，按 `CurrentHealth / effective MaxHealth` 最低者优先，比例相同时按 `UnitId`，全员满血时不产生目标。
- 每个候选在目标确定后求值 compiled `ActivationCondition`。条件可读取 source/target、状态、属性、距离与确定性 nearby-unit count；自动路径和显式 request 使用相同规则。
- `MaxUsesPerBattle = 0` 表示不限次数；正数在 spawn 时成为 `UsesRemaining`。冷却、目标、条件或动作锁校验失败都不消耗次数。
- 初始生成可为所有非基础技能声明统一的 `InitialSkillCooldownTicks`；spawn defensive copy 必须保留该值，基础能力不受影响。由于本系统每 Tick 先递减再选择，初始值 0 与 1 都会在 Tick 1 首次就绪。
- 允许开始时排 `BattleActionCommand.UseAbility`，不直接结算效果。

### `UnitActionExecutionSystem`

读取 active `UnitActionComponent`：

- action start 保存 ability、target、`StartedTick`、`ReleaseTick`、`EndTick`、`ReleasedFrameCount` 和 `BattleActionLocks`。
- 到期后复查 source ability、target 和 range。
- 按 frame `TickOffset`、`Order` 和原始顺序释放所有已到期 frame。
- 每个 frame 内按 effect 顺序排 command，并写一次 `AbilityReleased`。
- 到 `EndTick` 写 `AbilityEnded` 并清除 action。
- 同 Tick release/end 时先 release，再 end。

### `VictorySystem`

仅在 `BattleConfig.AutomaticVictoryEnabled` 开启时运行自动判胜。当前合同是：

- 至少一个单位存活。
- 所有存活单位只属于同一队伍。

没有存活单位不会产生获胜队伍。复杂目标、平局、多阶段或跨房间胜负应由消费项目编排，或在明确合同后扩展 Core。

## `BattleWorld` Flush

| Flush | 输入 | 结果 |
| --- | --- | --- |
| `FlushSpawnCombatantCommands` | `SpawnCombatantCommand` | `BattleSpawnResolver` 使用已验证的显式当前生命创建单位组件并写 `UnitSpawned` |
| `FlushSpawnProjectileCommands` | `SpawnProjectileCommand` | 创建 projectile、分配稳定 ID、写 `ProjectileSpawned` |
| `FlushActionCommands` | `BattleActionCommand.UseAbility` | 复查目标、condition 与 uses；原子消耗 cooldown/use、启动 action、写 `AbilityStarted` |
| `FlushEffectCommands` | `BattleEffectCommand` | 结算 primary effects、reaction effects、death check 和尾段 kill reaction |
| `ClearActiveStatuses` | active status | battle end 时按 owner/status 稳定顺序写 `StatusExpired`，移除状态并按基础属性夹紧生命 |
| `DestroyActiveProjectiles` | active projectile | battle end 时统一写销毁事实并排结构销毁 |
| `ApplyStructuralCommands` | destroy/add/remove | destroy 优先；同批对已销毁 entity 的后续 add/remove 被跳过 |

`FlushEffectCommands` 是完整 batch 边界：

1. drain 当前 primary effects。
2. drain reaction effects。
3. drain death checks 并写 `UnitDied`。
4. 处理 death 产生的 `AfterEnemyKilled` 尾段 reaction。
5. 再 drain 一次尾段 reaction 造成的 death checks。

某个队列被 drain 后新排入的同类命令留到下一次对应 flush。reaction effect 默认 suppress nested reaction，避免无限递归。

## Effect 统一链路

当前 effect 类型：

- `Damage`
- `Heal`
- `ApplyStatus`
- `SpawnProjectileEmitter`
- `AreaEffect`

统一链路：

```text
BattleEffectDefinition
  -> BattleEffectRuntimeDataFactory
  -> BattleEffectData
  -> BattleEffectCommandFactory
  -> BattleEffectCommand
  -> BattleEffectResolver
```

Ability effect frame、projectile impact、status reaction 和 area child effect 共用该链路。新增 effect 时必须扩展整条链路，不在单个入口增加私有结算分支。

`AreaEffect.MaxTargets = 0` 表示不限数量；正数会在按 `UnitId` 稳定排序后截断候选。Damage 先经过 source/target modifier，再由目标 status barrier 按 status 稳定顺序吸收；只有剩余的实际生命伤害会写 `DamageApplied` 并触发 damage reaction。每次吸收写 `DamageAbsorbed`，耗尽 barrier status 同批过期。

## 确定性与性能

- 规则数值使用 `BattleScalar` / `BattleVector2`。
- 系统候选使用稳定领域 ID 排序。
- `BattlePerformanceRecorder` 是可选诊断工具，不参与规则。
- 性能样本名称与 pipeline 阶段对应；改变阶段必须更新顺序测试。
- `SpatialQueryWorkspace`、projectile scratch 和系统 workspace 应在每场战斗复用，避免热路径分配。

## 文档维护

以下变化必须更新本文档：

- 新增、删除、重命名或重排 Core 系统。
- 修改 `BattleSimulationPhasePipeline`、victory checkpoint 或性能阶段名称。
- 修改任一 system 的输入、输出或关键语义。
- 修改 `BattleWorld` flush、effect batch、reaction 或 death check 顺序。
- 修改 unit facing、projectile direction/hit/lifecycle 或 Runtime/Unity 职责。
- 修改通用 Authoring 字段时，同时更新 [Authoring 与表现层](authoring-and-presentation.md)。
