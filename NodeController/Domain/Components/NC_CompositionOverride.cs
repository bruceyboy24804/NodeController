using Unity.Entities;

namespace NodeController.Domain.Components
{
    /// <summary>
    /// Tracks per-edge cloned composition entities created by NCStretchSystem so they can
    /// be restored and destroyed when twist is removed.
    /// </summary>
    public struct NC_CompositionOverride : IComponentData
    {
        /// <summary>Original Composition.m_StartNode before any override.</summary>
        public Entity m_OriginalStart;
        /// <summary>Original Composition.m_EndNode before any override.</summary>
        public Entity m_OriginalEnd;
        /// <summary>Cloned composition entity used for start node (Entity.Null = not overridden).</summary>
        public Entity m_CustomStart;
        /// <summary>Cloned composition entity used for end node (Entity.Null = not overridden).</summary>
        public Entity m_CustomEnd;
    }
}
