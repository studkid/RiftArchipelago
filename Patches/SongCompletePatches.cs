using HarmonyLib;

using Shared;
using System.Threading.Tasks;

using Shared.RhythmEngine;
using Shared.Leaderboard;
using RhythmRift;
using System.Collections;
using System.Collections.Generic;
using Shared.SceneLoading.Payloads;
using System.Reflection;
using Minigames;
using BossBattles;
using System.Linq;
using RiftOfTheNecroManager;
using Helpers.RiftArchipelago;
using Archipelago.MultiClient.Net.Models;
using System.Collections.Concurrent;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using TicToc.Localization.Components;
using RiftArchipelago.Helpers;
using System.Text.RegularExpressions;

namespace RiftArchipelago.Patches {
    [HarmonyPatch(typeof(RRStageController), "CompleteStageAfterAllEnemiesHaveDiedRoutine")]
    public static class RRCompleteStage {
        //  fast access to private fields on RRStageController
        private static LetterGradeDefinitions _letterGradeDefinitions = null;
        private static readonly AccessTools.FieldRef<RRStageController, StageInputRecord> _stageInputRecordRef =
            AccessTools.FieldRefAccess<RRStageController, StageInputRecord>("_stageInputRecord");
        private static StageInputRecord _stageInputRecord = null;

        private static readonly AccessTools.FieldRef<RRStageController, StageScenePayload> _stageScenePayloadRef =
            AccessTools.FieldRefAccess<RRStageController, StageScenePayload>("_stageScenePayload");
        private static StageScenePayload _stageScenePayload = null;

        private static readonly AccessTools.FieldRef<RRStageController, StageFlowUiController> _stageFlowUiControllerRef =
            AccessTools.FieldRefAccess<RRStageController, StageFlowUiController>("_stageFlowUiController");
        private static StageFlowUiController _stageFlowUiController = null;

        private static StageFlowUiController.StageContextInfo _stageContextInfo;

        private static readonly AccessTools.FieldRef<RRStageController, bool> _isMicroRiftRef =
            AccessTools.FieldRefAccess<RRStageController, bool>("_isMicroRift");
        private static readonly AccessTools.FieldRef<RRStageController, bool> _wereCheatsUsedRef =
            AccessTools.FieldRefAccess<RRStageController, bool>("_wereCheatsUsed");
        private static bool _isMicroRift = false;
        private static bool _isTutorial = false;
        private static bool _isPracticeMode = false;
        private static bool _wereCheatsUsed = false;
        private static bool _isRemixMode = false;
        private static bool _isDailyChallenge = false;

        // Runs at the end of the method that handles successfully beating a stage
        [HarmonyPostfix]
        public static void PostFix(RRStageController __instance, ref string ____customTrackAudioFilePath, ref IEnumerator __result) {
            // Invalid if not connected to Archipelago
            if (!RiftAP.apClient.isAuthenticated || RiftAP.apClient.freePlay) return;

            TrapHelper.ResetTraps();

            var original = __result;
            __result = Wrapper(__instance, ____customTrackAudioFilePath);

            IEnumerator Wrapper(RRStageController __instance, string ____customTrackAudioFilePath) {
                yield return original;

                TrySendLocation(__instance, ____customTrackAudioFilePath);
            }
        }

