namespace NodeController.Main.Rendering {
	using Game.Rendering;
	using Game.Tools;
	using Game;
	using Colossal.Mathematics;
	using Unity.Burst;
	using Unity.Collections;
	using Unity.Entities;
	using Unity.Jobs;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	/// <summary>
	/// Centralized overlay rendering system (NT pattern).
	/// Tool modes enqueue draw commands via convenience methods;
	/// Burst jobs flush them to the game's OverlayRenderSystem.Buffer.
	/// </summary>
	public partial class NCOverlayRenderSystem : GameSystemBase
	{
		private OverlayRenderSystem m_OverlayRenderSystem;
		private NodeControllerTool m_Tool;
		private ToolSystem m_ToolSystem;

		// Command queues (written by tool modes on main thread,
		// read by Burst jobs)
		public NativeList<CurveDrawCommand> CurveCommands;
		public NativeList<CircleDrawCommand> CircleCommands;
		public NativeList<LineDrawCommand> LineCommands;
		public NativeList<DashedCurveDrawCommand> DashedCurveCommands;
		public NativeList<DashedLineDrawCommand> DashedLineCommands;

		private PrefixedLogger m_Log;

		protected override void OnCreate()
		{
			base.OnCreate();
			m_OverlayRenderSystem =
				World.GetOrCreateSystemManaged<OverlayRenderSystem>();
			m_Tool =
				World.GetOrCreateSystemManaged<NodeControllerTool>();
			m_ToolSystem =
				World.GetOrCreateSystemManaged<ToolSystem>();

			m_Log = new PrefixedLogger(nameof(NCOverlayRenderSystem));

			CurveCommands = new NativeList<CurveDrawCommand>(
				64, Allocator.Persistent);
			CircleCommands = new NativeList<CircleDrawCommand>(
				64, Allocator.Persistent);
			LineCommands = new NativeList<LineDrawCommand>(
				32, Allocator.Persistent);
			DashedCurveCommands = new NativeList<DashedCurveDrawCommand>(
				16, Allocator.Persistent);
			DashedLineCommands = new NativeList<DashedLineDrawCommand>(
				16, Allocator.Persistent);

			// Only run when our tool is active
			m_ToolSystem.EventToolChanged += OnToolChanged;
			Enabled = false;

			m_Log.Info("Initialized.");
		}

		private void OnToolChanged(ToolBaseSystem tool)
		{
			Enabled = tool == m_Tool;
		}

		protected override void OnDestroy()
		{
			if (m_ToolSystem != null)
				m_ToolSystem.EventToolChanged -= OnToolChanged;
			if (CurveCommands.IsCreated) CurveCommands.Dispose();
			if (CircleCommands.IsCreated) CircleCommands.Dispose();
			if (LineCommands.IsCreated) LineCommands.Dispose();
			if (DashedCurveCommands.IsCreated) DashedCurveCommands.Dispose();
			if (DashedLineCommands.IsCreated) DashedLineCommands.Dispose();
			base.OnDestroy();
		}

		protected override void OnUpdate()
		{
			// Let the active tool mode enqueue its draw commands
			m_Tool.EnqueueOverlays(this);

			// Nothing to draw
			if (CurveCommands.Length == 0
				&& CircleCommands.Length == 0
				&& LineCommands.Length == 0
				&& DashedCurveCommands.Length == 0
				&& DashedLineCommands.Length == 0)
				return;

			// Get the game's overlay buffer; combine its dependency with the
			// system's incoming Dependency so we don't race with prior writers.
			// NT pattern: never call .Complete() here — chain handles instead.
			var buffer = m_OverlayRenderSystem.GetBuffer(out var bufferDep);
			var startDep = JobHandle.CombineDependencies(Dependency, bufferDep);

			// Schedule Burst jobs to flush commands.
			// Sequential chain because the buffer is not thread-safe for
			// parallel writes. Use ScheduleByRef to avoid boxing the job struct.
			var curveJob = new FlushCurvesJob
			{
				Buffer = buffer,
				Commands = CurveCommands.AsArray()
			};
			var circleJob = new FlushCirclesJob
			{
				Buffer = buffer,
				Commands = CircleCommands.AsArray()
			};
			var lineJob = new FlushLinesJob
			{
				Buffer = buffer,
				Commands = LineCommands.AsArray()
			};
			var dashedCurveJob = new FlushDashedCurvesJob
			{
				Buffer = buffer,
				Commands = DashedCurveCommands.AsArray()
			};
			var dashedLineJob = new FlushDashedLinesJob
			{
				Buffer = buffer,
				Commands = DashedLineCommands.AsArray()
			};

			var h1 = curveJob.ScheduleByRef(startDep);
			var h2 = circleJob.ScheduleByRef(h1);
			var h3 = lineJob.ScheduleByRef(h2);
			var h4 = dashedCurveJob.ScheduleByRef(h3);
			var h5 = dashedLineJob.ScheduleByRef(h4);

			m_OverlayRenderSystem.AddBufferWriter(h5);
			Dependency = h5;

			// Clear for next frame
			CurveCommands.Clear();
			CircleCommands.Clear();
			LineCommands.Clear();
			DashedCurveCommands.Clear();
			DashedLineCommands.Clear();
		}

