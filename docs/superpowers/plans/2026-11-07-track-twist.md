# Track Twist Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Rails, track bed and trains tilt together on twisted track, with no visible height steps at nodes.

**Architecture:** A small shared `TwistMath` holds the sign convention. `NcStretchSystem` handles lane heights in the Modification phases. `NcBankingSystem` and a new `NcVehicleBankingSystem` apply roll in the Rendering phase only.

**Tech Stack:** C#, Unity ECS, Cities: Skylines II 1.6.2f1 modding toolchain. Decompile: `C:\Users\aaron\Documents\CSVersion 1.6.2\Game`.

**Spec:** `docs/superpowers/specs/2026-11-07-track-twist-design.md`

## Global Constraints

- Visual only: never write simulation `Transform`, `TransformFrame`, speed or pathfinding data.
- Trains and trams only. Cars are out of scope.
- `NcTwist` keeps its save format.
- Positive twist means the left side rises, in the edge's own direction, at both ends.
- There is no test project and rendering cannot be unit tested. Each task's check is a clean build plus the named in-game scenario from the spec. The user runs in-game scenarios unless the game is attached through the debug tools.
- Build: `dotnet build NodeController/NodeController.csproj` from the repo root. Expected: `Build succeeded` with no new errors.
- Work on branch `feature/track-twist`. The working tree already has unrelated uncommitted changes: stage only the files each task names, and leave `Library/ilpp.pid`, `bin/` and `obj/` alone. If a named file already has uncommitted user changes, ask before committing it.

## Review Focus

1. Twist reset while a train is on the edge: the train and rails return to flat with no leftover roll. Pinned in Task 5, step 3.
2. Clones from `PatchCompositionLanes` after save and reload: lanes still resolve and no clones pile up. Pinned in Task 2, step 3.
3. Bulldozing or splitting a twisted edge under a train: no exceptions, because lane entities may no longer exist. Pinned in Task 5, step 1.
4. A node where only one connected edge is twisted: only lanes meeting that edge move. Pinned in Task 3, step 3.
5. Reversed trains: the lean direction follows the track, not the direction of travel. Pinned in Task 5, step 3.

---

### Task 1: `TwistMath` and corridor sign

**Files:**
- Create: `NodeController/Domain/Common/TwistMath.cs`
- Modify: `NodeController/Main/Tools/NodeControllerTool.Operations.cs:304-322` and `:380`

**Interfaces:**
- Produces, as `public static class TwistMath` in `NodeController.Domain.Common`:
  - `float Sample(NcTwist twist, float t)`: `lerp(MStartTwist, MEndTwist, t)`, degrees.
  - `float LateralHeight(float lateral, float degrees)`: `lateral * tan(radians(degrees))`, with `lateral` positive to the left.
  - `float ToEdgeDirection(float degrees, bool sameDirection)`: negates when `sameDirection` is false.

- [ ] **Step 1: Create the branch and add `TwistMath`**

- [ ] **Step 2: Read `SetCorridorValues` and `ReadCorridorEndValue`, then decide the sign rule**

`SetCorridorBetweenIntersections` already negates its value at line 380, and shift shares this helper. Work out from these helpers what the current twist values mean at each node. Twist must end up uniform in world terms along the corridor, whichever way each edge was drawn. Compare `Edge.m_Start` with the corridor walking direction to get `sameDirection`.

- [ ] **Step 3: Apply the conversion through the twist setter and getter lambdas only**

The three twist operations at lines 304-322 pass direction-aware lambdas, or a twist-only overload of the helpers. Behaviour for shift must not change.

- [ ] **Step 4: Build, then run spec scenario 3**

Expected: a corridor containing an edge drawn in the opposite direction banks one way. Shift corridor buttons behave as before.

- [ ] **Step 5: Commit** `feat: add TwistMath and keep corridor twist consistent across edge directions`

### Task 2: `NcStretchSystem` lane and composition cleanup

**Files:**
- Modify: `NodeController/Main/Systems/NCStretchSystem.cs:114-136`, `:160-272`
- Modify: `NodeController/Domain/Components/NC_CompositionOverride.cs`, only if a non-saved way to record the applied twist isn't available

**Interfaces:**
- Consumes: `TwistMath.LateralHeight`.

- [ ] **Step 1: Use `TwistMath.LateralHeight` for edge lane heights at lines 114-136**

Output must be numerically unchanged.

- [ ] **Step 2: Fix the composition lane sign at lines 204 and 246**

Run spec scenario 1 first. If the rails tilt against the bed, use `l.m_Position.y = TwistMath.LateralHeight(-l.m_Position.x, degrees)`. If they already match, leave the sign and record why in the commit message.

- [ ] **Step 3: Reuse clones when the twist hasn't changed**

Skip destroy and re-instantiate when the clone already reflects the current twist, by comparing the clone's lane `y` values against the expected ones. This needs no save format change, so the optional file above stays untouched unless that comparison proves unworkable. Check Review Focus 2: save and reload twice and confirm with an entity count that clones don't pile up and lanes still resolve.

- [ ] **Step 4: Build, then run spec scenario 1**

