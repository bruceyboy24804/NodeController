using System.Collections.Generic;
using Game.Input;
using Game.Net;
using Colossal.Mathematics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;
using UnityEngine;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;

namespace NodeController.Main.Tools.ToolModes {

	public class RotateCornerToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.RotateCorner;

		public SegmentEndData SegmentEnd { get; private set; }
		public SideType       Corner     { get; private set; }

		private const float SmoothSpeed    = 15f;
		private const float NudgeStepNormal = 1f;
		private const float NudgeStepShift  = 10f;
		private float NudgeStep => ShiftHeld ? NudgeStepShift : NudgeStepNormal;
		private const float HoldDelay  = 0.4f;
		private const float RepeatRate = 0.05f;

		private float _holdDir;
		private float _holdTimer;
		private float _dragBaseAngle;
		private float _dragStartMouseAngle;
		private float _smoothedAngle;

		private float3 _startEndpoint;
		private float3 _startControlPoint;

		private float SnapStep
		{
			get
			{
				if (ShiftHeld && !CtrlHeld && !AltHeld) return 10f;
				if (CtrlHeld  && !ShiftHeld && !AltHeld) return 1f;
				return 0f;
			}
		}

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			if (prevMode is EditNodeToolMode editMode)
			{
				SegmentEnd = editMode.HoverCornerCircle;
				Corner     = editMode.HoverCorner;
			}
			else
				SegmentEnd = null;

			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity))
			{
				SegmentEnd = null;
				return;
			}

			SegmentEnd.UpdateOverlayPositions(EntityManager);
			_dragBaseAngle      = 0f;
			_dragStartMouseAngle = GetCurrentMouseAngle();
			_smoothedAngle      = 0f;
			_holdDir            = 0f;
			_holdTimer          = 0f;

			var bezier = EntityManager.GetComponentData<Curve>(segEntity).m_Bezier;
			bool isStart = SegmentEnd.IsStartNode;
			_startEndpoint     = isStart ? bezier.a : bezier.d;
			_startControlPoint = isStart ? bezier.b : bezier.c;

			Tool.PlayDragStartSound();
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;

			var rotL = Tool.RotateLeftAction;
			var rotR = Tool.RotateRightAction;
			var kb   = Keyboard.current;
			if ((rotL == null || rotR == null) && kb == null) return;

			bool pressedLeft  = rotL?.WasPerformedThisFrame() == true
				|| (ShiftHeld && kb != null && kb.leftArrowKey.wasPressedThisFrame);
			bool pressedRight = rotR?.WasPerformedThisFrame() == true
				|| (ShiftHeld && kb != null && kb.rightArrowKey.wasPressedThisFrame);
			bool heldLeft  = rotL?.IsPressed() == true
				|| (ShiftHeld && kb != null && kb.leftArrowKey.isPressed);
			bool heldRight = rotR?.IsPressed() == true
				|| (ShiftHeld && kb != null && kb.rightArrowKey.isPressed);

			if (pressedLeft)
			{
				_holdDir   = -1f;
				_holdTimer = HoldDelay;
				ApplyNudge(-NudgeStep);
			}
			else if (pressedRight)
			{
				_holdDir   = 1f;
				_holdTimer = HoldDelay;
				ApplyNudge(NudgeStep);
			}
			else if (_holdDir != 0f)
			{
				bool held = (_holdDir < 0 && heldLeft) || (_holdDir > 0 && heldRight);
				if (held)
				{
					_holdTimer -= UnityEngine.Time.deltaTime;
					if (_holdTimer <= 0f)
					{
						_holdTimer = RepeatRate;
						ApplyNudge(_holdDir * NudgeStep);
					}
				}
				else
					_holdDir = 0f;
			}
		}

		private void ApplyNudge(float degrees)
		{
			_smoothedAngle      += degrees;
			_dragBaseAngle       = _smoothedAngle;
			_dragStartMouseAngle = GetCurrentMouseAngle();
			CommitRotation(_smoothedAngle);
			Tool.PlaySelectSound();
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (SegmentEnd == null) return;
			if (Mod.MSetting != null && !Mod.MSetting.EnableMouseRotation) return;

			var targetAngle = ComputeDeltaAngle();
			var snap = SnapStep;
			if (snap > 0f) targetAngle = RoundToNearest(targetAngle, snap);

			var dt = UnityEngine.Time.deltaTime;
			_smoothedAngle = math.lerp(_smoothedAngle, targetAngle,
				1f - math.exp(-SmoothSpeed * dt));

			CommitRotation(_smoothedAngle);
		}

		private void CommitRotation(float angle)
		{
			var rotation  = quaternion.RotateY(math.radians(-angle));
			var armOffset = _startControlPoint - _startEndpoint;
			var newCtrl   = _startEndpoint + math.mul(rotation, armOffset);
			ApplyModification(SegmentEnd, _startEndpoint, newCtrl);
		}

		private float ComputeDeltaAngle()
		{
			var pos      = SegmentEnd.Position;
			var mousePos = GetRayPosition(((float3)pos).y);
			var toMouse  = mousePos - (float3)pos;

			if (math.length(new float2(toMouse.x, toMouse.z)) < 1f)
				return _dragBaseAngle;

			var currentAngle = math.degrees(math.atan2(toMouse.x, toMouse.z));
			return _dragBaseAngle + NormalizeAngleDegrees(currentAngle - _dragStartMouseAngle);
		}

		private float GetCurrentMouseAngle()
		{
			var pos      = SegmentEnd?.Position ?? default;
			var mousePos = GetRayPosition(((float3)pos).y);
			var toMouse  = mousePos - (float3)pos;
			return math.degrees(math.atan2(toMouse.x, toMouse.z));
		}

		private static float NormalizeAngleDegrees(float angle)
		{
			angle %= 360f;
			if (angle >  180f) return angle - 360f;
			if (angle < -180f) return angle + 360f;
			return angle;
		}

		private static float RoundToNearest(float value, float step)
			=> math.round(value / step) * step;

		public override void OnPrimaryMouseClicked() => ReturnToEdit();
		public override void OnMouseUp()             => ReturnToEdit();

		private void ReturnToEdit() => Tool.SetMode(ToolModeType.Edit);

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.SetDefaultMode();
		}

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(
			ProxyAction leftMouse, ProxyAction rightMouse, ProxyAction preciseRotation)
		{
			return new ITooltipEntry[]
			{
				TooltipEntry.FromLocale("NodeController.HintTooltip.Rotate.ShiftSnap"),
				TooltipEntry.FromLocale("NodeController.HintTooltip.Rotate.CtrlSnap"),
				new HintTooltipEntry("NodeController.HintTooltip.RotateCorner.Drag", leftMouse),
				new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel", rightMouse),
			};
		}

		public override ProxyAction[] GetActions()
			=> new[] { Tool.RotateLeftAction, Tool.RotateRightAction };

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			var segColor    = (Color)Colors.GetOverlayColor(0);
			var yellowColor = (Color)Colors.Yellow;
			var transparent = new Color(0f, 0f, 0f, 0f);

			SegmentEnd.RenderContour(renderer, new OverlayData { Color = segColor, Width = 0.3f });

			var cornerPos = Corner == SideType.Left
				? SegmentEnd.LeftCornerPos : SegmentEnd.RightCornerPos;
			renderer.DrawCircle(yellowColor, transparent,
				SegmentEndData.CornerCircleRadius * 0.3f, 0,
				new float2(0f, 1f), cornerPos,
				SegmentEndData.CornerCircleRadius * 2f);
		}

		public override bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			if (SegmentEnd == null)
			{
				text = null; color = default; size = 0f;
				position = default; direction = default;
				return false;
			}
			size      = 2f;
			position  = SegmentEnd.Position + SegmentEnd.Direction * SegmentEndData.CircleRadius;
			direction = SegmentEnd.Direction;
			var snap         = SnapStep;
			var displayAngle = snap > 0f ? RoundToNearest(_smoothedAngle, snap) : _smoothedAngle;
			text  = $"{displayAngle:0.0}°";
			color = (Color)Colors.Yellow;
			return true;
		}
	}
}

