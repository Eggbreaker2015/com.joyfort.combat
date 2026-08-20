# 快速接入

本文给出 `com.joyfort.combat` 的最小跨项目接入路径。框架只负责单场战斗事实；关卡、队伍、经济、存档、UI 和应用生命周期仍属于消费项目。

## 1. 固定版本安装

在消费项目的 `Packages/manifest.json` 中同时固定 FixedMathSharp 和 Combat tag：

```json
{
  "dependencies": {
    "com.mrdav30.fixedmathsharp.lean": "https://github.com/mrdav30/FixedMathSharp-Unity.git?path=/com.mrdav30.fixedmathsharp.lean#v5.0.1",
    "com.joyfort.combat": "https://github.com/Eggbreaker2015/com.joyfort.combat.git#v0.4.0"
  }
}
```

生产项目不要跟随 `main`。升级时先查看 `CHANGELOG.md`，修改 tag 后运行消费项目自己的编译、Combat tests 和集成测试。

## 2. 创建通用内容

在消费项目的 `Assets` 下通过 `Create > Combat` 创建：

1. `Ability Config`
2. `Combatant Config`
3. `Battle Scenario`

根据玩法需要再创建 status、projectile、emitter、area effect 或 spatial map。具体内容资产不要放回包目录。

提交内容前运行 `Combat > Authoring > Validate All Battle Assets`。完整字段和转换规则见 [Authoring 与表现层](authoring-and-presentation.md)。

## 3. 最小无显示运行

用 `BattleAuthoringConverter` 把 Unity authoring graph 一次性转换为纯 Core 配置，然后由 `BattleInstance` 推进固定 Tick：

```csharp
using System;
using Combat.Core.Battle;
using Combat.Runtime.Runner;
using Combat.Unity.Authoring;

public static class HeadlessBattleSession
{
    public static BattleResult Run(BattleScenarioAsset scenarioAsset)
    {
        BattleConfig config =
            BattleAuthoringConverter.BuildBattleConfig(scenarioAsset);
        var battle = new BattleInstance(config);

        ConsumeImmediately(battle.InitialOutput);
        while (!battle.IsFinished
            && battle.CurrentTick.Value < battle.MaxTicks)
        {
            BattleStepOutput output =
                battle.TickOnce(BattleInputFrame.Empty);
            ConsumeImmediately(output);
        }

        return battle.Result;
    }

    private static void ConsumeImmediately(BattleStepOutput output)
    {
        for (var i = 0; i < output.Events.Count; i++)
        {
            Console.WriteLine(output.Events[i].Type);
        }
    }
}
```

真实项目通常由 application Tick host 每次调用一次 `TickOnce(inputFrame)`，而不是在一帧内跑完整场。暂停、倍速和跨战斗生命周期由消费项目决定。

## 4. 事件和快照所有权

`InitialOutput.Events` 与每次 `BattleStepOutput.Events` 都是 simulation event buffer 的同步视图。下一次会清空或替换缓冲区的操作前必须完成以下之一：

- 当场消费完毕。
- 复制到消费项目拥有的数组或只读集合，再跨层传递、缓存或回放。

需要在复制事件后才提交日志诊断时，使用 `CreateWithDeferredInitialDiagnostics`、`TickOnceWithDeferredDiagnostics`、`ApplyStatusWithDeferredDiagnostics` 或 `HealUnitWithDeferredDiagnostics`，完成复制后调用幂等的 `CommitCurrentDiagnostics()`。

只读运行状态直接来自 `BattleInstance`：

- `CurrentTick`
- `SecondsPerTick`
- `MaxTicks`
- `IsFinished`
- `Result`
- `TryGetUnitRuntimeSnapshot(...)`

`BattleInstance` 实现 `IBattleRuntimeSnapshotSource`，可以直接交给 observer 或 viewport。不要让 application、UI 或存档层访问 `BattleSimulation`、`BattleWorld`、`EntityId` 或 component storage。

## 5. 选择集成 seam

简单工具或测试可以直接组合 `BattleInstance`。正式游戏建议在 application 层定义自己的窄 gateway：

- 输入是项目允许的 command 或 `BattleInputFrame`。
- 输出是消费项目拥有的事件副本、`BattleResult` 和只读 snapshot。
- diagnostics 失败与规则事实复制分开处理。
- gateway 不暴露 Core ECS 实现，也不引用 Unity 显示对象。

表现层按需组合 `BattlePresentationBridge -> VisualPresentationScheduler -> ICombatViewPort`。Runtime/Unity 只消费 Core 事实，不决定命中、伤害、死亡或胜负。

## 6. 测试包

需要运行随包测试时，在 `Packages/manifest.json` 加入：

```json
{
  "testables": [
    "com.joyfort.combat"
  ]
}
```

运行 `Combat.Tests` EditMode tests。Tuanjie 命令行测试不要传 `-quit`。

## 从旧版本迁移

### `v0.3.x -> v0.4.0`

`BattleInstance.Simulation` 已移除：

| 旧调用 | 新调用 |
| --- | --- |
| `instance.Simulation.CurrentTick` | `instance.CurrentTick` |
| `instance.Simulation.SecondsPerTick` | `instance.SecondsPerTick` |
| `instance.Simulation.MaxTicks` | `instance.MaxTicks` |
| `instance.Simulation.IsFinished` | `instance.IsFinished` |
| initial `instance.Simulation.Events` | `instance.InitialOutput.Events` |
| `instance.Simulation.Step(inputFrame)` then read `Events` | `BattleStepOutput output = instance.TickOnce(inputFrame)` |
| `instance.Simulation.SpawnCombatant(spawn)` | `instance.SpawnCombatant(spawn)` |
| `instance.Simulation.ApplyStatus(...)` | `instance.ApplyStatus(..., out BattleStepOutput output)` |
| `instance.Simulation.HealUnit(...)` | `instance.HealUnit(..., out BattleStepOutput output)` |
| `instance.Simulation.TryGetUnitRuntimeSnapshot(...)` | `instance.TryGetUnitRuntimeSnapshot(...)` |

需要先复制事件再提交 diagnostics 时，改用对应的 `*WithDeferredDiagnostics` 方法并在复制后调用 `CommitCurrentDiagnostics()`。如果上层确实需要完整 Core simulation API，应显式组合 `BattleSimulation`，不要再从 Runtime 的 `BattleInstance` 穿透取得。

### `v0.1.5 -> v0.4.0`

`InitialCombatantSpawn` 的公开构造函数已替换为能明确表达生命值语义的 factory：

| 旧调用 | 新调用 |
| --- | --- |
| `new InitialCombatantSpawn(teamId, definition, position)` | `InitialCombatantSpawn.AtFullHealth(teamId, definition, position)` |
| 恢复持久化的当前生命值 | `InitialCombatantSpawn.WithCurrentHealth(teamId, definition, position, currentHealth)` |

两个 factory 都可以通过可选的 `initialSkillCooldownTicks` 设置初始技能冷却。该升级还跨越 `0.2.0` 的 UnitOrder V2 和 `0.3.0` 的 condition/use-limit/barrier/targeting contract；按 `CHANGELOG.md` 顺序完成原子迁移，不要为旧输入 factory 添加长期兼容 shim。
