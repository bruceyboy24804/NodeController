namespace NodeController.Main.Tools.ToolModes {
	using System.Collections.Generic;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	/// <summary>
	/// Align mode: click a side (left or right edge) of a segment end,
	/// then click the opposite side of another segment end to align
	/// the shift so road edges line up at the node.
	/// Based on NC30's AlignSegmentEnds approach.
	/// Entry: Shift+click in Edit mode.
	/// </summary>
	public class AlignSegmentEndsToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Align;
		public override bool ShowPanel => false;

		// A selectable (segment end side) reference.
		// Same-node refs carry SegEnd; far-node (cross-segment) refs set SegEnd = null.
		private readonly struct SideRef
		{
			// Non-null for same-node refs; null for cross-node far-node refs.
			public readonly SegmentEndData SegEnd;
			public readonly SideType Side;
			public readonly float3 MarkerPosition;
			public readonly float Shift;
			public readonly float HalfWidth;

			/// <summary>Same-node constructor — derives position/shift/halfwidth from SegEnd.</summary>
			public SideRef(SegmentEndData segEnd, SideType side)
			{
				SegEnd = segEnd;
				Side = side;
				MarkerPosition = side == SideType.Left ? segEnd.LeftCornerPos : segEnd.RightCornerPos;
				Shift = segEnd.Shift;
				HalfWidth = segEnd.HalfWidth;
			}

			/// <summary>Far-node constructor — explicit position, shift and halfwidth.</summary>
			public SideRef(float3 markerPos, SideType side, float shift, float halfWidth)
			{
				SegEnd = null;
				Side = side;
				MarkerPosition = markerPos;
				Shift = shift;
				HalfWidth = halfWidth;
			}

			public bool SameAs(SideRef other) =>
				SegEnd != null && ReferenceEquals(SegEnd, other.SegEnd) && Side == other.Side;
		}

		private readonly List<SideRef> m_targets = new();

		private SideRef? m_hovered;
		private SideRef? m_selected;

		private bool IsHovered => m_hovered.HasValue;
		private bool IsSelected => m_selected.HasValue;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			m_hovered = null;
			m_selected = null;
			SelectTargets();
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Unity.Entities.Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			if (!IsSelected && !ShiftHeld)
			{
				Tool.SetDefaultMode();
				return;
			}

			var prevHovered = m_hovered;
			m_hovered = null;
			float bestT = float.MaxValue;

			foreach (var target in m_targets)
			{
				if (Tool.RaySphereTest(target.MarkerPosition,
					SegmentEndData.CenterRadius, out var t) && t < bestT)
				{
					bestT = t;
					m_hovered = target;
				}
			}

			if (IsHovered && (!prevHovered.HasValue
					|| !m_hovered.Value.SameAs(prevHovered.Value)))
				Tool.PlayHoverSound();
		}

		public override void OnPrimaryMouseClicked()
		{
			if (!IsSelected)
			{
				if (IsHovered)
				{
					m_selected = m_hovered;
					SelectTargets();
					Tool.PlaySelectSound();
				}
			}
			else if (IsHovered)
			{
				ApplyAlign();
				Tool.SetDefaultMode();
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			if (IsSelected)
			{
				m_selected = null;
				SelectTargets();
				Tool.PlayCancelSound();
			}
			else
			{
				Tool.SetDefaultMode();
			}
		}

		// ============================================================
		// NC30-style shift alignment
		// ============================================================

		/// <summary>
		/// Computes and applies the shift value that aligns the
		/// selected side's road edge flush with the hovered side's road edge.
		///
		/// Rather than mixing local-frame shift values (which are in different
		/// coordinate directions for non-parallel roads), this uses a purely
		/// geometric approach:
		///   1. Find the source road's lateral direction from its corner positions.
		///   2. Project (targetEdgeWorldPos - sourceEdgeWorldPos) onto that direction.
		///   3. Add the result directly to the source shift.
		/// This guarantees the source edge moves exactly to the target edge's lateral
		/// position regardless of the angle between the two roads.
		/// </summary>
		private void ApplyAlign()
		{
			if (!m_selected.HasValue || !m_hovered.HasValue) return;
			var src = m_selected.Value;
			var tgt = m_hovered.Value;
			if (src.SegEnd == null) return;

			var segEntity = src.SegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Game.Net.Curve>(segEntity)) return;

			// Get the road's tangent and perp at this end — identical to
			// NCUISystem.Handlers.GetSegmentDirs, which is what SetShift uses.
			var bezier = EntityManager.GetComponentData<Game.Net.Curve>(segEntity).m_Bezier;
			var tangent = src.SegEnd.IsStartNode
				? math.normalizesafe(bezier.b - bezier.a)
				: math.normalizesafe(bezier.c - bezier.d);
			tangent = math.normalizesafe(new float3(tangent.x, 0f, tangent.z));
			var perp = new float3(-tangent.z, 0f, tangent.x);

			// Current longitudinal offset (kept intact) and lateral shift.
			var endpointDelta = src.SegEnd.EndpointDelta;
			var currentOffset = math.dot(endpointDelta, tangent);
			var currentShift  = math.dot(endpointDelta, perp);

			// How far is the target edge from the source edge, along our perp axis?
			var gapAlongPerp = math.dot(tgt.MarkerPosition - src.MarkerPosition, perp);
			var newShift = math.clamp(
				currentShift + gapAlongPerp,
				NodeData.MinShift, NodeData.MaxShift);

			// Apply exactly as NCUISystem.Handlers.SetShift does:
			// keep the longitudinal component, replace the lateral component.
			src.SegEnd.Endpoint = src.SegEnd.OriginalEndpoint
				+ tangent * currentOffset + perp * newShift;
			src.SegEnd.ControlPoint = src.SegEnd.OriginalControlPoint
				+ perp * newShift;
			src.SegEnd.Shift = newShift; // update display value for the panel

			Tool.WriteCurveAndMark(src.SegEnd);
			Tool.PlayDragStartSound();
		}

		/// <summary>
		/// Populates <see cref="m_targets"/> with selectable sides.
		/// Phase 1 (no source): both sides of every segment end.
		/// Phase 2 (source selected): the opposite side type of every
		/// other segment end (left source → right targets, and vice
		/// versa), plus the opposite-side corner at the far node of the
		/// source segment (CS1 Individually parity).
		/// </summary>
		private void SelectTargets()
		{
			m_targets.Clear();
			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null) return;

			foreach (var seg in segEnds)
			{
				if (seg.IsUntouchable) continue;

				if (!IsSelected)
				{
					if (seg.LeftSide != null)
						m_targets.Add(new SideRef(seg, SideType.Left));
					if (seg.RightSide != null)
						m_targets.Add(new SideRef(seg, SideType.Right));
				}
				else if (!ReferenceEquals(seg, m_selected.Value.SegEnd))
				{
					var targetSide = m_selected.Value.Side == SideType.Left
						? SideType.Right : SideType.Left;
					if (seg[targetSide] != null)
						m_targets.Add(new SideRef(seg, targetSide));
				}
			}

			// CS1 parity: add far-node opposite-side corner of the source segment.
			// If source is Left, the far-node target is the opposite spatial side
			// (because left/right conventions flip at the other end of the segment).
			if (IsSelected)
				TryAddFarNodeTarget(m_selected.Value);
		}

		/// <summary>
		/// If the source segment's far node has tracked EdgeGeometry, adds a
		/// cross-node SideRef for it (opposite side of the source's side).
		/// </summary>
		private void TryAddFarNodeTarget(SideRef src)
		{
			var segEntity = src.SegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Edge>(segEntity)) return;
			if (!EntityManager.HasComponent<EdgeGeometry>(segEntity)) return;

			var edge = EntityManager.GetComponentData<Edge>(segEntity);
			var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(segEntity);

			bool srcIsStart = src.SegEnd.NodeEntity == edge.m_Start;

			// CS1 convention: the far-node target is the opposite side type.
			var farSide = src.Side == SideType.Left ? SideType.Right : SideType.Left;

			// Compute the far corner position using UpdateOverlayPositions' convention:
			// - At a start node: LeftCorner = m_Start.m_Left.a, RightCorner = m_Start.m_Right.a
			// - At an end node:  LeftCorner = m_End.m_Right.d,  RightCorner = m_End.m_Left.d
			float3 farMarkerPos;
			if (srcIsStart)
			{
				// Far node is the end node.
				var farHalf = edgeGeo.m_End;
				farMarkerPos = farSide == SideType.Left ? farHalf.m_Right.d : farHalf.m_Left.d;
			}
			else
			{
				// Far node is the start node.
				var farHalf = edgeGeo.m_Start;
				farMarkerPos = farSide == SideType.Left ? farHalf.m_Left.a : farHalf.m_Right.a;
			}

			// Use the far SegmentEndData's shift if that node is already tracked.
			float farShift = 0f;
			var farSegEnd = Manager.GetOpposingSegmentEnd(src.SegEnd);
			if (farSegEnd != null) farShift = farSegEnd.Shift;

			m_targets.Add(new SideRef(farMarkerPos, farSide, farShift, src.HalfWidth));
		}

		public override string GetToolInfo()
		{
			if (!IsSelected)
				return LocaleHelper.GetTooltip("AlignSelectSource")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			return LocaleHelper.GetTooltip("AlignClickAlign")
				+ "\n" + LocaleHelper.GetTooltip("AlignShiftAll")
				+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Unity.Entities.Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			var width = SegmentEndData.CenterRadius * 2f;

			// Segment contours
			for (int i = 0; i < segEnds.Count; i++)
			{
				var edgeColor = Colors.GetOverlayColor(i);
				segEnds[i].RenderContour(renderer,
					new OverlayData { Color = (Color)edgeColor });
			}

			// Target side circles: green
			var green = new Color(0.2f, 1f, 0.2f, 0.9f);
			foreach (var target in m_targets)
			{
				if (IsHovered && m_hovered.Value.SameAs(target)) continue;
				renderer.DrawCircle(green, green, 0f, 0,
					new float2(0f, 1f), target.MarkerPosition, width);
			}

			// Hovered side: cyan + preview line from source
			if (IsHovered)
			{
				var cyan = new Color(0f, 0.9f, 1f, 1f);
				var hoverPos = m_hovered.Value.MarkerPosition;
				renderer.DrawCircle(cyan, cyan, 0f, 0,
					new float2(0f, 1f), hoverPos, width * 1.3f);

				if (IsSelected)
				{
					var srcPos = m_selected.Value.MarkerPosition;
					var previewColor = new Color(1f, 1f, 1f, 0.6f);
					renderer.DrawLine(previewColor, previewColor, 0.15f,
						OverlayRenderSystem.StyleFlags.Projected,
						new Line3.Segment(srcPos, hoverPos),
						0.3f, new float2(1f, 1f));
				}
			}

			// Selected side: purple
			if (IsSelected)
			{
				var purple = (Color)Colors.Purple;
				renderer.DrawCircle(purple, purple, 0f, 0,
					new float2(0f, 1f),
					m_selected.Value.MarkerPosition, width * 1.2f);
			}
		}
	}
}

