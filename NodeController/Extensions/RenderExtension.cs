namespace NodeController.Extensions {
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;

	/// <summary>
	/// Overlay rendering data passed to extension methods.
	/// </summary>
	public struct OverlayData
	{
		public Color? Color;
		public float? Width;
		public bool? CutStart;
		public bool? CutEnd;
		public bool? AlphaBlend;
		public bool? RenderLimit;
		public OverlayRenderSystem.StyleFlags StyleFlags;

		public bool Cut
		{
			set
			{
				CutStart = value;
				CutEnd = value;
			}
		}
	}

	public static class RenderExtension
	{
		private static float DefaultWidth => 0.2f;
		private static Color DefaultColor => Colors.White;

		// --- Bezier ---

		/// <summary>
		/// Renders a Bezier4x3 curve overlay with the given data.
		/// </summary>
		public static void RenderBezier(
			this ref OverlayRenderSystem.Buffer buffer,
			Bezier4x3 bezier,
			OverlayData data)
		{
			var color = data.Color ?? DefaultColor;
			var width = data.Width ?? DefaultWidth;

			var cutValue = width / 2f;
			var startCut = data.CutStart == true ? cutValue : 0f;
			var endCut = data.CutEnd == true ? cutValue : 0f;

			// Build a roundness vector to emulate start/end cut behaviour.
			// x = start roundness, y = end roundness (0 = flat, 1 = round).
			var roundness = new float2(
				startCut > 0f ? 1f : 0f,
				endCut > 0f ? 1f : 0f);

			buffer.DrawCurve(color, bezier, width, roundness);
		}

		// --- Circle ---

		/// <summary>
		/// Renders a circle overlay at the given position.
		/// </summary>
		public static void RenderCircle(
			this ref OverlayRenderSystem.Buffer buffer,
			float3 position,
			OverlayData data)
		{
			var color = data.Color ?? DefaultColor;
			var diameter = data.Width ?? DefaultWidth;

			buffer.DrawCircle(color, position, diameter);
		}

		/// <summary>
		/// Renders concentric circle overlays from radius <paramref name="from"/>
		/// down to radius <paramref name="to"/> with 0.4 step.
		/// </summary>
		public static void RenderCircle(
			this ref OverlayRenderSystem.Buffer buffer,
			float3 position,
			OverlayData data,
			float from,
			float to)
		{
			var diameter = math.max(from, to);
			to = math.max(math.min(from, to), 0f);

			data.Width = diameter;
			do
			{
				buffer.RenderCircle(position, data);
				data.Width = math.max(data.Width.Value - 0.4f, to);
			}
			while (data.Width > to);
		}

		// --- Diamond ---

		/// <summary>
		/// Renders a diamond (rotated square) outline at the given position.
		/// Matches CS1 Node Controller's node highlight style.
		/// </summary>
		public static void RenderDiamond(
			this ref OverlayRenderSystem.Buffer buffer,
			float3 position,
			OverlayData data,
			float size = 3f)
		{
			var color = data.Color ?? DefaultColor;
			var width = data.Width ?? DefaultWidth;
			var half = size * 0.5f;

			var top = position + new float3(0f, 0f, half);
			var right = position + new float3(half, 0f, 0f);
			var bottom = position + new float3(0f, 0f, -half);
			var left = position + new float3(-half, 0f, 0f);

			buffer.DrawLine(color, new Line3.Segment(top, right), width);
			buffer.DrawLine(color, new Line3.Segment(right, bottom), width);
			buffer.DrawLine(color, new Line3.Segment(bottom, left), width);
			buffer.DrawLine(color, new Line3.Segment(left, top), width);
		}

		// --- Quad ---

		/// <summary>
		/// Renders a quad overlay by drawing its four edges as lines.
		/// </summary>
		public static void RenderQuad(
			this ref OverlayRenderSystem.Buffer buffer,
			Quad3 quad,
			OverlayData data)
		{
			var color = data.Color ?? DefaultColor;
			var width = data.Width ?? DefaultWidth;

			buffer.DrawLine(color, new Line3.Segment(quad.a, quad.b), width);
			buffer.DrawLine(color, new Line3.Segment(quad.b, quad.c), width);
			buffer.DrawLine(color, new Line3.Segment(quad.c, quad.d), width);
			buffer.DrawLine(color, new Line3.Segment(quad.d, quad.a), width);
		}

		// --- Angle ---

		/// <summary>
		/// Renders an arc overlay between two directions at the given position.
		/// </summary>
		public static void RenderAngle(
			this ref OverlayRenderSystem.Buffer buffer,
			float3 position,
			OverlayData data,
			float3 startDir,
			float3 endDir,
			float innerRadius,
			float outerRadius)
		{
			var startNormal = startDir.Turn90(true);
			var endNormal = endDir.Turn90(false);
			var invert = math.dot(startNormal, endDir) < 0f;
			if (invert)
			{
				startNormal = -startNormal;
				endNormal = -endNormal;
			}

			var shift = (outerRadius + innerRadius) / 2f;
			var bezier = new Bezier4x3
			{
				a = position + startDir * shift,
				d = position + endDir * shift
			};

			var dot = math.clamp(
				startDir.x * endDir.x + startDir.z * endDir.z, -1f, 1f);
			var angle = math.acos(dot);
			var d = math.tan(angle * 0.5f) * shift * 0.5522848f;

			bezier.b = bezier.a + startNormal * d;
			bezier.c = bezier.d + endNormal * d;

			data.Width = outerRadius - innerRadius;
			data.Cut = true;
			buffer.RenderBezier(bezier, data);
		}

		// --- Area (triangle fan) ---

		/// <summary>
		/// Renders a triangulated area overlay. Each group of 3 indices
		/// forms a triangle rendered as a quad.
		/// </summary>
		public static void RenderArea(
			this ref OverlayRenderSystem.Buffer buffer,
			float3[] points,
			int[] triangles,
			OverlayData data)
		{
			var color = data.Color ?? DefaultColor;

			for (int i = 2; i < triangles.Length; i += 3)
			{
				var a = points[triangles[i]];
				var b = points[triangles[i - 1]];
				var d = points[triangles[i - 2]];
				var c = (d + b) * 0.5f;

				// Render each triangle as two line segments covering the area.
				var width = data.Width ?? DefaultWidth;
				buffer.DrawLine(color, new Line3.Segment(a, b), width);
				buffer.DrawLine(color, new Line3.Segment(c, d), width);
			}
		}

		// --- Trajectory ---

		/// <summary>
		/// Renders any ITrajectory as a bezier overlay.
		/// </summary>
		public static void RenderTrajectory(
			this ref OverlayRenderSystem.Buffer buffer,
			ITrajectory trajectory,
			OverlayData data)
		{
			buffer.RenderBezier(trajectory.ToBezier(), data);
		}
	}
}
