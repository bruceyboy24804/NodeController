using Unity.Entities;

namespace NodeController.Domain.Components
{
    /// <summary>
    /// Tracks per-edge cloned composition entities created by NCStretchSystem so they can
    /// be restored and destroyed when twist is removed.
    /// </summary>
    public struct NcCompositionOverride : IComponentData
    {
        /// <summary>Original Composition.m_StartNode before any override.</summary>
        public Entity MOriginalStart;
        /// <summary>Original Composition.m_EndNode before any override.</summary>
        public Entity MOriginalEnd;
        /// <summary>Cloned composition entity used for start node (Entity.Null = not overridden).</summary>
        public Entity MCustomStart;
        /// <summary>Cloned composition entity used for end node (Entity.Null = not overridden).</summary>
        public Entity MCustomEnd;
    }
}
