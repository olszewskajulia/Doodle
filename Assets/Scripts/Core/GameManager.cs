using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Doodle.AI;
using Doodle.Characters;
using Doodle.Farm;
using Doodle.Feedback;
using Doodle.UI;

namespace Doodle.Core
{
    public enum GameState
    {
        Title,
        Playing,
        Paused,
        Milestone
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Phase 1 Goal")]
        public int goalCrops = 6;

        [Header("Scene References")]
        public FarmGrid farmGrid;
        public FarmTaskBoard taskBoard;
        public StorageChest storageChest;
        public PlayerController player;
        public List<CreatureWorker> creatures = new List<CreatureWorker>();
        public TutorialNpcBrain tutorialNpc;
        public CozyAudio cozyAudio;
        public CozyVfx cozyVfx;
        public GameShellUI shellUI;
        public TitleCameraOrbit cameraOrbit;
        public RaonLlmClient raonClient;

        public GameState State { get; private set; } = GameState.Title;
        public ITalkableNpc ActiveTalkTarget { get; private set; }
        public bool IsChatOpen => ActiveTalkTarget != null;
        public int CarriedCrops { get; private set; }
        public int StoredCrops { get; private set; }
        public int HarvestedTotal { get; private set; }
        public int CreatureWaterCount { get; private set; }
        public int CreaturePlantCount { get; private set; }
        public int CreatureHarvestCount { get; private set; }
        public bool MilestoneCelebrated { get; private set; }
        public bool SandboxMode { get; private set; }

        public event Action<GameState> StateChanged;
        public event Action StatsChanged;

        private float _titleBootGuard;

        private void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            State = GameState.Title;
            ActiveTalkTarget = null;
            CarriedCrops = 0;
            StoredCrops = 0;
            HarvestedTotal = 0;
            CreatureWaterCount = 0;
            CreaturePlantCount = 0;
            CreatureHarvestCount = 0;
            MilestoneCelebrated = false;
            SandboxMode = false;
            _titleBootGuard = 0.25f;
        }

        private void Start()
        {
            cozyAudio?.SetPausedDucking(false);
            cameraOrbit?.ApplyState(State);

            if (shellUI != null)
            {
                shellUI.Bind(this);
                shellUI.OnGameStateChanged(State);
                shellUI.RefreshStats();
            }
        }

        private void Update()
        {
            if (_titleBootGuard > 0f)
            {
                _titleBootGuard -= Time.unscaledDeltaTime;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (State == GameState.Title && _titleBootGuard <= 0f)
            {
                bool anyKey = kb != null && kb.anyKey.wasPressedThisFrame;
                bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
                if (anyKey || click)
                {
                    StartPlay();
                }
                return;
            }

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (IsChatOpen)
                {
                    CloseConversation();
                    return;
                }
                if (State == GameState.Playing)
                {
                    SetPaused(true);
                }
                else if (State == GameState.Paused)
                {
                    SetPaused(false);
                }
                return;
            }

            // Proximity-based conversation: press T when near Droplet, Sproutling, or Guide Rowan!
            if (State == GameState.Playing && !IsChatOpen && kb != null && kb.tKey.wasPressedThisFrame)
            {
                ITalkableNpc nearby = FindTalkableInRange(player != null ? player.transform.position : Vector3.zero, requireInRange: true);
                if (nearby != null)
                {
                    OpenConversation(nearby);
                }
                else if (player != null)
                {
                    cozyVfx?.SpawnFloatingText("Walk closer to Droplet, Sproutling, or Rowan!", player.transform.position + Vector3.up * 1.6f, Palette.UiAccent);
                }
            }
        }

        public ITalkableNpc FindTalkableInRange(Vector3 fromPos, bool requireInRange)
        {
            ITalkableNpc best = null;
            float bestDist = float.MaxValue;

            void Consider(ITalkableNpc npc)
            {
                if (npc == null || npc.TalkTransform == null) return;
                Vector3 delta = npc.TalkTransform.position - fromPos;
                delta.y = 0f;
                float dist = delta.magnitude;
                if (requireInRange && dist > npc.TalkRange) return;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = npc;
                }
            }

