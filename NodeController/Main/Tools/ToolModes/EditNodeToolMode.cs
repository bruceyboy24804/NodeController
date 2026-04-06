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

	/// <summary>
	/// Edit mode: the main hub when a node is selected.
	/// Spawns ECS handle entities per segment end interaction zone (NT pattern).
	/// GetClosestHandleFromRay drives hover detection.
	/// Mouse down transitions to drag/rotate sub-modes.
	/// </summary>
	public class EditNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Edit;

		// Hover state derived from the closest handle entity each frame.
		// Sub-modes read these in Reset() to know which segment end was active.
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
			// Only destroy ECS handle entities — do NOT clear hover data.
			// Sub-modes read HoverSegmentCenter/etc in Reset(prevMode)
			// which runs after Deactivate().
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

		// =============================================================
		// Handle Spawning (NT pattern: one entity per interaction zone)
		// =============================================================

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

				// Segment end center handle (drag offset) — sphere hit
				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, idx,
						segEnd.Position,
						HandleTypeFlags.SegmentEnd | HandleTypeFlags.Position,
						radius: SegmentEndData.CenterRadius);
				}

				// Segment end circle handle (rotate) — ring hit
				if (!segEnd.IsNarrow && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, idx,
						segEnd.Position,
						SegmentEndData.CircleRadius,
						HandleTypeFlags.SegmentEnd | HandleTypeFlags.Rotation);
				}

				// Left corner center handle — sphere hit
				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, EncodeCornerKey(idx, SideType.Left),
						segEnd.LeftCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.LeftSide | HandleTypeFlags.Position,
						radius: SegmentEndData.CornerCenterRadius);
				}

				// Right corner center handle — sphere hit
				if (segEnd.IsOffsetChangeable)
				{
					Tool.CreatePositionHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Position,
						radius: SegmentEndData.CornerCenterRadius);
				}

				// Left corner circle handle (FreeForm only) — ring hit
				if (segEnd.Mode == Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Left),
						segEnd.LeftCornerPos,
						SegmentEndData.CornerCircleRadius,
						HandleTypeFlags.Corner | HandleTypeFlags.LeftSide | HandleTypeFlags.Rotation);
				}

				// Right corner circle handle (FreeForm only) — ring hit
				if (segEnd.Mode == Mode.FreeForm && segEnd.IsRotateChangeable)
				{
					Tool.CreateRotationHandle(
						node, edge, EncodeCornerKey(idx, SideType.Right),
						segEnd.RightCornerPos,
						SegmentEndData.CornerCircleRadius,
						HandleTypeFlags.Corner | HandleTypeFlags.RightSide | HandleTypeFlags.Rotation);
				}
			}
		}

		/// <summary>
		/// Encodes segment end index + side type into a single int key
		/// for NC_HandleLink.Key. Upper 16 bits = index, lower 16 = side.
		/// </summary>
		private static int EncodeCornerKey(int index, SideType side)
		{
			return (index << 16) | (int)side;
		}

		// =============================================================
		// Handle Position Sync (each frame, push domain positions → ECS)
		// =============================================================

		private void RefreshOverlayData()
		{
			if (!Tool.HasHandles) return;

			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			// Update overlay positions first so LeftCornerPos/RightCornerPos are fresh
			foreach (var segEnd in segEnds)
				segEnd.UpdateOverlayPositions(EntityManager);
		}

		// =============================================================
		// Hover Detection via Handles
		// =============================================================

		public override void OnToolUpdate()
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null)
				return;

			// --- Node-level keybinds ---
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

			// NT pattern: GetClosestHandleFromRay replaces manual ray-test loop
			var closest = Tool.GetClosestHandleFromRay();
			DeriveHoverFromHandle(closest);
		}

		/// <summary>
		/// Reads the closest handle entity's NC_Handle flags and NC_HandleLink
		/// to derive the hover state (segment end + hover type + side).
		/// </summary>
		private void DeriveHoverFromHandle(Entity handle)
		{
			// Update NC_Highlighted on the hovered handle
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

		/// <summary>Clears hover data without touching NC_Highlighted.</summary>
		private void ClearHoverData()
		{
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCenter = null;
			HoverCornerCircle = null;
		}

		// =============================================================
		// Tool Info / Hints
		// =============================================================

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

		// =============================================================
		// Input (mouse down transitions to sub-modes)
		// =============================================================

		public override void OnMouseDown()
		{
			// Shift is reserved for Align mode (entered on mouseUp/applyClick)
			if (ShiftHeld) return;

			// Alt is reserved for ChangeMain mode (entered on mouseUp/applyClick)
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

		// =============================================================
		// Rendering (unchanged — uses hover state for colors)
		// =============================================================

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

				// Contour — green outline via SegmentEndData.RenderContour
				var contourData = new OverlayData
				{
					Color = (Color)Colors.Green,
					Width = 0.3f
				};

				// Rotation ring — yellow (or hover)
				var isHoverRing = segEnd == HoverSegmentCircle;
				var circleData = new OverlayData
				{
					Color = isHoverRing ? (Color)Colors.Hover : (Color)Colors.Yellow
				};

				// Center — segment color (or hover)
				var isHoverCenter = segEnd == HoverSegmentCenter;
				var centerData = new OverlayData
				{
					Color = isHoverCenter ? (Color)Colors.Hover : segColor
				};

				segEnd.Render(renderer, contourData, circleData, centerData);

				// Corner handles — filled circles at EdgeGeometry positions
				if(segEnd.Mode == Mode.FreeForm )
				{
					var leftCornerColor = segEnd == HoverCornerCenter
					                      && HoverCorner == SideType.Left
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawCircle(leftCornerColor, leftCornerColor, 0f, 0,
						new float2(0f, 1f), segEnd.LeftCornerPos,
						SegmentEndData.CornerCenterRadius * 2f);
					
					var rightCornerColor = segEnd == HoverCornerCenter
					                       && HoverCorner == SideType.Right
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawCircle(rightCornerColor, rightCornerColor, 0f, 0,
						new float2(0f, 1f), segEnd.RightCornerPos,
						SegmentEndData.CornerCenterRadius * 2f);
				}
				

				// Corner rotation rings (FreeForm only)
				if (segEnd.Mode == Mode.FreeForm)
				{
					var leftRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Left
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					var transparent = new Color(0f, 0f, 0f, 0f);
					renderer.DrawCircle(leftRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.LeftCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);

					var rightRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Right
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawCircle(rightRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.RightCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);
				}
			}
		}
	}
}
