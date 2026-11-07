using Game;
using Game.Common;
using Game.Rendering;
using Game.Tools;
using Game.Vehicles;
using NodeController.Domain.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Systems
{
	/// <summary>
	/// Leans trains and trams with the track by editing the render pose only. Runs right
	/// after ObjectInterpolateSystem. The rotation is rebuilt from forward and world up,
	/// so a stationary train cannot accumulate roll and resetting twist returns it to flat.
	/// The carriage origin sits at rail height, so rolling around it needs no offset.
	/// </summary>
	public partial class NcVehicleBankingSystem : GameSystemBase
	{
		private EntityQuery _mTrainQuery;
		private EntityQuery _mTwistedEdgeQuery;

		protected override void OnCreate()
		{
			base.OnCreate();
			_mTrainQuery = new EntityQueryBuilder(Allocator.Temp)
				.WithAll<Train, TrainCurrentLane, InterpolatedTransform>()
				.WithNone<Deleted, Temp>()
				.Build(this);
			_mTwistedEdgeQuery = new EntityQueryBuilder(Allocator.Temp)
				.WithAll<NcTwist>()
				.Build(this);
			RequireForUpdate(_mTrainQuery);
			RequireForUpdate(_mTwistedEdgeQuery);
		}

		protected override void OnUpdate()
		{
			using var edges = _mTwistedEdgeQuery.ToEntityArray(Allocator.Temp);
			using var ends = TwistLaneSampler.BuildLaneEnds(EntityManager, edges, Allocator.Temp);
			if (ends.IsEmpty)
				return;

			using var trains = _mTrainQuery.ToEntityArray(Allocator.Temp);

			foreach (var train in trains)
			{
				var pose = EntityManager.GetComponentData<InterpolatedTransform>(train);
				var lanes = EntityManager.GetComponentData<TrainCurrentLane>(train);
				float3 forward = math.forward(pose.m_Rotation);

				float roll = 0.5f * (
					TwistLaneSampler.RollAt(EntityManager, lanes.m_Front.m_Lane, pose.m_Position, forward, ends)
					+ TwistLaneSampler.RollAt(EntityManager, lanes.m_Rear.m_Lane, pose.m_Position, forward, ends));

				// ObjectInterpolateSystem rewrites the pose each frame, so flat track needs no write.
				if (math.abs(roll) < 0.001f)
					continue;

				quaternion banked = math.mul(
					quaternion.LookRotationSafe(forward, math.up()),
					quaternion.RotateZ(math.radians(roll)));

				pose.m_Rotation = banked;
				EntityManager.SetComponentData(train, pose);
			}
		}
	}
}
