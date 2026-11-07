# Track Twist (Canting) Design

Baseline: Cities: Skylines II 1.6.2f1. Findings come from reading the decompile; none have been tested in-game.

## Goal

Rails, track bed and trains tilt together on twisted track, with no visible height steps at nodes.

## Decisions

- Visual only: no change to train speed, pathfinding or simulation transforms.
- Trains and trams are in scope. Cars are not.
- `NcTwist` keeps its save format, so existing saves keep working.
- Sign convention: positive twist means the left side rises, relative to the edge's own direction, at both ends.

## Units

### `TwistMath` (new, `Domain/Common`)

Single home for the convention.

- `Sample(NcTwist twist, float t)` returns `lerp(MStartTwist, MEndTwist, t)` in degrees.
- `LateralHeight(float lateral, float degrees)` returns `lateral * tan(radians(degrees))`, with `lateral` positive to the left.
- `ToEdgeDirection(float degrees, bool sameDirection)` negates the value when two edges run in opposite directions.

### Corridor sign fix (`NodeControllerTool.Operations.cs`)

`CalculateTwistByNearby`, `CalculateTwistByIntersections` and `SetTwistBetweenIntersections` convert values with `ToEdgeDirection` when copying twist across a node, so a corridor banks one way. Single-end panel edits are unchanged. Other corridor values, such as shift, are unchanged by this work.

### `NcStretchSystem`

- Composition lanes: `NCStretchSystem.cs:204` and `:246` set `y = x * slope`. Confirm the sign of composition `x` with the even-bank scenario, then make it match the geometry through `TwistMath`.
- Reuse the existing clone in `PatchCompositionLanes` when the twist has not changed, instead of destroying and re-instantiating it on every update.
- Edge lane height calculations use `TwistMath`.

### Junction lanes (new step in `NcStretchSystem`)

After edge lanes are adjusted, for each twisted end, find the track lanes owned by that end's node. A node lane end that meets an adjusted edge lane moves to that lane's height, with its adjacent control point moved by the same delta. Lanes meet where their endpoints coincide; the implementation plan confirms whether `Lane` path nodes can identify this more reliably than position.

### `NcBankingSystem`

Replace the per-edge average at `NCBankingSystem.cs:75`.

- Each drawn lane instance gets a roll from `TwistMath.Sample`, using its position along the owning edge.
- Node track lanes are included, taking roll from the twist of the connected edge ends.
- `ApplyRollFromForward` stays, because rebuilding from forward cannot accumulate roll.

### `NcVehicleBankingSystem` (new, `Main/Systems`)

Registered in the Rendering phase after `ObjectInterpolateSystem` and before `BatchDataSystem`.

For each train carriage with an `InterpolatedTransform`:

1. Read the front and rear lanes from `TrainBogieFrame`.
2. Sample twist at each lane position and average the two. Lanes with no twist contribute 0.
3. Rebuild the rotation from forward, world-up and roll, so a stationary train does not accumulate roll.
4. Offset the position so the carriage pivots at rail height rather than around its origin.

Complete the interpolation job's dependencies before writing. The simulation `Transform` and `TransformFrame` are not touched.

## Known limits

- A lane instance has one transform, so roll changes between instances, not within one. Long lanes in a transition may show small steps. Changing how lanes are drawn is out of scope.
- Bogies are calculated in the carriage frame before this system runs, so they tilt with the body.
- Pantographs tilt with the carriage while their height comes from the unrolled pose. At 6 degrees and about 5 m, the head shifts about 0.5 m sideways. Wires change only if testing shows a visible gap.

## Testing

Automated tests do not cover rendering, so verification is a successful build plus these in-game scenarios:

1. Bank one edge evenly: bed, rails and train tilt the same way.
2. Run a 0 to 6 degree transition: rails and train ease through it.
3. Bank a corridor containing an edge drawn in the opposite direction: it banks one way.
4. Twist through a junction with off-centre tracks: no height step, and trains do not jump.
5. Stop a train on banked track: its roll stays steady.
6. Save and reload, then reset the twist: everything returns to vanilla.
