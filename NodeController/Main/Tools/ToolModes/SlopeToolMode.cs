using Colossal.Mathematics;
using Game.Input;
using Game.Net;
using Game.Rendering;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Slope mode: node-centric bezier Y editing.
	/// Uses 2D normalized reference beziers with Newton-Raphson
	/// parameter solving for accurate height sampling.
	/// Continuous smoothness parameter (0=linear, 1=full ease)
	/// replaces discrete mode switching. Scroll wheel adjusts
	/// smoothness, Tab toggles between 0 and default.
	/// </summary>
	public class SlopeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Slope;
		public override bool ShowPanel => true;

		private const float HandleRadius = 6f;
		private const float HandleDiameter = HandleRadius * 2f;
		private const float HandleHoverScale = 1.3f;
		private const float HandleDragScale = 1.1f;
		private const float DragThreshold = 0.3f;
		private const float MainEndRadius = 3f;
		private const float SmoothnessStep = 0.05f;
		private const float DefaultSmoothness = 0.5f;

		// Per-edge handle data (populated on Reset)
		private struct HandleData
		{
			public Entity EdgeEntity;
			public SegmentEndData SegEnd;
			public bool IsStart;
			public float3 EndpointPos;
			public float3 ControlPointPos;
			public float3 FarControlPointPos;
			public float3 FarEndpointPos;
			public float CtrlRatio;
			public float FarCtrlRatio;
			public float EdgeLengthXZ;
			public float3 NeighborPos;
			public float3 EdgeDirection;
		}

		// Core state
		private HandleData[] handles;
		private float smoothness;
		private float nodeTargetY;

		// Grade handle state
		private int hoveredHandle;
		private int draggedHandle;
		private bool isDragging;

		// Axis-constrained drag state (NetworkTools pattern)
		private float3 dragAxisOrigin;
		private float dragStartCtrlY;
		private float dragStartEndpointY;
		private float dragStartNeighborY;
		private float3 dragMouseDownPos;

		// Main-direction state
		private SegmentEndData mainFirstPicked;
		private int hoveredMainEnd;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			hoveredHandle = -1;
			draggedHandle = -1;
			isDragging = false;
			mainFirstPicked = null;
			hoveredMainEnd = -1;
			nodeTargetY = 0f;
			smoothness = DefaultSmoothness;
			RebuildHandles();
			ApplySlope();
		}

		private void RebuildHandles()
		{
			var node = Tool.SelectedNode;
			if (node == Entity.Null)
			{
				handles = null;
				return;
			}

			var segEnds = Manager.GetSegmentEnds(node);
			if (segEnds == null || segEnds.Count == 0)
			{
				handles = null;
				return;
			}

			handles = new HandleData[segEnds.Count];
			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				var segEntity = segEnd.SegmentEntity;

				if (!EntityManager.HasComponent<Curve>(segEntity))
				{
					handles[i] = default;
					continue;
				}

				var bezier = EntityManager
					.GetComponentData<Curve>(segEntity).m_Bezier;
				bool isStart = segEnd.IsStartNode;

				var nearEnd = isStart ? bezier.a : bezier.d;
				var nearCtrl = isStart ? bezier.b : bezier.c;
				var farCtrl = isStart ? bezier.c : bezier.b;
				var farEnd = isStart ? bezier.d : bezier.a;

				// Path ratios (NT EdgeState pattern)
				var edgeLenXZ = math.distance(nearEnd.xz, farEnd.xz);
				var nearCtrlDist = math.distance(
					nearEnd.xz, nearCtrl.xz);
				var farCtrlDist = math.distance(
					nearEnd.xz, farCtrl.xz);
				var nearRatio = edgeLenXZ > 0.01f
					? math.clamp(nearCtrlDist / edgeLenXZ, 0f, 1f)
					: 1f / 3f;
				var farRatio = edgeLenXZ > 0.01f
					? math.clamp(farCtrlDist / edgeLenXZ, 0f, 1f)
					: 2f / 3f;

				// Edge direction: normalized XZ from node outward
				var dir = farEnd - nearEnd;
				dir.y = 0f;
				dir = math.normalizesafe(dir);

				var neighborPos = Tool.GetNeighborNodePosition(
					segEntity, node);

				handles[i] = new HandleData
				{
					EdgeEntity = segEntity,
					SegEnd = segEnd,
					IsStart = isStart,
					EndpointPos = nearEnd,
					ControlPointPos = nearCtrl,
					FarControlPointPos = farCtrl,
					FarEndpointPos = farEnd,
					CtrlRatio = nearRatio,
					FarCtrlRatio = farRatio,
					EdgeLengthXZ = edgeLenXZ,
					NeighborPos = neighborPos,
					EdgeDirection = dir,
				};
			}
		}

		/// <summary>
		/// Applies slope to all edges using current mode.
		/// Computes node target Y, then dispatches per-edge.
		/// </summary>
		private void ApplySlope()
		{
			if (handles == null || handles.Length == 0) return;

			ComputeNodeTargetY();

			for (int i = 0; i < handles.Length; i++)
			{
				if (handles[i].SegEnd == null) continue;
				ApplySlopeToEdge(i, nodeTargetY,
					handles[i].NeighborPos.y);
			}

			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
		}

		/// <summary>
		/// Weighted average of neighbor heights by inverse edge length.
		/// </summary>
		private void ComputeNodeTargetY()
		{
			float weightedSum = 0f;
			float totalInvLen = 0f;
			for (int i = 0; i < handles.Length; i++)
			{
				if (handles[i].SegEnd == null) continue;
				var len = handles[i].EdgeLengthXZ;
				if (len < 0.01f) continue;
				float w = 1f / len;
				weightedSum += handles[i].NeighborPos.y * w;
				totalInvLen += w;
			}
			nodeTargetY = totalInvLen > 0f
				? weightedSum / totalInvLen
				: handles[0].EndpointPos.y;
		}

		/// <summary>
		/// Writes slope Y values to a single edge's bezier using
		/// a 2D normalized reference bezier with continuous
		/// smoothness blending (0=linear, 1=full ease).
		/// </summary>
		private void ApplySlopeToEdge(
			int handleIndex, float endY, float farY)
		{
			var h = handles[handleIndex];

			// Build smoothed 2D reference bezier
			var refBezier = SlopeUtils.BuildSmoothedReferenceBezier(
				endY, farY, smoothness);

			// Sample height at near control point ratio
			var nearCtrlH = SlopeUtils.GetHeightAtPathRatio(
				refBezier, h.CtrlRatio);

			// Write near endpoint + near control point Y
			var newEndpoint = h.EndpointPos;
			newEndpoint.y = endY;
			var newCtrl = h.ControlPointPos;
			newCtrl.y = nearCtrlH;

			ApplyModification(h.SegEnd, newEndpoint, newCtrl);

			handles[handleIndex].EndpointPos = newEndpoint;
			handles[handleIndex].ControlPointPos = newCtrl;
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			if (isDragging) return;

			// Number key presets for smoothness
			var kb = Keyboard.current;
			if (kb != null)
			{
				float? preset = null;
				if (kb.digit1Key.wasPressedThisFrame) preset = 0f;
				else if (kb.digit2Key.wasPressedThisFrame) preset = 0.25f;
				else if (kb.digit3Key.wasPressedThisFrame) preset = 0.50f;
				else if (kb.digit4Key.wasPressedThisFrame) preset = 0.75f;
				else if (kb.digit5Key.wasPressedThisFrame) preset = 1.0f;

				if (preset.HasValue)
				{
					smoothness = preset.Value;
					ApplySlope();
					Tool.PlaySelectSound();
				}
			}

			// Scroll wheel fine-tunes smoothness (when not hovering a handle)
			if (hoveredHandle < 0)
			{
				var mouse = Mouse.current;
				var scroll = mouse != null
					? mouse.scroll.ReadValue().y / 120f : 0f;
				if (scroll != 0f)
				{
					smoothness = math.saturate(
						smoothness + scroll * SmoothnessStep);
					smoothness = math.round(
						smoothness / SmoothnessStep)
						* SmoothnessStep;
					ApplySlope();
				}
			}

			RefreshHandlePositions();

			var prevHoveredHandle = hoveredHandle;
			var prevHoveredMainEnd = hoveredMainEnd;
			hoveredHandle = -1;
			hoveredMainEnd = -1;
			if (handles == null) return;

			float bestT = float.MaxValue;

			// Grade control point handles
			for (int i = 0; i < handles.Length; i++)
			{
				if (handles[i].SegEnd == null) continue;

				if (Tool.RaySphereTest(
					handles[i].ControlPointPos,
					HandleRadius, out var t) && t < bestT)
				{
					bestT = t;
					hoveredHandle = i;
				}
			}

			// Endpoint markers for main road picking (only when Alt held)
			if (hoveredHandle < 0 && AltHeld)
			{
				bestT = float.MaxValue;
				for (int i = 0; i < handles.Length; i++)
				{
					if (handles[i].SegEnd == null) continue;

					if (Tool.RaySphereTest(
						handles[i].EndpointPos,
						MainEndRadius, out var t) && t < bestT)
					{
						bestT = t;
						hoveredMainEnd = i;
					}
				}
			}

			// Hover sound feedback
			if ((hoveredHandle >= 0
					&& hoveredHandle != prevHoveredHandle)
				|| (hoveredMainEnd >= 0
					&& hoveredMainEnd != prevHoveredMainEnd))
				Tool.PlayHoverSound();
		}

		private void RefreshHandlePositions()
		{
			if (handles == null) return;

			for (int i = 0; i < handles.Length; i++)
			{
				if (handles[i].SegEnd == null) continue;

				var segEntity = handles[i].EdgeEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var bezier = EntityManager
					.GetComponentData<Curve>(segEntity).m_Bezier;
				bool isStart = handles[i].IsStart;

				handles[i].EndpointPos =
					isStart ? bezier.a : bezier.d;
				handles[i].ControlPointPos =
					isStart ? bezier.b : bezier.c;
				handles[i].FarControlPointPos =
					isStart ? bezier.c : bezier.b;
				handles[i].FarEndpointPos =
					isStart ? bezier.d : bezier.a;
			}
		}

		public override void OnMouseDown()
		{
			if (hoveredHandle >= 0)
			{
				draggedHandle = hoveredHandle;
				var h = handles[draggedHandle];

				// Constraint axis: vertical line through the control point
				dragAxisOrigin = h.ControlPointPos;
				dragStartCtrlY = h.ControlPointPos.y;
				dragStartEndpointY = h.EndpointPos.y;
				dragStartNeighborY = h.NeighborPos.y;

				// Record mouse-down position for drag threshold
				if (Tool.TryGetAxisIntersection(
					dragAxisOrigin, new float3(0, 1, 0),
					out var axisHit))
					dragMouseDownPos = axisHit;
				else
					dragMouseDownPos = h.ControlPointPos;

				isDragging = false;
				Tool.PlaySelectSound();
			}
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (draggedHandle < 0) return;

			// Project camera ray onto vertical axis through control point
			if (!Tool.TryGetAxisIntersection(
				dragAxisOrigin, new float3(0, 1, 0),
				out var axisPoint))
				return;

			if (!isDragging)
			{
				var dist = math.distance(axisPoint, dragMouseDownPos);
				if (dist < DragThreshold) return;
				isDragging = true;
			}

			var hg = handles[draggedHandle];

			// Target control point Y from axis projection
			float targetCtrlY = axisPoint.y;
			float ctrlDeltaY = targetCtrlY - dragStartCtrlY;

			// Back-compute farY: ctrlY ≈ endY + ratio * (farY - endY)
			// So farY ≈ endY + (ctrlY - endY) / ratio
			float ratio = math.max(hg.CtrlRatio, 0.05f);
			float endY = dragStartEndpointY;

			// Shift: also raise/lower the node endpoint proportionally
			if (ShiftHeld)
				endY += ctrlDeltaY;

			float farY = endY + (targetCtrlY - endY) / ratio;

			// Ctrl: snap grade to 5% increments
			if (CtrlHeld)
			{
				var run = hg.EdgeLengthXZ;
				if (run > 0.01f)
				{
					var grade = (farY - endY) / run;
					var snapped = math.round(grade * 20f) / 20f;
					farY = endY + snapped * run;
				}
			}

			// Snap-to-flat
			{
				var run = hg.EdgeLengthXZ;
				if (run > 0.01f)
				{
					var grade = math.abs((farY - endY) / run);
					if (grade < 0.005f)
						farY = endY;
				}
			}

			ApplySlopeToEdge(draggedHandle, endY, farY);
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
		}

		public override void OnMouseUp()
		{
			if (draggedHandle >= 0)
			{
				isDragging = false;
				draggedHandle = -1;
				RefreshHandlePositions();
			}
		}

		public override void OnPrimaryMouseClicked()
		{
			if (isDragging) return;

			// Main direction picking: Alt+Click endpoint markers
			if (!AltHeld || hoveredMainEnd < 0) return;

			var clickedSegEnd = handles[hoveredMainEnd].SegEnd;
			if (clickedSegEnd == null) return;

			if (mainFirstPicked == null)
			{
				// First pick
				mainFirstPicked = clickedSegEnd;
				Tool.PlaySelectSound();
			}
			else
			{
				// Second pick — set main pair
				if (clickedSegEnd != mainFirstPicked)
				{
					var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
					nodeData.SetMain(
						mainFirstPicked.SegmentEntity,
						clickedSegEnd.SegmentEntity);

					Manager.RecalculateNode(Tool.SelectedNode);
					Tool.SyncAllSegmentEndsToECS(Tool.SelectedNode);
					RefreshHandlePositions();
					Tool.PlayDragStartSound();
				}
				mainFirstPicked = null;
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			// If picking main, cancel pick first
			if (mainFirstPicked != null)
			{
				mainFirstPicked = null;
				Tool.PlayCancelSound();
				return;
			}
			Tool.PlayCancelSound();
			Tool.SetMode(ToolModeType.Edit);
		}

		public override string GetToolInfo()
		{
			var pct = (int)(smoothness * 100f);
			var smooth = string.Format(LocaleHelper.GetTooltip("SlopeSmoothness"), pct);

			if (isDragging)
				return smooth;
			if (hoveredHandle >= 0)
				return smooth
					+ "\n" + LocaleHelper.GetTooltip("SlopeDragGrade");
			if (mainFirstPicked != null)
				return LocaleHelper.GetTooltip("SlopePickMainPair")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			if (hoveredMainEnd >= 0)
				return LocaleHelper.GetTooltip("SlopePickMainEnd");
			return smooth
				+ "\n" + LocaleHelper.GetTooltip("SlopeDragControlPoints")
				+ "\n" + LocaleHelper.GetTooltip("RightClickExit");
		}

		public override string[] GetModifierHints()
		{
			if (isDragging)
			{
				return new[]
				{
					LocaleHelper.GetTooltip("SlopeShiftEndpoint"),
					LocaleHelper.GetTooltip("SlopeCtrlGradeSnap"),
				};
			}
			if (mainFirstPicked != null || hoveredMainEnd >= 0)
				return null;
			return new[]
			{
				LocaleHelper.GetTooltip("SlopePresets"),
				LocaleHelper.GetTooltip("SlopeScrollSmoothness"),
				LocaleHelper.GetTooltip("SlopeAltMainRoad"),
			};
		}


		private float ComputeGrade(int handleIndex)
		{
			var h = handles[handleIndex];
			var ctrlDeltaY = h.ControlPointPos.y - h.EndpointPos.y;
			var run = h.EdgeLengthXZ;
			return (run > 0.01f && h.CtrlRatio > 0.001f)
				? (ctrlDeltaY / h.CtrlRatio / run) * 100f
				: 0f;
		}

		private Color GradeColor(float grade)
		{
			var abs = math.abs(grade);
			if (abs < 1f) return new Color(0.5f, 1f, 0.5f, 1f);
			if (abs < 5f) return (Color)Colors.Yellow;
			return new Color(1f, 0.4f, 0.3f, 1f);
		}

		public override bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			// Show grade on hovered or dragged handle
			int idx = isDragging ? draggedHandle : hoveredHandle;
			if (idx >= 0 && handles != null && idx < handles.Length
				&& handles[idx].SegEnd != null)
			{
				var h = handles[idx];
				var grade = ComputeGrade(idx);
				var sign = grade >= 0 ? "+" : "";
				text = $"{sign}{grade:0.0}%";
				color = GradeColor(grade);
				size = 2f;
				position = h.ControlPointPos
					+ new float3(0f, 2f, 0f);
				direction = new float3(0f, 0f, 1f);
				return true;
			}

			text = null;
			color = default;
			size = 0f;
			position = default;
			direction = default;
			return false;
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			if (handles == null) return;

			// --- Color palette ---
			var transparent = new Color(0f, 0f, 0f, 0f);
			var cpDefault = new Color(0.5f, 0.8f, 1f, 1f);
			var cpHover = new Color(0.85f, 0.95f, 1f, 1f);
			var cpDrag = new Color(1f, 0.6f, 1f, 1f);
			var epDefault = new Color(1f, 0.73f, 0.2f, 0.9f);
			var epPicked = new Color(0.2f, 1f, 0.4f, 1f);
			var mainColor = new Color(1f, 0.73f, 0.2f, 0.5f);

			// --- Main bezier (reference slope line) ---
			var nodeData = Manager.GetOrCreateNodeData(
				Tool.SelectedNode);
			if (nodeData != null)
			{
				var mainBezier = nodeData.MainBezier;
				if (!mainBezier.IsZero)
				{
					renderer.DrawCurve(
						mainColor, mainColor, 0.15f, 0,
						mainBezier.Curve, MainEndRadius * 1.5f,
						new float2(1f, 1f));
				}
			}

			// --- Per-handle rendering ---
			for (int i = 0; i < handles.Length; i++)
			{
				if (handles[i].SegEnd == null) continue;

				var h = handles[i];
				bool isHovered =
					i == hoveredHandle && !isDragging;
				bool isDragTarget =
					i == draggedHandle && isDragging;

				var edgeColor =
					(Color)Colors.GetOverlayColor(i);

				// 1. Road center bezier
				if (EntityManager.HasComponent<Curve>(
					h.EdgeEntity))
				{
					var bezier = EntityManager
						.GetComponentData<Curve>(h.EdgeEntity)
						.m_Bezier;
					var curveColor = edgeColor;
					curveColor.a = isDragTarget ? 0.5f : 0.3f;
					renderer.DrawCurve(
						curveColor, bezier, 1.5f,
						new float2(1f, 1f));
				}

				// 2. Arm line: endpoint → control point (color-coded by grade)
				var grade = ComputeGrade(i);
				var armBaseColor = GradeColor(grade);
				var armWidth = (isHovered || isDragTarget) ? 0.3f : 0.15f;
				armBaseColor.a = (isHovered || isDragTarget) ? 0.8f : 0.5f;
				renderer.DrawLine(
					armBaseColor, armBaseColor, 0f, 0,
					new Line3.Segment(
						h.EndpointPos, h.ControlPointPos),
					armWidth, new float2(1f, 1f));

				// 3. Control point handle (scales up on hover/drag)
				Color cpColor;
				float sizeScale;
				if (isDragTarget) { cpColor = cpDrag; sizeScale = HandleDragScale; }
				else if (isHovered) { cpColor = cpHover; sizeScale = HandleHoverScale; }
				else { cpColor = cpDefault; sizeScale = 1f; }

				var scaledDiam = HandleDiameter * sizeScale;
				var scaledInner = HandleRadius * 0.6f * sizeScale;
				renderer.DrawCircle(
					cpColor, transparent,
					HandleRadius * 0.35f * sizeScale, 0,
					new float2(0f, 1f),
					h.ControlPointPos, scaledDiam);
				renderer.DrawCircle(
					cpColor, cpColor, 0f, 0,
					new float2(0f, 1f),
					h.ControlPointPos, scaledInner);

				// 4. Endpoint marker
				Color epColor;
				if (h.SegEnd == mainFirstPicked)
					epColor = epPicked;
				else if (i == hoveredMainEnd)
					epColor = (Color)Colors.Hover;
				else epColor = epDefault;

				renderer.DrawCircle(
					epColor, epColor, 0.2f, 0,
					new float2(0f, 1f),
					h.EndpointPos, MainEndRadius * 1.5f);
			}
		}
	}
}
