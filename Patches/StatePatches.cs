using HarmonyLib;
using RhythmRift;
using Shared;
using Shared.RhythmEngine;
using Shared.Title;
using Shared.TrackSelection;

namespace RiftArchipelago.Patches{

    [HarmonyPatch(typeof(MainMenuManager), "Awake")]
    public static class MenuStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.Menu;
        }
    }

    [HarmonyPatch(typeof(TrackSelectionSceneController), "Awake")]
    public static class TrackStatePatch {
        [HarmonyPostfix]
        public static void PostFix(TrackSelectionSceneController __instance) {
            if(__instance.IsRemixMode) {
                RiftAP.state = APState.RemixMenu;
            }
            RiftAP.state = APState.SongMenu;
        }
    }

    [HarmonyPatch(typeof(TrackSelectionSceneController), "AnimateRemixModeOff")]
    public static class RemixOffStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.SongMenu;
        }
    }

    [HarmonyPatch(typeof(TrackSelectionSceneController), "AnimateRemixModeOn")]
    public static class RemixOnStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.RemixMenu;
        }
    }

    [HarmonyPatch(typeof(MinigameSelectionSceneController), "Awake")]
    public static class MGMenuStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.Menu;
        }
    }

    [HarmonyPatch(typeof(BBSelectionSceneController), "Awake")]
    public static class BBMenuStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.Menu;
        }
    }

    [HarmonyPatch(typeof(CustomTracksSelectionSceneController), "Awake")]
    public static class CustomStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.CustomMenu;
        }
    }

    [HarmonyPatch(typeof(StageController<BeatmapPlayer>), "Awake")]
    public static class BBStatePatch {
        [HarmonyPrefix]
        public static void PreFix() {
            RiftAP.state = APState.InGame;
        }
    }
}