using System;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Shows one SPR frame on this object's renderer. The texture is rebuilt from game data on enable and
    /// never serialized (it goes in through a MaterialPropertyBlock), so scenes using it contain no game imagery.</summary>
    [ExecuteAlways, RequireComponent(typeof(Renderer))]
    public sealed class SpriteQuad : MonoBehaviour
    {
        public string sprFile = "WALL1.SPR";
        public int frame;
        [Tooltip("Index into Textures.Districts; the palette comes from that district's floor IMG.")]
        public int district;

        [NonSerialized] Texture2D texture;

        public static Texture2D Build(GameData data, string sprFile, int frame, int district)
        {
            var spr = data.GetSprite(sprFile);
            if (frame < 0 || frame >= spr.Frames.Count) throw new ArgumentOutOfRangeException(nameof(frame), $"{sprFile} has {spr.Frames.Count} frames");
            var tex = PaletteTextures.FromFrame(spr.Frames[frame], data.GetPalette(Textures.Districts[district]));
            tex.name = $"{sprFile}#{frame}";
            tex.hideFlags = HideFlags.DontSave;
            return tex;
        }

        void OnEnable()
        {
            try { texture = Build(QuarantinePaths.Open(), sprFile, frame, district); }
            catch (Exception e) { Debug.LogError($"SpriteQuad: {e.Message}", this); return; }
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", texture);
            GetComponent<Renderer>().SetPropertyBlock(block);
        }

        void OnDisable()
        {
            GetComponent<Renderer>().SetPropertyBlock(null);
            if (texture != null) DestroyImmediate(texture);
            texture = null;
        }
    }
}