        public static void TrySendLocation(RRStageController __instance, string ____customTrackAudioFilePath) {
            try {
                if (__instance == null) {
                    Log.Error("RRStageEnd PostFix: __instance == null");
                    return;
                }

                // Get private fields
                try {
                    GetPrivateFields(__instance);
                }
                catch (System.Exception ex) {
                    Log.Error($"Error getting private fields in RRStageEnd PostFix: {ex}");
                    return;
                }

                // Double check to ensure no null values
                if (_letterGradeDefinitions == null || _stageInputRecord == null || _stageScenePayload == null) {
                    Log.Warning("RRStageEnd PostFix: One or more private fields are null");
                    return;
                }

                // Copy letter grade calculation from the original files
                float percentage = (float)_stageInputRecord.TotalScore / _stageInputRecord.BaseStageScore * 100f;
                string letter = _letterGradeDefinitions.GetLetterGradeForPercentage(percentage);
                // Legacy code for challenges
                // if (_isMicroRift && letter != LetterGradeDefinitions.LetterGrades.SS.ToString()) {
                //     List<float> thresholds = _letterGradeDefinitions.GetLetterGradePercentageThresholdsInOrder();
                //     if (thresholds != null && thresholds.Count > 0) {
                //         float num = thresholds[thresholds.Count - 1];
                //         int extraScore = (int)((float)_stageInputRecord.BaseStageScore * num) + 1 - _stageInputRecord.TotalScore;
                //         _stageInputRecord.AddMicroRiftCompletionBonus(extraScore);
                //         letter = LetterGradeDefinitions.LetterGrades.SS.ToString();
                //     }
                // }

                string levelId = _stageScenePayload.GetLevelId();
                string stageDisplayName = _stageContextInfo.StageDisplayName;
                bool wasFullCombo = _stageInputRecord.TotalMisses == 0 && _stageInputRecord.TotalErrants == 0;
                bool isPlayingCustomTrack = levelId.Contains("ws") || levelId.Contains("UGC");

                try {
                    if (VerifyCompletionRequirements(stageDisplayName, levelId, _stageScenePayload.GetLevelDifficulty(), SlotData.MapObjectToGrade(letter), wasFullCombo, _wereCheatsUsed)) {
                        Log.Info($"Archipelago location verification validated: {isPlayingCustomTrack}");
                        if(isPlayingCustomTrack) {
                            string songName = $"{Regex.Replace(stageDisplayName, "</?\\w+.*?>", string.Empty)} [{levelId}]";
                            AP_RRLocationSend(songName.Replace("\'", ""), levelId, _stageScenePayload.GetLevelDifficulty(), _isRemixMode);
                        }
                        else {
                            AP_RRLocationSend(stageDisplayName, levelId, _stageScenePayload.GetLevelDifficulty(), _isRemixMode);
                        }
                    }
                    else {
                        Log.Info("Archipelago location verification failed. Not sending check.");
                    }
                }
                catch (System.Exception ex) {
                    Log.Error($"Error in APLocationSend: {ex}");
                }
            }
            catch (System.Exception ex) {
                Log.Error($"Error in RRStageEnd PostFix: {ex}");
            }
        }

        public static bool VerifyCompletionRequirements(string stageDisplayName, string levelId, Difficulty difficulty,
                                            SlotData.Grade letterGrade, bool isFullCombo, bool cheatsDetected) {
            // Valid if golden lute used
            if (cheatsDetected) return true;

            // Invalid if any illegal modes were detected
            if (_isTutorial || _isPracticeMode || _isDailyChallenge) {
                Log.Info("Tutorial, Practice, or Challenge mode detected.");
                return false;
            }

            // Print out for debugging purposes
            Log.Info($"Song Completed! Stage: {stageDisplayName} | Level ID: {levelId} | Difficulty: {_stageScenePayload.GetLevelDifficulty()} | Remix Mode: {_isRemixMode}");

            // Full combo check
            if (RiftAP.apClient.slotData.fullComboNeeded && !isFullCombo) {
                Log.Info("Full Combo required but not achieved");
                return false;
            }

            // Grade threshold check
            SlotData.Grade gradeNeeded = RiftAP.apClient.slotData.gradeNeeded;
            if (letterGrade < gradeNeeded) {
                Log.Info($"Grade {letterGrade} does not meet the requirement of {gradeNeeded}");
                return false;
            }

            return true;
        }

        public static void AP_RRLocationSend(string stageDisplayName, string levelId, Difficulty difficulty, bool isRemixMode) {
            long locId;
            string songName = "";

            if (!RiftAP.apClient.slotData.remix || !isRemixMode) {
                if (stageDisplayName == RiftAP.apClient.slotData.goalSong)
                {
                    RiftAP.apClient.GoalGame();
                }

                songName = stageDisplayName;
                locId = RiftAP.apClient.session.Locations.GetLocationIdFromName("Rift of the Necrodancer", songName + "-0");
            }
            else {
                if (stageDisplayName + " (Remix)" == RiftAP.apClient.slotData.goalSong) {
                    RiftAP.apClient.GoalGame();
                }

                songName = stageDisplayName + " (Remix)";
                locId = RiftAP.apClient.session.Locations.GetLocationIdFromName("Rift of the Necrodancer", songName + "-0");
            }


            Log.Info($"Sending {stageDisplayName} {locId}");
            long[] locsToCheck = [locId, locId + 1];

            if (locId != -1) {
                RiftAP.apClient.unplayedSongs.Remove(songName);
                RiftAP.apClient.session.Locations.CompleteLocationChecksAsync(locsToCheck);
                foreach(long id in locsToCheck) {
                    RiftAP.scoutQueue.Enqueue(id);
                }
            }
        }

