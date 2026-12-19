using HarmonyLib;
using Shared.TrackSelection;
using TMPro;
using Shared.TrackData;
using System.Linq;
using RiftOfTheNecroManager;
using System.Text.RegularExpressions;

namespace RiftArchipelago.Patches{

    [HarmonyPatch(typeof(TrackSelectionSceneController), "Update")]
    public static class UpdateDiamondText {
        [HarmonyPostfix]
        public static void PostFix(ref TMP_Text ____totalDiamondsText) {
            if(!RiftAP.apClient.isAuthenticated) return;
            ____totalDiamondsText.text = $"x{RiftAP.apClient.diamondCount} / {RiftAP.apClient.slotData.diamondGoal}";
        }
    }

    [HarmonyPatch(typeof(TrackSelectMetadataProcessor), "FilterMetadata")]
    public static class UpdateFilter {
        [HarmonyPostfix]
        public static void PostFix(in ITrackMetadata[] metadataToFilter, TrackFilterOption filterOption, ref ITrackMetadata[] __result) {
            if(!RiftAP.apClient.isAuthenticated) return;
            
            if(filterOption == TrackFilterOption.UnplayedSongs) {
                Log.Info($"Sorting! Current state {RiftAP.state}");
                __result = metadataToFilter.Where(delegate (ITrackMetadata d) {
                    if(d.Category == TrackCategory.UgcLocal || d.Category == TrackCategory.UgcRemote) {
                        return RiftAP.apClient.unplayedSongs.Contains($"{Regex.Replace(d.TrackName, "</?\\w+.*?>", string.Empty)} [{d.LevelId}]");
                    }

                    if(d.Category != TrackCategory.Tutorial) {
                        return RiftAP.apClient.unplayedSongs.Contains(RiftAP.state == APState.RemixMenu && RiftAP.apClient.slotData.remix ? $"{d.TrackName} (Remix)" : d.TrackName) && RiftAP.apClient.itemHandler.IsUnlocked(d.TrackName);
                    }
                    return false;
                }).ToArray();
            }
        }
    }
}