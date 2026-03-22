using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Rendering;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Align Bezier mode: click a source segment end, then click a
	/// target segment end to copy the full bezier profile
	/// (grade + tangent direction).
	/// Entry: Shift+Click in Edit mode.
	///   - Visual preview line from source to hovered target
	///   - Color-coded target circles (green=valid, cyan=hover,
	///     orange=already-aligned)
	///   - Sound feedback on source select, apply, and cancel
	///   - Shift+click to apply alignment to all targets at once
	/// </summary>
	public class AlignSegmentEndsToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Align;
		public override bool ShowPanel => false;

		// "Already aligned" thresholds
		private const float AngleThreshold = 1f;  // degrees
		private const float GradeThreshold = 0.5f; // percent grade

		private List<SegmentEndData> targets = new();

		private SegmentEndData hoverEnd;
		private bool IsHoverEnd => hoverEnd != null;

		private SegmentEndData selectedEnd;
		private bool IsSelectedEnd => selectedEnd != null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			hoverEnd = null;
			selectedEnd = null;
			SelectTargets();
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Unity.Entities.Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			// Exit align mode when shift is released (before source
			// is selected)
			if (!IsSelectedEnd && !ShiftHeld)
			{
				Tool.SetDefaultMode();
				return;
			}

			// Best-match hover: pick closest segment end center
			var prevHover = hoverEnd;
			hoverEnd = null;
			float bestT = float.MaxValue;

			foreach (var target in targets)
			{
				var pos = target.Position;
				if (Tool.RaySphereTest(pos,
					SegmentEndData.CenterRadius, out var t)
					&& t < bestT)
				{
					bestT = t;
					hoverEnd = target;
				}
			}

			if (hoverEnd != null && hoverEnd != prevHover)
				Tool.PlayHoverSound();
		}

		public override void OnPrimaryMouseClicked()
		{
			if (!IsSelectedEnd)
			{
				// First click: select source segment end
				if (IsHoverEnd)
				{
					selectedEnd = hoverEnd;
					SelectTargets();
					Tool.PlaySelectSound();
				}
			}
			else if (IsHoverEnd)
			{
				if (ShiftHeld)
				{
					// Shift+click: apply to ALL targets at once
					foreach (var target in targets)
						ApplyAlignToTarget(target);
				}
				else
				{
					// Normal click: align single target
					ApplyAlignToTarget(hoverEnd);
				}

				Manager.RecalculateNode(Tool.SelectedNode);
				Tool.SyncAllSegmentEndsToECS(Tool.SelectedNode);
				Tool.PlayDragStartSound();
				Tool.SetDefaultMode();
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			if (IsSelectedEnd)
			{
				selectedEnd = null;
				SelectTargets();
				Tool.PlayCancelSound();
			}
			else
			{
				Tool.SetDefaultMode();
			}
		}

		// ============================================================
		// Bezier alignment logic
		// ============================================================

		/// <summary>
		/// Copies the full bezier profile (grade + tangent deviation)
		/// from selectedEnd to a single target segment end.
		/// Does NOT call RecalculateNode — caller must do that.
		/// </summary>
		private void ApplyAlignToTarget(SegmentEndData target)
		{
			if (selectedEnd == null || target == null) return;

			var srcEndpoint = selectedEnd.Endpoint;
			var srcCtrl = selectedEnd.ControlPoint;
			var srcArm = srcCtrl - srcEndpoint;
			var srcArmXZ = new float2(srcArm.x, srcArm.z);
			var srcArmLenXZ = math.length(srcArmXZ);
			if (srcArmLenXZ < 0.01f) return;

			// Source grade: rise per unit XZ run of the control arm
			float srcGrade = srcArm.y / srcArmLenXZ;

			// Source deviation: angle between natural direction and
			// actual tangent (in XZ)
			var srcFarEnd = GetFarEndpoint(selectedEnd);
			var srcNatural = math.normalizesafe(
				new float2(srcFarEnd.x - srcEndpoint.x,
					srcFarEnd.z - srcEndpoint.z));
			var srcActual = srcArmXZ / srcArmLenXZ;
			float srcDeviation = SignedAngle2D(
				srcNatural, srcActual);

			// Target arm
			var tgtEndpoint = target.Endpoint;
			var tgtCtrl = target.ControlPoint;
			var tgtArm = tgtCtrl - tgtEndpoint;
			var tgtArmLenXZ = math.length(
				new float2(tgtArm.x, tgtArm.z));
			if (tgtArmLenXZ < 0.01f) return;

			// Target natural direction
			var tgtFarEnd = GetFarEndpoint(target);
			var tgtNatural = math.normalizesafe(
				new float2(tgtFarEnd.x - tgtEndpoint.x,
					tgtFarEnd.z - tgtEndpoint.z));

			// Apply source deviation angle to target
			var tgtNewDir = Rotate2D(tgtNatural, srcDeviation);

			// New control point with matched grade + direction
			var newCtrl = tgtEndpoint + new float3(
				tgtNewDir.x * tgtArmLenXZ,
				srcGrade * tgtArmLenXZ,
				tgtNewDir.y * tgtArmLenXZ);

			ApplyModification(target, tgtEndpoint, newCtrl);
		}

		/// <summary>
		/// Checks if a target's bezier profile already matches
		/// the source (within thresholds).
		/// </summary>
		private bool IsAlreadyAligned(SegmentEndData target)
		{
			if (!IsSelectedEnd) return false;

			var srcGrade = ComputeGrade(selectedEnd);
			var tgtGrade = ComputeGrade(target);
			if (math.abs(srcGrade - tgtGrade) > GradeThreshold)
				return false;

			var srcDev = ComputeDeviation(selectedEnd);
			var tgtDev = ComputeDeviation(target);
			return math.abs(srcDev - tgtDev) < AngleThreshold;
		}

		private float ComputeGrade(SegmentEndData segEnd)
		{
			var arm = segEnd.ControlPoint - segEnd.Endpoint;
			var lenXZ = math.length(
				new float2(arm.x, arm.z));
			return lenXZ > 0.01f
				? (arm.y / lenXZ) * 100f : 0f;
		}

		private float ComputeDeviation(SegmentEndData segEnd)
		{
			var arm = segEnd.ControlPoint - segEnd.Endpoint;
			var armXZ = new float2(arm.x, arm.z);
			var lenXZ = math.length(armXZ);
			if (lenXZ < 0.01f) return 0f;

			var farEnd = GetFarEndpoint(segEnd);
			var natural = math.normalizesafe(
				new float2(farEnd.x - segEnd.Endpoint.x,
					farEnd.z - segEnd.Endpoint.z));
			return SignedAngle2D(natural, armXZ / lenXZ);
		}

		private float3 GetFarEndpoint(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity))
				return segEnd.Endpoint;

			var bezier = EntityManager
				.GetComponentData<Curve>(segEntity).m_Bezier;
			return segEnd.IsStartNode ? bezier.d : bezier.a;
		}

		private void SelectTargets()
		{
			targets.Clear();

			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				if (segEnd.IsUntouchable) continue;

				if (!IsSelectedEnd)
					targets.Add(segEnd);
				else if (segEnd != selectedEnd)
					targets.Add(segEnd);
			}
		}

		private static float SignedAngle2D(float2 from, float2 to)
		{
			var cross = from.x * to.y - from.y * to.x;
			var dot = math.dot(from, to);
			return math.degrees(math.atan2(cross, dot));
		}

		private static float2 Rotate2D(float2 v, float degrees)
		{
			var rad = math.radians(degrees);
			var cos = math.cos(rad);
			var sin = math.sin(rad);
			return new float2(
				v.x * cos - v.y * sin,
				v.x * sin + v.y * cos);
		}

		public override string GetToolInfo()
		{
			if (!IsSelectedEnd)
				return LocaleHelper.GetTooltip("AlignSelectSource");
			return LocaleHelper.GetTooltip("AlignClickAlign")
				+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
		}

		public override string[] GetModifierHints()
		{
			if (!IsSelectedEnd) return null;
			return new[]
			{
				LocaleHelper.GetTooltip("AlignShiftAll"),
			};
		}

		public override bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			// Show grade + deviation on hovered or selected end
			var infoEnd = IsHoverEnd ? hoverEnd
				: IsSelectedEnd ? selectedEnd : null;
			if (infoEnd != null)
			{
				var grade = ComputeGrade(infoEnd);
				var dev = ComputeDeviation(infoEnd);
				var gSign = grade >= 0 ? "+" : "";
				var dSign = dev >= 0 ? "+" : "";
				text = $"{gSign}{grade:0.0}% | {dSign}{dev:0.0}°";
				color = GradeColor(grade);
				size = 2f;
				position = infoEnd.Position
					+ new float3(0f, 3f, 0f);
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

		private static Color GradeColor(float gradePercent)
		{
			var abs = math.abs(gradePercent);
			if (abs < 1f) return new Color(0.3f, 1f, 0.3f, 1f);
			if (abs < 5f) return new Color(1f, 0.9f, 0.2f, 1f);
			return new Color(1f, 0.4f, 0.3f, 1f);
		}

		// Arm line length for tangent visualization
		private const float ArmDisplayLength = 8f;

		public override void RenderOverlay(
			NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Unity.Entities.Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			var width = SegmentEndData.CenterRadius * 2f;

			// Segment contours + tangent arm lines
			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				if (segEnd.IsUntouchable) continue;

				var edgeColor = Colors.GetOverlayColor(i);
				var defaultData = new OverlayData
				{
					Color = (Color)edgeColor
				};
				segEnd.RenderContour(renderer, defaultData);

				// Tangent arm: endpoint → control point direction
				var arm = segEnd.ControlPoint - segEnd.Endpoint;
				var armLenXZ = math.length(
					new float2(arm.x, arm.z));
				if (armLenXZ < 0.01f) continue;

				var armDir = arm / armLenXZ;
				var armEnd = segEnd.Endpoint
					+ armDir * ArmDisplayLength;

				// Grade-colored arm line
				var grade = ComputeGrade(segEnd);
				var armColor = GradeColor(grade);
				bool isActive = segEnd == selectedEnd
					|| segEnd == hoverEnd;
				armColor.a = isActive ? 0.9f : 0.4f;
				var armWidth = isActive ? 0.25f : 0.12f;

				renderer.DrawLine(
					armColor, armColor, 0f, 0,
					new Line3.Segment(
						segEnd.Endpoint, armEnd),
					armWidth, new float2(1f, 1f));

				// Arrowhead dot at arm tip
				renderer.DrawCircle(
					armColor, armColor, 0f, 0,
					new float2(0f, 1f), armEnd,
					isActive ? 0.8f : 0.4f);
			}

			// Target circles: green for valid, orange for
			// already-aligned
			var greenColor = (Color)Colors.Green;
			var orangeColor = new Color(
				1f, 0.6f, 0f, 0.9f);

			foreach (var target in targets)
			{
				if (target == hoverEnd || target == selectedEnd)
					continue;

				var circleColor = IsSelectedEnd
					&& IsAlreadyAligned(target)
					? orangeColor
					: greenColor;
				renderer.DrawCircle(
					circleColor, circleColor, 0f, 0,
					new float2(0f, 1f), target.Position, width);
			}

			// Hover: cyan circle + preview line from source
			if (IsHoverEnd)
			{
				var cyan = new Color(
					0f, 0.9f, 1f, 1f);
				var hoverPos = hoverEnd.Position;
				renderer.DrawCircle(cyan, cyan, 0f, 0,
					new float2(0f, 1f), hoverPos, width * 1.3f);

				if (IsSelectedEnd)
				{
					var srcPos = selectedEnd.Position;
					var previewColor = new Color(
						1f, 1f, 1f, 0.6f);
					var line = new Line3.Segment(
						srcPos, hoverPos);
					renderer.DrawLine(
						previewColor, previewColor,
						0.15f,
						OverlayRenderSystem.StyleFlags.Projected,
						line, 0.3f, new float2(1f, 1f));
				}
			}

			// Source: purple
			if (IsSelectedEnd)
			{
				var purple = (Color)Colors.Purple;
				renderer.DrawCircle(purple, purple, 0f, 0,
					new float2(0f, 1f),
					selectedEnd.Position, width * 1.2f);
			}
		}
	}
}