		// =============================================================
		// Convenience methods — match OverlayRenderSystem.Buffer API
		// =============================================================

		/// <summary>
		/// Full DrawCurve matching the native buffer signature.
		/// </summary>
		public void DrawCurve(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			Bezier4x3 curve, float width, float2 roundness)
		{
			CurveCommands.Add(new CurveDrawCommand
			{
				Curve = curve,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style,
				Width = width,
				Roundness = roundness
			});
		}

		/// <summary>
		/// Simplified DrawCurve (solid color, no fill).
		/// </summary>
		public void DrawCurve(
			Color color, Bezier4x3 curve, float width, float2 roundness)
		{
			DrawCurve(color, color, 0f, 0, curve, width, roundness);
		}

		/// <summary>
		/// Full DrawCircle matching the native buffer signature.
		/// </summary>
		public void DrawCircle(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			float2 dashLengths, float3 position, float diameter)
		{
			CircleCommands.Add(new CircleDrawCommand
			{
				Position = position,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style,
				DashLengths = dashLengths,
				Diameter = diameter
			});
		}

		/// <summary>
		/// Simplified DrawCircle (solid filled).
		/// </summary>
		public void DrawCircle(
			Color color, float3 position, float diameter)
		{
			DrawCircle(color, color, 0f, 0,
				new float2(0f, 1f), position, diameter);
		}

		/// <summary>
		/// Full DrawLine matching the native buffer signature.
		/// </summary>
		public void DrawLine(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			Line3.Segment line, float width, float2 roundness)
		{
			LineCommands.Add(new LineDrawCommand
			{
				Line = line,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style,
				Width = width,
				Roundness = roundness
			});
		}

		/// <summary>
		/// Simplified DrawLine (solid color).
		/// </summary>
		public void DrawLine(
			Color color, Line3.Segment line, float width)
		{
			DrawLine(color, color, 0f, 0, line, width, 1f);
		}

		/// <summary>
		/// Draw a dashed curve overlay (NT pattern).
		/// </summary>
		public void DrawDashedCurve(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			Bezier4x3 curve, float width,
			float dashLength, float gapLength)
		{
			DashedCurveCommands.Add(new DashedCurveDrawCommand
			{
				Curve = curve,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style,
				Width = width,
				DashLength = dashLength,
				GapLength = gapLength
			});
		}

		/// <summary>
		/// Simplified dashed curve (solid color, default dash).
		/// </summary>
		public void DrawDashedCurve(
			Color color, Bezier4x3 curve, float width,
			float dashLength = 1f, float gapLength = 0.5f)
		{
			DrawDashedCurve(color, color, 0f, 0,
				curve, width, dashLength, gapLength);
		}

		/// <summary>
		/// Draw a dashed line overlay (NT pattern).
		/// </summary>
		public void DrawDashedLine(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			Line3.Segment line, float width,
			float dashLength, float gapLength)
		{
			DashedLineCommands.Add(new DashedLineDrawCommand
			{
				Line = line,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style,
				Width = width,
				DashLength = dashLength,
				GapLength = gapLength
			});
		}

		/// <summary>
		/// Simplified dashed line (solid color, default dash).
		/// </summary>
		public void DrawDashedLine(
			Color color, Line3.Segment line, float width,
			float dashLength = 1f, float gapLength = 0.5f)
		{
			DrawDashedLine(color, color, 0f, 0,
				line, width, dashLength, gapLength);
		}

		// =============================================================
		// Higher-level convenience (matching RenderExtension)
		// =============================================================

