---
description: "Use when writing, modifying, or reviewing C# systems, components, tools, UI bindings, or utilities for the NodeController mod. Covers ECS architecture, naming conventions, formatting, logging, and project structure."
applyTo: "**/*.cs, **/*.ts, **/*.tsx"
---

# NodeController - GitHub Copilot Instructions

## Project Overview

This is **NodeController**, a Cities: Skylines 2 mod that lets players modify node geometry — adjusting segment end offsets, angles, and curve control points on road networks.
The mod uses the CS2 modding SDK with Unity ECS (Entity Component System) architecture.

## Technology Stack

- **Framework**: .NET Framework 4.8
- **Language**: C# 9.0
- **Game Engine**: Unity (via Cities: Skylines 2 SDK)
- **Architecture**: Unity ECS (Entity Component System)
- **UI**: Colossal UI with TypeScript/React frontend in `UI/` folder

## Code Style Guidelines

### Namespace & Using Statements

- **No region wrappers** around using directives — flat grouped list
- Group by origin in this order: `System.*`, `Game.*`, `Colossal.*`, `Unity.*`, then project namespaces
- Place namespace opening brace on the **same line** as the declaration

```csharp
namespace NodeController.Main.Systems {
    using System.Collections.Generic;
    using Game.Common;
    using Colossal.Entities;
    using Unity.Entities;
    using NodeController.Domain;

    public class MySystem : GameSystemBase { }
}
```

### Naming Conventions

- **ECS Components**: Prefix with `NC_` (e.g., `NC_Eligible`, `NC_Handle`, `NC_Selected`, `NC_Highlighted`)
- **Private fields**: Use `m_` prefix (e.g., `m_Log`, `m_Prefab`, `m_ToolSystem`)
- **Constants**: Use `k` prefix for named constants (e.g., `kToggleToolActionName`, `kNodesQuery`)
- **Public properties**: PascalCase (e.g., `SelectedNode`, `StyleType`, `ShowNodes`)
- **System classes**: `*System` suffix; Tool classes: `*Tool` suffix; Data classes: `*Data` suffix

### Formatting

- **Indentation**: Tabs (not spaces) for C# files
- **Braces**: Opening brace on same line for namespaces and all types; **new line** for method bodies
- **Expression-body members**: Use `=>` for simple single-expression getters/setters

```csharp
public NodeStyleType StyleType
{
	get => Style?.Type ?? NodeStyleType.Custom;
	set => Style = NodeStyle.Create(value, this);
}

public Entity SelectedNode => selectedNode;
```

- **No forced alignment** of variable declarations or assignments

### Documentation

- Use XML documentation comments (`///`) for public-facing APIs and ECS components
- Use `<summary>` tags for classes and non-obvious methods
- Do **not** add XML docs to private helpers or straightforward property accessors

### ECS Patterns

- Systems inherit from `GameSystemBase` (or a project-specific base when one exists)
- Components are `public struct NC_* : IComponentData` — tag components have no fields
- Use `EntityManager.CreateEntity()` / `EntityManager.AddComponentData()` for entity lifecycle
- Query entities with `EntityQuery` cached in `OnCreate()`

```csharp
public struct NC_Eligible : IComponentData { }

public struct NC_Handle : IComponentData {
	public HandleTypeFlags TypeFlags;
	public float Radius;
	public bool HasAllFlags(HandleTypeFlags flags) =>
		(TypeFlags & flags) == flags;
}
```

```csharp
public partial class MySystem : GameSystemBase
{
	private PrefixedLogger m_Log;

	protected override void OnCreate()
	{
		base.OnCreate();
		m_Log = new PrefixedLogger(nameof(MySystem));
	}

	protected override void OnUpdate()
	{
		// system logic
	}
}
```

#### Partial Class Splits

Split large systems into partial classes using this naming pattern:

| File | Contents |
|------|----------|
| `SystemName.cs` | Fields, `OnCreate`, `OnUpdate` — main entry point |
| `SystemName.Handlers.cs` | Binding/trigger handler methods |
| `SystemName.Helpers.cs` | Internal helper methods |
| `SystemName.Jobs.cs` | Job struct definitions |
| `SystemName.JobMethods.cs` | Job scheduling methods |

### Logging

- Use `PrefixedLogger` (in `Extensions/`) for per-system logging — **not** `Mod.log` directly
- Initialize in the field declaration or `OnCreate()`:

```csharp
private PrefixedLogger m_Log = new PrefixedLogger(nameof(MySystem));
// or in OnCreate():
m_Log = new PrefixedLogger(nameof(MySystem));
```

- Use appropriate log levels via the instance: `m_Log.Info(...)`, `m_Log.Debug(...)`, `m_Log.Warn(...)`, `m_Log.Error(...)`
- The root `Mod.log` (`ILog`) is only used inside `PrefixedLogger` itself and `Mod.cs`

