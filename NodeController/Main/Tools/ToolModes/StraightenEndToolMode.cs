using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Rendering;
using Game.Tools;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Straighten mode — direct bezier computation (NT pattern):
	///   Phase 1 (Selecting): hover segment ends, click to lock selection.
	///   Phase 2 (Configuring): preview via direct bezier lerp,
	///     scroll/drag adjusts strength, click applies, right-click deselects.
	/// No domain state is mutated until commit.
	/// Preview bezier = lerp(original, straight target, strength).
	/// </summary>
	public class StraightenEndToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.StraightenEnd;
		public override bool ShowPanel => false;

		// Phase 1 (Selecting)
		private SegmentEndData hoverSegEnd;
		private bool IsHover => hoverSegEnd != null;

		// Phase 2 (Configuring)
		private SegmentEndData selectedSegEnd;
		private bool isSelected;

		// Preview state — computed purely from ECS Curve, no domain mutation
		private Bezier4x3 originalBezier;
		private Bezier4x3 straightBezier;
		private Bezier4x3 previewBezier;
		private bool hasPreviewBezier;
		private float currentStrength = 1f;

		// Scroll step size (5% per notch)
		private const float ScrollStep = 0.05f;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			hoverSegEnd = null;
			selectedSegEnd = null;
			isSelected = false;
			hasPreviewBezier = false;
			currentStrength = 1f;
			Phase = OperationPhase.Idle;
			UpdateNeeded = true;
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			if (isSelected)
				UpdateConfiguring();
			else
				UpdateSelecting();
		}

		// --- Phase 1: hover detection ---
		private void UpdateSelecting()
		{
			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null) return;

			SegmentEndData bestHit = null;
			float bestT = float.MaxValue;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;
				if (segEnd.IsUntouchable) continue;

				if (Tool.RaySphereTest(segEnd.Position,
					SegmentEndData.CenterRadius, out var t)
					&& t < bestT)
				{
					bestT = t;
					bestHit = segEnd;
				}
			}

			hoverSegEnd = bestHit;
		}

		// --- Phase 2: scroll adjusts strength ---
		private void UpdateConfiguring()
		{
			var mouse = UnityEngine.InputSystem.Mouse.current;
			var scroll = mouse != null
				? mouse.scroll.ReadValue().y / 120f : 0f;
			if (scroll != 0f && selectedSegEnd != null)
			{
				currentStrength = math.saturate(
					currentStrength + scroll * ScrollStep);
				// Snap to 5% increments
				currentStrength = math.round(currentStrength * 20f) / 20f;
				UpdatePreviewFromStrength();
			}
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (!isSelected || selectedSegEnd == null) return;

			// Project mouse onto the segment bezier to derive strength
			var ray = Tool.GetMouseRay();
			var traj = new BezierTrajectory(originalBezier);
			traj.GetHitPosition(ray, out _, out var rawT, out _);

			// rawT along the full bezier; map node-side portion to 0–1
			// For start node: rawT near 0 = node, for end node: rawT near 1 = node
			float nodeSideT = selectedSegEnd.IsStartNode ? rawT : (1f - rawT);
			currentStrength = math.saturate(nodeSideT * 2f);
			currentStrength = math.round(currentStrength * 20f) / 20f;
			UpdatePreviewFromStrength();
		}

		public override void OnPrimaryMouseClicked()
		{
			if (!isSelected)
			{
				// Phase 1 → select
				if (!IsHover) return;
				selectedSegEnd = hoverSegEnd;
				isSelected = true;
				currentStrength = 1f;
				Tool.PlaySelectSound();
				ComputeStraightTarget();
				UpdatePreviewFromStrength();
			}
			else
			{
				// Phase 2 → apply
				CommitAndExit();
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			if (isSelected)
			{
				// Phase 2 → back to Phase 1
				selectedSegEnd = null;
				isSelected = false;
				currentStrength = 1f;
				Phase = OperationPhase.Idle;
				UpdateNeeded = true;
				Tool.PlayCancelSound();
			}
			else
			{
				// Phase 1 → exit mode
				Tool.PlayCancelSound();
				Tool.SetDefaultMode();
			}
		}

		// =============================================================
		// Direct bezier computation (NT CurveStraightenTransform pattern)
		// =============================================================

		/// <summary>
		/// Computes the straight target bezier from the current ECS Curve.
		/// The straight target places the node-side endpoint and control
		/// point on a line from node to far end (like NT's straighten).
		/// </summary>
		private void ComputeStraightTarget()
		{
			if (selectedSegEnd == null) return;
			var segEntity = selectedSegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			originalBezier = EntityManager
				.GetComponentData<Curve>(segEntity).m_Bezier;

			// Node-side = a/b for start, d/c for end
			// Far-side = d/c for start, a/b for end
			float3 nodePoint, farPoint;
			if (selectedSegEnd.IsStartNode)
			{
				nodePoint = originalBezier.a;
				farPoint = originalBezier.d;
			}
			else
			{
				nodePoint = originalBezier.d;
				farPoint = originalBezier.a;
			}

			// Straight line: control points at 1/3 and 2/3
			var straightA = nodePoint;
			var straightD = farPoint;
			var straightB = math.lerp(straightA, straightD, 1f / 3f);
			var straightC = math.lerp(straightA, straightD, 2f / 3f);

			if (selectedSegEnd.IsStartNode)
				straightBezier = new Bezier4x3(straightA, straightB, straightC, straightD);
			else
				straightBezier = new Bezier4x3(straightD, straightC, straightB, straightA);
		}

		/// <summary>
		/// Lerps between original and straight bezier at current strength.
		/// Only modifies the node-side endpoint + control point, preserving
		/// the far end exactly.
		/// </summary>
		private void UpdatePreviewFromStrength()
		{
			previewBezier = originalBezier;

			if (selectedSegEnd.IsStartNode)
			{
				previewBezier.a = math.lerp(originalBezier.a, straightBezier.a, currentStrength);
				previewBezier.b = math.lerp(originalBezier.b, straightBezier.b, currentStrength);
			}
			else
			{
				previewBezier.d = math.lerp(originalBezier.d, straightBezier.d, currentStrength);
				previewBezier.c = math.lerp(originalBezier.c, straightBezier.c, currentStrength);
			}

			hasPreviewBezier = true;
			Phase = OperationPhase.Ready;
			UpdateNeeded = true;
		}

		/// <summary>
		/// Writes the preview bezier to ECS and domain data.
		/// </summary>
		private void CommitAndExit()
		{
			if (selectedSegEnd == null) return;

			// Read the final preview positions
			float3 newEndpoint, newControlPoint;
			if (selectedSegEnd.IsStartNode)
			{
				newEndpoint = previewBezier.a;
				newControlPoint = previewBezier.b;
			}
			else
			{
				newEndpoint = previewBezier.d;
				newControlPoint = previewBezier.c;
			}

			// Write directly to Curve + domain data via base helper
			ApplyModification(selectedSegEnd, newEndpoint, newControlPoint);
			selectedSegEnd.ForceStraightEnd = true;

			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
			Tool.PlayDragStartSound();

			Phase = OperationPhase.Applying;
			selectedSegEnd = null;
			isSelected = false;
			hasPreviewBezier = false;
			Tool.SetDefaultMode();
		}

		public override void Deactivate()
		{
			hoverSegEnd = null;
			selectedSegEnd = null;
			isSelected = false;
			hasPreviewBezier = false;
			Phase = OperationPhase.Idle;
			UpdateNeeded = true;
		}

		public override string GetToolInfo()
		{
			if (isSelected)
				return string.Format(LocaleHelper.GetTooltip("StraightenStrength"),
						currentStrength.ToString("P0"))
					+ "\n" + LocaleHelper.GetTooltip("StraightenScrollDrag")
					+ "\n" + LocaleHelper.GetTooltip("StraightenClickApply");
			if (IsHover)
				return LocaleHelper.GetTooltip("StraightenClickSelect")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			return LocaleHelper.GetTooltip("StraightenHover")
				+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
		}

		// =============================================================
		// CreationDefinition + NetCourse preview entities
		// =============================================================

		public override void EmitPreviewEntities(EntityCommandBuffer ecb)
		{
			if (!hasPreviewBezier || selectedSegEnd == null) return;

			var segEntity = selectedSegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Edge>(segEntity)) return;

			var edge = EntityManager.GetComponentData<Edge>(segEntity);

			// Main preview edge
			Tool.EmitEdgePreview(ecb, segEntity, edge,
				previewBezier, edge.m_Start, edge.m_End);

			// Connected edges at the affected node
			var affectedNode = selectedSegEnd.IsStartNode
				? edge.m_Start : edge.m_End;

			if (EntityManager.HasBuffer<ConnectedEdge>(affectedNode))
			{
				var connected = EntityManager
					.GetBuffer<ConnectedEdge>(affectedNode);
				for (int i = 0; i < connected.Length; i++)
				{
					var edgeEntity = connected[i].m_Edge;
					if (edgeEntity == segEntity) continue;
					if (!EntityManager.HasComponent<Edge>(edgeEntity)) continue;
					if (!EntityManager.HasComponent<Curve>(edgeEntity)) continue;

					var connEdge = EntityManager.GetComponentData<Edge>(edgeEntity);
					var curve = EntityManager.GetComponentData<Curve>(edgeEntity);
					Tool.EmitEdgePreview(ecb, edgeEntity, connEdge,
						curve.m_Bezier, connEdge.m_Start, connEdge.m_End);
				}
			}
		}

		// =============================================================
		// Overlay rendering
		// =============================================================

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			var activeEnd = isSelected ? selectedSegEnd : hoverSegEnd;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				var segColor = (Color)Colors.GetOverlayColor(i);
				var isActive = segEnd == activeEnd;

				var contourData = new OverlayData
				{
					Color = isActive ? (Color)Colors.Green : segColor
				};
				segEnd.RenderContour(renderer, contourData);

				var centerData = new OverlayData
				{
					Color = isActive ? (Color)Colors.Green : segColor
				};
				segEnd.RenderCenter(renderer, centerData);

				var circleData = new OverlayData
				{
					Color = (Color)Colors.Yellow
				};
				segEnd.RenderCircle(renderer, circleData);
			}

			// Draw preview bezier
			if (hasPreviewBezier && activeEnd != null)
			{
				var outlineColor = new Color(0f, 0.8f, 0f, 1f);
				var fillColor = new Color(0f, 0.8f, 0f, 0.2f);
				renderer.DrawCurve(outlineColor, fillColor, 0.15f, 0,
					previewBezier, 4f, new float2(1f, 1f));
			}
		}
	}
}