		private static readonly float DefaultWidth = 0.2f;

		/// <summary>
		/// RenderBezier — matches RenderExtension.RenderBezier.
		/// </summary>
		public void RenderBezier(
			Bezier4x3 bezier, Extensions.OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var width = data.Width ?? DefaultWidth;

			var cutValue = width / 2f;
			var startCut = data.CutStart == true ? cutValue : 0f;
			var endCut = data.CutEnd == true ? cutValue : 0f;
			var roundness = new float2(
				startCut > 0f ? 1f : 0f,
				endCut > 0f ? 1f : 0f);

			DrawCurve(color, bezier, width, roundness);
		}

		/// <summary>
		/// RenderCircle — matches RenderExtension.RenderCircle.
		/// </summary>
		public void RenderCircle(
			float3 position, Extensions.OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var diameter = data.Width ?? DefaultWidth;
			DrawCircle(color, position, diameter);
		}

		/// <summary>
		/// RenderCircle with inner/outer — matches RenderExtension.
		/// </summary>
		public void RenderCircle(
			float3 position, Extensions.OverlayData data,
			float from, float to)
		{
			var diameter = math.max(from, to);
			to = math.max(math.min(from, to), 0f);

			data.Width = diameter;
			do
			{
				RenderCircle(position, data);
				data.Width = math.max(data.Width.Value - 0.4f, to);
			}
			while (data.Width > to);
		}

		// =============================================================
		// Burst jobs
		// =============================================================

		[BurstCompile]
		private struct FlushCurvesJob : IJob
		{
			public OverlayRenderSystem.Buffer Buffer;
			[ReadOnly] public NativeArray<CurveDrawCommand> Commands;

			public void Execute()
			{
				for (int i = 0; i < Commands.Length; i++)
				{
					var cmd = Commands[i];
					Buffer.DrawCurve(
						cmd.OutlineColor, cmd.FillColor,
						cmd.OutlineWidth, cmd.Style,
						cmd.Curve, cmd.Width, cmd.Roundness);
				}
			}
		}

		[BurstCompile]
		private struct FlushCirclesJob : IJob
		{
			public OverlayRenderSystem.Buffer Buffer;
			[ReadOnly] public NativeArray<CircleDrawCommand> Commands;

			public void Execute()
			{
				for (int i = 0; i < Commands.Length; i++)
				{
					var cmd = Commands[i];
					Buffer.DrawCircle(
						cmd.OutlineColor, cmd.FillColor,
						cmd.OutlineWidth, cmd.Style,
						cmd.DashLengths, cmd.Position,
						cmd.Diameter);
				}
			}
		}

		[BurstCompile]
		private struct FlushLinesJob : IJob
		{
			public OverlayRenderSystem.Buffer Buffer;
			[ReadOnly] public NativeArray<LineDrawCommand> Commands;

			public void Execute()
			{
				for (int i = 0; i < Commands.Length; i++)
				{
					var cmd = Commands[i];
					Buffer.DrawLine(
						cmd.OutlineColor, cmd.FillColor,
						cmd.OutlineWidth, cmd.Style,
						cmd.Line, cmd.Width, cmd.Roundness);
				}
			}
		}

		[BurstCompile]
		private struct FlushDashedCurvesJob : IJob
		{
			public OverlayRenderSystem.Buffer Buffer;
			[ReadOnly] public NativeArray<DashedCurveDrawCommand> Commands;

			public void Execute()
			{
				for (int i = 0; i < Commands.Length; i++)
				{
					var cmd = Commands[i];
					Buffer.DrawDashedCurve(
						cmd.OutlineColor, cmd.FillColor,
						cmd.OutlineWidth, cmd.Style,
						cmd.Curve, cmd.Width,
						cmd.DashLength, cmd.GapLength);
				}
			}
		}

		[BurstCompile]
		private struct FlushDashedLinesJob : IJob
		{
			public OverlayRenderSystem.Buffer Buffer;
			[ReadOnly] public NativeArray<DashedLineDrawCommand> Commands;

			public void Execute()
			{
				for (int i = 0; i < Commands.Length; i++)
				{
					var cmd = Commands[i];
					Buffer.DrawDashedLine(
						cmd.OutlineColor, cmd.FillColor,
						cmd.OutlineWidth, cmd.Style,
						cmd.Line, cmd.Width,
						cmd.DashLength, cmd.GapLength);
				}
			}
		}
	}
}
