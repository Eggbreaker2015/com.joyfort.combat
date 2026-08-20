# Joyfort Combat Framework 文档

本目录是 `com.joyfort.combat` 随 UPM 包发布的跨项目架构文档。内容只描述包内 `Combat.*` 程序集、公开集成边界和通用 Authoring，不依赖任何具体玩法、UI、依赖注入容器或消费项目目录。

## 阅读路径

第一次接入建议按以下顺序阅读：

1. [快速接入](getting-started.md)
2. [架构总览](architecture-overview.md)
3. [Combat 系统参考](combat-systems-reference.md)
4. [Authoring 与表现层](authoring-and-presentation.md)
5. 按功能进入 [Spatial 碰撞系统](spatial-collision-system-guide.md)、[Status 系统](status-system-reference.md) 或 [Battle Condition](battle-condition-reference.md)

## 文档职责

| 文档 | 负责内容 |
| --- | --- |
| [快速接入](getting-started.md) | 固定版本安装、最小 headless 运行、事件所有权、application gateway 和版本迁移 |
| [架构总览](architecture-overview.md) | 分层、依赖方向、运行入口、事件边界、扩展原则与已知限制 |
| [Combat 系统参考](combat-systems-reference.md) | `BattleSimulation.Step()` 顺序、系统输入输出、victory checkpoint 和 `BattleWorld` flush |
| [Authoring 与表现层](authoring-and-presentation.md) | Unity/Tuanjie asset 转换、校验、Runtime 显示桥、`BattleEvent` 到 `VisualCommand` 映射 |
| [Spatial 碰撞系统](spatial-collision-system-guide.md) | 固定点几何、过滤、稳定排序、uniform grid、projectile 连续碰撞和静态空间地图边界 |
| [Status 系统](status-system-reference.md) | 生命周期、叠层、modifier、trigger、reaction 与 authoring |
| [Battle Condition](battle-condition-reference.md) | compiled condition program、operand/filter、求值上下文与扩展合同 |

## 真相来源与维护

- 当前包版本为 `0.4.0`。输入边界使用持久 `BattleUnitOrder` 与 transient `UseAbilityRequest`；能力层支持 compiled activation condition、每战次数、范围目标上限、status barrier/targeting override，以及锁定目标/世界轨迹两类 projectile。`BattleInstance` 是不暴露 Core simulation 实现的 Runtime 入口。迁移说明见 [快速接入](getting-started.md#从旧版本迁移)和 [Combat 系统参考](combat-systems-reference.md#unitorder-v2-输入合同)。
- 当前版本源码和包内测试是最终真相来源。
- 本目录描述发布包本身；消费项目的关卡流程、队伍编排、经济、奖励、UI 和场景生命周期应记录在消费项目文档中。
- 修改 Core 系统、Tick 顺序、flush、显示映射、Authoring schema、Spatial、Status 或 Condition 合同时，必须同步更新对应包内文档。
- `UnitOrderAccepted`、`UnitOrderCompleted` 与 `UnitOrderRejected` 是规则/诊断事实，默认不映射为 `VisualCommand`；消费项目可以据此投影 HUD 或产品状态。
- `StatusResisted` 是控制保护拒绝新 `Controlled` 状态的规则/诊断事实；默认不映射为 `VisualCommand`，但会进入 Runtime 日志。
- `Documentation~` 使用 Unity Package Manager 的隐藏文档目录约定，不需要也不应生成 `.meta` 文件。

## 测试

在消费项目的 `Packages/manifest.json` 中加入：

```json
{
  "testables": [
    "com.joyfort.combat"
  ]
}
```

然后运行 `Combat.Tests` EditMode tests。Tuanjie 命令行运行 EditMode tests 时不要传 `-quit`。
