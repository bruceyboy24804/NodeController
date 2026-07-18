using Game.Input;
using Game.UI.Tooltip;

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

	public class AlignSegmentEndsToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Align;
		public override bool ShowPanel => false;

		private readonly struct SideRef
		{
			public readonly SegmentEndData SegEnd;
			public readonly SideType Side;
			public readonly float3 MarkerPosition;
			public readonly float Shift;
			public readonly float HalfWidth;

			public SideRef(SegmentEndData segEnd, SideType side)
			{
				SegEnd = segEnd;
				Side = side;
				MarkerPosition = side == SideType.Left ? segEnd.LeftCornerPos : segEnd.RightCornerPos;
				Shift = segEnd.Shift;
				HalfWidth = segEnd.HalfWidth;
			}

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

		private readonly List<SideRef> _mTargets = new();

		private SideRef? _mHovered;
		private SideRef? _mSelected;

		private bool IsHovered => _mHovered.HasValue;
		private bool IsSelected => _mSelected.HasValue;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			_mHovered = null;
			_mSelected = null;
			SelectTargets();
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Unity.Entities.Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			

			var prevHovered = _mHovered;
			_mHovered = null;
			float bestT = float.MaxValue;

			foreach (var target in _mTargets)
			{
				if (Tool.RaySphereTest(target.MarkerPosition,
					SegmentEndData.CenterRadius, out var t) && t < bestT)
				{
					bestT = t;
					_mHovered = target;
				}
			}

			if (IsHovered && (!prevHovered.HasValue
					|| !_mHovered.Value.SameAs(prevHovered.Value)))
				Tool.PlayHoverSound();
		}

		public override void OnPrimaryMouseClicked()
		{
			if (!IsSelected)
			{
				if (IsHovered)
				{
					_mSelected = _mHovered;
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
				_mSelected = null;
				SelectTargets();
				Tool.PlayCancelSound();
			}
			else
			{
				Tool.SetDefaultMode();
			}
		}


		private void ApplyAlign()
		{
			if (!_mSelected.HasValue || !_mHovered.HasValue) return;
			var src = _mSelected.Value;
			var tgt = _mHovered.Value;
			if (src.SegEnd == null) return;

			var segEntity = src.SegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Game.Net.Curve>(segEntity)) return;

			var bezier = EntityManager.GetComponentData<Game.Net.Curve>(segEntity).m_Bezier;
			var tangent = src.SegEnd.IsStartNode
				? math.normalizesafe(bezier.b - bezier.a)
				: math.normalizesafe(bezier.c - bezier.d);
			tangent = math.normalizesafe(new float3(tangent.x, 0f, tangent.z));
			var perp = new float3(-tangent.z, 0f, tangent.x);

			var endpointDelta = src.SegEnd.EndpointDelta;
			var currentOffset = math.dot(endpointDelta, tangent);
			var currentShift  = math.dot(endpointDelta, perp);

			var gapAlongPerp = math.dot(tgt.MarkerPosition - src.MarkerPosition, perp);
			var newShift = math.clamp(
				currentShift + gapAlongPerp,
				NodeData.MinShift, NodeData.MaxShift);

			src.SegEnd.Endpoint = src.SegEnd.OriginalEndpoint
				+ tangent * currentOffset + perp * newShift;
			src.SegEnd.ControlPoint = src.SegEnd.OriginalControlPoint
				+ perp * newShift;
			src.SegEnd.Shift = newShift;

			ApplyModification(src.SegEnd, src.SegEnd.Endpoint, src.SegEnd.ControlPoint);
			Tool.PlayDragStartSound();
		}

		private void SelectTargets()
		{
			_mTargets.Clear();
			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null) return;

			foreach (var seg in segEnds)
			{
				if (seg.IsUntouchable) continue;

				if (!IsSelected)
				{
					if (seg.LeftSide != null)
						_mTargets.Add(new SideRef(seg, SideType.Left));
					if (seg.RightSide != null)
						_mTargets.Add(new SideRef(seg, SideType.Right));
				}
				else if (!ReferenceEquals(seg, _mSelected.Value.SegEnd))
				{
					var targetSide = _mSelected.Value.Side == SideType.Left
						? SideType.Right : SideType.Left;
					if (seg[targetSide] != null)
						_mTargets.Add(new SideRef(seg, targetSide));
				}
			}

			if (IsSelected)
				TryAddFarNodeTarget(_mSelected.Value);
		}

		private void TryAddFarNodeTarget(SideRef src)
		{
			var segEntity = src.SegEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Edge>(segEntity)) return;
			if (!EntityManager.HasComponent<EdgeGeometry>(segEntity)) return;

			var edge = EntityManager.GetComponentData<Edge>(segEntity);
			var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(segEntity);

			bool srcIsStart = src.SegEnd.NodeEntity == edge.m_Start;

			var farSide = src.Side == SideType.Left ? SideType.Right : SideType.Left;

			float3 farMarkerPos;
			if (srcIsStart)
			{
				var farHalf = edgeGeo.m_End;
				farMarkerPos = farSide == SideType.Left ? farHalf.m_Right.d : farHalf.m_Left.d;
			}
			else
			{
				var farHalf = edgeGeo.m_Start;
				farMarkerPos = farSide == SideType.Left ? farHalf.m_Left.a : farHalf.m_Right.a;
			}

			float farShift = 0f;
			var farSegEnd = Manager.GetOpposingSegmentEnd(src.SegEnd);
			if (farSegEnd != null) farShift = farSegEnd.Shift;

			_mTargets.Add(new SideRef(farMarkerPos, farSide, farShift, src.HalfWidth));
		}

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
		{
			if (!IsSelected)
				return new List<HintTooltipEntry>()
				{
					new ("NodeController.HintTooltip.Align.SelectSource", leftMouse),
					new ("NodeController.HintTooltip.Common.Cancel", rightMouse),
				};
			return new List<HintTooltipEntry>()
			{
				new ("NodeController.HintTooltip.Align.Apply", leftMouse),
				new ("NodeController.HintTooltip.Common.Cancel", rightMouse),
			};
		}

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Unity.Entities.Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			var width = SegmentEndData.CenterRadius * 2f;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var edgeColor = Colors.GetOverlayColor(i);
				segEnds[i].RenderContour(renderer,
					new OverlayData { Color = (Color)edgeColor }, fullCrossbar: true);
			}

			var green = new Color(0.2f, 1f, 0.2f, 0.9f);
			foreach (var target in _mTargets)
			{
				if (IsHovered && _mHovered.Value.SameAs(target)) continue;
				renderer.DrawLateCircle(green, green, 0f, 0,
					new float2(0f, 1f), target.MarkerPosition, width);
			}

			if (IsHovered)
			{
				var cyan = new Color(0f, 0.9f, 1f, 1f);
				var hoverPos = _mHovered.Value.MarkerPosition;
				renderer.DrawLateCircle(cyan, cyan, 0f, 0,
					new float2(0f, 1f), hoverPos, width * 1.3f);

				if (IsSelected)
				{
					var srcPos = _mSelected.Value.MarkerPosition;
					var previewColor = new Color(1f, 1f, 1f, 0.6f);
					renderer.DrawLine(previewColor, previewColor, 0.15f,
						OverlayRenderSystem.StyleFlags.Projected,
						new Line3.Segment(srcPos, hoverPos),
						0.3f, new float2(1f, 1f));
				}
			}

			if (IsSelected)
			{
				var purple = (Color)Colors.Purple;
				renderer.DrawCircle(purple, purple, 0f, 0,
					new float2(0f, 1f),
					_mSelected.Value.MarkerPosition, width * 1.2f);
			}
		}
	}
}

