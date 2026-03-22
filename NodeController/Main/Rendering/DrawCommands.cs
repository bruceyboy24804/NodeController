using Colossal.Mathematics;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Rendering
{
	/// <summary>
	/// Unmanaged draw command for overlay curves.
	/// Maps to OverlayRenderSystem.Buffer.DrawCurve.
	/// </summary>
	public struct CurveDrawCommand
	{
		public Bezier4x3 Curve;
		public Color OutlineColor;
		public Color FillColor;
		public float OutlineWidth;
		public OverlayRenderSystem.StyleFlags Style;
		public float Width;
		public float2 Roundness;
	}

	/// <summary>
	/// Unmanaged draw command for overlay circles.
	/// Maps to OverlayRenderSystem.Buffer.DrawCircle.
	/// </summary>
	public struct CircleDrawCommand
	{
		public float3 Position;
		public Color OutlineColor;
		public Color FillColor;
		public float OutlineWidth;
		public OverlayRenderSystem.StyleFlags Style;
		public float2 DashLengths;
		public float Diameter;
	}

	/// <summary>
	/// Unmanaged draw command for overlay lines.
	/// Maps to OverlayRenderSystem.Buffer.DrawLine.
	/// </summary>
	public struct LineDrawCommand
	{
		public Line3.Segment Line;
		public Color OutlineColor;
		public Color FillColor;
		public float OutlineWidth;
		public OverlayRenderSystem.StyleFlags Style;
		public float Width;
		public float2 Roundness;
	}
}
