namespace NodeController.Extensions {
	using System.Collections.Generic;
	using Game.Rendering;
	using TMPro;
	using Unity.Mathematics;
	using UnityEngine.Rendering;
	using UnityEngine;

	public class OverlayTextRenderer
	{
		private struct TextMeshEntry
		{
			public Mesh Mesh;
			public Material Material;
		}

		private readonly OverlayRenderSystem _overlayRenderSystem;
		private readonly RenderingSystem _renderingSystem;
		private readonly Dictionary<string, TextMeshEntry> _cache = new();
		private readonly int _faceColorID;

		private readonly List<(Mesh mesh, Material material, Matrix4x4 matrix)>
			_pendingDraws = new();

		public OverlayTextRenderer(
			OverlayRenderSystem overlayRenderSystem,
			RenderingSystem renderingSystem)
		{
			this._overlayRenderSystem = overlayRenderSystem;
			this._renderingSystem = renderingSystem;
			_faceColorID = Shader.PropertyToID("_FaceColor");

			RenderPipelineManager.beginContextRendering += Render;
		}

		public void Dispose()
		{
			RenderPipelineManager.beginContextRendering -= Render;
			ClearCache();
		}

		public void ClearCache()
		{
			foreach (var entry in _cache.Values)
			{
				if (entry.Mesh != null) Object.Destroy(entry.Mesh);
				if (entry.Material != null) Object.Destroy(entry.Material);
			}
			_cache.Clear();
		}

		public void DrawText(
			string text,
			float3 position,
			float size,
			Color color)
		{
			if (string.IsNullOrEmpty(text)) return;

			var key = $"{text}_{ColorUtility.ToHtmlStringRGBA(color)}";

			if (!_cache.TryGetValue(key, out var entry))
			{
				entry = CreateTextMesh(text, color);
				if (entry.Mesh == null) return;
				_cache[key] = entry;
			}

			var pos = new Vector3(position.x, position.y + 1f, position.z);
			var scale = new Vector3(size, size, size);

			_pendingDraws.Add((entry.Mesh, entry.Material,
				Matrix4x4.TRS(pos, Quaternion.identity, scale)));
		}

		private void Render(
			ScriptableRenderContext context,
			List<Camera> cameras)
		{
			if (_pendingDraws.Count == 0) return;
			if (_renderingSystem.hideOverlay)
			{
				_pendingDraws.Clear();
				return;
			}

			foreach (var cam in cameras)
			{
				if (cam.cameraType != CameraType.Game &&
					cam.cameraType != CameraType.SceneView)
					continue;

				var rotation = Quaternion.LookRotation(
					cam.transform.forward, cam.transform.up);

				foreach (var (mesh, material, matrix) in _pendingDraws)
				{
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

			_pendingDraws.Clear();
		}

		private TextMeshEntry CreateTextMesh(string text, Color color)
		{
			var textMesh = _overlayRenderSystem.GetTextMesh();
			if (textMesh == null) return default;

			var savedColor = textMesh.color;
			var savedFontSize = textMesh.fontSize;
			var savedAlignment = textMesh.alignment;
			var savedCharSpacing = textMesh.characterSpacing;
			var savedFontStyle = textMesh.fontStyle;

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

			var whiteColors = new Color32[tmpMeshInfo.vertices.Length];
			for (var i = 0; i < whiteColors.Length; i++)
				whiteColors[i] = new Color32(255, 255, 255, 255);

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

			var material = new Material(tmpMeshInfo.material)
			{
				name = $"NCTextMat_{text}"
			};
			material.SetFloat("_FaceDilate", 0f);
			material.SetFloat("_OutlineWidth", 0f);

			_overlayRenderSystem.CopyFontAtlasParameters(
				tmpMeshInfo.material, material);
			material.SetColor(_faceColorID, color);

			textMesh.color = savedColor;
			textMesh.fontSize = savedFontSize;
			textMesh.alignment = savedAlignment;
			textMesh.characterSpacing = savedCharSpacing;
			textMesh.fontStyle = savedFontStyle;

			return new TextMeshEntry { Mesh = mesh, Material = material };
		}
	}
}
