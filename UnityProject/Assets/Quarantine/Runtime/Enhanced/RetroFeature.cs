using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Quarantine
{
    /// <summary>The Display filter (CRT / VGA) as one full-screen pass after post-processing, so it also covers the cockpit
    /// overlay. <see cref="Filter"/> is set by <see cref="PostFx"/>; None enqueues nothing (frame untouched).</summary>
    public sealed class RetroFeature : FullScreenPassRendererFeature
    {
        public const string PaletteProperty = "_QuarantinePalette", PaletteCountProperty = "_QuarantinePaletteCount";
        public static DisplayFilter Filter;

        public Shader crtShader, vgaShader;
        Material crt, vga;

        public override void Create()
        {
            base.Create();
            injectionPoint = InjectionPoint.AfterRenderingPostProcessing;
            fetchColorBuffer = true;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (Filter == DisplayFilter.None || renderingData.cameraData.cameraType != CameraType.Game) return;
            if (Filter == DisplayFilter.CRT) passMaterial = crt != null ? crt : crt = Make(crtShader);
            else passMaterial = vga != null ? vga : vga = Make(vgaShader);
            if (passMaterial != null) base.AddRenderPasses(renderer, ref renderingData);
        }

        static Material Make(Shader s) => s != null ? new Material(s) { hideFlags = HideFlags.DontSave } : null;

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            CoreUtils.Destroy(crt); CoreUtils.Destroy(vga);
        }
    }
}
