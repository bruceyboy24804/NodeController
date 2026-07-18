namespace NodeController.Main.Tools.ToolModes
{
    using Game.Input;
    using Game.Net;
    using Unity.Entities;
    using Unity.Mathematics;
    using UnityEngine;
    using NodeController.Domain.Common;
    using NodeController.Domain.Components;
    using NodeController.Extensions;
    using NodeController.Main.Rendering;
    using Mode = NodeController.Domain.Common.Mode;

    public class DragCornerToolMode : NodeControllerToolMode
    {
        public override ToolModeType Type => ToolModeType.DragCorner;

        public SegmentEndData SegmentEnd { get; private set; }
        public SideType Corner { get; private set; }

        /// <summary>World-space corner position at the moment the drag began.</summary>
        private float3 _cachedDragOrigin;

        /// <summary>The NcCornerOffset field value at drag start (so we add incrementally).</summary>
        private float3 _cachedBaseOffset;

        private float _cachedDeltaHeight;
        private int _wasModifierState;
        private bool _isStartNode;

        private float3 CornerPos => Corner == SideType.Left ? SegmentEnd.LeftCornerPos : SegmentEnd.RightCornerPos;

        protected override void Reset(NodeControllerToolMode prevMode)
        {
            if (prevMode is EditNodeToolMode editMode)
            {
                SegmentEnd = editMode.HoverCornerCenter;
                Corner = editMode.HoverCorner;
            }
            else if (prevMode is DragCornerToolMode dragMode)
            {
                SegmentEnd = dragMode.SegmentEnd;
                Corner = dragMode.Corner;
            }
            else
            {
                SegmentEnd = null;
            }

            if (SegmentEnd == null) return;

            if (SegmentEnd.Mode != Mode.FreeForm)
            {
                SegmentEnd = null;
                return;
            }

            SegmentEnd.UpdateOverlayPositions(EntityManager);

            _isStartNode = SegmentEnd.IsStartNode;
            _cachedDragOrigin = CornerPos;
            _cachedDeltaHeight = 0f;
            _wasModifierState = 0;

            var segEntity = SegmentEnd.SegmentEntity;
            var existing = EntityManager.HasComponent<NcCornerOffset>(segEntity)
                ? EntityManager.GetComponentData<NcCornerOffset>(segEntity)
                : new NcCornerOffset();
            _cachedBaseOffset = GetCornerField(existing);

            Tool.PlayDragStartSound();
        }

        public override void OnToolUpdate()
        {
            if (SegmentEnd == null) return;

            var state = GetModifierState();
            if (state != _wasModifierState) Reset(this);
            _wasModifierState = state;
        }

        public override void OnMouseDrag(float3 mouseWorldPos)
        {
            if (SegmentEnd == null) return;

            float3 worldDelta;
            if (OnlyShiftHeld)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    var mouseRay = cam.ScreenPointToRay(InputManager.instance.mousePosition);
                    var plane = new Plane(cam.transform.forward, (Vector3)_cachedDragOrigin);
                    if (plane.Raycast(mouseRay, out var rayT))
                        _cachedDeltaHeight = mouseRay.GetPoint(rayT).y - _cachedDragOrigin.y;
                }

                worldDelta = new float3(0f, _cachedDeltaHeight, 0f);
            }
            else
            {
                var rayPos = GetRayPosition(_cachedDragOrigin.y);
                worldDelta = rayPos - _cachedDragOrigin;
                worldDelta.y = 0f;
            }

            if (OnlyCtrlHeld || OnlyAltHeld)
            {
                var dirVec = _isStartNode ? SegmentEnd.LeftSide.OriginalDir : SegmentEnd.RightSide.OriginalDir;
                var tangent =
                    math.normalizesafe(new float3(((float3)(Vector3)dirVec).x, 0f, ((float3)(Vector3)dirVec).z));
                var perp = new float3(-tangent.z, 0f, tangent.x);

                worldDelta = OnlyCtrlHeld ? perp * math.dot(worldDelta, perp) : tangent * math.dot(worldDelta, tangent);
            }

            ApplyOffset(_cachedBaseOffset + worldDelta);
        }

        public override void OnPrimaryMouseClicked() => ReturnToEdit();
        public override void OnMouseUp() => ReturnToEdit();

        private void ReturnToEdit() => Tool.SetMode(ToolModeType.Edit);

        private void ApplyOffset(float3 newOffset)
        {
            var segEntity = SegmentEnd.SegmentEntity;

            NcCornerOffset comp;
            if (EntityManager.HasComponent<NcCornerOffset>(segEntity))
                comp = EntityManager.GetComponentData<NcCornerOffset>(segEntity);
            else
                comp = new NcCornerOffset();

            SetCornerField(ref comp, newOffset);

            if (EntityManager.HasComponent<NcCornerOffset>(segEntity))
                EntityManager.SetComponentData(segEntity, comp);
            else
                EntityManager.AddComponentData(segEntity, comp);

            Tool.MarkEdgeAndNodeUpdated(SegmentEnd.NodeEntity);
        }

        private float3 GetCornerField(in NcCornerOffset comp)
        {
            if (_isStartNode)
                return Corner == SideType.Left ? comp.StartLeft : comp.StartRight;
            else
                return Corner == SideType.Left ? comp.EndRight : comp.EndLeft;
        }

        private void SetCornerField(ref NcCornerOffset comp, float3 value)
        {
            if (_isStartNode)
            {
                if (Corner == SideType.Left)
                    comp.StartLeft = value;
                else
                    comp.StartRight = value;
            }
            else
            {
                if (Corner == SideType.Left)
                    comp.EndRight = value;
                else
                    comp.EndLeft = value;
            }
        }

        public override void RenderOverlay(NcOverlayRenderSystem renderer)
        {
            if (SegmentEnd == null) return;

            SegmentEnd.UpdateOverlayPositions(EntityManager);

            var selectedNode = Tool.SelectedNode;
            if (selectedNode == Entity.Null) return;

            var segEnds = Manager.GetSegmentEnds(selectedNode);
            if (segEnds == null) return;

            for (int i = 0; i < segEnds.Count; i++)
            {
                var edgeColor = Colors.GetOverlayColor(i);
                segEnds[i].RenderContour(renderer, new OverlayData { Color = (Color)edgeColor }, fullCrossbar: true);
            }

            var segColor = (Color)Colors.GetOverlayColor(SegmentEnd.Index);
            SegmentEnd.RenderContour(renderer, new OverlayData { Color = segColor, Width = 0.3f });

            renderer.DrawCircle((Color)Colors.Yellow, (Color)Colors.Yellow, 0f, 0, new float2(0f, 1f), CornerPos,
                SegmentEndData.CornerCenterRadius * 2f);
        }

        public override bool GetExtraInfo(out string text, out Color color, out float size, out float3 position,
            out float3 direction)
        {
            if (SegmentEnd == null)
            {
                text = null;
                color = default;
                size = 0f;
                position = default;
                direction = default;
                return false;
            }

            size = 2f;
            position = SegmentEnd.Position + SegmentEnd.Direction * SegmentEndData.CircleRadius;
            direction = SegmentEnd.Direction;

            var segEntity = SegmentEnd.SegmentEntity;
            var comp = EntityManager.HasComponent<NcCornerOffset>(segEntity)
                ? EntityManager.GetComponentData<NcCornerOffset>(segEntity)
                : new NcCornerOffset();
            var offset = GetCornerField(comp);

            if (OnlyShiftHeld)
            {
                var ySign = offset.y < 0f ? "-" : offset.y > 0f ? "+" : "";
                text = $"{ySign}{math.abs(offset.y):0.0}";
                color = (Color)Colors.Yellow;
                return true;
            }
            else
            {
                var dirVec = _isStartNode ? SegmentEnd.LeftSide.OriginalDir : SegmentEnd.RightSide.OriginalDir;
                var tangent =
                    math.normalizesafe(new float3(((float3)(Vector3)dirVec).x, 0f, ((float3)(Vector3)dirVec).z));
                var perp = new float3(-tangent.z, 0f, tangent.x);
                var across = math.dot(new float3(offset.x, 0f, offset.z), perp);
                var along = math.dot(new float3(offset.x, 0f, offset.z), tangent);
                var xSign = across < 0f ? "-" : across > 0f ? "+" : "";
                var zSign = along < 0f ? "-" : along > 0f ? "+" : "";
                text = $"X: {xSign}{math.abs(across):0.0}\nY: {zSign}{math.abs(along):0.0}";
                color = (Color)Colors.Yellow;
                return true;
            }
        }
    }
}