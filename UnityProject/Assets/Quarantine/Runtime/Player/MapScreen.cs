using UnityEngine;

namespace Quarantine
{
    /// <summary>Step 16 city map screen (Tab / M, or the pause menu). Stub from the step 16 contract: the map lane fills it in.</summary>
    public sealed class MapScreen : MonoBehaviour
    {
        public PlayerRig rig;
        public bool IsOpen { get; private set; }
        public void Open() { IsOpen = true; }
        public void Close() { IsOpen = false; }
    }
}
