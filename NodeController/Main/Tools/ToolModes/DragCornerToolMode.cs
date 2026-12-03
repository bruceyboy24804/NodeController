namespace NodeController.Main.Tools.ToolModes
{
    using Colossal.Mathematics;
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

        /// <summary>The corner's slide value at drag start.</summary>
        private float _cachedBaseSlide;

        /// <summary>The corner's edge curve at drag start, with its a point at the node.</summary>
        private Bezier4x3 _cachedEdgeCurve;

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
            _cachedBaseSlide = GetSlideField(existing);
            _cachedEdgeCurve = Corner == SideType.Left ? SegmentEnd.LeftFullCurve : SegmentEnd.RightFullCurve;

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

            var tangent = GetEdgeTangent();

            // Outside FreeForm the corner only slides along the road, like the CS1 Node Controller.
            if (SegmentEnd.Mode != Mode.FreeForm)
            {
                ApplySlide(_cachedBaseSlide + GetDistanceAlongEdge(GetRayPosition(_cachedDragOrigin.y)));
                return;
            }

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

            var localDelta = NcCornerOffset.ToLocal(worldDelta, tangent);
            if (OnlyCtrlHeld) localDelta.z = 0f;
            else if (OnlyAltHeld) localDelta.x = 0f;

            ApplyOffset(_cachedBaseOffset + localDelta);
        }

        /// <summary>Signed distance from the drag start to the mouse, measured along the corner's edge curve.</summary>
        private float GetDistanceAlongEdge(float3 mousePos)
        {
            var edge = _cachedEdgeCurve.xz;
            MathUtils.Distance(edge, mousePos.xz, out var t);
            if (t > 0f) return MathUtils.Length(edge, new Bounds1(0f, t));

            // Behind the corner: the curve ends here, so continue along its end tangent.
            return math.dot(mousePos.xz - edge.a, math.normalizesafe(edge.b - edge.a));
        }

        private void ApplySlide(float slide)
        {
            var segEntity = SegmentEnd.SegmentEntity;
            var hasOffset = EntityManager.HasComponent<NcCornerOffset>(segEntity);
            var comp = hasOffset ? EntityManager.GetComponentData<NcCornerOffset>(segEntity) : new NcCornerOffset();

            SetSlideField(ref comp, slide);

            if (hasOffset)
                EntityManager.SetComponentData(segEntity, comp);
            else
                EntityManager.AddComponentData(segEntity, comp);

            Tool.MarkEdgeAndNodeUpdated(SegmentEnd.NodeEntity);
        }

        private float GetSlideField(in NcCornerOffset comp)
        {
            if (_isStartNode)
                return Corner == SideType.Left ? comp.StartLeftSlide : comp.StartRightSlide;
            return Corner == SideType.Left ? comp.EndRightSlide : comp.EndLeftSlide;
        }

        private void SetSlideField(ref NcCornerOffset comp, float value)
        {
            if (_isStartNode)
            {
                if (Corner == SideType.Left) comp.StartLeftSlide = value;
                else comp.StartRightSlide = value;
            }
            else
            {
                if (Corner == SideType.Left) comp.EndRightSlide = value;
                else comp.EndLeftSlide = value;
            }
        }

        /// <summary>Edge curve tangent at this end, matching the basis NcGeometrySystem uses.</summary>
        private float3 GetEdgeTangent()
        {
            var bezier = EntityManager.GetComponentData<Curve>(SegmentEnd.SegmentEntity).m_Bezier;
            return _isStartNode ? bezier.b - bezier.a : bezier.d - bezier.c;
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

            // Same as the CS1 Node Controller: the corner's guide outside FreeForm, then this segment end only.
            if (SegmentEnd.Mode != Mode.FreeForm)
            {
                var side = Corner == SideType.Left ? SegmentEnd.LeftSide : SegmentEnd.RightSide;
                side?.RenderGuides(renderer,
                    new OverlayData { Color = (Color)Colors.White },
                    new OverlayData { Color = (Color)Colors.Red },
                    new OverlayData());
            }

            var segColor = (Color)Colors.GetOverlayColor(SegmentEnd.Index);
            SegmentEnd.RenderContour(renderer, new OverlayData { Color = segColor, Width = 0.3f }, fullCrossbar: true);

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

            if (SegmentEnd.Mode != Mode.FreeForm)
            {
                text = $"{GetSlideField(comp):0.0}";
                color = (Color)Colors.Yellow;
                return true;
            }

            if (OnlyShiftHeld)
            {
                var ySign = offset.y < 0f ? "-" : offset.y > 0f ? "+" : "";
                text = $"{ySign}{math.abs(offset.y):0.0}";
                color = (Color)Colors.Yellow;
                return true;
            }
            else
            {
                var across = offset.x;
                var along = offset.z;
                var xSign = across < 0f ? "-" : across > 0f ? "+" : "";
                var zSign = along < 0f ? "-" : along > 0f ? "+" : "";
                text = $"X: {xSign}{math.abs(across):0.0}\nY: {zSign}{math.abs(along):0.0}";
                color = (Color)Colors.Yellow;
                return true;
            }
        }
    }
}