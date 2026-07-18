namespace NodeController.Main.Tools {
	using Game.Audio;
	using Game.Common;
	using Game.Net;
	using Game.Prefabs;
	using Game.Tools;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using Node = Game.Net.Node;

	public partial class NodeControllerTool
	{

		public Entity TryGetRaycast(out RaycastHit hit)
		{
			hit = default;
			if (_modRaycastSystem != null && _modRaycastSystem.Enabled
				&& _modRaycastSystem.GetRaycastResult(out var modResult))
			{
				hit = modResult.hit;
				return modResult.owner;
			}
			if (m_ToolRaycastSystem.GetRaycastResult(out RaycastResult result)
				&& result.m_Owner != Entity.Null)
			{
				hit = result.m_Hit;
				return result.m_Owner;
			}
			return Entity.Null;
		}

		public Entity ResolveNodeFromHit(Entity entity, RaycastHit hit)
		{
			if (EntityManager.HasComponent<Node>(entity))
				return entity;

			if (EntityManager.HasComponent<Edge>(entity))
			{
				var edge = EntityManager.GetComponentData<Edge>(entity);
				var startNode = EntityManager.GetComponentData<Node>(edge.m_Start);
				var endNode = EntityManager.GetComponentData<Node>(edge.m_End);
				var distStart = math.distance(hit.m_Position, startNode.m_Position);
				var distEnd = math.distance(hit.m_Position, endNode.m_Position);
				return distStart < distEnd ? edge.m_Start : edge.m_End;
			}

			return Entity.Null;
		}

		public float3 GetRayPosition(float height)
		{
			var cam = UnityEngine.Camera.main;
			if (cam != null)
			{
				var mousePos = Game.Input.InputManager.instance.mousePosition;
				var ray = cam.ScreenPointToRay(mousePos);

				if (math.abs(ray.direction.y) > 1e-6f)
				{
					float t = (height - ray.origin.y) / ray.direction.y;
					if (t >= 0f)
					{
						var hit = ray.origin + ray.direction * t;
						return new float3(hit.x, height, hit.z);
					}
				}
			}

			if (m_ToolRaycastSystem.GetRaycastResult(out RaycastResult result))
			{
				var hitPos = result.m_Hit.m_Position;
				return new float3(hitPos.x, height, hitPos.z);
			}
			return new float3(0f, height, 0f);
		}

		public Line3.Segment GetMouseRay()
		{
			var cam = UnityEngine.Camera.main;
			if (cam != null)
			{
				var mousePos = Game.Input.InputManager.instance.mousePosition;
				var ray = cam.ScreenPointToRay(mousePos);
				float3 a = ray.origin;
				float3 b = ray.origin + ray.direction * 1000f;
				return new Line3.Segment(a, b);
			}
			return default;
		}


		public bool RaySphereTest(float3 sphereCenter, float radius, out float t)
		{
			t = float.MaxValue;
			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);
			float3 rayOrigin = ray.origin;
			float3 rayDir = math.normalize((float3)ray.direction);

			var oc = rayOrigin - sphereCenter;
			var a = math.dot(rayDir, rayDir);
			var b = 2.0f * math.dot(oc, rayDir);
			var c = math.dot(oc, oc) - radius * radius;
			var discriminant = b * b - 4f * a * c;

			if (discriminant < 0f) return false;

			t = (-b - math.sqrt(discriminant)) / (2.0f * a);
			return t >= 0f;
		}

		public bool RayRingTest(
			float3 center, float ringRadius, float threshold, out float t)
		{
			t = float.MaxValue;
			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);

			float3 normal = new float3(0f, 1f, 0f);
			float denom = math.dot(normal, (float3)ray.direction);
			if (math.abs(denom) < 0.0001f) return false;

			float planeT = math.dot(center - (float3)ray.origin, normal) / denom;
			if (planeT < 0f) return false;

			var planeHit = (float3)ray.origin + (float3)ray.direction * planeT;
			var distFromCenter = math.distance(planeHit, center);

			if (math.abs(distFromCenter - ringRadius) <= threshold)
			{
				t = planeT;
				return true;
			}
			return false;
		}

		public bool TryGetAxisIntersection(
			float3 axisOrigin, float3 axisDir, out float3 intersection)
		{
			intersection = axisOrigin;

			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);
			float3 rayOrigin = ray.origin;
			float3 rayDir = math.normalize((float3)ray.direction);

			var w0 = rayOrigin - axisOrigin;
			var a = math.dot(rayDir, rayDir);
			var b = math.dot(rayDir, axisDir);
			var c = math.dot(axisDir, axisDir);
			var d = math.dot(rayDir, w0);
			var e = math.dot(axisDir, w0);
			var denom = a * c - b * b;

			if (math.abs(denom) < 0.0001f) return false;

			var tAxis = (a * e - b * d) / denom;
			intersection = axisOrigin + axisDir * tAxis;
			return true;
		}


		public void PlaySelectSound()
		{
			if (_soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = _soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			_audioManager.PlayUISound(sounds.m_SelectEntitySound);
		}

		public void PlayDragStartSound()
		{
			if (_soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = _soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			_audioManager.PlayUISound(sounds.m_NetStartSound);
		}

		public void PlayCancelSound()
		{
			if (_soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = _soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			_audioManager.PlayUISound(sounds.m_NetCancelSound);
		}

		public void PlayHoverSound()
		{
			if (_soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = _soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			_audioManager.PlayUISoundIfNotPlaying(sounds.m_NetExpandSound);
		}
	}
}