            if (creatures != null)
            {
                for (int i = 0; i < creatures.Count; i++)
                {
                    var c = creatures[i];
                    if (c != null && c.brain != null) Consider(c.brain);
                }
            }
            if (tutorialNpc != null) Consider(tutorialNpc);
            return best;
        }

        public void OpenConversation(ITalkableNpc target)
        {
            if (State != GameState.Playing || target == null) return;
            if (ActiveTalkTarget != null && ActiveTalkTarget != target)
            {
                ActiveTalkTarget.OnConversationEnded();
            }

            ActiveTalkTarget = target;
            target.OnConversationStarted(player != null ? player.transform : null);
            cozyAudio?.PlayUiClick();
            shellUI?.OpenConversationPanel(target);
        }

        public void CloseConversation()
        {
            if (ActiveTalkTarget == null) return;
            ActiveTalkTarget.OnConversationEnded();
            ActiveTalkTarget = null;
            shellUI?.CloseConversationPanel();
        }

        public async Task SendMessageInActiveConversationAsync(string message)
        {
            var target = ActiveTalkTarget;
            if (target == null || string.IsNullOrWhiteSpace(message)) return;

            shellUI?.RefreshConversationLog(target, isThinking: true);
            await target.SendPlayerMessageAsync(message);
            if (ActiveTalkTarget == target)
            {
                shellUI?.RefreshConversationLog(target, isThinking: false);
            }
        }

        public void StartPlay()
        {
            if (State == GameState.Playing) return;
            Time.timeScale = 1f;
            cozyAudio?.PlayUiClick();
            cozyAudio?.SetPausedDucking(false);
            SetState(GameState.Playing);
        }

        public void SetPaused(bool paused)
        {
            if (paused && State == GameState.Playing)
            {
                CloseConversation();
                Time.timeScale = 0f;
                cozyAudio?.PlayUiClick();
                cozyAudio?.SetPausedDucking(true);
                SetState(GameState.Paused);
            }
            else if (!paused && State == GameState.Paused)
            {
                Time.timeScale = 1f;
                cozyAudio?.PlayUiClick();
                cozyAudio?.SetPausedDucking(false);
                SetState(GameState.Playing);
            }
        }

        public void ContinueSandbox()
        {
            SandboxMode = true;
            Time.timeScale = 1f;
            cozyAudio?.PlayUiClick();
            cozyAudio?.SetPausedDucking(false);
            SetState(GameState.Playing);
            StatsChanged?.Invoke();
        }

        public void RestartRun()
        {
            Time.timeScale = 1f;
            CloseConversation();
            cozyAudio?.PlayUiClick();
            cozyAudio?.SetPausedDucking(false);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void QuitGame()
        {
            Time.timeScale = 1f;
            EmbeddedRaonHost.StopSharedProcess();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void AddCarriedCrop(int amount, Vector3 worldPos)
        {
            CarriedCrops += amount;
            HarvestedTotal += amount;
            player?.RefreshBasketVisual(CarriedCrops);
            StatsChanged?.Invoke();
            cozyVfx?.SpawnFloatingText($"+{amount} Sunberry", worldPos + Vector3.up * 0.9f, Palette.UiAccent);
        }

        public int TakeAllCarriedCrops()
        {
            int count = CarriedCrops;
            CarriedCrops = 0;
            player?.RefreshBasketVisual(0);
            StatsChanged?.Invoke();
            return count;
        }

        public void AddStoredCrops(int amount, Vector3 chestPos)
        {
            if (amount <= 0) return;
            StoredCrops += amount;
            StatsChanged?.Invoke();

            cozyVfx?.PlayHarvestBurst(chestPos + Vector3.up * 0.9f);
            cozyVfx?.SpawnFloatingText($"+{amount} stored!", chestPos + Vector3.up * 1.45f, Palette.CropRipeGlow);
            cozyAudio?.PlayDeposit(chestPos);

            if (!MilestoneCelebrated && StoredCrops >= goalCrops)
            {
                TriggerMilestone(chestPos);
            }
        }

        public void NotifyCreatureWatered(Vector3 plotPos)
        {
            CreatureWaterCount++;
            StatsChanged?.Invoke();
            cozyVfx?.SpawnFloatingText("Watered!", plotPos + Vector3.up * 1.15f, Palette.UiWater);
        }

        public void NotifyCreaturePlanted(Vector3 plotPos)
        {
            CreaturePlantCount++;
            StatsChanged?.Invoke();
            cozyVfx?.SpawnFloatingText("Planted!", plotPos + Vector3.up * 1.15f, Palette.CropSprout);
        }

        public void NotifyCreatureHarvested(Vector3 plotPos)
        {
            CreatureHarvestCount++;
            HarvestedTotal++;
            StatsChanged?.Invoke();
            cozyVfx?.SpawnFloatingText("Harvested!", plotPos + Vector3.up * 1.15f, Palette.CropRipeGlow);
        }

        public void TriggerMilestone(Vector3 celebrationOrigin)
        {
            CloseConversation();
            MilestoneCelebrated = true;
            cozyVfx?.PlayMilestoneConfetti(celebrationOrigin + Vector3.up * 1.2f);
            cozyAudio?.PlayMilestoneSting();
            cameraOrbit?.TriggerImpulse(0.22f);
            SetState(GameState.Milestone);
        }

        private void SetState(GameState next)
        {
            if (State == next) return;
            State = next;
            cameraOrbit?.ApplyState(State);
            StateChanged?.Invoke(State);
        }
    }
}
