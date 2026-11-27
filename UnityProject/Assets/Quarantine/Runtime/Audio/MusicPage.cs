using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Quarantine
{
    /// <summary>Step 21 Music page (pause menu ▸ Music): now playing, the queue, and every library track with Exclude / Play now / Queue.</summary>
    public static class MusicPage
    {
        /// <param name="changed">applies and saves the settings (exclusions live in <see cref="GameSettings.musicExcluded"/>)</param>
        public static VisualElement Build(MusicPlayer player, GameSettings s, Action changed, Action back)
        {
            var panel = Menus.Panel("music-page", "Music", 560);
            var now = new Label(); now.style.color = Color.white; now.style.whiteSpace = WhiteSpace.Normal;
            var list = new VisualElement();
            panel.Add(now);
            panel.Add(FolderList(s, changed));
            panel.Add(list);
            panel.Add(Menus.Button("Back", back));
            if (player == null) { now.text = "no music player on this rig"; return panel; }

            int drawn = -1;
            void Redraw()
            {
                drawn = player.Version;
                list.Clear();
                var lib = player.Library;
                Header(list, "Queue" + (lib.Queue.Count == 0 ? " (empty)" : ""));
                for (int i = 0; i < lib.Queue.Count; i++)
                {
                    int at = i;
                    list.Add(Row($"{i + 1}. {Name(lib.Queue[i])}", Small("Remove", () => player.Dequeue(at))));
                }
                if (lib.Queue.Count > 0) list.Add(Menus.Button("Clear queue", player.ClearQueue));
                Header(list, $"Library ({lib.Tracks.Count} tracks)");
                foreach (var t in lib.Tracks)
                {
                    bool ex = s.musicExcluded.Contains(t.Key);
                    var row = Row(Name(t) + (ex ? "   [excluded]" : ""),
                        Small(ex ? "Include" : "Exclude", () =>
                        {
                            if (ex) s.musicExcluded.Remove(t.Key); else s.musicExcluded.Add(t.Key);
                            changed();
                            if (!ex && player.Library.Current == t) player.Next(s, true); // excluded = never plays, so leave it now
                            Redraw();
                        }),
                        Small("Play now", () => player.PlayNow(t)),
                        Small("Queue", () => player.Enqueue(t)));
                    if (ex) row.style.opacity = 0.5f;
                    list.Add(row);
                }
            }
            // The page is built once and cached by PlayerUI: refresh it while it is shown.
            panel.schedule.Execute(() =>
            {
                if (panel.resolvedStyle.display == DisplayStyle.None) return;
                now.text = $"Now playing: {(player.NowPlaying.Length > 0 ? player.NowPlaying : "-")}\n{player.Status}\n" +
                           $"{(s.musicShuffle ? "Shuffle" : "In order")} · {(s.musicRepeatOne ? "Repeat one" : "Repeat all")} · C/X next/previous";
                if (drawn != player.Version) Redraw();
            }).Every(250);
            return panel;
        }

        /// <summary>Custom music folders: each one on/off or removed, plus Add folder (Windows picker, one folder per pick, or a typed path).
        /// On the Settings page and the Music page; redraws itself when the other page changed the list.</summary>
        public static VisualElement FolderList(GameSettings s, Action changed)
        {
            var box = new VisualElement();
            string drawn = null;
            string Sig() => string.Join("|", s.musicFolders.Select(f => f.enabled + f.path));
            void Add(string p)
            {
                p = p?.Trim().Trim('"');
                if (string.IsNullOrEmpty(p) || s.musicFolders.Any(f => string.Equals(f.path, p, StringComparison.OrdinalIgnoreCase))) return;
                s.musicFolders.Add(new MusicFolder { path = p });
                s.musicCustom = true; // adding music means you want to hear it
                changed();
            }
            void Redraw()
            {
                drawn = Sig();
                box.Clear();
                Header(box, "Custom music folders (subfolders included)" + (s.musicFolders.Count == 0 ? ": none yet" : ""));
                foreach (var f in s.musicFolders.ToList())
                {
                    var on = new Toggle { value = f.enabled }; on.style.marginRight = 6;
                    on.RegisterValueChangedCallback(e => { f.enabled = e.newValue; changed(); });
                    var row = Row(f.path + (System.IO.Directory.Exists(f.path) ? "" : "   [not found]"), Small("Remove", () => { s.musicFolders.Remove(f); changed(); }));
                    row.Insert(0, on);
                    if (!f.enabled) row.style.opacity = 0.5f;
                    box.Add(row);
                }
                var typed = new TextField(); typed.style.flexGrow = 1;
                var addRow = new VisualElement(); addRow.style.flexDirection = FlexDirection.Row; addRow.style.alignItems = Align.Center;
                addRow.Add(Small("Add folder…", () => Add(QuarantineBoot.PickFolder("Pick a music folder (an album, or a folder of albums)"))));
                addRow.Add(typed);
                addRow.Add(Small("Add typed path", () => Add(typed.value)));
                box.Add(addRow);
            }
            Redraw();
            box.schedule.Execute(() => { if (drawn != Sig()) Redraw(); }).Every(200);
            return box;
        }

        static string Name(MusicLibrary.Track t) =>
            $"{t.Source,-4}  {t.Title}  {(t.Seconds > 0 ? TimeSpan.FromSeconds(t.Seconds).ToString(@"m\:ss") : "?:??")}";

        static void Header(VisualElement to, string text)
        {
            var l = new Label(text); l.style.marginTop = 10; l.style.color = new Color(1f, 0.85f, 0.3f); to.Add(l);
        }

        static VisualElement Row(string text, params Button[] buttons)
        {
            var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center;
            var l = new Label(text); l.style.flexGrow = 1; l.style.color = Color.white; l.style.overflow = Overflow.Hidden;
            row.Add(l);
            foreach (var b in buttons) row.Add(b);
            return row;
        }

        static Button Small(string text, Action click)
        {
            var b = Menus.Button(text, click);
            b.style.height = 24; b.style.marginTop = 2; b.style.fontSize = 12;
            return b;
        }
    }
}
