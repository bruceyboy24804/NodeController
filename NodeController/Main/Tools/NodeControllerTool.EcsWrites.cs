namespace NodeController.Main.Tools {
	using Game.Common;
	using Game.Net;
	using Game.Prefabs;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;

	public partial class NodeControllerTool
	{
		// =====================================================================
		// ECS Writes
		// =====================================================================

		/// <summary>
		/// Writes all four bezier control points to Curve directly.
		/// Used during drag to write a De Casteljau sub-bezier where all four
		/// points are consistent — avoids the S-curve that occurs when only
		/// the node-side pair is updated while the far-side pair is stale.
		/// Does NOT add Updated (same reasoning as WriteCurve).
		/// </summary>
		internal void WriteCurveAll(SegmentEndData segEnd, Bezier4x3 fullBezier)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			curve.m_Bezier = fullBezier;
			EntityManager.SetComponentData(segEntity, curve);
		}

		/// <summary>
		/// Writes modified points to Curve directly.
		/// Does NOT add Updated — use for per-frame drag paths where triggering
		/// the geometry pipeline every frame would kill FPS.
		/// </summary>
		internal void WriteCurve(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			var bezier = curve.m_Bezier;
			if (segEnd.IsStartNode)
			{
				bezier.a = segEnd.Endpoint;
				bezier.b = segEnd.ControlPoint;
			}
			else
			{
				bezier.d = segEnd.Endpoint;
				bezier.c = segEnd.ControlPoint;
			}
			curve.m_Bezier = bezier;
			EntityManager.SetComponentData(segEntity, curve);
		}

		/// <summary>
		/// Writes modified points to Curve AND marks Updated + BatchesUpdated
		/// on the node and all connected edges. Use for one-shot commits
		/// (mouse-up, UI value change, reset, etc.).
		/// </summary>
		internal void WriteCurveAndMark(SegmentEndData segEnd)
		{
			WriteCurve(segEnd);
			MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}

		

		/// <summary>
		/// Marks a node and all connected edges + far nodes as Updated so the
		/// game recalculates geometry. Safe to call from UI triggers and OnUpdate.
		/// </summary>
		public void MarkEdgeAndNodeUpdated(Entity nodeEntity)
		{
			MarkEntityUpdated(nodeEntity);

			if (nodeEntity != Entity.Null)
			{
				var edgeIter = CreateEdgeIterator(nodeEntity);
				EdgeIteratorValue iterVal;
				while (edgeIter.GetNext(out iterVal))
				{
					var edgeEntity = iterVal.m_Edge;
					if (!EntityManager.Exists(edgeEntity)) continue;

					MarkEntityUpdated(edgeEntity);

					var edge = EntityManager.GetComponentData<Edge>(edgeEntity);
					var otherNode = iterVal.m_End ? edge.m_Start : edge.m_End;
					MarkEntityUpdated(otherNode);

					if (EntityManager.HasComponent<Aggregated>(edgeEntity))
					{
						var agg = EntityManager.GetComponentData<Aggregated>(edgeEntity)
							.m_Aggregate;
						MarkEntityUpdated(agg);
					}
				}
			}
		}
		
		private void MarkEntityUpdated(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity)) return;
			if (!EntityManager.HasComponent<Updated>(entity))
				EntityManager.AddComponent<Updated>(entity);
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

		
		private void MarkEntityBatchesOnly(EntityCommandBuffer ecb, Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity)) return;
			ecb.AddComponent<BatchesUpdated>(entity);
		}

		

		
		public void ReapplyAllModifications()
		{
			if (selectedNode == Entity.Null) return;

			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null || segEnds.Count == 0) return;

			foreach (var segEnd in segEnds)
			{
				if (!segEnd.IsModified) continue;

				var segEntity = segEnd.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity)) continue;

				var curve = EntityManager.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;

				bool needsWrite;
				if (segEnd.IsStartNode)
				{
					needsWrite = !bezier.a.Equals(segEnd.Endpoint)
					             || !bezier.b.Equals(segEnd.ControlPoint);
					if (needsWrite)
					{
						bezier.a = segEnd.Endpoint;
						bezier.b = segEnd.ControlPoint;
					}
				}
				else
				{
					needsWrite = !bezier.d.Equals(segEnd.Endpoint)
					             || !bezier.c.Equals(segEnd.ControlPoint);
					if (needsWrite)
					{
						bezier.d = segEnd.Endpoint;
						bezier.c = segEnd.ControlPoint;
					}
				}

				if (needsWrite)
				{
					curve.m_Bezier = bezier;
					EntityManager.SetComponentData(segEntity, curve);
				}
			}
		}

		// =====================================================================
		// Crosswalk Control
		// =====================================================================

		/// <summary>
		/// Determines whether crosswalk flags should be on m_Left or m_Right
		/// of the edge's Upgraded component for the given segment end.
		/// Reads the Invert flag from the node's composition data
		/// (set by CompositionSelectSystem based on isStart XOR handedness).
		/// Returns true = use m_Left, false = use m_Right.
		/// </summary>
		private bool GetCrosswalkSideIsLeft(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (EntityManager.HasComponent<Composition>(segEntity))
			{
				var comp = EntityManager.GetComponentData<Composition>(
					segEntity);
				var nodeComp = segEnd.IsStartNode
					? comp.m_StartNode : comp.m_EndNode;
				if (EntityManager.HasComponent<NetCompositionData>(
					nodeComp))
				{
					var ncd = EntityManager
						.GetComponentData<NetCompositionData>(nodeComp);
					return (ncd.m_Flags.m_General
						& CompositionFlags.General.Invert) != 0;
				}
			}
			// Fallback: standard mapping
			return segEnd.IsStartNode;
		}

		/// <summary>
		/// Reads the current crosswalk override state from the edge's
		/// Upgraded component for the given segment end.
		/// </summary>
		public CrosswalkMode ReadCrosswalkFromECS(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Upgraded>(segEntity))
				return CrosswalkMode.Default;

			var upgraded = EntityManager
				.GetComponentData<Upgraded>(segEntity);
			bool useLeft = GetCrosswalkSideIsLeft(segEnd);
			var side = useLeft
				? upgraded.m_Flags.m_Left : upgraded.m_Flags.m_Right;

			if ((side & CompositionFlags.Side.AddCrosswalk) != 0)
				return CrosswalkMode.ForceAdd;
			if ((side & CompositionFlags.Side.RemoveCrosswalk) != 0)
				return CrosswalkMode.ForceRemove;
			return CrosswalkMode.Default;
		}

		/// <summary>
		/// Writes crosswalk flags to the edge's Upgraded component
		/// for the given segment end, then triggers game recalculation.
		/// Only modifies AddCrosswalk/RemoveCrosswalk bits — preserves
		/// all other upgrade flags (traffic lights, beautification, etc.).
		/// </summary>
		public void ApplyCrosswalkToECS(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			bool useLeft = GetCrosswalkSideIsLeft(segEnd);

			// Read existing flags (or default if no Upgraded component)
			var flags = EntityManager.HasComponent<Upgraded>(segEntity)
				? EntityManager.GetComponentData<Upgraded>(segEntity)
					.m_Flags
				: default(CompositionFlags);

			// Clear old crosswalk bits on the relevant side
			const CompositionFlags.Side crosswalkBits =
				CompositionFlags.Side.AddCrosswalk
				| CompositionFlags.Side.RemoveCrosswalk;

			if (useLeft)
				flags.m_Left &= ~crosswalkBits;
			else
				flags.m_Right &= ~crosswalkBits;

			// Set new bits based on mode
			switch (segEnd.CrosswalkMode)
			{
				case CrosswalkMode.ForceAdd:
					if (useLeft)
						flags.m_Left |= CompositionFlags.Side.AddCrosswalk;
					else
						flags.m_Right |=
							CompositionFlags.Side.AddCrosswalk;
					break;
				case CrosswalkMode.ForceRemove:
					if (useLeft)
						flags.m_Left |=
							CompositionFlags.Side.RemoveCrosswalk;
					else
						flags.m_Right |=
							CompositionFlags.Side.RemoveCrosswalk;
					break;
			}

			// Write back
			if (flags == default(CompositionFlags))
			{
				// No flags left — remove component if it exists
				if (EntityManager.HasComponent<Upgraded>(segEntity))
					EntityManager.RemoveComponent<Upgraded>(segEntity);
			}
			else
			{
				var upgraded = new Upgraded { m_Flags = flags };
				if (EntityManager.HasComponent<Upgraded>(segEntity))
					EntityManager.SetComponentData(segEntity, upgraded);
				else
					EntityManager.AddComponentData(segEntity, upgraded);
			}

			// Trigger CompositionSelectSystem + geometry recalculation
			MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}
	}
}
