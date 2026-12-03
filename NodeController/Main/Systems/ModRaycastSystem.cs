using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Input;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Systems {
#if WITH_BURST
	[BurstCompile]
#endif
	public partial class ModRaycastSystem : SystemBase
	{
		private TerrainSystem _terrainSystem;
		private EntityQuery _terrainQuery;
		private NativeReference<CustomRaycastInput> _input;
		private NativeReference<CustomRaycastResult> _result;
		private NativeReference<RaycastResult> _terrainResult;

		protected override void OnCreate()
		{
			base.OnCreate();
			_terrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
			_input = new NativeReference<CustomRaycastInput>(Allocator.Persistent);
			_result = new NativeReference<CustomRaycastResult>(Allocator.Persistent);
			_terrainResult = new NativeReference<RaycastResult>(Allocator.Persistent);
			_terrainQuery = GetEntityQuery(ComponentType.ReadOnly<Terrain>(), ComponentType.Exclude<Temp>());
			Enabled = false;
		}

		protected override void OnDestroy()
		{
			if (_input.IsCreated) _input.Dispose();
			if (_result.IsCreated) _result.Dispose();
			if (_terrainResult.IsCreated) _terrainResult.Dispose();
			base.OnDestroy();
		}

		protected override void OnUpdate()
		{
			_result.Value = default;
			_terrainResult.Value = default;

			if (_input.Value.line.a.Equals(default) && _input.Value.line.b.Equals(default))
			{
				var mouseRay = GetMouseRay();
				_input.Value = new CustomRaycastInput
				{
					line = mouseRay,
					typeMask = TypeMask.Terrain,
					fovTan = Camera.main != null ? math.tan(math.radians(Camera.main.fieldOfView) * 0.5f) : 1f,
					heightOverride = 0f,
				};
			}

			PerformRaycast();
			_input.Value = default;
		}

		private void PerformRaycast()
		{
			CustomRaycastInput input = _input.Value;

			JobHandle jobHandle = default;
			if ((input.typeMask & TypeMask.Terrain) != 0 && !_terrainQuery.IsEmptyIgnoreFilter)
			{
				RaycastTerrainJob terrainJob = new RaycastTerrainJob
				{
					input = input,
					result = _terrainResult,
					terrainData = _terrainSystem.GetHeightData(),
					terrainEntity = _terrainQuery.GetSingletonEntity(),
				};
				jobHandle = terrainJob.Schedule(Dependency);
				_terrainSystem.AddCPUHeightReader(jobHandle);
				jobHandle.Complete();
			}

			if ((input.typeMask & TypeMask.Terrain) != 0 && _terrainResult.Value.m_Owner != Entity.Null)
			{
				_result.Value = new CustomRaycastResult
				{
					hit = _terrainResult.Value.m_Hit,
					owner = _terrainResult.Value.m_Owner,
				};
			}
		}

		public void SetInput(CustomRaycastInput input)
		{
			_input.Value = input;
			Enabled = true;
		}

		public bool GetRaycastResult(out CustomRaycastResult result)
		{
			result = _result.Value;
			return result.owner != Entity.Null;
		}

		private static Line3.Segment GetMouseRay()
		{
			var cam = Camera.main;
			if (cam == null)
				return default;

			var mousePos = InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);
			return new Line3.Segment(ray.origin, ray.origin + ray.direction * 1000f);
		}

		public struct CustomRaycastInput
		{
			public Line3.Segment line;
			public TypeMask typeMask;
			public float fovTan;
			public float heightOverride;
		}

		public struct CustomRaycastResult
		{
			public RaycastHit hit;
			public Entity owner;
		}

		[BurstCompile]
		private struct RaycastTerrainJob : IJob
		{
			[ReadOnly] public CustomRaycastInput input;
			[ReadOnly] public TerrainHeightData terrainData;
			[ReadOnly] public Entity terrainEntity;
			public NativeReference<RaycastResult> result;

			public void Execute()
			{
				Line3.Segment segment = input.line;
				if ((input.typeMask & TypeMask.Terrain) != 0
					&& TerrainUtils.Raycast(ref terrainData, segment, false, out float t2, out float3 normal, out _))
				{
					float3 pos = MathUtils.Position(segment, t2);
					if (input.heightOverride > 0f)
					{
						float3 pos2 = pos;
						pos2.y = input.heightOverride;
						if (TryIntersectLineWithPlane(segment, new Triangle3(pos2, pos2 + new float3(1, 0, 1), pos2 + math.right()), minDot: 0.05f, out float d) && d >= 0f && (double)d <= 1.0)
						{
							pos = MathUtils.Position(segment, d);
						}
					}

					RaycastResult value = new RaycastResult
					{
						m_Owner = terrainEntity,
						m_Hit = new RaycastHit
						{
							m_HitEntity = terrainEntity,
							m_Position = pos,
							m_HitPosition = pos,
							m_HitDirection = normal,
							m_CellIndex = int2.zero,
							m_NormalizedDistance = t2 + 1f / math.max(1f, MathUtils.Length(segment)),
							m_CurvePosition = 0
						}
					};
					result.Value = value;
				}
			}

			private static bool TryIntersectLineWithPlane(Line3 line, Triangle3 plane, float minDot, out float d)
			{
				float3 x = math.normalize(MathUtils.NormalCW(plane));
				if (math.abs(math.dot(x, math.normalize(line.ab))) > minDot)
				{
					float3 y = line.a - plane.a;
					d = (0f - math.dot(x, y)) / math.dot(x, line.ab);
					return true;
				}
				d = 0f;
				return false;
			}
		}
	}
}