using UnityEngine.UIElements;

namespace Quarantine
{
    /// <summary>Step 21 Music page (pause menu ▸ Music): track list, exclude / play now / queue. Stub from the contract: the jukebox lane fills it in.</summary>
    public static class MusicPage
    {
        /// <param name="changed">applies and saves the settings (exclusions live in <see cref="GameSettings.musicExcluded"/>)</param>
        public static VisualElement Build(MusicPlayer player, GameSettings s, System.Action changed, System.Action back)
        {
            var panel = Menus.Panel("music-page", "Music", 560);
            panel.Add(Menus.Button("Back", back));
            return panel;
        }
    }
}
