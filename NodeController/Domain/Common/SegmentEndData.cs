namespace NodeController.Domain.Common {
	using System.Linq;
	using System;
	using System.Collections.Generic;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	public class SegmentEndData
	{
		public const float CircleRadius = 2.5f;
		public const float CenterRadius = 1f;
		public const float CornerCenterRadius = 0.5f;
		public const float CornerCircleRadius = 1.5f;
		public const float MinNarrowWidth = 4f;

		public Entity SegmentEntity { get; set; }
		public Entity NodeEntity { get; set; }

		public NodeData NodeData { get; set; }

		public bool IsNodeLess { get; set; }
		public bool ForceNodeLess { get; set; }
		public bool FlushMedian { get; set; }
		public bool ForceStraightEnd { get; set; }
		public bool IsUntouchable { get; set; }
		public bool IsStartNode { get; set; }

		public bool SkipInitialize { get; set; }

		public bool HasBaseline { get; set; }

		public float Width { get; set; }
		public float HalfWidth { get; set; }

		public float3 Endpoint { get; set; }

		public float3 ControlPoint { get; set; }

		public float3 OriginalEndpoint { get; set; }

		public float3 OriginalControlPoint { get; set; }

		public float3 EndpointDelta => Endpoint - OriginalEndpoint;

		public float3 ControlPointDelta => ControlPoint - OriginalControlPoint;


		public BezierTrajectory RawSegmentBezier { get; set; }
		public BezierTrajectory SegmentBezier { get; set; }

		public float AbsoluteAngle { get; set; }
		public float Weight { get; set; }
		public int Index { get; set; }

		public bool IsMainRoad { get; set; }
		public bool IsRoad { get; set; }
		public bool IsTunnel { get; set; }
		public bool IsTrack { get; set; }
		public bool IsPath { get; set; }
		public bool IsDecoration { get; set; }
		public bool IsNodeLessByDefault { get; set; }
		public float VehicleTwist { get; private set; }


		private float _offsetValue;
		private float _rotateValue;
		private bool _keepDefault;
		private float _slopeValue;
		private float _shiftValue;
		private float _stretchValue = 1f;
		private float _twistValue = 0f;
		private bool? _collisionValue;
		private bool _forceNodeLessValue;
		private bool? _followSlopeValue;

		public bool? NoMarkings { get; set; }
		public Mode Mode { get; set; } = Mode.Flat;
		public CrosswalkMode CrosswalkMode { get; set; } = CrosswalkMode.Default;

		public float OffsetValue
		{
			get => _offsetValue;
			set
			{
				SetOffset(value, changeRotate: true);
				KeepDefaults = false;
			}
		}

		public float OffsetT
		{
			get
			{
				if (_offsetValue <= 0f) return 0f;
				var length = RawSegmentBezier.Length;
				if (_offsetValue >= length) return 1f;
				return RawSegmentBezier.Travel(_offsetValue);
			}
		}

		public float MinPossibleOffset { get; private set; } = NodeStyle.MinOffset;
		public float MaxPossibleOffset { get; private set; } = NodeStyle.MaxOffset;
		public float MinOffset { get; private set; } = NodeStyle.MinOffset;
		public float MaxOffset { get; private set; } = NodeStyle.MaxOffset;

		public float OpposingOffset { get; set; } = -1f;

		private float RotateValue
		{
			get => _rotateValue;
			set
			{
				SetRotate(value);
				KeepDefaults = false;
			}
		}

		private float MinRotate { get; set; }
		private float MaxRotate { get; set; }
		public float RawRotateValue
		{
			get => _rotateValue;
			set => _rotateValue = value;
		}

		/// <summary>Raw backing fields for persist/load — bypass side-effect setters.</summary>
		public float RawOffsetValue
		{
			get => _offsetValue;
			set => _offsetValue = value;
		}
		public float RawSlopeValue
		{
			get => _slopeValue;
			set => _slopeValue = value;
		}
		public float RawTwistValue
		{
			get => _twistValue;
			set => _twistValue = value;
		}
		public float RawShiftValue
		{
			get => _shiftValue;
			set => _shiftValue = value;
		}
		public float RawStretchValue
		{
			get => _stretchValue;
			set => _stretchValue = value;
		}
		public bool? CollisionRaw
		{
			get => _collisionValue;
			set => _collisionValue = value;
		}
		public bool? FollowSlopeRaw
		{
			get => _followSlopeValue;
			set => _followSlopeValue = value;
		}
		public float MinRotateAngle => Mode != Mode.FreeForm ? MinRotate : -180f;
		public float MaxRotateAngle => Mode != Mode.FreeForm ? MaxRotate : 180f;

		public float RotateAngle
		{
			get
			{
				if (Mode != Mode.FreeForm) return _rotateValue;
				var originDir = ((float3)LeftSide.OriginalPos - (float3)RightSide.OriginalPos).xz;
				var currentDir = ((float3)LeftSide.StartPos - (float3)RightSide.StartPos).xz;
				return math.degrees(MathUtils.RotationAngleSignedRight(
					math.normalizesafe(originDir),
					math.normalizesafe(currentDir)));
			}
			set
			{
				if (Mode != Mode.FreeForm)
					RotateValue = value;
				else
				{
					var delta = value - RotateAngle;
					var leftDir = LeftDirDelta;
					leftDir.x += delta;
					LeftDirDelta = leftDir;
					var rightDir = RightDirDelta;
					rightDir.x += delta;
					RightDirDelta = rightDir;

					var leftOriginalPos = ((float3)LeftSide.OriginalPos).MakeFlat();
					var rightOriginalPos = ((float3)RightSide.OriginalPos).MakeFlat();
					var originDir = leftOriginalPos - rightOriginalPos;
					var length = math.length(originDir);
					var dir = (float3)(UnityEngine.Quaternion.AngleAxis(value, UnityEngine.Vector3.up)
						* (UnityEngine.Vector3)math.normalizesafe(originDir));
					var center = (float3)CalculatedPosition;

					var leftPos = center + dir * length * 0.5f;
					var leftDelta = leftPos - leftOriginalPos;
					leftDelta = LeftSide.FromAbsoluteDeltaPos(leftDelta);
					leftDelta.y = LeftSide.PosDelta.y;
					LeftSide.PosDelta = leftDelta;

					var rightPos = center - dir * length * 0.5f;
					var rightDelta = rightPos - rightOriginalPos;
					rightDelta = RightSide.FromAbsoluteDeltaPos(rightDelta);
					rightDelta.y = RightSide.PosDelta.y;
					RightSide.PosDelta = rightDelta;
				}
			}
		}

		public float SlopeAngle
		{
			get => Mode != Mode.FreeForm ? _slopeValue : 0f;
			set => _slopeValue = value;
		}

		public float Shift
		{
			get => Mode != Mode.FreeForm
				? _shiftValue
				: (RightPosDelta.z + LeftPosDelta.z) * 0.5f;
			set
			{
				if (Mode != Mode.FreeForm)
				{
					_shiftValue = value;
				}
				else
				{
					var delta = value - Shift;
					var right = RightPosDelta;
					right.z += delta;
					RightPosDelta = right;
					var left = LeftPosDelta;
					left.z += delta;
					LeftPosDelta = left;
				}
			}
		}

		public float Stretch
		{
			get => _stretchValue;
			set
			{
				if (Mode != Mode.FreeForm)
				{
					_stretchValue = value;
				}
				else
				{
					var direction = math.normalizesafe(
						(float3)(LeftSide.StartPos - RightSide.StartPos));
					var halfWidth = HalfWidth * value;
					var center = (float3)CalculatedPosition;

					var leftPos = center + direction * halfWidth;
					var leftDelta = leftPos - (float3)LeftSide.OriginalPos;
					LeftSide.PosDelta = LeftSide.FromAbsoluteDeltaPos(leftDelta);

					var rightPos = center - direction * halfWidth;
					var rightDelta = rightPos - (float3)RightSide.OriginalPos;
					RightSide.PosDelta = RightSide.FromAbsoluteDeltaPos(rightDelta);
				}
			}
		}

		public float StretchPercent
		{
			get => Stretch * 100f;
			set => Stretch = value * 0.01f;
		}

		/// <summary>
		/// Banking/tilt of the road end in degrees. Positive = left side rises, right side falls.
		/// Applied by NCStretchSystem after GeometrySystem.
		/// </summary>
		public float Twist
		{
			get => Mode != Mode.FreeForm ? _twistValue : 0f;
			set
			{
				if (Mode != Mode.FreeForm)
					_twistValue = value;
			}
		}

		public bool? Collision
		{
			get => (Mode == Mode.FreeForm || IsNodeLess) ? false : _collisionValue;
			set => _collisionValue = value;
		}

		public bool? FollowSlope
		{
			get => IsMainRoad ? true : _followSlopeValue;
			set => _followSlopeValue = value;
		}

		public float DeltaHeight
		{
			get => (LeftPosDelta.y + RightPosDelta.y) * 0.5f;
			set
			{
				LeftPosDelta = new Vector3(0f, value, 0f);
				RightPosDelta = new Vector3(0f, value, 0f);
			}
		}

		public Vector3 LeftPosDelta
		{
			get => LeftSide?.PosDelta ?? Vector3.zero;
			set { if (LeftSide != null) LeftSide.PosDelta = value; }
		}

		public Vector3 RightPosDelta
		{
			get => RightSide?.PosDelta ?? Vector3.zero;
			set { if (RightSide != null) RightSide.PosDelta = value; }
		}

		public Vector3 LeftDirDelta
		{
			get => LeftSide?.DirDelta ?? Vector3.zero;
			set { if (LeftSide != null) LeftSide.DirDelta = value; }
		}

		public Vector3 RightDirDelta
		{
			get => RightSide?.DirDelta ?? Vector3.zero;
			set { if (RightSide != null) RightSide.DirDelta = value; }
		}

		public bool? LeftFlatEnd
		{
			get => LeftSide?.FlatEnd;
			set { if (LeftSide != null) LeftSide.FlatEnd = value == true; }
		}

		public bool? RightFlatEnd
		{
			get => RightSide?.FlatEnd;
			set { if (RightSide != null) RightSide.FlatEnd = value == true; }
		}

		public bool KeepDefaults
		{
			get => _keepDefault;
			set => _keepDefault = value;
		}

		public float WidthRatio => Mode switch
		{
			Mode.Flat => Stretch,
			Mode.Slope => Stretch,
			Mode.FreeForm => 1f,
			_ => 1f,
		};

		public float HeightRatio => 0f;

		public bool IsStartBorderOffset => _offsetValue == MinOffset;
		public bool IsEndBorderOffset => _offsetValue == MaxOffset;

		public bool IsBorderRotate =>
			_rotateValue == MinRotate || _rotateValue == MaxRotate;

		public bool IsMinBorderT =>
			_rotateValue >= 0 ? LeftSide.IsMinBorderT : RightSide.IsMinBorderT;

		public bool IsShort =>
			(LeftSide?.IsShort ?? false) || (RightSide?.IsShort ?? false);

		public bool? ShouldHideCrossingTexture
		{
			get
			{
				if (NodeData?.StyleType == NodeStyleType.Stretch)
					return false;
				else if (NoMarkings == true)
					return true;
				else
					return null;
			}
		}

		public SegmentSide this[SideType side] => side switch
		{
			SideType.Left => LeftSide,
			SideType.Right => RightSide,
			_ => throw new NotImplementedException(),
		};

		public Vector3 CalculatedPosition { get; private set; }
		public Vector3 CalculatedDirection { get; private set; }

		public SegmentSide LeftSide { get; private set; }
		public SegmentSide RightSide { get; private set; }

		public SegmentEndData()
		{
		}

		public SegmentEndData(Entity segmentEntity, Entity nodeEntity)
		{
			SegmentEntity = segmentEntity;
			NodeEntity = nodeEntity;
		}

		public void InitSides()
		{
			LeftSide = new SegmentSide(this, SideType.Left);
			RightSide = new SegmentSide(this, SideType.Right);
		}

		public SegmentSide GetSide(SideType type)
		{
			return type == SideType.Left ? LeftSide : RightSide;
		}

		public bool IsOffsetChangeable => !IsUntouchable;

		public bool IsRotateChangeable => !IsUntouchable;

		public void UpdateBezierFromSides()
		{
			if (LeftSide == null || RightSide == null) return;

			var newEndpoint = ((float3)LeftSide.StartPos + (float3)RightSide.StartPos) * 0.5f;

			var avgDir = math.normalizesafe((float3)LeftSide.StartDir + (float3)RightSide.StartDir);

			var baseArmLength = math.length(OriginalControlPoint - OriginalEndpoint);
			if (baseArmLength < 0.01f)
				baseArmLength = math.length(ControlPoint - Endpoint);

			var newControlPoint = newEndpoint + avgDir * baseArmLength * Stretch;

			Endpoint = newEndpoint;
			ControlPoint = newControlPoint;
		}

		public bool IsModified =>
			math.any(Endpoint != OriginalEndpoint) ||
			math.any(ControlPoint != OriginalControlPoint) ||
			ForceNodeLess ||
			FlushMedian ||
			ForceStraightEnd;


		public float3 LeftCornerPos { get; set; }

		public float3 RightCornerPos { get; set; }

		public float3 LeftFarPos { get; set; }

		public float3 RightFarPos { get; set; }

		public Bezier4x3 LeftCurve { get; set; }

		public Bezier4x3 RightCurve { get; set; }

		public Bezier4x3 LeftFullCurve { get; set; }

		public Bezier4x3 RightFullCurve { get; set; }

		public Bezier4x3 CenterCurve { get; set; }

		public bool HasOverlayData { get; set; }

		public float3 Position => (LeftCornerPos + RightCornerPos) * 0.5f;

		public bool IsNarrow => math.distance(LeftCornerPos, RightCornerPos) < MinNarrowWidth;

		public void UpdateOverlayPositions(EntityManager em)
		{
			HasOverlayData = false;
			var segEntity = SegmentEntity;
			if (!em.HasComponent<Edge>(segEntity)) return;
			if (!em.HasComponent<Curve>(segEntity)) return;

			var edge = em.GetComponentData<Edge>(segEntity);
			bool isEnd = NodeEntity == edge.m_End;

			var rawBezier = em.GetComponentData<Curve>(segEntity).m_Bezier;
			CenterCurve = isEnd ? MathUtils.Invert(rawBezier) : rawBezier;

			if (em.HasComponent<EdgeGeometry>(segEntity))
			{
				var edgeGeo = em.GetComponentData<EdgeGeometry>(segEntity);
				Segment half = isEnd ? edgeGeo.m_End : edgeGeo.m_Start;
				var clipRange = new float2(0f, 0.5f);
				if (!isEnd)
				{
					var leftFull  = half.m_Left;
					var rightFull = half.m_Right;
					LeftCornerPos  = leftFull.a;
					RightCornerPos = rightFull.a;
					LeftCurve      = MathUtils.Cut(leftFull,  clipRange);
					RightCurve     = MathUtils.Cut(rightFull, clipRange);
					LeftFarPos     = LeftCurve.d;
					RightFarPos    = RightCurve.d;
					LeftFullCurve  = leftFull;
					RightFullCurve = rightFull;
				}
				else
				{
					var leftFull  = half.m_Right;
					var rightFull = half.m_Left;
					LeftCornerPos  = leftFull.d;
					RightCornerPos = rightFull.d;
					LeftCurve      = MathUtils.Cut(MathUtils.Invert(leftFull),  clipRange);
					RightCurve     = MathUtils.Cut(MathUtils.Invert(rightFull), clipRange);
					LeftFarPos     = LeftCurve.d;
					RightFarPos    = RightCurve.d;
					LeftFullCurve  = MathUtils.Invert(leftFull);
					RightFullCurve = MathUtils.Invert(rightFull);
				}
			}
			else
			{
				var hw = HalfWidth > 0f ? HalfWidth : 4f;

				var tangA = math.normalizesafe(CenterCurve.b - CenterCurve.a);
				var tangD = math.normalizesafe(CenterCurve.d - CenterCurve.c);
				var perpA = new float3(-tangA.z, 0f, tangA.x);
				var perpD = new float3(-tangD.z, 0f, tangD.x);

				var perpB = math.normalizesafe(perpA + perpD);
				var perpC = perpB;

				var leftFull = new Bezier4x3
				{
					a = CenterCurve.a + perpA * hw,
					b = CenterCurve.b + perpB * hw,
					c = CenterCurve.c + perpC * hw,
					d = CenterCurve.d + perpD * hw,
				};
				var rightFull = new Bezier4x3
				{
					a = CenterCurve.a - perpA * hw,
					b = CenterCurve.b - perpB * hw,
					c = CenterCurve.c - perpC * hw,
					d = CenterCurve.d - perpD * hw,
				};

				LeftCornerPos  = leftFull.a;
				RightCornerPos = rightFull.a;
				var clipRange  = new float2(0f, 0.5f);
				LeftCurve      = MathUtils.Cut(leftFull,  clipRange);
				RightCurve     = MathUtils.Cut(rightFull, clipRange);
				LeftFarPos     = LeftCurve.d;
				RightFarPos    = RightCurve.d;
				LeftFullCurve  = leftFull;
				RightFullCurve = rightFull;
			}

			HasOverlayData = true;
		}


		public void Render(
			NcOverlayRenderSystem renderer,
			OverlayData contourData, OverlayData circleData, OverlayData centerData)
		{
			if (!HasOverlayData) return;

			RenderContour(renderer, contourData);

			if (!IsNarrow)
				RenderCircle(renderer, circleData);

			RenderCenter(renderer, centerData);
		}

		public void RenderContour(
			NcOverlayRenderSystem renderer, OverlayData data, bool fullCrossbar = false)
		{
			if (!HasOverlayData) return;

			var color = data.Color ?? (Color)Colors.White;
			var width = data.Width ?? 0.2f;

			renderer.DrawCurve(color, color, 0, 0, LeftFullCurve,  width, 1);
			renderer.DrawCurve(color, color, 0, 0, RightFullCurve, width, 1);

			// Draw the crossbar at the node end.
			var lineLen = MathExtensions.LengthXZ(RightCornerPos - LeftCornerPos);
			if (lineLen > 0f)
			{
				if (fullCrossbar)
				{
					renderer.DrawLine(color, color, 0, 0,
						new Line3.Segment(LeftCornerPos, RightCornerPos), width, 1);
				}
				else
				{
					// Split to avoid the circle/ring.
					var circleT     = CircleRadius / lineLen;
					var leftEndT    = 0.5f - circleT;
					var rightStartT = 0.5f + circleT;
					if (leftEndT > 0f)
						renderer.DrawLine(color, color, 0, 0,
							new Line3.Segment(LeftCornerPos,
								math.lerp(LeftCornerPos, RightCornerPos, leftEndT)), width, 1);
					if (rightStartT < 1f)
						renderer.DrawLine(color, color, 0, 0,
							new Line3.Segment(math.lerp(LeftCornerPos, RightCornerPos, rightStartT),
								RightCornerPos), width, 1);
				}
			}

			// Draw the crossbar at the far (rear) end of the segment, away from the node.
			renderer.DrawLine(color, color, 0, 0,
				new Line3.Segment(LeftFullCurve.d, RightFullCurve.d), width, 1);
		}

		public void RenderCenter(
			NcOverlayRenderSystem renderer, OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			renderer.DrawCircle(color, color, 0f, 0,
				new float2(0f, 1f), Position, CenterRadius * 2f);
		}

		public void RenderCircle(
			NcOverlayRenderSystem renderer, OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var fill = new Color(0f, 0f, 0f, 0f);
			renderer.DrawCircle(color, fill, CircleRadius * 0.2f, 0,
				new float2(0f, 1f), Position, CircleRadius * 2f);
		}

		public void RenderGuides(
			NcOverlayRenderSystem renderer,
			OverlayData dataAllow, OverlayData dataForbidden, OverlayData dataDefault)
		{
			LeftSide?.RenderGuides(renderer, dataAllow, dataForbidden, dataDefault);
			RightSide?.RenderGuides(renderer, dataAllow, dataForbidden, dataDefault);
		}

		public float3 Direction
		{
			get
			{
				if (!HasOverlayData)
					return math.normalizesafe(ControlPoint - Endpoint);
				return MathExtensions.NormalizeXZ(
					MathUtils.Tangent(CenterCurve, 0f));
			}
		}

		public float Offset
		{
			get
			{
				if (!HasOverlayData)
				{
					var tangent = math.normalizesafe(ControlPoint - Endpoint);
					return math.dot(Endpoint - OriginalEndpoint, tangent);
				}
				var dir = MathExtensions.NormalizeXZ(
					MathUtils.Tangent(CenterCurve, 0f));
				return math.dot(Endpoint - OriginalEndpoint, dir);
			}
		}

		public bool SetByCorners(
			Bezier4x3 rawBezier,
			out float centerT, out float rotateAngle)
		{
			centerT = 0f;
			rotateAngle = 0f;

			if (LeftSide == null || RightSide == null) return false;

			var leftPos = (float3)LeftSide.RawTrajectory.Position(
				LeftSide.CurrentTempT);
			var rightPos = (float3)RightSide.RawTrajectory.Position(
				RightSide.CurrentTempT);

			var line = new StraightTrajectory(rightPos, leftPos);

			if (!IntersectionUtils.Intersect(
				rawBezier, rightPos, leftPos,
				out var t, out _))
				return false;

			centerT = t;

			var tangent = MathExtensions.NormalizeXZ(
				MathUtils.Tangent(rawBezier, t));
			var perpDir = new float3(-tangent.z, 0f, tangent.x);
			var cornerDir = MathExtensions.NormalizeXZ(leftPos - rightPos);

			float cross = perpDir.x * cornerDir.z - perpDir.z * cornerDir.x;
			float dot = math.dot(
				new float2(perpDir.x, perpDir.z),
				new float2(cornerDir.x, cornerDir.z));
			rotateAngle = math.degrees(math.atan2(cross, dot));

			return true;
		}

		public float GetCornerOffset(
			SegmentSide side, Bezier4x3 rawBezier,
			float centerT, float rotateAngle)
		{
			var position = MathUtils.Position(rawBezier, centerT);
			var tangent = MathExtensions.NormalizeXZ(
				MathUtils.Tangent(rawBezier, centerT));

			var angle = math.radians(90f + rotateAngle);
			var direction = new float3(
				tangent.x * math.cos(angle) - tangent.z * math.sin(angle),
				0f,
				tangent.x * math.sin(angle) + tangent.z * math.cos(angle));

			var rayEnd = position + direction * 100f;

			if (IntersectionUtils.IntersectRay(
				side.RawTrajectory, position, rayEnd,
				out var sideT, out _))
			{
				return math.clamp(sideT, side.MinT, side.MaxT);
			}

			return side.RawTrajectory.ClosestPoint(
				position, out _, out _);
		}

		public void SetOffset(float value, bool changeRotate = false)
		{
			_offsetValue = Mathf.Clamp(value, MinOffset, MaxOffset);
			if (changeRotate && IsMinBorderT)
				SetRotate(0f, true);
		}

		public void SetRotate(float value, bool recalculateLimits = false)
		{
			if (recalculateLimits)
				CalculateMinMaxRotate();
			NormalizeRotateLimits();
			_rotateValue = Mathf.Clamp(value, MinRotate, MaxRotate);
		}

		private void NormalizeRotateLimits()
		{
			if (float.IsNaN(MinRotate) || float.IsNaN(MaxRotate)
				|| float.IsInfinity(MinRotate) || float.IsInfinity(MaxRotate))
			{
				MinRotate = NodeStyle.MinRotate;
				MaxRotate = NodeStyle.MaxRotate;
				return;
			}

			if (MinRotate > MaxRotate)
			{
				var temp = MinRotate;
				MinRotate = MaxRotate;
				MaxRotate = temp;
			}
		}

		private void SetPossibleOffset(NodeStyle style)
		{
			if (style.SupportOffset == SupportOption.None)
			{
				MinPossibleOffset = style.DefaultOffset;
				MaxPossibleOffset = style.DefaultOffset;
			}
			else
			{
				MinPossibleOffset = NodeStyle.MinOffset;
				MaxPossibleOffset = NodeStyle.MaxOffset;
			}
		}

		public void SetKeepDefaults(NodeStyle style)
		{
			KeepDefaults = true;
			LeftPosDelta = style.DefaultPosDelta;
			RightPosDelta = style.DefaultPosDelta;
			LeftDirDelta = style.DefaultDirDelta;
			RightDirDelta = style.DefaultDirDelta;
		}


		public void ResetToDefault(
			NodeStyle style, Mode mode,
			bool forceStyle, bool forceMode)
		{
			var oldMode = Mode;
			if (style.SupportMode == SupportOption.None
				|| forceMode || IsUntouchable)
				Mode = style.DefaultMode;
			else
				Mode = mode;

			var freeModeSwitched =
				(oldMode == Mode.FreeForm) ^ (Mode == Mode.FreeForm);

			if (style.SupportMarking == SupportOption.None
				|| forceStyle || IsUntouchable)
				NoMarkings = style.DefaultNoMarking;

			if (style.SupportForceNodeless == SupportOption.None
				|| forceStyle || IsUntouchable)
				ForceNodeLess = style.DefaultForceNodeLess;

			switch (Mode)
			{
				case Mode.Flat:
				case Mode.Slope:
				{
					if (style.SupportSlope == SupportOption.None
						|| forceStyle || IsUntouchable)
						SlopeAngle = style.DefaultSlope;
					if (style.SupportShift == SupportOption.None
						|| forceStyle || IsUntouchable)
						Shift = style.DefaultShift;
					if (style.SupportStretch == SupportOption.None
						|| forceStyle || IsUntouchable)
						Stretch = style.DefaultStretch;
					if (style.SupportCollision == SupportOption.None
						|| forceStyle || IsUntouchable)
						Collision = style.GetDefaultCollision(this);
					if (style.SupportFollowMainSlope == SupportOption.None
						|| forceStyle || IsUntouchable)
						FollowSlope = style.DefaultFollowSlope;
					if (style.SupportDeltaHeight == SupportOption.None
						|| forceStyle || IsUntouchable)
						DeltaHeight = style.DefaultDeltaHeight;

					SetPossibleOffset(style);

					if (style.SupportRotate == SupportOption.None
						|| forceStyle || !IsRotateChangeable)
						SetRotate(style.DefaultRotate);
					if (style.SupportOffset == SupportOption.None)
						SetOffset(style.DefaultOffset);
					else if (forceStyle || IsUntouchable)
						SetOffset(GetMinCornerOffset(style.DefaultOffset));
					else
						SetOffset(_offsetValue);
					break;
				}
				case Mode.FreeForm:
				{
					if (style.SupportCornerDelta == SupportOption.None
						|| forceStyle || IsUntouchable || freeModeSwitched)
					{
						LeftPosDelta = style.DefaultPosDelta;
						RightPosDelta = style.DefaultPosDelta;
						LeftDirDelta = style.DefaultDirDelta;
						RightDirDelta = style.DefaultDirDelta;
					}
					if (style.SupportCornerFlatEnd == SupportOption.None
						|| forceStyle || IsUntouchable || freeModeSwitched)
					{
						LeftFlatEnd = style.DefaultFlatEnd;
						RightFlatEnd = style.DefaultFlatEnd;
					}
					break;
				}
			}

			if (forceStyle || style.ForceKeepDefault || freeModeSwitched)
				KeepDefaults = true;
		}


		public void CalculateMain()
		{
			CalculateSegmentLimit();
			CalculateOffset();
			LeftSide?.CalculateMain();
			RightSide?.CalculateMain();
		}

		public void CalculateNotMain(BezierTrajectory left, BezierTrajectory right)
		{
			CalculateSegmentLimit();
			CalculateOffset();

			if (IsDecoration || IsMainRoad
				|| Mode == Mode.FreeForm || FollowSlope == false)
			{
				LeftSide?.CalculateMain();
				RightSide?.CalculateMain();
			}
			else
			{
				LeftSide?.CalculateNotMain(left, right);
				RightSide?.CalculateNotMain(left, right);
			}
		}

		public static void AfterCalculateStatic(
			SegmentEndData start, SegmentEndData end)
		{
			if (start != null && end != null)
			{
				SegmentSide.FixBend(start.LeftSide, end.RightSide);
				SegmentSide.FixBend(end.LeftSide, start.RightSide);
			}
		}

		public void AfterCalculate()
		{
			LeftSide?.AfterCalculate();
			RightSide?.AfterCalculate();
			CalculatePositionAndDirection();
			UpdateVehicleTwist();
		}

		internal void CalculateSegmentLimit()
		{
			if (LeftSide == null || RightSide == null) return;

			var startLimitLine = new StraightTrajectory(
				LeftSide.MinTempPos, RightSide.MinTempPos);
			var endLimitLine = new StraightTrajectory(
				LeftSide.MaxTempPos, RightSide.MaxTempPos);

			var segmentMinT = Intersection.CalculateSingle(
				RawSegmentBezier, startLimitLine, out var minFirstT, out _)
				? minFirstT : 0f;
			var segmentMaxT = Intersection.CalculateSingle(
				RawSegmentBezier, endLimitLine, out var maxFirstT, out _)
				? maxFirstT : 1f;

			MinOffset = Mathf.Max(
				RawSegmentBezier.Distance(0f, segmentMinT),
				MinPossibleOffset);
			MaxOffset = Mathf.Min(
				RawSegmentBezier.Distance(0f, segmentMaxT),
				MaxPossibleOffset);

			if (OpposingOffset >= 0f)
			{
				const float clearance = 1f;
				var maxFromOpposing = RawSegmentBezier.Length
					- OpposingOffset - clearance;
				MaxOffset = Mathf.Min(MaxOffset,
					Mathf.Max(MaxOffset > 0f ? 0f : MaxOffset, maxFromOpposing));
			}

			SegmentBezier = (BezierTrajectory)
				RawSegmentBezier.Cut(0f, segmentMaxT);
		}

		private void CalculateMinMaxRotate()
		{
			if (LeftSide == null || RightSide == null) return;

			var t = OffsetT;
			var position = RawSegmentBezier.Position(t);
			var direction = Vector3.Cross(
				RawSegmentBezier.Tangent(t), Vector3.up).normalized;

			var startLeft = GetAngle(
				LeftSide.MinTempPos - position, direction);
			var endLeft = GetAngle(
				LeftSide.MaxTempPos - position, direction);
			var startRight = GetAngle(
				position - RightSide.MinTempPos, direction);
			var endRight = GetAngle(
				position - RightSide.MaxTempPos, direction);

			MinRotate = Mathf.Clamp(
				Mathf.Max(startLeft, endRight),
				NodeStyle.MinRotate, NodeStyle.MaxRotate);
			MaxRotate = Mathf.Clamp(
				Mathf.Min(endLeft, startRight),
				NodeStyle.MinRotate, NodeStyle.MaxRotate);
			NormalizeRotateLimits();
		}

		internal void CalculateOffset()
		{
			if (LeftSide == null || RightSide == null) return;

			if (KeepDefaults)
			{
				LeftSide.RawT = LeftSide.DefaultT;
				RightSide.RawT = RightSide.DefaultT;
				SetByCornersCs1();
			}
			else
			{
				SetOffset(_offsetValue);
				SetRotate(_rotateValue, true);
				var t = OffsetT;
				LeftSide.RawT = GetCornerOffsetCs1(LeftSide, t);
				RightSide.RawT = GetCornerOffsetCs1(RightSide, t);
			}
		}


		private void SetByCornersCs1(SideType? prioritySide = null)
		{
			if (LeftSide == null || RightSide == null) return;

			var leftPosition = LeftSide.RawTrajectory.Position(
				LeftSide.CurrentTempT);
			var rightPosition = RightSide.RawTrajectory.Position(
				RightSide.CurrentTempT);

			var line = new StraightTrajectory(rightPosition, leftPosition);
			var intersect = Intersection.CalculateSingle(
				RawSegmentBezier, line, out var t, out _);

			if (!intersect && prioritySide != null)
			{
				var side = this[prioritySide.Value];
				var anotherSide = this[prioritySide.Value.Invert()];
				var sidePosition = side.RawTrajectory.Position(
					side.CurrentTempT);
				var position = RawSegmentBezier.Position(
					0.05f / RawSegmentBezier.Length);

				if (Intersection.CalculateSingle(
					anotherSide.RawTrajectory,
					new StraightTrajectory(sidePosition, position, false),
					out var anotherT, out _))
				{
					anotherSide.RawT = Mathf.Clamp(
						anotherT, anotherSide.MinT, anotherSide.MaxT);
					t = 0f;
					intersect = true;
				}
			}

			if (intersect)
			{
				var offset = t == 0f ? 0f
					: RawSegmentBezier.Distance(0f, t);
				SetOffset(offset);
				var tangentDir = RawSegmentBezier.Tangent(t)
					.MakeFlatNormalized();
				var direction = Vector3.Cross(tangentDir, Vector3.up);
				var rotate = GetAngle(line.Direction, direction);
				SetRotate(rotate, true);
			}
			else
			{
				SetOffset(0f);
				var additional = new StraightTrajectory(
					RawSegmentBezier.StartPosition,
					RawSegmentBezier.StartPosition
						- RawSegmentBezier.StartDirection, false);
				if (Intersection.CalculateSingle(
					additional, line, out t, out _)
					&& Math.Abs(t) <= 0.05f)
					SetRotate(_rotateValue, true);
				else
					SetRotate(0f, true);
			}
		}


		private float GetAngle(Vector3 cornerDir, Vector3 segmentDir)
		{
			var first = MathExtensions.NormalizeXZ(cornerDir);
			var second = MathExtensions.NormalizeXZ(segmentDir);
			var sign = -math.sign(MathExtensions.CrossXZ(first, second));
			var angle = math.acos(math.clamp(
				MathExtensions.DotXZ(first, second), -1f, 1f));
			return sign * math.degrees(angle);
		}


		private float GetCornerOffsetCs1(SegmentSide side, float t)
		{
			if (side == null) return t;

			var position = RawSegmentBezier.Position(t);
			var direction = RawSegmentBezier.Tangent(t)
				.MakeFlatNormalized()
				.TurnDeg(90 + _rotateValue, true);

			var line = new StraightTrajectory(
				position, position + direction, false);
			var intersections = Intersection.Calculate(
				side.RawTrajectory, line);

			if (intersections.Any(i => i.IsIntersect))
			{
				var closest = intersections.Aggregate(
					(i, j) => Mathf.Abs(i.FirstT - t)
						< Mathf.Abs(j.FirstT - t) ? i : j);
				return closest.FirstT;
			}
			else if (_rotateValue == 0f)
				return t <= 0.5f ? 0f : 1f;
			else
				return side.Type == SideType.Left ^ _rotateValue > 0f
					? 0f : 1f;
		}


		private void CalculatePositionAndDirection()
		{
			if (LeftSide == null || RightSide == null) return;

			var line = new StraightTrajectory(
				LeftSide.StartPos, RightSide.StartPos);
			float t;

			if (Mode == Mode.FreeForm)
				t = 0.5f;
			else if (Intersection.CalculateSingle(
				line, RawSegmentBezier, out var firstT, out _))
				t = firstT;
			else if (Intersection.CalculateSingle(
				line, new StraightTrajectory(
					RawSegmentBezier.StartPosition,
					RawSegmentBezier.StartPosition
						+ RawSegmentBezier.StartDirection, false),
				out firstT, out _))
				t = firstT;
			else
				t = 0.5f;

			CalculatedPosition = line.Position(t);
			CalculatedDirection = MathExtensions.NormalizeXZ(
				(Vector3)(LeftSide.StartDir * t
					+ RightSide.StartDir * (1 - t)));
		}

		private void UpdateVehicleTwist()
		{
			if (LeftSide == null || RightSide == null) return;
			var diff = RightSide.StartPos - LeftSide.StartPos;
			VehicleTwist = Mathf.Atan2(
				diff.y, MathExtensions.LengthXZ(diff)) * Mathf.Rad2Deg;
		}


		private struct SideLimits
		{
			public SegmentSide Side;
			public float? MainMinT;
			public float? AdditionalMinT;
			public float? DefaultT;

			public SideLimits(SegmentSide side)
			{
				this.Side = side;
				MainMinT = 0f;
				AdditionalMinT = null;
				DefaultT = 0f;
			}

			public float FinalMinT
			{
				get
				{
					if (Side.SegmentData.Collision == false)
						return 0f;
					else if (MainMinT != null)
						return Side.FromMainT(MainMinT.Value);
					else if (AdditionalMinT != null)
						return Side.FromAdditionalT(AdditionalMinT.Value);
					else
						return 0f;
				}
			}

			public float FinalDefaultT =>
				DefaultT != null
					? Side.FromMainT(DefaultT.Value)
					: Side.MainT;

			public bool MinFound =>
				MainMinT != null || AdditionalMinT != null;
		}

		private struct SegmentLimits
		{
			public SideLimits Left;
			public SideLimits Right;

			public SegmentLimits(SegmentEndData data)
			{
				Left = new SideLimits(data.LeftSide);
				Right = new SideLimits(data.RightSide);
			}
		}

		private static void GetMainMinLimit(
			SegmentEndData leftData, SegmentEndData rightData,
			int count,
			ref SideLimits leftLimit, ref SideLimits rightLimit)
		{
			var iBezier = leftData.LeftSide.MainTrajectory;
			var jBezier = rightData.RightSide.MainTrajectory;

			if (Intersection.CalculateSingle(
				iBezier, jBezier, out var leftMinT, out var rightMinT))
			{
				leftLimit.MainMinT = leftMinT;
				rightLimit.MainMinT = rightMinT;
				return;
			}

			if (count == 2)
			{
				var middleDir =
					iBezier.StartPosition - jBezier.StartPosition;
				if (MathExtensions.NormalizeDotXZ(
						iBezier.StartDirection, middleDir) >= 0.999f
					&& MathExtensions.NormalizeDotXZ(
						middleDir, -jBezier.StartDirection) >= 0.999f)
				{
					leftLimit.MainMinT = 0f;
					rightLimit.MainMinT = 0f;
					return;
				}
			}

			GetMainMinLimitSide(leftData, rightData, SideType.Left,
				ref leftLimit.MainMinT, ref rightLimit.AdditionalMinT);
			GetMainMinLimitSide(rightData, leftData, SideType.Right,
				ref rightLimit.MainMinT, ref leftLimit.AdditionalMinT);
		}

		private static void GetMainMinLimitSide(
			SegmentEndData data, SegmentEndData otherData,
			SideType side,
			ref float? mainMinT, ref float? otherAdditionalMinT)
		{
			var bezier = data[side].MainTrajectory;
			var line = otherData[side.Invert()].AdditionalTrajectory;

			if (Intersection.CalculateSingle(
				bezier, line, out var minT, out var lineT))
			{
				otherAdditionalMinT = lineT;

				if (lineT <= 16f / line.Length)
				{
					var dir = bezier.Tangent(minT);
					var dot2 = MathExtensions.NormalizeDotXZ(
						dir, line.StartDirection);
					var cross2 = MathExtensions.NormalizeCrossXZ(
						dir, line.StartDirection);
					var minAngle = Mathf.Clamp(
						1f - lineT / 1600f, 0.99f, 0.999f);
					if (Mathf.Abs(dot2) < minAngle
						&& (cross2 >= 0f ^ dot2 >= 0f
							^ side == SideType.Left))
					{
						mainMinT = minT;
						return;
					}
				}
			}

			var endLine = new StraightTrajectory(
				otherData.LeftSide.MainTrajectory.EndPosition,
				otherData.RightSide.MainTrajectory.EndPosition);
			endLine = (StraightTrajectory)endLine.Cut(0.01f, 0.99f);
			if (Intersection.CalculateSingle(
				bezier, endLine, out minT, out _))
			{
				mainMinT = minT;
				return;
			}

			var startLine = new StraightTrajectory(
				otherData.LeftSide.MainTrajectory.StartPosition,
				otherData.RightSide.MainTrajectory.StartPosition);
			startLine = (StraightTrajectory)startLine.Cut(0.01f, 0.99f);
			if (Intersection.CalculateSingle(
				bezier, startLine, out minT, out _))
			{
				mainMinT = minT;
				return;
			}

			mainMinT = null;
		}

		private static void GetSubMinLimit(
			ITrajectory main, ITrajectory sub,
			SideType side, ref float? defaultT)
		{
			var dot = MathExtensions.DotXZ(
				MathExtensions.NormalizeXZ(main.StartDirection),
				MathExtensions.NormalizeXZ(sub.StartDirection));
			if (dot >= 0f)
			{
				var mainNormal = Vector3.Cross(
					main.StartDirection, Vector3.up);
				var subNormal = Vector3.Cross(
					sub.StartDirection, Vector3.up);

				var mainLine = new StraightTrajectory(
					main.StartPosition,
					main.StartPosition + mainNormal, false);
				var subLine = new StraightTrajectory(
					sub.StartPosition,
					sub.StartPosition + subNormal, false);

				if (!Intersection.CalculateSingle(
					mainLine, subLine, out var aLineT, out _))
					return;

				var point = mainLine.Position(aLineT);
				var mirror = sub.StartDirection
					- main.StartDirection * dot * 2f;
				var mirrorNormal = Vector3.Cross(mirror, Vector3.up);
				var halfWidth = MathExtensions.LengthXZ(
					sub.StartPosition - point);

				sub = new BezierTrajectory(
					(float3)point + (float3)(
						(side == SideType.Left ? halfWidth : -halfWidth)
						* mirrorNormal),
					(float3)mirror,
					(float3)sub.EndPosition,
					(float3)sub.EndDirection,
					new BezierTrajectory.Data(true, true, true));
			}

			if (Intersection.CalculateSingle(
				main, sub, out var t, out _))
			{
				defaultT = Mathf.Max(defaultT ?? 0f, t);
				return;
			}

			if (Intersection.CalculateSingle(
				main, new StraightTrajectory(
					sub.StartPosition,
					sub.StartPosition - sub.StartDirection * 16f),
				out t, out _))
			{
				defaultT = Mathf.Max(defaultT ?? 0f, t);
			}
		}

		private static void CorrectDefaultOffset(
			ITrajectory trajectory, ref float? defaultT,
			bool alwaysDefault, float defaultOffset,
			float minCornerOffset, float additionalOffset)
		{
			if (defaultT == null || alwaysDefault)
				defaultT = Mathf.Max(defaultT ?? 0f,
					trajectory.Travel(
						Mathf.Min(defaultOffset, minCornerOffset)));

			var distance = trajectory.Distance(0f, defaultT.Value);
			defaultT = trajectory.Travel(
				defaultT.Value,
				Mathf.Max(minCornerOffset - distance, additionalOffset));
		}

		public static void UpdateMinLimits(
			NodeData data, IReadOnlyList<SegmentEndData> segmentEnds)
		{
			var endDatas = segmentEnds
				.OrderBy(s => s.AbsoluteAngle)
				.ToArray();
			var count = endDatas.Length;

			var limits = new SegmentLimits[count];
			for (var i = 0; i < count; i++)
				limits[i] = new SegmentLimits(endDatas[i]);

			if (count >= 2 && !data.IsMiddleNode)
			{
				for (var leftI = 0; leftI < count; leftI++)
				{
					if (!GetNextIndex(endDatas, leftI, out var rightI))
						continue;

					GetMainMinLimit(endDatas[leftI], endDatas[rightI], count,
						ref limits[leftI].Left, ref limits[rightI].Right);
					limits[leftI].Left.DefaultT = limits[leftI].Left.MainMinT;
					limits[rightI].Right.DefaultT = limits[rightI].Right.MainMinT;

					var leftDir = MathExtensions.NormalizeXZ(
						(float3)endDatas[leftI].RawSegmentBezier.StartDirection);
					var rightDir = MathExtensions.NormalizeXZ(
						(float3)endDatas[rightI].RawSegmentBezier.StartDirection);
					var cross = MathExtensions.CrossXZ(leftDir, rightDir);
					var dot = MathExtensions.DotXZ(leftDir, rightDir);

					if ((cross > 0f || dot < -0.75f)
						&& (count > 2 || (dot > -0.999f && cross > 0.001f)))
					{
						if (GetPrevIndex(endDatas, leftI, out var prevLeftI))
							GetSubMinLimit(
								endDatas[leftI].RightSide.MainTrajectory,
								endDatas[prevLeftI].LeftSide.MainTrajectory,
								SideType.Left, ref limits[leftI].Left.DefaultT);

						if (GetNextIndex(endDatas, rightI, out var nextRightI))
							GetSubMinLimit(
								endDatas[rightI].LeftSide.MainTrajectory,
								endDatas[nextRightI].RightSide.MainTrajectory,
								SideType.Right, ref limits[rightI].Right.DefaultT);
					}
				}

				if (count >= 3)
				{
					for (var currentI = 0; currentI < count; currentI++)
					{
						if (!GetPrevIndex(endDatas, currentI, out var prevI)
							|| !GetNextIndex(endDatas, currentI, out var nextI)
							|| prevI == nextI)
							continue;

						var prevMin = math.saturate(limits[prevI].Left.MainMinT ?? 0f);
						var nextMin = math.saturate(limits[nextI].Right.MainMinT ?? 0f);
						var prevBezier = endDatas[prevI].LeftSide.MainTrajectory;
						var nextBezier = endDatas[nextI].RightSide.MainTrajectory;

						var limitBezier = new BezierTrajectory(
							prevBezier.Position(prevMin), -prevBezier.Tangent(prevMin),
							nextBezier.Position(nextMin), -nextBezier.Tangent(nextMin),
							new BezierTrajectory.Data(true, true, true));

						if (Intersection.CalculateSingle(
							endDatas[currentI].LeftSide.MainTrajectory,
							limitBezier, out var leftT, out _))
						{
							limits[currentI].Left.MainMinT =
								math.max(limits[currentI].Left.MainMinT ?? 0f, leftT);
							limits[currentI].Left.DefaultT =
								math.max(limits[currentI].Left.DefaultT ?? 0f, leftT);
						}

						if (Intersection.CalculateSingle(
							endDatas[currentI].RightSide.MainTrajectory,
							limitBezier, out var rightT, out _))
						{
							limits[currentI].Right.MainMinT =
								math.max(limits[currentI].Right.MainMinT ?? 0f, rightT);
							limits[currentI].Right.DefaultT =
								math.max(limits[currentI].Right.DefaultT ?? 0f, rightT);
						}
					}
				}

				for (var currentI = 0; currentI < count; currentI++)
				{
					if ((limits[currentI].Left.DefaultT == null)
						!= (limits[currentI].Right.DefaultT == null))
					{
						if (limits[currentI].Left.DefaultT == null)
						{
							if (limits[currentI].Right.DefaultT.Value == 0)
								limits[currentI].Left.DefaultT = 0;
						}
						else if (limits[currentI].Right.DefaultT == null)
						{
							if (limits[currentI].Left.DefaultT.Value == 0)
								limits[currentI].Right.DefaultT = 0;
						}
					}

					var minCornerOffset =
						endDatas[currentI].GetMinCornerOffset(data.Style.DefaultOffset);
					var defaultOffset = endDatas[currentI].HalfWidth < 4f ? 0f : 8f;
					var additionalOffset = data.Style.AdditionalOffset;

					CorrectDefaultOffset(
						endDatas[currentI].LeftSide.MainTrajectory,
						ref limits[currentI].Left.DefaultT,
						count == 2, defaultOffset, minCornerOffset, additionalOffset);

					CorrectDefaultOffset(
						endDatas[currentI].RightSide.MainTrajectory,
						ref limits[currentI].Right.DefaultT,
						count == 2, defaultOffset, minCornerOffset, additionalOffset);

					if (!limits[currentI].Left.MinFound
						&& GetPrevIndex(endDatas, currentI, out var prevI))
					{
						if (Intersection.CalculateSingle(
							endDatas[currentI].LeftSide.AdditionalTrajectory,
							endDatas[prevI].RightSide.RawTrajectory,
							out var leftT, out _))
							limits[currentI].Left.AdditionalMinT = leftT;
					}

					if (!limits[currentI].Right.MinFound
						&& GetNextIndex(endDatas, currentI, out var nextI))
					{
						if (Intersection.CalculateSingle(
							endDatas[currentI].RightSide.AdditionalTrajectory,
							endDatas[nextI].LeftSide.RawTrajectory,
							out var rightT, out _))
							limits[currentI].Right.AdditionalMinT = rightT;
					}
				}
			}
			else if (count == 1)
			{
				limits[0].Left.MainMinT = null;
				limits[0].Right.MainMinT = null;
			}

			for (var i = 0; i < count; i++)
			{
				var endData = endDatas[i];

				if (endData.IsNodeLess)
				{
					endData.LeftSide.MinT = limits[i].Left.FinalMinT;
					endData.RightSide.MinT = limits[i].Right.FinalMinT;
				}
				else if (endData.Mode == Mode.FreeForm)
				{
					endData.LeftSide.MinT = endData.LeftSide.MainT;
					endData.RightSide.MinT = endData.RightSide.MainT;
				}
				else
				{
					endData.LeftSide.MinT = limits[i].Left.FinalMinT;
					endData.RightSide.MinT = limits[i].Right.FinalMinT;
				}

				if (endData.IsNodeLess)
				{
					endData.LeftSide.DefaultT = endData.LeftSide.MainT;
					endData.RightSide.DefaultT = endData.RightSide.MainT;
				}
				else if (endData.Mode == Mode.FreeForm)
				{
					endData.LeftSide.DefaultT = limits[i].Left.FinalDefaultT;
					endData.RightSide.DefaultT = limits[i].Right.FinalDefaultT;
				}
				else if (count >= 2)
				{
					endData.LeftSide.DefaultT = limits[i].Left.FinalDefaultT;
					endData.RightSide.DefaultT = limits[i].Right.FinalDefaultT;
				}
				else
				{
					endData.LeftSide.DefaultT = endData.LeftSide.MainT;
					endData.RightSide.DefaultT = endData.RightSide.MainT;
				}
			}
		}

		public static void UpdateMaxLimits(
			SegmentEndData start, SegmentEndData end)
		{
			if (start == null)
			{
				SetNoMaxLimits(end);
				return;
			}
			if (end == null)
			{
				SetNoMaxLimits(start);
				return;
			}
			SetMaxLimits(start, end, SideType.Left);
			SetMaxLimits(start, end, SideType.Right);

			static void SetNoMaxLimits(SegmentEndData segmentEnd)
			{
				if (segmentEnd != null)
				{
					segmentEnd.LeftSide.MaxT = 1f;
					segmentEnd.RightSide.MaxT = 1f;
				}
			}

			static void SetMaxLimits(
				SegmentEndData start2, SegmentEndData end2,
				SideType side)
			{
				var startSide = start2[side];
				var endSide = end2[side.Invert()];
				var startT = start2.GetCornerOffsetCs1(
					startSide, start2.OffsetT);
				var endT = end2.GetCornerOffsetCs1(
					endSide, end2.OffsetT);
				var startMainT = startSide.ToMainT(startT);
				var endMainT = endSide.ToMainT(endT);

				if (startMainT + endMainT > 1f)
				{
					var delta = (startMainT + endMainT - 1f) / 2;
					startMainT -= delta;
					endMainT -= delta;
				}

				startT = Mathf.Clamp01(
					startSide.FromMainT(1f - endMainT));
				endT = Mathf.Clamp01(
					endSide.FromMainT(1f - startMainT));

				startSide.MaxT = startT;
				endSide.MaxT = endT;
			}
		}

		private static bool GetPrevIndex(
			SegmentEndData[] endDatas, int index, out int prev)
		{
			prev = index.PrevIndex(endDatas.Length);
			while (prev != index && endDatas[prev].Collision == false)
				prev = prev.PrevIndex(endDatas.Length);
			return prev != index;
		}

		private static bool GetNextIndex(
			SegmentEndData[] endDatas, int index, out int next)
		{
			next = index.NextIndex(endDatas.Length);
			while (next != index && endDatas[next].Collision == false)
				next = next.NextIndex(endDatas.Length);
			return next != index;
		}


		public float GetMinCornerOffset(float styleOffset)
		{
			return Mathf.Clamp(
				Mathf.Max(HalfWidth, styleOffset),
				MinPossibleOffset, MaxPossibleOffset);
		}

		public void GetCorner(
			SideType sideType,
			out Vector3 position, out Vector3 direction)
		{
			var side = sideType == SideType.Left ? LeftSide : RightSide;
			position = side.StartPos;
			direction = side.StartDir;
		}

		public void MakeStraight(float targetAngle = 0f)
		{
			if (LeftSide == null || RightSide == null) return;
			if (!KeepDefaults && _rotateValue == targetAngle) return;

			KeepDefaults = false;

			if (MinRotate <= targetAngle && targetAngle <= MaxRotate)
			{
				SetRotate(targetAngle);
			}
			else
			{
				// Binary search for the minimum offset at which targetAngle becomes valid,
				// rather than jumping straight to the corner positions.
				var leftT  = GetStraightT(LeftSide);
				var rightT = GetStraightT(RightSide);
				float targetT = Mathf.Max(leftT, rightT);

				float loT = OffsetT;
				float hiT = targetT;

				for (int i = 0; i < 16; i++)
				{
					float midT = (loT + hiT) * 0.5f;
					SetOffset(RawSegmentBezier.Distance(0f, midT));
					CalculateMinMaxRotate();
					if (MinRotate <= targetAngle && targetAngle <= MaxRotate)
						hiT = midT;
					else
						loT = midT;
				}

				// Apply the minimal valid offset and target rotation.
				SetOffset(RawSegmentBezier.Distance(0f, hiT));
				SetRotate(targetAngle, true);
			}
		}

		private float GetStraightT(SegmentSide side)
		{
			var position  = side.RawTrajectory.Position(side.CurrentTempT);
			var direction = side.RawTrajectory.Tangent(side.CurrentTempT).Turn90(true);
			var line = new StraightTrajectory(position, position + direction, false);
			return Intersection.CalculateSingle(RawSegmentBezier, line, out var t, out _) ? t : 0f;
		}

		public static void FixMiddle(
			SegmentEndData first, SegmentEndData second)
		{
			if (first?.LeftSide == null || second?.RightSide == null)
				return;
			SegmentSide.FixMiddle(first.LeftSide, second.RightSide);
			SegmentSide.FixMiddle(first.RightSide, second.LeftSide);
		}
	}
}
