using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>The preview's ground: an unlit grid of 1 m squares at height 0, bolder every <see cref="TileMetres"/> metres.</summary>
    internal sealed class AnimationPreviewFloor : IDisposable
    {
        private const float HalfSize = 100f;
        private const int TileMetres = 4;
        private const int PixelsPerMetre = 128;

        private static readonly Color32 Ground = new(50, 53, 59, 255);
        private static readonly Color32 Line = new(84, 88, 97, 255);
        private static readonly Color32 BoldLine = new(125, 131, 143, 255);

        private readonly GameObject _object;
        private readonly Mesh _mesh;
        private readonly Texture2D _texture;
        private readonly Material _material;

        public bool Visible
        {
            get => _object && _object.activeSelf;
            set
            {
                if (_object && _object.activeSelf != value) _object.SetActive(value);
            }
        }

        public AnimationPreviewFloor(Transform parent)
        {
            _texture = CreateTexture();
            _material = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
            {
                hideFlags = HideFlags.HideAndDontSave,
                mainTexture = _texture,
            };
            _mesh = CreateMesh();

            _object = new GameObject("Floor", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.HideAndDontSave };
            _object.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _object.GetComponent<MeshRenderer>().sharedMaterial = _material;
            _object.transform.SetParent(parent, false);
        }

        public void Dispose()
        {
            if (_object) Object.DestroyImmediate(_object);
            Object.DestroyImmediate(_mesh);
            Object.DestroyImmediate(_material);
            Object.DestroyImmediate(_texture);
        }

        // Faces up only, so an orbit from below still sees the character.
        private static Mesh CreateMesh()
        {
            const float uv = HalfSize / TileMetres;
            var mesh = new Mesh
            {
                name = "Animation Preview Floor",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[]
                {
                    new Vector3(-HalfSize, 0f, -HalfSize), new Vector3(-HalfSize, 0f, HalfSize),
                    new Vector3(HalfSize, 0f, HalfSize), new Vector3(HalfSize, 0f, -HalfSize),
                },
                uv = new[] { new Vector2(-uv, -uv), new Vector2(-uv, uv), new Vector2(uv, uv), new Vector2(uv, -uv) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Mipmapped with full anisotropy: the lines fade into the ground toward the horizon instead of shimmering.
        private static Texture2D CreateTexture()
        {
            const int size = TileMetres * PixelsPerMetre;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int tileEdge = Mathf.Min(FromLine(x, size), FromLine(y, size));
                    int metreEdge = Mathf.Min(FromLine(x, PixelsPerMetre), FromLine(y, PixelsPerMetre));
                    pixels[y * size + x] = tileEdge < 2 ? BoldLine : metreEdge < 1 ? Line : Ground;
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Animation Preview Floor",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 16,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        // Pixels from the nearest line, lines running along the edges of every `period` pixels.
        private static int FromLine(int pixel, int period)
        {
            int offset = pixel % period;
            return Mathf.Min(offset, period - 1 - offset);
        }
    }
}
