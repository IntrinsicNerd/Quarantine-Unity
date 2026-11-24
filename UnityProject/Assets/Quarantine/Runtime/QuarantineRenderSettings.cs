using UnityEngine;

namespace Quarantine
{
    /// <summary>Scene-wide look of the District shader. Fog is OFF by default (we want unlimited draw distance;
    /// the original hid its 7×7-cell draw distance with depth shading).</summary>
    [ExecuteAlways]
    public sealed class QuarantineRenderSettings : MonoBehaviour
    {
        public const string FogKeyword = "QUARANTINE_FOG";

        public bool fog;
        [Min(0)] public float fogStart = 100f;
        [Min(0)] public float fogEnd = 400f;
        public Color fogColor = new Color32(24, 14, 34, 255);

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void OnDisable() => Shader.DisableKeyword(FogKeyword);

        public void Apply()
        {
            if (fog && isActiveAndEnabled) Shader.EnableKeyword(FogKeyword); else Shader.DisableKeyword(FogKeyword);
            Shader.SetGlobalColor("_QuarantineFogColor", fogColor);
            Shader.SetGlobalVector("_QuarantineFogParams", new Vector4(fogStart, Mathf.Max(fogStart + 0.01f, fogEnd), 0, 0));
        }
    }
}
