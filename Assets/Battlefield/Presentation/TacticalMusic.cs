using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace AlphaStrike.Battlefield
{
    internal sealed class CombatPlaylist
    {
        private readonly int[] order;
        private readonly System.Random random;
        private int cursor, previous = -1;

        internal CombatPlaylist(int count, System.Random random)
        {
            order = Enumerable.Range(0, count).ToArray();
            this.random = random;
            cursor = order.Length;
        }

        internal int Next()
        {
            if (order.Length == 0) return -1;
            if (cursor == order.Length)
            {
                for (int i = order.Length - 1; i > 0; i--)
                {
                    int other = random.Next(i + 1);
                    (order[i], order[other]) = (order[other], order[i]);
                }
                if (order.Length > 1 && order[0] == previous)
                    (order[0], order[1]) = (order[1], order[0]);
                cursor = 0;
            }
            return previous = order[cursor++];
        }
    }

    internal sealed class TacticalMusic
    {
        private readonly AudioSource[] players;
        private readonly AudioClip[] combat;
        private readonly AudioClip[] menu;
        private readonly CombatPlaylist playlist;
        private int active;
        private bool paused, desiredMenu, currentMenu;
        private float blendDuration, elapsed;

        internal TacticalMusic(GameAudioCatalog catalog, AudioSource first, AudioSource second)
        {
            players = new[] { first, second };
            combat = CatalogClips(catalog, GameAudioCatalog.Kind.CombatTrack).Select(entry => entry.clip).ToArray();
            menu = CatalogClips(catalog, GameAudioCatalog.Kind.MenuLoop)
                .OrderBy(entry => entry.id != "music.menu.i_knew_a_guy").Select(entry => entry.clip).ToArray();
            playlist = new CombatPlaylist(combat.Length, new System.Random());
        }

        private static IEnumerable<GameAudioCatalog.Entry> CatalogClips(GameAudioCatalog catalog, GameAudioCatalog.Kind kind) =>
            catalog.Entries.Where(entry => entry.kind == kind && entry.clip != null);

        internal void Tick(TacticalSettings settings, bool menuRequested, bool suspend, float delta, bool useMixer)
        {
            if (paused != suspend)
            {
                paused = suspend;
                foreach (var player in players)
                    if (paused) player.Pause(); else player.UnPause();
            }
            if (paused) return;

            float target = .72f * (useMixer ? 1 : settings.musicMuted ? 0 : settings.music);
            desiredMenu = menuRequested || combat.Length == 0;
            var source = players[active];
            var currentMenuTrack = menu.Length == 0 ? null : menu[Math.Clamp(settings.menuTrack, 0, menu.Length - 1)];
            bool changed = currentMenu != desiredMenu || desiredMenu && source.clip != currentMenuTrack;
            if (changed || source.clip == null)
            {
                var next = desiredMenu ? currentMenuTrack : NextCombat();
                if (next != null) Change(next, desiredMenu, settings.crossfade, target);
            }
            else if (!currentMenu && (blendDuration <= 0 && SecondsRemaining(source) <= settings.crossfade ||
                !source.isPlaying))
            {
                var next = NextCombat();
                if (next != null) Change(next, false, settings.crossfade, target);
            }

            if (blendDuration <= 0)
            {
                players[active].volume = target;
                return;
            }
            elapsed += delta;
            float progress = Mathf.Clamp01(elapsed / blendDuration);
            players[active].volume = target * progress;
            players[1 - active].volume = target * (1 - progress);
            if (progress >= 1)
            {
                blendDuration = 0;
                players[1 - active].Stop();
                players[1 - active].clip = null;
            }
        }

        private AudioClip NextCombat()
        {
            int index = playlist.Next();
            return index < 0 ? null : combat[index];
        }

        private static float SecondsRemaining(AudioSource source) => source.clip == null ? 0 :
            (source.clip.samples - source.timeSamples) / (float)source.clip.frequency;

        private void Change(AudioClip clip, bool loop, float fade, float target)
        {
            var old = players[active];
            active = 1 - active;
            var next = players[active];
            next.Stop();
            next.clip = clip;
            next.spatialBlend = 0;
            next.loop = loop;
            currentMenu = loop;
            blendDuration = old.isPlaying ? (old.loop ? fade : Mathf.Min(fade, SecondsRemaining(old))) : 0;
            elapsed = 0;
            next.volume = blendDuration > 0 ? 0 : target;
            next.Play();
            if (blendDuration <= 0)
            {
                old.Stop();
                old.clip = null;
            }
        }

        internal static float Decibels(float linear) => linear <= .0001f ? -80 : 20 * Mathf.Log10(linear);
    }
}
