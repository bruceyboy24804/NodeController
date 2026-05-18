using System.Collections.Generic;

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
	using Mode = NodeController.Domain.Common.Mode;

	public class EditNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Edit;

		public SegmentEndData HoverSegmentCenter { get; private set; }
		public SegmentEndData HoverSegmentCircle { get; private set; }
		public SegmentEndData HoverCornerCenter { get; private set; }
		public SegmentEndData HoverCornerCircle { get; private set; }
		public SideType HoverCorner { get; private set; }

		private Entity m_HoveredHandle;

		private bool IsHoverSegmentCenter => HoverSegmentCenter != null;
		private bool IsHoverSegmentCircle => HoverSegmentCircle != null;
		private bool IsHoverCornerCenter => HoverCornerCenter != null;
		private bool IsHoverCornerCircle => HoverCornerCircle != null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			ClearHover();
			SpawnHandles();
		}

		public override void Deactivate()
		{
			if (m_HoveredHandle != Entity.Null)
				Tool.RemoveHighlight(m_HoveredHandle);
			m_HoveredHandle = Entity.Null;
			Tool.DestroyAllHandles();
		}

		private void ClearHover()
		{
			if (m_HoveredHandle != Entity.Null)
				Tool.RemoveHighlight(m_HoveredHandle);

			m_HoveredHandle = Entity.Null;
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCenter = null;
			HoverCornerCircle = null;
		}

		private static UnityEngine.Color HueCycleColor(float time, float speed = 1f)
		{
			float hue = UnityEngine.Mathf.Repeat(time * speed, 1f);
			return UnityEngine.Color.HSVToRGB(hue, 1f, 1f);
		}

		private static UnityEngine.Color HoverOverlayColor()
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
				}

				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Position,
						radius: SegmentEndData.CornerCenterRadius);
				}

				if (segEnd.Mode == Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Left),
						segEnd.LeftCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.LeftSide | HandleTypeFlags.Rotation);
				}

				if (segEnd.Mode == Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Rotation);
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

			if (Mod.m_ResetNodeAction?.WasPerformedThisFrame() == true)
			{
				Tool.ResetToDefault();
				return;
			}
			if (Mod.m_StraightenAction?.WasPerformedThisFrame() == true)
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
			if (handle != m_HoveredHandle)
			{
				if (m_HoveredHandle != Entity.Null)
					Tool.RemoveHighlight(m_HoveredHandle);
				if (handle != Entity.Null)
					Tool.AddHighlight(handle, NC_Highlighted.Default);
				m_HoveredHandle = handle;
			}

			ClearHoverData();

			if (handle == Entity.Null) return;
			if (!EntityManager.Exists(handle)) return;

			var data = EntityManager.GetComponentData<NC_Handle>(handle);
			var link = EntityManager.GetComponentData<NC_HandleLink>(handle);

			var segEnd = Manager.GetOrCreateSegmentEndData(
				link.LinkedEdge, link.LinkedNode);
			if (segEnd == null) return;

			bool isSegEnd = data.HasAnyFlag(HandleTypeFlags.SegmentEnd);
			bool isCorner = data.HasAnyFlag(HandleTypeFlags.Corner);
			bool isPosition = data.HasAnyFlag(HandleTypeFlags.Position);
			bool isRotation = data.HasAnyFlag(HandleTypeFlags.Rotation);

			if (isSegEnd && isPosition)
				HoverSegmentCenter = segEnd;
			else if (isSegEnd && isRotation)
				HoverSegmentCircle = segEnd;
			else if (isCorner && isPosition)
			{
				HoverCornerCenter = segEnd;
				HoverCorner = data.HasAnyFlag(HandleTypeFlags.LeftSide)
					? SideType.Left : SideType.Right;
			}
			else if (isCorner && isRotation)
			{
				HoverCornerCircle = segEnd;
				HoverCorner = data.HasAnyFlag(HandleTypeFlags.LeftSide)
					? SideType.Left : SideType.Right;
			}
		}

		private void ClearHoverData()
		{
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCenter = null;
			HoverCornerCircle = null;
		}


		public override string GetToolInfo()
		{
			if (IsHoverSegmentCenter)
				return LocaleHelper.GetTooltip("EditDragMoveSegEnd");
			if (IsHoverSegmentCircle)
				return LocaleHelper.GetTooltip("EditDragRotateSegEnd");
			if (IsHoverCornerCircle)
				return LocaleHelper.GetTooltip("EditDragRotateCorner");

			return LocaleHelper.GetTooltip("RightClickGoBack");
		}

		public override string[] GetModifierHints()
		{
			if (IsHoverSegmentCenter || IsHoverSegmentCircle
				|| IsHoverCornerCenter || IsHoverCornerCircle)
				return null;

			return new[]
			{
				LocaleHelper.GetTooltip("EditShiftAlign"),
				LocaleHelper.GetTooltip("EditAltMainRoad"),
			};
		}

		public override ProxyAction[] GetHintActions()
		{
			if (IsHoverSegmentCenter || IsHoverSegmentCircle
				|| IsHoverCornerCenter || IsHoverCornerCircle)
				return null;

			var actions = new List<ProxyAction>();
			if (Mod.m_ResetNodeAction != null)
				actions.Add(Mod.m_ResetNodeAction);
			if (Mod.m_StraightenAction != null)
				actions.Add(Mod.m_StraightenAction);
			return actions.Count > 0 ? actions.ToArray() : null;
		}


		public override void OnMouseDown()
		{
			if (ShiftHeld) return;

			if (AltHeld) return;

			if (IsHoverSegmentCenter)
				Tool.SetMode(ToolModeType.DragEnd);
			else if (IsHoverSegmentCircle)
				Tool.SetMode(ToolModeType.RotateEnd);
			else if (IsHoverCornerCenter)
				Tool.SetMode(ToolModeType.DragCorner);
			else if (IsHoverCornerCircle)
				Tool.SetMode(ToolModeType.RotateCorner);
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.DeselectNode();
			Tool.SetMode(ToolModeType.Select);
		}


		public override void RenderOverlay(NCOverlayRenderSystem renderer)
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

				if(segEnd.Mode == Mode.FreeForm )
				{
					var leftCornerColor = segEnd == HoverCornerCenter
					                      && HoverCorner == SideType.Left
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawLateCircle(leftCornerColor, leftCornerColor, 0f, 0,
						new float2(0f, 1f), segEnd.LeftCornerPos,
						SegmentEndData.CornerCenterRadius * 2f);
					
					var rightCornerColor = segEnd == HoverCornerCenter
					                       && HoverCorner == SideType.Right
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawLateCircle(rightCornerColor, rightCornerColor, 0f, 0,
						new float2(0f, 1f), segEnd.RightCornerPos,
						SegmentEndData.CornerCenterRadius * 2f);
				}
				

				if (segEnd.Mode == Mode.FreeForm)
				{
					var leftRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Left
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					var transparent = new Color(0f, 0f, 0f, 0f);
					renderer.DrawLateCircle(leftRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.LeftCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);

					var rightRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Right
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawLateCircle(rightRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.RightCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);
				}
			}
		}
	}
}