## Project Structure

```
NodeController/
├── Mod.cs                     # IMod entry point — static logger, settings, action proxies
├── Setting.cs                 # ModSetting subclass — UI settings and keybindings
├── Domain/
│   ├── Common/                # Data classes (NodeData, SegmentEndData, trajectories, enums)
│   └── Components/            # ECS struct components (NC_*.cs)
├── Extensions/                # Utilities (PrefixedLogger, ExtendedUISystemBase, math helpers)
├── Main/
│   ├── Helpers/               # Managers (NodeControllerManager, Snapshots)
│   ├── Systems/               # ECS systems (input, tooltip, marking-hide)
│   ├── Tools/                 # Tool systems and tool modes
│   │   └── ToolModes/
│   ├── Rendering/             # Overlay rendering systems
│   └── UISystems/             # UI binding systems (NCUISystem + partials)
└── UI/                        # TypeScript/React frontend
    ├── src/bindings.ts        # Binding definitions matching C# side
    ├── src/index.tsx          # App entry point
    └── src/mods/              # React components
```

## Important Classes

| Class | Role |
|-------|------|
| `Mod` | Main mod entry point implementing `IMod`; hosts `Mod.log` and `Mod.Settings` |
| `NodeControllerTool` | Primary tool system — mode state machine, handle entity lifecycle |
| `NodeControllerManager` | Transient manager; caches `NodeData`, tracks original segment values |
| `NodeData` | Per-node modification state; computes `BezierTrajectory` for each segment end |
| `SegmentEndData` | Per-segment-end deltas; stores endpoint and control-point offsets |
| `NCUISystem` | Exposes tool state to the React UI via value bindings and triggers |
| `NodeControllerInputSystem` | Reads game input and forwards actions to the tool |
| `NodeMarkingHideSystem` | Hides crosswalk markings by writing data to ECS entities |
| `PrefixedLogger` | Logging wrapper — prepends `[ClassName]` prefix to all messages |

## Tool Mode Architecture

Tool modes live in `Main/Tools/ToolModes/`. All modes inherit from the abstract `NodeControllerToolMode` base class.

### Base Class Contract

```csharp
public abstract class NodeControllerToolMode
{
    public abstract ToolModeType Type { get; }
    public virtual bool ShowPanel => true;

    // Injected by tool on registration
    protected NodeControllerTool Tool { get; private set; }
    protected NodeControllerManager Manager => Tool.Manager;
    protected EntityManager EntityManager => Tool.EntityManager;

    // Modifier state — updated each frame by ProcessInput
    public bool ShiftHeld { get; set; }
    public bool CtrlHeld { get; set; }
    public bool AltHeld { get; set; }

    // Operation phase for preview entity lifecycle
    public OperationPhase Phase { get; set; } = OperationPhase.Idle;
    public bool UpdateNeeded { get; set; }

    // Lifecycle — Reset is called on Activate
    public void Activate(NodeControllerToolMode prevMode) { Reset(prevMode); }
    public virtual void Deactivate() { }
    protected abstract void Reset(NodeControllerToolMode prevMode);

    // Per-frame update and input callbacks (all virtual, override as needed)
    public virtual void OnToolUpdate() { }
    public virtual void OnPrimaryMouseClicked() { }
    public virtual void OnSecondaryMouseClicked() { }
    public virtual void OnMouseDown() { }
    public virtual void OnMouseUp() { }
    public virtual void OnMouseDrag(float3 mouseWorldPos) { }

    // Handle interaction callbacks
    public virtual void OnHandleClick(Entity handle) { }
    public virtual void OnHandleDragStart(Entity handle) { }
    public virtual void OnHandleDragging(Entity handle) { }
    public virtual void OnHandleDragEnd(Entity handle) { }

    // Overlay rendering — must implement
    public abstract void RenderOverlay(NCOverlayRenderSystem renderer);

    // Preview entity emission — override when OperationPhase.Ready emits ghost entities
    public virtual void EmitPreviewEntities(EntityCommandBuffer ecb) { }
}
```

### Mode Registration & Switching

Modes are registered in `NodeControllerTool.OnCreate()` via a `Dictionary<ToolModeType, NodeControllerToolMode>` and each receives a `SetTool(this)` call. Switch modes via `Tool.SetMode(ToolModeType)`:

```csharp
modes = new Dictionary<ToolModeType, NodeControllerToolMode>
{
    { ToolModeType.Select,       new SelectNodeToolMode() },
    { ToolModeType.Edit,         new EditNodeToolMode() },
    { ToolModeType.DragEnd,      new DragSegmentEndToolMode() },
    // ...
};
foreach (var mode in modes.Values) mode.SetTool(this);
```

### OperationPhase State Machine

