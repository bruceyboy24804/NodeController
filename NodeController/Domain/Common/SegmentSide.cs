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
			private SegmentSide _segmentSide;

			public CombinedTrajectory RawTrajectory;

			public float MinT;
			public float MaxT;
			public float MainT;
			public float RawT;
			public float DefaultT;

			public Vector3 MinPos;
			public Vector3 MinDir;

			public Vector3 Position;
			public Vector3 Direction;
			public quaternion DirRotation;
			public float DirRatio;
			public Vector3 DeltaPos;

			public Vector3 MaxPos;
			public Vector3 MaxDir;

			public float DeltaT
			{
				get
				{
					var length = RawTrajectory.Length;
					return length > 0f ? 0.05f / length : 0f;
				}
			}

			public float CurrentT
			{
				get
				{
					var deltaT = DeltaT;
					return math.clamp(RawT, MinT + deltaT, MaxT - deltaT);
				}
			}

			public bool IsMinBorderT
			{
				get
				{
					var deltaT = DeltaT;
					return RawT - deltaT <= MinT;
				}
			}

			public bool IsMaxBorderT
			{
				get
				{
					var deltaT = DeltaT;
					return RawT + deltaT >= MaxT;
				}
			}

			public bool IsShort
			{
				get
				{
					var length = RawTrajectory.Length;
					return length > 0f && (MaxT - CurrentT) <= (1f / length);
				}
			}

			public DataStruct(SegmentSide segmentSide)
			{
				this._segmentSide = segmentSide;
					RawTrajectory = new CombinedTrajectory(
					new StraightTrajectory(float3.zero, float3.zero));

				MinT = 0f;
				MaxT = 1f;
				RawT = 0f;
				MainT = 0f;
				DefaultT = 0f;

				MinPos = default;
				MinDir = default;
				Position = default;
				Direction = default;
				DeltaPos = default;
				DirRotation = quaternion.identity;
				DirRatio = 1f;
				MaxPos = default;
				MaxDir = default;
			}

			public void Set(ITrajectory trajectory)
			{
				if (RawTrajectory.IsZero || !RawTrajectory[1].Equals(trajectory))
				{
					var mainTrajectory = trajectory;
					var additionalTrajectory = new StraightTrajectory(
						trajectory.StartPosition
							- trajectory.StartDirection * _segmentSide.AdditionalLength,
						trajectory.StartPosition);

					RawTrajectory = new CombinedTrajectory(additionalTrajectory, mainTrajectory);

					MinT = 0f;
					MaxT = 1f;
					MainT = RawTrajectory.Parts[1];

					Update();
				}
			}

			public void Update()
			{
				MinPos = RawTrajectory.Position(MinT);
				MinDir = math.normalizesafe(RawTrajectory.Tangent(MinT));

				MaxPos = RawTrajectory.Position(MaxT);
				MaxDir = -math.normalizesafe(RawTrajectory.Tangent(MaxT));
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


		private DataStruct _final;
		private DataStruct _temp;

		public CombinedTrajectory RawTrajectory => _temp.RawTrajectory;
		public ITrajectory MainTrajectory => _temp.RawTrajectory[1];
		public ITrajectory AdditionalTrajectory => _temp.RawTrajectory[0];

		public float MinT
		{
			get => _temp.MinT;
			set
			{
				if (value != _temp.MinT)
				{
					_temp.MinT = value;
					_temp.Update();
				}
			}
		}

		public float MaxT
		{
			get => _temp.MaxT;
			set
			{
				if (math.abs(value - _temp.MaxT) > 0.001f)
				{
					_temp.MaxT = value;
					_temp.Update();
				}
			}
		}

		public float MainT => _temp.MainT;

		public float DefaultT
		{
			get => _temp.DefaultT;
			set => _temp.DefaultT = value;
		}

		public float RawT
		{
			get => _temp.RawT;
			set => _temp.RawT = value;
		}

		public float CurrentTempT => _temp.CurrentT;
		public float CurrentT => _final.CurrentT;

		public Vector3 MinTempPos => _temp.MinPos;
		public Vector3 MinTempDir => _temp.MinDir;

		public Vector3 MaxTempPos => _temp.MaxPos;
		public Vector3 MaxTempDir => _temp.MaxDir;

		public Vector3 StartPos => _final.Position + _final.DeltaPos;
		public Vector3 StartDir =>
			MathExtensions.NormalizeXZ(math.mul(_final.DirRotation, _final.Direction))
			* _final.DirRatio;
		public Vector3 OriginalPos => _final.Position;
		public Vector3 OriginalDir => _final.Direction;

		public Vector3 EndPos => _final.MaxPos;
		public Vector3 EndDir => _final.MaxDir;

		public Vector3 TempPos => _temp.Position + _temp.DeltaPos;
		public Vector3 TempDir =>
			MathExtensions.NormalizeXZ(math.mul(_temp.DirRotation, _temp.Direction))
			* _temp.DirRatio;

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

		public bool IsMinBorderT => _temp.IsMinBorderT;
		public bool IsMaxBorderT => _temp.IsMaxBorderT;
		public bool IsShort => _temp.IsShort;


		public SegmentSide(SegmentEndData segmentData, SideType type)
		{
			Type = type;
			SegmentData = segmentData;

			_temp = new DataStruct(this);
			_final = new DataStruct(this);
		}


		public void SetTrajectory(ITrajectory trajectory)
		{
			_temp.Set(trajectory);
		}

		public void CalculateMain()
		{
			var nodeData = SegmentData.NodeData;

			var t = math.clamp(
				_temp.RawT,
				_temp.MinT + (nodeData.IsMiddleNode || SegmentData.IsNodeLess
					? 0f
					: _temp.DeltaT),
				_temp.MaxT - _temp.DeltaT);

			var position = _temp.RawTrajectory.Position(t);
			var direction = math.normalizesafe(_temp.RawTrajectory.Tangent(t));
			_temp.DeltaPos = float3.zero;
			_temp.DirRotation = quaternion.identity;
			_temp.DirRatio = 1f;

			switch (SegmentData.Mode)
			{
				case Mode.Flat:
				{
					position.y = nodeData.Position.y;
					direction = direction.MakeFlatNormalized();

					if (nodeData.IsEndNode)
						_temp.DirRatio *= SegmentData.Stretch;
					break;
				}
				case Mode.Slope:
				{
					if (nodeData.Style.SupportDeltaHeight != SupportOption.None)
						_temp.DeltaPos.y = PosDelta.y;

					if (nodeData.Style.SupportSlope != SupportOption.None)
					{
						var axis = direction.MakeFlat().Turn90(true);
						_temp.DirRotation = quaternion.AxisAngle(
							math.normalizesafe(axis),
							math.radians(SegmentData.SlopeAngle));
					}

					if (nodeData.IsEndNode)
						_temp.DirRatio *= SegmentData.Stretch;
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
					_temp.DeltaPos += (Vector3)math.mul(
						quaternion.RotateY(-angle), (float3)PosDelta);

					var deltaDir = DirDelta;

					if (deltaDir.x != 0f)
						_temp.DirRotation = math.mul(
							_temp.DirRotation,
							quaternion.RotateY(math.radians(deltaDir.x)));

					if (deltaDir.y != 0f)
					{
						var axis = direction.MakeFlat().Turn90(true);
						_temp.DirRotation = math.mul(
							_temp.DirRotation,
							quaternion.AxisAngle(
								math.normalizesafe(axis),
								math.radians(deltaDir.y)));
					}

					if (deltaDir.z != 0f)
						_temp.DirRatio *= deltaDir.z;
					break;
				}
			}

			_temp.Position = position;
			_temp.Direction = direction;
		}

		public void CalculateNotMain(BezierTrajectory left, BezierTrajectory right)
		{
			var nodeData = SegmentData.NodeData;

			var t = math.clamp(
				_temp.RawT,
				_temp.MinT + (nodeData.IsMiddleNode || SegmentData.IsNodeLess
					? 0f
					: _temp.DeltaT),
				_temp.MaxT - _temp.DeltaT);

			var position = _temp.RawTrajectory.Position(t);
			var direction = math.normalizesafe(_temp.RawTrajectory.Tangent(t));
			_temp.DeltaPos = float3.zero;
			_temp.DirRotation = quaternion.identity;
			_temp.DirRatio = 1f;

			switch (SegmentData.Mode)
			{
				case Mode.Flat:
				{
					position.y = nodeData.Position.y;
					direction = direction.MakeFlatNormalized();

					if (nodeData.IsEndNode)
						_temp.DirRatio *= SegmentData.Stretch;
					break;
				}
				case Mode.Slope:
				{
					if (nodeData.Style.SupportDeltaHeight != SupportOption.None
						&& SegmentData.FollowSlope == false)
						_temp.DeltaPos.y = PosDelta.y;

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
						_temp.DirRatio *= SegmentData.Stretch;
					break;
				}
			}

			_temp.Position = position;
			_temp.Direction = direction;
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
			_final = _temp;
		}


		public float FromMainT(float t) => _temp.RawTrajectory.FromPartT(1, t);
		public float FromAdditionalT(float t) => _temp.RawTrajectory.FromPartT(0, t);
		public float ToMainT(float t) => _temp.RawTrajectory.ToPartT(1, t);
		public float ToAdditionalT(float t) => _temp.RawTrajectory.ToPartT(0, t);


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
			var fixPosition = (first._temp.Position + second._temp.Position) * 0.5f;
			first._temp.Position = fixPosition;
			second._temp.Position = fixPosition;

			var fixDirection = MathExtensions.NormalizeXZ(
				first._temp.Direction - second._temp.Direction);

			var firstFixDirection = fixDirection;
			firstFixDirection.y = first._temp.Direction.y;
			first._temp.Direction = firstFixDirection;

			var secondFixDirection = -fixDirection;
			secondFixDirection.y = second._temp.Direction.y;
			second._temp.Direction = secondFixDirection;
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
					right._temp.Position,
					right._temp.Direction,
					new BezierTrajectory.Data(true, true, true));

				var linePos = left._temp.Position;
				var lineDir = new float3(0f, 1f, 0f);
				var line = new Colossal.Mathematics.Line3.Segment(
					linePos, (float3)linePos + lineDir);

				Colossal.Mathematics.MathUtils.Distance(
					bezier.Curve, linePos, out float t);
				if (t > 0f)
				{
					left._temp.Position = (float3)bezier.Position(t);
					left._temp.Direction = math.normalizesafe((float3)bezier.Tangent(t));
				}
			}
			else
			{
				var bezier = new BezierTrajectory(
					(float3)right.MainTrajectory.StartPosition,
					(float3)right.MainTrajectory.StartDirection,
					left._temp.Position,
					left._temp.Direction,
					new BezierTrajectory.Data(true, true, true));

				var linePos = right._temp.Position;
				Colossal.Mathematics.MathUtils.Distance(
					bezier.Curve, linePos, out float t);
				if (t > 0f)
				{
					right._temp.Position = (float3)bezier.Position(t);
					right._temp.Direction = math.normalizesafe((float3)bezier.Tangent(t));
				}
			}
		}


		public void RenderGuides(
			NcOverlayRenderSystem renderer,
			OverlayData dataAllow, OverlayData dataForbidden, OverlayData dataDefault)
		{
			// Always use the live trajectory so the guide aligns with the current contour crossbar.
			var traj  = _final.RawTrajectory;
			var mainT = _final.MainT;
			var minT  = _final.MinT;
			var defT  = _final.DefaultT;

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
			NcOverlayRenderSystem renderer, ITrajectory trajectory, OverlayData data)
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
			NcOverlayRenderSystem renderer,
			OverlayData centerData, OverlayData circleData)
		{
			RenderCenter(renderer, centerData);
			RenderCircle(renderer, circleData);
		}

		public void RenderCenter(
			NcOverlayRenderSystem renderer, OverlayData data)
		{
			var markerPosition = MarkerPos;
			if (math.distancesq(markerPosition, _final.Position) > 0.25f)
			{
				var color = data.Color.HasValue
					? data.Color.Value
					: (UnityEngine.Color)Colors.White128;
				var lineData = new OverlayData { Color = color };
				var line = new StraightTrajectory(markerPosition, _final.Position);
				renderer.RenderBezier(line.ToBezier(), lineData);
			}
			renderer.RenderCircle(
				markerPosition, data,
				data.Width ?? SegmentEndData.CornerCenterRadius * 2f, 0f);
		}

		public void RenderCircle(
			NcOverlayRenderSystem renderer, OverlayData data)
		{
			renderer.RenderCircle(
				MarkerPos, data,
				SegmentEndData.CornerCircleRadius * 2f + 0.5f,
				SegmentEndData.CornerCircleRadius * 2f - 0.5f);
		}

		public override string ToString()
		{
			return $"{Type}: rawT={_final.RawT}; minT={_final.MinT}; " +
				$"maxT={_final.MaxT}; position={_final.Position};";
		}
	}
}