        public static void GetPrivateFields(RRStageController __instance) {
            // BeatmapPlayer: try property first, then field
            object beatmapPlayer = null;
            try { beatmapPlayer = Traverse.Create(__instance).Property("BeatmapPlayer").GetValue(); } catch { }
            if (beatmapPlayer == null) {
                try { beatmapPlayer = Traverse.Create(__instance).Field("BeatmapPlayer").GetValue(); } catch { }
            }
            if (beatmapPlayer == null) {
                Log.Warning("RRStageEnd PostFix: BeatmapPlayer == null");
                return;
            }

            // LetterGradeDefinitions: property then field
            try { _letterGradeDefinitions = Traverse.Create(beatmapPlayer).Property("LetterGradeDefinitions").GetValue<LetterGradeDefinitions>(); } catch { }
            if (_letterGradeDefinitions == null) {
                try { _letterGradeDefinitions = Traverse.Create(beatmapPlayer).Field("LetterGradeDefinitions").GetValue<LetterGradeDefinitions>(); } catch { }
            }
            if (_letterGradeDefinitions == null) {
                Log.Warning("RRStageEnd PostFix: LetterGradeDefinitions == null");
                return;
            }

            // stageInputRecord: preferred via FieldRef, fallback to Traverse
            try { _stageInputRecord = _stageInputRecordRef(__instance); } catch { }
            if (_stageInputRecord == null) {
                try { _stageInputRecord = Traverse.Create(__instance).Field("_stageInputRecord").GetValue<StageInputRecord>(); } catch { }
            }
            if (_stageInputRecord == null) {
                Log.Warning("RRStageEnd PostFix: _stageInputRecord == null");
                return;
            }

            // stageFlowUiController: preferred via FieldRef, fallback to Traverse
            try { _stageFlowUiController = _stageFlowUiControllerRef(__instance); } catch { }
            if (_stageFlowUiController == null) {
                try { _stageFlowUiController = Traverse.Create(__instance).Field("_stageFlowUiController").GetValue<StageFlowUiController>(); } catch { }
            }
            if (_stageFlowUiController == null) {
                Log.Warning("RRStageEnd PostFix: _stageFlowUiController == null");
                return;
            }

            // Get DisplayName
            try {
                _stageContextInfo = (StageFlowUiController.StageContextInfo)typeof(StageFlowUiController).InvokeMember("_stageContextInfo", BindingFlags.GetField
                        | BindingFlags.Instance | BindingFlags.NonPublic, null, _stageFlowUiController, null);
            }
            catch (System.Exception e) {
                Log.Warning(e.StackTrace + e.Message);
                return;
            }

            // stageScenePayload: preferred via FieldRef, fallback to Traverse
            try { _stageScenePayload = _stageScenePayloadRef(__instance); } catch { }
            if (_stageScenePayload == null) {
                try { _stageScenePayload = Traverse.Create(__instance).Field("_stageScenePayload").GetValue<StageScenePayload>(); } catch { }
            }
            if (_stageInputRecord == null) {
                Log.Warning("RRStageEnd PostFix: _stageInputRecord == null");
                return;
            }

            try { _isMicroRift = _isMicroRiftRef(__instance); }
            catch {
                try { _isMicroRift = Traverse.Create(__instance).Field("_isMicroRift").GetValue<bool>(); } catch { }
            }

            try { _wereCheatsUsed = _wereCheatsUsedRef(__instance); }
            catch {
                try { _wereCheatsUsed = Traverse.Create(__instance).Field("_wereCheatsUsed").GetValue<bool>(); } catch { }
            }

            try { _isTutorial = _stageScenePayload.GetIsTutorial(); }
            catch { _isTutorial = false; }

            try { _isPracticeMode = _stageScenePayload.IsPracticeMode; }
            catch { _isPracticeMode = false; }

            try { _isRemixMode = _stageScenePayload.ShouldProcGen; }
            catch { _isRemixMode = false; }

            try { _isDailyChallenge = _stageScenePayload.IsDailyChallenge; }
            catch { _isDailyChallenge = false; }
        }
    }

    // Minigame Handling
    [HarmonyPatch(typeof(MinigameBaseStageController<MinigameBeatmapPlayer>), "MinigameCompleteStageRoutine")]
    public static class APMGLocationSend {
        [HarmonyPostfix]
        public static void PostFix(ref IEnumerator __result, StageScenePayload ____stageScenePayload) {
            if (!RiftAP.apClient.isAuthenticated) return;

            var original = __result;
            __result = Wrapper();

            IEnumerator Wrapper() {
                yield return original;

                string levelName = SongHelper.extraMapping.FirstOrDefault(x => x.Value == ____stageScenePayload.GetLevelId()).Key;
                Difficulty difficulty = ____stageScenePayload.GetLevelDifficulty();

                Log.Info("Minigame Cleared");
                APExtraLocSend.sendExtra(levelName, difficulty, RiftAP.apClient.slotData.mgMode);
            }
        }
    }

