using System;
using UnityEngine;

namespace DinoWorlds.Game
{
    /// <summary>Art Dev's meshes and UI art, wired by BuildWeb into the scene. Any missing entry falls back to a primitive placeholder.</summary>
    [Serializable]
    public sealed class ArtKit
    {
        [Header("Dinos (Checkpoint 2 + M2)")]
        public GameObject Raptor, Ankylo, Dilo, TRex;
        [Header("Enemy defenses (M2)")]
        public GameObject Heart, Peck, Fan, Boulder, Hedge;
        [Header("Isle props (M2)")]
        public GameObject ShorePalm, ShoreRock, ShoreBush, ShoreDriftwood, CoralClump, CoralSeaStack, RidgePine, RidgeCliff, RidgeFern, CalderaBasalt, CalderaSteamVent, CalderaAmber;
        [Header("Home roost (M2)")]
        public GameObject HomeTile, HomeHeart, Hatchery, AmberPit, Workshop, NestEggs, NestFlowers, NestHatchling;
        [Header("UI")]
        public Texture2D CardRaptor, CardAnkylo, CardDilo, CardTRex, IconAmber, IconShards;

        /// <summary>Shared scale for every species so sizes stay relative to each other on the 1 m tile grid.</summary>
        public const float DinoScale = 0.7f;
        /// <summary>Shared scale for every enemy-isle structure and prop (Art Dev's isles are ~30 m, our grid is 32 tiles; structures sit on 1-2 tiles).</summary>
        public const float IsleKitScale = 0.34f;
        /// <summary>Home kit: one 2 m DW_Home_Tile per home grid cell (1 world unit).</summary>
        public const float HomeScale = 0.5f;
    }

    /// <summary>Audio Dev's samples (Checkpoint 2) and M2 pack; volumes follow each manifest.</summary>
    [Serializable]
    public sealed class AudioKit
    {
        public AudioClip HomeLoop, BattleLoop;
        public AudioClip CraftSplash, RaptorChirp, AnkyloCall, DiloCall, TRexCall;
        public AudioClip PeckShot, PeckHit, FanShot, HedgeCrunch, BoulderShot, BoulderImpact, RoostCrack;
        public AudioClip AmberPickup, ShardPickup, WinSting, LoseSting;
    }
}
