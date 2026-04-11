namespace NodeController.Main.Rendering {
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;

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

	public struct DashedCurveDrawCommand
	{
		public Bezier4x3 Curve;
		public Color OutlineColor;
		public Color FillColor;
		public float OutlineWidth;
		public OverlayRenderSystem.StyleFlags Style;
		public float Width;
		public float DashLength;
		public float GapLength;
	}

	public struct DashedLineDrawCommand
	{
		public Line3.Segment Line;
		public Color OutlineColor;
		public Color FillColor;
		public float OutlineWidth;
		public OverlayRenderSystem.StyleFlags Style;
		public float Width;
		public float DashLength;
		public float GapLength;
	}
}