    // Boss Battle Handling
    [HarmonyPatch(typeof(BossBattleStageController), "CompleteStageRoutine")]
    public static class APBBLocationSend {
        [HarmonyPostfix]
        public static void PostFix(ref IEnumerator __result, StageScenePayload ____stageScenePayload, string ____levelId) {
            if (!RiftAP.apClient.isAuthenticated) return;

            var original = __result;
            __result = Wrapper();

            IEnumerator Wrapper() {
                yield return original;

                string levelName = SongHelper.extraMapping.FirstOrDefault(x => x.Value == ____levelId).Key;
                Difficulty difficulty = ____stageScenePayload.GetLevelDifficulty();

                Log.Info("Boss Battle Cleared");
                APExtraLocSend.sendExtra(levelName, difficulty, RiftAP.apClient.slotData.bbMode);
            }
        }
    }

    public static class APExtraLocSend {
        public static void sendExtra(string levelName, Difficulty difficulty, int mode) {
            long locId = -1;

            if (mode == 1) {
                if (levelName == RiftAP.apClient.slotData.goalSong) {
                    RiftAP.apClient.GoalGame();
                }

                locId = RiftAP.apClient.session.Locations.GetLocationIdFromName("Rift of the Necrodancer", levelName + "-0");
                RiftAP.apClient.unplayedSongs.Remove(levelName);
            }
            else if (mode == 2) {
                if ($"{levelName} ({difficulty})" == RiftAP.apClient.slotData.goalSong) {
                    RiftAP.apClient.GoalGame();
                }

                locId = RiftAP.apClient.session.Locations.GetLocationIdFromName("Rift of the Necrodancer", $"{levelName} ({difficulty})-0");
                RiftAP.apClient.unplayedSongs.Remove($"{levelName} ({difficulty})");
            }

            Log.Info($"Sending {levelName} {locId}");
            long[] locsToCheck = [locId, locId + 1];

            if (locId != -1) {
                RiftAP.apClient.session.Locations.CompleteLocationChecksAsync(locsToCheck);
                foreach(long id in locsToCheck) {
                    RiftAP.scoutQueue.Enqueue(id);
                }
            }
        }
    }

    [HarmonyPatch(typeof(LeaderboardDataAccessor), "UploadScoreToLeaderboard")]
    public static class LeaderboardUploadOverride {
        // Prevent uploading scores to the leaderboard if connected to Archipelago
        private static bool Prefix(out Task<bool> __result) {
            Log.Info($"Uploading Score: {!RiftAP.apClient.isAuthenticated}");
            __result = Task.FromResult(false);
            return !RiftAP.apClient.isAuthenticated;
        }
    }

    [HarmonyPatch(typeof(ScoreResultsView), "Update")]
    public static class ModifyDiamondPopup {
        private static void Postfix(ScoreResultsView __instance, GameObject ____diamondsRewardPopupObject, TMP_Text ____diamondsRewardText, bool ____isPerformingMenuAction, bool ____hasRevealedContinue, bool ____isAnimatingTallies, bool ____isAnimatingFinalScore, bool ____isShowingDiamondRewardPopup) {
            if(____isPerformingMenuAction || ____hasRevealedContinue || ____isAnimatingTallies || ____isAnimatingFinalScore || ____isShowingDiamondRewardPopup || ____diamondsRewardPopupObject.activeSelf) return;

            if(!RiftAP.scoutQueue.IsEmpty) {
                RiftAP.scoutQueue.TryDequeue(out var location);
                Log.Info($"ModifyDiamondPopup: Displaying item from {location}");

                // Getting Diamond Popup Icon and Caption
                Transform dialogBox = ____diamondsRewardPopupObject.transform.GetChild(0);
                GameObject iconObject = dialogBox.GetChild(0).gameObject;
                Image image = iconObject.GetComponent<Image>();
                TextMeshProUGUI caption = dialogBox.GetChild(2).gameObject.GetComponent<TextMeshProUGUI>();
                UITextMeshProLocalizer localizer = dialogBox.GetChild(2).gameObject.GetComponent<UITextMeshProLocalizer>();

                Object.Destroy(localizer);
                
                ScoutedItemInfo itemInfo = RiftAP.apClient.locScouts[location];
                caption.text = $"Sent {itemInfo.Player}'s";
                ____diamondsRewardText.text = $"{itemInfo.ItemName}";
                ____diamondsRewardText.autoSizeTextContainer = true;

                Texture2D icon = RiftAP.apIcons[(int)itemInfo.Flags];

                Sprite newSprite = Sprite.Create(icon, new Rect(image.sprite.rect.x, image.sprite.rect.y, icon.width, icon.height), new Vector2(0.5f, 0.5f));
                newSprite.name = "APItemCover";
                image.sprite = newSprite;

                __instance._shouldShowDiamondsRewardPopup = true;
                __instance._hasRevealedContinue = false;
                __instance.ShowDiamondPopup();
            }
        }  
    }
}