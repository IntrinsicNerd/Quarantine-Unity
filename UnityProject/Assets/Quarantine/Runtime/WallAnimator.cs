using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 20 animated wall textures (ANIM%d.DAT) on the DOS phase clock (SKIPIT 0x3609C, via Seabrook cab-view.js tickMaterials):
    /// every (rate/12 + 1) ticks of the 35 Hz clock the shared phase steps by one (mod 256), and each sequence whose mask has no bit in
    /// common with the new phase moves to its next frame. The current layer of each slot goes to the shader global _QuarantineAnimLayers.
    /// Edit mode uploads frame 0 so imported scenes render right; only play mode ticks. On the district root, filled by DistrictBuilder.
    /// </summary>
    [ExecuteAlways]
    public sealed class WallAnimator : MonoBehaviour
    {
        public const int MaxSlots = 32;
        /// <summary>DOS clock: 35 Hz ticks, phase every trunc(35/12) + 1 = 3 ticks (11.7 steps per second).</summary>
        public const float PhasePeriod = 3f / 35f;

        public int[] masks = new int[0];
        /// <summary>Per slot, where its frames start in <see cref="frameLayers"/> (and frameStart[n] = total).</summary>
        public int[] frameStart = new int[1];
        public int[] frameLayers = new int[0];
        public bool animate = true;

        int[] index = new int[0];
        int phase;
        float clock;
        static readonly float[] upload = new float[MaxSlots];

        void OnEnable() { index = new int[masks.Length]; Upload(); }

        void Update()
        {
            if (!Application.isPlaying || !animate) return;
            clock += Time.deltaTime;
            int steps = 0;
            while (clock >= PhasePeriod && steps < 8) { clock -= PhasePeriod; steps++; }
            if (clock > PhasePeriod) clock = 0; // after a long hitch, don't race to catch up
            if (steps > 0) Advance(steps);
        }

        /// <summary>Steps the shared phase n times (DOS: one step per period). Public for batch renders.</summary>
        public void Advance(int steps)
        {
            if (index.Length != masks.Length) index = new int[masks.Length];
            bool changed = false;
            for (int k = 0; k < steps; k++)
            {
                phase = (phase + 1) & 255;
                for (int i = 0; i < masks.Length; i++)
                    if ((phase & masks[i]) == 0) { index[i] = (index[i] + 1) % Mathf.Max(1, frameStart[i + 1] - frameStart[i]); changed = true; }
            }
            if (changed) Upload();
        }

        /// <summary>Animation on/off (GameSettings.animatedWalls); off shows every sequence's first frame.</summary>
        public void SetAnimate(bool on)
        {
            animate = on;
            if (!on && index.Length == masks.Length) { System.Array.Clear(index, 0, index.Length); Upload(); }
        }

        void Upload()
        {
            if (index.Length != masks.Length) index = new int[masks.Length];
            for (int i = 0; i < MaxSlots; i++)
                upload[i] = i < masks.Length && frameStart[i + 1] > frameStart[i] ? frameLayers[frameStart[i] + index[i]] : 0;
            Shader.SetGlobalFloatArray("_QuarantineAnimLayers", upload);
        }
    }
}
