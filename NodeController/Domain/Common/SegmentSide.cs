using Colossal.Mathematics;

namespace NodeController.Domain.Common {
	using System;
	using System.Linq;
	using Game.Rendering;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	public class SegmentSide
	{
		private struct DataStruct
		{
			private SegmentSide segmentSide;

			public CombinedTrajectory rawTrajectory;

			public float minT;
			public float maxT;
			public float mainT;
			public float rawT;
			public float defaultT;

			public Vector3 minPos;
			public Vector3 minDir;

			public Vector3 position;
			public Vector3 direction;
			public quaternion dirRotation;
			public float dirRatio;
			public Vector3 deltaPos;

			public Vector3 maxPos;
			public Vector3 maxDir;

			public float DeltaT
			{
				get
				{
					var length = rawTrajectory.Length;
					return length > 0f ? 0.05f / length : 0f;
				}
			}

			public float CurrentT
			{
				get
				{
					var deltaT = DeltaT;
					return math.clamp(rawT, minT + deltaT, maxT - deltaT);
				}
			}

			public bool IsMinBorderT
			{
				get
				{
					var deltaT = DeltaT;
					return rawT - deltaT <= minT;
				}
			}

			public bool IsMaxBorderT
			{
				get
				{
					var deltaT = DeltaT;
					return rawT + deltaT >= maxT;
				}
			}

			public bool IsShort
			{
				get
				{
					var length = rawTrajectory.Length;
					return length > 0f && (maxT - CurrentT) <= (1f / length);
				}
			}

			public DataStruct(SegmentSide segmentSide)
			{
				this.segmentSide = segmentSide;
					rawTrajectory = new CombinedTrajectory(
					new StraightTrajectory(float3.zero, float3.zero));

				minT = 0f;
				maxT = 1f;
				rawT = 0f;
				mainT = 0f;
				defaultT = 0f;

				minPos = default;
				minDir = default;
				position = default;
				direction = default;
				deltaPos = default;
				dirRotation = quaternion.identity;
				dirRatio = 1f;
				maxPos = default;
				maxDir = default;
			}

			public void Set(ITrajectory trajectory)
			{
				if (rawTrajectory.IsZero || !rawTrajectory[1].Equals(trajectory))
				{
					var mainTrajectory = trajectory;
					var additionalTrajectory = new StraightTrajectory(
						trajectory.StartPosition
							- trajectory.StartDirection * segmentSide.AdditionalLength,
						trajectory.StartPosition);

					rawTrajectory = new CombinedTrajectory(additionalTrajectory, mainTrajectory);

					minT = 0f;
					maxT = 1f;
					mainT = rawTrajectory.Parts[1];

					Update();
				}
			}

			public void Update()
			{
				minPos = rawTrajectory.Position(minT);
				minDir = math.normalizesafe(rawTrajectory.Tangent(minT));

				maxPos = rawTrajectory.Position(maxT);
				maxDir = -math.normalizesafe(rawTrajectory.Tangent(maxT));
			}
		}


		public float AdditionalLength =>
			math.max(SegmentData.HalfWidth / math.cos(math.radians(75f)), 16f);

		public SideType Type { get; }
		public SegmentEndData SegmentData { get; }

		public Vector3 PosDelta { get; set; }
		public Vector3 DirDelta { get; set; }
		public bool FlatEnd { get; set; }

		public bool HasCustomRawT { get; set; }


		private DataStruct final;
		private DataStruct temp;

		public CombinedTrajectory RawTrajectory => temp.rawTrajectory;
		public ITrajectory MainTrajectory => temp.rawTrajectory[1];
		public ITrajectory AdditionalTrajectory => temp.rawTrajectory[0];

		public float MinT
		{
			get => temp.minT;
			set
			{
				if (value != temp.minT)
				{
					temp.minT = value;
					temp.Update();
				}
			}
		}

		public float MaxT
		{
			get => temp.maxT;
			set
			{
				if (math.abs(value - temp.maxT) > 0.001f)
				{
					temp.maxT = value;
					temp.Update();
				}
			}
		}

		public float MainT => temp.mainT;

		public float DefaultT
		{
			get => temp.defaultT;
			set => temp.defaultT = value;
		}

		public float RawT
		{
			get => temp.rawT;
			set => temp.rawT = value;
		}

		public float CurrentTempT => temp.CurrentT;
		public float CurrentT => final.CurrentT;

		public Vector3 MinTempPos => temp.minPos;
		public Vector3 MinTempDir => temp.minDir;

		public Vector3 MaxTempPos => temp.maxPos;
		public Vector3 MaxTempDir => temp.maxDir;

		public Vector3 StartPos => final.position + final.deltaPos;
		public Vector3 StartDir =>
			MathExtensions.NormalizeXZ(math.mul(final.dirRotation, final.direction))
			* final.dirRatio;
		public Vector3 OriginalPos => final.position;
		public Vector3 OriginalDir => final.direction;

		public Vector3 EndPos => final.maxPos;
		public Vector3 EndDir => final.maxDir;

		public Vector3 TempPos => temp.position + temp.deltaPos;
		public Vector3 TempDir =>
			MathExtensions.NormalizeXZ(math.mul(temp.dirRotation, temp.direction))
			* temp.dirRatio;

		public float3 MarkerPos
		{
			get
			{
				var width = SegmentData.Width;
				if (width >= SegmentEndData.MinNarrowWidth)
					return StartPos;

				var offset = ((float3)StartDir)
					.Turn90(Type == SideType.Right)
					.MakeFlatNormalized()
					* (SegmentEndData.MinNarrowWidth - width) / 2f;
				return (float3)StartPos + offset;
			}
		}

		public bool IsMinBorderT => temp.IsMinBorderT;
		public bool IsMaxBorderT => temp.IsMaxBorderT;
		public bool IsShort => temp.IsShort;


		public SegmentSide(SegmentEndData segmentData, SideType type)
		{
			Type = type;
			SegmentData = segmentData;

			temp = new DataStruct(this);
			final = new DataStruct(this);
		}


		public void SetTrajectory(ITrajectory trajectory)
		{
			temp.Set(trajectory);
		}

		public void CalculateMain()
		{
			var nodeData = SegmentData.NodeData;

			var t = math.clamp(
				temp.rawT,
				temp.minT + (nodeData.IsMiddleNode || SegmentData.IsNodeLess
					? 0f
					: temp.DeltaT),
				temp.maxT - temp.DeltaT);

			var position = temp.rawTrajectory.Position(t);
			var direction = math.normalizesafe(temp.rawTrajectory.Tangent(t));
			temp.deltaPos = float3.zero;
			temp.dirRotation = quaternion.identity;
			temp.dirRatio = 1f;

			switch (SegmentData.Mode)
			{
				case Mode.Flat:
				{
					position.y = nodeData.Position.y;
					direction = direction.MakeFlatNormalized();

					if (nodeData.IsEndNode)
						temp.dirRatio *= SegmentData.Stretch;
					break;
				}
				case Mode.Slope:
				{
					if (nodeData.Style.SupportDeltaHeight != SupportOption.None)
						temp.deltaPos.y = PosDelta.y;

					if (nodeData.Style.SupportSlope != SupportOption.None)
					{
						var axis = direction.MakeFlat().Turn90(true);
						temp.dirRotation = quaternion.AxisAngle(
							math.normalizesafe(axis),
							math.radians(SegmentData.SlopeAngle));
					}

					if (nodeData.IsEndNode)
						temp.dirRatio *= SegmentData.Stretch;
					break;
				}
				case Mode.FreeForm:
				{
					if (FlatEnd)
					{
						position.y = nodeData.Position.y;
						direction = direction.MakeFlatNormalized();
					}

					var angle = ((float3)direction).AbsoluteAngle();
					temp.deltaPos += (Vector3)math.mul(
						quaternion.RotateY(-angle), (float3)PosDelta);

					var deltaDir = DirDelta;

					if (deltaDir.x != 0f)
						temp.dirRotation = math.mul(
							temp.dirRotation,
							quaternion.RotateY(math.radians(deltaDir.x)));

					if (deltaDir.y != 0f)
					{
						var axis = direction.MakeFlat().Turn90(true);
						temp.dirRotation = math.mul(
							temp.dirRotation,
							quaternion.AxisAngle(
								math.normalizesafe(axis),
								math.radians(deltaDir.y)));
					}

					if (deltaDir.z != 0f)
						temp.dirRatio *= deltaDir.z;
					break;
				}
			}

			temp.position = position;
			temp.direction = direction;
		}

		public void CalculateNotMain(BezierTrajectory left, BezierTrajectory right)
		{
			var nodeData = SegmentData.NodeData;

			var t = math.clamp(
				temp.rawT,
				temp.minT + (nodeData.IsMiddleNode || SegmentData.IsNodeLess
					? 0f
					: temp.DeltaT),
				temp.maxT - temp.DeltaT);

			var position = temp.rawTrajectory.Position(t);
			var direction = math.normalizesafe(temp.rawTrajectory.Tangent(t));
			temp.deltaPos = float3.zero;
			temp.dirRotation = quaternion.identity;
			temp.dirRatio = 1f;

			switch (SegmentData.Mode)
			{
				case Mode.Flat:
				{
					position.y = nodeData.Position.y;
					direction = direction.MakeFlatNormalized();

					if (nodeData.IsEndNode)
						temp.dirRatio *= SegmentData.Stretch;
					break;
				}
				case Mode.Slope:
				{
					if (nodeData.Style.SupportDeltaHeight != SupportOption.None
						&& SegmentData.FollowSlope == false)
						temp.deltaPos.y = PosDelta.y;

					GetClosest(left, right, position,
						out var closestPos, out var closestDir, out var closestT);

					var normal = closestDir.MakeFlat().Turn90(true);

					var planeNormal = math.normalizesafe(
						math.cross(closestDir, normal));
					var planeDist = math.dot(planeNormal, closestPos);

					var dotNUp = math.dot(planeNormal, new Vector3(0f, 1f, 0f));
					if (math.abs(dotNUp) > 0.0001f)
					{
						var rayT = (planeDist - math.dot(planeNormal, position)) / dotNUp;
						position += new Vector3(0f, rayT, 0f);

						float3 point = (float3)position + (float3)direction;
						var pointRayT = (planeDist - math.dot(planeNormal, point)) / dotNUp;
						point += new float3(0f, pointRayT, 0f);
						direction = math.normalizesafe(point - (float3)position);
					}

					if (nodeData.IsEndNode)
						temp.dirRatio *= SegmentData.Stretch;
					break;
				}
			}

			temp.position = position;
			temp.direction = direction;
		}

		private void GetClosest(
			BezierTrajectory left, BezierTrajectory right, float3 position,
			out float3 closestPos, out float3 closestDir, out float t)
		{
			float leftT = left.ClosestPoint(position,
				out var leftClosestPos, out var leftClosestDir);
			float rightT = right.ClosestPoint(position,
				out var rightClosestPos, out var rightClosestDir);

			if (math.distancesq(leftClosestPos, position)
				< math.distancesq(rightClosestPos, position))
			{
				closestPos = leftClosestPos;
				closestDir = leftClosestDir;
				t = leftT;
			}
			else
			{
				closestPos = rightClosestPos;
				closestDir = rightClosestDir;
				t = rightT;
			}
		}

		public void AfterCalculate()
		{
			final = temp;
		}


		public float FromMainT(float t) => temp.rawTrajectory.FromPartT(1, t);
		public float FromAdditionalT(float t) => temp.rawTrajectory.FromPartT(0, t);
		public float ToMainT(float t) => temp.rawTrajectory.ToPartT(1, t);
		public float ToAdditionalT(float t) => temp.rawTrajectory.ToPartT(0, t);


		public float3 FromAbsoluteDeltaPos(float3 deltaPos)
		{
			var angle = ((float3)OriginalDir).AbsoluteAngle();
			return math.mul(quaternion.RotateY(angle), deltaPos);
		}

		public float3 ToAbsoluteDeltaPos(float3 deltaPos)
		{
			var angle = ((float3)OriginalDir).AbsoluteAngle();
			return math.mul(quaternion.RotateY(-angle), deltaPos);
		}


		public static void FixMiddle(SegmentSide first, SegmentSide second)
		{
			var fixPosition = (first.temp.position + second.temp.position) * 0.5f;
			first.temp.position = fixPosition;
			second.temp.position = fixPosition;

			var fixDirection = MathExtensions.NormalizeXZ(
				first.temp.direction - second.temp.direction);

			var firstFixDirection = fixDirection;
			firstFixDirection.y = first.temp.direction.y;
			first.temp.direction = firstFixDirection;

			var secondFixDirection = -fixDirection;
			secondFixDirection.y = second.temp.direction.y;
			second.temp.direction = secondFixDirection;
		}

		public static void FixBend(SegmentSide left, SegmentSide right)
		{
			var isLeft = left.SegmentData.NodeData.IsTwoRoads
				&& left.SegmentData.Mode != Mode.Flat;
			var isRight = right.SegmentData.NodeData.IsTwoRoads
				&& right.SegmentData.Mode != Mode.Flat;

			if (isLeft == isRight)
				return;

			if (isLeft)
			{
				var bezier = new BezierTrajectory(
					(float3)left.MainTrajectory.StartPosition,
					(float3)left.MainTrajectory.StartDirection,
					right.temp.position,
					right.temp.direction,
					new BezierTrajectory.Data(true, true, true));

				var linePos = left.temp.position;
				var lineDir = new float3(0f, 1f, 0f);
				var line = new Colossal.Mathematics.Line3.Segment(
					linePos, (float3)linePos + lineDir);

				Colossal.Mathematics.MathUtils.Distance(
					bezier.Curve, linePos, out float t);
				if (t > 0f)
				{
					left.temp.position = (float3)bezier.Position(t);
					left.temp.direction = math.normalizesafe((float3)bezier.Tangent(t));
				}
			}
			else
			{
				var bezier = new BezierTrajectory(
					(float3)right.MainTrajectory.StartPosition,
					(float3)right.MainTrajectory.StartDirection,
					left.temp.position,
					left.temp.direction,
					new BezierTrajectory.Data(true, true, true));

				var linePos = right.temp.position;
				Colossal.Mathematics.MathUtils.Distance(
					bezier.Curve, linePos, out float t);
				if (t > 0f)
				{
					right.temp.position = (float3)bezier.Position(t);
					right.temp.direction = math.normalizesafe((float3)bezier.Tangent(t));
				}
			}
		}


		public void RenderGuides(
			NCOverlayRenderSystem renderer,
			OverlayData dataAllow, OverlayData dataForbidden, OverlayData dataDefault)
		{
			// Always use the live trajectory so the guide aligns with the current contour crossbar.
			var traj  = final.rawTrajectory;
			var mainT = final.mainT;
			var minT  = final.minT;
			var defT  = final.defaultT;

			if (traj.IsZero) return;

			// Guide extends backward from the node corner into the extension region,
			// showing how far the offset has pulled the node back from the road.
			var offsetValue = SegmentData.OffsetValue;
			var rawT = traj.Travel(0f, Mathf.Max(0f, AdditionalLength - offsetValue));

			// rawT is in the extension (< mainT). Render from rawT toward the node corner.
			var endT = mainT;
			if (endT <= rawT) return;

			var deltaT = traj.Length > 0f ? 0.2f / traj.Length : 0f;

			if (minT <= rawT)
			{
				// No forbidden zone in range — all allowed.
				if (endT - rawT >= deltaT)
					RenderTrajectory(renderer, traj.Cut(rawT, endT), dataAllow);
			}
			else
			{
				dataForbidden.CutEnd = true;
				dataAllow.CutStart = true;

				var t = Math.Min(endT, minT);
				if (t - rawT >= deltaT)
					RenderTrajectory(renderer, traj.Cut(rawT, t), dataForbidden);

				if (endT - minT >= deltaT)
					RenderTrajectory(renderer, traj.Cut(minT, endT), dataAllow);
			}

			dataDefault.Color ??= (UnityEngine.Color)Colors.Purple;
			renderer.RenderCircle(traj.Position(defT), dataDefault);
		}

		private static void RenderTrajectory(
			NCOverlayRenderSystem renderer, ITrajectory trajectory, OverlayData data)
		{
			if (trajectory is CombinedTrajectory combined)
			{
				for (var i = 0; i < combined.Count; i++)
					renderer.RenderBezier(combined[i].ToBezier(), data);
			}
			else
			{
				renderer.RenderBezier(trajectory.ToBezier(), data);
			}
		}

		public void Render(
			NCOverlayRenderSystem renderer,
			OverlayData centerData, OverlayData circleData)
		{
			RenderCenter(renderer, centerData);
			RenderCircle(renderer, circleData);
		}

		public void RenderCenter(
			NCOverlayRenderSystem renderer, OverlayData data)
		{
			var markerPosition = MarkerPos;
			if (math.distancesq(markerPosition, final.position) > 0.25f)
			{
				var color = data.Color.HasValue
					? data.Color.Value
					: (UnityEngine.Color)Colors.White128;
				var lineData = new OverlayData { Color = color };
				var line = new StraightTrajectory(markerPosition, final.position);
				renderer.RenderBezier(line.ToBezier(), lineData);
			}
			renderer.RenderCircle(
				markerPosition, data,
				data.Width ?? SegmentEndData.CornerCenterRadius * 2f, 0f);
		}

		public void RenderCircle(
			NCOverlayRenderSystem renderer, OverlayData data)
		{
			renderer.RenderCircle(
				MarkerPos, data,
				SegmentEndData.CornerCircleRadius * 2f + 0.5f,
				SegmentEndData.CornerCircleRadius * 2f - 0.5f);
		}

		public override string ToString()
		{
			return $"{Type}: rawT={final.rawT}; minT={final.minT}; " +
				$"maxT={final.maxT}; position={final.position};";
		}
	}
}
