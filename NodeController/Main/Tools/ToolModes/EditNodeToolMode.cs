using System;
using System.Collections.Generic;
using Game.UI.Tooltip;
using UnityEngine.InputSystem;

namespace NodeController.Main.Tools.ToolModes {
	using Game.Input;
	using Game.Rendering;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	public class EditNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Edit;

		public SegmentEndData HoverSegmentCenter { get; private set; }
		public SegmentEndData HoverSegmentCircle { get; private set; }
		public SegmentEndData HoverCornerCenter  { get; private set; }
		public SegmentEndData HoverCornerCircle  { get; private set; }
		public SideType       HoverCorner        { get; private set; }

		private Entity _mHoveredHandle;

		private bool IsHoverSegmentCenter => HoverSegmentCenter != null;
		private bool IsHoverSegmentCircle => HoverSegmentCircle != null;
		private bool IsHoverCornerCenter  => HoverCornerCenter  != null;
		private bool IsHoverCornerCircle  => HoverCornerCircle  != null;
		
		

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			ClearHover();
			SpawnHandles();
		}

		public override void Deactivate()
		{
			if (_mHoveredHandle != Entity.Null)
				Tool.RemoveHighlight(_mHoveredHandle);
			_mHoveredHandle = Entity.Null;
			Tool.DestroyAllHandles();
		}

		private void ClearHover()
		{
			if (_mHoveredHandle != Entity.Null)
				Tool.RemoveHighlight(_mHoveredHandle);

			_mHoveredHandle = Entity.Null;
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCircle  = null;
		}

		

		private static Color HoverOverlayColor()
		{
			var now = System.DateTime.Now;
			var t = System.Math.Abs((now.Second % 2) * 1000 + now.Millisecond - 1000) / 1000f;
			return UnityEngine.Color.Lerp((Color)Colors.Green, (Color)Colors.Orange, t);
		}


		private void SpawnHandles()
		{
			Tool.DestroyAllHandles();

			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				var node = segEnd.NodeEntity;
				var edge = segEnd.SegmentEntity;
				var idx = segEnd.Index;

				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, idx,
						segEnd.Position,
						HandleTypeFlags.SegmentEnd | HandleTypeFlags.Position,
						radius: SegmentEndData.CenterRadius);
				}

				if (!segEnd.IsNarrow && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, idx,
						segEnd.Position,
						HandleTypeFlags.SegmentEnd | HandleTypeFlags.Rotation);
				}

				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, EncodeCornerKey(idx, SideType.Left),
						segEnd.LeftCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.LeftSide | HandleTypeFlags.Position,
						radius: SegmentEndData.CornerCenterRadius);

					Tool.CreatePositionHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Position,
						radius: SegmentEndData.CornerCenterRadius);
				}

				// Corner rotation is disabled for the corner-move prototype: these rings would intercept corner clicks.
				if (false && segEnd.Mode == Domain.Common.Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Left),
						segEnd.LeftCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.LeftSide | HandleTypeFlags.Rotation,
						hitRadius: SegmentEndData.CornerCircleRadius);

					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Rotation,
						hitRadius: SegmentEndData.CornerCircleRadius);
				}
			}
		}

		private static int EncodeCornerKey(int index, SideType side)
		{
			return (index << 16) | (int)side;
		}

		private void RefreshOverlayData()
		{
			if (!Tool.HasHandles) return;

			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
				segEnd.UpdateOverlayPositions(EntityManager);

			Tool.SyncHandlePositions(segEnds);
		}


		public override void OnToolUpdate()
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null)
				return;
			
			if (Tool.ResetNodeAction.WasPerformedThisFrame())
			{
				Tool.ResetToDefault();
				return;
			}
			if (Tool.StraightenAction.WasPerformedThisFrame())
			{
				Tool.MakeStraightAll();
				return;
			}
			RefreshOverlayData();

			var closest = Tool.GetClosestHandleFromRay();
			DeriveHoverFromHandle(closest);
		}

		private void DeriveHoverFromHandle(Entity handle)
		{
			if (handle != _mHoveredHandle)
			{
				if (_mHoveredHandle != Entity.Null)
					Tool.RemoveHighlight(_mHoveredHandle);
				if (handle != Entity.Null)
					Tool.AddHighlight(handle, NcHighlighted.Default);
				_mHoveredHandle = handle;
			}

			ClearHoverData();

			if (handle == Entity.Null) return;
			if (!EntityManager.Exists(handle)) return;

			var data = EntityManager.GetComponentData<NcHandle>(handle);
			var link = EntityManager.GetComponentData<NcHandleLink>(handle);

			var segEnd = Manager.GetOrCreateSegmentEndData(
				link.LinkedEdge, link.LinkedNode);
			if (segEnd == null) return;

			bool isSegEnd   = data.HasAnyFlag(HandleTypeFlags.SegmentEnd);
			bool isPosition = data.HasAnyFlag(HandleTypeFlags.Position);
			bool isRotation = data.HasAnyFlag(HandleTypeFlags.Rotation);
			bool isCorner   = data.HasAnyFlag(HandleTypeFlags.Corner);
			var  side       = data.HasAnyFlag(HandleTypeFlags.LeftSide) ? SideType.Left : SideType.Right;

			if (isSegEnd && isPosition)
				HoverSegmentCenter = segEnd;
			else if (isSegEnd && isRotation)
				HoverSegmentCircle = segEnd;
			else if (isCorner && isPosition)
			{
				HoverCornerCenter = segEnd;
				HoverCorner = side;
			}
			else if (isCorner && isRotation)
			{
				HoverCornerCircle = segEnd;
				HoverCorner = side;
			}
		}

		private void ClearHoverData()
		{
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCenter  = null;
			HoverCornerCircle  = null;
		}

		

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
		{
		    if (IsHoverSegmentCenter)
			    return new List<ITooltipEntry>
			    {
				    new HintTooltipEntry("NodeController.HintTooltip.Edit.DragMoveSegEnd", leftMouse),
				    
			    };

		    if (IsHoverSegmentCircle)
		        return new List<HintTooltipEntry> { new ("NodeController.HintTooltip.Edit.DragRotateSegEnd", leftMouse) };

		    
		    return new ITooltipEntry[]
		    {
			    new HintTooltipEntry("NodeController.HintTooltip.Edit.ShiftAlignSegEnds", Tool.AlignSegmentEndsAction),
			    new HintTooltipEntry("NodeController.HintTooltip.Edit.AltMainRoad", Tool.ChangeMainSlopeAction),
			    new HintTooltipEntry("NodeController.HintTooltip.Common.GoBack", rightMouse) 
		    };
		}
		public override ProxyAction[] GetActions()
		{
			if(IsHoverSegmentCenter || IsHoverSegmentCircle) return Array.Empty<ProxyAction>();
			return new[] { Tool.ResetNodeAction, Tool.StraightenAction };
		}
		public override void OnMouseDown()
		{
			if (IsHoverSegmentCenter) Tool.SetMode(ToolModeType.DragEnd);
			else if (IsHoverSegmentCircle) Tool.SetMode(ToolModeType.RotateEnd);
			else if (IsHoverCornerCenter) Tool.SetMode(ToolModeType.DragCorner);
			else if (IsHoverCornerCircle) Tool.SetMode(ToolModeType.RotateCorner);
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.DeselectNode();
			Tool.SetMode(ToolModeType.Select);
		}


		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				var segColor = (Color)Colors.GetOverlayColor(i);

				var hovIdx = Tool.HoveredSegmentIndex;
				var isHoverContour = hovIdx == -1 || hovIdx == i; // -1=all rows, i=this segment
				var contourColor = isHoverContour && hovIdx != -2
					? HoverOverlayColor()
					: (Color)Colors.Green;
				var contourData = new OverlayData
				{
					Color = contourColor,
					Width = 0.3f
				};

				var isHoverRing = segEnd == HoverSegmentCircle;
				var circleData = new OverlayData
				{
					Color = isHoverRing ? (Color)Colors.Hover : (Color)Colors.Yellow
				};

				var isHoverCenter = segEnd == HoverSegmentCenter;
				var centerData = new OverlayData
				{
					Color = isHoverCenter ? (Color)Colors.Hover : segColor
				};

				segEnd.Render(renderer, contourData, circleData, centerData);

				// Corner drag dots — shown for all IsOffsetChangeable
				if (segEnd.IsOffsetChangeable)
				{
					foreach (var cornerSide in new[] { SideType.Left, SideType.Right })
					{
						var cornerPos   = cornerSide == SideType.Left ? segEnd.LeftCornerPos : segEnd.RightCornerPos;
						var isHoverDrag = segEnd == HoverCornerCenter && HoverCorner == cornerSide;
						var dotColor    = isHoverDrag ? (Color)Colors.Hover : (Color)Colors.Yellow;
						renderer.DrawLateCircle(dotColor, dotColor, 0f, 0,
							new Unity.Mathematics.float2(0f, 1f), cornerPos,
							SegmentEndData.CornerCenterRadius * 2f);
					}
				}

				/* Corner rotate rings — FreeForm only
				if (segEnd.Mode == Domain.Common.Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					var transparent = new Color(0f, 0f, 0f, 0f);
					foreach (var cornerSide in new[] { SideType.Left, SideType.Right })
					{
						var cornerPos     = cornerSide == SideType.Left ? segEnd.LeftCornerPos : segEnd.RightCornerPos;
						var isHoverRotate = segEnd == HoverCornerCircle && HoverCorner == cornerSide;
						var ringColor     = isHoverRotate ? (Color)Colors.Hover : (Color)Colors.Yellow;
						renderer.DrawLateCircle(ringColor, transparent,
							SegmentEndData.CornerCircleRadius * 0.3f, 0,
							new Unity.Mathematics.float2(0f, 1f), cornerPos,
							SegmentEndData.CornerCircleRadius * 2f);
					}
				}*/
			}
		}
	}
}
