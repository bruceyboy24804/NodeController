namespace NodeController.Main.Tools {
	using Game.Common;
	using Game.Net;
	using Game.Prefabs;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;

	public partial class NodeControllerTool
	{

		internal void WriteCurveAll(SegmentEndData segEnd, Bezier4x3 fullBezier)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			curve.m_Bezier = fullBezier;
			EntityManager.SetComponentData(segEntity, curve);
		}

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

		internal void WriteCurveAndMark(SegmentEndData segEnd)
		{
			WriteCurve(segEnd);
			MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}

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
			return segEnd.IsStartNode;
		}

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

		public void ApplyCrosswalkToECS(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			bool useLeft = GetCrosswalkSideIsLeft(segEnd);

			var flags = EntityManager.HasComponent<Upgraded>(segEntity)
				? EntityManager.GetComponentData<Upgraded>(segEntity)
					.m_Flags
				: default(CompositionFlags);

			const CompositionFlags.Side crosswalkBits =
				CompositionFlags.Side.AddCrosswalk
				| CompositionFlags.Side.RemoveCrosswalk;

			if (useLeft)
				flags.m_Left &= ~crosswalkBits;
			else
				flags.m_Right &= ~crosswalkBits;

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

			if (flags == default(CompositionFlags))
			{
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

			MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}

		/// <summary>
		/// Writes the stretch and twist factors for this segment end into the edge's
		/// <see cref="NC_Stretch"/> and <see cref="NC_Twist"/> components so that
		/// <c>NCStretchSystem</c> can post-process <c>EdgeGeometry</c> after <c>GeometrySystem</c> runs.
		/// </summary>
		internal void WriteStretch(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.Exists(segEntity)) return;

			// ── NC_Stretch ──────────────────────────────────────────────────────
			var stretchComp = EntityManager.HasComponent<NC_Stretch>(segEntity)
				? EntityManager.GetComponentData<NC_Stretch>(segEntity)
				: new NC_Stretch { m_StartStretch = 1f, m_EndStretch = 1f };

			if (segEnd.IsStartNode)
				stretchComp.m_StartStretch = segEnd.Stretch;
			else
				stretchComp.m_EndStretch = segEnd.Stretch;

			if (EntityManager.HasComponent<NC_Stretch>(segEntity))
				EntityManager.SetComponentData(segEntity, stretchComp);
			else
				EntityManager.AddComponentData(segEntity, stretchComp);

			// ── NC_Twist ─────────────────────────────────────────────────────────
			var twistComp = EntityManager.HasComponent<NC_Twist>(segEntity)
				? EntityManager.GetComponentData<NC_Twist>(segEntity)
				: new NC_Twist();

			if (segEnd.IsStartNode)
				twistComp.m_StartTwist = segEnd.Twist;
			else
				twistComp.m_EndTwist = segEnd.Twist;

			if (EntityManager.HasComponent<NC_Twist>(segEntity))
				EntityManager.SetComponentData(segEntity, twistComp);
			else
				EntityManager.AddComponentData(segEntity, twistComp);
		}

		/// <summary>
		/// Removes <see cref="NC_Stretch"/> and <see cref="NC_Twist"/> from all edges connected to
		/// <paramref name="nodeEntity"/> so that geometry resets to vanilla.
		/// Call before or after restoring the original ECS snapshot.
		/// </summary>
		internal void RemoveStretchComponents(Entity nodeEntity)
		{
			if (nodeEntity == Entity.Null) return;
			var edgeIter = CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var edgeEntity = iterVal.m_Edge;
				if (!EntityManager.Exists(edgeEntity)) continue;

				// Restore original compositions and destroy any clones before removing stretch data
				if (EntityManager.HasComponent<NC_CompositionOverride>(edgeEntity))
				{
					var over = EntityManager.GetComponentData<NC_CompositionOverride>(edgeEntity);
					if (EntityManager.HasComponent<Game.Net.Composition>(edgeEntity))
					{
						var comp = EntityManager.GetComponentData<Game.Net.Composition>(edgeEntity);
						if (over.m_OriginalStart != Unity.Entities.Entity.Null)
							comp.m_StartNode = over.m_OriginalStart;
						if (over.m_OriginalEnd != Unity.Entities.Entity.Null)
							comp.m_EndNode = over.m_OriginalEnd;
						EntityManager.SetComponentData(edgeEntity, comp);
					}
					if (over.m_CustomStart != Unity.Entities.Entity.Null && EntityManager.Exists(over.m_CustomStart))
						EntityManager.DestroyEntity(over.m_CustomStart);
					if (over.m_CustomEnd != Unity.Entities.Entity.Null && EntityManager.Exists(over.m_CustomEnd))
						EntityManager.DestroyEntity(over.m_CustomEnd);
					EntityManager.RemoveComponent<NC_CompositionOverride>(edgeEntity);
				}

				if (EntityManager.HasComponent<NC_Stretch>(edgeEntity))
					EntityManager.RemoveComponent<NC_Stretch>(edgeEntity);
				if (EntityManager.HasComponent<NC_Twist>(edgeEntity))
					EntityManager.RemoveComponent<NC_Twist>(edgeEntity);
			}
		}
	}
}
