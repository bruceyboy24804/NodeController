namespace NodeController.Main.Tools.ToolModes {
	using Game.Input;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine.InputSystem;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;
	using Mode = NodeController.Domain.Common.Mode;

	public class RotateSegmentEndToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.RotateEnd;

		public SegmentEndData SegmentEnd { get; private set; }

		private const float SmoothSpeed = 15f;

		private const float NudgeStepNormal = 1f;
		private const float NudgeStepShift = 10f;
		private float NudgeStep => ShiftHeld ? NudgeStepShift : NudgeStepNormal;
		private const float HoldDelay = 0.4f;
		private const float RepeatRate = 0.05f;
		private float holdDir;
		private float holdTimer;

		private float dragBaseAngle;
		private float dragStartMouseAngle;
		private float smoothedAngle;

		private float3 startEndpoint;
		private float3 startControlPoint;

		private float SnapStep
		{
			get
			{
				if (ShiftHeld && !CtrlHeld && !AltHeld) return 10f;
				if (CtrlHeld && !ShiftHeld && !AltHeld) return 1f;
				return 0f;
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
			dragBaseAngle = 0f;
			dragStartMouseAngle = GetCurrentMouseAngle();
			smoothedAngle = 0f;
			holdDir = 0f;
			holdTimer = 0f;

			var bezier = EntityManager.GetComponentData<Curve>(segEntity)
				.m_Bezier;
			bool isStart = SegmentEnd.IsStartNode;
			startEndpoint = isStart ? bezier.a : bezier.d;
			startControlPoint = isStart ? bezier.b : bezier.c;

			Tool.PlayDragStartSound();
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;

			var rotL = Mod.m_RotateLeftAction;
			var rotR = Mod.m_RotateRightAction;
			var kb = Keyboard.current;
			if ((rotL == null || rotR == null) && kb == null) return;

			bool pressedLeft = rotL?.WasPerformedThisFrame() == true
				|| (ShiftHeld && kb != null && kb.leftArrowKey.wasPressedThisFrame);
			bool pressedRight = rotR?.WasPerformedThisFrame() == true
				|| (ShiftHeld && kb != null && kb.rightArrowKey.wasPressedThisFrame);
			bool heldLeft = rotL?.IsPressed() == true
				|| (ShiftHeld && kb != null && kb.leftArrowKey.isPressed);
			bool heldRight = rotR?.IsPressed() == true
				|| (ShiftHeld && kb != null && kb.rightArrowKey.isPressed);

			if (pressedLeft)
			{
				holdDir = -1f;
				holdTimer = HoldDelay;
				ApplyNudge(-NudgeStep);
			}
			else if (pressedRight)
			{
				holdDir = 1f;
				holdTimer = HoldDelay;
				ApplyNudge(NudgeStep);
			}
			else if (holdDir != 0f)
			{
				bool held = (holdDir < 0 && heldLeft)
					|| (holdDir > 0 && heldRight);

				if (held)
				{
					holdTimer -= Time.deltaTime;
					if (holdTimer <= 0f)
					{
						holdTimer = RepeatRate;
						ApplyNudge(holdDir * NudgeStep);
					}
				}
				else
					holdDir = 0f;
			}
		}

		private void ApplyNudge(float degrees)
		{
			smoothedAngle += degrees;
			dragBaseAngle = smoothedAngle;
			dragStartMouseAngle = GetCurrentMouseAngle();
			ApplyRotation(smoothedAngle);
			Tool.PlaySelectSound();
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (SegmentEnd == null) return;
			if (Mod.m_Setting != null && !Mod.m_Setting.EnableMouseRotation)
				return;

			var targetAngle = ComputeDeltaAngle();

			var snap = SnapStep;
			if (snap > 0f)
				targetAngle = RoundToNearest(targetAngle, snap);

			var dt = Time.deltaTime;
			smoothedAngle = math.lerp(smoothedAngle, targetAngle,
				1f - math.exp(-SmoothSpeed * dt));

			ApplyRotation(smoothedAngle);
		}

		private void ApplyRotation(float angle)
		{
			var rotation = quaternion.RotateY(math.radians(-angle));
			var armOffset = startControlPoint - startEndpoint;
			var newCtrl = startEndpoint + math.mul(rotation, armOffset);

			ApplyModification(SegmentEnd, startEndpoint, newCtrl);
		}

		private float ComputeDeltaAngle()
		{
			var pos = SegmentEnd.Position;
			var mousePos = GetRayPosition(pos.y);
			var toMouse = mousePos - pos;

			if (math.length(new float2(toMouse.x, toMouse.z)) < 1f)
				return dragBaseAngle;

			var currentMouseAngle = math.degrees(math.atan2(toMouse.x, toMouse.z));
			return dragBaseAngle
				+ NormalizeAngleDegrees(currentMouseAngle - dragStartMouseAngle);
		}

		private float GetCurrentMouseAngle()
		{
			var pos = SegmentEnd.Position;
			var mousePos = GetRayPosition(pos.y);
			var toMouse = mousePos - pos;
			return math.degrees(math.atan2(toMouse.x, toMouse.z));
		}

		private static float NormalizeAngleDegrees(float angle)
		{
			angle %= 360f;
			if (angle > 180f) return angle - 360f;
			if (angle < -180f) return angle + 360f;
			return angle;
		}

		public override void OnPrimaryMouseClicked() => ReturnToEdit();
		public override void OnMouseUp() => ReturnToEdit();

		private void ReturnToEdit()
		{
			Tool.SetMode(ToolModeType.Edit);
		}

		public override string GetToolInfo()
		{
			return LocaleHelper.GetTooltip("RotateSegEnd");
		}

		public override string[] GetModifierHints()
		{
			return new[]
			{
				LocaleHelper.GetTooltip("ShiftSnap10"),
				LocaleHelper.GetTooltip("CtrlSnap1"),
			};
		}

		public override ProxyAction[] GetHintActions()
		{
			return new[]
			{
				Mod.m_RotateLeftAction,
				Mod.m_RotateRightAction,
			};
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			var segColor = (Color)Colors.GetOverlayColor(0);
			var yellowColor = (Color)Colors.Yellow;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				var allow = new OverlayData { Color = (Color)Colors.White };
				var forbidden = new OverlayData { Color = (Color)Colors.Red };
				SegmentEnd.RenderGuides(renderer, allow, forbidden, allow);
			}

			var contourData = new OverlayData { Color = segColor, Width = 0.3f };
			var circleData = new OverlayData { Color = yellowColor };
			var centerData = new OverlayData { Color = segColor };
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

			var snap = SnapStep;
			var displayAngle = snap > 0f
				? RoundToNearest(smoothedAngle, snap)
				: smoothedAngle;
			text = $"{displayAngle:0.0}°";
			color = (Color)Colors.Yellow;
			return true;
		}

		private static float RoundToNearest(float value, float step)
		{
			return math.round(value / step) * step;
		}
	}
}