```csharp
public enum OperationPhase : byte
{
    Idle,        // No preview entities active
    Configuring, // User adjusting — not ready to preview
    Ready,       // Emit ghost entities each frame via EmitPreviewEntities
    Applying,    // Changes committed — clear previews and return to Idle
}
```

The tool's `HandleTempEntities` reads `mode.Phase` each frame:
- `Ready` + `UpdateNeeded` → calls `mode.EmitPreviewEntities(ecb)`, clears `UpdateNeeded`
- `Applying` → destroys definition entities, resets phase to `Idle`

### Input Forwarding

`NodeControllerInputSystem` calls `tool.ProcessInput(...)` each frame. `ProcessInput` updates modifier key state on the current mode, then dispatches to `OnToolUpdate`, `OnMouseDown/Up/Drag`, and click handlers. Modifier + click combinations inside `ProcessInput` trigger mode transitions (e.g., Shift+click → Align mode).

## UI Bindings (C# ↔ TypeScript)

The UI layer uses `ExtendedUISystemBase` (in `Extensions/`) which wraps the CS2 `UISystemBase` pattern.

### C# Side — Declare in `NCUISystem.OnCreate()`

```csharp
// Read-only binding: C# getter → UI
isToolActive = CreateBinding("isToolActive",
    () => toolSystem.activeTool == tool);

segmentEndDatas = CreateBinding("segmentEnds",
    () => GetSegmentEndDatas());

// Trigger: UI → C# action, no parameters
CreateTrigger("selectTool", () => toolSystem.activeTool = tool);

// Trigger: UI → C# with typed parameters
CreateTrigger<int, float>("setOffset",
    (segIndex, value) => SetSegEndValue(segIndex, seg => SetOffset(seg, value)));

CreateTrigger<int, int>("setSegmentMode",
    (segIndex, modeValue) => SetSegmentMode(segIndex, modeValue));
```

- Binding keys are **camelCase** and match the TypeScript key exactly
- The mod namespace used is `Mod.modName` (the string `"NodeController"`)
- `CreateBinding` → `GetterValueBinding<T>` (C# pushes value, UI reads)
- `CreateTrigger` / `CreateTrigger<T1, T2>` → `TriggerBinding` (UI calls, C# executes)
- Up to 4 generic type parameters are supported on `CreateTrigger`

### TypeScript Side — Declare in `src/bindings.ts`

```typescript
import { OneWayBinding } from "./utils/oneWayBinding";
import triggerBuilder from "./utils/trigger";

// Read bindings — export with $ suffix convention
export const isToolActive$ = new OneWayBinding<boolean>("isToolActive", false);
export const selectedNodeMode$ = new OneWayBinding<number>("selectedNodeMode", 0);
export const segmentEnds$ = new OneWayBinding<SegmentEndUIData[]>("segmentEnds", []);

// Triggers — export as trigger{ActionName}
export const triggerSelectTool = triggerBuilder.create("selectTool");
export const triggerSetOffset = triggerBuilder.create<[number, number]>("setOffset");
export const triggerSetSegmentMode = triggerBuilder.create<[number, number]>("setSegmentMode");
```

- Read bindings use `OneWayBinding<T>` with a matching camelCase key and a default value
- Trigger names are exported as `trigger{PascalCaseName}` (no `$` suffix)
- Triggers with parameters use a tuple generic: `triggerBuilder.create<[T1, T2]>(...)`
- TypeScript interfaces mirror C# structs passed as binding values (PascalCase fields)

### React Component — Consume Bindings

```typescript
import { useValue } from "cs2/api";
import { isToolActive$, segmentEnds$, selectedNodeMode$,
         triggerSetNodeMode, triggerSetOffset, Mode } from "bindings";

export const NodeControllerPanel = () => {
    const isActive = useValue(isToolActive$.binding);       // Access .binding
    const nodeMode = useValue(selectedNodeMode$.binding);
    const ends     = useValue(segmentEnds$.binding) ?? [];

    if (!isActive) return null;

    return (
        <Button selected={nodeMode === Mode.Flat}
                onSelect={() => triggerSetNodeMode(Mode.Flat)} />
        <Slider value={ends[0]?.Offset ?? 0}
                onChange={(v) => triggerSetOffset(0, v)} />   // (segIndex, value)
    );
};
```

- Always access `.binding` on a `OneWayBinding` before passing to `useValue`
- Trigger functions are called directly (no `.binding`): `triggerSetNodeMode(Mode.Flat)`

### Enum Mapping

C# enums are mirrored as `const` objects in TypeScript in `bindings.ts`:

```typescript
// C#: public enum Mode { Flat = 0, Slope = 1, FreeForm = 2 }
export const Mode = { Flat: 0, Slope: 1, FreeForm: 2 } as const;
```