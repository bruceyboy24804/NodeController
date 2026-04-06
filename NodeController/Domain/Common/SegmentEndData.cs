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

	/// <summary>
	/// Stores per-segment-end modification data. CS2 equivalent of the CS1 SegmentEndData class.
	/// Each segment has two ends (one at each node), and each end has left/right sides.
	///
	/// Modifications are stored as bezier deltas:
	/// - EndpointDelta: offset applied to the endpoint (a for start, d for end)
	/// - ControlPointDelta: offset applied to the control handle (b for start, c for end)
	/// Tool modes write these after modifying the ECS Curve directly.
	/// </summary>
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

		/// <summary>
		/// When true, RecalculateNode skips re-reading ECS state
		/// for this segment end. Used during drag operations to
		/// prevent the feedback loop where writing Curve → game
		/// recalculates EdgeGeometry → we re-read stale data.
		/// </summary>
		public bool SkipInitialize { get; set; }

		/// <summary>
		/// True after the first call to InitializeSegmentEnd.
		/// When true, InitializeSegmentEnd skips re-reading
		/// OriginalEndpoint/Endpoint from the ECS Curve (which the game
		/// may have regenerated, wiping our modifications) and only
		/// refreshes trajectory/flag data instead.
		/// </summary>
		public bool HasBaseline { get; set; }

		public float Width { get; set; }
		public float HalfWidth { get; set; }

		/// <summary>
		/// The modified endpoint (a for start node, d for end node).
		/// </summary>
		public float3 Endpoint { get; set; }

		/// <summary>
		/// The modified control handle (b for start node, c for end node).
		/// </summary>
		public float3 ControlPoint { get; set; }

		/// <summary>
		/// The original (unmodified) endpoint from the game's baseline.
		/// </summary>
		public float3 OriginalEndpoint { get; set; }

		/// <summary>
		/// The original (unmodified) control handle from the game's baseline.
		/// </summary>
		public float3 OriginalControlPoint { get; set; }

		/// <summary>
		/// Computed delta: Endpoint - OriginalEndpoint.
		/// </summary>
		public float3 EndpointDelta => Endpoint - OriginalEndpoint;

		/// <summary>
		/// Computed delta: ControlPoint - OriginalControlPoint.
		/// </summary>
		public float3 ControlPointDelta => ControlPoint - OriginalControlPoint;

		// --- CS1 trajectory data ---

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

		// --- CS1 backing fields ---

		private float offsetValue;
		private float rotateValue;
		private bool keepDefault;
		private float slopeValue;
		private float twistValue;
		private float shiftValue;
		private float stretchValue = 1f;
		private bool? collisionValue;
		private bool forceNodeLessValue;
		private bool? followSlopeValue;

		public bool? NoMarkings { get; set; }
		public Mode Mode { get; set; } = Mode.Flat;
		public CrosswalkMode CrosswalkMode { get; set; } = CrosswalkMode.Default;

		public float OffsetValue
		{
			get => offsetValue;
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
				if (offsetValue == 0f) return 0f;
				var length = RawSegmentBezier.Length;
				if (offsetValue >= length) return 1f;
				return RawSegmentBezier.Travel(offsetValue);
			}
		}

		public float MinPossibleOffset { get; private set; } = NodeStyle.MinOffset;
		public float MaxPossibleOffset { get; private set; } = NodeStyle.MaxOffset;
		public float MinOffset { get; private set; } = NodeStyle.MinOffset;
		public float MaxOffset { get; private set; } = NodeStyle.MaxOffset;

		/// <summary>
		/// The offset already consumed by the segment end at the other node of
		/// this segment. Set by the manager before CalculateSegmentLimit so that
		/// MaxOffset is clamped to prevent the two ends from crossing each other.
		/// -1 means not set (no cap applied).
		/// </summary>
		public float OpposingOffset { get; set; } = -1f;

		private float RotateValue
		{
			get => rotateValue;
			set
			{
				SetRotate(value);
				KeepDefaults = false;
			}
		}

		private float MinRotate { get; set; }
		private float MaxRotate { get; set; }
		public float RawRotateValue => rotateValue;
		public float MinRotateAngle => Mode != Mode.FreeForm ? MinRotate : -180f;
		public float MaxRotateAngle => Mode != Mode.FreeForm ? MaxRotate : 180f;

		public float RotateAngle
		{
			get
			{
				if (Mode != Mode.FreeForm) return rotateValue;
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

					// Also rotate the corner positions around the segment center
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
			get => Mode != Mode.FreeForm ? slopeValue : 0f;
			set => slopeValue = value;
		}

		public float TwistAngle
		{
			get
			{
				if (Mode != Mode.FreeForm) return twistValue;
				var leftPos = LeftSide.StartPos;
				var rightPos = RightSide.StartPos;
				var deltaH = rightPos.y - leftPos.y;
				var distance = math.length((float3)rightPos - (float3)leftPos);
				return math.degrees(math.asin(deltaH / distance));
			}
			set
			{
				if (Mode != Mode.FreeForm)
				{
					twistValue = value;
				}
				else
				{
					var direction = (float3)(RightSide.StartPos - LeftSide.StartPos);
					var halfWidth = math.length(direction) * 0.5f;
					direction = direction.MakeFlatNormalized();
					var normal = direction.Turn90(false);
					direction = (float3)(UnityEngine.Quaternion.AngleAxis(value, (UnityEngine.Vector3)normal)
						* (UnityEngine.Vector3)direction);
					var center = (float3)CalculatedPosition;

					var leftPos = center - direction * halfWidth;
					var leftDelta = leftPos - (float3)LeftSide.OriginalPos;
					LeftSide.PosDelta = LeftSide.FromAbsoluteDeltaPos(leftDelta);

					var rightPos = center + direction * halfWidth;
					var rightDelta = rightPos - (float3)RightSide.OriginalPos;
					RightSide.PosDelta = RightSide.FromAbsoluteDeltaPos(rightDelta);
				}
			}
		}

		public float Shift
		{
			get => Mode != Mode.FreeForm
				? shiftValue
				: (RightPosDelta.z + LeftPosDelta.z) * 0.5f;
			set
			{
				if (Mode != Mode.FreeForm)
				{
					shiftValue = value;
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
			get => Mode != Mode.FreeForm
				? stretchValue
				: MathExtensions.LengthXZ(
					RightSide.StartPos - LeftSide.StartPos) / (HalfWidth * 2f);
			set
			{
				if (Mode != Mode.FreeForm)
				{
					stretchValue = value;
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

		public bool? Collision
		{
			get => (Mode == Mode.FreeForm || IsNodeLess) ? false : collisionValue;
			set => collisionValue = value;
		}

		public bool? FollowSlope
		{
			get => IsMainRoad ? true : followSlopeValue;
			set => followSlopeValue = value;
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
			get => keepDefault;
			set => keepDefault = value;
		}

		public float WidthRatio => Mode switch
		{
			Mode.Flat => Stretch,
			Mode.Slope => Stretch * math.cos(math.radians(TwistAngle)),
			Mode.FreeForm => 1f,
			_ => 1f,
		};

		public float HeightRatio =>
			Mode != Mode.Flat ? math.tan(math.radians(TwistAngle)) : 0f;

		public bool IsStartBorderOffset => offsetValue == MinOffset;
		public bool IsEndBorderOffset => offsetValue == MaxOffset;

		public bool IsBorderRotate =>
			rotateValue == MinRotate || rotateValue == MaxRotate;

		public bool IsMinBorderT =>
			rotateValue >= 0 ? LeftSide.IsMinBorderT : RightSide.IsMinBorderT;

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

		/// <summary>
		/// Whether the offset/corners can be changed (not untouchable).
		/// </summary>
		public bool IsOffsetChangeable => !IsUntouchable;

		/// <summary>
		/// Whether rotation is allowed (not untouchable, not narrow).
		/// </summary>
		public bool IsRotateChangeable => !IsUntouchable;

		/// <summary>
		/// Derives Endpoint and ControlPoint from the calculated side positions.
		/// Call after RecalculateNode to push side pipeline results into the
		/// bezier representation that WriteCurveAndMark uses.
		/// </summary>
		public void UpdateBezierFromSides()
		{
			if (LeftSide == null || RightSide == null) return;

			// Endpoint = midpoint of left and right side positions
			var newEndpoint = ((float3)LeftSide.StartPos + (float3)RightSide.StartPos) * 0.5f;

			// Average direction from both sides
			var avgDir = math.normalizesafe((float3)LeftSide.StartDir + (float3)RightSide.StartDir);

			// Use original arm length as base to avoid compounding
			var baseArmLength = math.length(OriginalControlPoint - OriginalEndpoint);
			if (baseArmLength < 0.01f)
				baseArmLength = math.length(ControlPoint - Endpoint);

			// Control point = endpoint + direction * arm length * stretch
			// Stretch scales the control arm (default 1.0 = no change)
			var newControlPoint = newEndpoint + avgDir * baseArmLength * Stretch;

			Endpoint = newEndpoint;
			ControlPoint = newControlPoint;
		}

		/// <summary>
		/// Whether this segment end has any modifications.
		/// </summary>
		public bool IsModified =>
			math.any(Endpoint != OriginalEndpoint) ||
			math.any(ControlPoint != OriginalControlPoint) ||
			ForceNodeLess ||
			FlushMedian ||
			ForceStraightEnd;

		// --- Cached overlay positions (set by UpdateOverlayPositions) ---

		/// <summary> Node-side left corner position from EdgeGeometry. </summary>
		public float3 LeftCornerPos { get; set; }

		/// <summary> Node-side right corner position from EdgeGeometry. </summary>
		public float3 RightCornerPos { get; set; }

		/// <summary> Far-end left corner position from EdgeGeometry. </summary>
		public float3 LeftFarPos { get; set; }

		/// <summary> Far-end right corner position from EdgeGeometry. </summary>
		public float3 RightFarPos { get; set; }

		/// <summary> Left-side bezier curve from EdgeGeometry. </summary>
		public Bezier4x3 LeftCurve { get; set; }

		/// <summary> Right-side bezier curve from EdgeGeometry. </summary>
		public Bezier4x3 RightCurve { get; set; }

		/// <summary> Center bezier curve from Curve component. </summary>
		public Bezier4x3 CenterCurve { get; set; }

		/// <summary> Whether overlay positions are valid. </summary>
		public bool HasOverlayData { get; set; }

		/// <summary> Center position = midpoint of left/right corners. </summary>
		public float3 Position => (LeftCornerPos + RightCornerPos) * 0.5f;

		/// <summary> Whether the segment end is narrow. </summary>
		public bool IsNarrow => math.distance(LeftCornerPos, RightCornerPos) < MinNarrowWidth;

		/// <summary>
		/// Updates cached overlay positions from ECS EdgeGeometry.
		/// Must be called before rendering.
		/// </summary>
		public void UpdateOverlayPositions(EntityManager em)
		{
			HasOverlayData = false;
			var segEntity = SegmentEntity;
			if (!em.HasComponent<Edge>(segEntity)) return;
			if (!em.HasComponent<Curve>(segEntity)) return;

			var edge = em.GetComponentData<Edge>(segEntity);
			bool isEnd = NodeEntity == edge.m_End;

			// Cache center curve, oriented so t=0 is node side
			var rawBezier = em.GetComponentData<Curve>(segEntity).m_Bezier;
			CenterCurve = isEnd ? MathUtils.Invert(rawBezier) : rawBezier;

			if (em.HasComponent<EdgeGeometry>(segEntity))
			{
				// Primary path: use EdgeGeometry for accurate left/right curves.
				//
				// EdgeGeometry beziers span the FULL edge length (node → far node).
				// Clip to the near half (t=0..0.5) so the contour stays local to
				// this node and doesn't draw a box all the way to the other node.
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
				}
				else
				{
					// Swap spatial Left/Right so they match Invert(m_End.m_Right/Left)
					var leftFull  = half.m_Right;
					var rightFull = half.m_Left;
					LeftCornerPos  = leftFull.d;
					RightCornerPos = rightFull.d;
					// Invert so t=0 is at this node, then clip to near half
					LeftCurve      = MathUtils.Cut(MathUtils.Invert(leftFull),  clipRange);
					RightCurve     = MathUtils.Cut(MathUtils.Invert(rightFull), clipRange);
					LeftFarPos     = LeftCurve.d;
					RightFarPos    = RightCurve.d;
				}
			}
			else
			{
				// Fallback: EdgeGeometry absent (e.g. node-less or switch segments).
				// Build approximate overlay by offsetting the center curve laterally
				// by HalfWidth. Not pixel-perfect but gives valid overlay/handles.
				var hw = HalfWidth > 0f ? HalfWidth : 4f;

				// Perpendicular at node side (a/b) and far side (c/d)
				var tangA = math.normalizesafe(CenterCurve.b - CenterCurve.a);
				var tangD = math.normalizesafe(CenterCurve.d - CenterCurve.c);
				var perpA = new float3(-tangA.z, 0f, tangA.x);
				var perpD = new float3(-tangD.z, 0f, tangD.x);

				// Offset all four control points; b/c use blended perp so the
				// interior handles stay reasonable on curved segments.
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
			}

			HasOverlayData = true;
		}

		// --- Rendering (CS1-style) ---

		/// <summary>
		/// Renders the full segment end overlay: contour, circles, center.
		/// Matches CS1 SegmentEndData.Render(contourData, circleData, centerData).
		/// </summary>
		public void Render(
			NCOverlayRenderSystem renderer,
			OverlayData contourData, OverlayData circleData, OverlayData centerData)
		{
			if (!HasOverlayData) return;

			RenderContour(renderer, contourData);

			if (!IsNarrow)
				RenderCircle(renderer, circleData);

			RenderCenter(renderer, centerData);
		}

		/// <summary>
		/// Draws the segment outline: left/right side beziers + start/end cross-lines.
		/// Matches CS1 SegmentEndData.RenderContour.
		/// </summary>
		public void RenderContour(
			NCOverlayRenderSystem renderer, OverlayData data)
		{
			if (!HasOverlayData) return;

			var color = data.Color ?? (Color)Colors.White;
			var width = data.Width ?? 0.2f;

			// Left and right side curves
			renderer.DrawCurve(color, color, 0, 0, LeftCurve, width, 1);
			renderer.DrawCurve(color, color, 0, 0, RightCurve, width, 1);

			// Start cross-line (node side: left ↔ right)
			renderer.DrawLine(color, color, 0, 0,
				new Line3.Segment(LeftCornerPos, RightCornerPos), width, 1);

			// End cross-line (far side)
			renderer.DrawLine(color, color, 0, 0,
				new Line3.Segment(LeftFarPos, RightFarPos), width, 1);
		}

		/// <summary>
		/// Draws a filled circle at the center (drag handle).
		/// Uses native DrawCircle with fill only (no outline).
		/// </summary>
		public void RenderCenter(
			NCOverlayRenderSystem renderer, OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			renderer.DrawCircle(color, color, 0f, 0,
				new float2(0f, 1f), Position, CenterRadius * 2f);
		}

		/// <summary>
		/// Draws a ring at the center (rotation handle).
		/// Uses native DrawCircle with outline for the ring
		/// and transparent fill for the gap, matching CS1 style.
		/// </summary>
		public void RenderCircle(
			NCOverlayRenderSystem renderer, OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var fill = new Color(0f, 0f, 0f, 0f);
			renderer.DrawCircle(color, fill, CircleRadius * 0.4f, 0,
				new float2(0f, 1f), Position, CircleRadius * 2f);
		}

		/// <summary>
		/// Renders the guide trajectories for both sides.
		/// Matches CS1 SegmentEndData.RenderGuides.
		/// </summary>
		public void RenderGuides(
			NCOverlayRenderSystem renderer,
			OverlayData dataAllow, OverlayData dataForbidden, OverlayData dataDefault)
		{
			LeftSide?.RenderGuides(renderer, dataAllow, dataForbidden, dataDefault);
			RightSide?.RenderGuides(renderer, dataAllow, dataForbidden, dataDefault);
		}

		/// <summary>
		/// Average direction at the node side, pointing away from the node.
		/// Used for text positioning.
		/// </summary>
		public float3 Direction
		{
			get
			{
				if (!HasOverlayData)
					return math.normalizesafe(ControlPoint - Endpoint);
				// Tangent at t=0 of oriented center curve = direction away from node
				return MathExtensions.NormalizeXZ(
					MathUtils.Tangent(CenterCurve, 0f));
			}
		}

		/// <summary>
		/// The offset distance from the original endpoint along the segment
		/// tangent direction. Positive = moved away from node.
		/// </summary>
		public float Offset
		{
			get
			{
				if (!HasOverlayData)
				{
					var tangent = math.normalizesafe(ControlPoint - Endpoint);
					return math.dot(Endpoint - OriginalEndpoint, tangent);
				}
				// Signed distance along the curve tangent at the node
				var dir = MathExtensions.NormalizeXZ(
					MathUtils.Tangent(CenterCurve, 0f));
				return math.dot(Endpoint - OriginalEndpoint, dir);
			}
		}

		/// <summary>
		/// NC30 pattern: Given both sides' current corner positions
		/// (from their RawT on their edge trajectories), intersects the
		/// line between them with the center segment bezier to derive
		/// the center t and rotation angle.
		///
		/// Returns true if intersection found. Outputs:
		/// - centerT: parameter on RawSegmentBezier where the cross-line
		///   intersects (used for Offset = arc-length at centerT)
		/// - rotateAngle: signed angle in degrees between the cross-line
		///   direction and the perpendicular of the bezier tangent at centerT
		/// </summary>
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

			// Rotation = angle between cross-line direction and
			// the perpendicular of bezier tangent at intersection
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

		/// <summary>
		/// NC30 pattern: Given a center bezier t and rotation angle,
		/// fires a ray perpendicular to the bezier tangent (rotated by
		/// the angle) to find where it intersects each side's trajectory.
		/// This is the inverse of SetByCorners.
		///
		/// Returns the RawT for the given side.
		/// </summary>
		public float GetCornerOffset(
			SegmentSide side, Bezier4x3 rawBezier,
			float centerT, float rotateAngle)
		{
			var position = MathUtils.Position(rawBezier, centerT);
			var tangent = MathExtensions.NormalizeXZ(
				MathUtils.Tangent(rawBezier, centerT));

			// Perpendicular rotated by the rotate angle
			var angle = math.radians(90f + rotateAngle);
			var direction = new float3(
				tangent.x * math.cos(angle) - tangent.z * math.sin(angle),
				0f,
				tangent.x * math.sin(angle) + tangent.z * math.cos(angle));

			// Cast an infinite ray from center bezier position
			var rayEnd = position + direction * 100f;

			if (IntersectionUtils.IntersectRay(
				side.RawTrajectory, position, rayEnd,
				out var sideT, out _))
			{
				return math.clamp(sideT, side.MinT, side.MaxT);
			}

			// Fallback: project to closest point
			return side.RawTrajectory.ClosestPoint(
				position, out _, out _);
		}
		// =============================================================
		// CS1 SetOffset / SetRotate / SetCornerOffset
		// =============================================================

		public void SetOffset(float value, bool changeRotate = false)
		{
			offsetValue = Mathf.Clamp(value, MinOffset, MaxOffset);
			if (changeRotate && IsMinBorderT)
				SetRotate(0f, true);
		}

		public void SetRotate(float value, bool recalculateLimits = false)
		{
			if (recalculateLimits)
				CalculateMinMaxRotate();
			rotateValue = Mathf.Clamp(value, MinRotate, MaxRotate);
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

		// =============================================================
		// CS1 ResetToDefault
		// =============================================================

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
					if (style.SupportTwist == SupportOption.None
						|| forceStyle || IsUntouchable)
						TwistAngle = style.DefaultTwist;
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
						SetOffset(offsetValue);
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

		// =============================================================
		// CS1 Calculate pipeline
		// =============================================================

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

			MinOffset = MinPossibleOffset;
			MaxOffset = Mathf.Min(
				RawSegmentBezier.Distance(0f, segmentMaxT),
				MaxPossibleOffset);

			// Guardrail: don't let this end's offset eat into the opposing
			// end's territory. Leave at least 1 m of clearance between them.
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
		}

		internal void CalculateOffset()
		{
			if (LeftSide == null || RightSide == null) return;

			if (KeepDefaults)
			{
				LeftSide.RawT = LeftSide.DefaultT;
				RightSide.RawT = RightSide.DefaultT;
				SetByCornersCS1();
			}
			else
			{
				SetOffset(offsetValue);
				SetRotate(rotateValue, true);
				var t = OffsetT;
				LeftSide.RawT = GetCornerOffsetCS1(LeftSide, t);
				RightSide.RawT = GetCornerOffsetCS1(RightSide, t);
			}
		}

		// =============================================================
		// CS1 SetByCorners (full, with prioritySide)
		// =============================================================

		private void SetByCornersCS1(SideType? prioritySide = null)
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
					SetRotate(rotateValue, true);
				else
					SetRotate(0f, true);
			}
		}

		// =============================================================
		// CS1 GetAngle
		// =============================================================

		private float GetAngle(Vector3 cornerDir, Vector3 segmentDir)
		{
			var first = MathExtensions.NormalizeXZ(cornerDir);
			var second = MathExtensions.NormalizeXZ(segmentDir);
			var sign = -math.sign(MathExtensions.CrossXZ(first, second));
			var angle = math.acos(math.clamp(
				MathExtensions.DotXZ(first, second), -1f, 1f));
			return sign * math.degrees(angle);
		}

		// =============================================================
		// CS1 GetCornerOffset (full, using Intersection.Calculate)
		// =============================================================

		private float GetCornerOffsetCS1(SegmentSide side, float t)
		{
			if (side == null) return t;

			var position = RawSegmentBezier.Position(t);
			var direction = RawSegmentBezier.Tangent(t)
				.MakeFlatNormalized()
				.TurnDeg(90 + rotateValue, true);

			var line = new StraightTrajectory(
				position, position + direction, false);
			var intersections = Intersection.Calculate(
				side.RawTrajectory, line);

			if (intersections.Any(i => i.isIntersect))
			{
				var closest = intersections.Aggregate(
					(i, j) => Mathf.Abs(i.firstT - t)
						< Mathf.Abs(j.firstT - t) ? i : j);
				return closest.firstT;
			}
			else if (rotateValue == 0f)
				return t <= 0.5f ? 0f : 1f;
			else
				return side.Type == SideType.Left ^ rotateValue > 0f
					? 0f : 1f;
		}

		// =============================================================
		// CS1 CalculatePositionAndDirection
		// =============================================================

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

		// =============================================================
		// CS1 Limits
		// =============================================================

		private struct SideLimits
		{
			public SegmentSide side;
			public float? mainMinT;
			public float? additionalMinT;
			public float? defaultT;

			public SideLimits(SegmentSide side)
			{
				this.side = side;
				mainMinT = 0f;
				additionalMinT = null;
				defaultT = 0f;
			}

			public float FinalMinT
			{
				get
				{
					if (side.SegmentData.Collision == false)
						return 0f;
					else if (mainMinT != null)
						return side.FromMainT(mainMinT.Value);
					else if (additionalMinT != null)
						return side.FromAdditionalT(additionalMinT.Value);
					else
						return 0f;
				}
			}

			public float FinalDefaultT =>
				defaultT != null
					? side.FromMainT(defaultT.Value)
					: side.MainT;

			public bool MinFound =>
				mainMinT != null || additionalMinT != null;
		}

		private struct SegmentLimits
		{
			public SideLimits left;
			public SideLimits right;

			public SegmentLimits(SegmentEndData data)
			{
				left = new SideLimits(data.LeftSide);
				right = new SideLimits(data.RightSide);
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
				leftLimit.mainMinT = leftMinT;
				rightLimit.mainMinT = rightMinT;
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
					leftLimit.mainMinT = 0f;
					rightLimit.mainMinT = 0f;
					return;
				}
			}

			GetMainMinLimitSide(leftData, rightData, SideType.Left,
				ref leftLimit.mainMinT, ref rightLimit.additionalMinT);
			GetMainMinLimitSide(rightData, leftData, SideType.Right,
				ref rightLimit.mainMinT, ref leftLimit.additionalMinT);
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
						ref limits[leftI].left, ref limits[rightI].right);
					limits[leftI].left.defaultT = limits[leftI].left.mainMinT;
					limits[rightI].right.defaultT = limits[rightI].right.mainMinT;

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
								SideType.Left, ref limits[leftI].left.defaultT);

						if (GetNextIndex(endDatas, rightI, out var nextRightI))
							GetSubMinLimit(
								endDatas[rightI].LeftSide.MainTrajectory,
								endDatas[nextRightI].RightSide.MainTrajectory,
								SideType.Right, ref limits[rightI].right.defaultT);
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

						var prevMin = math.saturate(limits[prevI].left.mainMinT ?? 0f);
						var nextMin = math.saturate(limits[nextI].right.mainMinT ?? 0f);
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
							limits[currentI].left.mainMinT =
								math.max(limits[currentI].left.mainMinT ?? 0f, leftT);
							limits[currentI].left.defaultT =
								math.max(limits[currentI].left.defaultT ?? 0f, leftT);
						}

						if (Intersection.CalculateSingle(
							endDatas[currentI].RightSide.MainTrajectory,
							limitBezier, out var rightT, out _))
						{
							limits[currentI].right.mainMinT =
								math.max(limits[currentI].right.mainMinT ?? 0f, rightT);
							limits[currentI].right.defaultT =
								math.max(limits[currentI].right.defaultT ?? 0f, rightT);
						}
					}
				}

				for (var currentI = 0; currentI < count; currentI++)
				{
					if ((limits[currentI].left.defaultT == null)
						!= (limits[currentI].right.defaultT == null))
					{
						if (limits[currentI].left.defaultT == null)
						{
							if (limits[currentI].right.defaultT.Value == 0)
								limits[currentI].left.defaultT = 0;
						}
						else if (limits[currentI].right.defaultT == null)
						{
							if (limits[currentI].left.defaultT.Value == 0)
								limits[currentI].right.defaultT = 0;
						}
					}

					var minCornerOffset =
						endDatas[currentI].GetMinCornerOffset(data.Style.DefaultOffset);
					var defaultOffset = endDatas[currentI].HalfWidth < 4f ? 0f : 8f;
					var additionalOffset = data.Style.AdditionalOffset;

					CorrectDefaultOffset(
						endDatas[currentI].LeftSide.MainTrajectory,
						ref limits[currentI].left.defaultT,
						count == 2, defaultOffset, minCornerOffset, additionalOffset);

					CorrectDefaultOffset(
						endDatas[currentI].RightSide.MainTrajectory,
						ref limits[currentI].right.defaultT,
						count == 2, defaultOffset, minCornerOffset, additionalOffset);

					if (!limits[currentI].left.MinFound
						&& GetPrevIndex(endDatas, currentI, out var prevI))
					{
						if (Intersection.CalculateSingle(
							endDatas[currentI].LeftSide.AdditionalTrajectory,
							endDatas[prevI].RightSide.RawTrajectory,
							out var leftT, out _))
							limits[currentI].left.additionalMinT = leftT;
					}

					if (!limits[currentI].right.MinFound
						&& GetNextIndex(endDatas, currentI, out var nextI))
					{
						if (Intersection.CalculateSingle(
							endDatas[currentI].RightSide.AdditionalTrajectory,
							endDatas[nextI].LeftSide.RawTrajectory,
							out var rightT, out _))
							limits[currentI].right.additionalMinT = rightT;
					}
				}
			}
			else if (count == 1)
			{
				limits[0].left.mainMinT = null;
				limits[0].right.mainMinT = null;
			}

			for (var i = 0; i < count; i++)
			{
				var endData = endDatas[i];

				if (endData.IsNodeLess)
				{
					endData.LeftSide.MinT = limits[i].left.FinalMinT;
					endData.RightSide.MinT = limits[i].right.FinalMinT;
				}
				else if (endData.Mode == Mode.FreeForm)
				{
					endData.LeftSide.MinT = endData.LeftSide.MainT;
					endData.RightSide.MinT = endData.RightSide.MainT;
				}
				else
				{
					endData.LeftSide.MinT = limits[i].left.FinalMinT;
					endData.RightSide.MinT = limits[i].right.FinalMinT;
				}

				if (endData.IsNodeLess)
				{
					endData.LeftSide.DefaultT = endData.LeftSide.MainT;
					endData.RightSide.DefaultT = endData.RightSide.MainT;
				}
				else if (endData.Mode == Mode.FreeForm)
				{
					endData.LeftSide.DefaultT = limits[i].left.FinalDefaultT;
					endData.RightSide.DefaultT = limits[i].right.FinalDefaultT;
				}
				else if (count >= 2)
				{
					endData.LeftSide.DefaultT = limits[i].left.FinalDefaultT;
					endData.RightSide.DefaultT = limits[i].right.FinalDefaultT;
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
				var startT = start2.GetCornerOffsetCS1(
					startSide, start2.OffsetT);
				var endT = end2.GetCornerOffsetCS1(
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

		// =============================================================
		// CS1 Utilities
		// =============================================================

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

		public void MakeStraight()
		{
			if (LeftSide == null || RightSide == null) return;

			KeepDefaults = false;

			// Recalculate rotation limits at the current offset before checking.
			CalculateMinMaxRotate();

			if (MinRotate <= 0f && 0f <= MaxRotate)
			{
				// 0° rotation is within legal limits — just apply it.
				SetRotate(0f);
			}
			else
			{
				// The road curves enough that a zero-rotation cut isn't valid
				// at the current offset. Find the offset on the centre bezier
				// where a perpendicular cut from each side corner intersects it,
				// then advance to the furthest of the two.
				var leftT  = GetStraightT(LeftSide);
				var rightT = GetStraightT(RightSide);
				var offset = RawSegmentBezier.Distance(0f, Mathf.Max(leftT, rightT));
				SetOffset(offset);
				SetRotate(0f, true);
			}
		}

		/// <summary>
		/// NC30 algorithm: from the side corner's current position, cast a ray
		/// perpendicular to the side trajectory and intersect it with the centre
		/// bezier. Returns the t parameter on the centre bezier.
		/// </summary>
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
