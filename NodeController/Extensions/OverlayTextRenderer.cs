namespace NodeController.Extensions {
	using System.Collections.Generic;
	using Game.Rendering;
	using TMPro;
	using Unity.Mathematics;
	using UnityEngine.Rendering;
	using UnityEngine;

	/// <summary>
	/// Renders world-space text overlays using TextMeshPro glyph meshes.
	/// Based on RoadSpeedAdjuster's SpeedLimitRenderSystem approach:
	/// generates TMP mesh data, caches Mesh+Material per unique string,
	/// and renders via Graphics.DrawMesh with camera-facing billboards.
	/// </summary>
	public class OverlayTextRenderer
	{
		private struct TextMeshEntry
		{
			public Mesh Mesh;
			public Material Material;
		}

		private readonly OverlayRenderSystem overlayRenderSystem;
		private readonly RenderingSystem renderingSystem;
		private readonly Dictionary<string, TextMeshEntry> cache = new();
		private readonly int faceColorID;

		// Current frame's pending draws
		private readonly List<(Mesh mesh, Material material, Matrix4x4 matrix)>
			pendingDraws = new();

		public OverlayTextRenderer(
			OverlayRenderSystem overlayRenderSystem,
			RenderingSystem renderingSystem)
		{
			this.overlayRenderSystem = overlayRenderSystem;
			this.renderingSystem = renderingSystem;
			faceColorID = Shader.PropertyToID("_FaceColor");

			RenderPipelineManager.beginContextRendering += Render;
		}

		public void Dispose()
		{
			RenderPipelineManager.beginContextRendering -= Render;
			ClearCache();
		}

		public void ClearCache()
		{
			foreach (var entry in cache.Values)
			{
				if (entry.Mesh != null) Object.Destroy(entry.Mesh);
				if (entry.Material != null) Object.Destroy(entry.Material);
			}
			cache.Clear();
		}

		/// <summary>
		/// Queues text to be drawn this frame at the given world position.
		/// Call from RenderOverlay; actual drawing happens in the render callback.
		/// </summary>
		public void DrawText(
			string text,
			float3 position,
			float size,
			Color color)
		{
			if (string.IsNullOrEmpty(text)) return;

			var key = $"{text}_{ColorUtility.ToHtmlStringRGBA(color)}";

			if (!cache.TryGetValue(key, out var entry))
			{
				entry = CreateTextMesh(text, color);
				if (entry.Mesh == null) return;
				cache[key] = entry;
			}

			// Store the draw request; actual rendering happens in Render()
			// Position is offset upward slightly so text floats above the road
			var pos = new Vector3(position.x, position.y + 1f, position.z);
			var scale = new Vector3(size, size, size);

			pendingDraws.Add((entry.Mesh, entry.Material,
				Matrix4x4.TRS(pos, Quaternion.identity, scale)));
		}

		private void Render(
			ScriptableRenderContext context,
			List<Camera> cameras)
		{
			if (pendingDraws.Count == 0) return;
			if (renderingSystem.hideOverlay)
			{
				pendingDraws.Clear();
				return;
			}

			foreach (var cam in cameras)
			{
				if (cam.cameraType != CameraType.Game &&
					cam.cameraType != CameraType.SceneView)
					continue;

				// Camera-facing rotation (billboard)
				var rotation = Quaternion.LookRotation(
					cam.transform.forward, cam.transform.up);

				foreach (var (mesh, material, matrix) in pendingDraws)
				{
					// Extract position and scale, replace rotation with billboard
					var pos = matrix.GetColumn(3);
					var scaleX = matrix.GetColumn(0).magnitude;
					var billboardMatrix = Matrix4x4.TRS(
						pos, rotation,
						new Vector3(scaleX, scaleX, scaleX));

					Graphics.DrawMesh(
						mesh, billboardMatrix, material,
						0, cam, 0, null,
						castShadows: false,
						receiveShadows: false);
				}
			}

			pendingDraws.Clear();
		}

		private TextMeshEntry CreateTextMesh(string text, Color color)
		{
			var textMesh = overlayRenderSystem.GetTextMesh();
			if (textMesh == null) return default;

			// Save original state so we don't permanently mutate the shared TMP component
			var savedColor = textMesh.color;
			var savedFontSize = textMesh.fontSize;
			var savedAlignment = textMesh.alignment;
			var savedCharSpacing = textMesh.characterSpacing;
			var savedFontStyle = textMesh.fontStyle;

			// Configure text appearance
			textMesh.rectTransform.sizeDelta = new Vector2(500f, 100f);
			textMesh.fontSize = 35f;
			textMesh.alignment = TextAlignmentOptions.Center;
			textMesh.color = Color.white;
			textMesh.characterSpacing = 8f;
			textMesh.fontStyle = FontStyles.Normal;

			var textInfo = textMesh.GetTextInfo(text);

			if (textInfo.meshInfo.Length == 0)
			{
				textMesh.color = savedColor;
				textMesh.fontSize = savedFontSize;
				textMesh.alignment = savedAlignment;
				textMesh.characterSpacing = savedCharSpacing;
				textMesh.fontStyle = savedFontStyle;
				return default;
			}

			var tmpMeshInfo = textInfo.meshInfo[0];
			if (tmpMeshInfo.vertexCount == 0)
			{
				textMesh.color = savedColor;
				textMesh.fontSize = savedFontSize;
				textMesh.alignment = savedAlignment;
				textMesh.characterSpacing = savedCharSpacing;
				textMesh.fontStyle = savedFontStyle;
				return default;
			}

			// Use white vertex colors so the SDF shader's _FaceColor
			// is the sole color source (avoids _FaceColor * vertex_color double-tinting).
			// Must match vertices.Length (TMP pre-allocates arrays larger than vertexCount).
			var whiteColors = new Color32[tmpMeshInfo.vertices.Length];
			for (var i = 0; i < whiteColors.Length; i++)
				whiteColors[i] = new Color32(255, 255, 255, 255);

			// Create Unity Mesh from TMP data
			var mesh = new Mesh
			{
				name = $"NCText_{text}",
				vertices = tmpMeshInfo.vertices,
				triangles = tmpMeshInfo.triangles,
				uv = tmpMeshInfo.uvs0,
				uv2 = tmpMeshInfo.uvs2,
				colors32 = whiteColors
			};
			mesh.RecalculateBounds();

			// Create material with proper SDF font rendering
			var material = new Material(tmpMeshInfo.material)
			{
				name = $"NCTextMat_{text}"
			};
			material.SetFloat("_FaceDilate", 0f);
			material.SetFloat("_OutlineWidth", 0f);

			// Copy font atlas parameters for correct SDF rendering,
			// then set _FaceColor last so it is never overwritten by the copy
			overlayRenderSystem.CopyFontAtlasParameters(
				tmpMeshInfo.material, material);
			material.SetColor(faceColorID, color);

			// Restore the shared TMP component to its original state so we
			// don't permanently tint game text that uses the same font material
			textMesh.color = savedColor;
			textMesh.fontSize = savedFontSize;
			textMesh.alignment = savedAlignment;
			textMesh.characterSpacing = savedCharSpacing;
			textMesh.fontStyle = savedFontStyle;

			return new TextMeshEntry { Mesh = mesh, Material = material };
		}
	}
}
