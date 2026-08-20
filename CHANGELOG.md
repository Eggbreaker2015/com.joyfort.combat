# Changelog

## [Unreleased]

## [0.4.0] - 2026-08-20

### Added

- Added refresh-only, strongest-wins, and additive capped-barrier status policies alongside stack-and-refresh.
- Added root/stun control locks, post-control protection, deterministic `StatusResisted` facts, and optional incremental control resistance profiles.
- Added Unity authoring, conversion, validation, runtime logging, and Core regression coverage for the new status/control contracts.
- Added explicit `LockedTarget` and `WorldTrajectory` projectile categories across Core payloads/components/events, Runtime snapshots, Unity authoring, validation, and presentation.
- Added deterministic locked-target homing that ignores intervening units, resolves only against the original target, and falls back to the last valid target position without impact effects.
- Added deterministic Circle/Aabb static blocking queries, initial ability LOS modes, final unit movement clipping, and world-projectile wall collision with explicit wall-ignore authoring.
- Added per-spawn initial skill cooldown authoring and deterministic Core propagation without delaying basic abilities.
- Added `MaxUsesPerBattle` and current `UsesRemaining` to immutable ability runtime snapshots for read-only HUD and observer consumers.
- Added read-only `CurrentTick`, `SecondsPerTick`, `MaxTicks`, `IsFinished`, and `IBattleRuntimeSnapshotSource` access directly on `BattleInstance`.

### Changed

- Periodic status damage now scales linearly with the current stack count.
- Barrier statuses use a shared additive pool capped by a configured percentage of effective maximum health.
- Existing projectile assets default to `WorldTrajectory`; locked-target projectiles require `Single + TargetDirection + DestroyOnFirstHit`.
- `BattleConfig.SpatialMap` is now consumed by Battle Core. Blocking entries use stable-id tie breaks and bilateral category/mask filtering; phase and flush order are unchanged.
- Scenario validation now rejects negative or non-finite initial skill cooldowns with an exact spawn property path.
- Removed the public `BattleInstance.Simulation` implementation leak. Consumers now read battle state and unit runtime snapshots directly from `BattleInstance`.

### Migration

- Replace `instance.Simulation.CurrentTick`, `SecondsPerTick`, `MaxTicks`, and `IsFinished` with the same properties on `instance`.
- Replace initial `instance.Simulation.Events` with `instance.InitialOutput.Events`; replace `Simulation.Step(inputFrame)` plus `Events` reads with the `BattleStepOutput` returned by `instance.TickOnce(inputFrame)`.
- Replace `Simulation.SpawnCombatant`, `ApplyStatus`, and `HealUnit` calls with the corresponding `BattleInstance` methods; deferred-diagnostics variants preserve copy-before-log integrations.
- Replace `instance.Simulation.TryGetUnitRuntimeSnapshot(...)` with `instance.TryGetUnitRuntimeSnapshot(...)`, or depend on `IBattleRuntimeSnapshotSource`.
- Replace `new InitialCombatantSpawn(teamId, definition, position)` from `v0.1.5` with `InitialCombatantSpawn.AtFullHealth(...)`; use `WithCurrentHealth(...)` when restoring persisted health.
- This is the first standalone tag after `v0.1.5`; it includes the `0.2.0` and `0.3.0` breaking migrations recorded below.

## [0.3.0] - 2026-07-31

### Added

- Added compiled ability activation conditions, deterministic nearby-unit-count operands, and optional per-battle ability use limits.
- Added stable `AreaEffect` target caps.
- Added status-backed barrier capacity, authoritative absorption, `DamageAbsorbed` facts, and typed barrier presentation commands.
- Added status targeting overrides with deterministic priority and source tie-breaking, enabling reusable taunt behavior.

### Changed

- Battle completion now clears all active statuses and projectiles before emitting the final `BattleEnded` fact; terminal snapshots therefore expose normalized base stats and no temporary statuses.
- Ability activation conditions and remaining uses are revalidated at action start; a use is consumed atomically only after the action starts successfully.
- Damage modifiers now resolve before barriers, and damage reactions run only when health damage remains after absorption.
- Extended Unity authoring, conversion, validation, and graph collection for the new ability, area, barrier, targeting, and condition fields.
- Migrated package authoring assets, tests, and documentation atomically to the new contracts.

### Notes

- Defaults preserve existing content: empty activation conditions are true, `MaxUsesPerBattle = 0` is unlimited, `MaxTargets = 0` is unlimited, and statuses have no barrier or targeting override unless explicitly configured.
- Existing consumers must apply the migration sections before adopting this version; no legacy compatibility shim is included.

## [0.2.0] - 2026-07-30

### Changed

- Replaced the single-slot `BattleIntent` model with persistent `BattleUnitOrder` and transient `UseAbilityRequest` inputs.
- Split unit control into independent locomotion and engagement policies, allowing combinations such as hold position while continuing automatic support duties.
- Added explicit action interruption policy to `SetUnitOrder`.
- Added per-unit order revisions and `Active` / `Completed` lifecycle state to runtime snapshots.
- Added `UnitOrderAccepted`, `UnitOrderCompleted`, and `UnitOrderRejected` rule facts.
- Made equivalent active orders idempotent and rejected duplicate persistent-control or ability-request commands for the same unit in one input frame.
- Kept order idempotency independent from garrison lifecycle, so an equivalent `Hold` order deploys a garrisoned unit without changing its order revision.
- Cleared engagement targets when finite movement orders complete and ordered same-Tick movement facts before `UnitOrderCompleted`.
- Retained the final order on dead units so terminal runtime snapshots remain complete until entity destruction.
- Changed `LowestHealthAlly` targeting to ignore full-health allies and choose the wounded ally with the lowest effective health percentage, using `UnitId` as the deterministic tie-break.
- Extracted automatic skill-first/basic-ability fallback selection from `AbilitySystem` into the internal `AutomaticAbilitySelector` policy boundary without changing authoring order or tick semantics.
- Removed the legacy `Auto`, `Hold`, `MoveToPosition`, `FocusTarget`, and `UseAbility` input factories. Consumers must migrate atomically to UnitOrder V2.

### Notes

- Existing consumers must migrate atomically to UnitOrder V2; no legacy input factory compatibility shim is included.
