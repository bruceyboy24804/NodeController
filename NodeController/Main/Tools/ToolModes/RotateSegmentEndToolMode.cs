using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Input;
using Game.Net;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NodeController.Main.Tools.ToolModes {
	using Mode = Domain.Common.Mode;
	using HI = HardcodedInput;

	public class RotateSegmentEndToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.RotateEnd;

		public SegmentEndData SegmentEnd { get; private set; }
		private const float PreciseRotationSpeedDegPerSecond = 90f;
		private const float MinAngleDegrees = -80f;
		private const float MaxAngleDegrees = 80f;
		public Keyboard kb = Keyboard.current;
		private Vector3 _beginDirection;
		private float _beginRotate;
		private float _smoothedAngle;

		private float3 _startEndpoint;
		private float3 _startControlPoint;

		// FreeForm cached state (mirrors CS1)
		private float3 _cachedPosition;
		private Vector3 _cachedLeftPosDelta;
		private Vector3 _cachedRightPosDelta;
		private float _cachedLeftRot;
		private float _cachedRightRot;

		private float RoundTo
		{
			get
			{
				var kb = Keyboard.current;
				if (HI.IsOnlyShiftHeld(kb)) return 10f;
				if (HI.IsOnlyCtrlHeld(kb))  return 0.1f;
				return 1f;
			}
		}

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			SegmentEnd = prevMode is EditNodeToolMode editMode
				? editMode.HoverSegmentCircle
				: null;

			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity))
			{
				SegmentEnd = null;
				return;
			}

			SegmentEnd.UpdateOverlayPositions(EntityManager);
			_beginRotate = 0f;
			_smoothedAngle = 0f;

			// Read bezier FIRST so _armDirection and _beginDirection are computed from valid data
			var bezier = EntityManager.GetComponentData<Curve>(segEntity).m_Bezier;
			bool isStart = SegmentEnd.IsStartNode;
			_startEndpoint     = isStart ? bezier.a : bezier.d;
			_startControlPoint = isStart ? bezier.b : bezier.c;

			_beginDirection = GetCurrentDirection();

			// Cache FreeForm state so we can rotate from the original baseline
			if (SegmentEnd.Mode == Mode.FreeForm)
			{
				_cachedPosition      = SegmentEnd.Position;
				_cachedLeftPosDelta  = SegmentEnd.LeftPosDelta;
				_cachedRightPosDelta = SegmentEnd.RightPosDelta;
				_cachedLeftRot       = SegmentEnd.LeftDirDelta.x;
				_cachedRightRot      = SegmentEnd.RightDirDelta.x;
			}

			Tool.PlayDragStartSound();
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;
			ApplyPreciseRotationInput(GetRotationInput());
		}

		private float GetRotationInput()
{
    var input = 0f;
    var kb = Keyboard.current;

    if (HardcodedInput.IsRotateLeftHeld(kb)) input -= 1f;
    if (HardcodedInput.IsRotateRightHeld(kb)) input += 1f;

    // Read vanilla precise axis (includes scroll gestures in many setups)
    var preciseInput = Tool.ReadPreciseRotationInput();

    // If user enabled mouse rotation settings, remap scroll direction to configured increments.
    // (Assumes preciseInput sign reflects wheel direction)
    if (Mod.MSetting.EnableMouseRotation   && math.abs(preciseInput) > 0.0001f)
    {
        var inc = preciseInput > 0f
            ? Mod.MSetting.ScrollWheelRotationAnglePositive
            : Mod.MSetting.ScrollWheelRotationAngleNegative;

        // Normalize degrees step to your "axis-like" input domain.
        // ApplyPreciseRotationInput uses: angle += 90f * input * dt
        // So input ~= desiredDegPerSecond / 90.
        // For per-event behavior, a tuned scalar may feel better; start simple:
        input = math.sign(inc) * (math.abs(inc) / 90f);
    }
    else if (math.abs(preciseInput) > 0.0001f)
    {
        // Fallback existing behavior
        input = preciseInput;
    }

    return math.clamp(input, -1f, 1f);
}

		private void ApplyPreciseRotationInput(float input)
		{
			if (math.abs(input) < 0.0001f) return;

			_smoothedAngle = ClampAngle(_smoothedAngle + PreciseRotationSpeedDegPerSecond * input * Time.deltaTime);
			_beginRotate = _smoothedAngle;
			_beginDirection = GetCurrentDirection(); // recalibrate so next mouse drag continues from here
			ApplyRotation(_smoothedAngle);
		}
		public override void OnScroll(float delta)
{
    if (SegmentEnd == null) return;
    if (Mod.MSetting != null && !Mod.MSetting.EnableMouseRotation)
				return;
    if (Tool.IsPreciseRotationInProgress()) return;
    var stepDeg = Math.Sign(delta) > 0f
        ? Mod.MSetting.ScrollWheelRotationAnglePositive
        : Mod.MSetting.ScrollWheelRotationAngleNegative;

    // Optional: scale by absolute delta if your device reports >1 per event.
    // var scaledStep = stepDeg * math.max(1f, math.abs(delta));
    var newAngle = ClampAngle(_smoothedAngle + stepDeg);

    _smoothedAngle = newAngle;
    _beginRotate = _smoothedAngle;
    _beginDirection = GetCurrentDirection(); // recalibrate so next mouse drag continues from here

    ApplyRotation(_smoothedAngle);
}
		public override void OnMouseDown()
		{
			// Anchor drag reference so thumb doesn't jump on press
			if (!HI.IsAnyModifierHeld(kb))
			{
				_beginDirection = GetCurrentDirection();
				_beginRotate    = _smoothedAngle;
			}
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (SegmentEnd == null) return;
			if (Mod.MSetting == null || !Mod.MSetting.EnableMouseRotation) return;
			if (Tool.IsPreciseRotationInProgress()) return;

			var currentDir = GetCurrentDirection();
			if (currentDir.magnitude < 0.01f) return;

			// Relative approach: delta from where drag started (matches CS1, no jump on press)
			var q     = Quaternion.FromToRotation(_beginDirection, currentDir);
			var delta = q.eulerAngles.y;
			if (delta > 180f) delta -= 360f;

			var roundTo  = RoundTo;
			var snapped  = math.round((_beginRotate + delta) / roundTo) * roundTo;
			_smoothedAngle = ClampAngle(snapped);
			ApplyRotation(_smoothedAngle);
		}

		private static float ClampAngle(float angle)
		{
			return math.clamp(angle, MinAngleDegrees, MaxAngleDegrees);
		}

		private void ApplyRotation(float angle)
		{
			SegmentEnd.KeepDefaults = false;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				SegmentEnd.RawRotateValue = angle;
				var rotation = quaternion.RotateY(math.radians(-angle));
				var armOffset = _startControlPoint - _startEndpoint;
				var newCtrl = _startEndpoint + math.mul(rotation, armOffset);
				ApplyModification(SegmentEnd, _startEndpoint, newCtrl);
			}
			else
			{
				// FreeForm: rotate corner position deltas around the cached segment end position
				var left  = SegmentEnd.LeftSide;
				var right = SegmentEnd.RightSide;

				left.PosDelta  = RotatePosDelta(SideType.Left,  _cachedLeftPosDelta,  angle);
				right.PosDelta = RotatePosDelta(SideType.Right, _cachedRightPosDelta, angle);

				var leftDir   = SegmentEnd.LeftDirDelta;
				var leftAngle = NormalizeAngle(_cachedLeftRot + angle);
				leftDir.x     = leftAngle;
				SegmentEnd.LeftDirDelta = leftDir;

				var rightDir   = SegmentEnd.RightDirDelta;
				var rightAngle = NormalizeAngle(_cachedRightRot + angle);
				rightDir.x     = rightAngle;
				SegmentEnd.RightDirDelta = rightDir;

				Tool.WriteCurveAndMark(SegmentEnd);
			}
		}

		private Vector3 RotatePosDelta(SideType sideType, Vector3 cachedDelta, float deltaAngle)
		{
			var side    = sideType == SideType.Left ? SegmentEnd.LeftSide : SegmentEnd.RightSide;
			var zeroPos = (float3)side.RawTrajectory.Position(side.CurrentT);
			var tangent = (float3)side.RawTrajectory.Tangent(side.CurrentT);
			var angle   = math.degrees(math.atan2(tangent.x, tangent.z));

			var rot      = quaternion.RotateY(math.radians(-angle));
			var oldPos   = zeroPos + math.mul(rot, (float3)cachedDelta);
			var dir      = oldPos - _cachedPosition;
			var newDir   = math.mul(quaternion.RotateY(math.radians(-deltaAngle)), dir);
			var newPos   = _cachedPosition + newDir;

			var invRot   = quaternion.RotateY(math.radians(angle));
			return (Vector3)math.mul(invRot, newPos - zeroPos);
		}

		private static float NormalizeAngle(float angle)
		{
			angle %= 360f;
			return angle > 180f ? angle - 360f : angle;
		}

		private Vector3 GetCurrentDirection()
		{
			if (SegmentEnd == null) return Vector3.forward;
			var pos = SegmentEnd.Position;
			var mousePos = GetRayPosition(pos.y);
			var toMouse = (Vector3)(mousePos - pos);
			toMouse.y = 0f;
			return toMouse.magnitude > 0.01f ? toMouse.normalized : _beginDirection;
		}

		public override void OnPrimaryMouseClicked()
		{
			ReturnToEdit();
		}

		public override void OnMouseUp()
		{
			if (!HI.IsAnyModifierHeld(kb))
				ReturnToEdit();
		}

		private void ReturnToEdit()
		{
			Tool.SetMode(ToolModeType.Edit);
		}

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse, ProxyAction preciseRotation)
		{
			if (Mod.MSetting.EnableMouseRotation)
			{
				return new ITooltipEntry[]
				{
					TooltipEntry.FromLocale("NodeController.HintTooltip.Rotate.ShiftSnap"),
					TooltipEntry.FromLocale("NodeController.HintTooltip.Rotate.CtrlSnap"),
					new HintTooltipEntry("NodeController.HintTooltip.Rotate.DragSegEnd", leftMouse),
					new HintTooltipEntry("NodeController.HintTooltip.Rotate.PreciseRotation", preciseRotation),
					new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel", rightMouse),
				};
			}
			return new ITooltipEntry[]
			{
			
				new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel", rightMouse),
			};
		}
		public override ProxyAction[] GetActions()
		{
			if (Mod.MSetting.EnableMouseRotation) return Array.Empty<ProxyAction>();
			return new[] { Tool.RotateLeftAction, Tool.RotateRightAction };
		}
		

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			var segColor   = (Color)Colors.GetOverlayColor(0);
			var yellowColor = (Color)Colors.Yellow;
			var whiteColor  = Color.white;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				var allow     = new OverlayData { Color = (Color)Colors.White };
				var forbidden = new OverlayData { Color = (Color)Colors.Red };
				SegmentEnd.RenderGuides(renderer, allow, forbidden, new OverlayData());
			}

			var contourData = new OverlayData { Color = segColor, Width = 0.3f };
			var circleData  = new OverlayData { Color = yellowColor };
			var centerData  = new OverlayData { Color = segColor };
			SegmentEnd.Render(renderer, contourData, circleData, centerData);
		}

		public override bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			size = 2f;
			position = SegmentEnd.Position
				+ SegmentEnd.Direction * SegmentEndData.CircleRadius;
			direction = SegmentEnd.Direction;
			text = $"{_smoothedAngle:0.0}°";
			color = Colors.Yellow;
			return true;
		}
	}
}