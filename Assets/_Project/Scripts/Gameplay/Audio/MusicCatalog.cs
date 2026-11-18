using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Mood states for the Age of Empires style dynamic music director.
    /// </summary>
    public enum MusicMood
    {
        Peace,     // Base building, resource gathering, exploration (subtle acoustic bed)
        Tension,   // Units marching, enemy spotted, staging attack (drum & brass buildup)
        Combat,    // Active clashing, melee/ranged engagements, spellcasting (full epic orchestra)
        Crisis,    // Town center on fire, heavy casualties, dire defense (dark erratic tension)
        Victory    // Decisive battle won, objective cleared (celebratory fanfare)
    }

    /// <summary>
    /// ScriptableObject holding references to all 14 game music tracks from
    /// the Fantasy Battle Music Free Pack, grouped by mood and pacing role.
    /// Loaded at runtime via Resources.Load("MusicCatalog").
    /// </summary>
    [CreateAssetMenu(fileName = "MusicCatalog", menuName = "Emberfront/Audio/Music Catalog")]
    public class MusicCatalog : ScriptableObject
    {
        [Header("Peace & Exploration (Subtle Atmosphere)")]
        [Tooltip("Cinematic military preparation with flute and quiet bridge (At the Gates)")]
        public AudioClip atTheGates;

        [Tooltip("Earthy tribal camp & early expansion theme (Primal - Bonus Theme)")]
        public AudioClip primal;

        [Tooltip("Viking march & exploration theme with choir vocals (The Northmen March to War)")]
        public AudioClip northmenMarch;

        [Header("Tension & Staging (Marching, Enemy Encounter)")]
        [Tooltip("Stripped-down driving march that bridges directly into battle (Forward!)")]
        public AudioClip forward;

        [Tooltip("Tense attack-ready percussion loop (Loop 1 Tension)")]
        public AudioClip loopTension;

        [Tooltip("Continuous rhythmic march loop (Blood and Steel Loop)")]
        public AudioClip bloodAndSteel;

        [Header("Combat & Active Battle (Epic, Driving)")]
        [Tooltip("Full scale battle anthem with brass, drums and low tonals (The Battle Begins)")]
        public AudioClip theBattleBegins;

        [Tooltip("High intensity climax / boss battle (Boss Battle)")]
        public AudioClip bossBattle;

        [Tooltip("Tribal rhythmic combat loop (Loop 2 Primal Combat)")]
        public AudioClip primalCombat;

        [Tooltip("Steady skirmish combat loop (First Blood Loop)")]
        public AudioClip firstBlood;

        [Tooltip("Fast-paced duel / clash loop (Loop 3 Arcane Duel)")]
        public AudioClip arcaneDuel;

        [Header("Crisis & Desperate Defense (Heavy Siege)")]
        [Tooltip("Dark, erratic theme for dire defense and heavy damage (Evil Alchemy)")]
        public AudioClip evilAlchemy;

        [Header("Victory & Milestone (Fanfare)")]
        [Tooltip("Upbeat tribal victory transition (Tribal Victory)")]
        public AudioClip tribalVictory;

        [Tooltip("Grand symphonic victory theme (To Victory)")]
        public AudioClip toVictory;

        private static MusicCatalog _instance;

        public static MusicCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<MusicCatalog>("MusicCatalog");
                }
                return _instance;
            }
        }

        /// <summary>
        /// Returns all clips configured for a given mood state.
        /// </summary>
        public AudioClip[] GetClipsForMood(MusicMood mood)
        {
            var list = new List<AudioClip>();
            switch (mood)
            {
                case MusicMood.Peace:
                    if (atTheGates != null) list.Add(atTheGates);
                    if (primal != null) list.Add(primal);
                    if (northmenMarch != null) list.Add(northmenMarch);
                    break;
                case MusicMood.Tension:
                    if (forward != null) list.Add(forward);
                    if (loopTension != null) list.Add(loopTension);
                    if (bloodAndSteel != null) list.Add(bloodAndSteel);
                    break;
                case MusicMood.Combat:
                    if (theBattleBegins != null) list.Add(theBattleBegins);
                    if (bossBattle != null) list.Add(bossBattle);
                    if (primalCombat != null) list.Add(primalCombat);
                    if (firstBlood != null) list.Add(firstBlood);
                    if (arcaneDuel != null) list.Add(arcaneDuel);
                    break;
                case MusicMood.Crisis:
                    if (evilAlchemy != null) list.Add(evilAlchemy);
                    break;
                case MusicMood.Victory:
                    if (tribalVictory != null) list.Add(tribalVictory);
                    if (toVictory != null) list.Add(toVictory);
                    break;
            }
            return list.ToArray();
        }

        /// <summary>
        /// Selects the acoustically most compatible track when transitioning between states or progressing,
        /// calculated from waveform energy, tempo/groove, and instrumentation families.
        /// </summary>
        public AudioClip GetAcousticTransitionClip(AudioClip currentClip, MusicMood targetMood)
        {
            if (currentClip == null) return null;
            string currentName = currentClip.name;

            // --- 1. Orchestral Military & Marching Brass Family ---
            // (At the Gates, Forward!, The Battle Begins, Boss Battle, To Victory)
            if (currentName.Contains("At the Gates"))
            {
                if (targetMood == MusicMood.Tension) return forward;
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Peace) return northmenMarch;
            }
            else if (currentName.Contains("Forward"))
            {
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Peace) return atTheGates;
                if (targetMood == MusicMood.Tension) return bloodAndSteel;
            }
            else if (currentName.Contains("The Battle Begins"))
            {
                if (targetMood == MusicMood.Combat) return bossBattle;
                if (targetMood == MusicMood.Tension) return forward;
                if (targetMood == MusicMood.Crisis) return evilAlchemy;
                if (targetMood == MusicMood.Victory) return toVictory;
                if (targetMood == MusicMood.Peace) return atTheGates;
            }
            else if (currentName.Contains("Boss Battle"))
            {
                if (targetMood == MusicMood.Crisis) return evilAlchemy;
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Tension) return bloodAndSteel;
                if (targetMood == MusicMood.Victory) return toVictory;
                if (targetMood == MusicMood.Peace) return atTheGates;
            }
            else if (currentName.Contains("To Victory"))
            {
                if (targetMood == MusicMood.Peace) return atTheGates;
            }

            // --- 2. Tribal & Syncopated Percussion Family ---
            // (Primal, Loop 1 Tension, Loop 2 Primal Combat, Tribal Victory)
            else if (currentName.Contains("Primal (Bonus Theme)"))
            {
                if (targetMood == MusicMood.Tension) return loopTension;
                if (targetMood == MusicMood.Combat) return primalCombat;
                if (targetMood == MusicMood.Peace) return northmenMarch;
            }
            else if (currentName.Contains("Loop 1 Tension"))
            {
                if (targetMood == MusicMood.Combat) return firstBlood; // Exact 38.40s beat sibling
                if (targetMood == MusicMood.Peace) return primal;
                if (targetMood == MusicMood.Tension) return bloodAndSteel;
            }
            else if (currentName.Contains("Loop 2 Primal Combat"))
            {
                if (targetMood == MusicMood.Tension) return loopTension;
                if (targetMood == MusicMood.Combat) return arcaneDuel;
                if (targetMood == MusicMood.Victory) return tribalVictory;
                if (targetMood == MusicMood.Peace) return primal;
            }
            else if (currentName.Contains("Tribal Victory"))
            {
                if (targetMood == MusicMood.Peace) return primal;
            }

            // --- 3. Marching Chants & Steady Skirmish Grooves ---
            // (The Northmen, Blood and Steel, First Blood, Arcane Duel)
            else if (currentName.Contains("The Northmen"))
            {
                if (targetMood == MusicMood.Tension) return bloodAndSteel;
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Peace) return atTheGates;
            }
            else if (currentName.Contains("Blood and Steel"))
            {
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Tension) return forward;
                if (targetMood == MusicMood.Peace) return northmenMarch;
            }
            else if (currentName.Contains("First Blood"))
            {
                if (targetMood == MusicMood.Tension) return loopTension;
                if (targetMood == MusicMood.Combat) return theBattleBegins;
                if (targetMood == MusicMood.Peace) return atTheGates;
            }
            else if (currentName.Contains("Arcane Duel"))
            {
                if (targetMood == MusicMood.Combat) return bossBattle;
                if (targetMood == MusicMood.Tension) return loopTension;
                if (targetMood == MusicMood.Peace) return primal;
            }

            // --- 4. Dark Crisis ---
            // (Evil Alchemy)
            else if (currentName.Contains("Evil Alchemy"))
            {
                if (targetMood == MusicMood.Combat) return bossBattle;
                if (targetMood == MusicMood.Tension) return forward;
                if (targetMood == MusicMood.Peace) return atTheGates;
            }

            return null;
        }
    }
}
