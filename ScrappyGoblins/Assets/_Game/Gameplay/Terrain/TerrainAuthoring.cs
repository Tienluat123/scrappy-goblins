using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// Authored starting shape of one terrain: one texture pixel per cell, lower-left corner at this transform.
    /// Opaque pixels are Destructible; pixels of the bedrock colour are Indestructible. The texture must have
    /// Read/Write enabled because the authority (including the dedicated server) reads it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TerrainAuthoring : MonoBehaviour
    {
        [SerializeField] private string _terrainId = "terrain";
        [SerializeField] private Texture2D _shape;
        [SerializeField, Min(1)] private float _pixelsPerUnit = 16;
        [Tooltip("Exact RGB of indestructible pixels; alpha is ignored.")]
        [SerializeField] private Color32 _bedrockColor = new Color32(48, 44, 56, 255);
        [SerializeField, Range(1, 255)] private byte _alphaThreshold = 128;

        public string TerrainId => _terrainId;
        public Texture2D Shape => _shape;
        public float PixelsPerUnit => _pixelsPerUnit;

        public TerrainMask CreateMask()
        {
            if (_shape == null) throw new InvalidOperationException($"{name} has no terrain shape texture.");
            if (!_shape.isReadable) throw new InvalidOperationException($"Terrain shape {_shape.name} needs Read/Write enabled.");
            Color32[] pixels = _shape.GetPixels32();
            var cells = new TerrainCell[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 pixel = pixels[i];
                if (pixel.a < _alphaThreshold) continue;
                bool bedrock = pixel.r == _bedrockColor.r && pixel.g == _bedrockColor.g && pixel.b == _bedrockColor.b;
                cells[i] = bedrock ? TerrainCell.Indestructible : TerrainCell.Destructible;
            }
            Vector3 origin = transform.position;
            return new TerrainMask(_shape.width, _shape.height, 1 / _pixelsPerUnit, new Vector2Data(origin.x, origin.y), cells);
        }
    }
}