Expected: bed and rail heights tilt the same way.

- [ ] **Step 5: Commit** `fix: align composition lane twist with geometry and stop re-cloning compositions`

### Task 3: Junction lane heights

**Files:**
- Modify: `NodeController/Main/Systems/NCStretchSystem.cs`

**Interfaces:**
- Consumes: the edge lane adjustment from Task 2.
- Produces: `private void AlignNodeLanes(Entity edge, Entity node, bool isStart)`, called for each twisted end after the edge lanes are adjusted.

- [ ] **Step 1: Choose the matching method**

Compare `Lane.m_StartNode`/`m_EndNode` of the node lane and the edge lane. Use `PathNode` equality if they match at shared ends, as this is the more reliable option. Otherwise use endpoint distance under 0.1 m on the pre-adjustment positions.

- [ ] **Step 2: Implement `AlignNodeLanes`**

For each `TrackLane` in the node's `SubLane` buffer that meets an adjusted edge lane, move that end by the edge lane's delta and its adjacent control point by the same delta. Leave the node lane's other end to its own connected edge.

- [ ] **Step 3: Confirm the update order**

Node lanes must be regenerated before this runs, and a node whose edge is `Updated` must be processed even if the node's own lanes changed in the same frame. Check Review Focus 4: with one twisted edge at a node, lanes meeting the other edges don't move.

- [ ] **Step 4: Build, then run spec scenario 4**

Expected: no height step at the junction, and trains don't jump.

- [ ] **Step 5: Commit** `feat: align junction track lanes with twisted edges`

### Task 4: Per-instance rail roll

**Files:**
- Modify: `NodeController/Main/Systems/NCBankingSystem.cs:61-106`

**Interfaces:**
- Consumes: `TwistMath.Sample`.

- [ ] **Step 1: Find each instance's position along its lane**

`BatchDataSystem.cs` around line 1185 cuts a lane into clips using `int5 / clipCount`. Determine how an instance maps to its clip, and use the clip's midpoint as `t`. If the mapping can't be recovered, use the nearest point on the lane curve to the instance's `c3` position.

- [ ] **Step 2: Replace the average at line 75 with `TwistMath.Sample` per instance**

Keep `ApplyRollFromForward`. Skip the rewrite when the twist is 0 at both ends.

- [ ] **Step 3: Include node track lanes**

Query nodes connected to a twisted edge. Each node lane takes the twist at its edge end, and blends across the lane when both ends meet twisted edges. Convert edge twist to the lane's direction with `TwistMath.ToEdgeDirection`.

- [ ] **Step 4: Build, then run spec scenarios 2 and 4**

Expected: rails ease through a transition, within the instance limit in the spec, and rails through a junction carry roll.

- [ ] **Step 5: Commit** `feat: sample rail roll per lane instance and include junction lanes`

### Task 5: Train lean

**Files:**
- Create: `NodeController/Main/Systems/NCVehicleBankingSystem.cs`
- Modify: `NodeController/Mod.cs:64`

**Interfaces:**
- Consumes: `TwistMath.Sample`, `TwistMath.ToEdgeDirection`.
- Produces: `public partial class NcVehicleBankingSystem : GameSystemBase`, registered with `updateSystem.UpdateAfter<NcVehicleBankingSystem, ObjectInterpolateSystem>(SystemUpdatePhase.Rendering)`. `BatchDataSystem` is registered later in that phase, but a mod's system is added after vanilla ones, so check where this lands: see step 2.

- [ ] **Step 1: Implement the lane-to-twist lookup**

Query entities with `Train` and `InterpolatedTransform`, excluding `Deleted` and `Temp`. Read lanes from `TrainCurrentLane` or the current `TrainBogieFrame`. For each lane, use `Owner` to reach the edge, and return 0 if any entity doesn't exist or has no `NcTwist`. This covers Review Focus 3. Get `t` for each bogie from the nearest point on the lane curve, and average front and rear.

- [ ] **Step 2: Confirm ordering, then apply the roll**

Verify with the lifecycle reference that this system runs before `BatchDataSystem`, and complete `ObjectInterpolateSystem`'s job dependency before writing. Rebuild rotation as `LookRotationSafe(forward, up)` then roll around forward, so nothing accumulates. Offset position so the carriage pivots at rail height. Add `BatchesUpdated` only if testing shows it's required for stationary trains.

- [ ] **Step 3: Build, then test a train in-game**

Run spec scenarios 1, 2 and 5. Check Review Focus 1 by resetting twist with a train on the edge, and Review Focus 5 by comparing a reversed train with a forward one on the same curve: both lean the same way. Inspect bogies and pantographs at close range.

- [ ] **Step 4: Commit** `feat: lean trains with track twist`

### Task 6: Final verification

- [ ] **Step 1: Run all six spec scenarios on a saved city, including save, reload and reset**

- [ ] **Step 2: Check `Modding.log` and `Player.log` for exceptions from `NodeController`**

Expected: none.

- [ ] **Step 3: Record any visible pantograph or wire gap**

Only change wires if there's a visible gap, as a separate approved change.
