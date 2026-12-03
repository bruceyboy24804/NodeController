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
	
	public partial class NcOverlayRenderSystem : GameSystemBase
	{
		private OverlayRenderSystem _mOverlayRenderSystem;
		private NodeControllerTool _mTool;
		private ToolSystem _mToolSystem;

		
		public NativeList<CurveDrawCommand> CurveCommands;
		public NativeList<CircleDrawCommand> CircleCommands;
		public NativeList<LineDrawCommand> LineCommands;
		public NativeList<CircleDrawCommand> LateCircleCommands;
		public NativeList<DashedCurveDrawCommand> DashedCurveCommands;
		public NativeList<DashedLineDrawCommand> DashedLineCommands;

		private PrefixedLogger _mLog;

		protected override void OnCreate()
		{
			base.OnCreate();
			_mOverlayRenderSystem =
				World.GetOrCreateSystemManaged<OverlayRenderSystem>();
			_mTool =
				World.GetOrCreateSystemManaged<NodeControllerTool>();
			_mToolSystem =
				World.GetOrCreateSystemManaged<ToolSystem>();

			_mLog = new PrefixedLogger(nameof(NcOverlayRenderSystem));

			CurveCommands = new NativeList<CurveDrawCommand>(
				64, Allocator.Persistent);
			CircleCommands = new NativeList<CircleDrawCommand>(
				64, Allocator.Persistent);
			LineCommands = new NativeList<LineDrawCommand>(
				32, Allocator.Persistent);
			LateCircleCommands = new NativeList<CircleDrawCommand>(
				16, Allocator.Persistent);
			DashedCurveCommands = new NativeList<DashedCurveDrawCommand>(
				16, Allocator.Persistent);
			DashedLineCommands = new NativeList<DashedLineDrawCommand>(
				16, Allocator.Persistent);

			_mToolSystem.EventToolChanged += OnToolChanged;
			Enabled = false;

			_mLog.Info("Initialized.");
		}

		private void OnToolChanged(ToolBaseSystem tool)
		{
			Enabled = tool == _mTool;
		}

		protected override void OnDestroy()
		{
			CompleteDependency();
			if (_mToolSystem != null)
				_mToolSystem.EventToolChanged -= OnToolChanged;
			if (CurveCommands.IsCreated) CurveCommands.Dispose();
			if (CircleCommands.IsCreated) CircleCommands.Dispose();
			if (LineCommands.IsCreated) LineCommands.Dispose();
			if (LateCircleCommands.IsCreated) LateCircleCommands.Dispose();
			if (DashedCurveCommands.IsCreated) DashedCurveCommands.Dispose();
			if (DashedLineCommands.IsCreated) DashedLineCommands.Dispose();
			base.OnDestroy();
		}

		protected override void OnUpdate()
		{
			CurveCommands.Clear();
			CircleCommands.Clear();
			LineCommands.Clear();
			LateCircleCommands.Clear();
			DashedCurveCommands.Clear();
			DashedLineCommands.Clear();

			_mTool.EnqueueOverlays(this);

			if (CurveCommands.Length == 0
				&& CircleCommands.Length == 0
				&& LineCommands.Length == 0
				&& LateCircleCommands.Length == 0
				&& DashedCurveCommands.Length == 0
				&& DashedLineCommands.Length == 0)
				return;

			
			var buffer = _mOverlayRenderSystem.GetBuffer(out var bufferDep);
			var startDep = JobHandle.CombineDependencies(Dependency, bufferDep);

			var curveArray        = CurveCommands.ToArray(Allocator.TempJob);
			var circleArray       = CircleCommands.ToArray(Allocator.TempJob);
			var lineArray         = LineCommands.ToArray(Allocator.TempJob);
			var lateCircleArray   = LateCircleCommands.ToArray(Allocator.TempJob);
			var dashedCurveArray  = DashedCurveCommands.ToArray(Allocator.TempJob);
			var dashedLineArray   = DashedLineCommands.ToArray(Allocator.TempJob);

			var curveJob = new FlushCurvesJob
			{
				Buffer = buffer,
				Commands = curveArray
			};
			var circleJob = new FlushCirclesJob
			{
				Buffer = buffer,
				Commands = circleArray
			};
			var lineJob = new FlushLinesJob
			{
				Buffer = buffer,
				Commands = lineArray
			};
			var lateCircleJob = new FlushCirclesJob
			{
				Buffer = buffer,
				Commands = lateCircleArray
			};
			var dashedCurveJob = new FlushDashedCurvesJob
			{
				Buffer = buffer,
				Commands = dashedCurveArray
			};
			var dashedLineJob = new FlushDashedLinesJob
			{
				Buffer = buffer,
				Commands = dashedLineArray
			};

			var h1 = curveJob.ScheduleByRef(startDep);
			var h2 = circleJob.ScheduleByRef(h1);
			var h3 = lineJob.ScheduleByRef(h2);
			var h4 = lateCircleJob.ScheduleByRef(h3);
			var h5 = dashedCurveJob.ScheduleByRef(h4);
			var h6 = dashedLineJob.ScheduleByRef(h5);

			curveArray.Dispose(h6);
			circleArray.Dispose(h6);
			lineArray.Dispose(h6);
			lateCircleArray.Dispose(h6);
			dashedCurveArray.Dispose(h6);
			dashedLineArray.Dispose(h6);

			_mOverlayRenderSystem.AddBufferWriter(h6);
			Dependency = h6;
		}

		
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
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				Width = width,
				Roundness = roundness
			});
		}

		
		public void DrawCurve(
			Color color, Bezier4x3 curve, float width, float2 roundness)
		{
			DrawCurve(color, color, 0f, 0, curve, width, roundness);
		}

		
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
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				DashLengths = dashLengths,
				Diameter = diameter
			});
		}

		
		public void DrawCircle(
			Color color, float3 position, float diameter)
		{
			DrawCircle(color, color, 0f, 0,
				new float2(0f, 1f), position, diameter);
		}

		
		public void DrawLateCircle(
			Color outlineColor, Color fillColor,
			float outlineWidth, OverlayRenderSystem.StyleFlags style,
			float2 dashLengths, float3 position, float diameter)
		{
			LateCircleCommands.Add(new CircleDrawCommand
			{
				Position = position,
				OutlineColor = outlineColor,
				FillColor = fillColor,
				OutlineWidth = outlineWidth,
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				DashLengths = dashLengths,
				Diameter = diameter
			});
		}

		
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
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				Width = width,
				Roundness = roundness
			});
		}

		
		public void DrawLine(
			Color color, Line3.Segment line, float width)
		{
			DrawLine(color, color, 0f, 0, line, width, 1f);
		}

		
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
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				Width = width,
				DashLength = dashLength,
				GapLength = gapLength
			});
		}

		
		public void DrawDashedCurve(
			Color color, Bezier4x3 curve, float width,
			float dashLength = 1f, float gapLength = 0.5f)
		{
			DrawDashedCurve(color, color, 0f, 0,
				curve, width, dashLength, gapLength);
		}

		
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
				Style = style | OverlayRenderSystem.StyleFlags.Projected,
				Width = width,
				DashLength = dashLength,
				GapLength = gapLength
			});
		}

		
		public void DrawDashedLine(
			Color color, Line3.Segment line, float width,
			float dashLength = 1f, float gapLength = 0.5f)
		{
			DrawDashedLine(color, color, 0f, 0,
				line, width, dashLength, gapLength);
		}

		
		private static readonly float DefaultWidth = 0.2f;

		
		public void RenderBezier(
			Bezier4x3 bezier, Extensions.OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var width = data.Width ?? DefaultWidth;

			var roundness = new float2(
				data.CutStart == true ? 1f : 0f,
				data.CutEnd == true ? 1f : 0f);

			DrawCurve(color, bezier, width, roundness);
		}

		
		public void RenderCircle(
			float3 position, Extensions.OverlayData data)
		{
			var color = data.Color ?? (Color)Colors.White;
			var diameter = data.Width ?? DefaultWidth;
			DrawCircle(color, position, diameter);
		}

		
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
