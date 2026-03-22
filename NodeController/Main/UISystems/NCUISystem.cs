using System.Collections.Generic;
using Colossal.UI.Binding;
using Game.Net;
using Game.Tools;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Tools;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.UISystems
{
	/// <summary>
	/// UI system that exposes tool state to the frontend via bindings
	/// and receives modification commands via triggers.
	/// All data flows through this system — the frontend never touches
	/// ECS or domain objects directly.
	/// </summary>
	public partial class NCUISystem : ExtendedUISystemBase
	{
		private NodeControllerTool tool;
		private ToolSystem toolSystem;

		// --- Read bindings (C# → UI) ---
		private GetterValueBinding<bool> isToolActive;
		private GetterValueBinding<int> currentModeType;
		private GetterValueBinding<bool> hasSelectedNode;
		private GetterValueBinding<int> selectedNodeEdgeCount;
		private GetterValueBinding<int> selectedNodeModeValue;
		private GetterValueBinding<float> selectedNodeShift;
		private GetterValueBinding<SegmentEndUIData[]> segmentEndDatas;

		// --- Node style support flags ---
		private GetterValueBinding<string> nodeStyleType;
		private GetterValueBinding<bool> supportFreeForm;
		private GetterValueBinding<bool> supportSlope;
		private GetterValueBinding<bool> supportTwist;
		private GetterValueBinding<bool> supportStretch;
		private GetterValueBinding<bool> supportShift;
		private GetterValueBinding<bool> supportDeltaHeight;
		private GetterValueBinding<bool> hasRoad;
		protected override bool UseKeyPrefixes => true;
		protected override void OnCreate()
		{
			base.OnCreate();
			tool = World.GetOrCreateSystemManaged<NodeControllerTool>();
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();

			// --- State bindings ---
			isToolActive = CreateBinding("isToolActive",
				() => toolSystem.activeTool == tool);
			currentModeType = CreateBinding("currentModeType",
				() => (int)tool.CurrentModeType);
			hasSelectedNode = CreateBinding("hasSelectedNode",
				() => tool.SelectedNode != Entity.Null);
			selectedNodeEdgeCount = CreateBinding("selectedNodeEdgeCount",
				() => GetEdgeCount());
			selectedNodeModeValue = CreateBinding("selectedNodeMode",
				() => GetNodeModeValue());
			selectedNodeShift = CreateBinding("selectedNodeShift",
				() => GetNodeShift());
			segmentEndDatas = CreateBinding("segmentEnds",
				() => GetSegmentEndDatas());

			// --- Style support bindings ---
			nodeStyleType = CreateBinding("nodeStyleType",
				() => GetNodeStyleTypeName());
			supportFreeForm = CreateBinding("supportFreeForm",
				() => GetSupportFreeForm());
			supportSlope = CreateBinding("supportSlope",
				() => GetStyleFlag(s => s.SupportSlope));
			supportTwist = CreateBinding("supportTwist",
				() => GetStyleFlag(s => s.SupportTwist));
			supportStretch = CreateBinding("supportStretch",
				() => GetStyleFlag(s => s.SupportStretch));
			supportShift = CreateBinding("supportShift",
				() => GetStyleFlag(s => s.SupportShift));
			supportDeltaHeight = CreateBinding("supportDeltaHeight",
				() => GetStyleFlag(s => s.SupportDeltaHeight));
			hasRoad = CreateBinding("hasRoad",
				() => GetHasRoad());

			// --- Tool activation trigger ---
			CreateTrigger("selectTool", () =>
			{
				toolSystem.activeTool = tool;
			});

			// --- Action triggers (UI → C#) ---
			CreateTrigger("setKeepDefaults", () => tool.SetKeepDefaults());
			CreateTrigger("resetToDefault", () => tool.ResetToDefault());
			CreateTrigger("makeStraight",
				() => tool.MakeStraightEnds());
			CreateTrigger<int>("resetSegmentEnd",
				(segIndex) => ResetSegmentEndByIndex(segIndex));

			// --- Per-segment modification triggers (CS1-style) ---
			CreateTrigger<int, float>("setOffset",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetOffset(seg, value)));
			CreateTrigger<int, float>("setShift",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetShift(seg, value)));
			CreateTrigger<int, float>("setRotate",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetRotate(seg, value)));
			CreateTrigger<int, float>("setStretch",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetStretch(seg, value)));
			CreateTrigger<int, int>("setSegmentMode",
				(segIndex, modeValue) => SetSegmentMode(segIndex, modeValue));
			CreateTrigger<int, int>("setCrosswalk",
				(segIndex, mode) => SetCrosswalk(segIndex, mode));

			// --- Node-level triggers ---
			CreateTrigger<float>("setNodeShift", (value) => SetNodeShift(value));
			CreateTrigger<int>("setNodeMode", (modeValue) => SetNodeMode(modeValue));
			CreateTrigger<int>("setAllCrosswalks",
				(mode) => SetAllCrosswalks(mode));
		}

		// =================================================================
		// Getter helpers
		// =================================================================

		private int GetEdgeCount()
		{
			if (tool.SelectedNode == Entity.Null) return 0;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			return segEnds?.Count ?? 0;
		}

		private int GetNodeModeValue()
		{
			if (tool.SelectedNode == Entity.Null) return 0;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return (int)nodeData.Mode;
		}

		private float GetNodeShift()
		{
			if (tool.SelectedNode == Entity.Null) return 0f;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.Shift;
		}

		private string GetNodeStyleTypeName()
		{
			if (tool.SelectedNode == Entity.Null) return "";
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.StyleType.ToString();
		}

		private bool GetSupportFreeForm()
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.Style.SupportsFreeForm;
		}

		private bool GetStyleFlag(System.Func<NodeStyle, SupportOption> selector)
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return selector(nodeData.Style) != SupportOption.None;
		}

		private bool GetHasRoad()
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.HasRoad;
		}

		private SegmentEndUIData[] GetSegmentEndDatas()
		{
			if (tool.SelectedNode == Entity.Null)
				return System.Array.Empty<SegmentEndUIData>();

			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || segEnds.Count == 0)
				return System.Array.Empty<SegmentEndUIData>();

			var result = new SegmentEndUIData[segEnds.Count];
			for (int i = 0; i < segEnds.Count; i++)
				result[i] = SegmentEndUIData.From(segEnds[i], i, EntityManager);

			return result;
		}

		// =================================================================
		// Action helpers
		// =================================================================

		private SegmentEndData GetSegEndByIndex(int index)
		{
			if (tool.SelectedNode == Entity.Null) return null;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || index < 0 || index >= segEnds.Count)
				return null;
			return segEnds[index];
		}

		private void SetSegEndValue(int segIndex, System.Action<SegmentEndData> action)
		{
			if (segIndex == -1)
			{
				// "All" mode: apply to every connected segment end
				if (tool.SelectedNode == Entity.Null) return;
				var segEnds = tool.Manager
					.GetSegmentEnds(tool.SelectedNode);
				if (segEnds == null) return;
				for (int i = 0; i < segEnds.Count; i++)
					action(segEnds[i]);
			}
			else
			{
				var seg = GetSegEndByIndex(segIndex);
				if (seg != null) action(seg);
			}
		}

		private void ResetSegmentEndByIndex(int segIndex)
		{
			var seg = GetSegEndByIndex(segIndex);
			if (seg != null)
				tool.ResetSegmentEnd(seg.SegmentEntity);
		}

		private void SetSegmentMode(int segIndex, int modeValue)
		{
			var seg = GetSegEndByIndex(segIndex);
			if (seg == null) return;

			seg.Mode = (Mode)modeValue;
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetCrosswalk(int segIndex, int mode)
		{
			var crosswalkMode = (CrosswalkMode)mode;
			if (segIndex == -1)
			{
				SetAllCrosswalks((int)crosswalkMode);
				return;
			}
			var seg = GetSegEndByIndex(segIndex);
			if (seg == null) return;
			seg.CrosswalkMode = crosswalkMode;
			tool.ApplyCrosswalkToECS(seg);
		}

		private void SetAllCrosswalks(int mode)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var crosswalkMode = (CrosswalkMode)mode;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null) return;
			foreach (var seg in segEnds)
			{
				seg.CrosswalkMode = crosswalkMode;
				tool.ApplyCrosswalkToECS(seg);
			}
		}

		private void SetNodeShift(float value)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			nodeData.Shift = math.clamp(value, NodeData.MinShift, NodeData.MaxShift);
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetNodeMode(int modeValue)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var newMode = (Mode)modeValue;

			if (newMode == Mode.Slope)
			{
				// Auto-compute best linear slope
				SlopeNode();
				return;
			}

			if (newMode == Mode.Flat)
			{
				// Flatten: level the intersection
				FlattenNode();
				return;
			}

			// FreeForm: just set the mode, no geometry changes
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			nodeData.Mode = newMode;

			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds != null)
			{
				foreach (var seg in segEnds)
					seg.Mode = newMode;
			}

			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		/// <summary>
		/// Auto-computes best linear slope through the node.
		/// Target node Y = weighted average of neighbor heights
		/// (by inverse XZ edge length). Endpoint and control point
		/// Y are linearly interpolated along each edge.
		/// </summary>
		private void SlopeNode()
		{
			var node = tool.SelectedNode;
			var nodeData = tool.Manager.GetOrCreateNodeData(node);
			nodeData.Mode = Mode.Slope;

			var segEnds = tool.Manager.GetSegmentEnds(node);
			if (segEnds == null || segEnds.Count == 0) return;

			// Gather neighbor positions and compute target Y
			float weightedSum = 0f;
			float totalInvLen = 0f;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
				var segEntity = seg.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var bezier = EntityManager
					.GetComponentData<Curve>(segEntity).m_Bezier;
				var nearEnd = seg.IsStartNode ? bezier.a : bezier.d;
				var neighborPos = tool.GetNeighborNodePosition(
					segEntity, node);

				var edgeLenXZ = math.distance(
					nearEnd.xz, neighborPos.xz);
				if (edgeLenXZ < 0.01f) continue;

				float w = 1f / edgeLenXZ;
				weightedSum += neighborPos.y * w;
				totalInvLen += w;
			}

			float targetY = totalInvLen > 0f
				? weightedSum / totalInvLen
				: nodeData.Position.y;

			// Write bezier Y for each edge
			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
				seg.Mode = Mode.Slope;

				var segEntity = seg.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var curve = EntityManager
					.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;
				bool isStart = seg.IsStartNode;

				var nearEnd = isStart ? bezier.a : bezier.d;
				var ctrlPt = isStart ? bezier.b : bezier.c;
				var farEnd = isStart ? bezier.d : bezier.a;

				var neighborPos = tool.GetNeighborNodePosition(
					segEntity, node);

				// Control point ratio (NT-style)
				var edgeLenXZ = math.distance(
					nearEnd.xz, farEnd.xz);
				var ctrlDistXZ = math.distance(
					nearEnd.xz, ctrlPt.xz);
				var ratio = edgeLenXZ > 0.01f
					? math.clamp(ctrlDistXZ / edgeLenXZ, 0f, 1f)
					: 1f / 3f;

				// Set Y values
				if (isStart)
				{
					bezier.a.y = targetY;
					bezier.b.y = math.lerp(
						targetY, neighborPos.y, ratio);
				}
				else
				{
					bezier.d.y = targetY;
					bezier.c.y = math.lerp(
						targetY, neighborPos.y, ratio);
				}

				curve.m_Bezier = bezier;
				EntityManager.SetComponentData(segEntity, curve);

				seg.Endpoint = isStart ? bezier.a : bezier.d;
				seg.ControlPoint = isStart ? bezier.b : bezier.c;
			}

			tool.MarkEdgeAndNodeUpdated(node);
		}

		/// <summary>
		/// Flattens the node: sets endpoint Y and control point Y
		/// at the node side to the current node height for all
		/// connected edges, producing a level intersection.
		/// </summary>
		private void FlattenNode()
		{
			var node = tool.SelectedNode;
			var nodeData = tool.Manager.GetOrCreateNodeData(node);
			float nodeY = nodeData.Position.y;

			nodeData.Mode = Mode.Flat;

			var segEnds = tool.Manager.GetSegmentEnds(node);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.Mode = Mode.Flat;

				var segEntity = segEnd.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var curve = EntityManager
					.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;

				if (segEnd.IsStartNode)
				{
					bezier.a.y = nodeY;
					bezier.b.y = nodeY;
				}
				else
				{
					bezier.d.y = nodeY;
					bezier.c.y = nodeY;
				}

				curve.m_Bezier = bezier;
				EntityManager.SetComponentData(segEntity, curve);

				// Store in domain data
				segEnd.Endpoint = segEnd.IsStartNode
					? bezier.a : bezier.d;
				segEnd.ControlPoint = segEnd.IsStartNode
					? bezier.b : bezier.c;
			}

			tool.MarkEdgeAndNodeUpdated(node);
		}

		// =================================================================
		// CS1-style setters: Offset/Shift/Rotate/Stretch → bezier deltas
		// =================================================================

		/// <summary>
		/// Gets the tangent and perpendicular directions for a segment end.
		/// Tangent points away from the node along the segment.
		/// </summary>
		private void GetSegmentDirs(
			SegmentEndData seg, out float3 tangent, out float3 perp)
		{
			tangent = float3.zero;
			perp = float3.zero;
			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return;

			var bezier = EntityManager.GetComponentData<Curve>(
				seg.SegmentEntity).m_Bezier;
			tangent = seg.IsStartNode
				? math.normalizesafe(bezier.b - bezier.a)
				: math.normalizesafe(bezier.c - bezier.d);
			tangent.y = 0;
			tangent = math.normalizesafe(tangent);
			perp = new float3(-tangent.z, 0, tangent.x);
		}

		private void SetOffset(SegmentEndData seg, float value)
		{
			GetSegmentDirs(seg, out var tangent, out var perp);
			float currentShift = math.dot(seg.EndpointDelta, perp);
			float3 newDelta = new float3(
				tangent.x * value + perp.x * currentShift,
				0,
				tangent.z * value + perp.z * currentShift);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;
			WriteCurveAndMark(seg);
		}

		private void SetShift(SegmentEndData seg, float value)
		{
			GetSegmentDirs(seg, out var tangent, out var perp);
			float currentOffset = math.dot(seg.EndpointDelta, tangent);
			float3 newDelta = new float3(
				tangent.x * currentOffset + perp.x * value,
				0,
				tangent.z * currentOffset + perp.z * value);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;

			// Shift control point by the same lateral delta
			// so the entire bezier translates sideways
			float3 lateralDelta = perp * value;
			seg.ControlPoint = seg.OriginalControlPoint + lateralDelta;

			WriteCurveAndMark(seg);
		}

		private void SetRotate(SegmentEndData seg, float degrees)
		{
			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return;

			// Get original (unmodified) handle vector
			float3 origEndpoint = seg.OriginalEndpoint;
			float3 origHandle = seg.OriginalControlPoint;

			float3 baseVec = origHandle - origEndpoint;
			float dist = math.length(baseVec);
			float3 baseTan = math.normalizesafe(baseVec);

			// Rotate the tangent by the given angle (XZ plane)
			float rad = math.radians(degrees);
			float cosR = math.cos(rad);
			float sinR = math.sin(rad);
			float3 rotated = new float3(
				baseTan.x * cosR - baseTan.z * sinR,
				baseTan.y,
				baseTan.x * sinR + baseTan.z * cosR);

			// Also rotate the endpoint's existing offset/shift delta
			// so the entire bezier pivots, not just the handle
			float3 endDelta = seg.Endpoint - origEndpoint;
			float3 rotatedDelta = new float3(
				endDelta.x * cosR - endDelta.z * sinR,
				endDelta.y,
				endDelta.x * sinR + endDelta.z * cosR);
			seg.Endpoint = origEndpoint + rotatedDelta;

			// Control point follows the rotated endpoint
			seg.ControlPoint = seg.Endpoint + rotated * dist;
			WriteCurveAndMark(seg);
		}

		private void SetStretch(SegmentEndData seg, float value)
		{
			seg.Stretch = math.clamp(value, 0.01f, 5f);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		/// <summary>
		/// Writes the segment end's modified points to the Curve, persists
		/// to ECS, and triggers geometry recalculation.
		/// </summary>
		private void WriteCurveAndMark(SegmentEndData seg)
		{
			var segEntity = seg.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			// Write directly to Curve
			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			var bezier = curve.m_Bezier;
			if (seg.IsStartNode)
			{
				bezier.a = seg.Endpoint;
				bezier.b = seg.ControlPoint;
			}
			else
			{
				bezier.d = seg.Endpoint;
				bezier.c = seg.ControlPoint;
			}
			curve.m_Bezier = bezier;
			EntityManager.SetComponentData(segEntity, curve);

		}
	}

	/// <summary>
	/// DTO sent to the UI representing one segment end's state.
	/// Exposes CS1-style Offset/Shift/Rotate/Stretch values.
	/// Serialized via GenericUIWriter's reflection-based object writer.
	/// </summary>
	public class SegmentEndUIData
	{
		public int Index { get; set; }
		public int EntityIndex { get; set; }
		public bool IsStartNode { get; set; }

		/// <summary>Longitudinal offset along segment tangent (meters).</summary>
		public float Offset { get; set; }

		/// <summary>Lateral shift perpendicular to segment (meters).</summary>
		public float Shift { get; set; }

		/// <summary>Rotation angle of the control handle (degrees).</summary>
		public float Rotate { get; set; }

		/// <summary>Stretch factor (1 = default, shown as percentage).</summary>
		public float Stretch { get; set; }

		public bool IsModified { get; set; }
		public int CrosswalkMode { get; set; }

		public static SegmentEndUIData From(
			SegmentEndData seg, int index, EntityManager em)
		{
			float offset = 0f, shift = 0f, rotate = 0f;

			if (em.HasComponent<Curve>(seg.SegmentEntity))
			{
				// Tangent from original (unmodified) direction
				float3 origTangent = math.normalizesafe(
					seg.OriginalControlPoint - seg.OriginalEndpoint);
				origTangent.y = 0;
				origTangent = math.normalizesafe(origTangent);
				float3 perp = new float3(-origTangent.z, 0, origTangent.x);

				// Project endpoint delta onto tangent/perp
				offset = math.dot(seg.EndpointDelta, origTangent);
				shift = math.dot(seg.EndpointDelta, perp);

				// Compute rotation angle between original and modified tangent
				float3 baseTan = math.normalizesafe(
					seg.OriginalControlPoint - seg.OriginalEndpoint);
				float3 modTan = math.normalizesafe(
					seg.ControlPoint - seg.Endpoint);

				// Signed angle in XZ plane
				float cross = baseTan.x * modTan.z - baseTan.z * modTan.x;
				float dot = baseTan.x * modTan.x + baseTan.z * modTan.z;
				rotate = math.degrees(math.atan2(cross, dot));
			}

			return new SegmentEndUIData
			{
				Index = index,
				EntityIndex = seg.SegmentEntity.Index,
				IsStartNode = seg.IsStartNode,
				Offset = offset,
				Shift = shift,
				Rotate = rotate,
				Stretch = seg.Stretch,
				IsModified = seg.IsModified,
				CrosswalkMode = (int)seg.CrosswalkMode,
			};
		}
	}
}
